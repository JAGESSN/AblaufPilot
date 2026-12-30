using System.Text.Json;
using AblaufPilot.App;

namespace AblaufPilot.Tests;

public class AppTests
{
    public AppTests() => L.Lang = "de";

    [Fact]
    public void AnAnswerBecomesATreeAndNonsenseIsLeftOut()
    {
        var a = Ai.Read("""
            {"text":"Ok","variables":[{"name":"%Ordner%","default":"C:\\x"},{"name":" ","default":""}],"steps":[
             {"action":"loop.foreach","depth":0,"params":[{"name":"LIST","value":"%Files%"}],"outputs":[{"name":"CurrentItem","value":"%Datei%"}]},
             {"action":"if.if","depth":1,"params":[{"name":"left","value":"%Datei%"},{"name":"op","value":"quatsch"}],"outputs":[]},
             {"action":"flow.log","depth":2,"params":[{"name":"text","value":"a"}],"outputs":[]},
             {"action":"if.else","depth":1,"params":[],"outputs":[]},
             {"action":"gibt.esnicht","depth":2,"params":[],"outputs":[]},
             {"action":"file.delete","depth":0,"params":[],"outputs":[]}]}
            """);
        Assert.Equal(["loop.foreach", "file.delete"], a.Steps.Select(s => s.Action));
        Assert.Equal("%Files%", a.Steps[0].Params["list"]);
        Assert.Equal("Datei", a.Steps[0].Outputs!["CurrentItem"]);
        Assert.Equal(["if.if", "if.else"], a.Steps[0].Children!.Select(s => s.Action));
        Assert.False(a.Steps[0].Children![0].Params.ContainsKey("op"));
        Assert.Equal("flow.comment", a.Steps[0].Children![1].Children!.Single().Action);
        Assert.Equal("Ordner", Assert.Single(a.Variables).Name);
        Assert.Equal(2, a.Notes.Count);
        Assert.True(a.Risky);
        Assert.Throws<FlowException>(() => Ai.Read("Gern! Hier ist dein Flow"));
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
        Assert.Contains("ungültig", Assert.Throws<FlowException>(() => Triggers.Upcoming("99 8 * * *", 1).ToList()).Message);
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
