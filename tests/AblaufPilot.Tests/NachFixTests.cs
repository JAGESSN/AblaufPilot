using AblaufPilot.App;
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
    [Fact] public async Task Sensitive_text_works_as_list_and_path()
    {
        File.WriteAllText(_l.At("a4711.txt"), "x"); File.WriteAllText(_l.At("b4711.txt"), "y");
        var f = F(S("var.set", "name=N", "value=0"), S("loop.foreach", "list=%Zeilen%").With(S("var.increase", "name=N")), S("zip.create", "files=%Zeilen%", "archive=z.zip"), S("file.delete", "files=%Fehlt%", "mode=permanent"));
        f.Variables = [Hidden("Zeilen", "a4711.txt\r\nb4711.txt"), Hidden("Fehlt", "a4711.txt\nweg4711.txt")];
        var r = await _l.Try(f); Assert.Equal("2", _l["N"]); Assert.True(File.Exists(_l.At("z.zip")), r.Error);
        Assert.Contains("nicht gefunden", r.Error); Assert.DoesNotContain("4711", r.Error);
    }
    [Fact] public void Counting_does_not_look_at_every_cell()
    {
        var t = new Table(Enumerable.Range(0, 10).Select(i => "S" + i)); for (var i = 0; i < 20_000; i++) t.Rows.Add([.. Enumerable.Repeat<object?>("x", 10)]);
        var w = System.Diagnostics.Stopwatch.StartNew(); for (var i = 0; i < 2000; i++) Assert.Equal(20_000d, Ev("%len(T)%", ("T", t))); Assert.False((bool)Ev("%isEmpty(T)%", ("T", t))!);
        Assert.True(w.ElapsedMilliseconds < 1500, w.ElapsedMilliseconds + " ms");
    }
    [Fact] public async Task Values_taken_from_a_secret_stay_secret()
    {
        var f = F(S("table.fromCsv", "csv=A;B\nx{PW}y;1\n{PW};2").To("DataTable", "T"), S("table.find", "table=T", "find={PW}", "replace=true", "with=%P%"), S("table.find", "table=T", "find=4711", "replace=false"),
            S("json.parse", "json={\"a\":\"%P%\"}"), S("table.fromCsv", "csv=A;B\n%P%;1"), S("xml.getValue", "xml=<a><b>%P%</b></a>", "xpath=/a/b"));
        f.Variables = [Hidden("P", "Geheim4711")]; var r = await _l.Try(f); Assert.True(r.Ok, r.Error);
        Assert.DoesNotContain(_l.Vars, x => Val.ToText(x.Value).Contains("4711")); Assert.Equal(2, ((Table)_l.Vars["Matches"]!).Rows.Count);
        Assert.Equal("xGeheim4711y", Val.Raw(((Table)_l.Vars["T"]!).Rows[0][0])); Assert.Equal("Geheim4711", Val.Raw(((Obj)_l.Vars["JsonObject"]!)["a"])); Assert.Equal("Geheim4711", Val.Raw(_l.Vars["XmlElementValue"]));
    }
    [Theory] [InlineData("0.500", false)] [InlineData("0.123", false)] [InlineData("0,5", true)] [InlineData("1.500", true)] [InlineData("10.500,25", true)]
    public async Task A_leading_zero_is_no_thousands_group(string t, bool ok) => Assert.Equal(ok, (await _l.Try(S("text.toNumber", "text=" + t))).Ok);
    [Theory] [InlineData("%format('3.5', '0.00 \"Stück\"')%", "3,50 Stück")] [InlineData("%format('3.5', '0.0 km')%", "3,5 km")] [InlineData("%format('2026-12-30', 'dd.MM.yyyy')%", "30.12.2026")] [InlineData("%format('2026-12-30', '\"KW 0\" dd')%", "KW 0 30")]
    public void A_unit_in_the_pattern_is_no_date(string t, string want) => Assert.Equal(want, Ev(t));
    [Fact] public void Text_typed_after_another_window_came_to_the_front_is_recorded()
    {
        Tracker.Hit H(string n) => new(null!, default, n, n, "Edit", false);
        var text = new Dictionary<string, string> { ["A"] = "", ["B"] = "alt" }; Tracker.Hit? focus = H("A"); var take = new Take([]); var t = new Typing(take, h => text[h.Name], () => focus);
        t.Click(H("A")); text["A"] = "eins"; t.Typed(1); focus = H("B"); text["B"] = "zwei"; t.Typed(2); t.Typed(2); t.Leave();
        Assert.Equal(["A eins", "B zwei"], take.Done().Steps.Select(s => s.Params["element"] + " " + s.Params["text"]));
    }
    [Fact] public void A_double_click_in_a_password_field_counts_once()
    {
        var h = new Tracker.Hit(null!, default, "K", "K", "Edit", true); var take = new Take([]); var t = new Typing(take, _ => "", () => h);
        t.Click(h); t.Click(h); t.Typed(); t.Leave(); Assert.Equal(["flow.comment", "ui.setText"], take.Done().Steps.Select(s => s.Action));
    }
    // ----
}
