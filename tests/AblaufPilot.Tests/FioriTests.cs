using System.Net;
using System.Text;
using AblaufPilot.App;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Fiori actions and recording on a rebuilt launchpad. It follows the markup of OpenUI5 and needs no internet.</summary>
public sealed class FioriTests : IDisposable
{
    readonly Lab _l = new();
    readonly HttpListener _s = new();
    readonly string _u;
    readonly List<string> _signIns = [];
    public void Dispose() { _s.Close(); _l.Dispose(); }

    public FioriTests()
    {
        SapWebActions.Patience = 2;
        for (var i = 0; ; i++) { _u = $"http://localhost:{20000 + Random.Shared.Next(20000)}"; _s.Prefixes.Clear(); _s.Prefixes.Add(_u + "/"); try { _s.Start(); break; } catch (HttpListenerException) when (i < 5) { } }
        _ = Task.Run(async () =>
        {
            try { while (true) { var c = await _s.GetContextAsync(); _ = Task.Run(async () => { try { await Answer(c); c.Response.Close(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { } }); } }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
        });
    }
    async Task Answer(HttpListenerContext c)
    {
        var path = c.Request.Url!.AbsolutePath; var html = "";
        if (path == "/login" && c.Request.HttpMethod == "POST")
        {
            var body = await new StreamReader(c.Request.InputStream).ReadToEndAsync(); lock (_signIns) _signIns.Add(body);
            if (body == "u=user&p=geheim") { c.Response.Redirect("/flp"); return; }
            html = Login + "<div role=alert>Name oder Kennwort ist falsch</div>";
        }
        else if (path == "/slow") { await Task.Delay(700); html = "ok"; }
        else html = path switch { "/login" => Login, "/wrong" => Login.Replace("name=u", "name=x"), "/flp" => Base + Shell, "/app" => Base + "<script>open_app()</script>", "/frame" => Base + "<div id=shell-header><button>Sichern</button></div><iframe src=/app style='width:900px;height:900px'></iframe>", _ => "" };
        c.Response.ContentType = "text/html; charset=utf-8"; await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8>" + html));
    }
    const string Login = "<form method=post action=/login><input name=u id=USERNAME_FIELD-inner><input name=p type=password><button>Anmelden</button></form>";
    const string Shell = "<div id=shell-header><button>Suchen</button></div><div data-sap-ui=t1 id=t1 class=sapMGT role=button tabindex=0 onclick=\"location.hash='Order-create'\"><span class=sapMGTHdrTxt>Bestellung anlegen</span><br>Einkauf</div><script>addEventListener('hashchange', () => { if (location.hash.startsWith('#Order-create')) { t1.remove(); setTimeout(open_app, 300); } });</script>";
    const string Base = """
        <style>.sapMSlt{width:200px;height:24px}.sapUiInvisibleText{position:absolute;left:-9999px}</style>
        <script>
        const controls = {}; window.sap = { ushell: {}, ui: { require: () => undefined, getCore: () => ({ byId: i => controls[i] }) } };
        const el = (html, to = document.body) => { const t = document.createElement('template'); t.innerHTML = html.trim(); const e = t.content.firstChild; to.append(e); return e; };
        function toast(s) { const e = el('<div class="sapMMessageToast">' + s + '</div>'); setTimeout(() => e.remove(), 3000); }
        function bad(i) { const on = !/^\d*$/.test(i.value); i.setAttribute('aria-invalid', on); i.setAttribute('aria-errormessage', 'msg'); }
        function choose(id, multi) {
          const list = el('<div class="sapMPopover" role="dialog" style="z-index:9"><ul role="listbox">' + ['Deutschland|DE', 'Österreich|AT', 'Schweiz|CH'].map(x => x.split('|')).map(x => '<li role="option" aria-selected="false">' + (multi ? '<div class="sapMLIBSelectM">[ ]</div>' : '') + '<span class="sapMSelectListFirstCell">' + x[0] + '</span> <span>' + x[1] + '</span></li>').join('') + '</ul></div>');
          list.onclick = ev => { const li = ev.target.closest('li'); if (!li) return; const n = li.querySelector('.sapMSelectListFirstCell').textContent;
            if (multi) { li.setAttribute('aria-selected', li.getAttribute('aria-selected') !== 'true'); window.picked = [...list.querySelectorAll('[aria-selected=true] .sapMSelectListFirstCell')].map(x => x.textContent).join(); } else { document.querySelector('#' + id + ' .sapMSltLabel').textContent = n; list.remove(); } };
          addEventListener('keydown', ev => { if (ev.key === 'Escape') list.remove(); }, { once: true });
        }
        async function open_app() {
          const busy = el('<div class="sapUiLocalBusyIndicator">…</div>'); await fetch('/slow'); busy.remove();
          el(`<div data-sap-ui="__xmlview0" id="__xmlview0">
            <label for="__input3-inner" class="sapMLabel">Lieferant:</label><div class="sapMInputBase" data-sap-ui="__input3" id="__input3"><input id="__input3-inner"></div>
            <label for="__xmlview0--menge-inner" class="sapMLabel">Menge<span>*</span></label><div class="sapMInputBase"><input id="__xmlview0--menge-inner" onchange="bad(this)"></div><span id=msg style="display:none">Nur Ziffern eingeben</span>
            <label for="land" class="sapMLabel">Land</label><div id="land" class="sapMSlt" role="combobox" tabindex="0" onclick="choose('land')"><span class="sapMSltLabel"></span></div>
            <label for="mehr-inner" class="sapMLabel">Länder</label><div class="sapMInputBase sapMComboBoxBase"><input id="mehr-inner" role="combobox"><div class="sapMInputBaseIconContainer"><span role="button" aria-label="Auswahl" onclick="choose('mehr', true)">v</span></div></div>
            <div role="checkbox" id="eilig" aria-checked="false" tabindex="0" onclick="this.setAttribute('aria-checked', this.getAttribute('aria-checked') !== 'true')">Eilig</div>
            <div class="sapUiFormElementLbl"><span class="sapMLabel">Status</span></div><div><span>In Arbeit</span><span class="sapUiInvisibleText">Objektstatus</span></div>
            <button id="__button7" onclick="toast('Bestellung 4500000017 angelegt')">Sichern</button>
            <div class="sapMList" id="tab" data-sap-ui="tab"><table class="sapMListTbl"><thead><tr><th class="sapMListTblSelCol"></th><th class="sapMListTblCell">Material</th><th class="sapMListTblCell">Preis</th><th class="sapMListTblCell"></th></tr></thead><tbody></tbody></table><div class="sapMGrowingList"><div class="sapMLIB" role="button" id="tab-trigger" onclick="grow()"><div class="sapMGrowingListTrigger">Weitere</div></div></div></div>
            <div class="sapUiTable" id="grid" data-sap-ui="grid" style="height:150px"></div></div>`);
          grow(); grid();
        }
        let n = 0; function grow() { setTimeout(() => { for (let i = 0; i < 5 && n < 12; i++) { n++; el('<table><tbody><tr class="sapMLIB"><td class="sapMListTblSelCol"><div class="sapMLIBSelectM" onclick="this.closest(\'tr\').setAttribute(\'aria-selected\', true); document.title = \'mark ' + n + '\'">o</div></td><td class="sapMListTblCell">M-' + n + '</td><td class="sapMListTblCell">' + n + ',50 <span class="sapUiInvisibleText">Hervorgehoben</span></td><td class="sapMListTblCell"><button onclick="document.title = \'edit ' + n + '\'">Ändern</button></td></tr></tbody></table>').querySelectorAll('tr').forEach(r => document.querySelector('#tab tbody').append(r)); } document.querySelectorAll('body > table').forEach(x => x.remove()); if (n >= 12) document.getElementById('tab-trigger').style.display = 'none'; }, 250); }
        // A table that holds only the rows one can see, and fills them a little later.
        function grid() {
          let first = 0, loaded = 0; const box = document.getElementById('grid'), page = 4, total = 30;
          const text = s => ({ getDomRef: () => s, getText: () => s });
          const draw = () => { box.innerHTML = Array.from({ length: page }, (_, i) => '<div class="row" id="r' + i + '"><span id="grid-rowsel' + i + '" onclick="document.title = \'grid ' + (first + i) + '\'">#</span> <span>Pos ' + (first + i) + '</span> <span>' + (first + i) * 2 + '</span></div>').join(''); };
          draw();
          controls.grid = { getId: () => 'grid', getColumns: () => ['Position', 'Wert'].map(h => ({ getVisible: () => true, getLabel: () => ({ getText: () => h }) })), getBinding: () => ({ getLength: () => total }), getBindingInfo: () => ({}), getFirstVisibleRow: () => first,
            setFirstVisibleRow: f => { f = Math.min(f, total - page); if (f === first) return; first = f; loaded = -1; setTimeout(() => { loaded = f; draw(); }, 120); },
            getRows: () => Array.from({ length: page }, (_, i) => ({ getIndex: () => first + i, getBindingContext: () => loaded === first ? {} : null, getDomRef: () => document.getElementById('r' + i), getCells: () => [1, 2].map(k => ({ getDomRef: () => document.getElementById('r' + i).children[k] })) })) };
        }
        </script><body>
        """;
    Step In(string path, params string[] p) => S("fiori.login", ["url=" + _u + path, "headless=true", "timeout=20", .. p]);
    Step Js(string code) => S("browser.js", "code=() => " + code);
    Table T => (Table)_l.Vars["FioriTable"]!;

    [Fact] public async Task From_sign_in_to_the_saved_order()
    {
        await _l.Ok(In("/login", "credential=SAP"), S("fiori.app", "app=Bestellung anlegen"), S("fiori.fill", "element=Lieferant", "text=Muster AG"), S("fiori.fill", "element=Menge", "text=12"), S("fiori.select", "element=Land", "option=Österreich"), S("fiori.select", "element=Länder", "option=%['DE', 'Schweiz']%"),
            S("fiori.check", "element=Eilig"), S("fiori.check", "element=Eilig"), S("fiori.press", "element=Sichern"), S("fiori.message"), S("fiori.get", "element=Status"), S("fiori.get", "element=Land").To("FioriValue", "Land"),
            Js("[document.getElementById('__input3-inner').value, eilig.getAttribute('aria-checked'), picked].join('|')"));
        Assert.Equal("Bestellung 4500000017 angelegt", _l["MessageText"]); Assert.Equal("S", _l["MessageType"]);
        Assert.Equal("In Arbeit", _l["FioriValue"]); Assert.Equal("Österreich", _l["Land"]); Assert.Equal("Muster AG|true|Deutschland,Schweiz", _l["Result"]);
    }
    [Fact] public async Task A_wrong_password_is_tried_only_once()
    {
        var e = await _l.Fails(In("/wrong", "credential=SAP"));
        Assert.Contains("nicht angenommen. Name oder Kennwort ist falsch", e); Assert.DoesNotContain("geheim", e); Assert.Single(_signIns);
        Assert.Contains("Zugangsdaten", await _l.Fails(In("/login")));
    }
    [Fact] public async Task An_app_opens_by_its_target_and_wrong_names_say_what_there_is()
    {
        await _l.Ok(In("/flp"), S("fiori.app", "app=Order-create?Supplier=1"), S("fiori.wait", "text=In Arbeit"));
        Assert.Contains("„Gibts nicht“ ist auf dieser Seite", await _l.Fails(In("/flp"), S("fiori.app", "app=Gibts nicht", "timeout=2")));
        Assert.Contains("Vorhanden: Lieferant, Menge", await _l.Fails(In("/app"), S("fiori.fill", "element=Farbe", "text=x")));
        Assert.Contains("12-mal", (await _l.Fails(In("/app"), S("fiori.table", "element=#tab"), S("fiori.press", "element=Ändern", "timeout=3"))));
        Assert.Contains("Vorhanden: Deutschland DE", await _l.Fails(In("/app"), S("fiori.select", "element=Land", "option=Japan", "timeout=3")));
        Assert.Contains("Nur Ziffern eingeben", await _l.Fails(In("/app"), S("fiori.fill", "element=Menge", "text=viel")));
        await _l.Ok(In("/app"), S("fiori.fill", "element=Menge", "text=viel", "check=false"));
    }
    [Fact] public async Task Tables_are_read_to_the_end()
    {
        await _l.Ok(In("/app"), S("fiori.table", "element=#tab"));
        Assert.Equal(["Material", "Preis", "Column3"], T.Columns); Assert.Equal(12, T.Rows.Count); Assert.Equal("12,50", Val.ToText(T.Rows[11][1]));
        await _l.Ok(In("/app"), S("fiori.table", "element=#grid"), Js("controls.grid.getFirstVisibleRow()"));
        Assert.Equal(["Position", "Wert"], T.Columns); Assert.Equal(Enumerable.Range(0, 30).Select(i => "Pos " + i), T.Rows.Select(r => Val.ToText(r[0]))); Assert.Equal("58", Val.ToText(T.Rows[29][1])); Assert.Equal("0", _l["Result"]);
        await _l.Ok(In("/app"), S("fiori.table", "element=#grid", "max=7")); Assert.Equal(7, T.Rows.Count);
        Assert.Contains("2 Tabellen", await _l.Fails(In("/app"), S("fiori.table")));
    }
    [Fact] public async Task A_row_is_found_wherever_it_is()
    {
        await _l.Ok(In("/app"), S("fiori.row", "element=#tab", "value=M-11", "column=Material", "action=press", "button=Ändern"), Js("document.title")); Assert.Equal("edit 11", _l["Result"]);
        await _l.Ok(In("/app"), S("fiori.row", "element=#tab", "value=M-1", "action=mark"), Js("document.title")); Assert.Equal("mark 1", _l["Result"]);
        await _l.Ok(In("/app"), S("fiori.row", "element=#grid", "value=Pos 23", "action=mark"), Js("document.title")); Assert.Equal("grid 23", _l["Result"]);
        Assert.Contains("Vorhanden: Position, Wert", await _l.Fails(In("/app"), S("fiori.row", "element=#grid", "value=x", "column=Ort")));
        Assert.Contains("Keine Zeile", await _l.Fails(In("/app"), S("fiori.row", "element=#tab", "value=M-99")));
    }
    [Fact] public async Task Apps_inside_the_launchpad_come_before_its_bar()
    {
        await _l.Ok(In("/frame"), S("fiori.press", "element=Sichern"), S("fiori.message"), S("fiori.fill", "element=Lieferant", "text=a"), S("fiori.get", "element=Lieferant"));
        Assert.Equal("Bestellung 4500000017 angelegt", _l["MessageText"]); Assert.Equal("a", _l["FioriValue"]);
    }
    [Fact] public void Client_and_language_go_before_the_target() => Assert.Equal("https://x/flp?a=1&sap-client=100&sap-language=DE#Shell-home", SapWebActions.Address("https://x/flp?a=1#Shell-home", "100", "DE"));

    [Fact] public async Task What_was_recorded_runs_again()
    {
        Recording r;
        await using (var b = await BrowserRef.Launch("edge", _u + "/app", true, false, default))
        {
            var t = new Take([]); await Recorder.Listen(b.Page.Context, "record", Recorder.Writer(t)); var p = b.Page;
            await p.ClickAsync("#__input3-inner"); await p.Keyboard.TypeAsync("Muster"); await p.Keyboard.PressAsync("Enter");
            await p.FillAsync("[id='__xmlview0--menge-inner']", ""); await p.ClickAsync("[id='__xmlview0--menge-inner']"); await p.Keyboard.TypeAsync("7");
            await p.ClickAsync("#land"); await p.ClickAsync("li:has-text('Schweiz')"); await p.ClickAsync("#eilig"); await p.ClickAsync("text=Sichern");
            for (var i = 0; i < 20 && t.Done().Steps.Count < 6; i++) await Task.Delay(200);
            await Task.Delay(400); r = t.Done();
        }
        Assert.Equal(["fiori.fill Muster enter", "fiori.fill 7 ", "fiori.select Schweiz ", "fiori.check on ", "fiori.press  "], r.Steps.Select(s => s.Action + " " + (s.Params.GetValueOrDefault("text") ?? s.Params.GetValueOrDefault("option") ?? s.Params.GetValueOrDefault("state")) + " " + s.Params.GetValueOrDefault("then")));
        Assert.Equal("Lieferant", r.Steps[0].Params["element"].TrimEnd(':')); Assert.DoesNotContain(r.Elements, e => e.Selector.Contains("__input") || e.Selector.Contains("__button") || e.Selector.Contains("__xmlview"));
        _l.Elements.AddRange(r.Elements);
        await _l.Ok([In("/app"), .. r.Steps, S("fiori.message"), Js("[document.getElementById('__input3-inner').value, document.getElementById('__xmlview0--menge-inner').value, land.innerText.trim(), eilig.getAttribute('aria-checked')].join('|')")]);
        Assert.Equal("Muster|7|Schweiz|true", _l["Result"]); Assert.StartsWith("Bestellung", _l["MessageText"]);
    }
    [Fact] public async Task Signing_in_is_left_to_the_first_step()
    {
        await using var b = await BrowserRef.Launch("edge", _u + "/login", true, false, default);
        var t = new Take([]); t.Add("fiori.login", "url", _u + "/login"); await Recorder.Listen(b.Page.Context, "record", Recorder.Writer(t)); var p = b.Page;
        await p.ClickAsync("[name=u]"); await p.Keyboard.TypeAsync("user"); await p.ClickAsync("[name=p]"); await p.Keyboard.TypeAsync("geheim"); await p.ClickAsync("button"); await p.WaitForURLAsync("**/flp"); await p.ClickAsync("#t1");
        for (var i = 0; i < 20 && t.Done().Steps.Count < 3; i++) await Task.Delay(200);
        var s = t.Done().Steps; Assert.Equal(["fiori.login", "flow.comment", "fiori.press"], s.Select(x => x.Action)); Assert.DoesNotContain("geheim", Val.ToJson(s.SelectMany(x => x.Params.Values).Cast<object?>().ToList()));
    }
}
