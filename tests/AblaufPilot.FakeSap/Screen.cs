namespace AblaufPilot.FakeSap;

/// <summary>The transactions: ZFORM (a mask), ZGRID (ALV list), ZTAB (table control), ZSLOW (takes long) and the menu tree.</summary>
sealed class Screen(Session s)
{
    Visual _usr = null!;
    int _y, _sub = 13;

    Win Window(int n, string title, Rectangle box)
    {
        while (s.Kids.Count > n) s.Kids.RemoveAt(n);
        var w = s.Add($"wnd[{n}]", n == 0 ? "GuiMainWindow" : "GuiModalWindow", new Win { Value = title, Box = box });
        if (n == 0)
        {
            var bar = w.Add("mbar", "GuiMenubar", new Visual());
            Menu(bar, 0, "Auftrag", ("Sichern", () => Key(w, 11)), ("Beenden", () => Show("SESSION_MANAGER")));
            Menu(bar, 1, "System", ("Status", () => Popup("System: Status", "FAK")), ("Gesperrt", null), ("Abmelden", () => s.Con.CloseConnection()));
            w.Add("tbar[0]", "GuiToolbar", new Visual()).Add("okcd", "GuiOkCodeField", new Visual { Box = new(10, 30, 120, 22) });
            w.Add("tbar[1]", "GuiToolbar", new Visual()).Add("btn[8]", "GuiButton", new Button { Value = "Ausführen", Tooltip = "Ausführen (F8)", Box = new(140, 30, 90, 22), Do = () => Key(w, 8) });
            w.Add("sbar", "GuiStatusbar", new Status { Box = new(0, 535, 860, 24) });
        }
        _usr = w.Add("usr", "GuiUserArea", new Visual { Box = new(box.X, box.Y + 60, box.Width, box.Height - 90) }); _y = box.Y + 70;
        return w;
    }
    void Menu(Visual bar, int n, string text, params (string Text, Action? Do)[] items)
    {
        var m = bar.Add($"menu[{n}]", "GuiMenu", new Button { Value = text });
        for (var i = 0; i < items.Length; i++) { var it = items[i]; m.Add($"menu[{i}]", "GuiMenu", new Button { Value = it.Text, Do = it.Do ?? (() => { }) }); }
    }
    T Put<T>(Node on, string id, string type, T node) where T : Visual { node.Box = new(20 + (on == _usr ? 0 : 20), _y, 260, 24); _y += 30; return on.Add(id, type, node); }
    void Popup(string title, string text)
    {
        var back = _usr;
        var w = Window(1, title, new(200, 160, 420, 200));
        Put(_usr, "txtTEXT", "GuiTextField", new Visual { Value = text, Edit = false });
        w.Add("tbar[0]", "GuiToolbar", new Visual()).Add("btn[0]", "GuiButton", new Button { Value = "Weiter", Tooltip = "Weiter (Enter)", Box = new(210, 320, 90, 24), Do = () => s.Kids.Remove(w) });
        _usr = back;
    }

    public void Login()
    {
        s.Tcode = "S000"; Window(0, "SAP", new(0, 0, 860, 560));
        Put(_usr, "txtRSYST-MANDT", "GuiTextField", new Visual { Value = "100" }); Put(_usr, "txtRSYST-BNAME", "GuiTextField", new Visual()); Put(_usr, "pwdRSYST-BCODE", "GuiPasswordField", new Secret()); Put(_usr, "txtRSYST-LANGU", "GuiTextField", new Visual());
    }
    string V(string id) => (s.At("wnd[0]/usr/" + id) as Visual)?.Value ?? "";
    void Enter()
    {
        if (V("txtRSYST-MANDT") == "999" || V("txtRSYST-BNAME") != "user" || V("pwdRSYST-BCODE") != "geheim") { s.Say("E", "Name oder Kennwort ist nicht korrekt (Wiederholen der Anmeldung)", "00", "152"); return; }
        void In() { (s.Client, s.User, s.Lang) = (V("txtRSYST-MANDT"), "USER", V("txtRSYST-LANGU") is { Length: > 0 } l ? l : "DE"); Show("SESSION_MANAGER"); }
        if (!s.Con.Description.StartsWith("Doppelt")) { In(); return; }
        var w = Window(1, "Lizenzinformation bei Mehrfachanmeldung", new(200, 160, 420, 220));
        Put(_usr, "radMULTI_LOGON_OPT1", "GuiRadioButton", new Radio { Value = "Andere beenden" }); Put(_usr, "radMULTI_LOGON_OPT2", "GuiRadioButton", new Radio { Value = "Zusätzlich anmelden" }); Put(_usr, "radMULTI_LOGON_OPT3", "GuiRadioButton", new Radio { Value = "Abbrechen", On = true });
        _multi = () => { if (((Radio)s.At("wnd[1]/usr/radMULTI_LOGON_OPT2")!).On) { s.Kids.Remove(w); In(); } else s.Con.End(s); };
    }
    Action? _multi;

