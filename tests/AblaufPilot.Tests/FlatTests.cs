using System.Text.Json;

namespace AblaufPilot.Tests;

public class FlatTests
{
    public FlatTests() => L.Lang = "de";
    static List<Step> Build(string json, List<Flaw> flaws) => FlatFlow.Build(Lab.Reg, JsonSerializer.Deserialize<List<FlatStep>>(json, Val.Json)!, flaws);

    [Fact]
    public void ThereAndBackIsTheSame()
    {
        var flaws = new List<Flaw>();
        var a = Build("""
            [{"id":"a","action":"loop.foreach","params":{"list":"%Files%"}},
             {"id":"b","action":"if.if","depth":1,"params":{"left":"%CurrentItem%","op":"contains","right":"x"}},
             {"id":"c","action":"flow.log","depth":2,"params":{"text":"ja"},"onError":{"mode":"continue"}},
             {"id":"d","action":"if.else","depth":1},
             {"id":"e","action":"flow.log","depth":2,"params":{"text":"nein"},"disabled":true},
             {"id":"f","action":"flow.log","params":{"text":"Ende"}}]
            """, flaws);
        Assert.Empty(flaws);
        Assert.Equal(["a", "f"], a.Select(s => s.Id));
        var flat = JsonSerializer.Serialize(FlatFlow.Flatten(a), Val.Json);
        Assert.Equal(JsonSerializer.Serialize(a, Val.Json), JsonSerializer.Serialize(Build(flat, flaws), Val.Json));
        Assert.Empty(flaws);
    }

    [Fact]
    public void ObviousSlipsAreCorrected()
    {
        var flaws = new List<Flaw>();
        var l = Build("""
            [{"action":"IF.If","params":[{"name":"left","value":3},{"name":"op","value":"Enthält"},{"name":"right","value":true}]},
             {"action":"flow.log","depth":1,"params":{"text":"a"}},
             {"action":"if.else","depth":1},
             {"action":"flow.log","depth":2,"params":{"text":"b"}},
             {"action":"if.switch","depth":0,"params":{"value":"1"}},
             {"action":"if.case","depth":0,"params":{"value":"1"}},
             {"action":"flow.log","depth":1,"params":{"text":"c"}},
             {"action":"if.default","depth":0}]
            """, flaws);
        Assert.Empty(flaws);
        Assert.Equal(["if.if", "if.else", "if.switch"], l.Select(s => s.Action));
        Assert.Equal("contains", l[0].Params["op"]);
        Assert.Equal("3", l[0].Params["left"]);
        Assert.Single(l[1].Children!);
        Assert.Equal(["if.case", "if.default"], l[2].Children!.Select(s => s.Action));
        Assert.Single(l[2].Children![0].Children!);
    }

    [Fact]
    public void WhatDoesNotFitIsNamed()
    {
        var flaws = new List<Flaw>();
        var l = Build("""
            [{"action":"flow.log","params":{"txt":"a"}},
             {"action":"file.read_text","depth":0},
             {"action":"flow.log","depth":2,"params":{"text":"b"},"outputs":{"Quatsch":"x"}}]
            """, flaws);
        Assert.Equal(2, l.Count);
        Assert.Equal([(1, "txt"), (2, null), (3, "Quatsch"), (3, null)], flaws.Select(f => (f.Step, f.Param)));
        Assert.Contains("text", flaws[0].Message);
        Assert.Contains("file.", flaws[1].Message);
        var check = Assert.Single(FlatFlow.Check(Lab.Reg, new Flow { Name = "x", Subflows = [new() { Name = "Main", Steps = [.. l, new() { Action = "flow.log", Params = { ["text"] = "%Fehlt%" } }] }] }, []), c => c.Flaw.Step == 3);
        Assert.Equal(("error", "Main", "text"), (check.Level, check.Subflow, check.Flaw.Param));
    }
}
