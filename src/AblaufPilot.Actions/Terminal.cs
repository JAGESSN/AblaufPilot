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
        var host = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "conhost.exe"), $"\"{Path.Combine(Environment.SystemDirectory, "cmd.exe")}\" /d /k chcp 65001>nul&if not defined PYTHONIOENCODING set PYTHONIOENCODING=utf-8") { WorkingDirectory = dir, UseShellExecute = true, WindowStyle = small ? ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal })!;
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

    [DllImport("kernel32.dll")] static extern bool ReadConsoleOutputCharacterW(nint h, char* chars, int count, COORD at, out int read);
    [DllImport("kernel32.dll")] static extern bool ReadConsoleOutputAttribute(nint h, ushort* attributes, int count, COORD at, out int read);
    [DllImport("kernel32.dll")] static extern bool WriteConsoleOutputAttribute(nint h, ushort* attributes, int count, COORD at, out int written);

    /// <summary>
    /// A place in the text. Rows move up when the buffer is full and wrap anew when the window gets another width, and their text may repeat.
    /// So the lines above the place carry a number: the colours of four empty cells behind the text, where nobody sees them. After cls they are gone.
    /// Each kind of mark has its own cells: 1 is the last write, 0 and 2 take turns for the last read.
    /// </summary>
    sealed record Mark(int Kind, int Row, int Column, int Width, int Id);
    static int _id;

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
        Mark read = new(0, 0, 0, 0, 0), wrote = read;
        while (input.ReadLine() is { Length: > 0 } line)
            output.WriteLine(Pack.Close(line[0] switch
            {
                'w' => With(false, h => { if (GetConsoleScreenBufferInfo(h, out var b)) wrote = Here(h, b, 1); return ""; }) + With(true, h => { Type(h, Pack.Open(line[1..])); return ""; }),
                'r' => With(false, h => Since(h, ref read)),
                _ => With(false, h => GetConsoleScreenBufferInfo(h, out var b) && Cells(h, b, 0, b.Cursor.Y + 1) is { } all ? Text(all, b.Size.X, Find(all, b, wrote) ?? default, (b.Cursor.Y, b.Size.X)) : ""), // also what stands behind the cursor, such as a hint in an input line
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
    static Mark Here(nint h, INFO b, int kind)
    {
        do _id = _id + 1 & 0xFFF; while (_id % 0x111 == 0); // equal colours are no number
        var id = _id; var marked = false; var a = stackalloc ushort[4]; var from = Math.Max(0, b.Cursor.Y - 15);
        var cells = Cells(h, b, from, b.Cursor.Y - from);
        for (var y = from; y < b.Cursor.Y && cells is not null; y++)
        {
            var row = cells.AsSpan((y - from) * b.Size.X, b.Size.X); var x = Behind(row, kind); if (x < 0) continue;
            for (var i = 0; i < 4; i++) a[i] = (ushort)(row[x + i].Attributes & 0xFFF0 | (i == 3 ? b.Cursor.Y - y : id >> 4 * i) & 15);
            marked |= WriteConsoleOutputAttribute(h, a, 4, new() { X = (short)x, Y = (short)y }, out _);
        }
        return new(kind, b.Cursor.Y, b.Cursor.X, b.Size.X, marked ? id : 0);
    }
    /// <summary>Where the number of a line stands, -1 when the line is too long for it.</summary>
    static int Behind(ReadOnlySpan<CELL> row, int kind)
    {
        var x = row.Length; while (x > 0 && row[x - 1].Char is ' ' or '\0') x--;
        return (x += kind * 4) + 4 <= row.Length ? x : -1;
    }
    /// <summary>null when the place is gone.</summary>
    static (int Row, int Column)? Find(CELL[] all, INFO b, Mark m)
    {
        if (m.Id == 0) return m.Row <= b.Cursor.Y ? (m.Row, m.Column) : null;
        for (var y = b.Cursor.Y - 1; y >= 0; y--)
        {
            var row = all.AsSpan(y * b.Size.X, b.Size.X); var x = Behind(row, m.Kind); if (x < 0) continue;
            int up = row[x + 3].Attributes & 15, id = row[x].Attributes & 15 | (row[x + 1].Attributes & 15) << 4 | (row[x + 2].Attributes & 15) << 8;
            if (id != m.Id || up == 0) continue;
            var n = (up - 1) * m.Width + m.Column; // the rows in between wrap anew too
            return (y + 1 + n / b.Size.X, n % b.Size.X);
        }
        return null;
    }
    /// <summary>In one go, because the rows move while a program writes into a full buffer.</summary>
    static CELL[]? Cells(nint h, INFO b, int first, int count)
    {
        var cells = new CELL[count * b.Size.X]; if (count == 0) return cells;
        var r = new RECT { Left = 0, Top = (short)first, Right = (short)(b.Size.X - 1), Bottom = (short)(first + count - 1) };
        fixed (CELL* p = cells) if (!ReadConsoleOutputW(h, p, new() { X = b.Size.X, Y = (short)count }, default, ref r)) return null;
        if (!Array.Exists(cells, c => c.Char >= 0x1100)) return cells;
        // In UTF-8 Windows leaves out the second half of wide characters, and everything behind them moves. The attributes tell where they are.
        var text = new char[cells.Length]; ushort[] a = new ushort[cells.Length], again = new ushort[cells.Length]; var at = new COORD { Y = (short)first }; var read = 0;
        fixed (char* t = text) fixed (ushort* p = a, q = again)
            for (var i = 0; i < 20; i++)
            {
                if (!ReadConsoleOutputAttribute(h, p, a.Length, at, out _) || !ReadConsoleOutputCharacterW(h, t, text.Length, at, out read) || !ReadConsoleOutputAttribute(h, q, again.Length, at, out _)) return null;
                if (a.AsSpan().SequenceEqual(again)) break; // else the rows have moved in between
            }
        for (int i = 0, k = 0; i < cells.Length; i++) cells[i] = new() { Attributes = a[i], Char = (a[i] & 0x200) != 0 && i > 0 ? cells[i - 1].Char : k < read ? text[k++] : ' ' };
        return cells;
    }
    /// <summary>The text from the last mark up to a new one. Both are looked up in the same picture, so nothing gets lost in between.</summary>
    static string Since(nint h, ref Mark m)
    {
        for (var i = 0; ; i++)
        {
            if (!GetConsoleScreenBufferInfo(h, out var b)) return "";
            var next = Here(h, b, m.Kind == 0 ? 2 : 0);
            if (Cells(h, b, 0, b.Cursor.Y + 1) is not { } all) return "";
            var to = Find(all, b, next); if (to is null && i < 20) continue; // the rows have moved while they were marked
            var from = Find(all, b, m) ?? default; m = next;
            return Text(all, b.Size.X, from, to ?? (b.Cursor.Y, b.Cursor.X));
        }
    }
    /// <summary>A row that is full goes on in the next one.</summary>
    static string Text(CELL[] all, int width, (int Row, int Column) from, (int Row, int Column) to)
    {
        var res = new StringBuilder();
        for (var y = from.Row; y <= to.Row; y++)
        {
            var row = all.AsSpan(y * width, width); var end = y == to.Row ? to.Column : width; var s = new StringBuilder();
            for (var x = y == from.Row ? from.Column : 0; x < end; x++)
                if ((row[x].Attributes & 0x200) == 0) s.Append(row[x].Char == '\0' ? ' ' : row[x].Char); // 0x200: the second half of a wide character
            res.Append(end < width ? s.ToString() : s.ToString().TrimEnd(' ')); if (y < to.Row && row[^1].Char is ' ' or '\0') res.Append('\n');
        }
        return res.ToString();
    }
}
