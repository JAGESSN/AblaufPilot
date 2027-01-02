using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static AblaufPilot.Actions.BrowserActions;

namespace AblaufPilot.Actions;

/// <summary>SAP Fiori and other UI5 pages in the browser. Fields and buttons are found by what a person reads, or by a picked web element.</summary>
static class SapWebActions
{
    /// <summary>What the pages are still loading. UI5 shows nothing for short requests, so they are counted.</summary>
    sealed class Net
    {
        static readonly ConditionalWeakTable<IPage, Net> All = [];
        readonly Dictionary<IRequest, long> _open = [];
        public static Net Of(IPage p) => All.GetValue(p, p =>
        {
            var n = new Net();
            p.Request += (_, r) => { if (r.ResourceType is "xhr" or "fetch" or "document" or "script") lock (n._open) n._open[r] = Environment.TickCount64; };
            p.RequestFinished += (_, r) => { lock (n._open) n._open.Remove(r); };
            p.RequestFailed += (_, r) => { lock (n._open) n._open.Remove(r); };
            return n;
        });
        /// <summary>Requests that stay open for long wait for news from the server and do not count.</summary>
        public bool Busy { get { lock (_open) return _open.Values.Any(t => Environment.TickCount64 - t < Live); } }
        /// <summary>True while a request is open that began after this moment, however long it takes.</summary>
        public bool Since(long start) { lock (_open) return _open.Values.Any(t => t >= start); }
    }

    /// <summary>How long a quiet page may go without the wanted field, in seconds.</summary>
    internal static double Patience = 8;
    /// <summary>After this time in ms an open request counts as waiting for news.</summary>
    internal static int Live = 20000;
    static ActionDef El(this ActionDef a, string de = "Beschriftung oder Web-Element", string en = "Label or web element", bool req = true) => a.P("element", "element", de, en, req);
    static ActionDef Wait(this ActionDef a, int secs = 60) => a.Num("timeout", "Höchstens warten (s)", "Wait at most (s)", secs.ToString());

    /// <summary>Counts the rows that name the columns. A further row belongs to them when the one above leaves cells open or is a title. Other rows of th cells are data, like group rows.</summary>
    internal const string Heads = """
        const heads = t => {
          const all = r => r?.cells.length > 0 && [...r.cells].every(x => x.tagName === 'TH'); let k = 0;
          while (all(t.tHead?.rows[k])) k++;
          const own = k > 0; if (!own && all(t.rows[0])) k = 1;
          for (; k && all(t.rows[k]); k++) {
            const last = t.rows[k - 1].cells, next = t.rows[k].cells.length, down = [...t.rows].slice(0, k).some((r, y) => [...r.cells].some(c => y + c.rowSpan > k));
            if (!(down || next > 1 && (last.length === 1 || !own && [...last].some(c => c.colSpan > 1)))) break;
          }
          return k;
        };

        """;

