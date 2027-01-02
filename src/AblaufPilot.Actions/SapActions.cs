using System.Diagnostics;

namespace AblaufPilot.Actions;

/// <summary>SAP GUI for Windows. Every action works on a session from "sign in" or "connect"; fields are named by their SAP id.</summary>
static class SapActions
{
    static ActionDef S(this ActionDef a) => a.Text("sap", "SAP-Sitzung", "SAP session", true, "%SAP%");
    static ActionDef El(this ActionDef a) => a.P("element", "element", "SAP-Feld", "SAP field", true);
    static ActionDef Wait(this ActionDef a, int secs = 60) => a.Num("timeout", "Höchstens warten (s)", "Wait at most (s)", secs.ToString());
    static ActionDef Check(this ActionDef a) => a.Bool("check", "Bei einer Fehlermeldung von SAP abbrechen", "Stop when SAP reports an error", true).Wait();

    static SapRef Session(Ctx c) => c.Value("sap") as SapRef ?? throw new FlowException(L.T("SAP-Sitzung: Hier wird die Ausgabe von „Bei SAP anmelden“ oder „Mit laufendem SAP verbinden“ erwartet, z. B. %SAP%.", "SAP session: Expects the output of \"Sign in to SAP\" or \"Connect to running SAP\", e.g. %SAP%."));

    /// <summary>Runs beside the surface, can be stopped and ends after the given time.</summary>
    static ActionDef Sap(this ActionDef a, Action<Ctx, SapRef> run) => a.Do(async c =>
    {
        var s = Session(c);
        await Actions.Sap.Run(() => { if (!s.Open) throw new FlowException(Actions.Sap.Gone); run(c, s); return 0; }, c.Num("timeout"), c.Ct);
    });
    /// <summary>For actions that change something or may reach the SAP server.</summary>
    static ActionDef Act(this ActionDef a, Action<Ctx, SapRef> run) => a.Check().Sap((c, s) =>
    {
        Need(c, s); s.Ready();
        if (c.Template("action") == "get") run(c, s); else s.Act(c.Bool("check"), () => run(c, s), c.Template("transaction").Length > 0 && IsCommand(c.Text("transaction")));
    });

