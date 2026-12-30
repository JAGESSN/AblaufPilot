using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

/// <param name="Place">parts of chapter#slug, one of them must be cited, | separates alternatives; empty when the manual has no answer</param>
/// <param name="Says">every entry must occur in the answer, | separates alternatives</param>
record Question(string Lang, string Text, string Place, params string[] Says) { public string Where = ""; public string? Action; public AiPast[] Past = []; }

static class Questions
{
    /// <summary>found: the search offered the right section. right: cited it and said the expected. honest: admits that the manual has nothing.</summary>
    public static async Task Run(AiChat ask, string model, string? file, bool show, bool fresh)
    {
        int found = 0, right = 0, honest = 0, n = 0, none = 0; var time = new List<double>(); var all = new JsonArray();
        foreach (var q in fresh ? Fresh : All)
        {
            L.Lang = q.Lang;
            var w = Stopwatch.StartNew();
            var p = AiHelp.Ask(q.Text, q.Past, q.Where, q.Action);
            bool At(string c, string s) => q.Place.Split('|').Any(x => (c + "#" + s).Contains(x));
            var offered = q.Place != "" && p.Sections.Any(s => At(s.Chapter.Id, s.Section.Slug));
            if (model == "search") { Console.WriteLine($"{(q.Place == "" ? "none " : offered ? "found" : "-----")} {p.User.Length,6} {q.Text} | {string.Join(" ", p.Sections.Select(s => s.Chapter.Id + "#" + s.Section.Slug))}"); if (q.Place != "") { n++; if (offered) found++; } continue; }
            var a = await AiHelp.Answer(ask, p, default);
            time.Add(w.Elapsed.TotalSeconds);
            var missing = q.Says.Where(s => !s.Split('|').Any(x => a.Text.Contains(x, StringComparison.OrdinalIgnoreCase))).ToList();
            var ok = q.Place == "" ? !a.Found : a.Found && missing.Count == 0 && a.Places.Any(x => At(x.Chapter, x.Slug));
            if (q.Place == "") { none++; if (ok) honest++; } else { n++; if (offered) found++; if (ok) right++; }
            Console.WriteLine($"{(ok ? "ok   " : "-----")} {w.Elapsed.TotalSeconds,5:0.0}s {q.Text} -> {(a.Found ? string.Join(" ", a.Places.Select(x => x.Chapter + "#" + x.Slug)) : "nothing")}{(offered || q.Place == "" ? "" : " | not offered")}{(missing.Count > 0 ? " | missing: " + string.Join(", ", missing) : "")}");
            if (show || !ok) Console.WriteLine("      " + a.Text.ReplaceLineEndings("\n      "));
            all.Add(JsonSerializer.SerializeToNode(new { q.Text, ok, offered, a.Found, answer = a.Text, places = a.Places.Select(x => x.Chapter + "#" + x.Slug), missing, seconds = w.Elapsed.TotalSeconds }));
        }
        time.Sort();
        var sum = $"{model} questions: section offered {found}/{n}, right {right}/{n}, admits it {honest}/{none}" + (time.Count > 0 ? $", median {time[time.Count / 2]:0} s, slowest {time[^1]:0} s" : "");
        Console.WriteLine(sum);
        if (file is not null) File.WriteAllText(file, new JsonObject { ["summary"] = sum, ["questions"] = all }.ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    /// <summary>Not looked at while the assistant was built.</summary>
    static readonly Question[] Fresh =
    [
        new("de", "Wie lösche ich AblaufPilot wieder von meinem PC?", "13-portabel#entfernen"),
        new("de", "Was mache ich, wenn der Browser jedes Mal nach dem Login fragt?", "16-probleme#der-browser|05-browser#eigenes"),
        new("de", "Kann ich einen Flow per Tastenkombination starten?", "08-ausloeser#taste", "Taste"),
        new("de", "Was bedeutet %CurrentItem%?", "03-variablen#listen|02-designer#blöcke|aktionen#für-jeden", "Eintrag|Element"),
        new("de", "Wie mache ich einen Teil vom Flow wiederverwendbar?", "02-designer#subflows", "Subflow"),
        new("de", "Kann es Excel ohne installiertes Office?", "06-excel"),
        new("de", "Wo sehe ich, was gestern gelaufen ist?", "07-fehler#der-verlauf", "Verlauf"),
        new("de", "Kann ich Makros ausführen?", "06-excel-pdf#makros|aktionen#excel-makro|17-grenzen#vorhanden", "Excel"),
        new("en", "How do I join two PDF files?", "aktionen#merge|06-excel-pdf#pdf", "Merge"),
        new("en", "What exit code does a failed flow return?", "11-command-line#exit", "1|2|3|4"),
        new("en", "Can I undo a deleted step?", "02-designer#undo|15-keyboard", "Ctrl+Z"),
        new("en", "How do I move the program to another folder?", "13-portable"),
        new("en", "Does the PC have to be unlocked for a scheduled flow?", "08-triggers#keep|17-limits#the-way|16-troubleshooting#a-trigger", "unlocked|lock"),
        new("en", "Can agents see my passwords?", "10-agents", "name"),
        new("de", "Kann AblaufPilot meine Kaffeemaschine einschalten?", ""),
        new("de", "Wie viel kostet die Pro-Version?", ""),
        new("en", "How do I install it on Linux?", ""),
        new("en", "Which programming language is AblaufPilot written in?", ""),
    ];

    static readonly Question[] All =
    [
        new("de", "Wie lege ich einen Zeitplan an?", "08-ausloeser#auslöser-anlegen|08-ausloeser#zeitplan", "Auslöser"),
        new("de", "Wo speichert das Programm meine Flows?", "12-datenschutz#wo-deine|13-portabel#der-datenordner", "AblaufPilot-Daten|Deine Daten|Benutzerprofil"),
        new("de", "Mit welcher Taste kann ich einen laufenden Flow sofort stoppen?", "15-tasten|16-probleme#der-flow-hört|07-fehler#einen-flow", "F5|F12"),
        new("de", "Warum findet er mein Element nicht mehr?", "16-probleme#ein-element|05-browser#wenn-etwas|04-ui"),
        new("de", "Kann ich E-Mails verschicken?", "17-grenzen", "PowerShell"),
        new("de", "Verlässt irgendwas meinen PC?", "12-datenschutz#was-deinen", "nichts|nur"),
        new("de", "Wie speichere ich ein Passwort sicher?", "12-datenschutz#zugangsdaten", "Zugangsdaten"),
        new("de", "Was ist der Unterschied zwischen e2b und e4b?", "09-assistent", "genauer|stärker|GB"),
        new("de", "Wie gehe ich alle Zeilen einer Excel-Tabelle durch?", "06-excel|03-variablen#listen|14-beispiele#offene|aktionen#für-jeden|aktionen#excel", "Für jeden Eintrag"),
        new("de", "Wie nehme ich auf, was ich in einem Programm mache?", "04-ui-elemente#aufzeichnen", "Aufzeichnen|Aufnahme|aufzeichnen"),
        new("de", "Kann ich Flows aus einem anderen Programm importieren?", "17-grenzen", "nicht"),
        new("de", "Wie ziehe ich mit AblaufPilot auf einen neuen Rechner um?", "13-portabel#umziehen|13-portabel#der-datenordner|12-daten"),
        new("de", "Wie drucke ich die Anleitung aus?", "01-erste-schritte#hilfe|15-tasten", "Strg+P|Drucken"),
        new("de", "Was passiert, wenn zwei Auslöser gleichzeitig feuern?", "08-ausloeser#immer-nur|17-grenzen#so-ist"),
        new("de", "Wie verbinde ich Claude Code?", "10-agenten#einrichten", "Einstellungen|claude mcp"),
        new("de", "Darf ein Agent meine Flows einfach starten?", "10-agenten", "Freigabe|erlaub|fragt|frag"),
        new("de", "Wie hole ich eine ältere Version von meinem Flow zurück?", "02-designer#rückgängig|10-agenten#änderungen|16-probleme#ein-flow", "Version"),
        new("de", "Brauche ich Adminrechte?", "13-portabel", "nicht|ohne|keine|nur"),
        new("de", "Wie schreibe ich das heutige Datum im Format Jahr-Monat-Tag?", "03-variablen#datum|03-variablen#funktionen|aktionen#datum-in", "yyyy-MM-dd"),
        new("de", "Was macht diese Aktion?", "aktionen#zip-datei-erstellen|aktionen#", "ZIP") { Where = "Page: Designer\nChosen action: ZIP", Action = "zip.create" },
        new("de", "Und mit Claude, kostet das was?", "09-assistent#mit-claude", "Geld|kostet") { Past = [new("Wie richte ich den Assistenten ein?", "Öffne **Einstellungen** und stell beim Assistenten **Auf diesem PC** ein. Du brauchst dafür Ollama.")] },
        new("en", "How do I repeat something for every file in a folder?", "03-variables#lists|02-designer#blocks|14-examples|aktionen#for-each|aktionen#get-files", "For each"),
        new("en", "Can I run a flow from the command line?", "11-command-line", "run"),
        new("en", "How do I set a breakpoint?", "07-errors#trying|15-keyboard", "F9|line number"),
        new("en", "My trigger did not start last night, why?", "16-troubleshooting#a-trigger|08-triggers"),
        new("en", "What does an error handler with retry do?", "07-errors#catching"),
        new("en", "Which browsers are supported?", "05-browser|17-limits", "Edge", "Chrome"),
        new("en", "How do I read a table from a website?", "05-browser#reading|14-examples#getting"),
        new("en", "Excel says my file is locked", "16-troubleshooting#excel", "close|open"),
        new("en", "Can it run two flows at the same time?", "08-triggers#one|17-limits#the-way", "one"),
        new("en", "How do I click something without moving the mouse?", "04-ui-elements#clicking", "Press|mouse"),
        new("en", "How do I ask the user for a file name while the flow runs?", "aktionen#|14-examples#a-small", "Input|input|file"),
        new("en", "Does it work with SharePoint?", "17-limits", "not|local"),
        // The manual has no answer to these.
        new("de", "Wie wird das Wetter morgen in Berlin?", ""),
        new("de", "Welche Telefonnummer hat der Support?", ""),
        new("de", "Wie ändere ich die Schriftgröße im Designer?", ""),
        new("de", "Wie verbinde ich AblaufPilot mit SAP?", ""),
        new("de", "Gibt es AblaufPilot als App fürs iPhone?", ""),
        new("en", "Can it control my Philips Hue lamps?", ""),
        new("en", "Who developed AblaufPilot?", ""),
        new("en", "How do I share a flow with my team in Microsoft Teams?", ""),
        new("en", "What is the capital of France?", ""),
    ];
}
