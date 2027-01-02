using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rect = System.Drawing.Rectangle;

namespace AblaufPilot.App;

/// <summary>Global mouse and key events, seen before the target program gets them. Return true to swallow one.</summary>
sealed class Hooks : IDisposable
{
    delegate nint Proc(int code, nint w, nint l);
    [StructLayout(LayoutKind.Sequential)] struct MS { public int X, Y; public uint Data, Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)] struct KB { public int Vk, Scan; public uint Flags, Time; public nint Extra; }
    [DllImport("user32.dll", SetLastError = true)] static extern nint SetWindowsHookExW(int id, Proc p, nint mod, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint h, int code, nint w, nint l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint GetModuleHandleW(string? n);

    readonly nint _m, _k;
    readonly Proc _mp, _kp; // kept, or the collector would take them while Windows still calls them

    /// <param name="mouse">message (0x201 left down, 0x202 left up, 0x204 right down …), x, y</param>
    /// <param name="key">virtual key, pressed</param>
    public Hooks(Func<int, int, int, bool> mouse, Func<int, bool, bool> key)
    {
        _mp = (c, w, l) => { if (c >= 0 && w != 0x200) { var s = Marshal.PtrToStructure<MS>(l); if (mouse((int)w, s.X, s.Y)) return 1; } return CallNextHookEx(0, c, w, l); };
        _kp = (c, w, l) => { if (c >= 0) { var s = Marshal.PtrToStructure<KB>(l); if (key(s.Vk, w is 0x100 or 0x104)) return 1; } return CallNextHookEx(0, c, w, l); };
        var mod = GetModuleHandleW(null);
        _m = SetWindowsHookExW(14, _mp, mod, 0); _k = SetWindowsHookExW(13, _kp, mod, 0);
        if (_m == 0 || _k == 0) { Dispose(); throw new FlowException(L.T("Windows erlaubt gerade keine Aufzeichnung.", "Windows does not allow recording right now.")); }
    }
    public void Dispose() { if (_m != 0) UnhookWindowsHookEx(_m); if (_k != 0) UnhookWindowsHookEx(_k); }
    public static bool Down(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
    [DllImport("user32.dll")] static extern nint WindowFromPoint(System.Drawing.Point p);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint h, uint what);
    /// <summary>Whether a window of AblaufPilot lies there.</summary>
    public static bool Own(int x, int y) => Native.GetWindowThreadProcessId(GetAncestor(WindowFromPoint(new(x, y)), 2), out var pid) != 0 && pid == Environment.ProcessId;
    [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int Size, Flags; public nint Active, Focus, Capture, Menu, Move, Caret; public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO i);
    /// <summary>The window that gets the keys now, a field of its own in older programs.</summary>
    public static nint Focus() { var i = new GUITHREADINFO { Size = Marshal.SizeOf<GUITHREADINFO>() }; return GetGUIThreadInfo(0, ref i) ? i.Focus != 0 ? i.Focus : i.Active : 0; }
    /// <summary>Whether a menu of Windows is open and takes the keys.</summary>
    public static bool Menu() { var i = new GUITHREADINFO { Size = Marshal.SizeOf<GUITHREADINFO>() }; return GetGUIThreadInfo(0, ref i) && (i.Flags & 0x1C) != 0; }
    public static bool Own(nint h) => Native.GetWindowThreadProcessId(h, out var pid) != 0 && pid == Environment.ProcessId;
}

