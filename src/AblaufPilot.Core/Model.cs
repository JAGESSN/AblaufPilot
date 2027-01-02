using System.Text.Json;
using System.Text.Json.Serialization;

namespace AblaufPilot.Core;

public sealed class Flow
{
    public int Format { get; set; } = 1;
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<FlowVar> Variables { get; set; } = [];
    public List<Subflow> Subflows { get; set; } = [new() { Name = "Main" }];
    [JsonIgnore] public Subflow Main => Subflows.FirstOrDefault(s => s.Name == "Main") ?? Subflows[0];
}

/// <summary>Input and output variables of the flow.</summary>
public sealed class FlowVar
{
    public string Name { get; set; } = "";
    public string Direction { get; set; } = "in"; // in | out | inout
    public string Default { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Sensitive { get; set; }
}

public sealed class Subflow
{
    public string Name { get; set; } = "";
    public List<Step> Steps { get; set; } = [];
}

public sealed class Step
{
    public string Id { get; set; } = NewId();
    public string Action { get; set; } = "";
    public bool? Disabled { get; set; }
    public OrderedDictionary<string, string> Params { get; set; } = [];
    public OrderedDictionary<string, string>? Outputs { get; set; }
    public ErrorPolicy? OnError { get; set; }
    public List<Step>? Children { get; set; }

    public static string NewId() => Guid.NewGuid().ToString("N")[..10];
}

public sealed class ErrorPolicy
{
    public int Retries { get; set; }
    public double RetryDelay { get; set; } = 2;
    public string Mode { get; set; } = "stop"; // stop | continue | goto | subflow
    public string? Target { get; set; }
}

public sealed class UiElement
{
    public string Id { get; set; } = Step.NewId();
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "desktop"; // desktop | web | sap
    public string Selector { get; set; } = "";
}

/// <summary>Flows are plain folders: flow.json, elements.json and images next to them.</summary>
public sealed partial class FlowStore(string root)
{
    public string Root { get; } = root;