    /// <summary>Everything the actions need to know inside a page.</summary>
    const string Js = """
        const SHY = String.fromCharCode(173);
        const flat = s => (s ?? '').split(SHY).join('').replace(/\s+/g, ' ').trim();
        const norm = s => flat(s).replace(/[\s:*]+$/, '').toLowerCase();
        const vis = e => !!e && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden';
        const byId = s => (s ?? '').split(/\s+/).filter(Boolean).map(i => document.getElementById(i)).filter(Boolean);
        const ctl = e => { const U = window.sap?.ui; if (!U) return; try { const E = U.require?.('sap/ui/core/Element'); if (E?.closestTo) return E.closestTo(e); } catch { } const d = e.closest('[data-sap-ui]'); try { return d && U.getCore?.().byId(d.getAttribute('data-sap-ui') || d.id); } catch { } };
        const INPUT = 'input:not([type=hidden]), textarea, select, [contenteditable=true], [role=combobox], [role=checkbox], [role=switch], [role=radio], [role=spinbutton], .sapMSlt';
        const PRESS = 'button, a, [role=button], [role=link], [role=tab], [role=menuitem], [role=option], [role=radio], [role=checkbox], input[type=button], input[type=submit], .sapMLIB, .sapMGT, .sapUshellTile, .sapMITBItem';
        const TABLE = '.sapUiTable, .sapMList, table';
        const names = e => {
          const r = [...(e.labels ?? [])].map(l => l.innerText);
          r.push(...byId(e.getAttribute('aria-labelledby')).map(x => x.textContent), e.getAttribute('aria-label'), e.getAttribute('placeholder'), e.getAttribute('title'));
          if (!e.matches('input, textarea, select')) { r.push(e.innerText, ...[...e.querySelectorAll('.sapMGTHdrTxt, .sapMSLITitle, .sapMSLITitleOnly, .sapMBtnContent, .sapMITBText, [role=heading]')].map(x => x.innerText)); } else if (e.type === 'button' || e.type === 'submit') r.push(e.value);
          return r.map(norm).filter(Boolean);
        };
        const labelled = (root, q) => {
          const r = [];
          for (const l of root.querySelectorAll('label, .sapMLabel, .sapUiFormLabel, .sapUiFormElementLbl')) {
            if (!vis(l) || norm(l.innerText) !== q) continue;
            let t = l.htmlFor && document.getElementById(l.htmlFor);
            if (!t) { const c = ctl(l); const id = c?.getLabelForRendering?.() || c?.getLabelFor?.(); t = id && document.getElementById(id); }
            if (!t) { const box = l.closest('.sapUiFormElementLbl, dt, td, th') ?? l; t = box.nextElementSibling; }
            if (t) r.push(t.matches(INPUT) ? t : t.querySelector(INPUT) ?? t);
          }
          return r;
        };
        const field = e => e.matches(INPUT) ? e : e.querySelector(INPUT) ?? e;
        // Returns the fitting elements. An open dialog comes first, the bar of the launchpad last.
        const find = (q, want) => {
          q = norm(q);
          const open = [...document.querySelectorAll('.sapMDialog, .sapMPopover, [role=dialog], [role=alertdialog]')].filter(vis).sort((a, b) => (+getComputedStyle(b).zIndex || 0) - (+getComputedStyle(a).zIndex || 0));
          for (const root of [...open, document]) {
            const all = [...root.querySelectorAll(want === 'press' ? PRESS : INPUT)].filter(vis);
            let hit = want === 'press' ? [] : labelled(root, q).filter(vis);
            if (!hit.length) hit = all.filter(e => names(e).includes(q));
            const loose = !hit.length && want === 'press'; // only the beginning fits
            if (loose) hit = all.filter(e => names(e).some(n => n.split(' ').length < 12 && n.startsWith(q + ' ')));
            hit = [...new Set(hit)];
            hit = hit.filter(e => !hit.some(x => x !== e && e.contains(x)));
            const app = hit.filter(e => !e.closest('#shell-header, .sapUshellShellHead, .sapUshellShellHeader'));
            if (app.length) { app.loose = loose; return app; }
            if (hit.length) { hit.shell = true; hit.loose = loose; return hit; }
          }
          return [];
        };
        // Without the texts that only screen readers get.
        const shown = e => {
          const x = [...e.querySelectorAll('.sapUiPseudoInvisibleText, .sapUiInvisibleText')].map(i => [i, i.style.display]);
          for (const [i] of x) i.style.display = 'none';
          const s = e.innerText ?? '';
          for (const [i, d] of x) i.style.display = d;
          return s;
        };
        const textOf = e => {
          const v = x => x.type === 'checkbox' || x.type === 'radio' ? String(x.checked) : x.tagName === 'SELECT' ? [...x.selectedOptions].map(o => o.label).join(', ') : x.value;
          if (e.matches('input, textarea, select')) return v(e);
          if (e.matches('.sapMSlt')) return flat((e.querySelector('.sapMSltLabel') ?? e).innerText);
          if (e.matches('[role=checkbox], [role=switch], [role=radio]')) return e.getAttribute('aria-checked') === 'true' ? 'true' : 'false';
          const s = [...e.querySelectorAll('.sapMSlt, [role=checkbox], [role=switch]')].find(vis);
          if (s && (s.matches('.sapMSlt') || !flat(e.innerText))) return textOf(s);
          const i = [...e.querySelectorAll('input:not([type=hidden]), textarea, select')].filter(vis);
          if (i.length) { const t = [...e.querySelectorAll('.sapMToken, .sapMInputBaseDescription')].map(x => flat(x.innerText)).filter(Boolean); return [...t, ...i.map(v)].filter(Boolean).join(' '); }
          return shown(e).split('\n').map(flat).filter(Boolean).join(' ');
        };
        const tables = () => { const all = [...document.querySelectorAll(TABLE)].filter(vis); const own = all.filter(e => e.matches('.sapUiTable, .sapMList') && !e.matches('.sapMSelectList, .sapMComboBoxBaseList, .sapMITBSelectList')); return (own.length ? own : all).filter((e, _, l) => !l.some(x => x !== e && x.contains(e))); };
        const tableAt = e => e.closest('.sapUiTable, .sapMList') ?? e.querySelector('.sapUiTable, .sapMList') ?? e.closest('table') ?? e.querySelector('table');
        const grid = t => t.matches('.sapUiTable') ? ctl(t) : undefined;
        const named = t => Math.max(t.tHead?.rows.length ?? 0, heads(t));
        const lines = t => t.matches('.sapMList') ? [...t.querySelectorAll('.sapMLIB')].filter(x => !x.matches('.sapMListNoData, [id$="-nodata"], .sapMGHLI, .sapMListTblHeader, .sapMListTblFooter, .sapMListTblSubRow') && !x.closest('.sapMGrowingList') && x.closest('.sapMList') === t) : [...t.rows].slice(named(t)).filter(r => r.cells.length);
        // Rows as [key, [[column, text], ...]]
        const read = t => {
          if (t.matches('.sapUiTable')) {
            const g = grid(t);
            if (!g?.getRows) throw new Error('no-grid');
            const b = g.getBinding('rows') ?? g.getBinding(), model = g.getBindingInfo('rows')?.model;
            const head = g.getColumns().filter(c => c.getVisible()).map(c => { const l = c.getLabel?.() ?? c.getMultiLabels?.()[0]; return flat(l?.getText?.()) || flat(c.getDomRef?.()?.innerText) || flat(c.getName?.()); });
            const rows = [];
            for (const r of g.getRows()) { if (!vis(r.getDomRef()) || !r.getBindingContext(model)) continue; rows.push([r.getIndex(), r.getCells().map((c, i) => [head[i] ?? '', c.getDomRef() ? textOf(c.getDomRef()) : ''])]); }
            return { rows, total: b?.getLength?.() ?? rows.length, first: g.getFirstVisibleRow(), columns: head };
          }
          const all = lines(t), tab = t.matches('table') ? t : t.querySelector('table.sapMListTbl');
          if (!tab) return { rows: all.map((r, i) => [i, shown(r).split('\n').map(flat).filter(Boolean).map((s, j) => ['Text' + (j ? j + 1 : ''), s])]), total: all.length, columns: [] };
          const top = [...tab.rows].slice(0, named(tab));
          // Next to the columns there are narrow ones for selecting, colours and arrows.
          const cells = r => { const a = [...r.cells], own = a.filter(c => c.matches('.sapMListTblCell')); return own.length ? own : a; };
          // A merged cell counts for every row and column it covers; one that is alone in its row is just a line of text.
          const spread = rows => { const m = rows.map(() => []); rows.forEach((r, y) => { let x = 0; const own = cells(r); for (const c of own) { while (m[y][x]) x++; const w = own.length > 1 ? c.colSpan : 1, h = c.rowSpan || rows.length; for (let i = y; i < Math.min(y + h, rows.length); i++) for (let j = x; j < x + w; j++) m[i][j] ??= c; } }); return m.map(r => Array.from(r)); };
          const names2 = spread(top).filter((_, y) => top.length === 1 || cells(top[y]).length > 1), body = spread(all);
          const head = (names2[0] ?? []).map((_, j) => [...new Set(names2.map(r => r[j] ? flat(r[j].innerText) : ''))].filter(Boolean).join(' '));
          const rows = all.map((r, i) => {
            const v = body[i].map((c, j) => [head[j] ?? '', c ? textOf(c) : '']);
            const more = r.nextElementSibling; // columns without room stand in a row of their own
            if (more?.matches('.sapMListTblSubRow')) for (const x of more.querySelectorAll('.sapMListTblSubCntRow')) v.push([flat(x.querySelector('.sapMListTblSubCntHdr')?.innerText).replace(/\s*:$/, ''), textOf(x.querySelector('.sapMListTblSubCntVal') ?? x)]);
            return [i, v];
          });
          return { rows, total: rows.length, columns: head };
        };
        const rest = t => {
          const c = ctl(t), l = lines(t);
          return vis(t.querySelector('.sapMGrowingListTrigger')) || !!c?.getGrowing?.() && !!c.getGrowingScrollToLoad?.() && l.length > 0 && (c.getBinding('items')?.getLength?.() ?? 0) > l.length;
        };
        // Loads more of a growing list. False when it shows everything.
        const more = t => {
          if (!rest(t)) return false;
          const b = t.querySelector('.sapMGrowingListTrigger'); if (vis(b)) { (b.closest('.sapMLIB') ?? b).click(); return true; }
          for (let p = t.parentElement; p; p = p.parentElement) if (p.scrollHeight > p.clientHeight) p.scrollTop = p.scrollHeight;
          return true;
        };
        const rowAt = (t, key) => { const g = grid(t); return g ? g.getRows().find(r => r.getIndex() === key)?.getDomRef() : lines(t)[key]; };
        const marked = e => !!e.closest('[aria-selected=true]') || [e, ...e.querySelectorAll('[role=checkbox], [role=radio], input[type=checkbox], input[type=radio]')].some(x => x.checked === true || x.getAttribute('aria-checked') === 'true');
        const messages = strips => {
          const r = [], cls = e => e?.className?.baseVal ?? e?.className ?? '';
          const kind = e => { const c = cls(e) + ' ' + cls(e.querySelector('[class*=Error], [class*=Warning], [class*=Success], [class*=Information]')); return /Error|Negative/.test(c) ? 'E' : /Warning|Critical/.test(c) ? 'W' : /Success|Positive/.test(c) ? 'S' : 'I'; };
          const add = (sel, part, type) => { for (const d of document.querySelectorAll(sel)) if (vis(d)) r.push([type ?? kind(d), flat((part && d.querySelector(part) || d).innerText)]); };
          add('[role=alertdialog], .sapMMessageBox, .sapMMessageDialog', '.sapMMsgBoxText, .sapMDialogScrollCont, .sapMDialogSection');
          add('.sapMMessageToast', '', 'S');
          try { const m = window.sap?.ui?.require?.('sap/ui/core/Messaging') ?? window.sap?.ui?.getCore?.().getMessageManager?.(); for (const x of m?.getMessageModel().getData() ?? []) r.push([{ Error: 'E', Warning: 'W', Success: 'S' }[x.getType()] ?? 'I', flat(x.getMessage())]); } catch { }
          if (strips) add('.sapMMsgStrip', '.sapMMsgStripMessage'); // these often stand there all the time
          return r.filter(x => x[1]);
        };
        """;
    static string In(string code) => "async a => { " + Js + code + " }";
    static string At(string code) => "async (e, a) => { " + Heads + Js + code + " }";

