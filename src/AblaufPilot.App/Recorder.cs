using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace AblaufPilot.App;

public sealed record Recording(List<Step> Steps, List<UiElement> Elements);

/// <summary>Collects steps and gives every new element a unique, readable name.</summary>
sealed class Take
{
    readonly List<Step> _steps = [];
    readonly List<UiElement> _elements = [];
    readonly HashSet<string> _taken;
    readonly Lock _l = new();
    public event Action<int>? Changed;
    public Take(IEnumerable<string> taken) => _taken = new(taken, StringComparer.OrdinalIgnoreCase);

    public string Element(string name, string kind, string selector)
    {
        lock (_l)
        {
            if (_elements.FirstOrDefault(e => e.Selector == selector && e.Kind == kind) is { } old) return old.Name;
            // Names may stand in a parameter, where % would start an expression.
            name = name.Replace("%", "").Trim();
            if (name.Length == 0) name = "Element";
            var n = name;
            for (var i = 2; !_taken.Add(n); i++) n = name + " " + i;
            _elements.Add(new() { Name = n, Kind = kind, Selector = selector });
            return n;
        }
    }
    public void Add(string action, params string[] kv)
    {
        int n;
        lock (_l)
        {
            var s = new Step { Action = action };
            for (var i = 0; i < kv.Length; i += 2) s.Params[kv[i]] = kv[i + 1];
            _steps.Add(s); n = _steps.Count;
        }
        Changed?.Invoke(n);
    }
    public void AddTab(string action, string output, string tab, params string[] kv) { lock (_l) { Add(action, kv); _steps[^1].Outputs = new() { [output] = tab }; } }
    /// <summary>The second click of a double click turns the step before into one.</summary>
    public bool Double(string element)
    {
        lock (_l)
        {
            if (_steps.LastOrDefault() is not { } s || s.Params.GetValueOrDefault("element") != element || s.Action is not ("ui.click" or "ui.press" or "browser.click")) return false;
            // A web page has reported both clicks by then.
            if (s.Action != "browser.click") s.Action = "ui.click";
            else if (_steps.Count > 1 && _steps[^2] is { Action: "browser.click" } two && two.Params.GetValueOrDefault("element") == element) { _steps.RemoveAt(_steps.Count - 1); s = two; } s.Params["kind"] = "double";
            return true;
        }
    }
    /// <summary>A click whose element stayed unknown.</summary>
    public void Place(int x, int y, bool right, bool twice)
    {
        lock (_l) if (twice && _steps.LastOrDefault() is { Action: "mouse.click" } s) { s.Params["event"] = "double"; return; }
        Add("flow.comment", "text", L.T("Zu diesem Klick ließ sich kein Element finden, aufgezeichnet ist nur die Stelle auf dem Bildschirm. Wähle das Element am besten selbst aus.", "No element was found for this click, only the spot on the screen is recorded. It is best to pick the element yourself."));
        Add("mouse.click", ["x", x.ToString(), "y", y.ToString(), .. right ? ["button", "right"] : Array.Empty<string>()]);
    }
    /// <summary>Keys that move within a list, one step for all in a row.</summary>
    public void Move(string keys)
    {
        lock (_l)
        {
            if (_steps.LastOrDefault() is { Action: "keys.send" } s && Regex.IsMatch(s.Params["keys"], @"^(\{(\w+\+)*(Up|Down|Left|Right|Home|End|PageUp|PageDown|Delete)\})+$")) { s.Params["keys"] += keys; return; }
            // These two are set without a click, so they do not get the focus on replay.
            if (_steps.LastOrDefault() is { Action: "ui.radio" or "ui.check" } on) _steps.Add(new() { Action = "ui.focus", Params = { ["element"] = on.Params["element"] } });
        }
        Add("keys.send", "keys", keys);
    }
    bool? _yes;
    /// <summary>The step that opens the browser says how questions are answered. False when this answer differs from an earlier one.</summary>
    public bool Answer(bool yes)
    {
        lock (_l)
        {
            if (_yes is null && _steps.FirstOrDefault() is { } s && (yes || s.Action == "browser.attach")) s.Params["questions"] = yes ? "accept" : "dismiss";
            return (_yes ??= yes) == yes;
        }
    }
    public bool Starts(string action) { lock (_l) return _steps.FirstOrDefault()?.Action == action; }
    /// <summary>Enter right after filling a Fiori field belongs to that step.</summary>
    public bool Enter(string element)
    {
        lock (_l)
        {
            if (_steps.LastOrDefault() is not { Action: "fiori.fill" } s || s.Params["element"] != element) return false;
            s.Params["then"] = "enter"; return true;
        }
    }
    /// <summary>Takes the last step back when it is one of these.</summary>
    public void Undo(params string[] actions) { lock (_l) if (_steps.LastOrDefault() is { } s && actions.Contains(s.Action)) _steps.RemoveAt(_steps.Count - 1); }
    public Recording Done() { lock (_l) return new([.. _steps], [.. _elements]); }
    /// <summary>Percent signs mark variables, so recorded text has to double them.</summary>
    public static string Lit(string s) => s.Replace("%", "%%");
}

