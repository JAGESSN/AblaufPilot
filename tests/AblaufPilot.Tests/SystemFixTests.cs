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
    static Step Wait(string text, string timeout = "10") => S("cmd.wait", "session=%CmdSession%", "text=" + text, "timeout=" + timeout);
    static Step Read() => S("cmd.read", "session=%CmdSession%");

    [Theory] [InlineData("Müller Übersicht")] [InlineData("Łódź Привет 日本 😀")]
    public async Task Cmd_session_keeps_every_character(string text)
    {
        Directory.CreateDirectory(_l.At(text));
        await _l.Ok(S("cmd.open"), W("echo " + text), Read()); Assert.Contains(">" + text + "\n", _l["CmdOutput"]);
        await _l.Ok(S("cmd.open"), W($"cd \"{text}\""), W("cd"), Read()); Assert.Contains(">" + _l.At(text) + "\n", _l["CmdOutput"]);
    }
    [Fact] public async Task Cmd_session_answers_questions_and_keeps_its_state()
    {
        await _l.Ok(S("cmd.open"), W("set /p N=Name?"), Wait("Name?"), W("Jö", "enter=false"), W("rg\tX"), W("echo [%%N%%]\necho zwei"), W("cmd /c exit 3"), W("echo Code %%errorlevel%% ä"), W("dir gibtsnicht"), Read());
        Assert.Matches(@"(?s)Name\?.*>\[Jörg\tX\]\n.*>zwei\n.*>Code 3 ä\n", _l["CmdOutput"]);
    }
    [Fact] public async Task Wait_in_a_cmd_session_only_sees_new_output()
    {
        await _l.Ok(S("cmd.open"), W("echo Fertig"), Wait("Fertig"), Wait("fertig"), Read());
        Assert.Contains("nicht eingetreten", await _l.Fails(S("cmd.open"), W("echo Fertig"), Wait("Fertig"), W("ver"), Wait("Fertig", "1")));
        Assert.Contains("nicht eingetreten", await _l.Fails(S("cmd.open"), W("echo on"), W("rem Fertig"), Wait("Fertig", "1")));
        await _l.Ok(S("cmd.open"), W("echo Fertig"), S("flow.wait", "seconds=1"), Read(), Wait("Fertig", "1"));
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
    [Fact, Trait("Needs", "Desktop")] public async Task Hidden_windows_can_be_shown_again()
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
