using System.Text.Json;
using AblaufPilot.App;

namespace AblaufPilot.Tests;

public class AppTests
{
    public AppTests() => L.Lang = "de";

    [Fact]
    public void AnAnswerBecomesATreeAndNonsenseIsLeftOut()
    {
        var (a, wrong) = AiFlow.Read("""
            {"text":"Ok","variables":[{"name":"%Ordner%","default":"C:\\x"},{"name":" ","default":""}],"steps":[
             {"action":"loop.foreach","depth":0,"params":[{"name":"LIST","value":"%Files%"}],"outputs":[{"name":"CurrentItem","value":"%Datei%"}]},
             {"action":"if.if","depth":1,"params":[{"name":"left","value":"%Datei%"},{"name":"op","value":"quatsch"}],"outputs":[]},
             {"action":"flow.log","depth":2,"params":[{"name":"text","value":"a"}],"outputs":[]},
             {"action":"if.else","depth":1,"params":[],"outputs":[]},
             {"action":"gibt.esnicht","depth":2,"params":[],"outputs":[]},
             {"action":"file.delete","depth":0,"params":[],"outputs":[]}]}
            """, [], []);
        Assert.Equal(["loop.foreach", "file.delete"], a.Steps.Select(s => s.Action));
        Assert.Equal("%Files%", a.Steps[0].Params["list"]);
        Assert.Equal("Datei", a.Steps[0].Outputs!["CurrentItem"]);
        Assert.Equal(["if.if", "if.else"], a.Steps[0].Children!.Select(s => s.Action));
        Assert.False(a.Steps[0].Children![0].Params.ContainsKey("op"));
        Assert.Equal("flow.comment", a.Steps[0].Children![1].Children!.Single().Action);
        Assert.Equal("Ordner", Assert.Single(a.Variables).Name);
        Assert.Contains(wrong, w => w.StartsWith("#2 if.if, op")); Assert.Contains(wrong, w => w.Contains("gibt.esnicht")); Assert.Contains(wrong, w => w.EndsWith("Only folder.files creates it."));
        Assert.Equal(wrong.Count, a.Notes.Count);
        Assert.True(a.Risky);
        Assert.Throws<FlowException>(() => AiFlow.Read("Gern! Hier ist dein Flow", [], []));
    }

    [Fact]
    public void ARequestCanBeShownBeforeItIsSent()
    {
        var m = new Ai(() => new() { Provider = "ollama", Model = "x", Url = "http://localhost:11434" }).Prepare("Zeig eine Meldung", null, []);
        var json = JsonSerializer.Serialize(m, Paths.Json);
        Assert.Contains("Zeig eine Meldung", json); Assert.DoesNotContain("\"task\"", json);
        Assert.False(m.External);
    }

    [Fact]
    public void TheExamplesForModelsAreFlawless()
    {
        foreach (var e in AiFlow.Examples)
        {
            var flaws = new List<Flaw>();
            var f = new Flow { Name = "x", Subflows = [new() { Name = "Main", Steps = FlatFlow.Build(Lab.Reg, e.Steps, flaws) }] };
            Assert.True(flaws.Count == 0, e.Wish + ": " + string.Join("; ", flaws));
            var bad = Validator.Check(Lab.Reg, f, []).Where(i => i.Level == "error").ToList();
            Assert.True(bad.Count == 0, e.Wish + ": " + string.Join("; ", bad));
        }
    }

    [Fact]
    public void ARenamedFileIsFollowed()
    {
        var (a, wrong) = AiFlow.Read("""
            {"steps":[{"action":"folder.files","params":{"folder":"C:\\x"}},{"action":"date.now","params":{}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[
              {"action":"var.set","params":{"name":"Neu","value":"%CurrentDateTime%.fromDate(yyyy-MM-dd)"}},
              {"action":"var.set","params":{"name":"Name","value":"%Neu%_%CurrentItem.Name"}},
              {"action":"file.rename","params":{"files":"%CurrentItem%","text":"%Name%"}},
              {"action":"pdf.text","params":{"file":"%CurrentItem%"}},
              {"action":"file.move","params":{"source":"%CurrentItem%","target":"C:\\y"}},
              {"action":"file.delete","params":{"files":"%CurrentItem%"}}]}],"text":"Ok"}
            """, [], [], true);
        Assert.Empty(wrong);
        var s = a.Steps[2].Children!;
        Assert.Equal("%format(CurrentDateTime, 'yyyy-MM-dd')%", s[0].Params["value"]);
        Assert.Equal("%Neu%_%CurrentItem.Name%", s[1].Params["value"]);
        Assert.Equal(["%RenamedFiles[0]%", "%RenamedFiles%", "%MovedFiles%"], [s[3].Params["file"], s[4].Params["source"], s[5].Params["files"]]);
    }

