using System.Diagnostics;
using System.Text.Json;

namespace AblaufPilot.App;

/// <summary>What the page may ask for. Each method gets its arguments as JSON and returns something serialisable.</summary>
public sealed class Api : IAgentDesk, IDisposable
{
    readonly Dictionary<string, Func<JsonElement, Task<object?>>> _m = [];
    readonly Func<Func<object?>, Task<object?>> _ui;
    public Settings Settings { get; private set; } = Paths.Read<Settings>("settings.json");
    public Runs Runs { get; }
    public Triggers Triggers { get; }
    public Updates Updates { get; }
    /// <summary>Set by the window: whether it is hidden, and how to end the program without asking again.</summary>
    public (Func<bool> Hidden, Action End)? Window { get; set; }
    /// <summary>Set by the window: prints what the page shows on paper.</summary>
    public Func<Task<byte[]>>? Print { get; set; }
    string? _pdf;
    int _aside;
    readonly Ai _ai;
    readonly AgentHost _agents;
    readonly Action<string, object> _send;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> _editing = new(StringComparer.OrdinalIgnoreCase);

    AgentSettings IAgentDesk.Settings => Settings.Agents;
    bool IAgentDesk.Editing(string flow) => _editing.TryGetValue(flow, out var at) && DateTime.Now - at < TimeSpan.FromSeconds(10);
    IReadOnlyList<TriggerInfo> IAgentDesk.Triggers => Triggers.List();
    Task IAgentDesk.SetTrigger(Trigger t, Action check) => _ui(() =>
    {
        bool grown; lock (Host.Writing) { check(); grown = Triggers.Set(t); }
        _send("triggers", new { });
        // The open designer would otherwise save its older state over it.
        if (grown) _send("flow.changed", new { name = Host.Store.Load(t.Flow).Name, by = L.T("Der Auslöser", "The trigger") });
        return null;
    });
    public Approvals Approvals { get; } = new();
    public bool AgentConnected => _agents.Guests > 0;
    void IAgentDesk.Changed(string flow, string by) => _send("flow.changed", new { name = flow, by });
    void IAgentDesk.Removed(string flow) => _send("flow.removed", new { name = flow });
    public void Dispose() { Updates.Dispose(); _agents.Dispose(); Triggers.Dispose(); }
    public event Action? SettingsChanged;
    TaskCompletionSource<bool>? _leaving;
    /// <summary>Lets the page save what was typed last. False when that failed and the page asks what to do.</summary>
    public async Task<bool> Leave()
    {
        _leaving = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _send("closing", new { });
        return await Task.WhenAny(_leaving.Task, Task.Delay(4000)) != _leaving.Task || _leaving.Task.Result;
    }

