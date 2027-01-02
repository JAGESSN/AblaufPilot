using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace AblaufPilot.Actions;

/// <summary>Blocks mouse and keyboard. Windows only lets the thread that blocked release them again, and a flow changes its thread at every wait.</summary>
static class Blocker
{
    internal static Func<bool, bool> Call = Native.BlockInput;
    static readonly Lazy<BlockingCollection<Action>> Jobs = new(() =>
    {
        var q = new BlockingCollection<Action>();
        new Thread(() => { foreach (var job in q.GetConsumingEnumerable()) job(); }) { IsBackground = true, Name = "Blocker" }.Start();
        return q;
    });
    static volatile bool _on;
    /// <summary>False when Windows refuses to block.</summary>
    public static bool Set(bool on) => On(() =>
    {
        // Windows also says no when input is blocked already, or when Ctrl+Alt+Del has released it.
        var ok = Call(on) || !on || _on;
        _on = on && ok;
        return ok;
    });
    /// <summary>While input is blocked, only what the blocking thread sends still arrives.</summary>
    public static T Send<T>(Func<T> f) => _on ? On(f) : f();
    static T On<T>(Func<T> f)
    {
        var t = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Jobs.Value.Add(() => { try { t.SetResult(f()); } catch (Exception e) { t.SetException(e); } });
        return t.Task.GetAwaiter().GetResult();
    }
}