    static async Task<T?> Ask<T>(IFrame f, string code, object? arg = null)
    {
        try { return await f.EvaluateAsync<T>(In(code), arg); }
        catch (PlaywrightException) when (!f.Page.IsClosed) { return default; /* the page just changed */ }
    }
    /// <summary>How many elements a label fits. For the recorder.</summary>
    internal const string Fits = "(q, want) => { " + Js + " const r = find(q, want); return r.loose ? 0 : r.length; }";
    static async Task<IElementHandle?> Pick(IFrame f, string code, object? arg = null) => (await f.EvaluateHandleAsync(In(code), arg)).AsElement();

    /// <summary>Loaded, no busy sign and no open request for a short while.</summary>
    static async Task Idle(Ctx c, IPage p)
    {
        var net = Net.Of(p); var quiet = 0; var secs = Ms(c) / 1000;
        if (await c.Until(async () =>
        {
            var busy = net.Busy;
            if (!busy) foreach (var f in p.Frames) if (await Ask<bool>(f, "return document.readyState !== 'complete' || [...document.querySelectorAll('.sapUiLocalBusyIndicator, #sapUiBusyIndicator, .sapMBusyDialog, .sapUshellLoadingOverlay')].some(vis);")) { busy = true; break; }
            return (quiet = busy ? 0 : quiet + 1) >= 3;
        }, secs, 100)) return;
        throw new FlowException(L.T($"SAP hat nach {secs:0} s noch geladen.", $"SAP was still loading after {secs:0} s."));
    }

