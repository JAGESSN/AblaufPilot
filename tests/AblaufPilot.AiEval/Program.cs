using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

// Measures how well a local model builds flows.
//   dotnet run --project tests/AblaufPilot.AiEval -- gemma4:e2b small|wide|edit|editwide [out.json] [filter]   edit: changes to flows that exist
//   dotnet run --project tests/AblaufPilot.AiEval -- openrouter=vendor/model wide   any provider, with the key stored in ABLAUFPILOT_HOME; own=http://localhost:11434/v1=model for an own address
//   dotnet run --project tests/AblaufPilot.AiEval -- pick "wish" "step; step"   shows which actions would be offered
//   dotnet run --project tests/AblaufPilot.AiEval -- gemma4:e2b questions [out.json]   asks about the manual; "search -" shows only what is looked up
// valid: the flow passes every check. right: valid, and it contains the needed actions and values.
if (args is ["pick", var pickWish, var pickPlan]) { Console.WriteLine(string.Join(" ", AiFlow.Pick(pickWish, pickPlan.Split("; ")).Select(a => a.Id))); return; }
if (args.Length < 2) { Console.WriteLine("model small|wide [out.json] [filter]"); return; }
var (model, way) = (args[0], args[1]);
var http = new HttpClient { Timeout = TimeSpan.FromMinutes(12) };
var calls = 0; var tokensIn = 0; var show = args.Contains("-v");
var online = new AiOpenAi(); var target = model.Split('=');
var service = target.Length == 3 ? AiProvider.Own(target[1]) : target.Length == 2 ? AiProvider.Find(target[0]) : null;
async Task<string> Ask(string system, IReadOnlyList<AiTurn> turns, JsonObject schema, CancellationToken ct)
{
    calls++;
    if (service is not null)
    {
        var said = await online.Ask(service, AiKeys.Get(service.Id, service.Url), target[^1], system, turns, schema, ct);
        if (show) Console.WriteLine("--- " + said);
        return said;
    }
    var r = await http.PostAsJsonAsync("http://localhost:11434/api/chat", new
    {
        model, stream = false, format = schema, think = false, keep_alive = "10m",
        options = new { num_ctx = way == "edit" ? AiFlow.Room(system, turns) : way is "wide" or "editwide" ? 32768 : 8192, temperature = 0.2, num_predict = 4000, seed = 7 },
        messages = turns.Select(t => new { role = t.Role, content = t.Text }).Prepend(new { role = "system", content = system }),
    }, ct);
    var t = await r.Content.ReadAsStringAsync(ct);
    if (!r.IsSuccessStatusCode) throw new Exception(t);
    var j = JsonNode.Parse(t)!;
    tokensIn = Math.Max(tokensIn, j["prompt_eval_count"]?.GetValue<int>() ?? 0);
    var c = j["message"]!["content"]!.GetValue<string>();
    if (show) Console.WriteLine("--- in " + j["prompt_eval_count"] + " out " + j["eval_count"] + " " + j["done_reason"] + "\n" + (calls > 1 && turns.Count > 1 ? turns[^1].Text + "\n>>> " : "") + c);
    return c;
}

