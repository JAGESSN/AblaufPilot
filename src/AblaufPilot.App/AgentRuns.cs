using System.ComponentModel;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AblaufPilot.App;

/// <summary>Running flows and setting triggers. Each of these is a job: it may have to wait for the user first, so the agent can come back for the result.</summary>
public sealed partial class AgentTools
{
    sealed class Job(string kind, string flow)
    {
        public readonly string Id = Step.NewId(), Kind = kind, Flow = flow;
        public readonly CancellationTokenSource Stop = new();
        public volatile string State = "waiting"; // waiting | running | done | failed | declined | stopped
        public volatile bool Asked; // the user has a question to answer
        public string Text = "";
        public Task Work = Task.CompletedTask;
        readonly Lock _l = new();
        readonly List<string> _log = [];
        readonly Dictionary<string, object?> _vars = new(StringComparer.OrdinalIgnoreCase);
        string? _step;
        int _cut;

        public void Watch(RunEvent e)
        {
            lock (_l)
                switch (e.Kind)
                {
                    case RunEventKind.Step: _step = e.StepId; break;
                    case RunEventKind.Variable: _vars[e.Text!] = e.Value; break;
                    case RunEventKind.Log: _log.Add($"{DateTime.Now:HH:mm:ss} {e.Level} {Short(e.Text, 500)}"); if (_log.Count > 100) { _log.RemoveAt(0); _cut++; } break;
                }
        }
        static string Short(string? s, int n) => s is null ? "" : s.Length <= n ? s : s[..n] + "… (" + s.Length + " characters)";
        public void Finish(RunResult r, Flow f)
        {
            var b = new StringBuilder(r.Cancelled ? "It was stopped." : r.Ok ? $"Finished successfully in {r.Duration.TotalSeconds:0.0} s." : "It failed: " + r.Error);
            if (r.ErrorStep is { } id && f.Subflows.SelectMany(s => Every(s.Steps).Select(x => (s.Name, Step: x))).FirstOrDefault(x => x.Step.Id == id) is { Step: { } at } hit) b.Append($"\nFailed step: {at.Action} (id {id}) in {hit.Name}");
            foreach (var o in r.Outputs) b.Append("\nOutput ").Append(o.Key).Append(" = ").Append(Short(Val.ToText(o.Value), 4000));
            // What the variables held is the quickest way to the cause.
            if (!r.Ok && !r.Cancelled) lock (_l) if (_vars.Count > 0) b.Append("\nVariables at the end:").Append(string.Concat(_vars.Take(40).Select(v => "\n  " + v.Key + " = " + Short(Val.ToText(v.Value), 200))));
            Text = b.ToString(); State = r.Cancelled ? "stopped" : r.Ok ? "done" : "failed";
        }
        public string Report()
        {
            var head = Kind + " '" + Flow + "' (job " + Id + "): ";
            if (State == "waiting" && !Asked) return head + "starting. Call run_status with this job id for the result.";
            if (State == "waiting") return head + "waiting for the user, who has to agree in the AblaufPilot window. Tell them, then call run_status with this job id. Do not ask again.";
            lock (_l) return head + (State == "running" ? "running" + (_step is null ? "." : ", now at step " + _step + ". Call run_status for the result.") : Text)
                + (_log.Count == 0 ? "" : "\nLog" + (_cut > 0 ? " (last 100 lines)" : "") + ":\n" + string.Join("\n", _log));
        }
    }
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, Job> _jobs = new();
    /// <summary>The agent is gone: its open questions disappear, a running flow continues.</summary>
    public void Leave() { foreach (var j in _jobs.Values) if (j.State == "waiting") j.Stop.Cancel(); }

