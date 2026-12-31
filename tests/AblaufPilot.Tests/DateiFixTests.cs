using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Bugs in files, folders, ZIP archives and Excel workbooks that were found and fixed.</summary>
public sealed class DateiFixTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    string J(string v) => Val.ToJson(_l.Vars[v]);
    /// <summary>a.xlsx as Excel leaves it: formulas with their stored results.</summary>
    void Book(params (string Cell, object Value, object? Stored)[] cells)
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S");
            foreach (var (c, v, _) in cells) if (v is string f && f[0] == '=') s.Cell(c).FormulaA1 = f[1..]; else s.Cell(c).Value = XLCellValue.FromObject(v);
            b.SaveAs(_l.At("a.xlsx"));
        }
        using var d = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(_l.At("a.xlsx"), true);
        foreach (var c in d.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<DocumentFormat.OpenXml.Spreadsheet.Cell>())
            if (cells.First(x => x.Cell == c.CellReference).Stored is { } v) { c.CellValue = new(Val.ToText(v)); if (v is string) c.DataType = DocumentFormat.OpenXml.Spreadsheet.CellValues.String; }
    }
    object?[] Column(string v = "ExcelData") => [.. ((Table)_l.Vars[v]!).Rows.Select(r => r[0])];
    [Fact] public async Task Excel_formulas_follow_a_written_cell()
    {
        Book(("A1", 5, null), ("A2", "=A1*2", 10d), ("A3", "=SUM(A1:A2)", 15d), ("C1", "=SUM(A:A)", 30d));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range=A1:A3").To("ExcelData", "Vorher"), S("excel.write", "value=100", "cell=A1"), S("excel.read", "range=A2").To("ExcelData", "Zwei"), S("excel.read", "range=A1:A3"),
            S("excel.read", "range=A3", "text=true").To("ExcelData", "Text"), S("excel.lookup", "value=%200%", "range=A1:A3", "column=1"), S("excel.find", "find=300", "whole=true", "range=A1:A3"));
        Assert.Equal([5d, 10d, 15d], Column("Vorher")); Assert.Equal(200d, _l.Vars["Zwei"]); Assert.Equal([100d, 200d, 300d], Column()); Assert.Equal("300", _l["Text"]); Assert.Equal("True", _l["Found"]); Assert.Equal("A3", _l["Cells"]);
    }
    [Fact] public async Task Excel_formulas_follow_every_kind_of_change()
    {
        Book(("A1", 1, null), ("A2", 2, null), ("A3", 3, null), ("B1", "=SUM(A1:A3)", 6d), ("B2", "=B1*10", 60d));
        foreach (var (s, want) in new[] { (S("excel.append", "value=9"), 60d), (S("excel.clear", "range=A2"), 40d), (S("excel.copy", "range=A3", "target=A1"), 80d), (S("excel.fill", "source=A1", "range=A1:A3"), 60d),
            (S("excel.find", "find=3", "whole=true", "range=A1:A3", "replace=true", "with=%30%"), 330d), (S("excel.deleteRow", "row=3"), 30d) })
        {
            await _l.Ok(S("excel.open", "file=a.xlsx"), s, S("excel.read", "range=B2")); Assert.True(want.Equals(_l.Vars["ExcelData"]), s.Action + ": " + _l["ExcelData"]);
        }
    }
    [Fact] public async Task Excel_formulas_over_a_table_follow_a_written_cell()
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); s.Cell("A1").Value = "Menge"; s.Cell("A2").Value = 1; s.Cell("A3").Value = 2; s.Range("A1:A3").CreateTable("Lager"); s.Cell("C1").FormulaA1 = "SUM(Lager[Menge])"; b.SaveAs(_l.At("a.xlsx"), false, true);
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=10", "cell=A2"), S("excel.read", "range=C1")); Assert.Equal(12d, _l.Vars["ExcelData"]);
    }
    [Fact] public async Task Excel_dates_from_formulas_stay_dates()
    {
        Book(("A1", new DateTime(2026, 3, 1), null), ("A2", "=A1+1", 46083d));
        using (var b = new XLWorkbook(_l.At("a.xlsx"))) { b.Worksheet(1).Range("A1:A2").Style.NumberFormat.Format = "dd.MM.yyyy"; b.SaveAs(_l.At("a.xlsx"), false, true); }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range=A2").To("ExcelData", "V"), S("date.add", "date=2027-03-01", "amount=1"), S("excel.write", "value=%ResultedDate%", "cell=A1"), S("excel.read", "range=A2"));
        Assert.Equal(new DateTime(2026, 3, 2), _l.Vars["V"]); Assert.Equal(new DateTime(2027, 3, 3), _l.Vars["ExcelData"]);
    }
    [Fact] public async Task A_broken_formula_is_explained_and_leaves_no_trace()
    {
        Book(("A1", 5, null), ("A2", "=A1*2", 10d));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value==SUMME(A1;A2)", "cell=B1").Err("continue"), S("excel.formula", "range=B1"), S("excel.write", "value=7", "cell=B1"), S("excel.write", "value=6", "cell=A1"), S("excel.read", "range=A2"));
        Assert.Equal("", _l["CellFormula"]); Assert.Equal(12d, _l.Vars["ExcelData"]); Assert.Contains("keine gültige Formel", await _l.Fails(S("excel.open", "file=a.xlsx"), S("excel.write", "value==SUMME(A1;A2)", "cell=B1")));
    }
    [Fact] public async Task Excel_replace_keeps_dates()
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); s.Cell("A1").Value = new DateTime(2026, 3, 1); s.Cell("A1").Style.DateFormat.Format = "dd.MM.yyyy";
            s.Cell("A2").Value = new DateTime(2026, 3, 1, 8, 30, 0); s.Cell("A3").Value = "2026-03-01"; s.Cell("A4").Value = new DateTime(2024, 2, 29); b.SaveAs(_l.At("a.xlsx"));
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.find", "find=2026", "replace=true", "with=2027"), S("excel.find", "find=2024", "replace=true", "with=2025"), S("excel.save"), S("excel.close"),
            S("excel.open", "file=a.xlsx"), S("excel.read", "range=A1:A4"), S("excel.read", "range=A1", "text=true").To("ExcelData", "T"));
        Assert.Equal([new DateTime(2027, 3, 1), new DateTime(2027, 3, 1, 8, 30, 0), "2027-03-01", "2025-02-29"], ((Table)_l.Vars["ExcelData"]!).Rows.Select(r => r[0])); Assert.Equal("01.03.2027", _l["T"]);
    }
    [Fact] public async Task Table_replace_keeps_dates()
    {
        await _l.Ok(S("date.add", "date=2026-01-31", "amount=1"), S("var.set", "name=T", "value=%{^['a'],[ResultedDate],['2026-02-01']}%"), S("table.find", "table=T", "find=2026", "replace=true", "with=2027"));
        Assert.Equal([new DateTime(2027, 2, 1), "2027-02-01"], ((Table)_l.Vars["T"]!).Rows.Select(r => r[0]));
        await _l.Ok(S("date.add", "date=2026-01-31", "amount=1"), S("var.set", "name=T", "value=%{^['a'],[ResultedDate]}%"), S("table.find", "table=T", "find=2026-02-01", "whole=true", "replace=true", "with=offen"));
        Assert.Equal("[{\"a\":\"offen\"}]", J("T"));
    }
    [Theory] [InlineData(true)] [InlineData(false)] public async Task Unzipping_keeps_umlauts(bool utf8)
    {
        // Explorer writes names in the OEM code page and without the UTF-8 flag. Other programs leave out the flag although the name is UTF-8.
        var enc = utf8 ? Encoding.Latin1 : Encoding.GetEncoding(AblaufPilot.Actions.Native.GetOEMCP());
        var name = "Übergröße/Änderung für Müller.txt";
        using (var a = new ZipArchive(File.Create(_l.At("a.zip")), ZipArchiveMode.Create, false, enc)) a.CreateEntry(utf8 ? Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(name)) : name);
        using (var a = new ZipArchive(File.Create(_l.At("b.zip")), ZipArchiveMode.Create)) a.CreateEntry(name);
        await _l.Ok(S("zip.extract", "archive=a.zip", "target=a"), S("zip.extract", "archive=b.zip", "target=b"));
        Assert.True(File.Exists(_l.At("a/" + name)), string.Join(", ", Directory.GetFileSystemEntries(_l.At("a"), "*", SearchOption.AllDirectories))); Assert.True(File.Exists(_l.At("b/" + name)));
    }
    [Fact] public async Task Unzipping_stays_inside_the_target()
    {
        using (var a = new ZipArchive(File.Create(_l.At("a.zip")), ZipArchiveMode.Create, false, Encoding.GetEncoding(AblaufPilot.Actions.Native.GetOEMCP()))) a.CreateEntry("../für.txt");
        await _l.Fails(S("zip.extract", "archive=a.zip", "target=ziel")); Assert.False(File.Exists(_l.At("für.txt")));
    }
    [Theory] [InlineData("file.delete", "files=d/a.txt")] [InlineData("folder.delete", "folder=d/")] public async Task Recycling_a_file_in_use_is_an_error_without_a_dialog(string action, string target)
    {
        Directory.CreateDirectory(_l.At("d")); File.WriteAllText(_l.At("d/a.txt"), "a");
        // Windows shows its dialogs only to a program that has a window, as the designer does.
        var up = new TaskCompletionSource<System.Windows.Window>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ui = new Thread(() => { var w = new System.Windows.Window { Title = "AblaufPilot-Test", Width = 200, Height = 100, ShowActivated = false }; w.Show(); up.SetResult(w); System.Windows.Threading.Dispatcher.Run(); });
        ui.IsBackground = true; ui.SetApartmentState(ApartmentState.STA); ui.Start(); var win = await up.Task;
        try
        {
            using (File.Open(_l.At("d/a.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var run = Task.Run(() => _l.Try(S(action, target)));
                var hangs = await Task.WhenAny(run, Task.Delay(8000)) != run;
                if (hangs) foreach (var h in AblaufPilot.Actions.Native.TopWindows())
                    if (AblaufPilot.Actions.Native.GetWindowThreadProcessId(h, out var pid) > 0 && pid == Environment.ProcessId && AblaufPilot.Actions.Native.Title(h) != "AblaufPilot-Test") AblaufPilot.Actions.Native.PostMessage(h, 0x10, 0, 0);
                Assert.False(hangs, "hangs in a dialog"); var r = await run; Assert.False(r.Ok); Assert.Contains("Papierkorb", r.Error);
            }
            Assert.True(File.Exists(_l.At("d/a.txt")));
            await _l.Ok(S(action, target)); Assert.False(File.Exists(_l.At("d/a.txt")));
        }
        finally { win.Dispatcher.BeginInvokeShutdown(System.Windows.Threading.DispatcherPriority.Normal); ui.Join(3000); }
    }
}
