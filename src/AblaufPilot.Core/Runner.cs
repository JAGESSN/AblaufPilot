using System.Runtime.InteropServices;
using System.Text;

namespace AblaufPilot.Core;

/// <summary>What the engine needs from its surroundings.</summary>
public interface IRunHost
{
    Flow LoadFlow(string name);
    IReadOnlyList<UiElement> LoadElements(string flow);
    string FlowDir(string flow);
    (string User, SecretText Password) Credential(string name);
}

public enum RunEventKind { Step, StepDone, Paused, Resumed, Log, Variable, Finished }
public sealed record RunEvent(RunEventKind Kind, string? StepId = null, string? Text = null, string Level = "info", object? Value = null, double Ms = 0, string? Subflow = null);

public sealed class RunOptions
{
    public HashSet<string> Breakpoints { get; init; } = [];
    public string? StartAt { get; init; }
    public string? StartSubflow { get; init; }
    public bool Step { get; init; }
    public int StepDelayMs { get; init; }
    public Dictionary<string, object?> Inputs { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record RunResult(bool Ok, bool Cancelled, string? Error, string? ErrorStep, Dictionary<string, object?> Outputs, TimeSpan Duration);

/// <summary>Pause, resume and single-step; shared between a flow and the flows it calls.</summary>
public sealed class DebugGate
{
    readonly Lock _l = new();
    TaskCompletionSource? _wait;
    bool _pauseNext, _step, _later; // _step: the next pause comes from a single step, _later: it waits until a called flow has ended
    public bool IsPaused { get { lock (_l) return _wait is not null; } }
    public void Pause() { lock (_l) { _pauseNext = true; _step = false; } }
    public void Resume() => Release(false);
    public void StepOnce() => Release(true);
    void Release(bool pauseNext) { TaskCompletionSource? w; lock (_l) { _pauseNext = _step = pauseNext; _later &= pauseNext; w = _wait; _wait = null; } w?.TrySetResult(); }
    /// <summary>A single step goes over a called flow. A pause the user asked for stops inside it.</summary>
    internal bool StepOver() { lock (_l) { if (!_pauseNext || !_step) return false; _pauseNext = false; return _later = true; } }
    internal void StepOverDone() { lock (_l) { if (!_later) return; _later = false; _pauseNext = _step = true; } }
    internal Task? Enter(bool breakpoint)
    {
        lock (_l)
        {
            if (!_pauseNext && !breakpoint) return null;
            _pauseNext = false;
            _wait = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return _wait.Task;
        }
    }
}

public sealed class Runner(Registry registry, Flow flow, IRunHost host, RunOptions options)
{
    enum Sig { None, Break, Continue, ExitSubflow, Stop, Goto }

    readonly Lock _varLock = new();
    readonly Dictionary<string, object?> _vars = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _sensitive = new(flow.Variables.Where(v => v.Sensitive).Select(v => v.Name.Trim().Trim('%')), StringComparer.OrdinalIgnoreCase);
    readonly List<IAsyncDisposable> _resources = [];
    IReadOnlyList<UiElement>? _elements;
    string? _label, _shown; // _shown: the label as a message may quote it
    string? _from; // the step that jumped there
    string? _stopError;
    int _depth;
    Exception? _reported; // the error LastErrorStep belongs to
    (string Id, string Subflow) _at; // the step that runs now
    CancellationToken _ct;

    public event Action<RunEvent>? Event;
    public DebugGate Gate { get; init; } = new();
    public int FlowDepth { get; init; }
    public Flow Flow => flow;
    public IRunHost Host => host;
    public Registry Registry => registry;
    public CancellationToken Ct => _ct;
    public string? LastError { get; private set; }
    public string? LastErrorStep { get; private set; }

    internal void Emit(RunEvent e) => Event?.Invoke(e);

    public bool TryGet(string name, out object? v) { lock (_varLock) return _vars.TryGetValue(name, out v); }
    public void Set(string name, object? v)
    {
        name = name.Trim().Trim('%');
        if (name.Length == 0) return;
        v = _sensitive.Contains(name) ? Val.SealAll(v) : Val.Norm(v);
        lock (_varLock) _vars[name] = v;
        Emit(new(RunEventKind.Variable, Text: name, Value: v));
    }
    public Dictionary<string, object?> Snapshot() { lock (_varLock) return new(_vars, StringComparer.OrdinalIgnoreCase); }
    public object? Eval(string? template) => Expr.Eval(template, TryGet);
    /// <summary>Released when the run ends, however it ends.</summary>
    public void Own(IAsyncDisposable r) { lock (_resources) _resources.Add(r); }

    public UiElement Element(string nameOrSelector)
    {
        _elements ??= host.LoadElements(flow.Name);
        return _elements.FirstOrDefault(e => e.Name.Equals(nameOrSelector, StringComparison.OrdinalIgnoreCase))
            ?? new UiElement { Name = nameOrSelector, Selector = nameOrSelector, Kind = "raw" };
    }

    public async Task<RunResult> RunAsync(CancellationToken ct)
    {
        _ct = ct;
        var t0 = DateTime.UtcNow;
        string? error = null;
        var cancelled = false;
        try
        {
            foreach (var v in flow.Variables)
            {
                var val = options.Inputs.TryGetValue(v.Name, out var given) || options.Inputs.TryGetValue(v.Name.Trim().Trim('%'), out given)
                    || options.Inputs.Keys.FirstOrDefault(k => k.Trim('%').Equals(v.Name.Trim().Trim('%'), StringComparison.OrdinalIgnoreCase)) is { } like && options.Inputs.TryGetValue(like, out given) ? Val.Copy(Val.Norm(given)) : v.Default;
                if (val is string t) val = Val.Literal(t);
                Set(v.Name, v.Sensitive && val is not (List<object?> or Obj or Table or TableRow) && Val.Seal(val) is not SecretText ? new SecretText(Val.Raw(val)) : val);
            }
            if (options.Step) Gate.Pause();
            var sub = options.StartSubflow is { } s ? FindSub(s) : flow.Main;
            var sig = await RunList(sub.Steps, sub, options.StartAt is { } id ? PathTo(sub.Steps, id) ?? throw new FlowException(L.T("Die Aktion, ab der gestartet werden soll, gibt es nicht mehr.", "The action to start from no longer exists.")) : null);
            if (sig == Sig.Goto) throw Lost(L.T($"Sprungmarke „{_shown}“ wurde nicht gefunden.", $"Label \"{_shown}\" was not found."));
            error = _stopError;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { cancelled = true; }
        catch (Exception e) { error = Describe(e); }
        finally
        {
            foreach (var r in Enumerable.Reverse(_resources))
                try { await r.DisposeAsync(); } catch (Exception e) { Emit(new(RunEventKind.Log, Text: Describe(e), Level: "warn")); }
        }
        var outs = flow.Variables.Where(v => v.Direction != "in").DistinctBy(v => v.Name).ToDictionary(v => v.Name, v => TryGet(v.Name.Trim().Trim('%'), out var x) ? x : null);
        var res = new RunResult(error is null && !cancelled, cancelled, error, error is null ? null : LastErrorStep, outs, DateTime.UtcNow - t0);
        Emit(new(RunEventKind.Finished, StepId: res.ErrorStep, Text: error, Level: error is null ? "info" : "error", Ms: res.Duration.TotalMilliseconds));
        return res;
    }

    /// <summary>The usual errors of Windows about files, in the user's language. Null for any other. path: for those that do not say which file they mean.</summary>
    public static string? FileError(Exception e, string? path = null)
    {
        path ??= (e as System.IO.FileNotFoundException)?.FileName ?? (System.Text.RegularExpressions.Regex.Match(e.Message, "'(.+)'") is { Success: true } m ? m.Groups[1].Value : "");
        var p = path.Length > 0 ? ": " + path : "";
        return e switch
        {
            System.IO.FileNotFoundException => L.T("Datei nicht gefunden", "File not found") + p,
            System.IO.DirectoryNotFoundException => L.T("Pfad nicht gefunden", "Path not found") + p,
            UnauthorizedAccessException => L.T("Kein Zugriff. Ist das schreibgeschützt, oder fehlt dir das Recht dazu?", "No access. Is this write-protected, or do you lack the permission?") + (p.Length > 0 ? " " + path : ""),
            System.IO.IOException => (uint)e.HResult switch
            {
                0x80070020 or 0x80070021 => L.T("Von einem anderen Programm geöffnet", "Opened by another program") + p,
                0x80070027 or 0x80070070 => L.T("Der Datenträger ist voll", "The disk is full") + p,
                0x8007007B => L.T("Dieser Name ist in Windows nicht erlaubt", "Windows does not allow this name") + p,
                0x80070050 or 0x800700B7 => L.T("Gibt es schon", "Already exists") + p,
                _ => null,
            },
            _ => null,
        };
    }

    public static string Describe(Exception e) => e switch
    {
        FlowException => e.Message,
        AggregateException { InnerException: { } i } => Describe(i),
        // .NET speaks English only. The pattern stands between the first quote and the position.
        System.Text.RegularExpressions.RegexParseException when e.Message.IndexOf('\'') is var a and >= 0 && e.Message.LastIndexOf("' at offset", StringComparison.Ordinal) is var z && z > a => L.T($"Das Muster „{e.Message[(a + 1)..z]}“ ist kein gültiger regulärer Ausdruck.", $"The pattern \"{e.Message[(a + 1)..z]}\" is not a valid regular expression."),
        System.Text.RegularExpressions.RegexMatchTimeoutException => L.T("Das Muster braucht für diesen Text zu lange.", "The pattern takes too long for this text."),
        TimeoutException => L.T("Zeitüberschreitung: ", "Timed out: ") + e.Message,
        _ when e.GetType().Name == "ElementNotAvailableException" => L.T("Das UI-Element ist nicht mehr vorhanden.", "The UI element no longer exists."),
        _ when FileError(e) is { } t => t,
        // Windows sometimes reports an error without any text.
        _ => e.Message.Length > 0 ? e.Message : $"{e.GetType().Name} 0x{e.HResult:X8}",
    };

    Subflow FindSub(string name, string? shown = null) => flow.Subflows.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? throw new FlowException(L.T($"Subflow „{shown ?? name}“ gibt es nicht.", $"Subflow \"{shown ?? name}\" does not exist."));

    static List<int>? PathTo(List<Step> steps, string id)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].Id == id) return [i];
            if (steps[i].Children is { } c && PathTo(c, id) is { } p) { p.Insert(0, i); return p; }
        }
        return null;
    }

    async Task<Sig> RunSubflow(string name, string? shown = null)
    {
        if (_depth >= 200) throw new FlowException(L.T("Subflows rufen sich endlos gegenseitig auf.", "Subflows call each other endlessly."));
        _depth++;
        // Every level of blocks takes a piece of the stack. Going on elsewhere begins a fresh one; an overflow would end the program.
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack()) await Task.Yield();
        Sig sig;
        try { var sub = FindSub(name, shown); sig = await RunList(sub.Steps, sub, null); }
        finally { _depth--; }
        if (sig == Sig.Goto) throw Lost(L.T($"Sprungmarke „{_shown}“ gibt es in „{shown ?? name}“ nicht.", $"Label \"{_shown}\" does not exist in \"{shown ?? name}\"."));
        return sig == Sig.Stop ? Sig.Stop : Sig.None;
    }

    async Task<Sig> RunList(List<Step> steps, Subflow sub, List<int>? start)
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack()) await Task.Yield(); // as in RunSubflow
        var i = 0;
        bool? chain = null; // result of the preceding If chain, null when there is none
        if (start is { Count: > 0 })
        {
            i = start[0];
            if (start.Count > 1 && steps[i].Children is { } inner)
            {
                var def = registry.Find(steps[i].Action);
                var sig = def?.Shape switch
                {
                    Shape.Switch => await StartCase(inner[start[1]], sub, start[2..]),
                    Shape.OnError => await RunGuarded(new Ctx(this, steps[i], def), inner, sub, start[1..]),
                    _ => await RunList(inner, sub, start[1..]),
                };
                if (sig == Sig.Goto && FindLabel(steps) is var at and >= 0) i = at;
                else if (sig is Sig.Break or Sig.Continue && def?.Shape == Shape.Loop) i++;
                else if (sig != Sig.None) return sig;
                else i++;
                chain = true; // skip Else branches that belong to the block we started in
            }
            else chain = false; // starting right at an Else means that branch is wanted
        }
        for (; i < steps.Count; i++)
        {
            var s = steps[i];
            if (s.Disabled == true)
            {
                // Its branches are off with it. Otherwise they would belong to an If further up.
                if (registry.Find(s.Action)?.Shape == Shape.If) chain = true;
                continue;
            }
            var def = registry.Find(s.Action) ?? throw Fail(s, L.T($"Unbekannte Aktion „{s.Action}“.", $"Unknown action \"{s.Action}\"."));
            if (def.Shape == Shape.Comment) continue;
            if (def.Shape is Shape.Else or Shape.ElseIf)
            {
                if (chain is null) throw Fail(s, L.T("„Sonst“ ohne passendes „Wenn“ davor.", "\"Else\" without a matching \"If\" before it."));
                if (chain == true) continue;
            }
            else chain = null;

            var sig = await RunStep(s, def, sub, v => chain = v);
            if (sig == Sig.Goto)
            {
                var at = FindLabel(steps);
                if (at < 0) return sig;
                i = at;
                chain = null;
            }
            else if (sig != Sig.None) return sig;
        }
        return Sig.None;
    }

    int FindLabel(List<Step> steps) => steps.FindIndex(x => x.Disabled != true && registry.Find(x.Action)?.Shape == Shape.Label
        && x.Params.GetValueOrDefault("name", "") is var n && (n.Equals(_label, StringComparison.OrdinalIgnoreCase) || n.Replace("%%", "%").Equals(_label, StringComparison.OrdinalIgnoreCase)));

    FlowException Fail(Step s, string msg) { LastError = msg; LastErrorStep = s.Id; var e = new FlowException(msg); _reported = e; return e; }

    FlowException Lost(string msg) { LastError = msg; LastErrorStep = _from; var e = new FlowException(msg); _reported = e; return e; }

    async Task Halt(Step s, Subflow sub)
    {
        if (Gate.Enter(options.Breakpoints.Contains(s.Id)) is not { } wait) return;
        Emit(new(RunEventKind.Paused, s.Id, Subflow: sub.Name));
        await wait.WaitAsync(_ct);
        Emit(new(RunEventKind.Resumed, s.Id));
    }

    async Task<Sig> RunStep(Step s, ActionDef def, Subflow sub, Action<bool> setChain, bool inSwitch = false)
    {
        _ct.ThrowIfCancellationRequested();
        await Halt(s, sub);
        _at = (s.Id, sub.Name);
        Emit(new(RunEventKind.Step, s.Id, Subflow: sub.Name));
        if (options.StepDelayMs > 0) await Task.Delay(options.StepDelayMs, _ct);

        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var sig = await Execute(s, def, sub, setChain, inSwitch);
                Emit(new(RunEventKind.StepDone, s.Id, Ms: System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds));
                return sig;
            }
            catch (OperationCanceledException) when (_ct.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                // The error of a block or a subflow was already reported by the step inside it.
                var nested = (def.Shape is not Shape.Step || s.Action == "flow.runSubflow") && ReferenceEquals(e, _reported);
                if (!nested) { LastError = Describe(e); LastErrorStep = s.Id; _reported = e; }
                var p = s.OnError;
                if (p is not null && attempt < p.Retries)
                {
                    Emit(new(RunEventKind.Log, s.Id, L.T($"Versuch {attempt + 1} fehlgeschlagen: {LastError}", $"Attempt {attempt + 1} failed: {LastError}"), "warn"));
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(p.RetryDelay, 0, 4_000_000)), _ct);
                    continue;
                }
                Emit(new(RunEventKind.StepDone, s.Id, LastError, "error"));
                if (def.Shape is Shape.If or Shape.ElseIf or Shape.Else) setChain(true); // undecided, so no other branch runs either
                switch (p?.Mode)
                {
                    case "continue": Emit(new(RunEventKind.Log, s.Id, L.T("Fehler übergangen: ", "Error ignored: ") + LastError, "warn")); return Sig.None;
                    case "goto": Emit(new(RunEventKind.Log, s.Id, LastError, "warn")); _label = _shown = p.Target; _from = s.Id; return Sig.Goto;
                    case "subflow": Emit(new(RunEventKind.Log, s.Id, LastError, "warn")); return await RunSubflow(p.Target ?? "");
                }
                throw;
            }
        }
    }

    async Task<Sig> Execute(Step s, ActionDef def, Subflow sub, Action<bool> setChain, bool inSwitch)
    {
        var c = new Ctx(this, s, def);
        var kids = s.Children ?? [];
        switch (def.Shape)
        {
            case Shape.If:
            case Shape.ElseIf:
                if (!await c.Masked(() => def.Condition!(c))) { setChain(false); return Sig.None; }
                setChain(true);
                return await RunList(kids, sub, null);
            case Shape.Else: setChain(true); return await RunList(kids, sub, null);
            case Shape.Region: return await RunList(kids, sub, null);
            case Shape.Label: return Sig.None;
            case Shape.Switch: return await RunSwitch(c, kids, sub);
            case Shape.Loop: return await RunLoop(c, kids, sub);
            case Shape.OnError: return await RunGuarded(c, kids, sub);
            case Shape.Case or Shape.Default when inSwitch: return await RunList(kids, sub, null);
            case Shape.Case or Shape.Default: throw new FlowException(L.T("Diese Aktion gehört in eine Fallunterscheidung.", "This action belongs inside a switch."));
        }
        switch (s.Action)
        {
            case "loop.exit": return Sig.Break;
            case "loop.next": return Sig.Continue;
            case "flow.exitSubflow": return Sig.ExitSubflow;
            case "flow.goto": _label = c.Text("label"); _shown = c.Show("label"); _from = s.Id; return Sig.Goto;
            case "flow.runSubflow": return await RunSubflow(c.Text("subflow"), c.Show("subflow"));
            case "flow.stop":
                if (c.Text("result") == "error") { _stopError = c.Show("message") is { Length: > 0 } m ? m : L.T("Vom Flow beendet.", "Stopped by the flow."); LastErrorStep = s.Id; }
                return Sig.Stop;
        }
        await c.Masked(async () => { await def.Run!(c); return true; });
        return Sig.None;
    }

    async Task<Sig> RunSwitch(Ctx c, List<Step> kids, Subflow sub)
    {
        var value = c.Value("value");
        Step? fallback = null;
        foreach (var k in kids.Where(k => k.Disabled != true))
        {
            var d = registry.Find(k.Action);
            if (d?.Shape == Shape.Default) { fallback ??= k; continue; }
            if (d?.Shape != Shape.Case) continue;
            var kc = new Ctx(this, k, d);
            if (await kc.Masked(() => Task.FromResult(Conditions.Test(value, kc.Text("op"), kc.Value("value"), kc.Bool("ignoreCase"))))) return await RunCase(k, sub);
        }
        return fallback is null ? Sig.None : await RunCase(fallback, sub);
    }

    Task<Sig> RunCase(Step k, Subflow sub) => RunStep(k, registry.Find(k.Action)!, sub, _ => { }, inSwitch: true);

    /// <summary>Starts at a case or inside it. The cases beside it stay out, as in a normal run.</summary>
    async Task<Sig> StartCase(Step k, Subflow sub, List<int> start)
    {
        if (start.Count > 0) return await RunList(k.Children ?? [], sub, start);
        return k.Disabled != true && registry.Find(k.Action)?.Shape is Shape.Case or Shape.Default ? await RunCase(k, sub) : Sig.None;
    }

    async Task<Sig> RunLoop(Ctx c, List<Step> kids, Subflow sub)
    {
        async Task<Sig> Body() { _ct.ThrowIfCancellationRequested(); return await RunList(kids, sub, null); }
        switch (c.Step.Action)
        {
            case "loop.count":
                double from = c.Num("from"), to = c.Num("to"), step = c.Num("step");
                if (step == 0) throw new FlowException(L.T("Die Schrittweite darf nicht 0 sein.", "The increment must not be 0."));
                for (long n = 0; ; n++)
                {
                    var i = Math.Round(from + n * step, 10);
                    if (step > 0 ? i > to : i < to) return Sig.None;
                    c.Out("LoopIndex", i);
                    var sig = await Body();
                    if (sig == Sig.Break) return Sig.None;
                    if (sig is not (Sig.None or Sig.Continue)) return sig;
                }
            case "loop.foreach":
                foreach (var item in Val.ToList(c.Value("list")).ToArray())
                {
                    c.Out("CurrentItem", item);
                    var sig = await Body();
                    if (sig == Sig.Break) return Sig.None;
                    if (sig is not (Sig.None or Sig.Continue)) return sig;
                }
                return Sig.None;
            default:
                while (await c.Masked(() => Task.FromResult(Conditions.Test(c))))
                {
                    var sig = await Body();
                    if (sig == Sig.Break) return Sig.None;
                    if (sig is not (Sig.None or Sig.Continue)) return sig;
                    if (kids.All(k => k.Disabled == true || registry.Find(k.Action)?.Shape == Shape.Comment)) await Task.Delay(10, _ct);
                }
                return Sig.None;
        }
    }

    async Task<Sig> RunGuarded(Ctx c, List<Step> kids, Subflow sub, List<int>? start = null)
    {
        var retries = c.Int("retries");
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var sig = await RunList(kids, sub, attempt == 0 ? start : null); // a retry runs the whole block
                c.Out("ErrorMessage", ""); // else the message of an earlier attempt would look like a failure
                return sig;
            }
            catch (OperationCanceledException) when (_ct.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                var msg = Describe(e);
                c.Out("ErrorMessage", msg);
                Emit(new(RunEventKind.Log, LastErrorStep, L.T("Im Block abgefangen: ", "Caught by block: ") + msg, "warn"));
                if (attempt < retries) { await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(c.Num("delay"), 0, 4_000_000)), _ct); continue; }
                switch (c.Text("then"))
                {
                    case "continue": return Sig.None;
                    case "goto": _label = c.Text("target"); _shown = c.Show("target"); _from = c.Step.Id; return Sig.Goto;
                    case "subflow": return await RunSubflow(c.Text("target"), c.Show("target"));
                    default: throw;
                }
            }
        }
    }

    public async Task<RunResult> RunChild(string name, Dictionary<string, object?> inputs, string? shown = null)
    {
        if (FlowDepth >= 20) throw new FlowException(L.T("Flows rufen sich endlos gegenseitig auf.", "Flows call each other endlessly."));
        var called = host.LoadFlow(name);
        foreach (var k in inputs.Keys.Where(k => !called.Variables.Any(v => v.Name.Trim().Trim('%').Equals(k.Trim('%'), StringComparison.OrdinalIgnoreCase))))
            Emit(new(RunEventKind.Log, _at.Id, L.T($"Der Flow „{shown ?? name}“ hat keine Eingabe „{k}“, der Wert wird nicht benutzt.", $"The flow \"{shown ?? name}\" has no input \"{k}\", the value is not used."), "warn"));
        var child = new Runner(registry, called, host, new() { Inputs = inputs, StepDelayMs = options.StepDelayMs }) { FlowDepth = FlowDepth + 1, Gate = Gate };
        child.Event += e =>
        {
            if (e.Kind == RunEventKind.Log) Emit(e with { StepId = null, Text = $"[{shown ?? name}] {e.Text}" });
            // The called flow is not on screen, the step that calls it is.
            else if (e.Kind is RunEventKind.Paused or RunEventKind.Resumed) Emit(e with { StepId = _at.Id, Subflow = _at.Subflow });
        };
        var over = Gate.StepOver();
        try { return await child.RunAsync(_ct); }
        finally { if (over) Gate.StepOverDone(); }
    }
}

