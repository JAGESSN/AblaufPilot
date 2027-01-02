using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AblaufPilot.Actions;

/// <summary>Late bound COM calls. Nothing of SAP has to be shipped, and 32-bit and 64-bit programs both answer.</summary>
static class Ole
{
    /// <summary>Set for the thread that works on a step. A step that was stopped or ran out of time must not go on clicking.</summary>
    [ThreadStatic] internal static CancellationToken Ct;

    static object? Invoke(object o, string name, BindingFlags how, object?[] args)
    {
        for (var i = 0; ; i++)
        {
            Ct.ThrowIfCancellationRequested();
            try { return o.GetType().InvokeMember(name, how, null, o, args, null, CultureInfo.InvariantCulture, null); }
            catch (Exception e)
            {
                var x = e is TargetInvocationException { InnerException: { } inner } ? inner : e;
                // The other program is showing a menu or is in the middle of something: RPC_E_CALL_REJECTED, RPC_E_SERVERCALL_RETRYLATER
                if (x.HResult is not (unchecked((int)0x80010001) or unchecked((int)0x8001010A)) || i > 150) { if (x == e) throw; System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(x); }
            }
            Thread.Sleep(200);
        }
    }
    public static object? Get(object o, string name, params object?[] args) => Invoke(o, name, BindingFlags.GetProperty | (args.Length > 0 ? BindingFlags.InvokeMethod : 0), args);
    public static object? Call(object o, string name, params object?[] args) => Invoke(o, name, BindingFlags.InvokeMethod, args);
    public static void Set(object o, string name, object? value) => Invoke(o, name, BindingFlags.SetProperty, [value]);
    public static string Text(object o, string name, params object?[] args) => Convert.ToString(args.Length > 0 ? Call(o, name, args) : Get(o, name), CultureInfo.InvariantCulture) ?? "";
    public static int Int(object o, string name, params object?[] args) => Convert.ToInt32(args.Length > 0 ? Call(o, name, args) : Get(o, name), CultureInfo.InvariantCulture);
    public static bool Flag(object o, string name, params object?[] args) => Convert.ToBoolean(args.Length > 0 ? Call(o, name, args) : Get(o, name), CultureInfo.InvariantCulture);
    /// <summary>A property that older versions or other kinds of objects do not have.</summary>
    public static T? Try<T>(Func<T> read) { try { return read(); } catch (Exception e) when (e is COMException or MissingMemberException or ArgumentException or InvalidCastException or FormatException or NotImplementedException or TargetParameterCountException) { return default; } }
    public static IEnumerable<object> Items(object? list)
    {
        if (list is null) yield break;
        if (list is object[] plain) { foreach (var x in plain) yield return x; yield break; }
        var n = Int(list, "Count");
        for (var i = 0; i < n; i++) if (Call(list, "ElementAt", i) is { } x) yield return x;
    }
}

/// <summary>
/// Connection to SAP GUI for Windows through "SAP GUI Scripting", the interface SAP documents for this purpose.
/// SAP puts itself into the Windows table of running objects under the name SAPGUI.
/// </summary>
static class Sap
{
    /// <summary>Tests use another name, so that they never touch a real SAP.</summary>
    internal static string RotName = "SAPGUI";
    static object? _app;