/// <summary>Follows the field that is being typed into, so its text is recorded once when it is left.</summary>
sealed class Typing(Take take, Func<Tracker.Hit, string> read, Func<Tracker.Hit?> focused)
{
    (Tracker.Hit Hit, string? Before)? _field; // without Before only typing counts, not what the program changes itself
    bool _keyed; // a key was recorded for this field, the next ones go on from there
    bool _typed, _unsure = true; // unsure: the focus may have moved on its own, for example into a dialog
    string? Value(Tracker.Hit h)
    {
        if (h.Secret) return "";
        try { return read(h); } catch (Exception e) when (Uia.Gone(e)) { return null; }
    }
    nint _at; // the window that had the focus at the last key
    void Set(Tracker.Hit h, string? before) { _field = (h, before); _was = null; _typed = _unsure = _keyed = _list = false; }
    void Sync() { _unsure = false; if (focused() is { } now) Follow(now); }
    string Follow(Tracker.Hit now)
    {
        _unsure = false;
        if (now.Selector == _field?.Hit.Selector) return now.Type;
        Leave(null); _unsure = false;
        if (now.Cell || now.Type is "Edit" or "Document") Set(now, now.Cell ? now.Text : null);
        return now.Type;
    }
    public void Click(Tracker.Hit h)
    {
        if (_field is { Before: not null } same && same.Hit.Selector == h.Selector) { _unsure = false; return; } // a second click in the same field
        Leave(); Set(h, h.Text ?? Value(h) ?? "");
    }
    /// <summary>A key that changes the text, whichever it was.</summary>
    /// <param name="at">the window that had the focus then</param>
    public void Typed(nint at = 0) { _unsure |= at != _at; _at = at; if (_unsure) Sync(); _typed = true; }
    /// <summary>A menu is open and takes the keys, whatever has the focus.</summary>
    public bool Menu;
    Tracker.Hit? _to; // what Tab went to, which is no step of its own
    string? _was; // what stood in the field when Tab went there
    bool _list; // the last key moved in a list, the next one does too
    /// <summary>An arrow key, Del and the like. In a text field the text counts in the end, everywhere else the key does.</summary>
    /// <param name="menu">a menu of Windows was open then</param>
    public void Move(string name, string keys, nint at = 0, bool menu = false)
    {
        Menu |= menu; var cell = _field?.Hit is { Cell: true } c ? c : null;
        if (!Menu && !(_list && at == _at))
        {
            _unsure |= at != _at;
            // A cell has the focus before somebody types in it, and again afterwards.
            var type = _unsure || _field is null || cell is not null ? focused() is { } now ? Follow(now) : _field?.Hit.Type : _field.Value.Hit.Type;
            if (type is "Edit" or "Document")
            {
                _at = at;
                if (name == "Delete") _typed = true;
                else if (type == "Edit" && name is "Up" or "Down" or "PageUp" or "PageDown" && _field is { Before: null, Hit: { Secret: false } h }) _field = (h, _was ?? Value(h));
                return;
            }
        }
        Leave(null); _at = at; _list = true;
        if ((_to ?? cell) is { } el) take.Add("ui.focus", "element", take.Element(el.Name, "desktop", el.Selector));
        _to = null; take.Move(keys);
    }
    public void Leave() { Menu = false; _to = null; Leave(null); }
    void Leave(string? text)
    {
        var (f, typed) = (_field, _typed);
        _field = null; _typed = _list = false; _unsure = true;
        if (f is not { } x || !typed && x.Before is null) return;
        if (x.Hit.Secret) { take.Add("flow.comment", "text", L.T("Kennwort nicht aufgezeichnet. Zugangsdaten anlegen und hier einsetzen.", "Password not recorded. Create a credential and use it here.")); take.Add("ui.setText", "element", take.Element(x.Hit.Name, "desktop", x.Hit.Selector), "text", ""); return; }
        if ((text ?? Value(x.Hit)) is { } v && v != x.Before) take.Add("ui.setText", "element", take.Element(x.Hit.Name, "desktop", x.Hit.Selector), "text", Take.Lit(v));
    }
    public void Tab(Tracker.Hit? to)
    {
        if (to is not null && to.Selector == _field?.Hit.Selector) return; // a tab character in a text
        Leave();
        if (to is { Type: "Edit" or "Document" }) { Set(to, null); if (to.Type == "Edit") _was = Value(to); } else _to = to;
    }
    public void Key(string name, string keys)
    {
        if (Menu) { take.Add("keys.send", "keys", keys); Menu = name is not ("Enter" or "Esc"); _list = false; return; }
        if (_unsure) Sync();
        var (f, keyed) = (_field, _keyed);
        string? was = null;
        if (name == "Enter" && f is { } e)
        {
            var more = e.Hit.Type == "Document";
            if (!more && !e.Hit.Secret)
            {
                // Only the text tells whether the field takes several lines. The program may need a moment for the key.
                var now = was = Value(e.Hit);
                for (var i = 0; i < 4 && now is not null && now == was; i++) { Thread.Sleep(50); now = Value(e.Hit); }
                more = now?.Contains('\n') == true || now?.Contains('\r') == true;
                if (e.Hit.Cell) (more, was) = (false, now ?? was); // a table takes the text over with Enter
            }
            if (more) { _typed = true; return; }
        }
        // These change the text, which is read when the field is left. Only an empty field takes what the clipboard holds later.
        if (f is not null && (keys is "{Ctrl+Z}" or "{Ctrl+Y}" || keys == "{Ctrl+V}" && (_typed || !_keyed && f.Value.Before != ""))) { _typed = true; return; }
        if (f is null || keys != "{Ctrl+V}") Leave(was); // what was pasted comes from the key
        if (f is { } to && !keyed) take.Add("ui.focus", "element", take.Element(to.Hit.Name, "desktop", to.Hit.Selector));
        take.Add("keys.send", "keys", keys);
        // After Ctrl+A, for example, typing goes on in the same field.
        if (f is { } g) { Set(g.Hit, null); _unsure = _keyed = true; }
    }
}

/// <summary>Turns every click into a step. What cannot be told in time becomes a click at its position, none is lost.</summary>
/// <param name="wait">how long a click may be held up at most, in ms</param>
sealed class Clicks(Take take, Typing typing, Tracker t, int wait = 200)
{
    [DllImport("user32.dll")] static extern uint GetDoubleClickTime();
    long _down; System.Drawing.Point _at;