    static string S(JsonElement a, string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    void On(string name, Func<JsonElement, object?> f) => _m[name] = a => Task.FromResult(f(a));
    void Do(string name, Action<JsonElement> f) => _m[name] = a => { f(a); return Task.FromResult<object?>(null); };

    /// <param name="ui">runs on the window thread</param>
    /// <param name="aside">runs on the window thread while the window is out of the way</param>
    /// <param name="notify">message for the user, true when it is a problem</param>
    public Api(Action<string, object> send, Func<Func<object?>, Task<object?>> ui, Func<Func<Task<object?>>, Task<object?>> aside, Action<string, bool> notify)
    {
        _ui = ui; _send = send;
        L.Lang = Settings.Language;
        Paths.Tell = t => notify(t, true);
        foreach (var t in Paths.Damaged.Values) notify(t, true);
        Runs = new(send);
        Updates = new(s => send("update", s));
        // Last of those that read a file: no trigger may start anything when the program cannot.
        Triggers = new(Runs, notify);
        Updates.Watch(() => Settings.Updates, text => notify(text, false));
        var plain = aside;
        aside = async work => { Interlocked.Increment(ref _aside); try { return await plain(work); } finally { Interlocked.Decrement(ref _aside); } };
        _ai = new(() => Settings.Ai, s => send("ai.stage", new { stage = s }));
        var store = Host.Store;

        // At the start there is no page yet that could show it.
        On("init", _ => { foreach (var t in Paths.Damaged.Values) _send("notice", new { text = t, bad = true }); return new { version = typeof(Api).Assembly.GetName().Version!.ToString(3), groups = Host.Actions.Groups, actions = Host.Actions.Actions.Values, settings = Settings, flows = Flows(), functions = Functions.Names, run = Runs.Now, update = Updates.State, providers = AiProvider.All.Select(p => new { p.Id, p.Name }),
            home = new { data = Home.Data, flows = Home.Flows, portable = Home.Portable, stuck = Home.Stuck, earlier = Home.Earlier is { } old && !store.List().Any() ? new FlowStore(old).List().Count() : 0 } }; });
        On("home.adopt", _ => { lock (Host.Writing) if (Home.Earlier is { } old) store.Adopt(old); return Flows(); });
        Do("home.open", _ => { using var _p = Process.Start("explorer.exe", "\"" + Home.Data + "\""); });
        Do("licences", _ => { using var _p = Process.Start("explorer.exe", "\"" + Path.Combine(AppContext.BaseDirectory, "lizenzen") + "\""); });
        _m["update.check"] = async _ => await Updates.Check();
        // With a flow or a recording going on, the user restarts later.
        _m["update.install"] = async _ => { if (await Updates.Load() && !Runs.Busy && _aside == 0) await Restart(); return null; };
        _m["update.restart"] = async _ => { await Restart(); return null; };
        Do("update.cancel", _ => Updates.Cancel());
        Do("update.page", _ => Updates.OpenPage());
        On("manual", _ => Manual.Chapters(L.Lang));
        _m["manual.pdf"] = async a =>
        {
            var pdf = await (Print ?? throw new FlowException(L.T("Das Fenster ist nicht bereit.", "The window is not ready.")))();
            if (S(a, "path") is { Length: > 0 } path) { ManualPdf.Save(path, pdf); _pdf = path; }
            return ManualPdf.Places(pdf);
        };
        Do("manual.open", _ => { if (_pdf is not null) using (Process.Start(new ProcessStartInfo(_pdf) { UseShellExecute = true })) { } });
        On("manual.find", a => Manual.Find(L.Lang, S(a, "text"), 20).Select(h => new Hit(h.Chapter.Id, h.Section.Slug, h.Section.Title, h.Chapter.Title)).ToList());
        Follow();
        On("flows", _ => Flows());
        On("flow.load", a => new { flow = store.Load(S(a, "name")), elements = store.LoadElements(S(a, "name")) });
        Do("closing.done", a => _leaving?.TrySetResult(a.GetProperty("ok").GetBoolean()));
        On("flow.create", a =>
        {
            var n = S(a, "name").Trim();
            lock (Host.Writing)
            {
                if (Directory.Exists(store.Dir(n))) throw new FlowException(L.T($"„{n}“ gibt es schon.", $"\"{n}\" already exists."));
                store.Save(new() { Name = n });
            }
            return Flows();
        });
        On("flow.save", a =>
        {
            var f = a.GetProperty("flow").Deserialize<Flow>(Paths.Json)!;
            var e = a.GetProperty("elements").Deserialize<List<UiElement>>(Paths.Json)!;
            lock (Host.Writing) { store.Save(f); store.SaveElements(f.Name, e); }
            _editing.TryRemove(f.Name, out DateTime _);
            return Validator.Check(Host.Actions, f, e);
        });
        // Until the page has saved, agents keep their hands off this flow.
        Do("flow.editing", a => _editing[S(a, "name")] = DateTime.Now);
        On("flow.versions", a => store.Versions(S(a, "name")));
        On("flow.restore", a => { lock (Host.Writing) store.Restore(S(a, "name"), S(a, "id")); return true; });
        On("flow.check", a => Validator.Check(Host.Actions, a.GetProperty("flow").Deserialize<Flow>(Paths.Json)!, a.GetProperty("elements").Deserialize<List<UiElement>>(Paths.Json)!));
        On("flow.rename", a =>
        {
            string from = S(a, "name"), to = S(a, "to").Trim();
            lock (Host.Writing)
            {
                // The run keeps looking for elements, files and called flows under the old names.
                if (Runs.Now is { } run && Runs.Uses(from)) throw new FlowException(L.T($"„{run.Flow}“ läuft gerade. „{from}“ lässt sich erst danach umbenennen.", $"\"{run.Flow}\" is running. \"{from}\" can only be renamed afterwards."));
                Host.Rename(from, to);
            }
            Triggers.Renamed(from, to); return Flows();
        });
        On("flow.duplicate", a =>
        {
            string from = S(a, "name"), to = Named(1);
            for (var i = 2; Directory.Exists(store.Dir(to)); i++) to = Named(i);
            string Named(int i)
            {
                var end = L.T(" Kopie", " copy") + (i > 1 ? " " + i : "");
                var n = Math.Min(from.Length, FlowStore.MaxName - end.Length);
                if (n < from.Length && char.IsHighSurrogate(from[n - 1])) n--;
                return from[..n].TrimEnd() + end;
            }
            var src = store.Dir(from);
            foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories).Where(f => !Path.GetRelativePath(src, f).StartsWith('.'))) { var t = Path.Combine(store.Dir(to), Path.GetRelativePath(src, f)); Directory.CreateDirectory(Path.GetDirectoryName(t)!); File.Copy(f, t); }
            store.Save(store.Load(to));
            return Flows();
        });
        On("flow.delete", a =>
        {
            var n = S(a, "name");
            lock (Host.Writing)
            {
                if (Runs.Now is { } run && Runs.Uses(n)) throw new FlowException(L.T($"„{run.Flow}“ läuft gerade. „{n}“ lässt sich erst danach löschen.", $"\"{run.Flow}\" is running. \"{n}\" can only be deleted afterwards."));
                Host.Recycle(n);
            }
            return Flows();
        });
        Do("flow.folder", a => { using var _ = Process.Start("explorer.exe", "\"" + store.Dir(S(a, "name")) + "\""); });

