using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Bugs in files, folders, ZIP archives and Excel workbooks that were found and fixed.</summary>
public sealed class DateiFixTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    string J(string v) => Val.ToJson(_l.Vars[v]);
    [Fact] public async Task Excel_replace_keeps_dates()
    {
        using (var b = new ClosedXML.Excel.XLWorkbook())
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
}
