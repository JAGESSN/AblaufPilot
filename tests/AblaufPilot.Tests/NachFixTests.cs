using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>One test per bug found when the corrections themselves were reviewed.</summary>
public sealed class NachFixTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    static object? Ev(string t, params (string, object?)[] vars) { var d = vars.ToDictionary(v => v.Item1, v => v.Item2); return Expr.Eval(t, d.TryGetValue); }
    static FlowVar Hidden(string n, string v = "") => new() { Name = n, Default = v, Sensitive = true, Direction = "out" };
    [Theory] [InlineData("[Console]::Error.WriteLine('Anmeldung mit %P% abgelehnt'); exit 1")] [InlineData("%'Write-Output \"mit ' + upper(P) + '\"; exit 1'%")]
    public async Task A_secret_inside_a_script_is_hidden_in_the_error(string code)
    {
        var f = F(S("script.powershell", "code=" + code, "fail=true")); f.Variables = [Hidden("P", "Geheim4711")];
        var r = await _l.Try(f); Assert.Contains("••••••", r.Error);
        lock (_l.Events) Assert.DoesNotContain(_l.Events, x => Val.ToText(x.Value).Contains("4711") || (x.Text ?? "").Contains("4711"));
    }
    // ----
}
