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
