using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>One test per bug found in the second search through the engine.</summary>
public sealed class KernNachTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    static object? Ev(string t, params (string, object?)[] vars) { var d = vars.ToDictionary(v => v.Item1, v => v.Item2); return Expr.Eval(t, d.TryGetValue); }
    static FlowVar Hidden(string n, string v) => new() { Name = n, Default = v, Sensitive = true };
    static Flow With(Flow f, params FlowVar[] v) { f.Variables = [.. v]; return f; }
    string J(string v) => Val.ToJson(Val.Bare(_l.Vars[v]));
    static List<string> Errors(Flow f) => [.. Validator.Check(Reg, f, []).Where(i => i.Level == "error").Select(i => i.Message)];
    List<string> Logs(string level) { lock (_l.Events) return [.. _l.Events.Where(e => e.Kind == RunEventKind.Log && e.Level == level).Select(e => e.Text!)]; }
    // ---- size comparisons
    [Theory] [InlineData("%'31.12.2026' > '01.01.2027'%", false)] [InlineData("%'31.12.2026' < '2027-01-01'%", true)] [InlineData("%'2026-12-31 08:15' >= '31.12.2026'%", true)] [InlineData("%'9' < '10'%", true)] [InlineData("%'abc' < 'abd'%", true)] [InlineData("%'2026-12-31' = '31.12.2026'%", false)] [InlineData("%'' < 5%", false)]
    public void Dates_as_text_compare_as_dates(string t, bool want) => Assert.Equal(want, Ev(t));
    [Fact] public async Task Dates_as_text_compare_as_dates_in_a_filter()
    {
        await _l.Ok(S("table.fromCsv", "csv=Datum\n15.01.2027\n31.12.2026\n02.02.2027"), S("table.filter", "table=DataTable", "column=Datum", "op=lt", "value=01.01.2027"), S("var.set", "name=D", "value=31.12.2026"), S("if.if", "left=%D%", "op=lt", "right=01.01.2027").With(S("var.set", "name=Ja", "value=1")));
        Assert.Equal("[{\"Datum\":\"31.12.2026\"}]", J("FilteredTable")); Assert.Equal("1", _l["Ja"]);
    }
    [Fact] public void Comparing_and_sorting_use_one_order()
    {
        object?[] a = [10d, "9", "9,5", "10,50", "1.234,56", "1,234.56", "1,234", "0,125", "1.234.567", "abc", "1a", "", null, true, 2d, "31.12.2026", "2027-01-01", "1.1.2027", "zz", 0.1 + 0.2, 0.3, "0,3"];
        foreach (var x in a) foreach (var y in a)
        {
            var c = Val.Compare(x, y);
            if (c is { } n) Assert.Equal(Math.Sign(Val.Order(x).CompareTo(Val.Order(y))), Math.Sign(n)); else Assert.True(Val.IsEmpty(x) != Val.IsEmpty(y));
            foreach (var z in a) if (c < 0 && Val.Compare(y, z) < 0) Assert.True(Val.Compare(x, z) is null or < 0, $"{x} < {y} < {z}");
        }
    }
    [Theory] [InlineData("%'9,50' > 10%", false)] [InlineData("%'10,50' > '9,50'%", true)] [InlineData("%'1.234,56' > 100%", true)] [InlineData("%'1,234.56' > 100%", true)] [InlineData("%'-2,5' < 0%", true)] [InlineData("%'0,125' < '0,5'%", true)] [InlineData("%'1,234' = 1.234%", false)] [InlineData("%'9,50' = '9,5'%", false)] [InlineData("%'9,50' = 9.5%", true)] [InlineData("%9.5 <> '9,50'%", false)] [InlineData("%1234.56 = '1.234,56'%", true)] [InlineData("%'00123' = 123%", true)] [InlineData("%'00123' = '123'%", false)] [InlineData("%'00123,5' = '123,5'%", false)] [InlineData("%contains([9.5, 1], '9,50')%", true)]
    public void Numbers_with_a_comma_compare_as_numbers(string t, bool want) => Assert.Equal(want, Ev(t));
    [Fact] public void Numbers_with_a_comma_stay_text_when_they_could_mean_two_things() { Assert.Equal(3, Val.Order("1,234").Rank); Assert.Equal(3, Val.Order("1,2,3").Rank); Assert.Equal(3, Val.Order("10,50 €").Rank); }
    [Fact] public async Task Numbers_with_a_comma_are_filtered_and_sorted()
    {
        await _l.Ok(S("table.fromCsv", "csv=P\n1,50\n10,50\n9,50"), S("table.filter", "table=DataTable", "column=P", "op=gt", "value=5"), S("table.sort", "table=DataTable", "column=P"), S("var.set", "name=L", "value=%['9,5','10,5','100,0','2,0','1.000,0']%"), S("list.sort", "list=L"));
        Assert.Equal("[{\"P\":\"10,50\"},{\"P\":\"9,50\"}]", J("FilteredTable")); Assert.Equal("[{\"P\":\"1,50\"},{\"P\":\"9,50\"},{\"P\":\"10,50\"}]", J("DataTable")); Assert.Equal("[\"2,0\",\"9,5\",\"10,5\",\"100,0\",\"1.000,0\"]", J("L"));
    }
    // ---- secrets in messages
    [Theory] [InlineData("flow.runSubflow", "subflow=%P%")] [InlineData("flow.goto", "label=%P%")] [InlineData("flow.onError", "then=subflow", "target=%P%")] [InlineData("flow.onError", "then=goto", "target=x%P%")]
    public async Task A_secret_target_is_not_quoted(string action, params string[] ps)
    {
        foreach (var inside in new[] { false, true })
        {
            var s = S(action, ps); if (action == "flow.onError") s.With(S("flow.throw", "message=x"));
            var f = With(F(inside ? S("flow.runSubflow", "subflow=T") : s), Hidden("P", "Zebra(Secret77")); f.Subflows.Add(new() { Name = "T", Steps = [s] });
            var r = await _l.Try(f); Assert.Contains("••••••", r.Error); Assert.DoesNotContain(_l.Events, e => (e.Text + Val.ToText(e.Value)).Contains("Zebra"));
        }
    }
    [Fact] public async Task A_secret_flow_name_is_not_logged() { _l.Flows["Zebra77"] = F(S("flow.log", "text=a")); Assert.True((await _l.Try(With(F(S("flow.runFlow", "flow=%P%")), Hidden("P", "Zebra77")))).Ok); Assert.Equal(["[••••••] a"], Logs("info")); }
    [Fact] public async Task Only_the_secret_part_of_a_message_is_covered()
    {
        Flow Fl(Step s) => With(F(s), Hidden("P", "Zebra77"), new() { Name = "U", Default = "max" });
        await _l.Try(Fl(S("flow.log", "text=Hallo %U%, %P% und %upper(P)%."))); Assert.Equal(["Hallo max, •••••• und ••••••."], Logs("info"));
        Assert.Equal("Kennwort •••••• falsch", (await _l.Try(Fl(S("flow.throw", "message=Kennwort %P% falsch")))).Error);
        Assert.Equal("Anmeldung max mit •••••• fehlgeschlagen", (await _l.Try(Fl(S("flow.stop", "result=error", "message=Anmeldung %U% mit %P% fehlgeschlagen")))).Error);
        Assert.Equal("••••••", (await _l.Try(Fl(S("flow.throw", "message=%'Kennwort ' + P%")))).Error);
        Assert.DoesNotContain(_l.Events, e => (e.Text + Val.ToText(e.Value)).Contains("zebra", StringComparison.OrdinalIgnoreCase));
    }
    [Theory] [InlineData("7", "a%P%b %P%x", "a••••••b ••••••x")] [InlineData(" ", "a%P%b", "a••••••b")] [InlineData("7", "Schritt 7: x%P%", "Schritt ••••••: x••••••")] [InlineData("aa", "%P%a", "••••••a")] [InlineData("geheim", "geheim ist %P%", "•••••• ist ••••••")] [InlineData("a\"b\\c", "-%P%-", "-••••••-")]
    public async Task A_short_secret_never_shows_in_the_log(string secret, string text, string want) { await _l.Try(With(F(S("flow.log", "text=" + text)), Hidden("P", secret))); Assert.Equal([want], Logs("info")); }
    [Fact] public async Task A_multiline_secret_is_covered_as_a_whole_and_by_line()
    {
        await _l.Try(With(F(S("flow.log", "text=Anfang\n%P%\nEnde")), Hidden("P", "erste1\nab\ndritte3"))); Assert.Equal(["Anfang\n••••••\nEnde"], Logs("info"));
        var r = await _l.Try(With(F(S("text.toNumber", "text=Zeile eins\n%P%")), Hidden("P", "erste1\ndritte3"))); Assert.DoesNotContain("erste", r.Error); Assert.DoesNotContain("dritte", r.Error);
    }
    [Fact] public async Task A_literal_line_that_equals_the_secret_is_covered() { await _l.Try(With(F(S("flow.log", "text=Zebra77\nx %P%")), Hidden("P", "Zebra77"))); Assert.Equal(["••••••\nx ••••••"], Logs("info")); }
    [Fact] public async Task Only_the_secret_part_of_a_quoted_path_is_covered()
    {
        var e = (await _l.Try(With(F(S("file.read", "file=Ordner x%P%y\\a.txt")), Hidden("P", "q7")))).Error!; Assert.Contains("Ordner x••••••y", e); Assert.DoesNotContain("q7", e);
    }
    // ---- checking a flow
    [Fact] public void Blanks_are_a_value_in_a_text_field()
    {
        Assert.Empty(Errors(F(S("text.replace", "text=a b", "find= "), S("text.pad", "text=5", "char= "), S("text.split", "text=a b", "separator=custom", "custom= "), S("text.replace", "text=a", "find=\n"))));
        Assert.Equal(["„Datei“ fehlt.", "„Suchen nach“ fehlt."], Errors(F(S("file.read", "file= "), S("text.replace", "text=a", "find="))));
    }
    [Fact] public void The_suggested_name_counts_as_set() => Assert.Empty(Errors(F(S("var.set"), S("flow.log", "text=%NewVar%"))));
    [Fact] public void Lists_and_tables_have_to_come_from_somewhere()
    {
        Assert.Equal(["Variable „L“ wird nirgends gesetzt.", "Variable „T“ wird nirgends gesetzt."], Errors(F(S("list.add", "list=L", "item=1"), S("table.sort", "table=%T%", "column=a"))));
        Assert.Empty(Errors(With(F(S("list.create").To("List", "L"), S("list.add", "list= %L% ", "item=1"), S("var.set", "name=T", "value=%{^['a'],[1]}%"), S("table.sort", "table=t", "column=a"), S("var.increase", "name=N"), S("json.setField", "object=O", "field=a"), S("list.clear", "list=Ein"), S("flow.log", "text=%N% %O%")), new FlowVar { Name = "Ein" })));
    }
    [Theory] [InlineData("%round()%", false)] [InlineData("%replace('a', 'b')%", false)] [InlineData("%if(true, 1)%", false)] [InlineData("%contains(x)%", false)] [InlineData("%now()%", true)] [InlineData("%round(1)%", true)] [InlineData("%join(x)%", true)] [InlineData("%replace('a', 'b', 'c')%", true)] [InlineData("%if(true, 1, 2)%", true)] [InlineData("%upper('a', 'b')%", true)] [InlineData("%max(1, 2, 3)%", true)]
    public void A_function_without_enough_values_is_reported(string t, bool good) => Assert.Equal(good, Expr.Check(t, new List<string>()) is null);
    [Fact] public void Every_function_works_with_the_fewest_values_the_check_allows()
    {
        foreach (var n in Functions.Names)
        {
            var need = Enumerable.Range(0, 4).First(i => Expr.Check($"%{n}({string.Join(", ", Enumerable.Repeat("'1'", i))})%", new List<string>()) is null);
            Assert.NotNull((object?)Ev($"%{n}({string.Join(", ", Enumerable.Repeat("'1'", need))})%") ?? "");
            if (need > 0) Assert.Throws<FlowException>(() => Ev($"%{n}({string.Join(", ", Enumerable.Repeat("'1'", need - 1))})%"));
        }
    }
    [Fact] public async Task A_name_in_percent_signs_is_the_same_variable()
    {
        var f = With(F(S("var.set", "name=Kunde", "value=%Kunde%!")), new FlowVar { Name = "%Kunde%", Direction = "inout", Default = "a" }); Assert.Empty(Errors(f));
        Assert.Equal("a!", (await _l.Try(f)).Outputs["%Kunde%"]); Assert.Equal("b!", (await _l.Try(f, new() { Inputs = new(StringComparer.OrdinalIgnoreCase) { ["Kunde"] = "b" } })).Outputs["%Kunde%"]);
    }
    // ---- jumps and starts
    [Fact] public async Task A_label_with_a_percent_sign_can_be_reached()
    {
        await _l.Ok(S("flow.goto", "label=100%%"), S("var.set", "name=Falsch", "value=1"), S("flow.label", "name=100%%")); Assert.False(_l.Vars.ContainsKey("Falsch"));
        await _l.Ok(S("flow.throw", "message=x").Err("goto", "100%%"), S("var.set", "name=Falsch", "value=1"), S("flow.label", "name=100%%")); Assert.False(_l.Vars.ContainsKey("Falsch"));
    }
    [Fact] public async Task A_start_at_a_missing_step_runs_nothing() { var r = await _l.Try(F(S("var.set", "name=E", "value=1")), new() { StartAt = "weg" }); Assert.Contains("gibt es nicht mehr", r.Error); Assert.False(_l.Vars.ContainsKey("E")); }
    [Fact] public async Task Deeply_nested_blocks_can_be_saved_and_run()
    {
        static Flow Deep(int n, Step s) { for (var i = 0; i < n; i++) s = S("flow.region", "name=" + i).With(s); return F(s); }
        var store = new FlowStore(_l.At("flows")); var f = Deep(99, S("var.set", "name=E", "value=1")); store.Save(f); store.Backup("Test", "x"); store.Restore("Test", store.Versions("Test").Single().Id);
        Assert.True((await _l.Try(store.Load("Test"))).Ok); Assert.Equal("1", _l["E"]);
        Assert.Contains("höchstens 100", Assert.Throws<FlowException>(() => store.Save(Deep(150, S("flow.log", "text=x")))).Message); Assert.Equal(100, store.List().Single().Steps);
        // Calls itself 50 times through 99 blocks. Without care this overflows the stack.
        f = Deep(1, S("flow.runSubflow", "subflow=T")); f.Subflows.Add(new() { Name = "T", Steps = Deep(97, S("if.if", "left=%N%", "op=lt", "right=50").With(S("var.increase", "name=N"), S("flow.runSubflow", "subflow=T"))).Main.Steps }); f.Variables = [new() { Name = "N", Default = "0" }]; var r = await Task.Run(() => _l.Try(f)); Assert.True(r.Ok, r.Error); Assert.Equal("50", _l["N"]);
    }
    [Fact] public void The_designer_can_hand_over_deeply_nested_blocks()
    {
        var s = S("flow.log", "text=x"); for (var i = 0; i < 99; i++) s = S("flow.region", "name=a").With(s);
        var json = System.Text.Json.JsonSerializer.Serialize(new { id = 1, method = "flow.check", args = new { flow = F(s), elements = Array.Empty<UiElement>() } }, Val.Json);
        using var d = System.Text.Json.JsonDocument.Parse(json, new() { MaxDepth = Val.Json.MaxDepth }); Assert.Empty(Validator.Check(Reg, System.Text.Json.JsonSerializer.Deserialize<Flow>(d.RootElement.GetProperty("args").GetProperty("flow"), Val.Json)!, []));
    }
    // ---- expressions
    [Fact] public void A_long_chain_of_not_does_not_end_the_program() { Assert.Equal(true, Ev("%" + string.Concat(Enumerable.Repeat("not ", 100000)) + "true%")); Assert.Equal(false, Ev("%not true%")); Assert.Equal(true, Ev("%not not 1%")); Assert.Equal(1d, Ev("%1%")); }
    [Fact] public void A_number_cannot_be_added_to_a_date()
    {
        var d = ("D", (object?)new DateTime(2026, 12, 31));
        Assert.Contains("„Zu Datum addieren“", Assert.Throws<FlowException>(() => Ev("%D + 1%", d)).Message); Assert.Contains("„Zu Datum addieren“", Assert.Throws<FlowException>(() => Ev("%D + 1%", ("D", new SecretText(d.Item2!)))).Message);
        Assert.Equal("2026-12-31 x", Ev("%D + ' x'%", d)); Assert.Equal("2026-12-311", Ev("%D + '1'%", d)); Assert.Equal("2026-12-311", Ev("%D + text(1)%", d)); Assert.Equal("2026-12-311", Ev("%'2026-12-31' + 1%"));
    }
    [Fact] public async Task Emoji_stay_whole()
    {
        var e = "\U0001F600"; Assert.Equal(e, Ev($"%'{e}x'[0]%")); Assert.Equal(e, Ev($"%'x{e}'[-1]%")); Assert.Equal("x", Ev($"%'{e}x'[2]%")); Assert.Equal("a", Ev($"%'a{e}b'[0:2]%")); Assert.Equal(e + "b", Ev($"%'a{e}b'[2:]%")); Assert.Equal("a" + e, Ev($"%'a{e}b'[:3]%"));
        await _l.Ok(S("text.sub", $"text=a{e}b", "length=2"), S("text.pad", "text=5", "char=" + e, "length=3"), S("text.pad", "text=5", "side=right", "char=ab", "length=3").To("PaddedText", "R")); Assert.Equal(("a", e + e + "5", "5aa"), (_l["Subtext"], _l["PaddedText"], _l["R"]));
        Assert.Equal("a…", Val.Short("a" + e + "b", 2));
    }
    // ---- texts and dates
    [Theory] [InlineData("NaN", "de")] [InlineData("Infinity", "inv")] [InlineData("∞", "de")] [InlineData("-∞", "en")] public async Task Nan_is_not_a_number(string t, string culture) => Assert.Contains("ist keine Zahl", await _l.Fails(S("text.toNumber", "text=" + t, "culture=" + culture)));
    [Theory] [InlineData("inv", "1234.57")] [InlineData("en", "1,234.57")] [InlineData("de", "1.234,57")] public async Task The_neutral_notation_has_no_thousands_separator(string culture, string want) { await _l.Ok(S("text.fromNumber", "number=1234.567", "culture=" + culture)); Assert.Equal(want, _l["FormattedNumber"]); }
    [Fact] public async Task Half_months_are_refused()
    {
        foreach (var u in new[] { "months", "years" }) Assert.Contains("ganze Zahl", await _l.Fails(S("date.add", "date=2027-03-01", "amount=1.5", "unit=" + u)));
        await _l.Ok(S("date.add", "date=2027-03-01", "amount=%0.1 * 30%", "unit=months"), S("date.add", "date=2027-03-01", "amount=-1", "unit=years").To("ResultedDate", "J")); Assert.Equal(("2027-06-01", "2026-03-01"), (_l["ResultedDate"], _l["J"]));
    }
    [Theory] [InlineData("Tel +49 (0) 30 1234-567 / 030 12345 oder 0171/2345678", "+49 (0) 30 1234-567|030 12345|0171/2345678")] [InlineData("030 / 1234567, 030/1234567", "030 / 1234567|030/1234567")] [InlineData("IBAN DE89 3704 0044 0532 0130 00 Tel 0301 2345678", "0301 2345678")] [InlineData("030 12345/+49 171 2345678", "030 12345|+49 171 2345678")]
    public async Task Phone_numbers_are_found_one_by_one(string text, string want) { await _l.Ok(S("text.entities", "kind=phone", "text=" + text)); Assert.Equal(want, string.Join("|", Val.ToList(_l.Vars["Entities"]).Select(Val.ToText))); }
    [Theory] [InlineData("2026-12-31", "2026|12|31")] [InlineData("-5 bis -3,5, Saldo:-7 (-8)", "-5|-3,5|-7|-8")] public async Task A_hyphen_after_a_digit_is_no_minus(string text, string want) { await _l.Ok(S("text.entities", "kind=number", "text=" + text)); Assert.Equal(want, string.Join("|", Val.ToList(_l.Vars["Entities"]).Select(Val.ToText))); }
    // ---- tables
    [Fact] public async Task Collected_rows_are_a_table()
    {
        await _l.Ok(S("var.set", "name=T", "value=%{^['a','b'],[1,2],[3,4]}%"), S("list.create").To("List", "L"), S("table.toText", "table=%L%").To("CsvText", "Leer"), S("loop.foreach", "list=%T%").With(S("list.add", "list=L", "item=%CurrentItem%")),
            S("table.toText", "table=%L%"), S("table.toText", "table=%T[0]%").To("CsvText", "Eine"), S("table.merge", "first=%L%", "second=%T%"), S("table.join", "first=%T%", "second=%L%", "firstKey=a", "secondKey=a"));
        Assert.Equal("a;b|1;2|3;4|", _l["CsvText"].ReplaceLineEndings("|")); Assert.Equal("a;b|1;2|", _l["Eine"].ReplaceLineEndings("|")); Assert.Equal(4, ((Table)_l.Vars["MergedTable"]!).Rows.Count); Assert.Equal(2, ((Table)_l.Vars["JoinedTable"]!).Rows.Count); Assert.Equal("", _l["Leer"].Trim());
        Assert.Contains("Tabelle erwartet", await _l.Fails(S("table.toText", "table=%['x', 'y']%")));
    }
    [Fact] public async Task A_row_of_another_table_is_matched_by_name()
    {
        await _l.Ok(S("table.create", "columns=Name,Ort").To("DataTable", "A"), S("var.set", "name=B", "value=%{^['ort','Name'],['Bonn','Max']}%"), S("var.set", "name=C", "value=%{^['x','y'],['Eva','Ulm']}%"), S("var.set", "name=D", "value=%{^['Ort'],['Kiel']}%"),
            S("table.addRow", "table=A", "values=%B[0]%"), S("table.addRow", "table=A", "values=%C[0]%"), S("table.addRow", "table=A", "values=%D[0]%"));
        Assert.Equal("[{\"Name\":\"Max\",\"Ort\":\"Bonn\"},{\"Name\":\"Eva\",\"Ort\":\"Ulm\"},{\"Name\":\"\",\"Ort\":\"Kiel\"}]", J("A"));
    }
    [Fact] public async Task Joining_finds_every_equal_key()
    {
        await _l.Ok(S("var.set", "name=A", "value=%{^['K'],[1],['01'],['x']}%"), S("var.set", "name=B", "value=%{^['K','V'],['1.0','a'],['01','b'],['1','c'],['y','d'],[1,'e']}%"), S("table.join", "first=%A%", "second=%B%", "firstKey=K", "secondKey=K", "mode=full"));
        Assert.Equal(["1a", "1b", "1c", "1e", "01b", "01e", "x", "d"], ((Table)_l.Vars["JoinedTable"]!).Rows.Select(r => Val.ToText(r[0]) + Val.ToText(r[2])));
    }
    [Fact] public async Task Joining_large_tables_is_fast()
    {
        Table Big(int from) { var t = new Table(["K"]); for (var i = 0; i < 50_000; i++) t.Rows.Add([(from + i).ToString()]); return t; }
        var f = F(S("table.join", "first=%A%", "second=%B%", "firstKey=K", "secondKey=K", "mode=full")); f.Variables = [new() { Name = "A" }, new() { Name = "B" }]; var w = System.Diagnostics.Stopwatch.StartNew();
        Assert.True((await _l.Try(f, new() { Inputs = new() { ["A"] = Big(0), ["B"] = Big(25_000) } })).Ok); Assert.Equal(75_000, ((Table)_l.Vars["JoinedTable"]!).Rows.Count); Assert.True(w.Elapsed.TotalSeconds < 10, w.Elapsed.ToString());
    }
    [Fact] public void A_column_named_like_a_number_is_found() { var t = new Table(["2024", "b"]); t.AddRow([1d, 2d]); Assert.Equal(1d, Ev("%T[0][2024]%", ("T", t))); Assert.Equal(2d, Ev("%T[0][1]%", ("T", t))); Assert.Throws<FlowException>(() => Ev("%T[0][7]%", ("T", t))); }
    [Theory] [InlineData("-1e30", "1e30")] [InlineData("0", "1e30")] [InlineData("-9.3e18", "0")] public async Task Random_numbers_refuse_limits_that_are_too_large(string min, string max) => Assert.Contains("zu groß", await _l.Fails(S("var.random", "min=" + min, "max=" + max, "count=2")));
    [Fact] public async Task Random_numbers_work_in_a_very_large_range() { await _l.Ok(S("var.random", "min=-9e18", "max=9e18", "count=5", "unique=true")); Assert.All(Val.ToList(_l.Vars["RandomNumber"]), x => Assert.InRange((double)x!, -9e18, 9e18)); }
    // ---- messages
    [Fact] public async Task An_unknown_input_of_another_flow_is_reported()
    {
        _l.Flows["Kind"] = With(F(S("flow.log", "text=%Name%")), new FlowVar { Name = "Name" }); await _l.Ok(S("flow.runFlow", "flow=Kind", "inputs=name=a\nNmae=b"));
        Assert.Equal(["[Kind] a"], Logs("info")); Assert.Equal(["Der Flow „Kind“ hat keine Eingabe „Nmae“, der Wert wird nicht benutzt."], Logs("warn"));
    }
    [Fact] public async Task Rounding_to_too_many_or_negative_places()
    {
        await _l.Ok(S("var.truncate", "mode=round", "value=1.25", "digits=40"), S("var.truncate", "mode=round", "value=1e16", "digits=20").To("TruncatedValue", "G")); Assert.Equal((1.25, 1e16), ((double)_l.Vars["TruncatedValue"]!, (double)_l.Vars["G"]!));
        Assert.Contains("nicht negativ", await _l.Fails(S("var.truncate", "mode=round", "value=1", "digits=-2"))); Assert.Contains("nicht negativ", Assert.Throws<FlowException>(() => Ev("%round(1, -2)%")).Message);
    }
    [Fact] public async Task The_delay_before_a_retry_may_be_anything()
    {
        await _l.Ok(S("flow.onError", "retries=1", "delay=-0.001").With(S("var.increase", "name=N"), S("flow.throw", "message=x"))); Assert.Equal(2d, _l.Vars["N"]);
        using var stop = new CancellationTokenSource(300); var bad = S("flow.throw", "message=x"); bad.OnError = new() { Retries = 1, RetryDelay = 1e10 };
        foreach (var s in new[] { S("flow.onError", "retries=1", "delay=1e10").With(S("flow.throw", "message=x")), bad }) Assert.True((await _l.Try(F(s), ct: stop.Token)).Cancelled);
    }
    [Fact] public async Task A_broken_pattern_is_explained()
    {
        foreach (var s in new[] { S("text.split", "text=a", "separator=custom", "custom=(", "regex=true"), S("text.parse", "text=a", "find=(", "regex=true"), S("text.replace", "text=a", "find=(", "regex=true"), S("if.if", "left=a", "op=matches", "right=("), S("var.set", "name=E", "value=%match('a', '(')%") })
            Assert.Equal("Das Muster „(“ ist kein gültiger regulärer Ausdruck.", await _l.Fails(s));
        L.Lang = "en"; Assert.Equal("The pattern \"(\" is not a valid regular expression.", await _l.Fails(S("text.parse", "text=a", "find=(", "regex=true")));
        L.Lang = "de"; Assert.Equal("Das Muster braucht für diesen Text zu lange.", Runner.Describe(new System.Text.RegularExpressions.RegexMatchTimeoutException("x", "y", TimeSpan.FromSeconds(1))));
    }
    [Theory, InlineData("crypto.hash"), InlineData("crypto.hmac"), InlineData("crypto.hashFile"), InlineData("crypto.hmacFile")]
    public async Task An_unknown_hash_algorithm_is_named(string action)
    {
        File.WriteAllText(_l.At("a.txt"), "a");
        var s = S(action, "algorithm=CRC", action.EndsWith("File") ? "file=a.txt" : "text=a"); if (action.Contains("hmac")) s.Params["key"] = "k";
        Assert.Equal("Das Verfahren „CRC“ gibt es nicht.", await _l.Fails(s));
    }
    // ---- a number and a text with a comma
    [Fact] public void Equal_fits_the_order_for_numbers_and_texts()
    {
        object?[] a = [9.5, 1234.56, 1.234, 1234d, 123d, 0d, "9.5", "9,50", "9.50", "1.234,56", "1,234.56", "1,234", "00123", "0,0", "-9,5", "abc", "", "31.12.2026", new DateTime(2026, 12, 31)];
        foreach (var x in a) foreach (var y in a) if (Val.AreEqual(x, y)) { Assert.Equal(0, Val.Order(x).CompareTo(Val.Order(y))); Assert.Equal(Val.Hash(x), Val.Hash(y)); } else if (x is double && y is string or double) Assert.NotEqual(0, Val.Compare(x, y));
    }
    [Fact] public async Task Equal_finds_numbers_with_a_comma_everywhere()
    {
        await _l.Ok(S("table.fromCsv", "csv=A;P\nx;9,50\ny;12,00\nz;1,234"), S("var.set", "name=p", "value=9.5"), S("table.filter", "table=DataTable", "column=P", "op=eq", "value=%p%").To("FilteredTable", "Eq"), S("table.filter", "table=DataTable", "column=P", "op=ne", "value=%p%").To("FilteredTable", "Ne"), S("table.filter", "table=DataTable", "column=P", "op=eq", "value=%1.234%").To("FilteredTable", "No"),
            S("if.if", "left=9,50", "op=eq", "right=%p%").With(S("var.set", "name=Ja", "value=1")), S("var.set", "name=L", "value=%[9.5, 7, 9.5]%"), S("list.remove", "list=L", "by=value", "value=9,50", "all=true"), S("var.set", "name=D", "value=%[9.5, '9,50', '00123', '123']%"), S("list.distinct", "list=D"),
            S("var.set", "name=T", "value=%{^['P'],[9.5],[19.5]}%"), S("table.find", "table=T", "find=9,50", "replace=true", "with=8,25"), S("table.join", "first=%DataTable%", "second=%{^['K','V'],[9.5,'da']}%", "firstKey=P", "secondKey=K", "mode=inner"));
        Assert.Equal(("x", "y,z", "", "1", "[7]", "[9.5,\"00123\",\"123\"]", "[{\"P\":8.25},{\"P\":19.5}]", "da"), (A("Eq"), A("Ne"), A("No"), _l["Ja"], J("L"), J("D"), J("T"), Val.ToText(((Table)_l.Vars["JoinedTable"]!).Rows.Single()[^1])));
        string A(string v) => string.Join(",", ((Table)_l.Vars[v]!).Rows.Select(r => Val.ToText(r[0])));
    }
    [Fact] public async Task Excel_finds_a_number_by_a_text_with_a_comma()
    {
        await _l.Ok(S("excel.open", "mode=new"), S("excel.write", "value=%{^['P','V'],[9.5,'a'],[19.5,'b'],['9,50','c']}%"), S("excel.lookup", "value=9,50"), S("excel.find", "find=9,50"), S("excel.find", "find=9,50", "whole=true", "replace=true", "with=8,25").To("Cells", "W"), S("excel.read", "range=A1:A3"));
        Assert.Equal(("True", "a", "[\"A1\",\"A3\"]", "[\"A1\",\"A3\"]"), (_l["Found"], _l["LookupResult"], J("Cells"), J("W"))); Assert.Equal([8.25, 19.5, "8,25"], ((Table)_l.Vars["ExcelData"]!).Rows.Select(r => r[0]));
    }
    // ---- rows collected in a list
    [Fact] public async Task Collected_rows_can_be_filtered_sorted_and_searched()
    {
        await _l.Ok(S("var.set", "name=T", "value=%{^['P','N'],[3,'c'],[1,'a'],[2,'b']}%"), S("list.create").To("List", "L"), S("list.create").To("List", "Leer"), S("loop.foreach", "list=%T%").With(S("list.add", "list=L", "item=%CurrentItem%")),
            S("table.filter", "table=%L%", "column=P", "op=ge", "value=2"), S("table.sort", "table=L", "column=P", "desc=true"), S("table.getColumn", "table=L", "column=N"), S("table.find", "table=L", "find=b"), S("table.filter", "table=Leer", "column=P", "op=eq", "value=1").To("FilteredTable", "Nichts"), S("table.sort", "table=Leer", "column=P"), S("list.add", "list=L", "item=%T[1]%"));
        Assert.Equal(("[{\"P\":3,\"N\":\"c\"},{\"P\":2,\"N\":\"b\"}]", "[\"c\",\"b\",\"a\"]", "[{\"Row\":1,\"Column\":\"N\"}]", "[]", "[]"), (J("FilteredTable"), J("ColumnAsList"), J("Matches"), J("Nichts"), J("Leer"))); Assert.Equal(4, ((List<object?>)_l.Vars["L"]!).Count); Assert.Equal("[{\"P\":3,\"N\":\"c\"},{\"P\":1,\"N\":\"a\"},{\"P\":2,\"N\":\"b\"}]", J("T"));
        foreach (var s in new[] { S("table.filter", "table=L", "column=P", "op=eq", "value=1"), S("table.sort", "table=L", "column=P") }) Assert.Equal("„L“ ist keine Tabelle.", await _l.Fails(S("var.set", "name=L", "value=%[1,2]%"), s));
    }
    // ---- secrets in paths
    [Theory] [InlineData("Zebra/77x", "Zebra\\77x")] [InlineData("Zebra//77x", "77x")] [InlineData("Zebra\\77x", "77x")] [InlineData("Zebra77.", "Zebra77")] [InlineData("zz/../Zebra77", "Zebra77")]
    public async Task A_secret_in_a_path_stays_covered(string secret, string leak)
    {
        foreach (var s in new[] { S("file.read", "file=C:\\nix\\%P%\\a.txt"), S("file.read", "file=C:/nix/%P%"), S("folder.files", "folder=C:\\nix\\%P%"), S("excel.open", "file=C:\\nix\\%P%.xlsx"), S("zip.create", "files=C:\\nix\\%P%", "archive=C:\\nix\\a.zip") })
        {
            var r = await _l.Try(With(F(s), Hidden("P", secret))); Assert.Contains("••••••", r.Error); Assert.Contains("nix", r.Error); Assert.DoesNotContain(_l.Events, e => e.Kind != RunEventKind.Variable && e.Text?.Contains(leak) == true);
        }
    }
    [Theory] [InlineData("Zebra 77/x", "Zebra%2077%2Fx")] [InlineData("Zebra 77/x", "Zebra%2077/x")] [InlineData("Zebra/ü7", "Zebra%2f%c3%bc7")] [InlineData("Zebra 77", "Zebra%2077")] [InlineData("a%41b7", "a%41b7")]
    public void A_secret_in_an_address_stays_covered(string secret, string shown)
    {
        var r = new Runner(Reg, F(), _l, new()); var c = new Ctx(r, S("http.request", "url=%P%"), Reg.Find("http.request")!); r.Set("P", new SecretText(secret)); c.Value("url");
        string? text = null; r.Event += e => text = e.Text; c.Log($"Fehler bei http://h/{shown}?x=100% \\ 5/2 %"); Assert.Equal("Fehler bei http://h/••••••?x=100% \\ 5/2 %", text);
    }
    // ---- names of inputs
    [Fact] public async Task An_input_in_percent_signs_reaches_the_flow()
    {
        _l.Flows["Kind"] = With(F(S("var.increase", "name=x")), new FlowVar { Name = "x", Direction = "inout", Default = "1" });
        foreach (var i in new[] { "x=5", "%%x%%=5", "%{'%%x%%': 5}%" }) { var r = await _l.Try(S("flow.runFlow", "flow=Kind", "inputs=" + i)); Assert.True(r.Ok, i + r.Error); Assert.Equal("{\"x\":6}", J("FlowOutputs")); }
        Assert.Empty(Logs("warn"));
    }
    // ---- IBAN and phone
    [Theory] [InlineData("Konto de89 3704 0044 0532 0130 00 Tel 030 123456", "030 123456")] [InlineData("De89 3704 0044 0532 0130 00", "")] [InlineData("tel de 0301 2345678", "0301 2345678")] [InlineData("gb29 nwbk 6016 1331 9268 19 und DE89370400440532013000 oder 0171 2345678", "0171 2345678")]
    public async Task A_small_iban_is_no_phone_number(string text, string want) { await _l.Ok(S("text.entities", "kind=phone", "text=" + text)); Assert.Equal(want, string.Join("|", Val.ToList(_l.Vars["Entities"]).Select(Val.ToText))); }
}
