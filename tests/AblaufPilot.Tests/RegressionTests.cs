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
    // ----
}