        On("triggers", _ => Triggers.List());
        On("trigger.set", a => { Triggers.Set(a.GetProperty("trigger").Deserialize<Trigger>(Paths.Json)!); return Triggers.List(); });
        On("trigger.delete", a => { Triggers.Remove(S(a, "id")); return Triggers.List(); });
        On("cron.next", a => Triggers.Upcoming(S(a, "cron"), 3));
        On("history", _ => History.All());

        Approvals.Changed += () => _send("agent.requests", new { list = Approvals.Open });
        On("agent.requests", _ => Approvals.Open);
        Do("agent.answer", a =>
        {
            // A flow can click, also on our own button.
            if (S(a, "answer") != "no" && Runs.Busy) throw new FlowException(L.T("Bitte erst den laufenden Flow beenden.", "Please finish the running flow first."));
            Approvals.Answer(S(a, "id"), S(a, "answer"));
        });
        On("agent.info", _ => new { exe = Environment.ProcessPath, connected = _agents!.Guests, approvals = Approvals.All });
        On("agent.forget", a => { Approvals.Forget(S(a, "hash")); return Approvals.All; });

        // Picking and recording: the window steps aside and comes back with the result.
        _m["element.pick"] = a => { Free(); return aside(async () => S(a, "kind") switch { "web" => await Recorder.PickWeb(S(a, "url")), "sap" => await SapRecorder.Pick(), _ => await Picker.Desktop() }); };
        _m["record"] = a => { Free(); var taken = a.GetProperty("taken").Deserialize<string[]>()!; return aside(async () => S(a, "kind") switch { "web" => await Recorder.Web(S(a, "url"), taken), "fiori" => await Recorder.Web(S(a, "url"), taken, true), "sap" => await SapRecorder.Record(taken, a.GetProperty("attach").GetBoolean()), _ => await Recorder.Desktop(taken) }); };
        On("sap.script", a =>
        {
            var (take, lost) = SapRecorder.Import(SapScript.Load(S(a, "path")), a.GetProperty("taken").Deserialize<string[]>()!, a.GetProperty("attach").GetBoolean());
            return new { take.Steps, take.Elements, lost };
        });
        _m["image.pick"] = a => aside(async () =>
        {
            using var b = await Picker.Region();
            if (b is null) return null;
            var n = 1; while (File.Exists(Path.Combine(store.Dir(S(a, "flow")), L.T("bild-", "image-") + n + ".png"))) n++;
            var f = L.T("bild-", "image-") + n + ".png";
            b.Save(Path.Combine(store.Dir(S(a, "flow")), f), System.Drawing.Imaging.ImageFormat.Png);
            return f;
        });