    [Fact]
    public async Task ASmallModelIsLedAndCorrected()
    {
        var asked = new List<(string Text, string Schema)>();
        var answers = new Queue<string>([
            """{"steps":["check if the file exists","move the file","otherwise show a message"]}""",
            // forgets the other half, writes the property outside the percent signs and runs in circles
            """{"steps":[{"action":"file.if","params":{"file":"C:\\a.txt"},"steps":[{"action":"file.move","params":{"source":"C:\\a.txt","target":"D:\\x"}},{"action":"flow.log","params":{"text":"%Fil%.Name"}},{"action":"flow.log","params":{"text":"%Fil%.Name"}},{"action":"flow.log","params":{"text":"%Fil%.Name"}}]}],"text":"Ok"}""",
            """{"steps":[{"action":"file.if","params":{"file":"C:\\a.txt"},"steps":[{"action":"file.move","params":{"source":"C:\\a.txt","target":"D:\\x"}},{"action":"loop.next","params":{}}],"else":[{"action":"dialog.message","params":{"text":"Fehlt, %CurrentDateTime%"}}]}],"text":"Ok"}"""]);
        var stages = new List<string>();
        var a = await AiFlow.Small((s, t, f, _) => { asked.Add((t[^1].Text, f.ToJsonString())); return Task.FromResult(answers.Dequeue()); },
            "Wenn C:\\a.txt existiert, verschiebe sie nach D:\\x, sonst zeig eine Meldung", "", [], [], stages.Add, default);
        Assert.Equal(["plan", "build", "repair"], stages);
        Assert.Contains("no condition has", asked[2].Text); Assert.Contains("%Fil.Name%", asked[2].Text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(asked[2].Text, "is never set|wird nirgends gesetzt"));
        Assert.Empty(a.Notes);
        Assert.Equal(["date.now", "file.if", "if.else"], a.Steps.Select(s => s.Action));
        Assert.Equal("file.move", Assert.Single(a.Steps[1].Children!).Action);
        Assert.DoesNotContain("permanent", asked[1].Schema);
        string Exists(bool over) => AiFlow.TightSchema([Lab.Reg.Find("file.move")!], false, over).ToJsonString();
        Assert.DoesNotContain("overwrite", Exists(false)); Assert.Contains("overwrite", Exists(true));
        Assert.True(asked.Sum(x => x.Text.Length) < 24000); // fits into a small context
    }

    [Fact]
    public async Task AnswersComeFromTheManualOrNotAtAll()
    {
        L.Lang = "de";
        var q = AiHelp.Ask("Wie lege ich einen Zeitplan an?", [], "", null);
        Assert.Contains(q.Sections, s => s.Section.Slug == "ausloeser-anlegen" || s.Section.Title == "Auslöser anlegen");
        Assert.InRange(q.User.Length, 500, 16000);
        var at = q.Sections.FindIndex(s => s.Section.Title == "Auslöser anlegen") + 1;
        Task<AiReply> Say(string quote, string answer, int n) => AiHelp.Answer((_, _, _, _) => Task.FromResult(System.Text.Json.JsonSerializer.Serialize(new { quote, sections = new[] { n }, answer })), q, default);
        // The number is wrong, the quote is right: the quoted section leads.
        var r = await Say("Füll die Angaben aus und klick auf **Sichern**.", "1. Klick auf Auslöser. 2. Wähl den Flow.", at == 1 ? 2 : 1);
        Assert.True(r.Found); Assert.Equal("Auslöser anlegen", r.Places[0].Title); Assert.Equal(2, r.Text.Split('\n').Length);
        Assert.False((await Say("Zeitpläne gibt es nur im Premium-Abo mit Kreditkarte.", "Kauf das Abo.", at)).Found);
        Assert.False((await Say("", "Das geht bestimmt irgendwie.", at)).Found);

        // A short follow-up is searched together with the question before it.
        var next = AiHelp.Ask("Und nachts?", [new("Wie lege ich einen Zeitplan an?", "Unter Auslöser.")], "", null);
        Assert.Contains(next.Sections, s => s.Chapter.Id == q.Sections[at - 1].Chapter.Id); Assert.Contains("Unter Auslöser.", next.User);
        Assert.Contains(AiHelp.Ask("Was macht das hier?", [], "", "file.read").Sections, s => s.Section.Action == "file.read");
    }

