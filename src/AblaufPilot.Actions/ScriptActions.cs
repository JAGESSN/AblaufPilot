using System.Diagnostics;
using System.IO.Pipes;
using System.Text;

namespace AblaufPilot.Actions;

/// <summary>A command prompt that stays open between steps.</summary>
public sealed class CmdRef : IProps, IAsyncDisposable
{
    readonly Process _p;
    readonly nint _console;
    readonly AnonymousPipeServerStream _keys = new(PipeDirection.Out), _screen = new(PipeDirection.In), _out = new(PipeDirection.In, HandleInheritability.Inheritable);
    bool _done;
    readonly StringBuilder _buf = new();
    readonly StringBuilder _new = new(); // since the last write
    public string Kind => L.T("CMD-Sitzung", "CMD session");
    public IReadOnlyDictionary<string, object?> Props => new Obj { ["ProcessId"] = (double)_p.Id, ["Running"] = !_p.HasExited };
    public CmdRef(string dir)
    {
        // From a pipe cmd reads byte by byte and loses every non-ASCII character. From a console it reads real characters. /f:off: a tab is a tab, not a completion.
        (_p, _console) = Native.StartInConsole(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /q /f:off /k chcp 65001>nul", dir, _keys.ClientSafePipeHandle, _screen.ClientSafePipeHandle, _out.ClientSafePipeHandle);
        _keys.DisposeLocalCopyOfClientHandle(); _screen.DisposeLocalCopyOfClientHandle(); _out.DisposeLocalCopyOfClientHandle();
        _ = Pump(new StreamReader(_out, new UTF8Encoding(false))); _ = Drain();
    }
    /// <summary>What the console shows is of no interest, but it stops when nobody reads it.</summary>
    async Task Drain() { try { await _screen.CopyToAsync(Stream.Null); } catch (Exception e) when (e is IOException or ObjectDisposedException) { } }
    async Task Pump(StreamReader r)
    {
        var b = new char[4096];
        try { for (int n; (n = await r.ReadAsync(b)) > 0;) lock (_buf) { _buf.Append(b, 0, n); _new.Append(b, 0, n); if (_new.Length > 1_000_000) _new.Remove(0, 500_000); } }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
    }
    public void Write(string s)
    {
        if (_p.HasExited) throw new FlowException(L.T("Die CMD-Sitzung ist beendet.", "The CMD session has ended."));
        lock (_buf) _new.Clear(); // before sending, so that a quick answer is not lost
        _keys.Write(Encoding.UTF8.GetBytes(s.ReplaceLineEndings("\r"))); _keys.Flush();
    }
    public string Read() { lock (_buf) { var s = _buf.ToString(); _buf.Clear(); return s; } }
    /// <summary>Whether the text came since the last write. The command itself never appears, the console shows it elsewhere.</summary>
    public bool Seen(string t) { lock (_buf) return _new.ToString().Contains(t, StringComparison.OrdinalIgnoreCase); }
    public async ValueTask DisposeAsync()
    {
        if (_done) return;
        _done = true;
        try { if (!_p.HasExited) { _p.Kill(true); await _p.WaitForExitAsync(); } } catch (InvalidOperationException) { }
        Native.ClosePseudoConsole(_console);
        _keys.Dispose(); _screen.Dispose(); _out.Dispose(); _p.Dispose();
    }
}

static class ScriptActions
{
    static ActionDef Script(this ActionDef a, string sample) => a.P("code", "code", "Skript (%Variable% wird ersetzt, %% ergibt %)", "Script (%Variable% is replaced, %% gives %)", true, sample).P("folder", "folder", "Arbeitsordner (leer = Flow-Ordner)", "Working folder (empty = flow folder)").Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "0").Bool("fail", "Bei Fehlercode abbrechen", "Fail on error exit code", true)
        .Out("ScriptOutput", "Ausgabe", "Output").Out("ScriptError", "Fehlerausgabe", "Error output").Out("ExitCode", "Exitcode", "Exit code");

