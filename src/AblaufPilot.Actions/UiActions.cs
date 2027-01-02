using System.Drawing;
using System.Text.RegularExpressions;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace AblaufPilot.Actions;

static class UiActions
{
    static ActionDef Win(this ActionDef a) => a.P("window", "element", "Fenster (Element, Titel oder %Window%)", "Window (element, title or %Window%)", true);
    static ActionDef El(this ActionDef a) => a.P("element", "element", "UI-Element", "UI element", true).Num("timeout", "Höchstens warten (s)", "Wait at most (s)", "10");

    static List<AutomationElement> FindAll(Ctx c, string p, bool window, bool hidden = false)
    {
        var v = c.Value(p);
        if (v is WindowRef w) return Uia.From(w.Handle) is { } known ? [known] : [];
        var name = Val.Raw(v);
        var e = c.Runner.Element(name);
        if (e.Kind == "sap") throw new FlowException(L.T($"„{name}“ ist ein SAP-Feld. Dafür die Aktionen unter „SAP GUI“ verwenden.", $"\"{name}\" is an SAP field. Use the actions under \"SAP GUI\" for it."));
        if (e.Kind == "web") throw new FlowException(L.T($"„{name}“ ist ein Web-Element. Dafür die Browser-Aktionen verwenden.", $"\"{name}\" is a web element. Use the browser actions for it."));
        if (e.Kind == "raw" && window && !Selector.IsSelector(name))
        {
            if (string.IsNullOrWhiteSpace(name)) throw new FlowException(L.T("Der Fenstertitel besteht nur aus Leerzeichen. So wäre fast jedes Fenster gemeint.", "The window title consists of spaces only. That could mean almost any window."));
            var rx = new Regex("^" + Regex.Escape(name).Replace(@"\*", ".*") + "$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            var all = Native.TopWindows(hidden).Select(h => (H: h, Title: Native.Title(h))).ToList();
            var hits = all.Where(x => rx.IsMatch(x.Title)).ToList();
            if (hits.Count == 0) hits = all.Where(x => x.Title.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
            return hits.Select(x => Uia.From(x.H)).OfType<AutomationElement>().ToList();
        }
        if (e.Kind == "raw" && !name.Contains('[')) throw new FlowException(L.T($"Das UI-Element „{name}“ gibt es in diesem Flow nicht.", $"This flow has no UI element \"{name}\"."));
        var s = Selector.Parse(e.Selector);
        if (window && s.Levels.Count > 1) s.Levels.RemoveRange(1, s.Levels.Count - 1);
        return s.FindAll(hidden);
    }

    static async Task<AutomationElement> Need(Ctx c, string p = "element", bool window = false, bool hidden = false)
    {
        AutomationElement? e = null;
        var secs = window ? 10 : Math.Max(0.1, c.Num("timeout"));
        var n = 0;
        // Looking for an entry outside the visible part takes longer, so not every time.
        bool Find() => (e = FindAll(c, p, window, hidden).FirstOrDefault()) is not null || !window && n++ % 8 == 0 && c.Runner.Element(Val.Raw(c.Value(p))) is { Kind: not ("sap" or "web") } x && Selector.Parse(x.Selector).Reveal() && (e = FindAll(c, p, window, hidden).FirstOrDefault()) is not null;
        if (!await c.Until(() => Task.FromResult(Find()), secs, 250))
            throw new FlowException(L.T($"{(window ? "Fenster" : "UI-Element")} „{Val.Short(c.Value(p))}“ wurde nicht gefunden.", $"{(window ? "Window" : "UI element")} \"{Val.Short(c.Value(p))}\" was not found."));
        return e!;
    }
    static bool Enabled(AutomationElement e) => !e.Properties.IsEnabled.TryGetValue(out var on) || on;
    static FlowException Off(string name) => new(L.T($"„{name}“ ist deaktiviert und lässt sich gerade nicht bedienen. Vielleicht ist davor noch ein anderes Fenster offen.", $"\"{name}\" is disabled and cannot be used right now. Another window may still be open in front of it."));
    /// <summary>An element that can be used; a disabled one gets the same time to become ready.</summary>
    static async Task<AutomationElement> Ready(Ctx c)
    {
        var e = await Need(c);
        return await c.Until(() => Task.FromResult(Enabled(e)), Math.Max(0.1, c.Num("timeout"))) ? e : throw Off(Val.Short(c.Value("element")));
    }
    static async Task<WindowRef> NeedWindow(Ctx c, bool hidden = false) => c.Value("window") as WindowRef ?? new((await Need(c, "window", true, hidden)).Properties.NativeWindowHandle.Value);

    static void Front(AutomationElement e)
    {
        var walker = Uia.Automation.TreeWalkerFactory.GetControlViewWalker();
        for (var x = e; x is not null; x = walker.GetParent(x))
            if (x.Properties.ControlType.ValueOrDefault == ControlType.Window && x.Properties.NativeWindowHandle.ValueOrDefault is var h and not 0) { Focus(h); return; }
    }
    internal static void Focus(nint h)
    {
        if (Native.IsIconic(h)) Native.ShowWindow(h, 9);
        if (Native.GetForegroundWindow() == h) return;
        // Windows only lets a process that just received input change the foreground window.
        Native.Tap(0x12);
        Native.SetForegroundWindow(h);
        Thread.Sleep(60);
    }
    /// <summary>For own windows: on a locked screen Windows refuses the key press, and the window waits there until someone comes back.</summary>
    internal static void Raise(nint h) { try { Focus(h); } catch (FlowException) { Native.SetForegroundWindow(h); } }
    /// <summary>Whether the mouse meets the element at this point. Another one may lie above it, or it is scrolled out of view.</summary>
    internal static bool Meets(AutomationElement e, Point p)
    {
        AutomationElement? hit;
        try { hit = Uia.At(p); } catch (Exception x) when (Uia.Gone(x)) { return true; } // the program does not say
        return hit is null || Meets(e, p, hit);
    }
    internal static bool Meets(AutomationElement e, Point p, AutomationElement hit)
    {
        var walker = Uia.Automation.TreeWalkerFactory.GetControlViewWalker();
        for (var x = hit; x is not null; x = walker.GetParent(x)) if (x.Equals(e)) return true;
        // Some programs only name the area around it. Then the point must lie inside all areas in between.
        for (var x = walker.GetParent(e); x is not null && x.BoundingRectangle.Contains(p); x = walker.GetParent(x)) if (x.Equals(hit)) return true;
        // Other programs name what lies beside the scroll bar. Windows itself knows better.
        for (var x = e; x is not null && x.Properties.NativeWindowHandle.ValueOrDefault == 0; x = walker.GetParent(x))
            if (x.Properties.ControlType.ValueOrDefault == ControlType.ScrollBar) { if (Native.OnScrollBar(Window(x), p)) return true; break; }
        // Some programs show the same area twice, for example a browser with a window of its own for the page.
        return hit.Properties.BoundingRectangle.ValueOrDefault == e.BoundingRectangle && Window(e) is var mine && Window(hit) is var other && (mine == other || Native.IsChild(mine, other));
    }
    /// <summary>The window of Windows an element lies in.</summary>
    static nint Window(AutomationElement e)
    {
        var walker = Uia.Automation.TreeWalkerFactory.GetControlViewWalker();
        for (var x = e; x is not null; x = walker.GetParent(x)) if (x.Properties.NativeWindowHandle.ValueOrDefault is var h and not 0) return h;
        return 0;
    }
    /// <summary>A point where the mouse meets the element, scrolled into view if needed.</summary>
    static async Task<Point> Center(Ctx c, AutomationElement e)
    {
        for (var i = 0; ; i++)
        {
            if (e.TryGetClickablePoint(out var p) && Native.Screen.Contains(p) && Meets(e, p)) return p;
            var r = e.BoundingRectangle; p = new(r.X + r.Width / 2, r.Y + r.Height / 2);
            if (!r.IsEmpty && Native.Screen.Contains(p) && Meets(e, p)) return p;
            if (i == 12) throw new FlowException(L.T($"„{Selector.Describe(e)}“ ist nicht zu sehen oder verdeckt, die Maus würde etwas anderes treffen.", $"\"{Selector.Describe(e)}\" is out of view or covered, the mouse would hit something else."));
            try
            {
                if (i == 0 && e.Patterns.ScrollItem.IsSupported) e.Patterns.ScrollItem.Pattern.ScrollIntoView();
                else if (i == 2 && e.Properties.IsKeyboardFocusable.ValueOrDefault) e.Focus(); // WinForms scrolls to what has the focus
            }
            catch (Exception x) when (Uia.Gone(x) || x is InvalidOperationException) { }
            await Task.Delay(100, c.Ct);
        }
    }
    static string Name(AutomationElement e) => e.Properties.Name.ValueOrDefault ?? "";
    /// <summary>A text field of Windows only shows a line break made of two characters.</summary>
    static string Breaks(AutomationElement e, string t) => e.Properties.NativeWindowHandle.ValueOrDefault is var h and not 0 && Native.IsMultiline(h) ? t.ReplaceLineEndings("\r\n") : t;
    static bool Secret(AutomationElement e) => e.Properties.IsPassword.ValueOrDefault;
    static string TextOf(AutomationElement e)
    {
        if (Secret(e)) throw new FlowException(L.T("Windows gibt den Inhalt eines Kennwortfelds nicht heraus.", "Windows does not reveal the content of a password field."));
        var type = e.Properties.ControlType.ValueOrDefault;
        // A data grid of WinForms writes "(null)" for an empty cell.
        if (e.Patterns.Value.IsSupported) return e.Patterns.Value.Pattern.Value.ValueOrDefault is { } v && !(type == ControlType.DataItem && v.Equals("(null)", StringComparison.OrdinalIgnoreCase) && e.Properties.FrameworkId.ValueOrDefault == "WinForm") ? v : "";
        if (e.Patterns.Text.IsSupported) return e.Patterns.Text.Pattern.DocumentRange.GetText(-1);
        if (type == ControlType.ComboBox && e.Patterns.Selection.IsSupported) return string.Join("\n", (e.Patterns.Selection.Pattern.Selection.ValueOrDefault ?? []).Select(Name));
        return type is ControlType.Slider or ControlType.ProgressBar or ControlType.Spinner && e.Patterns.RangeValue.IsSupported ? Val.ToText(e.Patterns.RangeValue.Pattern.Value.ValueOrDefault) : Name(e);
    }

    /// <summary>Which entry a part of a menu path means: the one with this name, also without dots and shortcut, else the only one that begins with it. -1 when there is none.</summary>
    internal static int MenuEntry(string[] names, string part)
    {
        static string Bare(string s) => s.Split('\t')[0].TrimEnd('.', '…', ' ');
        const StringComparison ic = StringComparison.OrdinalIgnoreCase;
        var at = Array.FindIndex(names, n => n.Equals(part, ic));
        if (at < 0) at = Array.FindIndex(names, n => Bare(n).Equals(Bare(part), ic));
        if (at >= 0) return at;
        var some = names.Where(n => n.StartsWith(part, ic)).Select(Bare).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (some.Count > 1) throw new FlowException(L.T($"„{part}“ passt auf mehrere Menüeinträge: {string.Join(", ", some)}. Schreib den Eintrag aus.", $"\"{part}\" matches several menu items: {string.Join(", ", some)}. Write the full name."));
        return Array.FindIndex(names, n => n.StartsWith(part, ic));
    }

    const int MostItems = 10000;
    /// <summary>All entries of a list. Programs often create only the visible ones, and hand out the others one after the other.</summary>
    static List<AutomationElement> Items(Ctx c, AutomationElement e)
    {
        var seen = e.FindAllDescendants(f => f.ByControlType(ControlType.ListItem).Or(f.ByControlType(ControlType.TreeItem)).Or(f.ByControlType(ControlType.DataItem))).ToList();
        if (!e.Patterns.ItemContainer.IsSupported || seen.Any(x => x.Properties.ControlType.ValueOrDefault == ControlType.TreeItem)) return seen;
        AutomationElement? Next(AutomationElement? after) => e.Patterns.ItemContainer.Pattern.FindItemByProperty(after!, null!, null!);
        AutomationElement? x;
        try { x = Next(null); } catch (Exception y) when (Uia.Gone(y)) { return seen; }
        var all = new List<AutomationElement>(); var ids = new HashSet<string>();
        for (; x is not null && ids.Add(string.Join('.', x.Properties.RuntimeId.ValueOrDefault ?? [])); x = Next(x))
        {
            c.Ct.ThrowIfCancellationRequested();
            if (all.Count == MostItems) throw new FlowException(L.T($"Die Liste hat mehr als {MostItems} Einträge. Grenz sie im Programm ein, etwa mit einem Filter.", $"The list has more than {MostItems} items. Narrow it down in the program, for example with a filter."));
            all.Add(x);
        }
        if (all.Count <= seen.Count) all = seen;
        if (seen.Count > 0 && seen[0].Properties.SizeOfSet.TryGetValue(out var size) && size > all.Count) c.Log(L.T($"Das Programm nennt nur {all.Count} von {size} Einträgen. Gleich lautende lassen sich nicht unterscheiden.", $"The program only reports {all.Count} of {size} items. Items with the same text cannot be told apart."), "warn");
        return all;
    }

    /// <summary>The text of an entry. Some programs only know it once the entry is created.</summary>
    static string Entry(AutomationElement x)
    {
        if (Name(x).Length == 0 && x.Patterns.VirtualizedItem.IsSupported) x.Patterns.VirtualizedItem.Pattern.Realize();
        return Name(x);
    }

    static async Task Click(Ctx c, AutomationElement e, string kind)
    {
        Front(e);
        var p = await Center(c, e);
        await Native.MoveTo(p.X, p.Y, false, c.Ct);
        await Task.Delay(30, c.Ct);
        await Native.Click(kind is "right" or "middle" ? kind : "left", kind == "double" ? 2 : 1, c.Ct);
    }

    public static void Register(Registry r)
    {
        var g = r.Group("window", "Fenster", "Windows", "app-window");
        g.Add("get", "Fenster holen", "Get window").Win().Bool("focus", "In den Vordergrund", "Bring to front", true).Out("Window", "Fenster", "Window").Do(async c => { var w = await NeedWindow(c); if (c.Bool("focus")) Focus(w.Handle); c.Out("Window", w); });
        g.Add("active", "Aktives Fenster holen", "Get active window").Out("Window", "Fenster", "Window").Do(c => c.Out("Window", WindowRef.From(Native.GetForegroundWindow())));
        g.Add("focus", "Fenster aktivieren", "Focus window").Win().Do(async c => Focus((await NeedWindow(c)).Handle));
        g.Add("state", "Fensterzustand setzen", "Set window state").Win().Enum("state", "Zustand", "State", "9|Wiederherstellen|Restored", "3|Maximieren|Maximized", "6|Minimieren|Minimized").Do(async c => { Native.ShowWindow((await NeedWindow(c)).Handle, c.Int("state")); });
        g.Add("visibility", "Fenster ein-/ausblenden", "Set window visibility").Win().Enum("state", "Zustand", "State", "5|Einblenden|Visible", "0|Ausblenden|Hidden").Do(async c => { var s = c.Int("state"); Native.ShowWindow((await NeedWindow(c, s != 0)).Handle, s); });
        g.Add("move", "Fenster verschieben", "Move window").Win().Num("x", "X", "X", "0").Num("y", "Y", "Y", "0").Do(async c => { Native.Place((await NeedWindow(c)).Handle, (c.Int("x"), c.Int("y")), null); });
        g.Add("resize", "Fenstergröße ändern", "Resize window").Win().Num("width", "Breite", "Width", "1200").Num("height", "Höhe", "Height", "800").Do(async c => { Native.Place((await NeedWindow(c)).Handle, null, (c.Int("width"), c.Int("height"))); });
        g.Add("close", "Fenster schließen", "Close window").Win().Do(async c => { Native.PostMessage((await NeedWindow(c)).Handle, 0x10, 0, 0); });
        string[] states = ["open|Ist geöffnet|Is open", "closed|Ist nicht geöffnet|Is not open", "focused|Ist im Vordergrund|Is focused"];
        static bool WinState(Ctx c)
        {
            var l = FindAll(c, "window", true);
            return c.Text("state") switch { "closed" => l.Count == 0, "focused" => Native.GetForegroundWindow() is var front && l.Any(x => { try { return x.Properties.NativeWindowHandle.ValueOrDefault == front; } catch (Exception e) when (Uia.Gone(e)) { return false; } }), _ => l.Count > 0 };
        }
        g.Add("if", "Wenn Fenster", "If window", Shape.If).Win().Enum("state", "Prüfen", "Check", states).If(WinState);
        g.Add("wait", "Auf Fenster warten", "Wait for window").Win().Enum("state", "Bis es", "Until it", states).Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30").Do(c => c.WaitFor(() => Task.FromResult(WinState(c)), c.Num("timeout"), 300));

        g = r.Group("ui", "UI-Automation", "UI automation", "mouse-pointer-click");
        g.Add("click", "UI-Element anklicken", "Click UI element").El().Enum("kind", "Klickart", "Click type", "left|Linksklick|Left click", "double|Doppelklick|Double click", "right|Rechtsklick|Right click", "middle|Mittelklick|Middle click", "invoke|Auslösen ohne Maus|Invoke without mouse").Do(async c =>
        {
            var e = c.Text("kind") is "right" or "middle" ? await Need(c) : await Ready(c);
            if (c.Text("kind") != "invoke") { await Click(c, e, c.Text("kind")); return; }
            if (e.Patterns.Invoke.IsSupported) e.Patterns.Invoke.Pattern.Invoke();
            else if (e.Patterns.SelectionItem.IsSupported) e.Patterns.SelectionItem.Pattern.Select();
            else if (e.Patterns.Toggle.IsSupported) e.Patterns.Toggle.Pattern.Toggle();
            else if (e.Patterns.LegacyIAccessible.IsSupported) e.Patterns.LegacyIAccessible.Pattern.DoDefaultAction();
            else throw new FlowException(L.T("Dieses Element lässt sich nur mit der Maus anklicken.", "This element can only be clicked with the mouse."));
        });
        g.Add("press", "Schaltfläche drücken", "Press button").El().Do(async c => { var e = await Ready(c); if (e.Patterns.Invoke.IsSupported) e.Patterns.Invoke.Pattern.Invoke(); else await Click(c, e, "left"); });
        g.Add("setText", "Textfeld ausfüllen", "Populate text field").El().Multi("text", "Text", "Text").Enum("mode", "Vorhandener Text", "Existing text", "replace|Ersetzen|Replace", "append|Anhängen|Append").Bool("type", "Tastatureingabe nachahmen", "Simulate typing").Do(async c =>
        {
            var e = await Ready(c); var t = c.Text("text"); var app = c.Text("mode") == "append";
            if (e.Properties.ControlType.ValueOrDefault == ControlType.Edit && e.Patterns.Value.IsSupported && e.Patterns.Value.Pattern.IsReadOnly.ValueOrDefault) throw new FlowException(L.T($"„{Val.Short(c.Value("element"))}“ ist schreibgeschützt.", $"\"{Val.Short(c.Value("element"))}\" is read-only."));
            if (!c.Bool("type") && e.Patterns.Value.IsSupported && !e.Patterns.Value.Pattern.IsReadOnly.ValueOrDefault)
            {
                if (app && Secret(e)) throw new FlowException(L.T("An den Inhalt eines Kennwortfelds lässt sich so nichts anhängen. Schalte „Tastatureingabe nachahmen“ ein.", "Text cannot be appended to a password field this way. Turn on \"Simulate typing\"."));
                e.Patterns.Value.Pattern.SetValue(Breaks(e, app ? TextOf(e) + t : t)); return;
            }
            Front(e); e.Focus(); await Task.Delay(50, c.Ct);
            await Native.Press(app ? [0x11, 0x23] : [0x11, 'A'], c.Ct);
            if (!app && t.Length == 0) await Native.Press([0x2E], c.Ct);
            await Native.SendKeys(t.Replace("{", "{{").Replace("}", "}}"), 5, c.Ct);
        });
        g.Add("focus", "Element fokussieren", "Focus UI element").El().Do(async c => { var e = await Need(c); Front(e); e.Focus(); });
        g.Add("check", "Kontrollkästchen setzen", "Set checkbox state").El().Enum("state", "Zustand", "State", "on|Angehakt|Checked", "off|Nicht angehakt|Unchecked").Do(async c =>
        {
            var e = await Ready(c);
            if (!e.Patterns.Toggle.IsSupported) throw new FlowException(L.T("Das ist kein Kontrollkästchen.", "This is not a checkbox."));
            var want = c.Text("state") == "on" ? ToggleState.On : ToggleState.Off;
            for (var i = 0; i < 3 && e.Patterns.Toggle.Pattern.ToggleState.Value != want; i++) e.Patterns.Toggle.Pattern.Toggle();
        });
        g.Add("radio", "Optionsfeld auswählen", "Select radio button").El().Do(async c => { var e = await Ready(c); if (e.Patterns.SelectionItem.IsSupported) e.Patterns.SelectionItem.Pattern.Select(); else await Click(c, e, "left"); });
        g.Add("select", "Auswahlliste setzen", "Set drop-down list value").El().Enum("by", "Auswählen nach", "Select by", "text|Text|Text", "index|Position|Index").Text("value", "Eintrag", "Item", true).Do(async c =>
        {
            var e = await Ready(c); var v = c.Text("value");
            AutomationElement? it; string names;
            if (e.Patterns.ExpandCollapse.IsSupported) { e.Patterns.ExpandCollapse.Pattern.Expand(); await Task.Delay(150, c.Ct); }
            try
            {
                var items = Items(c, e).Select(x => (El: x, Name: Entry(x))).ToList();
                // Old programs do not tell their entries here, but Windows knows them.
                var h = e.Properties.NativeWindowHandle.ValueOrDefault; var all = items.Count > 0 ? [.. items.Select(x => x.Name)] : Native.ComboEntries(h);
                var at = c.Text("by") == "index" ? c.Int("value") : all.FindIndex(x => x.Equals(v, StringComparison.OrdinalIgnoreCase)) is >= 0 and var same ? same : all.FindIndex(x => x.Contains(v, StringComparison.OrdinalIgnoreCase));
                if (items.Count == 0 && at >= 0 && at < all.Count) { Native.ComboChoose(h, at); return; }
                it = items.ElementAtOrDefault(at).El;
                names = string.Join(", ", all.Take(20));
                if (it is not null && it.Patterns.VirtualizedItem.IsSupported) it.Patterns.VirtualizedItem.Pattern.Realize();
                it?.Patterns.SelectionItem.Pattern.Select();
            }
            finally { if (e.Patterns.ExpandCollapse.IsSupported) e.Patterns.ExpandCollapse.Pattern.Collapse(); }
            if (it is null) throw new FlowException(L.T($"Eintrag „{v}“ gibt es nicht. Vorhanden: {names}", $"Item \"{v}\" does not exist. Available: {names}"));
        });
        g.Add("tab", "Registerkarte auswählen", "Select tab").El().Do(async c => { var e = await Ready(c); if (e.Patterns.SelectionItem.IsSupported) e.Patterns.SelectionItem.Pattern.Select(); else await Click(c, e, "left"); });
        g.Add("menu", "Menüeintrag auswählen", "Select menu option").Win().Text("path", "Menüpfad, z. B. Datei > Speichern", "Menu path, e.g. File > Save", true).Do(async c =>
        {
            var w = (await NeedWindow(c)).Element; Focus(w.Properties.NativeWindowHandle.Value);
            var open = new Stack<AutomationElement>();
            try
            {
                foreach (var part in c.Text("path").Split('>', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    AutomationElement? m = null;
                    IEnumerable<AutomationElement> Items(AutomationElement x) => x.FindAllDescendants(f => f.ByControlType(ControlType.MenuItem));
                    await c.Until(() =>
                    {
                        var all = Items(w).Concat(Uia.Desktop.FindAllChildren(f => f.ByControlType(ControlType.Menu)).SelectMany(Items)).ToList();
                        m = MenuEntry([.. all.Select(Name)], part) is >= 0 and var i ? all[i] : null;
                        return Task.FromResult(m is not null);
                    }, 5);
                    if (m is null) throw new FlowException(L.T($"Menüeintrag „{part}“ gibt es nicht.", $"Menu item \"{part}\" does not exist."));
                    if (!Enabled(m)) throw Off(part);
                    if (m.Patterns.ExpandCollapse.IsSupported && m.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault != ExpandCollapseState.LeafNode) { open.Push(m); m.Patterns.ExpandCollapse.Pattern.Expand(); }
                    else if (m.Patterns.Invoke.IsSupported) m.Patterns.Invoke.Pattern.Invoke();
                    else await Click(c, m, "left");
                    await Task.Delay(120, c.Ct);
                }
            }
            catch
            {
                // An open menu would swallow the keys of the next steps.
                while (open.TryPop(out var x)) try { x.Patterns.ExpandCollapse.Pattern.Collapse(); } catch (Exception e) when (Uia.Gone(e) || e is InvalidOperationException) { /* closed already */ }
                throw;
            }
        });
        g.Add("expand", "Baumknoten auf-/zuklappen", "Expand/collapse tree node").El().Enum("state", "Aktion", "Action", "expand|Aufklappen|Expand", "collapse|Zuklappen|Collapse").Do(async c =>
        {
            var p = (await Need(c)).Patterns.ExpandCollapse;
            if (!p.IsSupported) throw new FlowException(L.T("Dieses Element lässt sich nicht aufklappen.", "This element cannot be expanded."));
            if (c.Text("state") == "expand") p.Pattern.Expand(); else p.Pattern.Collapse();
        });
        g.Add("hover", "Maus über Element bewegen", "Hover mouse over UI element").El().Do(async c => { var e = await Need(c); Front(e); var p = await Center(c, e); await Native.MoveTo(p.X, p.Y, true, c.Ct); });
        g.Add("drag", "Element ziehen und ablegen", "Drag and drop UI element").El().P("target", "element", "Zielelement", "Target element", true).Do(async c =>
        {
            var from = await Need(c); var to = await Need(c, "target"); Front(from);
            Point a = await Center(c, from), b = await Center(c, to);
            await Native.MoveTo(a.X, a.Y, true, c.Ct); Native.MouseButton("left", true);
            try { await Task.Delay(100, c.Ct); await Native.MoveTo(b.X, b.Y, true, c.Ct); await Task.Delay(150, c.Ct); } finally { Native.LetGo(() => Native.MouseButton("left", false)); }
        });
        g.Add("get", "Element auslesen", "Get details of UI element").El().Enum("what", "Merkmal", "Attribute", "text|Text oder Wert|Text or value", "name|Name|Name", "checked|Angehakt/ausgewählt|Checked/selected", "enabled|Aktiviert|Enabled", "exists|Vorhanden|Exists", "location|Position und Größe|Location and size").Out("AttributeValue", "Wert", "Value").Do(async c =>
        {
            var what = c.Text("what");
            if (what == "exists") { c.Out("AttributeValue", FindAll(c, "element", false).Count > 0); return; }
            var e = await Need(c); var b = e.BoundingRectangle;
            c.Out("AttributeValue", what switch
            {
                "name" => e.Name, "enabled" => e.IsEnabled, "location" => new Obj { ["X"] = (double)b.X, ["Y"] = (double)b.Y, ["Width"] = (double)b.Width, ["Height"] = (double)b.Height },
                "checked" => e.Patterns.Toggle.IsSupported ? e.Patterns.Toggle.Pattern.ToggleState.Value == ToggleState.On : e.Patterns.SelectionItem.IsSupported && e.Patterns.SelectionItem.Pattern.IsSelected.Value,
                _ => TextOf(e),
            });
        });
        g.Add("selected", "Ausgewählte Optionen lesen", "Get selected checkboxes/radio buttons").P("window", "element", "Fenster oder Bereich", "Window or area", true).Num("timeout", "Höchstens warten (s)", "Wait at most (s)", "10").Out("Selected", "Namen", "Names").Do(async c =>
        {
            var e = await Need(c, "window");
            c.Out("Selected", e.FindAllDescendants().Where(x => x.Patterns.Toggle.IsSupported && x.Patterns.Toggle.Pattern.ToggleState.ValueOrDefault == ToggleState.On || x.Properties.ControlType.ValueOrDefault == ControlType.RadioButton && x.Patterns.SelectionItem.IsSupported && x.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault).Select(Name).ToList());
        });
        g.Add("extract", "Daten aus Tabelle oder Liste lesen", "Extract data from window").El().Out("DataFromWindow", "Daten", "Data").Do(async c =>
        {
            var e = await Need(c);
            if (e.Patterns.Grid.IsSupported)
            {
                var gp = e.Patterns.Grid.Pattern;
                var t = new Table();
                var heads = e.Patterns.Table.IsSupported ? e.Patterns.Table.Pattern.ColumnHeaders.ValueOrDefault ?? [] : [];
                for (var i = 0; i < gp.ColumnCount.Value; i++) t.AddColumn(t.UniqueName(heads.ElementAtOrDefault(i)?.Name is { Length: > 0 } n ? n : "Column" + (i + 1)));
                // WinForms knows the size of a list but hands out no cells. They are below their row.
                var rows = new Lazy<AutomationElement[]>(() => e.FindAllDescendants(f => f.ByControlType(ControlType.ListItem).Or(f.ByControlType(ControlType.DataItem))));
                AutomationElement? Below(int y, int x) => rows.Value.ElementAtOrDefault(y)?.FindAllChildren(f => f.ByControlType(ControlType.Text).Or(f.ByControlType(ControlType.Edit))).ElementAtOrDefault(x);
                for (var y = 0; y < gp.RowCount.Value; y++) { c.Ct.ThrowIfCancellationRequested(); var yy = y; t.AddRow(Enumerable.Range(0, t.Columns.Count).Select(x => (gp.GetItem(yy, x) ?? Below(yy, x)) is { } cell ? (object?)TextOf(cell) : "").ToList()); }
                c.Out("DataFromWindow", t);
                return;
            }
            var items = Items(c, e);
            if (items.Count == 0 && e.Properties.ControlType.ValueOrDefault == ControlType.ComboBox)
            {
                // Its entries only exist while it is open.
                List<string> all = [];
                if (e.Patterns.ExpandCollapse.IsSupported) { e.Patterns.ExpandCollapse.Pattern.Expand(); try { await Task.Delay(150, c.Ct); all = [.. Items(c, e).Select(Entry)]; } finally { e.Patterns.ExpandCollapse.Pattern.Collapse(); } }
                c.Out("DataFromWindow", all.Count > 0 ? all : Native.ComboEntries(e.Properties.NativeWindowHandle.ValueOrDefault));
                return;
            }
            c.Out("DataFromWindow", items.Count > 0 ? items.Select(Entry).ToList() : e.FindAllDescendants().Where(x => !Secret(x)).Select(TextOf).Where(x => x.Length > 0).Distinct().ToList());
        });
        g.Add("screenshot", "Bildschirmfoto eines Elements", "Take screenshot of UI element").El().P("file", "save", "Bilddatei (.png)", "Image file (.png)", true).Do(async c =>
        {
            var e = await Need(c); Front(e); await Task.Delay(120, c.Ct);
            using var b = Native.Capture(e.BoundingRectangle); SystemActions.SaveImage(b, c.Path("file"));
        });
        static bool Has(Ctx c)
        {
            var l = FindAll(c, "element", false);
            try { return Now(c, l); } catch (Exception x) when (Uia.Gone(x)) { return c.Text("state") == "missing"; }
        }
        static bool Now(Ctx c, List<AutomationElement> l)
        {
            return c.Text("state") switch { "missing" => l.Count == 0, "enabled" => l.Any(x => x.IsEnabled), "text" => l.Any(x => TextOf(x).Contains(c.Text("text"), StringComparison.OrdinalIgnoreCase)), _ => l.Count > 0 };
        }
        string[] st = ["exists|Vorhanden ist|Exists", "missing|Nicht vorhanden ist|Does not exist", "enabled|Aktiviert ist|Is enabled", "text|Text enthält|Contains text"];
        g.Add("if", "Wenn Fenster Element enthält", "If window contains", Shape.If).P("element", "element", "UI-Element", "UI element", true).Enum("state", "Prüfen, ob es", "Check if it", st).Text("text", "Text", "Text", true, when: "state=text").If(Has);
        g.Add("wait", "Auf Element warten", "Wait for window content").P("element", "element", "UI-Element", "UI element", true).Enum("state", "Bis es", "Until it", st).Text("text", "Text", "Text", true, when: "state=text").Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30").Do(c => c.WaitFor(() => Task.FromResult(Has(c)), c.Num("timeout"), 300));
    }
}
