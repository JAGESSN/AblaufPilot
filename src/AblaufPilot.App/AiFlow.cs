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
public static partial class AiFlow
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
            if (a.Outputs.Count > 0) p["outputs"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(a.Outputs.Where(x => a.Id != "dialog.input" || x.Name == "UserInput").Select(x => KeyValuePair.Create(x.Name, (JsonNode?)Str))), ["additionalProperties"] = false };
            // What the user types gets a telling name, so two answers never share one.
            if (a.Id == "dialog.input") { p["outputs"]!["required"] = new JsonArray("UserInput"); ((JsonArray)o["required"]!).Add("outputs"); }
            if (Holds(a)) { p["steps"] = Arr(Ref, 15); ((JsonArray)o["required"]!).Add("steps"); }
            if (a.Shape == Shape.If) p["else"] = Arr(Ref, 15);
            return (JsonNode)o;
        })]) };
        // Without a limit a small model can go on in this last sentence until its answer is cut off.
        var r = Obj(("steps", Arr(Ref, 25)), ("text", new JsonObject { ["type"] = "string", ["maxLength"] = 400 }));
        r["$defs"] = new JsonObject { ["step"] = step };
        return r;
    }
    static JsonObject Ref => new() { ["$ref"] = "#/$defs/step" };

    static string Tongue => L.Lang == "en" ? "English" : "German";
    static string Values => $"""
        Parameter values are text. Variables and calculations go between percent signs: %Name%, %Count + 1%, %List[0]%, %Row['Column']%, %upper(Name)%. A literal percent sign is %%. Today as text is %format(today(), 'yyyy-MM-dd')%. Functions: {string.Join(", ", Functions.Names)}.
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
        - "text" is one short sentence for the user in {Tongue}: what the flow will do.
        """;

    // What a name alone does not tell. Only for actions where models went wrong.
    static readonly Dictionary<string, string> Tips = new()
    {
        ["excel.read"] = "For a single cell %ExcelData% is its value. For a range or the whole sheet it is a table: loop over it, columns as %CurrentItem['Name']%.",
        ["excel.append"] = "Writes one new row; several cells as a list: %[A, B]%.",
        ["file.write"] = "This writes and also appends lines to files on disk. Numbers and variables go straight into text, like Total: %Count%.",
        ["text.append"] = "Only changes a variable, never a file.",
        ["file.readCsv"] = "Loop over the table, columns as %CurrentItem['Name']%.",
        ["http.request"] = "Use this for a web service or JSON address, then json.parse.",
        ["http.download"] = "Only for saving a file.",
        ["json.parse"] = "Fields as %JsonObject['name']%.",
        ["flow.log"] = "Only a note in the run history. To show the user something take dialog.message.",
        ["folder.files"] = "%Files.Count% is their number. It cannot pick by size or date: put an if.if with %CurrentItem.Size% (bytes) or %CurrentItem.LastModified% into the loop.",
        ["date.subtract"] = "Age in days: from = %CurrentDateTime%, minus = %CurrentItem.LastModified%.",
        ["date.now"] = "%CurrentDateTime% is a date, text.fromDate makes a text of it.",
        ["system.run"] = "Starts a program, for example app = notepad.exe, or opens a file with its usual program.",
        ["dialog.input"] = "outputs gives the answer a telling name, like {\"UserInput\":\"City\"}. Later steps use it as %City%.",
        ["script.cmd"] = "The right one for a command line like ping or ipconfig: it waits for the end, and %ScriptOutput% is what the command printed.",
        ["cmd.open"] = "Only for several commands in the same session. For a single command take script.cmd.",
        ["script.powershell"] = "For what no other action can do. Free space of a drive in GB: [math]::Round((Get-PSDrive C).Free / 1GB)",
        ["browser.fill"] = "The element is a clear name such as 'User name'; the user picks it later.",
        ["sap.login"] = "Comes first in every SAP flow. The system is the entry in SAP Logon, the credential a stored name, never a password.",
        ["sap.fill"] = "The element is a clear name such as 'Order number'; the user picks it later. Then press Enter with sap.key.",
        ["sap.press"] = "The element is a clear name such as 'Save button'; the user picks it later. For Enter, F8 or saving take sap.key.",
        ["sap.key"] = "key is a number: 0 Enter, 8 F8 (execute), 11 save, 3 back, 12 cancel.",
        ["sap.get"] = "Reads one field into %SapValue%. The element is a clear name such as 'Description'; the user picks it later.",
        ["sap.table"] = "For a list or table: loop over %SapTable%, columns as %CurrentItem['Name']%. To save it, give %SapTable% to file.writeCsv or excel.write.",
        ["sap.status"] = "%SapMessage% is the text, such as 'Order 4711 has been saved'. For an error %SapMessageType% equals E.",
        ["fiori.login"] = "Comes first in every Fiori flow. The credential is a stored name, never a password.",
        ["fiori.app"] = "app is the title of the tile.",
        ["fiori.fill"] = "The element is the label exactly as the app shows it, like 'Supplier'.",
        ["fiori.press"] = "The element is the text on the button, like 'Save'.",
        ["fiori.table"] = "Leave out element. Loop over %FioriTable%, columns as %CurrentItem['Name']%. To save it, give %FioriTable% to file.writeCsv or excel.write.",
        ["fiori.wait"] = "Rarely needed, the other steps wait by themselves.",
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
            new FlatStep { Action = "dialog.input", Params = new() { ["text"] = "Wie heißt du?" }, Outputs = new() { ["UserInput"] = "Name" } }, S(0, "loop.count", ("from", "1"), ("to", "5")), S(1, "flow.log", ("text", "%Name% %LoopIndex%")), S(0, "dialog.message", ("text", "Fertig, %Name%"))]),
        new("Read a text file, replace a word and save it / Textdatei lesen, Text ersetzen, speichern", [
            S(0, "file.read", ("file", "C:\\brief.txt")), S(0, "text.replace", ("text", "%FileContents%"), ("find", "alt"), ("with", "neu")), S(0, "file.write", ("file", "C:\\brief.txt"), ("text", "%Replaced%"))]),
        new("Call a web service and use a field of the JSON answer / API abfragen, JSON Antwort auswerten", [
            S(0, "http.request", ("method", "GET"), ("url", "https://example.com/api")), S(0, "json.parse", ("json", "%WebServiceResponse%")), S(0, "flow.log", ("text", "%JsonObject['name']%"))]),
        new("Show order 4711 with transaction VA03 in SAP and tell me the message / SAP GUI anmelden, Transaktion starten, SAP-Feld ausfüllen, Enter, Statusmeldung lesen", [
            S(0, "sap.login", ("system", "Produktion"), ("credential", "SAP")), S(0, "sap.start", ("transaction", "VA03")), S(0, "sap.fill", ("element", "Auftrag"), ("text", "4711")), S(0, "sap.key", ("key", "0")),
            S(0, "sap.status"), S(0, "dialog.message", ("text", "%SapMessage%"))]),
        new("Look up every material of an Excel file in SAP with MM03 and log the description / Für jede Zeile einer Excel-Tabelle in SAP nachsehen, Feld auslesen", [
            S(0, "excel.open", ("file", "C:\\material.xlsx")), S(0, "excel.read", ("header", "true")), S(0, "excel.close"), S(0, "sap.login", ("system", "Produktion"), ("credential", "SAP")), S(0, "loop.foreach", ("list", "%ExcelData%")),
            S(1, "sap.start", ("transaction", "MM03")), S(1, "sap.fill", ("element", "Material"), ("text", "%CurrentItem['Material']%")), S(1, "sap.key", ("key", "0")), S(1, "sap.get", ("element", "Description")), S(1, "flow.log", ("text", "%SapValue%"))]),
        new("Open the app Manage Purchase Orders in the SAP Fiori launchpad, search for a supplier and count the results / SAP Fiori App öffnen, Feld ausfüllen, Knopf klicken, Tabelle auslesen", [
            S(0, "fiori.login", ("url", "https://sap.example.com/launchpad"), ("credential", "SAP")), S(0, "fiori.app", ("app", "Manage Purchase Orders")), S(0, "fiori.fill", ("element", "Supplier"), ("text", "1000")), S(0, "fiori.press", ("element", "Go")),
            S(0, "fiori.table"), S(0, "dialog.message", ("text", "%FioriTable.Count% orders"))]),
    ];
    // Apart, so the SAP examples do not shift what fits other wishes.
    static readonly Lazy<TextIndex<Example>> ByWish = new(() => ByWords(Examples)), ByPlainWish = new(() => ByWords(Examples.Where(e => !Registry.IsSap(e.Steps[0].Action) && !e.Steps.Any(s => Registry.IsSap(s.Action)))));
    static TextIndex<Example> ByWords(IEnumerable<Example> l) => new(l.Select(e => (e, new[] { (e.Wish, 2.0), (string.Join(" ", e.Steps.Select(s => Host.Actions.Find(s.Action)!).Select(a => a.Name.De + " " + a.Name.En)), 1.0) })));
    static readonly JsonSerializerOptions Json = new(Paths.Json) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = false, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    static string Show(Example e) => "Request: " + e.Wish.Split(" / ")[0] + "\n" + JsonSerializer.Serialize(new { steps = Nest(FlatFlow.Build(Host.Actions, e.Steps, [])) }, Json);

    // ---- the nested form
    sealed class NestStep { public string Action { get; set; } = ""; public int? Depth { get; set; } [System.Text.Json.Serialization.JsonConverter(typeof(LooseMap))] public OrderedDictionary<string, string>? Params { get; set; } [System.Text.Json.Serialization.JsonConverter(typeof(LooseMap))] public OrderedDictionary<string, string>? Outputs { get; set; } public List<NestStep>? Steps { get; set; } public List<NestStep>? Else { get; set; } }
    static List<NestStep> Nest(List<Step>? l)
    {
        var r = new List<NestStep>();
        foreach (var s in l ?? [])
            if (Host.Actions.Find(s.Action)?.Shape == Shape.Else && r.Count > 0) r[^1].Else = Nest(s.Children);
            else r.Add(new() { Action = s.Action, Params = s.Params, Outputs = s.Outputs, Steps = s.Children is null ? null : Nest(s.Children) });
        return r;
    }
    static IEnumerable<FlatStep> Flat(List<NestStep>? l, int depth = 0) => (l ?? []).SelectMany(s => Flat(s.Steps, depth + 1).Prepend(new() { Action = s.Action, Depth = depth + (s.Depth ?? 0), Params = s.Params, Outputs = s.Outputs })
        .Concat(s.Else is { Count: > 0 } e ? Flat(e, depth + 1).Prepend(new() { Action = "if.else", Depth = depth }) : []));

    // ---- the two ways
    public static async Task<AiAnswer> Wide(AiChat chat, string user, IReadOnlyList<UiElement> elements, IReadOnlyList<string> known, Action<string> stage, CancellationToken ct)
    {
        stage("build");
        return await Repair(chat, WideSystem, user, () => WideSchema, t => Read(t, elements, known), 1, stage, ct);
    }

    /// <param name="wish">what the user wants, in their words</param>
    /// <param name="facts">what is known besides: existing variables and elements</param>
    public static async Task<AiAnswer> Small(AiChat chat, string wish, string facts, IReadOnlyList<UiElement> elements, IReadOnlyList<string> known, Action<string> stage, CancellationToken ct)
    {
        stage("plan");
        var sap = Registry.AboutSap(wish);
        var plan = new List<string>();
        try
        {
            var p = await chat("You split a task for a Windows automation tool into short steps. The tool can handle " + string.Join(", ", Host.Actions.Groups.Where(g => sap || !Registry.IsSap(g.Id + ".")).Select(g => g.Name.En)) + ". One step is one simple action in 3 to 8 words, like \"read text from the PDF\" or \"if the amount is over 100\". Only what the task asks for, in the order of doing it, at most 10 steps. Answer with JSON.",
                [new("user", wish)], Obj(("steps", Arr(Str, 10))), ct);
            plan = JsonNode.Parse(p)?["steps"]?.AsArray().Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0).ToList() ?? [];
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { /* the search with the wish alone still finds most */ }
        var pick = Pick(wish, plan);
        stage("build");
        var ex = (sap ? ByWish : ByPlainWish).Value.Find(wish + " " + string.Join(" ", plan), 2).Select(x => x.Item).ToList();
        if (ex.Count == 0) ex = [Examples[0]];
        var user = new StringBuilder();
        user.AppendLine("Actions, as id (name): parameters -> results. " + FlatFlow.LineLegend);
        foreach (var a in pick) user.Append("- ").Append(FlatFlow.Line(a)).Append(". ").AppendLine(Tips.TryGetValue(a.Id, out var tip) ? a.About.En + " " + tip : a.About.En);
        foreach (var e in ex) user.AppendLine().AppendLine("Example. " + Show(e));
        user.AppendLine().AppendLine("Now build this.").Append("Request: ").AppendLine(wish);
        if (facts.Length > 0) user.AppendLine(facts);
        if (plan.Count > 1) user.Append("Possible order: ").AppendLine(string.Join("; ", plan));
        // Deleting for good and overwriting only when the wish says so.
        var first = true; var least = 1;
        var forever = Regex.IsMatch(wish, "endgültig|dauerhaft|unwiderruflich|permanent|for good", RegexOptions.IgnoreCase);
        var over = Regex.IsMatch(wish, "überschr[ei]|ersetz|overwrit|replac", RegexOptions.IgnoreCase);
        return await Repair(chat, SmallSystem, user.ToString().Trim(), () => { var s = TightSchema(pick, forever, over); s["properties"]!["steps"]!["minItems"] = least; return s; }, t =>
        {
            var r = Read(t, elements, known, true, wish);
            r.Wrong.AddRange(Forgotten(wish, r.Answer.Steps)); r.Wrong.AddRange(Slips(wish, All(r.Answer.Steps), [], known));
            var made = All(r.Answer.Steps).Count();
            if (first && made > 0 && !(made == 1 && Enough(wish, r.Answer.Steps[0])) && (made < plan.Count - 1 || made == 1 && plan.Count > 1 || made == 1 && wish.Split(' ').Length > 12)) r.Wrong.Add("There are only " + made + " steps. Check that every part is done: " + string.Join("; ", plan) + ".");
            // Being told is not always enough, so the next answer has to be longer. With more than one step that only brings padding.
            if (r.Wrong.Any(w => w.StartsWith("Nothing shows") || made == 1 && w.StartsWith("There are only"))) least = Math.Min(r.Answer.Steps.Count + 1, 10);
            first = false;
            // The action that would fill a missing variable has to be on offer for the next try.
            foreach (Match m in Regex.Matches(string.Join("\n", r.Wrong), @"Only ([\w.]+) creates it")) if (Host.Actions.Find(m.Groups[1].Value) is { } a && !pick.Contains(a)) pick.Add(a);
            return r;
        }, Rounds, stage, ct);
    }

    /// <summary>Paths and addresses from the wish that occur nowhere in the flow, and an "otherwise" without its steps.</summary>
    internal static IEnumerable<string> Forgotten(string wish, List<Step> steps)
    {
        if (steps.Count == 0) yield break;
        var all = All(steps).ToList();
        var used = string.Join("\n", all.SelectMany(s => s.Params.Values));
        foreach (Match m in Paths_.Matches(wish))
            if (Tidy(m.Value) is var v && !Mentions(used, v)) yield return "The request mentions " + v + ", but no step uses it.";
        var kinds = Regex.Matches(wish, @"\b(jpe?g|png|gif|pdf|docx?|xlsx?|csv|txt|mp3|mp4|log|tmp|bak)s?\b(?!-?(liste|list|tabelle|table))", RegexOptions.IgnoreCase).Select(m => m.Groups[1].Value.ToLowerInvariant()).Distinct().ToList();
        if (kinds.Count > 0 && all.Any(s => s.Action == "folder.files") && !kinds.Any(k => used.Contains(k, StringComparison.OrdinalIgnoreCase))) yield return "The request is about " + string.Join(" and ", kinds) + ", but the flow takes every file. folder.files needs the filter " + string.Join(";", kinds.Select(k => "*." + k)) + ".";
        if (all.Any(s => s.Action is "excel.write" or "excel.append" or "excel.format" or "excel.sort" or "excel.fill") && all.All(s => s.Action != "excel.save" && !(s.Action == "excel.close" && s.Params.GetValueOrDefault("save") == "true"))) yield return "The Excel file is changed but never saved. excel.save belongs after the changes.";
        if (all.Any(s => s.Action == "var.set" && Regex.IsMatch(s.Params.GetValueOrDefault("value") ?? "", @"(yyyy|\bdd|MM)[-./_]")))
            yield return "A date pattern like yyyy-MM-dd in var.set stays plain text. The date as text: Only text.fromDate creates it, with the pattern in format.";
        if (Otherwise.IsMatch(wish) && all.All(s => Host.Actions.Find(s.Action)!.Shape != Shape.Else))
            yield return "The request says what to do otherwise, but no condition has \"else\".";
    }

    /// <summary>Copying one file is one step. Asked for more, a small model invents some.</summary>
    static bool Enough(string wish, Step one)
    {
        if (!Regex.IsMatch(one.Action, @"^(file|folder|zip|pdf|workstation)\.(copy|move|rename|delete|empty|create|extract|merge|screenshot|print)$|^system\.kill$") || Forgotten(wish, [one]).Any()) return false;
        var plain = Regex.Replace(wish, @"[A-Za-z]:\\\S+", " ");
        return Verbs.Count(v => Regex.IsMatch(plain, v, RegexOptions.IgnoreCase)) <= 1;
    }
    static readonly string[] Verbs = ["kopier|\\bcop(y|ie)", "verschieb|\\bmove", "lösch|entfern|delete|remove|\\bleer|\\bempty", "benenn|rename", "zip|entpack|extract", "druck|\\bprint", "öffne|\\bopen|start", "zeig|show|meld|display|\\bsag|\\btell", "schreib|write|append", "\\blies|\\bread|zähl|count", "\\bwart|\\bwait",
        "\\b(wenn|falls|if|jede\\w*|alle|each|every|all|sonst|dann|then|danach|afterwards|außer|nur|only)\\b"];
    static readonly Regex Skips = new(@"skip|überspring|\b(auslassen|lass\w* .* aus|außer|except)\b", RegexOptions.IgnoreCase);
    static readonly Regex Drops = new(@"\b(lass\w*\b.*\b(weg|aus)|weglassen|auslassen|ignorier\w*|überspring\w*|leave out|leave\b.*\bout|ignore|skip)\b", RegexOptions.IgnoreCase);
    /// <summary>"Otherwise do nothing" is what happens anyway.</summary>
    static readonly Regex Otherwise = new(@"\b(sonst|ansonsten|andernfalls|otherwise|(?<!(some|any|every|no)(thing|one|body) )else)\b(?!\W+(\w+\W+){0,3}?(nichts|nix|nothing)\b)", RegexOptions.IgnoreCase);
    static readonly Regex AtEnd = new(@"\b(am (ende|schluss)|zum schluss|(letzte\w*|last) (zeile|line)|abschließend|at the end|finally|in the end)\b(?! (jede|von jede|of each|of every|de[rs] (datei|liste|tabelle|zeile|text|dokument)|einer datei|of (the|a) (file|list|table|line|text|document)))", RegexOptions.IgnoreCase);

    /// <summary>
    /// Slips with just one sensible repair, put right without asking the model again. known: ids of steps that were there before, they stay as they are.
    /// given: variables that have a value from the start.
    /// </summary>
    static void Settle(string wish, List<Step> steps, HashSet<string> known, IEnumerable<string> given)
    {
        bool New(Step s) => !known.Contains(s.Id);
        static string Bare(string? v) => (v ?? "").Trim('%', ' ');
        var free = given.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var m in All(steps).Where(s => s.Action == "dialog.message" && New(s) && s.Params.GetValueOrDefault("seconds") == "0")) m.Params.Remove("seconds");

        // Every answer of the user gets a name of its own, otherwise the second question overwrites the first answer.
        var taken = All(steps).Where(s => !New(s)).SelectMany(Sets).Where(v => v != "ButtonPressed").ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? last = null;
        foreach (var s in All(steps).ToList())
        {
            if (New(s) && last is not null && !taken.Contains("UserInput")) foreach (var k in s.Params.Keys.ToList()) s.Params[k] = Regex.Replace(s.Params[k], @"%[^%]+%", m => Regex.Replace(m.Value, @"\bUserInput\b", last));
            if (s.Action != "dialog.input" || !New(s)) continue;
            var name = Regex.Replace(s.Outputs?.GetValueOrDefault("UserInput") ?? "UserInput", @"[^\p{L}\p{N}_]", "") is { Length: > 0 } n && !char.IsDigit(n[0]) ? n : "UserInput";
            // Asking again until the answer fits needs the same variable.
            if (All(steps).Any(x => x.Action == "loop.while" && All(x.Children).Contains(s) && x.Params.Values.SelectMany(Uses).Contains(name, StringComparer.OrdinalIgnoreCase))) { last = name; continue; }
            var own = name;
            for (var i = 2; taken.Contains(own); i++) own = name + i;
            taken.Add(own);
            if (own != "UserInput") (s.Outputs ??= [])["UserInput"] = own; else s.Outputs?.Remove("UserInput");
            // The steps after it that came together with it mean this answer.
            if (own != name) foreach (var x in All(steps).SkipWhile(x => x != s).Skip(1).Where(New)) foreach (var k in x.Params.Keys.ToList()) x.Params[k] = Regex.Replace(x.Params[k], @"%[^%]+%", m => Regex.Replace(m.Value, @"\b" + Regex.Escape(name) + @"\b", own));
            last = own;
        }

        // An ending is compared with its dot.
        Spell(steps, New);
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "if.if" && (s.Params.GetValueOrDefault("left") ?? "").EndsWith(".Extension%") && s.Params.GetValueOrDefault("op") is null or "eq" or "ne" or "neq"))
            if (Regex.IsMatch(s.Params.GetValueOrDefault("right") ?? "", @"^\w{1,8}$")) s.Params["right"] = "." + s.Params["right"];
        // "List everything, then look at the ending of each" is what the filter does by itself, and only then the number of files is right.
        foreach (var e in All(steps).Where(s => s.Action == "loop.foreach" && New(s)).ToList())
            if (e.Children is [{ Action: "if.if", Children: { Count: > 0 } kids } test, .. var rest] && rest.All(r => r.Action == "if.else" && All(r.Children ?? []).All(x => x.Action == "loop.next")) && New(test) && test.Params.GetValueOrDefault("left") == "%CurrentItem.Extension%" && test.Params.GetValueOrDefault("op") is null or "eq"
                && Regex.Match(test.Params.GetValueOrDefault("right") ?? "", @"^\.(\w{1,8})$") is { Success: true } ending
                && All(steps).FirstOrDefault(s => s.Action == "folder.files" && New(s) && "%" + (s.Outputs?.GetValueOrDefault("Files") ?? "Files") + "%" == e.Params.GetValueOrDefault("list")) is { } list && list.Params.GetValueOrDefault("filter") is null or "" or "*" or "*.*" && All(steps).Count(x => x.Action == "loop.foreach" && x.Params.GetValueOrDefault("list") == e.Params.GetValueOrDefault("list")) == 1)
            { list.Params["filter"] = "*." + ending.Groups[1].Value; e.Children = kids; }

        // Only loop.count has a number of its own. Entries of a list are counted along.
        foreach (var round in All(steps).Where(s => s.Action == "loop.foreach" && New(s) && !free.Contains("LoopIndex")).ToList())
        {
            var asks = All(round.Children).Where(s => New(s) && s.Params.Values.SelectMany(Uses).Contains("LoopIndex", StringComparer.OrdinalIgnoreCase)).ToList();
            if (asks.Count == 0 || All(steps).Any(s => s.Action != "loop.foreach" && Sets(s).Contains("LoopIndex", StringComparer.OrdinalIgnoreCase)) || All(round.Children).Any(s => s.Action == "loop.foreach")) continue;
            var number = "Number"; for (var i = 2; free.Contains(number) || All(steps).Any(s => Sets(s).Contains(number, StringComparer.OrdinalIgnoreCase)); i++) number = "Number" + i;
            foreach (var s in asks) foreach (var k in s.Params.Keys.ToList()) s.Params[k] = Regex.Replace(s.Params[k], @"%[^%]+%", m => Regex.Replace(m.Value, @"\bLoopIndex\b", number, RegexOptions.IgnoreCase));
            round.Children!.Insert(0, new() { Action = "var.increase", Params = new() { ["name"] = number } });
            ListWith(steps, round)!.Insert(ListWith(steps, round)!.IndexOf(round), new() { Action = "var.set", Params = new() { ["name"] = number, ["value"] = "0" } });
        }

        // "How many were copied" inside a loop is always the number of this one round, so it is added up.
        foreach (var round in All(steps).Where(s => Host.Actions.Find(s.Action)?.Shape == Shape.Loop).ToList())
            foreach (var s in All(round.Children).Where(s => New(s) && s.Action == "var.set").ToList())
                if (Regex.Match(s.Params.GetValueOrDefault("value") ?? "", @"^%(\w+)\.Count%$") is { Success: true } sum && All(round.Children).Any(x => x.Action.StartsWith("file.") && Sets(x).Contains(sum.Groups[1].Value))
                    && Bare(s.Params.GetValueOrDefault("name")) is var v && !All(round.Children).Any(x => x != s && x.Params.Values.SelectMany(Uses).Contains(v, StringComparer.OrdinalIgnoreCase)) && !All(steps).Any(x => x != s && Sets(x).Contains(v, StringComparer.OrdinalIgnoreCase)))
                { s.Action = "var.increase"; s.Params = new() { ["name"] = v, ["by"] = s.Params["value"] }; }

        // A new name that is the old one does nothing. Models put it into a condition that would be empty otherwise.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "file.rename").ToList())
            if ((s.Params.GetValueOrDefault("text") ?? "") is var text && (s.Params.GetValueOrDefault("mode") == "replace" ? text == (s.Params.GetValueOrDefault("with") ?? "") || text.Length == 0 && All(steps).Any(x => x.Action == "if.if" && New(x) && x.Children is [var only] && only == s) : s.Params.GetValueOrDefault("mode") is null or "name" && (text.Trim().Length == 0 || text == s.Params.GetValueOrDefault("files") || Regex.IsMatch(text, @"^%CurrentItem(\.Name)?%$") && s.Params.GetValueOrDefault("files") == "%CurrentItem%"))
                && !All(steps).Any(x => x != s && x.Params.Values.SelectMany(Uses).Intersect(Sets(s), StringComparer.OrdinalIgnoreCase).Any())) ListWith(steps, s)!.Remove(s);
        // "Leave out the pictures" with an empty condition that asks for a picture: those are skipped.
        if (Drops.IsMatch(wish) && !Regex.IsMatch(wish, @"\b(nur|only|außer|except)\b", RegexOptions.IgnoreCase))
            foreach (var round in All(steps).Where(s => s.Action == "loop.foreach" && s.Children is { Count: > 1 }).ToList())
                if (round.Children!.Where(s => s.Action == "if.if" && New(s) && s.Children is null or { Count: 0 }).ToList() is [var test] && (test.Params.GetValueOrDefault("left") ?? "").Contains("CurrentItem") && round.Children!.All(s => Host.Actions.Find(s.Action)?.Shape is not (Shape.Else or Shape.ElseIf)))
                {
                    round.Children!.Remove(test);
                    if (test.Params.GetValueOrDefault("op") == "ne") { test.Children = [.. round.Children]; round.Children = [test]; }
                    else { test.Children = [new() { Action = "loop.next" }]; round.Children.Insert(0, test); }
                }

        // "Only those that ..." as an empty condition next to the steps it is about.
        if (Regex.IsMatch(wish, @"\b(nur|only|außer|except)\b", RegexOptions.IgnoreCase))
            foreach (var round in All(steps).Where(s => s.Action == "loop.foreach" && s.Children is { Count: > 0 }).ToList())
            {
                // Behind the loop there is no current item any more, so it was meant for the inside.
                var l = ListWith(steps, round)!; var at = l.IndexOf(round) + 1;
                if (at < l.Count && New(l[at]) && l[at] is { Action: "if.if", Children: null or { Count: 0 } } lost && (lost.Params.GetValueOrDefault("left") ?? "").Contains("CurrentItem") && (at + 1 == l.Count || Host.Actions.Find(l[at + 1].Action)?.Shape is not (Shape.Else or Shape.ElseIf))) { l.RemoveAt(at); round.Children!.Add(lost); }
                if (round.Children!.Where(s => s.Action == "if.if" && New(s) && s.Children is null or { Count: 0 }).ToList() is [var test] && (test.Params.GetValueOrDefault("left") ?? "").Contains("CurrentItem") && round.Children!.All(s => s == test || Host.Actions.Find(s.Action)?.Shape is not (Shape.Else or Shape.ElseIf)))
                { test.Children = [.. round.Children!.Where(s => s != test)]; round.Children = [test]; }
            }

        if (Skips.IsMatch(wish))
            foreach (var next in All(steps).Where(s => New(s) && s.Action == "loop.next").ToList())
            {
                if (ListWith(steps, next) is not { } home) continue;
                var over = All(steps).FirstOrDefault(x => x.Children == home);
                // Everything already stands in a condition that leaves the others out: going on is then too much.
                if (over is { Action: "if.if" } && New(over) && home.Any(x => !New(x))) home.Remove(next);
                // "Skip Ben" has to go on when it is Ben.
                else if (over is { Action: "if.if" } && New(over) && home.Count == 1 && over.Params.GetValueOrDefault("op") == "ne" && !Regex.IsMatch(wish, @"\b(nicht|kein\w*|ohne|not|without|n't|außer|except|but|nur|only|ander\w*|übrig\w*|others?|rest)\b", RegexOptions.IgnoreCase)) over.Params["op"] = "eq";
                // Next to an empty condition it would skip everything.
                else if (over is { Action: "loop.foreach" } && home.Where(s => New(s) && s.Action == "if.if" && s.Children is null or { Count: 0 }).ToList() is [var test])
                {
                    if (test.Params.GetValueOrDefault("op") == "ne") test.Params["op"] = "eq";
                    home.Remove(next); home.Remove(test); test.Children = [next]; home.Insert(0, test);
                }
            }

        // "Begins with old" is not the same as being called old.
        if (Regex.Match(wish, @"\b(?:(beginn\w*|anfang(?:en|t)|start(?:s|ing)? with|begin(?:s|ning)? with)|(ende(?:n|t)|aufhör\w*|end(?:s|ing)? (?:with|in)))\b", RegexOptions.IgnoreCase) is { Success: true } part)
            foreach (var test in All(steps).Where(s => New(s) && s.Action == "if.if" && s.Params.GetValueOrDefault("op") is null or "eq" or "ne" && s.Params.GetValueOrDefault("right") is { Length: > 0 } r && !r.Contains('%') && Regex.IsMatch(wish, Regex.Escape(r) + @"\W+" + Regex.Escape(part.Value) + "|" + Regex.Escape(part.Value) + @"\W+(?:(?:mit|with|in|auf)\W+)?" + Regex.Escape(r), RegexOptions.IgnoreCase) && (s.Params.GetValueOrDefault("left") ?? "").Contains("CurrentItem") && !(s.Params["left"]).Contains(".Extension")).ToList())
            {
                var not = test.Params.GetValueOrDefault("op") == "ne"; var home = ListWith(steps, test)!; var at = home.IndexOf(test);
                if (not && (at + 1 < home.Count && Host.Actions.Find(home[at + 1].Action)?.Shape is Shape.Else or Shape.ElseIf || !All(steps).Any(x => x.Action == "loop.foreach" && x.Children == home))) continue;
                test.Params["op"] = part.Groups[1].Success ? "starts" : "ends"; test.Params["ignoreCase"] = "true";
                // There is no "does not begin with", so those are skipped.
                if (not) { home.InsertRange(at + 1, test.Children ?? []); test.Children = [new() { Action = "loop.next" }]; }
            }

        // Counted is what the only condition in the loop lets through.
        foreach (var round in All(steps).Where(s => s.Action == "loop.foreach"))
            if (round.Children is [{ Action: "if.if", Children: { } hits }, { Action: "var.increase" } more] && New(more) && hits.All(x => x.Action != "loop.next")) { round.Children.Remove(more); hits.Add(more); }

        // A value that is only set under a condition must not be used after it, that would be the value of the item before.
        foreach (var test in All(steps).Where(s => s.Action == "if.if" && New(s) && s.Children is { Count: > 0 } c && c.All(x => !New(x))).ToList())
        {
            var home = ListWith(steps, test)!; var at = home.IndexOf(test) + 1;
            if (!All(steps).Any(x => x.Children == home && Host.Actions.Find(x.Action)?.Shape == Shape.Loop) || at < home.Count && Host.Actions.Find(home[at].Action)?.Shape is Shape.Else or Shape.ElseIf) continue;
            var inside = All(test.Children).SelectMany(Sets).Where(v => v != "ButtonPressed" && !free.Contains(v) && !All(steps).Any(x => !All([test]).Contains(x) && Sets(x).Contains(v, StringComparer.OrdinalIgnoreCase))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var end = home.FindLastIndex(x => home.IndexOf(x) >= at && All([x]).Any(y => y.Params.Values.SelectMany(Uses).Any(inside.Contains)));
            if (end < at) continue;
            test.Children!.AddRange(home.GetRange(at, end - at + 1)); home.RemoveRange(at, end - at + 1);
        }

        // "Before every copy" is inside the loop, not behind it.
        if (Regex.Match(wish, @"\b(?:(vor|before)|nach|after) (?:jede[mnrs]?|each|every)\b", RegexOptions.IgnoreCase) is { Success: true } every && All(steps).Where(New).ToList() is [{ Children: null } lone] && ListWith(steps, lone) is { } outer && outer.IndexOf(lone) is > 0 and var behind && outer[behind - 1] is { Action: "loop.foreach" or "loop.count", Children: { Count: > 0 } turn })
        { outer.Remove(lone); turn.Insert(every.Groups[1].Success ? 0 : turn.Count, lone); }
        // One question before everything, not one for every item.
        if (!Regex.IsMatch(wish, @"\b(jede\w*|jeweils|each|every|einzeln)\b", RegexOptions.IgnoreCase))
            foreach (var round in All(steps).Where(s => !New(s) && s.Action == "loop.foreach").ToList())
                if (round.Children is [{ Action: "dialog.message" } question, { Action: "if.if", Children: { Count: > 0 } rest } yes] && New(question) && New(yes) && (yes.Params.GetValueOrDefault("left") ?? "").Contains("ButtonPressed") && !question.Params.Values.Any(v => v.Contains("CurrentItem")))
                { var home = ListWith(steps, round)!; var at = home.IndexOf(round); round.Children = rest; yes.Children = [round]; home[at] = yes; home.Insert(at, question); }

        foreach (var s in All(steps).Where(New).ToList())
        {
            string Of(string p) => s.Params.GetValueOrDefault(p) ?? "";
            // "Replace text" without the new text would leave the name as it is: the whole name is meant.
            if (s.Action == "file.rename" && Of("mode") == "replace" && Of("with").Length == 0 && !Regex.IsMatch(wish, @"entfern|lösch|\bohne|\bweg|streich|nichts|schneid|kürz|remove|delete|without|strip|nothing|\btake\b|get rid|\bdrop|\bcut\b", RegexOptions.IgnoreCase)) s.Params["mode"] = "name";
            // The folder already named with its parent would be created inside itself.
            if (s.Action == "folder.create" && Of("name").Length > 0 && Of("folder").Replace('/', '\\').EndsWith("\\" + Of("name"), StringComparison.OrdinalIgnoreCase)) s.Params["folder"] = Of("folder")[..^(Of("name").Length + 1)] is { Length: > 2 } up ? up : Of("folder")[..3];
            // The age of a file is today minus its date, compared with the number of days.
            if (s.Action != "date.subtract" || !Regex.IsMatch(Of("from"), "LastModified|Created", RegexOptions.IgnoreCase)) continue;
            var days = Regex.IsMatch(Of("minus"), @"^\d+$") ? Of("minus") : "";
            if (days.Length == 0 && !Of("minus").Contains("CurrentDateTime")) continue;
            var gap = s.Outputs?.GetValueOrDefault("TimeDifference") is { Length: > 0 } named ? Bare(named) : "TimeDifference";
            foreach (var test in All(steps).Where(x => New(x) && x.Action == "if.if" && Bare(x.Params.GetValueOrDefault("left")) == gap))
            {
                // A negative limit fits "file minus today": both sides change their sign.
                if (days.Length == 0 && (test.Params.GetValueOrDefault("right") ?? "").StartsWith('-'))
                {
                    test.Params["right"] = test.Params["right"][1..];
                    test.Params["op"] = test.Params.GetValueOrDefault("op") switch { "gt" => "lt", "ge" => "le", "lt" => "gt", "le" => "ge", var o => o ?? "eq" };
                    continue;
                }
                if (days.Length > 0 && test.Params.GetValueOrDefault("right") is null or "" or "0") test.Params["right"] = days;
                test.Params["right"] = (test.Params.GetValueOrDefault("right") ?? "").TrimStart('-');
                if (Regex.IsMatch(wish, @"\bälter|\bolder", RegexOptions.IgnoreCase)) test.Params["op"] = "gt";
                else if (Regex.IsMatch(wish, @"\bjünger|\bneuer|\bnewer|\byounger", RegexOptions.IgnoreCase)) test.Params["op"] = "lt";
            }
            (s.Params["from"], s.Params["minus"]) = ("%CurrentDateTime%", Of("from"));
            if (All(steps).All(x => x.Action != "date.now")) steps.Insert(0, new() { Action = "date.now" });
        }
        // Moving as copy and delete loses the original when the copy fails halfway.
        if (Regex.IsMatch(wish, @"verschieb|\bmove", RegexOptions.IgnoreCase) && !Regex.IsMatch(wish, @"kopier|\bcop(y|ie)", RegexOptions.IgnoreCase))
            foreach (var s in All(steps).Where(s => New(s) && s.Action is "folder.copy" or "file.copy").ToList())
                if (ListWith(steps, s) is { } row && row.IndexOf(s) + 1 is var next && next < row.Count && New(row[next]) && row[next].Action == s.Action.Replace("copy", "delete") && row[next].Params.GetValueOrDefault(s.Action == "file.copy" ? "files" : "folder") == s.Params.GetValueOrDefault("source"))
                {
                    row.RemoveAt(next); s.Action = s.Action.Replace("copy", "move");
                    if (s.Outputs is { } o) s.Outputs = new(o.Select(p => KeyValuePair.Create(p.Key.Replace("Copied", "Moved"), p.Value)));
                }
        // A line of text is no table.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "file.writeCsv" && s.Params.GetValueOrDefault("table") is { Length: > 0 } t && !Regex.IsMatch(t, @"^\s*%[^%]+%\s*$")))
        {
            s.Action = "file.write";
            s.Params = new() { ["file"] = s.Params.GetValueOrDefault("file") ?? "", ["text"] = s.Params["table"], ["mode"] = s.Params.GetValueOrDefault("mode") ?? "overwrite" };
        }
        Spell(steps, New);
        Texts(steps, New);
        // After reading JSON its fields are in the object, the text it came from has none.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "json.parse" && Regex.IsMatch(s.Params.GetValueOrDefault("json") ?? "", @"^%\w+%$")).ToList())
            if (Bare(s.Params["json"]) is var raw && Sets(s).First() is var read && raw != read)
                foreach (var x in All(steps).SkipWhile(x => x != s).Skip(1).Where(New)) foreach (var k in x.Params.Keys.ToList())
                    x.Params[k] = Regex.Replace(x.Params[k], @"%[^%]+%", m => Regex.Replace(m.Value, @"\b" + Regex.Escape(raw) + @"(?=\[['""])", read));
        // Every row of a table on its own loses the names of the columns. A new sheet takes the whole table.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "loop.foreach" && s.Children is [{ Action: "excel.append" }]).ToList())
            if (Sets(s).FirstOrDefault() is { } each && s.Children![0].Params.GetValueOrDefault("value") == "%" + each + "%" && All(steps).Any(x => x.Action == "file.readCsv" && "%" + Sets(x).First() + "%" == s.Params.GetValueOrDefault("list"))
                && All(steps).TakeWhile(x => x != s).LastOrDefault(x => x.Action == "excel.open")?.Params.GetValueOrDefault("mode") == "new" && !All(steps).TakeWhile(x => x != s).Any(x => x.Action is "excel.write" or "excel.append"))
            {
                var table = new OrderedDictionary<string, string>(s.Children[0].Params) { ["value"] = s.Params["list"], ["cell"] = "A1", ["header"] = "true" };
                s.Action = "excel.write"; s.Params = table; s.Children = null; s.Outputs = null;
            }
        // A file begun with the bare name of the list whose entries follow: the name says nothing, a CSV file gets the names of its columns.
        foreach (var s in steps.Where(s => New(s) && s.Action == "file.write" && s.Params.GetValueOrDefault("mode") is null or "overwrite").ToList())
            if (Bare(s.Params.GetValueOrDefault("text")) is { Length: > 0 } list && steps.SkipWhile(x => x != s).Skip(1).FirstOrDefault(x => x.Action == "loop.foreach" && Bare(x.Params.GetValueOrDefault("list")) == list) is { } round
                && All(round.Children).FirstOrDefault(x => x.Action == "file.write" && x.Params.GetValueOrDefault("mode") == "append" && x.Params.GetValueOrDefault("file") == s.Params.GetValueOrDefault("file")) is { } line)
            {
                var csv = (s.Params.GetValueOrDefault("file") ?? "").EndsWith(".csv", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(line.Params.GetValueOrDefault("text") ?? "", @"^%[\w.]+%([,;]%[\w.]+%)+$");
                s.Params["text"] = csv ? Regex.Replace(line.Params["text"], @"%(?:\w+\.)*(\w+)%", "$1") : ""; if (!csv) s.Params["newline"] = "false";
            }
        // "Only the big ones", and the condition stands at the end of the loop with nothing in it: it belongs around the steps before it.
        if (Regex.IsMatch(wish, @"\b(nur|only|just)\b", RegexOptions.IgnoreCase))
            foreach (var s in All(steps).Where(s => New(s) && s.Action == "if.if" && s.Children is null or { Count: 0 } or [{ Action: "file.info" }]).ToList())
                if (ListWith(steps, s) is not { } row || row == steps) continue;
                else if (row.IndexOf(s) + 1 is var next && next < row.Count)
                {
                    // Standing before the others with nothing in it, it would let everything through.
                    if (s.Children is { Count: > 0 } || Host.Actions.Find(row[next].Action)?.Shape is Shape.Else or Shape.ElseIf) continue;
                    s.Children = row[next..]; row.RemoveRange(next, row.Count - next);
                }
                else if (row.Count > 1)
                {
                    var needs = s.Params.Values.SelectMany(Uses).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var at = row.FindLastIndex(row.Count - 2, x => Sets(x).Any(needs.Contains)) + 1;
                    if (at >= row.Count - 1) continue;
                    s.Children = row[at..^1]; row.RemoveRange(at, row.Count - 1 - at);
                }
        // "…\Anna" and then "Anna" inside of it: the folder is meant once.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "folder.create" && Regex.IsMatch(s.Params.GetValueOrDefault("folder") ?? "", @"^%\w+%$") && s.Params.GetValueOrDefault("name") is { Length: > 0 }))
            if (All(steps).TakeWhile(x => x != s).LastOrDefault(x => x.Action == "var.set" && Bare(x.Params.GetValueOrDefault("name")).Equals(Bare(s.Params["folder"]), StringComparison.OrdinalIgnoreCase))?.Params.GetValueOrDefault("value") is { } whole
                && whole.Length > s.Params["name"].Length + 1 && whole.EndsWith(s.Params["name"], StringComparison.OrdinalIgnoreCase) && whole[^(s.Params["name"].Length + 1)] is '/' or '\\') s.Params["folder"] = whole[..^(s.Params["name"].Length + 1)] is var up && up.EndsWith(':') ? up + "\\" : up;
        NamesInTargets(steps, New);
        // A new name after copying is meant for the copy, and a moved file is no longer where it was.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "file.rename").ToList())
            if (ListWith(steps, s) is { } row && row.TakeWhile(x => x != s).LastOrDefault(x => x.Action is "file.copy" or "file.move") is { } put && Regex.IsMatch(s.Params.GetValueOrDefault("files") ?? "", @"^%\w+%$") && s.Params["files"] == put.Params.GetValueOrDefault("source")
                && (put.Action == "file.move" || !Regex.IsMatch(wish, @"\borigin|\bquell|\bsource", RegexOptions.IgnoreCase))) s.Params["files"] = "%" + Sets(put).First() + "%";
        // What copying returns in a loop is about one file. How many there were in all needs a counter.
        foreach (var x in All(steps).Where(s => Host.Actions.Find(s.Action)?.Shape == Shape.Loop).SelectMany(s => All(s.Children)).Where(s => s.Action is "file.copy" or "file.move").Distinct().ToList())
        {
            if (Sets(x).FirstOrDefault() is not { } made || steps.Find(s => All(s.Children).Contains(x)) is not { } round || ListWith(steps, x) is not { } row) continue;
            var ask = "%" + made + ".Count%";
            var late = steps.SkipWhile(s => s != round).Skip(1).SelectMany(s => All([s])).Where(s => New(s) && s.Params.Values.Any(v => v.Contains(ask, StringComparison.OrdinalIgnoreCase))).ToList();
            if (late.Count == 0) continue;
            var name = "Count"; for (var i = 2; free.Contains(name) || All(steps).Any(s => Sets(s).Contains(name, StringComparer.OrdinalIgnoreCase)); i++) name = "Count" + i;
            foreach (var s in late) foreach (var k in s.Params.Keys.ToList()) s.Params[k] = s.Params[k].Replace(ask, "%" + name + "%", StringComparison.OrdinalIgnoreCase);
            row.Insert(row.IndexOf(x) + 1, new Step { Action = "var.increase", Params = new() { ["name"] = name } });
            steps.Insert(steps.IndexOf(round), new Step { Action = "var.set", Params = new() { ["name"] = name, ["value"] = "0" } });
        }
        // "Füge eine Meldung mit dem Text Läuft ein": the last word belongs to "füge".
        if (Regex.Match(wish, @"\bfüge?\b.*\b(\S+ ein)[.!]?$", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } tail)
            foreach (var s in All(steps).Where(s => New(s) && s.Params.GetValueOrDefault("text") is { } t && t.EndsWith(tail.Groups[1].Value, StringComparison.OrdinalIgnoreCase))) s.Params["text"] = s.Params["text"][..^4];
        // An address holds characters that no file name may have.
        foreach (var v in All(steps).Where(s => New(s) && s.Params.ContainsKey("url")).Select(s => s.Params["url"].Trim()).Where(u => Regex.IsMatch(u, @"^%[\p{L}_]\w*%$")).Distinct().ToList())
            foreach (var s in All(steps).Where(New)) foreach (var k in s.Params.Keys.Where(k => k is "file" or "target" or "path").ToList())
                if (Regex.IsMatch(s.Params[k], @"[\\/][^\\/]*" + Regex.Escape(v))) s.Params[k] = s.Params[k].Replace(v, "%replace(replace(replace(" + v.Trim('%') + ", ':', ''), '/', '_'), '?', '_')%");
        // Windows knows which program opens a document, a guessed one may be missing.
        if (!Regex.IsMatch(wish, "acrobat|adobe|reader", RegexOptions.IgnoreCase))
            foreach (var s in All(steps).Where(s => New(s) && s.Action == "system.run" && Regex.IsMatch(s.Params.GetValueOrDefault("app") ?? "", @"(^|\\)(AcroRd32|Acrobat)(\.exe)?$", RegexOptions.IgnoreCase) && Regex.IsMatch(s.Params.GetValueOrDefault("args") ?? "", @"^""?[^""]+\.pdf""?$", RegexOptions.IgnoreCase)))
            { s.Params["app"] = s.Params["args"].Trim('"'); s.Params.Remove("args"); }
        // Models leave out that the check is for a program that is not there.
        if (Regex.IsMatch(wish, @"\b(nicht|kein\w*|not|no)\b|n't", RegexOptions.IgnoreCase))
            foreach (var s in All(steps).Where(s => New(s) && s.Action == "system.ifProcess" && s.Params.GetValueOrDefault("state") is null or "" or "running" && s.Params.GetValueOrDefault("process") is { Length: > 2 }))
                if (Regex.Replace(s.Params["process"], @"\.exe$", "", RegexOptions.IgnoreCase) is var program && All(s.Children).Any(x => x.Action == "system.run" && (x.Params.GetValueOrDefault("app") ?? "").Contains(program, StringComparison.OrdinalIgnoreCase)) && All(s.Children).All(x => x.Action != "system.kill")
                    && ListWith(steps, s) is { } row && (row.IndexOf(s) + 1 == row.Count || Host.Actions.Find(row[row.IndexOf(s) + 1].Action)?.Shape is not (Shape.Else or Shape.ElseIf))) s.Params["state"] = "stopped";
        // A new workbook gets its name when it is saved, not when it is opened.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "excel.open" && s.Params.GetValueOrDefault("mode") == "new" && s.Params.GetValueOrDefault("file") is { Length: > 0 }).ToList())
        {
            if (All(steps).SkipWhile(x => x != s).FirstOrDefault(x => New(x) && x.Action == "excel.save" && string.IsNullOrWhiteSpace(x.Params.GetValueOrDefault("file"))) is { } save) save.Params["file"] = s.Params["file"];
            else if (All(steps).SkipWhile(x => x != s).FirstOrDefault(x => New(x) && x.Action == "excel.close" && x.Params.GetValueOrDefault("save") == "true") is { } close) { close.Params.Remove("save"); ListWith(steps, close)!.Insert(ListWith(steps, close)!.IndexOf(close), new() { Action = "excel.save", Params = new() { ["file"] = s.Params["file"] } }); }
            else continue;
            s.Params.Remove("file");
        }
        // A text that grows in a loop gets its entries line by line, and not a plus sign between them.
        foreach (var s in All(steps).Where(x => Host.Actions.Find(x.Action)?.Shape == Shape.Loop).SelectMany(x => All(x.Children)).Distinct().Where(s => New(s) && s.Action == "var.set").ToList())
            if (Bare(s.Params.GetValueOrDefault("name")) is { Length: > 0 } n && Regex.Match(s.Params.GetValueOrDefault("value") ?? "", @"^\s*%\s*" + Regex.Escape(n) + @"(?:%(?:\s*\+\s*|(?:\\n|\n))(?<text>[^+\\\n]+?)|\s*\+\s*(?<part>[^+%]+?)\s*%)\s*$", RegexOptions.IgnoreCase) is { Success: true } grow
                && All(steps).TakeWhile(x => x != s).LastOrDefault(x => x.Action == "var.set" && Bare(x.Params.GetValueOrDefault("name")).Equals(n, StringComparison.OrdinalIgnoreCase)) is { } start && (start.Params.GetValueOrDefault("value") ?? "").Trim().Length == 0)
            { s.Action = "text.append"; s.Params = new() { ["text"] = "%" + n + "%", ["line"] = grow.Groups["text"].Success ? grow.Groups["text"].Value : "%" + grow.Groups["part"].Value + "%" }; s.Outputs = new() { ["Result"] = n }; }
        // The whole text of a file, changed and written back, already has its last line break.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "file.write" && s.Params.GetValueOrDefault("mode") is null or "" or "overwrite" && !s.Params.ContainsKey("newline") && Regex.IsMatch(s.Params.GetValueOrDefault("text") ?? "", @"^%\w+%$")).ToList())
            if (All(steps).TakeWhile(x => x != s).LastOrDefault(x => Sets(x).Contains(Bare(s.Params["text"]), StringComparer.OrdinalIgnoreCase)) is { Action: "text.replace" or "text.case" or "file.read" } && All(steps).TakeWhile(x => x != s).Any(x => x.Action == "file.read" && x.Params.GetValueOrDefault("as") != "list")) s.Params["newline"] = "false";
        // Whoever looks at the status wants to see the bad ones too.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "http.request" && s.Params.GetValueOrDefault("fail") == "true"))
            if (Sets(s).ElementAtOrDefault(1) is { } status && All(steps).SkipWhile(x => x != s).Skip(1).Any(x => New(x) && x.Action == "if.if" && x.Params.Values.SelectMany(Uses).Contains(status, StringComparer.OrdinalIgnoreCase))) s.Params.Remove("fail");
        // The whole list, once for every entry of it: once is enough.
        foreach (var s in All(steps).Where(s => s.Action == "loop.foreach" && s.Children is [{ Action: "dialog.message" } all] && (New(all) || Regex.IsMatch(wish, @"\b(zusammen|einer (einzigen )?meldung|one message|single message|together)\b", RegexOptions.IgnoreCase)) && s.Params.GetValueOrDefault("list") is { Length: > 2 } list && (all.Params.GetValueOrDefault("text") ?? "").Contains(list, StringComparison.OrdinalIgnoreCase) && !all.Params.Values.SelectMany(Uses).Intersect(Sets(s), StringComparer.OrdinalIgnoreCase).Any()).ToList())
        { var row = ListWith(steps, s)!; row[row.IndexOf(s)] = s.Children![0]; }
        // What ends like a file is no folder.
        foreach (var s in All(steps).Where(s => New(s) && s.Action is "folder.move" or "folder.copy"))
            if (Regex.Match(s.Params.GetValueOrDefault("source") ?? "", @"%(\w+)%$") is var x && (x.Success ? All(steps).TakeWhile(y => y != s).LastOrDefault(y => Sets(y).Contains(x.Groups[1].Value, StringComparer.OrdinalIgnoreCase)) is { Action: "var.set" } fill ? fill.Params.GetValueOrDefault("value") ?? "" : "" : s.Params.GetValueOrDefault("source") ?? "") is var end && Regex.IsMatch(end, @"\.(zip|pdf|txt|csv|xlsx|docx|json|log)$", RegexOptions.IgnoreCase))
            { s.Action = s.Action.Replace("folder", "file"); s.Outputs = null; }
        // Biggest or newest first, and then a loop that remembers only the last one: the first is meant.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "loop.foreach" && s.Children is [{ Action: "var.set" } take] && take.Params.GetValueOrDefault("value") == "%" + Sets(s).First() + "%").ToList())
            if (Bare(s.Params.GetValueOrDefault("list")) is { Length: > 0 } list && All(steps).TakeWhile(x => x != s).LastOrDefault(x => Sets(x).Contains(list, StringComparer.OrdinalIgnoreCase)) is { Action: "folder.files" } sorted && sorted.Params.GetValueOrDefault("desc") == "true")
            { var row = ListWith(steps, s)!; s.Children![0].Params["value"] = "%" + list + "[0]%"; row[row.IndexOf(s)] = s.Children[0]; }
        // Waiting as the very last step helps nobody who said "before it".
        if (steps is [.., { } goal, { Action: "flow.wait" } pause] && New(pause) && !New(goal) && Regex.IsMatch(wish, @"\b(wait|pause)\w*\b[^.;]*\bbefore (it|that|this)\b|\b(warte|pause)\w*\b[^.;]*\b(davor|vorher)\b|\b(davor|vorher)\b[^.;]*\b(warte|pause)", RegexOptions.IgnoreCase) && Host.Actions.Find(goal.Action)?.Shape is not (Shape.Else or Shape.ElseIf)) { steps.Remove(pause); steps.Insert(steps.Count - 1, pause); }
        // Collecting starts with a list, an empty text cannot take entries.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "var.set" && (s.Params.GetValueOrDefault("value") ?? "").Trim() is "" or "[]").ToList())
            if (Bare(s.Params.GetValueOrDefault("name")) is { Length: > 0 } n && All(steps).Any(x => x.Action == "list.add" && Bare(x.Params.GetValueOrDefault("list")).Equals(n, StringComparison.OrdinalIgnoreCase)))
            { s.Action = "list.create"; s.Params = []; s.Outputs = new() { ["List"] = n }; }
        // Copying a file makes its folder. A folder copied to where it is missing, from nowhere in the wish, is only in the way.
        if (!Regex.IsMatch(wish, @"\b(wenn|falls|if|existier\w*|exists?|vorhanden)\b", RegexOptions.IgnoreCase))
            foreach (var s in All(steps).Where(s => New(s) && s.Action == "folder.if" && s.Params.GetValueOrDefault("state") == "missing" && s.Children is [{ Action: "folder.copy" or "folder.create" }]).ToList())
                if (All(steps).Any(x => x.Action is "file.copy" or "file.move" && x.Params.GetValueOrDefault("target") == s.Params.GetValueOrDefault("folder")) && ListWith(steps, s) is { } at && (at.IndexOf(s) + 1 == at.Count || Host.Actions.Find(at[at.IndexOf(s) + 1].Action)?.Shape is not (Shape.Else or Shape.ElseIf))) at.Remove(s);
        // %CurrentItem% behind the loop is only the last one, but every one is meant.
        static bool Asks(Step s) => s.Params.Values.Any(v => Regex.IsMatch(v, @"%[^%]*\bCurrentItem\b")) || s.Action != "loop.foreach" && (s.Children ?? []).Any(Asks);
        foreach (var round in All(steps).Where(s => s.Action == "loop.foreach" && Bare(s.Outputs?.GetValueOrDefault("CurrentItem")) is "" or "CurrentItem").ToList())
        {
            if (All(steps).Any(o => o != round && o.Action == "loop.foreach" && All(o.Children).Contains(round)) || ListWith(steps, round) is not { } home) continue;
            for (var at = home.IndexOf(round) + 1; at < home.Count && New(home[at]) && home[at].Action != "loop.foreach" && Asks(home[at]);) { (round.Children ??= []).Add(home[at]); home.RemoveAt(at); }
        }
        // Closing the only tab leaves nothing for the next page.
        foreach (var round in All(steps).Where(s => s.Children is not null && s.Action.StartsWith("loop.")))
            if (round.Children!.Any(s => s.Action == "browser.goto") && All(round.Children).All(s => s.Action != "browser.newTab")) round.Children!.RemoveAll(s => New(s) && s.Action == "browser.closeTab");

        // Which sign separates the columns is found out from the file, a guess would only break it.
        if (!Regex.IsMatch(wish, @"komma|semikolon|strichpunkt|\btab|trennzeichen|getrennt|comma|semicolon|separat|delimit", RegexOptions.IgnoreCase))
            foreach (var s in All(steps).Where(s => New(s) && s.Action == "file.readCsv")) foreach (var k in s.Params.Keys.Where(k => k is "separator" or "sep" or "delimiter").ToList()) s.Params.Remove(k);

        // What is noted about a step belongs to it: without the step there is nothing to note.
        foreach (var test in All(steps).Where(s => s.Action == "if.if" && New(s) && s.Children is { Count: > 0 } c && c.All(x => !New(x)) && c[^1].Action is "file.copy" or "file.move" or "file.delete").ToList())
            for (var l = ListWith(steps, test)!; l.IndexOf(test) + 1 < l.Count && l[l.IndexOf(test) + 1] is { Action: "flow.log" or "dialog.message" } note && !New(note) && note.Params.Values.Any(v => v.Contains("CurrentItem"));) { l.Remove(note); test.Children!.Add(note); }

        // "At the end" is behind the loop, unless it is about the single item.
        if (AtEnd.IsMatch(wish))
            foreach (var s in All(steps).Where(s => New(s) && s.Action is "dialog.message" or "file.write" && !steps.Contains(s) && !s.Params.Values.Any(v => v.Contains("CurrentItem") || v.Contains("LoopIndex"))).ToList())
                if (steps.Find(x => x != s && All([x]).Contains(s)) is { } top && Host.Actions.Find(top.Action)?.Shape == Shape.Loop && !New(top) && !s.Params.Values.SelectMany(Uses).Any(v => All(top.Children).Any(x => x.Action != "var.increase" && Sets(x).Contains(v, StringComparer.OrdinalIgnoreCase) && !x.Params.Values.SelectMany(Uses).Contains(v, StringComparer.OrdinalIgnoreCase))) && ListWith(steps, s) is { Count: > 1 } from) { from.Remove(s); steps.Insert(steps.IndexOf(top) + 1, s); }

        // The number of all files is not the number of those that a condition lets through, so these are counted.
        foreach (var round in All(steps).Where(s => s.Action == "loop.foreach" && steps.Contains(s)).ToList())
        {
            var inside = All(round.Children).ToList(); var list = Bare(round.Params.GetValueOrDefault("list"));
            var test = inside.Find(s => s.Action == "if.if" && All(s.Children).Any(x => x.Action is "file.copy" or "file.move" or "file.delete"));
            if (list.Length == 0 || test is null || inside.Any(s => s.Action == "var.increase")) continue;
            var done = All(test.Children).First(x => x.Action is "file.copy" or "file.move" or "file.delete"); var number = "%" + list + ".Count%";
            var tells = steps.SkipWhile(s => s != round).Skip(1).SelectMany(s => All([s])).Where(s => (New(s) || New(test)) && s.Action is "dialog.message" or "flow.log" or "file.write" or "var.set").SelectMany(s => s.Params.Where(p => p.Value.Contains(number, StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(p.Value, "gefunden|insgesamt|geprüft|found|total|checked", RegexOptions.IgnoreCase)).Select(p => (Step: s, p.Key))).ToList();
            if (tells.Count == 0) continue;
            var used = All(steps).SelectMany(Sets).Concat(free).ToHashSet(StringComparer.OrdinalIgnoreCase); var count = "Anzahl"; for (var i = 2; used.Contains(count); i++) count = "Anzahl" + i;
            foreach (var (s, k) in tells) s.Params[k] = s.Params[k].Replace(number, "%" + count + "%", StringComparison.OrdinalIgnoreCase);
            var home = ListWith(steps, done)!; home.Insert(home.IndexOf(done) + 1, new() { Action = "var.increase", Params = new() { ["name"] = count } });
        }

        // A counter starts before the loop. Models forget the start or put it behind.
        foreach (var up in All(steps).Where(s => s.Action == "var.increase" && New(s)).DistinctBy(s => Bare(s.Params.GetValueOrDefault("name")).ToLowerInvariant()).ToList())
        {
            var v = Bare(up.Params.GetValueOrDefault("name"));
            bool Fills(Step s) => s != up && s.Action != "var.increase" && Sets(s).Contains(v, StringComparer.OrdinalIgnoreCase);
            if (v.Length == 0 || free.Contains(v) || All(steps).TakeWhile(s => s != up).Any(Fills)) continue;
            var start = All(steps).FirstOrDefault(s => New(s) && s.Action == "var.set" && Fills(s) && !(s.Params.GetValueOrDefault("value") ?? "").Contains('%'));
            if (start is null) { if (All(steps).Any(Fills)) continue; start = new() { Action = "var.set", Params = new() { ["name"] = v, ["value"] = "0" } }; } else ListWith(steps, start)!.Remove(start);
            steps.Insert(steps.FindIndex(x => All([x]).Contains(up)), start);
        }
        // A value is put together before it is shown, not after.
        foreach (var set in All(steps).Where(s => New(s) && s.Action == "var.set").ToList())
        {
            var l = ListWith(steps, set)!; var at = l.IndexOf(set); var v = Bare(set.Params.GetValueOrDefault("name"));
            var use = l.FindIndex(0, at, x => New(x) && x.Children is null && x.Params.Any(p => !(p.Key == "name" && x.Action.StartsWith("var.")) && Uses(p.Value).Contains(v, StringComparer.OrdinalIgnoreCase)));
            if (use < 0 || free.Contains(v) || All(steps).Any(s => s != set && Sets(s).Contains(v, StringComparer.OrdinalIgnoreCase))) continue;
            var needs = Uses(set.Params.GetValueOrDefault("value") ?? "").ToList();
            if (l.GetRange(use, at - use).SelectMany(x => All([x])).SelectMany(Sets).Any(x => needs.Contains(x, StringComparer.OrdinalIgnoreCase))) continue;
            l.RemoveAt(at); l.Insert(use, set);
        }

        // The same step twice in a row.
        if (!Regex.IsMatch(wish, @"zwei|doppelt|twice|\b(two|2|3|drei|three)\b", RegexOptions.IgnoreCase))
            foreach (var s in All(steps).Where(s => New(s) && s.Action is "file.write" or "file.copy" or "var.set" or "flow.log" or "dialog.message" or "excel.save").ToList())
                if (ListWith(steps, s) is { } row && row.IndexOf(s) is > 0 and var nr && row[nr - 1] is var twin && New(twin) && twin.Action == s.Action && twin.Params.Count == s.Params.Count && twin.Params.All(p => s.Params.GetValueOrDefault(p.Key) == p.Value)) row.Remove(s);
        // A line written before the step that empties the file would be gone again.
        foreach (var s in All(steps).Where(s => New(s) && s.Action == "file.write" && !string.IsNullOrEmpty(s.Params.GetValueOrDefault("text"))).ToList())
            if (ListWith(steps, s) is { } row && row.SkipWhile(x => x != s).Skip(1).FirstOrDefault(x => x.Action == "file.write" && x.Params.GetValueOrDefault("file") == s.Params.GetValueOrDefault("file")) is { } wipe && string.IsNullOrEmpty(wipe.Params.GetValueOrDefault("text")) && wipe.Params.GetValueOrDefault("mode") != "append")
            { row.Remove(s); row.Insert(row.IndexOf(wipe) + 1, s); s.Params["mode"] = "append"; }

        // Writing the same file again leaves only the last text, so lines are added.
        if (Regex.IsMatch(wish, "überschreib|overwrit", RegexOptions.IgnoreCase)) return;
        foreach (var w in All(steps).Where(s => Host.Actions.Find(s.Action)?.Shape == Shape.Loop).SelectMany(s => All(s.Children)).Where(s => s.Action == "file.write" && New(s) && !(s.Params.GetValueOrDefault("file") ?? "").Contains('%') && !All(steps).Any(x => x.Action == "file.read" && x.Params.GetValueOrDefault("file") == s.Params.GetValueOrDefault("file")))) w.Params["mode"] = "append";
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in All(steps).Where(s => s.Action == "file.write")) if (!written.Add(w.Params.GetValueOrDefault("file") ?? "") && New(w) && ListWith(steps, w) is { } home && home.TakeWhile(x => x != w).Any(x => All([x]).Any(y => y.Action == "file.write" && y.Params.GetValueOrDefault("file") == w.Params.GetValueOrDefault("file")))) w.Params["mode"] = "append";
    }

    /// <summary>What runs without an error but does not do what was meant. known: ids of steps that were there before, they are the user's business.</summary>
    /// <summary>Text actions that forgot the text they work on would write an empty file, and lines that are collected need what was there before.</summary>
    static void Texts(List<Step> steps, Func<Step, bool> mine)
    {
        string? last = null;
        foreach (var s in All(steps).ToList())
        {
            if (mine(s) && s.Action.StartsWith("text.") && s.Action != "text.append" && last is not null && Host.Actions.Find(s.Action)?.Params.Any(p => p is { Name: "text", Required: true }) == true && string.IsNullOrWhiteSpace(s.Params.GetValueOrDefault("text"))) s.Params["text"] = "%" + last + "%";
            if ((s.Action == "file.read" && s.Params.GetValueOrDefault("as") != "list" || s.Action is "pdf.text" or "clipboard.get" or "text.replace" or "text.trim" or "text.case") && Sets(s).Any()) last = Sets(s).First();
        }
        foreach (var s in All(steps).Where(s => mine(s) && s.Action == "text.append").ToList())
        {
            var result = Sets(s).First(); string line = s.Params.GetValueOrDefault("line") ?? "", text = s.Params.GetValueOrDefault("text") ?? "";
            if (All(steps).All(x => x == s || !x.Params.Values.SelectMany(Uses).Contains(result, StringComparer.OrdinalIgnoreCase))) { ListWith(steps, s)!.Remove(s); continue; }
            if (line is "" or "true" or "false" && text.Length > 0 && !Uses(text).Contains(result, StringComparer.OrdinalIgnoreCase)) (line, text) = (text, "");
            if (text.Length > 0 || steps.Find(x => x != s && All(x.Children).Contains(s) && All([x]).Any(y => Host.Actions.Find(y.Action)?.Shape == Shape.Loop && All(y.Children).Contains(s))) is not { } round) { s.Params["line"] = line; s.Params["text"] = text; continue; }
            s.Params["line"] = line; s.Params["text"] = "%" + result + "%";
            if (!All(steps).TakeWhile(x => x != round).Any(x => Sets(x).Contains(result, StringComparer.OrdinalIgnoreCase))) steps.Insert(steps.IndexOf(round), new Step { Action = "var.set", Params = new() { ["name"] = result, ["value"] = "" } });
        }
    }

    /// <summary>Variables written almost right: a list without its percent signs, a property outside of them or under the name it has elsewhere.</summary>
    static void Spell(List<Step> steps, Func<Step, bool> mine, Func<Step, string, bool>? own = null)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in All(steps).ToList())
        {
            if (mine(s)) foreach (var k in s.Params.Keys.Where(k => own is null || own(s, k)).ToList())
            {
                if ((k is "list" or "table" || k == "left" && s.Action.StartsWith("if.")) && set.Contains(s.Params[k].Trim())) s.Params[k] = "%" + s.Params[k].Trim() + "%";
                s.Params[k] = Regex.Replace(s.Params[k], @"%([\p{L}_]\w*)%\.(FullName|FileName|Name|NameWithoutExtension|Extension|Directory|Size|LastModified|CreationTime)\b", "%$1.$2%");
                // Percent signs inside of a function: %upper(%Name%)% means %upper(Name)%.
                if (!s.Action.StartsWith("script.")) s.Params[k] = Regex.Replace(s.Params[k], @"%?\b((\w+)\((?:[^%()]|%[\p{L}_][\w.]*%)*\))%?", m => m.Groups[1].Value.Contains('%') && Functions.Names.Contains(m.Groups[2].Value) && (m.Value[0] == '%' || !m.Value.Contains(' ')) ? "%" + m.Groups[1].Value.Replace("%", "") + "%" : m.Value);
            }
            set.UnionWith(Sets(s));
        }
        // The properties of files go by many names.
        foreach (var round in All(steps).Where(s => s.Action == "loop.foreach").ToList())
            if (All(steps).Any(s => s.Action == "folder.files" && "%" + Sets(s).FirstOrDefault() + "%" == round.Params.GetValueOrDefault("list")) && Sets(round).FirstOrDefault() is { } item)
                foreach (var s in All(round.Children).Where(mine)) foreach (var k in s.Params.Keys.Where(k => own is null || own(s, k)).ToList())
                {
                    // The item is a whole path, behind a folder only its name makes sense.
                    if (k is "file" or "files" or "target" or "source" or "folder" or "archive") s.Params[k] = Regex.Replace(s.Params[k], @"(?<=[^%\\/][\\/][^%\\/]*(?:%[^%]*%[^%\\/]*)*)%" + Regex.Escape(item) + "%", "%" + item + ".Name%");
                    s.Params[k] = Regex.Replace(s.Params[k], @"%[^%]+%", m => Regex.Replace(m.Value, @"\b" + Regex.Escape(item) + @"\.(\w+)\b(?!\s*\()", p => item + "." + p.Groups[1].Value.ToLowerInvariant() switch
                    {
                        "filename" => "Name", "basename" or "filenamewithoutextension" or "filenamenoextension" or "stem" => "NameWithoutExtension", "path" or "fullpath" or "filepath" => "FullName",
                        "folder" or "directoryname" or "parent" => "Directory", "length" or "filesize" => "Size", "fileextension" or "ext" or "filetype" => "Extension", "lastwritetime" or "modified" or "lastmodifieddate" or "modifieddate" => "LastModified", "created" or "creationdate" => "CreationTime", _ => p.Groups[1].Value,
                    }));
                }
    }

    /// <summary>Copying and moving go into a folder. A file name at the end of the target would become a folder too, so it turns into a rename.</summary>
    static void NamesInTargets(List<Step> steps, Func<Step, bool> mine)
    {
        foreach (var s in All(steps).Where(s => s.Action is "file.copy" or "file.move" && mine(s)).ToList())
        {
            // A fixed text in a variable counts like the text itself.
            string Fixed(string v) => Regex.Match(v, @"^%(\w+)%$") is { Success: true } x && All(steps).Where(y => Sets(y).Contains(x.Groups[1].Value, StringComparer.OrdinalIgnoreCase)).ToList() is [{ Action: "var.set" } only] && only.Params.GetValueOrDefault("value") is { Length: > 0 } text && !text.Contains('%') ? text : v;
            string from = Fixed(s.Params.GetValueOrDefault("source") ?? ""), to = Regex.Replace(Fixed(s.Params.GetValueOrDefault("target") ?? ""), "%[^%]*%|/", x => x.Value == "/" ? "\\" : x.Value);
            // A backslash inside of an expression separates no folders.
            if (Regex.Match(to, @"^((?:[^%\\]|%[^%]*%|\\(?=.*\\))*)\\((?:[^%\\]|%[^%]*%)+)$") is not { Success: true } m) continue;
            string dir = m.Groups[1].Value, name = m.Groups[2].Value, text, mode = "prefix";
            if (dir.EndsWith(':')) dir += "\\";
            if (Regex.Match(name, @"^(.*)%[\p{L}_]\w*\.Name%$") is { Success: true } own) text = own.Groups[1].Value;
            else if (from.IndexOfAny(['*', '?', '%']) < 0 && Path.GetExtension(from) is { Length: > 1 } e && name.EndsWith(e, StringComparison.OrdinalIgnoreCase)) (mode, text) = ("name", name.Equals(from.Split('\\', '/')[^1], StringComparison.OrdinalIgnoreCase) ? "" : name);
            else continue;
            s.Params["target"] = dir;
            if (text.Length == 0 || ListWith(steps, s) is not { } row) continue;
            row.Insert(row.IndexOf(s) + 1, new Step { Action = "file.rename", Params = new() { ["files"] = "%" + Sets(s).First() + "%", ["mode"] = mode, ["text"] = text, ["exists"] = s.Params.GetValueOrDefault("exists") ?? "overwrite" } });
        }
    }
    internal static IEnumerable<string> Slips(string wish, IEnumerable<Step> steps, HashSet<string> known, IEnumerable<string> set)
    {
        var all = steps.ToList();
        if (Regex.IsMatch(wish, @"\b(meldung\w*|meldefenster|hinweisfenster|pop-?up|message|zeig\w*|show)\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(wish, @"protokoll|verlauf|\blog|history|datei|file", RegexOptions.IgnoreCase) && all.Any(s => s.Action == "flow.log" && !known.Contains(s.Id)) && all.All(s => known.Contains(s.Id) || !s.Action.StartsWith("dialog.")))
            yield return "flow.log is only a note in the run history. The user wants to see it: use dialog.message.";
        foreach (var f in all.Where(s => s.Action is "folder.files" or "folder.folders" && !known.Contains(s.Id) && Regex.IsMatch(s.Params.GetValueOrDefault("filter") ?? "", "[<>=]")))
            yield return "The filter of " + f.Action + " only knows names like *.pdf, not \"" + f.Params["filter"] + "\". Size and date are checked in the loop with if.if and %CurrentItem.Size% (bytes) or %CurrentItem.LastModified%.";
        if (all.Any(s => s.Action == "dialog.message" && !known.Contains(s.Id) && Regex.IsMatch(s.Params.GetValueOrDefault("buttons") ?? "", "yes|cancel|ja", RegexOptions.IgnoreCase)) && !all.SelectMany(s => s.Params.Values).Any(v => v.Contains("ButtonPressed", StringComparison.OrdinalIgnoreCase)))
            yield return "The message asks something, but no step looks at the answer. Put what depends on it into an if.if with %ButtonPressed%.";
        if (all.Any(s => s.Action == "dialog.message" && !known.Contains(s.Id) && (s.Params.GetValueOrDefault("text") ?? "").TrimEnd().EndsWith('?') && s.Params.GetValueOrDefault("buttons") is null or "" or "OK") && Regex.IsMatch(wish, @"\b(frag\w*|nachfrag\w*|rückfrag\w*|ask\w*|confirm\w*|bestätig\w*)\b", RegexOptions.IgnoreCase))
            yield return "The question in dialog.message only has the button OK, so the answer changes nothing. Set buttons to \"Yes,No\" and right behind it add if.if with left %ButtonPressed%, op ne, right Yes and flow.stop as its only step.";
        foreach (var s in all.Where(s => s.Action == "if.if" && !known.Contains(s.Id) && s.Children is { Count: > 0 } c && c.All(x => x.Action == "file.info")))
            yield return "The if.if with " + s.Params.GetValueOrDefault("left") + " has no effect, only file.info stands in it. The steps that depend on it belong inside: use wrap around them.";
        foreach (var s in all.Where(s => !known.Contains(s.Id) && s.Action.StartsWith("var."))) foreach (var p in Host.Actions.Find(s.Action)?.Params.Where(p => p.Type == "variable") ?? [])
            if (s.Params.GetValueOrDefault(p.Name)?.Trim('%', ' ') is { Length: > 0 } name && !Regex.IsMatch(name, @"^[\p{L}_]\w*$")) yield return s.Action + ": \"" + name + "\" is no name for a variable. Take one word like Result, and use it as %Result%.";
        if (Regex.IsMatch(wish, @"\b(wenn|falls|if)\b", RegexOptions.IgnoreCase) && Regex.IsMatch(wish, @"\b(hör\w*( \w+)? auf|brich\w*( \w+)? ab|abbrechen|beende (den|dann|es|alles)|und beenden|stop|stopp|quit)\b", RegexOptions.IgnoreCase) && all.Any(s => s.Action != "flow.stop" && !known.Contains(s.Id) && Host.Actions.Find(s.Action)?.Shape == Shape.If) && all.All(s => s.Action is not ("flow.stop" or "loop.exit" or "system.kill" or "window.close")))
            yield return "The user wants the flow to stop there. Add flow.stop as the last step inside the condition.";
        foreach (var s in all.Where(s => s.Action is "file.copy" or "file.move" && !known.Contains(s.Id)))
            if (s.Params.GetValueOrDefault("target")?.TrimEnd('\\', '/') is { Length: > 0 } goal && all.Any(x => x.Action == "folder.files" && x.Params.GetValueOrDefault("folder")?.TrimEnd('\\', '/').Equals(goal, StringComparison.OrdinalIgnoreCase) == true && Sets(x).FirstOrDefault() is { } files && (s.Params.GetValueOrDefault("source") == "%" + files + "%" || all.Any(l => l.Action == "loop.foreach" && l.Params.GetValueOrDefault("list") == "%" + files + "%" && All(l.Children).Contains(s) && s.Params.GetValueOrDefault("source") == "%" + Sets(l).FirstOrDefault() + "%"))))
                yield return s.Action + " puts the files into the same folder they come from. Source and target must be two different folders.";
        // "Undo the message" wants one less.
        if (!Regex.IsMatch(wish, @"\b(undo|remove|delete|drop|without|instead of|entfern\w*|lösch\w*|streich\w*|ohne|statt|keine)\W+(\w+\W+){0,2}?(meldung|message)|\b(meldung|message)\b(\W+\w+){0,2}?\W+(weg|raus|entfernen|löschen)\b", RegexOptions.IgnoreCase) && Regex.IsMatch(wish, @"\b(meldung|message|pop-?up|zeig\w*|anzeig\w*|show|display)\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(wish, @"protokoll|verlauf|\blog|history", RegexOptions.IgnoreCase) && all.Count > 0 && all.All(s => !s.Action.StartsWith("dialog.") && !s.Action.StartsWith("flow.log") && s.Action is not ("system.run" or "browser.launch")))
            yield return "Nothing shows the user a result. Add dialog.message with the variable that holds it.";
        foreach (var s in all.Where(s => !known.Contains(s.Id) && s.Action.StartsWith("ui.")))
            if (Regex.IsMatch(s.Params.GetValueOrDefault("element") ?? "", @"^[A-Za-z]{1,2}\d{1,4}$") && all.Any(x => x.Action == "excel.open")) yield return s.Action + ": " + s.Params["element"] + " is a cell of the Excel file, not an element on the screen. Use excel.write with cell " + s.Params["element"] + ".";
            else if (all.Any(x => x.Action == "browser.launch") && all.All(x => x.Action != "system.run" && !x.Action.StartsWith("window."))) yield return s.Action + " only works in windows of programs. On a web page use the browser actions, like browser.click, browser.fill or browser.wait.";
        var turning = all.Where(s => Host.Actions.Find(s.Action)?.Shape == Shape.Loop).SelectMany(s => All(s.Children)).Select(s => s.Id).ToHashSet();
        if (AtEnd.IsMatch(wish) && all.Find(s => s.Action == "dialog.message" && !known.Contains(s.Id) && turning.Contains(s.Id)) is not null && all.All(s => known.Contains(s.Id) || turning.Contains(s.Id) || s.Action != "dialog.message"))
            yield return "dialog.message stands inside the loop, so it appears for every single item. \"At the end\" means behind the loop: use place \"after\" with the number of the loop itself.";
        if (turning.Count > 0) foreach (var s in all.Where(s => (s.Action == "var.increase" || s.Action == "var.set" && Regex.IsMatch(s.Params.GetValueOrDefault("value") ?? "", "^%" + Regex.Escape((s.Params.GetValueOrDefault("name") ?? "").Trim('%', ' ')) + @"\s*\+\s*1%$", RegexOptions.IgnoreCase)) && !known.Contains(s.Id) && !turning.Contains(s.Id)))
            yield return s.Action + " for " + s.Params.GetValueOrDefault("name") + " stands outside the loop, so it counts only once. It belongs into the loop, right after the step that is counted.";
        if (!Regex.IsMatch(wish, @"\b(leer\w*|empty|blank)\b", RegexOptions.IgnoreCase) && all.Any(s => s.Action == "file.write" && !known.Contains(s.Id) && string.IsNullOrWhiteSpace(s.Params.GetValueOrDefault("text")) && s.Params.GetValueOrDefault("mode") == "append"))
            yield return "file.write has no text, so the file gets an empty line. Put what is to be written into text, with variables like %Count%.";
        if (Regex.IsMatch(wish, @"\b(beginn\w*|anfang(en|t)|start(s|ing)? with|begin(s|ning)? with)\b", RegexOptions.IgnoreCase) && all.Find(s => s.Action == "if.if" && !known.Contains(s.Id) && s.Params.GetValueOrDefault("op") is null or "eq" or "ne" && Regex.IsMatch(s.Params.GetValueOrDefault("left") ?? "", "CurrentItem")) is { } exact)
            yield return "if.if compares the whole name with \"" + exact.Params.GetValueOrDefault("right") + "\". For the beginning use op \"starts\"." + (Skips.IsMatch(wish) ? " To skip those, insert this if.if inside the loop before its first step, with loop.next as its only step." : "");
        if (all.Any(s => s.Action == "loop.foreach" && s.Children is { } c && c.FindIndex(x => x.Action == "loop.next" && !known.Contains(x.Id)) is >= 0))
            yield return "loop.next stands in the loop without a condition, so it skips every item. It belongs into an if.if that says which ones are skipped, before the first step of the loop.";
        // What a step in a loop returns is only about the last round.
        foreach (var x in all.Where(x => turning.Contains(x.Id) && x.Action is "file.copy" or "file.move")) foreach (var v in Sets(x).Take(1))
            if (all.Any(s => !known.Contains(s.Id) && !turning.Contains(s.Id) && s.Params.Values.Any(p => Regex.IsMatch(p, "%" + Regex.Escape(v) + @"\.Count\b", RegexOptions.IgnoreCase))))
                yield return "%" + v + ".Count% is only about the last file of the loop, not all of them. Count them: var.set with 0 before the loop, var.increase inside right after " + x.Action + ", and show that variable behind the loop.";
        foreach (var s in all.Where(s => s.Action is "dialog.input" or "dialog.folder" or "dialog.file" && !known.Contains(s.Id)))
            if (Sets(s).FirstOrDefault() is { } answer && !all.SelectMany(x => x.Params.Values).SelectMany(Uses).Contains(answer, StringComparer.OrdinalIgnoreCase)) yield return "The user is asked for %" + answer + "%, but no step uses it. Put it into the step it is meant for.";
        // A variable that is only filled further down has no value the first time.
        var from = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        // Sorting or extending a list needs one that is there.
        static bool Fills(Step s, string v) => s.Action.StartsWith("var.") || !(Host.Actions.Find(s.Action)?.Params ?? []).Any(p => p.Type == "variable" && s.Params.GetValueOrDefault(p.Name)?.Trim('%', ' ').Equals(v, StringComparison.OrdinalIgnoreCase) == true);
        for (var i = 0; i < all.Count; i++) foreach (var v in Sets(all[i])) if (Fills(all[i], v)) from.TryAdd(v, i);
        foreach (var v in set) from.Remove(v);
        for (var i = 0; i < all.Count; i++)
            if (!known.Contains(all[i].Id)) foreach (var v in Sets(all[i])) if (!Fills(all[i], v) && from.TryGetValue(v, out var at) && at > i) yield return all[i].Action + " uses %" + v + "%, but it only gets its value in a later step, " + all[at].Action + ".";
        for (var i = 0; i < all.Count; i++)
            if (!known.Contains(all[i].Id))
                foreach (var v in all[i].Params.Where(p => Host.Actions.Find(all[i].Action)?.Params.Find(q => q.Name == p.Key)?.Type != "variable").SelectMany(p => Uses(p.Value)).Distinct(StringComparer.OrdinalIgnoreCase))
                    if (from.TryGetValue(v, out var at) && at >= i) yield return all[i].Action + " uses %" + v + "%, but it only gets its value " + (at == i ? "in this same step. Set a start value with var.set before the loop." : "in a later step, " + all[at].Action + ".");
    }
    static IEnumerable<string> Sets(Step s) => Host.Actions.Find(s.Action) is not { } d ? [] : d.Outputs.Select(o => s.Outputs?.GetValueOrDefault(o.Name) ?? o.Name).Concat(d.Params.Where(p => p.Type == "variable").Select(p => s.Params.GetValueOrDefault(p.Name, ""))).Select(n => n.Trim('%', ' ')).Where(n => n.Length > 0);
    static IEnumerable<string> Uses(string value) => Regex.Matches(value.Replace("%%", ""), "%([^%]+)%").SelectMany(m => Regex.Matches(Regex.Replace(m.Groups[1].Value, @"'[^']*'|""[^""]*""", "''"), @"(?<![\w.])[\p{L}_]\w*(?!\w|\s*\()").Select(x => x.Value));

    /// <summary>The best actions of every part, taken in turns, so a long wish does not crowd out its last part.</summary>
    public static List<ActionDef> Pick(string wish, IReadOnlyList<string> plan, string flow = "")
    {
        var r = new List<ActionDef>();
        // Models like to end a flow with an error called "Done".
        var fails = Regex.IsMatch(wish, @"fehler|abbr[eu]ch|abbrich|scheiter|error|fail|abort|throw", RegexOptions.IgnoreCase);
        // "Write the last line" sounds like a sheet to the search, but a text file is no workbook.
        var sheet = !Regex.IsMatch(wish + flow, @"\.(txt|csv|log|md|json)\b", RegexOptions.IgnoreCase) || flow.Contains("excel.") || Regex.IsMatch(wish, @"excel|\.xls|tabelle|arbeitsmappe|\bzellen?\b|blatt|sheet|\bcells?\b|workbook", RegexOptions.IgnoreCase);
        var shell = sheet || flow.Contains("cmd.") || Regex.IsMatch(wish, @"\bcmd\b|konsole|console|befehl|command|eingabeaufforderung|terminal|prompt|shell|sitzung|session", RegexOptions.IgnoreCase);
        void Add(ActionDef? a) { if (a is not null && (fails || !a.Id.EndsWith(".throw")) && (sheet || a.Group != "excel") && (shell || a.Group != "cmd") && !Hidden.Contains(a.Shape) && r.Count < MostActions && !r.Contains(a)) r.Add(a); }
        foreach (var id in Basics.Concat(ByPath(wish)).Concat(Regex.IsMatch(wish, @"textdatei|text ?file|\.(txt|log|md)\b", RegexOptions.IgnoreCase) ? ["file.write", "file.read"] : [])) Add(Host.Actions.Find(id));
        // Nobody gets SAP steps who did not ask for SAP.
        var sap = Registry.AboutSap(wish) || flow.Contains("sap.") || flow.Contains("fiori.");
        if (sap && Regex.IsMatch(wish, @"\bcsv\b", RegexOptions.IgnoreCase)) Add(Host.Actions.Find("file.writeCsv"));
        if (sap && Regex.IsMatch(wish, "excel", RegexOptions.IgnoreCase)) foreach (var id in (string[])["excel.open", "excel.read", "excel.write", "excel.save", "excel.close"]) Add(Host.Actions.Find(id));
        var parts = plan.Select(p => Host.Actions.Search(p, 5, sap)).Append(Host.Actions.Search(wish, 8, sap)).ToList();
        for (var i = 0; i < 8; i++) foreach (var l in parts) if (i < l.Count) Partners(l[i]);
        return r;
        // Excel without open and save, or a browser that was never started, would leave a hole.
        void Partners(ActionDef a)
        {
            Add(a);
            foreach (var id in a.Group switch { "excel" => (string[])["excel.open", "excel.save", "excel.close"], "browser" => ["browser.launch", "browser.fill", "browser.click", "browser.wait"], "json" => ["json.parse"], "sap" => ["sap.login", "sap.start", "sap.fill", "sap.key"], "fiori" => ["fiori.login", "fiori.app", "fiori.fill", "fiori.press"], _ => [] }) Add(Host.Actions.Find(id));
        }
    }

    /// <summary>A made up system or address must never end up in a flow for SAP: what the wish does not name stays empty and is said.</summary>
    /// <param name="was">the flow before the change; what stood there stays</param>
    public static AiAnswer Ungiven(AiAnswer a, string wish, Flow? was, IReadOnlyList<UiElement> elements)
    {
        var old = was?.Subflows.SelectMany(x => All(x.Steps)).ToLookup(s => s.Id);
        List<string> notes = [], fields = [];
        bool Stood(Step s, string name) => s.Params.GetValueOrDefault(name) is var v && old?[s.Id].Any(o => o.Params.GetValueOrDefault(name) == v) == true;
        // Waiting for a text nobody has seen ends in an error, and the other steps wait by themselves.
        void Waits(List<Step>? l)
        {
            l?.RemoveAll(s => s.Action == "fiori.wait" && s.Params.GetValueOrDefault("text") is { Length: > 0 } t && !t.Contains('%') && !wish.Contains(t, StringComparison.OrdinalIgnoreCase) && !Stood(s, "text"));
            foreach (var s in l ?? []) Waits(s.Children);
        }
        Waits(a.Steps); foreach (var f in a.Edited?.Subflows ?? []) Waits(f.Steps);
        foreach (var s in All(a.Steps).Concat(a.Edited?.Subflows.SelectMany(x => All(x.Steps)) ?? []).Where(s => Registry.IsSap(s.Action)))
        {
            var open = new List<Text2>();
            foreach (var p in Host.Actions.Find(s.Action)?.Params ?? [])
            {
                if (s.Params.GetValueOrDefault(p.Name) is not { Length: > 0 } v || Stood(s, p.Name)) continue;
                // Without an element it takes the only table there is.
                if (s.Action == "fiori.table" && p.Name == "element" && v.IndexOfAny(['%', '#', '.', '[']) < 0 && !elements.Any(e => e.Name.Equals(v, StringComparison.OrdinalIgnoreCase))) { s.Params.Remove(p.Name); continue; }
                if (p.Type == "element" && s.Action.StartsWith("sap.") && !v.Contains('%') && !SapRef.IsId(v) && !elements.Any(e => e.Name.Equals(v, StringComparison.OrdinalIgnoreCase))) fields.Add(L.T("„" + v + "“", "\"" + v + "\""));
                if (!s.Action.EndsWith(".login") || p.Name is not ("system" or "url" or "credential" or "client" or "language")) continue;
                // "SAP" is in every such wish and names nothing.
                var named = Regex.IsMatch(wish, @"(?<!\w)" + Regex.Escape(v) + @"(?!\w)", p.Name is "client" or "language" ? RegexOptions.None : RegexOptions.IgnoreCase) && !Regex.IsMatch(v, @"^(sap|fiori|launchpad|[\s-]|gui|logon)+$", RegexOptions.IgnoreCase);
                if (named || v.Contains('%') && !Regex.IsMatch(v, "^%(SAP|Browser)%$")) continue;
                s.Params.Remove(p.Name);
                if (p.Name is not ("client" or "language")) open.Add(p.Label);
            }
            if (open.Count > 0) notes.Add(L.T(Host.Actions.Find(s.Action)!.Name.De + ": Bitte noch eintragen: " + string.Join(", ", open.Select(x => x.De)) + ".", Host.Actions.Find(s.Action)!.Name.En + ": please fill in: " + string.Join(", ", open.Select(x => x.En)) + "."));
        }
        if (fields.Count > 0) notes.Add(L.T("Noch in SAP zu zeigen: " + string.Join(", ", fields.Distinct()) + ". Klick am Schritt auf das Fadenkreuz.", "Still to be picked in SAP: " + string.Join(", ", fields.Distinct()) + ". Click the crosshair at the step."));
        return notes.Count == 0 ? a : a with { Notes = [.. a.Notes, .. notes.Distinct()] };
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
    /// <summary>The first line of CSV files that the wish or the flow names, as far as they are on a drive of this computer.</summary>
    internal static IEnumerable<(string File, List<string> Columns)> Columns(string wish, Flow? flow)
    {
        var named = Paths_.Matches(wish).Select(m => Tidy(m.Value)).Concat(flow?.Subflows.SelectMany(s => All(s.Steps)).Where(s => s.Action == "file.readCsv").Select(s => s.Params.GetValueOrDefault("file") ?? "") ?? []);
        foreach (var f in named.Where(f => f.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) && !f.Contains('%')).Distinct(StringComparer.OrdinalIgnoreCase).Take(3))
        {
            string? line = null;
            try
            {
                if (Path.IsPathFullyQualified(f) && !f.StartsWith(@"\\") && new DriveInfo(f[..1]).DriveType != DriveType.Network && File.Exists(f))
                {
                    using var r = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                    var b = new char[2000]; line = new string(b, 0, r.Read(b, 0, b.Length)).Split('\n')[0].Trim('\r', ' ');
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { /* without the names it still works, only less well */ }
            if (line is null || line.Length is 0 or 2000) continue;
            var cols = line.Split(new[] { ';', '\t', ',' }.MaxBy(c => line.Count(x => x == c))).Select(c => c.Trim(' ', '"')).ToList();
            if (cols.Count is > 1 and <= 30 && cols.All(c => c.Length is > 0 and <= 60 && !c.Contains('\''))) yield return (f, cols);
        }
    }

    static readonly Regex Paths_ = new(@"(?:\b[A-Za-z]:[\\/]|https?://)[^\s,;""]+");
    /// <summary>C:/a and C:\a are the same place.</summary>
    static bool Mentions(string values, string path) => values.Contains(path, StringComparison.OrdinalIgnoreCase) || values.Replace('/', '\\').Contains(path, StringComparison.OrdinalIgnoreCase);
    static string Tidy(string path) => path.TrimEnd('.', ':', '!', '?', ')', '\\', '/') is var p && p.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? p : p.Replace('/', '\\');

    static async Task<AiAnswer> Repair(AiChat chat, string system, string user, Func<JsonObject> schema, Func<string, (AiAnswer, List<string>)> read, int rounds, Action<string> stage, CancellationToken ct, string remark = "")
    {
        var turns = new List<AiTurn> { new("user", user) }; var last = "";
        AiAnswer? best = null; var least = int.MaxValue;
        for (var i = 0; ; i++)
        {
            var text = await chat(system, turns, schema(), ct);
            AiAnswer? a = null; List<string> wrong;
            try { (a, wrong) = read(text); }
            catch (FlowException) when (i < rounds || best is not null) { wrong = ["The answer was not complete JSON. Write it again, shorter."]; }
            if (a is not null && wrong.Count < least) { best = a; least = wrong.Count; }
            if (wrong.Count == 0) return best!;
            if (i >= rounds) return best!.Notes.Count > 0 ? best! : best with { Notes = [L.T("Ganz sicher ist sich der Assistent hier nicht. Geh die markierten Schritte vor dem Start genau durch.", "The assistant is not quite sure about this one. Go through the marked steps carefully before you run it.")] };
            stage("repair");
            // Only the last attempt stays, a small context has no room for a history.
            turns = [turns[0], new("assistant", text), new("user", "The program found these mistakes:\n" + string.Join("\n", wrong.Distinct().Take(10).Select(w => "- " + w)) + "\n" + remark.TrimStart() + (remark.Length > 0 ? " " : "") + "Write the whole corrected JSON again. " + (text == last ? "Your last two answers were the same and both wrong, so do it in another way." : "Change nothing else."))]; last = text;
        }
    }

    sealed record RawVar(string Name, string? Default);
    sealed record Raw(string? Text, List<RawVar>? Variables, List<FlatStep>? Steps);
    sealed record RawNest(string? Text, List<NestStep>? Steps);

    /// <summary>A model can be wrong about anything, so only known actions, parameters and values pass. Wrong lists everything that is still open.</summary>
    /// <param name="known">variables that exist in the flow the steps go into</param>
    public static (AiAnswer Answer, List<string> Wrong) Read(string json, IReadOnlyList<UiElement> elements, IReadOnlyList<string> known, bool nested = false, string wish = "")
    {
        Raw raw;
        try { raw = nested ? JsonSerializer.Deserialize<RawNest>(json, Paths.Json) is { } n ? new(n.Text, null, [.. Flat(n.Steps)]) : throw new JsonException() : JsonSerializer.Deserialize<Raw>(json, Paths.Json) ?? throw new JsonException(); }
        catch (JsonException e) { throw new FlowException(L.T("Die Antwort des Modells war nicht lesbar. Bitte noch einmal versuchen.", "The model's answer was not readable. Please try again."), e); }
        var flaws = new List<Flaw>();
        var given = raw.Steps ?? [];
        if (nested) Clean(given);
        var steps = FlatFlow.Build(Host.Actions, given, flaws, true);
        if (nested) Settle(wish, steps, [], known);
        var vars = (raw.Variables ?? []).Where(v => !string.IsNullOrWhiteSpace(v.Name)).Select(v => new FlowVar { Name = v.Name.Trim('%', ' '), Default = v.Default ?? "" }).ToList();
        var flow = new Flow { Name = "x", Variables = [.. vars, .. known.Select(k => new FlowVar { Name = k })], Subflows = [new() { Name = "Main", Steps = steps }] };
        flaws.AddRange(FlatFlow.Check(Host.Actions, flow, elements).Where(x => x.Level == "error").Select(x => x.Flaw));
        string Name(Flaw f) => Host.Actions.Find(f.Action) is { } a ? L.T(a.Name.De, a.Name.En) + (f.Param is null ? "" : " (" + (a.Params.Find(p => p.Name == f.Param) is { } p ? L.T(p.Label.De, p.Label.En) : f.Param) + ")") : f.Action;
        return (new(raw.Text ?? "", vars, steps, [.. flaws.Select(f => Name(f) + ": " + f.Message)], All(steps).Any(s => Host.Actions.Find(s.Action)!.Risky)), [.. flaws.Select(f => (nested ? "" : "#" + f.Step + " ") + f.Action + (f.Param is null ? "" : ", " + f.Param + (f.Step > 0 && f.Step <= given.Count && given[f.Step - 1].Params?.GetValueOrDefault(f.Param) is { } v ? " = " + JsonSerializer.Serialize(v, Json) : "")) + ": " + f.Message + Source(f.Message, All(steps)))]);
    }

    /// <summary>Which action would fill the variable, when only one can.</summary>
    static string Source(string message, IEnumerable<Step> steps) => Regex.Match(message, "[„\"](\\w+)[“\"] (wird nirgends gesetzt|is never set)") is { Success: true } m && Host.Actions.Actions.Values.Where(a => a.Outputs.Any(o => o.Name == m.Groups[1].Value)).Take(2).ToList() is [var one] ? " Only " + one.Id + " creates it." : message.Contains("wird nirgends gesetzt") || message.Contains("is never set") ? " The steps create: " + string.Join(", ", steps.SelectMany(Sets).Distinct(StringComparer.OrdinalIgnoreCase).Take(25)) + "." : "";

    /// <summary>Percent signs in the wrong place, and the like.</summary>
    static void Mend(FlatStep s)
    {
        foreach (var k in s.Params?.Keys.ToList() ?? [])
        {
            var v = s.Params![k] ?? "";
            v = Regex.Replace(v, @"%([^%]*)%", m => Regex.Replace(Regex.Replace(m.Value, @"\bdate\.now\(\)", "now()"), @"\btext\.(?:fromDate|format)\(", "format(")); // actions used as functions
            v = Regex.Replace(v, @"%(\w+)%((?:\.\w+|\[[^\]%]+\])+)%", "%$1$2%"); // %Item%.Name%
            v = Regex.Replace(v, @"%(\w+)%\.(Name|NameWithoutExtension|Extension|Size|Directory|LastModified|Count)\b", "%$1.$2%");
            v = Regex.Replace(v, @"^%(\.\w+)%$", "$1");                            // %.jpg%
            v = Regex.Replace(v, @"%(\w+)%?\.(?:fromDate|format|ToString)\(['""]?([^'"")%]+)['""]?\)%?", "%format($1, '$2')%"); // %Now.format(yyyy-MM-dd)%
            v = Regex.Replace(v, @"^%(\w+)% ([-+*/]) (\d+)%$", "%$1 $2 $3%");       // %Count% + 1%
            v = Regex.Replace(v, @"^%[^%]+$", "$0%");                               // %Item
            if (v.Count(c => c == '%') % 2 == 1) v = Regex.Replace(v, @"%\w+(\.\w+)*$", "$0%"); // %Date%_%Item.Name
            // Still one too many or too few: columns say themselves where they begin and end.
            if (!s.Action.StartsWith("script.") && v.Count(c => c == '%') % 2 == 1 && Regex.IsMatch(v, @"\w\['[^']+'\]")) v = Regex.Replace(Regex.Replace(Regex.Replace(v, @"(?<=\d ?)%(?!\w*\[)", "\0"), "%(?!%)|(?<=%)%", ""), @"[\p{L}_]\w*\['[^']+'\]", "%$0%").Replace("\0", "%%");
            v = Regex.Replace(v, @"^[:>=~]+ ?(\d+)$", "$1");                       // :1, >10
            // %A% + %B% would be put together as text, a calculation is meant.
            if (k is "value" or "left" or "right" && s.Action is "var.set" or "if.if" or "loop.while" && Regex.IsMatch(v, @"^(%[^%]+%|\d+(\.\d+)?)( [-+*/] (%[^%]+%|\d+(\.\d+)?))+$") && v.Contains('%')) v = "%" + v.Replace("%", "") + "%";
            // A line break written as two signs. In a path the same signs begin a name.
            if (k is "text" or "value" or "line" && s.Action is "file.write" or "var.set" or "dialog.message" or "flow.log" or "text.append" && !Regex.IsMatch(v, @"[A-Za-z]:\\|\\\\")) v = Regex.Replace(v, @"\\r?\\?n(?=$|[%\s\d\-]|\p{Lu})", "\n");
            // An empty text instead of leaving the parameter out.
            if (v.Length == 0 && Host.Actions.Find(s.Action)?.Params.Find(p => p.Name == k) is { Required: true, Default.Length: > 0 }) s.Params.Remove(k); else s.Params[k] = v;
        }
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
            Mend(s);
        }
        // A renamed or moved file is no longer where it was, but the steps after it still ask for it there.
        for (var i = 0; i < l.Count; i++)
        {
            var (from, result) = l[i].Action switch { "file.rename" => ("files", "RenamedFiles"), "file.move" => ("source", "MovedFiles"), _ => ("", "") };
            if (from.Length == 0 || l[i].Params?.GetValueOrDefault(from) is not { } old || !Regex.IsMatch(old, @"^%\w+%$")) continue;
            var now = l[i].Outputs?.GetValueOrDefault(result)?.Trim('%', ' ') is { Length: > 0 } own ? own : result;
            for (var j = i + 1; j < l.Count && l[j].Depth >= l[i].Depth && Host.Actions.Find(l[j].Action)?.Shape is not (Shape.Else or Shape.ElseIf); j++)
            {
                foreach (var p in Host.Actions.Find(l[j].Action)?.Params.Where(p => p.Type == "file") ?? [])
                    if (l[j].Params?.GetValueOrDefault(p.Name) == old) l[j].Params![p.Name] = l[j].Action.StartsWith("file.") && p.Name is "files" or "source" ? "%" + now + "%" : "%" + now + "[0]%";
                // Filled anew: from here on the name means something else.
                if (Host.Actions.Find(l[j].Action)?.Outputs.Any(o => (l[j].Outputs?.GetValueOrDefault(o.Name)?.Trim('%', ' ') ?? o.Name).Equals(old.Trim('%'), StringComparison.OrdinalIgnoreCase)) == true) break;
            }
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
