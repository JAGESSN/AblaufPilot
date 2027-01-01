using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace AblaufPilot.FakeSap;

/// <summary>
/// Stands in for SAP GUI for Windows, built after SAP's public documentation. It shows what the documentation says, not how
/// every real system behaves. For trying things by hand: start it, then sign in to "Fake [TEST]" as user / geheim.
/// Options: --name X (entry in the running object table), --disabled, --readonly, --norecord, --ask, --offscreen, --scripts FOLDER, --parent PID
/// </summary>
static class Program
{
    [DllImport("ole32.dll")] static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable table);
    [DllImport("ole32.dll", CharSet = CharSet.Unicode)] static extern int CreateItemMoniker(string delimiter, string item, out IMoniker moniker);

    [STAThread]
    static void Main(string[] args)
    {
        string? Opt(string n) => Array.IndexOf(args, n) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        var app = new App
        {
            Disabled = args.Contains("--disabled"), ReadOnly = args.Contains("--readonly"), NoRecord = args.Contains("--norecord"), Ask = args.Contains("--ask"), Offscreen = args.Contains("--offscreen"),
            Scripts = Opt("--scripts") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"SAP\SAP GUI\Scripts"),
        };
        GetRunningObjectTable(0, out var table);
        CreateItemMoniker("!", Opt("--name") ?? "SAPGUI", out var moniker);
        var cookie = table.Register(1, new Entrance { App = app }, moniker);
        if (Opt("--parent") is { } pid)
            new Thread(() => { try { Process.GetProcessById(int.Parse(pid)).WaitForExit(); } catch (ArgumentException) { } Environment.Exit(0); }) { IsBackground = true }.Start();
        Application.EnableVisualStyles();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var logon = new LogonForm(app.Offscreen) { Text = "SAP Logon (nachgebaut)", ClientSize = new(360, 200), StartPosition = FormStartPosition.Manual, Location = app.Offscreen ? new(-4000, -4000) : new(60, 60), ShowInTaskbar = !app.Offscreen };
        var list = new ListBox { Dock = DockStyle.Fill }; list.Items.AddRange([.. App.Systems]);
        list.DoubleClick += (_, _) => { if (list.SelectedItem is string s) app.OpenConnection(s, true, true); };
        logon.Controls.Add(list);
        Application.Run(logon);
        table.Revoke(cookie);
    }
}

sealed class LogonForm(bool quiet) : Form { protected override bool ShowWithoutActivation => quiet; }

