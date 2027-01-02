using System.ComponentModel;
using System.Diagnostics;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Scripts, programs, recycle bin and workstation. Nothing here changes the PC, ends foreign programs or puts anything into the recycle bin.</summary>
public sealed class SystemNachTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    [Theory] [InlineData(" ")] [InlineData(".exe")] [InlineData(" .EXE ")]
    public async Task An_empty_process_name_means_no_process(string name)
    {
        // Only asks. Ending processes with such a name would hit all programs of the user.
        foreach (var s in new[] { S("system.ifProcess", "process=" + name), S("system.waitProcess", "process=" + name, "timeout=1") }) Assert.Contains("Prozessname", await _l.Fails(s));
    }
    [Theory] [InlineData(" notepad.EXE ", "notepad")] [InlineData("a.exe.exe", "a.exe")] [InlineData("42", "42")]
    public void A_process_name_is_cut_to_what_Windows_lists(string given, string name) => Assert.Equal(name, SystemActions.ProcessName(given));
    [Theory] [InlineData("")] [InlineData(" ")] [InlineData(".exe")] [InlineData(" \t.EXE ")]
    public void Nothing_left_of_a_process_name_is_an_error(string given) => Assert.Throws<FlowException>(() => SystemActions.ProcessName(given));
    [Fact] public async Task A_path_too_long_for_the_recycle_bin_is_not_deleted()
    {
        var deep = _l.At("tief"); while (deep.Length < 262) deep = Path.Combine(deep, new string('d', 40));
        Directory.CreateDirectory(deep); var f = Path.Combine(deep, "lang.txt"); File.WriteAllText(f, "x");
        foreach (var s in new[] { S("file.delete", "files=" + f), S("folder.delete", "folder=tief") }) { var e = await _l.Fails(s); Assert.Contains("zu lang", e); Assert.Contains("Endgültig", e); Assert.True(File.Exists(f)); }
    }
    [Fact] public void What_does_not_fit_into_the_recycle_bin_is_known()
    {
        var bin = @"C:\$Recycle.Bin\S-1-5-21-1111111111-2222222222-3333333333-1001\$R123456"; string At(int n) => @"C:\t\" + new string('x', n - 5);
        string? File(int length, long size = 1, long room = 100) => FileActions.TooMuch(At(length), [(At(length), size)], bin, room);
        Assert.Null(File(259)); Assert.Contains("zu lang", File(260)); Assert.Contains("größer", File(20, 100)); Assert.Null(File(20, 99));
        // A short folder gets a longer path in the recycle bin, and everything in it counts.
        (string, long?)[] deep = [(@"C:\t\" + new string('d', 200), 1), (@"C:\t", null)]; Assert.Contains("zu lang", FileActions.TooMuch(@"C:\t", deep, bin, 100)); Assert.Null(FileActions.TooMuch(@"C:\t", deep, @"C:\b", 100));
        Assert.Contains("zu lang", FileActions.TooMuch(@"C:\t", [(At(250), null)], @"C:\b", 100)); Assert.Contains("größer", FileActions.TooMuch(@"C:\t", [(@"C:\t\a", 60), (@"C:\t\b", 60)], @"C:\b", 100));
    }
    [Fact] public void The_settings_of_the_recycle_bin_count()
    {
        const long MB = 1024 * 1024;
        Assert.Equal((true, 7 * MB), FileActions.Bin(1000 * MB, 0, 7, null, null)); Assert.Equal((true, 50 * MB), FileActions.Bin(1000 * MB, null, null, null, null));
        Assert.False(FileActions.Bin(1000 * MB, 1, 7, null, null).On); Assert.False(FileActions.Bin(1000 * MB, 0, 7, 1, null).On);
        Assert.Equal((true, 20 * MB), FileActions.Bin(1000 * MB, 0, 70, 0, 2)); Assert.Equal((true, 7 * MB), FileActions.Bin(1000 * MB, 0, 7, 0, 90)); Assert.Equal((true, 0xFFFFFFFF * MB), FileActions.Bin(1000 * MB, 0, -1, null, null));
    }
    [Fact] public void A_normal_file_fits_into_the_recycle_bin() { File.WriteAllText(_l.At("a.txt"), "x"); Assert.Null(FileActions.NoBin(_l.At("a.txt"))); Assert.Null(FileActions.NoBin(_l.Dir + "\\")); }
    [Fact] public void A_file_larger_than_the_recycle_bin_is_recognised()
    {
        // Takes no room on the disk, and is only looked at.
        var f = _l.At("gross.bin"); File.WriteAllText(f, ""); using (var p = Process.Start(new ProcessStartInfo("fsutil.exe", ["sparse", "setflag", f]) { CreateNoWindow = true })!) { p.WaitForExit(); Assert.Equal(0, p.ExitCode); }
        using (var s = File.OpenWrite(f)) s.SetLength(8L << 40);
        Assert.Contains("größer", FileActions.NoBin(f)); Assert.Contains("größer", FileActions.NoBin(_l.Dir));
    }
    Task<string> PowerShell(string code) => _l.Ok(S("script.powershell", "code=" + code)).ContinueWith(t => { t.GetAwaiter().GetResult(); return _l["ScriptOutput"]; });
    [Fact] public async Task An_earlier_program_does_not_decide_about_a_PowerShell_script()
    {
        foreach (var first in new[] { "'abc' | findstr.exe zzz", "cmd /c exit 1", "$a = where.exe gibtsnicht 2>$null" }) { Assert.Equal("fertig", await PowerShell(first + "\n'fertig'")); Assert.Equal("0", _l["ExitCode"]); }
        // What the script says itself, or its last program, still counts.
        foreach (var (code, exit) in new[] { ("cmd /c exit 3", 3), ("'a'\nif ($true) { cmd /c exit 4 }", 4), ("cmd /c exit 3\n'a'\nexit 5", 5), ("function f { cmd /c exit 6 }\nf", 6), ("throw 'x'", 1) }) Assert.Contains("Code " + exit, await _l.Fails(S("script.powershell", "code=" + code)));
    }
    [Fact] public async Task Programs_in_scripts_keep_their_umlauts()
    {
        _ = Lab.Reg; byte[] raw = [(byte)'f', 0x81, (byte)'r', (byte)' ', .. "ü😀"u8]; File.WriteAllBytes(_l.At("alt.txt"), raw);
        var want = $"f{System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.InstalledUICulture.TextInfo.OEMCodePage).GetString([0x81])}r ü😀";
        Assert.Equal(want, await PowerShell("cmd /c type alt.txt")); Assert.Equal(want + "|ä", await PowerShell("$a = cmd /c type alt.txt; \"$a|ä\"")); Assert.Equal(want, await PowerShell("function Lies { cmd /c type alt.txt }\n$a = Lies; $a"));
    }
}
