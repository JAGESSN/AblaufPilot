using System.Diagnostics;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>A rebuilt SAP GUI, see tests/AblaufPilot.FakeSap. It runs as a program of its own, as the real one does.</summary>
public sealed class FakeSapRun : IDisposable
{
    readonly Process _p;
    public string Scripts { get; } = Directory.CreateTempSubdirectory("ablaufpilot-sap-").FullName;
    public FakeSapRun(params string[] options)
    {
        Sap.Forget();
        Sap.RotName = "FAKE" + Guid.NewGuid().ToString("N")[..8]; // never the real SAP of this PC
        var psi = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "AblaufPilot.FakeSap.exe"));
        foreach (var a in new[] { "--name", Sap.RotName, "--offscreen", "--scripts", Scripts, "--parent", Environment.ProcessId.ToString() }.Concat(options)) psi.ArgumentList.Add(a);
        _p = Process.Start(psi)!;
        _p.WaitForInputIdle(20000);
        for (var i = 0; i < 100 && !Up(options); i++) Thread.Sleep(100);
    }
    static bool Up(string[] o) { try { return o.Contains("--ask") || Sap.Engine() is not null; } catch (FlowException) { return true; } }
    public void Kill() { _p.Kill(); _p.WaitForExit(); }
    public void Dispose() { if (!_p.HasExited) Kill(); _p.Dispose(); Sap.Forget(); Sap.RotName = "SAPGUI-none"; try { Directory.Delete(Scripts, true); } catch (IOException) { } }
}

public class SapTests
{
    static Step Login(string system = "Fake [TEST]", params string[] more) => S("sap.login", ["system=" + system, "credential=x", .. more]);
    static Step Start(string code) => S("sap.start", "transaction=" + code);
    const string Grid = "wnd[0]/usr/cntlGRID1/shellcont/shell", Tab = "wnd[0]/usr/tblZTABTC", Menu = "wnd[0]/usr/cntlIMAGE_CONTAINER/shellcont/shell";

