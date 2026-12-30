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
    public string Kind { get; set; } = "desktop"; // desktop | web
    public string Selector { get; set; } = "";
}

/// <summary>Flows are plain folders: flow.json, elements.json and images next to them.</summary>
public sealed class FlowStore(string root)
{
    public string Root { get; } = root;

    public static string DefaultHome => Environment.GetEnvironmentVariable("ABLAUFPILOT_HOME") is { Length: > 0 } h ? h
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AblaufPilot");

    public static void CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || name != name.Trim() || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new FlowException(L.T($"„{name}“ ist kein gültiger Name. Nicht erlaubt sind \\ / : * ? \" < > |", $"\"{name}\" is not a valid name. Not allowed: \\ / : * ? \" < > |"));
    }

    public string Dir(string name) { CheckName(name); return Path.Combine(Root, name); }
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
            try { var flow = Parse(File.ReadAllText(f)); desc = flow.Description; n = flow.Subflows.Sum(s => Count(s.Steps)); }
            catch (Exception e) when (e is FlowException or IOException) { desc = "⚠ " + e.Message; n = 0; }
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
            if (f.Subflows.Count == 0) f.Subflows.Add(new() { Name = "Main" });
            return f;
        }
        catch (JsonException e) { throw new FlowException(L.T("Die Flow-Datei ist beschädigt: ", "The flow file is damaged: ") + e.Message, e); }
    }

    public Flow Load(string name)
    {
        if (!Exists(name)) throw new FlowException(L.T($"Flow „{name}“ gibt es nicht.", $"Flow \"{name}\" does not exist."));
        var f = Parse(File.ReadAllText(FileOf(name)));
        f.Name = name;
        return f;
    }

    public void Save(Flow flow) => WriteAtomic(FileOf(flow.Name), JsonSerializer.Serialize(flow, Val.Json));

    public List<UiElement> LoadElements(string name)
    {
        var f = Path.Combine(Dir(name), "elements.json");
        return File.Exists(f) ? JsonSerializer.Deserialize<List<UiElement>>(File.ReadAllText(f), Val.Json) ?? [] : [];
    }
    public void SaveElements(string name, List<UiElement> e) => WriteAtomic(Path.Combine(Dir(name), "elements.json"), JsonSerializer.Serialize(e, Val.Json));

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
        var f = Load(to);
        Save(f);
    }

    /// <summary>Never leaves a half-written file behind when the app or the machine stops.</summary>
    public static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, true);
    }
}