/// <summary>Frame around an element. Clicks go straight through it.</summary>
sealed class Frame : Window
{
    [DllImport("user32.dll")] static extern int GetWindowLongW(nint h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLongW(nint h, int i, int v);
    readonly Border _box = new() { BorderThickness = new(2.5), CornerRadius = new(6), BorderBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0x7D, 0xFF)), Background = new SolidColorBrush(Color.FromArgb(0x22, 0x3F, 0x7D, 0xFF)) };
    readonly TextBlock _label = new() { Foreground = Brushes.White, FontSize = 12.5, FontFamily = new("Segoe UI Variable Text, Segoe UI"), TextTrimming = TextTrimming.CharacterEllipsis };
    nint _h;

    public Frame()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Left = Top = -5000; Width = Height = 10;
        var tag = new Border { Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x6F, 0xE8)), CornerRadius = new(6), Padding = new(8, 3, 8, 4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = _label };
        var g = new Grid(); g.RowDefinitions.Add(new() { Height = new(28) }); g.RowDefinitions.Add(new());
        Grid.SetRow(_box, 1); g.Children.Add(tag); g.Children.Add(_box); Content = g;
        SourceInitialized += (_, _) => { _h = new WindowInteropHelper(this).Handle; SetWindowLongW(_h, -20, GetWindowLongW(_h, -20) | 0x20 | 0x80 | 0x8000000); };
    }
    public void Around(Rect r, string text)
    {
        _label.Text = text;
        var top = (int)(28 * VisualTreeHelper.GetDpi(this).DpiScaleY);
        Native.SetWindowPos(_h, -1, r.X - 3, r.Y - 3 - top, Math.Max(r.Width + 6, 60), r.Height + 6 + top, 0x10);
    }
}

/// <summary>Small bar at the bottom of the screen that says what is going on.</summary>
sealed class HintBar : Window
{
    static readonly ControlTemplate Chip = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="b" Background="#30FFFFFF" CornerRadius="9" Padding="13,5,13,6"><ContentPresenter TextBlock.Foreground="White" TextBlock.FontSize="14" TextBlock.FontWeight="SemiBold"/></Border>
          <ControlTemplate.Triggers><Trigger Property="IsPressed" Value="True"><Setter TargetName="b" Property="Background" Value="#60FFFFFF"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    readonly TextBlock _text = new() { Foreground = Brushes.White, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new(6, 0, 14, 0) };
    public string Text { set => _text.Text = value; }
    public HintBar(string text, params (string Label, Action Run)[] buttons)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; FontFamily = new("Segoe UI Variable Text, Segoe UI"); Title = "AblaufPilot";
        Text = text;
        var p = new StackPanel { Orientation = Orientation.Horizontal, Children = { new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0x5F, 0x57)), Margin = new(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center }, _text } };
        foreach (var (l, run) in buttons)
        {
            var b = new Button { Content = l, Template = Chip, Focusable = false, Margin = new(5, 0, 0, 0) };
            b.Click += (_, _) => run();
            p.Children.Add(b);
        }
        Content = new Border { Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x2A, 0x2A, 0x2E)), CornerRadius = new(16), Padding = new(12, 9, 9, 9), Margin = new(16), Child = p, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Opacity = .4 } };
        SizeChanged += (_, _) => { var a = SystemParameters.WorkArea; Left = a.Left + (a.Width - ActualWidth) / 2; Top = a.Bottom - ActualHeight - 12; };
    }
}

/// <summary>Follows the pointer and prepares the selector while hovering, so a click never has to wait for it.</summary>
sealed class Tracker : IDisposable
{
    public sealed record Hit(FlaUI.Core.AutomationElements.AutomationElement El, Rect Box, string Selector, string Name, string Type, bool Secret, string? Text = null, bool Cell = false);
    /// <summary>What stands in a field now.</summary>
    public static string Read(Hit h) => Value(h.Cell && h.El.FindFirstChild(f => f.ByControlType(FlaUI.Core.Definitions.ControlType.Edit)) is { } typed ? typed : h.El, h.Cell) ?? "";
    /// <summary>What lies at a point. Quick to get, unlike the selector.</summary>
    public sealed record Spot(Selector.Facts Facts, Rect Box, string Name, bool Secret, string? Text, bool Cell);
    sealed record Seen(long At, Spot? Spot);
    readonly CancellationTokenSource _stop = new();
    readonly Frame? _frame;
    readonly int _own;
    readonly Func<Selector.Facts, string> _build;
    volatile Hit? _last;
    volatile Seen? _seen; // what lies under the pointer
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _slow = new();
    static long Key(int x, int y) => ((long)x << 32) | (uint)y;

