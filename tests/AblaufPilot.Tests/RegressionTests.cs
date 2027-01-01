using System.Text;
using AblaufPilot.App;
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
    [Fact] public async Task Sorting_copes_with_empty_and_mixed_values()
    {
        await _l.Ok(S("date.add", "date=2026-01-31", "amount=1"), S("var.set", "name=L", "value=%['abc', ResultedDate, 10, '', '2025-01-01', '9']%"), S("list.sort", "list=L"));
        Assert.Equal("[\"\",\"9\",10,\"2025-01-01\",\"2026-02-01T00:00:00\",\"abc\"]", J("L"));
        await _l.Ok(S("var.set", "name=T", "value=%{^['a'],['abc'],['True'],[10],['1a'],['']}%"), S("table.sort", "table=T", "column=a"));
    }
    [Fact] public void Sort_order_is_consistent()
    {
        object?[] a = [10d, "9", "abc", "1a", "", null, true, 2d, "2", "zz", new DateTime(2026, 1, 1), "2025-01-01"];
        foreach (var x in a) foreach (var y in a) foreach (var z in a)
            if (Val.Order(x).CompareTo(Val.Order(y)) < 0 && Val.Order(y).CompareTo(Val.Order(z)) < 0) Assert.True(Val.Order(x).CompareTo(Val.Order(z)) < 0, $"{x} < {y} < {z}");
    }
    [Fact] public async Task Long_numbers_in_json_keep_their_digits()
    {
        await _l.Ok(S("json.parse", "json={\"id\":12345678901234567890123,\"b\":9007199254740993,\"c\":900719925474099,\"d\":1.5}"));
        Assert.Equal("{\"id\":\"12345678901234567890123\",\"b\":\"9007199254740993\",\"c\":900719925474099,\"d\":1.5}", J("JsonObject"));
    }
    [Theory]
    [InlineData("{\"subflows\":null,\"variables\":null}")]
    [InlineData("{\"subflows\":[null,{\"name\":\"Main\",\"steps\":null}]}")]
    [InlineData("{\"subflows\":[{\"name\":\"Main\",\"steps\":[null,{\"action\":\"flow.log\",\"params\":null},{\"id\":null,\"action\":\"flow.label\",\"params\":{\"name\":null}}]}]}")]
    public void Flow_files_with_gaps_can_be_listed_and_checked(string json)
    {
        var s = new FlowStore(_l.Dir); Directory.CreateDirectory(_l.At("A")); File.WriteAllText(_l.At("A/flow.json"), json);
        Assert.Single(s.List().ToList()); Validator.Check(Reg, s.Load("A"), []);
    }
    [Fact] public void Damaged_elements_give_a_clear_message()
    {
        var s = new FlowStore(_l.Dir); s.Save(new() { Name = "A" }); File.WriteAllText(_l.At("A/elements.json"), "{");
        Assert.Contains("elements.json", Assert.Throws<FlowException>(() => s.LoadElements("A")).Message);
    }
    [Theory] [InlineData("CON")] [InlineData("nul")] [InlineData("COM1")] [InlineData("aux.x")] public void Reserved_names_are_refused(string n) => Assert.Throws<FlowException>(() => FlowStore.CheckName(n));
    [Theory] [InlineData("Konto")] [InlineData("COM10")] [InlineData("Con Bericht")] [InlineData("Auxilium.x")] public void Similar_names_are_fine(string n) => FlowStore.CheckName(n);
    [Fact] public async Task Parallel_saves_do_not_collide()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => { for (var n = 0; n < 50; n++) FlowStore.WriteAtomic(_l.At("x.json"), "a" + i); })));
        Assert.Single(Directory.GetFiles(_l.Dir));
    }
    [Fact] public async Task Csv_separator_inside_quotes_is_text()
    {
        await _l.Ok(S("table.fromCsv", "csv=\"a;b;c\",\"d\"\n1,2")); Assert.Equal(["a;b;c", "d"], ((Table)_l.Vars["DataTable"]!).Columns);
    }
    [Fact] public async Task Csv_with_one_column_keeps_empty_values()
    {
        await _l.Ok(S("var.set", "name=T", "value=%{^['a'],['x'],[''],['y']}%"), S("table.toText", "table=%T%"), S("table.fromCsv", "csv=%CsvText%")); Assert.Equal(3, ((Table)_l.Vars["DataTable"]!).Rows.Count);
    }
    [Theory]
    [InlineData("%Leer.Count > 0 and Leer[0] = 'a'%", "False")] [InlineData("%Leer.Count = 0 or Leer[0] = 'a'%", "True")]
    [InlineData("%if(Leer.Count > 0, Leer[0], 'nix')%", "nix")] [InlineData("%if(Leer.Count = 0, if(1 = 2, Weg, 'b'), Weg)%", "b")]
    [InlineData("%1 = 2 or 1 = 1 and 2 = 2%", "True")] [InlineData("%1 = 1 or Weg and Weg%", "True")]
    public void Unneeded_parts_are_not_evaluated(string t, string want)
    {
        var v = new Dictionary<string, object?> { ["Leer"] = new List<object?>() }; Assert.Equal(want, Val.ToText(Expr.Eval(t, v.TryGetValue)));
    }
    [Fact] public void Unneeded_parts_are_still_checked() => Assert.NotNull(Expr.Check("%1 = 1 or gibtsnicht(1)%", []));
    [Theory] [InlineData("%30.12.2026%")] [InlineData("%1.2.3%")] public void A_bare_date_is_reported_as_a_mistake(string t)
    {
        Assert.NotNull(Expr.Check(t, [])); Assert.Throws<FlowException>(() => Expr.Eval(t, (string _, out object? v) => { v = null; return false; }));
    }
    [Theory] [InlineData("goto")] [InlineData("subflow")] public void Error_block_needs_an_existing_target(string then)
        => Assert.Contains(Validator.Check(Reg, F(S("flow.onError", "then=" + then, "target=weg").With(S("flow.log", "text=a"))), []), i => i.Param == "target");
    [Fact] public void Error_subflow_is_found_in_any_case()
    {
        var f = F(S("flow.log", "text=a").Err("subflow", "TEIL")); f.Subflows.Add(new() { Name = "Teil" }); Assert.Empty(Validator.Check(Reg, f, []));
    }
    [Fact] public void Jump_into_another_block_is_reported()
    {
        Assert.NotEmpty(Validator.Check(Reg, F(S("flow.goto", "label=X"), S("flow.region", "name=R").With(S("flow.label", "name=X"))), []));
        Assert.Empty(Validator.Check(Reg, F(S("flow.region", "name=R").With(S("if.if", "left=1", "right=1").With(S("flow.goto", "label=x"))), S("flow.label", "name=X")), []));
    }
    [Fact] public async Task Equal_values_are_found_however_they_are_written()
    {
        await _l.Ok(S("list.common", "first=%[1, 2]%", "second=%['1.0', '2']%"), S("list.subtract", "first=%[1, 2, 3]%", "second=%['1.0', '3']%")); Assert.Equal("[1,2]|[2]", J("IntersectionList") + "|" + J("ListDifference"));
    }
    [Fact] public async Task Join_matches_numbers_written_differently()
    {
        await _l.Ok(S("var.set", "name=A", "value=%{^['K'], ['1.50'], [2], ['x']}%"), S("var.set", "name=B", "value=%{^['K','V'], [1.5, 'a'], ['2', 'b'], ['y', 'c']}%"), S("table.join", "first=%A%", "second=%B%", "firstKey=K", "secondKey=K", "mode=full"));
        Assert.Equal("a,b,,c", string.Join(",", ((Table)_l.Vars["JoinedTable"]!).Rows.Select(x => Val.ToText(x[2]))));
    }
    [Fact] public async Task Setting_a_variable_copies_the_value()
    {
        await _l.Ok(S("list.create", "items=a"), S("var.set", "name=K", "value=%List%"), S("list.add", "list=K", "item=b"), S("json.parse", "json={\"a\":{\"b\":1}}"), S("var.set", "name=O", "value=%JsonObject%"), S("json.setField", "object=O", "field=a", "value=2"));
        Assert.Equal("[\"a\"]|{\"a\":{\"b\":1}}", J("List") + "|" + J("JsonObject"));
    }
    [Fact] public async Task A_value_can_be_put_into_itself()
    {
        // Used to end in an endless recursion that took the whole program down.
        await _l.Ok(S("list.create", "items=a"), S("list.add", "list=List", "item=%List%"), S("json.parse", "json={\"a\":1}"), S("json.setField", "object=JsonObject", "field=b", "value=%JsonObject%"),
            S("var.set", "name=T", "value=%{^['a'],[1]}%"), S("table.setCell", "table=T", "row=0", "column=a", "value=%T%"), S("table.addColumn", "table=T", "name=b", "value=%T%"));
        Assert.Equal("[\"a\",[\"a\"]]|{\"a\":1,\"b\":{\"a\":1}}", J("List") + "|" + J("JsonObject")); J("T");
    }
    [Fact] public async Task Inputs_are_copies()
    {
        var given = new List<object?> { "a" };
        var f = F(S("list.add", "list=L", "item=b")); f.Variables = [new() { Name = "L" }];
        await _l.Try(f, new() { Inputs = { ["L"] = given } }); Assert.Single(given);
    }
    [Fact] public async Task Western_european_files_keep_the_euro_sign()
    {
        await _l.Ok(S("file.write", "file=a.txt", "text=5 € „ja“ ü", "newline=false", "encoding=ansi"), S("file.read", "file=a.txt")); Assert.Equal(0x80, File.ReadAllBytes(_l.At("a.txt"))[2]); Assert.Equal("5 € „ja“ ü", _l["FileContents"]);
    }
    [Fact] public async Task Missing_target_folders_are_created()
    {
        await _l.Ok(S("file.write", "file=a.txt", "text=x"), S("crypto.encryptFile", "file=a.txt", "target=n1\\a.bin", "password=x"), S("crypto.decryptFile", "file=n1\\a.bin", "target=n2\\a.txt", "password=x"), S("xml.write", "xml=<a/>", "file=n3\\a.xml"),
            S("file.fromBase64", "base64=YQ==", "file=n4\\a.bin"), S("file.toBinary", "file=a.txt"), S("file.fromBinary", "data=%BinaryData%", "file=n5\\a.bin"));
        Assert.Equal(6, Directory.GetFiles(_l.Dir, "a.*", SearchOption.AllDirectories).Length);
    }
    [Theory] [InlineData("ISO-8859-1", 28591)] [InlineData("windows-1252", 1252)] [InlineData("utf-8", 65001)] [InlineData("utf-16", 65001)]
    public async Task Xml_is_read_in_its_encoding(string says, int page)
    {
        File.WriteAllText(_l.At("a.xml"), $"<?xml version=\"1.0\" encoding=\"{says}\"?><a>ü</a>", Encoding.GetEncoding(page));
        await _l.Ok(S("xml.read", "file=a.xml"), S("xml.getValue", "xml=%XmlDocument%", "xpath=/a")); Assert.Equal("ü", _l["XmlElementValue"]);
    }
    [Theory] [InlineData("Bericht 30.12.2026", "Bericht 30.12.2026.pdf")] [InlineData("Neu", "Neu.pdf")] [InlineData("Neu.txt", "Neu.txt")] [InlineData("Dr. Meier", "Dr. Meier.pdf")]
    public async Task Renaming_keeps_the_extension(string text, string want)
    {
        File.WriteAllText(_l.At("a.pdf"), "x"); await _l.Ok(S("file.rename", "files=a.pdf", "mode=name", "text=" + text)); Assert.Equal(want, string.Join(",", Directory.GetFiles(_l.Dir).Select(Path.GetFileName)));
    }
    [Theory] [InlineData("", "[]")] [InlineData("a", "[\"a\"]")] [InlineData("a\r\nb\r\n", "[\"a\",\"b\"]")] [InlineData("a\n\n\n", "[\"a\",\"\",\"\"]")]
    public async Task Reading_lines_keeps_exactly_the_lines(string text, string want) { File.WriteAllText(_l.At("a.txt"), text); await _l.Ok(S("file.read", "file=a.txt", "as=list")); Assert.Equal(want, J("FileContents")); }
    [Theory] [InlineData("a;b\r\n1;2")] [InlineData("a;b\r\n1;2\r\n")] public async Task Csv_append_starts_a_new_line(string before)
    {
        File.WriteAllText(_l.At("a.csv"), before); await _l.Ok(S("file.writeCsv", "table=%{^['a','b'],[3,4]}%", "file=a.csv", "mode=append")); Assert.Equal(["a;b", "1;2", "3;4"], File.ReadAllLines(_l.At("a.csv")));
    }
    [Fact] public async Task Zip_keeps_files_with_the_same_name()
    {
        foreach (var d in new[] { "x", "y" }) { Directory.CreateDirectory(_l.At(d)); File.WriteAllText(_l.At(d + "/a.txt"), d); }
        await _l.Ok(S("zip.create", "files=x\\a.txt\ny\\a.txt", "archive=z.zip"), S("zip.extract", "archive=z.zip", "target=r")); Assert.Equal(["a (2).txt", "a.txt"], Directory.GetFiles(_l.At("r")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }
    [Fact] public async Task Zip_keeps_empty_folders()
    {
        Directory.CreateDirectory(_l.At("x/leer/tief")); File.WriteAllText(_l.At("x/a.txt"), "a"); await _l.Ok(S("zip.create", "files=x", "archive=z.zip"), S("zip.extract", "archive=z.zip", "target=r")); Assert.True(Directory.Exists(_l.At("r/x/leer/tief"))); Assert.True(File.Exists(_l.At("r/x/a.txt")));
    }
    [Fact] public async Task Zip_accepts_paths_as_people_write_them()
    {
        Directory.CreateDirectory(_l.At("x")); File.WriteAllText(_l.At("x/a.txt"), "a"); Environment.SetEnvironmentVariable("ABLAUF_TEST_DIR", _l.At("x"));
        await _l.Ok(S("zip.create", "files=x\\\n%%ABLAUF_TEST_DIR%%\\?.txt\n", "archive=z.zip"), S("zip.extract", "archive=z.zip", "target=r")); Assert.True(File.Exists(_l.At("r/x/a.txt"))); Assert.True(File.Exists(_l.At("r/a.txt")));
    }
    [Fact] public async Task Empty_sheet_gives_an_empty_table() { await _l.Ok(S("excel.open", "mode=new"), S("excel.read")); Assert.Equal("[]", J("ExcelData")); }
    [Theory] [InlineData("A:A", 3, 1)] [InlineData("1:1", 1, 2)] public async Task Whole_columns_end_with_the_data(string range, int rows, int cols)
    {
        await _l.Ok(S("excel.open", "mode=new"), S("excel.write", "value=x", "cell=A1"), S("excel.write", "value=y", "cell=A3"), S("excel.write", "value=z", "cell=B1"), S("excel.read", "range=" + range));
        var t = (Table)_l.Vars["ExcelData"]!; Assert.Equal((rows, cols), (t.Rows.Count, t.Columns.Count));
    }
    [Fact] public async Task Excel_replace_keeps_numbers()
    {
        await _l.Ok(S("excel.open", "mode=new"), S("excel.write", "value=%2025%", "cell=A1"), S("excel.find", "find=2025", "replace=true", "with=2026"), S("excel.read", "range=A1")); Assert.Equal(2026d, _l.Vars["ExcelData"]);
    }
    [Fact] public async Task Table_replace_keeps_numbers()
    {
        await _l.Ok(S("var.set", "name=T", "value=%{^['a'],[2025],['2025']}%"), S("table.find", "table=T", "find=2025", "replace=true", "with=2026")); Assert.Equal("[{\"a\":2026},{\"a\":\"2026\"}]", J("T"));
    }
    [Fact] public async Task Excel_opens_a_sheet_by_number()
    {
        await _l.Ok(S("excel.open", "mode=new"), S("excel.addSheet", "name=Zwei"), S("excel.save", "file=a.xlsx"), S("excel.close"), S("excel.open", "file=a.xlsx", "sheet=2"), S("excel.activeSheet")); Assert.Equal("Zwei", _l["SheetName"]);
    }
    [Fact] public void Preview_is_a_snapshot()
    {
        var l = new List<object?> { 1d }; var t = new Table(["a"]); t.AddRow([1d]); var o = new Obj { ["a"] = 1d };
        var p = new[] { Val.Preview(l), Val.Preview(t), Val.Preview(o) }; var before = System.Text.Json.JsonSerializer.Serialize(p);
        l.Add(2d); t.AddRow([2d]); t.AddColumn("b"); o["b"] = 2d; Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(p));
    }
    [Fact] public async Task Loop_without_active_steps_takes_breaks()
    {
        var k = S("flow.log", "text=x"); k.Disabled = true; using var c = new CancellationTokenSource(400);
        var before = Environment.CpuUsage.TotalTime; await _l.Try(F(S("loop.while", "left=1", "right=1").With(k)), ct: c.Token); Assert.True((Environment.CpuUsage.TotalTime - before).TotalMilliseconds < 5000);
    }
    [Fact] public async Task Script_does_not_wait_for_programs_it_left_running()
    {
        var t = DateTime.Now; await _l.Ok(S("script.cmd", "code=start \"\" /b cmd /c \"ping -n 9 127.0.0.1 >nul\"\necho fertig")); Assert.True((DateTime.Now - t).TotalSeconds < 5, "waited"); Assert.Equal("fertig", _l["ScriptOutput"]);
    }
    /// <summary>A web server for one answer, written byte by byte, so broken answers are possible too.</summary>
    static (string Url, Task Done) Serve(string head, byte[] body, int holdMs = 0)
    {
        var s = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); s.Start(); var port = ((System.Net.IPEndPoint)s.LocalEndpoint).Port;
        return ($"http://127.0.0.1:{port}/", Task.Run(async () =>
        {
            using var c = await s.AcceptTcpClientAsync(); s.Stop(); var n = c.GetStream(); await n.ReadAtLeastAsync(new byte[4096], 16);
            await n.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\n" + head + "\r\n\r\n")); await n.WriteAsync(body); await n.FlushAsync(); await Task.Delay(holdMs);
        }));
    }
    [Theory] [InlineData("utf8")] [InlineData("\"utf-8\"")] [InlineData("gibtsnicht")] public async Task Unusual_charset_names_are_no_error(string cs)
    {
        var (u, _) = Serve("Content-Type: text/plain; charset=" + cs, Encoding.UTF8.GetBytes("Grüße"));
        await _l.Ok(S("http.request", "url=" + u)); Assert.Equal("Grüße", _l["WebServiceResponse"]);
        (u, _) = Serve("Content-Type: text/plain; charset=" + cs, Encoding.UTF8.GetBytes("Grüße"));
        await _l.Ok(S("http.download", "url=" + u, "to=text")); Assert.Equal("Grüße", _l["Downloaded"]);
    }
    [Fact] public async Task Stalled_answers_end_after_the_timeout()
    {
        foreach (var x in new[] { S("http.request", "timeout=1"), S("http.download", "to=text", "timeout=1"), S("http.download", "file=a.bin", "timeout=1") })
        {
            var (u, _) = Serve("Content-Length: 100", [65], 15000); x.Params["url"] = u; var t = DateTime.Now;
            Assert.False((await _l.Try(x)).Ok); Assert.True((DateTime.Now - t).TotalSeconds < 6, "waited too long");
        }
    }
    [Fact] public async Task Web_columns_may_contain_an_at_sign_in_the_selector()
    {
        File.WriteAllText(_l.At("s.html"), "<ul><li><a data-m='a@b' href='x1'>Eins</a></li><li><a data-m='a@b' href='x2'>Zwei</a></li></ul>");
        await _l.Ok(S("browser.launch", "headless=true", "url=" + _l.At("s.html")), S("browser.extract", "element=css=li", "fields=N=a[data-m=\"a@b\"]\nH=a[data-m=\"a@b\"]@href"));
        Assert.Equal("[{\"N\":\"Eins\",\"H\":\"x1\"},{\"N\":\"Zwei\",\"H\":\"x2\"}]", J("DataFromWebPage"));
    }
    [Fact] public async Task Failed_new_tab_does_not_stay_open()
    {
        await _l.Ok(S("browser.launch", "headless=true", "url=about:blank"), S("browser.newTab", "url=http://127.0.0.1:1/").Err("continue"), S("var.set", "name=N", "value=%Browser.TabCount%")); Assert.Equal("1", _l["N"]);
    }
    [Fact] public async Task Stopping_also_stops_the_sound()
    {
        var pcm = new byte[8000 * 8]; Array.Fill(pcm, (byte)128);
        using (var w = new BinaryWriter(File.Create(_l.At("s.wav")))) { w.Write("RIFF"u8); w.Write(36 + pcm.Length); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(8000); w.Write(8000); w.Write((short)1); w.Write((short)8); w.Write("data"u8); w.Write(pcm.Length); w.Write(pcm); }
        using var c = new CancellationTokenSource(500); var t = DateTime.Now; await _l.Try(F(S("workstation.sound", "what=file", "file=s.wav")), ct: c.Token); Assert.True((DateTime.Now - t).TotalSeconds < 4, "played on");
    }
    [Fact] public async Task Changed_user_variables_are_visible_at_once()
    {
        const string n = "ABLAUFPILOT_REGRESSION"; Environment.SetEnvironmentVariable(n, "alt");
        try { await _l.Ok(S("system.setEnv", "name=" + n, "value=neu"), S("system.getEnv", "name=" + n)); Assert.Equal("neu", _l["EnvironmentVariableValue"]); await _l.Ok(S("system.deleteEnv", "name=" + n), S("system.getEnv", "name=" + n)); Assert.Equal("", _l["EnvironmentVariableValue"]); }
        finally { Environment.SetEnvironmentVariable(n, null); Environment.SetEnvironmentVariable(n, null, EnvironmentVariableTarget.User); }
    }
    [Fact] public void Text_in_parentheses_after_a_key_is_text()
    {
        Assert.Equal(7, AblaufPilot.Actions.Native.ParseKeys("{Enter}(Text)").Count); Assert.Equal([0x11, 0x41], (int[])Assert.Single(AblaufPilot.Actions.Native.ParseKeys("{Control}({A})")));
    }
    [Fact] public void Plus_works_in_key_combinations() { Assert.Equal([0x11, 0xBB], AblaufPilot.Actions.Native.Combo("Ctrl++")); Assert.Equal([0xBB], AblaufPilot.Actions.Native.Combo("+")); }
    [Fact, Trait("Disturbs", "User")] public async Task Held_keys_are_released_at_the_end()
    {
        await _l.Ok(S("keys.press", "key=F24")); await Task.Delay(100); var down = AblaufPilot.Actions.Native.GetAsyncKeyState(0x87) < 0; if (down) AblaufPilot.Actions.Native.Key(0x87, false); Assert.False(down);
    }
    [Theory, Trait("Disturbs", "User")] [InlineData("dialog.file")] [InlineData("dialog.folder")] public async Task Stopping_closes_the_file_dialog(string a)
    {
        var title = "AblaufPilot-Test " + Guid.NewGuid().ToString("N")[..8]; bool Open() => AblaufPilot.Actions.Native.TopWindows().Any(h => AblaufPilot.Actions.Native.Title(h) == title);
        using var c = new CancellationTokenSource(); var run = _l.Try(F(S(a, "title=" + title)), ct: c.Token);
        for (var i = 0; i < 100 && !Open(); i++) await Task.Delay(100); Assert.True(Open(), "no dialog"); await Task.Delay(300); c.Cancel(); await run;
        for (var i = 0; i < 30 && Open(); i++) await Task.Delay(100); Assert.False(Open(), "still open");
    }
    [Fact] public async Task Pdf_merge_accepts_quoted_and_variable_paths()
    {
        File.WriteAllText(_l.At("s.html"), "<p>Hallo</p>"); await _l.Ok(S("browser.launch", "headless=true", "url=" + _l.At("s.html")), S("browser.pdf", "file=a.pdf"));
        Environment.SetEnvironmentVariable("AP_TESTDIR", _l.At("a.pdf")); await _l.Ok(S("pdf.merge", "files=\"" + _l.At("a.pdf") + "\"\n" + "%%AP_TESTDIR%%", "target=b.pdf")); Assert.True(File.Exists(_l.At("b.pdf")));
    }
    [Theory] [InlineData("3,5", 3.5)] [InlineData("3.5", 3.5)] [InlineData("1.234,5", 1234.5)] [InlineData("1.234.567", 1234567)] [InlineData("-7", -7)] public void Typed_numbers_follow_the_language(string s, double n) => Assert.Equal(n, Val.Typed(s));
    [Fact] public async Task Broken_time_zone_names_are_explained() { foreach (var z in new[] { "\\", "Nirgendwo" }) { var r = await _l.Try(F([S("date.now", "zone=" + z)])); Assert.Contains("Zeitzone", r.Error); } }
    [Fact] public async Task NaN_and_infinity_are_words_not_numbers()
    {
        foreach (var w in new[] { "NaN", "Infinity", "1e999" })
        {
            await _l.Ok(S("excel.open", "mode=new"), S("excel.write", "value=" + w, "cell=A1"), S("excel.read", "range=A1", "text=true").To("ExcelData", "D"), S("excel.close"));
            Assert.Contains(w, J("D"));
        }
        Assert.False(Val.TryNum("NaN", out _));
    }
    [Fact] public async Task Broken_date_format_is_explained() { var r = await _l.Try(F([S("text.toDate", "text=1", "format=Q")])); Assert.Contains("Format", r.Error); Assert.DoesNotContain("Input", r.Error); }
    [Fact] public async Task Impossible_sheet_names_are_explained()
    {
        foreach (var n in new[] { "a/b", "%' '%", new string('x', 32) })
            foreach (var s in new[] { S("excel.addSheet", "name=" + n), S("excel.renameSheet", "sheet=1", "name=" + n), S("excel.copySheet", "sheet=1", "name=" + n) })
            { var r = await _l.Try(F([S("excel.open", "mode=new"), s])); Assert.Contains("Blattname", r.Error); }
        var twice = await _l.Try(F([S("excel.open", "mode=new"), S("excel.addSheet", "name=Zwei"), S("excel.renameSheet", "sheet=1", "name=zwei")]));
        Assert.Contains("gibt es schon", twice.Error);
    }
    [Fact] public async Task Copying_cells_to_an_impossible_place_is_explained()
    {
        var r = await _l.Try(F([S("excel.open", "mode=new"), S("excel.write", "value=1", "cell=A1"), S("excel.copy", "range=A1", "target=hier")]));
        Assert.Contains("kein gültiger Bereich", r.Error);
    }
    [Fact] public async Task Row_zero_is_explained() { foreach (var a in new[] { "excel.insertRow", "excel.deleteRow" }) { var r = await _l.Try(F([S("excel.open", "mode=new"), S(a, "row=0")])); Assert.Contains("keine Zeile", r.Error); } }
    [Fact] public async Task A_disabled_If_switches_its_Else_off_too()
    {
        Step yes = S("if.if", "left=1", "op=eq", "right=1").With(S("var.set", "name=A", "value=1")), no = S("if.if", "left=1", "op=eq", "right=2").With(S("var.set", "name=B", "value=1")), off = S("if.if", "left=1", "op=eq", "right=2").With(S("var.set", "name=C", "value=1"));
        off.Disabled = true;
        foreach (var first in new[] { yes, no })
        {
            var f = F([first, off, S("if.else").With(S("var.set", "name=D", "value=1"))]);
            Assert.True((await _l.Try(f)).Ok); Assert.False(_l.Vars.ContainsKey("D"));
            Assert.Empty(Validator.Check(Lab.Reg, f, []));
        }
    }
    [Fact] public void A_variable_set_only_by_a_disabled_action_is_reported()
    {
        var set = S("var.set", "name=A", "value=1"); set.Disabled = true;
        Assert.Contains(Validator.Check(Lab.Reg, F([set, S("flow.log", "text=%A%")]), []), i => i.Message.Contains("„A“"));
    }
    [Fact] public void A_flow_keeps_its_own_spelling()
    {
        var st = new FlowStore(_l.Dir); var f = F(S("flow.log", "text=x")); f.Name = "Rechnung"; st.Save(f);
        Assert.Equal("Rechnung", st.Load("rechnung").Name);
    }
    static List<string> Seen(Take t) => t.Done().Steps.Select(s => s.Action + " " + s.Params.GetValueOrDefault("element") + " " + (s.Params.GetValueOrDefault("text") ?? s.Params.GetValueOrDefault("key"))).ToList();
    static async Task<List<string>> Settled(Take t) { var n = -1; for (var i = 0; i < 20 && t.Done().Steps.Count != n || i < 3; i++) { n = t.Done().Steps.Count; await Task.Delay(300); } return Seen(t); }
    [Fact] public async Task Enter_in_a_web_form_is_recorded_once_and_in_order()
    {
        File.WriteAllText(_l.At("s.html"), "<form onsubmit='return false'><input name=\"nutzer\"><input type=password name=\"kw\"><button>Los</button></form>");
        await using var b = await BrowserRef.Launch("edge", _l.At("s.html"), true, false, default);
        var t = new Take([]); await Recorder.Listen(b.Page.Context, "record", Recorder.Writer(t));
        await b.Page.ClickAsync("[name=nutzer]"); await b.Page.Keyboard.TypeAsync("jan"); await b.Page.Keyboard.PressAsync("Tab");
        await b.Page.Keyboard.TypeAsync("geheim"); await b.Page.Keyboard.PressAsync("Enter"); await Task.Delay(300); await b.Page.ClickAsync("button");
        Assert.Equal(["browser.fill nutzer jan", "flow.comment  " + "Kennwort nicht aufgezeichnet. Zugangsdaten anlegen und hier einsetzen.", "browser.fill kw ", "browser.keys kw Enter", "browser.click Los "], await Settled(t));
    }
    [Fact] public async Task Recording_twice_on_the_same_page_does_not_double_the_steps()
    {
        File.WriteAllText(_l.At("s.html"), "<button>Los</button>");
        await using var b = await BrowserRef.Launch("edge", _l.At("s.html"), true, false, default);
        var profile = (string)typeof(BrowserRef).GetField("_tempProfile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(b)!;
        for (var i = 0; i < 2; i++)
        {
            var c = (await BrowserRef.TryConnect(profile))!; var t = new Take([]);
            await Recorder.Listen(c.Contexts[0], "record", Recorder.Writer(t));
            await c.Contexts[0].Pages[0].ClickAsync("button"); Assert.Equal(["browser.click Los "], await Settled(t));
            await c.CloseAsync();
        }
    }
    [Fact] public async Task A_block_that_works_in_the_end_reports_no_error()
    {
        await _l.Ok(S("var.set", "name=N", "value=%0%"), S("flow.onError", "retries=1", "delay=0", "then=continue").With(S("var.set", "name=N", "value=%N + 1%"), S("if.if", "left=%N%", "op=lt", "right=2").With(S("flow.throw", "message=weg"))));
        Assert.Equal("2", _l["N"]); Assert.Equal("", _l["ErrorMessage"]);
    }
    [Fact] public async Task A_number_that_was_typed_in_counts()
    {
        var f = F(S("var.set", "name=N", "value=0"), S("loop.count", "from=1", "to=3").With(S("var.set", "name=N", "value=%N + 1%")), S("var.set", "name=M", "value=%Start + 5%"), S("var.set", "name=P", "value=007"), S("var.set", "name=Q", "value=%P + '1'%"));
        f.Variables.Add(new() { Name = "Start", Default = "10" }); var r = await _l.Try(f);
        Assert.True(r.Ok, r.Error); Assert.Equal(("3", "15", "0071"), (_l["N"], _l["M"], _l["Q"]));
    }
    [Fact] public void Text_typed_after_tab_or_a_shortcut_is_recorded()
    {
        Tracker.Hit H(string n, string type = "Edit", bool secret = false) => new(null!, default, n, n, type, secret);
        var text = new Dictionary<string, string> { ["A"] = "", ["B"] = "alt", ["Datei"] = "x.txt", ["Chat"] = "" }; Tracker.Hit? focus = null; var gone = false; var take = new Take([]);
        var t = new Typing(take, h => gone ? throw new System.Runtime.InteropServices.COMException("", unchecked((int)0x80040201)) : text[h.Name], () => focus);
        void Type(string to, string s) { text[to] = s; t.Typed(); }
        // Fields reached with Tab, a shortcut in between, and a password that must not be read.
        t.Click(H("A")); Type("A", "eins"); t.Tab(H("B")); focus = H("B"); t.Key("A", "{Ctrl+A}"); Type("B", "neu"); t.Tab(H("K", secret: true)); t.Typed(); t.Tab(null);
        // A dialog takes the focus on its own, and closes with Enter.
        t.Click(H("A", "Document")); focus = H("Datei"); t.Key("S", "{Ctrl+S}"); Type("Datei", "neu.txt"); t.Key("Enter", "{Enter}"); gone = true; t.Leave(); gone = false;
        // The program empties the field by itself.
        t.Click(H("Chat")); Type("Chat", "hallo"); focus = H("Chat"); t.Key("Enter", "{Enter}"); text["Chat"] = ""; t.Leave();
        Assert.Equal(["ui.setText A eins", "ui.focus B ", "keys.send  ", "ui.setText B neu", "flow.comment  Kennwort nicht aufgezeichnet. Zugangsdaten anlegen und hier einsetzen.", "ui.setText K ", "ui.focus A ", "keys.send  ", "ui.setText Datei neu.txt", "ui.focus Datei ", "keys.send  ", "ui.setText Chat hallo", "ui.focus Chat ", "keys.send  "], Seen(take));
    }
    // ----
}