    /// <summary>Longer calls would run into the time limits of the agents.</summary>
    const int MaxWait = 50;
    async Task<CallToolResult> Wait(Job j, int seconds, CancellationToken ct)
    {
        await Task.WhenAny(j.Work, Task.Delay(TimeSpan.FromSeconds(Math.Clamp(seconds, 0, MaxWait)), ct));
        return Say(j.Report(), j.State is "failed" or "declined");
    }
    Job Begin(string kind, string flow, Func<Job, Task> work)
    {
        if (_jobs.Values.FirstOrDefault(x => x.State == "waiting" && x.Kind == kind && x.Flow.Equals(flow, StringComparison.OrdinalIgnoreCase)) is { } open) throw new FlowException(open.Report());
        var j = new Job(kind, flow);
        _jobs[j.Id] = j;
        j.Work = Task.Run(async () =>
        {
            try { await work(j); }
            catch (OperationCanceledException) { j.Text = "It was withdrawn."; j.State = "stopped"; }
            catch (Exception e) { j.Text = "It did not work: " + Runner.Describe(e); j.State = "failed"; }
        });
        return j;
    }
    /// <summary>Asks the user unless the settings or an earlier answer allow it. False after a no.</summary>
    async Task<bool> Agreed(Job j, string kind, string who, Frozen f, Dictionary<string, string>? inputs = null, Trigger? trigger = null)
    {
        inputs ??= [];
        var key = Approvals.Key(f, inputs);
        if (desk.Settings.Level == "free" || kind == "run" && !f.Dynamic && desk.Approvals.Remembered(key)) return true;
        // Secret inputs are named, but not shown.
        var shown = inputs.ToDictionary(i => i.Key, i => f.Flow.Variables.Any(v => v.Sensitive && v.Name.Equals(i.Key, StringComparison.OrdinalIgnoreCase)) ? Mask : i.Value);
        // A running flow could press the button in our window.
        if (desk.Runs.Busy) throw new FlowException("A flow is running, and questions to the user have to wait until it has finished. Try again then.");
        j.Asked = true;
        if (await desk.Approvals.Ask(new(j.Id, kind, who, f.Name, f.Notes(), f.Rest(), f.Calls, f.Dynamic, shown, trigger, kind == "run" && !f.Dynamic), key, j.Stop.Token)) { j.Asked = false; return true; }
        j.Text = "The user did not agree. Do not try again unless they ask for it."; j.State = "declined";
        return false;
    }
    void MayStart() { if (desk.Settings.Level == "build") throw new FlowException("The user allows agents to build flows, but not to start them or set triggers. Tell the user to start the flow themselves, or to change this under Settings → Agents."); }
    void Quiet(string flow) { if (desk.Editing(flow)) throw new FlowException("The user is editing this flow right now. Wait a few seconds, then try again."); }

    [McpServerTool(Name = "run_flow", Title = "Run a flow", Destructive = true, OpenWorld = true), Description("Runs a flow and returns result, outputs and log. Usually the user has to agree in AblaufPilot first. If it takes longer than 'wait', call run_status with the returned job id.")]
    public Task<CallToolResult> RunFlow(McpServer server, [Description("Name of the flow")] string name, [Description("Values for the inputs of the flow, by name")] OrderedDictionary<string, string>? inputs = null,
        [Description("Seconds to wait for the result, up to 50")] int wait = 45, CancellationToken ct = default) => Later(() =>
    {
        MayStart(); Quiet(name);
        var f = new Frozen(name);
        var flow = f.Flow;
        var given = (inputs ?? []).ToDictionary(i => i.Key, i => i.Value);
        if (given.Keys.FirstOrDefault(k => !flow.Variables.Any(v => v.Direction != "out" && v.Name.Equals(k, StringComparison.OrdinalIgnoreCase))) is { } bad)
            throw new FlowException("'" + bad + "' is not an input of this flow. Inputs: " + string.Join(", ", flow.Variables.Where(v => v.Direction != "out").Select(v => v.Name)));
        if (FlatFlow.Check(Host.Actions, flow, Store.LoadElements(name)).Any(p => p.Level == "error")) throw new FlowException("The flow cannot run yet.\n" + Problems(flow));
        if (desk.Runs.Busy) throw new FlowException("Another flow is running. Wait until it has finished, then try again.");
        var who = Who(server);
        return Wait(Begin("Run of", f.Name, async j =>
        {
            if (!await Agreed(j, "run", who, f, given)) return;
            if (new Frozen(name).Hash != f.Hash) throw new FlowException("The flow was changed while the user was asked. Call run_flow again.");
            var o = new RunOptions();
            foreach (var (k, v) in given) o.Inputs[k] = v;
            Task<RunResult>? run;
            var until = DateTime.Now.AddSeconds(30);
            while ((run = desk.Runs.TryStart(f.Name, o, who, f, j.Watch, j.Stop.Token)) is null)
            {
                if (DateTime.Now > until) throw new FlowException("Another flow is still running.");
                await Task.Delay(200, j.Stop.Token);
            }
            j.State = "running";
            j.Finish(await run, flow);
        }), wait, ct);
    });

