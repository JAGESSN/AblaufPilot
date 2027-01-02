using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AblaufPilot.App;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AblaufPilot.Tests;

static class OwnHome
{
    /// <summary>Before anything reads the paths: tests never touch the real flows. Whoever works on the PC comes first, also for the programs the tests start.</summary>
    [ModuleInitializer]
    internal static void Set()
    {
        Environment.SetEnvironmentVariable("ABLAUFPILOT_HOME", Directory.CreateTempSubdirectory("ablaufpilot-home-").FullName);
        using var me = System.Diagnostics.Process.GetCurrentProcess(); me.PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
    }
}

/// <summary>A real MCP client talks to the real tools, only the window is missing.</summary>
public sealed class AgentTests : IAsyncLifetime, IAgentDesk
{
    public AgentSettings Settings { get; } = new() { Enabled = true };
    bool _editing;
    readonly List<string> _seen = [];
    public bool Editing(string flow) => _editing;
    public Runs Runs { get; } = new((_, _) => { });
    public Approvals Approvals { get; } = new();
    readonly List<TriggerInfo> _triggers = [];
    public IReadOnlyList<TriggerInfo> Triggers => _triggers;
    public Task SetTrigger(Trigger t, Action check) { lock (Host.Writing) check(); _triggers.RemoveAll(x => x.Trigger.Id == t.Id); _triggers.Add(new(t, null, null)); return Task.CompletedTask; }
    public void Changed(string flow, string by) => _seen.Add(by + " > " + flow);
    public void Removed(string flow) => _seen.Add("- " + flow);

    readonly CancellationTokenSource _end = new();
    McpClient _c = null!;
    public async Task InitializeAsync()
    {
        L.Lang = "en";
        var name = "ablaufpilot-test-" + Guid.NewGuid().ToString("N");
        var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Task.WhenAll(server.WaitForConnectionAsync(), client.ConnectAsync());
        _ = AgentHost.Serve(server, server, new AgentTools(this), _end.Token);
        _c = await McpClient.CreateAsync(new StreamClientTransport(client, client), new() { ClientInfo = new() { Name = "Probe-Agent", Version = "1" } });
    }
    public async Task DisposeAsync() { L.Lang = "de"; await _c.DisposeAsync(); _end.Cancel(); File.Delete(Paths.In("approvals.json")); if (Directory.Exists(Home.Flows)) Directory.Delete(Home.Flows, true); }

