using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AblaufPilot.Actions;

/// <summary>
/// The session with a window: a real console, so programs that talk to the user work in it, and the user can type as well as the flow.
/// It is the classic console host, because Windows Terminal lets others only see the lines that are on the screen.
/// A process can belong to one console only and ends with it. So a helper, the program itself with "console", does the typing and reading.
/// </summary>
sealed class Terminal : CmdRef
{
    readonly Process _host, _cmd, _helper;
    readonly nint _window;
    readonly object _one = new();
    string _written = ""; long _at;
    Terminal(Process host, Process cmd, Process helper, nint window) { _host = host; _cmd = cmd; _helper = helper; _window = window; }
    public override IReadOnlyDictionary<string, object?> Props => new Obj { ["ProcessId"] = (double)_cmd.Id, ["Running"] = !_cmd.HasExited };

    public static async Task<Terminal> Open(string dir, bool small, CancellationToken ct)
    {
        var host = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "conhost.exe"), $"\"{Path.Combine(Environment.SystemDirectory, "cmd.exe")}\" /d /k rem") { WorkingDirectory = dir, UseShellExecute = true, WindowStyle = small ? ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal })!;
        Process? cmd = null, helper = null;
        try
        {
            for (var t0 = Stopwatch.GetTimestamp(); cmd is null; await Task.Delay(20, ct))
            {
                if (host.HasExited || Stopwatch.GetElapsedTime(t0).TotalSeconds > 15) throw Failed();
                foreach (var id in Native.Children(host.Id)) try { if (Process.GetProcessById(id) is { ProcessName: "cmd" } p) { cmd = p; break; } } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
            }
            // In the program that is the program itself, in tests it lies beside them.
            var self = Environment.ProcessPath is { } own && Path.GetFileName(own).StartsWith("AblaufPilot", StringComparison.OrdinalIgnoreCase) ? own : Path.Combine(AppContext.BaseDirectory, "AblaufPilot.exe");
            if (!File.Exists(self)) throw Failed();
            helper = Process.Start(new ProcessStartInfo(self, ["console", cmd.Id.ToString()]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!;
            var first = await helper.StandardOutput.ReadLineAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(30), ct);
            if (!long.TryParse(first, out var window)) throw Failed();
            return new(host, cmd, helper, (nint)window);
        }
        catch
        {
            foreach (var p in new[] { helper, host }) End(p);
            throw;
        }
    }
    static FlowException Failed() => new(L.T("Das Fenster der CMD-Sitzung ließ sich nicht öffnen.", "The window of the CMD session could not be opened."));
    static FlowException Ended() => new(L.T("Die CMD-Sitzung ist beendet.", "The CMD session has ended."));
    static void End(Process? p) { try { p?.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } }

    /// <summary>Windows may refuse, for example while the user types elsewhere. Then it stays behind.</summary>
    public void Front() { for (var i = 0; i < 3 && _window != 0 && Native.GetForegroundWindow() != _window; i++) UiActions.Focus(_window); }

    /// <summary>One question, one line as the answer. null when the console is gone.</summary>
    string? Ask(string what)
    {
        lock (_one) try { _helper.StandardInput.WriteLine(what); _helper.StandardInput.Flush(); return _helper.StandardOutput.ReadLine() is { } s ? Pack.Open(s) : null; }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { return null; }
    }
    public override void Write(string s)
    {
        s = s.Replace("\r\n", "\n").Replace('\r', '\n');
        if (s.Split('\n').Any(l => l.Length > 8190)) throw new FlowException(L.T("Die Zeile ist zu lang für cmd (höchstens 8190 Zeichen).", "The line is too long for cmd (at most 8190 characters)."));
        _written = s; _at = Stopwatch.GetTimestamp();
        if (Ask("w" + Pack.Close(s)) is null) throw Ended();
    }
    public override string Read() => Ask("r") ?? "";
    /// <summary>Whether the text came since the last write. What was typed is on the screen too, but does not count.</summary>
    public override bool Seen(string t)
    {
        var s = Ask("s") ?? throw Ended();
        foreach (var l in _written.Split('\n').Where(l => l.Trim().Length > 0))
            if (s.IndexOf(l, StringComparison.Ordinal) is >= 0 and var i) s = s.Remove(i, l.Length);
            else if (Stopwatch.GetElapsedTime(_at).TotalSeconds < 1) return false; // not there yet; a password never appears
        return s.Contains(t, StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>The window belongs to the user from now on, with everything that runs in it.</summary>
    public override async ValueTask DisposeAsync()
    {
        try { _helper.StandardInput.Close(); await _helper.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
        catch (TimeoutException) { End(_helper); }
    }
    public override async Task Close() { await DisposeAsync(); End(_cmd); End(_host); }
}

static class Pack
{
    public static string Close(string s) => Convert.ToBase64String(Encoding.Unicode.GetBytes(s));
    public static string Open(string s) => Encoding.Unicode.GetString(Convert.FromBase64String(s));
}

/// <summary>The helper's side: belongs to the console of the given program, types into it and reads its text.</summary>
public static unsafe class ConsoleHelper
{
    [StructLayout(LayoutKind.Sequential)] struct COORD { public short X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public short Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct INFO { public COORD Size, Cursor; public ushort Attributes; public RECT Window; public COORD Max; }
    [StructLayout(LayoutKind.Sequential)] struct CELL { public char Char; public ushort Attributes; }
    [StructLayout(LayoutKind.Explicit, Size = 20)] struct KEY { [FieldOffset(0)] public ushort Type; [FieldOffset(4)] public int Down; [FieldOffset(8)] public ushort Repeat; [FieldOffset(10)] public ushort Code; [FieldOffset(12)] public ushort Scan; [FieldOffset(14)] public char Char; [FieldOffset(16)] public uint State; }
    [DllImport("kernel32.dll")] static extern bool FreeConsole();
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
    [DllImport("kernel32.dll")] static extern nint GetConsoleWindow();
    [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(nint handler, bool add);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateFileW(string name, uint access, uint share, nint security, uint how, uint flags, nint template);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll")] static extern bool GetConsoleScreenBufferInfo(nint h, out INFO i);
    [DllImport("kernel32.dll")] static extern bool SetConsoleScreenBufferSize(nint h, COORD size);
    [DllImport("kernel32.dll")] static extern bool ReadConsoleOutputW(nint h, CELL* cells, COORD size, COORD at, ref RECT from);
    [DllImport("kernel32.dll")] static extern bool WriteConsoleInputW(nint h, KEY* keys, int count, out int written);

    /// <summary>A place in the text. The lines above it find it again when the buffer has moved up; after cls they are gone.</summary>
    sealed record Mark(int Row, int Column, string[] Above);

    public static int Run(int pid)
    {
        // Ctrl+C is meant for the program in the window, not for this one.
        FreeConsole();
        var there = false;
        for (var i = 0; i < 100 && !(there = AttachConsole(pid)); i++) Thread.Sleep(50);
        if (!there) return 1;
        SetConsoleCtrlHandler(0, true);
        // The window only closes when nobody belongs to it any more.
        Process cmd; try { cmd = Process.GetProcessById(pid); } catch (ArgumentException) { return 1; }
        new Thread(() => { cmd.WaitForExit(); Environment.Exit(0); }) { IsBackground = true }.Start();
        using var input = new StreamReader(Console.OpenStandardInput()); using var output = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
        With(false, h => { if (GetConsoleScreenBufferInfo(h, out var b) && b.Size.Y < 9999) SetConsoleScreenBufferSize(h, new() { X = b.Size.X, Y = 9999 }); return ""; });
        output.WriteLine((long)GetConsoleWindow());
        Mark read = new(0, 0, []), wrote = read;
        while (input.ReadLine() is { Length: > 0 } line)
            output.WriteLine(Pack.Close(line[0] switch
            {
                'w' => With(false, h => { wrote = Here(h); return ""; }) + With(true, h => { Type(h, Pack.Open(line[1..])); return ""; }),
                'r' => With(false, h => { var s = Since(h, read); read = Here(h); return s; }),
                _ => With(false, h => Since(h, wrote, true)), // also what stands behind the cursor, such as a hint in an input line
            }));
        return 0;
    }
    static string With(bool keys, Func<nint, string> run)
    {
        // Opened each time, because a program can show a screen of its own.
        var h = CreateFileW(keys ? "CONIN$" : "CONOUT$", 0xC0000000, 3, 0, 3, 0, 0);
        if (h == -1) return "";
        try { return run(h); } finally { CloseHandle(h); }
    }
    static void Type(nint h, string s)
    {
        var keys = new List<KEY>();
        foreach (var c in s)
            foreach (var down in new[] { 1, 0 })
                keys.Add(new() { Type = 1, Down = down, Repeat = 1, Code = (ushort)(c == '\n' ? 13 : c == '\t' ? 9 : 0), Scan = (ushort)(c == '\n' ? 28 : c == '\t' ? 15 : 0), Char = c == '\n' ? '\r' : c });
        foreach (var part in keys.Chunk(1000)) fixed (KEY* p = part) WriteConsoleInputW(h, p, part.Length, out _);
    }
    static Mark Here(nint h)
    {
        if (!GetConsoleScreenBufferInfo(h, out var b)) return new(0, 0, []);
        var from = Math.Max(0, b.Cursor.Y - 3);
        return new(b.Cursor.Y, b.Cursor.X, [.. Rows(h, b, from, b.Cursor.Y - 1).Select(r => r.Text)]);
    }
    static string Since(nint h, Mark m, bool behind = false)
    {
        if (!GetConsoleScreenBufferInfo(h, out var b)) return "";
        var row = m.Row; var column = m.Column;
        for (; row >= m.Above.Length; row--) if (Rows(h, b, row - m.Above.Length, row - 1).Select(r => r.Text).SequenceEqual(m.Above)) break;
        if (row < m.Above.Length) row = column = 0;
        var s = new StringBuilder(); var i = row;
        foreach (var (text, full) in Rows(h, b, row, b.Cursor.Y, column, behind ? -1 : b.Cursor.X))
        {
            s.Append(text); if (i++ < b.Cursor.Y && !full) s.Append('\n');
        }
        return s.ToString();
    }
    /// <summary>The rows from first to last. Full: the text goes on in the next row. The last one ends at the cursor, if that is given.</summary>
    static IEnumerable<(string Text, bool Full)> Rows(nint h, INFO b, int first, int last, int column = 0, int cursor = -1)
    {
        var res = new List<(string, bool)>(); int width = b.Size.X; const int Step = 50;
        for (var y = first; y <= last; y += Step)
        {
            var n = Math.Min(Step, last - y + 1); var cells = new CELL[n * width];
            var r = new RECT { Left = 0, Top = (short)y, Right = (short)(width - 1), Bottom = (short)(y + n - 1) };
            fixed (CELL* p = cells) if (!ReadConsoleOutputW(h, p, new() { X = (short)width, Y = (short)n }, default, ref r)) break;
            for (var k = 0; k < n; k++)
            {
                var end = cursor >= 0 && y + k == last; var s = new StringBuilder();
                for (var x = y + k == first ? column : 0; x < (end ? cursor : width); x++)
                    if (cells[k * width + x] is var c && (c.Attributes & 0x200) == 0) s.Append(c.Char == '\0' ? ' ' : c.Char); // 0x200: the second half of a wide character
                res.Add((end ? s.ToString() : s.ToString().TrimEnd(' '), cells[(k + 1) * width - 1].Char is not (' ' or '\0')));
            }
        }
        return res;
    }
}