/// <summary>Everything an action needs: evaluated parameters, outputs, log and cancellation.</summary>
public sealed class Ctx(Runner runner, Step step, ActionDef def)
{
    public Runner Runner => runner;
    public Step Step => step;
    public CancellationToken Ct => runner.Ct;
    readonly Dictionary<string, List<(int At, int Length)>?> _secrets = []; // what was secret in the parameters; null: all of it, else only these places

    static string Json(string s) => Val.ToJson(s)[1..^1]; // JSON writes quotes differently
    /// <summary>What Path makes of a text, e.g. without the dot at the end.</summary>
    static string InPath(string s)
    {
        try { s = Environment.ExpandEnvironmentVariables(s.Trim().Trim('"')); return System.IO.Path.IsPathFullyQualified(s) ? System.IO.Path.GetFullPath(s) : System.IO.Path.GetFullPath(s.TrimStart('\\', '/'), @"C:\")[3..].Trim('\\'); }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { return ""; }
    }
    /// <summary>The text with all kinds of slashes alike and the signs of an address decoded, and where each character came from.</summary>
    static (string Text, int[] At) Flat(string t, bool decode)
    {
        var res = new StringBuilder(); var at = new List<int>();
        void Add(char ch, int i) { if (ch == '\\') ch = '/'; if (ch == '/' && res.Length > 0 && res[^1] == '/') return; res.Append(ch); at.Add(i); }
        for (var i = 0; i < t.Length; i++)
        {
            var bytes = new List<byte>(); var j = i;
            for (; decode && j + 2 < t.Length && t[j] == '%' && char.IsAsciiHexDigit(t[j + 1]) && char.IsAsciiHexDigit(t[j + 2]); j += 3) bytes.Add(Convert.ToByte(t.Substring(j + 1, 2), 16));
            if (bytes.Count == 0) { Add(t[i], i); continue; }
            for (int k = 0, n; k < bytes.Count; k += n) { Rune.DecodeFromUtf8(CollectionsMarshal.AsSpan(bytes)[k..], out var r, out n); foreach (var ch in r.ToString()) Add(ch, i + 3 * k); }
            i = j - 1;
        }
        at.Add(t.Length); return (res.ToString(), [.. at]);
    }
    void Note(object? v, List<(int At, int Length)>? hidden = null)
    {
        foreach (var x in Val.Parts(v)) Note(x);
        if (v is not SecretText s) return;
        var own = s.Reveal();
        foreach (var x in s.From.Concat(hidden is null ? [own] : [])) foreach (var (at, n) in Lines(x)) { var l = x.Substring(at, n); _secrets[l] = null; _secrets[Json(l)] = null; if (InPath(l) is { Length: > 0 } p) _secrets[p] = null; }
        if (hidden is not null)
            foreach (var (at, n) in Lines(own))
            {
                var l = own.Substring(at, n);
                var here = hidden.Select(h => (From: Math.Clamp(h.At - at, 0, n), To: Math.Clamp(h.At + h.Length - at, 0, n))).Where(h => h.To > h.From).ToList();
                Partly(l, here.Select(h => (h.From, h.To - h.From)));
                Partly(Json(l), here.Select(h => (Json(l[..h.From]).Length, Json(l[..h.To]).Length - Json(l[..h.From]).Length)));
            }
        if (s.Value is DateTime) _secrets[Val.ToJson(s.Value)[1..^1]] = null;
        void Partly(string t, IEnumerable<(int, int)> where) { if (!_secrets.TryGetValue(t, out var l)) _secrets[t] = [.. where]; else l?.AddRange(where.Except(l).ToList()); }
        // The whole text, and each line long enough not to appear by chance.
        static IEnumerable<(int At, int Length)> Lines(string x)
        {
            for (int at = 0, end; x.Contains('\n') && at < x.Length; at = end + 1)
            {
                end = x.IndexOf('\n', at) is var i and >= 0 ? i : x.Length;
                var l = x[at..end];
                if (l.Trim().Length > 3) yield return (at + l.Length - l.TrimStart().Length, l.Trim().Length);
            }
            yield return (0, x.Length);
        }
    }
    /// <summary>Short secrets only count as whole words, else every "1" in a message would turn into dots.</summary>
    string Mask(string t)
    {
        if (_secrets.Count == 0) return t;
        var hide = new bool[t.Length];
        foreach (var (s, parts) in _secrets) Cover(t, s, parts, null);
        // Windows writes a path its own way, and an address is encoded. A text this long is content, not a message.
        if (t.Length < 1_000_000 && t.AsSpan().IndexOfAny('/', '\\', '%') >= 0 && Flat(t, true) is var (flat, from)) foreach (var (s, parts) in _secrets) if (parts is null) Cover(flat, Flat(s, false).Text, null, from);
        void Cover(string t, string s, List<(int At, int Length)>? parts, int[]? from)
        {
            if (string.IsNullOrWhiteSpace(s) || s == "/") return;
            for (int i = t.IndexOf(s, StringComparison.Ordinal), done = 0; i >= 0; i = i + 1 < t.Length ? t.IndexOf(s, i + 1, StringComparison.Ordinal) : -1)
            {
                var end = i + s.Length;
                if (s.Length <= 3 && (i > 0 && char.IsLetterOrDigit(t[i - 1]) || end < t.Length && char.IsLetterOrDigit(t[end]))) continue;
                if (from is not null) Array.Fill(hide, true, from[i], from[end] - from[i]);
                else if (parts is null) { done = Math.Max(done, i); Array.Fill(hide, true, done, end - done); done = end; }
                else foreach (var (at, n) in parts) Array.Fill(hide, true, i + at, n);
            }
        }
        var res = new StringBuilder();
        for (var i = 0; i < t.Length; i++) if (!hide[i]) res.Append(t[i]); else if (i == 0 || !hide[i - 1]) res.Append("••••••");
        return res.ToString();
    }
    /// <summary>Messages of actions and of Windows may quote a parameter. A secret one must not show up.</summary>
    internal async Task<T> Masked<T>(Func<Task<T>> run)
    {
        try { return await run(); }
        catch (Exception e) when (e is not OperationCanceledException && Mask(Runner.Describe(e)) is var m && m != Runner.Describe(e)) { throw new FlowException(m); }
    }

    // Here an empty value makes sense. Only a field that was left empty is a mistake.
    static readonly HashSet<string> MayBeEmpty = ["if.switch.value", "loop.foreach.list", "flow.log.text", "json.write.value", "list.merge.first", "list.merge.second", "list.common.first", "list.common.second", "list.subtract.first", "list.subtract.second", "text.join.list", "dialog.message.text", "keys.send.keys", "crypto.encrypt.text"];

    public string Template(string p) => step.Params.TryGetValue(p, out var t) ? t : def.Params.FirstOrDefault(x => x.Name == p)?.Default ?? "";
    public object? Value(string p)
    {
        var v = Expr.Eval(Template(p), runner.TryGet, out var hidden);
        Note(v, hidden);
        var d = def.Params.FirstOrDefault(x => x.Name == p);
        if (d is { Required: true } && v is null or "" && ActionDef.IsActive(d, Template) && !(Template(p).Length > 0 && (MayBeEmpty.Contains(def.Id + "." + p) || def.Group == "text" && p == "text")))
            throw new FlowException(L.T($"„{d.Label.De}“ fehlt.", $"\"{d.Label.En}\" is missing."));
        return v;
    }
    string Lbl(string p) => def.Params.FirstOrDefault(x => x.Name == p) is { } d ? L.T(d.Label.De, d.Label.En) + ": " : "";
    public string Text(string p) => Val.Raw(Value(p));
    /// <summary>The text as people may see it, with its secrets covered.</summary>
    public string Show(string p)
    {
        var v = Value(p);
        return v is not SecretText s ? Val.ToText(v) : s.Reveal() is var t && t.Trim().Length > 0 && _secrets.GetValueOrDefault(t) is not null ? Mask(t) : s.ToString();
    }
    public double Num(string p) => Val.ToNum(Value(p), Lbl(p));
    public int Int(string p)
    {
        var d = Num(p);
        return d is >= int.MinValue and <= int.MaxValue ? (int)d : throw new FlowException(Lbl(p) + L.T("Die Zahl ist zu groß.", "The number is too large."));
    }
    public double? NumOr(string p) => Value(p) is null or "" ? null : Num(p);
    public bool Bool(string p) => Val.ToBool(Value(p));
    public DateTime Date(string p) => Val.ToDate(Value(p));
    public List<object?> List(string p) => Val.ToList(Value(p));
    public Table Table(string p) => Val.ToTable(Value(p));
    public Encoding Enc(string p = "encoding") => Text(p) switch
    {
        "utf8bom" => new UTF8Encoding(true), "utf16" => Encoding.Unicode, "ansi" => Encoding.GetEncoding(1252), "ascii" => Encoding.ASCII, _ => new UTF8Encoding(false),
    };
    /// <summary>Relative paths belong to the flow's folder, not to the program's.</summary>
    public string Path(string p)
    {
        var s = Environment.ExpandEnvironmentVariables(Text(p).Trim().Trim('"'));
        if (s.Length == 0) throw new FlowException(Lbl(p) + L.T("Der Pfad fehlt.", "The path is missing."));
        return System.IO.Path.GetFullPath(s, runner.Host.FlowDir(runner.Flow.Name));
    }
    /// <summary>A file that is about to be written; its folder is created when missing.</summary>
    public string Target(string p)
    {
        var f = Path(p);
        if (System.IO.Path.GetDirectoryName(f) is { } d) Directory.CreateDirectory(d);
        return f;
    }
    public T Handle<T>(string p) where T : class => Value(p) as T
        ?? throw new FlowException(Lbl(p) + L.T("Hier wird die Ausgabe der passenden Start- oder Öffnen-Aktion erwartet, z. B. %Browser%.", "Expects the output of the matching launch or open action, e.g. %Browser%."));
    public void Out(string name, object? v)
    {
        var target = step.Outputs is { } o && o.TryGetValue(name, out var t) ? t : name;
        if (!string.IsNullOrWhiteSpace(target)) runner.Set(target, _secrets.Count == 0 ? v : def.Group == "text" || def.Id is "json.write" or "table.toText" || v is string s && Mask(s) != s ? Val.Hide(v, _secrets.Keys) : def.Group is "var" or "date" || def.Id == "loop.count" ? Val.Seal(v) : def.Id is "json.parse" or "table.fromCsv" || def.Group == "xml" ? Val.SealAll(v) : v);
    }
    public void Log(string text, string level = "info") => runner.Emit(new(RunEventKind.Log, step.Id, Mask(text), level));

    /// <summary>Polls until the condition holds. False when the time is up; 0 seconds waits forever.</summary>
    public async Task<bool> Until(Func<Task<bool>> cond, double seconds, int pollMs = 200)
    {
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            Ct.ThrowIfCancellationRequested();
            if (await cond()) return true;
            if (seconds != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalSeconds >= seconds) return false;
            await Task.Delay(pollMs, Ct);
        }
    }
    public async Task WaitFor(Func<Task<bool>> cond, double seconds, int pollMs = 200)
    {
        if (!await Until(cond, seconds, pollMs))
            throw new FlowException(L.T($"Nach {Val.NumText(seconds)} Sekunden nicht eingetreten.", $"Did not happen within {Val.NumText(seconds)} seconds."));
    }
}
