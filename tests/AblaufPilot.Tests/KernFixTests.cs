using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>One test per bug found in the engine, the expressions and the text actions.</summary>
public sealed class KernFixTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    static object? Ev(string t, params (string, object?)[] vars) { var d = vars.ToDictionary(v => v.Item1, v => v.Item2); return Expr.Eval(t, d.TryGetValue); }
    static string Bare(object? v) => Assert.IsType<SecretText>(v).Reveal();
    // ---- run from here
    [Theory] [InlineData(true)] [InlineData(false)] public async Task Start_in_a_case_runs_only_this_case(bool atCase)
    {
        Step inner = S("var.set", "name=B", "value=1"), k = S("if.case", "value=b").With(inner);
        var f = F(S("if.switch", "value=x").With(S("if.case", "value=a").With(S("var.set", "name=A", "value=1")), k, S("if.case", "value=x").With(S("var.set", "name=C", "value=1")), S("if.default").With(S("var.set", "name=D", "value=1"))), S("var.set", "name=E", "value=1"));
        var r = await _l.Try(f, new() { StartAt = atCase ? k.Id : inner.Id }); Assert.True(r.Ok, r.Error); Assert.Equal(["B", "E"], _l.Vars.Keys.Order());
    }
    [Fact] public async Task Start_in_a_case_still_leaves_the_loop()
    {
        var inner = S("loop.exit");
        var r = await _l.Try(F(S("loop.count", "from=1", "to=3").With(S("if.switch", "value=x").With(S("if.case", "value=a").With(inner), S("if.default")), S("var.set", "name=Falsch", "value=1")), S("var.set", "name=E", "value=1")), new() { StartAt = inner.Id });
        Assert.True(r.Ok, r.Error); Assert.Equal(["E"], _l.Vars.Keys);
    }
    [Fact] public async Task Start_in_an_error_block_is_guarded()
    {
        var bad = S("flow.throw", "message=innen");
        var r = await _l.Try(F(S("flow.onError", "then=continue").With(S("var.set", "name=A", "value=1"), bad), S("var.set", "name=E", "value=1")), new() { StartAt = bad.Id });
        Assert.True(r.Ok, r.Error); Assert.Equal("innen", _l["ErrorMessage"]); Assert.Equal("1", _l["E"]); Assert.False(_l.Vars.ContainsKey("A"));
    }
    [Fact] public async Task Retry_after_a_start_in_an_error_block_runs_the_whole_block()
    {
        var check = S("if.if", "left=%N%", "op=lt", "right=1").With(S("flow.throw", "message=x"));
        var f = F(S("flow.onError", "retries=1", "delay=0", "then=stop").With(S("var.increase", "name=N"), check)); f.Variables = [new() { Name = "N", Default = "0" }];
        var r = await _l.Try(f, new() { StartAt = check.Id }); Assert.True(r.Ok, r.Error); Assert.Equal("1", _l["N"]);
    }
}
