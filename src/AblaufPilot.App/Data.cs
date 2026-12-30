using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AblaufPilot.App;

/// <summary>Everything stays on this computer: flows in the user folder, settings and secrets in AppData.</summary>
public static class Paths
{
    static string? Test => Environment.GetEnvironmentVariable("ABLAUFPILOT_HOME") is { Length: > 0 } h ? h : null;
    public static string Data { get; } = Test ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AblaufPilot");
    public static string Flows { get; } = Path.Combine(FlowStore.DefaultHome, "Flows");
    public static string In(string f) => Path.Combine(Data, f);

    public static readonly JsonSerializerOptions Json = new(Val.Json) { WriteIndented = false, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
    public static T Read<T>(string f) where T : new()
    {
        try { return File.Exists(In(f)) ? JsonSerializer.Deserialize<T>(File.ReadAllText(In(f)), Json) ?? new() : new(); }
        catch (JsonException) { File.Copy(In(f), In(f) + ".defekt", true); return new(); }
    }
    public static void Write<T>(string f, T v) => FlowStore.WriteAtomic(In(f), JsonSerializer.Serialize(v, Json));
}

public sealed class Settings
{
    public string Language { get; set; } = "de";
    public string Theme { get; set; } = "system"; // system | light | dark
    public int StepDelayMs { get; set; }
    public bool KeepInTray { get; set; } = true; // closing the window keeps triggers alive
    public AiSettings Ai { get; set; } = new();
    public AgentSettings Agents { get; set; } = new();
}

/// <summary>Encrypted with the Windows account (DPAPI), so the file is useless elsewhere.</summary>
public static class Secrets
{
    public sealed class Entry { public string User { get; set; } = ""; public string Data { get; set; } = ""; }
    const string FileName = "credentials.json";
    static Dictionary<string, Entry> All => Paths.Read<Dictionary<string, Entry>>(FileName);

    public static IEnumerable<object> List() => All.OrderBy(x => x.Key).Select(x => new { name = x.Key, user = x.Value.User });
    public static List<string> Names => [.. All.Keys.Order()];
    public static void Set(string name, string user, string password)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new FlowException(L.T("Der Name fehlt.", "The name is missing."));
        var a = All;
        a[name.Trim()] = new() { User = user, Data = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser)) };
        Paths.Write(FileName, a);
    }
    public static void Delete(string name) { var a = All; a.Remove(name); Paths.Write(FileName, a); }
    public static (string, SecretText) Get(string name)
    {
        if (!All.TryGetValue(name, out var e)) throw new FlowException(L.T($"Zugangsdaten „{name}“ gibt es nicht.", $"Credential \"{name}\" does not exist."));
        try { return (e.User, new(Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(e.Data), null, DataProtectionScope.CurrentUser)))); }
        catch (CryptographicException x) { throw new FlowException(L.T($"„{name}“ lässt sich mit diesem Windows-Konto nicht entschlüsseln.", $"\"{name}\" cannot be decrypted with this Windows account."), x); }
    }
}

public sealed class Host : IRunHost
{
    public static readonly FlowStore Store = new(Paths.Flows);
    public static readonly Registry Actions = Catalog.Create();
    /// <summary>The page and connected agents write the same files.</summary>
    public static readonly Lock Writing = new();
    /// <summary>To the recycle bin, so a mistake can be undone without asking first.</summary>
    public static void Recycle(string flow)
    {
        if (!Store.Exists(flow)) throw new FlowException(L.T("Diesen Flow gibt es nicht.", "This flow does not exist."));
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(Store.Dir(flow), Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }
    public Flow LoadFlow(string name) => Store.Load(name);
    public IReadOnlyList<UiElement> LoadElements(string flow) => Store.LoadElements(flow);
    public string FlowDir(string flow) => Store.Dir(flow);
    public (string User, SecretText Password) Credential(string name) => Secrets.Get(name);
}