    [McpServerTool(Name = "run_status", Title = "Result of a run", ReadOnly = true, Idempotent = true, OpenWorld = false), Description("State, result, outputs and log of a job from run_flow, set_trigger or a change that had to wait for the user. Without a job id: the latest runs of all flows.")]
    public Task<CallToolResult> RunStatus([Description("Job id. Leave out for the history.")] string? job = null, [Description("Seconds to wait for the end, up to 50")] int wait = 0, CancellationToken ct = default) => Later(() =>
    {
        if (string.IsNullOrWhiteSpace(job)) return Task.FromResult(Say((desk.Runs.Busy ? "A flow is running now.\n" : "No flow is running.\n") + string.Join("\n", History.All().Take(15).Select(p => $"{p.At:yyyy-MM-dd HH:mm:ss} {p.Flow}: {p.State} ({p.Reason.TrimStart('@')}){(p.Error is null ? "" : ", " + p.Error)}{(p.ErrorStep is null ? "" : ", step " + p.ErrorStep)}"))));
        return _jobs.TryGetValue(job, out var j) ? Wait(j, wait, ct) : throw new FlowException("There is no job '" + job + "' in this session.");
    });

    [McpServerTool(Name = "inspect_windows", Title = "Look at windows", ReadOnly = true, Idempotent = true, OpenWorld = false), Description("Finds what can be clicked or filled in on the screen. Without 'window': the open windows. With 'window': its elements with type, name and a selector for ui.* and window.* actions. The user may have to agree. Contents of text fields are not returned. Not for web pages: browser.* actions need CSS selectors.")]
    public Task<CallToolResult> InspectWindows(McpServer server, [Description("Name of the program, or a selector from the list of windows")] string? window = null, [Description("Only elements whose name, id or type contains this")] string? find = null, [Description("Number of elements, up to 300")] int limit = 100, CancellationToken ct = default) => Later(async () =>
    {
        var open = await Task.Run(Look.Windows, ct);
        // Titles can hold the subject of a mail or the name of a page, so they need the same consent as the contents.
        string Names(IEnumerable<Look.Win> l) => string.Join("\n", l.GroupBy(w => w.Process, StringComparer.OrdinalIgnoreCase).SelectMany(g => May(g.Key) ? g.Select(w => g.Key + " | " + w.Title + " | " + w.Selector) : [g.Key + " | " + g.Count() + " open, title hidden until the user agrees"]));
        if (string.IsNullOrWhiteSpace(window)) return Say(open.Count == 0 ? "No windows are open." : "Program | window\n" + Names(open) + "\nPass the name of a program as 'window' to see its elements.");
        var hits = open.Where(w => w.Selector == window).ToList();
        if (hits.Count == 0) hits = [.. open.Where(w => w.Process.Equals(window, StringComparison.OrdinalIgnoreCase))];
        if (hits.Count == 0) hits = [.. open.Where(w => w.Process.Contains(window, StringComparison.OrdinalIgnoreCase) || May(w.Process) && w.Title.Contains(window, StringComparison.OrdinalIgnoreCase))];
        if (hits.Count == 0 || hits.Count > 1 && (May(hits[0].Process) || hits.Any(w => !w.Process.Equals(hits[0].Process, StringComparison.OrdinalIgnoreCase)))) throw new FlowException((hits.Count == 0 ? "No open window fits '" + window + "'. Open windows:" : "Several windows fit. Pass one of these selectors:") + "\n" + Names(hits.Count == 0 ? open : hits));
        var win = hits[0];
        var who = Who(server);
        // What stands in a window goes to the provider of the agent, so each program is asked for once.
        if (!May(win.Process))
        {
            var j = Begin("Look at", win.Process, async j =>
            {
                if (desk.Runs.Busy) throw new FlowException("A flow is running, and questions to the user have to wait until it has finished. Try again then.");
                j.Asked = true;
                if (await desk.Approvals.Ask(new(j.Id, "look", who, win.Process, [], [], [], false, new() { [L.T("Fenster", "Window")] = string.Join(", ", hits.Select(w => w.Title)) }, null, true), "look:" + win.Process, j.Stop.Token)) { _looked[win.Process] = true; j.Text = "The user agreed. Call inspect_windows again."; j.State = "done"; }
                else { j.Text = "The user did not agree. Do not try again unless they ask for it."; j.State = "declined"; }
            });
            var r = await Wait(j, MaxWait - 5, ct);
            if (j.State != "done") return r;
            if (hits.Count > 1) return Say("The user agreed. Several windows are open, pass one of these selectors:\n" + Names(hits));
        }
        var l = await SapRecorder.Fields(win.Title, ct) ?? await Task.Run(() => AblaufPilot.Actions.Selector.Parse(win.Selector).FindAll() is [var e, ..] ? Look.Elements(e) : throw new FlowException("The window has just closed."), ct);
        var fit = l.Where(e => string.IsNullOrWhiteSpace(find) ? e.Name.Length + e.Id.Length > 0 || e.Type is not ("Pane" or "Group" or "Custom" or "Image" or "Separator") : (e.Type + " " + e.Name + " " + e.Id).Contains(find, StringComparison.OrdinalIgnoreCase)).ToList();
        limit = Math.Clamp(limit, 1, 300);
        return Say(win.Title + ": " + fit.Count + " elements" + (fit.Count > limit ? ", the first " + limit + " (narrow down with 'find')" : "") + ". Use the selector as the element parameter, or store it under a readable name with save_element.\n" + string.Join("\n", fit.Take(limit).Select(e => e.Type + " | " + (e.Name.Length > 80 ? e.Name[..80] + "…" : e.Name).ReplaceLineEndings(" ") + " | " + e.Selector)));
    });
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _looked = new(StringComparer.OrdinalIgnoreCase);
    bool May(string process) => desk.Settings.Level == "free" || _looked.ContainsKey(process) || desk.Approvals.Remembered("look:" + process);
    /// <summary>How many elements a selector finds. Null when it asks about a program the user has not agreed to: even a number tells what is written in a window.</summary>
    int? Count(string selector)
    {
        var s = AblaufPilot.Actions.Selector.Parse(selector);
        var program = new AblaufPilot.Actions.Selector();
        program.Levels.Add(new("*", [.. s.Levels[0].Conds.Where(c => c.Attr == "process")], -1, false));
        return program.FindAll().All(w => May(AblaufPilot.Actions.Selector.ProcessName(AblaufPilot.Actions.Selector.Pid(w)))) ? s.FindAll().Count : null;
    }

