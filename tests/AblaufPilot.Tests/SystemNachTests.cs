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
    [Fact] public async Task The_DOS_command_timeout_waits()
    {
        var t = Stopwatch.StartNew(); await _l.Ok(S("script.cmd", "code=>neu.cmd echo timeout /t 9\nif 1==1 (%%SystemRoot%%\\System32\\timeout.exe /t 2 >nul)\necho weiter"));
        Assert.Equal(("weiter", ""), (_l["ScriptOutput"], _l["ScriptError"])); Assert.InRange(t.Elapsed.TotalSeconds, 1, 20); Assert.Equal("timeout /t 9", File.ReadAllText(_l.At("neu.cmd")).Trim());
        t.Restart(); await _l.Ok(S("cmd.open", "window=hidden"), S("cmd.write", "session=%CmdSession%", "command=%%SystemRoot%%\\System32\\timeout.exe /t 2 >nul"), S("cmd.write", "session=%CmdSession%", "command=echo weiter"), S("cmd.wait", "session=%CmdSession%", "text=weiter")); Assert.InRange(t.Elapsed.TotalSeconds, 1, 20);
    }
    [Fact] public async Task No_waiting_time_is_no_error() { await _l.Ok(S("script.cmd", "code=timeout /t 0")); Assert.Equal("0", _l["ExitCode"]); }
    [Theory] [InlineData("timeout /t 2", "W2")] [InlineData("@TIMEOUT.EXE 5 /nobreak>nul", "@W5>nul")] [InlineData("a&timeout 5&b", "a&W5&b")] [InlineData("\"C:\\x y\\timeout.exe\" /nobreak /t 1", "W1")] [InlineData("timeout /t %n% >nul\r\nb", "W%n% >nul\r\nb")]
    [InlineData("if exist a.txt (timeout /t 3) else timeout /t 4", "if exist a.txt (W3) else W4")] [InlineData("if \"%a%\"==\"x y\" timeout 5", "if \"%a%\"==\"x y\" W5")] [InlineData("for %%i in (1 2) do timeout /t %%i", "for %%i in (1 2) do W%%i")]
    [InlineData("timeout 5 curl x", null)] [InlineData("set timeout=5", null)] [InlineData("echo timeout /t 2", null)] [InlineData("if 1==1 echo timeout /t 2", null)] [InlineData("echo \"a & timeout /t 2\"", null)] [InlineData("echo a ^& timeout /t 2", null)] [InlineData("curl --timeout 5", null)] [InlineData("timeout /t -1", null)]
    public void Only_the_command_timeout_is_replaced(string code, string? want)
    {
        const string P = @"%SystemRoot%\System32\ping.exe -n ";
        Assert.Equal(want ?? code, System.Text.RegularExpressions.Regex.Replace(ScriptActions.LetWait(code), @"\(" + System.Text.RegularExpressions.Regex.Escape(P) + @"2 127\.0\.0\.1&" + System.Text.RegularExpressions.Regex.Escape(P) + @"(\S+) 127\.0\.0\.1\)>nul", "W$1"));
    }
    [Theory] [InlineData("PATH", "C:\\u", "C:\\w;C:\\w32;", "C:\\w;C:\\w32;C:\\u")] [InlineData("Path", null, "C:\\w", "C:\\w")] [InlineData("Path", "C:\\u", null, "C:\\u")] [InlineData("TEMP", "u", "m", "u")] [InlineData("TEMP", null, "m", "m")] [InlineData("X", null, null, null)]
    public void A_running_program_sees_a_variable_as_a_new_one_would(string name, string? user, string? pc, string? want) => Assert.Equal(want, SystemActions.Seen(name, user, pc));
    [Fact] public async Task A_refusal_of_Windows_is_passed_on()
    {
        // Stands for shutdown.exe, which is never started here. Reg knows the old code pages.
        _ = Lab.Reg;
        var e = await Assert.ThrowsAsync<FlowException>(() => SystemActions.Tool(default, "cmd.exe", "/d", "/c", "echo nein>&2& exit 5")); Assert.Contains("nein", e.Message);
        Assert.NotEmpty((await Assert.ThrowsAsync<FlowException>(() => SystemActions.Tool(default, "cmd.exe", "/d", "/c", "exit 5"))).Message);
        await SystemActions.Tool(default, "cmd.exe", "/d", "/c", "echo warnung>&2");
    }
    [Fact] public async Task A_refusal_without_an_error_code_is_passed_on()
    {
        // "shutdown /h" writes that hibernation is off and still ends with 0. It is never started here.
        _ = Lab.Reg; Assert.Contains("nicht aktiviert", await Text("echo Der Ruhezustand ist nicht aktiviert.(126)>&2")); Assert.Contains("nicht aktiviert", await Text("echo Der Ruhezustand ist nicht aktiviert.(126)"));
        await SystemActions.Tool(default, true, "cmd.exe", "/d", "/c", "exit 0");
        static async Task<string> Text(string cmd) => (await Assert.ThrowsAsync<FlowException>(() => SystemActions.Tool(default, true, "cmd.exe", "/d", "/c", cmd))).Message;
    }
    [Fact] public async Task A_very_long_time_limit_is_fine() { await _l.Ok(S("script.cmd", "code=echo a", "timeout=1e12")); Assert.Equal("a", _l["ScriptOutput"]); }
    [Fact] public async Task A_wrong_Python_program_is_explained()
    {
        foreach (var p in new[] { _l.At("fehlt.exe"), _l.Dir }) { var e = await _l.Fails(S("script.python", "code=1", "python=" + p)); Assert.Contains(p, e); Assert.Contains("lässt sich nicht starten", e); Assert.DoesNotContain("An error", e); }
    }
    [Fact] public async Task A_start_that_Windows_holds_up_can_be_stopped()
    {
        var old = SystemActions.Launch; using var end = new ManualResetEventSlim();
        SystemActions.Launch = _ => { end.Wait(5000); return null; };
        try
        {
            File.WriteAllText(_l.At("a.txt"), "x");
            foreach (var s in new[] { S("system.run", "app=a.txt"), S("workstation.print", "file=a.txt") })
            {
                using var quick = new CancellationTokenSource(500); var t = Stopwatch.StartNew(); var r = await _l.Try(F(s), ct: quick.Token); Assert.True(r.Cancelled, r.Error); Assert.InRange(t.ElapsedMilliseconds, 0, 3000);
            }
        }
        finally { end.Set(); SystemActions.Launch = old; }
    }
    [Fact] public async Task Messages_about_programs_and_variables_are_understandable()
    {
        async Task Says(string part, Step s) { var e = await _l.Fails(s); Assert.Contains(part, e);
            // What Windows itself says comes in the language of Windows.
            Assert.DoesNotMatch("(?i)an error|cannot|could not|parameter|illegal|specified", e.Replace(new Win32Exception(2).Message, "")); }
        await Says("nicht starten", S("system.run", "app=.\\fehlt.exe")); await Says("Programm", S("system.run", "app= "));
        await Says("Name", S("system.setEnv", "name=a=b", "value=x", "scope=process")); await Says("Name", S("system.deleteEnv", "name=a=b", "scope=process"));
        await Says("0.0.0.0", S("system.ping", "host=0.0.0.0"));
    }
    [Fact] public async Task A_picture_that_cannot_be_saved_is_explained()
    {
        using var b = new System.Drawing.Bitmap(2, 2); string Says(string p) => Runner.Describe(Assert.ThrowsAny<Exception>(() => SystemActions.SaveImage(b, p)));
        Assert.Contains("Ordner", Says(_l.Dir)); Assert.Contains("erlaubt", Says(_l.At("a?.png"))); File.WriteAllText(_l.At("zu.png"), "x"); File.SetAttributes(_l.At("zu.png"), FileAttributes.ReadOnly);
        try { Assert.Contains("schreibgeschützt", Says(_l.At("zu.png"))); } finally { File.SetAttributes(_l.At("zu.png"), FileAttributes.Normal); }
        SystemActions.SaveImage(b, _l.At("neu\\a.png")); Assert.True(File.Exists(_l.At("neu\\a.png"))); await Task.CompletedTask;
    }
    [Fact] public void Only_a_denied_access_to_a_service_speaks_of_administrators()
    {
        string Says(int code) => SystemActions.Refused("Druck", new InvalidOperationException("Cannot", new Win32Exception(code)));
        Assert.Contains("Administrator", Says(5)); Assert.DoesNotContain("Administrator", Says(1058)); Assert.DoesNotContain("Cannot", Says(1058)); Assert.EndsWith(".", Says(1058)); Assert.DoesNotContain("..", Says(1058)); Assert.Matches(@"[^.]\. Dafür", Says(5));
    }
    [Fact] public async Task A_hidden_session_that_has_ended_says_so()
    {
        var open = S("cmd.open", "window=hidden"); Step Write(string t) => S("cmd.write", "session=%CmdSession%", "command=" + t); Step Wait(string t) => S("cmd.wait", "session=%CmdSession%", "text=" + t, "timeout=20"); var close = S("cmd.close", "session=%CmdSession%");
        Assert.Contains("beendet", await _l.Fails(open, close, Write("echo a"))); Assert.Contains("beendet", await _l.Fails(open, close, Wait("a")));
        var t = Stopwatch.StartNew(); Assert.Contains("beendet", await _l.Fails(open, Write("exit"), Wait("kommt nie"))); Assert.InRange(t.Elapsed.TotalSeconds, 0, 10);
        await _l.Ok(open, Write("echo letztes& exit"), Wait("letztes")); await _l.Ok(open, close, S("flow.log", "text=%CmdSession.Running%"));
    }
    [Fact] public async Task Without_a_printer_there_is_no_name()
    {
        var old = Native.DefaultPrinter;
        try { Native.DefaultPrinter = () => ""; await _l.Ok(S("workstation.getPrinter")); Assert.Equal("", _l["PrinterName"]); Native.DefaultPrinter = () => "Mein Drucker"; await _l.Ok(S("workstation.getPrinter")); Assert.Equal("Mein Drucker", _l["PrinterName"]); }
        finally { Native.DefaultPrinter = old; }
        Assert.Contains("kein Drucker installiert", SystemActions.NoPrinter("x", [])); Assert.Contains("A, B", SystemActions.NoPrinter("x", ["A", "B"]));
    }
    [Fact] public void The_default_printer_is_the_one_of_Windows() { var p = new System.Drawing.Printing.PrinterSettings(); if (p.IsValid) Assert.Equal(p.PrinterName, Native.DefaultPrinter()); }
    [Fact] public async Task Ping_tells_an_unknown_name_from_a_missing_way()
    {
        await _l.Ok(S("system.ping", "host= 127.0.0.1 ")); Assert.Equal("Success", _l["PingResult"]);
        Assert.Equal("UnknownHost", SystemActions.PingProblem(new("x", new System.Net.Sockets.SocketException(11001)))); Assert.Equal("DestinationNetworkUnreachable", SystemActions.PingProblem(new("x", new Win32Exception(1231))));
    }
    [Theory] [InlineData("a.jpg", 0xFF, 0xD8)] [InlineData("a.JPEG", 0xFF, 0xD8)] [InlineData("a.bmp", 0x42, 0x4D)] [InlineData("a.gif", 0x47, 0x49)] [InlineData("a.tif", 0x49, 0x49)] [InlineData("a.png", 0x89, 0x50)] [InlineData("a", 0x89, 0x50)]
    public void A_picture_is_what_its_name_says(string name, int a, int b)
    {
        using var x = new System.Drawing.Bitmap(2, 2); SystemActions.SaveImage(x, _l.At(name)); Assert.Equal([(byte)a, (byte)b], File.ReadAllBytes(_l.At(name))[..2]);
    }
}
