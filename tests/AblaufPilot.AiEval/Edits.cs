using System.Diagnostics;

/// <summary>Changes to flows that exist. A task counts as right when the change is there and every step that was not meant is untouched.</summary>
/// <param name="Mine">numbers of the steps the wish is about; all others must stay exactly as they are</param>
/// <param name="Good">looks at the steps afterwards</param>
sealed record EditTask(string Wish, FlatStep[] Flow, int[] Mine, Func<After, bool> Good, int[]? Selected = null);
sealed class After(List<FlatStep> now)
{
    public List<FlatStep> Now => now;
    public FlatStep? this[int nr] => now.Find(s => s.Id == "s" + nr);
    public int At(int nr) => now.FindIndex(s => s.Id == "s" + nr);
    public string P(int nr, string name) => this[nr]?.Params?.GetValueOrDefault(name) ?? "";
    public bool Gone(params int[] nr) => nr.All(n => this[n] is null);
    public IEnumerable<FlatStep> New => now.Where(s => s.Id![0] != 's' || !int.TryParse(s.Id[1..], out _));
    public bool Has(string action, string value = "") => New.Any(s => action.Split('|').Contains(s.Action) && string.Join("\n", s.Params?.Values ?? Enumerable.Empty<string>()).Contains(value, StringComparison.OrdinalIgnoreCase));
    /// <summary>The step that holds this one.</summary>
    public FlatStep? Over(FlatStep? s) => s is null ? null : now.Take(now.IndexOf(s)).LastOrDefault(x => x.Depth == s.Depth - 1);
    public FlatStep? NewOne(string action) => New.FirstOrDefault(s => action.Split('|').Contains(s.Action));
}

static class Edits
{
    static FlatStep S(int depth, string action, params (string, string)[] p) { var s = new FlatStep { Action = action, Depth = depth, Params = [] }; foreach (var (k, v) in p) s.Params[k] = v; return s; }
    static FlatStep[] Files => [S(0, "folder.files", ("folder", "C:\\Eingang"), ("filter", "*.pdf")), S(0, "loop.foreach", ("list", "%Files%")), S(1, "file.copy", ("source", "%CurrentItem%"), ("target", "D:\\Sicherung")), S(1, "flow.log", ("text", "%CurrentItem.Name%")), S(0, "dialog.message", ("text", "Fertig"))];
    static FlatStep[] Start => [S(0, "system.run", ("app", "cmd.exe")), S(0, "flow.wait", ("seconds", "2")), S(0, "keys.send", ("keys", "Hallo Welt")), S(0, "dialog.message", ("text", "Hallo"))];
    static FlatStep[] Excel => [S(0, "excel.open", ("mode", "open"), ("file", "C:\\umsatz.xlsx")), S(0, "excel.read", ("header", "true")), S(0, "loop.foreach", ("list", "%ExcelData%")), S(1, "if.if", ("left", "%CurrentItem['Betrag']%"), ("op", "gt"), ("right", "100")), S(2, "file.write", ("file", "C:\\gross.txt"), ("text", "%CurrentItem['Name']%"), ("mode", "append")), S(1, "if.else"), S(2, "flow.log", ("text", "%CurrentItem['Name']%")), S(0, "excel.close")];
    static FlatStep Ask(string text, string name) => new() { Action = "dialog.input", Params = new() { ["text"] = text }, Outputs = new() { ["UserInput"] = name } };
    static FlatStep[] Guest => [Ask("Wie ist dein Name?", "Name"), S(0, "dialog.message", ("text", "Hallo %Name%!")), Ask("Wie alt bist du?", "Alter")];
    static FlatStep[] Pdfs => [S(0, "folder.files", ("folder", "C:\\Eingang")), S(0, "loop.foreach", ("list", "%Files%")), S(1, "if.if", ("left", "%CurrentItem.Extension%"), ("op", "eq"), ("right", ".pdf")), S(2, "file.copy", ("source", "%CurrentItem%"), ("target", "D:\\Sicherung"))];
    static FlatStep[] Hello => [S(0, "dialog.message", ("text", "Hallo"))];