    public void Command(string cmd)
    {
        if (cmd.ToLowerInvariant() is "/nex" or "/nend") { s.Con.CloseConnection(); return; }
        if (cmd.ToLowerInvariant() is "/i") { s.Con.End(s); return; }
        // "/o" leaves this session as it is and opens another one.
        if (cmd.StartsWith("/o", StringComparison.OrdinalIgnoreCase)) { if (cmd.Length > 2) { if (!Known(cmd[2..].ToUpperInvariant())) Show(cmd[2..].ToUpperInvariant()); else s.Con.Later(n => n.Screen!.Show(cmd[2..].ToUpperInvariant())); } return; }
        Show(cmd.Replace("/n", "").Replace("/N", "") is { Length: > 0 } t ? t.ToUpperInvariant() : "SESSION_MANAGER");
    }
    static bool Known(string code) => code is "ZCOL" or "ZBIG" or "ZPAD" or "ZHANG" or "ZBLOCK" or "SESSION_MANAGER" or "ZFORM" or "ZGRID" or "ZTAB" or "ZSLOW";
    public void Show(string code)
    {
        if (!Known(code)) { s.Say("E", $"Transaktion {code} existiert nicht", "S#", "343"); return; }
        s.Tcode = code; s.Delay = code == "ZSLOW" ? 2000 : code == "ZHANG" ? 600000 : 60;
        Window(0, code switch { "ZFORM" => "Auftrag ändern: Einstieg", "ZGRID" => "Auftragsliste", "ZTAB" => "Positionen", "ZSLOW" => "Langer Lauf", _ => "SAP Easy Access" }, new(0, 0, 860, 560));
        switch (code)
        {
            case "ZFORM": Form(); break;
            case "ZCOL":
                var ct = Shell("TREE", new TreeCtl { Kind = 2 }); ct.Nodes = [("1", "", "Wurzel", 0, false), ("2", "1", "Kind", 1, false)];
                var tc = _usr.Add("cntlTB", "GuiCustomControl", new Visual()).Add("shellcont", "GuiContainerShell", new Visual()).Add("shell", "GuiShell", new ToolCtl()); tc.Box = new(20, 520, 200, 24);
                break;
            case "ZHANG": case "ZBLOCK": Put(_usr, "txtWAIT", "GuiTextField", new Visual()); break;
            case "ZBIG":
                var big = Shell("GRID1", new Grid { Cols = ["NR", "NAME", "BETRAG", "DATUM"], Titles = ["Nr", "Name", "Betrag", "Datum"], Kinds = ["Normal", "Normal", "Normal", "Normal"] });
                big.Data = [.. Enumerable.Range(0, 3000).Select(i => new object[] { i.ToString("D6"), i == 7 ? new string('ä', 5000) : "Müller 😀 " + i, i == 1 ? "1.234,50-" : "1.234,50", i == 1 ? "2026-12-31" : "31.12.2026" })]; big.Load();
                break;
            case "ZPAD": Table(0, [.. Enumerable.Range(0, 40).Select(i => i < 7 ? new[] { (i + 1).ToString(), "M" + i, "1", "" } : new[] { "", "", "", "" })], []); break;
            case "ZGRID": Grid(); break;
            case "ZTAB": Table(0, [.. Enumerable.Range(1, 12).Select(i => new[] { (i * 10).ToString(), "MAT-" + i, i.ToString(), i % 2 == 0 ? "X" : "" })], []); break;
            case "ZSLOW": Put(_usr, "txtWAIT", "GuiTextField", new Visual()); break;
            default:
                var t = Shell("IMAGE_CONTAINER", new TreeCtl());
                t.Nodes = [("F", "", "Favoriten", 0, false), ("F1", "F", "Aufträge", 1, false), ("L", "", "Logistik", 0, false), ("L1", "L", "Vertrieb", 1, true), ("L2", "L1", "Auftragsliste", 2, true)];
                t.Opened = k => { if (k is "F1" or "L2") Show(k == "F1" ? "ZFORM" : "ZGRID"); };
                break;
        }
    }
    T Shell<T>(string name, T ctl) where T : Visual
    {
        var c = _usr.Add("cntl" + name, "GuiCustomControl", new Visual()).Add("shellcont", "GuiContainerShell", new Visual());
        ctl.Box = new(20, 90, 800, 420);
        return c.Add("shell", "GuiShell", ctl);
    }
    void Form()
    {
        Put(_usr, "ctxtVBAK-VBELN", "GuiCTextField", new Visual { Tooltip = "Verkaufsbeleg" }); Put(_usr, "txtVBAK-BNAME", "GuiTextField", new Visual()); Put(_usr, "txtFEST", "GuiTextField", new Visual { Value = "nur lesen", Edit = false });
        Put(_usr, "cmbVBAK-AUART", "GuiComboBox", new Combo { Items = [new() { K = "TA", V = "Terminauftrag", Pos = 1 }, new() { K = "RE", V = "Retoure", Pos = 2 }] });
        Put(_usr, "chkEIL", "GuiCheckBox", new Tick { Value = "Eilauftrag" }); Put(_usr, "radR1", "GuiRadioButton", new Radio { Value = "Inland", On = true }); Put(_usr, "radR2", "GuiRadioButton", new Radio { Value = "Ausland" }); Put(_usr, "pwdGEHEIM", "GuiPasswordField", new Secret());
        // The number in the name of this part changes each time, as in the big transactions of purchasing.
        Put(_usr.Add($"subSUB0:SAPLFAKE:00{_sub++}", "GuiSimpleContainer", new Visual()), "txtEXTRA", "GuiTextField", new Visual());
        Tabs(1);
        Put(_usr, "cmbGRUND", "GuiComboBox", new Combo { Items = [new() { K = "", V = "", Pos = 1 }, new() { K = "01", V = "Defekt", Pos = 2 }] }).Box = new(600, 500, 200, 24);
    }
    void Tabs(int on)
    {
        _usr.Kids.RemoveAll(k => k.TypeName == "GuiTabStrip"); _y = 400;
        var t = _usr.Add("tabsTAB", "GuiTabStrip", new Visual());
        for (var i = 1; i < 3; i++) { var n = i; var p = Put(t, "tabpT" + i, "GuiTab", new Button { Value = i == 1 ? "Kopf" : "Notiz", Do = () => Tabs(n) }); if (on == i) Put(p, "txtTEXT" + i, "GuiTextField", new Visual()); }
    }
    void Grid()
    {
        var g = Shell("GRID1", new Grid { Cols = ["VBELN", "KUNNR", "NETWR", "EIL"], Titles = ["Verkaufsbeleg", "Auftraggeber", "Nettowert", "Eilauftrag"], Kinds = ["Normal", "Normal", "Normal", "CheckBox"] });
        g.Data = [.. Enumerable.Range(0, 25).Select(i => new object[] { (4700 + i).ToString(), "Kunde " + (char)('A' + i), (i * 10) + ",50", i % 3 == 0 })]; g.Load();
        g.Bar = [("&MB_VARIANT", "", "Layout auswählen...", "ButtonAndMenu"), ("", "", "", "Separator"), ("&MB_EXPORT", "", "Exportieren", "Menu"), ("&REFRESH", "Auffrischen", "Auffrischen", "Button")];
        g.Open = (r, c) => { var nr = g.Data[r][0]; Show("ZFORM"); ((Visual)s.At("wnd[0]/usr/ctxtVBAK-VBELN")!).Value = nr.ToString()!; };
        g.Pressed = id => s.Say("S", id == "&XXL" ? "Exportiert" : "Liste aufgefrischt");
    }
    void Table(int top, List<string[]> data, HashSet<int> marked)
    {
        _usr.Kids.Clear(); _y = 90;
        var t = Put(_usr, "tblZTABTC", "GuiTableControl", new TableCtl { Data = data, Top = top, Marked = marked, Heads = ["Position", "Material", "Menge", "Fertig"] }); t.Box = new(20, 90, 800, 200);
        for (var r = 0; r < 5; r++) for (var c = 0; c < 4; c++)
            {
                var (row, col) = (top + r, c); if (row >= data.Count) break;
                Visual cell = c == 3 ? new Tick { On = data[row][3] == "X" } : new Cell { Row = data[row], Col = c, Edit = c > 0 };
                cell.Value = c == 3 ? "" : data[row][c]; cell.Box = new(20 + c * 180, 110 + r * 26, 170, 22);
                t.Add(c == 3 ? $"chkT-C{c}[{c},{r}]" : $"txtT-C{c}[{c},{r}]", c == 3 ? "GuiCheckBox" : "GuiTextField", cell);
            }
    }
    internal void Redo(TableCtl old, int top) { old.Dead = true; Table(top, old.Data, old.Marked); }