    [DllImport("ole32.dll")] static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable table);
    [DllImport("ole32.dll")] static extern int CreateBindCtx(int reserved, out IBindCtx ctx);

    static List<object> Running()
    {
        var found = new List<object>();
        if (GetRunningObjectTable(0, out var table) != 0 || CreateBindCtx(0, out var ctx) != 0) return found;
        table.EnumRunning(out var all);
        var one = new IMoniker[1];
        while (all.Next(1, one, 0) == 0)
            try
            {
                one[0].GetDisplayName(ctx, null!, out var name);
                if (name.TrimStart('!').Equals(RotName, StringComparison.OrdinalIgnoreCase) && table.GetObject(one[0], out var o) == 0) found.Add(o);
            }
            catch (Exception e) when (e is COMException or UnauthorizedAccessException) { /* the entry of another program that just ended */ }
        return found;
    }

    /// <summary>The scripting engine of the running SAP GUI, null when there is none. Kept, because SAP may ask the user each time.</summary>
    public static object? Engine()
    {
        if (_app is { } known) try { Ole.Int(Ole.Get(known, "Children")!, "Count"); return known; } catch (Exception e) when (e is COMException or InvalidComObjectException or MissingMemberException) { _app = null; }
        Exception? last = null;
        foreach (var o in Running())
            try { if (Ole.Call(o, "GetScriptingEngine") is { } app) return _app = app; }
            catch (Exception e) when (e is COMException or MissingMemberException or UnauthorizedAccessException) { last = e; }
        if (last is not null) throw new FlowException(Off, last);
        return null;
    }
    internal static void Forget() => _app = null;

    static string Off => L.T("SAP GUI Scripting ist auf diesem PC ausgeschaltet. Einschalten: in SAP Logon unter Optionen > Barrierefreiheit & Skripting > Skripting. Ist die Einstellung gesperrt, hilft die SAP-Administration.",
        "SAP GUI Scripting is switched off on this PC. To switch it on: in SAP Logon under Options > Accessibility & Scripting > Scripting. If the setting is locked, ask your SAP administrators.");
    static string OffServer => L.T("Das SAP-System erlaubt kein Scripting. Die SAP-Administration muss dafür den Parameter sapgui/user_scripting einschalten.",
        "The SAP system does not allow scripting. Your SAP administrators have to switch on the parameter sapgui/user_scripting for it.");
    internal static string ReadOnly => L.T("Das SAP-System erlaubt Scripting nur zum Lesen. Ändern und Drücken lässt es nicht zu (Parameter sapgui/user_scripting_set_readonly).",
        "The SAP system allows scripting for reading only. It does not accept changes or key presses (parameter sapgui/user_scripting_set_readonly).");
    internal static string Gone => L.T("Die SAP-Sitzung ist nicht mehr offen.", "The SAP session is no longer open.");

    static string NoSuch => L.T("Das gibt es in diesem SAP-Feld nicht. Prüf Knoten, Spalte, Menüeintrag oder Position.", "This SAP field has no such thing. Check the node, column, menu entry or position.");

    /// <summary>Error numbers as the SAP GUI Scripting API describes them, in plain words.</summary>
    public static string? Explain(Exception e) => e.HResult switch
    {
        unchecked((int)0x80010108) or unchecked((int)0x800706BA) or unchecked((int)0x800706BE) or unchecked((int)0x80010007) or unchecked((int)0x80010012) or unchecked((int)0x800401FD) => Gone,
        unchecked((int)0x80070005) => Off,
        unchecked((int)0x80070057) => NoSuch,
        _ when e is InvalidComObjectException => Gone,
        unchecked((int)0x80020006) or unchecked((int)0x80020003) => L.T("Dieses SAP-Feld kann das nicht.", "This SAP field cannot do that."),
        _ when e is COMException => (e.HResult & 0xFFFF) switch
        {
            621 => Gone,
            613 or 614 or 619 or 620 => NoSuch,
            624 => OffServer,
            617 => L.T("Diese Taste ist auf der aktuellen SAP-Maske nicht belegt.", "This key is not available on the current SAP screen."),
            623 => L.T("Dieser Menüeintrag ist gerade ausgegraut.", "This menu item is disabled right now."),
            609 => L.T("Dieses SAP-Feld lässt sich nicht ändern.", "This SAP field cannot be changed."),
            633 or 637 => L.T("SAP hat den Zugriff abgelehnt.", "SAP denied access."),
            639 => L.T("Diese Spalte gibt es in der SAP-Tabelle nicht.", "The SAP table has no such column."),
            640 => L.T("Diese Zeile gibt es in der SAP-Tabelle nicht.", "The SAP table has no such row."),
            1000 => L.T("Diesen Eintrag gibt es in SAP Logon nicht.", "SAP Logon has no such entry."),
            _ => null,
        },
        _ when e is MissingMemberException => L.T("Dieses SAP-Feld kann das nicht.", "This SAP field cannot do that."),
        _ => null,
    };

    /// <summary>Runs on a thread of its own: SAP answers slowly at times, and a stopped flow must not wait for it.</summary>
    public static async Task<T> Run<T>(Func<T> work, double seconds, CancellationToken ct)
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = end.Token;
        var task = Task.Run(() => { Ole.Ct = token; try { return work(); } finally { Ole.Ct = default; } }, CancellationToken.None);
        try { return await task.WaitAsync(seconds > 0 ? TimeSpan.FromSeconds(Math.Min(seconds, 4_000_000)) : Timeout.InfiniteTimeSpan, ct); }
        catch (TimeoutException) { throw new FlowException(L.T($"SAP hat nach {Val.NumText(seconds)} Sekunden nicht geantwortet. Vielleicht wartet dort eine Rückfrage, etwa ob ein Skript zugreifen darf.", $"SAP did not answer within {Val.NumText(seconds)} seconds. It may be waiting for an answer, such as whether a script may connect.")); }
        catch (Exception e) when (e is not (FlowException or OperationCanceledException) && Explain(e) is { } text) { throw new FlowException(text, e); }
        finally { end.Cancel(); _ = task.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted); }
    }

    public static IEnumerable<object> Connections(object app) => Ole.Items(Ole.Get(app, "Children"));
    public static IEnumerable<SapRef> Sessions(object app)
    {
        foreach (var con in Connections(app))
        {
            if (Ole.Try(() => Ole.Flag(con, "DisabledByServer"))) continue;
            foreach (var s in Ole.Items(Ole.Get(con, "Children"))) yield return new(s, con);
        }
    }
    public static object NeedEngine() => Engine() ?? throw new FlowException(System.Diagnostics.Process.GetProcesses().Any(p => p.ProcessName.StartsWith("saplogon", StringComparison.OrdinalIgnoreCase) || p.ProcessName.Equals("sapgui", StringComparison.OrdinalIgnoreCase))
        ? L.T("SAP läuft, ist aber nicht erreichbar. ", "SAP is running but cannot be reached. ") + Off + L.T(" Läuft nur eines der beiden Programme als Administrator, sehen sie sich ebenfalls nicht.", " The two programs also do not see each other when only one of them runs as administrator.")
        : L.T("SAP GUI läuft nicht.", "SAP GUI is not running."));
    public static SapRef Attach(string system, string transaction)
    {
        var app = NeedEngine();
        var all = Sessions(app).ToList();
        static string Entry(SapRef s) => (Ole.Try(() => Ole.Text(s.Connection, "Description")) ?? "").Trim();
        // The name of the system goes first, then the whole entry, then a part of it: "PRD" must not end up in "QAS (copy of PRD)".
        Func<SapRef, bool>[] ways = [s => s.Info("SystemName").Equals(system, StringComparison.OrdinalIgnoreCase), s => Entry(s).Equals(system, StringComparison.OrdinalIgnoreCase), s => Entry(s).Contains(system, StringComparison.OrdinalIgnoreCase)];
        var fit = (system.Length == 0 ? all : ways.Select(w => all.Where(w).ToList()).FirstOrDefault(l => l.Count > 0) ?? []).Where(s => transaction.Length == 0 || s.Info("Transaction").Equals(transaction, StringComparison.OrdinalIgnoreCase)).ToList();
        if (system.Length > 0 && fit.Any(s => s.Info("User").Length > 0))
        {
            fit.RemoveAll(s => s.Info("User").Length == 0); // nobody has signed in there yet
            if (fit.DistinctBy(s => (s.Info("SystemName"), s.Info("Client"))).Count() > 1)
            {
                var found = string.Join(", ", fit.Select(s => $"{s.Info("SystemName")} {s.Info("Client")} ({Entry(s)})").Distinct());
                throw new FlowException(L.T($"„{system}“ passt zu mehreren offenen SAP-Systemen: {found}. Gib den ganzen Eintrag aus SAP Logon an oder schließ die anderen.", $"\"{system}\" matches several open SAP systems: {found}. Enter the whole entry from SAP Logon or close the others."));
            }
        }
        var active = Ole.Try(() => Ole.Get(app, "ActiveSession") is { } a ? Ole.Text(a, "Id") : null);
        return fit.OrderByDescending(s => s.Id == active).FirstOrDefault()
            ?? throw new FlowException(all.Count > 0 ? L.T($"Keine offene SAP-Sitzung passt. Offen: {string.Join(", ", all.Select(s => s.ToString()))}", $"No open SAP session matches. Open: {string.Join(", ", all.Select(s => s.ToString()))}")
                : Connections(app).Any() ? OffServer : L.T("In SAP ist keine Sitzung offen. Zuerst anmelden.", "No session is open in SAP. Sign in first."));
    }

    /// <summary>SAP Logon as Windows knows it. Null when SAP GUI is not installed.</summary>
    internal static string? LogonExe()
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\saplogon.exe");
                if (k?.GetValue(null) is string s && File.Exists(s = Environment.ExpandEnvironmentVariables(s).Trim('"'))) return s;
            }
        return new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
            .Select(f => Path.Combine(Environment.GetFolderPath(f), @"SAP\FrontEnd\SAPgui\saplogon.exe")).FirstOrDefault(File.Exists);
    }
}