    /// <summary>The element of the step. Waits for it, and says so when the label is not unique.</summary>
    static async Task<IElementHandle> Get(Ctx c, string want)
    {
        var name = c.Text("element"); var p = Page(c);
        var el = c.Runner.Element(name);
        if (el.Kind is "sap" or "desktop") Sel(c); // says which actions it belongs to
        await Idle(c, p);
        var sel = el.Kind == "web" || name.Length > 0 && (name[0] is '#' or '.' or '[' || name.StartsWith("//") || name.Contains(">>")) ? el.Selector : null;
        IElementHandle? hit = null; var many = 0; var loose = false;
        // Once nothing has been loading for a while, the field will not come.
        var net = Net.Of(p); var still = System.Diagnostics.Stopwatch.StartNew();
        var ok = await c.Until(async () =>
        {
            if (net.Busy) still.Restart();
            many = 0; loose = false; IElementHandle? shell = null, longer = null; var longers = 0;
            foreach (var f in p.Frames)
                try
                {
                    if (sel is not null)
                    {
                        if (await f.Locator(sel).CountAsync() == 0) continue;
                        hit = await f.Locator(sel).First.ElementHandleAsync();
                        if (want == "field") hit = (await hit.EvaluateHandleAsync(At("return field(e);"))).AsElement();
                        many = 1; return hit is not null;
                    }
                    var r = await f.EvaluateHandleAsync(In("const r = find(a.q, a.want); return { n: r.length, shell: !!r.shell, loose: !!r.loose, e: r[0] };"), new { q = name, want });
                    var n = await (await r.GetPropertyAsync("n")).JsonValueAsync<int>();
                    if (n == 0) continue;
                    var x = (await r.GetPropertyAsync("e")).AsElement();
                    if (await (await r.GetPropertyAsync("loose")).JsonValueAsync<bool>()) { longer ??= x; longers += n; continue; }
                    if (await (await r.GetPropertyAsync("shell")).JsonValueAsync<bool>()) { shell ??= x; continue; }
                    many += n; hit = x;
                }
                catch (PlaywrightException) when (!p.IsClosed && sel is null) { /* the page just changed */ }
            if (many == 0 && shell is not null) { hit = shell; many = 1; }
            // The exact one may still be coming.
            if (many == 0 && longer is not null) { hit = longer; many = longers; loose = true; }
            return many == 1 && hit is not null && !loose || still.Elapsed.TotalSeconds > Patience;
        }, Ms(c) / 1000, 150);
        if ((ok || loose) && many == 1 && hit is not null)
        {
            if (loose && await hit.EvaluateAsync<string>(At("return flat(e.innerText || e.getAttribute('aria-label') || e.title);")) is var full) c.Log(L.T($"Genau „{name}“ gibt es nicht, genommen wurde „{full}“.", $"There is no exact \"{name}\", \"{full}\" was used."), "warn");
            return hit;
        }
        if (many > 1) throw new FlowException(L.T($"„{name}“ kommt auf der Seite {many}-mal vor. Bitte das richtige mit Strg+Klick als Web-Element auswählen.", $"\"{name}\" appears {many} times on the page. Please pick the right one as a web element with Ctrl+click."));
        var has = sel is not null ? "" : string.Join(", ", (await Task.WhenAll(p.Frames.Select(f => Ask<string[]>(f, "const all = [...document.querySelectorAll(a === 'press' ? PRESS : INPUT)].filter(vis); return [...new Set(a === 'press' ? all.map(e => flat(e.innerText || e.getAttribute('aria-label') || e.title)) : [...document.querySelectorAll('label, .sapMLabel')].filter(vis).map(e => flat(e.innerText).replace(/[:*\\s]+$/, '')))].filter(x => x && x.length < 40).slice(0, 15);", want)))).SelectMany(x => x ?? []).Take(15));
        throw new FlowException(L.T($"„{name}“ gibt es auf dieser Seite nicht.", $"This page has no \"{name}\".") + (has.Length > 0 ? L.T(" Vorhanden: ", " Available: ") + has : ""));
    }

    /// <summary>UI5 often draws a part anew while it is being used. Then the element is looked up again.</summary>
    static async Task With(Ctx c, string want, Func<IElementHandle, Task> run)
    {
        for (var i = 0; ; i++)
            try { await run(await Get(c, want)); return; }
            catch (PlaywrightException e) when (i < 3 && e.Message.Contains("not attached")) { await Task.Delay(200, c.Ct); }
    }

    static async Task Sign(Ctx c, BrowserRef b, string url, string user, SecretText? pass)
    {
        var p = b.Page; var net = Net.Of(p); var secs = c.Num("timeout");
        await b.Go(url, secs, c.Ct);
        bool named = false, sent = false; var still = 0; var why = "";
        // True once the same state has lasted for a while with nothing loading.
        bool Stuck(string text) { if (++still > Patience * 3) why = text; return why.Length > 0; }
        var ok = await c.Until(async () =>
        {
            if (net.Busy) { still = 0; return false; }
            foreach (var f in p.Frames)
            {
                var s = await Ask<string>(f, "const v = s => [...document.querySelectorAll(s)].some(vis); return v('input[type=password]') ? 'password' : v('#j_username, #USERNAME_FIELD-inner, #sap-user, input[type=email]') ? 'user' : document.readyState === 'complete' && document.querySelector('[data-sap-ui], .sapUshellShellHead') ? 'in' : '';");
                if (string.IsNullOrEmpty(s)) continue;
                if (s == "in") return ++still >= 5;
                if (pass is null) return Stuck(L.T("SAP verlangt eine Anmeldung. Bitte Zugangsdaten angeben.", "SAP asks for a sign-in. Please set a credential."));
                if (sent)
                {
                    if (!Stuck(L.T("SAP hat die Anmeldung nicht angenommen.", "SAP did not accept the sign-in."))) return false;
                    why += " " + await Ask<string>(f, "return flat([...document.querySelectorAll('[role=alert], .sapMMsgStrip, #LOGIN_ERROR_BLOCK, .error, .alert')].filter(vis).map(x => x.innerText).join(' ')).slice(0, 200);");
                    return true;
                }
                if (s == "user" && named) return Stuck(L.T("SAP hat den Benutzer nicht angenommen.", "SAP did not accept the user."));
                still = 0;
                if (!named && await Pick(f, "const all = [...document.querySelectorAll('input')].filter(vis), w = all.findIndex(x => x.type === 'password'); return document.querySelector('#USERNAME_FIELD-inner, #j_username, #sap-user') ?? (w < 0 ? all : all.slice(0, w)).filter(x => ['text', 'email'].includes(x.type)).at(-1) ?? null;") is { } u)
                {
                    await u.FillAsync(user); named = true;
                    if (s == "user") { await u.PressAsync("Enter"); return false; } // the password is asked for on the next page
                }
                sent = true; // only once, because wrong passwords lock the user
                var w = f.Locator("input[type=password]:visible").First;
                await w.FillAsync(pass.Reveal()); await w.PressAsync("Enter");
                return false;
            }
            return false;
        }, secs, 200);
        if (why.Length > 0) throw new FlowException(why.Trim());
        if (!ok) throw new FlowException(L.T("SAP Fiori war nicht rechtzeitig bereit.", "SAP Fiori was not ready in time."));
    }

