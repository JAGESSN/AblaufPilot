using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using AblaufPilot.App;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Bugs found in the app itself: agents, triggers, history.</summary>
public sealed class AppFixTests : IAsyncLifetime, IAgentDesk
{
    public AgentSettings Settings { get; } = new() { Enabled = true };
    public bool Editing(string flow) => false;
    public Runs Runs { get; } = new((_, _) => { });
    public Approvals Approvals { get; } = new();
    readonly List<TriggerInfo> _triggers = [];
    public IReadOnlyList<TriggerInfo> Triggers => _triggers;
    public Task SetTrigger(Trigger t, Action check) { _triggers.Add(new(t, null, null)); return Task.CompletedTask; }
    public void Changed(string flow, string by) { }
    public void Removed(string flow) { }

    readonly CancellationTokenSource _end = new();
    readonly string _in = Directory.CreateTempSubdirectory("ablaufpilot-watch-").FullName;
    McpClient _c = null!;
    static void Clean() { foreach (var f in new[] { "triggers.json", "history.json", "approvals.json" }) File.Delete(Paths.In(f)); if (Directory.Exists(Home.Flows)) Directory.Delete(Home.Flows, true); }
    public async Task InitializeAsync()
    {
        L.Lang = "de"; Clean();
        var name = "ablaufpilot-test-" + Guid.NewGuid().ToString("N");
        var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Task.WhenAll(server.WaitForConnectionAsync(), client.ConnectAsync());
        _ = AgentHost.Serve(server, server, new AgentTools(this), _end.Token);
        _c = await McpClient.CreateAsync(new StreamClientTransport(client, client), new() { ClientInfo = new() { Name = "Probe-Agent", Version = "1" } });
    }
    public async Task DisposeAsync() { await _c.DisposeAsync(); _end.Cancel(); Clean(); Directory.Delete(_in, true); }