/// <summary>One SAP session (a window with its own transaction). It stays open when the flow ends.</summary>
public sealed class SapRef(object session, object connection) : IProps
{
    internal object Session => session;
    internal object Connection => connection;
    public string Kind => "SAP";
    internal string Id => Ole.Text(session, "Id");
    internal string Info(string name) => Ole.Text(Ole.Get(session, "Info")!, name);

    /// <summary>The object of a closed session may go on answering, so the list of open ones decides.</summary>
    internal bool Open => Ole.Items(Ole.Get(connection, "Children")).Any(s => Ole.Text(s, "Id") == Id);

    static readonly Obj Closed = new() { ["Exists"] = false };
    public IReadOnlyDictionary<string, object?> Props
    {
        get
        {
            // Looked at from the variables panel too, so a busy SAP must not hold anything up.
            var t = Task.Run(() => !Open ? Closed : new Obj
            {
                ["Exists"] = true, ["System"] = Info("SystemName"), ["Client"] = Info("Client"), ["User"] = Info("User"), ["Language"] = Info("Language"), ["Transaction"] = Info("Transaction"),
                ["Program"] = Info("Program"), ["Screen"] = Info("ScreenNumber"), ["Session"] = Info("SessionNumber"), ["Title"] = Ole.Text(Ole.Get(session, "ActiveWindow")!, "Text"),
            });
            try { return t.Wait(3000) ? t.Result : Closed; } catch (AggregateException) { return Closed; }
        }
    }
    public override string ToString() => Props is Obj o && o.Count > 1 ? $"{o["System"]} {o["Client"]} {o["Transaction"]}".Trim() : L.T("(geschlossen)", "(closed)");