public static class Native
{
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public nint extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public nint extra; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool BlockInput(bool block);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool LockWorkStation();
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(nint h, int cmd);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint h);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [StructLayout(LayoutKind.Sequential)] struct WINDOWPLACEMENT { public int Length, Flags, Show, MinX, MinY, MaxX, MaxY, Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(nint h, ref WINDOWPLACEMENT p);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(nint h, ref WINDOWPLACEMENT p);
    [DllImport("user32.dll")] static extern bool IsZoomed(nint h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out RECT r);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    /// <summary>
    /// Moves or resizes a window. A minimized one stays minimized and has its new place when it is restored.
    /// A maximized one has to be restored first, or Windows goes on treating it as maximized.
    /// </summary>
    public static void Place(nint h, (int X, int Y)? at, (int W, int H)? size)
    {
        if (IsIconic(h))
        {
            var p = new WINDOWPLACEMENT { Length = Marshal.SizeOf<WINDOWPLACEMENT>() };
            if (!GetWindowPlacement(h, ref p)) return;
            int w = p.Right - p.Left, t = p.Bottom - p.Top;
            if (at is { } a) { p.Left = a.X; p.Top = a.Y; }
            if (size is { } s) { w = s.W; t = s.H; }
            p.Right = p.Left + w; p.Bottom = p.Top + t; p.Flags &= ~2; p.Show = 7; // not back to maximized, and still minimized
            SetWindowPlacement(h, ref p);
            return;
        }
        if (IsZoomed(h) && GetWindowRect(h, out var r)) { ShowWindow(h, 4); at ??= (r.Left, r.Top); size ??= (r.Right - r.Left, r.Bottom - r.Top); }
        SetWindowPos(h, 0, at?.X ?? 0, at?.Y ?? 0, size?.W ?? 0, size?.H ?? 0, 0x14u | (size is null ? 1u : 0) | (at is null ? 2u : 0));
    }
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll")] public static extern bool IsChild(nint parent, nint h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint SendMessageTimeoutW(nint h, uint msg, nint w, nint l, uint flags, uint ms, out nint res);
    /// <summary>Asks a window, 0 when it does not answer.</summary>
    static nint Ask(nint h, uint msg, nint w = 0, nint l = 0) => SendMessageTimeoutW(h, msg, w, l, 2, 5000, out var r) != 0 ? r : 0;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint SendMessageTimeoutW(nint h, uint msg, nint w, char[] l, uint flags, uint ms, out nint res);
    [DllImport("user32.dll")] static extern nint GetParent(nint h);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(nint h);
    /// <summary>The entries of a drop-down list of Windows, also while it is closed. Empty when it is none, or when it only draws its entries and keeps no text.</summary>
    public static List<string> ComboEntries(nint h)
    {
        var res = new List<string>();
        if (h == 0 || !Class(h).Contains("combobox", StringComparison.OrdinalIgnoreCase) || Class(h).StartsWith("ComboBoxEx", StringComparison.OrdinalIgnoreCase) || GetWindowLongW(h, -16) is var style && (style & 0x30) != 0 && (style & 0x200) == 0) return res;
        for (int i = 0, n = (int)Ask(h, 0x146); i < n; i++)
        {
            var s = new char[Math.Max(0, (int)Ask(h, 0x149, i)) + 1];
            res.Add(SendMessageTimeoutW(h, 0x148, i, s, 2, 5000, out var len) != 0 && len > 0 ? new(s, 0, Math.Min((int)len, s.Length - 1)) : "");
        }
        return res;
    }
    /// <summary>Chooses an entry and tells the program, as a click would.</summary>
    public static void ComboChoose(nint h, int i)
    {
        Ask(h, 0x14E, i);
        foreach (var what in new[] { 9, 1 }) Ask(GetParent(h), 0x111, what << 16 | GetDlgCtrlID(h) & 0xFFFF, h);
    }
    /// <summary>Whether the scroll bar of this window lies there, with nothing above it.</summary>
    public static bool OnScrollBar(nint h, Point p) => h != 0 && WindowFromPoint(p) == h && Ask(h, 0x84, 0, (p.Y & 0xFFFF) << 16 | p.X & 0xFFFF) is 6 or 7;
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    delegate bool Each(nint h, nint l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, nint l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint h, char[] s, int max);
    public static string Title(nint h) { var b = new char[512]; return new(b, 0, GetWindowTextW(h, b, b.Length)); }
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h, int a, out int v, int size);
    /// <summary>Visible windows, front to back. Sleeping store apps count as visible for Windows but are cloaked. hidden: then also the invisible ones that have a title.</summary>
    public static List<nint> TopWindows(bool hidden = false)
    {
        List<nint> r = [], off = [];
        EnumWindows((h, _) => { if (Class(h) == "PseudoConsoleWindow") return true; var on = IsWindowVisible(h); if ((on || hidden && Title(h).Length > 0) && (DwmGetWindowAttribute(h, 14, out var c, 4) != 0 || c == 0)) (on ? r : off).Add(h); return true; }, 0);
        return [.. r, .. off];
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint h, char[] s, int max);
    [DllImport("user32.dll")] static extern nint GetWindow(nint h, uint what);
    static string Class(nint h) { var b = new char[64]; return new(b, 0, GetClassNameW(h, b, b.Length)); }
    [DllImport("user32.dll")] static extern int GetWindowLongW(nint h, int i);
    /// <summary>A text field for several lines (ES_MULTILINE), also the one of WinForms.</summary>
    public static bool IsMultiline(nint h) => Class(h).Contains("edit", StringComparison.OrdinalIgnoreCase) && (GetWindowLongW(h, -16) & 4) != 0;
    /// <summary>Consoles shown by Windows Terminal: the program only owns an invisible stand-in, whose owner is the real window.</summary>
    public static List<(int Pid, nint Window)> Consoles()
    {
        var r = new List<(int, nint)>();
        EnumWindows((h, _) => { if (Class(h) == "PseudoConsoleWindow" && GetWindow(h, 4) is var w && w != 0) { GetWindowThreadProcessId(h, out var pid); r.Add(((int)pid, w)); } return true; }, 0);
        // On a busy PC the stand-in sometimes stays with OpenConsole. Its console was then begun by the program whose conhost started just before.
        var lost = r.Where(c => Selector.ProcessName(c.Item1).Equals("OpenConsole", StringComparison.OrdinalIgnoreCase)).ToList();
        if (lost.Count == 0) return r;
        var hosts = Processes().Where(p => p.Exe.Equals("conhost.exe", StringComparison.OrdinalIgnoreCase) && r.All(c => c.Item1 != p.Parent)).Select(p => (p.Parent, At: Started(p.Id))).ToList();
        foreach (var c in lost) if (Before(Started(c.Item1), hosts) is var pid and not 0) r[r.IndexOf(c)] = (pid, c.Item2);
        return r;
    }
    static DateTime? Started(int pid) { try { using var p = System.Diagnostics.Process.GetProcessById(pid); return p.StartTime; } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; } }
    /// <summary>The program whose console host started last before the given time, at most five seconds earlier; 0 when there is none.</summary>
    public static int Before(DateTime? time, IEnumerable<(int Program, DateTime? At)> hosts) =>
        hosts.Where(h => h.At <= time && time - h.At < TimeSpan.FromSeconds(5)).OrderByDescending(h => h.At).FirstOrDefault().Program;
    [StructLayout(LayoutKind.Sequential)] struct STARTUPINFOEX { public int cb; public nint r1, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public nint r3, stdin, stdout, stderr, attributes; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(nint list, int count, int flags, ref nint size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool UpdateProcThreadAttribute(nint list, uint flags, nint attribute, nint value, nint size, nint r1, nint r2);
    [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(nint list);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, char[] line, nint pa, nint ta, bool inherit, uint flags, nint env, string dir, ref STARTUPINFOEX si, out PROCESS_INFORMATION pi);
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public nint process, thread; public int pid, tid; }
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(SafeHandle h, int mask, int flags);
    /// <summary>Starts a program without a window on the given pipes. Unlike with Process.Start, our side can keep the other ends to look at them.</summary>
    public static unsafe System.Diagnostics.Process StartPiped(string exe, string args, string dir, SafeHandle input, SafeHandle output)
    {
        nint size = 0, list = 0; var pipes = stackalloc nint[] { input.DangerousGetHandle(), output.DangerousGetHandle() };
        var ready = false;
        try
        {
            InitializeProcThreadAttributeList(0, 1, 0, ref size);
            list = Marshal.AllocHGlobal(size);
            // The program inherits these two handles and no others.
            if (!(ready = InitializeProcThreadAttributeList(list, 1, 0, ref size)) || !UpdateProcThreadAttribute(list, 0, 0x20002, (nint)pipes, 2 * nint.Size, 0, 0)) throw new System.ComponentModel.Win32Exception();
            var si = new STARTUPINFOEX { cb = sizeof(STARTUPINFOEX), flags = 0x100, stdin = pipes[0], stdout = pipes[1], stderr = pipes[1], attributes = list };
            if (!CreateProcessW(exe, $"\"{exe}\" {args}\0".ToCharArray(), 0, 0, true, 0x8080000, 0, dir, ref si, out var pi)) throw new System.ComponentModel.Win32Exception();
            SetHandleInformation(input, 1, 0); SetHandleInformation(output, 1, 0);
            try { return System.Diagnostics.Process.GetProcessById(pi.pid); } finally { CloseHandle(pi.process); CloseHandle(pi.thread); }
        }
        finally { if (ready) DeleteProcThreadAttributeList(list); Marshal.FreeHGlobal(list); }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PROCESSENTRY32 { public int size, usage, pid; public nint heap; public int module, threads, parent, priority, flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe; }
    [DllImport("kernel32.dll")] static extern nint CreateToolhelp32Snapshot(int what, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(nint snap, ref PROCESSENTRY32 p);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(nint snap, ref PROCESSENTRY32 p);
    /// <summary>All programs a process has started, and those they have started.</summary>
    public static List<int> Children(int pid)
    {
        var all = Processes(); List<int> res = [pid];
        for (var i = 0; i < res.Count; i++) res.AddRange(all.Where(x => x.Parent == res[i] && !res.Contains(x.Id)).Select(x => x.Id).ToList());
        return res[1..];
    }
    static List<(int Id, int Parent, string Exe)> Processes()
    {
        var all = new List<(int, int, string)>(); var p = new PROCESSENTRY32 { size = Marshal.SizeOf<PROCESSENTRY32>() };
        var snap = CreateToolhelp32Snapshot(2, 0);
        try { for (var ok = Process32FirstW(snap, ref p); ok; ok = Process32NextW(snap, ref p)) all.Add((p.pid, p.parent, p.exe)); } finally { CloseHandle(snap); }
        return all;
    }
    [DllImport("ntdll.dll")] static extern unsafe int NtQueryInformationFile(SafeHandle h, nint* status, int* info, int size, int kind);
    /// <summary>How many bytes the reader of an empty pipe is waiting for, 0 when nobody waits. A pending read lowers the write quota (FILE_PIPE_LOCAL_INFORMATION).</summary>
    public static unsafe int Wanted(SafeHandle writingEnd)
    {
        var status = stackalloc nint[2]; var i = stackalloc int[10];
        if (NtQueryInformationFile(writingEnd, status, i, 40, 24) != 0) throw new IOException();
        return i[4] - i[7];
    }
    /// <summary>Whether a thread of this process waits for something, not only for its turn.</summary>
    public static bool Waits(uint thread)
    {
        using var p = System.Diagnostics.Process.GetCurrentProcess();
        try { return p.Threads.Cast<System.Diagnostics.ProcessThread>().Any(t => t.Id == thread && t.ThreadState == System.Diagnostics.ThreadState.Wait); }
        catch (InvalidOperationException) { return false; } // it has just ended
    }
    [DllImport("user32.dll")] public static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint LoadKeyboardLayout(string id, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool PostMessage(nint h, uint msg, nint w, nint l);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(nint h, string? root, uint flags);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SHFILEOPSTRUCT { public nint Hwnd; public uint Func; public string From; public string? To; public ushort Flags; public int Aborted; public nint Mappings; public string? Title; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref SHFILEOPSTRUCT o);
    /// <summary>Moves a file or folder to the recycle bin. FileSystem.DeleteFile would show a dialog on errors and wait for someone to answer.</summary>
    public static void Recycle(string path)
    {
        // FO_DELETE; ALLOWUNDO, NOCONFIRMATION, SILENT, NOERRORUI, NO_CONNECTED_ELEMENTS and WANTNUKEWARNING. The list of paths ends with an empty one.
        var o = new SHFILEOPSTRUCT { Func = 3, From = Path.TrimEndingDirectorySeparator(path) + '\0', Flags = 0x40 | 0x10 | 0x4 | 0x400 | 0x2000 | 0x4000 };
        var e = SHFileOperationW(ref o);
        if (e != 0 || o.Aborted != 0) throw new FlowException(L.T($"„{path}“ lässt sich nicht in den Papierkorb legen. Ist etwas davon noch geöffnet oder schreibgeschützt? (Fehler {e})", $"\"{path}\" cannot be moved to the recycle bin. Is it still open or write-protected? (Error {e})"));
    }
    [DllImport("kernel32.dll")] public static extern int GetOEMCP();
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool SetDefaultPrinter(string name);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode)] static extern bool GetDefaultPrinterW([Out] char[] name, ref int size);
    /// <summary>Empty when there is none. .NET gives an English sentence then.</summary>
    internal static Func<string> DefaultPrinter = () => { var b = new char[1024]; var n = b.Length; return GetDefaultPrinterW(b, ref n) ? new string(b, 0, n - 1) : ""; };
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettings(string? device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettings(ref DEVMODE dm, uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public uint dmFields;
        public int dmPositionX, dmPositionY; public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels; public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public uint i1, i2, i3, i4, i5, i6, i7, i8;
    }

    static void Send(params INPUT[] i)
    {
        if (Blocker.Send(() => SendInput((uint)i.Length, i, Marshal.SizeOf<INPUT>())) != i.Length)
            throw new FlowException(L.T("Windows hat die Eingabe blockiert. Läuft das Zielfenster als Administrator oder ist der Bildschirm gesperrt?", "Windows blocked the input. Does the target window run as administrator, or is the screen locked?"));
    }

    [DllImport("user32.dll")] static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(nint desktop);
    /// <summary>The lock screen and the admin prompt have a desktop of their own, which programs may not open.</summary>
    public static bool Locked { get { var d = OpenInputDesktop(0, false, 1); if (d != 0) CloseDesktop(d); return d == 0; } }

    /// <summary>Lets go of a key or button. When the screen locks in between, Windows refuses, so it is tried again until it works.</summary>
    internal static void LetGo(Action up)
    {
        try { up(); }
        catch (FlowException)
        {
            new Thread(() => { while (true) { Thread.Sleep(250); try { up(); return; } catch (FlowException) { } } }) { IsBackground = true, Name = "LetGo" }.Start();
        }
    }

    // Mouse ---------------------------------------------------------------
    public static Point Cursor { get { GetCursorPos(out var p); return new(p.X, p.Y); } }
    public static async Task MoveTo(int x, int y, bool smooth, CancellationToken ct)
    {
        if (smooth)
        {
            var a = Cursor;
            var n = Math.Clamp((int)(Math.Sqrt(Math.Pow(x - a.X, 2) + Math.Pow(y - a.Y, 2)) / 25), 1, 60);
            for (var i = 1; i < n; i++)
            {
                var t = (double)i / n; t = t * t * (3 - 2 * t);
                SetCursorPos((int)(a.X + (x - a.X) * t), (int)(a.Y + (y - a.Y) * t));
                await Task.Delay(8, ct);
            }
        }
        SetCursorPos(x, y);
    }
    public static void MouseButton(string button, bool down)
    {
        var f = (button, down) switch { ("right", true) => 0x8u, ("right", false) => 0x10u, ("middle", true) => 0x20u, ("middle", false) => 0x40u, (_, true) => 0x2u, _ => 0x4u };
        Send(new INPUT { type = 0, u = new() { mi = new() { dwFlags = f } } });
    }
    public static async Task Click(string button, int count, CancellationToken ct)
    {
        for (var i = 0; i < count; i++) { MouseButton(button, true); try { await Task.Delay(20, ct); } finally { LetGo(() => MouseButton(button, false)); } if (i + 1 < count) await Task.Delay(60, ct); }
    }
    public static void Wheel(int delta, bool horizontal) => Send(new INPUT { type = 0, u = new() { mi = new() { mouseData = unchecked((uint)delta), dwFlags = horizontal ? 0x1000u : 0x800u } } });

    // Keyboard ------------------------------------------------------------
    static readonly HashSet<int> Extended = [0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0x5B, 0x5C, 0x5D, 0x6F, 0xA3, 0xA5];
    static INPUT KeyInput(int vk, bool down) => new() { type = 1, u = new() { ki = new() { wVk = (ushort)vk, dwFlags = (down ? 0u : 2u) | (Extended.Contains(vk) ? 1u : 0u) } } };
    public static void Key(int vk, bool down) => Send(KeyInput(vk, down));
    /// <summary>Down and up in one go, so the screen cannot lock in between.</summary>
    public static void Tap(int vk) => Send(KeyInput(vk, true), KeyInput(vk, false));
    public static void Char(char c) => Send(
        new INPUT { type = 1, u = new() { ki = new() { wScan = c, dwFlags = 4 } } },
        new INPUT { type = 1, u = new() { ki = new() { wScan = c, dwFlags = 6 } } });

    static readonly Dictionary<string, int> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Enter"] = 0x0D, ["Return"] = 0x0D, ["Tab"] = 0x09, ["Esc"] = 0x1B, ["Escape"] = 0x1B, ["Space"] = 0x20, ["Backspace"] = 0x08, ["Back"] = 0x08, ["Delete"] = 0x2E, ["Del"] = 0x2E, ["Insert"] = 0x2D,
        ["Home"] = 0x24, ["End"] = 0x23, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["Up"] = 0x26, ["Down"] = 0x28, ["Left"] = 0x25, ["Right"] = 0x27,
        ["Ctrl"] = 0x11, ["Control"] = 0x11, ["Strg"] = 0x11, ["LControlKey"] = 0xA2, ["RControlKey"] = 0xA3, ["Shift"] = 0x10, ["Umschalt"] = 0x10, ["LShiftKey"] = 0xA0, ["RShiftKey"] = 0xA1, ["Alt"] = 0x12, ["Win"] = 0x5B, ["LWin"] = 0x5B,
        ["CapsLock"] = 0x14, ["NumLock"] = 0x90, ["ScrollLock"] = 0x91, ["PrintScreen"] = 0x2C, ["Pause"] = 0x13, ["Apps"] = 0x5D,
        ["VolumeUp"] = 0xAF, ["VolumeDown"] = 0xAE, ["VolumeMute"] = 0xAD, ["MediaPlayPause"] = 0xB3, ["MediaNextTrack"] = 0xB0, ["MediaPreviousTrack"] = 0xB1,
        ["Plus"] = 0xBB, ["Minus"] = 0xBD, ["Comma"] = 0xBC, ["Period"] = 0xBE,
    };
    public static int Vk(string name)
    {
        name = name.Trim();
        if (Names.TryGetValue(name, out var v)) return v;
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0])) return char.ToUpperInvariant(name[0]);
        if (name.Length is 2 or 3 && name[0] is 'F' or 'f' && int.TryParse(name[1..], out var f) && f is >= 1 and <= 24) return 0x6F + f;
        throw new FlowException(L.T($"Taste „{name}“ ist unbekannt. Beispiele: Enter, F5, Ctrl+Shift+S", $"Key \"{name}\" is unknown. Examples: Enter, F5, Ctrl+Shift+S"));
    }
    public static int[] Combo(string s) => (s.Trim() is var t && (t == "+" || t.EndsWith("++")) ? t[..^1] + "Plus" : t).Split('+', StringSplitOptions.RemoveEmptyEntries).Select(Vk).ToArray();
    public static async Task Press(int[] keys, CancellationToken ct)
    {
        var down = new Stack<int>();
        try { foreach (var k in keys) { Key(k, true); down.Push(k); await Task.Delay(12, ct); } }
        finally { while (down.Count > 0) { var k = down.Pop(); LetGo(() => Key(k, false)); } }
    }

    /// <summary>Text with {Enter}, {Ctrl+C} or the original's {Control}({A}). "{{" types a brace.</summary>
    public static List<object> ParseKeys(string s)
    {
        var res = new List<object>();
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] is '{' or '}' && i + 1 < s.Length && s[i + 1] == s[i]) { res.Add(s[i]); i++; continue; }
            if (s[i] != '{') { if (s[i] != '\r') res.Add(s[i]); continue; }
            var e = s.IndexOf('}', i);
            if (e < 0) throw new FlowException(L.T("Eine Klammer { ist nicht geschlossen. Für eine echte Klammer {{ schreiben.", "A brace { is not closed. Write {{ for a literal brace."));
            var combo = Combo(s[(i + 1)..e]).ToList();
            i = e;
            if (combo.Count > 0 && combo.All(k => k is 0x10 or 0x11 or 0x12 or 0x5B or >= 0xA0 and <= 0xA5) && i + 1 < s.Length && s[i + 1] == '(' && s.IndexOf(')', i) is var close and > 0)
            {
                var inner = s[(i + 2)..close];
                combo.AddRange(inner.Contains('{') ? Regex.Matches(inner, @"\{([^}]+)\}").SelectMany(m => Combo(m.Groups[1].Value)) : inner.Select(ch => Vk(ch.ToString())));
                i = close;
            }
            res.Add(combo.ToArray());
        }
        return res;
    }
    public static async Task SendKeys(string s, int delay, CancellationToken ct)
    {
        foreach (var k in ParseKeys(s))
        {
            ct.ThrowIfCancellationRequested();
            if (k is int[] combo) await Press(combo, ct);
            else if (k is '\n') await Press([0x0D], ct);
            else if (k is '\t') await Press([0x09], ct);
            else Char((char)k);
            if (delay > 0) await Task.Delay(delay, ct);
        }
    }

    // Screen --------------------------------------------------------------
    public static Rectangle Screen => System.Windows.Forms.SystemInformation.VirtualScreen;
    public static Bitmap Capture(Rectangle r)
    {
        if (r.Width <= 0 || r.Height <= 0) throw new FlowException(L.T("Der Bereich ist leer.", "The area is empty."));
        Bitmap b;
        try { b = new(r.Width, r.Height, PixelFormat.Format32bppArgb); } catch (ArgumentException e) { throw new FlowException(L.T($"Der Bereich ist zu groß: {r.Width} x {r.Height}", $"The area is too large: {r.Width} x {r.Height}"), e); }
        try { using var g = Graphics.FromImage(b); g.CopyFromScreen(r.Location, Point.Empty, r.Size); return b; }
        catch (System.ComponentModel.Win32Exception e) { b.Dispose(); throw new FlowException(L.T("Der Bildschirm kann nicht aufgenommen werden. Ist er gesperrt?", "The screen cannot be captured. Is it locked?"), e); }
    }

    /// <summary>Finds the topmost match. Tolerance is the allowed mean difference per channel in percent.</summary>
    public static unsafe Rectangle? FindImage(Bitmap hay, Bitmap needle, double tolerancePercent)
    {
        int W = hay.Width, H = hay.Height, w = needle.Width, h = needle.Height;
        if (w > W || h > H) return null;
        var a = hay.LockBits(new(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var b = needle.LockBits(new(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte* pa = (byte*)a.Scan0, pb = (byte*)b.Scan0;
            int sa = a.Stride, sb = b.Stride;
            var limit = (long)(tolerancePercent / 100 * 255 * 3 * w * h);
            var rnd = new Random(1);
            var probes = Enumerable.Range(0, 48).Select(_ => (X: rnd.Next(w), Y: rnd.Next(h))).ToArray();
            var probeLimit = (long)(tolerancePercent / 100 * 255 * 3 * probes.Length * 2.5) + 60;
            Rectangle? best = null;
            var lk = new Lock();
            Parallel.For(0, H - h + 1, (y, st) =>
            {
                for (var x = 0; x <= W - w; x++)
                {
                    long d = 0;
                    foreach (var (px, py) in probes)
                    {
                        byte* p = pa + (long)(y + py) * sa + (x + px) * 4, q = pb + (long)py * sb + px * 4;
                        d += Math.Abs(p[0] - q[0]) + Math.Abs(p[1] - q[1]) + Math.Abs(p[2] - q[2]);
                        if (d > probeLimit) break;
                    }
                    if (d > probeLimit) continue;
                    d = 0;
                    for (var yy = 0; yy < h && d <= limit; yy++)
                    {
                        byte* p = pa + (long)(y + yy) * sa + x * 4, q = pb + (long)yy * sb;
                        for (var xx = 0; xx < w * 4; xx += 4) d += Math.Abs(p[xx] - q[xx]) + Math.Abs(p[xx + 1] - q[xx + 1]) + Math.Abs(p[xx + 2] - q[xx + 2]);
                    }
                    if (d > limit) continue;
                    lock (lk) if (best is not { } o || y < o.Y) best = new(x, y, w, h);
                    st.Break();
                    return;
                }
            });
            return best;
        }
        finally { hay.UnlockBits(a); needle.UnlockBits(b); }
    }

    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread, Each f, nint l);
    /// <summary>Like Sta, but closes the windows of the thread when cancelled. Dialogs of Windows know no other way.</summary>
    public static async Task<T> Dialog<T>(Func<T> f, CancellationToken ct)
    {
        uint id = 0; var t = Sta(() => { Volatile.Write(ref id, GetCurrentThreadId()); return f(); });
        while (await Task.WhenAny(t, Task.Delay(Timeout.Infinite, ct)) != t && !t.IsCompleted)
            for (var i = 0; i < 25 && !t.IsCompleted; i++) { if (Volatile.Read(ref id) is > 0 and var x) EnumThreadWindows(x, (h, _) => { if (IsWindowVisible(h)) PostMessage(h, 0x10, 0, 0); return true; }, 0); await Task.WhenAny(t, Task.Delay(200)); if (i == 24) ct.ThrowIfCancellationRequested(); }
        ct.ThrowIfCancellationRequested();
        return await t;
    }

    /// <summary>Runs on a fresh STA thread. Clipboard, dialogs and COM need that.</summary>
    public static Task<T> Sta<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            try { tcs.SetResult(f()); } catch (Exception e) { tcs.SetException(e); }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return tcs.Task;
    }
}