    public static readonly EditTask[] All =
    [
        new("Ändere den Text der Meldung in Alles erledigt", Files, [5], a => a.P(5, "text") == "Alles erledigt"),
        new("Entferne Schritt 4", Files, [4], a => a.Gone(4)),
        new("Statt cmd.exe soll notepad.exe gestartet werden", Start, [1], a => a.P(1, "app") == "notepad.exe"),
        new("Take the PDFs from C:\\Inbox instead", Files, [1], a => a.P(1, "folder") == "C:\\Inbox"),
        new("Verschiebe die Dateien, statt sie zu kopieren", Files, [3], a => a.Gone(3) && a.NewOne("file.move") is { } m && a.Over(m)?.Id == "s2" && m.Params!["source"] == "%CurrentItem%" && m.Params["target"] == "D:\\Sicherung"),
        new("Füge nach dem Starten des Programms eine Meldung mit dem Text Läuft ein", Start, [], a => a.NewOne("dialog.message") is { } m && a.Now.IndexOf(m) == 1 && a.Has("dialog.message", "Läuft")),
        new("Warte 5 statt 2 Sekunden", Start, [2], a => a.P(2, "seconds") == "5"),
        new("Pack Schritt 2 bis 4 in eine Schleife, die 3 Mal läuft", Start, [2, 3, 4], a => a.NewOne("loop.count") is { } l && l.Params?.GetValueOrDefault("to") == "3" && new[] { 2, 3, 4 }.All(n => a.Over(a[n]) == l) && a.At(1) == 0),
        new("Show the message only if the file C:\\ok.txt exists", Files, [5], a => a.NewOne("file.if|if.if") is { } i && a.Over(a[5]) == i && a.Has("file.if|if.if", "C:\\ok.txt")),
        new("Verschieb die Meldung an den Anfang", Files, [5], a => a.At(5) == 0),
        new("Der Grenzwert soll 500 sein", Excel, [4], a => a.P(4, "right") == "500" && a.P(4, "op") == "gt"),
        new("Entferne den Sonst-Zweig", Excel, [6, 7], a => a.Gone(6, 7)),
        new("Zeig am Ende noch eine Meldung mit dem Text Auswertung fertig", Excel, [], a => a.NewOne("dialog.message") is { Depth: 0 } m && a.Now.IndexOf(m) == a.Now.Count - 1 && a.Has("dialog.message", "Auswertung fertig")),
        new("Rename the variable Files to Pdfs", Files, [1, 2], a => a.P(2, "list") == "%Pdfs%" && a[1]?.Outputs?.GetValueOrDefault("Files") == "Pdfs"),
        new("Schalte Schritt 3 vorübergehend ab", Start, [3], a => a[3]?.Disabled == true),
        new("Wenn das Kopieren fehlschlägt, soll es 3 Mal wiederholt werden und dann weitergehen", Files, [3], a => a[3]?.OnError is { Mode: "continue", Retries: 3 }),
        new("Nimm die Schleife weg, aber lass die Schritte darin stehen", [S(0, "loop.count", ("from", "1"), ("to", "5")), S(1, "dialog.message", ("text", "Hallo")), S(1, "flow.wait", ("seconds", "1"))], [1, 2, 3], a => a.Gone(1) && a[2]?.Depth == 0 && a[3]?.Depth == 0 && a.Now.Count == 2),
        new("Lösche alles außer der Meldung", Start, [1, 2, 3], a => a.Gone(1, 2, 3) && a.Now.Count == 1),
        new("Schreib in der Schleife zusätzlich jeden Dateinamen in C:\\liste.txt", Files, [], a => a.NewOne("file.write") is { } w && a.Over(w)?.Id == "s2" && w.Params?.GetValueOrDefault("file") == "C:\\liste.txt" && w.Params["text"].Contains("CurrentItem") && w.Params.GetValueOrDefault("mode") == "append"),
        new("Mach die Meldung zu einer Warnung mit dem Titel Achtung", Files, [5], a => a.P(5, "icon") == "warning" && a.P(5, "title") == "Achtung"),
        new("Ändere das hier auf 10 Sekunden", Start, [2], a => a.P(2, "seconds") == "10", [2]),
        new("Frag vorher nach dem Namen und begrüße dann mit diesem Namen", Hello, [1], a => a.NewOne("dialog.input") is { } q && a.Now.IndexOf(q) == 0 && a.Now.Any(s => s.Action == "dialog.message" && s.Params!["text"].Contains('%'))),
        new("Kopier die Dateien nach E:\\Archiv und zeig am Ende an, wie viele es waren", Files, [3, 5], a => a.P(3, "target") == "E:\\Archiv" && a.Now.Any(s => s.Action == "dialog.message" && s.Depth == 0 && (s.Params!["text"].Contains("Files") || a.NewOne("var.increase") is not null))),
        new("Remove the wait and send the text Good morning instead of Hallo Welt", Start, [2, 3], a => a.Gone(2) && a.P(3, "keys") == "Good morning"),
        new("Nimm nur Dateien, die größer als 1 MB sind", Files, [1, 3, 4], a => a.NewOne("if.if") is { } i && a.Over(i)?.Id == "s2" && a.Over(a[3]) == i && string.Join(" ", i.Params!.Values).Contains("Size")),
        new("Speichere und schließe Excel schon vor der Schleife", Excel, [8], a => a.At(8) is >= 0 and var c && c < a.At(3) || a.NewOne("excel.close") is { } n && a.Now.IndexOf(n) < a.At(3) && a.Gone(8)),
        new("Lies alle Zeilen aus C:\\namen.txt und zeig jede in einer Meldung", Hello, [], a => a.Has("file.read", "C:\\namen.txt") && a.NewOne("loop.foreach") is { } l && a.New.Any(s => s.Action == "dialog.message" && a.Over(s) == l)),
        new("Setze das Datum von heute vor den Namen der kopierten Datei", Files, [3], a => a.New.Any(s => s.Action == "file.rename" && a.Over(s)?.Id == "s2" && (a.NewOne("text.fromDate") is not null || s.Params!["text"].Contains("format(")))),
        new("Statt der Meldung am Ende soll eine Zeile ins Protokoll: Kopieren beendet", Files, [5], a => a.Gone(5) && a.New.Any(s => s is { Action: "flow.log", Depth: 0 }) && a.Has("flow.log", "Kopieren beendet")),
        new("Swap the message and the key input", Start, [3, 4], a => a.At(4) >= 0 && a.At(4) < a.At(3) && a.At(1) == 0 && a.At(2) == 1),
        // new ones, written after the rules above were tuned
        new("Der Browser soll statt example.com die Seite https://heise.de öffnen", Web, [1], a => a.P(1, "url").TrimEnd('/') == "https://heise.de"),
        new("Trag beim Suchfeld Tastatur ein", Web, [2], a => a.P(2, "text") == "Tastatur" && a.P(2, "element") == "Suchfeld"),
        new("Speichere den gelesenen Text zusätzlich in C:\\preis.txt", Web, [], a => a.NewOne("file.write") is { } w && a.Now.IndexOf(w) > a.At(4) && w.Params!["text"].Contains("AttributeValue")),
        new("Close the browser at the end", [.. Web[..5]], [], a => a.Now[^1].Action == "browser.close"),
        new("Lösche die Pause und die Meldung", Start, [2, 4], a => a.Gone(2, 4) && a.Now.Count == 2),
        new("Lass das Programm nur starten, wenn der Benutzer vorher mit Ja bestätigt", Start, [1], a => a.NewOne("dialog.message") is { } q && a.Now.IndexOf(q) == 0 && q.Params!.GetValueOrDefault("buttons")?.Contains("yes", StringComparison.OrdinalIgnoreCase) == true && a.NewOne("if.if") is { } i && a.Over(a[1]) == i),
        new("Die Schleife soll nur bis 7 zählen und dazwischen jedes Mal 3 Sekunden warten", [S(0, "loop.count", ("from", "1"), ("to", "20")), S(1, "flow.log", ("text", "%LoopIndex%"))], [1], a => a.P(1, "to") == "7" && a.NewOne("flow.wait") is { } w && a.Over(w)?.Id == "s1" && w.Params!["seconds"] == "3"),
        new("Change step 18 to C:\\result.txt", Long, [18], a => a.P(18, "file") == "C:\\result.txt"),
        new("Entferne die Schritte 5 bis 7", Long, [5, 6, 7], a => a.Gone(5, 6, 7) && a.Now.Count == 17),
        new("Schreib ganz am Anfang Start ins Protokoll", Long, [], a => a.Now[0].Action == "flow.log" && a.Has("flow.log", "Start")),
        new("Kopiere Schritt 4 noch einmal ans Ende", Start, [], a => a.Now is [_, _, _, _, { Action: "dialog.message" } m] && m.Params!["text"] == "Hallo"),
        new("Nenn die Variable FileContents in Inhalt um", [S(0, "file.read", ("file", "C:\\a.txt")), S(0, "dialog.message", ("text", "Es steht da: %FileContents%"))], [1, 2], a => a.P(2, "text") == "Es steht da: %Inhalt%" && a[1]?.Outputs?.GetValueOrDefault("FileContents") == "Inhalt"),
        new("Sonst soll eine Meldung kommen: Datei fehlt", [S(0, "file.if", ("file", "C:\\a.txt")), S(1, "file.read", ("file", "C:\\a.txt"))], [], a => a.NewOne("if.else") is { Depth: 0 } e && a.NewOne("dialog.message") is { } m && a.Over(m) == e && m.Params!["text"].Contains("Datei fehlt")),
        new("Zeig statt des Protokolls eine Meldung in der Schleife", Files, [4], a => a.Gone(4) && a.NewOne("dialog.message") is { } m && a.Over(m)?.Id == "s2" && m.Params!["text"].Contains("CurrentItem.Name")),
        // From conversations in the app, where one wish follows the other.
        new("Frag auch noch nach dem Alter", [S(0, "dialog.input", ("text", "Wie ist dein Name?")), S(0, "dialog.message", ("text", "Hallo %UserInput%!"))], [], a => a.NewOne("dialog.input") is { } q && q.Outputs?.GetValueOrDefault("UserInput") is { } n && n != "UserInput"),
        new("Wenn das Alter unter 18 ist, zeig Zutritt verboten, sonst Willkommen", Guest, [], a => a.NewOne("if.if") is { Depth: 0 } i && a.Now.IndexOf(i) > a.At(3) && i.Params!["left"] == "%Alter%" && a.NewOne("if.else") is not null && a.Has("dialog.message", "Zutritt verboten") && a.Has("dialog.message", "Willkommen")),
        new("Schreib Name und Alter in C:\\Temp\\gaeste.txt", Guest, [], a => a.NewOne("file.write") is { } w && a.Now.IndexOf(w) > a.At(3) && a.Has("file.write", "%Name%") && a.Has("file.write", "%Alter%")),
        new("Und zeig am Ende an, wie viele es waren", Pdfs, [], a => a.NewOne("dialog.message") is { Depth: 0 } m && a.Now.IndexOf(m) > a.At(4) && a.NewOne("var.increase") is { } u && a.Over(u)?.Id == "s3" && a.New.Any(s => s.Action == "var.set" && a.Now.IndexOf(s) < a.At(2))),
        new("Kopiere nur Dateien, die größer als 1 MB sind", Pdfs, [3, 4], a => a[4] is not null && a.NewOne("if.if") is { } i && i.Params!["left"].Contains("Size") && a.Now.IndexOf(i) > a.At(2) && a.At(3) >= 0),
        new("Mach das alles 3 mal", Guest, [1, 2, 3], a => a.NewOne("loop.count") is { } l && a.Now.IndexOf(l) == 0 && new[] { 1, 2, 3 }.All(n => a.Over(a[n]) == l)),
        new("Lies die Datei C:\\namen.txt und zeig jeden Namen in einer Meldung", Pdfs, [], a => a.Has("file.read|file.lines", "C:\\namen.txt") && a.NewOne("dialog.message") is { Depth: > 0 }),
        new("Kopiere nur Dateien, die größer als 1 MB sind", [S(0, "folder.files", ("folder", "C:\\Eingang"), ("filter", "*.pdf")), S(0, "loop.foreach", ("list", "%Files%")), S(1, "file.copy", ("source", "%CurrentItem%"), ("target", "D:\\Sicherung")), S(0, "dialog.message", ("text", "Es waren %Files.Count% Dateien."))], [4], a => a.NewOne("if.if") is { } i && a.Over(a[3]!) == i && a.NewOne("var.increase") is { } u && a.Over(u) == i && a.New.Any(s => s.Action == "var.set") && !a[4]!.Params!["text"].Contains("Files.Count")),
        new("Aber nur die, die größer als 1 MB sind", [S(0, "folder.files", ("folder", "C:\\Eingang"), ("filter", "*.pdf")), S(0, "loop.foreach", ("list", "%Files%")), S(1, "file.copy", ("source", "%CurrentItem%"), ("target", "D:\\Sicherung")), S(1, "flow.log", ("text", "Kopiert: %CurrentItem.Name%"))], [], a => a.NewOne("if.if") is { } i && a.Over(a[3]!) == i && a.Over(a[4]!) == i),
        new("Schreib am Ende die Anzahl in C:\\anzahl.txt", [S(0, "folder.files", ("folder", "C:\\Eingang")), S(0, "loop.foreach", ("list", "%Files%")), S(1, "if.if", ("left", "%CurrentItem.Size%"), ("op", "gt"), ("right", "1048576")), S(2, "file.copy", ("source", "%CurrentItem%"), ("target", "D:\\Sicherung"))], [1, 2, 3, 4], a => a.NewOne("file.write") is { Depth: 0 } w && !w.Params!["text"].Contains("Files.Count") && a.NewOne("var.increase") is { } u && a.Over(u)?.Action == "if.if"),
        new("Aber nur die, die größer als 1 MB sind", [S(0, "folder.files", ("folder", "C:\\Benutzer\\Anna\\Dokumente\\Projekte\\Ablage\\2026\\lauf\\Eingang"), ("filter", "*.pdf")), S(0, "loop.foreach", ("list", "%Files%")), S(1, "file.copy", ("source", "%CurrentItem%"), ("target", "C:\\Benutzer\\Anna\\Dokumente\\Projekte\\Ablage\\2026\\lauf\\Ziel")), S(1, "flow.log", ("text", "PDF-Datei erfolgreich kopiert: %CurrentItem.Name%"))], [], a => a.NewOne("if.if") is { } i && a.Over(a[3]!) == i && a.Over(a[4]!) == i),
        new("Skip Ben", [S(0, "file.read", ("file", "C:\\namen.txt"), ("as", "list")), S(0, "loop.foreach", ("list", "%FileContents%")), S(1, "var.set", ("name", "Greeting"), ("value", "Hallo %CurrentItem%!")), S(1, "file.write", ("file", "C:\\hello.txt"), ("text", "%Greeting%"), ("mode", "append"))], [], a => a.NewOne("if.if") is { } i && i.Params!["right"] == "Ben" && (i.Params.GetValueOrDefault("op") is null or "eq" ? a.NewOne("loop.next") is { } x && a.Over(x) == i && a.Now.IndexOf(i) < a.At(4) : a.Over(a[4]!) == i)),
        new("Überspring Dateien, die mit alt anfangen", Files, [], a => a.NewOne("if.if") is { } i && i.Params!.GetValueOrDefault("op") is "starts" or "matches" or "contains" && a.Now.IndexOf(i) < a.At(3) && (a.NewOne("loop.next") is { } x && a.Over(x) == i || a.Over(a[3]!) == i)),
        new("Zähl mit, wie viele es sind, und schreib die Anzahl in die letzte Zeile", [S(0, "file.readCsv", ("file", "C:\\kunden.csv")), S(0, "loop.foreach", ("list", "%CSVTable%")), S(1, "if.if", ("left", "%CurrentItem['Betrag']%"), ("op", "gt"), ("right", "100")), S(2, "file.write", ("file", "C:\\gross.txt"), ("text", "%CurrentItem['Name']%"), ("mode", "append"))], [1, 2, 3, 4], a => a.NewOne("file.write") is { Depth: 0 } w && a.Now.IndexOf(w) > a.At(4) && w.Params!["mode"] == "append" && w.Params["text"].Contains('%') && a.NewOne("var.increase") is { } u && a.Over(u)?.Id == "s3"),
        // Measured once before anything was changed for them: 7 of 10.
        new("Warte vor jedem Kopieren eine halbe Sekunde", Files, [], a => a.NewOne("flow.wait") is { Depth: 1 } w && a.Now.IndexOf(w) < a.At(3) && w.Params!["seconds"].Replace(',', '.') is "0.5" or "0.50"),
        new("Nimm statt PDFs lieber Word-Dateien", Files, [1], a => a.P(1, "filter")?.Contains(".doc") == true),
        new("Lösche die Dateien nach dem Kopieren aus dem Eingang", Files, [3], a => a.NewOne("file.delete") is { Depth: 1 } d && a.Now.IndexOf(d) > a.At(3) || a[3] is null && a.NewOne("file.move") is { Depth: 1 }),
        new("Show the name of the file in the final message instead of Fertig", Files, [5], a => a.P(5, "text") is { } t && t.Contains('%')),
        new("Schreib zu jeder kopierten Datei eine Zeile mit Name und Größe in C:\\liste.txt", Files, [], a => a.NewOne("file.write") is { Depth: 1 } w && w.Params!["text"].Contains(".Size") && w.Params["text"].Contains("Name") && w.Params.GetValueOrDefault("mode") == "append"),
        new("Ask me before the copying starts whether it should really run", Files, [2, 3, 4], a => a.NewOne("dialog.message") is { } m && a.Now.IndexOf(m) < a.At(2) && a.NewOne("if.if") is not null),
        new("Die Meldung am Ende brauche ich nicht", Files, [5], a => a[5] is null && a.At(4) >= 0),
        new("Leg den Ordner D:\\Sicherung vorher an", Files, [], a => a.NewOne("folder.create") is { Depth: 0 } f && a.Now.IndexOf(f) < a.At(2)),
        new("Wenn beim Kopieren etwas schiefgeht, versuch es noch zweimal", Files, [3], a => a[3]?.OnError is { Retries: 2 }),
        new("Kopiere die Dateien zusätzlich nach F:\\Zweitkopie", Files, [3], a => a.Now.Where(s => s.Action == "file.copy" && s.Depth == 1).Select(s => s.Params!["target"]).Order().SequenceEqual(["D:\\Sicherung", "F:\\Zweitkopie"])),
    ];
    static FlatStep[] Web => [S(0, "browser.launch", ("url", "https://example.com")), S(0, "browser.fill", ("element", "Suchfeld"), ("text", "Drucker")), S(0, "browser.click", ("element", "Suchen")), S(0, "browser.get", ("element", "Preis"), ("what", "text")), S(0, "dialog.message", ("text", "%AttributeValue%")), S(0, "browser.close")];
    static FlatStep[] Long => [.. Enumerable.Range(1, 20).Select(i => i % 3 == 0 ? S(0, "file.write", ("file", "C:\\teil" + i + ".txt"), ("text", "Teil " + i)) : i % 3 == 1 ? S(0, "flow.wait", ("seconds", i + "")) : S(0, "flow.log", ("text", "Schritt " + i)))];