if (way == "questions" || model == "search") { await Questions.Run(Ask, model, args.Length > 2 && args[2].EndsWith(".json") ? args[2] : null, show, args.Contains("fresh")); return; }
L.Lang = "de";
if (way is "edit" or "editwide") { await Edits.Run(model, way == "editwide", args.Length > 3 ? args[3] : "", show, Ask, () => calls); return; }
var results = new JsonArray();
int valid = 0, right = 0, n = 0; var time = new List<double>();
var filter = args.Length > 3 ? args[3] : "";
foreach (var (task, i) in Tasks.All.Select((t, i) => (t, i + 1)).Where(x => filter.Length == 0 || filter.Split(',').Contains(x.Item2.ToString())))
{
    n++; calls = 0; tokensIn = 0;
    var w = Stopwatch.StartNew();
    AiAnswer? a = null; var problem = "";
    try
    {
        a = way == "small" ? await AiFlow.Small(Ask, task.Wish, "", [], [], _ => { }, default) : await AiFlow.Wide(Ask, task.Wish, [], [], _ => { }, default);
    }
    catch (Exception e) { problem = e.Message; }
    var flat = a is null ? [] : FlatFlow.Flatten(a.Steps);
    var missing = task.Needs.Where(alt => !alt.Split('|').Any(id => flat.Any(s => id.EndsWith('*') ? s.Action.StartsWith(id[..^1]) : s.Action == id))).ToList();
    var text = string.Join("\n", flat.SelectMany(s => s.Params?.Values ?? Enumerable.Empty<string>()));
    // A path that stands once at the top, in a variable of the flow, counts as well.
    text += string.Concat((a?.Variables ?? []).Select(v => "\n" + v.Default));
    // A renamed result counts under its first name too.
    foreach (var (from, to) in flat.SelectMany(s => s.Outputs ?? [])) if (text.Contains(to.Trim('%', ' '), StringComparison.OrdinalIgnoreCase)) text += "\n" + from;
    missing.AddRange(task.Values.Where(v => !v.Split('|').Any(x => text.Contains(x, StringComparison.OrdinalIgnoreCase))));
    // A step that has to sit inside a loop or condition does not count when it lies next to it.
    if (task.Inside is { } inside && !AiFlow.All(a?.Steps).Any(s => s.Children is { Count: > 0 } c && AiFlow.All(c).Any(x => inside.Split('|').Contains(x.Action)))) missing.Add("inside: " + inside);
    // Nothing missing is not enough: steps nobody asked for and steps that cannot do what they are there for count as wrong too.
    foreach (var twice in AiFlow.All(a?.Steps).Select(s => s.Children).Append(a?.Steps).OfType<List<Step>>().SelectMany(l => l.Where(s => s.Children is null && !s.Action.StartsWith("keys.") && !s.Action.StartsWith("flow.")).GroupBy(s => s.Action + JsonSerializer.Serialize(s.Params)).Where(g => g.Count() > 1))) missing.Add("twice: " + twice.First().Action);
    if (task.Needs.Length == 1) missing.AddRange(flat.Where(s => s.Action is "dialog.message" or "flow.wait" || s.Action.StartsWith("script.") || s.Action.EndsWith(".copy")).Where(s => !task.Needs[0].Split('|').Contains(s.Action)).Select(s => "invented: " + s.Action));
    foreach (var s in flat)
    {
        string Of(string p) => s.Params?.GetValueOrDefault(p) ?? "";
        if (s.Action == "date.subtract" && !(Of("from").Contains("CurrentDateTime") && Of("minus").Contains("LastModified")) || s.Action == "file.rename" && Of("mode") == "replace" && Of("with").Length == 0
            || s.Action == "folder.create" && Of("folder").EndsWith("\\" + Of("name")) || s.Action.EndsWith(".copy") && Of("source") == Of("target")
            || s.Depth == 0 && (s.Params ?? []).Values.Any(v => v.Contains("%CurrentItem"))) missing.Add("useless: " + s.Action);
    }
    var ok = a is { Notes.Count: 0 } && flat.Count > 0;
    if (ok) valid++;
    if (ok && missing.Count == 0) right++;
    time.Add(w.Elapsed.TotalSeconds);
    Console.WriteLine($"{i,2} {(ok ? "valid" : "-----")} {(ok && missing.Count == 0 ? "right" : "-----")} {w.Elapsed.TotalSeconds,6:0.0}s calls {calls} in {tokensIn} | {task.Wish[..Math.Min(60, task.Wish.Length)]}" + (missing.Count > 0 ? " | missing: " + string.Join(", ", missing) : "") + (a?.Notes.Count > 0 ? " | " + string.Join("; ", a.Notes.Take(3)) : "") + problem);
    if (show) foreach (var s in flat) Console.WriteLine("     " + new string(' ', s.Depth * 2) + s.Action + " " + string.Join(", ", (s.Params ?? []).Select(p => p.Key + "=" + p.Value)) + (s.Outputs is { } o ? " -> " + string.Join(", ", o) : ""));
    results.Add(JsonSerializer.SerializeToNode(new { i, task.Wish, ok, right = ok && missing.Count == 0, seconds = w.Elapsed.TotalSeconds, calls, tokensIn, missing, notes = a?.Notes, problem, steps = flat }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
}
time.Sort();
var sum = $"{model} {way}: valid {valid}/{n}, right {right}/{n}, median {time[time.Count / 2]:0} s, slowest {time[^1]:0} s";
Console.WriteLine(sum);
if (args.Length > 2 && args[2].EndsWith(".json")) File.WriteAllText(args[2], new JsonObject { ["summary"] = sum, ["tasks"] = results }.ToJsonString(new() { WriteIndented = true }));

/// <param name="Needs">every entry must occur, | separates alternatives, * stands for the rest of a name</param>
/// <param name="Values">texts that must occur in some parameter</param>
/// <param name="Inside">one of these actions must lie inside a block</param>
record EvalTask(string Wish, string[] Needs, string[] Values, string? Inside = null);

static class Tasks
{
    public static readonly EvalTask[] All =
    [
        // easy
        new("Zeig mir eine Meldung mit dem Text Hallo Welt", ["dialog.message"], ["Hallo Welt"]),
        new("Create a folder named Backup in C:\\Data", ["folder.create"], ["Backup", "C:\\Data"]),
        new("Kopiere die Datei C:\\Daten\\liste.txt nach D:\\Sicherung", ["file.copy"], ["C:\\Daten\\liste.txt", "D:\\Sicherung"]),
        new("Wait 10 seconds and then lock nothing, just write Done to the log", ["flow.wait", "flow.log"], ["10", "Done"]),
        new("Öffne den Browser mit der Seite https://example.com", ["browser.launch"], ["https://example.com"]),
        new("Start the calculator calc.exe", ["system.run"], ["calc"]),
        new("Mach einen Screenshot vom ganzen Bildschirm und speichere ihn als C:\\Bilder\\schirm.png", ["workstation.screenshot"], ["C:\\Bilder\\schirm.png"]),
        new("Zip the folder C:\\Projects\\site into C:\\Backup\\site.zip", ["zip.create"], ["C:\\Projects\\site", "C:\\Backup\\site.zip"]),
        new("Entpacke C:\\Downloads\\paket.zip nach C:\\Paket", ["zip.extract"], ["C:\\Downloads\\paket.zip", "C:\\Paket"]),
        new("Merge the files C:\\a.pdf and C:\\b.pdf into C:\\all.pdf", ["pdf.merge"], ["C:\\a.pdf", "C:\\b.pdf", "C:\\all.pdf"]),
        // middle
        new("Benenne alle PDF-Dateien in C:\\Scans so um, dass das heutige Datum vorne steht", ["folder.files|file.rename", "file.rename"], ["C:\\Scans"]),
        new("Read the text file C:\\notes.txt, replace every TODO with DONE and save it again", ["file.read", "text.replace", "file.write"], ["C:\\notes.txt", "TODO", "DONE"]),
        new("Frag den Benutzer nach einem Ordner und zeig an, wie viele Dateien darin sind", ["dialog.folder", "folder.files", "dialog.message"], ["Files", "Count|len"]),
        new("Read cell B2 from C:\\report.xlsx and show it in a message", ["excel.open", "excel.read", "dialog.message"], ["C:\\report.xlsx", "B2", "%ExcelData%|%Excel.B2%|ExcelData["]),
        new("Lies die CSV-Datei C:\\kunden.csv und schreibe sie nach Excel in C:\\kunden.xlsx", ["file.readCsv", "excel.open", "excel.write|excel.append", "excel.save|excel.close"], ["C:\\kunden.csv", "C:\\kunden.xlsx"]),
        new("Download https://example.com/data.json, take the field price and write it to the log", ["http.request|http.download", "json.parse", "flow.log|file.write"], ["https://example.com/data.json", "price"]),
        new("Wenn die Datei C:\\Eingang\\neu.txt existiert, verschiebe sie nach C:\\Archiv, sonst zeig eine Meldung", ["file.if|if.if", "file.move", "dialog.message"], ["C:\\Eingang\\neu.txt", "C:\\Archiv"], "file.move"),
        new("Count from 1 to 5 and write every number to the log", ["loop.count|loop.while", "flow.log"], ["5|6"], "flow.log"),
        new("Zieh den Text aus C:\\vertrag.pdf und speichere ihn in C:\\vertrag.txt", ["pdf.text", "file.write"], ["C:\\vertrag.pdf", "C:\\vertrag.txt", "ExtractedPDFText"]),
        new("Open notepad, type Hello there and save with Ctrl+S", ["system.run", "ui.setText|keys.send", "keys.send"], ["notepad", "Hello there"]),
        // hard
        new("Geh alle Excel-Dateien in C:\\Filialen durch, lies jeweils Zelle D10 und addiere die Werte. Zeig am Ende die Summe an.", ["folder.files", "loop.foreach", "excel.open", "excel.read", "var.increase|var.set", "dialog.message"], ["C:\\Filialen", "D10"], "excel.read"),
        new("For every row in C:\\orders.xlsx where the column Total is greater than 500, append the column Customer to C:\\big.txt", ["excel.open", "excel.read", "loop.foreach|table.filter", "if.if|table.filter", "file.write"], ["C:\\orders.xlsx", "Total", "500", "Customer", "C:\\big.txt"], "file.write"),
        new("Lösche in C:\\Temp\\Logs alle Dateien, die älter als 30 Tage sind", ["folder.files", "loop.foreach", "if.if", "file.delete", "date.*"], ["C:\\Temp\\Logs", "30"], "file.delete"),
        new("Read all PDFs in C:\\Invoices, find the IBAN in each one and append file name and IBAN to C:\\iban.csv", ["folder.files", "loop.foreach", "pdf.text", "text.entities|text.parse", "file.write|file.writeCsv"], ["C:\\Invoices", "C:\\iban.csv"], "pdf.text"),
        new("Öffne https://example.com/login, trag den Benutzernamen max ein, klick auf Anmelden und warte, bis Willkommen erscheint", ["browser.launch", "browser.fill", "browser.click", "browser.wait"], ["https://example.com/login", "max", "Willkommen"]),
        new("Ask the user for a city, call https://example.com/weather?city= with it and show the field temperature of the answer", ["dialog.input", "http.request", "json.parse", "dialog.message"], ["https://example.com/weather?city=", "temperature"]),
        new("Prüfe alle 5 Sekunden, höchstens 20 Mal, ob C:\\Export\\fertig.txt da ist. Sobald ja, zeig eine Meldung und hör auf.", ["file.wait|loop.count|loop.while", "dialog.message"], ["C:\\Export\\fertig.txt"]),
        new("Take the lines of C:\\urls.txt, open each page in the browser and save it as PDF in C:\\Pages", ["file.read", "loop.foreach", "browser.launch|browser.goto|browser.newTab", "browser.pdf"], ["C:\\urls.txt", "C:\\Pages"], "browser.pdf"),
        new("Lies die Tabelle aus C:\\preise.pdf, sortiere sie nach der Spalte Preis und speichere sie als CSV unter C:\\preise.csv", ["pdf.tables", "table.sort", "file.writeCsv|table.toText"], ["C:\\preise.pdf", "Preis", "C:\\preise.csv"]),
        new("Sort the files in C:\\Inbox into subfolders: pictures (jpg, png) to C:\\Inbox\\Pictures, PDFs to C:\\Inbox\\Documents, leave the rest", ["folder.files", "file.move"], ["C:\\Inbox", "C:\\Inbox\\Pictures", "C:\\Inbox\\Documents", "png"]),

        // written after the assistant was tuned with the thirty above, to see whether it only learned those
        new("Leere den Ordner C:\\Temp\\Cache", ["folder.empty|folder.delete|file.delete"], ["C:\\Temp\\Cache"]),
        new("Put the text of the clipboard into the file C:\\clip.txt", ["clipboard.get", "file.write"], ["C:\\clip.txt", "ClipboardText"]),
        new("Beende das Programm excel.exe, falls es läuft", ["system.kill"], ["excel"]),
        new("Show the size of the file C:\\video.mp4 in a message", ["dialog.message"], ["C:\\video.mp4", "Size"]),
        new("Lies die Überschrift h1 von https://example.com und speichere sie in C:\\titel.txt", ["browser.launch|browser.goto", "browser.get|browser.details|browser.extract", "file.write"], ["https://example.com", "C:\\titel.txt"]),
        new("Make a list of all subfolders of C:\\Projects and save it as C:\\folders.txt", ["folder.folders", "file.write"], ["C:\\Projects", "C:\\folders.txt"]),
        new("Frag nach einer Zahl. Ist sie größer als 100, zeig Zu groß, sonst zeig In Ordnung.", ["dialog.input", "if.if", "dialog.message"], ["100", "Zu groß", "In Ordnung"], "dialog.message"),
        new("Print every PDF in C:\\ToPrint and move it to C:\\Printed afterwards", ["folder.files", "loop.foreach", "workstation.print", "file.move"], ["C:\\ToPrint", "C:\\Printed"], "workstation.print"),
        new("Erzeuge ein zufälliges Passwort mit 16 Zeichen und kopiere es in die Zwischenablage", ["text.random", "clipboard.set"], ["16", "RandomText"]),
        new("Open C:\\stock.xlsx, set cell C1 to Checked and make the first row bold", ["excel.open", "excel.write", "excel.format", "excel.save|excel.close"], ["C:\\stock.xlsx", "C1", "Checked"]),
        new("Verschiebe alle Dateien aus C:\\Eingang, die größer als 10 MB sind, nach C:\\Gross", ["folder.files", "loop.foreach", "if.if", "file.move"], ["C:\\Eingang", "C:\\Gross", "Size"], "file.move"),
        new("Split the text of C:\\names.txt at every comma and show the names one after the other", ["file.read", "text.split", "loop.foreach", "dialog.message|flow.log"], ["C:\\names.txt"], "dialog.message|flow.log"),
        new("Warte, bis die Datei C:\\Export\\bericht.pdf erscheint, und öffne sie dann", ["file.wait", "system.run"], ["C:\\Export\\bericht.pdf"], null),
        new("For each line of C:\\servers.txt ping the server and write the ones that do not answer to C:\\down.txt", ["file.read", "loop.foreach", "system.ping", "if.if", "file.write"], ["C:\\servers.txt", "C:\\down.txt", "PingResult"], "file.write"),
        new("Lies C:\\artikel.csv, behalte nur Zeilen mit Bestand unter 5 und schreibe sie nach C:\\nachbestellen.csv", ["file.readCsv", "table.filter|if.if", "file.writeCsv|file.write"], ["C:\\artikel.csv", "Bestand", "5", "C:\\nachbestellen.csv"]),
        // like people really write, added with the editing of flows
        new("Starte cmd und gib dort ollama run gemma4:e2b ein, dann zeig mir die Antwort auf Hallo Welt", ["script.cmd|cmd.*", "dialog.message"], ["ollama run gemma4:e2b", "Hallo Welt"]),
        new("ping google.de und zeig das ergebnis", ["system.ping|script.cmd", "dialog.message"], ["google.de"]),
        new("mach mir jeden pdf anhang aus downloads in einen ordner pdf", ["folder.files", "file.move|file.copy"], ["*.pdf"]),
        new("Räum meinen Desktop auf: Bilder in den Ordner Bilder, Dokumente in den Ordner Dokumente", ["folder.files", "file.move"], ["Bilder|MyPictures", "Dokumente|MyDocuments"]),
        new("Erinnere mich in 10 Minuten mit einer Meldung daran, Tee zu trinken", ["flow.wait", "dialog.message"], ["600|10 * 60", "Tee"]),
        new("run ipconfig and save the output to C:\\net.txt", ["script.cmd|script.powershell|cmd.*", "file.write|script.cmd"], ["ipconfig", "C:\\net.txt"]),
        new("Wie viel Speicher ist auf C: noch frei? Wenn weniger als 10 GB, warn mich", ["script.powershell|script.cmd", "if.if", "dialog.message"], ["10"]),
        new("Öffne Excel, schreib in A1 Name und in B1 Alter und speichere als C:\\neu.xlsx", ["excel.open", "excel.write|excel.append", "excel.save|excel.close"], ["C:\\neu.xlsx", "Name", "Alter"]),
        new("Send the text of C:\\msg.json with POST to https://example.com/hook and log the status code", ["file.read", "http.request", "flow.log"], ["C:\\msg.json", "https://example.com/hook", "POST", "StatusCode"]),
        new("Kopiere die Datei C:\\Daten\\namen.txt nach D:\\Ziel", ["file.copy"], ["C:\\Daten\\namen.txt", "D:\\Ziel"]),
        new("Lösche die Datei C:\\Temp\\alt.log", ["file.delete"], ["C:\\Temp\\alt.log"]),
        new("Verschiebe den Ordner C:\\Projekt nach D:\\Archiv", ["folder.move"], ["C:\\Projekt", "D:\\Archiv"]),
        new("Rename C:\\report.txt to final.txt", ["file.rename"], ["C:\\report.txt", "final"]),
    ];
}