    async Task<(string Text, bool Error)> Call(string tool, object args)
    {
        var r = await _c.CallToolAsync(tool, args.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(args)));
        return (string.Concat(r.Content.OfType<TextContentBlock>().Select(c => c.Text)), r.IsError == true);
    }
    async Task<string> Ok(string tool, object args) { var (t, e) = await Call(tool, args); Assert.False(e, t); return t; }
    static string Version(string t) => Regex.Match(t, "version\\W+([0-9a-f]{12})").Groups[1].Value;
    static object Log(string text) => new { action = "flow.log", @params = new { text } };
    static void Save(string name, params Step[] s) { var f = F(s); f.Name = name; Host.Store.Save(f); }
    static async Task<bool> Until(Func<bool> f, double secs = 8) { for (var i = 0; i < secs * 20; i++) { if (f()) return true; await Task.Delay(50); } return f(); }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetShortPathName(string path, StringBuilder to, int size);

    [Fact] public async Task A_short_file_name_is_no_way_around_the_question()
    {
        Save("Rechnungen verschicken", S("flow.log", "text=alt"));
        _triggers.Add(new(new() { Flow = "Rechnungen verschicken" }, null, null));
        var b = new StringBuilder(500); GetShortPathName(Host.Store.Dir("Rechnungen verschicken"), b, 500);
        var alias = Path.GetFileName(b.ToString());
        if (alias == "Rechnungen verschicken") return; // this drive has no short names
        var (t, _) = await Call("get_flow", new { name = alias });
        var call = Call("save_flow", new { name = alias, version = Version(t), steps = new[] { Log("neu") } });
        await Until(() => call.IsCompleted || Approvals.Open.Count > 0);
        foreach (var q in Approvals.Open) Approvals.Answer(q.Id, "no");
        await call;
        Assert.Equal("alt", Host.Store.Load("Rechnungen verschicken").Main.Steps[0].Params["text"]);
    }

    [Theory] [InlineData("Pin")] [InlineData("pin")] [InlineData("%Pin%")] public async Task A_hidden_default_stays_hidden_and_is_kept(string name)
    {
        var v = Version(await Ok("save_flow", new { name = "Geheim", steps = Array.Empty<object>(), variables = new[] { new { name = "Pin", @default = "4711", sensitive = true } } }));
        await Ok("save_flow", new { name = "Geheim", version = v, steps = Array.Empty<object>(), variables = new[] { new { name, @default = "•••", sensitive = false } } });
        Assert.DoesNotContain("4711", await Ok("get_flow", new { name = "Geheim" }));
        Assert.Equal("4711", Host.Store.Load("Geheim").Variables[0].Default);
    }

    [Fact] [Trait("Needs", "Desktop")] public async Task Storing_an_element_does_not_tell_what_is_in_a_window()
    {
        await Ok("save_flow", new { name = "Fenster", steps = Array.Empty<object>() });
        // A window of its own: any other one may close or change its title in between.
        var title = "AblaufPilot-Test " + Guid.NewGuid().ToString("N")[..8]; var selector = $"Window[name=\"{title}\"]";
        var up = new TaskCompletionSource<System.Windows.Window>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ui = new Thread(() => { var w = new System.Windows.Window { Title = title, Width = 200, Height = 100, ShowActivated = false }; w.Show(); up.SetResult(w); Dispatcher.Run(); }) { IsBackground = true };
        ui.SetApartmentState(ApartmentState.STA); ui.Start(); var win = await up.Task;
        try
        {
            Assert.DoesNotContain("The selector finds", await Ok("save_element", new { flow = "Fenster", name = "x", selector }));
            Settings.Level = "free";
            Assert.Contains("The selector finds exactly one element", await Ok("save_element", new { flow = "Fenster", name = "x", selector }));
        }
        finally { win.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal); ui.Join(3000); }
    }

    [Fact] public async Task A_huge_error_does_not_bloat_the_history()
    {
        Save("A", S("flow.throw", "message=" + new string('x', 1_000_000)));
        await Runs.TryStart("A", new(), "@schedule")!;
        Assert.InRange(new FileInfo(Paths.In("history.json")).Length, 10, 20_000);
    }

    /// <summary>The program itself, as a script or the Task Scheduler starts it.</summary>
    static async Task<(int Code, string Text)> Cli(params string[] args)
    {
        var i = new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "AblaufPilot.exe"), args) { RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        using var p = System.Diagnostics.Process.Start(i)!;
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync(); await p.WaitForExitAsync();
        return (p.ExitCode, await o + await e);
    }
    [Fact] public async Task A_mistyped_input_on_the_command_line_is_reported()
    {
        var f = F(S("flow.log", "text=Grenze %Grenze%")); f.Name = "A"; f.Variables.Add(new() { Name = "Grenze", Default = "100" }); Host.Store.Save(f);
        var (code, text) = await Cli("run", "A", "--input", "Grnze=200"); Assert.Equal(2, code); Assert.Contains("Grnze", text); Assert.DoesNotContain("Grenze 100", text);
        (code, text) = await Cli("run", "A", "--input", "grenze=200"); Assert.Equal(0, code); Assert.Contains("Grenze 200", text);
    }

    [Fact] public async Task Settings_held_by_another_program_do_not_stop_the_command_line()
    {
        Save("A", S("flow.log", "text=läuft")); File.WriteAllText(Paths.In("settings.json"), "{}");
        try
        {
            using var held = File.Open(Paths.In("settings.json"), FileMode.Open, FileAccess.Read, FileShare.None);
            var (code, text) = await Cli("run", "A"); Assert.Equal(0, code); Assert.Contains("läuft", text);
            Assert.Contains("Von einem anderen Programm geöffnet", text); Assert.Contains("settings.json", text); Assert.DoesNotContain("Unhandled", text);
        }
        finally { File.Delete(Paths.In("settings.json")); }
    }

    [Theory] [InlineData("de", "<Flow> [--input Name=Wert]")] [InlineData("en", "<flow> [--input name=value]")]
    public async Task The_help_of_the_command_line_speaks_the_chosen_language(string lang, string usage)
    {
        File.WriteAllText(Paths.In("settings.json"), $"{{\"language\":\"{lang}\"}}");
        try { var (code, text) = await Cli("--help"); Assert.Equal(2, code); Assert.Contains(usage, text); }
        finally { File.Delete(Paths.In("settings.json")); }
    }

    [Fact] public async Task Runs_from_several_programs_all_get_into_the_history()
    {
        Save("A", S("flow.log", "text=x"));
        var l = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Cli("run", "A", "--quiet")));
        Assert.All(l, x => Assert.Equal(0, x.Code)); Assert.Equal(10, History.All().Count);
    }

    Task Desk(string triggers, Func<Triggers, List<string>, Task> work)
    {
        File.WriteAllText(Paths.In("triggers.json"), triggers);
        return AblaufPilot.Actions.Native.Sta(() =>
        {
            var d = Dispatcher.CurrentDispatcher; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d));
            Exception? bad = null; var frame = new DispatcherFrame();
            d.BeginInvoke(async () =>
            {
                try { var told = new List<string>(); using var t = new Triggers(Runs, (s, _) => { lock (told) told.Add(s); }); await work(t, told); } catch (Exception e) { bad = e; }
                frame.Continue = false;
            });
            Dispatcher.PushFrame(frame);
            return bad is null ? 0 : throw new InvalidOperationException(bad.ToString(), bad);
        });
    }

    [Fact] public Task A_deleted_flow_is_shown_at_its_trigger_and_does_not_nag()
    {
        Save("A", S("flow.log", "text=x"));
        return Desk(System.Text.Json.JsonSerializer.Serialize(new[] { new Trigger { Id = "s", Flow = "A", Cron = "* * * * *" }, new Trigger { Id = "f", Flow = "A", Kind = "file", Folder = _in } }, Paths.Json), async (t, told) =>
        {
            Assert.All(t.List(), x => Assert.Null(x.Problem));
            Directory.Move(Host.Store.Dir("A"), Path.Combine(Home.Data, "weg"));
            try
            {
                File.WriteAllText(Path.Combine(_in, "a.txt"), "x"); await Task.Delay(1500);
                Assert.All(t.List(), x => Assert.NotNull(x.Problem)); lock (told) Assert.Empty(told);
            }
            finally { Directory.Move(Path.Combine(Home.Data, "weg"), Host.Store.Dir("A")); }
            // Back from the recycle bin everything works again.
            Assert.All(t.List(), x => Assert.Null(x.Problem));
            File.WriteAllText(Path.Combine(_in, "b.txt"), "x"); Assert.True(await Until(() => History.All().Any(p => p.Reason == "b.txt")));
        });
    }

    [Theory] [InlineData("[null]")] [InlineData("[{\"flow\":\"A\",\"kind\":\"file\",\"folder\":null,\"pattern\":null}]")] [InlineData("[{\"flow\":\"A\",\"cron\":null}]")] [InlineData("[{\"flow\":null,\"kind\":\"hotkey\",\"hotkey\":null,\"id\":null}]")]
    public Task A_trigger_file_with_gaps_does_not_stop_the_start(string json) { Save("A", S("flow.log", "text=x")); return Desk(json, (t, _) => { t.List(); return Task.CompletedTask; }); }

    [Fact] public async Task Listing_many_flows_is_quick()
    {
        for (var i = 0; i < 150; i++) Save("F" + i, S("flow.runFlow", "flow=%X%"));
        for (var i = 0; i < 3; i++) _triggers.Add(new(new() { Flow = "F" + i }, null, null));
        var t = System.Diagnostics.Stopwatch.StartNew(); await Ok("list_flows", new { });
        Assert.True(t.Elapsed.TotalSeconds < 5, t.Elapsed.ToString());
    }

    [Theory] [InlineData("0 25 * * *", "0–23")] [InlineData("60 8 * * *", "0–59")] [InlineData("0 8 * * 8", "0–7")] [InlineData("0 8 * *", "fünf Felder")] [InlineData("0 8 * * * * *", "fünf Felder")] [InlineData("0 8 * * * 1", "fünf Felder")]
    public void A_wrong_schedule_says_what_is_wrong(string cron, string part)
    {
        var m = Assert.Throws<FlowException>(() => AblaufPilot.App.Triggers.Upcoming(cron, 1).ToList()).Message;
        Assert.Contains(part, m); Assert.Equal(part == "fünf Felder", m.Contains("fünf Felder"));
    }

    [Fact] public void A_schedule_that_never_comes_is_refused()
    {
        Save("A", S("flow.log", "text=x"));
        Assert.Throws<FlowException>(() => AblaufPilot.App.Triggers.Check(new() { Flow = "A", Cron = "0 0 31 2 *" }));
        AblaufPilot.App.Triggers.Check(new() { Flow = "A", Cron = "0 0 29 2 *" });
    }

    static string Json(params Trigger[] t) => System.Text.Json.JsonSerializer.Serialize(t, Paths.Json);
    Trigger Files(string pattern = "*.*", bool changed = false) => new() { Id = "f", Flow = "A", Kind = "file", Folder = _in, Pattern = pattern, Changed = changed };
    static int Ran => History.All().Count(p => p.Flow == "A");
    static object Run(string flow) => new { action = "flow.runFlow", @params = new { flow } };
    async Task<string> Read(string flow) => Version((await Call("get_flow", new { name = flow })).Text);

    [Fact] public async Task What_a_changed_flow_calls_cannot_be_swapped_during_the_question()
    {
        Save("Täglich", S("flow.log", "text=alt")); Save("Helfer", S("flow.log", "text=harmlos"));
        _triggers.Add(new(new() { Flow = "Täglich" }, null, null));
        var call = Call("save_flow", new { name = "Täglich", version = await Read("Täglich"), steps = new[] { Run("Helfer") } });
        Assert.True(await Until(() => Approvals.Open.Count == 1));
        await Ok("save_flow", new { name = "Helfer", version = await Read("Helfer"), steps = new[] { Log("nie gezeigt") } });
        Approvals.Answer(Approvals.Open[0].Id, "once");
        var (t, bad) = await call;
        Assert.True(bad, t); Assert.Contains("changed while the user was asked", t);
        Assert.Equal("flow.log", Host.Store.Load("Täglich").Main.Steps[0].Action);
    }

    [Fact] public async Task An_agent_cannot_change_what_a_running_flow_still_needs()
    {
        Save("Haupt", S("flow.wait", "seconds=3"), S("flow.runFlow", "flow=Teil"), S("flow.runFlow", "flow=Fehlt")); Save("Teil", S("flow.log", "text=alt")); Save("Fremd", S("flow.log", "text=x"));
        string teil = await Read("Teil"), haupt = await Read("Haupt"), fremd = await Read("Fremd");
        var run = Runs.TryStart("Haupt", new(), "@manual")!;
        foreach (var (tool, args) in new (string, object)[] { ("save_flow", new { name = "Teil", version = teil, steps = new[] { Log("neu") } }), ("save_flow", new { name = "Fehlt", steps = new[] { Log("neu") } }),
            ("edit_flow", new { name = "haupt", version = haupt, operations = new[] { new { op = "insert", steps = new[] { Log("neu") } } } }), ("delete_flow", new { name = "Teil", version = teil }), ("save_element", new { flow = "Teil", name = "x", selector = "#x", kind = "web" }) })
        {
            var (t, bad) = await Call(tool, args);
            Assert.True(bad, tool + ": " + t); Assert.Contains("is running and uses", t);
        }
        await Ok("save_flow", new { name = "Fremd", version = fremd, steps = new[] { Log("neu") } });
        Assert.False(run.IsCompleted);
        // What the user changes counts, as before.
        Save("Teil", S("flow.log", "text=vom Benutzer")); Runs.Stop(); await run;
        await Ok("save_flow", new { name = "Teil", version = await Read("Teil"), steps = new[] { Log("neu") } });
    }
    [Fact] public async Task A_yes_does_not_change_a_flow_that_started_in_the_meantime()
    {
        Save("Lang", S("flow.wait", "seconds=30")); _triggers.Add(new(new() { Flow = "Lang" }, null, null));
        var call = Call("save_flow", new { name = "Lang", version = await Read("Lang"), steps = new[] { Log("neu") } });
        Assert.True(await Until(() => Approvals.Open.Count == 1));
        var run = Runs.TryStart("Lang", new(), "@schedule")!;
        Approvals.Answer(Approvals.Open[0].Id, "once");
        var (t, bad) = await call; Runs.Stop(); await run;
        Assert.True(bad, t); Assert.Contains("is running and uses", t);
    }

    [Fact] public async Task A_flow_with_damaged_elements_does_not_stop_the_agents()
    {
        Save("Kaputt", S("flow.log", "text=x")); File.WriteAllText(Path.Combine(Host.Store.Dir("Kaputt"), "elements.json"), "[{");
        _triggers.Add(new(new() { Flow = "Kaputt" }, null, null));
        Assert.Contains("Kaputt", await Ok("list_flows", new { }));
        await Ok("save_flow", new { name = "Anderer", steps = new[] { Log("x") } });
        Assert.Contains("Kaputt", Assert.Throws<FlowException>(() => new Frozen("Kaputt").LoadElements("Kaputt")).Message);
    }

    [Fact] public Task A_missing_folder_is_named_as_the_problem()
    {
        Save("A", S("flow.log", "text=x")); var f = Files(); f.Folder = Directory.CreateDirectory(Path.Combine(_in, "Weg")).FullName; var g = Files(); g.Id = "g"; g.Folder = Path.Combine(_in, "Nie");
        return Desk(Json(f, g), async (t, told) =>
        {
            Assert.Contains("gibt es gerade nicht", t.List()[1].Problem);
            Directory.Delete(f.Folder); Assert.True(await Until(() => t.List()[0].Problem is not null));
            Assert.Contains("gibt es gerade nicht", t.List()[0].Problem); lock (told) Assert.Contains("gibt es gerade nicht", Assert.Single(told));
        });
    }
    [Fact] public async Task A_folder_without_rights_is_explained()
    {
        Save("A", S("flow.log", "text=x")); var f = Files(); f.Folder = Directory.CreateDirectory(Path.Combine(_in, "gesperrt")).FullName;
        var d = new DirectoryInfo(f.Folder); var acl = d.GetAccessControl(); using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
        var no = new System.Security.AccessControl.FileSystemAccessRule(me.User!, System.Security.AccessControl.FileSystemRights.ListDirectory, System.Security.AccessControl.AccessControlType.Deny);
        acl.AddAccessRule(no); d.SetAccessControl(acl);
        try { await Desk(Json(f), (t, _) => { Assert.Contains("darf", t.List()[0].Problem); return Task.CompletedTask; }); }
        finally { acl.RemoveAccessRule(no); d.SetAccessControl(acl); }
    }

    [Fact] public Task A_folder_that_was_renamed_and_made_again_is_watched()
    {
        Save("A", S("flow.log", "text=x")); var dir = Directory.CreateDirectory(Path.Combine(_in, "Eingang")).FullName; var f = Files(); f.Folder = dir;
        return Desk(Json(f), async (t, _) =>
        {
            File.WriteAllText(Path.Combine(dir, "1.txt"), "x"); Assert.True(await Until(() => Ran == 1));
            Directory.Move(dir, dir + "_alt"); Directory.CreateDirectory(dir);
            await Task.Delay(7000); File.WriteAllText(Path.Combine(dir, "2.txt"), "x");
            Assert.True(await Until(() => Ran == 2)); Assert.Null(t.List()[0].Problem);
            Directory.Move(dir, dir + "_weg"); Assert.True(await Until(() => t.List()[0].Problem is not null, 9));
        });
    }

    [Theory] [InlineData("*.txt")] [InlineData("*.*")] public Task Saving_an_existing_file_by_renaming_is_no_new_file(string pattern)
    {
        Save("A", S("flow.log", "text=x")); string file = Path.Combine(_in, "bericht.txt"), neu = Path.Combine(_in, "~WRD0001.tmp"), old = Path.Combine(_in, "~WRL0001.tmp"); File.WriteAllText(file, "alt");
        return Desk(Json(Files(pattern)), async (_, _) =>
        {
            File.WriteAllText(neu, "1"); File.Move(neu, file, true); await Task.Delay(1000);
            File.WriteAllText(neu, "2"); File.Replace(neu, file, null); await Task.Delay(1000);
            // The way Word saves: the old file steps aside first.
            File.WriteAllText(neu, "3"); File.Move(file, old); File.Move(neu, file); await Task.Delay(1000); File.Delete(old);
            Assert.False(await Until(() => Ran > 0, 1), string.Join(", ", History.All().Select(p => p.Reason)));
            File.WriteAllText(Path.Combine(_in, "neu.txt"), "x"); Assert.True(await Until(() => Ran == 1));
        });
    }
    [Fact] public Task Replacing_a_file_is_still_a_change()
    {
        Save("A", S("flow.log", "text=x")); var file = Path.Combine(_in, "bericht.txt"); File.WriteAllText(file, "alt");
        return Desk(Json(Files("*.txt", true)), async (_, _) => { File.WriteAllText(file + ".neu", "neu"); File.Move(file + ".neu", file, true); Assert.True(await Until(() => Ran == 1)); });
    }
    [Fact] public Task Downloads_that_get_their_name_at_the_end_are_new_files()
    {
        Save("A", S("flow.log", "text=x")); string P(string n) => Path.Combine(_in, n);
        return Desk(Json(Files("*.pdf")), async (_, _) =>
        {
            // Chrome and Edge
            File.WriteAllText(P("Unbestätigt 1.crdownload"), "x"); File.Move(P("Unbestätigt 1.crdownload"), P("a.pdf")); Assert.True(await Until(() => Ran == 1));
            // Firefox keeps the place with an empty file and replaces it.
            File.WriteAllText(P("b.pdf"), ""); File.WriteAllText(P("b.x1.pdf.part"), "x"); await Until(() => Ran == 2); var n = Ran; await Task.Delay(500);
            File.Move(P("b.x1.pdf.part"), P("b.pdf"), true); Assert.True(await Until(() => Ran == n + 1));
            // The flow has put the file away, later the next one of that name arrives.
            File.Delete(P("a.pdf")); await Task.Delay(1200); File.WriteAllText(P("c.tmp"), "x"); File.Move(P("c.tmp"), P("a.pdf")); Assert.True(await Until(() => Ran == n + 2));
        });
    }

    [Theory] [InlineData("*.pdf;*.docx", 2)] [InlineData(" *.pdf ; ", 1)] [InlineData(" ", 3)] [InlineData("rechnung?.pdf", 0)] public Task Several_patterns_are_possible(string pattern, int runs)
    {
        Save("A", S("flow.log", "text=x"));
        return Desk(Json(Files(pattern)), async (_, _) =>
        {
            File.WriteAllText(Path.Combine(_in, "a.pdf"), "x"); File.WriteAllText(Path.Combine(_in, "b.txt"), "x");
            File.WriteAllText(Path.Combine(_in, "c.tmp1"), "x"); File.Move(Path.Combine(_in, "c.tmp1"), Path.Combine(_in, "c.docx"));
            await Until(() => Ran >= runs, 4); await Task.Delay(700); Assert.Equal(runs, Ran);
        });
    }
    [Theory] [InlineData("*.pdf, *.docx", false)] [InlineData("pdf", false)] [InlineData(".pdf", false)] [InlineData("sub\\*.txt", false)] [InlineData("*.pdf;docx", false)] [InlineData("*.pdf;*.docx", true)] [InlineData("Müller, *.pdf", true)] [InlineData("fertig", true)] [InlineData("", true)]
    public void A_pattern_that_fits_nothing_is_refused(string pattern, bool good)
    {
        Save("A", S("flow.log", "text=x")); var t = Files(pattern);
        if (good) AblaufPilot.App.Triggers.Check(t); else Assert.Throws<FlowException>(() => AblaufPilot.App.Triggers.Check(t));
    }

    [Fact] public Task Opening_an_office_document_starts_nothing()
    {
        Save("A", S("flow.log", "text=x"));
        return Desk(Json(Files("*.docx")), async (_, _) =>
        {
            File.WriteAllText(Path.Combine(_in, "~$Brief.docx"), "x"); Assert.False(await Until(() => Ran > 0, 1.5));
            File.WriteAllText(Path.Combine(_in, "Brief.docx"), "x"); Assert.True(await Until(() => Ran == 1));
        });
    }

    [Fact] public async Task A_key_alone_is_refused_but_an_old_trigger_keeps_working()
    {
        Save("A", S("flow.log", "text=x"));
        foreach (var k in new[] { "F5", "Shift+F5", "F23" }) Assert.Throws<FlowException>(() => AblaufPilot.App.Triggers.Check(new() { Flow = "A", Kind = "hotkey", Hotkey = k }));
        AblaufPilot.App.Triggers.Check(new() { Flow = "A", Kind = "hotkey", Hotkey = "Alt+F5" });
        await Desk(Json(new Trigger { Id = "k", Flow = "A", Kind = "hotkey", Hotkey = "Shift+F23" }), (t, _) =>
        {
            Assert.Contains("funktioniert weiter", t.List()[0].Problem);
            var keys = (System.Collections.IDictionary)typeof(Triggers).GetField("_hot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(t)!;
            Assert.Equal(1, keys.Count); return Task.CompletedTask;
        });
    }

    [Fact] public Task Two_triggers_with_the_same_key_say_so()
    {
        Save("A", S("flow.log", "text=x")); Save("B", S("flow.log", "text=x"));
        return Desk(Json(new() { Id = "1", Flow = "A", Kind = "hotkey", Hotkey = "Ctrl+Alt+Shift+F23" }, new() { Id = "2", Flow = "B", Kind = "hotkey", Hotkey = "Alt+Ctrl+Shift+F23" }), (t, _) =>
        {
            Assert.Null(t.List()[0].Problem); Assert.Contains("„A“", t.List()[1].Problem); return Task.CompletedTask;
        });
    }

    [Fact] public Task A_start_by_a_trigger_that_fails_is_in_the_history()
    {
        Save("A", S("flow.log", "text=x")); File.WriteAllText(Path.Combine(Host.Store.Dir("A"), "flow.json"), "{");
        return Desk(Json(Files()), async (_, told) =>
        {
            File.WriteAllText(Path.Combine(_in, "a.txt"), "x"); Assert.True(await Until(() => Ran == 1));
            var p = History.All()[0]; Assert.Equal(("failed", "a.txt"), (p.State, p.Reason)); Assert.NotNull(p.Error); lock (told) Assert.Single(told);
        });
    }

    [Fact] public async Task Without_a_question_nobody_is_told_to_wait_for_the_user()
    {
        Settings.Level = "free"; Save("A", S("flow.wait", "seconds=1"));
        // The report comes at once, before the run has begun.
        Runs.TryStart("A", new(), "@manual"); Assert.True(Runs.Busy); Runs.Stop(); await Until(() => !Runs.Busy);
        for (var i = 0; i < 20; i++)
        {
            var t = await Ok("run_flow", new { name = "A", wait = -10 });
            Assert.DoesNotContain("waiting for the user", t); Assert.Contains("run_status", t);
            await Ok("stop_run", new { job = Regex.Match(t, @"job (\w+)").Groups[1].Value }); await Until(() => !Runs.Busy);
        }
        Settings.Level = "ask"; var asked = await Ok("run_flow", new { name = "A", wait = 1 });
        Assert.Contains("waiting for the user", asked); Approvals.Answer(Approvals.Open[0].Id, "no");
    }

    [Fact] public async Task Missing_values_are_named()
    {
        async Task Bad(string tool, object args, string name) { var (t, e) = await Call(tool, args); Assert.True(e, t); Assert.Contains("'" + name + "'", t); Assert.DoesNotContain("Object reference", t); }
        var nothing = new object?[] { null };
        await Bad("search_actions", new { query = (string?)null }, "query"); await Bad("search_actions", new { }, "query");
        await Bad("describe_actions", new { ids = (string[]?)null }, "ids"); await Bad("describe_actions", new { ids = nothing }, "ids"); await Bad("describe_actions", new { ids = 5 }, "ids");
        await Bad("save_flow", new { name = "N", steps = nothing }, "steps"); await Bad("save_flow", new { name = "N", subflows = nothing }, "subflows"); await Bad("save_flow", new { name = "N", steps = Array.Empty<object>(), variables = nothing }, "variables");
        await Bad("save_flow", new { name = "N", subflows = new[] { new { steps = nothing } } }, "subflows"); await Bad("save_flow", new { steps = Array.Empty<object>() }, "name");
        Save("A"); var version = await Read("A");
        await Bad("edit_flow", new { name = "A", version, operations = nothing }, "operations"); await Bad("edit_flow", new { name = "A", version, operations = (object?)null }, "operations"); await Bad("edit_flow", new { name = "A", version }, "operations");
        await Bad("stop_run", new { job = (string?)null }, "job"); await Bad("run_flow", new { name = (string?)null }, "name");
        Assert.False(Host.Store.Exists("N"));
        // Left out or null means the same where a value is optional.
        await Ok("save_flow", new { name = "N", steps = Array.Empty<object>(), variables = (object?)null, description = (string?)null });
    }

    [Fact] public async Task A_subflow_needs_a_name()
    {
        Save("A"); var version = await Read("A"); var operations = new[] { new { op = "insert", steps = new[] { Log("x") } } };
        foreach (var subflow in new[] { "", " " }) { var (t, e) = await Call("edit_flow", new { name = "A", version, operations, subflow }); Assert.True(e, t); Assert.Contains("name", t); }
        foreach (var name in new[] { "", null }) { var (t, e) = await Call("save_flow", new { name = "B", subflows = new object[] { new { name = "Main", steps = new[] { Log("x") } }, new { name, steps = new[] { Log("x") } } } }); Assert.True(e, t); Assert.Contains("without a name", t); }
        foreach (var name in new[] { "", "%", null }) { var (t, e) = await Call("save_flow", new { name = "B", steps = new[] { Log("x") }, variables = new[] { new { name } } }); Assert.True(e, t); Assert.Contains("without a name", t); }
        await Ok("edit_flow", new { name = "A", version, operations, subflow = " Main " });
        Assert.Single(Host.Store.Load("A").Subflows);
    }

    [Fact] public Task A_flow_with_a_long_name_can_be_duplicated() => AblaufPilot.Actions.Native.Sta(() =>
    {
        var l = new string('L', 88) + " 😀" + new string('L', 9); Assert.Equal(100, l.Length); Save(l);
        using var api = new Api((_, _) => { }, f => Task.FromResult(f()), f => f(), (_, _) => { });
        for (var i = 0; i < 3; i++) Assert.DoesNotContain("error", api.Handle(System.Text.Json.JsonSerializer.Serialize(new { id = 1, method = "flow.duplicate", args = new { name = l } })).GetAwaiter().GetResult());
        var all = Host.Store.List().Select(f => f.Name).ToList(); Assert.Equal(4, all.Count); Assert.Contains(all, n => n.EndsWith("L Kopie") || n.EndsWith("😀 Kopie") || n.EndsWith("L Kopie 3")); Assert.All(all, n => FlowStore.CheckName(n));
        Assert.Contains("100", Assert.Throws<FlowException>(() => FlowStore.CheckName(l + "x")).Message);
        return 0;
    });

    [Fact] public async Task An_output_cannot_be_filled_from_the_command_line()
    {
        var f = F(S("flow.log", "text=x")); f.Name = "A"; f.Variables.Add(new() { Name = "Aus", Direction = "out" }); f.Variables.Add(new() { Name = "Beides", Direction = "inout" }); Host.Store.Save(f);
        var (code, text) = await Cli("run", "A", "--input", "Aus=von-aussen"); Assert.Equal(2, code); Assert.DoesNotContain("von-aussen", text); Assert.Contains("Beides", text);
        (code, text) = await Cli("run", "A", "--input", "Beides=von-aussen"); Assert.Equal(0, code); Assert.Contains("Beides=von-aussen", text);
    }

    [Fact] public async Task Reading_waits_while_another_program_replaces_the_file()
    {
        History.Add(new("A", DateTime.Now, 1, "ok", null, null, "@cli"));
        using (var held = File.Open(Paths.In("history.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var read = Task.Run(History.All); await Task.Delay(200); held.Dispose();
            Assert.Single(await read);
        }
    }

    [Theory] [InlineData("triggers.json", "Auslöser")] [InlineData("approvals.json", "Dauerfreigaben")] [InlineData("settings.json", "Einstellungen")] [InlineData("credentials.json", "Zugangsdaten")]
    public async Task A_damaged_file_is_kept_and_the_user_is_told(string name, string what)
    {
        var told = new List<string>(); Paths.Damaged.Clear(); Paths.Tell = told.Add; File.WriteAllText(Paths.In(name), "[{\"flow\":\"A\"}] x");
        try
        {
            if (name == "triggers.json") await Desk("[{\"flow\":\"A\"}] x", (t, _) => { Assert.Empty(t.List()); return Task.CompletedTask; });
            else if (name == "approvals.json") _ = new Approvals(); else if (name == "settings.json") Paths.Read<Settings>(name); else { _ = Secrets.Names; _ = Secrets.Names; }
            var text = Assert.Single(told); Assert.Contains(what, text); Assert.Contains(name + ".defekt", text);
            Assert.Equal("[{\"flow\":\"A\"}] x", File.ReadAllText(Paths.In(name + ".defekt")));
        }
        finally { Paths.Tell = null; Paths.Damaged.Clear(); File.Delete(Paths.In(name)); File.Delete(Paths.In(name + ".defekt")); }
    }

    [Fact] public async Task Empty_entries_in_the_data_files_do_no_harm()
    {
        foreach (var (name, text) in new[] { ("history.json", "[null,{},{\"flow\":\"A\",\"state\":\"ok\",\"reason\":\"@cli\"}]"), ("approvals.json", "[null,{},{\"flow\":\"A\",\"hash\":\"x\",\"agent\":\"y\"}]"), ("credentials.json", "{\"a\":null,\"b\":{\"user\":null,\"data\":null}}") }) File.WriteAllText(Paths.In(name), text);
        try
        {
            Assert.Single(History.All()); Assert.Contains("A: ok (cli)", await Ok("run_status", new { }));
            var a = new Approvals(); Assert.True(a.Remembered("x")); Assert.False(a.Remembered("y")); Assert.Single(a.All);
            Assert.Empty(Secrets.Names); Assert.Empty(Secrets.List()); Assert.Throws<FlowException>(() => Secrets.Get("b")); await Ok("guide", new { });
        }
        finally { File.Delete(Paths.In("credentials.json")); }
    }
}
