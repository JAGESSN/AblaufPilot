using System.IO.Compression;
using System.Text;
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
}
