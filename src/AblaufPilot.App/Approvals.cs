using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AblaufPilot.App;

/// <summary>
/// A flow with every flow it can call, exactly as shown to the user. Approved runs use this copy, so nothing can be swapped after the approval,
/// not even while the flow is running.
/// </summary>
public sealed class Frozen : IRunHost
{
    readonly SortedDictionary<string, Flow?> _flows = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, List<UiElement>?> _elements = new(StringComparer.OrdinalIgnoreCase);
    readonly Host _host = new();
    readonly Flow? _changed;
    readonly List<UiElement>? _with;

    public string Name { get; }
    /// <summary>A step works out the name of the called flow only while running, so any flow could be meant.</summary>
    public bool Dynamic { get; private set; }
    public string Hash { get; }

    /// <param name="changed">content that is not saved yet, instead of the stored flow of that name</param>
    /// <param name="elements">the same for its UI elements</param>
    public Frozen(string name, Flow? changed = null, List<UiElement>? elements = null)
    {
        Name = name; _changed = changed; _with = elements;
        Add(name);
        if (Dynamic) foreach (var f in Host.Store.List().Select(x => x.Name).ToList()) Add(f);
        var b = new StringBuilder(name.ToLowerInvariant());
        foreach (var (n, f) in _flows) b.Append('\n').Append(n.ToLowerInvariant()).Append('\n').Append(f is null ? "-" : JsonSerializer.Serialize(f, Paths.Json) + JsonSerializer.Serialize(_elements[n], Paths.Json));
        Hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString())));
    }
    void Add(string name)
    {
        if (_flows.ContainsKey(name)) return;
        Flow? f = null;
        try { f = _changed is not null && name.Equals(_changed.Name, StringComparison.OrdinalIgnoreCase) ? _changed : Host.Store.Load(name); }
        catch (Exception e) when (e is FlowException or IOException) { }
        _flows[name] = f;
        if (f is null) return;
        // Damaged elements are kept in mind as null: only who runs this flow has to know.
        try { _elements[name] = [.. f == _changed && _with is not null ? _with : Host.Store.LoadElements(name)]; }
        catch (Exception e) when (e is FlowException or IOException) { _elements[name] = null; }
        foreach (var s in Steps(f))
            foreach (var p in Host.Actions.Find(s.Action)?.Params ?? [])
                if (p.Type == "flow" && s.Params.GetValueOrDefault(p.Name) is { Length: > 0 } v)
                    if (v.Contains('%')) Dynamic = true; else Add(v.Trim());
    }
    static IEnumerable<Step> Every(List<Step>? l) => l?.Where(s => s.Disabled != true).SelectMany(s => Every(s.Children).Prepend(s)) ?? [];
    static IEnumerable<Step> Steps(Flow f) => f.Subflows.SelectMany(s => Every(s.Steps));

    /// <summary>Whether a change to this flow would change what happens here. True for flows that are called but do not exist yet.</summary>
    public bool Uses(string flow) => Dynamic || _flows.ContainsKey(flow);
    public Flow Flow => LoadFlow(Name);
    public IEnumerable<string> Calls => Dynamic ? [] : _flows.Keys.Where(k => !k.Equals(Name, StringComparison.OrdinalIgnoreCase));

    public sealed record Note(string Action, string Text, bool Risky, string? Flow);
    // What only looks at SAP. Everything else may book or change something there.
    static readonly HashSet<string> SapLooks = ["sap.attach", "sap.newSession", "sap.focus", "sap.get", "sap.table", "sap.status", "sap.if", "sap.wait", "fiori.app", "fiori.get", "fiori.table", "fiori.message", "fiori.wait"];
    static bool Notable(ActionDef a) => a.Risky || Registry.IsSap(a.Id) && !SapLooks.Contains(a.Id) || a.Group is "script" or "cmd" or "http" or "service" || a.Id is "system.run" or "flow.credential" or "excel.macro" or "browser.js" or "system.setEnv";
    /// <summary>Steps the user should look at before saying yes, with what they do.</summary>
    public List<Note> Notes() => [.. from f in Shown from s in Steps(f) let a = Host.Actions.Find(s.Action) where a is not null && Notable(a)
        select new Note(L.T(a.Name.De, a.Name.En), string.Join("\n", a.Params.Where(p => p.Type is not ("enum" or "bool" or "number") && s.Params.GetValueOrDefault(p.Name) is { Length: > 0 }).Select(p => s.Params[p.Name])), a.Risky, f.Name == Name ? null : f.Name)];
    /// <summary>All other steps, counted by action.</summary>
    public List<string> Rest() => [.. from f in Shown from s in Steps(f) let a = Host.Actions.Find(s.Action) where a is not null && !Notable(a) && a.Shape != Shape.Comment
        group a by a.Id into g orderby g.Count() descending select L.T(g.First().Name.De, g.First().Name.En) + (g.Count() > 1 ? " ×" + g.Count() : "")];
    IEnumerable<Flow> Shown => Dynamic ? [Flow] : _flows.Values.OfType<Flow>();

    public Flow LoadFlow(string name) => _flows.GetValueOrDefault(name) ?? throw new FlowException(L.T($"Flow „{name}“ gibt es nicht.", $"Flow \"{name}\" does not exist."));
    public IReadOnlyList<UiElement> LoadElements(string flow) => !_elements.TryGetValue(flow, out var l) ? [] : l ?? throw new FlowException(L.T($"Die Datei elements.json mit den UI-Elementen von „{flow}“ ist beschädigt.", $"The file elements.json with the UI elements of \"{flow}\" is damaged."));
    public string FlowDir(string flow) => _host.FlowDir(flow);
    public (string User, SecretText Password) Credential(string name) => _host.Credential(name);
}

