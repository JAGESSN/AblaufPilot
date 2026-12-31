using AblaufPilot.App;
namespace AblaufPilot.Tests;

/// <summary>The program puts typical slips of small models right. These flows look like such a slip or are one, and must come out as the wish says.</summary>
public class AssistantRepairTests
{
    static Step S(string id, string action, string p = "", params Step[] inside) => new() { Id = id, Action = action, Params = new(p.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=', 2)).Select(x => KeyValuePair.Create(x[0], x[1]))), Children = inside.Length > 0 ? [.. inside] : null };
    static AiOpen Open(params Step[] s) => new(new Flow { Name = "T", Subflows = [new() { Name = "Main", Steps = [.. s] }] }, "Main", []);
    static string Show(IEnumerable<Step> l) => string.Join(" ", l.Select(s => s.Action + "{" + string.Join("|", s.Params.Select(p => p.Key + "=" + p.Value)) + "}" + (s.Children is { } c ? "(" + Show(c) + ")" : "")));
    static string Order(IEnumerable<Step> l) => string.Join(" ", l.Select(s => (s.Id.Length == 1 ? s.Id : s.Action) + (s.Children is { } c ? "(" + Order(c) + ")" : "")));
    static (List<Step> Steps, List<string> Wrong) Change(AiOpen o, string wish, string changes)
    {
        var r = AiFlow.ReadEdit("{\"changes\":[" + changes + "],\"text\":\"ok\"}", wish, o, []);
        return (r.Answer.Edited?.Main.Steps ?? o.Flow.Main.Steps, r.Wrong);
    }

    [Theory]
    [InlineData("Lösche in C:\\Daten nur die .tmp-Dateien, alle anderen überspringen", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\Daten"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Extension%","op":"ne","right":".tmp"},"steps":[{"action":"loop.next","params":{}}]},{"action":"file.delete","params":{"files":"%CurrentItem%"}}]}],"text":""}""", """op=ne|right=.tmp}(loop.next""")]
    [InlineData("Go through C:\\Data, skip everything except .tmp files and delete those", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\Data"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Extension%","op":"ne","right":".tmp"},"steps":[{"action":"loop.next","params":{}}]},{"action":"file.delete","params":{"files":"%CurrentItem%"}}]}],"text":""}""", """op=ne|right=.tmp}(loop.next""")]
    [InlineData("Delete all files in C:\\Data that were not changed in the last 30 days", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\Data"}},{"action":"date.now","params":{}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"date.subtract","params":{"from":"%CurrentItem.LastModified%","minus":"%CurrentDateTime%"}},{"action":"if.if","params":{"left":"%TimeDifference%","op":"lt","right":"-30"},"steps":[{"action":"file.delete","params":{"files":"%CurrentItem%"}}]}]}],"text":""}""", """op=gt|right=30}(file.delete""")]
    [InlineData("Kopiere alle Dateien aus C:\\Daten, die nicht älter als 30 Tage sind, nach D:\\Neu", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\Daten"}},{"action":"date.now","params":{}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"date.subtract","params":{"from":"%CurrentItem.LastModified%","minus":"%CurrentDateTime%"}},{"action":"if.if","params":{"left":"%TimeDifference%","op":"ge","right":"-30"},"steps":[{"action":"file.copy","params":{"source":"%CurrentItem%","target":"D:\\Neu"}}]}]}],"text":""}""", """op=le|right=30}(file.copy""")]
    [InlineData("Copy all files from C:\\In to D:\\Out. If C:\\Done exists, delete the files in C:\\In afterwards", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\In"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"file.copy","params":{"source":"%CurrentItem%","target":"D:\\Out"}}]},{"action":"folder.if","params":{"folder":"C:\\Done"},"steps":[{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"file.delete","params":{"files":"%CurrentItem%"}}]}]}],"text":""}""", """D:\Out}) folder.if{folder=C:\Done}(loop.foreach""")]
    [InlineData("Streiche \"Kopie\" aus allen Dateinamen in C:\\Bilder", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\Bilder"}},{"action":"file.rename","params":{"files":"%Files%","mode":"replace","text":"Kopie"}}],"text":""}""", """mode=replace|text=Kopie""")]
    [InlineData("Replace \"copy\" with nothing in all file names in C:\\Pics", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\Pics"}},{"action":"file.rename","params":{"files":"%Files%","mode":"replace","text":"copy","with":""}}],"text":""}""", """mode=replace|text=copy""")]
    [InlineData("Verschiebe alle PDFs aus C:\\In nach D:\\PDF und lösche danach die übrigen Dateien in C:\\In", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\In","filter":"*.pdf"}},{"action":"file.move","params":{"source":"%Files%","target":"D:\\PDF"}},{"action":"folder.files","params":{"folder":"C:\\In"}},{"action":"file.delete","params":{"files":"%Files%"}}],"text":""}""", """file.delete{files=%Files%}""")]
    [InlineData("Lösche in C:\\Daten die Dateien namens temp und verschiebe alle, die mit Rechnung beginnen, nach D:\\R", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\Daten"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"if.if","params":{"left":"%CurrentItem.NameWithoutExtension%","op":"eq","right":"temp"},"steps":[{"action":"file.delete","params":{"files":"%CurrentItem%"}}]},{"action":"if.if","params":{"left":"%CurrentItem.Name%","op":"starts","right":"Rechnung"},"steps":[{"action":"file.move","params":{"source":"%CurrentItem%","target":"D:\\R"}}]}]}],"text":""}""", """NameWithoutExtension%|right=temp}""")]
    [InlineData("Ersetze in C:\\brief.txt jedes Wort aus der Spalte alt von C:\\w.csv durch das aus der Spalte neu", """{"steps":[{"action":"file.readCsv","params":{"file":"C:\\w.csv"}},{"action":"loop.foreach","params":{"list":"%CSVTable%"},"steps":[{"action":"file.read","params":{"file":"C:\\brief.txt"}},{"action":"text.replace","params":{"text":"%FileContents%","find":"%CurrentItem['alt']%","with":"%CurrentItem['neu']%"}},{"action":"file.write","params":{"file":"C:\\brief.txt","text":"%Replaced%","newline":"false","mode":"overwrite"}}]}],"text":""}""", """text=%Replaced%|newline=false}""")]
    [InlineData("Verschiebe aus C:\\In die PDFs nach D:\\PDF und die JPGs nach D:\\Bilder", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\In"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Extension%","op":"eq","right":".pdf"},"steps":[{"action":"file.move","params":{"source":"%CurrentItem%","target":"D:\\PDF"}}]}]},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Extension%","op":"eq","right":".jpg"},"steps":[{"action":"file.move","params":{"source":"%CurrentItem%","target":"D:\\Bilder"}}]}]}],"text":""}""", """folder.files{folder=C:\In} loop""")]
    [InlineData("Frag nach einer Stadt, und frag noch einmal, solange nichts eingegeben wurde. Zeig sie dann an", """{"steps":[{"action":"dialog.input","params":{"text":"Stadt?"},"outputs":{"UserInput":"Stadt"}},{"action":"loop.while","params":{"left":"%Stadt%","op":"empty"},"steps":[{"action":"dialog.input","params":{"text":"Stadt?"},"outputs":{"UserInput":"Stadt"}}]},{"action":"dialog.message","params":{"text":"%Stadt%"}}],"text":""}""", """dialog.message{text=%Stadt%}""")]
    // The slips themselves.
    [InlineData("Lösche alle Dateien in C:\\L, die älter als 30 Tage sind", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\L"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"date.subtract","params":{"from":"%CurrentItem.LastModified%","minus":"30"}},{"action":"if.if","params":{"left":"%TimeDifference%","op":"gt","right":"0"},"steps":[{"action":"file.delete","params":{"files":"%CurrentItem%"}}]}]}],"text":""}""", """date.subtract{from=%CurrentDateTime%|minus=%CurrentItem.LastModified%} if.if{left=%TimeDifference%|op=gt|right=30}""")]
    [InlineData("Rename C:\\report.txt to final.txt", """{"steps":[{"action":"file.rename","params":{"files":"C:\\report.txt","mode":"replace","text":"final.txt"}}],"text":""}""", "mode=name|text=final.txt")]
    [InlineData("Kopiere große Dateien", """{"steps":[{"action":"folder.files","params":{"folder":"C:\\In"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"file.info","params":{"file":"%CurrentItem%"}}]},{"action":"if.if","params":{"left":"%File.Size%","op":"gt","right":"5"},"steps":[{"action":"file.copy","params":{"source":"%CurrentItem%","target":"D:\\Out"}}]}],"text":""}""", "file.info{file=%CurrentItem%} if.if")]
    [InlineData("Leg C:\\D\\pdf an", """{"steps":[{"action":"folder.create","params":{"folder":"C:\\D\\pdf","name":"pdf"}}],"text":""}""", """folder=C:\D|name=pdf""")]
    public void A_new_flow_does_what_the_wish_says(string wish, string answer, string part) => Assert.Contains(part, Show(AiFlow.Read(answer, [], [], true, wish).Answer.Steps));

    static AiOpen Four() => Open(S("a", "flow.log", "text=A"), S("b", "flow.log", "text=B"), S("c", "flow.log", "text=C"), S("d", "flow.wait", "seconds=1"));
    [Theory]
    [InlineData("Verschieb Schritt 1 und 2 hinter Schritt 4", """{"do":"move","step":1,"place":"after","to":4},{"do":"move","step":2,"place":"after","to":4}""", "c d a b")]
    [InlineData("Wiederhole Schritt 1 bis 4 fünfmal und zeig danach Fertig", """{"do":"wrap","step":1,"to":4,"with":{"action":"loop.count","params":{"from":"1","to":"5"}}},{"do":"insert","place":"after","step":4,"steps":[{"action":"dialog.message","params":{"text":"Fertig"}}]}""", "loop.count(a b c d) dialog.message")]
    [InlineData("Wiederhole Schritt 1 bis 4 fünfmal und lösch Schritt 3", """{"do":"wrap","step":1,"to":4,"with":{"action":"loop.count","params":{"from":"1","to":"5"}}},{"do":"remove","step":3}""", "loop.count(a b d)")]
    [InlineData("Verschieb Schritt 1 in Schritt 3", """{"do":"move","step":1,"place":"inside","to":3}""", "a b c d")]
    public void Several_changes_keep_order_and_steps(string wish, string changes, string order) => Assert.Equal(order, Order(Change(Four(), wish, changes).Steps));

    [Fact]
    public void At_the_end_is_behind_the_last_loop()
    {
        var o = Open(S("a", "excel.open", @"file=C:\a.xlsx"), S("b", "loop.count", "from=1|to=3", S("c", "excel.write", "cell=A%LoopIndex%|value=x")));
        Assert.Equal("a b(c) excel.save excel.close", Order(Change(o, "Speichere und schließ am Ende die Arbeitsmappe", """{"do":"insert","place":"after","step":3,"steps":[{"action":"excel.save","params":{}},{"action":"excel.close","params":{}}]}""").Steps));
        // The end of a file is something else than the end of the flow.
        o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "pdf.text", "file=%CurrentItem%")));
        Assert.Equal("a b(c file.write)", Order(Change(o, @"Schreib den Text jeder PDF am Ende der Datei C:\alle.txt dazu", """{"do":"insert","place":"after","step":3,"steps":[{"action":"file.write","params":{"file":"C:\\alle.txt","text":"%ExtractedPDFText%","mode":"append"}}]}""").Steps));
    }

    [Fact]
    public void Nothing_that_was_there_gets_lost()
    {
        var o = Open(S("v", "var.set", "name=x|value=1"), S("a", "if.if", "left=%x%|op=gt|right=3", S("c", "file.copy", @"source=C:\a.txt|target=D:\Out")));
        Assert.Contains("c", Order(Change(o, "Ändere die Bedingung auf größer als 5, sonst zeig Nein", """{"do":"replace","step":2,"steps":[{"action":"if.if","params":{"left":"%x%","op":"gt","right":"5"},"steps":[],"else":[{"action":"dialog.message","params":{"text":"Nein"}}]}]}""").Steps).Split('(')[1]);
        o = Open(S("a", "dialog.message", "text=Hallo"), S("b", "flow.wait", "seconds=1"), S("c", "flow.log", "text=x"));
        Assert.StartsWith("a b c loop.count(", Order(Change(o, "Zeig am Ende noch dreimal die Meldung Hallo", """{"do":"insert","place":"after","step":3,"steps":[{"action":"loop.count","params":{"from":"1","to":"3"},"steps":[{"action":"dialog.message","params":{"text":"Hallo"}}]}]}""").Steps));
        o = Open(S("a", "file.copy", @"source=C:\a|target=D:\b"), S("b", "flow.label", "name=Fehler"));
        o.Flow.Main.Steps[0].OnError = new() { Mode = "goto", Target = "Fehler" };
        var e = Change(o, "Schritt 1 bei einem Fehler dreimal wiederholen", """{"do":"onError","step":1,"mode":"stop","retries":3}""").Steps[0].OnError!;
        Assert.Equal(("goto", "Fehler", 3), (e.Mode, e.Target, e.Retries));
    }

    [Fact]
    public void Hidden_values_are_neither_shown_nor_overwritten()
    {
        static AiOpen Web(string pw) => Open(new Step { Id = "a", Action = "http.request", Params = new() { ["url"] = "https://x.de/a", ["user"] = "u", ["password"] = pw, ["headers"] = "Accept: text/html\nAuthorization: Bearer tok123\nX-Api-Key: k456" } });
        foreach (var pw in new[] { "geheim", "100%%geheim", "geheim%Jahr%" })
        {
            var seen = AiFlow.Situation(Web(pw), "x");
            Assert.DoesNotContain("geheim", seen); Assert.DoesNotContain("tok123", seen); Assert.DoesNotContain("k456", seen); Assert.Contains("text/html", seen);
        }
        Assert.Contains("%Login.Password%", AiFlow.Situation(Web("%Login.Password%"), "x"));
        var l = Change(Web("geheim"), "Ersetze Schritt 1: erst 2 Sekunden warten, dann die Anfrage an https://x.de/b", """{"do":"replace","step":1,"steps":[{"action":"flow.wait","params":{"seconds":"2"}},{"action":"http.request","params":{"url":"https://x.de/b","user":"u","password":"•••","headers":"Accept: text/plain\nAuthorization: •••"}}]}""").Steps;
        Assert.Equal(("https://x.de/b", "geheim", "Accept: text/plain\nAuthorization: Bearer tok123"), (l[1].Params["url"], l[1].Params["password"], l[1].Params["headers"]));
        l = Change(Web("geheim"), "Ruf danach mit denselben Zugangsdaten https://x.de/b auf", """{"do":"insert","place":"after","step":1,"steps":[{"action":"http.request","params":{"url":"https://x.de/b","user":"u","password":"•••"}}]}""").Steps;
        Assert.Equal("geheim", l[1].Params["password"]);
    }

    [Theory]
    [InlineData(@"Verschiebe den Ordner C:\P nach D:\A", """{"action":"folder.copy","params":{"source":"C:\\P","target":"D:\\A"}},{"action":"folder.delete","params":{"folder":"C:\\P"}}""", @"folder.move{source=C:\P|target=D:\A}")]
    [InlineData(@"Kopiere C:\P nach D:\A, verschieb nichts", """{"action":"folder.copy","params":{"source":"C:\\P","target":"D:\\A"}},{"action":"folder.delete","params":{"folder":"C:\\P"}}""", "folder.delete{")]
    [InlineData(@"Schreib A und B nach C:\a.csv", """{"action":"file.writeCsv","params":{"table":"A|B","file":"C:\\a.csv","mode":"append","separator":"pipe"}}""", @"file.write{file=C:\a.csv|text=A|B|mode=append}")]
    [InlineData(@"Öffne C:\a.pdf", """{"action":"system.run","params":{"app":"AcroRd32.exe","args":"C:\\a.pdf"}}""", @"system.run{app=C:\a.pdf}")]
    [InlineData(@"Kopiere C:\a.txt als b.txt nach D:\", """{"action":"file.copy","params":{"source":"C:\\a.txt","target":"D:\\b.txt"}}""", @"target=D:\} file.rename{files=%CopiedFiles%|mode=name|text=b.txt")]
    [InlineData(@"Kopiere C:\a.txt nach D:\", """{"action":"file.copy","params":{"source":"C:\\a.txt","target":"D:\\Z\\a.txt"}}""", @"target=D:\Z}")]
    [InlineData(@"Kopiere C:\a.txt nach D:\v1.2", """{"action":"file.copy","params":{"source":"C:\\a.txt","target":"D:\\v1.2"}}""", @"target=D:\v1.2}")]
    [InlineData(@"Speichere jede Seite aus C:\u.txt als PDF in C:\P", """{"action":"file.read","params":{"file":"C:\\u.txt","as":"list"}},{"action":"browser.launch","params":{"url":"about:blank"}},{"action":"loop.foreach","params":{"list":"%FileContents%"},"steps":[{"action":"browser.goto","params":{"url":"%CurrentItem%"}},{"action":"browser.pdf","params":{"file":"C:\\P\\%CurrentItem%.pdf"}}]}""", @"file=C:\P\%replace(")]
    public void Steps_that_would_fail_are_replaced(string wish, string steps, string part) => Assert.Contains(part, Show(AiFlow.Read("{\"steps\":[" + steps + "],\"text\":\"\"}", [], [], true, wish).Answer.Steps));

    [Fact]
    public void Steps_without_effect_are_sent_back()
    {
        static List<string> Wrong(string wish, params Step[] more)
        {
            var copy = S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out");
            Step[] flow = [S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", [copy, .. more.Where(m => m.Id == "in")]), .. more.Where(m => m.Id != "in")];
            return AiFlow.Slips(wish, AiFlow.All(flow.ToList()), ["a", "b", "c"], []).ToList();
        }
        Assert.Contains(Wrong("Ask me before the copying starts", S("n", "dialog.message", "text=Start?")), w => w.Contains("only has the button OK"));
        Assert.DoesNotContain(Wrong("Zeig die Meldung Fertig?", S("n", "dialog.message", "text=Fertig?")), w => w.Contains("only has the button OK"));
        Assert.Contains(Wrong("Zeig am Ende, wie viele es waren", S("n", "dialog.message", "text=%CopiedFiles.Count% kopiert")), w => w.Contains("only about the last file"));
        Assert.Contains(Wrong("Nimm nur Dateien größer als 1 MB", S("in", "if.if", "left=%CurrentItem.Size%|op=gt|right=1", S("i", "file.info", "file=%CurrentItem%"))), w => w.Contains("no effect"));
    }

    [Fact]
    public void A_file_name_in_the_target_becomes_a_rename()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
        var l = Change(o, "Setze das Datum von heute vor den Namen der kopierten Datei", """{"do":"change","step":3,"params":{"target":"D:\\Out\\%format(today(), 'yyyy-MM-dd')%_%CurrentItem.Name%"}}""").Steps[1].Children!;
        Assert.Equal((@"D:\Out", "file.rename", "%CopiedFiles%", "prefix", "%format(today(), 'yyyy-MM-dd')%_"), (l[0].Params["target"], l[1].Action, l[1].Params["files"], l[1].Params["mode"], l[1].Params["text"]));
        Assert.Equal("a(b)", Order(Change(Open(S("a", "loop.foreach", "list=%X%", S("b", "file.copy", @"source=%CurrentItem%|target=D:\%CurrentItem.Name%"))), "Mach nichts", "").Steps));
    }

    [Fact]
    public void How_many_were_copied_is_counted()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
        var l = Change(o, "Zeig am Ende, wie viele es waren", """{"do":"insert","place":"after","step":2,"steps":[{"action":"dialog.message","params":{"text":"%CopiedFiles.Count% kopiert"}}]}""").Steps;
        Assert.Equal("a var.set b(c var.increase) dialog.message", Order(l));
        Assert.Equal("%Count% kopiert", l[3].Params["text"]);
    }

    [Theory]
    [InlineData("Füge danach eine Meldung mit dem Text Läuft ein", "Läuft ein", "Läuft")]
    [InlineData("Zeig danach die Meldung Steig ein", "Steig ein", "Steig ein")]
    public void The_end_of_a_split_verb_is_no_text(string wish, string text, string right) =>
        Assert.Equal(right, Change(Four(), wish, """{"do":"insert","place":"after","step":4,"steps":[{"action":"dialog.message","params":{"text":"TEXT"}}]}""".Replace("TEXT", text)).Steps[4].Params["text"]);

    [Theory]
    [InlineData("Setze das Datum vor den Namen der kopierten Datei", "%CopiedFiles%")]
    [InlineData("Setze danach bei der Originaldatei alt_ davor", "%CurrentItem%")]
    public void After_copying_the_copy_gets_the_new_name(string wish, string files)
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
        Assert.Equal(files, Change(o, wish, """{"do":"insert","place":"after","step":3,"steps":[{"action":"file.rename","params":{"files":"%CurrentItem%","mode":"prefix","text":"alt_"}}]}""").Steps[1].Children![1].Params["files"]);
    }

    [Fact]
    public void Slashes_in_a_path_are_the_same_place()
    {
        var o = Open(S("a", "file.copy", "source=C:/x/nahmen.txt|target=D:/Z"));
        Assert.Empty(Change(o, @"Der Flow ist gescheitert: Datei nicht gefunden: C:\x\nahmen.txt. Sie heißt namen.txt, schreib danach nach C:/x/log.txt", """{"do":"change","step":1,"params":{"source":"C:/x/namen.txt"}},{"do":"insert","place":"after","step":1,"steps":[{"action":"file.write","params":{"file":"C:/x/log.txt","text":"ok"}}]}""").Wrong);
    }

    [Fact]
    public void Variables_written_almost_right_are_mended()
    {
        var o = Open(S("a", "folder.files", "folder=C:/In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", "source=%CurrentItem%|target=D:/Out")));
        var l = Change(o, "Setze das Datum von heute vor den Namen der kopierten Datei", """{"do":"change","step":3,"params":{"target":"D:/Out/%format(today(), 'yyyy-MM-dd')%-%CurrentItem%.FileName"}}""").Steps[1].Children!;
        Assert.Equal((@"D:\Out", "prefix", "%format(today(), 'yyyy-MM-dd')%-"), (l[0].Params["target"], l[1].Params["mode"], l[1].Params["text"]));
        var made = Show(AiFlow.Read("""{"steps":[{"action":"file.readCsv","params":{"file":"C:\\k.csv"}},{"action":"var.set","params":{"name":"N","value":"0"}},{"action":"loop.foreach","params":{"list":"CSVTable"},"steps":[{"action":"var.increase","params":{"name":"N"}}]}],"text":""}""", [], [], true, @"Zähle die Zeilen in C:\k.csv").Answer.Steps);
        Assert.Contains("loop.foreach{list=%CSVTable%}", made);
        made = Show(AiFlow.Read("""{"steps":[{"action":"file.read","params":{"file":"C:\\n.txt","as":"list"}},{"action":"loop.foreach","params":{"list":"%FileContents%"},"steps":[{"action":"var.set","params":{"name":"Goal","value":"C:/K/%CurrentItem%"}},{"action":"folder.create","params":{"folder":"%Goal%","name":"%CurrentItem%"}}]}],"text":""}""", [], [], true, @"Erstelle für jeden Namen in C:\n.txt einen Ordner unter C:/K").Answer.Steps);
        Assert.Contains("folder.create{folder=C:/K|name=%CurrentItem%}", made);
    }

    [Fact]
    public void Text_that_was_forgotten_never_empties_a_file()
    {
        string Made(string steps, string wish) => Show(AiFlow.Read("{\"steps\":[" + steps + "],\"text\":\"\"}", [], [], true, wish).Answer.Steps);
        Assert.Contains("text=%FileContents%", Made("""{"action":"file.read","params":{"file":"C:\\h.txt"}},{"action":"text.replace","params":{"find":"Hallo","with":"Moin"}},{"action":"file.write","params":{"file":"C:\\h.txt","text":"%Replaced%"}}""", @"Ersetze in C:\h.txt jedes Hallo durch Moin"));
        Assert.Equal("folder.folders{folder=C:\\P} var.set{name=Result|value=} loop.foreach{list=%Folders%}(text.append{text=%Result%|line=%CurrentItem.Name%}) file.write{file=C:\\f.txt|text=%Result%}",
            Made("""{"action":"folder.folders","params":{"folder":"C:\\P"}},{"action":"loop.foreach","params":{"list":"%Folders%"},"steps":[{"action":"text.append","params":{"text":"%CurrentItem.Name%","line":"true"}}]},{"action":"file.write","params":{"file":"C:\\f.txt","text":"%Result%"}}""", @"Make a list of all subfolders of C:\P and save it as C:\f.txt"));
        Assert.Contains("value=%CSVTable%|cell=A1|header=true", Made("""{"action":"file.readCsv","params":{"file":"C:\\k.csv"}},{"action":"excel.open","params":{"mode":"new"}},{"action":"loop.foreach","params":{"list":"%CSVTable%"},"steps":[{"action":"excel.append","params":{"excel":"%Excel%","value":"%CurrentItem%"}}]},{"action":"excel.save","params":{"file":"C:\\t.xlsx"}}""", @"Schreib C:\k.csv in eine neue Excel-Datei C:\t.xlsx"));
    }

    [Theory]
    [InlineData("%T% %upper(%CurrentItem.Name%)%", "%T% %upper(CurrentItem.Name)%")]
    [InlineData("%upper(%CurrentItem%)", "%upper(CurrentItem)%")]
    [InlineData("upper(%CurrentItem%)", "%upper(CurrentItem)%")]
    [InlineData("Groß (%T%) 5 %%", "Groß (%T%) 5 %%")]
    [InlineData("%upper(A)% und %lower(B)%", "%upper(A)% und %lower(B)%")]
    public void Percent_signs_inside_a_function_go(string text, string right) =>
        Assert.Equal(right, Change(Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "var.set", "name=T|value=x"))), "Alles in Großbuchstaben", """{"do":"change","step":3,"params":{"value":"TEXT"}}""".Replace("TEXT", text)).Steps[1].Children![0].Params["value"]);

    [Fact]
    public void Fields_come_from_the_object_not_its_text() =>
        Assert.Contains("text=%JsonObject['temperature']%", Show(AiFlow.Read("""{"steps":[{"action":"http.request","params":{"url":"https://x.de"},"outputs":{"WebServiceResponse":"W"}},{"action":"json.parse","params":{"json":"%W%"}},{"action":"dialog.message","params":{"text":"%W['temperature']%"}}],"text":""}""", [], [], true, "Zeig die temperature von https://x.de").Answer.Steps));

    [Fact]
    public void Only_some_puts_the_condition_around_the_steps()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.info", "file=%CurrentItem%"), S("d", "file.write", @"file=C:\s.txt|text=%CurrentItem.Name%|mode=append")));
        Assert.Equal("a b(c if.if(d))", Order(Change(o, "Only files larger than 1 MB", """{"do":"insert","place":"after","step":4,"steps":[{"action":"if.if","params":{"left":"%File.Size%","op":"gt","right":"1048576"},"steps":[{"action":"file.info","params":{"file":"%CurrentItem%"}}]}]}""").Steps));
    }

    [Fact]
    public void An_empty_condition_before_the_steps_is_put_around_them()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.info", "file=%CurrentItem%"), S("d", "var.set", "name=N|value=%CurrentItem.Name%"), S("e", "file.write", @"file=C:\s.txt|text=%N%|mode=append")));
        var (steps, wrong) = Change(o, "Nur Dateien, die größer als 100 Bytes sind", """{"do":"wrap","step":3,"with":{"action":"if.if","params":{"left":"%File.Size%","op":"gt","right":"100"}}}""");
        Assert.Equal("a b(c if.if(d e))", Order(steps)); Assert.Empty(wrong);
        // The same without the word "only" stays as it is.
        Assert.NotEmpty(Change(o, "Prüfe, ob die Datei größer als 100 Bytes ist", """{"do":"wrap","step":3,"with":{"action":"if.if","params":{"left":"%File.Size%","op":"gt","right":"100"}}}""").Wrong);
    }

    [Theory]
    [InlineData("liste.csv", "%CurrentItem.Name%,%CurrentItem.Size%", "text=Name,Size")]
    [InlineData("liste.txt", "%CurrentItem.Name%", "text=|newline=false")]
    public void The_name_of_a_list_is_no_first_line(string file, string line, string first) =>
        Assert.Contains(first, Show(AiFlow.Read("""{"steps":[{"action":"folder.files","params":{"folder":"C:\\In"}},{"action":"file.write","params":{"file":"C:\\FILE","text":"Files"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"file.write","params":{"file":"C:\\FILE","text":"LINE","mode":"append"}}]}],"text":""}""".Replace("FILE", file).Replace("LINE", line), [], [], true, @"Schreib alle Dateien aus C:\In nach C:\" + file).Answer.Steps));

    [Fact]
    public void Rows_are_collected_in_a_list()
    {
        var l = AiFlow.Read("""{"steps":[{"action":"file.readCsv","params":{"file":"C:\\a.csv"}},{"action":"var.set","params":{"name":"%Rows%","value":""}},{"action":"loop.foreach","params":{"list":"%CSVTable%"},"steps":[{"action":"list.add","params":{"list":"%Rows%","item":"%CurrentItem%"}}]},{"action":"file.writeCsv","params":{"table":"%Rows%","file":"C:\\b.csv"}}],"text":""}""", [], [], true, @"Lies C:/a.csv und schreib alle Zeilen nach C:/b.csv").Answer.Steps;
        Assert.Equal(("list.create", "Rows"), (l[1].Action, l[1].Outputs!["List"]));
    }

    [Fact]
    public void A_condition_nobody_asked_for_goes()
    {
        const string answer = """{"steps":[{"action":"file.copy","params":{"source":"C:\\a.txt","target":"D:\\Ziel"}},{"action":"folder.if","params":{"folder":"D:\\Ziel","state":"missing"},"steps":[{"action":"folder.copy","params":{"source":"C:\\","target":"D:\\Ziel"}}]}],"text":""}""";
        Assert.Equal("file.copy", Assert.Single(AiFlow.Read(answer, [], [], true, @"Kopiere die Datei C:\a.txt nach D:\Ziel").Answer.Steps).Action);
    }

    [Fact]
    public void Hidden_values_stay_hidden_in_what_goes_back_to_the_model()
    {
        var o = Open(S("v", "var.set", "name=Jahr|value=2026"), S("a", "http.request", "url=https://x.de|user=u|password=geheim%Jahr%|headers=X-Api-Key: abc123%Jahr%"));
        var wrong = string.Join("\n", Change(o, "Entferne Schritt 1", """{"do":"remove","step":1}""").Wrong);
        Assert.Contains("password", wrong); Assert.Contains("headers", wrong);
        Assert.DoesNotContain("geheim", wrong); Assert.DoesNotContain("abc123", wrong);
        // A copy has the same mistakes as the step it comes from, and they are new.
        wrong = string.Join("\n", Change(Open(S("a", "http.request", "url=https://x.de|user=u|password=ge%heim%1")), "Kopier den Schritt", """{"do":"copy","step":1,"place":"after","to":1}""").Wrong);
        Assert.DoesNotContain("heim", wrong);
    }

    [Theory]
    [InlineData("Nur PDFs bitte", "eq", "a b(if.if(c))", "eq")]
    [InlineData("Lass die PDF-Dateien weg", "eq", "a b(if.if(loop.next) c)", "eq")]
    [InlineData("Ignore the pdfs", "ne", "a b(if.if(c))", "ne")]
    public void A_condition_with_a_step_that_does_nothing_is_put_around_the_copying(string wish, string op, string order, string then)
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
        var l = Change(o, wish, """{"do":"insert","place":"after","step":3,"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Extension%","op":"OP","right":".pdf"},"steps":[{"action":"file.rename","params":{"files":"%CurrentItem%","mode":"replace","text":"a","with":"a"}}]}]}""".Replace("OP", op)).Steps;
        Assert.Equal(order, Order(l)); Assert.Equal(then, l[1].Children![0].Params.GetValueOrDefault("op") ?? "eq");
    }

    [Fact]
    public void Skipping_one_entry_never_loses_the_step()
    {
        var o = Open(S("a", "file.read", @"file=C:\n.txt|as=list"), S("b", "loop.foreach", "list=%FileContents%", S("c", "file.write", @"file=C:\p.txt|text=%CurrentItem%|mode=append")));
        var (l, wrong) = Change(o, "Skip the name Ben", """{"do":"replace","step":3,"steps":[{"action":"if.if","params":{"left":"%CurrentItem%","op":"eq","right":"Ben"},"steps":[{"action":"flow.log","params":{"text":"Ben"}}]}]}""");
        Assert.NotEmpty(wrong); Assert.Contains("c", Order(l));
    }

    [Fact]
    public void The_path_of_a_file_never_ends_up_inside_another_path()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
        Assert.Equal(@"D:\Out\%CurrentItem.Name%", Change(o, "Kopiere nur, was es in D:/Out noch nicht gibt", """{"do":"wrap","step":3,"to":3,"with":{"action":"file.if","params":{"file":"D:\\Out\\%CurrentItem%","state":"missing"}}}""").Steps[1].Children![0].Params["file"]);
        // The entries of a text file are no paths.
        Assert.Contains(@"folder=C:\K\%CurrentItem%", Show(AiFlow.Read("""{"steps":[{"action":"file.read","params":{"file":"C:\\n.txt","as":"list"}},{"action":"loop.foreach","params":{"list":"%FileContents%"},"steps":[{"action":"folder.empty","params":{"folder":"C:\\K\\%CurrentItem%"}}]}],"text":""}""", [], [], true, @"Leere für jeden Namen in C:\n.txt den Ordner unter C:\K").Answer.Steps));
    }

    [Theory]
    [InlineData("%CurrentItem['Name'] (%CurrentItem['Ort'])%", "%CurrentItem['Name']% (%CurrentItem['Ort']%)")]
    [InlineData("10% für %CurrentItem['Name']%", "10%% für %CurrentItem['Name']%")]
    [InlineData("%CurrentItem['Name']% (%CurrentItem['Ort']%)", "%CurrentItem['Name']% (%CurrentItem['Ort']%)")]
    public void Percent_signs_around_several_columns_are_put_right(string text, string right)
    {
        var o = Open(S("a", "file.readCsv", @"file=C:\k.csv"), S("b", "loop.foreach", "list=%CSVTable%", S("c", "flow.log", "text=x")));
        Assert.Equal(right, Change(o, "Schreib Name und Ort", """{"do":"change","step":3,"params":{"text":"TEXT"}}""".Replace("TEXT", text)).Steps[1].Children![0].Params["text"]);
    }

    [Theory]
    [InlineData("Wenn C:/a.txt da ist, kopiere C:/a.txt nach D:/Z, sonst nichts", false)]
    [InlineData("If C:/a.txt exists copy C:/a.txt to D:/Z, otherwise do nothing", false)]
    [InlineData("Wenn C:/a.txt da ist, kopiere C:/a.txt nach D:/Z, sonst zeig eine Meldung", true)]
    public void Otherwise_nothing_needs_no_steps(string wish, bool asked)
    {
        Assert.Equal(asked, AiFlow.Forgotten(wish, [S("a", "file.if", "file=C:/a.txt", S("b", "file.copy", "source=C:/a.txt|target=D:/Z"))]).Any(w => w.Contains("otherwise")));
        Assert.Equal(asked, Change(Open(S("b", "file.copy", "source=C:/a.txt|target=D:/Z")), wish, """{"do":"wrap","step":1,"to":1,"with":{"action":"file.if","params":{"file":"C:/a.txt"}}}""").Wrong.Any(w => w.Contains("otherwise")));
    }

    [Theory]
    [InlineData("Starte notepad, falls es nicht läuft", true)]
    [InlineData("If notepad is not running, start it", true)]
    [InlineData("Wenn notepad läuft, starte es noch einmal", false)]
    public void A_program_is_started_when_it_does_not_run(string wish, bool stopped) =>
        Assert.Equal(stopped, Show(AiFlow.Read("""{"steps":[{"action":"system.ifProcess","params":{"process":"notepad","state":"running"},"steps":[{"action":"system.run","params":{"app":"notepad.exe"}}]}],"text":""}""", [], [], true, wish).Answer.Steps).Contains("state=stopped"));

    [Fact]
    public void A_new_workbook_gets_its_name_when_it_is_saved() =>
        Assert.Contains(@"excel.save{file=C:\neu.xlsx", Show(AiFlow.Read("""{"steps":[{"action":"excel.open","params":{"mode":"new","file":"C:\\neu.xlsx"}},{"action":"excel.write","params":{"value":"Hallo","cell":"A1"}},{"action":"excel.save","params":{}}],"text":""}""", [], [], true, @"Schreib Hallo in eine neue Excel-Datei C:\neu.xlsx").Answer.Steps));

    [Fact]
    public void The_number_of_an_entry_is_counted()
    {
        var (a, wrong) = AiFlow.Read("""{"steps":[{"action":"file.read","params":{"file":"C:\\n.txt","as":"list"}},{"action":"loop.foreach","params":{"list":"%FileContents%"},"steps":[{"action":"file.write","params":{"file":"C:\\o.txt","text":"%LoopIndex%. %CurrentItem%","mode":"append"}}]}],"text":""}""", [], [], true, @"Nummeriere die Zeilen aus C:\n.txt und schreib sie nach C:\o.txt");
        Assert.Empty(wrong);
        Assert.Equal("file.read var.set loop.foreach(var.increase file.write)", Order(a.Steps));
        Assert.Equal("%Number%. %CurrentItem%", a.Steps[2].Children![1].Params["text"]);
    }

    [Theory]
    [InlineData("%L% + %CurrentItem['Name']% ")]
    [InlineData(@"%L%\\n%CurrentItem['Name']%")]
    [InlineData("%L + CurrentItem['Name']%")]
    public void Texts_are_collected_line_by_line(string value) =>
        Assert.Contains("text.append{text=%L%|line=%CurrentItem['Name']%}", Show(AiFlow.Read("""{"steps":[{"action":"file.readCsv","params":{"file":"C:\\k.csv"}},{"action":"var.set","params":{"name":"L","value":""}},{"action":"loop.foreach","params":{"list":"%CSVTable%"},"steps":[{"action":"var.set","params":{"name":"L","value":"VALUE"}}]},{"action":"dialog.message","params":{"text":"%L%"}}],"text":""}""".Replace("VALUE", value), [], [], true, @"Zeig alle Namen aus C:\k.csv").Answer.Steps));

    [Theory]
    [InlineData("h.txt")]
    [InlineData("neu.txt")]
    public void A_file_written_back_gets_no_extra_line(string to) =>
        Assert.Contains("newline=false", Show(AiFlow.Read("""{"steps":[{"action":"file.read","params":{"file":"C:\\h.txt"}},{"action":"text.replace","params":{"text":"%FileContents%","find":"a","with":"b"}},{"action":"file.write","params":{"file":"C:\\TO","text":"%Replaced%"}}],"text":""}""".Replace("TO", to), [], [], true, @"Ersetze in C:\h.txt a durch b, nach C:\" + to).Answer.Steps));

    [Fact]
    public void A_status_that_is_checked_does_not_stop_the_flow_before() =>
        Assert.DoesNotContain("fail=true", Show(AiFlow.Read("""{"steps":[{"action":"http.request","params":{"url":"https://x.de","fail":"true"}},{"action":"if.if","params":{"left":"%StatusCode%","op":"ne","right":"200"},"steps":[{"action":"dialog.message","params":{"text":"Fehler"}}]}],"text":""}""", [], [], true, "Ruf https://x.de auf und zeig Fehler, wenn der Status nicht 200 ist").Answer.Steps));

    [Fact]
    public void A_target_given_by_a_variable_is_a_folder_too()
    {
        var made = Show(AiFlow.Read("""{"steps":[{"action":"var.set","params":{"name":"Goal","value":"C:\\B\\k_backup.csv"}},{"action":"file.copy","params":{"source":"C:\\k.csv","target":"%Goal%"}}],"text":""}""", [], [], true, @"Copy C:\k.csv to C:\B\k_backup.csv").Answer.Steps);
        Assert.Contains(@"target=C:\B}", made); Assert.Contains("mode=name|text=k_backup.csv", made);
    }

    [Fact]
    public void All_names_in_one_message_are_shown_once()
    {
        var made = AiFlow.Read("""{"steps":[{"action":"file.read","params":{"file":"C:\\n.txt","as":"list"}},{"action":"loop.foreach","params":{"list":"%FileContents%"},"steps":[{"action":"dialog.message","params":{"text":"%FileContents%"}}]}],"text":""}""", [], [], true, @"Zeig alle Namen aus C:\n.txt zusammen in einer Meldung").Answer.Steps;
        Assert.Equal("file.read dialog.message", Order(made));
        var o = Open(S("a", "file.read", @"file=C:\n.txt|as=list"), S("b", "loop.foreach", "list=%FileContents%", S("c", "dialog.message", "text=%CurrentItem%")));
        Assert.Equal("a c", Order(Change(o, "Nicht einzeln, sondern alle zusammen in einer Meldung", """{"do":"change","step":3,"params":{"text":"Alle: %FileContents%"}}""").Steps));
    }

    [Fact]
    public void What_the_wish_names_and_the_flow_misses_is_sent_back()
    {
        List<string> Wrong(string wish, params Step[] l) => [.. AiFlow.Forgotten(wish, [.. l]), .. AiFlow.Slips(wish, AiFlow.All(l.ToList()), [], [])];
        Assert.Contains(Wrong(@"Kopiere alle jpg und png aus C:\B nach D:\Z", S("a", "folder.files", @"folder=C:\B"), S("b", "file.copy", @"source=%Files%|target=D:\Z")), w => w.Contains("jpg") && w.Contains("png"));
        Assert.Contains(Wrong("x", S("a", "var.set", "name=%CurrentItem.UpperName%|value=1")), w => w.Contains("no name for a variable"));
        Assert.Contains(Wrong("Wenn der Ordner leer ist, zeig Nichts zu tun und hör auf", S("a", "folder.files", @"folder=C:\B"), S("b", "if.if", "left=%Files.Count%|op=eq|right=0", S("c", "dialog.message", "text=Nichts zu tun"))), w => w.Contains("flow.stop"));
        Assert.Contains(Wrong(@"Kopiere alles nach D:\Z", S("a", "folder.files", @"folder=D:\Z"), S("b", "file.copy", @"source=%Files%|target=D:\Z")), w => w.Contains("same folder"));
        Assert.DoesNotContain(Wrong(@"Undo the message and write a line to C:\d.txt instead", S("a", "file.write", @"file=C:\d.txt|text=x")), w => w.Contains("Nothing shows"));
    }

    [Fact]
    public async Task What_could_not_be_cleared_up_is_said()
    {
        AiChat chat = (_, _, schema, _) => Task.FromResult(schema["properties"]!["steps"]!["items"]!["type"]?.ToString() == "string" ? """{"steps":["copy the file"]}""" : """{"steps":[{"action":"file.copy","params":{"source":"C:\\a.txt","target":"D:\\Z"}}],"text":"ok"}""");
        Assert.NotEmpty((await AiFlow.Small(chat, @"Kopiere C:\a.txt nach D:\Z und C:\b.txt nach E:\Y", "", [], [], _ => { }, default)).Notes);
        Assert.Empty((await AiFlow.Small(chat, @"Kopiere C:\a.txt nach D:\Z", "", [], [], _ => { }, default)).Notes);
    }

    [Theory]
    [InlineData("Lösch die Wartezeit und zeig am Ende Fertig", 3)]
    [InlineData("Lösch die Wartezeit", 2)]
    public async Task The_second_half_of_a_wish_is_asked_for_again(string wish, int calls)
    {
        var n = 0;
        AiChat chat = (_, _, _, _) => Task.FromResult(n++ == 0 ? """{"about":"flow","changes":["remove step 4"]}""" : """{"changes":[{"do":"remove","step":4}],"text":"ok"}""");
        await AiFlow.Edit(chat, wish, "", Four(), [], [], _ => { }, default);
        Assert.Equal(calls, n);
    }

    [Fact]
    public void Endings_by_another_name_work_too()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
        var test = Change(o, "Ohne jpg", """{"do":"wrap","step":3,"to":3,"with":{"action":"if.if","params":{"left":"%CurrentItem.FileExtension%","op":"ne","right":"jpg"}}}""").Steps[1].Children![0];
        Assert.Equal(("%CurrentItem.Extension%", ".jpg"), (test.Params["left"], test.Params["right"]));
    }

    [Fact]
    public void A_new_name_for_the_copy_does_not_replace_the_copying()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
        var l = Change(o, "mach das die datein im ziel ein datum vorne dran haben", """{"do":"replace","step":3,"steps":[{"action":"file.rename","params":{"files":"%CurrentItem%","mode":"prefix","text":"2026_"}}]}""").Steps;
        Assert.Equal("a b(c file.rename)", Order(l)); Assert.Equal("%CopiedFiles%", l[1].Children![1].Params["files"]);
        Assert.Equal("a b(file.rename)", Order(Change(o, "Statt zu kopieren soll 2026_ vor den Namen", """{"do":"replace","step":3,"steps":[{"action":"file.rename","params":{"files":"%CurrentItem%","mode":"prefix","text":"2026_"}}]}""").Steps));
    }

    [Fact]
    public void Asking_first_keeps_what_the_other_steps_need()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
        Assert.Equal("dialog.folder a b(c)", Order(Change(o, "Ask me for the target folder first and use it", """{"do":"replace","step":1,"steps":[{"action":"dialog.folder","params":{"title":"Target"}}]}""").Steps));
        Assert.Contains(AiFlow.Slips("Ask me for the folder", [S("x", "dialog.folder", "title=Target"), S("y", "file.copy", @"source=C:\a|target=D:\Out")], [], []), w => w.Contains("no step uses"));
        Assert.DoesNotContain(AiFlow.Slips("Ask me for the folder", [S("x", "dialog.folder", "title=Target"), S("y", "file.copy", @"source=C:\a|target=%SelectedFolder%")], [], []), w => w.Contains("no step uses"));
    }

    [Fact]
    public void Steps_that_come_before_their_values_are_sent_back()
    {
        var o = Open(S("a", "file.readCsv", @"file=C:\k.csv"), S("b", "loop.foreach", "list=%CSVTable%", S("c", "flow.log", "text=%CurrentItem%")));
        Assert.Contains(Change(o, "Vertausche die Schritte", """{"do":"move","step":2,"place":"before","to":1}""").Wrong, w => w.Contains("CSVTable"));
        Assert.Contains(AiFlow.Slips("Sortier vorher", [S("s", "table.sort", "table=%CSVTable%|column=x"), S("a", "file.readCsv", @"file=C:\k.csv")], ["a"], []), w => w.Contains("CSVTable") && w.Contains("later step"));
        // The same flow, already wrong before: that is not what the wish is about.
        o = Open(S("b", "flow.log", "text=%CSVTable%"), S("a", "file.readCsv", @"file=C:\k.csv"), S("d", "flow.wait", "seconds=1"));
        Assert.Empty(Change(o, "Warte 2 Sekunden", """{"do":"change","step":3,"params":{"seconds":"2"}}""").Wrong);
    }

    [Fact]
    public async Task A_planned_kind_of_step_has_to_be_there()
    {
        var n = 0; var asked = "";
        AiChat chat = (_, turns, _, _) => { asked = turns[^1].Text; return Task.FromResult(n++ == 0 ? """{"about":"flow","changes":["change step 1 from file.copy to file.move"]}""" : n < 3 ? """{"changes":[{"do":"change","step":1,"params":{"target":"D:\\Y"}}],"text":"ok"}""" : """{"changes":[{"do":"replace","step":1,"steps":[{"action":"file.move","params":{"source":"C:\\a.txt","target":"D:\\Z"}}]}],"text":"ok"}"""); };
        var a = await AiFlow.Edit(chat, "Move it instead of copying", "", Open(S("a", "file.copy", @"source=C:\a.txt|target=D:\Z")), [], [], _ => { }, default);
        Assert.Contains("file.move", asked); Assert.Equal("file.move", a.Edited!.Main.Steps[0].Action);
    }

    [Theory]
    [InlineData("after", 3)]
    [InlineData("inside", 2)]
    public void The_steps_inside_two_conditions_are_the_ones_that_were_there(string place, int step)
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
        Assert.Equal("a b(if.if(if.if(c)))", Order(Change(o, "Fotos ignorieren, also jpg und png", """{"do":"insert","place":"PLACE","step":0,"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Name%","op":"notContains","right":".jpg"},"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Name%","op":"notContains","right":".png"},"steps":[{"action":"file.copy","params":{"source":"%CurrentItem%","target":"D:\\Out"}}]}]}]}""".Replace("PLACE", place).Replace("\"step\":0", "\"step\":" + step)).Steps));
    }

    [Fact]
    public void An_archive_is_moved_as_a_file() =>
        Assert.Contains(@"file.move{source=C:\%Z%|target=C:\S}", Show(AiFlow.Read("""{"steps":[{"action":"var.set","params":{"name":"Z","value":"heute.zip"}},{"action":"zip.create","params":{"files":"C:\\E","archive":"C:\\%Z%"}},{"action":"folder.move","params":{"source":"C:\\%Z%","target":"C:\\S"}}],"text":""}""", [], [], true, @"Pack C:\E als Zip nach C:\S").Answer.Steps));

    [Fact]
    public void The_first_of_a_sorted_list_is_taken() =>
        Assert.Contains("var.set{name=N|value=%Files[0]%} file.copy", Show(AiFlow.Read("""{"steps":[{"action":"folder.files","params":{"folder":"C:\\E","sort":"modified","desc":"true"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"var.set","params":{"name":"N","value":"%CurrentItem%"}}]},{"action":"file.copy","params":{"source":"%N%","target":"C:\\L"}}],"text":""}""", [], [], true, @"Copy the newest file from C:\E to C:\L").Answer.Steps));

    [Theory]
    [InlineData("Change the message to All done and wait 1 second before it", "a flow.wait b")]
    [InlineData("Change the message to All done and wait 1 second after it", "a b flow.wait")]
    public void Waiting_before_something_is_not_the_last_step(string wish, string order) =>
        Assert.Equal(order, Order(Change(Open(S("a", "flow.log", "text=x"), S("b", "dialog.message", "text=Kopiert")), wish, """{"do":"change","step":2,"params":{"text":"All done"}},{"do":"insert","place":"after","step":2,"steps":[{"action":"flow.wait","params":{"seconds":"1"}}]}""").Steps));

    [Fact]
    public void The_sentence_for_the_user_has_an_end() =>
        Assert.Equal(400, (int)AiFlow.TightSchema([Host.Actions.Find("file.read")!])["properties"]!["text"]!["maxLength"]!);

    [Theory]
    [InlineData("A\\n%X%\\nB", "A\n%X%\nB")]
    [InlineData("%X%\\n", "%X%\n")]
    [InlineData("C:\\Neu\\n%X%", "C:\\Neu\\n%X%")]
    [InlineData("%X%\\neu.txt", "%X%\\neu.txt")]
    public void A_line_break_in_a_text_is_a_line_break(string text, string right) =>
        Assert.Equal(right, Change(Open(S("a", "var.set", "name=X|value=1"), S("b", "flow.log", "text=x")), "Ändere den Text", """{"do":"change","step":2,"params":{"text":TEXT}}""".Replace("TEXT", System.Text.Json.JsonSerializer.Serialize(text))).Steps[1].Params["text"]);

    [Fact]
    public void Instead_of_the_message_means_its_place()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")), S("d", "dialog.message", "text=Kopiert"));
        string With(string text) => Order(Change(o, @"Remove the message and write a line to C:\d.txt instead", """{"do":"remove","step":4},{"do":"insert","place":"after","step":3,"steps":[{"action":"file.write","params":{"file":"C:\\d.txt","text":"TEXT"}}]}""".Replace("TEXT", text)).Steps);
        Assert.Equal("a b(c) file.write", With("Done")); Assert.Equal("a b(c file.write)", With("%CurrentItem.Name%"));
    }
}
