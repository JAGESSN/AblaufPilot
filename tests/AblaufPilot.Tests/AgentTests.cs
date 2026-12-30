using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AblaufPilot.App;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AblaufPilot.Tests;

static class OwnHome
{
    /// <summary>Before anything reads the paths: tests never touch the real flows.</summary>
    [ModuleInitializer]
    internal static void Set() => Environment.SetEnvironmentVariable("ABLAUFPILOT_HOME", Directory.CreateTempSubdirectory("ablaufpilot-home-").FullName);
}

/// <summary>A real MCP client talks to the real tools, only the window is missing.</summary>
public sealed class AgentTests : IAsyncLifetime, IAgentDesk
{
    public AgentSettings Settings { get; } = new() { Enabled = true };
    bool _editing, _trigger;
    readonly List<string> _seen = [];
    public bool Editing(string flow) => _editing;
    public bool HasTrigger(string flow) => _trigger;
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
    public async Task DisposeAsync() { await _c.DisposeAsync(); _end.Cancel(); if (Directory.Exists(Paths.Flows)) Directory.Delete(Paths.Flows, true); }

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
    public async Task ToolsAreDescribedAndTheGuideIsTrue()
    {
        var tools = await _c.ListToolsAsync();
        Assert.Equal(["check_flow", "delete_flow", "describe_actions", "edit_flow", "get_flow", "guide", "list_flows", "save_flow", "search_actions"], tools.Select(t => t.Name).Order());
        Assert.All(tools, t => Assert.True(t.Description.Length > 40));
        Assert.Contains("additionalProperties", tools.First(t => t.Name == "save_flow").JsonSchema.GetRawText());
        var guide = await Ok("guide", new { });
        var groups = Lab.Reg.Groups.Select(g => g.Id).ToHashSet();
        foreach (Match m in Regex.Matches(guide, @"\b([a-z]+)\.([a-zA-Z]+)\b")) if (groups.Contains(m.Groups[1].Value) && m.Value is not "a.txt") Assert.NotNull(Lab.Reg.Find(m.Value));
        Assert.Contains("pdf.text", await Ok("search_actions", new { query = "read text from a PDF" }));
        Assert.Contains("required", await Ok("describe_actions", new { ids = new[] { "file.read" } }));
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
        v = Version(await Ok("save_flow", new { name = "Mein", version = v, steps = Array.Empty<object>(), variables = new[] { new { name = "Pin", @default = "•••", sensitive = true } } }));
        Assert.Equal("4711", Host.Store.Load("Mein").Variables[0].Default);
        _editing = true;
        Assert.Contains("editing", await Bad("edit_flow", new { name = "Mein", version = v, operations = Array.Empty<object>() }));
        _editing = false; _trigger = true;
        Assert.Contains("trigger", await Bad("delete_flow", new { name = "Mein", version = v }));
        _trigger = false; Settings.Enabled = false;
        Assert.Contains("turned off", await Bad("list_flows", new { }));
        Settings.Enabled = true;
        Assert.Contains("not a valid name", await Bad("save_flow", new { name = "..\\x", steps = Array.Empty<object>() }));
        Assert.Contains("not a valid name", await Bad("get_flow", new { name = "..\\..\\x" }));
    }
}