    public void Key(Win w, int key)
    {
        if (w.FullId.EndsWith("wnd[1]")) { if (_multi is { } m) { _multi = null; m(); } else s.Kids.Remove(w); return; }
        if (s.Tcode == "S000") { if (key == 0) Enter(); return; }
        if ((s.At("wnd[0]/tbar[0]/okcd") as Visual)?.Value is { Length: > 0 } ok) { Command(ok); return; }
        if (key is 3 or 12 or 15) { Show("SESSION_MANAGER"); return; }
        switch (s.Tcode, key)
        {
            case ("ZFORM", 0) when V("ctxtVBAK-VBELN") == "999": s.Say("E", "Auftrag 999 ist nicht vorhanden", "V1", "302"); break;
            case ("ZFORM", 0) when V("ctxtVBAK-VBELN") == "998": s.Say("W", "Auftrag 998 ist gesperrt", "V1", "042"); break;
            case ("ZFORM", 4): Popup("Werte für Verkaufsbeleg", "4711"); break;
            case ("ZFORM", 11): s.Say("S", $"Terminauftrag {V("ctxtVBAK-VBELN")} ({V("txtVBAK-BNAME")}) wurde gesichert", "V1", "311"); break;
            case ("ZFORM", 0) when V("ctxtVBAK-VBELN") == "997": s.Say("A", "Abbruchmeldung", "V1", "001"); break;
            case ("ZFORM", 0) when V("ctxtVBAK-VBELN") == "996": s.Say("I", "Hinweis", "V1", "002"); break;
            case ("ZHANG", 8): break;
            case ("ZBLOCK", 8): Thread.Sleep(12000); break;
            case ("ZSLOW", 8): s.Say("S", "Lauf beendet"); break;
            case ("ZTAB", 11): s.Say("S", "Mengen: " + string.Join(" ", ((TableCtl)s.At("wnd[0]/usr/tblZTABTC")!).Data.Select(d => d[2])) + " markiert: " + string.Join(" ", ((TableCtl)s.At("wnd[0]/usr/tblZTABTC")!).Marked.Order())); break;
        }
    }
}

/// <summary>A cell writes into the row it belongs to, so that its content outlives scrolling.</summary>
[System.Runtime.InteropServices.ComVisible(true), System.Runtime.InteropServices.ClassInterface(System.Runtime.InteropServices.ClassInterfaceType.AutoDispatch)]
public class Cell : Visual { internal string[] Row = []; internal int Col; public override string Text { get => Value; set { base.Text = value; Row[Col] = value; } } }
