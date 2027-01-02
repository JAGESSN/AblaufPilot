using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace AblaufPilot.App;

public sealed class MainWindow : Window
{
    const string Origin = "https://app.ablaufpilot.local";
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int attr, ref int v, int size);
    WebView2 _web = new();
    readonly Api _api;
    readonly System.Windows.Forms.NotifyIcon _tray = new();
    bool _quit, _told, _gone, _asking, _saved;

    public MainWindow()
    {
        Title = "AblaufPilot"; Width = 1440; Height = 900; MinWidth = 960; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _web;
        Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)!.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        _api = new(Send, f => Dispatcher.InvokeAsync(f).Task, Aside, (text, bad) => { Send("notice", new { text, bad }); Dispatcher.BeginInvoke(() => { if (!IsVisible) _tray.ShowBalloonTip(8000, "AblaufPilot", text, bad ? System.Windows.Forms.ToolTipIcon.Warning : System.Windows.Forms.ToolTipIcon.Info); }); });
        _api.Window = (() => Dispatcher.Invoke(() => !IsVisible), () => Dispatcher.BeginInvoke(() => { _quit = _saved = true; Close(); }));
        _api.Print = () => Dispatcher.InvokeAsync(async () =>
        {
            var r = await _web.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.printToPDF", """{"printBackground":true,"preferCSSPageSize":true,"generateTaggedPDF":true,"generateDocumentOutline":true}""");
            using var d = JsonDocument.Parse(r);
            return d.RootElement.GetProperty("data").GetBytesFromBase64();
        }).Task.Unwrap();
        _api.SettingsChanged += () => Dispatcher.Invoke(() => { Paint(); Menu(); });
        _api.Runs.Changed += _ => Dispatcher.BeginInvoke(() => { _tray.Text = _api.Runs.Busy ? L.T("AblaufPilot: Flow läuft (Strg+Umschalt+F12 stoppt)", "AblaufPilot: flow running (Ctrl+Shift+F12 stops)") : "AblaufPilot"; });
        _tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!); _tray.Text = "AblaufPilot"; _tray.Visible = true;
        _tray.MouseClick += (_, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) Front(); };
        Menu();
        _api.Approvals.Changed += () => Dispatcher.BeginInvoke(Attention);
        Closing += (_, e) =>
        {
            if (_quit || !Stays)
            {
                if (_saved || !_ready) return;
                e.Cancel = true;
                if (!_asking) _ = Leave();
                return;
            }
            e.Cancel = true; Hide();
            if (_told) return;
            _told = true;
            _tray.ShowBalloonTip(6000, "AblaufPilot", L.T("Läuft im Infobereich weiter, für deine Auslöser und verbundene Agenten.", "Keeps running in the tray, for your triggers and connected agents."), System.Windows.Forms.ToolTipIcon.Info);
        };
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += Changed;
        Closed += (_, _) => { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= Changed; Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= Resized; _gone = true; _api.Runs.Finish(TimeSpan.FromSeconds(8)); _api.Dispose(); _tray.Dispose(); Application.Current.Shutdown(); };
        SourceInitialized += (_, _) => { Paint(); Fit(this); };
        // Another screen or another resolution: what fitted before may not fit any more.
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += Resized;
        StateChanged += (_, _) => Dispatcher.BeginInvoke(Refit);
        LocationChanged += (_, _) => Fit(this, false);
        Loaded += async (_, _) => await Open();
    }
    bool _ready;
    bool Stays => _api.Settings.KeepInTray && (_api.Triggers.Any || _api.AgentConnected);
    async Task Leave()
    {
        _asking = true;
        _saved = await _api.Leave();
        _asking = false;
        if (_gone) return;
        if (_saved) Close(); else { _quit = false; Front(); }
    }
    void Menu()
    {
        var m = new System.Windows.Forms.ContextMenuStrip();
        m.Items.Add(L.T("AblaufPilot öffnen", "Open AblaufPilot"), null, (_, _) => Front());
        var stop = m.Items.Add(L.T("Laufenden Flow stoppen", "Stop running flow"), null, (_, _) => _api.Runs.Stop());
        m.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        m.Items.Add(L.T("Beenden", "Quit"), null, (_, _) => { _quit = true; Close(); });
        m.Opening += (_, _) => stop.Enabled = _api.Runs.Busy;
        _tray.ContextMenuStrip = m;
    }
    public void Front()
    {
        ShowActivated = true;
        if (!Up()) return;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
    /// <summary>Shows the window, or says why it would stay empty. The next time it is tried again.</summary>
    public bool Up(bool tell = true)
    {
        if (_web.CoreWebView2 is null && Blocked() is { } why) { if (tell) Refuse(why); return false; }
        Show();
        if (_failed) { _failed = false; _ = Open(); }
        return true;
    }
    bool _failed;
    /// <summary>What the page needs and this PC lacks, null when everything is there.</summary>
    /// <param name="browser">null: where Windows has it</param>
    internal static string? Blocked(string? browser = null, string? profile = null)
    {
        // WebView2 appends \EBWebView, and Windows creates folders only up to 247 characters.
        if ((profile ?? Paths.In("webview")).Length > 237) return L.T($"Der Pfad zum Datenordner ist zu lang:\n{Home.Data}\n\nVerschieb AblaufPilot mit seinem Datenordner in einen Ordner mit kürzerem Pfad.", $"The path of the data folder is too long:\n{Home.Data}\n\nMove AblaufPilot and its data folder to a folder with a shorter path.");
        try { CoreWebView2Environment.GetAvailableBrowserVersionString(browser); return null; }
        catch (WebView2RuntimeNotFoundException)
        {
            return L.T("AblaufPilot braucht für sein Fenster die WebView2-Laufzeit von Microsoft. Sie fehlt auf diesem PC.\n\nDu bekommst sie kostenlos bei Microsoft:\nhttps://developer.microsoft.com/microsoft-edge/webview2/\n\nInstallier sie und öffne AblaufPilot dann noch einmal.",
                "AblaufPilot needs the WebView2 runtime by Microsoft for its window. It is missing on this PC.\n\nYou get it from Microsoft for free:\nhttps://developer.microsoft.com/microsoft-edge/webview2/\n\nInstall it, then open AblaufPilot again.");
        }
    }
    /// <summary>Why the page did not open although everything seemed to be there.</summary>
    internal static string Why(Exception e, long? free) => free < 50 << 20
        ? L.T($"Das Fenster lässt sich nicht öffnen, weil der Datenträger mit dem Datenordner voll ist:\n{Home.Data}\n\nMach dort Platz und öffne AblaufPilot dann noch einmal.", $"The window cannot be opened because the disk with the data folder is full:\n{Home.Data}\n\nFree some space there, then open AblaufPilot again.")
        : L.T("Das Fenster lässt sich nicht öffnen, weil die WebView2-Laufzeit von Microsoft nicht startet. Öffne AblaufPilot noch einmal oder starte den PC neu. Hilft das nicht, installier die Laufzeit neu:\nhttps://developer.microsoft.com/microsoft-edge/webview2/\n\nWindows meldet: ", "The window cannot be opened because the WebView2 runtime by Microsoft does not start. Open AblaufPilot again or restart the PC. If that does not help, reinstall the runtime:\nhttps://developer.microsoft.com/microsoft-edge/webview2/\n\nWindows says: ") + Runner.Describe(e);
    bool _refusing;
    /// <summary>Says why there is no window. Without triggers or agents there is nothing left to do then.</summary>
    void Refuse(string why)
    {
        if (_refusing) return;
        _refusing = true;
        if (IsVisible) Hide();
        var stays = Stays;
        MessageBox.Show(why + "\n\n" + (stays ? L.T("Im Infobereich läuft AblaufPilot weiter, für deine Auslöser und verbundene Agenten.", "AblaufPilot keeps running in the tray, for your triggers and connected agents.") : L.T("AblaufPilot wird jetzt beendet.", "AblaufPilot will now end.")), "AblaufPilot", MessageBoxButton.OK, MessageBoxImage.Warning);
        _refusing = false;
        if (stays || _gone) return;
        _quit = _saved = true;
        Close();
    }
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);
    (bool Hidden, bool Small, nint Before)? _asked;
    /// <summary>
    /// An agent asks: the window comes up without taking the keyboard, so nobody says yes by typing elsewhere. Afterwards everything is as before,
    /// because the flow may need the windows that were there.
    /// </summary>
    void Attention()
    {
        var open = _api.Approvals.Open;
        if (open.Count > 0 && _asked is null)
        {
            var me = new WindowInteropHelper(this).Handle;
            if (IsActive) return;
            var was = (!IsVisible, WindowState == WindowState.Minimized, GetForegroundWindow() is var h && h != me ? h : 0);
            ShowActivated = false;
            if (Up(false))
            {
                _asked = was;
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Topmost = true; Topmost = false;
            }
            _tray.ShowBalloonTip(8000, "AblaufPilot", L.T($"{open[0].Agent} bittet um Freigabe.", $"{open[0].Agent} asks for approval."), System.Windows.Forms.ToolTipIcon.Info);
        }
        else if (open.Count == 0 && _asked is { } a)
        {
            _asked = null;
            if (a.Small) WindowState = WindowState.Minimized;
            if (a.Hidden) Hide();
            if (a.Before != 0) SetForegroundWindow(a.Before);
        }
    }
    async Task<object?> Aside(Func<Task<object?>> work)
    {
        var was = WindowState;
        WindowState = WindowState.Minimized;
        try { await Task.Delay(250); return await work(); }
        finally { WindowState = was; Activate(); }
    }
    void Changed(object? s, Microsoft.Win32.UserPreferenceChangedEventArgs e) => Dispatcher.BeginInvoke(Paint);

    bool _refit;
    void Resized(object? s, EventArgs e) => Dispatcher.BeginInvoke(() => { _refit = true; Refit(); });
    /// <summary>A maximised or minimised window follows once it is back to normal. One that the user spread over two screens is left alone.</summary>
    void Refit() { var now = _refit && WindowState == WindowState.Normal; if (now) _refit = false; Fit(this, now); }
    /// <summary>At most as large as the work area. A window that is small enough stays where it is, also half outside.</summary>
    internal static (Size Min, Rect At) Fit(Rect area, Rect now)
    {
        var min = new Size(Math.Min(960, area.Width), Math.Min(600, area.Height));
        if (now.Width <= area.Width && now.Height <= area.Height) return (min, now);
        double w = Math.Min(now.Width, area.Width), h = Math.Min(now.Height, area.Height);
        return (min, new(Math.Max(area.X, Math.Min(now.X, area.Right - w)), Math.Max(area.Y, Math.Min(now.Y, area.Bottom - h)), w, h));
    }
    /// <param name="move">false while the user moves it: then only the smallest size follows the screen</param>
    internal static void Fit(Window w, bool move = true)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h == 0) return;
        var a = System.Windows.Forms.Screen.FromHandle(h).WorkingArea; var d = VisualTreeHelper.GetDpi(w);
        var now = new Rect(w.Left, w.Top, w.Width, w.Height);
        var (min, at) = Fit(new(a.X / d.DpiScaleX, a.Y / d.DpiScaleY, a.Width / d.DpiScaleX, a.Height / d.DpiScaleY), now);
        (w.MinWidth, w.MinHeight) = (min.Width, min.Height);
        if (move && w.WindowState == WindowState.Normal && at != now) (w.Width, w.Height, w.Left, w.Top) = (at.Width, at.Height, at.X, at.Y);
    }

    static bool SystemDark => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
    /// <summary>The title bar takes the page's colour, so window and content read as one surface.</summary>
    void Paint()
    {
        var dark = _api.Settings.Theme == "dark" || _api.Settings.Theme == "system" && SystemDark;
        var c = dark ? Color.FromRgb(0x1C, 0x1C, 0x1E) : Color.FromRgb(0xF5, 0xF5, 0xF7);
        Background = new SolidColorBrush(c);
        _web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        var h = new WindowInteropHelper(this).Handle;
        if (h == 0) return;
        int d = dark ? 1 : 0, bar = c.R | c.G << 8 | c.B << 16;
        DwmSetWindowAttribute(h, 20, ref d, 4); DwmSetWindowAttribute(h, 35, ref bar, 4);
        if (_web.CoreWebView2 is { } w) w.Profile.PreferredColorScheme = _api.Settings.Theme switch { "dark" => CoreWebView2PreferredColorScheme.Dark, "light" => CoreWebView2PreferredColorScheme.Light, _ => CoreWebView2PreferredColorScheme.Auto };
    }

    async Task Open()
    {
        try
        {
            // Crash data of the web view stays on this PC.
            var o = new CoreWebView2EnvironmentOptions { IsCustomCrashReportingEnabled = true, AdditionalBrowserArguments = Environment.GetEnvironmentVariable("ABLAUFPILOT_DEBUG_PORT") is { Length: > 0 } p && int.TryParse(p, out var n) ? "--remote-debugging-port=" + n : "" };
            await _web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, Paths.In("webview"), o));
        }
        catch (Exception e)
        {
            if (_gone) return;
            // This one is of no use any more. The next time the window opens, a new one tries.
            Hide();
            var old = _web;
            Content = _web = new WebView2(); _failed = true;
            old.Dispose(); Paint();
            Refuse(Blocked() ?? Why(e, Updates.Free(Home.Data)));
            return;
        }
        var w = _web.CoreWebView2;
        w.Settings.AreDefaultContextMenusEnabled = false; w.Settings.IsStatusBarEnabled = false; w.Settings.IsZoomControlEnabled = true;
        w.Settings.AreBrowserAcceleratorKeysEnabled = false; w.Settings.IsPasswordAutosaveEnabled = false; w.Settings.IsGeneralAutofillEnabled = false;
        w.Settings.IsReputationCheckingRequired = false; // SmartScreen would ask Microsoft about addresses; only our own pages load here
        w.SetVirtualHostNameToFolderMapping("app.ablaufpilot.local", Path.Combine(AppContext.BaseDirectory, "ui"), CoreWebView2HostResourceAccessKind.Deny);
        // The bridge can start programs, so no other page may ever load in this window.
        w.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(Origin + "/", StringComparison.Ordinal);
        w.NewWindowRequested += (_, e) => e.Handled = true;
        w.WebMessageReceived += async (_, e) => { if (e.Source.StartsWith(Origin + "/", StringComparison.Ordinal)) { _ready = true; var r = await _api.Handle(e.WebMessageAsJson); if (!_gone) _web.CoreWebView2?.PostWebMessageAsJson(r); } };
        Paint();
        w.Navigate(Origin + "/index.html");
    }
    void Send(string name, object data)
    {
        var j = JsonSerializer.Serialize(new { @event = name, data }, Paths.Json);
        Dispatcher.BeginInvoke(() => { if (!_gone) _web.CoreWebView2?.PostWebMessageAsJson(j); });
    }
}
