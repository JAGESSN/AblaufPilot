using System.ComponentModel;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AblaufPilot.App;

/// <summary>What the tools need from the app.</summary>
public interface IAgentDesk
{
    AgentSettings Settings { get; }
    /// <summary>The user is typing in this flow right now.</summary>
    bool Editing(string flow);
    Runs Runs { get; }
    Approvals Approvals { get; }
    IReadOnlyList<TriggerInfo> Triggers { get; }
    /// <param name="check">runs right before, while nobody else can change flows</param>
    Task SetTrigger(Trigger t, Action check);
    void Changed(string flow, string by);
    void Removed(string flow);
}

/// <summary>The tools agents see. Descriptions and results are written for language models: short, exact, and every error says what to do next.</summary>
public sealed partial class AgentTools(IAgentDesk desk)
{
    public const string Instructions = "AblaufPilot automates Windows desktops: files, Excel, PDF, browser, any window. Call 'guide' once before building a flow. Typical order: search_actions, describe_actions, save_flow, fix the reported problems with edit_flow, run_flow to test it. Never guess action ids or parameter names.";
    static readonly JsonSerializerOptions Json = new(Paths.Json) { TypeInfoResolver = new DefaultJsonTypeInfoResolver(), Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new LooseMap() } };
    static FlowStore Store => Host.Store;
    const string Mask = "•••";

    public IEnumerable<McpServerTool> All() => typeof(AgentTools).GetMethods().Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null).Select(m => new Checked(McpServerTool.Create(m, this, new()
    {
        SerializerOptions = Json,
        // Parameters and outputs of a step are plain name-value pairs; their converter hides that from the generated schema.
        SchemaCreateOptions = new() { TransformSchemaNode = (c, n) => c.TypeInfo.Type == typeof(OrderedDictionary<string, string>) ? new JsonObject { ["type"] = new JsonArray("object", "null"), ["additionalProperties"] = new JsonObject { ["type"] = "string" } } : n },
    })));

    /// <summary>The library only says that something went wrong. An agent has to know which value.</summary>
    sealed class Checked(McpServerTool inner) : DelegatingMcpServerTool(inner)
    {
        public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken ct = default)
        {
            var given = request.Params?.Arguments ?? new Dictionary<string, JsonElement>();
            var schema = ProtocolTool.InputSchema;
            if (schema.TryGetProperty("required", out var need) && need.EnumerateArray().Select(x => x.GetString()!).FirstOrDefault(n => !given.TryGetValue(n, out var v) || v.ValueKind == JsonValueKind.Null) is { } missing) return Say("'" + missing + "' is missing.", true);
            if (given.FirstOrDefault(g => Gap(g.Value)).Key is { } gap) return Say("'" + gap + "' contains null where an entry belongs.", true);
            try { return await base.InvokeAsync(request, ct); }
            catch (Exception e) when (e is JsonException or ArgumentException or NotSupportedException or InvalidOperationException)
            {
                return Say((given.FirstOrDefault(g => !Fits(schema, g.Key, g.Value)).Key is { } bad ? "'" + bad + "' has the wrong type. " : "A value has the wrong type. ") + e.Message, true);
            }
        }
        static bool Gap(JsonElement e) => e.ValueKind switch { JsonValueKind.Array => e.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.Null || Gap(x)), JsonValueKind.Object => e.EnumerateObject().Any(p => Gap(p.Value)), _ => false };
        static bool Fits(JsonElement schema, string name, JsonElement v)
        {
            if (!schema.TryGetProperty("properties", out var all) || !all.TryGetProperty(name, out var p) || !p.TryGetProperty("type", out var type)) return true;
            var is_ = v.ValueKind switch { JsonValueKind.Array => "array", JsonValueKind.Object => "object", JsonValueKind.String => "string", JsonValueKind.True or JsonValueKind.False => "boolean", JsonValueKind.Null => "null", _ => "integer" };
            return type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Any(t => t.GetString() == is_) : type.GetString() == is_;
        }
    }

    static CallToolResult Say(string text, bool error = false) => new() { Content = [new TextContentBlock { Text = text }], IsError = error };
    static string Off => L.T("Der Zugriff für Agenten ist ausgeschaltet. Bitte den Menschen, ihn in AblaufPilot unter Einstellungen → Agenten einzuschalten.", "Access for agents is turned off. Ask the user to turn it on in AblaufPilot under Settings → Agents.");
    CallToolResult Do(Func<string> f)
    {
        if (!desk.Settings.Enabled) return Say(Off, true);
        try { return Say(f()); }
        catch (Exception e) { return Say(Runner.Describe(e), true); }
    }
    static string Who(McpServer s) => s.ClientInfo is not { } c ? "Agent" : c.Title is { Length: > 0 } t ? t : c.Name switch { "claude-code" => "Claude Code", "codex-mcp-client" => "Codex", "hermes-agent" => "Hermes", _ => c.Name };

    // ---- learning
    [McpServerTool(Name = "guide", Title = "How flows work", ReadOnly = true, Idempotent = true, OpenWorld = false), Description("How to build a flow in AblaufPilot. Read this first, once: step format, variables and expressions, conditions, loops, error handling, UI elements.")]
    public CallToolResult Guide() => Do(() => $$$"""
        # AblaufPilot flows

        A flow has subflows; "Main" runs first. A subflow is a flat list of steps in order:
        {"action": "file.read", "depth": 0, "params": {"file": "C:\\a.txt"}, "outputs": {"FileContents": "Text"}}
        - action: exact id from search_actions.
        - depth: nesting level, 0 is the top. Steps inside a loop, condition, case, region or error block have the depth of that step plus one.
        - params: values are always text. Leave out parameters that keep their default.
        - outputs: optional, renames a result variable. Without it the result is stored under the listed output name.
        - disabled: true skips the step.
        - onError: {"mode": "stop|continue|goto|subflow", "target": "label or subflow", "retries": 2, "retryDelay": 5}. Without it an error stops the flow.
        - id: given by AblaufPilot. Keep it when you send a step back.

        ## Expressions
        Variables and calculations go between percent signs, also in the middle of text: "Hello %Name%", "%Count + 1%", "%List[0]%", "%Row['Amount']%", "%Table[2]['Name']%", "%upper(Name)%", "%Total > 100 and Done = false%". A literal percent sign is %%.
        Functions: {{{string.Join(", ", Functions.Names)}}}

        ## Structure
        - if.if, then optionally if.elseif and if.else at the same depth. Their content is one level deeper.
        - if.switch contains only if.case and if.default, one level deeper; the content of a case is again one level deeper.
        - loop.foreach, loop.count and loop.while repeat the deeper steps. loop.next and loop.exit work inside loops.
        - flow.runSubflow runs a subflow of the same flow, flow.runFlow another flow. flow.region only groups steps.
        - flow.onError catches errors of the steps inside it.

        ## Inputs and outputs
        "variables" of a flow are values from or to the outside: {"name": "Folder", "direction": "in|out|inout", "default": "C:\\Data"}. Other variables come into being when a step stores a result. Prefer inputs over fixed paths the user may want to change. run_flow returns the "out" variables and the log: store a value there, or write it with flow.log, if you want to tell the user the result.

        ## Passwords
        Never write a password into a flow. Use flow.credential with the name of a stored credential. {{{(Secrets.Names is { Count: > 0 } n ? "Stored names: " + string.Join(", ", n) + "." : "None are stored yet; the user adds them under Settings.")}}}

        ## UI elements and web pages
        Prefer actions that work without the screen (file.*, excel.*, pdf.*, http.*) over clicking. For windows use ui.* and window.*, for web pages browser.*. An element parameter takes the name of a stored UI element or a selector.
        Never guess selectors for windows: open the program, call inspect_windows to see its elements, then save_element. Web pages need CSS selectors, taken from the HTML of the page; Playwright forms such as button:text-is("Send") work too.
        For SAP use sap.* (SAP GUI for Windows) or fiori.* (SAP in the browser). inspect_windows shows the fields of an SAP GUI window with their ids; store them with save_element and kind sap. In fiori.* an element is simply the label the app shows, such as Supplier. SAP books what you save: ask the user before a flow changes data there.

        ## Working method
        1. search_actions with a few words per task, then describe_actions for the ones you use.
        2. save_flow. It rejects unknown actions and parameters and lists remaining problems.
        3. Change existing flows with edit_flow rather than sending everything again. The user can undo and go back to earlier versions.
        4. run_flow tests it. The user usually has to agree first; the result names the failed step and the log. Before a test, tell the user what will happen to their files or programs.
        5. Tell the user in one or two sentences what the flow does and what they have to set up.
        """);

    // Small models look for an action even where an expression is enough.
    const string NoStep = "Counting, calculating and joining text need no action. Write an expression into any value: \"%len(Files)% files\", \"%Total * 2%\", \"Hello %Name%\".";
    static string Head(ActionDef a) => a.Id + " | " + L.T(a.Name.De, a.Name.En) + (a.Risky ? " | RISKY: deletes or ends something" : "");

    [McpServerTool(Name = "search_actions", Title = "Find actions", ReadOnly = true, Idempotent = true, OpenWorld = false), Description("Finds the steps a flow can use: files, Excel, web. Every step a flow can do is found here, not among the tools: list, read, write, copy and count files and folders, text, lists, dates, Excel, PDF, browser, windows, mouse and keyboard, programs, messages. Search with a few words or a sentence, in English or German. Returns id, name, purpose and parameters.")]
    public CallToolResult SearchActions([Description("What the step should do, e.g. 'read text from a PDF'")] string query, [Description("Number of results, 1 to 30")] int limit = 8) => Do(() =>
    {
        var l = Host.Actions.Search(query, Math.Clamp(limit, 1, 30));
        if (l.Count == 0) return "Nothing found. Try other words. Groups: " + string.Join(", ", Host.Actions.Groups.Select(g => g.Id + " (" + g.Name.En + ")"));
        return FlatFlow.LineLegend + "\n\n" + string.Join("\n\n", l.Select(a => Head(a) + "\n" + a.About.En + "\n" + FlatFlow.Line(a))) + "\n\n" + NoStep;
    });

    [McpServerTool(Name = "describe_actions", Title = "Describe actions", ReadOnly = true, Idempotent = true, OpenWorld = false), Description("Full description of actions: every parameter with type, default and allowed values, and every output. A group such as 'excel' lists all of its actions briefly.")]
    public CallToolResult DescribeActions([Description("Action ids such as 'file.read', or group ids such as 'excel'")] string[] ids) => Do(() => string.Join("\n\n", ids.Select(id =>
    {
        if (Host.Actions.Groups.Find(g => g.Id == id) is { } g && Host.Actions.Find(id) is null) return "# " + g.Id + " (" + g.Name.En + ")\n" + string.Join("\n", Host.Actions.Actions.Values.Where(a => a.Group == id).Select(a => a.Id + ": " + a.About.En));
        if (Host.Actions.Find(id) is not { } d) return id + ": does not exist. Similar: " + string.Join(", ", Host.Actions.Search(id.Replace('.', ' '), 4).Select(a => a.Id));
        var b = new StringBuilder("# " + Head(d) + "\n" + d.About.En);
        foreach (var p in d.Params)
            b.Append("\n- ").Append(p.Name).Append(" (").Append(p.Type).Append(p.Required && p.Type != "enum" ? ", required" : "").Append(p.When is null ? "" : ", only if " + p.When).Append("): ").Append(p.Label.En)
                .Append(p.Default.Length > 0 ? ". Default: " + p.Default : "").Append(p.Options is null ? "" : ". Values: " + string.Join(", ", p.Options.Select(o => o.Value + " = " + o.En)));
        foreach (var o in d.Outputs) b.Append("\n-> ").Append(o.Name).Append(": ").Append(o.Label.En);
        return b.ToString();
    })));

    // ---- reading
    [McpServerTool(Name = "list_flows", Title = "List flows", ReadOnly = true, Idempotent = true, OpenWorld = false), Description("All flows with description, number of steps and whether an active trigger starts them.")]
    public CallToolResult ListFlows() => Do(() =>
    {
        var l = Store.List().OrderBy(f => f.Name).ToList();
        var started = Started().ToList(); // reads many files, so only once
        return l.Count == 0 ? "There are no flows yet." : string.Join("\n", l.Select(f => JsonSerializer.Serialize(new { name = f.Name, description = f.Description, steps = f.Steps, modified = f.Modified.ToString("yyyy-MM-dd HH:mm"), trigger = started.Any(s => s.Uses(f.Name)) }, Json)));
    });

    [McpServerTool(Name = "get_flow", Title = "Read a flow", ReadOnly = true, Idempotent = true, OpenWorld = false), Description("The whole flow: version, inputs and outputs, subflows with their steps, UI elements and current problems.")]
    public CallToolResult GetFlow([Description("Name of the flow")] string name) => Do(() =>
    {
        var f = Store.Load(name);
        string J(object o) => JsonSerializer.Serialize(o, Json);
        var b = new StringBuilder("{\"name\": " + J(f.Name) + ", \"version\": " + J(Store.Fingerprint(name)) + ", \"description\": " + J(f.Description));
        b.Append(",\n\"variables\": ").Append(J(f.Variables.Select(v => new { v.Name, v.Direction, Default = v.Sensitive && v.Default.Length > 0 ? Mask : v.Default, v.Description, v.Sensitive })));
        b.Append(",\n\"elements\": ").Append(J(Store.LoadElements(name).Select(e => new { e.Name, e.Kind, e.Selector }))).Append(",\n\"subflows\": [");
        b.Append(string.Join(",", f.Subflows.Select(s => "\n{\"name\": " + J(s.Name) + ", \"steps\": [" + string.Join(",", FlatFlow.Flatten(s.Steps).Select(x => "\n  " + J(x))) + "]}")));
        return b.Append("]}\n\n").Append(Problems(f)).ToString();
    });

    [McpServerTool(Name = "check_flow", Title = "Check a flow", ReadOnly = true, Idempotent = true, OpenWorld = false), Description("Lists missing values, unknown variables, wrong nesting and similar problems without running anything.")]
    public CallToolResult CheckFlow([Description("Name of the flow")] string name) => Do(() => Problems(Store.Load(name)));

    static IEnumerable<Step> Every(List<Step>? l) => l?.SelectMany(s => Every(s.Children).Prepend(s)) ?? [];
    static string Problems(Flow f)
    {
        var l = FlatFlow.Check(Host.Actions, f, Store.LoadElements(f.Name)).Select(p => p.Level + " in " + p.Subflow + " " + p.Flaw).ToList();
        foreach (var s in f.Subflows.SelectMany(x => Every(x.Steps)))
            foreach (var p in Host.Actions.Find(s.Action)?.Params ?? [])
                if (s.Params.GetValueOrDefault(p.Name) is { Length: > 0 } v && !v.Contains('%'))
                    if (p.Type == "flow" && !Store.Exists(v)) l.Add("error: flow '" + v + "' does not exist (" + s.Action + ")");
                    else if (p.Type == "credential" && !Secrets.Names.Contains(v, StringComparer.OrdinalIgnoreCase)) l.Add("warn: credential '" + v + "' is not stored yet, the user has to add it (" + s.Action + ")");
        return l.Count == 0 ? "No problems found." : l.Count + " problems (#n is the position in the list of steps, counted from 1):\n" + string.Join("\n", l);
    }

    // ---- writing
    public sealed record NewSubflow([property: Description("'Main' runs first")] string Name, FlatStep[] Steps);
    public sealed record NewVariable(string Name, [property: Description("in, out or inout")] string Direction = "in", string Default = "", string Description = "", [property: Description("Hides the value in logs")] bool Sensitive = false);

    [McpServerTool(Name = "save_flow", Title = "Create or replace a flow", Destructive = false, OpenWorld = false), Description("Creates (builds, saves) a flow, or replaces one completely. Unknown actions or parameters are rejected and nothing is saved. Returns the new version and remaining problems.")]
    public Task<CallToolResult> SaveFlow(McpServer server, [Description("Name of the flow, as the user should see it")] string name, [Description("Steps of the subflow 'Main'")] FlatStep[]? steps = null, [Description("Only for flows with several subflows, instead of 'steps'")] NewSubflow[]? subflows = null,
        [Description("One sentence on what the flow does")] string? description = null, [Description("Inputs and outputs. Leave out to keep the existing ones.")] NewVariable[]? variables = null, [Description("Needed when the flow exists: the version from get_flow")] string? version = null, CancellationToken ct = default) => Change(server, name = name.Trim(), version, old =>
    {
        FlowStore.CheckName(name);
        if (steps is null == subflows is null) throw new FlowException("Give either 'steps' or 'subflows'.");
        var flaws = new List<string>();
        var subs = (subflows ?? [new("Main", steps!)]).Select(s => new Subflow { Name = (s.Name ?? "").Trim(), Steps = Build(s.Steps ?? [], flaws, s.Name) }).ToList();
        if (subs.All(s => s.Name != "Main")) flaws.Add("The subflow 'Main' is missing.");
        if (subs.Any(s => s.Name.Length == 0)) flaws.Add("There is a subflow without a name.");
        if (variables?.Any(v => (v.Name ?? "").Trim('%', ' ').Length == 0) == true) flaws.Add("There is a variable without a name.");
        if (subs.GroupBy(s => s.Name.ToLowerInvariant()).Any(g => g.Count() > 1)) flaws.Add("Two subflows have the same name.");
        if (subs.Any(s => Shown(s.Name)) && old?.Subflows.Any(s => Shown(s.Name)) != true) flaws.Add(Reserved);
        Reject(flaws);
        FlowVar? Masked(NewVariable v) => v.Default == Mask ? old?.Variables.Find(x => x.Name.Equals(v.Name.Trim('%', ' '), StringComparison.OrdinalIgnoreCase)) : null;
        return new()
        {
            Name = old?.Name ?? name, Description = description ?? old?.Description ?? "", Subflows = subs, Variables = variables is null ? old?.Variables ?? [] : [.. variables.Select(v => new FlowVar
            {
                Name = v.Name.Trim('%', ' '), Direction = v.Direction is "in" or "out" or "inout" ? v.Direction : throw new FlowException("direction must be in, out or inout."), Description = v.Description,
                // An agent that only knows the mask must not be able to take it off.
                Sensitive = v.Sensitive || Masked(v) is { Sensitive: true }, Default = v.Default == Mask ? Masked(v)?.Default ?? "" : v.Default,
            })],
        };
    }, ct);

    public sealed record Edit([property: Description("insert, replace, remove, move, or set (changes only the given params, outputs, disabled or onError of one step)")] string Op,
        [property: Description("Id of the step to change, or the step next to which to insert")] string? Step = null, [property: Description("For insert and move: after (default), before, inside (at the end of a container), start or end (of the subflow)")] string? Where = null,
        [property: Description("For move: id of the step next to which it goes")] string? Target = null, [property: Description("For insert and replace. Depth starts at 0 here.")] FlatStep[]? Steps = null,
        [property: System.Text.Json.Serialization.JsonConverter(typeof(LooseMap)), Description("For set. An empty value resets a parameter to its default.")] OrderedDictionary<string, string>? Params = null,
        [property: System.Text.Json.Serialization.JsonConverter(typeof(LooseMap)), Description("For set")] OrderedDictionary<string, string>? Outputs = null, [property: Description("For set")] bool? Disabled = null, [property: Description("For set. Mode 'stop' without retries removes it.")] ErrorPolicy? OnError = null);

    [McpServerTool(Name = "edit_flow", Title = "Change steps of a flow", Destructive = false, OpenWorld = false), Description("Changes single steps of one subflow. All operations are applied in order, or none if one does not fit. Container steps take their content along; an 'if' takes its else branches along when removed or moved.")]
    public Task<CallToolResult> EditFlow(McpServer server, [Description("Name of the flow")] string name, [Description("Version from get_flow or from the last change")] string version, Edit[] operations, [Description("Created when it does not exist")] string subflow = "Main", CancellationToken ct = default) => Change(server, name, version, old =>
    {
        var f = old ?? Store.Load(name);
        subflow = (subflow ?? "Main").Trim();
        if (subflow.Length == 0) throw new FlowException("'subflow' needs a name. Leave it out for 'Main'.");
        var sub = f.Subflows.Find(s => s.Name.Equals(subflow, StringComparison.OrdinalIgnoreCase));
        var flaws = new List<string>();
        if (sub is null)
        {
            if (Shown(subflow)) flaws.Add(Reserved);
            f.Subflows.Add(sub = new() { Name = subflow });
        }
        var n = 0;
        foreach (var o in operations) Apply(sub, o, "Operation " + ++n, flaws);
        Reject(flaws);
        return f;
    }, ct);

    /// <summary>The page shows the subflow 'Main' under this name, a second one could not be told apart.</summary>
    static bool Shown(string name) => name.Equals("Haupt", StringComparison.OrdinalIgnoreCase);
    const string Reserved = "No subflow can be called 'Haupt': the user sees the subflow 'Main' under that name. Use 'Main' or another name.";

    static List<Step>? ListOf(List<Step> l, string? id, out int at)
    {
        at = l.FindIndex(s => s.Id == id);
        if (at >= 0) return l;
        foreach (var s in l) if (s.Children is { } c && ListOf(c, id, out at) is { } r) return r;
        return null;
    }
    static Shape? ShapeOf(Step s) => Host.Actions.Find(s.Action)?.Shape;
    /// <summary>The step with its else branches.</summary>
    static int Length(List<Step> l, int at)
    {
        var n = 1;
        if (ShapeOf(l[at]) == Shape.If) while (at + n < l.Count && ShapeOf(l[at + n]) is Shape.ElseIf or Shape.Else) n++;
        return n;
    }
    static void Apply(Subflow sub, Edit o, string where, List<string> flaws)
    {
        List<Step> Find(string? id, out int at) => ListOf(sub.Steps, id, out at) ?? throw new FlowException(where + ": there is no step with the id '" + id + "' in " + sub.Name + ". Read the flow again.");
        void Put(List<Step> items, string? to, string? next)
        {
            to ??= next is null ? "end" : "after";
            if (to is "start" or "end") { sub.Steps.InsertRange(to == "start" ? 0 : sub.Steps.Count, items); return; }
            var l = Find(next, out var at);
            if (to == "inside") (l[at].Children ?? throw new FlowException(where + ": " + l[at].Action + " cannot contain steps.")).AddRange(items);
            else if (to == "before") l.InsertRange(at, items);
            // After an "if" means after its else branches, unless a branch is being added.
            else if (to == "after") l.InsertRange(at + (items.Count > 0 && ShapeOf(items[0]) is Shape.Else or Shape.ElseIf ? 1 : Length(l, at)), items);
            else throw new FlowException(where + ": 'where' must be after, before, inside, start or end.");
        }
        // Without this, a "replace" that forgot its steps would silently delete one.
        if (o.Op is "insert" or "replace" && o.Steps is not { Length: > 0 }) throw new FlowException(where + ": " + o.Op + " needs 'steps' with complete steps (action, params, outputs). To change only some values of a step use op 'set', to delete it use op 'remove'.");
        switch (o.Op)
        {
            case "insert": Put(Build(o.Steps ?? [], flaws, where), o.Where, o.Step); break;
            case "replace": { var l = Find(o.Step, out var at); l.RemoveAt(at); l.InsertRange(at, Build(o.Steps ?? [], flaws, where)); break; }
            case "remove": { var l = Find(o.Step, out var at); l.RemoveRange(at, Length(l, at)); break; }
            case "move":
            {
                var l = Find(o.Step, out var at);
                var part = l.GetRange(at, Length(l, at));
                if (Every(part).Any(s => s.Id == o.Target)) throw new FlowException(where + ": a step cannot move into itself.");
                l.RemoveRange(at, part.Count);
                Put(part, o.Where, o.Target);
                break;
            }
            case "set":
            {
                var l = Find(o.Step, out var at);
                var s = l[at];
                // Goes through the same checks as a new step.
                var given = new FlatStep { Id = s.Id, Action = s.Action, Params = new(s.Params), Outputs = s.Outputs is null ? null : new(s.Outputs), Disabled = o.Disabled ?? s.Disabled, OnError = o.OnError ?? s.OnError };
                foreach (var (k, v) in o.Params ?? []) if (v.Length == 0) given.Params.Remove(k); else given.Params[k] = v;
                foreach (var (k, v) in o.Outputs ?? []) (given.Outputs ??= [])[k] = v;
                if (given.OnError is { Mode: "stop", Retries: 0 }) given.OnError = null;
                if (Build([given], flaws, where) is [var x]) { x.Children = s.Children; l[at] = x; }
                break;
            }
            default: throw new FlowException(where + ": op must be insert, replace, remove, move or set.");
        }
    }

    [McpServerTool(Name = "delete_flow", Title = "Delete a flow", Destructive = true, OpenWorld = false), Description("Moves a flow to the Windows recycle bin. Only when the user asked for it.")]
    public Task<CallToolResult> DeleteFlow(McpServer server, [Description("Name of the flow")] string name, [Description("Version from get_flow")] string version, CancellationToken ct = default) => Change(server, name, version, old => old is null ? Store.Load(name) : null, ct);

    static List<Step> Build(FlatStep[] steps, List<string> flaws, string where)
    {
        var l = new List<Flaw>();
        var r = FlatFlow.Build(Host.Actions, steps, l);
        flaws.AddRange(l.Select(x => where + " " + x));
        return r;
    }
    static void Reject(List<string> flaws) { if (flaws.Count > 0) throw new FlowException("Nothing was saved. Please correct (#n counts the steps from 1):\n" + string.Join("\n", flaws) + "\n" + NoStep); }

    /// <summary>Nobody's work gets lost: not what the user is typing, and not a change the agent has not seen.</summary>
    void Guard(string name, string? version)
    {
        var now = Store.Fingerprint(name);
        if (string.IsNullOrEmpty(version)) throw new FlowException("The flow '" + name + "' already exists. Read it with get_flow and pass its version, or choose another name.");
        if (version != now) throw new FlowException("The flow has changed since you read it. Call get_flow again, then repeat the change.");
        if (desk.Editing(name)) throw new FlowException("The user is editing this flow right now. Wait a few seconds, call get_flow again, then repeat the change.");
    }
    string Write(string name, Flow? f, bool existed, string by, List<UiElement>? elements = null)
    {
        if (f is null) { name = Store.Load(name).Name; Host.Recycle(name); desk.Removed(name); return "'" + name + "' is in the recycle bin."; }
        foreach (var g in f.Subflows.SelectMany(s => Every(s.Steps)).GroupBy(s => s.Id)) foreach (var s in g.Skip(1)) s.Id = Step.NewId();
        if (existed) Store.Backup(f.Name, by);
        Store.Save(f);
        if (elements is not null) Store.SaveElements(f.Name, elements);
        desk.Changed(f.Name, by);
        return "Saved '" + f.Name + "', version " + Store.Fingerprint(f.Name) + ".\n" + string.Join("\n", f.Subflows.Select(s => s.Name + ": " + string.Join(", ", FlatFlow.Flatten(s.Steps).Select((x, i) => "#" + (i + 1) + " " + new string('>', x.Depth) + x.Action + " (" + x.Id + ")")))) + "\n" + Problems(f);
    }
}
