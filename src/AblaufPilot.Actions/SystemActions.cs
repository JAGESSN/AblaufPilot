using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace AblaufPilot.Actions;

static class SystemActions
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, nint pv, uint ini);

    /// <summary>The name as Windows lists it. An empty one would stand for all processes.</summary>
    internal static string ProcessName(string s)
    {
        var n = s.Trim();
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4].TrimEnd();
        return n.Length > 0 ? n : throw new FlowException(L.T("Der Prozessname ist leer. Hat die Variable einen Wert?", "The process name is empty. Does the variable have a value?"));
    }
    static Process[] Named(string s)
    {
        var name = ProcessName(s);
        if (int.TryParse(s.Trim(), out var id)) try { return [Process.GetProcessById(id)]; } catch (ArgumentException) { return []; }
        return Process.GetProcessesByName(name);
    }
    static bool Running(string s) { var p = Named(s); foreach (var x in p) x.Dispose(); return p.Length > 0; }

    static ServiceController Service(string name)
    {
        var s = ServiceController.GetServices().FirstOrDefault(x => x.ServiceName.Equals(name, StringComparison.OrdinalIgnoreCase) || x.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase));
        return s ?? throw new FlowException(L.T($"Dienst „{name}“ gibt es nicht.", $"Service \"{name}\" does not exist."));
    }
    static bool ServiceIs(string name, string state)
    {
        var s = ServiceController.GetServices().FirstOrDefault(x => x.ServiceName.Equals(name, StringComparison.OrdinalIgnoreCase) || x.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase));
        return state switch { "installed" => s is not null, "missing" => s is null, "running" => s?.Status == ServiceControllerStatus.Running, "paused" => s?.Status == ServiceControllerStatus.Paused, _ => s?.Status == ServiceControllerStatus.Stopped };
    }

    /// <summary>Runs a program of Windows and passes on why it refused.</summary>
    internal static Task Tool(CancellationToken ct, string exe, params string[] args) => Tool(ct, false, exe, args);
    /// <param name="silent">It only writes something when it refuses, and the exit code does not tell.</param>
    internal static async Task Tool(CancellationToken ct, bool silent, string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = ConsoleText.Utf8, RedirectStandardOutput = silent, StandardOutputEncoding = silent ? ConsoleText.Utf8 : null };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        try
        {
            var said = silent ? p.StandardOutput.ReadToEndAsync(ct) : Task.FromResult("");
            var text = await p.StandardError.ReadToEndAsync(ct).WaitAsync(TimeSpan.FromSeconds(30), ct) + await said.WaitAsync(TimeSpan.FromSeconds(30), ct); await p.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(30), ct);
            if (p.ExitCode != 0 || silent && text.Trim().Length > 0) throw new FlowException(L.T("Windows hat das abgelehnt: ", "Windows refused this: ") + (text.Trim().Length > 0 ? string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : new System.ComponentModel.Win32Exception(p.ExitCode).Message));
        }
        catch (System.TimeoutException) { /* it has accepted and is at work */ }
    }

    /// <summary>How long a WAV file plays. Windows plays it in the background, because a waiting call could not be stopped.</summary>
    static TimeSpan Length(string wav)
    {
        using var r = new BinaryReader(File.OpenRead(wav)); var s = r.BaseStream; s.Position = 12; double rate = 0;
        while (s.Position + 8 <= s.Length)
        {
            var id = new string(r.ReadChars(4)); long n = r.ReadUInt32(), at = s.Position;
            if (id == "fmt ") { s.Position += 8; rate = r.ReadUInt32(); }
            if (id == "data") return TimeSpan.FromSeconds(rate > 0 ? Math.Min(n, s.Length - at) / rate + 0.1 : 0);
            s.Position = at + n + n % 2;
        }
        return default;
    }

    static EnvironmentVariableTarget Scope(Ctx c) => c.Text("scope") switch { "machine" => EnvironmentVariableTarget.Machine, "process" => EnvironmentVariableTarget.Process, _ => EnvironmentVariableTarget.User };
    /// <summary>What a program started now gets to see. Windows joins both values of PATH, otherwise the one of the user wins.</summary>
    internal static string? Seen(string name, string? user, string? pc) => name.Equals("PATH", StringComparison.OrdinalIgnoreCase) && user is not null && pc is not null ? pc.TrimEnd(';') + ";" + user : user ?? pc;
    static void SetEnv(Ctx c, string? v)
    {
        try
        {
            var n = c.Text("name"); Environment.SetEnvironmentVariable(n, v, Scope(c));
            if (Scope(c) != EnvironmentVariableTarget.Process) Environment.SetEnvironmentVariable(n, Seen(n, Environment.GetEnvironmentVariable(n, EnvironmentVariableTarget.User), Environment.GetEnvironmentVariable(n, EnvironmentVariableTarget.Machine)));
        }
        catch (ArgumentException e) { throw new FlowException(L.T($"Die Variable „{Val.Short(c.Text("name"), 100)}“ lässt sich nicht ändern. Der Name darf kein „=“ enthalten, und Name oder Wert dürfen nicht zu lang sein.", $"The variable \"{Val.Short(c.Text("name"), 100)}\" cannot be changed. The name must not contain \"=\", and name or value must not be too long."), e); }
        catch (System.Security.SecurityException e) { throw new FlowException(L.T("Systemweite Variablen brauchen Administratorrechte.", "System-wide variables need administrator rights."), e); }
    }

    /// <summary>Why Windows did not change a service.</summary>
    internal static string Refused(string name, InvalidOperationException e) => L.T($"Dienst „{name}“: ", $"Service \"{name}\": ") + (e.InnerException?.Message ?? e.Message).TrimEnd('.', ' ') + "."
        + (e.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 5 } ? L.T(" Dafür sind Administratorrechte nötig.", " This needs administrator rights.") : "");
    /// <summary>Written by .NET itself, because GDI+ calls every problem a generic error.</summary>
    internal static void SaveImage(System.Drawing.Image b, string path)
    {
        if (Directory.Exists(path)) throw new FlowException(L.T($"„{path}“ ist ein Ordner. Bitte auch einen Dateinamen angeben.", $"\"{path}\" is a folder. Please enter a file name, too."));
        using var m = new MemoryStream(); b.Save(m, Path.GetExtension(path).ToLowerInvariant() switch { ".jpg" or ".jpeg" => System.Drawing.Imaging.ImageFormat.Jpeg, ".bmp" => System.Drawing.Imaging.ImageFormat.Bmp, ".gif" => System.Drawing.Imaging.ImageFormat.Gif, ".tif" or ".tiff" => System.Drawing.Imaging.ImageFormat.Tiff, _ => System.Drawing.Imaging.ImageFormat.Png });
        if (Path.GetDirectoryName(path) is { Length: > 0 } d) Directory.CreateDirectory(d);
        File.WriteAllBytes(path, m.ToArray());
    }

    internal static string NoPrinter(string name, string[] all) => all.Length == 0 ? L.T("Es ist kein Drucker installiert.", "No printer is installed.") : L.T($"Drucker „{name}“ gibt es nicht. Vorhanden: ", $"Printer \"{name}\" does not exist. Available: ") + string.Join(", ", all);

    /// <summary>Only the search for a name ends with a socket error. Anything else means that there is no way to the address.</summary>
    internal static string PingProblem(PingException e) => e.InnerException is System.Net.Sockets.SocketException ? "UnknownHost" : IPStatus.DestinationNetworkUnreachable.ToString();

    internal static Func<ProcessStartInfo, Process?> Launch = Process.Start;
    /// <summary>While Windows asks which app to use, a further start only returns after the answer. Stopping the flow must work all the same.</summary>
    static Task<Process?> Start(Ctx c, ProcessStartInfo psi) => Task.Factory.StartNew(() => Launch(psi), default, TaskCreationOptions.LongRunning, TaskScheduler.Default).WaitAsync(c.Ct);

    /// <summary>.NET wraps what Windows says in an English sentence.</summary>
    internal static FlowException NoStart(string app, System.ComponentModel.Win32Exception e) => new(L.T($"„{app}“ lässt sich nicht starten: ", $"\"{app}\" cannot be started: ") + new System.ComponentModel.Win32Exception(e.NativeErrorCode).Message, e);

    public static void Register(Registry r)
    {
        var g = r.Group("system", "System", "System", "cpu");
        g.Add("run", "Programm starten", "Run application").P("app", "file", "Programm, Dokument oder Adresse", "Application, document or address", true).Text("args", "Argumente", "Arguments").P("folder", "folder", "Arbeitsordner", "Working folder").Enum("style", "Fenster", "Window", "normal|Normal|Normal", "max|Maximiert|Maximized", "min|Minimiert|Minimized", "hidden|Versteckt|Hidden")
            .Enum("wait", "Danach", "After launch", "no|Sofort weitermachen|Continue immediately", "loaded|Warten, bis es bereit ist|Wait until loaded", "exit|Warten, bis es beendet ist|Wait until it completes").Num("timeout", "Höchstens warten (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "0", when: "wait=loaded|exit").Bool("admin", "Als Administrator", "Run as administrator")
            .Out("AppProcessId", "Prozess-ID", "Process ID").Out("Window", "Fenster", "Window").Out("AppExitCode", "Exitcode", "Exit code").Find("application öffnen launch exe app").Do(async c =>
        {
            var app = Environment.ExpandEnvironmentVariables(c.Text("app").Trim().Trim('"'));
            // Plain names such as "notepad" are looked up by Windows; relative paths and files that are there belong to the flow folder.
            if (!app.Contains(':') && (app.Contains('\\') || app.Contains('/') || Path.HasExtension(app) && File.Exists(c.Path("app")))) app = c.Path("app");
            if (app.Length == 0) throw new FlowException(L.T("Welches Programm? Die Angabe ist leer.", "Which program? Nothing is given."));
            if (c.Text("folder").Length > 0 && !Directory.Exists(c.Path("folder"))) throw new FlowException(L.T($"Ordner nicht gefunden: {c.Path("folder")}", $"Folder not found: {c.Path("folder")}"));
            var psi = new ProcessStartInfo(app, c.Text("args")) { UseShellExecute = true, WorkingDirectory = c.Text("folder").Length > 0 ? c.Path("folder") : "", WindowStyle = c.Text("style") switch { "max" => ProcessWindowStyle.Maximized, "min" => ProcessWindowStyle.Minimized, "hidden" => ProcessWindowStyle.Hidden, _ => ProcessWindowStyle.Normal } };
            if (c.Bool("admin")) psi.Verb = "runas";
            Process? p;
            try { p = await Start(c, psi); }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { throw new FlowException(L.T($"Windows durfte „{app}“ nicht als Administrator starten, die Nachfrage wurde abgelehnt.", $"Windows was not allowed to start \"{app}\" as administrator, the prompt was declined."), e); }
            catch (System.ComponentModel.Win32Exception e) { throw NoStart(app, e); }
            using (p)
            {
                c.Out("AppProcessId", (double)(p?.Id ?? 0)); c.Out("Window", ""); c.Out("AppExitCode", "");
                if (c.Text("wait") == "no") return;
                if (p is null) { c.Log(L.T($"„{app}“ hat ein schon laufendes Programm übernommen. Darauf lässt sich nicht warten, der Flow läuft sofort weiter.", $"A program that was already running took over \"{app}\". Waiting for that is not possible, the flow continues at once."), "warn"); return; }
                var max = c.Num("timeout");
                if (c.Text("wait") == "exit") { await c.WaitFor(() => Task.FromResult(p.HasExited), max, 100); c.Out("AppExitCode", (double)p.ExitCode); return; }
                nint window = 0; var hidden = c.Text("style") == "hidden"; // may never show a window
                await c.WaitFor(() => { p.Refresh(); return Task.FromResult(p.HasExited || hidden || (window = p.MainWindowHandle) != 0 || (window = Native.Consoles().FirstOrDefault(x => x.Pid == p.Id).Window) != 0); }, max > 0 ? max : 60, 100);
                if (!p.HasExited) { try { p.WaitForInputIdle(5000); } catch (InvalidOperationException) { } if (window != 0) c.Out("Window", WindowRef.From(window)); }
            }
        });
        g.Add("kill", "Prozess beenden", "Terminate process").Text("process", "Prozessname oder ID", "Process name or ID", true).Danger().Do(c =>
        {
            var l = Named(c.Text("process"));
            if (l.Length == 0) throw new FlowException(L.T($"Prozess „{c.Text("process")}“ läuft nicht.", $"Process \"{c.Text("process")}\" is not running."));
            foreach (var p in l) using (p) try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception e) { throw new FlowException(L.T($"„{p.ProcessName}“ darf nicht beendet werden: ", $"\"{p.ProcessName}\" must not be terminated: ") + e.Message, e); }
        });
        string[] run = ["running|Läuft|Is running", "stopped|Läuft nicht|Is not running"];
        g.Add("ifProcess", "Wenn Prozess", "If process", Shape.If).Text("process", "Prozessname oder ID", "Process name or ID", true).Enum("state", "Prüfen", "Check", run).If(c => Running(c.Text("process")) == (c.Text("state") == "running"));
        g.Add("waitProcess", "Auf Prozess warten", "Wait for process").Text("process", "Prozessname oder ID", "Process name or ID", true).Enum("state", "Bis er", "Until it", run).Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30").Do(c => c.WaitFor(() => Task.FromResult(Running(c.Text("process")) == (c.Text("state") == "running")), c.Num("timeout"), 300));
        g.Add("ping", "Ping", "Ping").Text("host", "Rechnername oder IP", "Host name or IP", true).Num("timeout", "Höchstens warten (s)", "Timeout (s)", "5").Out("PingResult", "Ergebnis", "Result").Out("RoundTripTime", "Antwortzeit (ms)", "Round trip time (ms)").Do(async c =>
        {
            using var p = new Ping(); PingReply? a = null; var problem = "";
            try { a = await p.SendPingAsync(c.Text("host").Trim(), TimeSpan.FromSeconds(Math.Clamp(c.Num("timeout"), 0.1, 600)), cancellationToken: c.Ct); } catch (PingException e) { problem = PingProblem(e); }
            catch (ArgumentException e) { throw new FlowException(L.T($"„{c.Text("host")}“ lässt sich nicht anpingen. Bitte einen Rechnernamen oder eine andere Adresse angeben.", $"\"{c.Text("host")}\" cannot be pinged. Please enter a host name or another address."), e); }
            c.Out("PingResult", a?.Status.ToString() ?? problem); c.Out("RoundTripTime", (double)(a?.RoundtripTime ?? 0));
        });
        string[] scope = ["user|Benutzer|User", "machine|System|System", "process|Nur dieser Lauf|This process only"];
        g.Add("getEnv", "Umgebungsvariable lesen", "Get Windows environment variable").Text("name", "Name", "Name", true).Out("EnvironmentVariableValue", "Wert", "Value").Do(c => { var n = c.Text("name"); c.Out("EnvironmentVariableValue", Environment.GetEnvironmentVariable(n) ?? Environment.GetEnvironmentVariable(n, EnvironmentVariableTarget.User) ?? Environment.GetEnvironmentVariable(n, EnvironmentVariableTarget.Machine) ?? ""); });
        g.Add("setEnv", "Umgebungsvariable setzen", "Set Windows environment variable").Text("name", "Name", "Name", true).Text("value", "Wert", "Value", true).Enum("scope", "Gültig für", "Scope", scope).Do(c => SetEnv(c, c.Text("value")));
        g.Add("deleteEnv", "Umgebungsvariable löschen", "Delete Windows environment variable").Text("name", "Name", "Name", true).Enum("scope", "Gültig für", "Scope", scope).Danger().Do(c => SetEnv(c, null));

        g = r.Group("service", "Windows-Dienste", "Windows services", "server-cog");
        string[] st = ["running|Läuft|Is running", "stopped|Angehalten ist|Is stopped", "paused|Pausiert ist|Is paused", "installed|Installiert ist|Is installed", "missing|Nicht installiert ist|Is not installed"];
        ActionDef S(ActionDef a) => a.Text("service", "Dienst (Name oder Anzeigename)", "Service (name or display name)", true);
        S(g.Add("if", "Wenn Dienst", "If service", Shape.If)).Enum("state", "Prüfen, ob er", "Check if it", st).If(c => ServiceIs(c.Text("service"), c.Text("state")));
        S(g.Add("wait", "Auf Dienst warten", "Wait for service")).Enum("state", "Bis er", "Until it", st).Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30").Do(c => c.WaitFor(() => Task.FromResult(ServiceIs(c.Text("service"), c.Text("state"))), c.Num("timeout"), 400));
        void Change(string id, string de, string en, Action<ServiceController> act, ServiceControllerStatus target) => S(g.Add(id, de, en)).Do(async c =>
        {
            using var s = Service(c.Text("service"));
            if (s.Status == target) return;
            try { act(s); } catch (InvalidOperationException e) { throw new FlowException(Refused(s.DisplayName, e), e); }
            await c.WaitFor(() => { s.Refresh(); return Task.FromResult(s.Status == target); }, 30, 250);
        });
        Change("start", "Dienst starten", "Start service", s => s.Start(), ServiceControllerStatus.Running);
        Change("stop", "Dienst anhalten", "Stop service", s => s.Stop(), ServiceControllerStatus.Stopped);
        Change("pause", "Dienst pausieren", "Pause service", s => s.Pause(), ServiceControllerStatus.Paused);
        Change("resume", "Dienst fortsetzen", "Resume service", s => s.Continue(), ServiceControllerStatus.Running);

        g = r.Group("workstation", "Arbeitsstation", "Workstation", "monitor");
        g.Add("screenshot", "Bildschirmfoto aufnehmen", "Take screenshot").Enum("what", "Aufnehmen", "Capture", "all|Alle Bildschirme|All screens", "primary|Hauptbildschirm|Primary screen", "window|Aktives Fenster|Foreground window").Enum("to", "Speichern in", "Save to", "file|Datei|File", "clipboard|Zwischenablage|Clipboard").P("file", "save", "Bilddatei (.png)", "Image file (.png)", true, when: "to=file").Do(async c =>
        {
            var a = c.Text("what") switch { "primary" => System.Windows.Forms.Screen.PrimaryScreen!.Bounds, "window" => System.Drawing.Rectangle.Intersect(Native.Screen, WindowRef.From(Native.GetForegroundWindow()).Bounds), _ => Native.Screen };
            using var b = Native.Capture(a);
            if (c.Text("to") == "clipboard") { await Native.Sta(() => { System.Windows.Forms.Clipboard.SetImage(b); return 0; }); return; }
            SaveImage(b, c.Path("file"));
        });
        g.Add("print", "Dokument drucken", "Print document").P("file", "file", "Dokument", "Document", true).Do(async c =>
        {
            var f = c.Path("file");
            if (!File.Exists(f)) throw new FlowException(L.T($"Datei nicht gefunden: {f}", $"File not found: {f}"));
            try { using var p = await Start(c, new ProcessStartInfo(f) { Verb = "print", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Minimized }); }
            catch (System.ComponentModel.Win32Exception e) { throw new FlowException(L.T("Für diesen Dateityp kennt Windows kein Druckprogramm.", "Windows knows no program to print this file type."), e); }
        });
        g.Add("getPrinter", "Standarddrucker lesen", "Get default printer").Out("PrinterName", "Drucker", "Printer").Do(c =>
        {
            var n = Native.DefaultPrinter(); c.Out("PrinterName", n);
            if (n.Length == 0) c.Log(L.T("Es ist kein Standarddrucker festgelegt.", "No default printer is set."), "warn");
        });
        g.Add("setPrinter", "Standarddrucker festlegen", "Set default printer").Text("name", "Drucker", "Printer", true).Do(c =>
        {
            if (!Native.SetDefaultPrinter(c.Text("name"))) throw new FlowException(NoPrinter(c.Text("name"), [.. System.Drawing.Printing.PrinterSettings.InstalledPrinters.Cast<string>()]));
        });
        g.Add("desktop", "Desktop anzeigen", "Show desktop").Enum("mode", "Aktion", "Action", "show|Alle Fenster minimieren|Minimize all windows", "restore|Fenster wiederherstellen|Restore windows").Do(async c =>
        {
            var show = c.Text("mode") == "show";
            await Native.Sta(() => { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!; if (show) s.MinimizeAll(); else s.UndoMinimizeALL(); return 0; });
        });
        g.Add("sound", "Ton abspielen", "Play sound").Enum("what", "Ton", "Sound", "info|Hinweis|Information", "warning|Warnung|Warning", "error|Fehler|Error", "file|WAV-Datei|WAV file").P("file", "file", "WAV-Datei", "WAV file", true, when: "what=file").Do(async c =>
        {
            switch (c.Text("what"))
            {
                case "file":
                    var f = c.Path("file");
                    using (var p = new System.Media.SoundPlayer(f))
                        try { p.Load(); p.Play(); await Task.Delay(Length(f), c.Ct); } catch (Exception e) when (e is InvalidOperationException or IOException) { throw new FlowException(L.T("Die WAV-Datei kann nicht abgespielt werden.", "The WAV file cannot be played."), e); }
                        finally { p.Stop(); }
                    break;
                case "warning": System.Media.SystemSounds.Exclamation.Play(); break;
                case "error": System.Media.SystemSounds.Hand.Play(); break;
                default: System.Media.SystemSounds.Asterisk.Play(); break;
            }
        });
        g.Add("getResolution", "Bildschirmauflösung lesen", "Get screen resolution").Out("ScreenWidth", "Breite", "Width").Out("ScreenHeight", "Höhe", "Height").Out("ScreenFrequency", "Bildwiederholrate", "Refresh rate").Do(c => { var d = Mode(); c.Out("ScreenWidth", (double)d.dmPelsWidth); c.Out("ScreenHeight", (double)d.dmPelsHeight); c.Out("ScreenFrequency", (double)d.dmDisplayFrequency); });
        g.Add("setResolution", "Bildschirmauflösung setzen", "Set screen resolution").Num("width", "Breite", "Width", "1920").Num("height", "Höhe", "Height", "1080").Do(c =>
        {
            var d = Mode(); d.dmPelsWidth = (uint)c.Int("width"); d.dmPelsHeight = (uint)c.Int("height"); d.dmFields = 0x80000 | 0x100000;
            if (Native.ChangeDisplaySettings(ref d, 2) != 0) throw new FlowException(L.T("Diese Auflösung unterstützt der Bildschirm nicht.", "The screen does not support this resolution."));
            Native.ChangeDisplaySettings(ref d, 0);
        });
        g.Add("screensaver", "Bildschirmschoner steuern", "Control screen saver").Enum("mode", "Aktion", "Action", "enable|Einschalten|Enable", "disable|Ausschalten|Disable", "start|Starten|Start").Do(c =>
        {
            if (c.Text("mode") == "start") Native.PostMessage(Native.GetForegroundWindow(), 0x112, 0xF140, 0);
            else if (!SystemParametersInfo(0x11, c.Text("mode") == "enable" ? 1u : 0u, 0, 3)) throw new FlowException(L.T("Windows erlaubt die Änderung nicht.", "Windows does not allow this change."));
        });
        g.Add("recycleBin", "Papierkorb leeren", "Empty recycle bin").Danger().Do(c => { Native.SHEmptyRecycleBin(0, null, 7); });
        g.Add("lock", "Arbeitsstation sperren", "Lock workstation").Danger().Do(c => { if (!Native.LockWorkStation()) throw new FlowException(L.T("Windows konnte nicht gesperrt werden.", "Windows could not be locked.")); });
        g.Add("logoff", "Benutzer abmelden", "Log off user").Danger().Do(c => Tool(c.Ct, "shutdown.exe", "/l"));
        g.Add("shutdown", "Computer herunterfahren", "Shutdown computer").Enum("mode", "Aktion", "Action", "shutdown|Herunterfahren|Shut down", "restart|Neu starten|Restart", "hibernate|Ruhezustand|Hibernate").Num("delay", "Vorlauf (s)", "Delay (s)", "30", when: "mode=shutdown|restart").Bool("force", "Programme zwangsweise schließen", "Force programs to close").Danger().Do(c =>
        {
            if (c.Text("mode") == "hibernate") return Tool(c.Ct, true, "shutdown.exe", "/h");
            List<string> a = [c.Text("mode") == "restart" ? "/r" : "/s", "/t", Math.Clamp(c.Int("delay"), 0, 315360000).ToString()];
            if (c.Bool("force")) a.Add("/f");
            return Tool(c.Ct, "shutdown.exe", [.. a]);
        });

        static Native.DEVMODE Mode()
        {
            var d = new Native.DEVMODE { dmSize = (ushort)Marshal.SizeOf<Native.DEVMODE>() };
            return Native.EnumDisplaySettings(null, -1, ref d) ? d : throw new FlowException(L.T("Die Auflösung ist nicht lesbar.", "The resolution cannot be read."));
        }
    }
}
