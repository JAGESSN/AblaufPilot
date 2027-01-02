using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AblaufPilot.App;

/// <summary>Everything stays on this computer. Where exactly, decides Home.</summary>
public static class Paths
{
    public static string Data => Home.Data;
    public static string In(string f) => Path.Combine(Data, f);

    public static readonly JsonSerializerOptions Json = new(Val.Json) { WriteIndented = false, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
    public static T Read<T>(string f) where T : new()
    {
        try { return File.Exists(In(f)) ? JsonSerializer.Deserialize<T>(FlowStore.Read(In(f)), Json) ?? new() : new(); }
        catch (JsonException) { File.Copy(In(f), In(f) + ".defekt", true); Lost(f); return new(); }
    }
    /// <summary>What was lost since the start, by file. Each file is told once.</summary>
    public static readonly ConcurrentDictionary<string, string> Damaged = new();
    public static Action<string>? Tell { get; set; }
    static void Lost(string f)
    {
        var what = f switch
        {
            "triggers.json" => L.T("Die Auslöser sind", "The triggers are"),
            "approvals.json" => L.T("Die Dauerfreigaben für Agenten sind", "The remembered approvals for agents are"),
            "settings.json" => L.T("Die Einstellungen sind", "The settings are"),
            "credentials.json" => L.T("Die Zugangsdaten sind", "The credentials are"),
            "history.json" => L.T("Die Einträge im Verlauf sind", "The entries in the history are"),
            _ => null,
        };
        if (what is null) return;
        var text = L.T($"{what} verloren gegangen, weil die Datei {f} beschädigt ist. Eine Kopie liegt in {In(f)}.defekt.", $"{what} lost because the file {f} is damaged. A copy is in {In(f)}.defekt.");
        if (Damaged.TryAdd(f, text)) Tell?.Invoke(text);
    }
    public static void Write<T>(string f, T v) => FlowStore.WriteAtomic(In(f), JsonSerializer.Serialize(v, Json));
}

public sealed class Settings
{
    public string Language { get; set => field = value ?? "de"; } = "de";
    public string Theme { get; set => field = value ?? "system"; } = "system"; // system | light | dark
    public int StepDelayMs { get; set; }
    public bool KeepInTray { get; set; } = true; // closing the window keeps triggers alive
    public AiSettings Ai { get; set => field = value ?? new(); } = new();
    public UpdateSettings Updates { get; set => field = value ?? new(); } = new();
    public AgentSettings Agents { get; set => field = value ?? new(); } = new();
}

/// <summary>Encrypted with the Windows account (DPAPI), so the file is useless elsewhere.</summary>
public static class Secrets
{
    public sealed class Entry { public string User { get; set; } = ""; public string Data { get; set; } = ""; }
    const string FileName = "credentials.json";
    static Dictionary<string, Entry> All => Paths.Read<Dictionary<string, Entry?>>(FileName).Where(x => x.Value is { User: not null, Data: not null }).ToDictionary(x => x.Key, x => x.Value!);

    public static IEnumerable<object> List() => All.OrderBy(x => x.Key).Select(x => new { name = x.Key, user = x.Value.User });
    public static List<string> Names => [.. All.Keys.Order()];
    /// <summary>Upper and lower case do not matter. Older files can hold both spellings, so the exact one comes first.</summary>
    static string Key(Dictionary<string, Entry> a, string name) => a.ContainsKey(name) ? name : a.Keys.Order(StringComparer.Ordinal).FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? name;
    /// <param name="add">only a new one: the password of an existing one would be gone for good</param>
    public static void Set(string name, string user, string password, bool add = false)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new FlowException(L.T("Der Name fehlt.", "The name is missing."));
        var a = All;
        name = Key(a, name.Trim());
        if (add && a.ContainsKey(name)) throw new FlowException(L.T($"„{name}“ gibt es schon. Zum Ändern klick in der Liste darauf.", $"\"{name}\" already exists. To change it, click it in the list."));
        // The form cannot show the old password, so an empty field means: keep it.
        if (password.Length == 0 && a.TryGetValue(name, out var old)) old.User = user;
        else a[name] = new() { User = user, Data = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser)) };
        Paths.Write(FileName, a);
    }
    public static void Delete(string name) { var a = All; a.Remove(name); Paths.Write(FileName, a); }
    public static (string, SecretText) Get(string name)
    {
        var a = All;
        if (!a.TryGetValue(Key(a, name), out var e)) throw new FlowException(L.T($"Zugangsdaten „{name}“ gibt es nicht.", $"Credential \"{name}\" does not exist."));
        try { return (e.User, new(Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(e.Data), null, DataProtectionScope.CurrentUser)))); }
        catch (CryptographicException x) { throw new FlowException(L.T($"„{name}“ lässt sich mit diesem Windows-Konto nicht entschlüsseln.", $"\"{name}\" cannot be decrypted with this Windows account."), x); }
    }
}

public sealed class Host : IRunHost
{
    public static readonly FlowStore Store = new(Home.Flows);
    public static readonly Registry Actions = Catalog.Create();
    /// <summary>The page and connected agents write the same files.</summary>
    public static readonly Lock Writing = new();
    /// <summary>To the recycle bin, so a mistake can be undone without asking first.</summary>
    public static void Recycle(string flow)
    {
        if (!Store.Exists(flow)) throw new FlowException(L.T("Diesen Flow gibt es nicht.", "This flow does not exist."));
        if (FileActions.NoBin(Store.Dir(flow)) is { } why) throw new FlowException(why + L.T($" Der Flow bleibt. Soll er weg, lösche im Explorer den Ordner {Store.Dir(flow)}.", $" The flow stays. If it should go, delete the folder {Store.Dir(flow)} in Explorer."));
        Native.Recycle(Store.Dir(flow));
    }
    /// <summary>Flows that call this one keep working.</summary>
    public static void Rename(string from, string to)
    {
        lock (Writing)
        {
            Store.Rename(from, to);
            foreach (var n in Store.List().Select(x => x.Name).ToList())
                try
                {
                    var f = Store.Load(n); var hit = false;
                    void Walk(List<Step>? l) { foreach (var s in l ?? []) { foreach (var p in Actions.Find(s.Action)?.Params ?? []) if (p.Type == "flow" && s.Params.TryGetValue(p.Name, out var v) && v.Trim().Equals(from, StringComparison.OrdinalIgnoreCase)) { s.Params[p.Name] = to; hit = true; } Walk(s.Children); } }
                    foreach (var s in f.Subflows) Walk(s.Steps);
                    if (hit) Store.Save(f);
                }
                catch (Exception e) when (e is FlowException or IOException or UnauthorizedAccessException) { /* a damaged flow must not stop the others */ }
        }
    }
    public Flow LoadFlow(string name) => Store.Load(name);
    public IReadOnlyList<UiElement> LoadElements(string flow) => Store.LoadElements(flow);
    public string FlowDir(string flow) => Store.Dir(flow);
    public (string User, SecretText Password) Credential(string name) => Secrets.Get(name);
}