    internal static string Address(string url, string client, string language)
    {
        var add = string.Join("&", new[] { client.Length > 0 ? "sap-client=" + Uri.EscapeDataString(client) : "", language.Length > 0 ? "sap-language=" + Uri.EscapeDataString(language) : "" }.Where(x => x.Length > 0));
        if (add.Length == 0) return url;
        var i = url.IndexOf('#'); var (head, tail) = i < 0 ? (url, "") : (url[..i], url[i..]);
        return head + (head.Contains('?') ? "&" : "?") + add + tail;
    }

    static async Task<IElementHandle> TableOf(Ctx c)
    {
        if (c.Text("element").Length > 0) return (await (await Get(c, "table")).EvaluateHandleAsync(At("return tableAt(e);"))).AsElement() ?? throw new FlowException(L.T("Dort steht keine Tabelle.", "There is no table."));
        var p = Page(c); await Idle(c, p);
        var n = 0; IElementHandle? hit = null;
        await c.Until(async () =>
        {
            n = 0;
            foreach (var f in p.Frames)
                try { if (await Ask<int>(f, "return tables().length;") is var k and > 0) { n += k; hit = await Pick(f, "return tables()[0];"); } } catch (PlaywrightException) when (!p.IsClosed) { /* the page just changed */ }
            return n > 0 && hit is not null;
        }, Ms(c) / 1000, 200);
        if (n > 1) throw new FlowException(L.T($"Die Seite zeigt {n} Tabellen oder Listen. Bitte die richtige mit Strg+Klick als Web-Element auswählen.", $"The page shows {n} tables or lists. Please pick the right one as a web element with Ctrl+click."));
        return hit ?? throw new FlowException(L.T("Auf dieser Seite gibt es keine Tabelle.", "There is no table on this page."));
    }
    static async Task<List<string>> Columns(IElementHandle t) => [.. await t.EvaluateAsync<string[]>(At("return read(e).columns;"))];

