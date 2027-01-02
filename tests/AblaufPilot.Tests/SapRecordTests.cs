using AblaufPilot.App;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

public class SapRecordTests
{
    public SapRecordTests() => L.Lang = "de";

    static (List<Step> Steps, List<UiElement> Elements, int Lost) Read(string vbs) { var (r, lost) = SapRecorder.Import(vbs, [], false); return (r.Steps, r.Elements, lost); }
    static string Show(Step s) => s.Action + "(" + string.Join(" ", s.Params.Select(p => p.Key + "=" + p.Value)) + ")";

    /// <summary>In the form SAP's own recorder writes.</summary>
    const string Script = """"
        If Not IsObject(application) Then
           Set SapGuiAuto  = GetObject("SAPGUI")
           Set application = SapGuiAuto.GetScriptingEngine
        End If
        If Not IsObject(connection) Then
           Set connection = application.Children(0)
        End If
        If Not IsObject(session) Then
           Set session    = connection.Children(0)
        End If
        If IsObject(WScript) Then
           WScript.ConnectObject session,     "on"
           WScript.ConnectObject application, "on"
        End If
        session.findById("wnd[0]").maximize
        session.findById("wnd[0]/tbar[0]/okcd").text = "/nva03"
        session.findById("wnd[0]").sendVKey 0
        session.findById("wnd[0]/usr/ctxtVBAK-VBELN").text = "50% ""neu"""
        session.findById("wnd[0]/usr/ctxtVBAK-VBELN").caretPosition = 4
        session.findById("wnd[0]/usr/ctxtVBAK-VBELN").setFocus
        session.findById("wnd[0]").sendVKey 4
        session.findById("wnd[1]/tbar[0]/btn[0]").press
        session.findById("wnd[0]/usr/cmbVBAK-AUART").key = "TA"
        session.findById("wnd[0]/usr/tblSAPMV45ATCTRL").verticalScrollbar.position = 5
        session.findById("wnd[0]/usr/tblSAPMV45ATCTRL/txtRV45A-KWMENG[2,3]").text = "7"
        session.findById("wnd[0]/usr/cntlGRID1/shellcont/shell").currentCellRow = 3
        session.findById("wnd[0]/usr/cntlGRID1/shellcont/shell").currentCellColumn = "MATNR"
        session.findById("wnd[0]/usr/cntlGRID1/shellcont/shell").doubleClickCurrentCell
        session.findById("wnd[0]/usr/cntlGRID1/shellcont/shell").pressToolbarContextButton "&MB_EXPORT"
        session.findById("wnd[0]/usr/cntlGRID1/shellcont/shell").selectContextMenuItem "&XXL"
        session.findById("wnd[0]/shellcont/shell").selectedNode = "          4"
        session.findById("wnd[0]/shellcont/shell").doubleClickNode "          4"
        session.findById("wnd[0]/usr/txtLANG").text = "a" + vbCr + "b"
        session.findById("wnd[0]/usr/pwdX").text = "streng geheim"
        session.findById("wnd[0]").sendVKey 33
        session.findById("wnd[0]/usr/cntlX/shellcont/shell").dragDrop "1","2"
        """";

    [Fact]
    public void A_script_of_sap_becomes_steps()
    {
        var (steps, elements, lost) = Read(Script);
        Assert.Equal([
            "sap.start(transaction=VA03)", "sap.fill(element=VBAK-VBELN text=50%% \"neu\")", "sap.focus(element=VBAK-VBELN)", "sap.key(key=4)", "sap.press(element=Knopf Enter (Dialog))", "sap.select(element=VBAK-AUART by=key value=TA)",
            "sap.cell(element=SAPMV45ATCTRL action=set row=8 column=2 value=7)", "sap.cell(element=GRID1 action=double row=3 column=MATNR)", "sap.toolbar(element=GRID1 button=&MB_EXPORT item=&XXL)", "sap.tree(element=SAP-Bereich by=key path=          4 action=double)",
            "sap.fill(element=LANG text=a\nb)", "flow.comment(text=Kennwort nicht aufgezeichnet. Zugangsdaten anlegen und hier einsetzen.)", "sap.fill(element=X text=)", "sap.key(key=other number=33)", "flow.comment(text=Aus dem SAP-Skript nicht übernommen: session.findById(\"wnd[0]/usr/cntlX/shellcont/shell\").dragDrop \"1\",\"2\")"],
            steps.Select(Show));
        Assert.Equal(1, lost);
        Assert.All(elements, e => Assert.Equal("sap", e.Kind));
        Assert.Equal("wnd[0]/usr/ctxtVBAK-VBELN", elements[0].Selector);
        Assert.Equal(steps.Count, steps.Count(s => Lab.Reg.Actions.ContainsKey(s.Action)));
    }

    [Theory, InlineData("x = CreateObject(\"WScript.Shell\").Run(\"calc\")"), InlineData("session.findById(\"wnd[0]/usr/txtA\").text = InputBox(\"Nummer?\")"), InlineData("session.findById(\"wnd[0]/usr/txtA\").text = nummer"), InlineData("session.findById(\"wnd[0]/usr/txtA\").text = \"offen")]
    public void What_cannot_be_read_is_shown_and_never_guessed(string line)
    {
        var (steps, _, lost) = Read(line);
        Assert.Equal((1, "flow.comment"), (lost, Assert.Single(steps).Action));
        Assert.EndsWith(line, steps[0].Params["text"]);
    }

    [Fact]
    public void Scripts_are_read_in_every_usual_encoding()
    {
        const string s = "session.findById(\"wnd[0]/usr/txtA\").text = \"Müller\"";
        foreach (var b in new[] { System.Text.Encoding.Latin1.GetBytes(s), System.Text.Encoding.UTF8.GetBytes(s), [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes(s)] }) Assert.Equal(s, SapScript.Decode(b));
        Assert.Empty(SapRecorder.Import("' nur ein Kommentar\r\n", [], true).Take.Steps);
    }

    [Fact]
    public async Task What_was_recorded_does_the_same_again()
    {
        using var sap = new FakeSapRun(); SapRecorder.Folders = [sap.Scripts];
        using var lab = new Lab();
        await lab.Ok(S("sap.login", "system=Fake [TEST]", "credential=x"));
        var (s, name) = await SapRecorder.Begin();
        // A person at work: what they do reaches SAP without AblaufPilot.
        object O(string id) { s.Ready(); return s.Find(id)!; }
        void Key(int k) { s.Ready(); Ole.Call(s.Window, "SendVKey", k); s.Ready(); }
        Ole.Set(O("wnd[0]/tbar[0]/okcd"), "Text", "/nzform"); Key(0);
        Ole.Set(O("wnd[0]/usr/ctxtVBAK-VBELN"), "Text", "4711"); Ole.Set(O("wnd[0]/usr/txtVBAK-BNAME"), "Text", "100 % \"Müller\"");
        Ole.Set(O("wnd[0]/usr/cmbVBAK-AUART"), "Key", "RE"); Ole.Set(O("wnd[0]/usr/chkEIL"), "Selected", true); Ole.Call(O("wnd[0]/usr/radR2"), "Select"); Ole.Call(O("wnd[0]/usr/tabsTAB/tabpT2"), "Select");
        Ole.Set(O("wnd[0]/usr/pwdGEHEIM"), "Text", "nicht zeigen");
        Ole.Call(O("wnd[0]/usr/ctxtVBAK-VBELN"), "SetFocus"); Key(4); Ole.Call(O("wnd[1]/tbar[0]/btn[0]"), "Press"); Key(11);
        var saved = s.Message().Text;
        Ole.Set(O("wnd[0]/tbar[0]/okcd"), "Text", "zgrid"); Key(0);
        Ole.Call(O("wnd[0]/usr/cntlGRID1/shellcont/shell"), "ModifyCell", 2, "NETWR", "5"); Ole.Call(O("wnd[0]/usr/cntlGRID1/shellcont/shell"), "SetCurrentCell", 2, "VBELN"); Ole.Call(O("wnd[0]/usr/cntlGRID1/shellcont/shell"), "DoubleClickCurrentCell"); s.Ready();
        var script = await SapRecorder.End(s, name);

        Assert.NotNull(script); Assert.Empty(Directory.GetFiles(sap.Scripts)); Assert.DoesNotContain("nicht zeigen", script);
        var (r, lost) = SapRecorder.Import(script, [], true);
        Assert.Equal(0, lost);
        lab.Elements.AddRange(r.Elements);
        r.Steps.InsertRange(r.Steps.FindIndex(x => x.Params.GetValueOrDefault("transaction") == "ZGRID"), [S("sap.status").To("SapMessage", "Gesichert")]);
        await lab.Ok([.. r.Steps, S("sap.get", "element=wnd[0]/usr/ctxtVBAK-VBELN")]);
        Assert.Equal((saved, "4702"), (lab["Gesichert"], lab["SapValue"]));
    }

    [Fact]
    public async Task Recording_says_when_the_server_forbids_it()
    {
        using var sap = new FakeSapRun("--norecord"); using var lab = new Lab();
        await lab.Ok(S("sap.login", "system=Fake [TEST]", "credential=x"));
        Assert.Contains("disable_recording", (await Assert.ThrowsAsync<FlowException>(SapRecorder.Begin)).Message);
    }

    [Fact]
    public async Task The_field_at_a_point_is_found_with_a_readable_name()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(S("sap.login", "system=Fake [TEST]", "credential=x"), S("sap.start", "transaction=ZFORM"));
        var s = Sap.Attach("", "");
        SapRecorder.Hit? At(string id) { var o = s.Find(id)!; return SapRecorder.Under(s, Ole.Int(o, "ScreenLeft") + 5, Ole.Int(o, "ScreenTop") + 5); }
        Assert.Equal(("wnd[0]/usr/ctxtVBAK-VBELN", "Verkaufsbeleg"), (At("wnd[0]/usr/ctxtVBAK-VBELN")!.Id, At("wnd[0]/usr/ctxtVBAK-VBELN")!.Name));
        Assert.Equal("Eilauftrag", At("wnd[0]/usr/chkEIL")!.Name);
        Assert.Equal(("wnd[0]/tbar[1]/btn[8]", "Ausführen"), (At("wnd[0]/tbar[1]/btn[8]")!.Id, At("wnd[0]/tbar[1]/btn[8]")!.Name));
        Assert.Null(SapRecorder.Under(s, -9000, -9000));
    }

    [Fact]
    public async Task Agents_see_the_fields_of_a_screen_but_not_what_stands_in_them()
    {
        Assert.Null(await SapRecorder.Fields("SAP", default));
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(S("sap.login", "system=Fake [TEST]", "credential=x"), S("sap.start", "transaction=ZFORM"), S("sap.fill", "element=wnd[0]/usr/ctxtVBAK-VBELN", "text=98765"));
        var l = await SapRecorder.Fields(Ole.Text(Sap.Attach("", "").Find("wnd[0]")!, "Text"), default);
        Assert.Contains(l!, f => f is { Name: "Verkaufsbeleg", Selector: "wnd[0]/usr/ctxtVBAK-VBELN" });
        Assert.Contains(l!, f => f.Selector == "wnd[0]/tbar[1]/btn[8]");
        Assert.DoesNotContain(l!, f => f.ToString().Contains("98765") || f.Type.Contains("Container"));
        Assert.Null(await SapRecorder.Fields("Somewhere else", default));
    }

    [Fact]
    public void The_assistant_offers_sap_only_to_who_asks_for_it()
    {
        Assert.DoesNotContain(AiFlow.Pick("Fülle das Feld Menge aus und drücke Speichern", ["Tabelle auslesen", "Meldung lesen"]), a => Registry.IsSap(a.Id));
        var gui = AiFlow.Pick("Starte in SAP die Transaktion VA03, trage 4711 ein und lies die Meldung", ["Transaktion starten", "Feld ausfüllen", "Meldung lesen"]).Select(a => a.Id).ToList();
        Assert.Empty(new[] { "sap.login", "sap.start", "sap.fill", "sap.key", "sap.status" }.Except(gui));
        var web = AiFlow.Pick("Öffne in Fiori die App Bestellungen und lies die Tabelle in Excel ein", ["Fiori-App öffnen", "Tabelle auslesen"]).Select(a => a.Id).ToList();
        Assert.Empty(new[] { "fiori.login", "fiori.app", "fiori.table", "excel.open" }.Except(web));
        Assert.Contains(AiFlow.Pick("Ändere die Nummer auf 5", [], "sap.fill"), a => a.Id == "sap.fill");
    }

    [Fact]
    public void The_assistant_never_makes_up_a_sap_system()
    {
        AiAnswer A(params Step[] s) => new("", [], [.. s], [], false);
        var made = AiFlow.Ungiven(A(S("sap.login", "system=Produktion", "credential=SAP", "client=100", "language=EN"), S("sap.fill", "element=Auftrag", "text=1"), S("sap.fill", "element=wnd[0]/usr/txtA", "text=1"), S("fiori.login", "url=https://sap.example.com/launchpad"), S("fiori.fill", "element=Lieferant", "text=1"), S("fiori.wait", "text=Tabelle geladen"), S("fiori.table", "element=Table")), "Melde dich an SAP an", null, []);
        Assert.Empty(made.Steps[0].Params); Assert.Empty(made.Steps[3].Params);
        Assert.Equal(6, made.Steps.Count); Assert.Empty(made.Steps[5].Params);
        Assert.Equal(3, made.Notes.Count); Assert.Contains("„Auftrag“.", made.Notes[2]); Assert.DoesNotContain("Lieferant", made.Notes[2]);
        var given = AiFlow.Ungiven(A(S("sap.login", "system=T01 [Test]", "credential=Mein Konto", "client=100")), "Melde dich in t01 [test] Mandant 100 mit mein konto an", null, []);
        Assert.Equal(3, given.Steps[0].Params.Count); Assert.Empty(given.Notes);
        // What already stood in the flow is no invention.
        var step = S("sap.login", "system=SAP"); var flow = new Flow { Name = "x", Subflows = [new() { Name = "Main", Steps = [step] }] };
        Assert.Equal("SAP", AiFlow.Ungiven(new("", [], [], [], false) { Edited = flow }, "Warte danach", flow, []).Edited!.Subflows[0].Steps[0].Params["system"]);
        Assert.Contains(AiFlow.Pick("Save the table from SAP Fiori as csv", []), a => a.Id == "file.writeCsv");
    }

    [Fact]
    public async Task Elements_of_sap_are_told_apart_from_others()
    {
        using var lab = new Lab();
        lab.Elements.Add(new() { Name = "Feld", Kind = "sap", Selector = "wnd[0]/usr/txtA" });
        Assert.Contains("SAP-Feld", await lab.Fails(S("ui.click", "element=Feld")));
    }

    [Fact]
    public void Several_statements_in_a_line_and_comments_behind_them_are_read()
    {
        Becomes("session.findById(\"wnd[0]\").maximize : session.findById(\"wnd[0]/tbar[0]/btn[11]\").press ' sichern: \"jetzt\"", 0, ["sap.press(element=Knopf Strg+S)"]);
        Becomes("REM nichts : session.findById(\"wnd[0]\").sendVKey 3\nsession.findById(\"wnd[0]/usr/txtA\").text = _\n  \"a: 'b' \"\"c\":session.findById(\"wnd[0]\").sendVKey 0 ' Ende _\n'x", 0, ["sap.fill(element=A text=a: 'b' \"c)", "sap.key(key=0)"]);
    }
    static (List<string> Steps, int Lost) Seen(string vbs) { var (steps, _, lost) = Read(vbs); return ([.. steps.Select(s => (s.Disabled == true ? "aus:" : "") + Show(s))], lost); }
    static void Becomes(string vbs, int lost, List<string> steps) { var r = Seen(vbs); Assert.Equal(steps, r.Steps); Assert.Equal(lost, r.Lost); }

    [Fact]
    public void Steps_that_may_fail_in_the_script_may_fail_in_the_flow()
    {
        string Key(int k) => $"session.findById(\"wnd[0]\").sendVKey {k}\n"; const string on = "On Error Resume Next\n", off = "On Error GoTo 0\n";
        List<string> Modes(string vbs) => [.. Read(vbs).Steps.Select(s => s.Action == "flow.comment" ? "!" : s.Params["key"] + (s.OnError?.Mode == "continue" ? "+" : ""))];
        Assert.Equal(["0", "!", "3+", "8+", "11"], Modes(Key(0) + on + Key(3) + Key(8) + off + Key(11)));
        Assert.Equal(["0"], Modes(on + off + Key(0))); Assert.Equal(["0", "!", "3+", "!", "8+"], Modes(Key(0) + "on error resume next\n" + Key(3) + off + on + Key(8)));
        // What is set in a part that does not run does not count after it.
        Assert.Equal(["!", "!", "3+", "!", "8"], Modes("Sub A()\n" + on + Key(3) + "End Sub\n" + Key(8)));
        Assert.Equal(0, Seen(on + Key(3)).Lost); Assert.Contains("On Error Resume Next", Seen(on + Key(3)).Steps[0]);
    }

    [Fact]
    public void Steps_under_a_condition_or_in_a_loop_are_switched_off()
    {
        const string press = "session.findById(\"wnd[0]/tbar[0]/btn[11]\").press", save = "sap.press(element=Knopf Strg+S)";
        var (steps, lost) = Seen("If Not session.findById(\"wnd[1]\", False) Is Nothing Then\n" + press + "\nElse\n" + press + "\nEnd If\n" + press);
        Assert.Equal(["flow.comment(text=Von Hand nachtragen, die Schritte darin sind deaktiviert: If Not session.findById(\"wnd[1]\", False) Is Nothing Then)", "aus:" + save, "flow.comment(text=Aus dem SAP-Skript nicht übernommen: Else)", "aus:" + save, "flow.comment(text=Aus dem SAP-Skript nicht übernommen: End If)", save], steps);
        Assert.Equal(3, lost);
        foreach (var (head, end) in new[] { ("For i = 1 To 3", "Next"), ("For Each x In y", "Next x"), ("Do While a", "Loop"), ("Do", "Loop Until b"), ("While a", "Wend"), ("Select Case \"Then\"", "End Select"), ("Sub Sichern()", "End Sub"), ("Private Function F(a)", "End Function"), ("If a Then ' immer", "End If"), ("If a Then : x = 1", "End If"), ("If IsObject(x) Then", "End If") })
        {
            (steps, _) = Seen(head + "\nIf b Then\n" + press + "\nEnd If : " + press + "\n" + end + "\n" + press);
            Assert.Equal(["aus:" + save, "aus:" + save, save], steps.Where(s => !s.StartsWith("flow.comment")));
            Assert.Contains(steps, s => s.EndsWith(": " + end + ")"));
        }
        // All in one line, and things that stop or start something.
        foreach (var line in new[] { "If a Then " + press + " : " + press, "WScript.Quit", "Set x = y.Exec(\"calc\")" }) Becomes(line, 1, [$"flow.comment(text=Aus dem SAP-Skript nicht übernommen: {line})"]);
    }

    [Fact]
    public void What_a_switched_off_part_points_at_does_not_count_afterwards()
    {
        const string grid = "session.findById(\"wnd[0]/usr/cntlG/shellcont/shell\")";
        var (steps, _) = Seen(grid + ".setCurrentCell 1,\"A\"\nIf x Then\n" + grid + ".setCurrentCell 7,\"B\"\nEnd If\n" + grid + ".doubleClickCurrentCell");
        Assert.Equal("sap.cell(element=G action=double row=1 column=A)", steps[^1]);
    }

    [Theory]
    [InlineData("passwort = \"Geheim123!\"\nsession.findById(\"wnd[0]/usr/pwdRSYST-BCODE\").text = passwort")]
    [InlineData("x = \"Geheim123!\"\ny = x\nsession.findById(\"wnd[0]/usr/pwdRSYST-BCODE\").text = y")]
    [InlineData("With session.findById(\"wnd[0]/usr/pwdRSYST-BCODE\")\n.text = \"Geheim123!\"\nEnd With")]
    [InlineData("Set f = session.findById(\"wnd[0]/usr/pwdRSYST-BCODE\")\nf.text = \"Geheim123!\"")]
    [InlineData("id = \"wnd[0]/usr/pwdRSYST-BCODE\"\nsession.findById(id).text = \"Geheim123!\"")]
    [InlineData("Anmelden \"ich\", \"Geheim123!\"\nSub Anmelden(u, p)\nsession.findById(\"wnd[0]/usr/pwdRSYST-BCODE\").text = p\nEnd Sub")]
    [InlineData("If a Then session.findById(\"wnd[0]/usr/pwdRSYST-BCODE\").text = \"Geheim123!\"")]
    [InlineData("session.findById(\"wnd[0]/usr/PWDX\").text = \"Geheim123!\"")]
    [InlineData("session.findById(\"wnd[0]/usr/pwdX\").text = a & \"Geheim123!\" ' Geheim123!")]
    [InlineData("conn.Open \"DSN=x;Password=Geheim123!\"")]
    [InlineData("pw = \"Geheim123! offen")]
    public void A_password_of_a_script_is_never_shown(string vbs)
    {
        var (steps, _, _) = Read(vbs);
        Assert.NotEmpty(steps); Assert.DoesNotContain(steps, s => Show(s).Contains("Geheim123!"));
        // Other lines stay as they are.
        Assert.Contains(Read(vbs + "\nMsgBox \"Fertig 7\"").Steps, s => Show(s).EndsWith("MsgBox \"Fertig 7\")"));
    }

    [Fact]
    public void Huge_numbers_in_a_script_do_not_stop_the_reading()
    {
        const string next = "\nsession.findById(\"wnd[0]\").sendVKey 0";
        foreach (var line in new[] { "chr(99999999999)", "chr(70000)", "chr(256)" }) Assert.Equal([$"flow.comment(text=Aus dem SAP-Skript nicht übernommen: session.findById(\"wnd[0]/usr/txtA\").text = {line})", "sap.key(key=0)"], Seen("session.findById(\"wnd[0]/usr/txtA\").text = " + line + next).Item1);
        foreach (var id in new[] { "usr/txtA[0,99999999999]", "usr/tblT/txtA[0,99999999999]", "tbar[0]/btn[99999999999]", "mbar/menu[99999999999]", "mbar/menu[" }) Assert.Equal("sap.key(key=0)", Seen("session.findById(\"wnd[0]/" + id + "\").press" + next).Item1[^1]);
        Assert.Equal(["sap.fill(element=A text=€ä)"], Seen("session.findById(\"wnd[0]/usr/txtA\").text = chr(128) & Chr(228)").Item1);
        Assert.Equal(["sap.cell(element=T action=set row=2147483650 column=0 value=1)"], Seen("session.findById(\"wnd[0]/usr/tblT\").verticalScrollbar.position = 2147483647\nsession.findById(\"wnd[0]/usr/tblT/txtA[0,3]\").text = \"1\"").Item1);
    }

    [Theory, InlineData("/NFM/MONITOR", "/NFM/MONITOR"), InlineData("/n/opt/vim", "/OPT/VIM"), InlineData("/nva03", "VA03"), InlineData("va03", "VA03")]
    public void The_command_field_keeps_the_name_of_a_transaction(string typed, string code) =>
        Becomes($"session.findById(\"wnd[0]/tbar[0]/okcd\").text = \"{typed}\"\nsession.findById(\"wnd[0]\").sendVKey 0", 0, [$"sap.start(transaction={code})"]);

    [Theory, InlineData("/nex"), InlineData("/NEND"), InlineData("/i")]
    public void A_script_that_signs_out_still_does(string typed)
    {
        Becomes($"session.findById(\"wnd[0]/tbar[0]/okcd\").text = \"{typed}\"\nsession.findById(\"wnd[0]\").sendVKey 0", 0, [$"sap.start(transaction={typed})"]);
        Becomes($"session.sendCommand \"{typed}\"", 0, [$"sap.start(transaction={typed})"]);
    }

    [Theory, InlineData("session.startTransaction \"/ova03\""), InlineData("session.sendCommand \"/oVA03\""), InlineData("session.findById(\"wnd[0]/tbar[0]/okcd\").text = \"/ova03\"\nsession.findById(\"wnd[0]\").sendVKey 0")]
    public void A_script_that_opens_another_session_still_does(string vbs) => Becomes(vbs, 0, ["sap.start(transaction=/oVA03)"]);

    [Fact(Timeout = 20000)]
    public async Task A_very_long_condition_in_one_line_is_read_quickly() => Assert.Equal(1, (await Task.Run(() => Seen("If a Then b" + new string(':', 300000)))).Lost);
}
