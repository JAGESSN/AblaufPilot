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
    // XLOOKUP is a function ClosedXML cannot calculate. IFERROR would hide that and give a wrong 0.
    void LookupBook() => Book(("A1", 1, null), ("A2", 2, null), ("B1", 10, null), ("B2", 20, null), ("C1", "=XLOOKUP(2,A1:A2,B1:B2)", 20d), ("D1", "=IFERROR(C1*2,0)", 40d), ("E1", 5, null), ("F1", "=E1+1", 6d));
    string SheetXml(string file) { using var z = ZipFile.OpenRead(_l.At(file)); using var r = new StreamReader(z.Entries.Single(e => e.FullName == "xl/worksheets/sheet1.xml").Open()); return r.ReadToEnd(); }
    [Fact] public async Task Excel_results_of_unknown_functions_are_kept_while_they_are_valid()
    {
        LookupBook();
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=7", "cell=E1"), S("excel.resize"), S("excel.read", "range=C1:F1"), S("excel.save", "file=b.xlsx"), S("excel.read", "range=C1:F1").To("ExcelData", "Danach"), S("excel.close"),
            S("excel.open", "file=b.xlsx"), S("excel.read", "range=C1:F1").To("ExcelData", "Neu"), S("excel.formula", "range=C1"));
        foreach (var v in new[] { "ExcelData", "Danach", "Neu" }) Assert.Equal([20d, 40d, 7d, 8d], ((Table)_l.Vars[v]!).Rows[0]);
        Assert.Contains("XLOOKUP", _l["CellFormula"]); Assert.Contains("<x:v>40</x:v>", SheetXml("b.xlsx"));
    }
    [Theory] [InlineData("excel.write", "value=5", "cell=A1")] [InlineData("excel.insertRow", "row=2")] [InlineData("excel.deleteRow", "row=2")] [InlineData("excel.addSheet", "name=Neu", "at=start")] public async Task Excel_results_that_cannot_be_renewed_are_an_error(string action, params string[] p)
    {
        LookupBook();
        Step[] change = [S("excel.open", "file=a.xlsx"), S(action, p), S("excel.setSheet", "sheet=S"), S("excel.resize"), S("excel.write", "value=8", "cell=E1")];
        foreach (var cell in new[] { "C1", "D1" })
            foreach (var more in new Step[][] { [], [S("excel.save", "file=b.xlsx")], [S("excel.save", "file=b.xlsx"), S("excel.close"), S("excel.open", "file=b.xlsx", "sheet=S")] })
            {
                await _l.Ok([.. change, .. more, S("excel.read", "range=F1")]); Assert.Equal(9d, _l.Vars["ExcelData"]);
                var e = await _l.Fails([.. change, .. more, S("excel.read", "range=" + cell)]); Assert.Contains(cell == "C1" ? "XLOOKUP" : "D1", e); Assert.Contains("in Excel", e);
                Assert.Contains("in Excel", await _l.Fails([.. change, .. more, S("excel.read", "range=" + cell, "text=true")]));
            }
        using var z = ZipFile.OpenRead(_l.At("b.xlsx")); foreach (var x in z.Entries.Where(x => x.FullName.StartsWith("xl/worksheets/sheet"))) { using var r = new StreamReader(x.Open()); Assert.DoesNotContain("#NAME?", r.ReadToEnd()); }
    }
    [Fact] public async Task Excel_formulas_with_unknown_functions_can_still_be_written_and_searched_around()
    {
        LookupBook(); Assert.Contains("XLOOKUP", await _l.Fails(S("excel.open", "mode=new"), S("excel.write", "value==XLOOKUP(1,A1:A2,B1:B2)", "cell=C1"), S("excel.read", "range=C1")));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=5", "cell=A1"), S("excel.find", "find=10", "whole=true", "replace=true", "with=%11%"), S("excel.read", "range=B1")); Assert.Equal("B1", _l["Cells"]); Assert.Equal(11d, _l.Vars["ExcelData"]);
        Assert.Contains("in Excel", await _l.Fails(S("excel.open", "file=a.xlsx"), S("excel.write", "value=5", "cell=A1"), S("excel.find", "find=10")));
    }
    [Fact] public async Task Excel_saves_results_for_other_programs()
    {
        await _l.Ok(S("excel.open", "mode=new"), S("excel.write", "value=2", "cell=A1"), S("excel.write", "value==A1*21", "cell=A2"), S("excel.write", "value==TODAY()", "cell=A3"), S("excel.save", "file=b.xlsx"), S("excel.close"), S("excel.open", "file=b.xlsx"), S("excel.read", "range=A3"));
        Assert.Matches("A1\\*21</x:f><x:v>42</x:v>", SheetXml("b.xlsx")); Assert.Matches("TODAY\\(\\)</x:f><x:v>\\d", SheetXml("b.xlsx")); Assert.Equal(DateTime.Today.ToOADate(), _l.Vars["ExcelData"]);
    }
    [Theory] [InlineData("=_xlfn.XLOOKUP(2,A1:A2,B1:B2)")] [InlineData("=_xlfn.LAMBDA(_xlpm.x,_xlpm.x+A1)(19)")] [InlineData("=_xlfn._xlws.FILTER(A1:A2,B1:B2)")] [InlineData("=C1+[1]Tabelle1!A1")] public async Task Excel_formulas_of_newer_versions_do_not_disturb_others(string formula)
    {
        Book(("A1", 1, null), ("B1", "=A1+1", 2d), ("C1", "=1", 20d));
        using (var d = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(_l.At("a.xlsx"), true))
            d.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<DocumentFormat.OpenXml.Spreadsheet.Cell>().Single(c => c.CellReference == "C1").CellFormula!.Text = formula[1..];
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range=A1:C1"), S("excel.save", "file=b.xlsx"), S("excel.open", "file=b.xlsx"), S("excel.read", "range=A1:C1").To("ExcelData", "Neu"));
        foreach (var v in new[] { "ExcelData", "Neu" }) Assert.Equal([1d, 2d, 20d], ((Table)_l.Vars[v]!).Rows[0]);
        Step[] change = [S("excel.open", "file=a.xlsx"), S("excel.write", "value=5", "cell=A1")];
        Assert.Contains("C1", await _l.Fails([.. change, S("excel.write", "value=3", "cell=D1"), .. formula.Contains("LAMBDA") ? Array.Empty<Step>() : [S("excel.deleteRow", "row=9")], S("excel.read", "range=C1")]));
        await _l.Ok([.. change, S("excel.read", "range=B1")]); Assert.Equal(6d, _l.Vars["ExcelData"]);
    }
    /// <summary>a.xlsx with the table Lager (A1:C3) on sheet S and the given formulas on sheet T, all with stored results.</summary>
    void TableBook(params (string Cell, string Formula)[] formulas)
    {
        using var b = new XLWorkbook(); var s = b.AddWorksheet("S"); var t = b.AddWorksheet("T");
        s.Cell("A1").InsertData(new object[][] { ["Menge", "Preis", "Summe"], [1, 10], [2, 20] }); s.Range("A1:C3").CreateTable("Lager"); s.Cell("E1").Value = 1;
        s.Cell("C2").FormulaA1 = "A2*B2*E1"; s.Cell("C3").FormulaA1 = "A3*B3*E1"; b.DefinedNames.Add("NT", "Lager[Menge]"); b.DefinedNames.Add("NN", "NT");
        foreach (var (c, f) in formulas) (c[0] == 'S' ? s : t).Cell(c[2..]).FormulaA1 = f;
        b.SaveAs(_l.At("a.xlsx"), false, true);
        using var d = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(_l.At("a.xlsx"), true);
        foreach (var c in d.WorkbookPart!.WorksheetParts.SelectMany(p => p.Worksheet!.Descendants<DocumentFormat.OpenXml.Spreadsheet.Cell>()).Where(c => c.CellFormula?.Text is "SUM(NT)" or "SUM(NN)" or "SUM(Lager[Menge])")) { c.CellValue = new("3"); c.DataType = null; }
    }
    int Warnings(string part) => _l.Events.Count(e => e.ToString().Contains("warn") && e.ToString().Contains(part));
    [Theory] [InlineData("=INDIRECT(\"A1\")*2", "INDIRECT")] [InlineData("=OFFSET(A1,0,0)*2", "OFFSET")] public async Task Excel_results_with_unknowable_cells_stay_readable_with_one_warning(string formula, string name)
    {
        Book(("A1", 5, null), ("B1", formula, 10d), ("B2", "=B1+1", 11d));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range=B1")); Assert.Equal(0, Warnings(name));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=9", "cell=H1"), S("excel.read", "range=B2"), S("excel.write", "value=8", "cell=H1"), S("excel.read"), S("excel.save"), S("excel.read", "range=B1"));
        Assert.Equal(10d, _l.Vars["ExcelData"]); Assert.Equal(1, Warnings(name));
    }
    [Fact] public async Task Excel_formulas_over_a_table_on_another_sheet_follow_only_the_table()
    {
        TableBook(("T!A1", "SUM(Lager[Menge])"), ("T!A2", "SUM(NT)"), ("T!A3", "SUM(NN)"), ("T!A4", "A1*2"), ("S!H1", "SUM(NN)"));
        await _l.Ok(S("excel.open", "file=a.xlsx", "sheet=T"), S("excel.write", "value=9", "cell=B1"), S("excel.read", "range=A1:A3"), S("excel.setSheet", "sheet=S"), S("excel.write", "value=9", "cell=B2"), S("excel.read", "range=H1").To("ExcelData", "H"));
        Assert.Equal([3d, 3d, 3d], Column()); Assert.Equal(3d, _l.Vars["H"]);
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=10", "cell=A2"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A4")); Assert.Equal(24d, _l.Vars["ExcelData"]);
        foreach (var more in new Step[][] { [], [S("excel.save"), S("excel.close"), S("excel.open", "file=a.xlsx")] })
        {
            await _l.Ok([S("excel.open", "file=a.xlsx"), S("excel.write", "value=10", "cell=A2"), .. more, S("excel.read", "range=H1").To("ExcelData", "H"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1:A3"), S("excel.read", "range=A1", "text=true").To("ExcelData", "Text")]);
            Assert.Equal([12d, 12d, 12d], Column()); Assert.Equal(12d, _l.Vars["H"]); Assert.Equal("12", _l["Text"]);
        }
    }
    [Fact] public async Task Excel_formulas_over_a_table_follow_its_formulas()
    {
        TableBook(("S!H1", "SUM(Lager[Summe])"), ("S!H2", "H1*2"), ("S!H3", "SUM(Lager[Menge])"));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=3", "cell=E1"), S("excel.read", "range=H2"), S("excel.read", "range=H1:H3").To("ExcelData", "Alle"));
        Assert.Equal(300d, _l.Vars["ExcelData"]); Assert.Equal([150d, 300d, 3d], Column("Alle"));
    }
    [Fact] public async Task Excel_formulas_over_a_table_follow_every_kind_of_change()
    {
        TableBook(("S!H1", "SUM(Lager[Menge])"), ("S!H2", "SUM(NN)"), ("S!J1", "INDEX(Lager[Menge],1)"), ("T!A1", "SUM(NN)"));
        foreach (var (s, sum, first) in new[] { (S("excel.append", "value=9"), 3d, 1d), (S("excel.clear", "range=A2:B2"), 2d, 0d), (S("excel.clear", "range=A2", "what=formats"), 3d, 1d), (S("excel.copy", "range=A3", "target=A2"), 4d, 2d), (S("excel.fill", "source=E1", "range=A2:A3"), -3d, -2d),
            (S("excel.find", "find=2", "whole=true", "range=A1:A3", "replace=true", "with=%30%"), 31d, 1d), (S("excel.sort", "range=A1:A3", "desc=true"), 3d, 2d), (S("excel.write", "value=%[5,6]%", "cell=A2"), 11d, 5d), (S("excel.deleteRow", "row=3"), 1d, 1d), (S("excel.insertRow", "row=9"), 3d, 1d) })
        {
            await _l.Ok(S("excel.open", "file=a.xlsx"), s, S("excel.read", "range=J1").To("ExcelData", "F"), S("excel.read", "range=H1:H2"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1").To("ExcelData", "T"));
            Assert.True(Column().SequenceEqual([sum, sum]) && sum.Equals(_l.Vars["T"]), s.Action + ": " + J("ExcelData") + J("T")); if (first != 0) Assert.Equal(first, _l.Vars["F"]);
        }
        await _l.Ok(S("excel.open", "file=a.xlsx", "sheet=T"), S("excel.renameSheet", "sheet=S", "name=Lager's neu"), S("excel.write", "value==SUM(Lager[Menge])+COUNTIF(NN,\">1:1\")", "cell=A2"), S("excel.write", "value==1/0", "cell=A3"), S("excel.read", "range=A1:A3").To("ExcelData", "Vorher"),
            S("excel.setSheet", "sheet=1"), S("excel.write", "value=10", "cell=A2"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1:A3"), S("excel.read", "range=A3", "text=true").To("ExcelData", "Text"));
        Assert.Equal([3d, 5d, "#DIV/0!"], Column("Vorher")); Assert.Equal([12d, 14d, "#DIV/0!"], Column()); // "1:1" is a time here Assert.Equal("#DIV/0!", _l["Text"]);
    }
    [Fact] public async Task Excel_formulas_over_several_sheets_are_outdated_only_by_their_cells()
    {
        TableBook(("S!H1", "1")); Step open = S("excel.open", "file=a.xlsx"), read = S("excel.read", "range=H1");
        using (var d = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(_l.At("a.xlsx"), true)) d.WorkbookPart!.WorksheetParts.SelectMany(p => p.Worksheet!.Descendants<DocumentFormat.OpenXml.Spreadsheet.Cell>()).Single(c => c.CellReference == "H1").CellFormula!.Text = "SUM(S:T!A2)";
        await _l.Ok(open, S("excel.write", "value=9", "cell=A3"), read); Assert.Equal(1d, _l.Vars["ExcelData"]);
        Assert.Contains("H1", await _l.Fails(open, S("excel.write", "value=9", "cell=A2"), read));
    }
    [Fact] public async Task Excel_knows_the_current_date_and_time()
    {
        var today = DateTime.Today.ToOADate();
        Book(("A1", "=TODAY()", 45000d), ("A2", "=A1+1", 45001d), ("A3", "=NOW()", 45000.5), ("B1", "=TODAY()", today), ("B2", "=XLOOKUP(B1,D1:D2,E1:E2)", 7d), ("B3", "=XLOOKUP(TODAY(),D1:D2,E1:E2)", 8d), ("B4", "=XLOOKUP(A1,D1:D2,E1:E2)", 9d), ("C1", "=RAND()", 0.5), ("C2", "=C1*0", 0d));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range=A1:A3"), S("excel.read", "range=B2:B3").To("ExcelData", "B"), S("excel.read", "range=C1").To("ExcelData", "R"), S("excel.read", "range=C1").To("ExcelData", "R2"));
        Assert.Equal(today, Column()[0]); Assert.Equal(today + 1, Column()[1]); Assert.InRange((double)Column()[2]!, today, today + 2); Assert.Equal([7d, 8d], Column("B")); Assert.NotEqual(0.5, _l.Vars["R"]); Assert.Equal(_l.Vars["R"], _l.Vars["R2"]); Assert.Equal(1, Warnings("XLOOKUP"));
        Assert.Contains("B4", await _l.Fails(S("excel.open", "file=a.xlsx"), S("excel.read", "range=B4")));
    }
    [Fact] public async Task Excel_reads_single_cells_like_the_whole_sheet()
    {
        Book([.. Enumerable.Range(1, 200).SelectMany(i => new (string, object, object?)[] { ("A" + i, i, null), ("B" + i, $"=SUM(A$1:A{i})", i * (i + 1) / 2d), ("C" + i, $"=IF(B{i}>50,B{i}&\" Stück\",A{i})", "x") })]);
        await _l.Ok([S("excel.open", "file=a.xlsx"), S("excel.write", "value=100", "cell=A2"), S("excel.read", "range=B5").To("ExcelData", "B5"), S("excel.read", "range=C5").To("ExcelData", "C5"), S("excel.write", "value=0", "cell=A2"), S("excel.read", "range=B200").To("ExcelData", "B200"), S("excel.read", "range=B1:C200")]);
        Assert.Equal(113d, _l.Vars["B5"]); Assert.Equal("113 Stück", _l["C5"]); Assert.Equal(20098d, _l.Vars["B200"]); Assert.Equal(20098d, Column()[199]);
    }
    [Theory] [InlineData("excel.sort", "range=A1:C6")] [InlineData("excel.sort", "range=A:C")] public async Task Excel_formulas_follow_sorting(string action, string range)
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); var t = b.AddWorksheet("T"); int[] n = [5, 1, 8, 4, 11, 7];
            for (var i = 1; i <= 6; i++) { s.Cell(i, 1).Value = n[i - 1]; s.Cell(i, 2).FormulaA1 = $"A{i}*10"; s.Cell(i, 3).Value = "w" + n[i - 1]; }
            s.Cell("I2").FormulaA1 = "A5*1"; s.Cell("I3").FormulaA1 = "I2+1"; s.Cell("I4").FormulaA1 = "VLOOKUP(8,A2:C5,3,FALSE)"; s.Cell("I5").FormulaA1 = "B5";
            t.Cell("A1").FormulaA1 = "S!A5"; t.Cell("A2").FormulaA1 = "SUMIF(S!A2:A3,\">2\")"; t.Cell("A3").FormulaA1 = "A1+S!I3"; b.SaveAs(_l.At("a.xlsx"), false, true);
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range=I2"), S(action, range), S("excel.read", "range=I2").To("ExcelData", "I2"), S("excel.save"), S("excel.read", "range=I2:I5"));
        Assert.Equal(8d, _l.Vars["I2"]); Assert.Equal([8d, 9d, "w8", 80d], Column());
        await _l.Ok(S("excel.open", "file=a.xlsx", "sheet=T"), S("excel.read", "range=A1:A3")); Assert.Equal([8d, 4d, 17d], Column());
        using var r = new XLWorkbook(_l.At("a.xlsx")); Assert.Equal(8, r.Worksheet("S").Cell("I2").CachedValue); Assert.Equal(8, r.Worksheet("T").Cell("A1").CachedValue);
    }
    [Fact] public async Task Excel_formulas_follow_the_filter()
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); s.Cell("A1").Value = "Wert"; for (var i = 2; i <= 5; i++) s.Cell(i, 1).Value = i;
            s.Cell("C10").FormulaA1 = "SUBTOTAL(109,A2:A5)"; s.Cell("C11").FormulaA1 = "C10*2"; b.SaveAs(_l.At("a.xlsx"), false, true);
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.filter", "range=A1:A5", "op=gt", "value=3"), S("excel.read", "range=C10:C11").To("ExcelData", "F"), S("excel.clearFilter"), S("excel.read", "range=C10:C11"));
        Assert.Equal("[{\"Column1\":9},{\"Column1\":18}]", J("F")); Assert.Equal([14d, 28d], Column());
    }
    [Fact] public async Task Excel_formulas_follow_copied_rich_text()
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); s.Cell("A1").CreateRichText().AddText("neu").SetBold(); s.Cell("A2").Value = "alt"; s.Cell("B2").FormulaA1 = "A2&\"!\""; b.SaveAs(_l.At("a.xlsx"), false, true);
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.copy", "range=A1", "target=A2"), S("excel.read", "range=B2"), S("excel.read", "range=B2")); Assert.Equal("neu!", _l["ExcelData"]);
    }
    [Theory] [InlineData("excel.insertColumn", "column=A", "$D")] [InlineData("excel.deleteColumn", "column=B", "$B")] [InlineData("excel.deleteCells", "range=B1:B9", "$B", "shift=left")] [InlineData("excel.insertRow", "row=1", "$C", null, 1)] [InlineData("excel.deleteRow", "row=1", "$C", null, -1)]
    public async Task Excel_names_survive_moved_cells(string action, string at, string column, string? more = null, int down = 0)
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); var t = b.AddWorksheet("T"); var old = b.AddWorksheet("Alt"); s.Cell("C3").Value = 4; s.Cell("C4").Value = 5; s.Cell("C5").Value = "x";
            s.Range("F6:G8").CreateTable("Lager"); s.Cell("F6").Value = "Menge"; s.Cell("F7").Value = 1; s.Cell("F8").Value = 2;
            b.DefinedNames.Add("Spalte", "Lager[Menge]"); b.DefinedNames.Add("Kette", "Spalte", "Notiz"); b.DefinedNames.Add("Satz", "0.19"); b.DefinedNames.Add("Weg", "Alt!$A$1"); b.DefinedNames.Add("Summe", "SUM(S!$C$3:$C$4)*2"); b.DefinedNames.Add("Zwei", "S!$C$3,S!$C$4");
            t.DefinedNames.Add("Lokal", "Lager[Menge]"); b.DefinedName("Kette")!.Visible = false; old.Delete();
            t.Cell("A1").FormulaA1 = "Summe+Satz"; t.Cell("A2").FormulaA1 = "SUM(Lager[Menge])"; b.SaveAs(_l.At("a.xlsx"));
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S(action, more is null ? [at] : [at, more]), S("excel.save"), S("excel.open", "file=a.xlsx", "sheet=T"), S("excel.read", "range=A1:A2"));
        Assert.Equal([18.19, 3d], Column());
        using var r = new XLWorkbook(_l.At("a.xlsx")); string Name(string n) => r.DefinedName(n)!.RefersTo; Assert.Equal(["S", "T"], r.Worksheets.Select(w => w.Name));
        Assert.Equal("Lager[Menge]", Name("Spalte")); Assert.Equal("Spalte", Name("Kette")); Assert.Equal("0.19", Name("Satz")); Assert.Contains("#REF!", Name("Weg")); Assert.Equal("Lager[Menge]", r.Worksheet("T").DefinedNames.Single().RefersTo);
        Assert.Equal($"SUM(S!{column}${3 + down}:{column}${4 + down})*2", Name("Summe")); Assert.Equal($"S!{column}${3 + down},S!{column}${4 + down}", Name("Zwei")); Assert.False(r.DefinedName("Kette")!.Visible); Assert.Equal("Notiz", r.DefinedName("Kette")!.Comment);
    }
    [Theory] [InlineData("excel.insertRow", "row=5")] [InlineData("excel.deleteRow", "row=5")] [InlineData("excel.insertColumn", "column=C")] [InlineData("excel.write", "cell=B1", "value=7")] [InlineData("excel.write", "cell=B1", "value==A1+3")] [InlineData("excel.clear", "range=B1")] [InlineData("excel.copy", "range=A1", "target=B1")] [InlineData("excel.sort", "range=A1:B3", "header=false", "desc=true")]
    public async Task Excel_formulas_over_a_deleted_sheet_stop_nothing(string action, params string[] p)
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); b.AddWorksheet("Alt").Cell("A1").Value = 2; for (var i = 1; i <= 3; i++) s.Cell(i, 1).Value = i; s.Cell("B1").FormulaA1 = "Alt!A1+A1"; s.Cell("E1").FormulaA1 = "SUM(A1:A3)"; b.SaveAs(_l.At("a.xlsx"));
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.deleteSheet", "sheet=Alt"), S("excel.read", "range=B1:E1"), S(action, p), S("excel.write", "value=10", "cell=A1"), S("excel.read", "range=A1:G3").To("ExcelData", "All"), S("excel.save"), S("excel.close"));
        Assert.Equal(action == "excel.sort" ? 13d : 15d, ((Table)_l.Vars["All"]!).Rows[0][action == "excel.insertColumn" ? 5 : 4]);
        if (p[^1] == "value==A1+3") Assert.Equal(13d, ((Table)_l.Vars["All"]!).Rows[0][1]);
    }
    [Fact] public async Task Excel_formulas_find_a_replaced_sheet_again()
    {
        using (var b = new XLWorkbook()) { b.AddWorksheet("S").Cell("B1").FormulaA1 = "Alt!A1*2"; b.AddWorksheet("Alt").Cell("A1").Value = 2; b.AddWorksheet("Neu").Cell("A1").Value = 5; b.SaveAs(_l.At("a.xlsx"), false, true); }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.deleteSheet", "sheet=Alt"), S("excel.read", "range=B1"), S("excel.renameSheet", "sheet=Neu", "name=Alt"), S("excel.read", "range=B1"), S("excel.write", "value==Fehlt!A1", "cell=C1"), S("excel.write", "value=1", "cell=C1")); Assert.Equal("#REF!", _l.Vars["ExcelData"]);
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range=B1"), S("excel.write", "value==Fehlt!A1", "cell=C1"), S("excel.write", "value=1", "cell=C1"), S("excel.read", "range=C1")); Assert.Equal(1d, _l.Vars["ExcelData"]);
    }
    [Fact] public async Task Excel_names_of_deleted_cells_stop_nothing()
    {
        using (var b = new XLWorkbook()) { var s = b.AddWorksheet("S"); s.Cell("D1").Value = 3; b.DefinedNames.Add("Eins", "S!$B$1"); b.DefinedNames.Add("Zwei", "S!$B$1,S!$D$1"); b.DefinedNames.Add("Mal", "S!$B$1*2+S!$D$1"); s.Cell("F1").FormulaA1 = "SUM(D1)"; b.SaveAs(_l.At("a.xlsx")); }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.deleteColumn", "column=B"), S("excel.deleteColumn", "column=B"), S("excel.insertRow", "row=1"), S("excel.insertColumn", "column=A"), S("excel.save"), S("excel.read", "range=E2")); Assert.Equal(3d, _l.Vars["ExcelData"]);
    }
    [Theory] [InlineData("cell=A2", "value=11", 43d)] [InlineData("cell=B3", "value=3", 16d)] public async Task Excel_formulas_over_several_table_columns_follow_on_another_sheet(string cell, string value, double sum)
    {
        TableBook(("T!A1", "SUM(Lager[[Menge]:[Preis]])"), ("T!A2", "ROWS(Lager[[Menge]:[Preis]])"));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", cell, value), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1:A2")); Assert.Equal([sum, 2d], Column());
    }
    [Theory] [InlineData("excel.deleteColumn", "column=B", "B1:B99")] [InlineData("excel.deleteColumn", "column=A", "A1:A99")] [InlineData("excel.deleteRow", "row=2", "A2:Z2")] [InlineData("excel.deleteRow", "row=1", "A1:Z1")]
    [InlineData("excel.deleteCells", "range=B2:C3", "B2:C3", "shift=left")] [InlineData("excel.deleteCells", "range=B2:C3", "B2:C3", "shift=up")] [InlineData("excel.deleteCells", "range=B1:C4", "B1:C4", "shift=left")] [InlineData("excel.deleteCells", "range=A2:D3", "A2:D3", "shift=up")]
    public async Task Excel_references_to_deleted_cells_become_errors(string action, string at, string gone, string shift = "shift=up")
    {
        // Every cell has its own power of two, so each sum tells exactly which cells it covers.
        var want = new List<string>(); int n = 0; bool left = action == "excel.deleteColumn" || shift == "shift=left" && action == "excel.deleteCells";
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); var t = b.AddWorksheet("T 1"); var d = s.Range(gone).RangeAddress; for (var i = 0; i < 16; i++) s.Cell(i / 4 + 1, i % 4 + 1).Value = 1 << i;
            for (var y1 = 1; y1 <= 4; y1++) for (var y2 = y1; y2 <= 4; y2++) for (var x1 = 1; x1 <= 4; x1++) for (var x2 = x1; x2 <= 4; x2++)
            {
                bool rows = d.FirstAddress.RowNumber <= y1 && d.LastAddress.RowNumber >= y2, cols = d.FirstAddress.ColumnNumber <= x1 && d.LastAddress.ColumnNumber >= x2; var g = s.Range(y1, x1, y2, x2);
                if (!(left ? rows : cols) && g.Cells().Any(c => left ? c.Address.RowNumber >= d.FirstAddress.RowNumber && c.Address.RowNumber <= d.LastAddress.RowNumber && c.Address.ColumnNumber >= d.FirstAddress.ColumnNumber : c.Address.ColumnNumber >= d.FirstAddress.ColumnNumber && c.Address.ColumnNumber <= d.LastAddress.ColumnNumber && c.Address.RowNumber >= d.FirstAddress.RowNumber)) continue; // the reference stays, but other cells move in
                var r = x1 == x2 && y1 == y2 ? g.FirstCell().Address.ToString()! : g.RangeAddress.ToString()!; var keep = g.Cells().Where(c => !d.Contains(c.Address)).ToList(); n++;
                s.Cell(100 + n, 30).FormulaA1 = $"SUM({r})"; t.Cell(n, 1).FormulaA1 = $"SUM(S!{r},0)"; t.Cell(n, 2).FormulaA1 = "SUM(Bezug" + n + ")"; b.DefinedNames.Add("Bezug" + n, "S!" + g.RangeAddress.ToStringFixed());
                want.Add(keep.Count == 0 ? "#REF!" : keep.Sum(c => c.Value.GetNumber()).ToString());
            }
            b.SaveAs(_l.At("a.xlsx"), false, true);
        }
        await _l.Ok([S("excel.open", "file=a.xlsx"), S("excel.read", "range=A1:D4"), action == "excel.deleteCells" ? S(action, at, shift) : S(action, at), S("excel.write", "value=1", "cell=H9"), S("excel.save"), S("excel.close"), S("excel.open", "file=a.xlsx", "sheet=T 1"), S("excel.read", "range=A1:B" + n)]);
        var got = ((Table)_l.Vars["ExcelData"]!).Rows; Assert.Equal(want, got.Select(r => Val.ToText(r[0]))); Assert.Equal(want, got.Select(r => Val.ToText(r[1])));
        using var q = new XLWorkbook(_l.At("a.xlsx")); Assert.Equal(want, q.Worksheet("S").CellsUsed(c => c.HasFormula).Select(c => c.CachedValue.ToString())); Assert.DoesNotContain(_l.Events, e => e.ToString().Contains("warn"));
    }
    [Fact] public async Task Excel_references_to_deleted_cells_keep_the_rest_of_the_formula()
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); var t = b.AddWorksheet("T"); b.AddWorksheet("U"); for (var i = 1; i <= 4; i++) { s.Cell(1, i).Value = i; s.Cell(2, i).Value = i; }
            string[] f = ["IFERROR(S!$B$1,\"S!B1\")&A9", "SUM(S!B:B)", "SUM(S!$B:$D)", "SUM(S!1:1)", "SUM(S!$B$1:D1)", "Rest*2", "B1", "S!#REF!+S!C1", "Lager[Menge]", "SUM(Lager[Preis])", "COUNTA(S!A1:INDEX(S!B:B,2))", "SUM(S:U!B1)"];
            for (var i = 0; i < f.Length; i++) t.Cell(i + 1, 1).FormulaA1 = f[i]; t.Range("C1:C2").FormulaArrayA1 = "S!B1:B2*2"; s.Range("B5:C7").CreateTable("Lager"); s.Cell("B5").Value = "Menge"; s.Cell("C5").Value = "Preis"; s.Cell("B6").Value = 1; s.Cell("C6").Value = 7;
            b.DefinedNames.Add("Rest", "S!$B$1+S!$C$1"); b.SaveAs(_l.At("a.xlsx"));
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.deleteColumn", "column=B"), S("excel.save"), S("excel.insertRow", "row=50"), S("excel.deleteRow", "row=50"), S("excel.addSheet", "name=Neu"), S("excel.deleteSheet", "sheet=Neu"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A2").To("ExcelData", "A2"), S("excel.read", "range=A10").To("ExcelData", "A10"), S("excel.write", "value=1", "cell=A2"), S("excel.sort", "range=A1:A2", "header=false"), S("excel.close"));
        Assert.Equal("#REF!", _l["A2"]); Assert.Equal(7d, _l.Vars["A10"]);
        using var r = new XLWorkbook(_l.At("a.xlsx")); var a = r.Worksheet("T"); Assert.Equal("#REF!+S!$B$1", r.DefinedName("Rest")!.RefersTo);
        Assert.Equal(["IFERROR(#REF!,\"S!B1\")&A9", "SUM(#REF!)", "SUM(S!$B:$C)", "SUM(S!1:1)", "SUM(S!$B$1:C1)", "Rest*2", "B1", "S!#REF!+S!B1", "#REF!", "SUM(Lager[Preis])", "COUNTA(S!A1:INDEX(#REF!,2))"], Enumerable.Range(1, 11).Select(i => a.Cell(i, 1).FormulaA1));
        Assert.Equal("#REF!*2", a.Cell("C1").FormulaA1); Assert.Equal(1, Warnings("T!A12"));
    }
    [Theory] [InlineData("excel.insertRow", "row=1", "C2:C4", "A2:A4*$E$2", 0)] [InlineData("excel.insertRow", "row=9", "C1:C3", "A1:A3*$E$1", 0)] [InlineData("excel.insertColumn", "column=B", "D1:D3", "A1:A3*$F$1", 0)] [InlineData("excel.deleteColumn", "column=B", "B1:B3", "A1:A3*$D$1", 0)] [InlineData("excel.deleteColumn", "column=E", "C1:C3", "A1:A3*#REF!", 0)]
    [InlineData("excel.deleteCells", "range=B1:B3", "B1:B3", "A1:A3*$D$1", 0)] [InlineData("excel.insertRow", "row=2", "C1:C4", "A1:A4*$E$1", 1)] [InlineData("excel.deleteRow", "row=2", "C1:C2", "A1:A2*$E$1", 1)] [InlineData("excel.deleteCells", "range=C2", null, null, 1)]
    public async Task Excel_array_formulas_stay_array_formulas(string action, string at, string? range, string? formula, int warnings)
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); for (var i = 1; i <= 3; i++) s.Cell(i, 1).Value = i; s.Cell("E1").Value = 10; s.Range("C1:C3").FormulaArrayA1 = "A1:A3*$E$1"; s.Range("C1:C3").Style.Font.Bold = true;
            var t = b.AddWorksheet("T"); t.Cell("A1").FormulaA1 = "SUM(S!C1:C3)"; t.Range("B1").FormulaArrayA1 = "SUM(S!A1:A3*2)"; b.SaveAs(_l.At("a.xlsx"));
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range=C1"), action == "excel.deleteCells" && range is not null ? S(action, at, "shift=left") : S(action, at), S("excel.save"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1:B1"));
        Assert.Equal(warnings, Warnings("S!C1")); if (range is null) return;
        var got = ((Table)_l.Vars["ExcelData"]!).Rows[0]; object sum = formula!.Contains('#') ? "#REF!" : at == "row=2" && action == "excel.deleteRow" ? 40d : 60d; Assert.Equal([sum, sum is 40d ? 8d : 12d], got);
        using var r = new XLWorkbook(_l.At("a.xlsx")); var c = r.Worksheet("S").Range(range).FirstCell(); Assert.True(c.HasArrayFormula); Assert.Equal(range, c.FormulaReference.ToString()); Assert.Equal(formula, c.FormulaA1); Assert.True(c.Style.Font.Bold); Assert.True(r.Worksheet("T").Cell("B1").HasArrayFormula);
    }
    [Theory] [InlineData("excel.insertRow", "row=2", "$C$4,C1,SUM(#!A1:C4),SUM(#!B:C),SUM(#!3:4)")] [InlineData("excel.insertColumn", "column=C", "$D$3,D1,SUM(#!A1:D3),SUM(#!B:D),SUM(#!2:3)")] [InlineData("excel.deleteRow", "row=2", "$C$2,C1,SUM(#!A1:C2),SUM(#!B:C),SUM(#!2:2)")] [InlineData("excel.deleteColumn", "column=B", "$B$3,B1,SUM(#!A1:B3),SUM(#!B:B),SUM(#!2:3)")] [InlineData("excel.deleteColumn", "column=C", "#REF!,#REF!,SUM(#!A1:B3),SUM(#!B:B),SUM(#!2:3)")]
    [InlineData("excel.deleteCells", "range=A1:C2", "$C$1,#REF!,SUM(#!A1:C1),SUM(#!B:C),SUM(#!2:3)")]
    public async Task Excel_references_to_a_sheet_with_an_apostrophe_move(string action, string at, string want)
    {
        const string q = "'It''s'"; string[] f = [q + "!$C$3", q + "!C1", $"SUM({q}!A1:C3)", $"SUM({q}!B:C)", $"SUM({q}!2:3)"];
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("It's"); var t = b.AddWorksheet("T"); for (var i = 0; i < 5; i++) t.Cell(i + 1, 1).FormulaA1 = f[i]; s.Cell("H20").FormulaA1 = q + "!$C$3"; s.Cell("C3").Value = 7;
            b.DefinedNames.Add("Eins", q + "!$C$3"); b.DefinedNames.Add("Zwei", q + "!$C$3*2"); t.Range("C1").FormulaArrayA1 = f[0] + "*3"; b.SaveAs(_l.At("a.xlsx"));
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S(action, at), S("excel.save"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1"));
        using var r = new XLWorkbook(_l.At("a.xlsx")); var w = want.Replace("#!", q + "!").Split(','); for (var i = 0; i < 2; i++) if (w[i][0] != '#') w[i] = q + "!" + w[i];
        Assert.Equal(w, Enumerable.Range(1, 5).Select(i => r.Worksheet("T").Cell(i, 1).FormulaA1)); Assert.Equal([w[0], w[0] + "*2", w[0] + "*3", w[0]], [r.DefinedName("Eins")!.RefersTo, r.DefinedName("Zwei")!.RefersTo, r.Worksheet("T").Cell("C1").FormulaA1, r.Worksheet("It's").CellsUsed(c => c.HasFormula).Single().FormulaA1]);
        Assert.Equal(w[0] == "#REF!" ? "#REF!" : 7d, _l.Vars["ExcelData"]); Assert.Equal(0, Warnings("T!A"));
    }
    [Fact] public async Task Excel_references_over_several_sheets_that_should_move_are_reported()
    {
        using (var b = new XLWorkbook()) { b.AddWorksheet("S").Cell("H1").FormulaA1 = "SUM(T:U!B5)"; b.AddWorksheet("T"); b.AddWorksheet("U"); b.SaveAs(_l.At("a.xlsx")); }
        await _l.Ok(S("excel.open", "file=a.xlsx", "sheet=U"), S("excel.insertRow", "row=9")); Assert.Equal(0, Warnings("S!H1"));
        await _l.Ok(S("excel.open", "file=a.xlsx", "sheet=U"), S("excel.insertRow", "row=2")); Assert.Equal(1, Warnings("S!H1"));
    }
    [Theory] [InlineData("S", "column=A", "S!A:C", "S!B:D")] [InlineData("S", "column=B", "S!A:C", "S!A:D")] [InlineData("S", "column=C", "S!$A:C", "S!$A:D")] [InlineData("S", "column=D", "S!A:C", "S!A:C")] [InlineData("Mein Blatt", "column=B", "'Mein Blatt'!$A:$B", "'Mein Blatt'!$A:$C")] [InlineData("O'Neil", "column=B", "'O''Neil'!A:B", "'O''Neil'!A:C")]
    [InlineData("S", "row=2", "S!$2:$3", "S!$3:$4")] [InlineData("S", "row=3", "S!$2:$3", "S!$2:$4")] [InlineData("S", "row=4", "S!$2:$3", "S!$2:$3")] [InlineData("Mein Blatt", "row=3", "'Mein Blatt'!2:3", "'Mein Blatt'!2:4")]
    public async Task Excel_whole_columns_and_rows_grow_when_something_is_inserted_inside(string sheet, string at, string area, string want)
    {
        var fixd = area.Contains('$') ? area : area[..(area.IndexOf('!') + 1)] + string.Join(":", area[(area.IndexOf('!') + 1)..].Split(':').Select(p => "$" + p)); var fixedWant = area.Contains('$') ? want : want[..(want.IndexOf('!') + 1)] + string.Join(":", want[(want.IndexOf('!') + 1)..].Split(':').Select(p => "$" + p));
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet(sheet); var t = b.AddWorksheet("T"); for (var i = 0; i < 9; i++) s.Cell(i / 3 + 1, i % 3 + 1).Value = 1 << i; var own = area[(area.IndexOf('!') + 1)..];
            t.Cell("A1").FormulaA1 = $"SUM({area})+{area.Split('!')[0]}!$C$3"; t.Cell("A2").FormulaA1 = "SUM(N_1)"; t.Cell("A3").FormulaA1 = "N_2"; s.Cell("H9").FormulaA1 = $"SUM({own})"; b.DefinedNames.Add("N_1", fixd); b.DefinedNames.Add("N_2", $"SUM({fixd})*2");
            b.SaveAs(_l.At("a.xlsx"), false, true);
        }
        await _l.Ok(S("excel.open", "file=a.xlsx", "sheet=T"), S("excel.read", "range=A1:A3").To("ExcelData", "Vorher"), S("excel.setSheet", "sheet=1"), S(at[0] == 'c' ? "excel.insertColumn" : "excel.insertRow", at), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1:A3"), S("excel.save"));
        Assert.Equal(Column("Vorher"), Column()); using var n = new XLWorkbook(_l.At("a.xlsx")); Assert.StartsWith($"SUM({want})+", n.Worksheet("T").Cell("A1").FormulaA1);
        Assert.Equal((fixedWant, $"SUM({fixedWant})*2"), (n.DefinedName("N_1")!.RefersTo, n.DefinedName("N_2")!.RefersTo)); Assert.Equal($"SUM({want[(want.IndexOf('!') + 1)..]})", n.Worksheet(1).CellsUsed(c => c.HasFormula).Single().FormulaA1);
    }
    [Fact] public async Task Excel_sumif_takes_as_many_cells_as_its_criteria()
    {
        Book([.. Enumerable.Range(1, 6).Select(i => ($"A{i}", (object)i, (object?)null)), .. new[] { 10, 20, 30, 50 }.Select((v, i) => ($"B{i + 1}", (object)v, (object?)null)), ("D1", "=SUMIF(A1:A6,\">3\",B1:B4)", 50d), ("D2", "=1+IF(1>0,SUMIF(A1:A6,\">3\",B1),\"),(\")", 51d), ("D3", "=AVERAGEIF(A1:A6,\">3\",B1:B4)", 50d), ("D4", "=SUMIF(A1:A6,\">3\")", 15d)]);
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=1", "cell=B7"), S("excel.read", "range=D3")); Assert.Equal(50d, _l.Vars["ExcelData"]);
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=500", "cell=B5"), S("excel.read", "range=D1:D2"), S("excel.read", "range=D4").To("ExcelData", "D")); Assert.Equal([550d, 551d], Column()); Assert.Equal(15d, _l.Vars["D"]);
        await _l.Fails(S("excel.open", "file=a.xlsx"), S("excel.write", "value=500", "cell=B5"), S("excel.read", "range=D3"));
    }
    [Theory] [InlineData("Alt")] [InlineData("O'Neil")] public async Task Excel_formulas_on_a_deleted_sheet_stay_errors(string name)
    {
        var q = "'" + name.Replace("'", "''") + "'!";
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); var a = b.AddWorksheet(name); a.Cell("A1").InsertData(new object[][] { ["Menge"], [2] }); a.Range("A1:A2").CreateTable("Lager"); b.AddWorksheet("Neu").Cell("A1").InsertData(new object[] { 5, 5 }); s.Cell("A2").Value = 7;
            var i = 1; foreach (var f in new[] { q + "A2*2", $"SUM({q}A:A)", "SUM(Lager[Menge])", "N_1+N_2", q + "N_3", $"\"{q}A2\"&A2" }) s.Cell(i++, 2).FormulaA1 = f; s.Range("C1:C2").FormulaArrayA1 = q + "A1:A2"; b.DefinedNames.Add("N_1", q + "$A$2"); b.DefinedNames.Add("N_2", $"SUM({q}$A$1:$A$2)*2"); a.DefinedNames.Add("N_3", q + "$A$2"); b.SaveAs(_l.At("a.xlsx"));
        }
        foreach (var again in new[] { S("excel.renameSheet", "sheet=Neu", "name=" + name), S("excel.addSheet", "name=" + name), S("excel.copySheet", "sheet=Neu", "name=" + name) })
        {
            await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.deleteSheet", "sheet=" + name), again, S("excel.setSheet", "sheet=S"), S("excel.read", "range=B1:B6"), S("excel.read", "range=C1:C2").To("ExcelData", "C"), S("excel.save", "file=b.xlsx"), S("excel.open", "file=b.xlsx", "sheet=S"), S("excel.read", "range=B1:B6").To("ExcelData", "Neu"));
            object?[] want = [.. Enumerable.Repeat("#REF!", 5), q + "A27"]; Assert.Equal(want, Column()); Assert.Equal(want, Column("Neu")); Assert.Equal(["#REF!", "#REF!"], Column("C"));
        }
    }
    [Fact] public async Task Excel_new_table_columns_get_a_free_name()
    {
        TableBook(("T!A1", "SUM(Lager[Menge])")); Step insert = S("excel.insertColumn", "column=B"), all = S("excel.read", "range=A1:E3").To("ExcelData", "Alle");
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.insertColumn", "column=C"), all, S("excel.insertColumn", "column=C"), S("excel.deleteColumn", "column=D"), insert, S("excel.insertColumn", "column=B"), all, S("excel.write", "value=4", "cell=A2"), S("excel.deleteRow", "row=9"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1"), S("excel.save", "file=b.xlsx"));
        Assert.Equal(6d, _l.Vars["ExcelData"]); using var b = new XLWorkbook(_l.At("b.xlsx")); var names = b.Worksheet("S").Table("Lager").Fields.Select(f => f.Name).ToList(); Assert.Equal(6, names.Distinct().Count()); Assert.Equal("Menge", names[0]); Assert.Equal(names, b.Worksheet("S").Range("A1:F1").Cells().Select(c => c.GetText()));
    }
    [Fact] public async Task Excel_formulas_based_on_a_table_formula_of_another_sheet_are_calculated()
    {
        TableBook(("T!A1", "SUM(Lager[Menge])"), ("T!A2", "1+A1"), ("T!A3", "SUM(A1:A2)*2"), ("T!A4", "ROWS(Lager)+A3"), ("S!H1", "T!A4"), ("T!B1", "NOSUCH(A1)"), ("T!B2", "B1+1"));
        foreach (var change in new[] { S("excel.write", "value=10", "cell=A2"), S("excel.addSheet", "name=X"), S("excel.deleteRow", "row=9") })
        {
            var one = change.Action == "excel.write" ? 12d : 3d; object?[] want = [one, one + 1, one * 4 + 2, one * 4 + 4];
            await _l.Ok(S("excel.open", "file=a.xlsx"), change, S("excel.setSheet", "sheet=T"), S("excel.read", "range=A2"), S("excel.read", "range=A1:A4").To("ExcelData", "Alle"), S("excel.setSheet", "sheet=S"), S("excel.read", "range=H1").To("ExcelData", "H"), S("excel.save", "file=b.xlsx"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1:A4").To("ExcelData", "Danach"), S("excel.formula", "range=A1"));
            Assert.Equal(want[1], _l.Vars["ExcelData"]); Assert.Equal(want, Column("Alle")); Assert.Equal(want[3], _l.Vars["H"]); Assert.Equal(want, Column("Danach")); Assert.Equal("=SUM(Lager[Menge])", _l["CellFormula"]);
            using (var b = new XLWorkbook(_l.At("b.xlsx"))) { Assert.Equal(want, b.Worksheet("T").Range("A1:A4").Cells().Select(c => (object?)c.CachedValue.GetNumber())); Assert.Equal("SUM(Lager[Menge])", b.Worksheet("T").Cell("A1").FormulaA1); Assert.Equal("ROWS(Lager)+A3", b.Worksheet("T").Cell("A4").FormulaA1); Assert.Equal(want[3], b.Worksheet("S").Cell("H1").CachedValue.GetNumber()); }
            await _l.Fails(S("excel.open", "file=a.xlsx"), change, S("excel.setSheet", "sheet=T"), S("excel.read", "range=B2"));
        }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=10", "cell=A2"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A2"), S("excel.setSheet", "sheet=S"), S("excel.write", "value=20", "cell=A2"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A2")); Assert.Equal(23d, _l.Vars["ExcelData"]);
    }
    [Theory] [InlineData("excel.deleteCells", "range=A1:C6", "shift=left", 1)] [InlineData("excel.deleteCells", "range=A1:C6", "shift=up", 1)] [InlineData("excel.deleteColumn", "column=A", "", 3)] [InlineData("excel.deleteRow", "row=1", "", 6)] [InlineData("excel.deleteColumn", "column=B", "", 1)]
    public async Task Excel_a_filter_goes_with_its_cells(string action, string at, string shift, int times)
    {
        using (var b = new XLWorkbook()) { b.AddWorksheet("S").Cell("A1").InsertData(Enumerable.Range(1, 9).Select(i => new object[] { i, i, i, i })); b.SaveAs(_l.At("a.xlsx")); }
        var delete = shift.Length > 0 ? S(action, at, shift) : S(action, at);
        await _l.Ok([S("excel.open", "file=a.xlsx"), S("excel.filter", "range=A1:C6", "op=gt", "value=3"), .. Enumerable.Repeat(delete, times), S("excel.save"), S("excel.open", "file=a.xlsx"), S("excel.read", "range=A1"), S("excel.save")]);
        using var n = new XLWorkbook(_l.At("a.xlsx")); Assert.Equal(at == "column=B", n.Worksheet(1).AutoFilter.IsEnabled); if (at != "column=B") Assert.DoesNotContain(n.Worksheet(1).RowsUsed(XLCellsUsedOptions.All), r => r.IsHidden);
        using var z = ZipFile.OpenRead(_l.At("a.xlsx")); foreach (var e in z.Entries.Where(e => e.Name.EndsWith(".xml"))) { using var r = new StreamReader(e.Open()); Assert.DoesNotContain("#REF!", r.ReadToEnd()); }
    }
    [Theory] [InlineData("excel.deleteRow", "row=2", "")] [InlineData("excel.deleteCells", "range=A2:C2", "shift=up")] [InlineData("excel.deleteCells", "range=A2:E2", "shift=left")] public async Task Excel_tables_keep_a_data_row(string action, string at, string shift)
    {
        TableBook(("T!A1", "SUM(Lager[Menge])")); var delete = shift.Length > 0 ? S(action, at, shift) : S(action, at);
        Assert.Contains("Lager", await _l.Fails(S("excel.open", "file=a.xlsx"), S("excel.deleteRow", "row=3"), delete));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.deleteRow", "row=3"), delete.Err("continue"), S("excel.read", "range=A1:C2"), S("excel.save"), S("excel.open", "file=a.xlsx"), S("excel.read", "range=E1").To("ExcelData", "E"));
        Assert.Equal(["Menge", 1d], Column()); Assert.Equal(1d, _l.Vars["E"]); await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.deleteCells", "range=A1:C3", "shift=up"));
    }
    [Fact] public async Task Excel_formulas_are_calculated_after_a_sheet_is_deleted()
    {
        TableBook(("S!H1", "SUM(Lager[Menge])"), ("S!H2", "T!A1+1"), ("T!A1", "TODAY()*0+A2"));
        using (var b = new XLWorkbook(_l.At("a.xlsx"))) { var s = b.AddWorksheet("X"); s.Cell("A1").FormulaA1 = "S!H2+1"; s.Cell("A2").FormulaA1 = "SUM(S:T!A2)"; s.Cell("A3").FormulaA1 = "SUM(Lager[Menge])"; b.SaveAs(_l.At("a.xlsx")); }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.write", "value=2", "cell=A2"), S("excel.read", "range=H1:H2"), S("excel.deleteSheet", "sheet=X"), S("excel.write", "value=5", "cell=A3"), S("excel.read", "range=H1:H2"), S("excel.save"), S("excel.read", "range=H1").To("ExcelData", "H")); Assert.Equal([7d, 1d], Column()); Assert.Equal(7d, _l.Vars["H"]);
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.deleteSheet", "sheet=S"), S("excel.write", "value=5", "cell=A2"), S("excel.read", "range=A1"), S("excel.addSheet", "name=Y"), S("excel.write", "value=6", "cell=A2"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1").To("ExcelData", "H")); Assert.Equal((5d, 5d), (_l.Vars["ExcelData"], _l.Vars["H"]));
    }
    [Theory] [InlineData("excel.deleteCells", "range=C1:E8", 1, "A1:B6 1")] [InlineData("excel.deleteCells", "range=A1:A8", 3, "A1:B6 2")] [InlineData("excel.deleteColumn", "column=C", 3, "A1:B6 ")] [InlineData("excel.deleteColumn", "column=B", 1, "A1:B6 1")] [InlineData("excel.insertColumn", "column=B", 3, "A1:D6 4")] [InlineData("excel.insertColumn", "column=B", 1, "A1:D6 1")]
    [InlineData("excel.insertColumn", "column=A", 2, "B1:D6 2")] [InlineData("excel.deleteCells", "range=A5:C9", 2, "A1:C4 2", "shift=up")] [InlineData("excel.deleteCells", "range=A2:B3", 3, "A1:C6 3", "shift=up")] [InlineData("excel.insertRow", "row=3", 2, "A1:C7 2")]
    public async Task Excel_a_filter_moves_along(string action, string at, int column, string want, string shift = "shift=left")
    {
        using (var b = new XLWorkbook()) { b.AddWorksheet("S").Cell("A1").InsertData(Enumerable.Range(1, 9).Select(i => new object[] { i, i, i, i })); b.SaveAs(_l.At("a.xlsx")); }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.filter", "range=A1:C6", "op=gt", "value=3", "column=" + column), action == "excel.deleteCells" ? S(action, at, shift) : S(action, at), S("excel.save"), S("excel.open", "file=a.xlsx"), S("excel.save"));
        using var n = new XLWorkbook(_l.At("a.xlsx")); var f = n.Worksheet(1).AutoFilter; Assert.Equal(want, f.Range.RangeAddress + " " + string.Join(",", Enumerable.Range(1, 9).Where(i => f.Column(i).FilterType != XLFilterType.None)));
    }
    [Theory] [InlineData("Menge", "A")] [InlineData("Summe", "C")] public async Task Excel_formulas_over_table_columns_show_when_an_outer_one_is_deleted(string name, string column)
    {
        TableBook(("T!A1", "SUM(Lager[[Menge]:[Summe]])"), ("S!H1", "SUM(Lager[[Menge]:[Preis]])")); var preis = name == "Menge" ? "#REF!" : (object)33d;
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.deleteColumn", "column=" + column), S("excel.read", "range=G1"), S("excel.setSheet", "sheet=T"), S("excel.read", "range=A1").To("ExcelData", "T"), S("excel.formula", "range=A1")); Assert.Equal((preis, "#REF!", "=SUM(#REF!)"), (_l.Vars["ExcelData"], _l.Vars["T"], _l["CellFormula"]));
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
    [Theory] [InlineData("A1:B3", "A2", "1,2,-,-|1,2,-,-|3,4,-,-|5,6,-,-")] [InlineData("A2:B3", "A1", "3,4,-,-|5,6,-,-|5,6,-,-|-,-,-,-")] [InlineData("A1:B3", "B1", "1,1,2,-|3,3,4,-|5,5,6,-|-,-,-,-")]
    public async Task Excel_cells_can_be_copied_over_themselves(string range, string target, string want)
    {
        Book(("A1", 1, null), ("B1", 2, null), ("A2", 3, null), ("B2", 4, null), ("A3", 5, null), ("B3", 6, null), ("F1", 7, null), ("F2", "=F1+1", 8d));
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.copy", "range=" + range, "target=" + target), S("excel.read", "range=A1:D4"), S("excel.copy", "range=F1:F2", "target=F2"), S("excel.formula", "range=F3"), S("excel.read", "range=F3").To("ExcelData", "F"));
        Assert.Equal(want, string.Join("|", ((Table)_l.Vars["ExcelData"]!).Rows.Select(r => string.Join(",", r.Select(v => Val.IsEmpty(v) ? "-" : Val.ToText(v)))))); Assert.Equal(("=F2+1", 8d), (_l["CellFormula"], _l.Vars["F"]));
    }
    [Theory] [InlineData("mode=new")] [InlineData("file=a.xlsx")] public async Task Excel_can_be_saved_again_after_the_last_file_was_moved(string open)
    {
        Book(("A1", 1, null), ("B1", "=A1*2", 2d));
        await _l.Ok(S("excel.open", open), S("excel.write", "value=5", "cell=A1"), S("excel.save", "file=R1.xlsx"), S("file.move", "source=R1.xlsx", "target=archiv"), S("excel.write", "value=6", "cell=A1"), S("excel.save", "file=R2.xlsx"), S("excel.open", "file=R2.xlsx"), S("excel.read", "range=A1"), S("excel.open", "file=archiv\\R1.xlsx"), S("excel.read", "range=A1").To("ExcelData", "Alt"));
        Assert.Equal((6d, 5d), (_l.Vars["ExcelData"], _l.Vars["Alt"]));
    }
    [Theory] [InlineData("v.xltx", "n.xlsx", "sheet.main+xml")] [InlineData("v.xlsm", "n.xlsx", "sheet.main+xml")] [InlineData("a.xlsx", "n.xlsm", "sheet.macroEnabled.main+xml")] public async Task Excel_files_are_what_their_extension_says(string from, string to, string kind)
    {
        Book(("A1", 1, null), ("B1", "=A1*2", 2d)); if (from != "a.xlsx") { using var b = new XLWorkbook(_l.At("a.xlsx")); b.SaveAs(_l.At(from)); }
        if (from.EndsWith('m')) { using var d = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(_l.At(from), true); d.WorkbookPart!.AddNewPart<DocumentFormat.OpenXml.Packaging.VbaProjectPart>().FeedData(new MemoryStream([1, 2])); }
        await _l.Ok(S("excel.open", "file=" + from), S("excel.write", "value=4", "cell=A1"), S("excel.save", "file=" + to), S("excel.write", "value=5", "cell=A1"), S("excel.save"), S("excel.save", "file=x.xlsx"), S("excel.close"), S("excel.open", "file=" + to), S("excel.read", "range=B1"));
        using var n = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(_l.At(to), false); Assert.EndsWith(kind, n.WorkbookPart!.ContentType); Assert.Null(n.WorkbookPart.VbaProjectPart); Assert.Equal(10d, _l.Vars["ExcelData"]);
        Assert.Empty(new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(n).Where(e => e.Part is DocumentFormat.OpenXml.Packaging.WorkbookPart));
    }
    [Fact] public async Task Excel_is_not_saved_under_a_foreign_extension()
    {
        Assert.Contains("CSV-Datei schreiben", await _l.Fails(S("excel.open", "mode=new"), S("excel.write", "value=1"), S("excel.save", "file=a.csv"))); Assert.False(File.Exists(_l.At("a.csv")));
    }
    [Fact] public async Task Excel_ranges_can_name_a_sheet()
    {
        using (var b = new XLWorkbook()) { b.AddWorksheet("S").Cell("A1").Value = "S"; var d = b.AddWorksheet("Alte Daten"); d.Cell("A1").Value = "D"; d.Cell("A2").Value = 3; d.Cell("A3").Value = 1; b.DefinedNames.Add("Ziel", "'Alte Daten'!$C$1"); b.SaveAs(_l.At("a.xlsx")); }
        await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range='Alte Daten'!A1").To("ExcelData", "D"), S("excel.write", "value=7", "cell=Alte Daten!B1"), S("excel.write", "value=8", "cell=Ziel"), S("excel.sort", "range='Alte Daten'!A1:A3"), S("excel.copy", "range='Alte Daten'!A1:A2", "target='Alte Daten'!D1"),
            S("excel.read", "range=A1:D3").To("ExcelData", "S"), S("excel.setSheet", "sheet=Alte Daten"), S("excel.read", "range=A1:D3"));
        Assert.Equal(("D", "[7,8,\"D\"]", "[1,\"\",\"\",1]"), (_l["D"], Val.ToJson(((Table)_l.Vars["ExcelData"]!).Rows[0][1..]), Val.ToJson(((Table)_l.Vars["ExcelData"]!).Rows[1]))); Assert.Single(((Table)_l.Vars["S"]!).Rows.SelectMany(r => r), v => !Val.IsEmpty(v));
        Assert.Contains("Alte Daten", await _l.Fails(S("excel.open", "file=a.xlsx"), S("excel.read", "range=Fehlt!A1")));
    }
    string Cells(string v = "ExcelData") => Val.ToJson(((Table)_l.Vars[v]!).Rows.ToList<object?>());
    [Fact] public async Task Excel_row_zero_is_an_error_and_ranges_may_be_reversed()
    {
        Book(("A1", 1, null), ("B1", 2, null), ("A2", 3, null), ("B2", 4, null));
        foreach (var r in new[] { "A0", "$A$0", "A0:B2", "A1:B0", "A1048577" }) Assert.Contains("kein gültiger Bereich", await _l.Fails(S("excel.open", "file=a.xlsx"), S("excel.write", "value=weg", "cell=" + r)));
        foreach (var r in new[] { "B2:A1", "A2:B1", "B1:A2" }) { await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.read", "range=" + r)); Assert.Equal("[[1,2],[3,4]]", Cells()); }
    }
    [Fact] public async Task Excel_takes_collected_rows_and_lists_of_lists()
    {
        await _l.Ok(S("var.set", "name=T", "value=%{^['a','b'],[1,'x'],[2,'y'],[3,'z']}%"), S("excel.open", "mode=new"), S("excel.write", "value=%[T[0], T[2]]%", "header=true"), S("excel.append", "value=%[T[1], T[2]]%"), S("excel.append", "value=%[[8,'l'],[9,'m']]%"), S("excel.write", "value=%[['p','q'],['r','s']]%", "cell=D1", "header=true"), S("excel.read", "range=A1:B7"), S("excel.read", "range=D1:E2").To("ExcelData", "L"));
        Assert.Equal("[[\"a\",\"b\"],[1,\"x\"],[3,\"z\"],[2,\"y\"],[3,\"z\"],[8,\"l\"],[9,\"m\"]]", Cells()); Assert.Equal("[[\"p\",\"q\"],[\"r\",\"s\"]]", Cells("L"));
    }
    [Theory] [InlineData(true)] [InlineData(false)] public async Task Excel_filters_tables_and_dates(bool table)
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); s.Cell("B1").Value = "Tag"; s.Cell("C1").Value = "Menge"; for (var i = 2; i < 6; i++) { s.Cell(i, 2).Value = new DateTime(2026, 1, i); s.Cell(i, 3).Value = i; }
            s.Range("C2:C5").Style.NumberFormat.Format = "0.00"; if (table) s.Range("B1:C5").CreateTable("Lager"); b.SaveAs(_l.At("a.xlsx"));
        }
        string Shown(string f) { using var b = new XLWorkbook(_l.At(f)); return string.Join(",", b.Worksheet(1).Rows(2, 5).Where(r => !r.IsHidden).Select(r => r.RowNumber())); }
        foreach (var (column, op, value, want) in new[] { (1, "gt", "2026-01-03", "4,5"), (1, "lt", "03.01.2026", "2"), (1, "eq", "2026-01-03", "3"), (1, "ne", "2026-01-03", "2,4,5"), (2, "gt", "3", "4,5"), (2, "eq", "3", "3"), (2, "ne", "3", "2,4,5") })
        {
            await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.filter", "column=" + column, "op=" + op, "value=" + value), S("excel.save", "file=f.xlsx"), S("excel.clearFilter"), S("excel.save", "file=g.xlsx")); Assert.Equal((column, op, want, "2,3,4,5"), (column, op, Shown("f.xlsx"), Shown("g.xlsx")));
        }
    }
    [Theory] [InlineData("a,b\r\n1,2\r\n", "3,4")] [InlineData("a\tb\r\n1\t2", "3\t4")] [InlineData("a;b\r\n1;2", "3;4")] [InlineData("", "3;4")] public async Task Csv_append_keeps_the_separator_of_the_file(string before, string want)
    {
        File.WriteAllText(_l.At("a.csv"), before); await _l.Ok(S("file.writeCsv", "table=%{^['a','b'],[3,4]}%", "file=a.csv", "mode=append")); Assert.Equal(want, File.ReadAllLines(_l.At("a.csv"))[^1].TrimStart((char)0xFEFF));
        await _l.Ok(S("file.writeCsv", "table=%{^['a','b'],[5,6]}%", "file=a.csv", "mode=append", "separator=pipe")); Assert.Equal("5|6", File.ReadAllLines(_l.At("a.csv"))[^1]);
    }
    [Theory] [InlineData("1,50;2,30\n3,10;4,20", "[[\"1,50\",\"2,30\"],[\"3,10\",\"4,20\"]]")] [InlineData("1,2,3\n4,5,6", "[[\"1\",\"2\",\"3\"],[\"4\",\"5\",\"6\"]]")] [InlineData("7,5\t8,5\t9", "[[\"7,5\",\"8,5\",\"9\"]]")]
    public async Task Csv_commas_in_numbers_do_not_separate(string csv, string want) { await _l.Ok(S("table.fromCsv", "csv=" + csv, "header=false").To("DataTable", "ExcelData")); Assert.Equal(want, Cells()); }
    [Fact] public async Task Csv_may_name_its_separator_in_the_first_line()
    {
        File.WriteAllText(_l.At("a.csv"), "sep=,\r\na;x,b\r\n1,2\r\n"); await _l.Ok(S("file.writeCsv", "table=%{^['a','b'],[3,4]}%", "file=a.csv", "mode=append"), S("file.readCsv", "file=a.csv").To("CSVTable", "ExcelData")); Assert.Equal("[[\"1\",\"2\"],[\"3\",\"4\"]]", Cells()); Assert.Equal(["a;x", "b"], ((Table)_l.Vars["ExcelData"]!).Columns);
    }
    [Fact] public async Task Text_in_big_endian_utf16_is_read() { File.WriteAllText(_l.At("a.txt"), "Grüße", Encoding.BigEndianUnicode); await _l.Ok(S("file.read", "file=a.txt")); Assert.Equal("Grüße", _l["FileContents"]); }
    [Fact] public async Task Listing_everything_includes_names_without_an_extension()
    {
        foreach (var f in new[] { "a.txt", "b.xls", "c.xlsx", "LIESMICH" }) File.WriteAllText(_l.At(f), ""); Directory.CreateDirectory(_l.At("Unter"));
        await _l.Ok(S("folder.files", "folder=.", "filter=*.*"), S("folder.folders", "folder=.", "filter=*.*"), S("folder.files", "folder=.", "filter=*.xls;a*").To("Files", "X")); Assert.Equal((4, 1, 2), (((List<object?>)_l.Vars["Files"]!).Count, ((List<object?>)_l.Vars["Folders"]!).Count, ((List<object?>)_l.Vars["X"]!).Count));
    }
    [Fact] public async Task Files_another_program_is_writing_can_be_read()
    {
        using var w = new FileStream(_l.At("a.csv"), FileMode.Create, FileAccess.Write, FileShare.Read); w.Write("a;b\r\n1;ä"u8); w.Flush();
        await _l.Ok(S("file.read", "file=a.csv"), S("file.read", "file=a.csv", "encoding=utf8").To("FileContents", "U"), S("file.readCsv", "file=a.csv").To("CSVTable", "ExcelData"), S("file.toBase64", "file=a.csv"), S("file.toBinary", "file=a.csv")); Assert.Equal(("a;b\r\n1;ä", "a;b\r\n1;ä", "[[\"1\",\"ä\"]]"), (_l["FileContents"], _l["U"], Cells()));
    }
    [Fact] public async Task A_failed_zip_keeps_the_old_archive_and_open_files_are_packed()
    {
        File.WriteAllText(_l.At("alt.txt"), "alt"); File.WriteAllText(_l.At("a.txt"), "a"); File.SetLastWriteTime(_l.At("a.txt"), new(2020, 5, 6, 7, 8, 10)); await _l.Ok(S("zip.create", "files=alt.txt", "archive=z.zip")); var old = File.ReadAllBytes(_l.At("z.zip"));
        using (new FileStream(_l.At("b.txt"), FileMode.Create, FileAccess.Write, FileShare.None)) await _l.Fails(S("zip.create", "files=a.txt\nb.txt", "archive=z.zip"));
        Assert.Equal(old, File.ReadAllBytes(_l.At("z.zip"))); Assert.Empty(Directory.GetFiles(_l.Dir, "*.tmp"));
        using (var w = new FileStream(_l.At("b.txt"), FileMode.Create, FileAccess.Write, FileShare.Read)) { w.Write("offen"u8); w.Flush(); await _l.Ok(S("zip.create", "files=a.txt\nb.txt", "archive=z.zip"), S("zip.extract", "archive=z.zip", "target=raus")); }
        Assert.Equal("offen", File.ReadAllText(_l.At("raus/b.txt"))); Assert.Equal(new(2020, 5, 6, 7, 8, 10), File.GetLastWriteTime(_l.At("raus/a.txt")));
    }
    [Fact] public async Task Folders_with_write_protected_files_can_be_moved()
    {
        Directory.CreateDirectory(_l.At("a/u")); File.WriteAllText(_l.At("a/u/x.txt"), "x"); File.WriteAllText(_l.At("a/z.txt"), "z"); File.SetAttributes(_l.At("a/u/x.txt"), FileAttributes.ReadOnly);
        await _l.Ok(S("folder.move", "source=a", "target=b")); var x = _l.At("b/a/u/x.txt"); Assert.False(Directory.Exists(_l.At("a"))); Assert.True(File.GetAttributes(x).HasFlag(FileAttributes.ReadOnly)); File.SetAttributes(x, FileAttributes.Normal); Assert.Equal("x", File.ReadAllText(x));
    }
    [Fact] public async Task A_failed_xml_file_keeps_the_old_one()
    {
        File.WriteAllText(_l.At("x.xml"), "<r><a>1</a></r>"); File.WriteAllText(_l.At("t.txt"), "a" + (char)1); Step[] s = [S("file.read", "file=t.txt"), S("xml.read", "file=x.xml"), S("xml.setValue", "xml=%XmlDocument%", "xpath=/r/a", "value=%FileContents%"), S("xml.write", "xml=%XmlDocument%", "file=x.xml")];
        await _l.Fails(s); Assert.Equal("<r><a>1</a></r>", File.ReadAllText(_l.At("x.xml"))); File.WriteAllText(_l.At("t.txt"), "ä"); await _l.Ok(s); Assert.Contains("<a>ä</a>", File.ReadAllText(_l.At("x.xml")));
    }
    [Theory] [InlineData("Angebot Fa.Huber", "Angebot Fa.Huber.pdf")] [InlineData("neu.txt", "neu.txt")] [InlineData("neu.TXT", "neu.TXT")] [InlineData("neu", "neu.pdf")] public async Task Renaming_keeps_the_extension_after_a_name_with_a_dot(string name, string want)
    {
        File.WriteAllText(_l.At("a.pdf"), ""); await _l.Ok(S("file.rename", "files=a.pdf", "text=" + name)); Assert.Equal(want, Path.GetFileName(Directory.GetFiles(_l.Dir).Single()));
    }
    [Fact] public async Task Missing_folders_and_broken_archives_are_explained()
    {
        File.WriteAllText(_l.At("a.zip"), "kein Archiv"); Assert.Contains("Ordner nicht gefunden", await _l.Fails(S("file.copy", "source=weg\\*.pdf", "target=z"))); Assert.Contains("Ordner nicht gefunden", await _l.Fails(S("zip.create", "files=weg\\*.pdf", "archive=z.zip"))); Assert.Contains("ZIP-Archiv", await _l.Fails(S("zip.extract", "archive=a.zip", "target=z")));
        await _l.Ok(S("file.pathPart", "path=\"C:\\x\\a.txt\"")); Assert.Equal(("C:\\x", "a", ".txt"), (_l["Directory"], _l["FileNameNoExtension"], _l["FileExtension"]));
    }
    [Fact] public async Task Folders_that_exist_and_write_protected_workbooks_are_explained()
    {
        Directory.CreateDirectory(_l.At("a")); Directory.CreateDirectory(_l.At("b")); Assert.Contains("Gibt es schon", await _l.Fails(S("folder.rename", "folder=a", "name=b"))); await _l.Ok(S("folder.rename", "folder=a", "name=A")); Assert.Contains("A", Directory.GetDirectories(_l.Dir).Select(Path.GetFileName));
        Book(("A1", 1, null)); File.SetAttributes(_l.At("a.xlsx"), FileAttributes.ReadOnly); try { Assert.Contains("schreibgeschützt", await _l.Fails(S("excel.open", "file=a.xlsx"), S("excel.save"))); } finally { File.SetAttributes(_l.At("a.xlsx"), FileAttributes.Normal); }
    }
    [Fact] public async Task Excel_filters_numbers_and_dates_that_are_text()
    {
        using (var b = new XLWorkbook())
        {
            var s = b.AddWorksheet("S"); object[][] rows = [["P", "Tag"], [9.5, new DateTime(2027, 1, 1)], ["9,50", "01.01.2027"], ["12,00", "15.02.2027"], [20, new DateTime(2027, 3, 1)], ["abc", "x"], ["1.234,56", "31.12.2026"], ["00123", "2026-12-30"]];
            for (var y = 0; y < rows.Length; y++) for (var x = 0; x < 2; x++) s.Cell(y + 1, x + 1).Value = XLCellValue.FromObject(rows[y][x]); b.SaveAs(_l.At("a.xlsx"));
        }
        string Shown() { using var b = new XLWorkbook(_l.At("f.xlsx")); return string.Join(",", b.Worksheet(1).Rows(2, 8).Where(r => !r.IsHidden).Select(r => r.RowNumber())); }
        foreach (var table in new[] { false, true })
        {
            if (table) { using var b = new XLWorkbook(_l.At("a.xlsx")); b.Worksheet(1).Range("A1:B8").CreateTable("Lager"); b.Save(); }
            foreach (var (column, op, value, want) in new[] { (1, "gt", "9,50", "4,5,7,8"), (1, "lt", "12", "2,3"), (1, "eq", "9,50", "2,3"), (1, "ne", "9,50", "4,5,6,7,8"), (1, "eq", "%9.5%", "2,3"), (1, "eq", "123", ""), (1, "gt", "9999,5", ""), (2, "eq", "01.01.2027", "2,3"), (2, "gt", "01.01.2027", "4,5"), (2, "lt", "2027-01-01", "7,8"), (2, "ne", "01.01.2027", "4,5,6,7,8") })
            {
                await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.filter", "column=" + column, "op=eq", "value=12,00"), S("excel.filter", "column=" + column, "op=" + op, "value=" + value), S("excel.save", "file=f.xlsx")); Assert.Equal((table, column, op, value, want), (table, column, op, value, Shown()));
            }
        }
    }
    [Fact] public async Task Excel_formats_whole_columns_and_rows_without_filling_them()
    {
        Book(("B1", 1, null), ("B2", 5.5, null), ("C2", "x", null)); using (var b = new XLWorkbook(_l.At("a.xlsx"))) { b.Worksheet(1).Cell("B2").Style.Font.Bold = true; b.Worksheet(1).Row(4).Style.Fill.BackgroundColor = XLColor.Red; b.Save(); }
        async Task<string> Look(string cells, params Step[] s)
        {
            await _l.Ok([S("excel.open", "file=a.xlsx"), .. s, S("excel.save", "file=f.xlsx"), S("excel.close")]); Assert.InRange(new FileInfo(_l.At("f.xlsx")).Length, 1, 20_000);
            using var b = new XLWorkbook(_l.At("f.xlsx")); return string.Join(" ", cells.Split(' ').Select(c => b.Worksheet(1).Cell(c).Style is var y ? c + "=" + y.NumberFormat.Format + (y.Font.Bold ? "b" : "") + (y.Fill.BackgroundColor == XLColor.Red ? "r" : "") : ""));
        }
        var col = S("excel.format", "range=B:B", "number=0.00"); var row = S("excel.format", "range=4:4", "bold=true");
        Assert.Equal("A9= B1=0.00 B2=0.00b B4=0.00r B9999=0.00 C4=r", await Look("A9 B1 B2 B4 B9999 C4", col));
        Assert.Equal("B3=0.00 B4=0.00br C4=br XFD4=br", await Look("B3 B4 C4 XFD4", col, row)); Assert.Equal("B3=0.00 B4=0.00br C4=br", await Look("B3 B4 C4", row, col));
        Assert.Equal("B1= B2= B9= C4=r", await Look("B1 B2 B9 C4", col, S("excel.clear", "range=B:B", "what=formats"))); Assert.Equal("B9= B10=0.00", (await Look("B9 B10", col, S("excel.clear", "range=B7:B9", "what=all"))).Replace("General", "")); Assert.Equal("B4= C4=", await Look("B4 C4", S("excel.clear", "range=4:4", "what=formats")));
        Assert.Equal("E2=0.00b E9=0.00", await Look("E2 E9", col, S("excel.copy", "range=B:B", "target=E1"))); Assert.Equal("E9=0.00 E10=", await Look("E9 E10", col, S("excel.copy", "range=B1:B9", "target=E1"))); Assert.Equal("B9= C2=0.00b C9=0.00", await Look("B9 C2 C9", col, S("excel.copy", "range=A:B", "target=B1")));
    }
    [Fact] public async Task Excel_resizes_all_rows_without_filling_the_sheet()
    {
        Book(("B1", 1, null), ("B2", "a\nb\nc", null)); await _l.Ok(S("excel.open", "file=a.xlsx"), S("excel.resize", "range=B:B", "what=rows", "size=33"), S("excel.save", "file=f.xlsx"), S("excel.resize", "range=B:B", "what=rows"), S("excel.save", "file=g.xlsx"));
        foreach (var n in new[] { "f.xlsx", "g.xlsx" }) Assert.InRange(new FileInfo(_l.At(n)).Length, 1, 20_000);
        using var f = new XLWorkbook(_l.At("f.xlsx")); Assert.Equal([33d, 33, 33], new[] { 1, 2, 5000 }.Select(y => f.Worksheet(1).Row(y).Height)); using var g = new XLWorkbook(_l.At("g.xlsx")); Assert.InRange(g.Worksheet(1).Row(1).Height, 10, 25);
    }
    [Theory] [InlineData("abc.")] [InlineData("abc. ")] [InlineData("a.\\b")] [InlineData("a/b..")] public async Task A_folder_name_with_a_dot_at_the_end_is_refused(string name)
    {
        Assert.Contains("Punkt am Ende", await _l.Fails(S("folder.create", "folder=" + _l.Dir, "name=" + name))); Assert.Empty(Directory.GetDirectories(_l.Dir));
    }
    [Fact] public async Task A_folder_name_may_still_lead_over_dots() { await _l.Ok(S("folder.create", "folder=" + _l.Dir, "name=.\\a\\..\\b.c")); Assert.True(Directory.Exists(_l.At("b.c"))); }
    [Theory] [InlineData("folder.move")] [InlineData("folder.copy")] public async Task A_folder_is_not_moved_or_copied_into_itself_over_a_link(string action)
    {
        Directory.CreateDirectory(_l.At("h\\nur\\x\\y")); void Link(string at, string to) { using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{_l.At(at)}\" \"{_l.At(to)}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!; p.WaitForExit(); Assert.Equal(0, p.ExitCode); }
        Link("oben", "h"); Link("innen", "h\\nur\\x");
        try
        {
            foreach (var t in new[] { "oben", "innen", "innen\\neu", "oben\\nur\\x\\z" }) { Assert.Contains("in sich selbst", await _l.Fails(S(action, "source=h\\nur", "target=" + t, "exists=overwrite"))); Assert.Equal(2, Directory.GetDirectories(_l.At("h\\nur"), "*", SearchOption.AllDirectories).Length); }
            await _l.Ok(S(action, "source=h\\nur", "target=oben", "exists=skip")); Assert.True(Directory.Exists(_l.At("h\\nur\\x\\y")));
            Directory.CreateDirectory(_l.At("frei")); await _l.Ok(S(action, "source=h\\nur", "target=frei\\neu", "exists=overwrite")); Assert.True(Directory.Exists(_l.At("frei\\neu\\nur\\x\\y")));
        }
        finally { foreach (var l in new[] { "oben", "innen" }) if (Directory.Exists(_l.At(l))) Directory.Delete(_l.At(l)); }
    }
    [Theory] [InlineData("file.move")] [InlineData("file.copy")] public async Task A_file_stays_when_its_target_is_itself_over_a_link(string action)
    {
        Directory.CreateDirectory(_l.At("h")); File.WriteAllText(_l.At("h\\a.txt"), "x"); using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{_l.At("l")}\" \"{_l.At("h")}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!) p.WaitForExit();
        try { await _l.Ok(S(action, "source=h\\a.txt", "target=l", "exists=overwrite")); Assert.Equal("x", File.ReadAllText(_l.At("h\\a.txt"))); } finally { Directory.Delete(_l.At("l")); }
    }
    // ---- values that start with =
    [Fact] public async Task Excel_writes_data_that_is_no_formula_as_text()
    {
        await _l.Ok(S("json.parse", "json=[{\"A\":\"=== Summe ===\",\"B\":\"=1+1\"},{\"A\":\"=(\",\"B\":\"=\"}]").To("JsonObject", "J"), S("excel.open", "mode=new"), S("excel.write", "value=%J%", "header=true"), S("excel.append", "value=%['=== x', 2]%"), S("excel.write", "value=%['=*a']%", "cell=D1"), S("excel.read", "range=A2:B4"), S("excel.read", "range=D1").To("ExcelData", "D"), S("excel.find", "find=Summe", "replace=true", "with=Ende"), S("excel.read", "range=A2").To("ExcelData", "E"));
        Assert.Equal(("[[\"=== Summe ===\",2],[\"=(\",\"=\"],[\"=== x\",2]]", "=*a", "=== Ende ==="), (Cells(), _l["D"], _l["E"]));
        var w = _l.Events.Where(e => e.Kind == RunEventKind.Log && e.Level == "warn").Select(e => e.Text!).ToList(); Assert.Equal(4, w.Count); Assert.Contains("2 Werte", w[0]); Assert.Contains("„=== Summe ===“ in A2", w[0]); Assert.Contains("1 Wert ", w[1]);
        foreach (var s in new[] { S("excel.write", "value==== x"), S("excel.append", "value==== x"), S("excel.find", "find=a", "whole=true", "replace=true", "with==== x") }) Assert.Contains("keine gültige Formel", await _l.Fails(S("excel.open", "mode=new"), S("excel.write", "value=a", "cell=B5"), s));
    }
    [Fact] public async Task Excel_keeps_an_equals_sign_as_text_when_asked()
    {
        await _l.Ok(S("excel.open", "mode=new"), S("excel.write", "value=%{^['=K','B'],['=1+1','=x']}%", "header=true", "asText=true", "numbers=true"), S("excel.append", "value=%['=2+2', 3]%", "asText=true"), S("excel.write", "value==SUM(B3:B3)", "cell=C1", "asText=true"), S("excel.find", "find=x", "replace=true", "with=5", "asText=true"), S("excel.save", "file=a.xlsx"), S("excel.open", "file=a.xlsx"), S("excel.read", "range=A1:C3"));
        Assert.Equal("[[\"=K\",\"B\",\"=SUM(B3:B3)\"],[\"=1+1\",\"=5\",\"\"],[\"=2+2\",3,\"\"]]", Cells()); Assert.DoesNotContain(_l.Events, e => e.Kind == RunEventKind.Log && e.Level == "warn");
    }
}