    /// <param name="own">the process to leave out, AblaufPilot itself</param>
    public Tracker(bool frame, int? own = null, Func<System.Drawing.Point>? pointer = null, Func<Selector.Facts, string>? build = null)
    {
        _build = build ?? Selector.Build;
        pointer ??= () => Native.Cursor;
        _own = own ?? Environment.ProcessId;
        if (frame) { _frame = new(); _frame.Show(); }
        _ = Task.Run(async () =>
        {
            var old = new System.Drawing.Point(-1, -1); var rest = 0;
            while (!_stop.IsCancellationRequested)
            {
                var p = pointer();
                // Also at rest, because the content may change under it.
                if (p != old || _seen is null || ++rest >= 4)
                {
                    old = p; rest = 0;
                    if (Look(p.X, p.Y) is not { } s) { _last = null; _seen = new(Key(p.X, p.Y), null); }
                    else { if (_seen?.Spot is not { } was || was.Box != s.Box || was.Name != s.Name) _frame?.Dispatcher.BeginInvoke(() => { if (!_stop.IsCancellationRequested) _frame.Around(s.Box, s.Name); }); _seen = new(Key(p.X, p.Y), s); }
                }
                // While the selector is built, a program answers nothing else. So only at rest, and not where it takes long: there it is built after the click.
                else if (rest == 1 && _seen?.Spot is { } s && !_slow.ContainsKey(s.Facts.Process)) _last = Build(s);
                await Task.Delay(60);
            }
        });
    }
    /// <summary>The element that gets the keys, null in AblaufPilot itself.</summary>
    public static FlaUI.Core.AutomationElements.AutomationElement? Focus() { try { return Uia.Automation.FocusedElement(); } catch (Exception) { return null; } }
    public static Hit? About(FlaUI.Core.AutomationElements.AutomationElement? e)
    {
        try
        {
            if (e is null || Selector.Pid(e) == Environment.ProcessId) return null;
            var s = Of(e, true); return new(s.Facts.Element, s.Box, Selector.Build(s.Facts), s.Name, s.Cell ? "Edit" : s.Facts.Type, s.Secret, s.Cell ? s.Text : null, s.Cell);
        }
        catch (Exception) { return null; } // foreign programs answer with all sorts of errors
    }
    public Spot? Look(int x, int y)
    {
        try
        {
            var e = Uia.At(new(x, y));
            if (e is null || Selector.Pid(e) == _own) return null;
            return Of(AblaufPilot.Actions.Selector.Target(e));
        }
        catch (Exception) { return null; } // foreign programs answer with all sorts of errors
    }
    internal static Spot Of(FlaUI.Core.AutomationElements.AutomationElement e, bool keys = false)
    {
        var secret = e.Properties.IsPassword.ValueOrDefault; var cell = secret ? null : Selector.Cell(e, keys); e = cell ?? e;
        var f = Selector.Note(e); var name = Selector.Describe(e); var text = !secret && (cell is not null || f.Type is "Edit" or "Document") ? Text(e, cell is not null) : null;
        // Some tables name a cell by what stands in it. That is about to change.
        if (cell is not null && f.Name.Length > 0 && f.Name == text) { f = f with { Name = "" }; name = L.T("Zelle", "Cell"); }
        return new(f, e.BoundingRectangle, name, secret, text, cell is not null);
    }
    /// <summary>WinForms says "(null)" for an empty cell.</summary>
    static string? Value(FlaUI.Core.AutomationElements.AutomationElement e, bool cell) => !e.Patterns.Value.IsSupported ? null : e.Patterns.Value.Pattern.Value.ValueOrDefault is var t && cell && "(null)".Equals(t, StringComparison.OrdinalIgnoreCase) ? "" : t;
    static string? Text(FlaUI.Core.AutomationElements.AutomationElement e, bool cell) { try { return Value(e, cell); } catch (Exception) { return null; } }
    public Hit? Build(Spot s)
    {
        try
        {
            if (_last is { } l && l.El.Equals(s.Facts.Element) && l.Box == s.Box && l.Name == s.Name && l.Cell == s.Cell) return l with { Text = s.Text };
            var t = System.Diagnostics.Stopwatch.StartNew();
            var hit = new Hit(s.Facts.Element, s.Box, _build(s.Facts), s.Name, s.Cell ? "Edit" : s.Facts.Type, s.Secret, s.Text, s.Cell);
            if (t.ElapsedMilliseconds > 200) _slow[s.Facts.Process] = true; else _slow.TryRemove(s.Facts.Process, out _);
            return hit;
        }
        catch (Exception) { return null; }
    }
    /// <summary>The element at a point, null over AblaufPilot itself.</summary>
    public Hit? At(int x, int y) { if (Look(x, y) is not { } s) return null; _seen = new(Key(x, y), s); return Build(s); }
    /// <summary>What is already known about exactly this point. Anything older may be what lay there before.</summary>
    public Spot? Known(int x, int y) => _seen is { Spot: { } s } l && l.At == Key(x, y) && s.Box.Contains(x, y) ? s : null;
    /// <summary>The content moves under the resting pointer, so what was known no longer counts.</summary>
    public void Forget() { _last = null; _seen = null; }
    public void Dispose() { _stop.Cancel(); _frame?.Close(); }
}

