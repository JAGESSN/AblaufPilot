using System.Text;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>One test per bug that was found and fixed, so none of them comes back.</summary>
public sealed class RegressionTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    string J(string v) => Val.ToJson(_l.Vars[v]);
    [Fact] public async Task Failed_subflows_do_not_count_as_nesting()
    {
        var f = F(S("loop.count", "from=1", "to=250").With(S("flow.runSubflow", "subflow=T").Err("continue")), S("flow.runSubflow", "subflow=Gut"));
        f.Subflows.Add(new() { Name = "T", Steps = [S("flow.throw", "message=x")] }); f.Subflows.Add(new() { Name = "Gut", Steps = [S("var.set", "name=R", "value=1")] });
        var r = await _l.Try(f); Assert.True(r.Ok, r.Error);
    }
    [Fact] public async Task Ignored_error_in_a_condition_skips_all_branches()
    {
        var r = await _l.Try(S("if.if", "left=%Fehlt%", "right=1").Err("continue").With(S("var.set", "name=A", "value=1")), S("if.else").With(S("var.set", "name=A", "value=2")), S("var.set", "name=B", "value=3"));
        Assert.True(r.Ok, r.Error); Assert.Equal("3", _l["B"]); Assert.False(_l.Vars.ContainsKey("A"));
    }
    [Fact] public async Task Start_inside_a_condition_still_leaves_the_loop()
    {
        var inner = S("var.set", "name=A", "value=1");
        var f = F(S("loop.count", "from=1", "to=3").With(S("if.if", "left=1", "right=1").With(inner, S("loop.exit")), S("var.set", "name=Falsch", "value=1")), S("var.set", "name=E", "value=1"));
        var r = await _l.Try(f, new() { StartAt = inner.Id }); Assert.True(r.Ok, r.Error); Assert.Equal("1", _l["E"]); Assert.False(_l.Vars.ContainsKey("Falsch"));
    }
    [Fact] public async Task Start_right_at_an_else_branch()
    {
        var e = S("if.else").With(S("var.set", "name=A", "value=2"));
        var r = await _l.Try(F(S("if.if", "left=1", "right=1").With(S("var.set", "name=A", "value=1")), e), new() { StartAt = e.Id }); Assert.True(r.Ok, r.Error); Assert.Equal("2", _l["A"]);
    }
    [Fact] public async Task Outputs_with_the_same_name_do_not_swallow_the_end()
    {
        var f = F(S("var.set", "name=A", "value=1")); f.Variables = [new() { Name = "A", Direction = "out" }, new() { Name = "A", Direction = "out" }];
        await _l.Try(f); Assert.Contains(_l.Events, e => e.Kind == RunEventKind.Finished);
    }
    [Fact] public async Task Breakpoint_on_a_case()
    {
        var k = S("if.case", "value=B").With(S("var.set", "name=A", "value=2"));
        using var c = new CancellationTokenSource(1500);
        await _l.Try(F(S("if.switch", "value=B").With(k)), new() { Breakpoints = [k.Id] }, c.Token);
        Assert.Contains(_l.Events, e => e.Kind == RunEventKind.Paused && e.StepId == k.Id);
    }
    // ----
}
