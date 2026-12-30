using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

public sealed class CoreTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();

    [Theory]
    [InlineData("Hallo %Name%!", "Hallo Ada!")]
    [InlineData("100 %%", "100 %")]
    [InlineData("%1 + 2 * 3%", "7")]
    [InlineData("%(1 + 2) * 3%", "9")]
    [InlineData("%7 mod 4%", "3")]
    [InlineData("%-Zahl%", "-5")]
    [InlineData("%'a' + 1%", "a1")]
    [InlineData("%Zahl > 3 and not (Name = 'Bob')%", "True")]
    [InlineData("%Liste[-1]%", "z")]
    [InlineData("%Liste[1:].Count%", "2")]
    [InlineData("%Tab[1]['Ort']%", "Bonn")]
    [InlineData("%Tab[0].Ort%", "Kiel")]
    [InlineData("%upper(Name)%", "ADA")]
    [InlineData("%0.1 + 0.2%", "0.3")]
    public void Expressions(string t, string want)
    {
        var tab = new Table(["Ort"]); tab.AddRow(["Kiel"]); tab.AddRow(["Bonn"]);
        var vars = new Dictionary<string, object?> { ["Name"] = "Ada", ["Zahl"] = 5d, ["Liste"] = new List<object?> { "x", "y", "z" }, ["Tab"] = tab };
        Assert.Equal(want, Val.ToText(Expr.Eval(t, vars.TryGetValue)));
        Assert.Null(Expr.Check(t, new List<string>()));
    }

    [Theory]
    [InlineData("%Fehlt%")] [InlineData("%1 / 0%")] [InlineData("%1 +%")] [InlineData("50 % Rabatt")] [InlineData("%nix(1)%")] [InlineData("%'offen%")]
    public void BadExpressionsExplainThemselves(string t) => Assert.NotEmpty(Assert.Throws<FlowException>(() => Expr.Eval(t, (string _, out object? v) => { v = null; return false; })).Message);

    [Fact]
    public async Task SecretsNeverShowUp()
    {
        await _l.Ok(S("flow.credential", "name=x"), S("var.set", "name=Kopie", "value=pw: %Password%"), S("flow.log", "text=%Kopie%"));
        Assert.DoesNotContain("geheim", _l["Kopie"]);
        Assert.DoesNotContain(_l.Events, e => (e.Text ?? "").Contains("geheim") || Val.ToText(e.Value).Contains("geheim"));
    }

    [Fact]
    public async Task IfChainTakesOneBranch()
    {
        await _l.Ok(S("var.set", "name=A", "value=2"),
            S("if.if", "left=%A%", "right=1").With(S("var.set", "name=R", "value=eins")),
            S("if.elseif", "left=%A%", "right=2").With(S("var.set", "name=R", "value=zwei")),
            S("if.else").With(S("var.set", "name=R", "value=sonst")));
        Assert.Equal("zwei", _l["R"]);
    }

    [Fact]
    public async Task LoopsExitAndSkip()
    {
        await _l.Ok(S("var.set", "name=S", "value=0"), S("loop.count", "from=1", "to=10").With(
            S("if.if", "left=%LoopIndex%", "right=3").With(S("loop.next")),
            S("if.if", "left=%LoopIndex%", "op=gt", "right=5").With(S("loop.exit")),
            S("var.increase", "name=S", "by=%LoopIndex%")));
        Assert.Equal("12", _l["S"]);
        await _l.Ok(S("var.set", "name=N", "value=0"), S("loop.while", "left=%N%", "op=lt", "right=4").With(S("var.increase", "name=N")));
        Assert.Equal("4", _l["N"]);
    }

    [Fact]
    public async Task SwitchGotoAndSubflow()
    {
        await _l.Ok(S("if.switch", "value=B").With(S("if.default").With(S("var.set", "name=R", "value=3")), S("if.case", "value=B").With(S("var.set", "name=R", "value=2"))));
        Assert.Equal("2", _l["R"]);
        await _l.Ok(S("var.set", "name=N", "value=0"), S("flow.label", "name=Start"), S("var.increase", "name=N"), S("if.if", "left=%N%", "op=lt", "right=3").With(S("flow.goto", "label=Start")));
        Assert.Equal("3", _l["N"]);
        var f = F(S("flow.runSubflow", "subflow=Teil"));
        f.Subflows.Add(new() { Name = "Teil", Steps = [S("var.set", "name=X", "value=7"), S("flow.exitSubflow"), S("var.set", "name=X", "value=8")] });
        Assert.True((await _l.Try(f)).Ok);
        Assert.Equal("7", _l["X"]);
    }

    [Fact]
    public async Task ErrorHandling()
    {
        var bad = S("flow.throw", "message=kaputt");
        var r = await _l.Try(bad);
        Assert.Equal(("kaputt", bad.Id), (r.Error, r.ErrorStep));
        await _l.Ok(S("flow.throw", "message=a").Err("goto", "Ende"), S("var.set", "name=R", "value=nein"), S("flow.label", "name=Ende"));
        Assert.False(_l.Vars.ContainsKey("R"));
        await _l.Ok(S("flow.onError", "then=continue").With(S("flow.throw", "message=innen")), S("var.set", "name=R", "value=%ErrorMessage%"));
        Assert.Equal("innen", _l["R"]);
        _l.Events.Clear();
        await _l.Try(S("flow.throw", "message=a").Err("stop", retries: 2));
        Assert.Equal(2, _l.Events.Count(e => e.Level == "warn"));
    }

    [Fact]
    public async Task DebuggerPausesStepsAndStartsAnywhere()
    {
        var steps = new[] { S("var.set", "name=A", "value=1"), S("var.set", "name=B", "value=2"), S("var.set", "name=C", "value=3") };
        var gate = new DebugGate();
        var t = _l.Try(F(steps), new() { Breakpoints = [steps[1].Id] }, gate: gate);
        string? At() { lock (_l.Events) return gate.IsPaused ? _l.Events.LastOrDefault(e => e.Kind == RunEventKind.Paused)?.StepId : null; }
        async Task Until(string id) { for (var i = 0; At() != id; i++) { Assert.True(i < 500, "timeout"); await Task.Delay(10); } }
        await Until(steps[1].Id);
        gate.StepOnce();
        await Until(steps[2].Id);
        gate.Resume();
        Assert.True((await t).Ok);
        Assert.True((await _l.Try(F(steps), new() { StartAt = steps[2].Id })).Ok);
        Assert.Equal(["C"], _l.Vars.Keys);
    }

    [Fact]
    public async Task CancelStopsAtOnce()
    {
        using var c = new CancellationTokenSource(100);
        var r = await _l.Try(F(S("flow.wait", "seconds=30")), ct: c.Token);
        Assert.True(r.Cancelled && !r.Ok && r.Duration < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task ChildFlowGetsInputsAndReturnsOutputs()
    {
        var child = F(S("var.set", "name=Aus", "value=%Ein * 2%"));
        child.Variables = [new() { Name = "Ein" }, new() { Name = "Aus", Direction = "out" }];
        _l.Flows["Kind"] = child;
        await _l.Ok(S("flow.runFlow", "flow=Kind", "inputs=Ein=%20 + 1%"));
        Assert.Equal("42", Val.ToText(((Obj)_l.Vars["FlowOutputs"]!)["Aus"]));
    }

    [Fact]
    public void ValidatorFindsMistakes()
    {
        var f = F(S("if.else"), S("loop.exit"), S("flow.goto", "label=weg"), S("var.set", "name=A", "value=%Nie%"), S("flow.wait", "seconds=abc"), S("file.read"), S("flow.runSubflow", "subflow=weg"));
        Assert.Equal(f.Main.Steps.Select(s => s.Id), Validator.Check(Reg, f, []).Select(i => i.StepId).Distinct());
        Assert.Empty(Validator.Check(Reg, F(S("var.set", "name=A", "value=1"), S("flow.log", "text=%A%")), []));
    }

    [Fact]
    public void FlowFileRoundTrips()
    {
        var store = new FlowStore(_l.Dir);
        var f = F(S("if.if", "left=ä").With(S("flow.wait", "seconds=1").Err("goto", "x", 3)));
        f.Name = "Größe Test";
        store.Save(f);
        var file = _l.At(@"Größe Test\flow.json");
        var a = File.ReadAllText(file);
        store.Save(store.Load("Größe Test"));
        Assert.Equal(a, File.ReadAllText(file));
        Assert.Throws<FlowException>(() => store.Dir(@"..\weg"));
        Assert.Throws<FlowException>(() => FlowStore.Parse("{"));
    }

    [Fact]
    public void EveryActionIsComplete()
    {
        string[] engine = ["loop.exit", "loop.next", "flow.exitSubflow", "flow.goto", "flow.runSubflow", "flow.stop"];
        foreach (var a in Reg.Actions.Values)
        {
            Assert.True(a.Name.De.Length > 0 && a.Name.En.Length > 0, a.Id);
            Assert.Equal(a.Params.Count, a.Params.Select(p => p.Name).Distinct().Count());
            foreach (var p in a.Params.Where(p => p.When is not null))
            {
                var i = p.When!.IndexOf('=');
                var on = a.Params.FirstOrDefault(x => x.Name == p.When[..i]);
                Assert.True(on is not null, $"{a.Id}.{p.Name}: {p.When}");
                if (on!.Options is { } o) foreach (var v in p.When[(i + 1)..].Split('|')) Assert.True(o.Any(x => x.Value == v), $"{a.Id}.{p.Name}: {v}");
            }
            if (a.Shape is Shape.If or Shape.ElseIf) Assert.True(a.Condition is not null, a.Id);
            else if (a.Shape == Shape.Step && !engine.Contains(a.Id)) Assert.True(a.Run is not null, a.Id);
        }
    }

    /// <summary>Only asks the guard. Never run a delete action against a real user folder to test this.</summary>
    [Fact]
    public void GuardProtectsVitalFolders()
    {
        Assert.Throws<FlowException>(() => FileActions.NotVital(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.Throws<FlowException>(() => FileActions.NotVital(@"C:\"));
        FileActions.NotVital(_l.At("eigener"));
    }
}