static class Picker
{
    /// <summary>Ctrl+click takes the element under the pointer, Esc gives up. Must be called on the window thread.</summary>
    public static async Task<UiElement?> Desktop()
    {
        var done = new TaskCompletionSource<UiElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bar = new HintBar(L.T("Strg halten und auf das Element klicken", "Hold Ctrl and click the element"), (L.T("Abbrechen", "Cancel"), () => done.TrySetResult(null)));
        bar.Show();
        using var t = new Tracker(true);
        var eat = false;
        using var h = new Hooks((m, x, y) =>
        {
            if (m == 0x202 && eat) { eat = false; return true; }
            if (m != 0x201 || !Hooks.Down(0x11)) return false;
            eat = true;
            _ = Task.Run(() => { if (t.At(x, y) is { } hit) done.TrySetResult(new() { Name = hit.Name, Kind = "desktop", Selector = hit.Selector }); });
            return true;
        }, (vk, down) => { if (vk != 0x1B) return false; if (down) done.TrySetResult(null); return true; });
        try { return await done.Task; } finally { bar.Close(); }
    }

    /// <summary>Shows a still of the screen and cuts out the marked area. Null when cancelled.</summary>
    public static Task<System.Drawing.Bitmap?> Region()
    {
        var done = new TaskCompletionSource<System.Drawing.Bitmap?>();
        var area = Native.Screen;
        var shot = Native.Capture(area);
        var bits = shot.LockBits(new(0, 0, shot.Width, shot.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var src = BitmapSource.Create(shot.Width, shot.Height, 96, 96, PixelFormats.Bgr32, null, bits.Scan0, bits.Stride * bits.Height, bits.Stride);
        shot.UnlockBits(bits);
        var clear = new RectangleGeometry();
        var dim = new System.Windows.Shapes.Path { Fill = new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)) };
        var line = new System.Windows.Shapes.Path { Data = clear, Stroke = new SolidColorBrush(Color.FromRgb(0x5B, 0x92, 0xFF)), StrokeThickness = 2 };
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false, Cursor = Cursors.Cross, Title = "AblaufPilot", Content = new Grid { Children = { new Image { Source = src, Stretch = Stretch.Fill }, dim, line } } };
        w.SourceInitialized += (_, _) => Native.SetWindowPos(new WindowInteropHelper(w).Handle, -1, area.X, area.Y, area.Width, area.Height, 0);
        w.SizeChanged += (_, _) => dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new(0, 0, w.ActualWidth, w.ActualHeight)), clear);
        Point? from = null;
        w.MouseLeftButtonDown += (_, e) => { from = e.GetPosition(w); clear.Rect = new(from.Value, from.Value); w.CaptureMouse(); };
        w.MouseMove += (_, e) => { if (from is { } f) clear.Rect = new(f, e.GetPosition(w)); };
        w.MouseLeftButtonUp += (_, _) =>
        {
            from = null; w.ReleaseMouseCapture();
            var r = clear.Rect; double sx = shot.Width / w.ActualWidth, sy = shot.Height / w.ActualHeight;
            var cut = Rect.Intersect(new((int)(r.X * sx), (int)(r.Y * sy), (int)(r.Width * sx), (int)(r.Height * sy)), new(0, 0, shot.Width, shot.Height));
            if (cut.Width < 4 || cut.Height < 4) return; // a slip of the hand, keep waiting
            done.TrySetResult(shot.Clone(cut, shot.PixelFormat)); w.Close();
        };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.MouseRightButtonDown += (_, _) => w.Close();
        w.Closed += (_, _) => { done.TrySetResult(null); shot.Dispose(); };
        w.Show(); w.Activate();
        return done.Task;
    }
}