        static Flow? Doc(JsonElement a) => a.TryGetProperty("flow", out var f) && f.ValueKind == JsonValueKind.Object ? f.Deserialize<Flow>(Paths.Json) : null;
        On("ai.prepare", a => _ai.Prepare(S(a, "wish"), Doc(a), a.TryGetProperty("elements", out var e) && e.ValueKind == JsonValueKind.Array ? e.Deserialize<List<UiElement>>(Paths.Json)! : [], S(a, "sub"), a.TryGetProperty("sel", out var sel) && sel.ValueKind == JsonValueKind.Array ? sel.Deserialize<List<string>>(Paths.Json)! : []));
        On("ai.explain", a => _ai.PrepareError(Doc(a), S(a, "step"), S(a, "error"), S(a, "wish")));
        On("ai.question", a => _ai.PrepareQuestion(S(a, "text"), a.TryGetProperty("past", out var p) && p.ValueKind == JsonValueKind.Array ? p.Deserialize<List<AiPast>>(Paths.Json)! : [], S(a, "where"), S(a, "action") is { Length: > 0 } id ? id : null));
        _m["ai.send"] = async a => await _ai.Send(S(a, "id"));
        Do("ai.cancel", _ => _ai.Cancel());
        _m["ai.models"] = async _ => await _ai.Models();
        On("ai.advice", _ => Ai.Advice());
        _m["ai.pull"] = async a => await _ai.Pull(S(a, "model"), p => send("ai.pull", new { percent = p }));
        Do("ai.stopPull", _ => _ai.StopPull());
        On("ai.key", a => { if (a.TryGetProperty("key", out _)) AiKeys.Set(S(a, "provider"), S(a, "key"), Settings.Ai.OwnUrl); return AiKeys.Has(S(a, "provider"), Settings.Ai.OwnUrl); });
        // Only the two known pages of a provider, never an address from the page.
        Do("ai.page", a => { if (AiProvider.Find(S(a, "provider")) is { } p) using (Process.Start(new ProcessStartInfo(S(a, "page") == "key" ? p.KeyPage : p.Terms) { UseShellExecute = true })) { } });
        On("autostart", a => { if (a.TryGetProperty("on", out var v)) Autostart = v.GetBoolean(); return Autostart; });

        Do("run.start", a => Runs.Start(S(a, "name"), new()
        {
            Breakpoints = a.TryGetProperty("breakpoints", out var b) ? b.Deserialize<HashSet<string>>()! : [],
            StartAt = S(a, "startAt") is { Length: > 0 } at ? at : null, StartSubflow = S(a, "subflow") is { Length: > 0 } sf ? sf : null,
            Step = a.TryGetProperty("step", out var st) && st.ValueKind == JsonValueKind.True, StepDelayMs = Math.Clamp(Settings.StepDelayMs, 0, 10000),
        }));
        Do("run.stop", _ => Runs.Stop());
        Do("run.pause", _ => Runs.Pause());
        Do("run.resume", _ => Runs.Resume());
        Do("run.step", _ => Runs.StepOnce());