    /// <summary>Called before the program sees the click. The result writes the step, whenever its turn comes.</summary>
    public Action Down(int x, int y, bool right)
    {
        var now = Environment.TickCount64;
        var twice = !right && now - _down < GetDoubleClickTime() && Math.Abs(x - _at.X) < 5 && Math.Abs(y - _at.Y) < 5;
        _down = twice || right ? 0 : now; _at = new(x, y);
        // The element may vanish with the click (menus), so it is looked up before the program sees it. The selector may take longer.
        var look = Task.Run(() => t.Look(x, y));
        var made = Task.Run(async () => await look is { } s ? t.Build(s) : null);
        made.Wait(wait);
        // An answer that is still missing now would be about what the click has opened.
        var hit = look.IsCompleted ? made : t.Known(x, y) is { } k ? Task.Run(() => t.Build(k)) : Task.FromResult<Tracker.Hit?>(null);
        return () => { if (hit.Result is { } h) Write(h, right, twice); else { typing.Leave(); take.Place(x, y, right, twice); } };
    }
    static bool Opens(FlaUI.Core.AutomationElements.AutomationElement e) { try { return e.Patterns.ExpandCollapse.IsSupported; } catch (Exception x) when (Uia.Gone(x)) { return false; } }
    void Write(Tracker.Hit hit, bool right, bool twice)
    {
        if (twice && take.Double(take.Element(hit.Name, "desktop", hit.Selector))) return;
        // The second click of a double click only marks a word in the field.
        if (hit.Type is "Edit" or "Document" && !right) { typing.Click(hit); return; }
        typing.Leave(); typing.Menu = right || hit.Type == "MenuItem" && Opens(hit.El);
        var el = take.Element(hit.Name, "desktop", hit.Selector);
        if (right) { take.Add("ui.click", "element", el, "kind", "right"); return; }
        if (hit.Type == "CheckBox")
            try
            {
                if (hit.El.Patterns.Toggle.IsSupported)
                {
                    Thread.Sleep(250); // the click has to arrive first
                    take.Add("ui.check", "element", el, "state", hit.El.Patterns.Toggle.Pattern.ToggleState.Value == FlaUI.Core.Definitions.ToggleState.On ? "on" : "off"); return;
                }
            }
            catch (Exception e) when (Uia.Gone(e)) { /* closed with the click */ }
        take.Add(hit.Type switch { "RadioButton" => "ui.radio", "TabItem" => "ui.tab", "Button" => "ui.press", _ => "ui.click" }, "element", el);
    }
}

static class Recorder
{

