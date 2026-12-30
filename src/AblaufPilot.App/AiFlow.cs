using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AblaufPilot.App;

public sealed record AiTurn(string Role, string Text);
/// <summary>One request to a model. The answer is JSON in the given shape.</summary>
public delegate Task<string> AiChat(string system, IReadOnlyList<AiTurn> turns, JsonObject schema, CancellationToken ct);

/// <summary>
/// Turns a wish into a flow. Large models get everything at once. Small ones get several short requests, and the program
/// does what they are bad at: finding the right actions among hundreds and keeping to names and allowed values.
/// </summary>
public static class AiFlow
{
    static readonly string[] Basics = ["loop.foreach", "loop.count", "if.if", "var.set", "dialog.message"];
    // Small models get an "else" list inside a condition instead of these.
    static readonly Shape[] Hidden = [Shape.Else, Shape.ElseIf, Shape.Switch, Shape.Case, Shape.Default, Shape.Label, Shape.Comment];
    static bool Holds(ActionDef a) => a.Shape is not (Shape.Step or Shape.Label or Shape.Comment);
    const int MostActions = 30, Rounds = 2;

    static JsonObject Obj(params (string Name, JsonNode Type)[] p) => new() { ["type"] = "object", ["properties"] = new JsonObject(p.Select(x => KeyValuePair.Create(x.Name, (JsonNode?)x.Type))), ["required"] = new JsonArray([.. p.Select(x => (JsonNode)x.Name)]), ["additionalProperties"] = false };
    static JsonObject Arr(JsonNode item, int max = 0) { var a = new JsonObject { ["type"] = "array", ["items"] = item }; if (max > 0) a["maxItems"] = max; return a; }
    static JsonObject Str => new() { ["type"] = "string" };
    static JsonObject OneOf(IEnumerable<string> v) => new() { ["type"] = "string", ["enum"] = new JsonArray([.. v.Select(x => (JsonNode)x)]) };

    /// <summary>For large models: any action, checked afterwards.</summary>
    public static JsonObject WideSchema => Obj(("text", Str), ("variables", Arr(Obj(("name", Str), ("default", Str)))),
        ("steps", Arr(Obj(("action", Str), ("depth", new JsonObject { ["type"] = "integer" }), ("params", Arr(Obj(("name", Str), ("value", Str)))), ("outputs", Arr(Obj(("name", Str), ("value", Str))))))));