    public const int MaxName = 100;
    public static void CheckName(string name, int max = MaxName)
    {
        if (name?.Length > max) throw new FlowException(L.T($"Der Name ist zu lang, erlaubt sind {max} Zeichen: „{name}“", $"The name is too long, {max} characters are allowed: \"{name}\""));
        if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new FlowException(L.T($"„{name}“ ist kein gültiger Name. Nicht erlaubt sind \\ / : * ? \" < > | und ein Punkt am Ende.", $"\"{name}\" is not a valid name. Not allowed: \\ / : * ? \" < > | and a dot at the end."));
        if (Reserved().IsMatch(name)) throw new FlowException(L.T($"„{name}“ ist in Windows ein reservierter Name. Bitte einen anderen wählen.", $"\"{name}\" is a reserved name in Windows. Please choose another one."));
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])\s*(\..*)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)] public static partial System.Text.RegularExpressions.Regex Reserved();

    /// <summary>Copies the flows of another folder that are missing here. The originals stay.</summary>
    public int Adopt(string from)
    {
        var n = 0;
        foreach (var f in new FlowStore(from).List().Where(f => !Directory.Exists(Dir(f.Name))))
        {
            string src = Path.Combine(from, f.Name), tmp = Path.Combine(Root, ".neu-" + Guid.NewGuid().ToString("N"));
            foreach (var x in Directory.GetFiles(src, "*", SearchOption.AllDirectories)) { var t = Path.Combine(tmp, Path.GetRelativePath(src, x)); Directory.CreateDirectory(Path.GetDirectoryName(t)!); File.Copy(x, t); }
            Directory.Move(tmp, Dir(f.Name));
            n++;
        }
        return n;
    }

    public string Dir(string name)
    {
        CheckName(name);
        var d = Path.Combine(Root, name);
        // Windows also opens a folder by its short name, RECHNU~1. A flow must not have a second name that triggers and approvals do not know.
        if (name.Contains('~') && Directory.Exists(d) && !Directory.EnumerateDirectories(Root).Any(x => Path.GetFileName(x).Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new FlowException(L.T($"„{name}“ ist nur der Kurzname eines anderen Flows. Bitte seinen vollen Namen benutzen.", $"\"{name}\" is only the short name of another flow. Please use its full name."));
        return d;
    }
    string FileOf(string name) => Path.Combine(Dir(name), "flow.json");
    public bool Exists(string name) => File.Exists(FileOf(name));

    public IEnumerable<(string Name, string Description, int Steps, DateTime Modified)> List()
    {
        if (!Directory.Exists(Root)) yield break;
        foreach (var d in Directory.GetDirectories(Root))
        {
            var f = Path.Combine(d, "flow.json");
            if (!File.Exists(f)) continue;
            string desc; int n;
            try { var flow = Parse(Read(f)); desc = flow.Description; n = flow.Subflows.Sum(s => Count(s.Steps)); }
            catch (Exception e) when (e is FlowException or IOException or UnauthorizedAccessException) { desc = "⚠ " + e.Message; n = 0; }
            yield return (Path.GetFileName(d), desc, n, File.GetLastWriteTime(f));
        }
    }
    static int Count(List<Step>? s) => s?.Sum(x => 1 + Count(x.Children)) ?? 0;

    public static Flow Parse(string json)
    {
        try
        {
            var f = JsonSerializer.Deserialize<Flow>(json, Val.Json) ?? throw new JsonException("null");
            if (f.Format > 1) throw new FlowException(L.T("Der Flow stammt aus einer neueren Version von AblaufPilot.", "The flow was created by a newer version of AblaufPilot."));
            Fill(f);
            return f;
        }
        catch (JsonException e) { throw new FlowException(L.T("Die Flow-Datei ist beschädigt: ", "The flow file is damaged: ") + e.Message, e); }
    }

    /// <summary>Files written by hand or by other tools may contain null where a list or text belongs.</summary>
    static void Fill(Flow f)
    {
        f.Name ??= ""; f.Description ??= "";
        f.Variables = [.. (f.Variables ?? []).Where(v => v is not null)];
        foreach (var v in f.Variables) { v.Name ??= ""; v.Direction ??= "in"; v.Default ??= ""; v.Description ??= ""; }
        f.Subflows = [.. (f.Subflows ?? []).Where(s => s is not null)];
        if (f.Subflows.Count == 0) f.Subflows.Add(new() { Name = "Main" });
        foreach (var s in f.Subflows) { s.Name ??= ""; s.Steps = Steps(s.Steps); }

        static List<Step> Steps(List<Step>? l)
        {
            List<Step> res = [.. (l ?? []).Where(s => s is not null)];
            foreach (var s in res)
            {
                if (string.IsNullOrEmpty(s.Id)) s.Id = Step.NewId();
                s.Action ??= ""; s.Params ??= [];
                foreach (var k in s.Params.Keys.ToList()) s.Params[k] ??= "";
                if (s.Outputs is { } o) foreach (var k in o.Keys.ToList()) o[k] ??= "";
                if (s.Children is { } c) s.Children = Steps(c);
            }
            return res;
        }
    }

    public Flow Load(string name)
    {
        if (!Exists(name)) throw new FlowException(L.T($"Flow „{name}“ gibt es nicht.", $"Flow \"{name}\" does not exist."));
        var f = Parse(Read(FileOf(name)));
        // Windows ignores the case. The open designer compares names, so it needs the real one.
        f.Name = new DirectoryInfo(Root).GetDirectories(name).FirstOrDefault()?.Name ?? name;
        return f;
    }

    public void Save(Flow flow)
    {
        static int Deep(List<Step> l) => l.Count == 0 ? 0 : 1 + l.Max(s => s.Children is { } c ? Deep(c) : 0);
        if (flow.Subflows.Any(s => Deep(s.Steps) > 101)) throw new FlowException(L.T("Der Flow hat zu viele Blöcke ineinander, möglich sind höchstens 100. Lagere einen Teil in einen Subflow aus.", "The flow has too many blocks inside each other, at most 100 are possible. Move a part into a subflow."));
        WriteAtomic(FileOf(flow.Name), JsonSerializer.Serialize(flow, Val.Json));
    }

    public List<UiElement> LoadElements(string name)
    {
        var f = Path.Combine(Dir(name), "elements.json");
        try { return File.Exists(f) ? [.. (JsonSerializer.Deserialize<List<UiElement>>(Read(f), Val.Json) ?? []).Where(e => e is { Name: not null, Selector: not null })] : []; }
        catch (JsonException e) { throw new FlowException(L.T("Die Datei elements.json mit den UI-Elementen ist beschädigt: ", "The file elements.json with the UI elements is damaged: ") + e.Message, e); }
    }
    public void SaveElements(string name, List<UiElement> e) => WriteAtomic(Path.Combine(Dir(name), "elements.json"), JsonSerializer.Serialize(e, Val.Json));

    // ---- earlier versions, kept inside the flow folder so they move and vanish with the flow
    sealed record Saved(string By, DateTime At, Flow Flow, List<UiElement> Elements);
    public sealed record Version(string Id, string By, DateTime At, int Steps);
    string VersionDir(string name) => Path.Combine(Dir(name), ".versionen");

    /// <summary>Changes with every change of the content, so nobody overwrites what they have not seen.</summary>
    public string Fingerprint(string name) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(Load(name), Val.Json) + JsonSerializer.Serialize(LoadElements(name), Val.Json))))[..12].ToLowerInvariant();

    /// <param name="by">who is about to change the flow</param>
    public void Backup(string name, string by)
    {
        var d = VersionDir(name);
        var at = DateTime.Now;
        WriteAtomic(Path.Combine(d, at.ToString("yyyyMMdd-HHmmss-fff") + "-" + Step.NewId()[..4] + ".json"), JsonSerializer.Serialize(new Saved(by, at, Load(name), LoadElements(name)), Val.Json));
        foreach (var old in Directory.GetFiles(d, "*.json").OrderDescending().Skip(50)) File.Delete(old);
    }
    static Saved? ReadVersion(string file)
    {
        try { return JsonSerializer.Deserialize<Saved>(Read(file), Val.Json) is { Flow.Subflows: not null, Elements: not null } s ? s : null; }
        catch (Exception e) when (e is JsonException or IOException) { return null; }
    }
    public List<Version> Versions(string name) => !Directory.Exists(VersionDir(name)) ? [] :
        [.. Directory.GetFiles(VersionDir(name), "*.json").OrderDescending().Select(f => (f, s: ReadVersion(f))).Where(x => x.s is not null).Select(x => new Version(Path.GetFileNameWithoutExtension(x.f), x.s!.By, x.s.At, x.s.Flow.Subflows.Sum(y => Count(y.Steps))))];
    /// <summary>The current state is kept as well, so going back can be taken back.</summary>
    public void Restore(string name, string id)
    {
        var s = id == Path.GetFileName(id) && File.Exists(Path.Combine(VersionDir(name), id + ".json")) ? ReadVersion(Path.Combine(VersionDir(name), id + ".json")) : null;
        if (s is null) throw new FlowException(L.T("Diese Version gibt es nicht mehr.", "This version no longer exists."));
        try { Backup(name, "@restore"); }
        catch (FlowException)
        {
            // Damaged, so it cannot become a version. The files themselves are kept beside the versions.
            foreach (var f in new[] { "flow.json", "elements.json" }.Where(f => File.Exists(Path.Combine(Dir(name), f)))) File.Copy(Path.Combine(Dir(name), f), Path.Combine(VersionDir(name), $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{f}.defekt"));
        }
        s.Flow.Name = name;
        Save(s.Flow); SaveElements(name, s.Elements);
    }

    public void Rename(string from, string to)
    {
        if (!from.Equals(to, StringComparison.OrdinalIgnoreCase) && Directory.Exists(Dir(to)))
            throw new FlowException(L.T($"„{to}“ gibt es schon.", $"\"{to}\" already exists."));
        if (from.Equals(to, StringComparison.OrdinalIgnoreCase))
        {
            var tmp = Dir(from) + "~" + Step.NewId();
            Directory.Move(Dir(from), tmp);
            Directory.Move(tmp, Dir(to));
        }
        else Directory.Move(Dir(from), Dir(to));
        // The folder counts, so a damaged file does not get in the way.
        try { Save(Load(to)); } catch (FlowException) { }
    }

    /// <summary>While a file is being replaced, Windows refuses to open it for a moment.</summary>
    public static string Read(string path)
    {
        for (var i = 0; ; i++)
            try { return File.ReadAllText(path); }
            catch (Exception e) when (i < 20 && e is (IOException and not (FileNotFoundException or DirectoryNotFoundException)) or UnauthorizedAccessException) { Thread.Sleep(5 + i * 5); }
    }

    /// <summary>Never leaves a half-written file behind when the app or the machine stops.</summary>
    public static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllText(tmp, text);
            // A reader or a virus scanner may hold the file for a moment.
            for (var i = 0; ; i++)
                try { File.Move(tmp, path, true); return; }
                catch (Exception e) when (i < 20 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(10 + i * 5); }
        }
        catch { File.Delete(tmp); throw; }
    }
}