    [McpServerTool(Name = "save_element", Title = "Store a UI element", Destructive = false, Idempotent = true, OpenWorld = false), Description("Stores an element of a window or web page under a readable name in a flow, or changes it. Steps then use the name, and the user can pick the element again when the program changes.")]
    public Task<CallToolResult> SaveElement(McpServer server, [Description("Name of the flow")] string flow, [Description("Readable name, e.g. 'Save button'")] string name, [Description("For desktop: from inspect_windows, e.g. Window[process=\"notepad\"] >> Button[name=\"Save\"]. For web: a CSS selector. For sap: the id from inspect_windows, e.g. wnd[0]/usr/ctxtVBAK-VBELN.")] string selector, [Description("desktop, web or sap")] string kind = "desktop", CancellationToken ct = default)
    {
        var note = "";
        List<UiElement> l = [];
        return Later(async () =>
        {
            name = name.Trim(); selector = selector.Trim();
            if (name.Length == 0 || name.Contains('%')) throw new FlowException("The name must not be empty or contain %.");
            if (kind is not ("desktop" or "web" or "sap")) throw new FlowException("kind must be desktop, web or sap.");
            if (selector.Length == 0) throw new FlowException("The selector is missing.");
            if (kind == "sap") selector = SapRef.IsId(selector) ? SapRef.Short(selector) : throw new FlowException("The selector of an SAP field is its id, such as wnd[0]/usr/ctxtVBAK-VBELN. inspect_windows shows it.");
            if (kind == "desktop")
            {
                note = await Task.Run(() => Count(selector), ct) switch { null => "\nWhether the selector finds something is only told after the user agreed: call inspect_windows with the name of the program.", 0 => "\nThe selector finds nothing right now. That is fine if the window is closed.", 1 => "\nThe selector finds exactly one element.", { } n => $"\nThe selector finds {n} elements; actions use the first." };
            }
            l = [.. Store.LoadElements(flow)];
            if (l.Find(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } old) { old.Kind = kind; old.Selector = selector; } else l.Add(new() { Name = name, Kind = kind, Selector = selector });
            var r = await Change(server, flow, Store.Fingerprint(flow), f => f ?? Store.Load(flow), ct, l);
            if (note.Length > 0) r.Content.Add(new TextContentBlock { Text = note.Trim() });
            return r;
        });
    }

