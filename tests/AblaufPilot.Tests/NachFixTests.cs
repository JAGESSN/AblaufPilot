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
    [Fact] public async Task A_sensitive_variable_hides_lists_objects_and_tables()
    {
        var f = F(S("json.parse", "json={\"pw\":\"Geheim4711\",\"n\":[4711,\"x4711\"]}").To("JsonObject", "Zugang"), S("var.set", "name=Liste", "value=%split('a4711;b', ';')%"),
            S("table.fromCsv", "csv=A;B\n1;4711", "header=true").To("DataTable", "Tabelle"), S("var.set", "name=Laenge", "value=%len(Zugang.pw)%"), S("list.add", "list=Liste", "item=c4711"), S("var.set", "name=Zelle", "value=%Tabelle[0]['B'] + 1%"));
        f.Variables = [Hidden("Zugang"), Hidden("Liste"), Hidden("Tabelle"), Hidden("Zelle")];
        var r = await _l.Try(f); Assert.True(r.Ok, r.Error);
        Assert.DoesNotContain(_l.Vars, x => Val.ToText(x.Value).Contains("471"));
        Assert.Equal("10", _l["Laenge"]); Assert.Equal("47111", Val.Raw(_l.Vars["Zelle"])); Assert.Equal(["a4711", "b", "c4711"], Val.ToList(_l.Vars["Liste"]).Select(Val.Raw));
    }
    // ----
}