    [Fact]
    public async Task Signs_in_fills_a_mask_and_reads_the_message()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        lab.Elements.Add(new() { Name = "Auftrag", Kind = "sap", Selector = "wnd[0]/usr/ctxtVBAK-VBELN" });
        await lab.Ok(Login(), S("sap.start", "transaction=/nzform"),
            S("sap.fill", "element=Auftrag", "text=4711"), S("sap.fill", "element=/app/con[0]/ses[0]/wnd[0]/usr/txtVBAK-BNAME", "text=Müller \"KG\""),
            S("sap.select", "element=wnd[0]/usr/cmbVBAK-AUART", "value=retoure"), S("sap.get", "element=wnd[0]/usr/cmbVBAK-AUART", "what=key").To("SapValue", "Art"),
            S("sap.fill", "element=wnd[0]/usr/cmbVBAK-AUART", "text=TA"), S("sap.get", "element=wnd[0]/usr/cmbVBAK-AUART").To("SapValue", "Art2"),
            S("sap.check", "element=wnd[0]/usr/chkEIL"), S("sap.get", "element=wnd[0]/usr/chkEIL", "what=checked").To("SapValue", "Eil"),
            S("sap.choose", "element=wnd[0]/usr/radR2"), S("sap.get", "element=wnd[0]/usr/radR2", "what=checked").To("SapValue", "Ausland"),
            S("sap.press", "element=wnd[0]/usr/tabsTAB/tabpT2"), S("sap.fill", "element=wnd[0]/usr/tabsTAB/tabpT2/txtTEXT2", "text=Notiz"),
            S("sap.get", "element=wnd[0]/usr/txtFEST", "what=changeable").To("SapValue", "Frei"), S("sap.get", "element=wnd[0]/usr/txtNIX", "what=exists").To("SapValue", "Da"),
            S("sap.key", "key=11"), S("sap.status"));
        Assert.Equal("Terminauftrag 4711 (Müller \"KG\") wurde gesichert", lab["SapMessage"]);
        Assert.Equal(("S", "V1 311", "RE", "Terminauftrag"), (lab["SapMessageType"], lab["SapMessageId"], lab["Art"], lab["Art2"]));
        Assert.Equal((true, true, false, false), (lab.Vars["Eil"], lab.Vars["Ausland"], lab.Vars["Frei"], lab.Vars["Da"]));
    }

    [Fact]
    public async Task Commands_of_the_command_field_are_no_transactions()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(), Start("ZFORM"), Start("/n"), S("var.set", "name=T", "value=%SAP.Transaction%")); Assert.Equal("SESSION_MANAGER", lab["T"]);
        await lab.Ok(S("sap.attach"), S("sap.newSession"), S("sap.start", "sap=%NewSAP%", "transaction=/i"), S("var.set", "name=T", "value=%SAP.Exists% %NewSAP.Exists%")); Assert.Equal("True False", lab["T"]);
        foreach (var end in new[] { "/NEX", "/nend" }) { await lab.Ok(Login(), Start(end), S("var.set", "name=T", "value=%SAP.Exists%")); Assert.Equal("False", lab["T"]); }
        Assert.Contains("existiert nicht", await lab.Fails(Login(), Start("/nexx")));
    }

    [Fact]
    public async Task The_session_shows_where_it_is_and_stays_open()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(more: ["client=200", "language=EN"]), Start("ZGRID"), S("var.set", "name=T", "value=%SAP.System%/%SAP.Client%/%SAP.Transaction%/%SAP.Language%/%SAP.Title%"));
        Assert.Equal("FAK/200/ZGRID/EN/Auftragsliste", lab["T"]);
        await lab.Ok(S("sap.attach", "system=fak", "transaction=zgrid"), S("var.set", "name=T", "value=%SAP.Exists%"), S("sap.close", "what=connection"), S("var.set", "name=U", "value=%SAP.Exists%"));
        Assert.Equal((true, false), (lab.Vars["T"], lab.Vars["U"]));
        Assert.Contains("keine Sitzung offen", await lab.Fails(S("sap.attach")));
    }

    [Fact]
    public async Task Reads_all_rows_of_a_grid_although_sap_loads_them_late()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(), Start("ZGRID"), S("sap.table", "element=" + Grid), S("sap.table", "element=" + Grid, "head=name", "max=3").To("SapTable", "Kurz"));
        var t = (Table)lab.Vars["SapTable"]!;
        Assert.Equal(["Verkaufsbeleg", "Auftraggeber", "Nettowert", "Eilauftrag"], t.Columns);
        Assert.Equal(25, t.Rows.Count); Assert.Equal(["4724", "Kunde Y", "240,50", true], t.Rows[24]);
        Assert.Equal(("VBELN", 3), (((Table)lab.Vars["Kurz"]!).Columns[0], ((Table)lab.Vars["Kurz"]!).Rows.Count));
    }

    [Fact]
    public async Task Finds_a_row_by_its_content_and_opens_it()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(), Start("ZGRID"),
            S("sap.cell", "element=" + Grid, "action=set", "by=text", "findColumn=Auftraggeber", "findText=Kunde B", "column=NETWR", "value=99"), S("sap.cell", "element=" + Grid, "action=get", "by=row", "row=1", "column=Nettowert"),
            S("sap.cell", "element=" + Grid, "action=set", "row=1", "column=3", "value=ja"), S("sap.cell", "element=" + Grid, "action=get", "row=1", "column=EIL").To("SapCell", "Eil"),
            S("sap.cell", "element=" + Grid, "action=row", "row=20"), S("sap.cell", "element=" + Grid, "action=button", "row=2", "column=0"), S("sap.status").To("SapMessage", "Knopf"),
            S("sap.toolbar", "element=" + Grid, "button=auffrischen"), S("sap.status").To("SapMessage", "Frisch"), S("sap.toolbar", "element=" + Grid, "button=Exportieren", "item=Tabellenkalkulation..."), S("sap.status").To("SapMessage", "Export"),
            S("sap.toolbar", "element=" + Grid, "button=&MB_EXPORT", "item=&XXL"),
            S("sap.cell", "element=" + Grid, "by=text", "findColumn=Verkaufsbeleg", "findText=4717", "column=Verkaufsbeleg"), S("sap.get", "element=wnd[0]/usr/ctxtVBAK-VBELN"));
        Assert.Equal(("99", true, "Knopf in Zeile 2", "Liste aufgefrischt", "Exportiert", "4717"), (lab["SapCell"], lab.Vars["Eil"], lab["Knopf"], lab["Frisch"], lab["Export"], lab["SapValue"]));
        await lab.Ok(S("sap.attach"), Start("ZGRID"));
        Assert.Contains("Vorhanden: Verkaufsbeleg", await lab.Fails(S("sap.attach"), S("sap.cell", "element=" + Grid, "column=Nix")));
        Assert.Contains("25 Zeilen", await lab.Fails(S("sap.attach"), S("sap.cell", "element=" + Grid, "row=25", "column=0")));
        Assert.Contains("Keine Zeile", await lab.Fails(S("sap.attach"), S("sap.cell", "element=" + Grid, "by=text", "findColumn=0", "findText=x", "column=0")));
        Assert.Contains("Vorhanden: Layout auswählen", await lab.Fails(S("sap.attach"), S("sap.toolbar", "element=" + Grid, "button=Nix")));
    }

    [Fact]
    public async Task A_table_control_is_scrolled_through_and_can_be_filled_anywhere()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(), Start("ZTAB"), S("sap.cell", "element=" + Tab, "action=set", "by=text", "findColumn=Position", "findText=110", "column=Menge", "value=77"), S("sap.cell", "element=" + Tab, "action=set", "row=0", "column=Menge", "value=5"), S("sap.cell", "element=" + Tab, "action=row", "row=9"),
            S("sap.table", "element=" + Tab), S("sap.cell", "element=" + Tab, "action=get", "row=11", "column=Material"), S("sap.key", "key=11"), S("sap.status"));
        var t = (Table)lab.Vars["SapTable"]!;
        Assert.Equal(12, t.Rows.Count); Assert.Equal(["10", "MAT-1", "5", false], t.Rows[0]); Assert.Equal(["110", "MAT-11", "77", false], t.Rows[10]); Assert.Equal(["120", "MAT-12", "12", true], t.Rows[11]);
        Assert.Equal(("MAT-12", "Mengen: 5 2 3 4 5 6 7 8 9 10 77 12 markiert: 9"), (lab["SapCell"], lab["SapMessage"]));
        Assert.Contains("nicht ändern", await lab.Fails(S("sap.attach"), S("sap.cell", "element=" + Tab, "action=set", "row=0", "column=Position", "value=5")));
    }

    [Fact]
    public async Task Opens_entries_of_the_menu_tree_and_the_menu_bar()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(), S("sap.table", "element=" + Menu), S("sap.tree", "element=" + Menu, "path=Logistik > Vertrieb > Auftragsliste"), S("sap.wait", "state=transaction", "text=zgrid"),
            S("sap.menu", "path=System > Status"), S("sap.if", "state=popup").With(S("var.set", "name=Offen", "value=ja")), S("sap.press", "element=wnd[1]/tbar[0]/btn[0]"), S("sap.wait", "state=noPopup", "timeout=5"));
        Assert.Equal(("ja", "Aufträge"), (lab["Offen"], Val.ToText(((Table)lab.Vars["SapTable"]!).Rows[1][1])));
        Assert.Contains("Vorhanden: Status", await lab.Fails(S("sap.attach"), S("sap.menu", "path=System > Nix")));
    }

    [Fact]
    public async Task An_error_message_of_sap_stops_the_step_unless_switched_off()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        var order = S("sap.fill", "element=wnd[0]/usr/ctxtVBAK-VBELN", "text=999");
        Assert.Equal("SAP meldet: Auftrag 999 ist nicht vorhanden", await lab.Fails(Login(), Start("ZFORM"), order, S("sap.key")));
        // The old message still stands there. Filling a field does not ask the server, so it is not the fault of this step.
        await lab.Ok(S("sap.attach"), S("sap.fill", "element=wnd[0]/usr/txtVBAK-BNAME", "text=x"), S("sap.key", "check=false"), S("sap.if", "state=error").With(S("sap.status")), S("sap.fill", "element=wnd[0]/usr/ctxtVBAK-VBELN", "text=998"), S("sap.key"), S("sap.status").To("SapMessageType", "Art"));
        Assert.Equal(("Auftrag 998 ist gesperrt", "W"), (lab["SapMessage"], lab["Art"]));
        Assert.Contains("existiert nicht", await lab.Fails(S("sap.attach"), Start("ZNIX")));
        Assert.Contains("nicht belegt", await lab.Fails(S("sap.attach"), S("sap.key", "key=other", "number=70")));
        Assert.Contains("txtNIX", await lab.Fails(S("sap.attach"), S("sap.fill", "element=wnd[0]/usr/txtNIX", "text=1")));
        Assert.Contains("nicht ändern", await lab.Fails(S("sap.attach"), S("sap.fill", "element=wnd[0]/usr/txtFEST", "text=1")));
        Assert.Contains("gibt es in diesem Flow nicht", await lab.Fails(S("sap.attach"), S("sap.fill", "element=Kunde", "text=1")));
    }

    [Fact]
    public async Task Finds_a_field_although_the_number_in_its_path_changed()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(), Start("ZFORM"), Start("ZFORM"), S("sap.fill", "element=wnd[0]/usr/subSUB0:SAPLFAKE:0013/txtEXTRA", "text=da"), S("sap.get", "element=wnd[0]/usr/sub*/txtEXTRA"));
        Assert.Equal("da", lab["SapValue"]);
    }

    [Fact]
    public async Task Waits_for_a_busy_sap_gives_up_in_time_and_can_be_stopped()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(), Start("ZSLOW"), S("sap.key", "key=8"), S("sap.status"));
        Assert.Equal("Lauf beendet", lab["SapMessage"]);
        Assert.Contains("nach 1 Sekunden nicht geantwortet", await lab.Fails(S("sap.attach"), S("sap.key", "key=8", "timeout=1")));
        using var stop = new CancellationTokenSource(1500);
        var t = Stopwatch.StartNew();
        var res = await lab.Try(F(S("sap.attach"), S("sap.wait", "state=popup", "timeout=0")), ct: stop.Token);
        Assert.True(res.Cancelled); Assert.InRange(t.ElapsedMilliseconds, 0, 6000);
    }

    [Fact]
    public async Task Several_sessions_are_kept_apart()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(), Start("ZFORM"), S("sap.newSession"), S("sap.start", "sap=%NewSAP%", "transaction=ZGRID"), S("sap.attach", "transaction=ZFORM").To("SAP", "A"), S("sap.close", "sap=%NewSAP%"), S("var.set", "name=T", "value=%A.Transaction% %A.Session% %NewSAP.Exists%"));
        Assert.Equal("ZFORM 1 " + Val.ToText(false), lab["T"]);
        Assert.Contains("nicht mehr offen", await lab.Fails(S("sap.attach"), S("sap.close"), S("sap.key")));
    }

    [Fact]
    public async Task Sign_in_says_what_went_wrong()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        Assert.Contains("nicht gefunden", await lab.Fails(Login("Nix")));
        Assert.Contains("user_scripting", await lab.Fails(Login("Gesperrt [TEST]")));
        var wrong = await lab.Fails(Login(more: "client=999"));
        Assert.Contains("nicht korrekt", wrong);
        Assert.Contains("schon angemeldet", await lab.Fails(Login("Doppelt [TEST]")));
        await lab.Ok(Login("Doppelt [TEST]", "again=keep"), S("sap.close"), S("sap.login", "system=SSO [TEST]"), S("var.set", "name=U", "value=%SAP.User%"));
        Assert.Equal("SSOUSER", lab["U"]);
        Assert.Contains("Zugangsdaten anlegen", await lab.Fails(S("sap.login", "system=Fake [TEST]")));
        Assert.DoesNotContain(lab.Events, e => (e.Text + Val.ToText(e.Value)).Contains("geheim"));
    }

    [Fact]
    public async Task Says_why_sap_cannot_be_used()
    {
        using var lab = new Lab();
        Sap.Forget(); Sap.RotName = "SAPGUI-none";
        Assert.Contains("SAP", await lab.Fails(S("sap.attach")));
        using (new FakeSapRun("--disabled")) Assert.Contains("auf diesem PC ausgeschaltet", await lab.Fails(S("sap.attach")));
        using (new FakeSapRun("--ask")) Assert.Contains("Rückfrage", await lab.Fails(S("sap.attach", "timeout=1")));
        using (new FakeSapRun("--readonly"))
        {
            // Here the sign-in itself is a change already, so only single sign-on gets in.
            await lab.Ok(S("sap.login", "system=SSO [TEST]"), S("sap.table", "element=" + Menu));
            Assert.Contains("nur zum Lesen", await lab.Fails(S("sap.attach"), S("sap.key")));
        }
    }

    [Fact]
    public async Task Sap_ending_in_the_middle_is_a_plain_error()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login(), Start("ZSLOW"));
        var run = lab.Try(S("sap.attach"), S("sap.key", "key=8"));
        await Task.Delay(700); sap.Kill();
        var r = await run;
        Assert.Equal("Die SAP-Sitzung ist nicht mehr offen.", r.Error);
    }

    [Fact]
    public async Task The_exact_system_goes_before_an_entry_that_only_mentions_it()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        // The copy was opened last and is the active one.
        await lab.Ok(Login("PRD Produktion"), Login("QAS (Kopie PRD)"));
        foreach (var (asked, got) in new[] { ("PRD", "PRD"), ("qas", "QAS"), ("PRD Produktion", "PRD"), ("Kopie", "QAS"), ("", "QAS") })
        {
            await lab.Ok(S("sap.attach", "system=" + asked), S("var.set", "name=T", "value=%SAP.System%"));
            Assert.Equal(got, lab["T"]);
        }
        var many = await lab.Fails(S("sap.attach", "system=P"));
        Assert.Contains("mehreren", many); Assert.Contains("PRD 100 (PRD Produktion)", many); Assert.Contains("QAS 100 (QAS (Kopie PRD))", many);
        // Not open there: the copy must not step in.
        Assert.Contains("Keine offene", await lab.Fails(S("sap.attach"), Start("ZFORM"), S("sap.attach", "system=PRD", "transaction=ZFORM")));
        // The same system twice, but with other data in it.
        await lab.Ok(Login("PRD Produktion", "client=200"));
        Assert.Contains("PRD 200 (PRD Produktion)", await lab.Fails(S("sap.attach", "system=PRD")));
    }

    [Fact]
    public async Task Transactions_of_a_namespace_keep_their_name()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        await lab.Ok(Login());
        foreach (var (typed, code) in new[] { ("/OPT/VIM_WP", "/OPT/VIM_WP"), ("/nfm/monitor", "/NFM/MONITOR"), ("/n/OPT/VIM_WP", "/OPT/VIM_WP"), ("/SAPAPO/X", "/SAPAPO/X") }) Assert.Equal($"SAP meldet: Transaktion {code} existiert nicht", await lab.Fails(S("sap.attach"), Start(typed)));
        await lab.Ok(S("sap.attach"), Start("/n zform"), S("sap.wait", "state=transaction", "text=ZFORM", "timeout=5"));
    }

    [Fact]
    public async Task A_transaction_with_o_opens_beside_the_current_one()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        const string name = "element=wnd[0]/usr/txtVBAK-BNAME";
        await lab.Ok(Login(), Start("ZFORM"), S("sap.fill", name, "text=nicht gesichert"), Start("/oZGRID"), S("sap.get", name), S("sap.attach", "transaction=ZGRID").To("SAP", "Neu"), S("var.set", "name=T", "value=%SAP.Transaction% %SAP.Session% %Neu.Transaction% %Neu.Session%"));
        Assert.Equal(("nicht gesichert", "ZFORM 1 ZGRID 2"), (lab["SapValue"], lab["T"]));
        Assert.Contains(lab.Events, e => e.Text?.Contains("neuen Sitzung") == true);
        Assert.Equal("SAP meldet: Transaktion ZNIX existiert nicht", await lab.Fails(S("sap.attach", "transaction=ZFORM"), Start("/oznix")));
        await lab.Ok(S("sap.attach", "transaction=ZFORM"), Start("/o ZTAB"), S("sap.get", name));
        Assert.Contains("Höchstzahl", await lab.Fails(S("sap.attach", "transaction=ZFORM"), Start("/oZTAB")));
    }

    [Fact]
    public async Task An_empty_text_only_chooses_an_empty_entry()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        const string list = "element=wnd[0]/usr/cmbVBAK-AUART", reason = "element=wnd[0]/usr/cmbGRUND";
        await lab.Ok(Login(), Start("ZFORM"), S("sap.fill", list, "text=RE"));
        Assert.Contains("keinen leeren Eintrag", await lab.Fails(S("sap.attach"), S("sap.fill", list, "text=")));
        await lab.Ok(S("sap.attach"), S("sap.get", list), S("sap.fill", reason, "text=Defekt"), S("sap.fill", reason, "text= "), S("sap.get", reason).To("SapValue", "Grund"));
        Assert.Equal(("Retoure", ""), (lab["SapValue"], lab["Grund"]));
    }

    [Fact]
    public async Task A_part_of_a_text_must_fit_one_entry_only()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        const string list = "element=wnd[0]/usr/cmbVBAK-AUART";
        await lab.Ok(Login(), Start("ZFORM"), S("sap.select", list, "value=retou"));
        var many = await lab.Fails(S("sap.attach"), S("sap.select", list, "value=r"));
        Assert.Contains("mehreren", many); Assert.Contains("Terminauftrag, Retoure", many);
        await lab.Ok(S("sap.attach"), S("sap.get", list), S("sap.select", list, "value=ta"), S("sap.get", list).To("SapValue", "Danach"));
        Assert.Equal(("Retoure", "Terminauftrag"), (lab["SapValue"], lab["Danach"]));
    }

    [Fact]
    public async Task A_failed_sign_in_leaves_no_window_behind()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        foreach (var s in new[] { Login(more: "client=999"), S("sap.login", "system=Fake [TEST]"), Login("Doppelt [TEST]"), Login("Gesperrt [TEST]") }) { await lab.Fails(s); Assert.Empty(Sap.Connections(Sap.Engine()!)); }
        await lab.Ok(Login()); await lab.Fails(Login(more: "client=999"));
        Assert.Single(Sap.Connections(Sap.Engine()!));
    }

    [Fact]
    public async Task Wrong_entries_are_explained_in_plain_words()
    {
        using var sap = new FakeSapRun(); using var lab = new Lab();
        const string tree = "element=wnd[0]/usr/cntlTREE/shellcont/shell", bar = "element=wnd[0]/usr/cntlTB/shellcont/shell";
        await lab.Ok(Login(), Start("ZCOL"), S("sap.status", "timeout=5000000"));
        foreach (var s in new[] { S("sap.tree", tree, "by=key", "path=99"), S("sap.tree", tree, "path=Wurzel", "action=link", "column=XX"), S("sap.toolbar", bar, "button=MORE", "item=Nix") }) Assert.Contains("gibt es in diesem SAP-Feld nicht", await lab.Fails(S("sap.attach"), s));
        foreach (var s in new[] { S("sap.status", "sap=abc"), S("sap.if", "sap=abc", "state=popup"), S("sap.wait", "sap=abc", "state=popup") }) Assert.Contains("%SAP%", await lab.Fails(s));
    }
}