    [McpServerTool(Name = "stop_run", Title = "Stop a run", Destructive = false, Idempotent = true, OpenWorld = false), Description("Stops a flow you started, or withdraws a question that is still waiting for the user.")]
    public Task<CallToolResult> StopRun([Description("Job id from run_flow")] string job, CancellationToken ct = default) => Later(() =>
    {
        if (!_jobs.TryGetValue(job, out var j)) throw new FlowException("There is no job '" + job + "' in this session. Flows started by the user or a trigger can only be stopped by the user.");
        j.Stop.Cancel();
        return Wait(j, 10, ct);
    });

    static string Tell(TriggerInfo i) => JsonSerializer.Serialize(new
    {
        id = i.Trigger.Id, flow = i.Trigger.Flow, kind = i.Trigger.Kind, enabled = i.Trigger.Enabled, cron = i.Trigger.Kind == "schedule" ? i.Trigger.Cron : null, folder = i.Trigger.Kind == "file" ? i.Trigger.Folder : null,
        pattern = i.Trigger.Kind == "file" ? i.Trigger.Pattern : null, changed = i.Trigger.Kind == "file" ? i.Trigger.Changed : (bool?)null, hotkey = i.Trigger.Kind == "hotkey" ? i.Trigger.Hotkey : null, next = i.Next?.ToString("yyyy-MM-dd HH:mm"), problem = i.Problem,
    }, Json);

    [McpServerTool(Name = "list_triggers", Title = "List triggers", ReadOnly = true, Idempotent = true, OpenWorld = false), Description("What starts flows on its own: schedules, new files, hotkeys, start of AblaufPilot. With the next planned run and problems.")]
    public CallToolResult ListTriggers() => Do(() => desk.Triggers is { Count: > 0 } l ? string.Join("\n", l.Select(Tell)) : "There are no triggers.");

    [McpServerTool(Name = "set_trigger", Title = "Create or change a trigger", Destructive = false, Idempotent = true, OpenWorld = false), Description("Lets a flow start on its own, or changes, pauses (enabled: false) or resumes a trigger. Usually the user has to agree in AblaufPilot first. Triggers work while AblaufPilot is running, also in the tray.")]
    public Task<CallToolResult> SetTrigger(McpServer server, [Description("Id from list_triggers to change that trigger. Leave out for a new one.")] string? id = null, [Description("Name of the flow. Needed for a new trigger.")] string? flow = null,
        [Description("schedule, file, hotkey or start (when AblaufPilot starts). Needed for a new trigger.")] string? kind = null, [Description("For schedule: five fields 'minute hour day month weekday' in local time, e.g. '0 8 * * 1-5'")] string? cron = null,
        [Description("For file: folder to watch. The flow gets the path as %TriggerFile%.")] string? folder = null, [Description("For file: file name pattern such as '*.pdf', several separated by ';'")] string? pattern = null, [Description("For file: also when an existing file changes")] bool? changed = null,
        [Description("For hotkey, e.g. 'Ctrl+Alt+R'")] string? hotkey = null, bool? enabled = null, [Description("Seconds to wait for the user, up to 50")] int wait = 45, CancellationToken ct = default) => Later(() =>
    {
        MayStart();
        var old = id is null ? null : desk.Triggers.FirstOrDefault(t => t.Trigger.Id == id)?.Trigger ?? throw new FlowException("There is no trigger with the id '" + id + "'. See list_triggers.");
        if (old is null && (flow is null || kind is null)) throw new FlowException("A new trigger needs 'flow' and 'kind'.");
        var t = new Trigger
        {
            Id = old?.Id ?? Step.NewId(), Flow = flow ?? old!.Flow, Kind = kind ?? old!.Kind, Enabled = enabled ?? old?.Enabled ?? true, Cron = cron ?? old?.Cron ?? "", Folder = folder ?? old?.Folder ?? "",
            Pattern = pattern ?? old?.Pattern ?? "*.*", Changed = changed ?? old?.Changed ?? false, Hotkey = hotkey ?? old?.Hotkey ?? "",
        };
        if (t.Kind is not ("schedule" or "file" or "hotkey" or "start")) throw new FlowException("kind must be schedule, file, hotkey or start.");
        Triggers.Check(t); Quiet(t.Flow);
        var f = new Frozen(t.Flow);
        var who = Who(server);
        return Wait(Begin("Trigger for", t.Flow, async j =>
        {
            if (!await Agreed(j, "trigger", who, f, trigger: t)) return;
            await desk.SetTrigger(t, () => { if (new Frozen(t.Flow).Hash != f.Hash) throw new FlowException("The flow was changed while the user was asked. Call set_trigger again."); });
            j.Text = "Saved. " + (desk.Triggers.FirstOrDefault(x => x.Trigger.Id == t.Id) is { } now ? Tell(now) : ""); j.State = "done";
        }), wait, ct);
    });

