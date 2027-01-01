using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AblaufPilot.App;

/// <summary>What the user has open: the flow, the subflow in front of them and the steps they selected.</summary>
public sealed record AiOpen(Flow Flow, string Sub, IReadOnlyList<string> Selected)
{
    public Subflow Subflow => Flow.Subflows.Find(s => s.Name == Sub) ?? Flow.Main;
}

/// <summary>
/// Changes a flow that exists. The model sees the steps with their numbers and names single changes; the program carries them out.
/// So everything the wish does not mention stays exactly as it is, also with a small model.
/// </summary>
public static partial class AiFlow
{
    const string Mask = "•••", Cut = "[…]";
    /// <summary>Fields for a password are plain text fields, their name is what tells them apart.</summary>
    internal static bool Secret(string param, string value) => Hides(param) && value.Length > 0 && !Variable.IsMatch(value);
    /// <summary>A plain variable may be shown, everything else could hold the password itself.</summary>
    static readonly Regex Variable = new(@"^%[\p{L}_][\w.]*%$");
    static readonly Regex Login = new(@"^(\s*(?:(?:proxy-)?authorization|(?:set-)?cookie|[\w-]*(?:key|token|secret|password))\s*:\s*)(.*\S)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
    /// <summary>What the model may see of a value.</summary>
    internal static string Shown(string param, string value) => Secret(param, value) ? Mask : param == "headers" ? Login.Replace(value, m => Variable.IsMatch(m.Groups[2].Value) ? m.Value : m.Groups[1].Value + Mask) : value;
    /// <summary>The hidden parts of headers come back from the old value.</summary>
    static string Unmask(string value, string old) => string.Join('\n', value.Split('\n').Select(l => l.Contains(Mask) && old.Split('\n').FirstOrDefault(o => o.Split(':')[0].Trim().Equals(l.Split(':')[0].Trim(), StringComparison.OrdinalIgnoreCase)) is { } real ? real.TrimEnd('\r') : l));
    internal static bool Hides(string param) => param.Equals("password", StringComparison.OrdinalIgnoreCase);

    sealed class Change
    {
        public string Do { get; set; } = "";
        public int Step { get; set; }
        public int To { get; set; }
        public string? Place { get; set; }
        [System.Text.Json.Serialization.JsonConverter(typeof(LooseMap))] public OrderedDictionary<string, string>? Params { get; set; }
        public List<NestStep>? Steps { get; set; }
        public NestStep? With { get; set; }
        public string? Old { get; set; }
        public string? New { get; set; }
        public string? Mode { get; set; }
        public int Retries { get; set; }
    }
    sealed record RawEdit(string? Text, List<RawVar>? Variables, List<Change>? Changes);

    /// <summary>The steps as the model sees them, numbered like the lines in the designer.</summary>
    public static string Listing(AiOpen o)
    {
        var b = new StringBuilder();
        var n = 0;
        foreach (var s in FlatFlow.Flatten(o.Subflow.Steps))
        {
            var d = Host.Actions.Find(s.Action);
            var p = (s.Params ?? []).ToDictionary(x => x.Key, x => Shown(x.Key, x.Value) is { Length: > 400 } v ? v[..400] + Cut : Shown(x.Key, x.Value));
            b.Append(' ', s.Depth * 2).Append(++n).Append(". ").Append(s.Action);
            if (d is not null) b.Append(" (").Append(L.T(d.Name.De, d.Name.En)).Append(')');
            if (p.Count > 0) b.Append(' ').Append(JsonSerializer.Serialize(p, Json));
            if (d?.Outputs.Count > 0) b.Append(" -> ").Append(string.Join(", ", d.Outputs.Select(x => s.Outputs?.GetValueOrDefault(x.Name) ?? x.Name)));
            if (s.Disabled == true) b.Append(" [off]");
            if (s.OnError is { } e) b.Append(" [on error: ").Append(e.Retries > 0 ? e.Retries + " retries, then " : "").Append(e.Mode).Append(']');
            b.Append('\n');
        }
        return b.ToString().TrimEnd();
    }
    /// <summary>Words that point at the selection. After an insertion everything new is selected, and that means nothing for the next wish.</summary>
    static readonly Regex Points = new(@"\b(dies\w*|hier\w*|da(nach|vor|hinter)|markiert\w*|ausgewählt\w*|gewählt\w*|this|these|here|selected|marked)\b(?! (flow|ablauf))", RegexOptions.IgnoreCase);

    /// <summary>The flow in words, for the request: name, steps and selection.</summary>
    public static string Situation(AiOpen o, string wish)
    {
        var all = FlatFlow.Flatten(o.Subflow.Steps);
        var sel = all.Select((s, i) => (s.Id, Nr: i + 1)).Where(x => o.Selected.Contains(x.Id!)).Select(x => x.Nr).ToList();
        return "The flow now" + (o.Flow.Subflows.Count > 1 ? " (part \"" + o.Subflow.Name + "\", the others are " + string.Join(", ", o.Flow.Subflows.Where(s => s != o.Subflow).Select(s => s.Name)) + ")" : "") + ", steps inside others are indented:\n" + Listing(o)
            + (sel.Count > 0 && (sel.Count < all.Count || sel.Count == 1) && Points.IsMatch(wish) ? "\nThe user has selected step " + string.Join(", ", sel) + ". \"This step\" or \"here\" means that." : "");
    }

    /// <summary>How much context a request needs. Around three characters make a token, and the answer wants its share.</summary>
    public static int Room(string system, IReadOnlyList<AiTurn> turns) => (system.Length + turns.Sum(t => t.Text.Length)) / 3 + 1500 is var n && n <= 8192 ? 8192 : n <= 16384 ? 16384 : 32768;

    static JsonObject Nr(int count) => new() { ["type"] = "integer", ["enum"] = new JsonArray([.. Enumerable.Range(1, count).Select(x => (JsonNode)x)]) };
    static readonly string[] Places = ["before", "after", "inside", "else"];

    static JsonObject EditTight(AiOpen o, List<ActionDef> offer, bool forever, bool over, int least, HashSet<int> dead)
    {
        var flat = FlatFlow.Flatten(o.Subflow.Steps);
        var tight = TightSchema(offer, forever, over);
        JsonObject Kind(string name, params (string, JsonNode)[] p) => Obj([("do", OneOf([name])), .. p]);
        var ways = new List<JsonNode>();
        foreach (var g in flat.Select((s, i) => (s.Action, Nr: i + 1)).Where(x => !dead.Contains(x.Nr)).GroupBy(x => x.Action))
            if (Host.Actions.Find(g.Key) is { Params.Count: > 0 } a)
            {
                // The same limits as for a new step, only that nothing is required.
                var p = (JsonObject)TightSchema([a], forever, over)["$defs"]!["step"]!["anyOf"]![0]!["properties"]!["params"]!.DeepClone();
                p.Remove("required"); p["minProperties"] = 1;
                ways.Add(Kind("change", ("step", new JsonObject { ["type"] = "integer", ["enum"] = new JsonArray([.. g.Select(x => (JsonNode)x.Nr)]) }), ("params", p)));
            }
        var n = flat.Count;
        ways.Add(Kind("insert", ("place", OneOf(Places)), ("step", Nr(n)), ("steps", Arr(Ref, 15))));
        ways.Add(Kind("replace", ("step", Nr(n)), ("steps", Arr(Ref, 15))));
        ways.Add(Kind("remove", ("step", Nr(n))));
        ways.Add(Kind("move", ("step", Nr(n)), ("place", OneOf(["before", "after", "inside"])), ("to", Nr(n))));
        ways.Add(Kind("copy", ("step", Nr(n)), ("place", OneOf(["before", "after", "inside"])), ("to", Nr(n))));
        ways.Add(Kind("wrap", ("step", Nr(n)), ("to", Nr(n)), ("with", new JsonObject { ["anyOf"] = new JsonArray([.. offer.Where(Holds).Select(a =>
        {
            var x = (JsonObject)TightSchema([a], forever, over)["$defs"]!["step"]!["anyOf"]![0]!.DeepClone();
            ((JsonObject)x["properties"]!).Remove("steps"); ((JsonObject)x["properties"]!).Remove("else"); x["required"] = new JsonArray("action", "params");
            return (JsonNode)x;
        })]) })));
        ways.Add(Kind("unwrap", ("step", Nr(n))));
        ways.Add(Kind("off", ("step", Nr(n)))); ways.Add(Kind("on", ("step", Nr(n))));
        ways.Add(Kind("rename", ("old", Str), ("new", Str)));
        ways.Add(Kind("onError", ("step", Nr(n)), ("mode", OneOf(["stop", "continue"])), ("retries", new JsonObject { ["type"] = "integer" })));
        var r = Obj(("changes", Arr(new JsonObject { ["anyOf"] = new JsonArray([.. ways]) }, 20)), ("text", new JsonObject { ["type"] = "string", ["maxLength"] = 400 }));
        r["properties"]!["changes"]!["minItems"] = least;
        r["$defs"] = tight["$defs"]!.DeepClone();
        return r;
    }
    internal static JsonObject EditWide
    {
        get
        {
            JsonObject pairs() => Arr(Obj(("name", Str), ("value", Str)));
            JsonObject steps() => Arr(Obj(("action", Str), ("depth", new JsonObject { ["type"] = "integer" }), ("params", pairs()), ("outputs", pairs())));
            JsonObject num() => new() { ["type"] = "integer" };
            JsonNode Kind(string name, params (string, JsonNode)[] p) => Obj([("do", OneOf([name])), .. p]);
            return Obj(("text", Str), ("variables", Arr(Obj(("name", Str), ("default", Str)))), ("changes", Arr(new JsonObject { ["anyOf"] = new JsonArray(
                Kind("change", ("step", num()), ("params", pairs())), Kind("insert", ("place", OneOf(Places)), ("step", num()), ("steps", steps())), Kind("replace", ("step", num()), ("steps", steps())),
                Kind("copy", ("step", num()), ("place", OneOf(["before", "after", "inside"])), ("to", num())), Kind("move", ("step", num()), ("place", OneOf(["before", "after", "inside"])), ("to", num())), Kind("wrap", ("step", num()), ("to", num()), ("with", Obj(("action", Str), ("params", pairs())))),
                Obj(("do", OneOf(["remove", "unwrap", "off", "on"])), ("step", num())), Kind("rename", ("old", Str), ("new", Str)), Kind("onError", ("step", num()), ("mode", OneOf(["stop", "continue"])), ("retries", num()))) })));
        }
    }

    const string EditRules = """
        The flow already exists. You do not write it again, you only name what changes, as a list "changes". Every other step stays as it is.
        Kinds of change ("step" is the number of a step in the flow as shown; numbers never shift while you work):
        - {"do":"change","step":3,"params":{"text":"New"}} gives a step new values. Only the parameters that change. This is right whenever the same kind of step stays.
        - {"do":"insert","place":"after","step":3,"steps":[...]} adds new steps. place: before, after, inside (at the end of a loop or condition), else (the "otherwise" of a condition).
        - {"do":"replace","step":3,"steps":[...]} puts other steps in place of one.
        - {"do":"remove","step":3} takes a step out, with everything inside it.
        - {"do":"move","step":3,"place":"before","to":1} moves a step that exists.
        - {"do":"copy","step":3,"place":"after","to":5} puts a copy of a step there; the step itself stays.
        - {"do":"wrap","step":2,"to":4,"with":{"action":"loop.count","params":{"from":"1","to":"5"}}} puts existing steps 2 to 4 into a new loop or condition. Do not repeat them.
        - {"do":"unwrap","step":2} takes a loop or condition away and keeps the steps inside it.
        - {"do":"off","step":3} and {"do":"on","step":3} switch a step off and on.
        - {"do":"rename","old":"Files","new":"Pictures"} renames a variable everywhere.
        - {"do":"onError","step":3,"mode":"continue","retries":2} says what happens when a step fails.
        "At the end" means after the last step, "at the beginning" before step 1. Change nothing the user did not ask for.
        """;
    static string EditSystem => $"""
        You change an automation for Windows. Answer with JSON only.
        {EditRules}
        New steps:
        - Use only the actions listed in the request. Leave out parameters that keep their default.
        - Loops and conditions carry their own list "steps". A condition can also have "else".
        - A result is stored in a variable with the name after "->". Other steps use it as %Name%. Use the results the flow already has.
        - Inside loop.foreach the current item is %CurrentItem%. Inside loop.count the number is %LoopIndex%.
        - {Values.Trim()}
        - Take file paths, names and texts exactly as the user wrote them. Never write a password.
        "text" is one short sentence for the user in {Tongue}: what you changed.
        """;
    public static string EditWideSystem => WideSystem.Replace("\"steps\" is a flat list", "\"changes\" to the flow. A list \"steps\" is a flat list") + "\n\n" + EditRules + "Also in \"steps\" of a change, depth starts at 0.";

    const string EditExamples = """
        Examples for a flow with 1. system.run  2. loop.count  3. flow.log (inside 2)  4. dialog.message:
        "Start the calculator instead" -> {"changes":[{"do":"change","step":1,"params":{"app":"calc.exe"}}],"text":"..."}
        "The loop should run 10 times and the message at the end is not needed" -> {"changes":[{"do":"change","step":2,"params":{"to":"10"}},{"do":"remove","step":4}],"text":"..."}
        "Wait 2 seconds after every round" -> {"changes":[{"do":"insert","place":"inside","step":2,"steps":[{"action":"flow.wait","params":{"seconds":"2"}}]}],"text":"..."}
        "Only log the rounds above 3" -> {"changes":[{"do":"wrap","step":3,"to":3,"with":{"action":"if.if","params":{"left":"%LoopIndex%","op":"gt","right":"3"}}}],"text":"..."}
        "Only show the message if C:\\a.txt exists" -> {"changes":[{"do":"wrap","step":4,"to":4,"with":{"action":"file.if","params":{"file":"C:\\a.txt"}}}],"text":"..."}
        """;

    // Without this a model corrects its own result and counts the steps it has added.
    const string Again = " None of your changes has been carried out yet. Step numbers still mean the flow as shown at the start, so name all changes again, also those that were fine.";

    /// <summary>Words that only make sense with steps that are there.</summary>
    static readonly Regex Refers = new(@"\b(änder\w*|ersetz\w*|entfern\w*|lösch\w* (schritt|die meldung|den schritt|alles)|schritte?|statt\w*|zusätzlich|außerdem|noch|auch|vorher|nachher|danach|davor|dabei|dann|hier|dies\w*|verschieb\w* (schritt|die meldung)|benenn\w* die variable|am (ende|anfang)|change|replace|steps?|instead|additionally|also|before that|afterwards|here|this|at the (end|beginning))\b", RegexOptions.IgnoreCase);

    /// <summary>With a flow open, a wish can mean a change or something new next to it. The model decides together with its plan.</summary>
    public static async Task<AiAnswer> Edit(AiChat chat, string wish, string facts, AiOpen open, IReadOnlyList<UiElement> elements, IReadOnlyList<string> known, Action<string> stage, CancellationToken ct)
    {
        stage("plan");
        var now = Situation(open, wish);
        var plan = new List<string>();
        try
        {
            var p = await chat("You prepare changes to an existing automation. You see its steps and what the user wants. List every single change in 4 to 14 words, with the number of the step it concerns, like \"change the text of step 3 to Done\", \"remove step 2\", \"after step 4: save the workbook\", \"put steps 2 to 4 into a loop\", \"put step 3 into a condition: only if the size is over 100\". Only what the user asks for, at most 8 changes. First say in \"about\": \"flow\" when the wish is about these steps, adds something to them or mentions them; \"other\" only when it describes a complete task of its own that has nothing to do with them. Answer with JSON.",
                [new("user", now + "\n\nThe user wants: " + wish)], Obj(("about", OneOf(["flow", "other"])), ("changes", Arr(Str, 8))), ct);
            // Something of its own goes the proven way and is inserted where the user wants it.
            if (JsonNode.Parse(p)?["about"]?.GetValue<string>() == "other" && !Refers.IsMatch(wish)) return await Small(chat, wish, facts, elements, known, stage, ct);
            plan = JsonNode.Parse(p)?["changes"]?.AsArray().Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0).ToList() ?? [];
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { /* the wish alone has to do */ }
        var own = FlatFlow.Flatten(open.Subflow.Steps).Select(s => Host.Actions.Find(s.Action)).OfType<ActionDef>().Where(a => !Hidden.Contains(a.Shape)).Distinct().ToList();
        var pick = Pick(wish, plan, string.Join(" ", All(open.Subflow.Steps).Select(s => s.Action + " " + string.Join(" ", s.Params.Values))));
        stage("build");
        var user = new StringBuilder();
        user.AppendLine("Actions, as id (name): parameters -> results. " + FlatFlow.LineLegend);
        foreach (var a in pick.Concat(own.Except(pick).Take(20))) user.Append("- ").Append(FlatFlow.Line(a)).Append(". ").AppendLine(Tips.TryGetValue(a.Id, out var tip) ? a.About.En + " " + tip : a.About.En);
        user.AppendLine().AppendLine(EditExamples).AppendLine().AppendLine(now);
        if (facts.Length > 0) user.AppendLine(facts);
        // The number of files is known without counting, as long as the loop takes all of them.
        if (Regex.IsMatch(wish, @"wie ?viele?|anzahl|how many|number of|\bcount", RegexOptions.IgnoreCase))
            foreach (var f in All(open.Subflow.Steps).Where(s => s.Action is "folder.files" or "folder.folders"))
                if ((f.Action == "folder.files" ? "Files" : "Folders") is var o && (f.Outputs?.GetValueOrDefault(o) ?? o) is var name && All(open.Subflow.Steps).FirstOrDefault(s => s.Action == "loop.foreach" && s.Params.GetValueOrDefault("list") == "%" + name + "%") is { } round && All(round.Children ?? []).All(s => ShapeOf(s) != Shape.If))
                    user.Append("The number of items is already there: %").Append(name).AppendLine(".Count%. No counter is needed.");
        user.AppendLine().Append("The user wants: ").AppendLine(wish);
        if (plan.Count > 0) user.Append("Possible changes: ").AppendLine(string.Join("; ", plan));
        var forever = Regex.IsMatch(wish, "endgültig|dauerhaft|unwiderruflich|permanent|for good", RegexOptions.IgnoreCase);
        var over = Regex.IsMatch(wish, "überschr[ei]|ersetz|overwrit|replac", RegexOptions.IgnoreCase);
        var first = true;
        // What did not help is no longer on offer in the next try, and what was missing has to be there.
        var least = 1; var dead = new HashSet<int>(); var tries = 0;
        return await Repair(chat, EditSystem, user.ToString().Trim(), () => EditTight(open, pick, forever, over, least, dead), t =>
        {
            var r = ReadEdit(t, wish, open, elements); tries++;
            if (r.Answer.Edited is { } f) r.Wrong.AddRange(Slips(wish, All(f.Subflows.Find(s => s.Name == open.Subflow.Name)!.Steps), All(open.Subflow.Steps).Select(s => s.Id).ToHashSet(),
                [.. f.Variables.Select(v => v.Name), .. f.Subflows.Where(s => s.Name != open.Subflow.Name).SelectMany(s => All(s.Steps)).SelectMany(Sets)]));
            var done = r.Count;
            // A step that is gone needs no further changes, however often the plan mentions it.
            var remain = r.Answer.Edited is { } g ? All(g.Subflows.Find(s => s.Name == open.Subflow.Name)!.Steps).Select(s => s.Id).ToHashSet() : null; var ids = All(open.Subflow.Steps).Select(s => s.Id).ToList();
            var moot = plan.Count(x => remain is not null && Regex.Match(x, @"\bstep (\d+)") is { Success: true } m && int.TryParse(m.Groups[1].Value, out var nr) && nr >= 1 && nr <= ids.Count && !remain.Contains(ids[nr - 1]));
            if (first && r.Wrong.Count == 0 && done < plan.Count - Math.Max(0, moot - 1)) r.Wrong.Add("Only " + done + " of " + plan.Count + " planned changes are there. Check that each one the user asked for is done: " + string.Join("; ", plan) + ".");
            // "Change step 3 from file.copy to file.move", and there is still no file.move.
            if (first && r.Answer.Edited is { } now2) foreach (var x in plan) if (Regex.Match(x, @"\bfrom [a-z]+\.\w+ to ([a-z]+\.\w+)") is { Success: true } m && Host.Actions.Find(m.Groups[1].Value) is { } kind && All(now2.Subflows.Find(s => s.Name == open.Subflow.Name)!.Steps).All(s => s.Action != kind.Id)) r.Wrong.Add("Planned was \"" + x + "\", but there is no " + kind.Id + ". \"change\" keeps the kind of step, so use replace with " + kind.Id + ".");
            // The plan itself can miss the second half of a sentence.
            var parts = Regex.Split(wish, @"[,;.]\s|\b(?:und|and|dann|then)\b", RegexOptions.IgnoreCase).Select(x => x.Trim()).Where(x => Verbs[..^1].Any(v => Regex.IsMatch(x, v, RegexOptions.IgnoreCase))).ToList();
            if (first && tries <= Rounds && r.Wrong.Count == 0 && done < parts.Count) r.Wrong.Add("The request has " + parts.Count + " parts, but there is only " + done + " change. Check that each part is done: " + string.Join("; ", parts) + ".");
            // Other mistakes come first, then this is asked once.
            first = first && r.Wrong.Count > 0 && !r.Wrong[^1].StartsWith("The request has") && !r.Wrong[^1].StartsWith("Only ") && !r.Wrong[^1].StartsWith("Planned was");
            if (r.Wrong.Any(w => w.StartsWith("Nothing in the flow"))) dead.UnionWith(r.Stuck);
            if (done < plan.Count && r.Wrong.Count > 0) least = Math.Min(plan.Count, 4);
            if (r.Wrong.Any(w => w.StartsWith("The message asks"))) least = 2;
            foreach (Match m in Regex.Matches(string.Join("\n", r.Wrong), @"Only ([\w.]+) creates it")) if (Host.Actions.Find(m.Groups[1].Value) is { } a && !pick.Contains(a)) pick.Add(a);
            return (r.Answer, r.Wrong);
        }, Rounds, stage, ct, Again);
    }
    public static async Task<AiAnswer> EditAtOnce(AiChat chat, string wish, string user, AiOpen open, IReadOnlyList<UiElement> elements, Action<string> stage, CancellationToken ct)
    {
        stage("build");
        return await Repair(chat, EditWideSystem, user, () => EditWide, t => ReadEdit(t, wish, open, elements) is var r ? (r.Answer, r.Wrong) : default, 1, stage, ct, Again);
    }

    static readonly Regex Ends = new(@"\b(a[mn]s? (ende|schluss)|zum schluss|abschließend|(at|to) the end|finally|in the end)\b(?! (jede|von jede|of each|of every|de[rs] (datei|liste|tabelle|zeile|text|dokument)|einer datei|of (the|a) (file|list|table|line|text|document)))", RegexOptions.IgnoreCase);
    static readonly Regex Keeps = new(@"behalt|bleib|stehen|erhalten|\b(lass|lasse) (die|alle) (schritte|aktionen)|\bkeep|\bstay|\bleave", RegexOptions.IgnoreCase);
    static readonly Regex Turns = new(@"änder|mach|wand[le]|\bsoll|nimm|nutz|verwend|tausch|change|turn|\bmake|convert|\buse\b|swap|should", RegexOptions.IgnoreCase);
    static readonly Regex Swaps = new(@"statt|ersetz|änder|ander|nicht mehr|bedingung|condition|prüf|instead|replac|change|no longer|different|check", RegexOptions.IgnoreCase);
    static readonly Regex Again_ = new(@"dupli|noch ?mal|noch ein|wiederhol|again|twice|another|zweimal|doppelt|\bjeweils|\beach time", RegexOptions.IgnoreCase);
    static readonly Regex Takes = new(@"entfern|lösch|\bweg|raus|ohne|nicht mehr|kein|streich|statt|ersetz|überflüssig|unnötig|nur noch|brauch|zusammenf|remove|delete|drop|without|instead|replac|no longer|get rid|only|\bnot\b|n't|unneeded|skip|\bcut\b|\bno\b", RegexOptions.IgnoreCase);

    /// <summary>Carries the changes out on a copy. Wrong lists what does not fit or was not there before.</summary>
    public static (AiAnswer Answer, List<string> Wrong, int Count, List<int> Stuck) ReadEdit(string json, string wish, AiOpen open, IReadOnlyList<UiElement> elements)
    {
        RawEdit raw;
        try { raw = JsonSerializer.Deserialize<RawEdit>(json, Paths.Json) ?? throw new JsonException(); }
        catch (JsonException e) { throw new FlowException(L.T("Die Antwort des Modells war nicht lesbar. Bitte noch einmal versuchen.", "The model's answer was not readable. Please try again."), e); }
        var flow = JsonSerializer.Deserialize<Flow>(JsonSerializer.Serialize(open.Flow, Paths.Json), Paths.Json)!;
        var sub = flow.Subflows.Find(s => s.Name == open.Subflow.Name)!;
        // Numbers mean the flow as it was shown, so they are turned into steps before anything moves.
        var was = All(sub.Steps).ToList();
        var wrong = new List<string>();
        var fresh = new HashSet<Step>();
        // What was put behind a step, and the new condition or loop around it: later changes in the same answer refer to them by that number.
        var behind = new Dictionary<Step, Step>(); var around = new Dictionary<Step, Step>(); var hollow = new List<(Step Box, string Var, int Nr)>();
        var count = 0; var ignored = false; var still = new List<string>(); var stuck = new List<int>();
        foreach (var (c, i) in (raw.Changes ?? []).Select((c, i) => (c, i + 1)))
        {
            var where = "Change " + i + " (" + c.Do + (c.Step > 0 ? " step " + c.Step : "") + ")";
            void No(string why) => wrong.Add(where + ": " + why);
            // Small models like to rename things along the way. A name the user did not say is not wanted.
            bool Said(string? x) => wish.Contains(x?.Trim('%', ' ') ?? "", StringComparison.OrdinalIgnoreCase);
            if (c.Do == "rename" && !(Said(c.New) && (Said(c.Old) || Regex.IsMatch(wish, "nenn|heiß|heiss|renam|\\bcall", RegexOptions.IgnoreCase)))) { ignored = true; continue; }
            count++;
            if (c.Do == "rename") { Rename(flow, c.Old, c.New, No); continue; }
            if (c.Do == "insert" && c.Step == 0) c.Step = was.Count;
            if (c.Do == "insert" && was.Count == 0) { sub.Steps.AddRange(Make(c.Steps)); continue; }
            if (c.Step < 1 || c.Step > was.Count) { No("there is no step " + c.Step + ". The steps are 1 to " + was.Count + "."); continue; }
            var s = was[c.Step - 1];
            if (ListWith(sub.Steps, s) is not { } l) { if (c.Do != "remove") No("step " + c.Step + " was already taken out by an earlier change."); continue; }
            var at = l.IndexOf(s);
            Step Goal(Step x) => c.Place is not ("before" or "inside" or "else") && x == was[^1] && Ends.IsMatch(wish) ? sub.Steps.Find(t => All([t]).Contains(x)) ?? x : x;
            if (c.Do == "insert" && Goal(s) is var top && top != s) { s = top; l = sub.Steps; at = l.IndexOf(s); }
            void Behind(Step to, List<Step> items)
            {
                if (c.Place is "before" or "inside" or "else") { Put(ListWith(sub.Steps, to)!, to, c.Place, items, No); return; }
                to = Goal(to);
                var tail = behind.TryGetValue(to, out var b) && ListWith(sub.Steps, b) is not null ? b : to;
                Put(ListWith(sub.Steps, tail)!, tail, c.Place, items, No); behind[to] = items[^1];
            }
            switch (c.Do)
            {
                case "change":
                {
                    var old = new OrderedDictionary<string, string>(s.Params);
                    // "Only files above 1 MB" is one more condition, not another one in place of the first.
                    if (s.Action == "if.if" && s.Children is { Count: > 0 } held && c.Params?.GetValueOrDefault("left") is { } other && old.GetValueOrDefault("left") is { Length: > 0 } first && other.Trim() != first && !Swaps.IsMatch(wish))
                    {
                        No("the condition " + first + " " + (old.GetValueOrDefault("op") ?? "eq") + " " + old.GetValueOrDefault("right") + " would be lost, but nobody asked for that. Keep step " + c.Step + " and add the new condition inside it: wrap from step " + (was.IndexOf(held[0]) + 1) + " to " + (was.IndexOf(All([held[^1]]).Last()) + 1) + " with if.if.");
                        break;
                    }
                    Set(s, c.Params, No);
                    // Two values changed are two things done.
                    count += s.Params.Count(x => old.GetValueOrDefault(x.Key) != x.Value) is > 1 and var m ? m - 1 : 0;
                    if (Equal(old, s.Params)) stuck.Add(c.Step);
                    if (Equal(old, s.Params)) still.Add("Step " + c.Step + " already has these values, so nothing changed. " + s.Action + " stays the same kind of step with \"change\". For another kind of step use replace with another action, for a condition or something more use insert or wrap.");
                    break;
                }
                case "remove":
                    // Putting a step into something and taking it out in the same breath: it was meant to move.
                    if (around.ContainsKey(s) && !Regex.IsMatch(wish, @"entfern|lösch|streich|\bweg\b|raus|remove|delete|drop|get rid", RegexOptions.IgnoreCase)) break;
                    // "Take the loop away but keep the steps" is no removal of the steps.
                    if (s.Children is { Count: > 0 } kept && Keeps.IsMatch(wish)) { l.RemoveRange(at, Span(l, at)); l.InsertRange(at, kept); break; }
                    if (!Takes.IsMatch(wish) && !raw.Changes!.Any(x => x.Do == "insert" && Flat(x.Steps).Any(y => y.Action == s.Action && s.Params.Count(p => (y.Params?.GetValueOrDefault(p.Key) ?? "").Contains(p.Value)) * 2 >= s.Params.Count))) { No("the request does not ask to take anything away."); break; }
                    l.RemoveRange(at, Span(l, at)); break;
                case "replace":
                {
                    var made = Make(c.Steps);
                    if (made.Count == 0) { No("\"steps\" is empty. To take a step out use remove."); break; }
                    // Another name for the copy: without the copying the originals would be renamed.
                    if (s.Action is "file.copy" or "file.move" && !Takes.IsMatch(wish) && All(made).Any(x => x.Action == "file.rename") && All(made).All(x => x.Action is not ("file.copy" or "file.move"))) { count += made.Count - 1; l.InsertRange(at + 1, made); break; }
                    // A question first: what the other steps still need stays behind it.
                    if (made.All(x => x.Action.StartsWith("dialog.")) && !Takes.IsMatch(wish) && Sets(s).Except(made.SelectMany(Sets), StringComparer.OrdinalIgnoreCase).Intersect(All(sub.Steps).Where(x => x != s).SelectMany(x => x.Params.Values).SelectMany(Uses), StringComparer.OrdinalIgnoreCase).Any()) { count += made.Count - 1; l.InsertRange(at, made); break; }
                    // One of the new steps is the old one with other values, the rest goes around it.
                    if (made.Count > 1 && made.FindIndex(x => x.Action == s.Action) is >= 0 and var own && made.Count(x => x.Action == s.Action) == 1 && s.Children is null)
                    {
                        Set(s, Flat(c.Steps).First(x => x.Action == s.Action).Params, No); s.Outputs ??= made[own].Outputs; count += made.Count - 1;
                        l.InsertRange(at + 1, made[(own + 1)..]); l.InsertRange(at, made[..own]); break;
                    }
                    if (made is [{ Children: not null } shell] && s.Children is null && (!Takes.IsMatch(wish) || Skips.IsMatch(wish)) && All(shell.Children).All(x => x.Action != s.Action)) { No("step " + c.Step + " (" + s.Action + ") would be gone. To let it depend on a condition or repeat it, use wrap with step " + c.Step + "."); break; }
                    if (made is not [var only] || only.Action != s.Action) if (!Takes.IsMatch(wish) && !Turns.IsMatch(wish)) { No("nothing in the request says that step " + c.Step + " goes away. Use insert to add steps next to it."); break; }
                    if (s.Children is { Count: > 0 } lost && !Takes.IsMatch(wish) && made.All(x => x.Children is null)) { No("step " + c.Step + " holds " + All(lost).Count() + " more steps that would be gone. Leave it, and use insert for what is new."); break; }
                    // A second condition comes on top of the first one, unless the wish is about changing it.
                    if (made is [{ Children: not null } more] && ShapeOf(s) == Shape.If && more.Action == s.Action && Span(l, at) == 1 && !Swaps.IsMatch(wish) && more.Params.GetValueOrDefault("left") != s.Params.GetValueOrDefault("left")) { more.Children = [s]; l[at] = more; around[s] = more; break; }
                    // The same kind of step again is a change, so its identity and everything not mentioned stay.
                    if (made is [var one] && one.Action == s.Action) { Set(s, one.Params, No); if (one.Children is { Count: > 0 } kids && s.Children is not { Count: > 0 }) s.Children = kids; break; }
                    // Another loop or condition around the same steps.
                    if (made.LastOrDefault(x => x.Children is not null && ShapeOf(x) is not (Shape.Else or Shape.ElseIf)) is { } box && s.Children is { Count: > 0 } inner && (box.Children!.Count == 0 || Same(box.Children, inner))) box.Children = inner;
                    if (ShapeOf(s) == Shape.If && ShapeOf(made[^1]) != Shape.If) l.RemoveRange(at, Span(l, at)); else l.RemoveAt(at);
                    l.InsertRange(at, made); break;
                }
                case "insert":
                {
                    var made = Make(c.Steps);
                    if (made.Count == 0) { No("\"steps\" is empty."); break; }
                    // A copy, named once as copy and once written out.
                    if (made is [var again] && raw.Changes!.Any(x => x.Do == "copy" && x.Step >= 1 && x.Step <= was.Count && was[x.Step - 1] is var o && o.Action == again.Action && Equal(o.Params, again.Params))) break;
                    count += All(made).Count() - 1;
                    // Copies of steps that exist, inside something new: the originals are meant.
                    var core = made is [{ Children: not null } outer] ? outer : null;
                    while (core?.Children is [{ Children: not null } deeper]) core = deeper;
                    if (core?.Children is { Count: > 0 } copies && made[0] is var hull && copies.All(x => x.Children is null) && copies.Any(x => x.Action != "file.info") && Row(copies) is { } row && (c.Place == "inside" ? ListWith(sub.Steps, row[0]) == s.Children : ListWith(sub.Steps, row[0]) == l && at >= l.IndexOf(row[0]) - 1 && at <= l.IndexOf(row[0]) + row.Count))
                    {
                        var home = ListWith(sub.Steps, row[0])!; var from = home.IndexOf(row[0]);
                        core.Children = row; home.RemoveRange(from, row.Count); home.Insert(from, hull); break;
                    }
                    if (!Again_.IsMatch(wish) && made is [{ Children: null } only] && (c.Place == "inside" ? s.Children ?? [] : l.Skip(Math.Max(0, at - 1)).Take(3)).FirstOrDefault(x => was.Contains(x) && x.Action == only.Action && x.Params.Count > 0 && Equal(x.Params, only.Params)) is { } there) { No("step " + (was.IndexOf(there) + 1) + " already does exactly this. Add only what is missing."); break; }
                    var twice = All(made).Count(x => was.Any(y => y.Action == x.Action && y.Params.Count > 0 && Equal(x.Params, y.Params)));
                    if (twice > 1 && !Regex.IsMatch(wish, "kopier|copy", RegexOptions.IgnoreCase) && !Again_.IsMatch(wish)) No(twice + " of the new steps are already in the flow. Only add what is missing, and use wrap or move for steps that exist.");
                    // Instead of the step behind the loop: "after" the last step inside it is meant as after the loop.
                    if (c.Place == "after" && c.Step < was.Count && Regex.IsMatch(wish, @"\b(statt\w*|instead|dafür)\b", RegexOptions.IgnoreCase) && raw.Changes!.Any(x => x.Do == "remove" && x.Step == c.Step + 1) && sub.Steps.Find(x => x != s && All(x.Children).LastOrDefault() == s) is { } whole
                        && !made.SelectMany(x => All([x])).SelectMany(x => x.Params.Values).SelectMany(Uses).Intersect(All([whole]).SelectMany(Sets), StringComparer.OrdinalIgnoreCase).Any()) { Put(sub.Steps, whole, "after", made, No); break; }
                    // Before the loop there is no item yet that a condition could look at.
                    if (c.Place == "before" && s is { Action: "loop.foreach", Children: { } first } && made is [{ Action: "if.if" } ask] && ask.Params.Values.SelectMany(Uses).Intersect(Sets(s), StringComparer.OrdinalIgnoreCase).Any()) { first.Insert(0, ask); break; }
                    if (c.Place is "inside" or "else" && s.Children is null && around.TryGetValue(s, out var frame)) { Put(ListWith(sub.Steps, frame)!, frame, c.Place, made, No); break; }
                    // Two things behind the same step come in the order they were named.
                    if (c.Place is not ("before" or "inside" or "else"))
                    {
                        var tail = behind.TryGetValue(s, out var b) && ListWith(sub.Steps, b) is not null ? b
                            : around.TryGetValue(s, out var w) && ShapeOf(w) == Shape.Loop && w.Children![^1] == s && !Regex.IsMatch(wish, @"\b(jede\w*|jeweils|each|every|runde|round)\b", RegexOptions.IgnoreCase) ? w : s;
                        Put(ListWith(sub.Steps, tail)!, tail, c.Place, made, No); behind[s] = made[^1]; break;
                    }
                    Put(l, s, c.Place, made, No); break;
                }
                case "move":
                {
                    if (c.To < 1 || c.To > was.Count || c.To == c.Step) { No("\"to\" must be the number of another step."); break; }
                    var to = was[c.To - 1];
                    var part = l.GetRange(at, Span(l, at));
                    if (All(part).Contains(to)) { No("a step cannot move into itself."); break; }
                    if (ListWith(sub.Steps, to) is null) { No("step " + c.To + " was already taken out."); break; }
                    if (c.Place == "inside" && to.Children is null) { No(to.Action + " cannot hold steps. Use before or after."); break; }
                    l.RemoveRange(at, part.Count);
                    Behind(to, part); break;
                }
                case "copy":
                {
                    if (c.To < 1 || c.To > was.Count || ListWith(sub.Steps, was[c.To - 1]) is not { } goal) { No("\"to\" must be the number of a step that is still there."); break; }
                    var twin = JsonSerializer.Deserialize<List<Step>>(JsonSerializer.Serialize(l.GetRange(at, Span(l, at)), Paths.Json), Paths.Json)!;
                    foreach (var x in All(twin)) { x.Id = Step.NewId(); fresh.Add(x); }
                    Behind(was[c.To - 1], twin); break;
                }
                case "wrap":
                {
                    var last = c.To >= 1 && c.To <= was.Count ? was[c.To - 1] : s;
                    // The end may lie deeper inside or further out: the steps on the common level count.
                    while (l is not null && !l.Any(x => All([x]).Contains(last))) { var up = All(sub.Steps).FirstOrDefault(x => x.Children == l); if (up is null) break; s = up; l = ListWith(sub.Steps, up)!; }
                    at = l!.IndexOf(s);
                    var end = l.FindIndex(x => All([x]).Contains(last));
                    if (end < at) { No("\"to\" must not lie before \"step\"."); break; }
                    end += Span(l, end) - 1;
                    if (c.With is null || Make([c.With]) is not [{ Children: not null } box]) { No("\"with\" must be a loop or condition."); break; }
                    if (ShapeOf(s) is Shape.Else or Shape.ElseIf or Shape.Case or Shape.Default) { No("an \"otherwise\" cannot be wrapped alone. Name the steps inside it."); break; }
                    // A condition on the single item means the inside of the loop, not the loop as a whole.
                    if (ShapeOf(box) == Shape.If && at == end && s is { Action: "loop.foreach", Children: { Count: > 0 } body } && box.Params.Values.SelectMany(Uses).Intersect(Sets(s), StringComparer.OrdinalIgnoreCase).Any())
                    {
                        foreach (var x in body) around[x] = box;
                        box.Children = [.. body]; body.Clear(); body.Add(box); break;
                    }
                    var part = l.GetRange(at, end - at + 1);
                    foreach (var x in part) around[x] = box;
                    // A condition on something that these steps find out cannot stand before them.
                    var early = All(sub.Steps).TakeWhile(x => x != s).SelectMany(Sets).Concat(flow.Variables.Select(v => v.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    if (ShapeOf(box) == Shape.If && box.Params.Values.SelectMany(Uses).FirstOrDefault(v => !early.Contains(v) && All(part).SelectMany(Sets).Contains(v, StringComparer.OrdinalIgnoreCase)) is { } late)
                    {
                        box.Children = []; l.Insert(end + 1, box); hollow.Add((box, late, c.Step)); behind[s] = box; break;
                    }
                    box.Children = part;
                    l.RemoveRange(at, part.Count); l.Insert(at, box); break;
                }
                case "unwrap":
                    if (s.Children is not { } inside) { No("step " + c.Step + " holds no steps."); break; }
                    l.RemoveRange(at, Span(l, at)); l.InsertRange(at, inside); break;
                case "off": s.Disabled = true; break;
                case "on": s.Disabled = null; break;
                case "onError" when s.OnError is { Mode: "goto" or "subflow" } own && !Regex.IsMatch(wish, @"weiter|ignor|stopp|anhalt|abbr|continue|ignore|stop|abort", RegexOptions.IgnoreCase): own.Retries = Math.Clamp(c.Retries, 0, 100); break;
                case "onError": s.OnError = c.Mode is "continue" || c.Retries > 0 ? new() { Mode = c.Mode ?? "stop", Retries = Math.Clamp(c.Retries, 0, 100), RetryDelay = s.OnError?.RetryDelay ?? 2 } : null; break;
                default: No("this kind of change does not exist."); break;
            }
        }
        Settle(wish, sub.Steps, was.Select(x => x.Id).ToHashSet(), flow.Variables.Select(v => v.Name));
        // Settling may have filled it.
        foreach (var (box, name, nr) in hollow.Where(h => h.Box.Children is null or { Count: 0 }))
            wrong.Add(box.Action + " looks at %" + name + "%, which step " + nr + " finds out. So it stands behind step " + nr + " and is still empty. Name the wrap again, then insert what depends on it with place \"inside\" and step " + nr + ", and what happens otherwise with place \"else\" and step " + nr + ".");
        var goals = All(open.Subflow.Steps).Where(s => s.Id.Length > 0).DistinctBy(s => s.Id).ToDictionary(s => s.Id, s => s.Params);
        Spell(sub.Steps, s => !goals.TryGetValue(s.Id, out var p) || !Equal(p, s.Params), (s, k) => goals.GetValueOrDefault(s.Id)?.GetValueOrDefault(k) != s.Params[k]);
        NamesInTargets(sub.Steps, s => goals.TryGetValue(s.Id, out var p) && p.GetValueOrDefault("target") != s.Params.GetValueOrDefault("target"));
        flow.Variables.AddRange((raw.Variables ?? []).Select(v => new FlowVar { Name = v.Name.Trim('%', ' '), Default = v.Default ?? "" }).Where(v => v.Name.Length > 0 && flow.Variables.All(x => !x.Name.Equals(v.Name, StringComparison.OrdinalIgnoreCase))));

        string Key((string Step, string? Param, string Message) x) => x.Step + "|" + x.Param + "|" + x.Message;
        var before = Validator.Check(Host.Actions, open.Flow, elements).Where(x => x.Level == "error").Select(x => Key((x.StepId, x.Param, x.Message))).ToHashSet();
        var left = Validator.Check(Host.Actions, flow, elements).Where(x => x.Level == "error" && !before.Contains(Key((x.StepId, x.Param, x.Message)))).ToList();
        var by = flow.Subflows.SelectMany(x => All(x.Steps)).DistinctBy(x => x.Id).ToDictionary(x => x.Id);
        var notes = wrong.Count > 0 ? new List<string> { L.T("Ein Teil der Änderung passte nicht zum Flow und fehlt. Beschreib ihn bitte genauer, am besten mit der Nummer des Schritts.", "A part of the change did not fit the flow and is missing. Please describe it in more detail, best with the number of the step.") } : [];
        foreach (var x in left)
        {
            var s = by[x.StepId]; var a = Host.Actions.Find(s.Action);
            notes.Add((a is null ? s.Action : L.T(a.Name.De, a.Name.En) + (a.Params.Find(p => p.Name == x.Param) is { } p ? " (" + L.T(p.Label.De, p.Label.En) + ")" : "")) + ": " + x.Message);
            wrong.Add((was.FindIndex(w => w.Id == s.Id) is >= 0 and var nr ? "Step " + (nr + 1) + " " : "New step ") + s.Action + (x.Param is null ? "" : ", " + x.Param + (s.Params.GetValueOrDefault(x.Param) is { } v ? " = " + JsonSerializer.Serialize(Shown(x.Param, v), Json) : ""))
                // The message may quote a piece of the hidden value.
                + ": " + (x.Param is not null && s.Params.GetValueOrDefault(x.Param) is { } h && Shown(x.Param, h) != h ? "the hidden value uses a variable that is not set or is written wrong." : x.Message + Source(x.Message, All(sub.Steps))));
        }
        var same = JsonSerializer.Serialize(flow, Paths.Json) == JsonSerializer.Serialize(open.Flow, Paths.Json);
        if (same && wrong.Count == 0) { wrong.Add("Nothing in the flow has changed."); wrong.AddRange(still); wrong.Add("Name at least one change that does what the user wants."); notes.Add(L.T("Daran würde sich im Flow nichts ändern.", "This would not change anything in the flow.")); }
        if (Otherwise.IsMatch(wish) && !same && All(sub.Steps).Any(s => ShapeOf(s) == Shape.If) && All(sub.Steps).Concat(was).All(s => ShapeOf(s) != Shape.Else))
            wrong.Add("What happens otherwise belongs into the condition: insert it with place \"else\" and the number of the condition.");
        var values = string.Join("\n", open.Flow.Subflows.Concat(flow.Subflows).SelectMany(x => All(x.Steps)).SelectMany(x => x.Params.Values));
        foreach (Match m in Paths_.Matches(wish)) if (Tidy(m.Value) is var v && !Mentions(values, v)) wrong.Add("The request mentions " + v + ", but no step uses it.");
        // A step that moved in front of the one that fills its variable.
        static HashSet<string> Late(IEnumerable<Step> x, IEnumerable<string> given)
        {
            var q = x.ToList(); var have = given.ToHashSet(StringComparer.OrdinalIgnoreCase); var r = new HashSet<string>();
            foreach (var s in q) { foreach (var v in s.Params.Values.SelectMany(Uses)) if (!have.Contains(v) && q.Any(y => Sets(y).Contains(v, StringComparer.OrdinalIgnoreCase))) r.Add(s.Id + "|" + v); have.UnionWith(Sets(s)); }
            return r;
        }
        var given = open.Flow.Variables.Select(v => v.Name).Concat(open.Flow.Subflows.Where(x => x != open.Subflow).SelectMany(x => All(x.Steps)).SelectMany(Sets)).ToList();
        foreach (var x in Late(All(sub.Steps), given).Except(Late(All(open.Subflow.Steps), given)))
            if (x.Split('|') is [var id, var v] && was.FindIndex(w => w.Id == id) is >= 0 and var nr) wrong.Add("Step " + (nr + 1) + " " + was[nr].Action + " uses %" + v + "%, but now it only gets its value in a later step. What fills it has to stay before it: move that too.");
        bool Unsaved(IEnumerable<Step> x) => x.ToList() is var q && q.Any(s => s.Action is "excel.write" or "excel.append" or "excel.format" or "excel.sort" or "excel.fill") && q.All(s => s.Action != "excel.save" && !(s.Action == "excel.close" && s.Params.GetValueOrDefault("save") == "true"));
        if (Unsaved(All(sub.Steps)) && !Unsaved(All(open.Subflow.Steps))) wrong.Add("The Excel file is changed but never saved. excel.save belongs after the changes.");
        return (new(ignored ? "" : raw.Text ?? "", [], [], notes, All(sub.Steps).Any(s => fresh.Contains(s) && Host.Actions.Find(s.Action)?.Risky == true)) { Edited = same ? null : flow }, wrong, count, stuck);

        // Steps next to each other that are the same as these.
        List<Step>? Row(List<Step> copies)
        {
            foreach (var l in All(sub.Steps).Select(x => x.Children).OfType<List<Step>>().Prepend(sub.Steps))
                for (var i = 0; i + copies.Count <= l.Count; i++)
                    if (copies.Select((x, j) => was.Contains(l[i + j]) && l[i + j].Action == x.Action && x.Params.Count > 0 && Equal(l[i + j].Params, x.Params)).All(x => x)) return l.GetRange(i, copies.Count);
            return null;
        }

        List<Step> Make(List<NestStep>? l)
        {
            var flat = Flat(l).ToList();
            // Large models count the level from the start of the flow instead of from the place where the steps go.
            if (flat.Count > 0 && flat.Min(x => x.Depth) is > 0 and var up) foreach (var x in flat) x.Depth -= up;
            foreach (var x in flat) Mend(x);
            foreach (var x in flat) foreach (var k in x.Params?.Keys.ToList() ?? [])
                if (x.Params![k].Contains(Mask))
                    if (was.Where(y => y.Action == x.Action && y.Params.ContainsKey(k)).Select(y => y.Params[k]).Distinct().ToList() is [var real] && (x.Params[k] == Mask ? real : Unmask(x.Params[k], real)) is var open && !open.Contains(Mask)) x.Params[k] = open;
                    else { x.Params.Remove(k); wrong.Add("New step " + x.Action + ", " + k + ": the hidden value is not known. Leave it out."); }
            var flaws = new List<Flaw>();
            var r = FlatFlow.Build(Host.Actions, flat, flaws, true);
            wrong.AddRange(flaws.Select(f => "New step " + f.Action + (f.Param is null ? "" : ", " + f.Param) + ": " + f.Message));
            foreach (var x in All(r)) fresh.Add(x);
            return r;
        }
        void Set(Step s, OrderedDictionary<string, string>? p, Action<string> no)
        {
            var all = new OrderedDictionary<string, string>(s.Params);
            var given = new FlatStep { Id = s.Id, Action = s.Action, Params = p is null ? [] : new(p) };
            Mend(given);
            foreach (var (k, v) in given.Params!)
                if (v.Contains(Cut)) no("a long text was cut off in the list. Leave " + k + " as it is, or write it in full.");
                else if (Unmask(v, s.Params.GetValueOrDefault(k) ?? "") is var open && !open.Contains(Mask)) all[k] = open;
            given.Params = all;
            var flaws = new List<Flaw>();
            if (FlatFlow.Build(Host.Actions, [given], flaws) is [var made]) s.Params = made.Params;
            foreach (var f in flaws) no((f.Param is null ? "" : f.Param + ": ") + f.Message);
        }
    }

    static Shape? ShapeOf(Step s) => Host.Actions.Find(s.Action)?.Shape;
    static List<Step>? ListWith(List<Step> l, Step s) => l.Contains(s) ? l : l.Select(x => x.Children is { } c ? ListWith(c, s) : null).FirstOrDefault(x => x is not null);
    /// <summary>A condition counts together with its branches.</summary>
    static int Span(List<Step> l, int at)
    {
        var n = 1;
        if (ShapeOf(l[at]) == Shape.If) while (at + n < l.Count && ShapeOf(l[at + n]) is Shape.ElseIf or Shape.Else) n++;
        return n;
    }
    static bool Equal(OrderedDictionary<string, string> a, OrderedDictionary<string, string> b) => a.Count == b.Count && a.All(x => b.GetValueOrDefault(x.Key) == x.Value);
    static bool Same(List<Step> a, List<Step> b) => All(a).Select(x => x.Action).SequenceEqual(All(b).Select(x => x.Action));
    static void Put(List<Step> l, Step next, string? place, List<Step> items, Action<string> no)
    {
        var at = l.IndexOf(next);
        switch (place)
        {
            case "inside":
                if (next.Children is { } c) c.AddRange(items); else no(next.Action + " cannot hold steps. Use before or after.");
                break;
            case "else":
                var span = Span(l, at);
                if (ShapeOf(next) == Shape.Else) next.Children!.AddRange(items);
                else if (ShapeOf(next) != Shape.If) no("only a condition has an \"else\".");
                else if (ShapeOf(l[at + span - 1]) == Shape.Else) l[at + span - 1].Children!.AddRange(items);
                else l.Insert(at + span, new Step { Action = "if.else", Children = items });
                break;
            // Nothing may stand between a condition and its "otherwise".
            case "before":
                while (at > 0 && ShapeOf(l[at]) is Shape.Else or Shape.ElseIf) at--;
                l.InsertRange(at, items); break;
            default:
                while (at > 0 && ShapeOf(l[at]) is Shape.Else or Shape.ElseIf) at--;
                l.InsertRange(at + Span(l, at), items); break;
        }
    }

    /// <summary>A variable gets a new name everywhere: where it is set, and in every expression that uses it.</summary>
    static void Rename(Flow flow, string? from, string? to, Action<string> no)
    {
        from = from?.Trim('%', ' ') ?? ""; to = to?.Trim('%', ' ') ?? "";
        if (!Regex.IsMatch(to, @"^[\p{L}_][\p{L}\p{N}_]*$")) { no("\"" + to + "\" is not a valid name for a variable."); return; }
        var hits = 0;
        var word = new Regex(@"(?<![\w.])" + Regex.Escape(from) + @"(?!\w)", RegexOptions.IgnoreCase);
        // Texts in quotes inside an expression are no names.
        string Swap(string v) => Regex.Replace(v, "%[^%]+%", m => Regex.Replace(m.Value, @"'[^']*'|""[^""]*""|[^'""]+", p => p.Value[0] is '\'' or '"' ? p.Value : word.Replace(p.Value, _ => { hits++; return to; })));
        foreach (var v in flow.Variables.Where(v => v.Name.Equals(from, StringComparison.OrdinalIgnoreCase))) { v.Name = to; hits++; }
        foreach (var s in flow.Subflows.SelectMany(x => All(x.Steps)))
        {
            var d = Host.Actions.Find(s.Action);
            foreach (var k in s.Params.Keys.ToList())
                if (d?.Params.Find(p => p.Name == k)?.Type == "variable" && s.Params[k].Trim('%', ' ').Equals(from, StringComparison.OrdinalIgnoreCase)) { s.Params[k] = to; hits++; }
                else s.Params[k] = Swap(s.Params[k]);
            foreach (var o in d?.Outputs ?? [])
                if ((s.Outputs?.GetValueOrDefault(o.Name) ?? o.Name).Equals(from, StringComparison.OrdinalIgnoreCase)) { (s.Outputs ??= [])[o.Name] = to; hits++; }
        }
        if (hits == 0) no("there is no variable \"" + from + "\".");
    }
}
