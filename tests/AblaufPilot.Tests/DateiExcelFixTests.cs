using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using static AblaufPilot.Tests.Lab;
using FileActions = AblaufPilot.Actions.FileActions;

namespace AblaufPilot.Tests;

/// <summary>More bugs in files, folders, ZIP archives, CSV files and Excel workbooks that were found and fixed.</summary>
public sealed class DateiExcelFixTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose()
    {
        foreach (var f in Directory.EnumerateFiles(_l.Dir, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })) if (File.GetAttributes(f).HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(f, FileAttributes.Normal);
        _l.Dispose();
    }
    string New(string f, string text = "x") { Directory.CreateDirectory(Path.GetDirectoryName(_l.At(f))!); File.WriteAllText(_l.At(f), text); return _l.At(f); }
    string Txt(string f) => File.ReadAllText(_l.At(f));
    string Names(string dir = "") => string.Join(" ", Directory.GetFileSystemEntries(_l.At(dir), "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(_l.At(dir), f).Replace('\\', '/')).Order(StringComparer.Ordinal));
    string Cells(string v = "ExcelData") => Val.ToJson(((Table)_l.Vars[v]!).Rows.ToList<object?>());
    bool Warned(string text) => _l.Events.Any(e => e.Level == "warn" && e.Text?.Contains(text) == true);
    static Step Open => S("excel.open", "mode=new");
    /// <summary>A link to a folder that needs no rights, as mklink /J makes it.</summary>
    void Junction(string link, string target)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.GetFullPath(_l.At(link))}\" \"{Path.GetFullPath(_l.At(target))}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        p.WaitForExit(); Assert.Equal(0, p.ExitCode);
    }

    [Theory] [InlineData("s/*.pdf")] [InlineData("%[]%")] [InlineData("keep.zip")] public async Task An_archive_is_not_replaced_by_an_empty_one(string files)
    {
        New("s/a.txt"); await _l.Ok(S("zip.create", "files=s/a.txt", "archive=keep.zip")); var old = File.ReadAllBytes(_l.At("keep.zip"));
        Assert.Contains("nichts zu packen", await _l.Fails(S("zip.create", "files=" + files, "archive=keep.zip"))); Assert.Equal(old, File.ReadAllBytes(_l.At("keep.zip")));
    }

    [Fact] public async Task Zipping_a_big_file_can_be_stopped()
    {
        var data = new byte[64 << 20]; new Random(1).NextBytes(data); File.WriteAllBytes(_l.At("g.bin"), data);
        using var stop = new CancellationTokenSource(); var run = _l.Try(F(S("zip.create", "files=g.bin", "archive=r.zip", "level=SmallestSize")), ct: stop.Token); stop.CancelAfter(300);
        Assert.True((await run).Cancelled); Assert.False(File.Exists(_l.At("r.zip")));
    }

    [Fact] public async Task Unzipping_skips_what_is_there_and_restores_the_rest()
    {
        New("s/a.txt", "alt"); New("s/sub/b.txt", "b"); Directory.CreateDirectory(_l.At("s/leer")); await _l.Ok(S("zip.create", "files=s", "archive=o.zip"), S("zip.extract", "archive=o.zip", "target=x")); Assert.False(Warned("gab es schon"));
        New("x/s/a.txt", "neu"); File.Delete(_l.At("x/s/sub/b.txt")); await _l.Ok(S("zip.extract", "archive=o.zip", "target=x"));
        Assert.Equal(("neu", "b"), (Txt("x/s/a.txt"), Txt("x/s/sub/b.txt"))); Assert.True(Warned("1 Dateien gab es schon")); Assert.True(Directory.Exists(_l.At("x/s/leer")));
        await _l.Ok(S("zip.extract", "archive=o.zip", "target=x", "overwrite=true")); Assert.Equal("alt", Txt("x/s/a.txt"));
    }
    [Theory] [InlineData("../raus.txt")] [InlineData("..\\raus.txt")] [InlineData("a/../../raus.txt")] [InlineData("/raus.txt")] [InlineData("\\\\server\\share\\raus.txt")] [InlineData("../ziel2/raus.txt")] [InlineData("../raus/")]
    public async Task Unzipping_writes_nothing_when_an_entry_leads_outside(string entry)
    {
        using (var a = new ZipArchive(File.Create(_l.At("a.zip")), ZipArchiveMode.Create)) { using (var w = new StreamWriter(a.CreateEntry("gut.txt").Open())) w.Write("x"); var bad = a.CreateEntry(entry); if (!entry.EndsWith('/')) { using var w = new StreamWriter(bad.Open()); w.Write("x"); } }
        foreach (var over in new[] { "true", "false" }) Assert.Contains("außerhalb", await _l.Fails(S("zip.extract", "archive=a.zip", "target=ziel", "overwrite=" + over)));
        Assert.Equal("a.zip", Names().Replace("a.zip ziel", "a.zip"));
    }
    [Fact] public async Task Unzipping_replaces_characters_windows_does_not_allow()
    {
        using (var a = new ZipArchive(File.Create(_l.At("a.zip")), ZipArchiveMode.Create)) foreach (var n in new[] { "C:/x?.txt", "a:b.txt" }) { using var w = new StreamWriter(a.CreateEntry(n).Open()); w.Write("x"); }
        await _l.Ok(S("zip.extract", "archive=a.zip", "target=ziel")); Assert.Equal("C_ C_/x_.txt a_b.txt", Names("ziel"));
    }
    [Theory] [InlineData(".. /raus.txt")] [InlineData(".../raus.txt")] [InlineData("a/.. /../raus.txt")] public async Task Unzipping_odd_names_never_leaves_the_folder(string entry)
    {
        using (var a = new ZipArchive(File.Create(_l.At("a.zip")), ZipArchiveMode.Create)) { using var w = new StreamWriter(a.CreateEntry(entry).Open()); w.Write("x"); }
        await _l.Try(S("zip.extract", "archive=a.zip", "target=u/ziel")); Assert.All(Directory.GetFiles(_l.Dir, "raus.txt", SearchOption.AllDirectories), f => Assert.StartsWith(_l.At("u\\ziel") + "\\", f)); Assert.False(File.Exists(_l.At("u/raus.txt")));
    }
    [Fact] public void A_drive_contains_its_folders() { Assert.True(FileActions.Inside(@"D:\a", @"D:\")); Assert.False(FileActions.Inside(@"D:\ab", @"D:\a")); }

    /// <summary>Marks the entries of an archive as encrypted, in the local headers and in the directory at the end.</summary>
    static void Encrypt(string zip)
    {
        var b = File.ReadAllBytes(zip);
        for (var i = 0; i + 10 < b.Length; i++) if (b[i] == 'P' && b[i + 1] == 'K') { if (b[i + 2] == 3 && b[i + 3] == 4) b[i + 6] |= 1; else if (b[i + 2] == 1 && b[i + 3] == 2) b[i + 8] |= 1; }
        File.WriteAllBytes(zip, b);
    }
    [Theory] [InlineData("NoCompression")] [InlineData("Optimal")] public async Task Archives_with_a_password_are_refused(string level)
    {
        New("geheim.txt", "geheim geheim geheim"); await _l.Ok(S("zip.create", "files=geheim.txt", "archive=a.zip", "level=" + level)); Encrypt(_l.At("a.zip"));
        Assert.Contains("Kennwort geschützt", await _l.Fails(S("zip.extract", "archive=a.zip", "target=x"))); Assert.False(File.Exists(_l.At("x/geheim.txt")));
    }

    [Fact] public async Task A_damaged_file_in_an_archive_is_reported()
    {
        New("a.txt", "AAAA"); await _l.Ok(S("zip.create", "files=a.txt", "archive=a.zip", "level=NoCompression")); var b = File.ReadAllBytes(_l.At("a.zip")); b[b.AsSpan().IndexOf("AAAA"u8)] = (byte)'Z'; File.WriteAllBytes(_l.At("a.zip"), b);
        New("x/a.txt", "alt"); var e = await _l.Fails(S("zip.extract", "archive=a.zip", "target=x", "overwrite=true")); Assert.Contains("beschädigt", e); Assert.Contains("a.txt", e); Assert.Equal("alt", Txt("x/a.txt")); Assert.Equal("a.txt", Names("x"));
    }

    [Theory] [InlineData("folder.delete", "folder=src", "mode=permanent")] [InlineData("folder.move", "source=src", "target=ziel")] [InlineData("folder.empty", "folder=src")] public async Task A_link_in_a_folder_goes_and_its_target_stays(string action, params string[] p)
    {
        New("target/wichtig.txt"); New("src/u/a.txt"); Junction("src/u/link", "target"); await _l.Ok(S(action, p)); Assert.True(File.Exists(_l.At("target/wichtig.txt"))); Assert.Equal(action == "folder.empty", Directory.Exists(_l.At("src"))); Assert.False(Directory.Exists(_l.At("src/u")));
        if (action == "folder.move") Assert.Equal("x", Txt("ziel/src/u/link/wichtig.txt"));
    }
    [Theory] [InlineData("folder.copy")] [InlineData("folder.move")] public async Task A_link_that_leads_in_circles_is_explained(string action)
    {
        New("src/a.txt"); Junction("src/kreis", "src"); Assert.Contains("im Kreis", await _l.Fails(S(action, "source=src", "target=ziel"))); Assert.True(File.Exists(_l.At("src/a.txt"))); Assert.False(Directory.Exists(_l.At("ziel/src/kreis/kreis"))); Directory.Delete(_l.At("src/kreis"));
    }

    [Theory] [InlineData("folder.empty", "folder=x")] [InlineData("folder.delete", "folder=x", "mode=permanent")] [InlineData("file.delete", "files=x/a.txt\nx/ro.txt", "mode=permanent")]
    public async Task Nothing_is_deleted_when_a_file_is_write_protected(string action, params string[] p)
    {
        New("x/a.txt"); File.SetAttributes(New("x/ro.txt"), FileAttributes.ReadOnly); New("x/s/b.txt"); var e = await _l.Fails(S(action, p)); Assert.Contains("schreibgeschützt", e); Assert.Contains("ro.txt", e); Assert.Equal("a.txt ro.txt s s/b.txt", Names("x"));
        await _l.Ok(S(action, [.. p, "readonly=true"])); Assert.Equal(action switch { "folder.empty" => "", "file.delete" => "s s/b.txt", _ => "-" }, Directory.Exists(_l.At("x")) ? Names("x") : "-");
    }
    [Theory] [InlineData("folder.empty", "folder=x")] [InlineData("folder.delete", "folder=x", "mode=permanent")] public async Task A_write_protected_folder_protects_no_files(string action, params string[] p)
    {
        New("x/s/b.txt"); File.SetAttributes(_l.At("x/s"), FileAttributes.ReadOnly | FileAttributes.Directory); await _l.Ok(S(action, p)); Assert.False(Directory.Exists(_l.At("x/s")));
    }

    [Theory] [InlineData("{0}")] [InlineData(@"\\?\{0}")] [InlineData(@"\\.\{0}")] [InlineData(@"\\localhost\{1}")] [InlineData(@"\\127.0.0.1\{1}")] [InlineData(@"\\{2}\{1}")] [InlineData(@"\\?\UNC\localhost\{1}")] public void System_folders_are_protected_in_every_spelling(string spelling)
    {
        // Only the check runs here, nothing is deleted.
        foreach (var d in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\') })
            Assert.Contains("geschützter Systemordner", Assert.Throws<FlowException>(() => FileActions.NotVital(string.Format(spelling, d, d.Replace(':', '$'), Environment.MachineName))).Message);
    }
    [Fact] public void A_link_to_a_system_folder_is_protected_from_emptying()
    {
        Junction("l", Environment.GetFolderPath(Environment.SpecialFolder.Windows)); try { Assert.Throws<FlowException>(() => FileActions.NotVital(_l.At("l"))); FileActions.NotVital(_l.Dir); } finally { Directory.Delete(_l.At("l")); }
    }

    [Fact] public async Task Csv_appended_to_an_empty_file_gets_its_header()
    {
        File.WriteAllText(_l.At("a.csv"), ""); await _l.Ok(S("file.writeCsv", "table=%{^['a','b'],[1,2]}%", "file=a.csv", "mode=append")); Assert.Equal(["a;b", "1;2"], File.ReadAllLines(_l.At("a.csv")));
    }

    [Theory] [InlineData("iso-8859-1", "Jörg")] [InlineData("utf-16", "Jörg")] [InlineData("utf-16BE", "Jörg")] [InlineData("utf-8", "Jörg")] [InlineData("utf-16", "abc")]
    public async Task Appending_keeps_the_encoding_of_the_file(string name, string first)
    {
        var enc = Encoding.GetEncoding(name);
        foreach (var chosen in new[] { "utf8", "ansi" })
        {
            File.WriteAllText(_l.At("a.txt"), first + "\r\n", enc); File.WriteAllText(_l.At("a.csv"), "Name;Ort\r\n" + first + ";Ä\r\n", enc);
            await _l.Ok(S("file.write", "file=a.txt", "text=Köln", "mode=append", "encoding=" + chosen), S("file.writeCsv", "table=%{^['Name','Ort'],['Müller','Düren']}%", "file=a.csv", "mode=append", "encoding=" + chosen));
            Assert.Equal(first + "\r\nKöln\r\n", File.ReadAllText(_l.At("a.txt"), enc)); Assert.Equal("Name;Ort\r\n" + first + ";Ä\r\nMüller;Düren\r\n", File.ReadAllText(_l.At("a.csv"), enc));
        }
    }
    [Theory] [InlineData("utf8")] [InlineData("ansi")] [InlineData("utf16")] public async Task Appending_to_a_file_without_umlauts_uses_the_chosen_encoding(string chosen)
    {
        File.WriteAllText(_l.At("a.txt"), "abc"); await _l.Ok(S("file.write", "file=a.txt", "text=Köln", "mode=append", "encoding=" + chosen), S("file.write", "file=b.txt", "text=Köln", "mode=append", "encoding=" + chosen));
        Assert.Equal("abcKöln\r\n", File.ReadAllText(_l.At("a.txt"), chosen == "ansi" ? Encoding.Latin1 : Encoding.UTF8)); Assert.Equal("Köln\r\n", File.ReadAllText(_l.At("b.txt"), chosen == "ansi" ? Encoding.Latin1 : chosen == "utf16" ? Encoding.Unicode : Encoding.UTF8));
    }

    [Fact] public async Task Files_may_have_long_names()
    {
        New("a.txt", "a"); var n = new string('n', 150); await _l.Ok(S("file.rename", "files=a.txt", "text=" + n)); Assert.Equal(n + ".txt", Names());
        Assert.Contains("zu lang", await _l.Fails(S("file.rename", "files=*.txt", "text=" + new string('n', 260))));
    }
    [Fact] public async Task A_broken_date_format_is_explained() { New("a.txt"); Assert.Contains("Datumsformat", await _l.Fails(S("file.rename", "files=a.txt", "mode=date", "format=x"))); }

    [Fact] public async Task Renaming_several_files_never_costs_one_of_them()
    {
        New("a.txt", "a"); New("ax.txt", "ax"); await _l.Ok(S("file.rename", "files=*.txt", "mode=suffix", "text=x", "exists=overwrite")); Assert.Equal(("ax.txt axx.txt", "a", "ax"), (Names(), Txt("ax.txt"), Txt("axx.txt")));
        Assert.Equal(["ax.txt", "axx.txt"], ((List<object?>)_l.Vars["RenamedFiles"]!).Select(f => Path.GetFileName(Val.ToText(f))));
        // Two files that swap their names.
        New("t/t_2.txt", "1"); New("t/t.txt", "2"); await _l.Ok(S("file.rename", "files=t/t_2.txt\nt/t.txt", "text=t", "exists=overwrite")); Assert.Equal(("t.txt t_2.txt", "1", "2"), (Names("t"), Txt("t/t.txt"), Txt("t/t_2.txt")));
    }
    [Fact] public async Task Two_files_do_not_get_the_same_name()
    {
        New("a.txt", "a"); New("a1.txt", "a1"); New("b1.txt", "b1"); Assert.Contains("a.txt", await _l.Fails(S("file.rename", "files=b1.txt\na.txt\na1.txt", "mode=replace", "text=1", "exists=overwrite"))); Assert.Equal("a.txt a1.txt b1.txt", Names());
        New("b.txt", "alt"); await _l.Ok(S("file.rename", "files=b1.txt\nb1.txt", "mode=replace", "text=1", "exists=overwrite")); Assert.Equal("b1", Txt("b.txt"));
    }

    [Theory] [InlineData("..\\raus")] [InlineData("../raus")] [InlineData("a/../../raus")] [InlineData("{0}\\voll")] [InlineData("a:b")] [InlineData("a?")] [InlineData(".")] public async Task A_new_folder_stays_inside_its_parent(string name)
    {
        Directory.CreateDirectory(_l.At("o")); Assert.Contains("Name", await _l.Fails(S("folder.create", "folder=o", "name=" + string.Format(name, _l.Dir)))); Assert.Equal("o", Names());
    }
    [Fact] public async Task A_new_folder_may_have_several_levels() { await _l.Ok(S("folder.create", "folder=neu", "name=2027\\Januar"), S("folder.create", "folder=neu", "name=" + _l.At("neu/2028"))); Assert.Equal("neu neu/2027 neu/2027/Januar neu/2028", Names()); }

    [Fact] public async Task Information_about_a_missing_file_has_no_dates()
    {
        await _l.Ok(S("file.info", "file=nix.txt"), S("var.set", "name=V", "value=%[File.Exists, File.CreationTime, File.LastModified]%")); Assert.Equal("[false,null,null]", Val.ToJson(_l.Vars["V"])); Assert.True(Warned("nix.txt"));
        New("da.txt"); _l.Events.Clear(); await _l.Ok(S("file.info", "file=da.txt"), S("var.set", "name=V", "value=%File.CreationTime%")); Assert.IsType<DateTime>(_l.Vars["V"]); Assert.False(Warned("da.txt"));
    }

    [Theory] [InlineData("folder.copy", "CopiedFolder")] [InlineData("folder.move", "MovedFolder")] public async Task A_skipped_folder_is_still_named(string action, string output)
    {
        New("a/x.txt"); New("z/a/alt.txt"); await _l.Ok(S(action, "source=a", "target=z")); Assert.Equal(_l.At("z\\a"), _l[output]); Assert.Equal(("x.txt", "alt.txt"), (Names("a"), Names("z/a")));
    }

    [Theory] [InlineData("file.toBase64")] [InlineData("file.toBinary")] [InlineData("file.read")] [InlineData("file.readCsv")] public async Task Files_too_big_for_a_variable_are_explained(string action)
    {
        using (var f = File.Create(_l.At("g.bin"))) f.SetLength(2_200_000_000); Assert.Contains("zu groß", await _l.Fails(S(action, "file=g.bin")));
    }

    [Fact] public async Task A_negative_waiting_time_does_not_wait_forever()
    {
        using var stop = new CancellationTokenSource(5000); Assert.False((await _l.Try(F(S("file.wait", "file=nix.txt", "timeout=-5")), ct: stop.Token)).Cancelled);
    }

    [Theory] [InlineData("=SUM(A2;A3)")] [InlineData("=SUM(A1")] [InlineData("=A1+")] [InlineData("=1,5+1")] [InlineData("=SUMME(1;2)")] public async Task Broken_formulas_never_get_into_the_workbook(string f)
    {
        Assert.Contains("keine gültige Formel", await _l.Fails(Open, S("excel.write", "value=" + f)));
        await _l.Ok(Open, S("excel.write", "value=alt"), S("excel.write", "value=" + f).Err("continue"), S("excel.formula", "range=A1"), S("excel.read", "range=A1")); Assert.Equal(("", "alt"), (_l["CellFormula"], _l["ExcelData"]));
    }
    [Theory] [InlineData("=SUM(A2,A3)*1.5")] [InlineData("='Mein Blatt'!A1&\" x; y\"")] [InlineData("=IF(A1>=2,TRUE,\"\")")] [InlineData("=_xlfn.XLOOKUP(2,A1:A2,B1:B2)")] [InlineData("=SUM({1,2;3,4})")] [InlineData("=SUM(Lager[Menge])")] [InlineData("=SUM((A1:A2,B1:B2))")] [InlineData("=Jan:Dez!A1")] [InlineData("=-A1%")] [InlineData("=A1#")] [InlineData("=[1]Blatt!A1")]
    public async Task Valid_formulas_are_still_written(string f) { await _l.Ok(Open, S("excel.write", "value=" + f.Replace("%", "%'%'%")), S("excel.formula", "range=A1")); Assert.Equal(f, _l["CellFormula"]); }

    [Theory] [InlineData("12", 12d)] [InlineData("-7", -7d)] [InlineData("0", 0d)] [InlineData("1,5", 1.5)] [InlineData("1,50", 1.5)] [InlineData("2.25", 2.25)] [InlineData("0,125", 0.125)] [InlineData("1234,567", 1234.567)] [InlineData("1.234,56", 1234.56)] [InlineData("1,234.56", 1234.56)] [InlineData("1.234.567", 1234567d)] [InlineData("-1,234,567", -1234567d)] [InlineData("123456789012345", 123456789012345d)]
    [InlineData("00123", null)] [InlineData("01,5", null)] [InlineData("1234567890123456", null)] [InlineData("12345678901234,56", null)] [InlineData("1,234", null)] [InlineData("1.234", null)] [InlineData("1e5", null)] [InlineData("+49", null)] [InlineData("12-5", null)] [InlineData("1.2.3", null)] [InlineData("31.12.2026", null)] [InlineData("abc", null)] [InlineData("", null)]
    public async Task Numbers_from_csv_become_numbers_only_on_request(string text, double? want)
    {
        File.WriteAllText(_l.At("a.csv"), "Wert;n\n\"" + text + "\";x\n"); Step csv = S("file.readCsv", "file=a.csv");
        await _l.Ok(csv, Open, S("excel.write", "value=%CSVTable%", "numbers=true", "header=true"), S("excel.append", "value=%CSVTable%", "numbers=true"), S("excel.append", "value=%[CSVTable[0]['Wert'], 'x']%", "numbers=true"), S("excel.read", "range=A2:A4"));
        Assert.All(((Table)_l.Vars["ExcelData"]!).Rows, r => Assert.Equal(want ?? (object)text, r[0]));
        await _l.Ok(csv, Open, S("excel.write", "value=%CSVTable%"), S("excel.append", "value=%CSVTable%"), S("excel.read", "range=A1:A2")); Assert.All(((Table)_l.Vars["ExcelData"]!).Rows, r => Assert.Equal(text, r[0]));
    }
    [Fact] public async Task Numbers_from_csv_can_be_added_up()
    {
        File.WriteAllText(_l.At("a.csv"), "1,50\n2,25\n"); await _l.Ok(S("file.readCsv", "file=a.csv", "header=false", "separator=semicolon"), Open, S("excel.write", "value=%CSVTable%", "numbers=true"), S("excel.write", "value==SUM(A1:A2)", "cell=B1"), S("excel.read", "range=B1")); Assert.Equal(3.75, _l.Vars["ExcelData"]);
    }

    [Theory] [InlineData("count", "[[5,6],[6,7]]", "2027-01-31")] [InlineData("same", "[[5,5],[5,5]]", "2027-01-31")] [InlineData("dates", "[[5,6],[6,7]]", "2027-02-01")] public async Task Filling_cells_counts_or_repeats(string mode, string want, string day)
    {
        await _l.Ok(S("date.add", "date=2027-01-30", "amount=1"), Open, S("excel.write", "value=5"), S("excel.fill", "source=A1", "range=A1:B2", "mode=" + mode), S("excel.read", "range=A1:B2"), S("excel.write", "value=%ResultedDate%", "cell=D1"), S("excel.fill", "source=D1", "range=D1:D2", "mode=" + mode), S("excel.read", "range=D2").To("ExcelData", "D"));
        Assert.Equal(want, Cells()); Assert.Equal(DateTime.Parse(day), _l.Vars["D"]);
    }

    string Merged(string range, params (string, object)[] cells) { using var b = new XLWorkbook(); var s = b.AddWorksheet("S"); foreach (var (c, v) in cells) s.Cell(c).Value = XLCellValue.FromObject(v); foreach (var r in range.Split(';')) s.Range(r).Merge(); b.SaveAs(_l.At("a.xlsx")); return "file=a.xlsx"; }
    [Fact] public async Task A_value_for_a_covered_cell_does_not_vanish_silently()
    {
        var f = Merged("A1:C1", ("A1", "Titel")); var e = await _l.Fails(S("excel.open", f), S("excel.write", "value=5", "cell=B1")); Assert.Contains("B1", e); Assert.Contains("A1:C1", e);
        await _l.Ok(S("excel.open", f), S("excel.write", "value=%{[1,'',''],[2,3,4]}%", "cell=A1")); Assert.False(Warned("A1:C1"));
        await _l.Ok(S("excel.open", f), S("excel.write", "value=%{[1,2,3],[4,5,6]}%", "cell=A1"), S("excel.read", "range=A2:C2")); Assert.True(Warned("A1:C1")); Assert.Equal("[[4,5,6]]", Cells());
    }
    [Fact] public async Task Merged_cells_are_sorted_only_when_all_rows_look_alike()
    {
        var f = Merged("A1:A3", ("A1", "v"), ("B1", 1), ("B2", 2), ("B3", 3)); Assert.Contains("verbunden", await _l.Fails(S("excel.open", f), S("excel.sort", "range=A1:B3", "column=2", "desc=true", "header=false")));
        f = Merged("A1:B1;A2:B2", ("A1", "b"), ("A2", "a"), ("C1", 1), ("C2", 2)); await _l.Ok(S("excel.open", f), S("excel.sort", "range=A1:C2", "header=false"), S("excel.read", "range=A1:C2")); Assert.Equal("[[\"a\",\"\",2],[\"b\",\"\",1]]", Cells());
    }

    [Fact] public async Task A_whole_column_is_always_a_table()
    {
        await _l.Ok(Open, S("excel.write", "value=Name"), S("excel.read", "range=A:A", "header=true")); var t = (Table)_l.Vars["ExcelData"]!; Assert.Empty(t.Rows); Assert.Equal(["Name"], t.Columns);
        await _l.Ok(Open, S("excel.write", "value=Name"), S("excel.read", "range=A:A")); Assert.Equal("[[\"Name\"]]", Cells()); await _l.Ok(Open, S("excel.read", "range=A:A")); Assert.Equal("[]", Cells());
        await _l.Ok(Open, S("excel.write", "value=Name"), S("excel.read", "range=A1")); Assert.Equal("Name", _l["ExcelData"]);
    }

    [Theory] [InlineData("excel.sort", "column=0")] [InlineData("excel.sort", "column=3")] [InlineData("excel.filter", "column=0", "value=1")] [InlineData("excel.filter", "column=9", "value=1")] [InlineData("excel.lookup", "column=0", "value=1")] [InlineData("excel.lookup", "column=-1", "value=1")]
    public async Task A_column_outside_the_range_is_explained(string action, params string[] p) => Assert.Contains("2 Spalten", await _l.Fails([Open, S("excel.write", "value=%{[1,2,3],[4,5,6],[7,8,9]}%"), S(action, ["range=A1:B3", .. p])]));
    [Fact] public async Task A_lookup_beyond_the_range_is_mentioned()
    {
        await _l.Ok(Open, S("excel.write", "value=%{['x',2,'y']}%"), S("excel.lookup", "value=x", "range=A1:B1", "column=3")); Assert.Equal("y", _l["LookupResult"]); Assert.True(Warned("2 Spalten"));
    }

    [Fact] public async Task A_text_with_several_lines_is_one_cell()
    {
        await _l.Ok(Open, S("var.set", "name=V", "value=Zeile1\nZeile2"), S("excel.append", "value=%V%"), S("excel.append", "value=%['a','b']%"), S("excel.read", "range=A1:B2")); Assert.Equal("[[\"Zeile1\\nZeile2\",\"\"],[\"a\",\"b\"]]", Cells().Replace("\\r", ""));
    }

    [Theory] [InlineData("a.docx")] [InlineData("a.zip")] [InlineData("a")] public async Task A_workbook_needs_an_excel_extension(string f) { Assert.Contains(".xlsx", await _l.Fails(Open, S("excel.save", "file=" + f))); Assert.Equal("", Names()); }

    [Theory] [InlineData("rows", "-5")] [InlineData("rows", "410")] [InlineData("columns", "-1")] [InlineData("columns", "256")] public async Task Sizes_excel_does_not_know_are_refused(string what, string size) => Assert.Contains("bis", await _l.Fails(Open, S("excel.resize", "what=" + what, "size=" + size, "range=A1")));

    [Fact] public async Task Objects_from_json_become_rows()
    {
        Step json = S("json.parse", "json=[{\"a\":1,\"b\":\"x\"},{\"b\":\"y\",\"c\":true}]"); json.To(Reg.Find("json.parse")!.Outputs[0].Name, "J"); await _l.Ok(json, Open, S("excel.write", "value=%J%", "header=true"), S("excel.append", "value=%J%"), S("excel.read")); Assert.Equal("[[\"a\",\"b\",\"c\"],[1,\"x\",\"\"],[\"\",\"y\",true],[1,\"x\",\"\"],[\"\",\"y\",true]]", Cells());
    }

    [Fact] public async Task Links_that_stay_behind_when_sorting_are_mentioned()
    {
        using (var b = new XLWorkbook()) { var s = b.AddWorksheet("S"); s.Cell("A1").Value = 2; s.Cell("A2").Value = 1; s.Cell("A1").SetHyperlink(new XLHyperlink("https://example.com")); b.SaveAs(_l.At("a.xlsx")); }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.sort", "range=A1:A2", "header=false")); Assert.True(Warned("Links"));
    }

    [Fact] public async Task Excel_mistakes_are_explained()
    {
        using (var z = new ZipArchive(File.Create(_l.At("z.xlsx")), ZipArchiveMode.Create)) z.CreateEntry("a.txt"); var e = await _l.Fails(S("excel.open", "file=z.xlsx")); Assert.Contains("keine Excel-Mappe", e); Assert.DoesNotContain("Object", e);
        Assert.Contains("schon geschlossen", await _l.Fails(Open, S("excel.close"), S("excel.read", "range=A1")));
        Assert.Contains("Blattname", await _l.Fails(S("excel.open", "mode=new", "sheet=a/b")));
        Assert.Contains("32.767", await _l.Fails(Open, S("var.set", "name=T", "value=" + new string('x', 40000)), S("excel.write", "value=%T%", "cell=B2")));
        Assert.Contains("keine Spalte", await _l.Fails(Open, S("excel.freeInColumn", "column=ZZZ")));
        foreach (var s in new[] { S("excel.write", "value=%{[1,2],[3,4]}%", "cell=XFD1"), S("excel.write", "value=%[1,2]%", "cell=A1048576"), S("excel.copy", "range=A1:B2", "target=XFD1"), S("excel.copy", "range=A1:B2", "target=A1048576") }) Assert.Contains("Rand", await _l.Fails(Open, s));
    }
    [Fact] public async Task Whole_columns_are_copied_as_far_as_they_are_filled()
    {
        await _l.Ok(Open, S("excel.write", "value=%{[1],[2]}%"), S("excel.addSheet", "name=B"), S("excel.setSheet", "sheet=1"), S("excel.copy", "range=A:A", "target=C1", "sheet=B"), S("excel.copy", "range=A:A", "target=C2"), S("excel.read", "range=C2:C3")); Assert.Equal("[[1],[2]]", Cells());
        await _l.Ok(Open, S("excel.write", "value=x", "cell=B1048576"), S("excel.write", "value=1"), S("excel.addSheet", "name=B"), S("excel.setSheet", "sheet=1")); Assert.Contains("Rand", await _l.Fails(Open, S("excel.write", "value=x", "cell=A1048576"), S("excel.addSheet", "name=B"), S("excel.setSheet", "sheet=1"), S("excel.copy", "range=A:A", "target=C2", "sheet=B")));
    }

    [Theory] [InlineData(3, @"\Device\HarddiskVolume3", true)] [InlineData(3, @"\??\C:\Daten", false)] [InlineData(2, @"\Device\HarddiskVolume9", false)] [InlineData(4, @"\Device\Mup\x", false)] [InlineData(6, @"\Device\Ram", false)]
    public void Drives_without_a_recycle_bin_are_known(uint type, string device, bool has) => Assert.Equal(has, FileActions.HasBin(type, device));
    [Fact] public void The_recycle_bin_is_not_promised_where_there_is_none()
    {
        Assert.Contains("Endgültig", Assert.Throws<FlowException>(() => FileActions.NeedBin(@"\\server\freigabe\a.txt")).Message); FileActions.NeedBin(Path.GetPathRoot(Environment.SystemDirectory)! + "a.txt");
    }

    [Fact] public async Task Messages_of_windows_are_explained()
    {
        foreach (var s in new[] { S("file.toBase64", "file=weg.txt"), S("file.toBinary", "file=weg.txt"), S("zip.extract", "archive=weg.zip", "target=z") }) { var e = await _l.Fails(s); Assert.Contains("nicht gefunden", e); Assert.Contains("weg.", e); }
        New("a.txt"); New("z/b.txt"); File.SetAttributes(_l.At("z/b.txt"), FileAttributes.ReadOnly); New("b.txt");
        foreach (var s in new[] { S("file.copy", "source=b.txt", "target=z", "exists=overwrite"), S("file.move", "source=b.txt", "target=z", "exists=overwrite"), S("file.write", "file=z/b.txt", "text=x") }) { var e = await _l.Fails(s); Assert.Contains("schreibgeschützt", e); Assert.Contains("b.txt", e); }
        using (File.Open(_l.At("a.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            foreach (var s in new[] { S("file.read", "file=a.txt"), S("file.write", "file=a.txt", "text=x"), S("file.copy", "source=a.txt", "target=n"), S("file.move", "source=a.txt", "target=n"), S("file.delete", "files=a.txt", "mode=permanent"), S("file.rename", "files=a.txt", "text=c"), S("zip.create", "files=a.txt", "archive=n.zip") })
            { var e = await _l.Fails(s); Assert.Contains("anderen Programm geöffnet", e); Assert.Contains("a.txt", e); }
    }
}