    static async Task Run(Ctx c, string exe, Func<string, IEnumerable<string>> args, string ext, Encoding fileEnc, Encoding outEnc, string before = "")
    {
        var f = Path.Combine(Path.GetTempPath(), "AblaufPilot-" + Guid.NewGuid().ToString("N") + ext);
        var dir = c.Text("folder").Length > 0 ? c.Path("folder") : c.Runner.Host.FlowDir(c.Runner.Flow.Name);
        if (!Directory.Exists(dir)) dir = Path.GetTempPath();
        try
        {
            await File.WriteAllTextAsync(f, before + c.Text("code").ReplaceLineEndings("\r\n"), fileEnc, c.Ct);
            var psi = new ProcessStartInfo(exe) { WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = outEnc, StandardErrorEncoding = outEnc };
            foreach (var a in args(f)) psi.ArgumentList.Add(a);
            psi.Environment["PYTHONUTF8"] = "1";
            using var p = Process.Start(psi)!;
            p.StandardInput.Close();
            StringBuilder o = new(), e = new();
            var last = Stopwatch.GetTimestamp();
            async Task Pump(StreamReader r, StringBuilder to)
            {
                var b = new char[4096];
                try { for (int n; (n = await r.ReadAsync(b)) > 0;) lock (to) { to.Append(b, 0, n); Volatile.Write(ref last, Stopwatch.GetTimestamp()); } }
                catch (Exception x) when (x is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException) { }
            }
            var pumps = Task.WhenAll(Pump(p.StandardOutput, o), Pump(p.StandardError, e));
            using var t = CancellationTokenSource.CreateLinkedTokenSource(c.Ct);
            if (c.Num("timeout") is > 0 and var s) t.CancelAfter(TimeSpan.FromSeconds(s));
            try
            {
                while (!p.HasExited) await Task.WhenAny(p.WaitForExitAsync(t.Token), Task.Delay(Timeout.Infinite, t.Token)).Unwrap();
                // A program the script left running keeps the output open. Once nothing more arrives, the script is done.
                Volatile.Write(ref last, Stopwatch.GetTimestamp());
                while (!pumps.IsCompleted && Stopwatch.GetElapsedTime(Volatile.Read(ref last)).TotalMilliseconds < 500) await Task.WhenAny(pumps, Task.Delay(50, t.Token)).Unwrap();
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(true); } catch (InvalidOperationException) { }
                c.Ct.ThrowIfCancellationRequested();
                throw new FlowException(L.T("Das Skript hat zu lange gebraucht und wurde beendet.", "The script took too long and was stopped."));
            }
            string so, se;
            lock (o) so = o.ToString().ReplaceLineEndings("\n").TrimEnd('\n');
            lock (e) se = e.ToString().ReplaceLineEndings("\n").Trim();
            c.Out("ScriptOutput", so); c.Out("ScriptError", se); c.Out("ExitCode", (double)p.ExitCode);
            if (p.ExitCode != 0 && c.Bool("fail")) throw new FlowException(L.T($"Das Skript endete mit Code {p.ExitCode}. ", $"The script ended with code {p.ExitCode}. ") + Val.Short(se.Length > 0 ? se : so, 600));
        }
        finally { try { File.Delete(f); } catch (IOException) { } }
    }

    static string Sys(string rel) => Path.Combine(Environment.SystemDirectory, rel);
    static async Task Wsh(Ctx c, string engine, string dll, string ext)
    {
        if (!File.Exists(Sys("cscript.exe")) || !File.Exists(Sys(dll))) throw new FlowException(L.T($"{engine} ist in diesem Windows nicht installiert (optionales Feature).", $"{engine} is not installed in this Windows (optional feature)."));
        await Run(c, Sys("cscript.exe"), f => ["//nologo", "//U", "//E:" + engine, f], ext, Encoding.Unicode, Encoding.Unicode);
    }
    static string Python(string given)
    {
        if (given.Length > 0) return given;
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(d => d.Length > 0 && !d.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase)))
            foreach (var n in new[] { "python.exe", "py.exe" }) if (File.Exists(Path.Combine(d, n))) return Path.Combine(d, n);
        throw new FlowException(L.T("Python wurde nicht gefunden. Bitte installieren oder den Pfad angeben.", "Python was not found. Please install it or enter its path."));
    }

    public static void Register(Registry r)
    {
        var g = r.Group("script", "Skripte", "Scripting", "terminal");
        g.Add("powershell", "PowerShell-Skript ausführen", "Run PowerShell script").Script("Get-Date").Do(c => Run(c, Sys(@"WindowsPowerShell\v1.0\powershell.exe"),
            f => ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", $"[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ProgressPreference='SilentlyContinue'; & '{f.Replace("'", "''")}'; exit $LASTEXITCODE"], ".ps1", new UTF8Encoding(true), new UTF8Encoding(false)));
        g.Add("cmd", "DOS-Befehl ausführen", "Run DOS command").Script("dir").Find("cmd batch").Do(c => Run(c, Sys("cmd.exe"), f => ["/d", "/c", f], ".cmd", new UTF8Encoding(false), Encoding.UTF8, "@echo off\r\nchcp 65001>nul\r\n"));
        g.Add("vbs", "VBScript ausführen", "Run VBScript").Script("WScript.Echo \"Hallo\"").Do(c => Wsh(c, "VBScript", "vbscript.dll", ".vbs"));
        g.Add("js", "JScript ausführen", "Run JavaScript").Script("WScript.Echo(\"Hallo\");").Find("javascript").Do(c => Wsh(c, "JScript", "jscript.dll", ".js"));
        g.Add("python", "Python-Skript ausführen", "Run Python script").Script("print(\"Hallo\")").P("python", "file", "Python-Programm (leer = automatisch)", "Python program (empty = automatic)").Do(c => Run(c, Python(c.Text("python").Length > 0 ? c.Path("python") : ""), f => [f], ".py", new UTF8Encoding(false), Encoding.UTF8));

        g = r.Group("cmd", "CMD-Sitzung", "CMD session", "square-terminal");
        g.Add("open", "CMD-Sitzung öffnen", "Open CMD session").P("folder", "folder", "Arbeitsordner (leer = Flow-Ordner)", "Working folder (empty = flow folder)").Out("CmdSession", "Sitzung", "Session").Do(c =>
        {
            var d = c.Text("folder").Length > 0 ? c.Path("folder") : c.Runner.Host.FlowDir(c.Runner.Flow.Name);
            if (!Directory.Exists(d)) throw new FlowException(L.T($"Ordner nicht gefunden: {d}", $"Folder not found: {d}"));
            var s = new CmdRef(d); c.Runner.Own(s); c.Out("CmdSession", s);
        });
        ActionDef S(ActionDef a) => a.Text("session", "Sitzung", "Session", true, "%CmdSession%");
        S(g.Add("write", "In CMD-Sitzung schreiben", "Write to CMD session")).Text("command", "Befehl", "Command", true).Bool("enter", "Eingabetaste senden", "Send Enter after command", true).Do(c => c.Handle<CmdRef>("session").Write(c.Text("command") + (c.Bool("enter") ? "\r\n" : "")));
        S(g.Add("read", "Aus CMD-Sitzung lesen", "Read from CMD session")).Num("settle", "Warten, bis so lange nichts mehr kommt (s)", "Wait until silent for (s)", "0.5").Out("CmdOutput", "Ausgabe", "Output").Do(async c =>
        {
            var s = c.Handle<CmdRef>("session"); var sb = new StringBuilder();
            while (true) { await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(c.Num("settle"), 0.05, 60)), c.Ct); var t = s.Read(); if (t.Length == 0) break; sb.Append(t); }
            c.Out("CmdOutput", sb.ToString().ReplaceLineEndings("\n").Trim('\n'));
        });
        S(g.Add("wait", "Auf Text in CMD-Sitzung warten", "Wait for text on CMD session")).Text("text", "Text", "Text", true).Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30").Do(c => { var s = c.Handle<CmdRef>("session"); var t = c.Text("text"); return c.WaitFor(() => Task.FromResult(s.Seen(t)), c.Num("timeout"), 100); });
        S(g.Add("close", "CMD-Sitzung schließen", "Close CMD session")).Do(c => c.Handle<CmdRef>("session").DisposeAsync().AsTask());
    }
}
