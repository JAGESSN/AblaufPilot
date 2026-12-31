using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;

namespace AblaufPilot.Actions;

/// <summary>
/// A command prompt that stays open between steps. Its input is a pipe, so prompts, choice and interactive programs get their answers.
/// From a pipe cmd reads commands byte by byte and loses every non-ASCII character, but "set /p" reads whole lines. So such characters
/// go into a variable first and the command refers to it. Programs and "set /p" itself get the text as it is; how much the
/// waiting reader asks for tells who it is.
/// </summary>
public sealed partial class CmdRef : IProps, IAsyncDisposable
{
    internal const int Max = 10_000_000;
    const int Longest = 8190; // cmd runs the rest of a longer line as the next command
    const int Portion = 4001; // an odd size, so that our own waiting read is recognised
    readonly Process _p;
    readonly AnonymousPipeServerStream _in = new(PipeDirection.Out, HandleInheritability.Inheritable), _out = new(PipeDirection.In, HandleInheritability.Inheritable);
    readonly StringBuilder _todo = new(); // written, but not sent yet
    readonly StringBuilder _buf = new();
    readonly StringBuilder _new = new(); // since the last write
    readonly StringBuilder _tail = new(); // since the last line that was sent
    StringBuilder? _aside; // while variables are set, so that their prompts do not show up
    long _wrote;
    bool _noPrompt;
    Task? _probe;
    volatile bool _done;
    volatile string? _error; // for the next action, because sending happens later
    volatile bool _busy; // a line has left _todo, but may not have been read yet
    readonly CmdWindow? _window;
    readonly CancellationToken _ct;
    public string Kind => L.T("CMD-Sitzung", "CMD session");
    public IReadOnlyDictionary<string, object?> Props => new Obj { ["ProcessId"] = (double)_p.Id, ["Running"] = !_p.HasExited };
    public CmdRef(string dir, string window = "hidden", CancellationToken ct = default)
    {
        _ct = ct;
        if (window != "hidden") _window = new(dir, window == "min");
        _p = Native.StartPiped(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /q /k chcp 65001>nul&if not defined PYTHONIOENCODING set PYTHONIOENCODING=utf-8", dir, _in.ClientSafePipeHandle, _out.ClientSafePipeHandle);
        _ = Pump();
        new Thread(SendAll) { IsBackground = true, Name = "CMD" }.Start();
    }
    async Task Pump()
    {
        var raw = new byte[Portion]; var b = new char[Portion + 1]; var utf8 = ConsoleText.Utf8.GetDecoder();
        try
        {
            for (int n; (n = await _out.ReadAsync(raw)) > 0;) lock (_buf)
            {
                n = utf8.GetChars(raw, 0, n, b, 0);
                Cut(_tail.Append(b, 0, n), 4096);
                if (_aside is not null) _aside.Append(b, 0, n); else Add(b.AsSpan(0, n));
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
    }
    void Add(ReadOnlySpan<char> t) { _window?.Show(t.ToString()); Cut(_buf.Append(t), 2 * Max); Cut(_new.Append(t), 1_000_000); }
    static void Cut(StringBuilder b, int max) { if (b.Length > max) b.Remove(0, b.Length - max / 2); }
    public void Write(string s, IEnumerable<string>? secrets = null)
    {
        if (secrets is not null) _window?.Hide(secrets);
        if (_p.HasExited) throw new FlowException(L.T("Die CMD-Sitzung ist beendet.", "The CMD session has ended."));
        Check();
        lock (_buf) _new.Clear(); // before sending, so that a quick answer is not lost
        lock (_todo) { _todo.Append(s.Replace("\r\n", "\n").Replace('\r', '\n')); _wrote = Stopwatch.GetTimestamp(); Monitor.Pulse(_todo); }
        // Only the reader decides whether a line is too long. Usually that is known at once.
        if (s.Split('\n').Any(l => l.Length + (Ascii(l) ? 0 : 24 * l.Count(c => c == '%')) > Longest)) { Until(() => { lock (_todo) return _todo.Length == 0; }, 2000); Check(); }
    }
    void Check() { if (_error is { } e) { _error = null; throw new FlowException(e); } }
    public string Read() { Check(); lock (_buf) { var s = _buf.ToString(); _buf.Clear(); return s; } }
    /// <summary>Whether the text came since the last write. The command itself never appears, cmd does not echo it.</summary>
    public bool Seen(string t) { Check(); lock (_buf) return _new.ToString().Contains(t, StringComparison.OrdinalIgnoreCase); }
    int _tries;
    /// <summary>Brings the window to the front, once it is there. False while that has not worked yet. It gives up after three attempts, because the user may be working elsewhere.</summary>
    public bool Front()
    {
        if (_window is null or { Closed: true }) return true;
        if (_window.Handle is not (not 0 and var h)) return false;
        UiActions.Focus(h);
        return Native.GetForegroundWindow() == h || ++_tries == 3;
    }
    /// <summary>Ends the session together with its window.</summary>
    public async Task Close() { _window?.Close(); await DisposeAsync(); }
    /// <summary>All commands have been run, or a program waits for an answer nobody will give.</summary>
    bool Idle() { lock (_todo) if (_busy || _todo.ToString().Contains('\n')) return false; return Ask(ms: 700) != Who.Nobody; }
    /// <summary>The end of the flow. The window stays, and what was written last is still run where the user can see it.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_done) return;
        if (_window is { Closed: false }) await Task.Run(() => Until(() => _ct.IsCancellationRequested || _p.HasExited || _window.Closed || Idle(), 30_000));
        // The window goes on with a prompt of its own.
        if (_window is not null && Prompt() is { } last) _window.Show("\r" + new string(' ', last.Length) + "\r");
        lock (_todo) { _done = true; Monitor.Pulse(_todo); }
        try { if (!_p.HasExited) { _p.Kill(true); await _p.WaitForExitAsync(); } } catch (InvalidOperationException) { }
        _in.DisposeLocalCopyOfClientHandle(); _out.DisposeLocalCopyOfClientHandle(); _in.Dispose(); _out.Dispose(); _p.Dispose();
        if (_window is not null) await _window.End();
    }

    // Input ---------------------------------------------------------------
    enum Who { Nobody, Cmd, Program, Key }

    void SendAll()
    {
        try { while (!_done) SendNext(); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { /* the session has ended */ }
    }
    /// <summary>Returns when it has been read. One line at a time, because "set /p" takes everything there is and drops what follows the first line.</summary>
    void Send(string t) { lock (_buf) _tail.Clear(); _in.Write(Encoding.UTF8.GetBytes(t.Replace("\n", "\r\n"))); _in.WaitForPipeDrain(); }
    void Send(string t, int taken) { lock (_todo) _todo.Remove(0, taken); Send(t); }
    /// <summary>Waits for more text, at most until that many ms after the last write (-1: without end). False when none came.</summary>
    bool More(int have, int ms)
    {
        lock (_todo)
        {
            while (_todo.Length == have && !_done)
            {
                var left = ms < 0 ? Timeout.Infinite : Math.Max(0, ms - (int)Stopwatch.GetElapsedTime(_wrote).TotalMilliseconds);
                if (left == 0) return false;
                Monitor.Wait(_todo, left);
            }
            return true;
        }
    }
    static bool Until(Func<bool> cond, int ms = int.MaxValue)
    {
        for (var t0 = Stopwatch.GetTimestamp(); !cond();)
        {
            var t = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            if (t > ms) return false;
            if (t < 20) Thread.Yield(); else Thread.Sleep(t < 1000 ? 1 : 15);
        }
        return true;
    }
    void SendNext()
    {
        More(0, -1);
        string t; lock (_todo) t = _todo.ToString();
        var n = t.IndexOf('\n') + 1;
        if (_done) return;
        if (n == 0)
        {
            // Perhaps the rest of the line is on its way. cmd needs the whole line anyway, a waiting program does not.
            if (More(t.Length, 200)) return;
            var who = Ask(t.Length);
            if (who == Who.Cmd) More(t.Length, -1); else if (who != Who.Nobody) Answer(who, t);
            return;
        }
        var line = t[..n];
        // In the window a command has to stand behind its prompt, so it waits for the one before it.
        if (_window is null && Ascii(line) && !Opens(line) && !TooLong(line)) { Command(line); return; }
        var reader = Ask();
        if (reader != Who.Cmd) { Answer(reader, line); return; }
        // A block is parsed as a whole, so its characters must be there before its first line. cmd does nothing before its end either.
        while (Opens(t[..n]) && !_done)
        {
            if (t.IndexOf('\n', n) + 1 is > 0 and var next) n = next;
            else if (More(t.Length, -1)) lock (_todo) t = _todo.ToString();
        }
        if (_done) return;
        Command(t[..n]);
    }
    void Command(string line)
    {
        var cmd = Ascii(line) || TooLong(line) ? line : Store(line);
        if (TooLong(cmd))
        {
            // What was written after it may depend on it.
            lock (_todo) { _error = L.T("Die Zeile ist zu lang für cmd (höchstens 8190 Zeichen, weniger mit vielen %Variablen% zwischen Umlauten). Sie wurde nicht ausgeführt.", "The line is too long for cmd (at most 8190 characters, fewer with many %variables% between special characters). It was not run."); _todo.Clear(); }
            return;
        }
        if (NoPrompt().IsMatch(line)) _noPrompt = true; else if (PromptBack().IsMatch(line)) _noPrompt = false;
        Echo(line);
        _busy = true; Send(cmd, line.Length); _busy = false;
    }
    /// <summary>cmd does not echo what comes out of a pipe, so the window gets it from here.</summary>
    void Echo(string t) { lock (_buf) _window?.Show(t); }
    void Answer(Who who, string t)
    {
        // pause and the questions of cmd itself take a single byte and leave the rest to cmd. Any key will do for pause, and no answer has an umlaut.
        var all = who != Who.Key || t[0] > 127 && Children(p => p.ProcessName != "conhost");
        Echo(all ? t : t[..1]);
        _busy = true;
        if (all) Send(t, t.Length);
        else if (t[0] < 128) Send(t[..1], 1);
        else Send("?", char.IsSurrogatePair(t, 0) ? 2 : 1);
        _busy = false;
    }

    /// <summary>Who waits for input? cmd reads commands byte by byte, "set /p" and most programs ask for more at once.</summary>
    /// <param name="unfinished">Length of a line without its end. Nobody is the answer when more of it comes.</param>
    Who Ask(int unfinished = 0, int ms = int.MaxValue)
    {
        var res = Who.Nobody; long one = 0, none = 0;
        Until(() =>
        {
            if (_done) return true;
            if (unfinished > 0) lock (_todo) if (_todo.Length != unfinished) return true;
            var wanted = Native.Wanted(_in.SafePipeHandle);
            if (wanted > 1) { res = Who.Program; return true; }
            if (wanted == 1)
            {
                none = 0; if (one == 0) one = Stopwatch.GetTimestamp();
                // Whoever waits has written its question before, but we may not have read it yet. A program in the background can write all the time.
                if (Native.Wanted(_out.ClientSafePipeHandle) != Portion && Stopwatch.GetElapsedTime(one).TotalMilliseconds < 500) return false;
                if (Prompt() is not null || _noPrompt && !Asks()) { res = Who.Cmd; return true; }
                res = Who.Key; return true; // choice, pause or another program that reads single characters
            }
            one = 0; if (none == 0) none = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(none).TotalMilliseconds < 300) return false;
            // Some programs, such as Node.js, wait with an empty read. It locks the reading end for everybody, also for this question.
            if (_probe is not { IsCompleted: false }) _probe = Task.Run(() => { try { Native.Wanted(_in.ClientSafePipeHandle); } catch (Exception e) when (e is IOException or ObjectDisposedException) { } });
            if ((_probe.Wait(100) || Native.Wanted(_in.SafePipeHandle) > 0) && !Polls()) { none = 0; return false; }
            res = Who.Program; return true;
        }, ms);
        return res;
    }
    /// <summary>Git Bash and other Cygwin programs never wait in the pipe, they only look from time to time.</summary>
    bool Polls() => Children(p => p.Modules.Cast<ProcessModule>().Any(m => m.ModuleName is "msys-2.0.dll" or "cygwin1.dll"));
    bool Children(Func<Process, bool> any) => Native.Children(_p.Id).Any(id =>
    {
        try { using var p = Process.GetProcessById(id); return any(p); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    });
    /// <summary>The prompt cmd has shown since the last line, null when there is none.</summary>
    string? Prompt() { lock (_buf) { var t = _tail.ToString(); return t.EndsWith('>') ? t[(t.LastIndexOf('\n') + 1)..] : null; } }

    /// <summary>After "echo off" cmd waits without a prompt. pause and questions such as "(J/N)? " or "[J,N]?" end like this.</summary>
    bool Asks() { lock (_buf) return Question().IsMatch(_tail.ToString()); }

    /// <summary>Puts the non-ASCII parts into variables of the session and returns the command that uses them. cmd replaces them before it looks at the command.</summary>
    string Store(string text)
    {
        var parts = new List<StringBuilder>(); var names = new List<string>(); var set = 0; var known = new Dictionary<string, bool>();
        var prompt = Prompt(); var shown = 0; var sent = new List<string>();
        // In pieces of 900 bytes, because "set /p" reads 1023.
        string Keep(string s)
        {
            var res = "";
            for (int i = 0, n; i < s.Length; i += n)
            {
                if (parts.Count == set || Encoding.UTF8.GetByteCount(parts[^1].ToString()) > 890) parts.Add(new("x"));
                var room = 900 - Encoding.UTF8.GetByteCount(parts[^1].ToString());
                for (n = 0; i + n < s.Length;) { var r = Rune.GetRuneAt(s, i + n); if ((room -= r.Utf8SequenceLength) < 0) break; n += r.Utf16SequenceLength; }
                parts[^1].Append(s, i, n); res += $"%APTEXT{parts.Count - 1}:~{parts[^1].Length - n},{n}%";
            }
            return res;
        }
        bool Run(string s) { Send(s + "\n"); sent.Add(s); shown++; return Ask(ms: 10_000) == Who.Cmd; }
        bool SetParts()
        {
            for (; set < parts.Count; set++)
            {
                Send($"set /p APTEXT{set}=\n"); sent.Add($"set /p APTEXT{set}=");
                if (!Until(() => _done || Native.Wanted(_in.SafePipeHandle) > 1, 10_000) || !Run(parts[set] + "x")) return false;
            }
            return true;
        }
        bool IsVariable(string s) => known.TryGetValue(s, out var res) ? res : known[s] = Defined(s);
        bool Defined(string s)
        {
            if (!Variable().IsMatch(s)) return false;
            var name = s.Split(':')[0]; int before; lock (_buf) before = _aside!.Length;
            if (!Ascii(name)) { name = Keep(name); if (!SetParts()) return false; }
            // Only out of %a "if defined" takes a name with spaces as a whole. Unlike "call" this keeps the error code.
            if (!Run($"for /f \"delims= eol=\" %a in (\"{name}\") do @if defined %a echo APYES")) return false;
            lock (_buf) return _aside.ToString(before, _aside.Length - before).Replace("echo APYES", "").Contains("APYES");
        }
        // cmd pairs percent signs from left to right. One closes the name before it if that is a variable, otherwise it stays and begins the next name.
        string Line(string s)
        {
            var part = s.Split('%'); var isVar = new bool[part.Length];
            for (var i = 1; i < part.Length - 1; i++) isVar[i] = !Ascii(part[i]) && IsVariable(part[i]);
            var last = Array.LastIndexOf(isVar, true);
            for (var i = 1; i <= last; i++) if (isVar[i] |= i < last && Ascii(part[i]) && IsVariable(part[i])) isVar[++i] = false;
            var res = new StringBuilder();
            for (var i = 0; i < part.Length; i++)
            {
                if (i > 0) res.Append('%');
                if (Ascii(part[i])) res.Append(part[i]);
                else if (!isVar[i]) res.Append(Keep(part[i]));
                else { names.Add(Keep($"%{part[i]}%")); res.Append($"APVAR{names.Count - 1}:~1"); }
            }
            return res.ToString();
        }
        lock (_buf) _aside = new();
        try
        {
            var cmd = string.Join('\n', text.Split('\n').Select(Line));
            if (!SetParts()) return text;
            // The name of a variable cannot come out of another one, but "call" reads a line twice. It resets the error code.
            if (names.Count > 0 && !Run("set APCODE=%errorlevel%")) return text;
            for (var i = 0; i < names.Count; i++) if (!Run($"call set \"APVAR{i}=x{names[i]}\"")) return text;
            if (names.Count > 0 && !Run("if not %APCODE%==0 cmd /c exit %APCODE%")) return text;
            return cmd;
        }
        finally
        {
            lock (_buf)
            {
                var t = _aside!.ToString(); _aside = null;
                foreach (var x in sent.Append("APYES")) t = t.Replace(x + "\r\n", ""); // a cmd started inside the session echoes its commands
                if (prompt is not null) for (var again = "\r\n" + prompt; shown > 0 && t.IndexOf(again, StringComparison.Ordinal) is >= 0 and var i; shown--) t = t.Remove(i, again.Length);
                Add(t);
            }
        }
    }
    static bool TooLong(string s) => s.Split('\n').Any(l => l.Length > Longest);
    static bool Ascii(string s) => System.Text.Ascii.IsValid(s);
    /// <summary>Whether cmd would ask for more lines.</summary>
    static bool Opens(string s)
    {
        var depth = 0; var i = 0;
        // Each round is one command. Only a bracket at its beginning opens a block, the one in "echo (" is text.
        while (i < s.Length)
        {
            i += Before().Match(s, i).Length;
            if (i < s.Length && s[i] == '(') { depth++; i++; continue; }
            if (i < s.Length && s[i] == ')' && depth > 0) { depth--; i++; if (Again().Match(s, i) is { Success: true } m) { i += m.Length; continue; } }
            var comment = Comment().IsMatch(s, i); var quoted = false;
            for (; i < s.Length; i++)
            {
                if (s[i] == '\n' || !quoted && !comment && s[i] is '&' or '|') { i++; break; }
                if (comment) continue;
                if (s[i] == '"') quoted = !quoted;
                else if (quoted) continue;
                else if (s[i] == ')' && depth > 0) break;
                else if (s[i] == '^' && ++i == s.Length - 1 && s[i] == '\n') return true;
            }
        }
        return depth > 0;
    }
    /// <summary>What may stand before a command: "if" with its condition and "for" up to its list.</summary>
    [GeneratedRegex(@"\G(?:[\s@,;=]+|if[ \t]+(?:/i[ \t]+)?(?:not[ \t]+)?(?:(?:exist|defined|errorlevel|cmdextversion)[ \t]+(?:""[^""\n]*""|\^.|[^\s""=^])+|(?:""[^""\n]*""|\^.|[^\s""=^])+[ \t]*==[ \t]*(?:""[^""\n]*""|\^.|[^\s""=^])+|(?:""[^""\n]*""|\^.|[^\s""=^])+[ \t]+(?:equ|neq|lss|leq|gtr|geq)[ \t]+(?:""[^""\n]*""|\^.|[^\s""=^])+)[ \t]+|for[ \t][^\n]*?%\S[ \t]+in[ \t]*(?=\())*", RegexOptions.IgnoreCase)] private static partial Regex Before();
    [GeneratedRegex(@"\G[ \t]*(?:do|else)\b", RegexOptions.IgnoreCase)] private static partial Regex Again();
    [GeneratedRegex(@"\G(?:rem\b|:)", RegexOptions.IgnoreCase)] private static partial Regex Comment();
    [GeneratedRegex(@"\becho\s+off\b|^\s*@?prompt\b", RegexOptions.IgnoreCase)] private static partial Regex NoPrompt();
    [GeneratedRegex(@"(\. \. \. |[?)] |\): |\]\?)\z")] private static partial Regex Question();
    [GeneratedRegex(@"\becho\s+on\b", RegexOptions.IgnoreCase)] private static partial Regex PromptBack();
    [GeneratedRegex(@"^[^""&|<>^:=]+(:(~\s*-?\d*\s*(,\s*-?\d*\s*)?|[^""&|<>^=]+=[^""&|<>^]*))?$")] private static partial Regex Variable();
}

/// <summary>
/// Shows a session in a console window. The session itself stays on its pipes, so reading and waiting work as without a window.
/// After the flow the window is an ordinary command prompt.
/// </summary>
sealed class CmdWindow
{
    readonly System.Threading.Channels.Channel<string> _text = System.Threading.Channels.Channel.CreateBounded<string>(new System.Threading.Channels.BoundedChannelOptions(20_000) { FullMode = System.Threading.Channels.BoundedChannelFullMode.DropOldest }); // selected text stops the window, never the session
    readonly NamedPipeServerStream _pipe;
    readonly Process _p;
    readonly Task _run;
    readonly HashSet<string> _secrets = [];
    public bool Closed => _p.HasExited;
    public nint Handle { get { _p.Refresh(); return _p.HasExited ? 0 : _p.MainWindowHandle is not 0 and var h ? h : Native.Consoles().FirstOrDefault(x => x.Pid == _p.Id).Window; } }
    public CmdWindow(string dir, bool small)
    {
        var name = "AblaufPilot-CMD-" + Guid.NewGuid().ToString("N");
        _pipe = new(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        // Keys pressed while the flow runs must not become commands afterwards.
        var read = $"$p=[IO.Pipes.NamedPipeClientStream]::new('.','{name}','In');$p.Connect(10000);$r=[IO.StreamReader]::new($p);$b=[char[]]::new(4096);while(($n=$r.Read($b,0,4096)) -gt 0){{[Console]::Write($b,0,$n)}};while([Console]::KeyAvailable){{[void][Console]::ReadKey($true)}}";
        try { _p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /k \"chcp 65001>nul&\"{ps}\" -NoProfile -Command \"{read}\"\"") { WorkingDirectory = dir, UseShellExecute = true, WindowStyle = small ? ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal })!; }
        catch { _pipe.Dispose(); throw; }
        _run = Task.Run(Run);
    }
    async Task Run()
    {
        try
        {
            using (var t = new CancellationTokenSource(30_000)) await _pipe.WaitForConnectionAsync(t.Token);
            await foreach (var s in _text.Reader.ReadAllAsync()) await _pipe.WriteAsync(Encoding.UTF8.GetBytes(s));
            _pipe.WaitForPipeDrain();
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException) { /* the user has closed the window */ }
        finally { _text.Writer.TryComplete(); _pipe.Dispose(); }
    }
    public void Hide(IEnumerable<string> secrets) { lock (_secrets) _secrets.UnionWith(secrets.Where(s => s.Length > 0)); }
    public void Show(string s)
    {
        lock (_secrets) foreach (var x in _secrets.OrderByDescending(x => x.Length)) s = x.Length > 3 ? s.Replace(x, "••••••") : Regex.Replace(s, $@"(?<![\p{{L}}\d]){Regex.Escape(x)}(?![\p{{L}}\d])", "••••••");
        _text.Writer.TryWrite(s.Replace("\r\n", "\n").Replace("\n", "\r\n").Replace("\f", "\x1b[2J\x1b[H")); // cls
    }
    /// <summary>Everything is shown before the program may end.</summary>
    public async Task End() { _text.Writer.TryComplete(); await Task.WhenAny(_run, Task.Delay(5000)); }
    public void Close() { try { _p.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
}

/// <summary>UTF-8, except for programs such as ping that keep to the old code page of Windows whatever the console is set to. Their bytes are no valid UTF-8.</summary>
sealed class ConsoleText : DecoderFallback
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern int GetOEMCP();
    static readonly Encoding Old = Encoding.GetEncoding(GetOEMCP());
    public static readonly Encoding Utf8 = Encoding.GetEncoding("utf-8", EncoderFallback.ReplacementFallback, new ConsoleText());
    public override int MaxCharCount => 4;
    public override DecoderFallbackBuffer CreateFallbackBuffer() => new Buffer();
    sealed class Buffer : DecoderFallbackBuffer
    {
        string _s = ""; int _at;
        public override int Remaining => _s.Length - _at;
        public override bool Fallback(byte[] bytes, int index) { _s = Old.GetString(bytes); _at = 0; return _s.Length > 0; }
        public override char GetNextChar() => _at < _s.Length ? _s[_at++] : '\0';
        public override bool MovePrevious() { if (_at == 0) return false; _at--; return true; }
        public override void Reset() { _s = ""; _at = 0; }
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
        g.Add("powershell", "PowerShell-Skript ausführen", "Run PowerShell script").Script("Get-Date").Find("freier speicher speicherplatz festplatte laufwerk frei arbeitsspeicher akku disk drive free space ram battery").Do(c => Run(c, Sys(@"WindowsPowerShell\v1.0\powershell.exe"),
            f => ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", $"[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ProgressPreference='SilentlyContinue'; & '{f.Replace("'", "''")}'; exit $LASTEXITCODE"], ".ps1", new UTF8Encoding(true), new UTF8Encoding(false)));
        g.Add("cmd", "DOS-Befehl ausführen", "Run DOS command").Script("dir").Find("cmd batch").Do(c => Run(c, Sys("cmd.exe"), f => ["/d", "/c", f], ".cmd", new UTF8Encoding(false), ConsoleText.Utf8, "@echo off\r\nchcp 65001>nul\r\n"));
        g.Add("vbs", "VBScript ausführen", "Run VBScript").Script("WScript.Echo \"Hallo\"").Do(c => Wsh(c, "VBScript", "vbscript.dll", ".vbs"));
        g.Add("js", "JScript ausführen", "Run JavaScript").Script("WScript.Echo(\"Hallo\");").Find("javascript").Do(c => Wsh(c, "JScript", "jscript.dll", ".js"));
        g.Add("python", "Python-Skript ausführen", "Run Python script").Script("print(\"Hallo\")").P("python", "file", "Python-Programm (leer = automatisch)", "Python program (empty = automatic)").Do(c => Run(c, Python(c.Text("python").Length > 0 ? c.Path("python") : ""), f => [f], ".py", new UTF8Encoding(false), Encoding.UTF8));

        g = r.Group("cmd", "CMD-Sitzung", "CMD session", "square-terminal");
        g.Add("open", "CMD-Sitzung öffnen", "Open CMD session").P("folder", "folder", "Arbeitsordner (leer = Flow-Ordner)", "Working folder (empty = flow folder)").Enum("window", "Fenster", "Window", "front|Im Vordergrund|In the foreground", "min|Minimiert|Minimized", "hidden|Unsichtbar|Hidden").Find("terminal konsole eingabeaufforderung console command prompt").Out("CmdSession", "Sitzung", "Session").Do(async c =>
        {
            var d = c.Text("folder").Length > 0 ? c.Path("folder") : c.Runner.Host.FlowDir(c.Runner.Flow.Name);
            if (!Directory.Exists(d)) throw new FlowException(L.T($"Ordner nicht gefunden: {d}", $"Folder not found: {d}"));
            var s = new CmdRef(d, c.Text("window"), c.Ct); c.Runner.Own(s); c.Out("CmdSession", s);
            if (c.Text("window") == "front") await c.Until(() => Task.FromResult(s.Front()), 5, 200);
        });
        ActionDef S(ActionDef a) => a.Text("session", "Sitzung", "Session", true, "%CmdSession%");
        S(g.Add("write", "In CMD-Sitzung schreiben", "Write to CMD session")).Text("command", "Befehl", "Command", true).Bool("enter", "Eingabetaste senden", "Send Enter after command", true).Do(c => c.Handle<CmdRef>("session").Write(c.Text("command") + (c.Bool("enter") ? "\r\n" : ""), Val.Pieces(c.Value("command"))));
        S(g.Add("read", "Aus CMD-Sitzung lesen", "Read from CMD session")).Num("settle", "Warten, bis so lange nichts mehr kommt (s)", "Wait until silent for (s)", "0.5").Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "300").Out("CmdOutput", "Ausgabe", "Output").Do(async c =>
        {
            var s = c.Handle<CmdRef>("session"); var sb = new StringBuilder();
            var t0 = Stopwatch.GetTimestamp(); var max = c.Num("timeout");
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(c.Num("settle"), 0.05, 60)), c.Ct);
                var t = s.Read(); if (t.Length == 0) break;
                sb.Append(t);
                // A program that writes without end: what is there counts, the rest is for the next read.
                if (sb.Length >= CmdRef.Max || max > 0 && Stopwatch.GetElapsedTime(t0).TotalSeconds >= max) { c.Log(L.T("Die Sitzung schreibt immer weiter. Gelesen wurde, was bis jetzt da war.", "The session keeps writing. What had arrived so far was read."), "warn"); break; }
            }
            c.Out("CmdOutput", sb.ToString().ReplaceLineEndings("\n").Trim('\n'));
        });
        S(g.Add("wait", "Auf Text in CMD-Sitzung warten", "Wait for text on CMD session")).Text("text", "Text", "Text", true).Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30").Do(c => { var s = c.Handle<CmdRef>("session"); var t = c.Text("text"); return c.WaitFor(() => Task.FromResult(s.Seen(t)), c.Num("timeout"), 100); });
        S(g.Add("close", "CMD-Sitzung schließen", "Close CMD session")).Do(c => c.Handle<CmdRef>("session").Close());
    }
}
