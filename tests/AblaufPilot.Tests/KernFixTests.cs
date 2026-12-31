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
    // ---- on error at a case
    [Theory] [InlineData("if.case")] [InlineData("if.default")] public async Task On_error_works_at_a_case(string kind)
    {
        Step Case(params Step[] kids) => (kind == "if.case" ? S(kind, "value=a") : S(kind)).With(kids);
        await _l.Ok(S("if.switch", "value=a").With(Case(S("flow.throw", "message=x")).Err("continue")), S("var.set", "name=E", "value=1")); Assert.Equal("1", _l["E"]);
        await _l.Ok(S("if.switch", "value=a").With(Case(S("flow.throw", "message=x")).Err("goto", "Ende")), S("var.set", "name=Falsch", "value=1"), S("flow.label", "name=Ende")); Assert.False(_l.Vars.ContainsKey("Falsch"));
        await _l.Ok(S("var.set", "name=N", "value=0"), S("if.switch", "value=a").With(Case(S("var.increase", "name=N"), S("if.if", "left=%N%", "op=lt", "right=2").With(S("flow.throw", "message=x"))).Err("stop", retries: 1))); Assert.Equal("2", _l["N"]);
    }
    [Fact] public async Task An_error_in_a_case_names_the_step_inside()
    {
        var bad = S("flow.throw", "message=x"); var r = await _l.Try(S("if.switch", "value=a").With(S("if.case", "value=a").With(bad))); Assert.Equal(("x", bad.Id), (r.Error, r.ErrorStep));
    }
    [Fact] public async Task A_case_outside_a_switch_is_still_refused() => Assert.Contains("Fallunterscheidung", await _l.Fails(S("if.case", "value=a")));
    // ---- called flows
    List<string?> Paused() { lock (_l.Events) return [.. _l.Events.Where(e => e.Kind == RunEventKind.Paused).Select(e => e.StepId + "@" + e.Subflow)]; }
    static async Task Until(Func<bool> ok) { for (var i = 0; !ok(); i++) { Assert.True(i < 500, "timeout"); await Task.Delay(10); } }
    (Flow, Step Call, Step Next) Caller(params Step[] child)
    {
        _l.Flows["Kind"] = F(child); Step call = S("flow.runFlow", "flow=Kind"), next = S("var.set", "name=E", "value=1");
        var f = F(S("flow.runSubflow", "subflow=Teil")); f.Subflows.Add(new() { Name = "Teil", Steps = [call, next] }); return (f, call, next);
    }
    bool Logged(string s) { lock (_l.Events) return _l.Events.Any(e => e.Text == "[Kind] " + s); }
    [Fact] public async Task Pause_stops_inside_a_called_flow()
    {
        var (f, call, _) = Caller(S("flow.log", "text=a"), S("flow.wait", "seconds=0.3"), S("flow.log", "text=b"), S("flow.log", "text=c")); var gate = new DebugGate();
        var t = _l.Try(f, gate: gate); await Until(() => Logged("a")); gate.Pause(); await Until(() => gate.IsPaused);
        Assert.False(Logged("b")); Assert.Equal([call.Id + "@Teil"], Paused());
        gate.StepOnce(); await Until(() => Paused().Count == 2); Assert.True(Logged("b")); Assert.False(Logged("c")); Assert.Equal(call.Id + "@Teil", Paused()[1]);
        gate.Resume(); Assert.True((await t).Ok); Assert.Equal(2, Paused().Count); lock (_l.Events) Assert.Contains(_l.Events, e => e.Kind == RunEventKind.Resumed && e.StepId == call.Id && e.Subflow == "Teil");
    }
    [Fact] public async Task Single_step_goes_over_a_called_flow()
    {
        var (f, call, next) = Caller(S("flow.log", "text=a"), S("flow.log", "text=b")); var gate = new DebugGate();
        var t = _l.Try(f, new() { Breakpoints = [call.Id] }, gate: gate); await Until(() => gate.IsPaused); gate.StepOnce(); await Until(() => Paused().Count == 2);
        Assert.True(Logged("b")); Assert.Equal([call.Id + "@Teil", next.Id + "@Teil"], Paused()); gate.Resume(); Assert.True((await t).Ok);
    }
    [Fact] public async Task Resume_in_a_called_flow_ends_the_single_step()
    {
        var (f, call, _) = Caller(S("flow.log", "text=a"), S("flow.wait", "seconds=0.3"), S("flow.log", "text=b")); var gate = new DebugGate();
        var t = _l.Try(f, new() { Breakpoints = [call.Id] }, gate: gate); await Until(() => gate.IsPaused); gate.StepOnce(); await Until(() => Logged("a")); gate.Pause(); await Until(() => Paused().Count == 2);
        gate.Resume(); Assert.True((await t).Ok); Assert.Equal(2, Paused().Count);
    }
    [Fact] public async Task Step_delay_applies_in_a_called_flow()
    {
        var (f, _, _) = Caller([.. Enumerable.Range(0, 5).Select(_ => S("flow.log", "text=a"))]);
        var r = await _l.Try(f, new() { StepDelayMs = 100 }); Assert.True(r.Ok, r.Error); Assert.True(r.Duration.TotalMilliseconds > 700, r.Duration.ToString());
    }
    // ---- text to number
    [Theory] [InlineData("%12.5%", "de", 12.5)] [InlineData("1.234,56", "de", 1234.56)] [InlineData("€ 1.234,50", "de", 1234.5)] [InlineData("1.234.567", "de", 1234567)] [InlineData("-1234,5", "de", -1234.5)] [InlineData("1,234.56", "en", 1234.56)] [InlineData("12.5", "en", 12.5)] [InlineData("12.5", "inv", 12.5)]
    public async Task Numbers_are_read_as_written(string text, string how, double want) { await _l.Ok(S("text.toNumber", "text=" + text, "culture=" + how)); Assert.Equal(want, _l.Vars["TextAsNumber"]); }
    [Theory] [InlineData("12.5", "de")] [InlineData("1234.567", "de")] [InlineData("1.23.456", "de")] [InlineData("€ 12.5", "de")] [InlineData("12,5", "en")] [InlineData("abc", "de")]
    public async Task Badly_grouped_digits_are_an_error(string text, string how) => Assert.Contains("ist keine Zahl", await _l.Fails(S("text.toNumber", "text=" + text, "culture=" + how)));
    // ---- empty values in comparisons
    [Theory] [InlineData("%Leer < Tag%")] [InlineData("%Leer <= Tag%")] [InlineData("%Leer > Tag%")] [InlineData("%Tag >= Leer%")] [InlineData("%Nichts < Tag%")] [InlineData("%Leer < 5%")] [InlineData("%Nichts <= 0%")] [InlineData("%Leer < '5'%")]
    public void Empty_never_matches_a_date_or_number(string t) => Assert.Equal(false, Ev(t, ("Leer", ""), ("Nichts", null), ("Tag", new DateTime(2026, 1, 1))));
    [Theory] [InlineData("%'' < 'a'%")] [InlineData("%'' <= ''%")] [InlineData("%2 < 10%")] [InlineData("%Tag > '2025-12-31'%")]
    public void Other_comparisons_stay(string t) => Assert.Equal(true, Ev(t, ("Tag", new DateTime(2026, 1, 1))));
    [Theory] [InlineData("lt")] [InlineData("le")] [InlineData("gt")] [InlineData("ge")] public async Task Filter_skips_empty_cells(string op)
    {
        await _l.Ok(S("var.set", "name=T", "value=%{^['D'],[today()],['']}%"), S("table.filter", "table=T", "column=D", "op=" + op, "value=%today()%"));
        Assert.Equal(op is "le" or "ge" ? 1 : 0, ((Table)_l.Vars["FilteredTable"]!).Rows.Count);
    }
    // ---- required fields
    [Theory] [InlineData("if.switch", "value")] [InlineData("loop.foreach", "list")] [InlineData("flow.log", "text")] [InlineData("json.write", "value")] [InlineData("list.merge", "first")] [InlineData("list.merge", "second")] [InlineData("list.common", "first")] [InlineData("list.common", "second")]
    [InlineData("list.subtract", "first")] [InlineData("list.subtract", "second")] [InlineData("text.join", "list")] [InlineData("dialog.message", "text")] [InlineData("keys.send", "keys")]
    public void A_filled_in_field_may_turn_out_empty(string action, string p)
    {
        var r = new Runner(Reg, F(), _l, new()); r.Set("Leer", ""); var def = Reg.Find(action)!;
        Assert.Equal("", new Ctx(r, S(action, p + "=%Leer%"), def).Value(p)); Assert.Throws<FlowException>(() => new Ctx(r, S(action, p + "="), def).Value(p));
        Assert.Contains(Validator.Check(Reg, F(S(action, p + "=")), []), i => i.Param == p);
    }
    [Fact] public async Task Other_required_fields_still_need_a_value() => Assert.Contains("fehlt", await _l.Fails(S("var.set", "name=Leer", "value="), S("text.fromDate", "date=%Leer%")));
    [Fact] public async Task Empty_text_runs_through()
    {
        await _l.Ok(S("var.set", "name=Leer", "value="), S("loop.foreach", "list=%Leer%").With(S("flow.throw", "message=x")), S("flow.log", "text=%Leer%"), S("if.switch", "value=%Leer%").With(S("if.case", "op=empty").With(S("var.set", "name=E", "value=1"))), S("list.merge", "first=%Leer%", "second=%[1]%"));
        Assert.Equal("1", _l["E"]); Assert.Equal("1", _l["OutputList"]);
    }
    // ---- secrets
    [Theory] [InlineData("%upper(P)%", "GEHEIM 7")] [InlineData("%lower(P)%", "geheim 7")] [InlineData("%trim(P)%", "Geheim 7")] [InlineData("%replace(P, 'Ge', 'da')%", "daheim 7")] [InlineData("%replace('a-b', '-', P)%", "aGeheim 7b")] [InlineData("%text(P)%", "Geheim 7")] [InlineData("%match(P, '[0-9]+')%", "7")] [InlineData("%join([P, 'x'], '-')%", "Geheim 7-x")] [InlineData("%format(T, 'yyyy')%", "2026")]
    public void Functions_use_the_real_secret_and_keep_it_secret(string t, string want) => Assert.Equal(want, Bare(Ev(t, ("P", new SecretText("Geheim 7")), ("T", new SecretText("2026-12-30")))));
    [Fact] public void Splitting_a_secret_gives_secrets() => Assert.Equal(["Geheim", "7"], Assert.IsType<List<object?>>(Ev("%split(P, ' ')%", ("P", new SecretText("Geheim 7")))).Select(Bare));
    [Theory] [InlineData("%len(P)%", 8d)] [InlineData("%contains(P, 'heim')%", true)] [InlineData("%contains([P], 'Geheim 7')%", true)] [InlineData("%startsWith(P, 'ge')%", true)] [InlineData("%endsWith(P, '8')%", false)] [InlineData("%isEmpty(P)%", false)]
    public void Facts_about_a_secret_are_plain(string t, object want) => Assert.Equal(want, Ev(t, ("P", new SecretText("Geheim 7"))));
    [Theory] [InlineData("%number(P)%")] [InlineData("%min(P, 50)%")] [InlineData("%max([P, 1])%")] [InlineData("%round(P)%")] [InlineData("%abs(P)%")] [InlineData("%format(P, 'yyyy')%")] [InlineData("%match('a', Q)%")]
    public void A_secret_is_never_revealed_as_number_or_in_an_error(string t)
    {
        var e = Assert.Throws<FlowException>(() => Ev(t, ("P", new SecretText("4711")), ("Q", new SecretText("(4711")))); Assert.DoesNotContain("4711", e.Message);
    }
    [Fact] public async Task Text_actions_keep_a_secret_secret()
    {
        await _l.Ok(S("flow.credential", "name=x"), S("text.case", "text=%Password%", "to=upper"), S("text.append", "text=a", "line=%Password%"), S("text.split", "text=%Password%", "separator=custom", "custom=h"), S("text.join", "list=%[Password, 'x']%", "separator=none"),
            S("text.parse", "text=%Password%", "find=heim"), S("text.crop", "text=%Password%", "mode=after", "start=ge"), S("text.trim", "text=offen"));
        Assert.Equal("GEHEIM", Bare(_l.Vars["TextWithNewCase"])); Assert.Equal("a" + Environment.NewLine + "geheim", Bare(_l.Vars["Result"])); Assert.Equal(["ge", "eim"], ((List<object?>)_l.Vars["TextList"]!).Select(Bare)); Assert.Equal("geheimx", Bare(_l.Vars["JoinedText"]));
        Assert.Equal(2d, _l.Vars["Position"]); Assert.Equal("heim", Bare(_l.Vars["Match"])); Assert.Equal(true, _l.Vars["IsFlagFound"]); Assert.Equal("heim", Bare(_l.Vars["CroppedText"])); Assert.Equal("offen", _l.Vars["TrimmedText"]);
    }
    [Fact] public async Task Converting_a_secret_does_not_reveal_it()
    {
        var f = F(S("text.toNumber", "text=%N%"), S("text.toDate", "text=%D%"), S("text.toDate", "text=%N%x").Err("continue"), S("text.toDate", "text=%N%", "format=dd.MM.yyyy"));
        f.Variables = [new() { Name = "N", Default = "4711", Sensitive = true }, new() { Name = "D", Default = "24.12.2026", Sensitive = true }];
        var r = await _l.Try(f); Assert.Equal("4711", Bare(_l.Vars["TextAsNumber"])); Assert.Equal("2026-12-24", Bare(_l.Vars["TextAsDateTime"]));
        Assert.False(r.Ok); Assert.DoesNotContain(_l.Events, e => (e.Text + Val.ToText(e.Value)).Contains("4711"));
    }
    // ---- sensitive variables
    [Fact] public async Task A_sensitive_variable_stays_secret_when_the_flow_sets_it()
    {
        var f = F(S("var.set", "name=Pin", "value=4711"), S("var.set", "name=pin", "value=%Pin + 'x'%"), S("text.pad", "text=4711", "length=6").To("PaddedText", "Wort"), S("var.set", "name=Ja", "value=%1 = 1%"), S("var.set", "name=Tag", "value=%today()%"), S("var.set", "name=Liste", "value=%[1, 2]%"), S("var.set", "name=Offen", "value=5"));
        f.Variables = [.. new[] { "Pin", "Wort", "Ja", "Tag", "Liste" }.Select(n => new FlowVar { Name = n, Direction = "out", Sensitive = true })];
        var r = await _l.Try(f); Assert.True(r.Ok, r.Error); Assert.DoesNotContain(_l.Events, e => Val.ToText(e.Value).Contains("4711"));
        Assert.Equal(("4711x", "004711", "True"), (Bare(r.Outputs["Pin"]), Bare(r.Outputs["Wort"]), Bare(r.Outputs["Ja"]))); Bare(r.Outputs["Tag"]); Assert.IsType<List<object?>>(r.Outputs["Liste"]); Assert.Equal(5d, _l.Vars["Offen"]);
    }
    [Theory] [InlineData("%N > 1000%")] [InlineData("%N < 5000%")] [InlineData("%N = 4711%")] [InlineData("%Ja%")] [InlineData("%Ja = true%")] [InlineData("%if(Ja, true, false)%")] [InlineData("%Tag < today()%")] [InlineData("%Tag = Tag2%")]
    public async Task Sensitive_values_can_still_be_compared(string t)
    {
        var f = F(S("var.set", "name=N", "value=4711"), S("var.set", "name=Ja", "value=%1 = 1%"), S("date.add", "date=2020-01-01", "amount=0").To("ResultedDate", "Tag"), S("date.add", "date=2020-01-01", "amount=0").To("ResultedDate", "Tag2"), S("if.if", "left=" + t, "op=true").With(S("var.set", "name=E", "value=1")));
        f.Variables = [.. new[] { "N", "Ja", "Tag" }.Select(n => new FlowVar { Name = n, Sensitive = true })];
        var r = await _l.Try(f); Assert.True(r.Ok, r.Error); Assert.True(_l.Vars.ContainsKey("E"));
    }
    [Theory] [InlineData("%P < Tag%")] [InlineData("%not P%")] public void A_failed_comparison_does_not_reveal_the_secret(string t) =>
        Assert.DoesNotContain("4711", Assert.Throws<FlowException>(() => Ev(t, ("P", new SecretText("x4711")), ("Tag", DateTime.Today))).Message);
    // ---- calculating with sensitive values
    static Flow Pins(params Step[] steps)
    {
        var f = F([S("var.set", "name=Pin", "value=4711"), S("var.set", "name=Kurz", "value=1.50"), S("var.set", "name=Wort", "value=4711x"), S("date.add", "date=2026-12-30", "amount=0").To("ResultedDate", "Tag"), .. steps]);
        f.Variables = [.. new[] { "Pin", "Kurz", "Wort", "Tag" }.Select(n => new FlowVar { Name = n, Sensitive = true }), new() { Name = "Vorgabe", Default = "4711", Sensitive = true }]; return f;
    }
    async Task Hidden(string want, params Step[] steps)
    {
        var r = await _l.Try(Pins(steps)); Assert.True(r.Ok, r.Error); Assert.Equal(want, Bare(_l.Vars["E"])); Assert.DoesNotContain(_l.Events, e => (e.Text + Val.ToText(e.Value)).Contains(want));
    }
    [Theory] [InlineData("%Pin + 1%", "4712")] [InlineData("%1 + Pin%", "4712")] [InlineData("%Pin * 2%", "9422")] [InlineData("%Pin / 2%", "2355.5")] [InlineData("%Pin - 11%", "4700")] [InlineData("%-Pin%", "-4711")] [InlineData("%Pin mod 1000%", "711")] [InlineData("%(Pin + 1) * 2%", "9424")] [InlineData("%Kurz * 2000%", "3000")] [InlineData("%Vorgabe + 1%", "4712")]
    [InlineData("%Wort + 1%", "4711x1")] [InlineData("%Pin + 'x'%", "4711x")] [InlineData("%round(Pin / 2)%", "2356")] [InlineData("%max(Pin, 1)%", "4711")] [InlineData("%number(Pin)%", "4711")] [InlineData("%Tag.Year%", "2026")] [InlineData("%Wort[0:3]%", "471")] [InlineData("%format(Tag, 'dd.MM.yy')%", "30.12.26")]
    public async Task Sensitive_values_can_be_calculated_with(string t, string want) => await Hidden(want, S("var.set", "name=E", "value=" + t));
    [Fact] public async Task Sensitive_numbers_work_in_actions()
    {
        await Hidden("4714", S("var.increase", "name=Pin", "by=3"), S("var.set", "name=E", "value=%Pin%"));
        await Hidden("4712", S("var.set", "name=E", "value=1"), S("var.increase", "name=E", "by=%Pin%"));
        await Hidden("4711", S("var.truncate", "value=%Pin%").To("TruncatedValue", "E"));
        await Hidden("4711,00", S("text.fromNumber", "number=%Pin%", "group=false").To("FormattedNumber", "E"));
        await Hidden("2026-12-31", S("date.add", "date=%Tag%", "amount=1").To("ResultedDate", "E"));
        await Hidden("4712", S("text.toNumber", "text=%Wort[0:4]%").To("TextAsNumber", "Zahl"), S("var.set", "name=E", "value=%Zahl + 1%"));
        await Hidden("4711", S("loop.count", "from=%Pin%", "to=%Pin%").With(S("var.set", "name=E", "value=%LoopIndex%")));
    }
    [Fact] public async Task Sensitive_numbers_find_and_sort()
    {
        var r = await _l.Try(Pins(S("var.set", "name=N", "value=1"), S("var.increase", "name=N", "by=-1"), S("var.set", "name=L", "value=%[Pin, 5, 9000]%"), S("list.sort", "list=L"), S("var.set", "name=E", "value=%['a','b'][Pin - 4710]%")));
        Assert.True(r.Ok, r.Error); Assert.Equal([5d, 4711d, 9000d], ((List<object?>)_l.Vars["L"]!).Select(Val.Bare)); Assert.Equal("b", _l["E"]); Assert.Equal(0d, _l.Vars["N"]);
    }
    [Theory] [InlineData("list.remove", "list=L", "index=%Pin%")] [InlineData("flow.throw", "message=Wert %Pin%")] [InlineData("flow.stop", "result=error", "message=Wert %Pin%")] [InlineData("var.increase", "name=Wort")] [InlineData("var.set", "name=E", "value=%Wort * 2%")] [InlineData("var.set", "name=E", "value=%['a'][Pin]%")] [InlineData("date.add", "date=%Wort%")]
    public async Task An_error_never_shows_a_sensitive_value(string action, params string[] ps)
    {
        var r = await _l.Try(Pins(S("var.set", "name=L", "value=%['a']%"), S(action, ps))); Assert.False(r.Ok); Assert.DoesNotContain("4711", r.Error); Assert.DoesNotContain(_l.Events, e => (e.Text + Val.ToText(e.Value)).Contains("4711"));
    }
    [Fact] public async Task A_short_secret_is_hidden_only_as_a_whole_word()
    {
        var f = F(S("var.set", "name=P", "value=7"), S("var.set", "name=L", "value=%['a']%"), S("list.remove", "list=L", "index=%P + 10%"), S("flow.log", "text=x")); f.Variables = [new() { Name = "P", Sensitive = true }];
        Assert.Equal("Position •••••• gibt es nicht, die Liste hat 1 Einträge.", (await _l.Try(f)).Error);
    }
    // ---- a sensitive value arrives as it is
    [Fact] public async Task Files_get_the_real_sensitive_value()
    {
        var r = await _l.Try(Pins(S("var.set", "name=T", "value=%{^['a','b'],[Pin, Wort],[1, Tag]}%"), S("file.writeCsv", "table=%T%", "file=a.csv"), S("file.writeCsv", "table=%T%", "file=a.csv", "mode=append"), S("file.write", "file=a.txt", "text=%[Pin, Wort]%", "newline=false"), S("file.write", "file=a.txt", "text=-%[Pin]%", "newline=false", "mode=append")));
        Assert.True(r.Ok, r.Error); Assert.Equal(["a;b", "4711;4711x", "1;2026-12-30", "4711;4711x", "1;2026-12-30"], File.ReadAllLines(_l.At("a.csv"))); Assert.Equal("4711" + Environment.NewLine + "4711x-4711", File.ReadAllText(_l.At("a.txt")));
        Assert.DoesNotContain(_l.Events, e => (e.Text + Val.ToText(e.Value)).Contains("4711"));
    }
    [Fact] public async Task Excel_gets_the_real_sensitive_value()
    {
        var r = await _l.Try(Pins(S("excel.open", "mode=new"), S("excel.write", "value=%Pin%", "cell=A1"), S("excel.write", "value=%[Tag, Wort]%", "cell=A2"), S("excel.append", "value=%{^['a','b'],[Pin, 1]}%"), S("excel.read", "range=A1:B4").To("ExcelData", "D")));
        Assert.True(r.Ok, r.Error); Assert.Equal([4711d, new DateTime(2026, 12, 30), "4711x", 4711d], ((Table)_l.Vars["D"]!).Rows.Select(x => x[0]));
    }
    [Theory] [InlineData("json.write", "Json", "{\"n\":4711,\"l\":[\"4711x\"]}", "value=%{'n': Pin, 'l': [Wort]}%")] [InlineData("table.toText", "CsvText", "a\r\n4711\r\n", "table=%{^['a'],[Pin]}%")] [InlineData("text.join", "JoinedText", "4711,4711x", "list=%[Pin, Wort]%", "separator=comma")]
    [InlineData("var.set", "E", "4711-5", "name=E", "value=%join([Pin, 5], '-')%")] [InlineData("var.set", "E", "{\"n\":4711}", "name=E", "value=%text({'n': Pin})%")] [InlineData("var.set", "E", "x [{\"a\":4711}]", "name=E", "value=x %{^['a'],[Pin]}%")] [InlineData("var.set", "E", "x{\"n\":4711}", "name=E", "value=%'x' + {'n': Pin}%")]
    public async Task Text_made_from_sensitive_values_is_real_and_secret(string action, string output, string want, params string[] ps)
    {
        var r = await _l.Try(Pins(S(action, ps))); Assert.True(r.Ok, r.Error); Assert.Equal(want, Bare(_l.Vars[output])); Assert.DoesNotContain(_l.Events, e => (e.Text + Val.ToText(e.Value)).Contains("4711"));
    }
    [Fact] public async Task Text_without_sensitive_values_stays_readable()
    {
        await _l.Ok(S("json.write", "value=%{'n': 1}%"), S("table.toText", "table=%{^['a'],[1]}%")); Assert.Equal("{\"n\":1}", _l["Json"]); Assert.StartsWith("a", _l["CsvText"]);
    }
    [Fact] public async Task Rows_that_differ_in_a_sensitive_value_are_no_duplicates()
    {
        var r = await _l.Try(Pins(S("var.set", "name=T", "value=%{^['a'],[Pin],[Wort],[Pin]}%"), S("table.deleteDuplicates", "table=T"))); Assert.True(r.Ok, r.Error); Assert.Equal(2, ((Table)_l.Vars["T"]!).Rows.Count);
    }
    [Fact] public async Task An_error_about_a_sensitive_list_or_object_shows_dots()
    {
        var e = await _l.Try(Pins(S("var.set", "name=O", "value=%{'a': 'x\"y' + Pin, 'b': Tag}%"), S("file.read", "file=%O%"))); Assert.False(e.Ok); Assert.DoesNotContain("4711", e.Error); Assert.DoesNotContain("2026", e.Error);
    }
    [Fact] public async Task A_web_form_gets_the_real_sensitive_choice()
    {
        File.WriteAllText(_l.At("s.html"), "<select id=s><option value=1>Eins</option><option value=4711>Zwei</option></select>");
        var r = await _l.Try(Pins(S("browser.launch", "headless=true", "url=" + new Uri(_l.At("s.html"))), S("browser.select", "element=css=#s", "by=value", "option=%Pin%"), S("browser.close"))); Assert.True(r.Ok, r.Error);
    }
    // ---- format
    [Theory] [InlineData("%format('3.5', '0.00')%", "3,50")] [InlineData("%format('3,5', '0.00')%", "3,50")] [InlineData("%format('1234.5', 'N1')%", "1.234,5")] [InlineData("%format('7', '000')%", "007")] [InlineData("%format(3.5, '0.00')%", "3,50")]
    [InlineData("%format('2026-12-30', 'dd.MM.yyyy')%", "30.12.2026")] [InlineData("%format('30.12.2026', 'yyyy')%", "2026")] [InlineData("%format('3.5', 'dd.MM.')%", "03.05.")]
    public void Format_knows_numbers_from_dates(string t, string want) => Assert.Equal(want, Ev(t));
    [Fact] public void Format_keeps_a_secret_number_secret() => Assert.Equal("42,00", Bare(Ev("%format(N, '0.00')%", ("N", new SecretText("42")))));
    // ---- IBAN
    [Theory] [InlineData("Konto AT61 1904 3002 3457 3201 COBADEFF", "AT61 1904 3002 3457 3201")] [InlineData("AT611904300234573201 BIC COBADEFF", "AT611904300234573201")] [InlineData("DE89 3704 0044 0532 0130 00 BIC", "DE89 3704 0044 0532 0130 00")]
    [InlineData("BE68 5390 0754 7034 AT61 1904 3002 3457 3201 DE89 3704 0044 0532 0130 00", "BE68 5390 0754 7034|AT61 1904 3002 3457 3201|DE89 3704 0044 0532 0130 00")] [InlineData("AT611904300234573201 BE68539007547034 DE89370400440532013000", "AT611904300234573201|BE68539007547034|DE89370400440532013000")]
    [InlineData("GB29 NWBK 6016 1331 9268 19.", "GB29 NWBK 6016 1331 9268 19")] [InlineData("AT61 1904 3002 3457 3202", "AT61 1904 3002 3457 3202")] [InlineData("AT61 1904 3002 3457 3202 BE68 5390 0754 7034", "AT61 1904 3002 3457 3202|BE68 5390 0754 7034")] [InlineData("nichts", "")]
    public async Task Ibans_are_found_exactly(string text, string want) { await _l.Ok(S("text.entities", "kind=iban", "text=" + text)); Assert.Equal(want, string.Join("|", ((List<object?>)_l.Vars["Entities"]!).Select(Val.ToText))); }
    // ---- endless calls
    [Fact] public async Task Endless_calls_inside_blocks_end_with_a_message()
    {
        // Used to overflow the stack, which ends the whole program.
        var call = S("flow.runSubflow", "subflow=T"); for (var i = 0; i < 12; i++) call = (i % 2 == 0 ? S("if.if", "left=1", "right=1") : S("loop.count", "to=1")).With(call);
        var f = F(call); f.Subflows.Add(new() { Name = "T", Steps = [call] }); Assert.Contains("endlos", (await Task.Run(() => _l.Try(f))).Error);
    }
    [Theory] [InlineData("loop.while")] [InlineData("if.switch")] [InlineData("if.if")] public async Task A_broken_secret_pattern_is_not_quoted(string where)
    {
        var body = S("flow.exitSubflow");
        var s = where == "if.switch" ? S(where, "value=a").With(S("if.case", "op=matches", "value=(%Wort%").With(body)) : S(where, "left=a", "op=matches", "right=(%Wort%").With(body);
        var r = await _l.Try(Pins(s)); Assert.Contains("••••••", r.Error); Assert.DoesNotContain(_l.Events, e => (e.Text + Val.ToText(e.Value)).Contains("4711"));
    }
    // ---- objects
    [Theory] [InlineData("%['a', 'b']%")] [InlineData("{\"a\":1}")] [InlineData("%{^['a','b'],[1,2]}[0]%")] public async Task Setting_a_field_never_throws_other_data_away(string value)
    {
        var e = await _l.Fails(S("var.set", "name=O", "value=" + value), S("json.setField", "object=O", "field=b", "value=9")); Assert.Contains("„O“ ist kein Objekt", e); Assert.IsNotType<Obj>(_l.Vars["O"]);
    }
    [Fact] public async Task Setting_a_field_still_begins_a_new_object()
    {
        await _l.Ok(S("var.set", "name=Leer", "value="), S("json.setField", "object=Leer", "field=a", "value=1"), S("json.setField", "object=Neu", "field=a", "value=1"), S("json.setField", "object=Neu", "field=b", "value=2")); Assert.Equal("{\"a\":\"1\"}{\"a\":\"1\",\"b\":\"2\"}", _l["Leer"] + _l["Neu"]);
    }
    // ---- flow files
    [Theory] [InlineData("flow.json")] [InlineData("elements.json")] public void A_damaged_flow_can_go_back_to_an_earlier_version(string file)
    {
        var st = new FlowStore(_l.Dir); var f = F(S("flow.log", "text=alt")); f.Name = "A"; st.Save(f); st.SaveElements("A", [new() { Name = "Knopf", Selector = "x" }]); st.Backup("A", "x");
        File.WriteAllText(_l.At("A/" + file), "{\"kaputt\":"); st.Restore("A", Assert.Single(st.Versions("A")).Id);
        Assert.Equal("alt", st.Load("A").Main.Steps[0].Params["text"]); Assert.Equal("Knopf", Assert.Single(st.LoadElements("A")).Name);
        // What was there is still kept, and the list of versions copes with it.
        Assert.Contains(Directory.GetFiles(_l.At("A/.versionen")), x => File.ReadAllText(x) == "{\"kaputt\":"); Assert.Single(st.Versions("A"));
    }
    [Fact] public void A_damaged_flow_can_be_renamed()
    {
        var st = new FlowStore(_l.Dir); st.Save(new() { Name = "A" }); File.WriteAllText(_l.At("A/flow.json"), "{"); st.Rename("A", "B"); Assert.Equal("{", File.ReadAllText(_l.At("B/flow.json"))); Assert.False(Directory.Exists(_l.At("A")));
    }
    // ---- numbers
    [Theory] [InlineData("%round(1.005, 2)%", "1.01")] [InlineData("%round(-1.005, 2)%", "-1.01")] [InlineData("%round(2.5)%", "3")] [InlineData("%floor(0.29 * 100)%", "29")] [InlineData("%floor(-0.5)%", "-1")] [InlineData("%ceil(1.1 * 100)%", "110")] [InlineData("%ceil(1.2)%", "2")] [InlineData("%round(1234567890123456789, 0) = 1234567890123456789%", "True")]
    [InlineData("%format(1.005, 'N2')%", "1,01")] [InlineData("%format(2.675, 'F2')%", "2,68")] [InlineData("%format(1234.5, 'N0')%", "1.235")] [InlineData("%format(0.125, 'P1')%", "12,5 %")]
    public void Money_is_rounded_as_on_paper(string t, string want) => Assert.Equal(want, Val.ToText(Ev(t)).Replace((char)160, ' '));
    [Fact] public async Task Actions_round_as_on_paper()
    {
        await _l.Ok(S("text.fromNumber", "number=1.005"), S("var.truncate", "value=2.675", "mode=round").To("TruncatedValue", "R"), S("var.truncate", "value=%19.99 * 100%").To("TruncatedValue", "G"), S("var.truncate", "value=%0.29 * 100%", "mode=decimal").To("TruncatedValue", "N"));
        Assert.Equal(("1,01", "2.68", "1999", "0"), (_l["FormattedNumber"], _l["R"], _l["G"], _l["N"]));
    }
    [Theory] [InlineData("%0.1 + 0.2 = 0.3%", true)] [InlineData("%0.1 + 0.2 > 0.3%", false)] [InlineData("%0.1 + 0.2 <= '0.3'%", true)] [InlineData("%0.1 + 0.2 - 0.3 = 0%", true)] [InlineData("%0.3 = 0.30000001%", false)] [InlineData("%123456789012345 = 123456789012346%", false)] [InlineData("%9007199254740991 = 9007199254740990%", false)] [InlineData("%contains([0.1 + 0.2], 0.3)%", true)]
    public void Numbers_that_look_equal_are_equal(string t, bool want) => Assert.Equal(want, Ev(t));
    [Fact] public async Task A_loop_in_tenths_ends_in_time()
    {
        await _l.Ok(S("var.set", "name=S", "value=0"), S("var.set", "name=N", "value=0"), S("loop.while", "left=%S%", "op=lt", "right=1").With(S("var.increase", "name=S", "by=0.1"), S("var.increase", "name=N"))); Assert.Equal("10", _l["N"]);
        await _l.Ok(S("var.set", "name=L", "value=%[0.1 + 0.2, 0.3]%"), S("list.distinct", "list=L"), S("list.subtract", "first=%[0.1 + 0.2]%", "second=%[0.3]%")); Assert.Single((List<object?>)_l.Vars["L"]!); Assert.Empty((List<object?>)_l.Vars["ListDifference"]!);
    }
    [Theory] [InlineData("%0 * -5%")] [InlineData("%-Z%")] [InlineData("%round(-0.001, 2)%")] [InlineData("%0.3 - 0.1 - 0.2%")] public void Zero_has_no_sign(string t) => Assert.Equal("0", Val.ToText(Ev(t, ("Z", 0d))));
    [Fact] public async Task Long_ids_never_turn_into_powers_of_ten()
    {
        // Which long numbers fit into a double exactly is chance, so only some of them were affected.
        await _l.Ok(S("json.parse", "json={\"a\":120000000000000000,\"b\":1234567890123456,\"c\":-5000000000000000000,\"d\":100000000000000000000}"), S("var.set", "name=U", "value=%JsonObject.a%/%JsonObject.b%/%JsonObject.c%/%JsonObject.d%"), S("json.write", "value=%{'a': JsonObject.a}%"));
        Assert.Equal("120000000000000000/1234567890123456/-5000000000000000000/100000000000000000000", _l["U"]); Assert.Equal("{\"a\":120000000000000000}", _l["Json"]);
    }
    // ---- validator
    [Fact] public void A_note_may_contain_anything() => Assert.Empty(Validator.Check(Reg, F(S("flow.comment", "text=19% MwSt, früher %Alt%"), S("flow.region", "name=50% Rabatt")), []));
    [Fact] public void A_label_in_a_disabled_block_does_not_count()
    {
        Step old = S("flow.region", "name=alt").With(S("flow.label", "name=L")), on = S("flow.region", "name=neu").With(S("flow.label", "name=L")); old.Disabled = true;
        Assert.Empty(Validator.Check(Reg, F(old, S("flow.label", "name=L"), S("flow.goto", "label=L")), [])); Assert.NotEmpty(Validator.Check(Reg, F(on, S("flow.label", "name=L")), []));
    }
    // ---- where it went wrong
    [Theory] [InlineData(false)] [InlineData(true)] public async Task An_error_in_a_subflow_names_the_step_inside(bool nested)
    {
        Step bad = S("flow.throw", "message=x"), call = S("flow.runSubflow", "subflow=T"); var f = F(nested ? S("flow.region", "name=r").With(call) : call); f.Subflows.Add(new() { Name = "T", Steps = [bad] });
        var r = await _l.Try(f); Assert.Equal(("x", bad.Id), (r.Error, r.ErrorStep));
    }
    [Fact] public async Task The_same_message_again_names_the_right_step()
    {
        var bad = S("if.if", "left=%Fehlt%", "right=1").With(S("flow.log", "text=a")); var r = await _l.Try(S("flow.log", "text=%Fehlt%").Err("continue"), bad); Assert.Equal(bad.Id, r.ErrorStep);
    }
    // ---- dates
    [Theory] [InlineData("dd/MM/yyyy", "31/12/2026")] [InlineData("MM/dd/yyyy HH:mm", "12/31/2026 14:05")] [InlineData("dd.MM.yyyy", "31.12.2026")] [InlineData("d", "31.12.2026")] public async Task A_date_looks_like_its_format(string format, string want)
    {
        await _l.Ok(S("text.fromDate", "date=2026-12-31 14:05", "format=" + format)); Assert.Equal(want, _l["FormattedDateTime"]); Assert.Equal(want, Ev("%format('2026-12-31 14:05', '" + format + "')%"));
    }
    [Theory] [InlineData("de", "en-US")] [InlineData("en", "de-DE")] public async Task Month_names_can_be_read_back(string lang, string windows)
    {
        var was = System.Globalization.CultureInfo.CurrentCulture; L.Lang = lang; System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(windows);
        try { await _l.Ok(S("text.fromDate", "date=2026-12-31", "format=d MMMM yyyy"), S("text.toDate", "text=%FormattedDateTime%", "format=d MMMM yyyy")); Assert.Equal("2026-12-31", _l["TextAsDateTime"]); }
        finally { System.Globalization.CultureInfo.CurrentCulture = was; L.Lang = "de"; }
    }
    [Fact] public async Task A_missing_label_names_the_goto()
    {
        var go = S("flow.goto", "label=%X%"); var r = await _l.Try(S("flow.log", "text=%Fehlt%").Err("continue"), S("var.set", "name=X", "value=weg"), S("if.if", "left=1", "right=1").With(go)); Assert.Contains("„weg“", r.Error); Assert.Equal(go.Id, r.ErrorStep);
    }
    // Stands for a list that is being emptied while it is shown.
    sealed class Shrinking { public override string ToString() => throw new ArgumentOutOfRangeException("count"); }
    [Fact] public async Task No_log_line_is_lost_while_a_list_changes()
    {
        var seen = ""; var r = new AblaufPilot.App.Runs((n, d) => { if (n == "steps") seen += System.Text.Json.JsonSerializer.Serialize(d); });
        var f = F(S("flow.log", "text=zeile")); f.Variables.Add(new() { Name = "L", Direction = "in" }); _l.Flows["Test"] = f;
        await r.TryStart("Test", new() { Inputs = new() { ["L"] = new List<object?> { new Shrinking() } } }, "@test", _l)!; await Task.Delay(300); Assert.Contains("zeile", seen);
    }
    [Fact] public async Task A_flow_can_be_read_while_it_is_saved()
    {
        var st = new FlowStore(_l.Dir); var f = F([.. Enumerable.Range(0, 200).Select(_ => S("flow.log", "text=x"))]); f.Name = "A"; st.Save(f); var stop = false;
        var readers = Enumerable.Range(0, 3).Select(_ => Task.Run(() => { while (!Volatile.Read(ref stop)) st.Load("A"); })).ToArray();
        try { for (var i = 0; i < 200; i++) st.Save(f); } finally { Volatile.Write(ref stop, true); }
        await Task.WhenAll(readers);
    }
    [Fact] public async Task A_web_address_ends_before_the_punctuation()
    {
        await _l.Ok(S("text.entities", "kind=url", "text=Siehe https://a.de/x?y=1, dann (https://b.de/z). Oder https://c.de/A_(B)! Und https://d.de/.")); Assert.Equal(["https://a.de/x?y=1", "https://b.de/z", "https://c.de/A_(B)", "https://d.de/"], ((List<object?>)_l.Vars["Entities"]!).Select(Val.ToText));
    }
}