    /// <summary>
    /// Records clicks and special keys in any program. Typed text is not logged key by key: the field is read once
    /// when it is left. Password fields are never read.
    /// </summary>
    public static async Task<Recording?> Desktop(IEnumerable<string> taken)
    {
        var take = new Take(taken);
        var end = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bar = new HintBar(L.T("Aufnahme läuft", "Recording"), (L.T("Verwerfen", "Discard"), () => end.TrySetResult(false)), (L.T("Fertig", "Done"), () => end.TrySetResult(true)));
        bar.Show();
        take.Changed += n => bar.Dispatcher.BeginInvoke(() => bar.Text = L.T($"Aufnahme läuft · {n} {(n == 1 ? "Aktion" : "Aktionen")}", $"Recording · {n} {(n == 1 ? "action" : "actions")}"));
        // One worker keeps the order of what happened.
        var work = System.Threading.Channels.Channel.CreateUnbounded<Action>();
        var worker = Task.Run(async () => { await foreach (var a in work.Reader.ReadAllAsync()) try { a(); } catch (Exception e) when (Uia.Gone(e)) { /* the element is gone, nothing to record */ } });

        var typing = new Typing(take, Tracker.Read, () => Tracker.About(Tracker.Focus()));

        using var t = new Tracker(true);
        var clicks = new Clicks(take, typing, t);
        using var hooks = new Hooks((m, x, y) =>
        {
            if (m is 0x20A or 0x20E) t.Forget();
            if (m is not (0x201 or 0x204)) return false;
            if (Hooks.Own(x, y)) return false;
            work.Writer.TryWrite(clicks.Down(x, y, m == 0x204));
            return false;
        }, (vk, down) =>
        {
            if (!down) return false;
            var ctrl = Hooks.Down(0x11); var alt = Hooks.Down(0x12);
            string Keys(string name) => "{" + (ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (Hooks.Down(0x10) ? "Shift+" : "") + name + "}";
            if (vk == 0x09 && !ctrl && !alt)
            {
                // Looked up right away, because the worker may be behind and the focus already further on.
                var to = Task.Run(async () => { await Task.Delay(30); return Tracker.Focus(); });
                work.Writer.TryWrite(() => typing.Tab(Tracker.About(to.Result)));
                return false;
            }
            if (vk is >= 0x21 and <= 0x28 or 0x2E)
            {
                // With the Windows key they move windows.
                if (Hooks.Down(0x5B) || Hooks.Down(0x5C) || Hooks.Own(Native.GetForegroundWindow())) return false;
                var move = vk switch { 0x21 => "PageUp", 0x22 => "PageDown", 0x23 => "End", 0x24 => "Home", 0x25 => "Left", 0x26 => "Up", 0x27 => "Right", 0x28 => "Down", _ => "Delete" };
                var (focus, menu, way) = (Hooks.Focus(), Hooks.Menu(), Keys(move));
                // With Alt they never move in a text.
                work.Writer.TryWrite(() => { if (alt && !ctrl) typing.Key(move, way); else typing.Move(move, way, focus, menu); });
                return false;
            }
            if (ctrl && !alt && vk is 0x08 || ctrl == alt && vk is 0x08 or 0x20 or >= 0x30 and <= 0x5A or >= 0x60 and <= 0x6F or >= 0xBA and <= 0xE7) { var at = Hooks.Focus(); work.Writer.TryWrite(() => typing.Typed(at)); }
            // Letters without Ctrl are typing and belong to the field, not into the recording.
            var name = vk switch { 0x0D => "Enter", 0x1B => "Esc", >= 0x70 and <= 0x7B => "F" + (vk - 0x6F), >= 0x41 and <= 0x5A when ctrl && !alt => ((char)vk).ToString(), _ => null };
            if (name is null) return false;
            var keys = Keys(name);
            work.Writer.TryWrite(() => typing.Key(name, keys));
            return false;
        });
        var keep = await end.Task;
        work.Writer.TryWrite(typing.Leave); work.Writer.Complete();
        await worker;
        bar.Close();
        return keep ? take.Done() : null;
    }

    // ---- browser: a small script in every page reports back
    static readonly string Script = """
        (() => {
          const me = window.__apNext; if (window.__apRun === me) return; window.__apRun = me;
          // Listeners of an earlier recording stay in the page and must keep quiet.
          const on = (n, f) => window.addEventListener(n, ev => { if (window.__apRun === me) f(ev); }, true);
          const esc = s => CSS.escape(s), q = s => '"' + s.replace(/\\/g, '\\\\').replace(/"/g, '\\"') + '"';
          const odd = s => /\d{4,}|[0-9a-f]{8}-|^:|^(ember|react|radix|headlessui)|(^|-)__[a-z]+\d+/i.test(s);
          // Pages of SAP Fiori draw their own fields. Generated ids like __button0 change, the part an app gave itself does not.
          const ui5 = () => !!document.querySelector('[data-sap-ui]'), own = e => (e.id || '').match(/^__[a-z]+\d+(--[A-Za-z][\w.-]*)$/)?.[1];
          // What stands in a field is never part of its name or selector. A password stays one while the page shows it as text.
          const entry = e => e.isContentEditable || e.matches('input:not([type=button], [type=submit], [type=reset], [type=image]), textarea, select');
          const known = new WeakSet(), ids = new Set(), keep = e => { known.add(e); if (e.id || e.name) ids.add(e.id + '|' + e.name); };
          const secret = e => !!e.matches?.('input') && (e.type === 'password' || known.has(e) || ids.has(e.id + '|' + e.name) || /password/.test(e.autocomplete));
          for (const n of ['pointerdown', 'focusin', 'keydown']) on(n, ev => { for (const r of ev.composedPath()) if (r === document || r instanceof ShadowRoot) r.querySelectorAll('input[type=password]').forEach(keep); });
          new MutationObserver(l => { for (const m of l) if (m.oldValue === 'password') keep(m.target); }).observe(document, { subtree: true, attributeFilter: ['type'], attributeOldValue: true });
          const safe = (e, s) => { const v = e.isContentEditable ? e.innerText.trim() : entry(e) && typeof e.value === 'string' ? e.value.trim() : ''; return s && !(v && (secret(e) ? s.includes(v) : s.trim() === v)) ? s : ''; };
          const text = e => entry(e) || e.querySelector('[contenteditable]:not([contenteditable=false])') ? '' : (e.innerText || e.value || '').trim().replace(/\s+/g, ' ');
          const page = e => e === document.body || e === document.documentElement;
          const pathOf = e => { if (e === document.documentElement) return 'html'; const p = []; for (; e && e.nodeType === 1 && e !== document.documentElement; e = e.parentElement ?? e.parentNode?.host) { if (e.id && !odd(e.id) && every('#' + esc(e.id)).length === 1) { p.unshift('#' + esc(e.id)); if (e.getRootNode() === document) break; continue; /* an id counts inside its component only */ } const same = [...e.parentNode?.children ?? [e]].filter(x => x.tagName === e.tagName); p.unshift(e.tagName.toLowerCase() + (same.length > 1 ? ':nth-of-type(' + (same.indexOf(e) + 1) + ')' : '')); } return p.join(' > '); };
          const tries = e => { const t = e.tagName.toLowerCase(), r = []; if (e.id && !odd(e.id)) r.push('#' + esc(e.id)); else if (own(e) && !odd(own(e))) r.push('[id$=' + q(own(e)) + ']'); for (const a of ['data-testid', 'data-test', 'name', 'aria-label', 'placeholder', 'title', 'alt']) { const v = safe(e, e.getAttribute(a)); if (v && v.length < 80 && !odd(v)) r.push(t + '[' + a + '=' + q(v) + ']'); } const x = text(e); if (['a', 'button', 'label', 'summary', 'li', 'td', 'h1', 'h2', 'h3', 'span'].includes(t) && x && x.length < 60 && e.tagName !== 'INPUT') { r.push(t + ':text-is(' + q(x) + ')'); if (['a', 'button', 'summary'].includes(t)) r.push(t + ':has(:text-is(' + q(x) + '))'); } const head = e.matches('.sapMLIB') && e.querySelector('.sapMSLITitle, .sapMSLITitleOnly'); if (head) r.push('.sapMLIB:has(.' + [...head.classList].find(c => c.startsWith('sapMSLITitle')) + ':text-is(' + q(text(head)) + '))'); r.push(pathOf(e)); return r; };
          const nameOf = e => { if (page(e)) return e.tagName.toLowerCase(); let l = e.labels && e.labels[0]; if (l) { l = l.cloneNode(true); l.querySelectorAll('select, textarea, button, [contenteditable]').forEach(x => x.remove()); l = l.textContent.trim().replace(/\s+/g, ' '); } return (safe(e, l) || safe(e, e.getAttribute('aria-label')) || safe(e, e.placeholder) || (e.matches('input,select,textarea') ? safe(e, e.name) : '') || text(e) || safe(e, e.id) || e.tagName.toLowerCase()).slice(0, 40).trim(); };
          // Looked up before the page reacts: the click may remove the element, or others that look the same. Components count as for Playwright, and a text as for its :text-is.
          const soft = new RegExp('[' + String.fromCharCode(8203, 173) + ']', 'g'), flat = s => s.replace(soft, '').trim().replace(/\s+/g, ' ');
          const roots = r => [r, ...[...r.querySelectorAll('*')].flatMap(e => e.shadowRoot ? roots(e.shadowRoot) : [])], every = (s, r = document) => roots(r).flatMap(x => [...x.querySelectorAll(s)]);
          const says = (e, x) => { if (e.matches('input')) return /^(button|submit|reset)$/.test(e.type) && flat(e.value) === x; let s = ''; for (const n of [...e.childNodes, null]) if (n?.nodeType === 3) s += n.data; else if (n?.nodeType !== 8) { if (s && flat(s) === x) return true; s = ''; } return false; };
          const found = s => { try { const m = s.match(/^([\w.-]+?)(:has\(([\w.-]*))?:text-is\("(.*)"\)+$/); if (!m) return every(s); const x = flat(m[4].replace(/\\(.)/g, '$1')); return every(m[1]).filter(e => m[2] ? [...every(m[3] || '*', e), ...e.shadowRoot ? every(m[3] || '*', e.shadowRoot) : []].some(k => says(k, x)) : says(e, x)); } catch { return []; } };
          // Another page inside the tab may have the same element. Then the selector names the embedded pages on the way to it. Those of other sites cannot be asked from here.
          const pages = w => [w, ...Array.from({ length: w.length }, (_, i) => w[i]).flatMap(pages)], around = s => { if (window === top) return {}; try { const up = []; if (!pages(top).some(w => w !== window && w.__apHas?.(s))) return { up }; for (let w = window; w !== top; w = w.parent) up.unshift(w.parent.__apLook(w.frameElement).now); return { up }; } catch { return {}; } };
          const fits = FITS;
          const look = e => { const all = tries(e), name = nameOf(e), now = all.find(s => { const r = found(s); return r.length === 1 && r[0] === e; }) ?? all.at(-1), fit = w => ui5() && now === all.at(-1) && fits(name, w) === 1; return { now, name, press: fit('press'), field: fit('field'), ...around(now) }; };
          window.__apHas = s => found(s).length > 0; window.__apLook = look;
          let seen = new Map(), typed, drop, first; const hold = e => { if (e?.matches && !page(e) && !seen.has(e)) seen.set(e, look(e)); return e; };
          const writes = e => e.isContentEditable || e.matches('input:not([type=checkbox], [type=radio], [type=file], [type=button], [type=submit], [type=reset], [type=image]), textarea'), listed = b => b.matches('.sapMSlt') ? b : b.querySelector('input') ?? b;
          let sent; window.__apFlush = null;
          const send = (kind, e, o) => { const { press, field, ...l } = seen.get(e) ?? look(e); if (!/^(fill|secret|pick)$/.test(kind)) settle(e); sent = window.__ap(JSON.stringify({ kind, ...l, label: kind === 'click' ? press : field, ui5: ui5(), login: [...document.querySelectorAll('input')].some(x => secret(x) && x.getClientRects().length), ...o })); sent.catch(() => {}); };
          const near = e => { if (!e.isContentEditable) return hit(e); while (e.parentElement?.isContentEditable) e = e.parentElement; return e; };
          const hit = e => ui5() && e.closest('[role=checkbox], [role=switch], [role=radio], .sapMSlt, .sapMGT, .sapUshellTile, li.sapMLIB') || e.closest('button, a, [role=button], [role=menuitem], [role=tab], [role=option], summary, label, input, select, textarea') || e;
          const box = document.createElement('div'); box.style.cssText = 'position:fixed;z-index:2147483647;pointer-events:none;border:2.5px solid #3f7dff;border-radius:6px;background:#3f7dff22;display:none';
          on('mousemove', ev => { if (!box.isConnected) document.documentElement.append(box); const r = near(ev.composedPath()[0]).getBoundingClientRect(); Object.assign(box.style, { display: 'block', left: r.x - 3 + 'px', top: r.y - 3 + 'px', width: r.width + 6 + 'px', height: r.height + 6 + 'px' }); });
          document.addEventListener('mouseleave', () => box.style.display = 'none');
          if (window.__apMode === 'pick') {
            for (const n of ['pointerdown', 'mousedown', 'pointerup', 'mouseup', 'click']) on(n, ev => { if (!ev.ctrlKey) return; ev.preventDefault(); ev.stopImmediatePropagation(); if (n === 'click') send('pick', near(ev.composedPath()[0])); });
            return;
          }
          for (const n of ['pointerdown', 'keydown']) on(n, ev => {
            const at = ev.composedPath()[0]; if (!at.matches || n === 'keydown' && writes(at) && !ev.ctrlKey && !/^(Enter|Escape|F\d+)$/.test(ev.key)) return;
            seen = new Map([...seen].filter(([e]) => e === typed || drop && e === listed(drop))); const e = hold(near(at)); if (e.tagName === 'LABEL') hold(e.control);
          });
          on('beforeinput', ev => { const e = ev.composedPath()[0]; if (e !== typed) { seen.delete(e); hold(e); } });
          // A tab that the page closes itself closes that way while the flow runs, too.
          const shut = window.close; window.close = function () { if (window.__apRun === me) window.__ap('{"kind":"shut"}').catch(() => {}); return shut.call(window); };
          let opened = false; // a button of the page opened the choice of a file
          // "change" only comes when the field is left, never for editable text. So what was typed last is kept in mind.
          // The same text is reported once, unless it was typed again.
          const told = new WeakMap(), now = e => e.isContentEditable ? e.innerText : e.value;
          const put = (e, v = now(e)) => { if (told.get(e) === v || e.isContentEditable && !v.trim()) return; told.set(e, v); if (secret(e)) send('secret', e); else send('fill', e, { value: v }); };
          const flush = v => { answer(); const e = typed; typed = null; if (e) put(e, v); };
          // In a text of several lines Enter is a new line or a command. What the page makes of it tells.
          let asked; const answer = () => {
            const a = asked; asked = null; if (!a) return; const { e, v, ev } = a, n = now(e), lines = s => s.split('\n').length;
            if (!(v.trim() && !n.trim() || ev.defaultPrevented && lines(n) <= lines(v))) return;
            if (typed === e) { typed = null; put(e, v); } send(ev.shiftKey ? 'key' : 'enter', near(e), ev.shiftKey ? { value: 'Shift+Enter' } : {});
          };
          on('keyup', ev => { if (ev.key === 'Enter') setTimeout(answer); }); on('pagehide', () => answer()); for (const n of ['keydown', 'pointerdown']) on(n, () => answer());
          // What was typed comes before the click that may use it, also when the focus stays in the field or the page has emptied it as the button went down.
          let held; const settle = e => { const h = held; held = null; if (typed && typed !== e) flush(h?.e === typed ? h.v : undefined); try { for (const w of pages(top)) if (w !== window) w.__apFlush?.(); } catch { /* a page of another site */ } };
          on('pointerdown', () => held = typed && { e: typed, v: now(typed) });
          on('pointerup', () => setTimeout(() => { if (held && typed === held.e && !held.e.matches(':focus')) flush(); held = null; }));
          on('input', ev => { const e = ev.composedPath()[0]; if (ev.isTrusted && (e.isContentEditable || e.matches?.('input:not([type=checkbox], [type=radio], [type=file]), textarea'))) { hold(e); typed = e; told.delete(e); } });
          on('focusout', () => { if (!held || typed !== held.e || now(typed) === held.v) flush(); /* else the click decides */ }); window.__apFlush = () => { flush(); return sent; };
          // Enter in a field also "clicks" the submit button. The key alone repeats that already.
          let enter = false; on('keyup', () => enter = false);
          // A list of Fiori opens in a place of its own. The choice belongs to the field that opened it.
          const choice = ev => {
            const at = ev.composedPath()[0], box = at.closest?.('.sapMSlt, .sapMComboBoxBase'), item = at.closest?.('[role=option], .sapMSelectListItem');
            if (box && (box.matches('.sapMSlt') || at.closest('.sapMInputBaseIconContainer'))) { drop = box; seen.delete(listed(box)); hold(listed(box)); return true; }
            const list = item && !item.closest('.sapMTokenizer') && (drop?.isConnected ? drop : typed?.closest?.('.sapMComboBoxBase'));
            if (list) { typed = null; send('select', listed(list), { value: text(item.querySelector('.sapMSLITitleOnly, .sapMSLITitle, .sapMSelectListFirstCell') ?? item) }); return true; }
            return item && !!typed; // a suggestion ends up in the field, which is read when it is left
          };
          let turned;
          for (const n of ['click', 'dblclick']) on(n, ev => { const at = ev.composedPath()[0]; if (!ev.isTrusted) { opened ||= at.matches?.('input[type=file]'); return; } opened = false; if (enter && ev.detail === 0) return; if (ui5() && (n === 'dblclick' || choice(ev))) return; const e = near(at); if (page(e)) return; if (ev.detail > 1 && first?.[0] === e) seen.set(...first); else if (n === 'dblclick') return; else first = [hold(e), seen.get(e)]; if (ui5() && e.matches('[role=checkbox], [role=switch]')) { if (e.getAttribute('aria-disabled') !== 'true') send('check', e, { on: e.getAttribute('aria-checked') !== 'true' /* it turns right after this */ }); return; } if (e.matches('input[type=checkbox], input[type=radio]')) { const on = e.checked; turned = null; setTimeout(() => { if (!e.isConnected && turned !== e && !ev.defaultPrevented) send(e.type === 'radio' ? 'click' : 'check', e, { on }); }); /* removed by its own click, it reports no change */ } if (e.matches('select, textarea, option') || e.tagName === 'LABEL' && e.control || e.matches('input') && !['button', 'submit', 'reset', 'image'].includes(e.type)) return; send(n, e); });
          const changed = ev => { const e = ev.composedPath()[0]; if (!e.matches) return; turned = e; if (e === typed) typed = null; if (e.matches('input') && e.closest('[role=checkbox], [role=switch], [role=radio]:not(input)')) return; if (e.matches('input[type=checkbox]')) send('check', e, { on: e.checked }); else if (e.matches('input[type=radio]')) send('click', e); else if (e.matches('select')) send('select', e, { value: [...e.selectedOptions].map(x => x.label).join('\n') }); else if (e.matches('input[type=file]')) { if (e.files.length) send('upload', e, { value: [...e.files].map(f => f.name).join('\n'), opened }); opened = false; } else if (e.matches('input, textarea')) put(e); };
          // Only menus of the page itself. The one of the browser would stay open and is of no use to a flow.
          on('contextmenu', ev => { const e = near(ev.composedPath()[0]); if (ev.isTrusted && !page(e)) setTimeout(() => { if (ev.defaultPrevented) send('right', e); }); });
          // "change" does not leave a component, so each one that is used gets a listener of its own.
          on('change', changed); const inner = new WeakSet();
          for (const n of ['pointerdown', 'focusin', 'keydown']) on(n, ev => { for (const r of ev.composedPath()) if (r instanceof ShadowRoot && !inner.has(r)) { inner.add(r); r.addEventListener('change', ev => { if (window.__apRun === me) changed(ev); }, true); } });
          // Keys that command the page. What only edits the text shows in the text itself.
          const command = (ev, e) => {
            const k = ev.key.length === 1 ? ev.key.toLowerCase() : ev.key, ctrl = ev.ctrlKey && !ev.altKey, field = e.isContentEditable || e.matches('input, textarea');
            if (ev.repeat || ev.altKey || !/^(Escape|F\d+)$/.test(k) && !(ctrl && (k === 'Enter' || /^[a-z0-9]$/.test(k) && !'acvx'.includes(k) && !(field && 'zy'.includes(k))))) return;
            flush(); const at = e.isContentEditable ? near(e) : e, key = () => send('key', at, { value: (ctrl ? 'Control+' : '') + (ev.shiftKey ? 'Shift+' : '') + k });
            if (k === 'F5' || ctrl && k === 'r') setTimeout(() => ev.defaultPrevented ? key() : send('reload', at)); else key();
          };
          on('keydown', ev => { const e = ev.composedPath()[0]; if (!ev.isTrusted || !e.matches) return; if (ev.ctrlKey || ev.key !== 'Enter') { command(ev, e); return; } if (e.matches('input')) { typed = null; if (!['checkbox', 'radio', 'button', 'submit'].includes(e.type)) put(e); send('enter', e); enter = true; } else if (writes(e) && !ev.isComposing) { asked = { e, v: now(e), ev }; setTimeout(made, 0, ev); } });
          // At once if possible, because the page may be about to leave. Only editors may still be adding the line.
          const made = ev => { if (window.__apRun === me && ev.defaultPrevented && ev === asked?.ev && !asked.e.isContentEditable) answer(); }; window.addEventListener('keydown', made);
        })();
        """.Replace("FITS", SapWebActions.Fits);

    static async Task<(BrowserRef B, bool Started)> Browser(string url)
    {
        if (url.Length == 0) return (await BrowserRef.Attach("edge", ""), false);
        return (await BrowserRef.Launch("edge", url, false, false, default), true);
    }
    internal static async Task Listen(IBrowserContext ctx, string mode, Func<IFrame, JsonElement, Task> got, Action<JsonElement, JsonElement>? asked = null)
    {
        var script = $"window.__apMode = '{mode}'; window.__apNext = '{Guid.NewGuid():N}';\n" + Script;
        async Task Hook(IPage p)
        {
            p.Dialog += (_, _) => { }; // with nobody listening, Playwright answers every question with "Cancel"
            try
            {
                if (asked is not null)
                {
                    var s = await ctx.NewCDPSessionAsync(p); JsonElement? q = null;
                    s.Event("Page.javascriptDialogOpening").OnEvent += (_, e) => q = e;
                    s.Event("Page.javascriptDialogClosed").OnEvent += (_, e) => { if (q is { } o && e is { } a) asked(o, a); };
                    await s.SendAsync("Page.enable");
                }
                await p.ExposeBindingAsync("__ap", async (BindingSource s, string j) => { await got(s.Frame, JsonDocument.Parse(j).RootElement); return true; });
                await p.AddInitScriptAsync(script);
                foreach (var f in p.Frames) try { await f.EvaluateAsync("() => {" + script + "}"); } catch (PlaywrightException) { /* frame just went away */ }
            }
            catch (PlaywrightException) { /* tab closed meanwhile */ }
        }
        ctx.Page += (_, p) => _ = Hook(p);
        foreach (var p in ctx.Pages) await Hook(p);
    }
    /// <summary>Keeps how a question of the page was answered.</summary>
    internal static Action<JsonElement, JsonElement> Asked(Take take) => (q, a) =>
    {
        var type = q.GetProperty("type").GetString(); var yes = a.GetProperty("result").GetBoolean();
        if (type is not ("confirm" or "prompt")) return;
        if (!take.Answer(yes)) take.Add("flow.comment", "text", L.T("Diese Rückfrage wurde anders beantwortet als die davor. Ein Flow beantwortet alle gleich, so wie im ersten Schritt eingestellt.", "This question was answered differently from the one before. A flow answers all of them the same way, as set in the first step."));
        if (yes && type == "prompt" && a.TryGetProperty("userInput", out var u) && u.GetString() != (q.TryGetProperty("defaultPrompt", out var d) ? d.GetString() : "")) take.Add("flow.comment", "text", L.T("Was in die Rückfrage der Seite eingegeben wurde, ist nicht aufgezeichnet. Ein Flow bestätigt dort den vorgegebenen Text.", "What was entered into the question of the page is not recorded. A flow confirms the suggested text there."));
    };
    /// <summary>Takes over what was typed last. Without the rest the frame would keep following the pointer until a reload.</summary>
    internal static async Task Quiet(IBrowserContext ctx)
    {
        foreach (var f in ctx.Pages.SelectMany(p => p.Frames).ToList()) try { await f.EvaluateAsync("async () => { try { await window.__apFlush?.(); } catch { } window.__apRun = ''; document.querySelectorAll('div[style*=\"2147483647\"]').forEach(x => x.remove()); }").WaitAsync(TimeSpan.FromSeconds(3)); } catch (Exception e) when (e is PlaywrightException or TimeoutException) { /* closed meanwhile, or a question of the page is open */ }
    }
    /// <summary>The selector the page found before it reacted. When another page inside the tab has the same element, it also names the embedded page.</summary>
    static async Task<string> Best(IFrame p, JsonElement m)
    {
        var s = m.GetProperty("now").GetString()!;
        return p.ParentFrame is null ? s : m.TryGetProperty("up", out var up) ? string.Join(Into, [.. up.EnumerateArray().Select(x => x.GetString()), s]) : await Inside(p, s);
    }
    const string Into = " >> internal:control=enter-frame >> ";
    /// <summary>The same, asked from here, because pages of different sites do not see each other.</summary>
    static async Task<string> Inside(IFrame p, string s)
    {
        if (p.ParentFrame is not { } up) return s;
        try
        {
            var twice = false;
            foreach (var f in p.Page.Frames) if (f != p) try { twice |= await f.Locator(s).CountAsync() > 0; } catch (PlaywrightException) { }
            return !twice ? s : await Inside(up, await (await p.FrameElementAsync()).EvaluateAsync<string>("e => window.__apLook(e).now") + Into + s);
        }
        catch (PlaywrightException) { return s; /* the embedded page is gone */ }
    }

    public static async Task<UiElement?> PickWeb(string url)
    {
        var (b, _) = await Browser(url);
        await using var __ = b;
        var done = new TaskCompletionSource<UiElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bar = new HintBar(L.T("Im Browser: Strg halten und auf das Element klicken", "In the browser: hold Ctrl and click the element"), (L.T("Abbrechen", "Cancel"), () => done.TrySetResult(null)));
        bar.Show();
        try
        {
            b.Browser.Disconnected += (_, _) => done.TrySetResult(null);
            await Listen(b.Page.Context, "pick", async (p, m) => done.TrySetResult(new() { Name = m.GetProperty("name").GetString()!, Kind = "web", Selector = await Best(p, m) }));
            await b.Page.BringToFrontAsync();
            var r = await done.Task;
            await Quiet(b.Page.Context);
            return r;
        }
        finally { bar.Close(); }
    }

    public static async Task<Recording?> Web(string url, IEnumerable<string> taken, bool fiori = false)
    {
        var take = new Take(taken);
        var (b, started) = await Browser(url);
        await using var __ = b;
        if (started) take.Add(fiori ? "fiori.login" : "browser.launch", "url", Take.Lit(url)); else take.Add("browser.attach");
        var end = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bar = new HintBar(L.T("Aufnahme im Browser läuft", "Recording in the browser"), (L.T("Verwerfen", "Discard"), () => end.TrySetResult(false)), (L.T("Fertig", "Done"), () => end.TrySetResult(true)));
        bar.Show();
        take.Changed += n => bar.Dispatcher.BeginInvoke(() => bar.Text = L.T($"Aufnahme im Browser läuft · {n} Aktionen", $"Recording in the browser · {n} actions"));
        try
        {
            b.Browser.Disconnected += (_, _) => end.TrySetResult(true);
            await Listen(b.Page.Context, "record", Writer(take, b.Page), Asked(take));
            await b.Page.BringToFrontAsync();
            var keep = await end.Task;
            await Quiet(b.Page.Context);
            return keep ? take.Done() : null;
        }
        finally { bar.Close(); }
    }
    /// <summary>Turns what the pages report into steps.</summary>
    internal static Func<IFrame, JsonElement, Task> Writer(Take take, IPage? first = null)
    {
        var gate = new SemaphoreSlim(1); // keeps the order
        var told = false; var tabs = new Dictionary<IPage, string>(); if (first is not null) tabs[first] = "Browser";
        var there = new HashSet<IPage>(first?.Context.Pages ?? []); var left = new List<string>(); var shut = new HashSet<IPage>();
        var from = new System.Collections.Concurrent.ConcurrentDictionary<IPage, Task<IPage?>>(); // asked at once, because the other tab may be closed later
        void Watch(IPage p) => p.Close += async (_, _) =>
        {
            await gate.WaitAsync();
            try
            {
                if (!tabs.TryGetValue(p, out var t)) { left.Add(p.Url); return; }
                await Task.Delay(500); // with the last tab the browser ends, which is no step
                if (!shut.Contains(p) && first!.Context.Pages.Count > 0 && first.Context.Browser?.IsConnected != false) take.Add("browser.closeTab", t == "Browser" ? [] : ["browser", $"%{t}%"]);
            }
            finally { gate.Release(); }
        };
        if (first is not null) { foreach (var p in there) Watch(p); first.Context.Page += (_, p) => { from[p] = p.OpenerAsync(); Watch(p); }; }
        static async Task<string> Title(IPage p) { try { return await p.TitleAsync(); } catch (PlaywrightException) { return ""; } }
        // The first tab is the browser of the first step. Others get a variable of their own when something happens in them.
        async Task<string> Tab(IPage p)
        {
            if (tabs.TryGetValue(p, out var t)) return t;
            if (tabs.Count == 0) return tabs[p] = "Browser";
            tabs[p] = t = "Tab" + (tabs.Count + 1);
            if (await (from.GetValueOrDefault(p) ?? p.OpenerAsync()) is null) { take.AddTab("browser.newTab", "NewTab", t, "url", Take.Lit(p.Url)); return t; }
            var others = new List<string>(left); foreach (var x in p.Context.Pages) if (x != p) { others.Add(x.Url); others.Add(await Title(x)); }
            var url = System.Text.RegularExpressions.Regex.Replace(p.Url, "^https?://", "");
            var names = new[] { url.Split('?', '#')[0], url, await Title(p) }.Where(s => s.Trim().Length > 0 && s != "about:blank").ToList();
            var match = names.FirstOrDefault(s => !others.Any(o => o.Contains(s, StringComparison.OrdinalIgnoreCase)));
            // The step prefers the tab opened last among those not used yet. If that is this one, others may have the same address.
            var fresh = !there.Contains(p); if (fresh && !p.Context.Pages.SkipWhile(x => x != p).Skip(1).Any(x => !tabs.ContainsKey(x))) match ??= names.ElementAtOrDefault(1) ?? names.FirstOrDefault() ?? "";
            if (match is not null) take.AddTab("browser.attach", "Browser", t, ["match", Take.Lit(match), .. fresh ? ["which", "new"] : Array.Empty<string>()]);
            else take.Add("flow.comment", "text", L.T($"Hier ging es in einem neuen Tab weiter, der sich von den anderen nicht unterscheiden lässt. Die Schritte darin brauchen davor „Mit laufendem Browser verbinden“ mit der Ausgabe {t}.", $"The recording went on in a new tab here that cannot be told from the others. Its steps need \"Attach to running browser\" with the output {t} before them."));
            return t;
        }
        return async (p, m) =>
            {
                await gate.WaitAsync();
                try
                {
                    if (m.GetProperty("kind").GetString() == "shut") { shut.Add(p.Page); return; }
                    var tab = await Tab(p.Page);
                    void Add(string action, params string[] kv) => take.Add(action, tab == "Browser" || !action.StartsWith("browser.") && !action.StartsWith("fiori.") ? kv : [.. kv, "browser", $"%{tab}%"]);
                    var ui5 = m.TryGetProperty("ui5", out var u) && u.GetBoolean();
                    // The first step signs in by itself, with a stored credential.
                    if (take.Starts("fiori.login") && m.TryGetProperty("login", out var l) && l.GetBoolean())
                    {
                        if (!told) take.Add("flow.comment", "text", L.T("Anmeldung nicht aufgezeichnet. Im ersten Schritt Zugangsdaten wählen.", "Sign-in not recorded. Choose a credential in the first step."));
                        told = true; return;
                    }
                    var name = m.GetProperty("name").GetString()!; var best = await Best(p, m);
                    if (best == "body") name = L.T("Seite", "Page");
                    // A label outlasts a position, which is all that is left without a fixed id.
                    var label = m.GetProperty("label").GetBoolean();
                    string kind = m.GetProperty("kind").GetString()!, el = label ? Take.Lit(name) : take.Element(name, "web", best), v = m.TryGetProperty("value", out var x) ? Take.Lit(x.GetString()!) : "";
                    if (ui5)
                        switch (kind)
                        {
                            case "click": Add("fiori.press", "element", el); return;
                            case "fill": Add("fiori.fill", "element", el, "text", v); return;
                            case "select": Add("fiori.select", "element", el, "option", v); return;
                            case "check": Add("fiori.check", "element", el, "state", m.GetProperty("on").GetBoolean() ? "on" : "off"); return;
                            case "enter" when take.Enter(el): return;
                        }
                    if (label) el = take.Element(name, "web", best); // the steps below know no labels
                    switch (kind)
                    {
                        case "click": Add("browser.click", "element", el); break;
                        case "dblclick": take.Double(el); break;
                        case "fill": Add("browser.fill", "element", el, "text", v); break;
                        case "select": Add("browser.select", "element", el, "option", v); break;
                        case "check": Add("browser.check", "element", el, "state", m.GetProperty("on").GetBoolean() ? "on" : "off"); break;
                        case "enter": Add("browser.keys", "element", el, "key", "Enter"); break;
                        case "right": Add("browser.click", "element", el, "kind", "right"); break;
                        case "upload":
                            if (m.GetProperty("opened").GetBoolean()) take.Undo("browser.click", "fiori.press"); // else a window to choose a file opens while the flow runs
                            take.Add("flow.comment", "text", L.T("Der Browser verrät nur den Namen der Datei. Im nächsten Schritt den ganzen Pfad eintragen: ", "The browser only tells the name of the file. Enter the full path in the next step: ") + v.Replace("\n", ", "));
                            Add("browser.upload", "element", el, "file", v); break;
                        case "key": Add("browser.keys", "element", el, "key", v); break;
                        case "reload": Add("browser.goto", "action", "reload"); break;
                        case "secret": take.Add("flow.comment", "text", L.T("Kennwort nicht aufgezeichnet. Zugangsdaten anlegen und hier einsetzen.", "Password not recorded. Create a credential and use it here.")); Add("browser.fill", "element", el, "text", ""); break;
                    }
                }
                finally { gate.Release(); }
            };
    }
}