    public static async Task Run(string model, bool wide, string filter, bool show, AiChat ask, Func<int> calls)
    {
        int right = 0, n = 0; var time = new List<double>();
        foreach (var (t, nr) in All.Select((t, i) => (t, i + 1)).Where(x => filter.Length == 0 || filter.Split(',').Contains(x.Item2.ToString())))
        {
            n++;
            var flat = t.Flow.Select((s, i) => { s.Id = "s" + (i + 1); return s; }).ToList();
            var flow = new Flow { Name = "Test", Subflows = [new() { Name = "Main", Steps = FlatFlow.Build(Host.Actions, flat, []) }] };
            var before = FlatFlow.Flatten(flow.Main.Steps);
            var open = new AiOpen(flow, "Main", [.. (t.Selected ?? []).Select(x => "s" + x)]);
            var w = Stopwatch.StartNew(); var c0 = calls();
            AiAnswer? a = null; var why = "";
            try { a = wide ? await AiFlow.EditAtOnce(ask, t.Wish, AiFlow.Situation(open, t.Wish) + "\n\nThe user wants: " + t.Wish, open, [], _ => { }, default) : await AiFlow.Edit(ask, t.Wish, "", open, [], [], _ => { }, default); }
            catch (Exception e) { why = e.Message; }
            time.Add(w.Elapsed.TotalSeconds);
            var after = new After(FlatFlow.Flatten(a is null ? [] : a.Edited?.Main.Steps ?? [.. flow.Main.Steps, .. a.Steps]));
            string Text(FlatStep? s) => s is null ? "gone" : s.Action + string.Join(",", (s.Params ?? []).Select(p => p.Key + "=" + p.Value)) + string.Join(",", (s.Outputs ?? []).Select(p => p.Key + "=" + p.Value)) + s.Disabled + s.OnError?.Mode;
            var broken = before.Select((s, i) => (s, Nr: i + 1)).Where(x => !t.Mine.Contains(x.Nr) && Text(after[x.Nr]) != Text(x.s)).Select(x => x.Nr).ToList();
            var good = false; try { good = (a?.Edited is not null || a?.Steps.Count > 0) && t.Good(after); } catch (Exception e) when (e is KeyNotFoundException or NullReferenceException) { }
            var ok = good && broken.Count == 0 && a!.Notes.Count == 0;
            if (ok) right++;
            Console.WriteLine($"{nr,2} {(ok ? "right" : "-----")} {w.Elapsed.TotalSeconds,6:0.0}s calls {calls() - c0} | {t.Wish}" + (broken.Count > 0 ? " | touched: " + string.Join(", ", broken) : "") + (a?.Notes.Count > 0 ? " | " + string.Join("; ", a.Notes) : "") + why);
            if (show) foreach (var s in after.Now) Console.WriteLine("     " + new string(' ', s.Depth * 2) + s.Id + " " + Text(s));
        }
        time.Sort();
        Console.WriteLine($"{model} edit{(wide ? " wide" : "")}: right {right}/{n}, median {time[time.Count / 2]:0} s, slowest {time[^1]:0} s");
    }
}