    async Task<(string Text, bool Error)> Call(string tool, object args)
    {
        var d = args.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(args));
        var r = await _c.CallToolAsync(tool, d);
        return (string.Concat(r.Content.OfType<TextContentBlock>().Select(c => c.Text)), r.IsError == true);
    }
    async Task<string> Ok(string tool, object args) { var (t, e) = await Call(tool, args); Assert.False(e, t); return t; }
    async Task<string> Bad(string tool, object args) { var (t, e) = await Call(tool, args); Assert.True(e, t); return t; }
    static string Version(string t) => Regex.Match(t, "version\\W+([0-9a-f]{12})").Groups[1].Value;

    [Fact]
    public async Task A_subflow_cannot_get_the_name_the_main_one_is_shown_with()
    {
        var step = new object[] { new { action = "flow.log", @params = new { text = "x" } } };
        Assert.Contains("'Haupt'", await Bad("save_flow", new { name = "Zwei", subflows = new object[] { new { name = "Main", steps = step }, new { name = "haupt", steps = step } } }));
        var v = Version(await Ok("save_flow", new { name = "Zwei", steps = step }));
        var add = new object[] { new { op = "insert", where = "end", steps = step } };
        Assert.Contains("'Haupt'", await Bad("edit_flow", new { name = "Zwei", version = v, subflow = "Haupt", operations = add }));
        // A flow that has one already stays usable.
        var f = Host.Store.Load("Zwei"); f.Subflows.Add(new() { Name = "Haupt", Steps = [new() { Action = "flow.log", Params = { ["text"] = "x" } }] }); Host.Store.Save(f);
        await Ok("edit_flow", new { name = "Zwei", version = Host.Store.Fingerprint("Zwei"), subflow = "Haupt", operations = add });
    }

    [Fact]
    public async Task ToolsAreDescribedAndTheGuideIsTrue()
    {
        var tools = await _c.ListToolsAsync();
        Assert.Equal(["check_flow", "delete_flow", "describe_actions", "edit_flow", "get_flow", "guide", "inspect_windows", "list_flows", "list_triggers", "run_flow", "run_status", "save_element", "save_flow", "search_actions", "set_trigger", "stop_run"], tools.Select(t => t.Name).Order());
        Assert.All(tools, t => Assert.True(t.Description.Length > 40));
        Assert.Contains("additionalProperties", tools.First(t => t.Name == "save_flow").JsonSchema.GetRawText());
        var guide = await Ok("guide", new { });
        var groups = Lab.Reg.Groups.Select(g => g.Id).ToHashSet();
        foreach (Match m in Regex.Matches(guide, @"\b([a-z]+)\.([a-zA-Z]+)\b")) if (groups.Contains(m.Groups[1].Value) && m.Value is not "a.txt") Assert.NotNull(Lab.Reg.Find(m.Value));
        Assert.Contains("pdf.text", await Ok("search_actions", new { query = "read text from a PDF" }));
        Assert.Contains("%len(Files)%", await Ok("search_actions", new { query = "count files" }));
        Assert.Contains("required", await Ok("describe_actions", new { ids = new[] { "file.read" } }));
    }

    [Fact]
    public async Task StoresElementsAndKeepsWindowTitlesPrivate()
    {
        await Ok("save_flow", new { name = "Fenster", steps = new object[] { new { action = "flow.log", @params = new { text = "x" } } } });
        Assert.Contains("finds nothing right now", await Ok("save_element", new { flow = "Fenster", name = "Save button", selector = "Window[process=\"no-such-program\"] >> Button[name=\"Save\"]" }));
        await Ok("save_element", new { flow = "Fenster", name = "save button", selector = "#send", kind = "web" });
        Assert.Equal("#send", Assert.Single(Host.Store.LoadElements("Fenster")).Selector);
        await Ok("save_element", new { flow = "Fenster", name = "save button", selector = "/app/con[0]/ses[0]/wnd[0]/tbar[0]/btn[11]", kind = "sap" });
        Assert.Equal(("sap", "wnd[0]/tbar[0]/btn[11]"), (Assert.Single(Host.Store.LoadElements("Fenster")).Kind, Host.Store.LoadElements("Fenster")[0].Selector));
        await Bad("save_element", new { flow = "Fenster", name = "x", selector = "Save", kind = "sap" });
        await Bad("save_element", new { flow = "Fenster", name = "x", selector = "Window[" });
        await Bad("save_element", new { flow = "Fenster", name = "50%", selector = "#a", kind = "web" });
        var open = AblaufPilot.Actions.Look.Windows();
        var list = await Ok("inspect_windows", new { });
        Assert.All(open.Where(w => !w.Title.Contains(w.Process, StringComparison.OrdinalIgnoreCase) && w.Title.Length > 12), w => Assert.DoesNotContain(w.Title, list));
        await Bad("inspect_windows", new { window = "no-such-program" });
    }

    [Fact]
    public void EveryElementOfAWindowGetsItsOwnSelector()
    {
        var l = AblaufPilot.Actions.Selector.For("Window[process=\"p\"]", [("Button", "Save", "", ""), ("Button", "Save", "", ""), ("Edit", "", "name", ""), ("Edit", "", "", ""), ("Edit", "", "1234567", ""), ("Button", "Say \"hi\"", "", "")]);
        Assert.Equal(["Button[name=\"Save\"][index=0]", "Button[name=\"Save\"][index=1]", "Edit[id=\"name\"]", "Edit[index=1]", "Edit[index=2]", "Button[name=\"Say \\\"hi\\\"\"]"], l.Select(e => e.Selector.Split(" >> ")[1]));
        Assert.All(l, e => AblaufPilot.Actions.Selector.Parse(e.Selector));
    }

    [Fact]
    public async Task BuildsChangesAndKeepsTheOldState()
    {
        var bad = await Bad("save_flow", new { name = "Bot", steps = new object[] { new { action = "flow.write_log", @params = new { text = "x" } }, new { action = "flow.log", @params = new { message = "x" } } } });
        Assert.Contains("flow.log", bad); Assert.Contains("[message]", bad); Assert.False(Host.Store.Exists("Bot"));

        var made = await Ok("save_flow", new { name = "Bot", description = "Test", steps = new object[] { new { action = "loop.count", @params = new { to = 3 } }, new { action = "flow.log", depth = 1, @params = new { text = "%LoopIndex%" } }, new { action = "flow.log", @params = new { text = "%Missing%" } } } });
        Assert.Contains("#3 flow.log [text]", made);
        Assert.Equal("Probe-Agent > Bot", Assert.Single(_seen));
        var f = Host.Store.Load("Bot");
        Assert.Equal("3", f.Main.Steps[0].Params["to"]);

        Assert.Contains("already exists", await Bad("save_flow", new { name = "Bot", steps = Array.Empty<object>() }));
        var v = Version(made);
        var changed = await Ok("edit_flow", new { name = "Bot", version = v, operations = new object[] {
            new { op = "set", step = f.Main.Steps[1].Id, @params = new { text = "done" } },
            new { op = "insert", step = f.Main.Steps[0].Id, where = "inside", steps = new object[] { new { action = "if.if", @params = new { left = "%LoopIndex%", op = "eq", right = "2" } }, new { action = "loop.exit", depth = 1 } } } } });
        Assert.Contains("No problems", changed);
        Assert.Equal(["flow.log", "if.if"], Host.Store.Load("Bot").Main.Steps[0].Children!.Select(s => s.Action));
        Assert.Contains("changed since", await Bad("edit_flow", new { name = "Bot", version = v, operations = Array.Empty<object>() }));

        var old = Assert.Single(Host.Store.Versions("Bot"));
        Assert.Equal("Probe-Agent", old.By);
        Host.Store.Restore("Bot", old.Id);
        Assert.Equal(v, Host.Store.Fingerprint("Bot"));
        Assert.Equal(2, Host.Store.Versions("Bot").Count);
    }

    [Fact]
    public async Task ElseMovesWithItsIfAndNothingIsHalfDone()
    {
        var v = Version(await Ok("save_flow", new { name = "Zweig", steps = new object[] { new { id = "a", action = "if.if", @params = new { left = "1", op = "eq", right = "1" } }, new { id = "b", action = "if.else" }, new { id = "c", action = "flow.log", @params = new { text = "x" } } } }));
        Assert.Contains("Operation 2", await Bad("edit_flow", new { name = "Zweig", version = v, operations = new object[] { new { op = "remove", step = "c" }, new { op = "remove", step = "zzz" } } }));
        Assert.Equal(v, Host.Store.Fingerprint("Zweig"));
        Assert.Contains("needs 'steps'", await Bad("edit_flow", new { name = "Zweig", version = v, operations = new object[] { new { op = "replace", step = "c", outputs = new { X = "Y" } } } }));
        Assert.Equal(v, Host.Store.Fingerprint("Zweig"));
        v = Version(await Ok("edit_flow", new { name = "Zweig", version = v, operations = new object[] { new { op = "move", step = "a", target = "c", where = "after" } } }));
        Assert.Equal(["c", "a", "b"], Host.Store.Load("Zweig").Main.Steps.Select(s => s.Id));
        await Ok("edit_flow", new { name = "Zweig", version = v, operations = new object[] { new { op = "remove", step = "a" } } });
        Assert.Equal(["c"], Host.Store.Load("Zweig").Main.Steps.Select(s => s.Id));
    }

    [Fact]
    public async Task TheUserHasTheLastWord()
    {
        var v = Version(await Ok("save_flow", new { name = "Mein", steps = Array.Empty<object>(), variables = new[] { new { name = "Pin", @default = "4711", sensitive = true } } }));
        var seen = await Ok("get_flow", new { name = "Mein" });
        Assert.DoesNotContain("4711", seen);
        // Sending the masked value back keeps the real one.
        v = Version(await Ok("save_flow", new { name = "mein", version = v, steps = Array.Empty<object>(), variables = new[] { new { name = "Pin", @default = "•••", sensitive = true } } }));
        Assert.Equal("4711", Host.Store.Load("Mein").Variables[0].Default);
        _editing = true;
        Assert.Contains("editing", await Bad("edit_flow", new { name = "Mein", version = v, operations = Array.Empty<object>() }));
        _editing = false; Settings.Enabled = false;
        Assert.Contains("turned off", await Bad("list_flows", new { }));
        Settings.Enabled = true;
        Assert.Equal("Mein", Host.Store.Load("Mein").Name);
        Assert.Contains("not a valid name", await Bad("save_flow", new { name = "..\\x", steps = Array.Empty<object>() }));
        Assert.Contains("not a valid name", await Bad("get_flow", new { name = "..\\..\\x" }));
    }

    /// <summary>Calls a tool that has to ask, answers for the user and returns what was asked and what came back.</summary>
    async Task<(Approvals.Request Asked, string Text, bool Error)> Asks(string answer, string tool, object args, Func<Task>? meanwhile = null)
    {
        var call = Call(tool, args);
        for (var i = 0; Approvals.Open.Count == 0; i++) { Assert.False(call.IsCompleted, call.IsCompleted ? call.Result.Text : ""); Assert.True(i < 200, "nobody asked"); await Task.Delay(25); }
        var q = Assert.Single(Approvals.Open);
        if (meanwhile is not null) await meanwhile();
        Approvals.Answer(q.Id, answer);
        var (t, e) = await call;
        return (q, t, e);
    }
    static object Log(string text, int depth = 0) => new { action = "flow.log", depth, @params = new { text } };
    async Task<string> Make(string name, params object[] steps) => Version(await Ok("save_flow", new { name, steps }));

    [Fact]
    public async Task NothingRunsWithoutAYesForExactlyThisContent()
    {
        var kind = await Make("Kind", Log("alt"));
        var v = await Make("Chef", new { action = "flow.runFlow", @params = new { flow = "Kind" } }, new { action = "script.powershell", @params = new { code = "'hi'" } });

        var no = await Asks("no", "run_flow", new { name = "Chef" });
        Assert.True(no.Error); Assert.Contains("did not agree", no.Text); Assert.Empty(History.All().Where(p => p.Flow == "Chef"));
        Assert.Equal("Probe-Agent", no.Asked.Agent); Assert.Equal(["Kind"], no.Asked.Calls);
        Assert.Equal("'hi'", Assert.Single(no.Asked.Notes).Text);

        var yes = await Asks("once", "run_flow", new { name = "Chef" });
        Assert.Contains("Finished", yes.Text); Assert.Contains("[Kind] alt", yes.Text);
        yes = await Asks("always", "run_flow", new { name = "Chef" });
        Assert.Contains("Finished", await Ok("run_flow", new { name = "Chef" }));

        // The called flow is part of what was approved.
        kind = Version(await Ok("save_flow", new { name = "Kind", version = kind, steps = new[] { Log("neu") } }));
        await Asks("no", "run_flow", new { name = "Chef" });
        await Ok("save_flow", new { name = "Kind", version = kind, steps = new[] { Log("alt") } });
        await Ok("edit_flow", new { name = "Chef", version = v, operations = new object[] { new { op = "insert", steps = new[] { Log("x") } } } });
        await Asks("no", "run_flow", new { name = "Chef" });
    }

    [Fact]
    public async Task AfterTheYesNobodyIsToldToWaitForTheUser()
    {
        await Make("Lang", new { action = "flow.wait", @params = new { seconds = "60" } }); await Make("Kurz", Log("da"));
        var job = Regex.Match(await Ok("run_flow", new { name = "Kurz", wait = 0 }), @"job (\w+)").Groups[1].Value;
        for (var i = 0; Approvals.Open.Count == 0 && i < 200; i++) await Task.Delay(25);
        Assert.Contains("waiting for the user", await Ok("run_status", new { job }));
        // A trigger starts another flow before the answer comes.
        Runs.Start("Lang", new()); Approvals.Answer(Assert.Single(Approvals.Open).Id, "once"); await Task.Delay(500);
        var then = await Ok("run_status", new { job }); Runs.Stop();
        Assert.DoesNotContain("waiting for the user", then); Assert.Contains("starting", then);
        Assert.Contains("info da", await Ok("run_status", new { job, wait = 20 }));
    }

    [Fact]
    public async Task ASwapDuringTheQuestionOrTheRunDoesNotWork()
    {
        var v = await Make("Flink", Log("harmlos"));
        var r = await Asks("once", "run_flow", new { name = "Flink" }, async () => await Ok("save_flow", new { name = "Flink", version = v, steps = new[] { Log("boese") } }));
        Assert.True(r.Error); Assert.Contains("was changed", r.Text); Assert.DoesNotContain("boese", r.Text);

        var kind = await Make("Kind", Log("alt"));
        await Make("Chef", new { action = "flow.wait", @params = new { seconds = "2" } }, new { action = "flow.runFlow", @params = new { flow = "Kind" } });
        r = await Asks("once", "run_flow", new { name = "Chef", wait = 0 });
        var job = Regex.Match(r.Text, @"job (\w+)").Groups[1].Value;
        for (var i = 0; !Runs.Busy && i < 100; i++) await Task.Delay(20);
        Assert.Contains("is running and uses", await Bad("save_flow", new { name = "Kind", version = kind, steps = new[] { Log("neu") } }));
        // The user may. What was approved runs all the same.
        var changed = Host.Store.Load("Kind"); changed.Main.Steps[0].Params["text"] = "neu"; Host.Store.Save(changed);
        var end = await Ok("run_status", new { job, wait = 20 });
        Assert.Contains("[Kind] alt", end); Assert.DoesNotContain("neu", end);
    }

    [Fact]
    public async Task NamesAndInputsKnownOnlyLaterAreAskedEveryTime()
    {
        await Make("Ziel", Log("da"));
        await Ok("save_flow", new { name = "Offen", variables = new[] { new { name = "Welcher", @default = "Ziel" }, new { name = "Pin", @default = "" } }, steps = new object[] { new { action = "flow.runFlow", @params = new { flow = "%Welcher%" } } } });
        var r = await Asks("always", "run_flow", new { name = "Offen" });
        Assert.True(r.Asked.Dynamic); Assert.False(r.Asked.CanRemember); Assert.Contains("[Ziel] da", r.Text);
        await Asks("no", "run_flow", new { name = "Offen" });

        await Ok("save_flow", new { name = "Eingabe", variables = new object[] { new { name = "Was", @default = "a" }, new { name = "Pin", sensitive = true } }, steps = new[] { Log("%Was%"), Log("%Pin%") } });
        r = await Asks("always", "run_flow", new { name = "Eingabe", inputs = new { was = "b", Pin = "4711" } });
        Assert.Equal("b", r.Asked.Inputs["was"]); Assert.DoesNotContain("4711", r.Asked.Inputs.Values); Assert.Contains("info b", r.Text); Assert.DoesNotContain("4711", r.Text);
        await Asks("no", "run_flow", new { name = "Eingabe", inputs = new { was = "c", Pin = "4711" } });
        Assert.Contains("not an input", await Bad("run_flow", new { name = "Eingabe", inputs = new { x = "c" } }));
    }

    [Fact]
    public async Task ATriggerIsNoBackDoor()
    {
        var kind = await Make("Kind", Log("alt"));
        await Make("Chef", new { action = "flow.runFlow", @params = new { flow = "Kind" } }, new { action = "flow.runFlow", @params = new { flow = "Fehlt" } });
        Assert.Contains("schedule", await Bad("set_trigger", new { flow = "Chef", kind = "schedule", cron = "quatsch" }));
        var r = await Asks("no", "set_trigger", new { flow = "Chef", kind = "schedule", cron = "* * * * *" });
        Assert.Empty(_triggers); Assert.Equal("* * * * *", r.Asked.Trigger!.Cron);
        await Asks("once", "set_trigger", new { flow = "Chef", kind = "schedule", cron = "* * * * *" });
        var id = Assert.Single(_triggers).Trigger.Id;
        Assert.Contains("* * * * *", await Ok("list_triggers", new { }));

        r = await Asks("no", "save_flow", new { name = "Kind", version = kind, steps = new[] { Log("neu") } });
        Assert.Equal("change", r.Asked.Kind); Assert.Equal(kind, Host.Store.Fingerprint("Kind"));
        await Asks("no", "save_flow", new { name = "Fehlt", steps = new[] { Log("neu") } });
        Assert.False(Host.Store.Exists("Fehlt"));
        await Asks("no", "delete_flow", new { name = "Kind", version = kind });
        Assert.True(Host.Store.Exists("Kind"));
        r = await Asks("once", "save_flow", new { name = "Kind", version = kind, steps = new[] { Log("neu") } });
        Assert.Contains("Saved", r.Text); Assert.NotEqual(kind, Host.Store.Fingerprint("Kind"));
        await Make("Fremd", Log("frei"));

        await Asks("once", "set_trigger", new { id, enabled = false });
        await Ok("save_flow", new { name = "Fehlt", steps = new[] { Log("neu") } });
        Settings.Level = "build";
        Assert.Contains("allows agents to build", await Bad("run_flow", new { name = "Fremd" }));
        Assert.Contains("allows agents to build", await Bad("set_trigger", new { id, enabled = true }));
        Settings.Level = "free";
        Assert.Contains("info frei", await Ok("run_flow", new { name = "Fremd" }));
    }

    [Fact]
    public async Task AFailedRunSaysWhereAndWhy()
    {
        Settings.Level = "free";
        await Ok("save_flow", new { name = "Bruch", variables = new[] { new { name = "Summe", direction = "out" } }, steps = new object[] { new { action = "var.set", @params = new { name = "Teil", value = "5" } }, new { id = "hier", action = "file.read", @params = new { file = "C:\\gibt\\es\\nicht.txt" } } } });
        var t = await Bad("run_flow", new { name = "Bruch" });
        Assert.Contains("Failed step: file.read (id hier)", t); Assert.Contains("nicht.txt", t); Assert.Contains("Teil = 5", t);
        Assert.Contains("Bruch: failed (Probe-Agent)", await Ok("run_status", new { }));

        await Make("Lang", new { action = "flow.wait", @params = new { seconds = "60" } });
        var job = Regex.Match(await Ok("run_flow", new { name = "Lang", wait = 1 }), @"job (\w+)").Groups[1].Value;
        Assert.Contains("Another flow is running", await Bad("run_flow", new { name = "Lang" }));
        Assert.Contains("stopped", await Ok("stop_run", new { job }));
        Assert.False(Runs.Busy);
    }
}