    async Task<CallToolResult> Later(Func<Task<CallToolResult>> f)
    {
        if (!desk.Settings.Enabled) return Say(Off, true);
        try { return await f(); }
        catch (Exception e) when (e is not OperationCanceledException) { return Say(Runner.Describe(e), true); }
    }

    /// <summary>An active trigger starts this flow, itself or through another flow.</summary>
    bool Triggered(string flow) => Started().Any(f => f.Uses(flow));
    IEnumerable<Frozen> Started() => desk.Triggers.Where(t => t.Trigger.Enabled).Select(t => t.Trigger.Flow).Distinct(StringComparer.OrdinalIgnoreCase).Select(f => new Frozen(f));

    /// <summary>
    /// Every change to stored flows goes through here. What a trigger starts on its own would run unseen, so such a change needs the user's yes like a start.
    /// </summary>
    /// <param name="make">the new flow from the stored one (null when there is none); null deletes it</param>
    /// <param name="elements">changed list of UI elements, null keeps them</param>
    Task<CallToolResult> Change(McpServer server, string name, string? version, Func<Flow?, Flow?> make, CancellationToken ct, List<UiElement>? elements = null) => Later(async () =>
    {
        Flow? f;
        bool existed, ask;
        // A called flow is only read when it is its turn, so the run would go on with what nobody allowed.
        void Idle() { if (desk.Runs.Uses(name)) throw new FlowException("The flow '" + desk.Runs.Now?.Flow + "' is running and uses '" + name + "'. Wait until it has finished, then repeat the change."); }
        lock (Host.Writing)
        {
            existed = Store.Exists(name);
            if (existed) Guard(name, version);
            Idle();
            f = make(existed ? Store.Load(name) : null);
            ask = Triggered(name);
            if (!ask) return Say(Write(name, f, existed, Who(server), elements));
        }
        if (desk.Settings.Level == "build") throw new FlowException("A trigger starts this flow on its own, and the user does not allow agents to start anything. Ask them to pause the trigger first.");
        var who = Who(server);
        return await Wait(Begin(f is null ? "Deletion of" : "Change of", name, async j =>
        {
            var shown = new Frozen(name, f, elements);
            if (!await Agreed(j, f is null ? "delete" : "change", who, shown)) return;
            lock (Host.Writing)
            {
                if (Store.Exists(name) != existed) throw new FlowException("The flow has changed since you read it. Call get_flow again, then repeat the change.");
                if (existed) Guard(name, version);
                Idle();
                if (new Frozen(name, f, elements).Hash != shown.Hash) throw new FlowException("A flow that it calls was changed while the user was asked. Read the flows again, then repeat the change.");
                j.Text = Write(name, f, existed, who, elements); j.State = "done";
            }
        }), MaxWait - 5, ct);
    });
}