/// <summary>What stands in the running object table.</summary>
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Entrance : StandardOleMarshalObject
{
    internal App App = null!;
    public object GetScriptingEngine()
    {
        if (App.Disabled) throw new UnauthorizedAccessException();
        if (App.Ask) Thread.Sleep(8000); // the question whether a script may connect, which nobody answers
        return App;
    }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class App : Node
{
    internal static readonly string[] Systems = ["Fake [TEST]", "Doppelt [TEST]", "SSO [TEST]", "Gesperrt [TEST]", "QAS (Kopie PRD)", "PRD Produktion"];
    internal bool Disabled, ReadOnly, NoRecord, Ask, Offscreen;
    internal string Scripts = "", Error = "";
    public App() { FullId = "/app"; TypeName = "GuiApplication"; Name = "app"; }
    public string ConnectionErrorText => Error;
    public int MajorVersion => 8000;
    public object? ActiveSession => Kids.SelectMany(c => c.Kids).LastOrDefault();
    int _next;
    public object? OpenConnection(string description, object? sync = null, object? raise = null)
    {
        Error = "";
        if (!Systems.Contains(description)) { Error = "SAP Logon-Verbindungseintrag wurde nicht gefunden"; return raise is false ? null : throw Gui.Err(1000, "SAP Logon connection entry not found."); }
        var con = Add($"con[{_next++}]", "GuiConnection", new Connection { Description = description, App = this });
        if (!con.DisabledByServer) con.New();
        return con;
    }
    internal Point Origin(Node n) => n.Ses!.View!.PointToScreen(Point.Empty);
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Connection : Node
{
    internal App App = null!;
    int _next;
    public string Description { get; internal set; } = "";
    public bool DisabledByServer => Description.StartsWith("Gesperrt");
    public override object Children => DisabledByServer ? throw Gui.Err(624, "The scripting support has been disabled by the server.") : base.Children;
    public object Sessions => Children;
    internal Session New()
    {
        var s = Add($"ses[{_next}]", "GuiSession", new Session { Con = this, Fake = App, Number = ++_next });
        s.Start(Kids.Count > 1 ? (Session)Kids[0] : null);
        return s;
    }
    /// <summary>A further session comes by itself after a moment, or never when there are too many.</summary>
    internal void Later(Action<Session> then) { if (Kids.Count < 3) { var t = new System.Windows.Forms.Timer { Interval = 300 }; t.Tick += (_, _) => { t.Dispose(); then(New()); }; t.Start(); } }
    public void CloseSession(string id) { if (Kids.Find(k => k.FullId == id) is Session s) End(s); else throw Gui.Err(619, "The control could not be found by id."); }
    public void CloseConnection() { foreach (var s in Kids.OfType<Session>().ToList()) End(s); App.Kids.Remove(this); }
    internal void End(Session s) { Kids.Remove(s); s.View?.Close(); if (Kids.Count == 0) App.Kids.Remove(this); }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Session : Node
{
    internal Connection Con = null!; internal App Fake = null!; internal Screen? Screen; internal View? View; internal Visual? Focus;
    internal int Number, Trips, Delay = 60; internal string Client = "", User = "", Lang = "DE", Tcode = "S000";
    readonly StringBuilder _script = new(); bool _record; int _busy;

    public object Info => new Info { S = this };
    public bool Busy => _busy > 0;
    public object? ActiveWindow => Kids.LastOrDefault();
    internal void Start(Session? from)
    {
        Ses = this;
        View = new(this); View.Show();
        Screen = new(this);
        if (from is not null) (Client, User, Lang) = (from.Client, from.User, from.Lang);
        if (from is null && Con.Description.StartsWith("SSO")) (Client, User) = ("100", "SSOUSER");
        if (User.Length > 0) Screen.Show("SESSION_MANAGER"); else Screen.Login();
    }

    /// <summary>Everything that needs the server takes a moment, during which the session is busy.</summary>
    internal void Server(Action? then)
    {
        _busy++; Trips++;
        var t = new System.Windows.Forms.Timer { Interval = Delay };
        t.Tick += (_, _) => { t.Dispose(); try { Say("", ""); then?.Invoke(); } finally { _busy--; View?.Invalidate(); } };
        t.Start();
    }
    internal void Say(string kind, string text, string cls = "", string nr = "") { if (At("wnd[0]/sbar") is Status s) (s.Kind, s.Value, s.Cls, s.Nr) = (kind, text, cls, nr); }

    public void StartTransaction(string code) { if (Fake.ReadOnly) throw Gui.Err(637, "Permission denied."); Note(null, $"session.startTransaction \"{code}\""); Server(() => Screen!.Show(code.ToUpperInvariant())); }
    public void EndTransaction() => StartTransaction("SESSION_MANAGER");
    public void SendCommand(string cmd) => Server(() => Screen!.Command(cmd));
    public void CreateSession() => Con.Later(_ => { });

    public object? FindByPosition(int x, int y, object? raise = null)
    {
        var p = View!.PointToClient(new(x, y));
        var top = Kids.LastOrDefault();
        var hit = top?.All().Where(n => n.Box.Contains(p)).OrderBy(n => n.Box.Width * n.Box.Height).FirstOrDefault();
        return hit is not null ? new Coll([hit.FullId, ""]) : raise is false ? null : throw Gui.Err(616, "The control could not be found by position.");
    }

    public string RecordFile { get; set; } = "";
    public bool SaveAsUnicode { get; set; }
    public bool Record
    {
        get => _record;
        set
        {
            if (value && Fake.NoRecord) throw Gui.Err(637, "Permission denied.");
            if (value && !_record) _script.Clear().Append(Head);
            if (!value && _record && RecordFile.Length > 0) { Directory.CreateDirectory(Fake.Scripts); File.WriteAllText(Path.Combine(Fake.Scripts, RecordFile), _script.ToString(), SaveAsUnicode ? Encoding.Unicode : Encoding.Latin1); }
            _record = value;
        }
    }
    internal void Note(Node? on, string code) { if (_record) _script.Append(on is null ? code : $"session.findById(\"{on.FullId[(FullId.Length + 1)..]}\"){code}").Append("\r\n"); }
    const string Head = "If Not IsObject(application) Then\r\n   Set SapGuiAuto  = GetObject(\"SAPGUI\")\r\n   Set application = SapGuiAuto.GetScriptingEngine\r\nEnd If\r\nIf Not IsObject(connection) Then\r\n   Set connection = application.Children(0)\r\nEnd If\r\nIf Not IsObject(session) Then\r\n   Set session    = connection.Children(0)\r\nEnd If\r\nIf IsObject(WScript) Then\r\n   WScript.ConnectObject session,     \"on\"\r\n   WScript.ConnectObject application, \"on\"\r\nEnd If\r\n";

    internal void Key(Win w, int key) => Screen!.Key(w, key);
    internal void Shut(Win w) { if (Kids.Count > 1) Kids.Remove(w); else Con.End(this); }
}

/// <summary>The window of a session. It only draws boxes; that is enough to see and to point at things.</summary>
sealed class View : Form
{
    readonly Session _s;
    public View(Session s)
    {
        _s = s; Text = "SAP (nachgebaut)"; ClientSize = new(860, 560); DoubleBuffered = true; StartPosition = FormStartPosition.Manual; BackColor = Color.White;
        Location = s.Fake.Offscreen ? new(-4000, -4000) : new(120 + 40 * s.Number, 120 + 40 * s.Number); ShowInTaskbar = !s.Fake.Offscreen;
    }
    protected override bool ShowWithoutActivation => _s.Fake.Offscreen;
    protected override void OnPaint(PaintEventArgs e)
    {
        foreach (var w in _s.Kids)
        {
            e.Graphics.FillRectangle(Brushes.WhiteSmoke, w.Box); e.Graphics.DrawRectangle(Pens.SteelBlue, w.Box);
            e.Graphics.DrawString(((Visual)w).Text, Font, Brushes.Black, w.Box.X + 6, w.Box.Y + 4);
            foreach (var n in w.All().OfType<Visual>().Where(n => n.Box.Width > 0 && n.Kids.Count == 0)) { e.Graphics.DrawRectangle(Pens.Silver, n.Box); e.Graphics.DrawString(n is Tick t ? (t.On ? "☑ " : "☐ ") + n.Text : n.Text, Font, Brushes.Black, n.Box.X + 3, n.Box.Y + 3); }
        }
    }
    protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); if (_s.Con.Kids.Contains(_s)) _s.Con.End(_s); }
}