    internal void Ready() { while (Ole.Flag(session, "Busy")) Thread.Sleep(100); }
    internal object Window => Ole.Get(session, "ActiveWindow") ?? throw new FlowException(Sap.Gone);

    /// <summary>The part of an id below the session: "wnd[0]/usr/ctxtVBAK-VBELN".</summary>
    internal static string Short(string id) => Regex.Replace(id.Trim(), @"^/?app/con\[\d+\]/ses\[\d+\]/", "");
    internal static bool IsId(string s) => Regex.IsMatch(Short(s), @"^wnd\[\d+\]");

    internal object? Find(string id)
    {
        id = Short(id);
        object? o = null;
        if (!id.Contains('*')) try { o = Ole.Call(session, "FindById", id, false); } catch (COMException e) when ((e.HResult & 0xFFFF) is 619 or 614 or 613) { }
        if (o is not null || !Regex.IsMatch(id, @"\*|:\d{4}(?=/|$)")) return o;
        // Parts of a screen carry a number that changes with what is folded out: subSUB0:SAPLMEGUI:0013. Any number will do then, and "*" stands for anything.
        string Rx(string s) => "^" + Regex.Replace(Regex.Escape(s).Replace(@"\*", "[^/]*"), @":\d{4}(?=/|$)", @":\d{4}") + "$";
        var whole = new Regex(Rx(id)); var parts = Enumerable.Range(0, id.Length).Where(i => id[i] == '/').Select(i => new Regex(Rx(id[..i]))).ToList();
        object? Down(object at)
        {
            foreach (var kid in Ole.Try(() => Ole.Items(Ole.Get(at, "Children")).ToList()) ?? [])
            {
                var k = Short(Ole.Text(kid, "Id"));
                if (whole.IsMatch(k)) return kid;
                if (parts.Any(p => p.IsMatch(k)) && Down(kid) is { } hit) return hit;
            }
            return null;
        }
        return Down(session);
    }

    internal (string Type, string Text, string Id, string Number) Message()
    {
        var bar = Ole.Try(() => Find(Short(Ole.Text(Window, "Id")) + "/sbar")) ?? Find("wnd[0]/sbar");
        return bar is null ? ("", "", "", "") : (Ole.Text(bar, "MessageType"), Ole.Text(bar, "Text"), Ole.Try(() => Ole.Text(bar, "MessageId")) ?? "", Ole.Try(() => Ole.Text(bar, "MessageNumber")) ?? "");
    }

    /// <summary>Does something that may reach the server, waits for the answer and turns an error message of SAP into one of the step.</summary>
    /// <param name="ends">the session may be closed by it, which is no mistake</param>
    internal void Act(bool check, Action run, bool ends = false)
    {
        Ready();
        if (Ole.Try(() => Ole.Flag(Ole.Get(session, "Info")!, "ScriptingModeReadOnly"))) throw new FlowException(Sap.ReadOnly);
        var (trips, before) = (Info("RoundTrips"), Message());
        run();
        while (ends) { if (!Ole.Try(() => Open)) return; if (!Ole.Try(() => Ole.Flag(session, "Busy"))) break; Thread.Sleep(100); }
        Ready();
        if (!check) return;
        // A message that stood there before and was not renewed belongs to an earlier step.
        var m = Message();
        if (m.Type is "E" or "A" && (m != before || Info("RoundTrips") != trips)) throw new FlowException(L.T("SAP meldet: ", "SAP reports: ") + m.Text);
    }
}