    static string Id(Ctx c)
    {
        var name = c.Text("element");
        var e = c.Runner.Element(name);
        if (e.Kind is "web" or "desktop") throw new FlowException(L.T($"„{name}“ ist kein SAP-Feld. Es gehört zu den Aktionen für {(e.Kind == "web" ? "Browser oder Fiori" : "UI-Automation")}.", $"\"{name}\" is not an SAP field. It belongs to the actions for {(e.Kind == "web" ? "browser or Fiori" : "UI automation")}."));
        if (e.Kind == "raw" && !SapRef.IsId(name)) throw new FlowException(L.T($"Das SAP-Feld „{name}“ gibt es in diesem Flow nicht.", $"This flow has no SAP field \"{name}\"."));
        return e.Selector;
    }
    /// <summary>The field of the step. SAP gets a moment to bring up the screen, but once it has been idle for a while the field will not come.</summary>
    static object? Need(Ctx c, SapRef s)
    {
        if (c.Template("element").Length == 0) return null;
        var id = Id(c);
        var idle = Stopwatch.StartNew();
        while (true)
        {
            if (Ole.Flag(s.Session, "Busy")) idle.Restart();
            else if (s.Find(id) is { } o) return o;
            else if (idle.Elapsed.TotalSeconds > 3) break;
            Ole.Ct.ThrowIfCancellationRequested();
            Thread.Sleep(150);
        }
        var where = $"„{Ole.Text(s.Window, "Text")}“ ({s.Info("Transaction")})";
        throw new FlowException(L.T($"Das SAP-Feld „{c.Text("element")}“ gibt es auf dieser Maske nicht. Offen ist {where}.", $"This screen has no SAP field \"{c.Text("element")}\". Open is {where}."));
    }
    static string Type(object o) => Ole.Text(o, "Type");
    static string Sub(object o) => Ole.Try(() => Ole.Text(o, "SubType")) ?? "";
    static void Writable(object o)
    {
        if (!Ole.Flag(o, "Changeable")) throw new FlowException(L.T("Dieses SAP-Feld lässt sich auf der aktuellen Maske nicht ändern.", "This SAP field cannot be changed on the current screen."));
    }
    static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);

    static readonly string[] Keys = ["0|Enter|Enter", "3|F3 – Zurück|F3 – Back", "8|F8 – Ausführen|F8 – Execute", "11|Strg+S – Sichern|Ctrl+S – Save", "12|F12 – Abbrechen|F12 – Cancel", "15|Umschalt+F3 – Beenden|Shift+F3 – Exit", "4|F4 – Werte anzeigen|F4 – Show values", "2|F2 – Auswählen|F2 – Choose",
        "1|F1 – Hilfe|F1 – Help", "5|F5|F5", "6|F6|F6", "7|F7|F7", "9|F9|F9", "10|F10|F10", "71|Strg+F – Suchen|Ctrl+F – Find", "86|Strg+P – Drucken|Ctrl+P – Print", "81|Bild auf|Page up", "82|Bild ab|Page down", "other|Andere (Nummer)|Other (number)"];

    public static void Register(Registry r)
    {
        var g = r.Group("sap", "SAP GUI", "SAP GUI", "building");
        g.Add("login", "Bei SAP anmelden", "Sign in to SAP").Text("system", "Eintrag in SAP Logon", "Entry in SAP Logon", true).P("credential", "credential", "Zugangsdaten (leer bei Single Sign-on)", "Credential (empty for single sign-on)").Text("client", "Mandant (leer = Vorgabe)", "Client (empty = default)").Text("language", "Sprache, z. B. DE (leer = Vorgabe)", "Language, e.g. EN (empty = default)")
            .Enum("again", "Wenn der Benutzer schon angemeldet ist", "If the user is already signed in", "stop|Abbrechen|Stop", "keep|Zusätzlich anmelden|Sign in as well").Wait(90).Out("SAP", "SAP-Sitzung", "SAP session").Find("sap logon anmeldung login mandant verbindung öffnen").Do(async c =>
            {
                var (user, pass) = c.Text("credential") is { Length: > 0 } n ? c.Runner.Host.Credential(n) : ("", null);
                c.Out("SAP", await Actions.Sap.Run(() => Login(c, user, pass), c.Num("timeout"), c.Ct));
            });
        g.Add("attach", "Mit laufendem SAP verbinden", "Connect to running SAP").Text("system", "System oder Eintrag in SAP Logon (leer = beliebig)", "System or entry in SAP Logon (empty = any)").Text("transaction", "Transaktion (leer = beliebig)", "Transaction (empty = any)").Wait(30).Out("SAP", "SAP-Sitzung", "SAP session").Find("sap sitzung modus session")
            .Do(async c => c.Out("SAP", await Actions.Sap.Run(() => Actions.Sap.Attach(c.Text("system").Trim(), c.Text("transaction").Trim()), c.Num("timeout"), c.Ct)));
        g.Add("newSession", "Neue SAP-Sitzung öffnen", "Open new SAP session").S().Wait(30).Out("NewSAP", "Neue Sitzung", "New session").Find("modus fenster").Sap((c, s) =>
        {
            s.Ready();
            c.Out("NewSAP", Opened(s, () => Ole.Call(s.Session, "CreateSession")));
        });
        g.Add("close", "SAP-Sitzung schließen", "Close SAP session").S().Enum("what", "Schließen", "Close", "session|Nur diese Sitzung|Only this session", "connection|Alle Sitzungen dieses Systems (abmelden)|All sessions of this system (sign out)").Wait(30).Find("abmelden logoff beenden").Sap((c, s) =>
        {
            s.Ready();
            if (c.Text("what") == "connection") Ole.Call(s.Connection, "CloseConnection"); else Ole.Call(s.Connection, "CloseSession", s.Id);
        });
        g.Add("start", "SAP-Transaktion starten", "Start SAP transaction").S().Text("transaction", "Transaktionscode, z. B. VA03", "Transaction code, e.g. VA03", true).Find("tcode okcode").Act((c, s) =>
        {
            if (IsCommand(c.Text("transaction"))) { Ole.Call(s.Session, "SendCommand", c.Text("transaction").Trim()); return; }
            var (own, code) = Code(c.Text("transaction"));
            if (!own) { Ole.Call(s.Session, "StartTransaction", code); return; }
            if (code.Length == 0) { Ole.Call(s.Session, "SendCommand", "/o"); return; } // the list of open sessions
            var trips = s.Info("RoundTrips");
            var fresh = Opened(s, () => Ole.Call(s.Session, "SendCommand", "/o" + code), () => s.Info("RoundTrips") != trips && s.Message().Type is "E" or "A");
            if (fresh is null) return; // the message is checked like any other
            if (c.Bool("check") && fresh.Message() is { Type: "E" or "A" } m) throw new FlowException(L.T("SAP meldet: ", "SAP reports: ") + m.Text);
            c.Log(L.T($"SAP hat {code} in einer neuen Sitzung geöffnet. Die nächsten Schritte arbeiten in der bisherigen weiter. Für die neue: „Mit laufendem SAP verbinden“ mit dieser Transaktion.", $"SAP opened {code} in a new session. The next steps go on in the previous one. For the new one, use \"Connect to running SAP\" with this transaction."));
        });
        g.Add("key", "SAP-Taste drücken", "Press SAP key").S().Enum("key", "Taste", "Key", Keys).Num("number", "Nummer der Taste (VKey)", "Number of the key (VKey)", "0", when: "key=other").Find("enter zurück ausführen sichern speichern abbrechen f3 f8 vkey").Act((c, s) => Ole.Call(s.Window, "SendVKey", c.Text("key") == "other" ? c.Int("number") : int.Parse(c.Text("key"))));
        g.Add("menu", "SAP-Menü wählen", "Choose SAP menu").S().Text("path", "Menüpfad, z. B. System > Status", "Menu path, e.g. System > Status", true).Act((c, s) =>
        {
            var at = s.Find("wnd[0]/mbar") ?? throw new FlowException(L.T("Diese SAP-Maske hat kein Menü.", "This SAP screen has no menu."));
            foreach (var part in c.Text("path").Split('>', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var kids = Ole.Items(Ole.Get(at, "Children")).ToList();
                at = kids.FirstOrDefault(k => Same(Ole.Text(k, "Text"), part)) ?? throw new FlowException(L.T($"Menüeintrag „{part}“ gibt es nicht. Vorhanden: {string.Join(", ", kids.Select(k => Ole.Text(k, "Text")).Where(x => x.Length > 0))}", $"Menu item \"{part}\" does not exist. Available: {string.Join(", ", kids.Select(k => Ole.Text(k, "Text")).Where(x => x.Length > 0))}"));
            }
            Ole.Call(at, "Select");
        });
        g.Add("fill", "SAP-Feld ausfüllen", "Fill SAP field").S().El().Multi("text", "Text", "Text").Find("eingabe schreiben textfeld").Act((c, s) =>
        {
            var o = Need(c, s)!; Writable(o);
            if (Type(o) == "GuiComboBox") Choose(o, c.Text("text"), false); else Ole.Set(o, "Text", c.Text("text"));
        });
        g.Add("press", "SAP-Schaltfläche drücken", "Press SAP button").S().El().Find("button klick click knopf").Act((c, s) =>
        {
            var o = Need(c, s)!;
            switch (Type(o))
            {
                case "GuiTab" or "GuiRadioButton" or "GuiMenu": Ole.Call(o, "Select"); break;
                case "GuiCheckBox": Ole.Set(o, "Selected", !Ole.Flag(o, "Selected")); break;
                case "GuiButton" or "GuiStatusbarLink": Ole.Call(o, "Press"); break;
                case "GuiModalWindow" or "GuiMainWindow": Ole.Call(o, "Close"); break;
                default: Ole.Call(o, "SetFocus"); Ole.Call(s.Window, "SendVKey", 2); break; // lines of a list react to F2 like to a double click
            }
        });
        g.Add("select", "SAP-Auswahlliste setzen", "Set SAP drop-down list").S().El().Enum("by", "Auswählen nach", "Select by", "text|Text|Text", "key|Schlüssel|Key").Text("value", "Eintrag", "Item", true).Act((c, s) => { var o = Need(c, s)!; Writable(o); Choose(o, c.Text("value"), c.Text("by") == "key"); });
        g.Add("check", "SAP-Häkchen setzen", "Set SAP checkbox").S().El().Enum("state", "Zustand", "State", "on|Angehakt|Checked", "off|Nicht angehakt|Unchecked").Act((c, s) => { var o = Need(c, s)!; Writable(o); Ole.Set(o, "Selected", c.Text("state") == "on"); });
        g.Add("choose", "SAP-Registerkarte oder Option wählen", "Choose SAP tab or option").S().El().Find("reiter tab radio optionsfeld").Act((c, s) => Ole.Call(Need(c, s)!, "Select"));
        g.Add("focus", "Cursor in SAP-Feld setzen", "Put cursor in SAP field").S().El().Wait().Find("fokus markieren zeile liste").Sap((c, s) => { s.Ready(); Ole.Call(Need(c, s)!, "SetFocus"); });
        g.Add("get", "SAP-Feld auslesen", "Read SAP field").S().El().Enum("what", "Merkmal", "Attribute", "text|Text|Text", "key|Schlüssel der Auswahlliste|Key of the drop-down list", "checked|Angehakt oder gewählt|Checked or selected", "changeable|Änderbar|Changeable", "tooltip|Kurzinfo|Tooltip", "exists|Vorhanden|Exists").Wait().Out("SapValue", "Wert", "Value").Find("lesen wert").Sap((c, s) =>
        {
            s.Ready();
            if (c.Text("what") == "exists") { c.Out("SapValue", s.Find(Id(c)) is not null); return; }
            var o = Need(c, s)!;
            if (Type(o) == "GuiPasswordField" && c.Text("what") == "text") throw new FlowException(L.T("Kennwortfelder gibt SAP nicht heraus.", "SAP does not reveal password fields."));
            c.Out("SapValue", c.Text("what") switch { "key" => Ole.Text(o, "Key"), "checked" => Ole.Flag(o, "Selected"), "changeable" => Ole.Flag(o, "Changeable"), "tooltip" => Ole.Text(o, "Tooltip"), _ => (object)Ole.Text(o, "Text") });
        });

        g.Add("table", "SAP-Tabelle auslesen", "Read SAP table").S().El().Enum("head", "Spaltennamen", "Column names", "title|Überschriften|Titles", "name|Technische Namen|Technical names").Num("max", "Höchstens Zeilen (0 = alle)", "Maximum rows (0 = all)", "0").Wait(300).Out("SapTable", "Tabelle", "Table").Find("alv grid liste excel export daten baum tree").Sap((c, s) => { s.Ready(); var o = Need(c, s)!; c.Out("SapTable", Read(s, Id(c), o, c.Int("max"), c.Text("head") == "name")); });
        g.Add("cell", "Zelle in SAP-Tabelle bedienen", "Use cell in SAP table").S().El().Enum("action", "Aktion", "Action", "double|Doppelklick|Double click", "click|Anklicken|Click", "row|Zeile markieren|Select row", "set|Wert eintragen|Enter value", "button|Knopf in der Zelle drücken|Press button in the cell", "get|Wert lesen|Read value")
            .Enum("by", "Zeile suchen nach", "Find row by", "row|Nummer (ab 0)|Number (from 0)", "text|Inhalt einer Spalte|Content of a column").Num("row", "Zeile", "Row", "0", when: "by=row").Text("findColumn", "Suchen in Spalte", "Search in column", true, when: "by=text").Text("findText", "Gesuchter Inhalt", "Content to find", true, when: "by=text")
            .Text("column", "Spalte (Überschrift, technischer Name oder Nummer ab 0)", "Column (title, technical name or number from 0)", true, when: "action=double|click|set|button|get").Text("value", "Wert (bei Häkchen: ja oder nein)", "Value (for checkboxes: yes or no)", when: "action=set").Out("SapCell", "Wert", "Value").Find("zeile alv grid doppelklick").Act(Cell);
        g.Add("toolbar", "Knopf in SAP-Symbolleiste drücken", "Press button in SAP toolbar").S().El().Text("button", "Knopf (Text, Kurzinfo oder Kennung)", "Button (text, tooltip or id)", true).Text("item", "Eintrag im Menü des Knopfs (optional)", "Entry in the button's menu (optional)").Find("toolbar alv export layout").Act(Toolbar);
        g.Add("tree", "Eintrag im SAP-Baum wählen", "Choose entry in SAP tree").S().El().Enum("by", "Suchen nach", "Find by", "path|Pfad|Path", "key|Kennung des Knotens|Key of the node").Text("path", "Pfad, z. B. Favoriten > Aufträge, oder Kennung", "Path, e.g. Favorites > Orders, or key", true).Enum("action", "Aktion", "Action", "double|Doppelklick|Double click", "select|Markieren|Select", "expand|Aufklappen|Expand", "collapse|Zuklappen|Collapse", "link|Verknüpfung in der Spalte anklicken|Click link in the column", "button|Knopf in der Spalte drücken|Press button in the column")
            .Text("column", "Spalte (technischer Name, nur bei Bäumen mit Spalten)", "Column (technical name, only for trees with columns)", when: "action=double|select|link|button").Find("knoten menübaum easy access node").Act(Tree);

        g.Add("status", "SAP-Meldung lesen", "Read SAP message").S().Wait(30).Out("SapMessage", "Meldung", "Message").Out("SapMessageType", "Art (S, W, E, A, I)", "Type (S, W, E, A, I)").Out("SapMessageId", "Nummer, z. B. V1 311", "Number, e.g. V1 311").Find("statusleiste statuszeile fehlermeldung belegnummer").Sap((c, s) => { s.Ready(); var m = s.Message(); c.Out("SapMessage", m.Text); c.Out("SapMessageType", m.Type); c.Out("SapMessageId", (m.Id + " " + m.Number).Trim()); });
        string[] states = ["field|SAP-Feld vorhanden ist|SAP field exists", "noField|SAP-Feld nicht vorhanden ist|SAP field does not exist", "popup|Ein Dialogfenster offen ist|A dialog window is open", "noPopup|Kein Dialogfenster offen ist|No dialog window is open", "error|SAP einen Fehler meldet|SAP reports an error", "message|Meldung Text enthält|Message contains text", "title|Fenstertitel Text enthält|Window title contains text", "transaction|Transaktion Text ist|Transaction is text"];
        static bool Is(Ctx c, SapRef s) => c.Text("state") switch
        {
            "field" => s.Find(Id(c)) is not null, "noField" => s.Find(Id(c)) is null, "popup" => !Ole.Text(s.Window, "Id").EndsWith("/wnd[0]"), "noPopup" => Ole.Text(s.Window, "Id").EndsWith("/wnd[0]"), "error" => s.Message().Type is "E" or "A",
            "message" => s.Message().Text.Contains(c.Text("text"), StringComparison.OrdinalIgnoreCase), "title" => Ole.Text(s.Window, "Text").Contains(c.Text("text"), StringComparison.OrdinalIgnoreCase), _ => Same(s.Info("Transaction"), c.Text("text")),
        };
        ActionDef State(ActionDef a, string de, string en) => a.S().Enum("state", de, en, states).P("element", "element", "SAP-Feld", "SAP field", true, when: "state=field|noField").Text("text", "Text", "Text", true, when: "state=message|title|transaction");
        State(g.Add("if", "Wenn SAP", "If SAP", Shape.If), "Prüfen, ob", "Check if").If(c => Actions.Sap.Run(() => { var s = Session(c); s.Ready(); return Is(c, s); }, 60, c.Ct));
        State(g.Add("wait", "Auf SAP warten", "Wait for SAP"), "Bis", "Until").Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "60").Do(async c =>
        {
            var s = Session(c);
            await c.WaitFor(() => Actions.Sap.Run(() => !Ole.Flag(s.Session, "Busy") && Is(c, s), 60, c.Ct), c.Num("timeout"), 300);
        });
    }

    /// <summary>"/n" ends the transaction, "/nex" and "/nend" sign out, "/i" closes the session. None of them names a transaction.</summary>
    internal static bool IsCommand(string t) => System.Text.RegularExpressions.Regex.IsMatch(t.Trim(), @"^/(n(ex|end)?|i\d*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>"/nVA03" is what one types into the command field; the call wants the bare code. "/NFM/MONITOR" is a code itself: its namespace stands between two slashes.</summary>
    /// <returns>Own: "/oVA03" opens a session of its own, so the current one keeps what was typed into it</returns>
    internal static (bool Own, string Code) Code(string t) => System.Text.RegularExpressions.Regex.Match(t.Trim(), @"^/([no])(?!\w+/)\s*(.*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } m ? (m.Groups[1].Value is "o" or "O", m.Groups[2].Value) : (false, t.Trim());

    /// <summary>The session that opens after the call. Null when "failed" says that none will come.</summary>
    static SapRef? Opened(SapRef s, Action open, Func<bool>? failed = null)
    {
        HashSet<string> old = [.. Ole.Items(Ole.Get(s.Connection, "Children")).Select(x => Ole.Text(x, "Id"))];
        open();
        // SAP opens it in the background and says nothing when the limit of sessions is reached.
        for (var i = 0; i < 100; i++, Thread.Sleep(150))
        {
            if (Ole.Items(Ole.Get(s.Connection, "Children")).FirstOrDefault(x => !old.Contains(Ole.Text(x, "Id"))) is { } fresh) { var n = new SapRef(fresh, s.Connection); n.Ready(); return n; }
            if (failed is not null && !Ole.Flag(s.Session, "Busy") && failed()) return null;
        }
        throw new FlowException(L.T("SAP hat keine weitere Sitzung geöffnet. Oft ist die Höchstzahl erreicht.", "SAP did not open another session. Often the maximum number is reached."));
    }

    static SapRef Login(Ctx c, string user, SecretText? pass)
    {
        var app = Actions.Sap.Engine();
        if (app is null && Actions.Sap.LogonExe() is { } exe && Process.GetProcessesByName("saplogon").Length == 0)
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            for (var i = 0; i < 120 && app is null; i++, Thread.Sleep(500)) { Ole.Ct.ThrowIfCancellationRequested(); app = Actions.Sap.Engine(); }
        }
        app ??= Actions.Sap.NeedEngine();
        var system = c.Text("system").Trim();
        object? con;
        try { con = Ole.Call(app, "OpenConnection", system, true, true); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException && Actions.Sap.Explain(e) != Actions.Sap.Gone)
        {
            var why = Ole.Try(() => Ole.Text(app, "ConnectionErrorText")) is { Length: > 0 } t ? t : Actions.Sap.Explain(e) ?? e.Message;
            throw new FlowException(L.T($"SAP hat „{system}“ nicht geöffnet: {why}", $"SAP did not open \"{system}\": {why}"), e);
        }
        if (con is null) throw new FlowException(L.T($"SAP hat „{system}“ nicht geöffnet.", $"SAP did not open \"{system}\"."));
        try { return SignIn(c, con, user, pass); }
        catch
        {
            // The window of a failed sign-in would stay open, and "connect to running SAP" could end up there.
            var ct = Ole.Ct; Ole.Ct = default; // also after Stop or when the time is up
            try { Ole.Call(con, "CloseConnection"); } catch (Exception e) when (e is System.Runtime.InteropServices.COMException or System.Runtime.InteropServices.InvalidComObjectException or MissingMemberException) { /* already closed */ }
            Ole.Ct = ct;
            throw;
        }
    }
    static SapRef SignIn(Ctx c, object con, string user, SecretText? pass)
    {
        if (Ole.Try(() => Ole.Flag(con, "DisabledByServer"))) throw new FlowException(Actions.Sap.Explain(new System.Runtime.InteropServices.COMException("", 624))!);
        var s = new SapRef(Ole.Items(Ole.Get(con, "Children")).First(), con);
        s.Ready();
        // With single sign-on there is no such screen.
        if (s.Find("wnd[0]/usr/txtRSYST-BNAME") is not { } name) return s;
        if (pass is null) throw new FlowException(L.T("SAP fragt nach Benutzer und Kennwort. Dafür Zugangsdaten anlegen und hier wählen.", "SAP asks for user and password. Create a credential for it and choose it here."));
        if (c.Text("client").Trim() is { Length: > 0 } client) Ole.Set(s.Find("wnd[0]/usr/txtRSYST-MANDT")!, "Text", client);
        Ole.Set(name, "Text", user);
        Ole.Set(s.Find("wnd[0]/usr/pwdRSYST-BCODE")!, "Text", pass.Reveal());
        if (c.Text("language").Trim() is { Length: > 0 } lang) Ole.Set(s.Find("wnd[0]/usr/txtRSYST-LANGU")!, "Text", lang);
        s.Act(true, () => Ole.Call(s.Find("wnd[0]")!, "SendVKey", 0));
        if (s.Find("wnd[1]/usr/radMULTI_LOGON_OPT2") is { } also)
        {
            if (c.Text("again") != "keep") throw new FlowException(L.T("Der Benutzer ist in SAP schon angemeldet.", "The user is already signed in to SAP."));
            s.Act(true, () => { Ole.Call(also, "Select"); Ole.Call(s.Window, "SendVKey", 0); });
        }
        if (s.Find("wnd[0]/usr/pwdRSYST-BCODE") is not null || s.Find("wnd[1]/usr/pwdRSYST-NCODE") is not null)
            throw new FlowException(s.Find("wnd[1]/usr/pwdRSYST-NCODE") is not null ? L.T("SAP verlangt ein neues Kennwort. Bitte einmal selbst anmelden und es ändern.", "SAP asks for a new password. Please sign in once yourself and change it.") : L.T("Die Anmeldung bei SAP hat nicht geklappt. ", "Signing in to SAP did not work. ") + s.Message().Text);
        return s;
    }

    static void Choose(object box, string value, bool key)
    {
        var all = Ole.Items(Ole.Get(box, "Entries")).Select(e => (Key: Ole.Text(e, "Key"), Value: Ole.Text(e, "Value"))).ToList();
        // An empty text, such as from an empty variable, is part of every entry. It only stands for an empty one.
        if (!key && value.Trim().Length == 0)
        {
            if (!all.Any(e => e.Value.Trim().Length == 0)) throw new FlowException(L.T($"Der Text ist leer, aber die SAP-Auswahlliste hat keinen leeren Eintrag. Vorhanden: {string.Join(", ", all.Take(20).Select(e => e.Value))}", $"The text is empty, but the SAP list has no empty item. Available: {string.Join(", ", all.Take(20).Select(e => e.Value))}"));
            Ole.Set(box, "Key", all.First(e => e.Value.Trim().Length == 0).Key); return;
        }
        var hit = all.Where(e => Same(key ? e.Key : e.Value, value)).Concat(key ? [] : all.Where(e => Same(e.Key, value))).Select(e => e.Key).FirstOrDefault();
        if (hit is null && !key)
        {
            var part = all.Where(e => e.Value.Contains(value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (part.Count > 1) throw new FlowException(L.T($"„{value}“ passt zu mehreren Einträgen: {string.Join(", ", part.Take(20).Select(e => e.Value))}. Gib den ganzen Text an.", $"\"{value}\" matches several items: {string.Join(", ", part.Take(20).Select(e => e.Value))}. Enter the whole text."));
            hit = part.Select(e => e.Key).FirstOrDefault();
        }
        if (hit is null) throw new FlowException(L.T($"Eintrag „{value}“ gibt es nicht. Vorhanden: {string.Join(", ", all.Take(20).Select(e => e.Value))}", $"Item \"{value}\" does not exist. Available: {string.Join(", ", all.Take(20).Select(e => e.Value))}"));
        Ole.Set(box, "Key", hit);
    }

    // ---- tables: ALV grid, table control and tree answer in quite different ways
    sealed record Col(string Name, string Title);
    static List<Col> Columns(object o)
    {
        if (Type(o) == "GuiTableControl") return [.. Ole.Items(Ole.Get(o, "Columns")).Select((x, i) => new Col(Ole.Try(() => Ole.Text(x, "Name")) is { Length: > 0 } n ? n : i.ToString(), Ole.Text(x, "Title")))];
        if (Sub(o) == "GridView") return [.. Ole.Items(Ole.Get(o, "ColumnOrder")).Select(x => x.ToString()!).Select(n => new Col(n, Ole.Items(Ole.Call(o, "GetColumnTitles", n)).Select(t => t.ToString()!).OrderByDescending(t => t.Length).FirstOrDefault() ?? ""))]; // the longest title does not depend on how wide the column is
        throw new FlowException(L.T("Dieses SAP-Feld ist keine Tabelle.", "This SAP field is not a table."));
    }
    static int Column(List<Col> cols, string name)
    {
        var i = cols.FindIndex(x => Same(x.Name, name));
        if (i < 0) i = cols.FindIndex(x => Same(x.Title, name));
        if (i < 0 && int.TryParse(name, out var n) && n >= 0 && n < cols.Count) i = n;
        return i >= 0 ? i : throw new FlowException(L.T($"Spalte „{name}“ gibt es nicht. Vorhanden: {string.Join(", ", cols.Select(x => x.Title.Length > 0 ? x.Title : x.Name))}", $"Column \"{name}\" does not exist. Available: {string.Join(", ", cols.Select(x => x.Title.Length > 0 ? x.Title : x.Name))}"));
    }
    static object Value(object cell) => Type(cell) is "GuiCheckBox" or "GuiRadioButton" ? Ole.Flag(cell, "Selected") : Ole.Text(cell, "Text").TrimEnd();
    static object GridValue(object grid, int row, string col) => Ole.Try(() => Ole.Text(grid, "GetCellType", row, col)) == "CheckBox" ? Ole.Flag(grid, "GetCellCheckBoxChecked", row, col) : Ole.Text(grid, "GetCellValue", row, col);

    /// <summary>Goes through the rows, scrolling as a person would: SAP only loads what is shown. Ends when the callback returns false.</summary>
    static void Rows(SapRef s, string id, object o, List<Col> cols, Func<int, Func<int, object>, bool> row)
    {
        if (Type(o) != "GuiTableControl")
        {
            int n = Ole.Int(o, "RowCount"), page = Math.Max(1, Ole.Try(() => Ole.Int(o, "VisibleRowCount"))), first = Ole.Int(o, "FirstVisibleRow");
            try
            {
                for (var i = 0; i < n; i++)
                {
                    if (i % page == 0 && n > page) { Ole.Set(o, "FirstVisibleRow", Math.Min(i, n - 1)); s.Ready(); }
                    if (!row(i, c => GridValue(o, i, cols[c].Name))) return;
                }
            }
            finally { if (n > page) Ole.Set(o, "FirstVisibleRow", first); }
            return;
        }
        // After scrolling SAP builds the table anew, so it has to be looked up again each time.
        object Bar() => Ole.Get(o, "VerticalScrollbar")!;
        void Scroll(int to) { Ole.Set(Bar(), "Position", to); s.Ready(); o = s.Find(id) ?? throw new FlowException(Actions.Sap.Gone); }
        int count = Ole.Int(o, "RowCount"), start = Ole.Int(Bar(), "Position"), done = 0;
        try
        {
            if (start != 0) Scroll(0);
            while (done < count)
            {
                int top = Ole.Int(Bar(), "Position"), shown = Ole.Int(o, "VisibleRowCount");
                var before = done;
                for (var i = done - top; i >= 0 && i < shown && top + i < count; i++, done++)
                    if (!row(done, c => Ole.Try(() => Ole.Call(o, "GetCell", i, c)) is { } cell ? Value(cell) : "")) return;
                if (done == before || done >= count) return;
                if (done > Ole.Int(Bar(), "Maximum") + shown) return;
                Scroll(Math.Min(done, Ole.Int(Bar(), "Maximum")));
            }
        }
        finally { if (Ole.Int(Bar(), "Position") != start) Scroll(start); }
    }

    internal static Table Read(SapRef s, string id, object o, int max, bool technical)
    {
        if (Sub(o) == "Tree") return ReadTree(o, max);
        var cols = Columns(o);
        var t = new Table();
        foreach (var x in cols) t.AddColumn(t.UniqueName(!technical && x.Title.Trim().Length > 0 ? x.Title.Trim() : x.Name));
        Rows(s, id, o, cols, (_, cell) => { t.AddRow([.. Enumerable.Range(0, cols.Count).Select(cell)]); return max <= 0 || t.Rows.Count < max; });
        // Table controls are filled up with empty lines.
        if (Type(o) == "GuiTableControl") while (t.Rows.Count > 0 && t.Rows[^1].All(v => v is "" or false)) t.Rows.RemoveAt(t.Rows.Count - 1);
        return t;
    }

    static string NodeText(object tree, string key)
    {
        var t = Ole.Try(() => Ole.Text(tree, "GetNodeTextByKey", key)) ?? "";
        if (t.Trim().Length > 0) return t.Trim();
        // A list tree keeps its text in numbered parts.
        var n = Ole.Try(() => Ole.Int(tree, "GetListTreeNodeItemCount", key));
        return string.Join(" ", Enumerable.Range(1, n).Select(i => (Ole.Try(() => Ole.Text(tree, "GetItemText", key, i.ToString())) ?? "").Trim()).Where(x => x.Length > 0));
    }
    static Table ReadTree(object o, int max)
    {
        var names = Ole.Try(() => Ole.Int(o, "GetTreeType")) == 2 ? Ole.Items(Ole.Call(o, "GetColumnNames")).Select(x => x.ToString()!).ToList() : [];
        var t = new Table([L.T("Ebene", "Level"), L.T("Text", "Text")]);
        foreach (var n in names) t.AddColumn(t.UniqueName(Ole.Try(() => Ole.Text(o, "GetColumnTitleFromName", n)) is { Length: > 0 } title ? title : n));
        foreach (var k in Ole.Items(Ole.Call(o, "GetAllNodeKeys")).Select(x => x.ToString()!))
        {
            t.AddRow([(double)Ole.Int(o, "GetHierarchyLevel", k), NodeText(o, k), .. names.Select(n => (object?)(Ole.Try(() => Ole.Text(o, "GetItemText", k, n)) ?? ""))]);
            if (max > 0 && t.Rows.Count >= max) break;
        }
        return t;
    }

    static void Cell(Ctx c, SapRef s)
    {
        var o = Need(c, s)!; var id = Id(c); var cols = Columns(o); var what = c.Text("action");
        var col = what == "row" ? 0 : Column(cols, c.Text("column"));
        var row = -1;
        if (c.Text("by") == "row") row = c.Int("row");
        else
        {
            int at = Column(cols, c.Text("findColumn")); var text = c.Text("findText");
            Rows(s, id, o, cols, (i, cell) => { if (!Same(Val.ToText(cell(at)), text)) return true; row = i; return false; });
            if (row < 0) throw new FlowException(L.T($"Keine Zeile hat in „{c.Text("findColumn")}“ den Inhalt „{text}“.", $"No row has the content \"{text}\" in \"{c.Text("findColumn")}\"."));
            o = s.Find(id)!;
        }
        var n = Ole.Int(o, "RowCount");
        if (row < 0 || row >= n) throw new FlowException(L.T($"Zeile {row} gibt es nicht. Die SAP-Tabelle hat {n} Zeilen, gezählt ab 0.", $"Row {row} does not exist. The SAP table has {n} rows, counted from 0."));

        if (Type(o) != "GuiTableControl")
        {
            var name = cols[col].Name;
            int first = Ole.Int(o, "FirstVisibleRow"), page = Ole.Try(() => Ole.Int(o, "VisibleRowCount"));
            if (page > 0 && (row < first || row >= first + page)) { Ole.Set(o, "FirstVisibleRow", row); s.Ready(); }
            switch (what)
            {
                case "get": c.Out("SapCell", GridValue(o, row, name)); break;
                case "row": Ole.Call(o, "SetCurrentCell", row, name); Ole.Set(o, "SelectedRows", row.ToString()); break;
                case "click": Ole.Call(o, "SetCurrentCell", row, name); Ole.Call(o, "Click", row, name); break;
                case "button": Ole.Call(o, "PressButton", row, name); break;
                case "set" when Ole.Try(() => Ole.Text(o, "GetCellType", row, name)) == "CheckBox": Ole.Call(o, "ModifyCheckBox", row, name, c.Bool("value")); break;
                case "set": Ole.Call(o, "ModifyCell", row, name, c.Text("value")); break;
                default: Ole.Call(o, "SetCurrentCell", row, name); Ole.Call(o, "DoubleClick", row, name); break;
            }
            return;
        }
        int top = Ole.Int(Ole.Get(o, "VerticalScrollbar")!, "Position"), shown = Ole.Int(o, "VisibleRowCount");
        if (row < top || row >= top + shown)
        {
            var bar = Ole.Get(o, "VerticalScrollbar")!;
            Ole.Set(bar, "Position", Math.Min(row, Ole.Int(bar, "Maximum"))); s.Ready();
            o = s.Find(id)!; top = Ole.Int(Ole.Get(o, "VerticalScrollbar")!, "Position");
        }
        if (what == "row") { Ole.Set(Ole.Call(o, "GetAbsoluteRow", row)!, "Selected", true); return; }
        var field = Ole.Call(o, "GetCell", row - top, col)!;
        switch (what)
        {
            case "get": c.Out("SapCell", Value(field)); break;
            case "click": Ole.Call(field, "SetFocus"); break;
            case "button": Ole.Call(field, "Press"); break;
            case "set":
                Writable(field);
                if (Type(field) is "GuiCheckBox" or "GuiRadioButton") { if (Type(field) == "GuiCheckBox") Ole.Set(field, "Selected", c.Bool("value")); else Ole.Call(field, "Select"); }
                else if (Type(field) == "GuiComboBox") Choose(field, c.Text("value"), false);
                else Ole.Set(field, "Text", c.Text("value"));
                break;
            default: Ole.Call(field, "SetFocus"); Ole.Call(s.Window, "SendVKey", 2); break;
        }
    }

    static void Toolbar(Ctx c, SapRef s)
    {
        var o = Need(c, s)!; var grid = Sub(o) == "GridView";
        if (!grid && Sub(o) != "Toolbar") throw new FlowException(L.T("Dieses SAP-Feld hat keine Symbolleiste.", "This SAP field has no toolbar."));
        var p = grid ? "Toolbar" : "";
        var all = Enumerable.Range(0, Ole.Int(o, p + "ButtonCount")).Select(i => (Id: Ole.Text(o, $"Get{p}ButtonId", i), Text: Ole.Text(o, $"Get{p}ButtonText", i), Tip: Ole.Text(o, $"Get{p}ButtonTooltip", i))).Where(b => b.Id.Length > 0).ToList();
        var want = c.Text("button");
        var id = all.Where(b => Same(b.Id, want)).Concat(all.Where(b => Same(b.Text, want))).Concat(all.Where(b => Same(b.Tip, want))).Select(b => b.Id).FirstOrDefault()
            ?? throw new FlowException(L.T($"Den Knopf „{want}“ gibt es nicht. Vorhanden: {string.Join(", ", all.Select(b => b.Text.Length > 0 ? b.Text : b.Tip.Length > 0 ? b.Tip : b.Id))}", $"There is no button \"{want}\". Available: {string.Join(", ", all.Select(b => b.Text.Length > 0 ? b.Text : b.Tip.Length > 0 ? b.Tip : b.Id))}"));
        var item = c.Text("item").Trim();
        if (item.Length == 0) { Ole.Call(o, $"Press{p}Button", id); return; }
        Ole.Call(o, $"Press{p}ContextButton", id); s.Ready();
        var (text, code) = grid ? ("SelectContextMenuItemByText", "SelectContextMenuItem") : ("SelectMenuItemByText", "SelectMenuItem");
        try { Ole.Call(o, text, item); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException && Actions.Sap.Explain(e) != Actions.Sap.Gone) { Ole.Call(o, code, item); }
    }

    static void Tree(Ctx c, SapRef s)
    {
        var o = Need(c, s)!;
        if (Sub(o) != "Tree") throw new FlowException(L.T("Dieses SAP-Feld ist kein Baum.", "This SAP field is not a tree."));
        string? at = c.Text("by") == "key" ? c.Text("path") : null;
        foreach (var part in at is not null ? [] : c.Text("path").Split('>', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            List<string> Kids() => [.. Ole.Items(Ole.Call(o, "GetAllNodeKeys")).Select(x => x.ToString()!).Where(k => (Ole.Try(() => Ole.Text(o, "GetParent", k)) ?? "") == (at ?? ""))];
            var kids = Kids();
            // Large menus load their entries only when they are opened.
            if (at is not null && kids.Count == 0) { Ole.Call(o, "ExpandNode", at); s.Ready(); kids = Kids(); }
            at = kids.FirstOrDefault(k => Same(NodeText(o, k), part)) ?? throw new FlowException(L.T($"Den Eintrag „{part}“ gibt es im SAP-Baum nicht. Vorhanden: {string.Join(", ", kids.Take(20).Select(k => NodeText(o, k)))}", $"The SAP tree has no entry \"{part}\". Available: {string.Join(", ", kids.Take(20).Select(k => NodeText(o, k)))}"));
        }
        if (at is null) return;
        if (c.Text("action") is "double" or "select" or "link" or "button" && c.Text("column").Trim() is { Length: > 0 } col)
        {
            Ole.Call(o, "SelectItem", at, col);
            if (c.Text("action") != "select") Ole.Call(o, c.Text("action") switch { "link" => "ClickLink", "button" => "PressButton", _ => "DoubleClickItem" }, at, col);
            return;
        }
        if (c.Text("action") is "link" or "button") throw new FlowException(L.T("Dafür fehlt die Spalte.", "The column is missing for that."));
        if (c.Text("action") is "double" or "select") Ole.Call(o, "SelectNode", at);
        if (c.Text("action") != "select") Ole.Call(o, c.Text("action") switch { "expand" => "ExpandNode", "collapse" => "CollapseNode", _ => "DoubleClickNode" }, at);
    }
}
