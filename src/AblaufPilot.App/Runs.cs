namespace AblaufPilot.App;

/// <summary>One run at a time, because flows share mouse, keyboard and windows. Events reach the UI in small batches.</summary>
public sealed class Runs(Action<string, object> send)
{
    readonly Lock _l = new();
    readonly List<(RunEvent E, string At)> _events = [];
    readonly Dictionary<string, object?> _vars = [];
    CancellationTokenSource? _cts;
    DebugGate? _gate;
    Going? _now;
    (Flow Flow, IRunHost From)? _what;
    readonly Lock _out = new();
    bool _scheduled, _over;
    Task _last = Task.CompletedTask;

    public bool Busy { get { lock (_l) return _cts is not null; } }

    public sealed record Going(string Flow, string At);
    /// <summary>What is running, for a page that opens later than the run began.</summary>
    public Going? Now { get { lock (_l) return _now; } }
    /// <summary>The running flow is this one or may still call it.</summary>
    public bool Uses(string flow)
    {
        (Flow Flow, IRunHost From)? w; lock (_l) w = _what;
        return w is { } x && (x.From as Frozen ?? new Frozen(x.Flow.Name, x.Flow)).Uses(flow);
    }

    /// <summary>A run began (true) or ended.</summary>
    public event Action<bool>? Changed;

    public void Start(string name, RunOptions o)
    {
        if (TryStart(name, o, "@manual") is null) throw new FlowException(L.T("Es läuft bereits ein Flow.", "A flow is already running."));
    }
    /// <summary>Null when another flow is running, otherwise a task that ends with the run.</summary>
    /// <param name="host">where the flow comes from, usually the store</param>
    /// <param name="watch">sees every event of this run</param>
    public Task<RunResult>? TryStart(string name, RunOptions o, string reason, IRunHost? host = null, Action<RunEvent>? watch = null, CancellationToken stop = default)
    {
        host ??= new Host();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(stop);
        lock (_l)
        {
            if (_cts is not null || _over) return null;
            _cts = cts; _gate = new();
        }
        Runner r;
        try
        {
            // Nobody renames the flow between loading it and saying that it runs.
            lock (Host.Writing)
            {
                var f = host.LoadFlow(name);
                if (f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) name = f.Name;
                r = new(Host.Actions, f, host, o) { Gate = _gate };
                lock (_l) { _now = new(name, Clock()); _what = (f, host); }
            }
        }
        // Who looked in the meantime saw a run that never began.
        catch { Done(); Changed?.Invoke(false); throw; }
        r.Event += Collect;
        if (watch is not null) r.Event += watch;
        var at = DateTime.Now;
        send("run", new { state = "started", flow = name, at = Clock() });
        Changed?.Invoke(true);
        var run = Task.Run(async () =>
        {
            RunResult? res = null;
            try { return res = await r.RunAsync(cts.Token); }
            finally
            {
                try
                {
                    Flush();
                    History.Add(new(name, at, res?.Duration.TotalMilliseconds ?? 0, res is { Ok: true } ? "ok" : res is { Cancelled: true } ? "stopped" : "failed", res?.Error, res?.ErrorStep, reason));
                    lock (_l) { _now = null; _what = null; }
                    send("run", new { state = "finished", flow = name, ok = res?.Ok ?? false, cancelled = res?.Cancelled ?? false, error = res?.Error, errorStep = res?.ErrorStep, ms = res?.Duration.TotalMilliseconds ?? 0, at = Clock() });
                }
                finally { Done(); Changed?.Invoke(false); }
            }
        });
        _last = run;
        return run;
    }
    /// <summary>From now on no flow starts. False when one is running.</summary>
    public bool TryClose() { lock (_l) { if (_cts is not null) return false; _over = true; return true; } }
    public void Reopen() { lock (_l) _over = false; }
    /// <summary>Before the program ends: stops the run and gives it time to close its browsers and to write the history.</summary>
    public void Finish(TimeSpan patience)
    {
        lock (_l) _over = true;
        Stop();
        try { _last.Wait(patience); } catch (AggregateException) { }
    }
    static string Clock() => DateTime.Now.ToString("HH:mm:ss.fff");
    void Done() { lock (_l) { _cts?.Dispose(); _cts = null; _gate = null; _now = null; _what = null; } }
    /// <summary>A paused run would go on right here, with the lock held, if nothing handed it to another thread.</summary>
    public void Stop() { lock (_l) _cts?.CancelAsync(); }
    public void Pause() { lock (_l) _gate?.Pause(); }
    public void Resume() { lock (_l) _gate?.Resume(); }
    public void StepOnce() { lock (_l) _gate?.StepOnce(); }

    void Collect(RunEvent e)
    {
        if (e.Kind == RunEventKind.Finished) return;
        lock (_l)
        {
            // Only the latest value of a variable matters to the screen; a fast loop would flood it otherwise.
            if (e.Kind == RunEventKind.Variable) _vars[e.Text!] = e.Value;
            else _events.Add((e, Clock()));
            if (_events.Count >= 4000) Thin();
            if (_scheduled) return;
            _scheduled = true;
        }
        _ = Task.Delay(50).ContinueWith(_ => Flush(), TaskScheduler.Default);
    }
    /// <summary>A fast loop reports more than the page can show. Of each step only the latest state matters, and the page keeps 2000 log lines.</summary>
    void Thin()
    {
        var seen = new HashSet<(RunEventKind, string?)>(); var keep = new List<(RunEvent E, string At)>();
        for (var i = _events.Count - 1; i >= 0; i--)
            if (_events[i].E is var e && (e.Kind is not (RunEventKind.Step or RunEventKind.StepDone) || seen.Add((e.Kind, e.Kind == RunEventKind.Step ? null : e.StepId)))) keep.Add(_events[i]);
        if (keep.Count > 2000) keep.RemoveRange(2000, keep.Count - 2000);
        keep.Reverse(); _events.Clear(); _events.AddRange(keep);
    }
    readonly Lock _sending = new();
    void Flush() { lock (_sending) Send(); } // one after the other, so nothing arrives behind the end of the run
    void Send()
    {
        // The last batch must be out before the end of the run is reported, because the page ignores what comes later.
        lock (_out) Batch();
    }
    void Batch()
    {
        object[] ev; KeyValuePair<string, object?>[] vars;
        lock (_l) { _scheduled = false; ev = [.. _events.Select(x => new { kind = x.E.Kind, step = x.E.StepId, text = x.E.Text, level = x.E.Level, ms = Math.Round(x.E.Ms, 1), subflow = x.E.Subflow, at = x.At })]; vars = [.. _vars]; _events.Clear(); _vars.Clear(); }
        if (ev.Length + vars.Length == 0) return;
        var shown = new Dictionary<string, object>();
        foreach (var v in vars)
            // The flow may change a list while it is being shown; the next batch then brings the final state.
            try { shown[v.Key] = Val.Preview(v.Value); } catch (Exception e) when (e is InvalidOperationException or ArgumentException) { }
        send("steps", new { events = ev, vars = shown });
    }
}
