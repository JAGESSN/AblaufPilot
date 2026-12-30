[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AblaufPilot.Tests;

/// <summary>Builds and runs small flows in a temporary folder.</summary>
public sealed class Lab : IRunHost, IDisposable
{
    public static readonly Registry Reg = Catalog.Create();
    public string Dir { get; } = Directory.CreateTempSubdirectory("ablaufpilot-test-").FullName;
    public List<RunEvent> Events { get; } = [];
    public Dictionary<string, Flow> Flows { get; } = [];
    public List<UiElement> Elements { get; } = [];
    public Dictionary<string, object?> Vars { get; private set; } = [];

    public Lab() => L.Lang = "de";
    public Flow LoadFlow(string name) => Flows[name];
    public IReadOnlyList<UiElement> LoadElements(string flow) => Elements;
    public string FlowDir(string flow) => Dir;
    public (string, SecretText) Credential(string name) => ("user", new SecretText("geheim"));
    public string At(string f) => Path.Combine(Dir, f);

    /// <summary>S("text.pad", "text=5", "length=3"): parameters as name=value.</summary>
    public static Step S(string action, params string[] p)
    {
        var def = Reg.Find(action);
        Assert.True(def is not null, "unknown action " + action);
        var s = new Step { Action = action };
        foreach (var x in p)
        {
            var i = x.IndexOf('=');
            Assert.True(def!.Params.Any(d => d.Name == x[..i]), action + " has no parameter " + x[..i]);
            s.Params[x[..i]] = x[(i + 1)..];
        }
        return s;
    }
    public static Flow F(params Step[] steps) => new() { Name = "Test", Subflows = [new() { Name = "Main", Steps = [.. steps] }] };

    public async Task<RunResult> Try(Flow f, RunOptions? o = null, CancellationToken ct = default, DebugGate? gate = null)
    {
        var r = new Runner(Reg, f, this, o ?? new()) { Gate = gate ?? new() };
        r.Event += e => { lock (Events) Events.Add(e); };
        var res = await r.RunAsync(ct);
        Vars = r.Snapshot();
        return res;
    }
    public Task<RunResult> Try(params Step[] steps) => Try(F(steps));
    public async Task Ok(params Step[] steps) { var r = await Try(steps); Assert.True(r.Ok, r.Error); }
    public async Task<string> Fails(params Step[] steps) { var r = await Try(steps); Assert.False(r.Ok); return r.Error!; }
    public string this[string v] => Val.ToText(Vars[v]);
    public void Dispose() { try { Directory.Delete(Dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
}

static class StepExt
{
    public static Step With(this Step s, params Step[] kids) { s.Children = [.. kids]; return s; }
    public static Step Err(this Step s, string mode, string? target = null, int retries = 0) { s.OnError = new() { Mode = mode, Target = target, Retries = retries, RetryDelay = 0 }; return s; }
    public static Step To(this Step s, string output, string variable) { (s.Outputs ??= [])[output] = variable; return s; }
}