/// <summary>Questions of agents that only the user may answer, and the answers that hold for good.</summary>
public sealed class Approvals
{
    /// <summary>Kind: run | trigger | change | delete | look</summary>
    public sealed record Request(string Id, string Kind, string Agent, string Flow, List<Frozen.Note> Notes, List<string> Rest, IEnumerable<string> Calls, bool Dynamic, Dictionary<string, string> Inputs, Trigger? Trigger, bool CanRemember);
    public sealed record Kept(string Flow, string Hash, string Agent, DateTime At);
    const string FileName = "approvals.json";
    static readonly TimeSpan Patience = TimeSpan.FromMinutes(15);

    readonly Lock _l = new();
    readonly List<(Request R, string Hash, TaskCompletionSource<bool> Answer)> _open = [];
    List<Kept> _kept = [.. Paths.Read<List<Kept?>>(FileName).OfType<Kept>().Where(k => k is { Flow: not null, Hash: not null })];

    /// <summary>The number of open questions changed.</summary>
    public event Action? Changed;
    public List<Request> Open { get { lock (_l) return [.. _open.Select(x => x.R)]; } }
    public List<Kept> All { get { lock (_l) return [.. _kept]; } }

    public static string Key(Frozen f, IEnumerable<KeyValuePair<string, string>> inputs) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(f.Hash + JsonSerializer.Serialize(inputs.OrderBy(i => i.Key, StringComparer.OrdinalIgnoreCase).Select(i => new[] { i.Key.ToLowerInvariant(), i.Value })))));
    public bool Remembered(string key) { lock (_l) return _kept.Any(k => k.Hash == key); }
    public void Forget(string hash) { lock (_l) { _kept.RemoveAll(k => k.Hash == hash); Paths.Write(FileName, _kept); } }

    /// <summary>True when the user agrees. Cancelled when the agent leaves; no answer counts as no.</summary>
    public async Task<bool> Ask(Request r, string key, CancellationToken ct)
    {
        var a = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_l)
        {
            if (_open.Count >= 5) throw new FlowException("Several questions are already waiting for the user. Wait until they are answered.");
            _open.Add((r, key, a));
        }
        Changed?.Invoke();
        try { return await a.Task.WaitAsync(Patience, ct); }
        catch (TimeoutException) { return false; }
        finally
        {
            bool still;
            lock (_l) still = _open.RemoveAll(x => x.R.Id == r.Id) > 0;
            if (still) Changed?.Invoke();
        }
    }
    /// <param name="answer">once | always | no</param>
    public void Answer(string id, string answer)
    {
        lock (_l)
        {
            var i = _open.FindIndex(x => x.R.Id == id);
            if (i < 0) return;
            var (r, key, a) = _open[i];
            _open.RemoveAt(i);
            if (answer == "always" && r.CanRemember)
            {
                _kept.RemoveAll(k => k.Hash == key);
                _kept.Insert(0, new(r.Flow, key, r.Agent, DateTime.Now));
                if (_kept.Count > 200) _kept.RemoveRange(200, _kept.Count - 200);
                Paths.Write(FileName, _kept);
            }
            a.TrySetResult(answer is "once" or "always");
        }
        Changed?.Invoke();
    }
}