    /// <summary>For small models: only the chosen actions, each with exactly its own parameters and values. Steps lie inside each other, so nothing can end up on a wrong level.</summary>
    public static JsonObject TightSchema(IEnumerable<ActionDef> actions, bool forever = false, bool over = false)
    {
        var step = new JsonObject { ["anyOf"] = new JsonArray([.. actions.Select(a =>
        {
            var must = a.Params.Where(p => p.Required && p.When is null && (p.Default.Length == 0 || p.Type == "variable")).Select(p => (JsonNode)p.Name).ToArray();
            var o = Obj(("action", OneOf([a.Id])), ("params", new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(a.Params.Select(p => KeyValuePair.Create(p.Name, (JsonNode?)(p.Type switch { "enum" => OneOf(p.Options!.Select(o => o.Value).Where(v => (forever || v != "permanent") && (over || p.Name != "exists" || v != "overwrite"))), "bool" => OneOf(["true", "false"]), _ => Str })))), ["required"] = new JsonArray(must), ["additionalProperties"] = false }));
            var p = (JsonObject)o["properties"]!;
            if (a.Outputs.Count > 0) p["outputs"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(a.Outputs.Select(x => KeyValuePair.Create(x.Name, (JsonNode?)Str))), ["additionalProperties"] = false };
            if (Holds(a)) { p["steps"] = Arr(Ref, 15); ((JsonArray)o["required"]!).Add("steps"); }
            if (a.Shape == Shape.If) p["else"] = Arr(Ref, 15);
            return (JsonNode)o;
        })]) };
        var r = Obj(("steps", Arr(Ref, 25)), ("text", Str));
        r["$defs"] = new JsonObject { ["step"] = step };
        return r;
    }
    static JsonObject Ref => new() { ["$ref"] = "#/$defs/step" };

    static string Tongue => L.Lang == "en" ? "English" : "German";
    static string Values => $"""
        Parameter values are text. Variables and calculations go between percent signs: %Name%, %Count + 1%, %List[0]%, %Row['Column']%, %upper(Name)%. A literal percent sign is %%. Functions: {string.Join(", ", Functions.Names)}.
        """;

    public static string WideSystem => $"""
        You build flows for AblaufPilot, a Windows desktop automation tool. Answer with JSON only: a short "text" for the user in {Tongue}, "variables" (inputs the flow needs from outside, usually empty) and "steps".
        "steps" is a flat list in order. "depth" is the nesting level: a step inside a loop, condition, case or group has the depth of that step plus one. else and elseif have the same depth as their if. case and default sit inside switch.
        Use only the actions listed below, with their exact ids and parameter names. Leave out parameters that keep their default. "outputs" renames results; without it a result is stored in a variable with the listed output name.
        {Values}
        Never put passwords into a flow. Do not invent UI elements: if a needed element does not exist, use a clear name for it and say in "text" that it has to be picked. Prefer actions that do not delete anything. If something is unclear, choose the simplest reading and mention it in "text".

        Actions, as id (name): parameters -> outputs. {FlatFlow.LineLegend}
        {Catalogue.Value}
        """;
    static readonly Lazy<string> Catalogue = new(() => string.Join("\n", Host.Actions.Actions.Values.Select(FlatFlow.Line)));

    public static string SmallSystem => $"""
        You build automations for Windows as a list of steps. Answer with JSON only.
        Rules:
        - Use only the actions listed in the request. Leave out parameters that keep their default.
        - Loops and conditions carry their own list "steps". A condition can also have "else", the steps for "otherwise".
        - A result is stored in a variable with the name after "->". Later steps use it as %Name%. Every %Name% needs an earlier step that creates it.
        - Inside loop.foreach the current item is %CurrentItem%. Inside loop.count the number is %LoopIndex%.
        - Several files or items in one parameter: one per line, or a list variable.
        - Cover every part of the request, also what comes after "otherwise", "sonst" or "at the end".
        - Dots read details: a file has %CurrentItem.Name%, %CurrentItem.NameWithoutExtension%, %CurrentItem.Extension%, %CurrentItem.Size%, %CurrentItem.Directory%.
        - {Values.Trim()}
        - Take file paths, names and texts exactly as the user wrote them.
        - Do only what was asked, with as few steps as possible. Never write a password.
        - "text" is one short sentence for the user in {Tongue}.
        """;

    // What a name alone does not tell. Only for actions where models went wrong.
    static readonly Dictionary<string, string> Tips = new()
    {
        ["excel.read"] = "For a single cell %ExcelData% is its value. For a range or the whole sheet it is a table: loop over it, columns as %CurrentItem['Name']%.",
        ["excel.append"] = "Writes one new row; several cells as a list: %[A, B]%.",
        ["file.write"] = "This writes and also appends lines to files on disk.",
        ["text.append"] = "Only changes a variable, never a file.",
        ["file.readCsv"] = "Loop over the table, columns as %CurrentItem['Name']%.",
        ["http.request"] = "Use this for a web service or JSON address, then json.parse.",
        ["http.download"] = "Only for saving a file.",
        ["json.parse"] = "Fields as %JsonObject['name']%.",
        ["flow.log"] = "Only a note in the run history. To show the user something take dialog.message.",
        ["folder.files"] = "%Files.Count% is their number.",
        ["date.subtract"] = "Age in days: from = %CurrentDateTime%, minus = %CurrentItem.LastModified%.",
        ["date.now"] = "%CurrentDateTime% is a date, text.fromDate makes a text of it.",
        ["system.run"] = "Starts a program, for example app = notepad.exe, or opens a file with its usual program.",
        ["browser.fill"] = "The element is a clear name such as 'User name'; the user picks it later.",
    };

    // ---- examples a small model can copy from; a test keeps them valid
    public sealed record Example(string Wish, FlatStep[] Steps);
    static FlatStep S(int depth, string action, params (string, string)[] p) { var s = new FlatStep { Action = action, Depth = depth, Params = [] }; foreach (var (k, v) in p) s.Params[k] = v; return s; }
    static FlatStep As(FlatStep s, string output, string name) { s.Outputs = new() { [output] = name }; return s; }
    public static readonly Example[] Examples =
    [
        new("Rename all pictures in C:\\Bilder so that today's date comes first / Dateien im Ordner umbenennen, verschieben, kopieren", [
            As(S(0, "folder.files", ("folder", "C:\\Bilder"), ("filter", "*.jpg")), "Files", "Pictures"), S(0, "date.now", ("part", "date")), S(0, "text.fromDate", ("date", "%CurrentDateTime%"), ("format", "yyyy-MM-dd")),
            S(0, "loop.foreach", ("list", "%Pictures%")), S(1, "file.rename", ("files", "%CurrentItem%"), ("mode", "prefix"), ("text", "%FormattedDateTime%_"))]),
        new("Read all PDFs in C:\\Rechnungen and write name and text to an Excel list / PDF lesen und in Excel Liste schreiben", [
            S(0, "folder.files", ("folder", "C:\\Rechnungen"), ("filter", "*.pdf")), S(0, "excel.open", ("mode", "open"), ("file", "C:\\Liste.xlsx")),
            S(0, "loop.foreach", ("list", "%Files%")), S(1, "pdf.text", ("file", "%CurrentItem%")), S(1, "excel.append", ("value", "%[CurrentItem.Name, ExtractedPDFText]%")),
            S(0, "excel.save"), S(0, "excel.close")]),
        new("For each row of C:\\kunden.xlsx with an amount over 100 write a line to a text file, otherwise log it / Excel Zeilen Tabelle durchgehen, Bedingung, wenn größer", [
            S(0, "excel.open", ("mode", "open"), ("file", "C:\\kunden.xlsx")), S(0, "excel.read", ("header", "true")), S(0, "excel.close"),
            S(0, "loop.foreach", ("list", "%ExcelData%")), S(1, "if.if", ("left", "%CurrentItem['Betrag']%"), ("op", "gt"), ("right", "100")),
            S(2, "file.write", ("file", "C:\\gross.txt"), ("text", "%CurrentItem['Name']%"), ("mode", "append")), S(1, "if.else"), S(2, "flow.log", ("text", "%CurrentItem['Name']%"))]),
        new("Open a web page, fill in the search field and read the first result / Webseite Browser öffnen, Feld ausfüllen, klicken, Text auslesen", [
            S(0, "browser.launch", ("url", "https://example.com")), S(0, "browser.fill", ("element", "Suchfeld"), ("text", "Drucker")), S(0, "browser.click", ("element", "Suchen")),
            S(0, "browser.get", ("element", "Erstes Ergebnis"), ("what", "text")), S(0, "dialog.message", ("text", "%AttributeValue%")), S(0, "browser.close")]),
        new("Start a program, type into a window and press Save / Programm starten, Fenster, Schaltfläche drücken, Text eingeben", [
            S(0, "system.run", ("app", "notepad.exe")), S(0, "window.wait", ("window", "Window[process=\"notepad\"]")), S(0, "ui.setText", ("element", "Textfeld"), ("text", "Hallo")), S(0, "ui.press", ("element", "Speichern"))]),
        new("Ask the user for a name and count to 5 / Benutzer fragen, Eingabe, Meldung anzeigen, mehrmals wiederholen", [
            S(0, "dialog.input", ("text", "Wie heißt du?")), S(0, "loop.count", ("from", "1"), ("to", "5")), S(1, "flow.log", ("text", "%UserInput% %LoopIndex%")), S(0, "dialog.message", ("text", "Fertig, %UserInput%"))]),
        new("Read a text file, replace a word and save it / Textdatei lesen, Text ersetzen, speichern", [
            S(0, "file.read", ("file", "C:\\brief.txt")), S(0, "text.replace", ("text", "%FileContents%"), ("find", "alt"), ("with", "neu")), S(0, "file.write", ("file", "C:\\brief.txt"), ("text", "%Replaced%"))]),
        new("Call a web service and use a field of the JSON answer / API abfragen, JSON Antwort auswerten", [
            S(0, "http.request", ("method", "GET"), ("url", "https://example.com/api")), S(0, "json.parse", ("json", "%WebServiceResponse%")), S(0, "flow.log", ("text", "%JsonObject['name']%"))]),
    ];
    static readonly Lazy<TextIndex<Example>> ByWish = new(() => new(Examples.Select(e => (e, new[] { (e.Wish, 2.0), (string.Join(" ", e.Steps.Select(s => Host.Actions.Find(s.Action)!).Select(a => a.Name.De + " " + a.Name.En)), 1.0) }))));
    static readonly JsonSerializerOptions Json = new(Paths.Json) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = false, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    static string Show(Example e) => "Request: " + e.Wish.Split(" / ")[0] + "\n" + JsonSerializer.Serialize(new { steps = Nest(FlatFlow.Build(Host.Actions, e.Steps, [])) }, Json);

    // ---- the nested form
    sealed class NestStep { public string Action { get; set; } = ""; [System.Text.Json.Serialization.JsonConverter(typeof(LooseMap))] public OrderedDictionary<string, string>? Params { get; set; } [System.Text.Json.Serialization.JsonConverter(typeof(LooseMap))] public OrderedDictionary<string, string>? Outputs { get; set; } public List<NestStep>? Steps { get; set; } public List<NestStep>? Else { get; set; } }
    static List<NestStep> Nest(List<Step>? l)
    {
        var r = new List<NestStep>();
        foreach (var s in l ?? [])
            if (Host.Actions.Find(s.Action)?.Shape == Shape.Else && r.Count > 0) r[^1].Else = Nest(s.Children);
            else r.Add(new() { Action = s.Action, Params = s.Params, Outputs = s.Outputs, Steps = s.Children is null ? null : Nest(s.Children) });
        return r;
    }
    static IEnumerable<FlatStep> Flat(List<NestStep>? l, int depth = 0) => (l ?? []).SelectMany(s => Flat(s.Steps, depth + 1).Prepend(new() { Action = s.Action, Depth = depth, Params = s.Params, Outputs = s.Outputs })
        .Concat(s.Else is { Count: > 0 } e ? Flat(e, depth + 1).Prepend(new() { Action = "if.else", Depth = depth }) : []));

    // ---- the two ways
    public static async Task<AiAnswer> Wide(AiChat chat, string user, IReadOnlyList<UiElement> elements, IReadOnlyList<string> known, Action<string> stage, CancellationToken ct)
    {
        stage("build");
        return await Repair(chat, WideSystem, user, () => WideSchema, t => Read(t, elements, known), 1, stage, ct);
    }

    /// <param name="wish">what the user wants, in their words</param>
    /// <param name="facts">what is known besides: existing variables, elements, a failed step</param>
    /// <param name="use">actions that are needed in any case</param>
    public static async Task<AiAnswer> Small(AiChat chat, string wish, string facts, IReadOnlyList<UiElement> elements, IReadOnlyList<string> known, IEnumerable<string> use, Action<string> stage, CancellationToken ct)
    {
        stage("plan");
        var plan = new List<string>();
        try
        {
            var p = await chat("You split a task for a Windows automation tool into short steps. The tool can handle " + string.Join(", ", Host.Actions.Groups.Select(g => g.Name.En)) + ". One step is one simple action in 3 to 8 words, like \"read text from the PDF\" or \"if the amount is over 100\". Only what the task asks for, in the order of doing it, at most 10 steps. Answer with JSON.",
                [new("user", wish)], Obj(("steps", Arr(Str, 10))), ct);
            plan = JsonNode.Parse(p)?["steps"]?.AsArray().Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0).ToList() ?? [];
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { /* the search with the wish alone still finds most */ }
        var pick = Pick(wish, plan, use);
        stage("build");
        var ex = ByWish.Value.Find(wish + " " + string.Join(" ", plan), 2).Select(x => x.Item).ToList();
        if (ex.Count == 0) ex = [Examples[0]];
        var user = new StringBuilder();
        user.AppendLine("Actions, as id (name): parameters -> results. " + FlatFlow.LineLegend);
        foreach (var a in pick) user.Append("- ").Append(FlatFlow.Line(a)).Append(". ").AppendLine(Tips.TryGetValue(a.Id, out var tip) ? a.About.En + " " + tip : a.About.En);
        foreach (var e in ex) user.AppendLine().AppendLine("Example. " + Show(e));
        user.AppendLine().AppendLine("Now build this.").Append("Request: ").AppendLine(wish);
        if (facts.Length > 0) user.AppendLine(facts);
        if (plan.Count > 1) user.Append("Possible order: ").AppendLine(string.Join("; ", plan));
        // Deleting for good and overwriting only when the wish says so.
        var first = true;
        var forever = Regex.IsMatch(wish, "endgültig|dauerhaft|unwiderruflich|permanent|for good", RegexOptions.IgnoreCase);
        var over = Regex.IsMatch(wish, "überschr[ei]|ersetz|overwrit|replac", RegexOptions.IgnoreCase);
        return await Repair(chat, SmallSystem, user.ToString().Trim(), () => TightSchema(pick, forever, over), t =>
        {
            var r = Read(t, elements, known, true);
            r.Wrong.AddRange(Forgotten(wish, r.Answer.Steps));
            var made = All(r.Answer.Steps).Count();
            if (first && made > 0 && (made < plan.Count || made == 1 && wish.Split(' ').Length > 12)) r.Wrong.Add("There are only " + made + " steps. Check that every part is done: " + string.Join("; ", plan) + ".");
            first = false;
            // The action that would fill a missing variable has to be on offer for the next try.
            foreach (Match m in Regex.Matches(string.Join("\n", r.Wrong), @"Only ([\w.]+) creates it")) if (Host.Actions.Find(m.Groups[1].Value) is { } a && !pick.Contains(a)) pick.Add(a);
            return r;
        }, Rounds, stage, ct);
    }

    /// <summary>Paths and addresses from the wish that occur nowhere in the flow, and an "otherwise" without its steps.</summary>
    static IEnumerable<string> Forgotten(string wish, List<Step> steps)
    {
        if (steps.Count == 0) yield break;
        var all = All(steps).ToList();
        var used = string.Join("\n", all.SelectMany(s => s.Params.Values));
        foreach (Match m in Paths_.Matches(wish))
            if (Tidy(m.Value) is var v && !used.Contains(v, StringComparison.OrdinalIgnoreCase)) yield return "The request mentions " + v + ", but no step uses it.";
        if (all.Any(s => s.Action is "excel.write" or "excel.append" or "excel.format" or "excel.sort" or "excel.fill") && all.All(s => s.Action != "excel.save" && !(s.Action == "excel.close" && s.Params.GetValueOrDefault("save") == "true"))) yield return "The Excel file is changed but never saved. excel.save belongs after the changes.";
        if (all.Any(s => s.Action == "var.set" && Regex.IsMatch(s.Params.GetValueOrDefault("value") ?? "", @"(yyyy|\bdd|MM)[-./_]")))
            yield return "A date pattern like yyyy-MM-dd in var.set stays plain text. The date as text: Only text.fromDate creates it, with the pattern in format.";
        if (Regex.IsMatch(wish, @"\b(sonst|ansonsten|andernfalls|otherwise|else)\b", RegexOptions.IgnoreCase) && all.All(s => Host.Actions.Find(s.Action)!.Shape != Shape.Else))
            yield return "The request says what to do otherwise, but no condition has \"else\".";
    }

    /// <summary>The best actions of every part, taken in turns, so a long wish does not crowd out its last part.</summary>
    public static List<ActionDef> Pick(string wish, IReadOnlyList<string> plan, IEnumerable<string> use)
    {
        var r = new List<ActionDef>();
        void Add(ActionDef? a) { if (a is not null && !Hidden.Contains(a.Shape) && r.Count < MostActions && !r.Contains(a)) r.Add(a); }
        foreach (var id in use.Concat(Basics).Concat(ByPath(wish))) Add(Host.Actions.Find(id));
        var parts = plan.Select(p => Host.Actions.Search(p, 5)).Append(Host.Actions.Search(wish, 8)).ToList();
        for (var i = 0; i < 8; i++) foreach (var l in parts) if (i < l.Count) Partners(l[i]);
        return r;
        // Excel without open and save, or a browser that was never started, would leave a hole.
        void Partners(ActionDef a)
        {
            Add(a);
            foreach (var id in a.Group switch { "excel" => (string[])["excel.open", "excel.save", "excel.close"], "browser" => ["browser.launch", "browser.fill", "browser.click", "browser.wait"], "json" => ["json.parse"], _ => [] }) Add(Host.Actions.Find(id));
        }
    }

    /// <summary>The kind of file in the wish says more than its words.</summary>
    static IEnumerable<string> ByPath(string wish)
    {
        var r = new List<string>();
        foreach (Match m in Paths_.Matches(wish))
        {
            var v = Tidy(m.Value);
            if (v.StartsWith("http", StringComparison.OrdinalIgnoreCase)) { r.AddRange(["browser.launch", "http.request"]); if (v.Contains("json", StringComparison.OrdinalIgnoreCase)) r.Add("json.parse"); continue; }
            r.AddRange(Path.GetExtension(v).ToLowerInvariant() switch
            {
                ".xlsx" or ".xlsm" or ".xls" => ["excel.open", "excel.read", "excel.write", "excel.append", "excel.save", "excel.close"], ".pdf" => ["pdf.text", "system.run"], ".csv" => ["file.readCsv", "file.writeCsv", "file.write"],
                ".txt" or ".log" or ".md" => ["file.read", "file.write"], ".json" => ["file.read", "json.parse"], ".zip" => ["zip.create", "zip.extract"], "" => ["folder.files"], _ => [],
            });
        }
        return r;
    }
    static readonly Regex Paths_ = new(@"(?:[A-Za-z]:\\|https?://)[^\s,;""]+");
    static string Tidy(string path) => path.TrimEnd('.', ':', '!', '?', ')', '\\');

    static async Task<AiAnswer> Repair(AiChat chat, string system, string user, Func<JsonObject> schema, Func<string, (AiAnswer, List<string>)> read, int rounds, Action<string> stage, CancellationToken ct)
    {
        var turns = new List<AiTurn> { new("user", user) };
        AiAnswer? best = null; var least = int.MaxValue;
        for (var i = 0; ; i++)
        {
            var text = await chat(system, turns, schema(), ct);
            AiAnswer? a = null; List<string> wrong;
            try { (a, wrong) = read(text); }
            catch (FlowException) when (i < rounds || best is not null) { wrong = ["The answer was not complete JSON. Write it again, shorter."]; }
            if (a is not null && wrong.Count < least) { best = a; least = wrong.Count; }
            if (wrong.Count == 0 || i >= rounds) return best!;
            stage("repair");
            // Only the last attempt stays, a small context has no room for a history.
            turns = [turns[0], new("assistant", text), new("user", "The program found these mistakes:\n" + string.Join("\n", wrong.Distinct().Take(10).Select(w => "- " + w)) + "\nWrite the whole corrected JSON again. Change nothing else.")];
        }
    }

    sealed record RawVar(string Name, string? Default);
    sealed record Raw(string? Text, List<RawVar>? Variables, List<FlatStep>? Steps);
    sealed record RawNest(string? Text, List<NestStep>? Steps);

    /// <summary>A model can be wrong about anything, so only known actions, parameters and values pass. Wrong lists everything that is still open.</summary>
    /// <param name="known">variables that exist in the flow the steps go into</param>
    public static (AiAnswer Answer, List<string> Wrong) Read(string json, IReadOnlyList<UiElement> elements, IReadOnlyList<string> known, bool nested = false)
    {
        Raw raw;
        try { raw = nested ? JsonSerializer.Deserialize<RawNest>(json, Paths.Json) is { } n ? new(n.Text, null, [.. Flat(n.Steps)]) : throw new JsonException() : JsonSerializer.Deserialize<Raw>(json, Paths.Json) ?? throw new JsonException(); }
        catch (JsonException e) { throw new FlowException(L.T("Die Antwort des Modells war nicht lesbar. Bitte noch einmal versuchen.", "The model's answer was not readable. Please try again."), e); }
        var flaws = new List<Flaw>();
        var given = raw.Steps ?? [];
        if (nested) Clean(given);
        var steps = FlatFlow.Build(Host.Actions, given, flaws, true);
        var vars = (raw.Variables ?? []).Where(v => !string.IsNullOrWhiteSpace(v.Name)).Select(v => new FlowVar { Name = v.Name.Trim('%', ' '), Default = v.Default ?? "" }).ToList();
        var flow = new Flow { Name = "x", Variables = [.. vars, .. known.Select(k => new FlowVar { Name = k })], Subflows = [new() { Name = "Main", Steps = steps }] };
        flaws.AddRange(FlatFlow.Check(Host.Actions, flow, elements).Where(x => x.Level == "error").Select(x => x.Flaw));
        string Name(Flaw f) => Host.Actions.Find(f.Action) is { } a ? L.T(a.Name.De, a.Name.En) + (f.Param is null ? "" : " (" + (a.Params.Find(p => p.Name == f.Param) is { } p ? L.T(p.Label.De, p.Label.En) : f.Param) + ")") : f.Action;
        return (new(raw.Text ?? "", vars, steps, [.. flaws.Select(f => Name(f) + ": " + f.Message)], All(steps).Any(s => Host.Actions.Find(s.Action)!.Risky)), [.. flaws.Select(f => (nested ? "" : "#" + f.Step + " ") + f.Action + (f.Param is null ? "" : ", " + f.Param + (f.Step > 0 && f.Step <= given.Count && given[f.Step - 1].Params?.GetValueOrDefault(f.Param) is { } v ? " = " + JsonSerializer.Serialize(v, Json) : "")) + ": " + f.Message + Source(f.Message))]);

        // Which action would fill the variable, when only one can.
        string Source(string message) => Regex.Match(message, "[„\"](\\w+)[“\"] (wird nirgends gesetzt|is never set)") is { Success: true } m && Host.Actions.Actions.Values.Where(a => a.Outputs.Any(o => o.Name == m.Groups[1].Value)).Take(2).ToList() is [var one] ? " Only " + one.Id + " creates it." : "";
    }

    /// <summary>Slips of small models that have just one sensible reading.</summary>
    static void Clean(List<FlatStep> l)
    {
        for (var i = l.Count - 1; i >= 0; i--)
        {
            var s = l[i];
            // A "next round" at the end of a loop or behind it does nothing.
            var above = s.Depth; var inLoop = false;
            for (var j = i - 1; j >= 0 && !inLoop; j--) if (l[j].Depth < above) { above = l[j].Depth; inLoop = Host.Actions.Find(l[j].Action)?.Shape == Shape.Loop; }
            if (s.Action is "loop.next" or "loop.exit" && !inLoop) { l.RemoveAt(i); continue; }
            if (s.Action == "loop.next" && (i + 1 == l.Count || l[i + 1].Depth < s.Depth) && !(s.Depth > 0 && l.Take(i).LastOrDefault(x => x.Depth < s.Depth)?.Action.StartsWith("if.") == true)) { l.RemoveAt(i); continue; }
            foreach (var k in s.Params?.Keys.ToList() ?? [])
            {
                var v = s.Params![k] ?? "";
                v = Regex.Replace(v, @"%(\w+)%((?:\.\w+|\[[^\]%]+\])+)%", "%$1$2%"); // %Item%.Name%
                v = Regex.Replace(v, @"%(\w+)%\.(Name|NameWithoutExtension|Extension|Size|Directory|LastModified|Count)\b", "%$1.$2%");
                v = Regex.Replace(v, @"^%(\.\w+)%$", "$1");                            // %.jpg%
                v = Regex.Replace(v, @"%(\w+)%?\.(?:fromDate|format|ToString)\(['""]?([^'"")%]+)['""]?\)%?", "%format($1, '$2')%"); // %Now.format(yyyy-MM-dd)%
                v = Regex.Replace(v, @"^%[^%]+$", "$0%");                               // %Item
                if (v.Count(c => c == '%') % 2 == 1) v = Regex.Replace(v, @"%\w+(\.\w+)*$", "$0%"); // %Date%_%Item.Name
                v = Regex.Replace(v, @"^[:>=~]+ ?(\d+)$", "$1");                       // :1, >10
                // %A% + %B% would be put together as text, a calculation is meant.
                if (k is "value" or "left" or "right" && s.Action is "var.set" or "if.if" or "loop.while" && Regex.IsMatch(v, @"^(%[^%]+%|\d+(\.\d+)?)( [-+*/] (%[^%]+%|\d+(\.\d+)?))+$") && v.Contains('%')) v = "%" + v.Replace("%", "") + "%";
                // An empty text instead of leaving the parameter out.
                if (v.Length == 0 && Host.Actions.Find(s.Action)?.Params.Find(p => p.Name == k) is { Required: true, Default.Length: > 0 }) s.Params.Remove(k); else s.Params[k] = v;
            }
        }
        // A renamed or moved file is no longer where it was, but the steps after it still ask for it there.
        for (var i = 0; i < l.Count; i++)
        {
            var (from, result) = l[i].Action switch { "file.rename" => ("files", "RenamedFiles"), "file.move" => ("source", "MovedFiles"), _ => ("", "") };
            if (from.Length == 0 || l[i].Params?.GetValueOrDefault(from) is not { } old || !Regex.IsMatch(old, @"^%\w+%$")) continue;
            var now = l[i].Outputs?.GetValueOrDefault(result)?.Trim('%', ' ') is { Length: > 0 } own ? own : result;
            for (var j = i + 1; j < l.Count && l[j].Depth >= l[i].Depth && Host.Actions.Find(l[j].Action)?.Shape is not (Shape.Else or Shape.ElseIf); j++)
                foreach (var p in Host.Actions.Find(l[j].Action)?.Params.Where(p => p.Type == "file") ?? [])
                    if (l[j].Params?.GetValueOrDefault(p.Name) == old) l[j].Params![p.Name] = l[j].Action.StartsWith("file.") && p.Name is "files" or "source" ? "%" + now + "%" : "%" + now + "[0]%";
        }
        // The same step again and again is a model running in circles.
        string Key(FlatStep s) => s.Depth + s.Action + JsonSerializer.Serialize(s.Params, Json);
        for (var i = 0; i < l.Count; i++)
        {
            var n = i + 1;
            while (n < l.Count && Key(l[n]) == Key(l[i])) n++;
            if (n - i > 2 && !l[i].Action.StartsWith("keys.") && !l[i].Action.StartsWith("mouse.")) l.RemoveRange(i + 1, n - i - 1);
        }
        var all = l.SelectMany(s => s.Params?.Values ?? Enumerable.Empty<string>());
        // A result got a new name, but the steps after it still use the old one.
        bool Used(string name) => all.Any(v => Regex.IsMatch(v, "%[^%]*\\b" + Regex.Escape(name) + "\\b[^%]*%", RegexOptions.IgnoreCase));
        l.RemoveAll(s => s.Action == "var.set" && s.Params?.GetValueOrDefault("name") is { Length: > 0 } n && s.Params.GetValueOrDefault("value")?.Trim('%', ' ') == n.Trim('%', ' ') && s.Params["value"].Contains('%')); // X = X
        foreach (var s in l) foreach (var (from, to) in s.Outputs?.ToList() ?? []) if (!Used((to ?? "").Trim('%', ' ')) && Used(from)) s.Outputs!.Remove(from);
        if (all.Any(v => v.Contains("CurrentDateTime")) && l.All(s => s.Action != "date.now")) l.Insert(0, new() { Action = "date.now" });
    }
    public static IEnumerable<Step> All(List<Step>? l) => l?.SelectMany(s => All(s.Children).Prepend(s)) ?? [];
}