    /// <summary>Reads on until everything is there, the limit is reached or a row is the right one. Big tables only hold what is visible, so they are scrolled.</summary>
    static async Task<int?> Rows(Ctx c, IElementHandle t, int max, Func<List<(string Name, string Value)>, bool> take)
    {
        var p = Page(c); var seen = new HashSet<int>();
        Task<JsonElement> Read() => t.EvaluateAsync<JsonElement>(At("return read(e);"));
        async Task Scroll(int row) { await t.EvaluateAsync(At("grid(e).setFirstVisibleRow(a);"), row); await Task.Delay(60, c.Ct); await Idle(c, p); }
        JsonElement r;
        try { r = await Read(); } catch (PlaywrightException e) when (e.Message.Contains("no-grid")) { throw new FlowException(L.T("Diese Tabelle lässt sich nicht auslesen, weil die Seite keinen Zugriff auf ihre Bausteine gibt.", "This table cannot be read because the page gives no access to its parts.")); }
        int? start = r.TryGetProperty("first", out var first) ? first.GetInt32() : null;
        if (start > 0) await Scroll(0);
        var still = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            c.Ct.ThrowIfCancellationRequested();
            r = await Read();
            var had = seen.Count;
            foreach (var row in r.GetProperty("rows").EnumerateArray())
            {
                var key = row[0].GetInt32();
                if (seen.Count < max && seen.Add(key) && take([.. row[1].EnumerateArray().Select(x => (x[0].GetString() ?? "", x[1].GetString() ?? ""))])) return key;
            }
            if (seen.Count >= max) break;
            if (start is not null)
            {
                var total = r.GetProperty("total").GetInt32();
                if (seen.Count >= total) break;
                if (seen.Count > had) still.Restart();
                else if (still.ElapsedMilliseconds > Ms(c)) throw new FlowException(L.T($"SAP hat nur {seen.Count} von {total} Zeilen geladen.", $"SAP loaded only {seen.Count} of {total} rows."));
                // The first row that is missing goes to the top. Rows that are still loading are asked for again.
                var next = 0; while (seen.Contains(next)) next++;
                await Scroll(next);
            }
            else
            {
                var n = seen.Count; var start2 = Environment.TickCount64; var net = Net.Of(p); var count = n;
                if (!await t.EvaluateAsync<bool>(At("return more(e);"))) break;
                // Nothing more comes once the page is quiet and offers no more either.
                var calm = System.Diagnostics.Stopwatch.StartNew();
                if (!await c.Until(async () =>
                {
                    if (net.Busy || net.Since(start2)) calm.Restart();
                    return (count = await t.EvaluateAsync<int>(At("return lines(e).length;"))) > n || calm.Elapsed.TotalSeconds > Patience && !await t.EvaluateAsync<bool>(At("return rest(e);"));
                }, Ms(c) / 1000, 100)) throw new FlowException(L.T($"SAP hat nur {n} Zeilen geladen, obwohl es noch mehr gibt.", $"SAP loaded only {n} rows although there are more."));
                if (count <= n) break;
                await Idle(c, p);
            }
        }
        if (start is { } s) await Scroll(s);
        return null;
    }

    const string Items = "const box = [...document.querySelectorAll('.sapMPopover, .sapMDialog, [role=listbox]')].filter(vis); const all = [...new Set(box.flatMap(b => [...b.querySelectorAll('[role=option], .sapMSelectListItem, .sapMComboBoxBaseItem')]))].filter(x => vis(x) && !x.closest('.sapMTokenizer')).filter((x, _, l) => l.some(y => !y.__apOld) ? !x.__apOld : x.closest('.sapMPopover, .sapMDialog')); const txt = x => [x.innerText, ...[...x.querySelectorAll('*')].filter(y => !y.children.length).map(y => y.textContent)].map(norm); ";
    static async Task Choose(Ctx c, IElementHandle e)
    {
        var p = Page(c); var f = (await e.OwnerFrameAsync())!; var name = c.Text("element");
        var wanted = c.List("option").Select(Val.Raw).ToList();
        if (await e.EvaluateAsync<bool>("e => e.tagName === 'SELECT'")) { await Option("text", wanted, o => e.SelectOptionAsync(o, new() { Timeout = Ms(c) }), js => e.EvaluateAsync<string[]>(js)); return; }
        // A combo box opens with its arrow, a selection list anywhere.
        var arrow = (await e.EvaluateHandleAsync("e => e.closest('.sapMSlt') ?? e.closest('.sapMInputBase')?.querySelector('.sapMInputBaseIconContainer [role=button], .sapMInputBaseIconContainer .sapUiIcon') ?? e")).AsElement()!;
        // Entries that stand on the page before the list opens belong to something else.
        const string entries = "const all = [...document.querySelectorAll('[role=option], .sapMSelectListItem, .sapMComboBoxBaseItem')]; ";
        var shown = await e.EvaluateAsync<bool>(At(entries + "for (const x of all) x.__apOld = vis(x) && !e.contains(x); return all.some(x => x.__apOld);"));
        await arrow.ClickAsync(new() { Timeout = Ms(c) });
        // Typing may have opened the list already. Then the arrow has closed it, and it has to be opened anew with all its entries.
        if (shown && await c.Until(() => e.EvaluateAsync<bool>(At(entries + "return !all.some(x => vis(x) && !e.contains(x)) && e.getAttribute('aria-expanded') !== 'true';")), 0.6, 150))
        {
            await e.EvaluateAsync(At(entries + "for (const x of all) x.__apOld = false;"));
            await arrow.ClickAsync(new() { Timeout = Ms(c) });
        }
        foreach (var w in wanted)
        {
            IElementHandle? hit = null;
            if (!await c.Until(async () => (hit = await Pick(f, Items + "return all.find(x => txt(x).includes(norm(a))) ?? null;", w)) is not null, Math.Min(10, Ms(c) / 1000), 150))
            {
                var has = await Ask<string>(f, Items + "return all.slice(0, 15).map(x => flat(x.innerText)).join(', ');");
                await p.Keyboard.PressAsync("Escape");
                throw new FlowException(string.IsNullOrEmpty(has) ? L.T($"„{name}“ zeigt keine Einträge zur Auswahl.", $"\"{name}\" shows no entries to choose from.") : L.T($"Den Eintrag „{w}“ gibt es nicht. Vorhanden: {has}", $"There is no entry \"{w}\". Available: {has}"));
            }
            // In a list for several entries the box keeps the list open, and another click would take the entry out again.
            var box = (await hit!.EvaluateHandleAsync("e => e.querySelector('.sapMLIBSelectM')")).AsElement();
            if (box is null || !await hit.EvaluateAsync<bool>(At("return marked(e);"))) await (box ?? hit).ClickAsync(new() { Timeout = Ms(c) });
        }
        if (await Ask<bool>(f, Items + "return all.some(x => x.querySelector('.sapMLIBSelectM'));")) await p.Keyboard.PressAsync("Escape");
    }

    static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);
    const string Box = "const x = e.closest('[role=checkbox], [role=switch], [role=radio]') ?? e; const on = x.getAttribute('aria-checked') ? x.getAttribute('aria-checked') === 'true' : !!x.checked; ";

    public static void Register(Registry r)
    {
        var g = r.Group("fiori", "SAP Fiori", "SAP Fiori", "building");
        g.Add("login", "SAP Fiori öffnen und anmelden", "Open SAP Fiori and sign in").Text("url", "Adresse des Launchpads oder der App", "Address of the launchpad or app", true).P("credential", "credential", "Zugangsdaten (leer bei Single Sign-on)", "Credential (empty for single sign-on)").Text("client", "Mandant (leer = Vorgabe)", "Client (empty = default)").Text("language", "Sprache, z. B. DE (leer = Vorgabe)", "Language, e.g. EN (empty = default)")
            .Enum("kind", "Browser", "Browser", Kinds).Bool("headless", "Unsichtbar im Hintergrund", "Invisible (headless)").Questions().Wait(90).Out("Browser", "Browser", "Browser").Find("sap launchpad anmeldung login ui5 s/4hana").Web(async c =>
            {
                var (user, pass) = c.Text("credential") is { Length: > 0 } n ? c.Runner.Host.Credential(n) : ("", null);
                var start = BrowserRef.Launch(c.Text("kind"), "", c.Bool("headless"), false, c.Ct, c.Text("questions"));
                c.Runner.Own(new Starting(start)); var b = await start;
                await Sign(c, b, Address(c.Text("url").Trim(), c.Text("client").Trim(), c.Text("language").Trim()), user, pass);
                await Idle(c, b.Page);
                c.Out("Browser", b);
            });
        g.Add("app", "Fiori-App öffnen", "Open Fiori app").B().Text("app", "Titel der Kachel oder Ziel, z. B. PurchaseOrder-manage", "Title of the tile or target, e.g. PurchaseOrder-manage", true).Wait().Find("kachel tile launchpad intent").Web(async c =>
        {
            var p = Page(c); var app = c.Text("app").Trim();
            await Idle(c, p);
            const string tiles = "const q = norm(a), all = [...document.querySelectorAll('.sapUshellTile, .sapMGT, .sapUshellLinkTile, .sapMLnk')].filter(vis); ", exact = tiles + "return all.find(e => names(e).includes(q)) ?? null;";
            async Task Go()
            {
                if (!await p.EvaluateAsync<bool>("() => !!window.sap?.ushell")) throw new FlowException(L.T("Im Browser ist kein Fiori-Launchpad offen.", "No Fiori launchpad is open in the browser."));
                await p.EvaluateAsync("h => { location.hash = h; }", "#" + app.TrimStart('#'));
            }
            // "E-Mail" looks like a target, but may be the title of a tile. The launchpad knows which targets there are.
            var target = Regex.Match(app, @"^#?(\w+)-(\w+)([?&~].*)?$");
            if (target.Success && (app[0] == '#' || await Pick(p.MainFrame, exact, app) is null && (target.Groups[3].Success || await p.EvaluateAsync<bool>("""
                ([o, a]) => Promise.race([new Promise(r => setTimeout(r, 5000, false)), (async () => {
                  for (const n of ['Navigation', 'CrossApplicationNavigation']) try {
                    const s = await window.sap.ushell.Container.getServiceAsync(n), h = '#' + o + '-' + a;
                    return !!(s.isNavigationSupported ? (await s.isNavigationSupported([{ target: { semanticObject: o, action: a } }]))[0] : (await s.isIntentSupported([h]))[h])?.supported;
                  } catch { /* not this service */ }
                  return false;
                })()])
                """, new[] { target.Groups[1].Value, target.Groups[2].Value })))) await Go();
            else
            {
                IElementHandle? tile = null; var net = Net.Of(p); var still = System.Diagnostics.Stopwatch.StartNew();
                Task<IElementHandle?> Longer() => Pick(p.MainFrame, tiles + "return all.find(e => names(e).some(n => n.startsWith(q + ' '))) ?? null;", app);
                await c.Until(async () =>
                {
                    if (net.Busy) still.Restart();
                    return (tile = await Pick(p.MainFrame, exact, app)) is not null || still.Elapsed.TotalSeconds > Patience && ((tile = await Longer()) is not null || target.Success);
                }, Ms(c) / 1000, 200);
                if ((tile ??= await Longer()) is not null) await tile.ClickAsync(new() { Timeout = Ms(c) });
                else if (target.Success) await Go();
                else throw new FlowException(L.T($"Die Kachel „{app}“ ist auf dieser Seite des Launchpads nicht zu sehen.", $"The tile \"{app}\" is not visible on this page of the launchpad."));
            }
            await Task.Delay(300, c.Ct); await Idle(c, p);
        });
        g.Add("fill", "Fiori-Feld ausfüllen", "Fill Fiori field").B().El().Multi("text", "Text", "Text").Enum("then", "Danach", "Afterwards", "leave|Feld verlassen|Leave the field", "enter|Enter drücken|Press Enter").Bool("check", "Abbrechen, wenn SAP den Wert nicht annimmt", "Stop when SAP does not accept the value", true).Wait().Find("sap eingabe schreiben suche datum").Web(async c =>
        {
            IElementHandle at = null!;
            await With(c, "field", async e =>
            {
                at = e; await Put(c, await e.EvaluateAsync<string>("e => e.type ?? ''"), c.Text("text").Replace("\r\n", "\n"), x => e.FillAsync(x, new() { Timeout = Ms(c) }), () => e.InputValueAsync());
                if (c.Text("then") == "enter") await e.PressAsync("Enter"); else await e.EvaluateAsync("e => e.blur()");
            });
            await Idle(c, Page(c));
            if (!c.Bool("check")) return;
            var bad = "";
            try { bad = await at.EvaluateAsync<string>(At("if (!e.isConnected || e.getAttribute('aria-invalid') !== 'true' && !e.closest('.sapMInputBase')?.querySelector('.sapMInputBaseContentWrapperError')) return ''; return flat(ctl(e)?.getValueStateText?.()) || flat(byId(e.getAttribute('aria-errormessage')).map(x => x.textContent).join(' ')) || '?';")); }
            catch (PlaywrightException) when (!Page(c).IsClosed) { /* the entry led to another page */ }
            if (bad.Length > 0) throw new FlowException(L.T($"SAP nimmt den Wert in „{c.Text("element")}“ nicht an", $"SAP does not accept the value in \"{c.Text("element")}\"") + (bad == "?" ? "." : ": " + bad));
        });
        g.Add("press", "In Fiori klicken", "Click in Fiori").B().El().Wait().Find("sap knopf button schaltfläche drücken registerkarte link eintrag speichern").Web(async c => { await With(c, "press", e => e.ClickAsync(new() { Timeout = Ms(c) })); await Idle(c, Page(c)); });
        g.Add("select", "In Fiori-Liste auswählen", "Select in Fiori list").B().El().Text("option", "Eintrag (mehrere: Liste)", "Entry (several: list)", true).Wait().Find("sap auswahlliste dropdown combobox").Web(async c => { await With(c, "field", e => Choose(c, e)); await Idle(c, Page(c)); });
        g.Add("check", "Fiori-Häkchen setzen", "Set Fiori checkbox").B().El().Enum("state", "Zustand", "State", "on|An|On", "off|Aus|Off").Wait().Find("sap kontrollkästchen schalter optionsfeld switch radio").Web(async c =>
        {
            var on = c.Text("state") == "on";
            await With(c, "field", async e => { if (await e.EvaluateAsync<bool>(At(Box + "return on;")) != on) await (await e.EvaluateHandleAsync(At(Box + "return x;"))).AsElement()!.ClickAsync(new() { Timeout = Ms(c) }); });
            await Idle(c, Page(c));
            await With(c, "field", async e => { if (await e.EvaluateAsync<bool>(At(Box + "return on;")) != on) throw new FlowException(L.T($"„{c.Text("element")}“ lässt sich nicht umstellen.", $"\"{c.Text("element")}\" cannot be changed.")); });
        });
        g.Add("get", "Fiori-Feld auslesen", "Read Fiori field").B().El().Wait().Out("FioriValue", "Wert", "Value").Find("sap lesen wert").Web(c => With(c, "value", async e => c.Out("FioriValue", await e.EvaluateAsync<string>(At("return textOf(e);")))));
        g.Add("table", "Fiori-Tabelle auslesen", "Read Fiori table").B().El("Tabelle als Web-Element (leer = die einzige)", "Table as web element (empty = the only one)", false).Num("max", "Höchstens Zeilen", "Maximum rows", "5000").Wait().Out("FioriTable", "Tabelle", "Table").Find("sap liste excel export daten").Web(async c =>
        {
            var t = await TableOf(c);
            var rows = new List<List<(string Name, string Value)>>();
            var columns = await Columns(t);
            await Rows(c, t, Math.Max(1, c.Int("max")), x => { rows.Add(x); return false; });
            // The same heading may stand there twice, so a cell belongs to its heading and how often that came before.
            static IEnumerable<((string, int) Key, string Value)> Keyed(IEnumerable<(string Name, string Value)> cells) { var n = new Dictionary<string, int>(); foreach (var (name, v) in cells) { var i = n[name] = n.GetValueOrDefault(name) + 1; yield return ((name, i), v); } }
            var data = rows.Select(x => Keyed(x).ToDictionary(k => k.Key, k => k.Value)).ToList();
            var at = Keyed(columns.Select(x => (x, ""))).Select(k => k.Key).Concat(data.SelectMany(d => d.Keys)).Distinct().ToList();
            at.RemoveAll(k => k.Item1.Length == 0 && data.All(d => d.GetValueOrDefault(k, "").Length == 0)); // columns for buttons and arrows
            var res = new Table([]);
            foreach (var k in at) res.AddColumn(res.UniqueName(k.Item1.Length > 0 ? k.Item1 : "Column" + (res.Columns.Count + 1)));
            foreach (var d in data) res.AddRow([.. at.Select(k => (object?)d.GetValueOrDefault(k, ""))]);
            c.Out("FioriTable", res);
        });
        g.Add("row", "Zeile in Fiori-Tabelle bedienen", "Use row in Fiori table").B().El("Tabelle als Web-Element (leer = die einzige)", "Table as web element (empty = the only one)", false).Text("value", "Zeile, in der steht", "Row that contains", true).Text("column", "In Spalte (leer = egal)", "In column (empty = any)").Enum("action", "Aktion", "Action", "open|Öffnen (anklicken)|Open (click)", "mark|Markieren|Select", "press|Knopf in der Zeile drücken|Press button in the row").Text("button", "Beschriftung des Knopfs", "Label of the button", true, when: "action=press").Wait().Find("sap eintrag suchen markieren").Web(async c =>
        {
            var t = await TableOf(c); var v = c.Text("value"); var col = c.Text("column"); var act = c.Text("action");
            var names = new HashSet<string>(await Columns(t), StringComparer.OrdinalIgnoreCase);
            async Task<int?> Seek(Func<string, bool> fits) => await Rows(c, t, int.MaxValue, x => { names.UnionWith(x.Select(y => y.Name)); return x.Any(y => (col.Length == 0 || Same(y.Name, col)) && fits(y.Value)); });
            var hit = await Seek(x => Same(x, v));
            if (hit is null && col.Length > 0 && !names.Any(x => Same(x, col))) throw new FlowException(L.T($"Die Tabelle hat keine Spalte „{col}“. Vorhanden: {string.Join(", ", names.Where(x => x.Length > 0))}", $"The table has no column \"{col}\". Available: {string.Join(", ", names.Where(x => x.Length > 0))}"));
            hit ??= await Seek(x => x.Contains(v, StringComparison.OrdinalIgnoreCase)) ?? throw new FlowException(L.T($"Keine Zeile enthält „{v}“.", $"No row contains \"{v}\"."));
            var at = (await t.EvaluateHandleAsync(At("""
                const r = rowAt(e, a.key); if (!r) return null;
                if (a.act === 'press') { const q = norm(a.button); return [...r.querySelectorAll(PRESS)].filter(vis).find(x => names(x).includes(q)) ?? null; }
                if (a.act === 'mark') { const g = grid(e); return g ? document.getElementById(g.getId() + '-rowsel' + g.getRows().findIndex(x => x.getIndex() === a.key)) : r.querySelector('.sapMLIBSelectM, .sapMLIBSelectS, [role=checkbox], [role=radio], input[type=checkbox]') ?? r; }
                // Not into the middle, because a link or a field may stand there.
                return [...r.querySelectorAll('.sapMListTblNavCol, td')].find(x => vis(x) && (x.matches('.sapMListTblNavCol') || flat(x.innerText)) && !x.querySelector('a, button, input, [role=button]')) ?? r;
                """), new { key = hit, act, button = c.Text("button") })).AsElement()
                ?? throw new FlowException(act == "press" ? L.T($"Die Zeile hat keinen Knopf „{c.Text("button")}“.", $"The row has no button \"{c.Text("button")}\".") : L.T("Diese Zeile lässt sich nicht markieren.", "This row cannot be selected."));
            if (act != "mark" || !await at.EvaluateAsync<bool>(At("if (marked(e)) return true; const t = e.closest('.sapUiTable'); try { return !!(t && grid(t)?.isIndexSelected?.(a)); } catch { return false; }"), hit)) await at.ClickAsync(new() { Timeout = Ms(c) });
            await Idle(c, Page(c));
        });
        g.Add("message", "Fiori-Meldung lesen", "Read Fiori message").B().Num("timeout", "Höchstens warten (s)", "Wait at most (s)", "10").Out("MessageText", "Text der Meldung (leer = keine)", "Text of the message (empty = none)").Out("MessageType", "Art (S, W, E, I)", "Type (S, W, E, I)").Find("sap hinweis fehler toast erfolg belegnummer").Web(async c =>
        {
            var p = Page(c); string[] m = ["", ""];
            async Task<bool> Look(bool strips) { foreach (var f in p.Frames) if (await Ask<string[]>(f, "return messages(a)[0] ?? [];", strips) is { Length: 2 } x) { m = x; return true; } return false; }
            var net = Net.Of(p); var calm = System.Diagnostics.Stopwatch.StartNew();
            if (!await c.Until(async () => { if (net.Busy) calm.Restart(); return await Look(calm.Elapsed.TotalSeconds > 3); }, Math.Max(0.1, c.Num("timeout")), 100)) await Look(true);
            c.Out("MessageText", m[1]); c.Out("MessageType", m[0]);
        });
        g.Add("wait", "Warten, bis Fiori geladen hat", "Wait until Fiori has loaded").B().Text("text", "Und dieser Text zu sehen ist (optional)", "And this text is visible (optional)").Wait().Find("sap laden bereit").Web(async c =>
        {
            var p = Page(c); var t = c.Text("text").Trim();
            await Idle(c, p);
            if (t.Length > 0 && !await c.Until(async () => { foreach (var f in p.Frames) if (await Ask<bool>(f, "return flat(document.body?.innerText).toLowerCase().includes(flat(a).toLowerCase());", t)) return true; return false; }, Ms(c) / 1000, 200))
                throw new FlowException(L.T($"Der Text „{t}“ ist nicht erschienen.", $"The text \"{t}\" did not appear."));
        });
    }
}