        On("settings.set", a => { Settings = a.GetProperty("settings").Deserialize<Settings>(Paths.Json)!; L.Lang = Settings.Language; Paths.Write("settings.json", Settings); SettingsChanged?.Invoke(); return Settings; });
        On("credentials", _ => Secrets.List());
        On("credential.set", a => { Secrets.Set(S(a, "name"), S(a, "user"), S(a, "password"), a.TryGetProperty("add", out var add) && add.ValueKind == JsonValueKind.True); return Secrets.List(); });
        On("credential.delete", a => { Secrets.Delete(S(a, "name")); return Secrets.List(); });
        _m["pickPath"] = a => _ui(() =>
        {
            if (S(a, "type") == "folder") { var d = new Microsoft.Win32.OpenFolderDialog(); return d.ShowDialog() == true ? d.FolderName : null; }
            Microsoft.Win32.FileDialog f = S(a, "type") is "save" or "pdf" ? new Microsoft.Win32.SaveFileDialog() : new Microsoft.Win32.OpenFileDialog();
            if (S(a, "type") == "image") f.Filter = L.T("Bilder", "Images") + "|*.png;*.jpg;*.jpeg;*.bmp";
            if (S(a, "type") == "pdf") { f.Filter = "PDF|*.pdf"; f.DefaultExt = ".pdf"; f.FileName = S(a, "name"); }
            if (S(a, "type") == "vbs") f.Filter = L.T("SAP-Skript", "SAP script") + "|*.vbs";
            return f.ShowDialog() == true ? f.FileName : null;
        });
        _agents = new(() => new(this));
    }

    /// <summary>Saves what is open, puts the new version in place and ends. When something is in the way, everything goes on as before.</summary>
    async Task Restart()
    {
        if (Window is not { } w) return;
        if (_aside > 0 || !Runs.TryClose()) throw new FlowException(L.T("Gerade läuft ein Flow oder eine Aufnahme. Starte danach neu.", "A flow or a recording is running. Restart afterwards."));
        var done = false;
        try
        {
            if (!await Leave()) return;
            await Updates.Replace(exe => Updates.Launch(exe, w.Hidden()));
            done = true;
        }
        finally { if (!done) Runs.Reopen(); }
        w.End();
    }

    void Free() { if (Runs.Busy) throw new FlowException(L.T("Bitte erst den laufenden Flow beenden.", "Please finish the running flow first.")); }

    /// <summary>Starts in the tray when Windows starts, only for this user.</summary>
    static bool Autostart
    {
        get { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey); return Starts(k?.GetValue("AblaufPilot") as string, Environment.ProcessPath!); }
        set { using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey); if (value) k.SetValue("AblaufPilot", "\"" + Environment.ProcessPath + "\" --tray"); else if (Autostart) k.DeleteValue("AblaufPilot", false); }
    }
    /// <summary>Another copy may have set the entry, then Windows starts that one.</summary>
    internal static bool Starts(string? entry, string exe) => entry is not null && entry.StartsWith('"') && entry.Split('"')[1].Equals(exe, StringComparison.OrdinalIgnoreCase);
    /// <summary>A portable EXE may have been moved since the autostart was set. Another copy that still exists keeps its entry.</summary>
    static void Follow()
    {
        if (Home.Given) return;
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
        if (k?.GetValue("AblaufPilot") is string v && v.StartsWith('"') && !File.Exists(v.Split('"')[1])) Autostart = true;
    }
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static object Flows() => Host.Store.List().OrderByDescending(f => f.Modified).Select(f => new { name = f.Name, description = f.Description, steps = f.Steps, modified = f.Modified });

    /// <summary>Request {id, method, args} in, {id, result} or {id, error} out.</summary>
    public async Task<string> Handle(string json)
    {
        var id = 0;
        try
        {
            using var d = JsonDocument.Parse(json, new() { MaxDepth = Paths.Json.MaxDepth });
            id = d.RootElement.GetProperty("id").GetInt32();
            var m = d.RootElement.GetProperty("method").GetString()!;
            if (!_m.TryGetValue(m, out var f)) throw new FlowException("Unknown method " + m);
            var a = d.RootElement.TryGetProperty("args", out var x) && x.ValueKind == JsonValueKind.Object ? x : JsonDocument.Parse("{}").RootElement;
            return JsonSerializer.Serialize(new { id, result = await f(a) }, Paths.Json);
        }
        catch (Exception e) { return JsonSerializer.Serialize(new { id, error = Runner.Describe(e) }, Paths.Json); }
    }
}
