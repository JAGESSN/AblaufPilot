using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Bugs around windows, consoles, input and browsers. Only touches windows and processes the test starts itself.</summary>
public sealed class SystemFixTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    static Step W(string command, params string[] more) => S("cmd.write", ["session=%CmdSession%", "command=" + command, .. more]);
    static Step Wait(string text, string timeout = "60") => S("cmd.wait", "session=%CmdSession%", "text=" + text, "timeout=" + timeout);
    static Step Read() => S("cmd.read", "session=%CmdSession%");

    static Step Shown() => S("cmd.open", "window=min");
    static Step CloseCmd() => S("cmd.close", "session=%CmdSession%");
    [Fact, Trait("Disturbs", "User")] public async Task Cmd_window_is_a_real_console_that_stays_after_the_flow()
    {
        // ollama and others only talk to the user when they find a keyboard and a screen.
        await _l.Ok(Shown(), W("powershell -NoProfile -Command [Console]::IsInputRedirected,[Console]::IsOutputRedirected"), Wait("False", "30"), Read(), W("ping -n 4 127.0.0.1>nul"), W("echo fertig>ende.txt"));
        Assert.DoesNotContain("True", _l["CmdOutput"]);
        var id = (int)(double)((IProps)_l.Vars["CmdSession"]!).Props["ProcessId"]!; using var p = Process.GetProcessById(id);
        try
        {
            Assert.False(p.HasExited);
            for (var i = 0; i < 100 && !File.Exists(_l.At("ende.txt")); i++) await Task.Delay(100);
            Assert.True(File.Exists(_l.At("ende.txt"))); // what was running goes on
        }
        finally { p.Kill(true); }
    }
    [Fact, Trait("Disturbs", "User")] public async Task Cmd_window_reads_what_is_on_the_screen()
    {
        var wide = new string('x', 300);
        await _l.Ok(Shown(), W("echo Grüße Łódź"), Wait("Grüße Łódź"), Read(), W("echo " + wide), Read().To("CmdOutput", "Lang"), W("cls"), W("echo neu"), Read().To("CmdOutput", "Neu"), W("for /l %%i in (1,1,400) do @echo Zeile %%i"), Read().To("CmdOutput", "Viel"), CloseCmd());
        Assert.Contains("\nGrüße Łódź\n", _l["CmdOutput"]); Assert.Contains("\n" + wide + "\n", _l["Lang"]); Assert.Contains("\nneu\n", _l["Neu"]); Assert.DoesNotContain("xxx", _l["Neu"]);
        Assert.Equal(400, _l["Viel"].Split('\n').Count(x => x.StartsWith("Zeile ")));
    }
    [Fact, Trait("Disturbs", "User")] public async Task Cmd_window_does_not_take_the_command_for_its_result()
    {
        Assert.Contains("nicht eingetreten", await _l.Fails(Shown(), W("rem Fertig"), Wait("Fertig", "2")).ContinueWith(t => { Kill(); return t.Result; }));
        await _l.Ok(Shown(), W("set /p N=Name?"), Wait("Name?"), W("Jörg"), W("echo [%%N%%]"), Wait("[Jörg]"), W("exit"), S("flow.wait", "seconds=1"), CloseCmd());
        Assert.Contains("beendet", await _l.Fails(Shown(), W("exit"), S("flow.wait", "seconds=1"), W("ver")));
        void Kill() { using var p = Process.GetProcessById((int)(double)((IProps)_l.Vars["CmdSession"]!).Props["ProcessId"]!); p.Kill(true); }
    }
    static async Task<string> All(Terminal t) { var res = ""; for (string s; ; res += s) { await Task.Delay(500); if ((s = t.Read()).Length == 0) return res; } }
    static async Task<bool> Comes(Terminal t, string text) { for (var i = 0; i < 100; i++) { if (t.Seen(text)) return true; await Task.Delay(100); } return false; }
    [Fact, Trait("Disturbs", "User")] public async Task Cmd_window_keeps_its_place_when_the_same_text_comes_again()
    {
        var t = await Terminal.Open(_l.Dir, true, default);
        try
        {
            for (var i = 0; i < 3; i++) { t.Write("cls & echo.&echo.&echo.&echo fertig\n"); Assert.True(await Comes(t, "fertig")); Assert.StartsWith("\n\n\nfertig\n", await All(t)); }
            // A full buffer loses a row at the top for every new one. Nothing gets lost while it is read.
            t.Write("for /l %i in (1,1,15000) do @echo Zeile %i\n"); var all = "";
            for (var i = 0; i < 1500 && !all.Contains("Zeile 15000\n"); i++) { await Task.Delay(20); all += t.Read(); }
            Assert.Equal(Enumerable.Range(1, 15000).Select(i => "Zeile " + i), all.Split('\n').Where(x => x.StartsWith("Zeile "))); await All(t);
            for (var i = 0; i < 3; i++) { t.Write("echo gleich\n"); Assert.True(await Comes(t, "gleich")); Assert.StartsWith("echo gleich\ngleich\n", await All(t)); }
        }
        finally { await t.Close(); }
    }
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public async Task Cmd_window_keeps_its_place_when_its_size_changes()
    {
        var t = await Terminal.Open(_l.Dir, true, default);
        try
        {
            t.Write("title ap-breite-" + Path.GetFileName(_l.Dir) + "\necho " + new string('a', 200) + "\n"); await All(t);
            var h = Native.TopWindows().Single(x => Native.Title(x).Contains("ap-breite-" + Path.GetFileName(_l.Dir))); Native.ShowWindow(h, 4); // without the focus
            foreach (var w in new[] { 1300, 500, 900 })
            {
                Native.SetWindowPos(h, 0, 0, 0, w, 500, 0x16); await Task.Delay(500); Assert.Equal("", t.Read());
                t.Write($"echo neu{w}\n"); Assert.True(await Comes(t, "neu" + w)); Assert.StartsWith($"echo neu{w}\nneu{w}\n", await All(t));
            }
        }
        finally { await t.Close(); }
    }
    [Fact, Trait("Disturbs", "User")] public async Task Cmd_window_reads_lines_with_wide_characters()
    {
        // The reading interface of Windows knows no emoji, but the text around them stays as it is.
        await _l.Ok(Shown(), W("chcp 65001"), W("echo a漢字😀b"), W("echo ✅ zwei"), W("echo drei"), Read(), W("echo vier"), Wait("vier"), Read().To("CmdOutput", "Danach"), CloseCmd());
        Assert.Contains($"\na漢字{(char)0xFFFD}b\n\n", _l["CmdOutput"]); Assert.Contains("\n✅ zwei\n\n", _l["CmdOutput"]); Assert.Contains("\ndrei\n\n", _l["CmdOutput"]); Assert.StartsWith("echo vier\nvier\n", _l["Danach"]);
    }
    [Fact, Trait("Disturbs", "User")] public async Task Cmd_window_uses_UTF_8_like_the_hidden_session()
    {
        File.WriteAllText(_l.At("ein.txt"), "Grüße €\r\n");
        await _l.Ok(Shown(), W("type ein.txt"), Wait("Grüße €"), W("echo Köln €>aus.txt"), W("echo ok"), Wait("ok"), CloseCmd());
        Assert.Equal("Köln €\r\n", File.ReadAllText(_l.At("aus.txt")));
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern nint CreateDesktop(string name, nint device, nint mode, int flags, uint access, nint security);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetThreadDesktop(nint desktop);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool CloseDesktop(nint desktop);
    [Fact] public void Own_windows_come_up_on_a_locked_screen()
    {
        // A thread on a desktop nobody sees is refused like one behind the lock screen.
        Exception? key = null, raise = null; var there = false;
        var t = new Thread(() =>
        {
            var d = CreateDesktop("AblaufPilotTest" + Environment.ProcessId, 0, 0, 0, 0x10000000, 0);
            if (!(there = SetThreadDesktop(d))) return;
            key = Record.Exception(() => AblaufPilot.Actions.Native.Key(0x87, false)); raise = Record.Exception(() => AblaufPilot.Actions.UiActions.Raise(1));
            CloseDesktop(d);
        });
        t.Start(); t.Join();
        Assert.True(there); Assert.IsType<FlowException>(key); Assert.Null(raise);
    }
    [Fact] public void A_key_that_may_not_be_released_is_released_later()
    {
        var tries = 0; using var done = new ManualResetEventSlim();
        AblaufPilot.Actions.Native.LetGo(() => { if (++tries < 3) throw new FlowException("gesperrt"); done.Set(); });
        Assert.True(done.Wait(10000)); Thread.Sleep(600); Assert.Equal(3, tries);
        AblaufPilot.Actions.Native.LetGo(() => tries++); Assert.Equal(4, tries);
    }
    [Fact, Trait("Disturbs", "User")] public async Task Closing_the_cmd_session_closes_its_window()
    {
        await _l.Ok(S("cmd.open"), S("var.set", "name=Id", "value=%CmdSession.ProcessId%"), CloseCmd());
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(int.Parse(_l["Id"])));
    }

    [Fact] public async Task VBScript_and_JScript_return_their_output_and_code()
    {
        await _l.Ok(S("script.vbs", "code=WScript.Echo \"Grüße €\"\nWScript.StdErr.WriteLine \"Fehler ü\"\nWScript.StdOut.WriteLine \"zwei\"\nWScript.Quit 3", "fail=false"));
        Assert.Equal(("Grüße €\nzwei", "Fehler ü", "3"), (_l["ScriptOutput"], _l["ScriptError"], _l["ExitCode"]));
        await _l.Ok(S("script.js", "code=WScript.Echo(\"Hallo Łódź\");")); Assert.Equal("Hallo Łódź", _l["ScriptOutput"]);
        Assert.Contains("zu lange", await _l.Fails(S("script.vbs", "code=WScript.Sleep 60000", "timeout=1")));
    }
    [Fact] public async Task A_DOS_command_runs_from_any_folder_for_temporary_files()
    {
        // It is below the user folder, whose name may contain such characters.
        var old = Environment.GetEnvironmentVariable("TMP"); Environment.SetEnvironmentVariable("TMP", Directory.CreateDirectory(_l.At("a&b ^c%TMP%;d!")).FullName);
        try { await _l.Ok(S("script.cmd", "code=echo da! & cd", "folder=" + _l.Dir)); Assert.Equal("da! \n" + _l.Dir, _l["ScriptOutput"]); }
        finally { Environment.SetEnvironmentVariable("TMP", old); }
    }
    [Fact] public async Task A_PowerShell_script_with_a_typing_error_fails()
    {
        Assert.Contains("Code 1", await _l.Fails(S("script.powershell", "code='da'\nif (")));
        await _l.Ok(S("script.powershell", "code=try { Invoke-Expression 'if (' } catch { }\n'weiter'")); Assert.Equal("weiter", _l["ScriptOutput"]); // its own business
    }
    [Fact] public async Task A_missing_working_folder_is_reported()
    {
        // Otherwise the script would run in the folder for temporary files.
        foreach (var a in new[] { S("script.cmd", "code=cd", "folder=fehlt"), S("system.run", "app=cmd.exe", "args=/c exit", "style=hidden", "folder=fehlt") }) Assert.Contains("Ordner nicht gefunden", await _l.Fails(a));
    }
    [Fact] public async Task A_document_in_the_flow_folder_opens_by_its_name()
    {
        File.WriteAllText(_l.At("mein lauf.cmd"), "@exit 9");
        await _l.Ok(S("system.run", "app=mein lauf.cmd", "style=hidden", "wait=exit")); Assert.Equal("9", _l["AppExitCode"]);
    }
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public async Task A_form_takes_a_boolean_variable_as_the_default_of_a_checkbox()
    {
        var title = "ap-form-" + Path.GetFileName(_l.Dir);
        var run = _l.Try(S("var.set", "name=An", "value=%True%"), S("dialog.form", "title=" + title, "top=False", "fields=A | check | A | %An%\nB | check | B | ja\nC | check | C | False\nD | check | D"));
        nint h = 0; for (var i = 0; i < 100 && h == 0 && !run.IsCompleted; i++) { await Task.Delay(100); h = Native.TopWindows().FirstOrDefault(x => Native.Title(x) == title); }
        await Task.Delay(300); Uia.From(h)!.FindFirstDescendant(f => f.ByName("OK"))!.Patterns.Invoke.Pattern.Invoke();
        Assert.True((await run).Ok); Assert.Equal("{\"A\":true,\"B\":true,\"C\":false,\"D\":false}", _l["CustomFormData"]);
    }
    [Fact] public async Task Programs_that_write_in_the_old_code_page_keep_their_umlauts()
    {
        // ping does this in a German Windows.
        byte[] raw = [(byte)'f', 0x81, (byte)'r', (byte)' ', .. "ü😀"u8, 0x81]; File.WriteAllBytes(_l.At("alt.txt"), raw);
        var old = System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.InstalledUICulture.TextInfo.OEMCodePage).GetString([0x81]); var want = $"f{old}r ü😀{old}";
        await _l.Ok(S("script.cmd", "code=type alt.txt")); Assert.Equal(want, _l["ScriptOutput"]);
        await _l.Ok(S("cmd.open", "window=hidden"), W("type alt.txt"), W("echo Ende"), Wait("Ende"), Read()); Assert.Contains(want, _l["CmdOutput"]);
    }
    [Theory] [InlineData("Müller Übersicht")] [InlineData("Łódź Привет 日本 😀")]
    public async Task Cmd_session_keeps_every_character(string text)
    {
        Directory.CreateDirectory(_l.At(text));
        await _l.Ok(S("cmd.open", "window=hidden"), W("echo " + text), Wait(text, "60"), Read()); Assert.Contains(">" + text + "\n", _l["CmdOutput"]);
        await _l.Ok(S("cmd.open", "window=hidden"), W($"cd \"{text}\""), W("cd"), W("echo Ende"), Wait("Ende", "60"), Read()); Assert.Contains(">" + _l.At(text) + "\n", _l["CmdOutput"]);
    }
    [Fact] public async Task Cmd_session_answers_questions_and_keeps_its_state()
    {
        await _l.Ok(S("cmd.open", "window=hidden"), W("set /p N=Name?"), Wait("Name?"), W("Jö", "enter=false"), W("rg\tX"), W("echo [%%N%%]\necho zwei"), W("cmd /c exit 3"), W("echo Code %%errorlevel%% ä"), W("dir gibtsnicht"), W("echo Ende"), Wait("Ende"), Read());
        Assert.Matches(@"(?s)Name\?.*>\[Jörg\tX\]\n.*>zwei\n.*>Code 3 ä\n", _l["CmdOutput"]);
    }
    [Fact] public async Task Cmd_session_prompts_get_answers_written_ahead()
    {
        Directory.CreateDirectory(_l.At("d")); Directory.CreateDirectory(_l.At("weg")); foreach (var f in new[] { "d/a", "weg/a", "a.txt", "b.txt", "c.txt" }) File.WriteAllText(_l.At(f), f);
        File.WriteAllText(_l.At("p.bat"), "@pause\r\n@echo danach\r\n");
        // Yes in the language of this Windows, as the prompts want it.
        await _l.Ok(S("cmd.open", "window=hidden"), W("choice /m Weiter <nul"), W("echo Ende"), Wait("Ende"), Read()); var yes = System.Text.RegularExpressions.Regex.Match(_l["CmdOutput"], @"\[(\w),\w\]").Groups[1].Value;
        await _l.Ok(S("cmd.open", "window=hidden"), W("del d\\*"), W(yes), W("rd /s weg"), W(yes), W("copy a.txt b.txt"), W(yes), W("move c.txt b.txt"), W(yes), W(".\\p.bat"), W("x", "enter=false"), W("echo später ü"), W("choice /m Weiter"), W(yes), W("echo Code %%errorlevel%%"), W("echo ok ü"), Wait("ok ü"), Read());
        Assert.Contains(">Code 1\n", _l["CmdOutput"]); Assert.Matches(@"danach\n(?s:.*)>später ü\n", _l["CmdOutput"]);
        Assert.Equal((false, false, "c.txt", false), (File.Exists(_l.At("d/a")), Directory.Exists(_l.At("weg")), File.ReadAllText(_l.At("b.txt")), File.Exists(_l.At("c.txt"))));
    }
    static bool Has(string exe) => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Any(d => d.Length > 0 && !d.Contains("WindowsApps") && File.Exists(Path.Combine(d, exe)));
    [Fact] public async Task Cmd_session_drives_interactive_programs()
    {
        if (Has("python.exe")) { await _l.Ok(S("cmd.open", "window=hidden"), W("python -i"), W("print(6*7)"), W("print('Grüße ' + 'Ελλάδα Łódź 😀')"), Wait("Grüße Ελλάδα Łódź 😀"), W("exit()"), W("echo zurück"), Wait("zurück"), Read()); Assert.Contains("42", _l["CmdOutput"]); }
        if (Has("node.exe")) { await _l.Ok(S("cmd.open", "window=hidden"), W("node -i"), W("'Grüße ' + 'Łódź 😀'"), Wait("'Grüße Łódź 😀'"), W(".exit"), W("echo zurück"), Wait("zurück")); }
        var bash = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Git\bin\bash.exe");
        if (File.Exists(bash)) await _l.Ok(S("cmd.open", "window=hidden"), W($"\"{bash}\""), W("echo Grüße Łódź"), Wait("Grüße Łódź"), W("exit"), W("echo zurück"), Wait("zurück"));
        await _l.Ok(S("cmd.open", "window=hidden"), W("cmd /k"), W("echo Grüße Łódź"), Wait("Grüße Łódź"), W("exit"), W("echo zurück"), Wait("zurück"));
        await _l.Ok(S("cmd.open", "window=hidden"), W("powershell -NoProfile -Command -"), W("[Console]::OutputEncoding.CodePage"), Wait("65001"), W("exit"), W("echo zurück"), Wait("zurück"));
    }
    [Fact] public async Task Cmd_session_characters_in_every_place()
    {
        const string t = "Größe Ελλάδα Łódź 日本 😀";
        await _l.Ok(S("cmd.open", "window=hidden"), W($"md \"{t}\""), W($"cd \"{t}\""), W("cd"), W("cmd /c exit 3"), W($"echo {t} %%errorlevel%%"), W("set Größe=12^^^^3"), W("set Größe2=G"), W("echo a%%Größe%%b%%Größe2:~0,1%%ü 100%%ü 50%% %%Leer%%"),
            W("for %%i in (ä ö) do (\nif 1==1 (\necho [%%i]\n)\n)"), W("(echo eins"), W("echo zwölf)"), W("echo é^\nè"), W($"echo \"a & {t}\">\"{t}.txt\""), W($"type {t.Split(' ')[0]}*"), W("echo Ende"), Wait("Ende", "60"), Read());
        var o = _l["CmdOutput"]; var p = _l.At(t) + ">";
        // Exactly what cmd shows for these commands, nothing of the way the characters got there.
        Assert.StartsWith($"{_l.Dir}>\n{_l.Dir}>\n{p}{_l.At(t)}\n\n{p}\n{p}{t} 3\n\n{p}\n{p}\n{p}a12^3bGü 100%ü 50% %Leer%\n\n{p}", o);
        foreach (var x in new[] { "[ä]\n[ö]\n", "eins\nzwölf\n", "éè\n", $"\"a & {t}\"\n" }) Assert.Contains(x, o);
        Assert.DoesNotContain("APTEXT", o);
    }
    [Fact] public async Task Cmd_session_without_a_prompt_or_during_a_long_command()
    {
        await _l.Ok(S("cmd.open", "window=hidden"), W("ping -n 3 127.0.0.1>nul"), W("echo Übersicht"), W("@echo off"), W("echo Łódź"), W("set /p N="), W("Jörg"), W("echo [%%N%%] ä"), Wait("[Jörg] ä"), Read());
        Assert.Matches(@"(?s)>Übersicht\n.*Łódź\n", _l["CmdOutput"]);
        var lang = new string('ü', 700) + " " + new string('é', 1500); await _l.Ok(S("cmd.open", "window=hidden"), W("echo " + lang), W("echo Ende"), Wait("Ende"), Read()); Assert.Contains(">" + lang + "\n", _l["CmdOutput"]);
    }
    [Fact] public async Task Cmd_session_characters_between_variables()
    {
        await _l.Ok(S("cmd.open", "window=hidden"), W("set ORT=unter"), W("set JAHR=2026"), W("set _=x"), W("set Größe=G r"), W("set Leer=ab"), W("md unter\\Köln"), W("echo x>%%ORT%%\\Köln\\%%JAHR%%.txt"), W("cmd /c exit 3"),
            W("echo A%%ORT%%_für_%%JAHR%%"), W("echo B%%ORT%%Größe%%JAHR%% %%errorlevel%%"), W("echo C%%nix%%Größe%%JAHR%%"), W("echo D%%ü%%ORT%%"), W("echo D%%=_%%Größe%%"), W("echo D%%ORT=%%Größe%%"), W("echo E%%nix%%ü%%Größe%%ORT%%"), W("echo F%%ORT:~0,3%%ü%%ORT:u=ß%%é%%Größe:~0,1%%-%%Leer:ab=%%ü%%Leer:~1%%"),
            W("echo G100%%ü 50%% %%1 %%%%ORT%%%% ä%%"), W("for %%i in (ä \"%%ORT%% ö\") do @echo H%%~iü%%JAHR%%"), W("echo I%%Größe: =ä%%%%Größe%% %%errorlevel%%"), W("echo J%%ORT%% & echo ü & echo %%JAHR%%"), W("echo Ende"), Wait("Ende"), Read());
        Assert.True(File.Exists(_l.At("unter/Köln/2026.txt")));
        var o = _l["CmdOutput"].Split('\n').Select(x => x[(x.IndexOf('>') + 1)..]).Where(x => x.Length > 0).ToList();
        Assert.Equal(["Aunter_für_2026", "BunterGröße2026 3", "C%nixG rJAHR%", "D%üunter", "D%=_G r", "D%ORT=G r", "E%nix%üG rORT%", "Funtüßnteré" + "G-ü" + "b", "G100%ü 50% %1 %unter% ä%", "Häü2026", "Hunter öü2026", "IGärG r 3", "Junter ", "ü ", "2026", "Ende"], o);
        Assert.Empty(Directory.GetFiles(_l.Dir));
    }
    [Fact] public async Task Cmd_session_variables_with_spaces_and_characters()
    {
        await _l.Ok(S("cmd.open", "window=hidden"), W("set A=un"), W("set Größe=G"), W("set Größe m=5 6"), W("set für=NEIN"), W("set a (ü), b=k"), W("cmd /c exit 3"),
            W("echo A%%Größe m%%B %%errorlevel%%"), W("echo B%%A%% für %%A%%"), W("echo C%%Größe x%%A%%"), W("echo D%%Größe m:~0,1%%%%größe M: =ä%%"), W("echo E%%a (ü), b%%A%%Größe %%"), W("echo F%%A%% Größe%%A%%"),
            W("md \"%%Größe m%%\""), W("echo x>\"%%Größe m%%\\ü.txt\""), W("echo Ende"), Wait("Ende"), Read());
        var o = _l["CmdOutput"].Split('\n').Select(x => x[(x.IndexOf('>') + 1)..]).Where(x => x.Length > 0).ToList();
        Assert.Equal(["A5 6B 3", "Bun für un", "C%Größe xun", "D55ä6", "EkA%Größe %", "Fun Größeun", "Ende"], o);
        Assert.True(File.Exists(_l.At("5 6/ü.txt")));
    }
    [Fact] public async Task Cmd_session_lines_in_parts_without_a_prompt()
    {
        await _l.Ok(S("cmd.open", "window=hidden"), W("@echo off&echo ü"), W("echo F1"), W("echo Sa 1", "enter=false"), S("flow.wait", "seconds=0.5"), W("über x"), W("pause"), W("ü"), W("echo F2 ä"), W("pause"), W("xy", "enter=false"), S("flow.wait", "seconds=0.5"), W("<nul 2>nul"),
            W("ping -n 2 127.0.0.1>nul"), W("echo F", "enter=false"), S("flow.wait", "seconds=0.5"), W("3 ö"), W("<nul set /p =Name: "), W("echo F4 ö"), Wait("F4 ö"), Read());
        Assert.Matches(@"F1\nSa 1über x\n.*\. \. \. \nF2 ä\n.*\. \. \. \nF3 ö\nName: F4 ö", _l["CmdOutput"]);
    }
    [Fact] public async Task Cmd_session_blocks_may_be_written_slowly()
    {
        await _l.Ok(S("cmd.open", "window=hidden"), W("if 1==1 ("), W("echo eins"), S("flow.wait", "seconds=1.3"), W("echo :( zwölf"), S("flow.wait", "seconds=1.3"), W(") else ("), W("echo nein"), W(")"), W("for %%i in (ä"), S("flow.wait", "seconds=1.3"), W("ö) do echo [%%i]"), Wait("[ö]"), Read());
        foreach (var x in new[] { "eins\n:( zwölf\n", "[ä]\n", "[ö]\n" }) Assert.Contains(x, _l["CmdOutput"]);
        // A bracket that opens nothing must not keep the next command waiting.
        await _l.Ok(S("cmd.open", "window=hidden"), W("echo if ( ü"), W("if 1==1 echo ("), W("rem ü & ("), W("echo do ("), W("set x=(ü"), W(":ü ("), W("(echo a (b) & echo ö"), W("echo Ende"), Wait("Ende"));
    }
    [Fact] public async Task Cmd_session_never_cuts_a_long_line()
    {
        var many = string.Concat(Enumerable.Range(0, 700).Select(i => "ü" + new string('-', 1 + i % 9))); // 4200 characters
        await _l.Ok(S("cmd.open", "window=hidden"), W("echo " + many), W("echo Ende"), Wait("Ende", "60"), Read()); Assert.Contains(">" + many + "\n", _l["CmdOutput"]);
        await _l.Ok(S("cmd.open", "window=hidden"), W("echo " + new string('a', 8185)), W("echo Ende"), Wait("Ende", "60"), Read()); Assert.Contains(">" + new string('a', 8185) + "\n", _l["CmdOutput"]);
        // cmd would run what is left over as the next command.
        foreach (var x in new[] { new string('a', 8187) + "&echo x>y", new string('ü', 8187) + "&echo x>y", string.Concat(Enumerable.Repeat("%%OS%%ü", 1000)) + "&echo x>y" })
        {
            Assert.Contains("8190", await _l.Fails(S("cmd.open", "window=hidden"), W("echo " + x + "\necho x>y"), Wait("kommt nie", "60")));
            Assert.Contains("8190", await _l.Fails(S("cmd.open", "window=hidden"), W("(\necho " + x + "\n)\necho x>y"), Wait("kommt nie", "60")));
            Assert.Contains("8190", await _l.Fails(S("cmd.open", "window=hidden"), W("ping -n 4 127.0.0.1>nul"), W("echo " + x), Wait("kommt nie", "60")));
        }
        Assert.Empty(Directory.GetFiles(_l.Dir));
        if (Has("python.exe")) await _l.Ok(S("cmd.open", "window=hidden"), W("python -c \"print(len(input()))\""), W(new string('a', 20000)), Wait("20000"));
    }
    [Fact] public async Task Reading_a_cmd_session_ends_even_when_a_program_never_stops()
    {
        await _l.Ok(S("cmd.open", "window=hidden"), W("for /l %%i in (0,0,1) do @echo Zeile"), Wait("Zeile"), S("cmd.read", "session=%CmdSession%", "settle=1", "timeout=2")).WaitAsync(TimeSpan.FromSeconds(90));
        Assert.Contains("Zeile", _l["CmdOutput"]); Assert.Contains(_l.Events, e => e.Level == "warn");
    }
    [Fact] public async Task Wait_in_a_cmd_session_only_sees_new_output()
    {
        await _l.Ok(S("cmd.open", "window=hidden"), W("echo Fertig"), Wait("Fertig"), Wait("fertig"), Read());
        Assert.Contains("nicht eingetreten", await _l.Fails(S("cmd.open", "window=hidden"), W("echo Fertig"), Wait("Fertig"), W("ver"), Wait("Fertig", "1")));
        Assert.Contains("nicht eingetreten", await _l.Fails(S("cmd.open", "window=hidden"), W("echo on"), W("rem Fertig"), Wait("Fertig", "1")));
        await _l.Ok(S("cmd.open", "window=hidden"), W("echo Fertig"), Wait("Fertig"), Read(), Wait("Fertig", "1"));
    }

    /// <summary>A window of our own, outside the screen.</summary>
    static async Task<Window> Open(string title)
    {
        var ready = new TaskCompletionSource<Window>();
        var th = new Thread(() =>
        {
            var w = new Window { Title = title, Width = 200, Height = 100, Left = -5000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            w.Loaded += (_, _) => ready.SetResult(w); w.Closed += (_, _) => w.Dispatcher.InvokeShutdown();
            w.Show(); Dispatcher.Run();
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA); th.Start();
        return await ready.Task;
    }
    static void Close(Window w) => w.Dispatcher.BeginInvoke(w.Close);

    // The console ends by itself, so its window closes too.
    static string Console(string title) => $"args=/c title {title} & ping -n 9 127.0.0.1 >nul";
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public async Task A_console_is_ready_when_its_terminal_window_is_there()
    {
        await _l.Ok(S("system.run", "app=cmd.exe", Console("ap-bereit"), "wait=loaded", "timeout=6"));
        var w = Assert.IsType<WindowRef>(_l.Vars["Window"]); Assert.NotEqual(0, w.Handle); Assert.True(w.Bounds.Width > 100); Assert.Equal(true, w.Props["Exists"]);
    }
    [Fact, Trait("Needs", "Desktop")] public async Task A_hidden_program_is_not_waited_for_until_it_shows_a_window()
    {
        await _l.Ok(S("system.run", "app=cmd.exe", Console("ap-versteckt"), "style=hidden", "wait=loaded", "timeout=4"));
        Assert.Equal("", _l["Window"]);
    }
    [Theory, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] [InlineData("cmd")] [InlineData("cmd.exe")]
    public async Task A_console_window_is_found_by_its_program(string process)
    {
        var title = "ap-suche-" + Guid.NewGuid().ToString("N")[..8]; await _l.Ok(S("system.run", "app=cmd.exe", Console(title)));
        var s = Selector.Parse($"Window[process=\"{process}\"][name*=\"{title}\"]");
        for (var i = 0; i < 50 && s.FindAll().Count == 0; i++) await Task.Delay(100);
        Assert.Single(s.FindAll());
    }

    [Fact]
    public void A_console_belongs_to_the_program_whose_host_started_just_before()
    {
        var t = new DateTime(2026, 1, 1, 12, 0, 0);
        (int, DateTime?)[] hosts = [(1, t.AddMilliseconds(-150)), (2, t.AddMilliseconds(-20)), (3, t.AddMilliseconds(90)), (4, null)];
        Assert.Equal(2, Native.Before(t, hosts));
        Assert.Equal(1, Native.Before(t.AddMilliseconds(-100), hosts));
        Assert.Equal(0, Native.Before(t.AddMinutes(1), hosts));
        Assert.Equal(0, Native.Before(null, hosts));
    }

    [Fact, Trait("Needs", "Desktop")] public async Task Window_titles_may_contain_brackets()
    {
        var id = Guid.NewGuid().ToString("N")[..8]; var title = $"Bericht {id}.docx [Schreibgeschützt] - Word"; var w = await Open(title);
        try
        {
            foreach (var t in new[] { title, $"*{id}*[Schreibgeschützt]*", $"{id}.docx [Schreib", $"Window[name=\"{title}\"]", $"*[name*=\"{id}\"]", $"Window[name*=\"{id}\"] >> Button[index=0]", $"Window >> *[name*=\"{id}\"]" })
            {
                if (t.StartsWith("Window >>")) { await _l.Ok(S("window.wait", "window=" + t, "timeout=5")); continue; }
                await _l.Ok(S("window.get", "window=" + t, "focus=false"), S("var.set", "name=Titel", "value=%Window.Title%")); Assert.Equal(title, _l["Titel"]);
            }
            await _l.Ok(S("window.wait", "window=[Gibt es nicht " + id, "state=closed", "timeout=1"));
            Assert.Contains("Selektor", await _l.Fails(S("window.wait", "window=Window[name=\"offen", "timeout=1")));
        }
        finally { Close(w); }
    }
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public async Task Hidden_windows_can_be_shown_again()
    {
        var title = "Versteckt " + Guid.NewGuid().ToString("N")[..8]; var w = await Open(title);
        try
        {
            foreach (var t in new[] { title, title[..^1] + "*", $"Window[name=\"{title}\"]" })
            {
                await _l.Ok(S("window.visibility", "window=" + title, "state=0"), S("window.wait", "window=" + title, "state=closed", "timeout=5"), S("window.wait", $"window=Window[name=\"{title}\"]", "state=closed", "timeout=5"));
                await _l.Ok(S("window.visibility", "window=" + t, "state=5"), S("window.wait", "window=" + title, "timeout=5"));
            }
        }
        finally { Close(w); }
    }

    [Fact] public async Task Input_is_blocked_and_released_by_the_same_thread()
    {
        // Never blocks for real: the call to Windows is replaced and behaves like it, only the blocking thread can release.
        var real = Blocker.Call; var calls = new List<(bool On, int Thread)>(); int? owner = null;
        Blocker.Call = on => { var me = Environment.CurrentManagedThreadId; lock (calls) calls.Add((on, me)); if (on) { if (owner is not null) return false; owner = me; return true; } if (owner != me) return false; owner = null; return true; };
        try
        {
            Step on = S("keys.block", "state=on"), off = S("keys.block", "state=off"), wait = S("flow.wait", "seconds=0.05");
            for (var i = 0; i < 5; i++) await _l.Ok(on, wait, on, wait, off, wait, off, wait, on, wait);
            Assert.Null(owner); await _l.Fails(on, wait, S("flow.throw", "message=x")); Assert.Null(owner);
            using var stop = new CancellationTokenSource(300); Assert.True((await _l.Try(F(on, S("flow.wait", "seconds=30")), ct: stop.Token)).Cancelled); Assert.Null(owner);
            Assert.Single(calls.Select(c => c.Thread).Distinct());
            var sender = 0; Blocker.Set(true); Blocker.Send(() => sender = Environment.CurrentManagedThreadId); Assert.Equal(calls[0].Thread, sender);
            Blocker.Set(false); Blocker.Send(() => sender = Environment.CurrentManagedThreadId); Assert.Equal(Environment.CurrentManagedThreadId, sender);
            Blocker.Call = _ => false; Assert.Contains("Administrator", await _l.Fails(on));
        }
        finally { Blocker.Call = real; }
    }

    [Theory] [InlineData(0)] [InlineData(150)] [InlineData(400)] [InlineData(800)] [InlineData(-1)]
    public async Task An_invisible_browser_leaves_nothing_behind_when_its_start_fails(int stopAfter)
    {
        // -1: the browser does not answer in time. Otherwise the user stops, that many ms after the start.
        string? tmp = Environment.GetEnvironmentVariable("TMP"); var tries = BrowserRef.Tries;
        Environment.SetEnvironmentVariable("TMP", _l.Dir); if (stopAfter < 0) BrowserRef.Tries = 0;
        try
        {
            using var stop = new CancellationTokenSource();
            var run = _l.Try(F(S("browser.launch", "headless=true")), ct: stop.Token);
            if (stopAfter < 0) Assert.Contains("nicht rechtzeitig", (await run).Error);
            else
            {
                while (Directory.GetDirectories(_l.Dir, "AblaufPilot-*").Length == 0 && !run.IsCompleted) await Task.Delay(5);
                await Task.Delay(stopAfter); stop.Cancel(); await run;
            }
            Assert.Empty(Directory.GetDirectories(_l.Dir, "AblaufPilot-*"));
            await Task.Delay(1000); Assert.Empty(Directory.GetDirectories(_l.Dir, "AblaufPilot-*"));
            await _l.Ok(S("script.powershell", $"code=@(Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\" | Where-Object CommandLine -like '*{Path.GetFileName(_l.Dir)}*').Count")); Assert.Equal("0", _l["ScriptOutput"]);
        }
        finally { Environment.SetEnvironmentVariable("TMP", tmp); BrowserRef.Tries = tries; }
    }

    /// <summary>Stands in for Excel, which is not needed for the test: its window belongs to a process the test has started.</summary>
    public sealed class FakeExcel
    {
        public static Process Host = null!; public static int Window; public static bool Hangs, Quits; public static string Log = "";
        public int Hwnd => Window; public bool DisplayAlerts { get; set; } public FakeExcel Workbooks => this;
        public FakeExcel Open(string f) { Log += "open "; return this; }
        public object Run(string m, string a) { Log += m + a + " "; if (!Hangs) return 42d; Host.WaitForExit(); throw new System.Runtime.InteropServices.COMException("RPC"); }
        public void Close(bool save) => Log += "close" + save + " ";
        public void Quit() { Log += "quit"; if (Quits) Host.Kill(); }
    }
    [Theory] [InlineData(true, false)] [InlineData(false, true)] [InlineData(false, false)]
    public async Task Excel_ends_with_the_macro_or_when_stopped(bool hangs, bool quits)
    {
        using var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Add-Type -A System.Windows.Forms; $f = New-Object Windows.Forms.Form; [Console]::WriteLine($f.Handle); Start-Sleep 60\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        try
        {
            FakeExcel.Host = p; FakeExcel.Window = int.Parse((await p.StandardOutput.ReadLineAsync())!); (FakeExcel.Hangs, FakeExcel.Quits, FakeExcel.Log) = (hangs, quits, "");
            using var stop = new CancellationTokenSource(); if (hangs) stop.CancelAfter(500);
            var run = Task.Run(() => ExcelActions.Macro(typeof(FakeExcel), "a.xlsm", "M", ["1"], true, stop.Token));
            if (hangs) await Assert.ThrowsAnyAsync<Exception>(() => run.WaitAsync(TimeSpan.FromSeconds(20))); else { Assert.Equal(42d, await run); Assert.Equal("open M1 closeTrue quit", FakeExcel.Log); }
            Assert.True(p.WaitForExit(1000));
        }
        finally { if (!p.HasExited) p.Kill(); }
    }
}
