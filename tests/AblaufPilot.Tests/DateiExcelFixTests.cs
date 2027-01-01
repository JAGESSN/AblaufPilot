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
}