    [Fact]
    public void Explaining_a_failed_step_hides_its_passwords()
    {
        var q = AiHelp.Explain(new() { Id = "a", Action = "http.request", Params = new() { ["url"] = "https://x.de", ["headers"] = "Authorization: Bearer geheim1\nAccept: text/plain", ["password"] = "geheim2" } }, "401", "");
        Assert.DoesNotContain("geheim", q.User); Assert.Contains("https://x.de", q.User); Assert.Contains("text/plain", q.User);
    }

    [Fact]
    public async Task AFailedStepIsExplainedWithItsSettingsButWithoutValuesOfVariables()
    {
        L.Lang = "de";
        var q = AiHelp.Explain(new() { Id = "a", Action = "file.read", Params = new() { ["file"] = "%Ordner%\\x.txt" } }, "Datei nicht gefunden: C:\\x.txt", "gestern ging es noch");
        Assert.Contains("%Ordner%", q.User); Assert.Contains("gestern ging es noch", q.User); Assert.Equal("file.read", q.Sections[0].Section.Action);
        var r = await AiHelp.Answer((_, _, f, _) => { Assert.DoesNotContain("quote", f.ToJsonString()); return Task.FromResult("""{"sections":[1],"answer":"Die Datei fehlt."}"""); }, q, default);
        Assert.True(r.Found); Assert.Single(r.Places);
        Assert.NotEmpty(AiHelp.Explain(null, "Zeitüberschreitung", "").User);
    }

    [Fact]
    public void EveryActionIsDescribedInBothLanguages()
    {
        Assert.Empty(Lab.Reg.Actions.Values.Where(a => a.About.De.Length < 15 || a.About.En.Length < 15).Select(a => a.Id));
        Assert.Empty(Lab.Reg.Actions.Values.GroupBy(a => a.About.De).Where(g => g.Count() > 1).Select(g => g.Key));
    }

    [Theory]
    [InlineData("Lies alle Dateien im Ordner", "folder.files")]
    [InlineData("Datei umbenennen", "file.rename")]
    [InlineData("Text aus einem PDF lesen", "pdf.text")]
    [InlineData("in eine Excel-Tabelle schreiben", "excel.write")]
    [InlineData("auf eine Schaltfläche klicken", "ui.click")]
    [InlineData("Website im Browser öffnen", "browser.launch")]
    [InlineData("eine Nachricht anzeigen", "dialog.message")]
    [InlineData("wait until the file exists", "file.wait")]
    [InlineData("repeat for each row", "loop.foreach")]
    [InlineData("unzip an archive", "zip.extract")]
    [InlineData("take a screenshot", "workstation.screenshot")]
    public void SearchFindsActionsFromSentences(string wish, string id) => Assert.Contains(id, Lab.Reg.Search(wish, 8).Select(a => a.Id));

    [Fact]
    public void SchedulesUseLocalTime()
    {
        var next = Triggers.Upcoming("30 7 * * 1-5", 5).ToList();
        Assert.Equal(5, next.Count);
        Assert.All(next, d => { var l = d.LocalDateTime; Assert.Equal((7, 30), (l.Hour, l.Minute)); Assert.False(l.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday); });
        Assert.Contains("passt ein Wert nicht", Assert.Throws<FlowException>(() => Triggers.Upcoming("99 8 * * *", 1).ToList()).Message);
    }

    [Fact]
    public void SavedFlowsHoldNothingTwice()
    {
        using var l = new Lab();
        var store = new FlowStore(l.Dir);
        store.Save(new Flow { Name = "Probe", Subflows = [new() { Name = "Main", Steps = [new() { Action = "flow.log" }] }] });
        using var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(store.Dir("Probe"), "flow.json")));
        Assert.False(j.RootElement.TryGetProperty("main", out _));
        Assert.Equal(1, j.RootElement.GetProperty("subflows").GetArrayLength());
    }
}
