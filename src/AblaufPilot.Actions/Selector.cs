using System.Drawing;
using System.Text.RegularExpressions;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace AblaufPilot.Actions;

/// <summary>
/// Readable selectors for desktop elements:
///   Window[process="notepad"] >> Edit[id="15"]
/// ">" is a direct child, ">>" any descendant. Operators: = *= ^= $= ~= (regex). Attributes: name, id, class, process, index.
/// </summary>
public sealed class Selector
{
    public sealed record Cond(string Attr, string Op, string Value);
    public sealed record Level(string Type, List<Cond> Conds, int Index, bool Descend);
    public List<Level> Levels { get; } = [];
    static readonly string[] Attrs = ["name", "id", "class", "process", "index"];

    static FlowException Bad(string s, string de, string en) => new(L.T($"Selektor „{s}“: {de}", $"Selector \"{s}\": {en}"));

    /// <summary>Tells a selector, even a faulty one, from a window title with brackets such as "Report [Read-Only]".</summary>
    internal static bool IsSelector(string s) => Regex.IsMatch(s, @"^\s*[\w*]+(\s*>>?\s*[\w*]+)*\[\s*(name|id|class|process|index)\s*[*^$~]?=", RegexOptions.IgnoreCase);

    public static Selector Parse(string s)
    {
        var res = new Selector();
        var i = 0;
        var descend = false;
        void Ws() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        while (true)
        {
            Ws();
            var st = i;
            while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '*')) i++;
            var type = s[st..i];
            if (type.Length == 0) throw Bad(s, "Elementtyp erwartet, z. B. Window oder Button", "expected an element type such as Window or Button");
            if (type != "*" && !Enum.TryParse<ControlType>(type, true, out _)) throw Bad(s, $"unbekannter Elementtyp „{type}“", $"unknown element type \"{type}\"");
            var conds = new List<Cond>();
            var index = -1;
            while (i < s.Length && s[i] == '[')
            {
                var m = Regex.Match(s[i..], @"^\[\s*(\w+)\s*(=|\*=|\^=|\$=|~=)\s*(?:""((?:[^""\\]|\\.)*)""|(\d+))\s*\]");
                if (!m.Success) throw Bad(s, "Bedingung wie [name=\"…\"] erwartet", "expected a condition like [name=\"…\"]");
                var a = m.Groups[1].Value.ToLowerInvariant();
                if (!Attrs.Contains(a)) throw Bad(s, $"unbekanntes Merkmal „{a}“", $"unknown attribute \"{a}\"");
                var v = m.Groups[4].Success ? m.Groups[4].Value : Regex.Replace(m.Groups[3].Value, @"\\(.)", "$1");
                if (a == "index") index = int.TryParse(v, out var n) ? n : throw Bad(s, "index muss eine Zahl sein", "index must be a number");
                else if (m.Groups[2].Value == "~=" && !IsPattern(v)) throw Bad(s, $"„{v}“ ist kein gültiger regulärer Ausdruck", $"\"{v}\" is not a valid regular expression");
                else conds.Add(new(a, m.Groups[2].Value, v));
                i += m.Length;
            }
            res.Levels.Add(new(type, conds, index, descend));
            Ws();
            if (i >= s.Length) return res;
            if (s[i] != '>') throw Bad(s, $"unerwartet: „{s[i]}“", $"unexpected \"{s[i]}\"");
            i++;
            descend = i < s.Length && s[i] == '>';
            if (descend) i++;
        }
    }

    static bool IsPattern(string v) { try { _ = new Regex(v); return true; } catch (ArgumentException) { return false; } }
    static string Q(string v) => "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    static string Get(AutomationElement e, string attr) => attr switch
    {
        "name" => e.Properties.Name.ValueOrDefault ?? "", "id" => e.Properties.AutomationId.ValueOrDefault ?? "", "class" => e.Properties.ClassName.ValueOrDefault ?? "",
        _ => ProcessName(Pid(e)),
    };
    /// <summary>The process of an element. UI Automation says 0 for some windows, Windows itself always knows.</summary>
    public static int Pid(AutomationElement e)
    {
        var said = e.Properties.ProcessId.ValueOrDefault;
        var w = Uia.Automation.TreeWalkerFactory.GetControlViewWalker();
        for (var x = e; x is not null; x = said == 0 ? w.GetParent(x) : null)
            if (x.Properties.NativeWindowHandle.ValueOrDefault is var h and not 0 && Native.GetWindowThreadProcessId(h, out var pid) != 0) return (int)pid;
        return said;
    }
    public static string ProcessName(int pid) { if (pid == 0) return ""; try { using var p = System.Diagnostics.Process.GetProcessById(pid); return p.ProcessName; } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return ""; } }
    /// <summary>Some programs give what stands in a field as its name. That changes and may be confidential, so it counts as no name.</summary>
    internal static string Label(AutomationElement e)
    {
        var n = Get(e, "name");
        return n.Length > 0 && Content(e, e.Properties.ControlType.ValueOrDefault) == n ? "" : n;
    }
    static string? Content(AutomationElement e, ControlType t) => t is ControlType.Edit or ControlType.Document or ControlType.ComboBox or ControlType.Spinner && e.FrameworkAutomationElement.TryGetPropertyValue<string>(Uia.Automation.PropertyLibrary.Value.Value, out var v) ? v : null;

    static bool IsProgram(string process, string wanted) => process.Length > 0 && (process.Equals(wanted, StringComparison.OrdinalIgnoreCase) || (process + ".exe").Equals(wanted, StringComparison.OrdinalIgnoreCase));

    static bool Match(AutomationElement e, Level l)
    {
        try
        {
            if (l.Type != "*" && !e.Properties.ControlType.ValueOrDefault.ToString().Equals(l.Type, StringComparison.OrdinalIgnoreCase)) return false;
            return l.Conds.All(c =>
            {
                var v = Get(e, c.Attr);
                const StringComparison ic = StringComparison.OrdinalIgnoreCase;
                return c.Op switch { "*=" => v.Contains(c.Value, ic), "^=" => v.StartsWith(c.Value, ic), "$=" => v.EndsWith(c.Value, ic), "~=" => Regex.IsMatch(v, c.Value, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)), _ => v.Equals(c.Value, ic) || c.Attr == "process" && IsProgram(v, c.Value) };
            });
        }
        catch (Exception x) when (Uia.Gone(x)) { return false; }
    }

    static IEnumerable<AutomationElement> Candidates(AutomationElement root, Level l)
    {
        var cf = root.ConditionFactory;
        FlaUI.Core.Conditions.ConditionBase? cond = null;
        if (l.Conds.FirstOrDefault(c => c is { Attr: "id", Op: "=" }) is { } id) cond = cf.ByAutomationId(id.Value);
        else if (l.Type != "*") cond = cf.ByControlType(Enum.Parse<ControlType>(l.Type, true));
        if (l.Descend) return cond is null ? root.FindAllDescendants() : root.FindAllDescendants(cond);
        return cond is null ? root.FindAllChildren() : root.FindAllChildren(cond);
    }

    static List<AutomationElement> Step(IEnumerable<AutomationElement> roots, Level l)
    {
        var res = new List<AutomationElement>();
        foreach (var r in roots)
        {
            try { res.AddRange(Candidates(r, l).Where(e => Match(e, l))); }
            catch (Exception x) when (Uia.Gone(x)) { /* the element vanished while searching */ }
        }
        return l.Index >= 0 ? (l.Index < res.Count ? [res[l.Index]] : []) : res;
    }

    /// <summary>
    /// Windows come from Windows itself, not from UI Automation: asking the desktop for its children waits for every
    /// program, and a single slow one costs more than a second. This also finds dialogs owned by another window.
    /// </summary>
    static List<AutomationElement> Windows(Level l, bool hidden)
    {
        var res = new List<AutomationElement>();
        var p = l.Conds.FirstOrDefault(c => c is { Attr: "process", Op: "=" });
        // A console in Windows Terminal is found by its own program too, not only as WindowsTerminal.
        var consoles = p is null ? [] : Native.Consoles().Where(c => IsProgram(ProcessName(c.Pid), p.Value)).Select(c => c.Window).ToHashSet();
        if (p is not null) l = l with { Conds = [.. l.Conds.Where(c => c != p)] };
        foreach (var h in Native.TopWindows(hidden))
        {
            if (p is not null && !consoles.Contains(h))
            {
                Native.GetWindowThreadProcessId(h, out var pid);
                if (!IsProgram(ProcessName((int)pid), p.Value)) continue;
            }
            if (Uia.From(h) is { } e && Match(e, l)) res.Add(e);
        }
        return l.Index >= 0 ? (l.Index < res.Count ? [res[l.Index]] : []) : res;
    }

    public List<AutomationElement> FindAll(bool hidden = false)
    {
        var cur = Windows(Levels[0], hidden);
        foreach (var l in Levels.Skip(1)) cur = Step(cur, l);
        return cur;
    }
    /// <summary>A long list creates only its visible entries. Brings the one with this name into view; false when there is none.</summary>
    internal bool Reveal()
    {
        var l = Levels[^1];
        if (Levels.Count < 2 || l.Index > 0 || l.Type.ToLowerInvariant() is not ("*" or "listitem" or "dataitem") || l.Conds.Find(c => c is { Attr: "name", Op: "=" }) is not { } name) return false;
        var at = Windows(Levels[0], false);
        foreach (var x in Levels.Skip(1).SkipLast(1)) at = Step(at, x);
        foreach (var r in at)
            try
            {
                foreach (var list in r.FindAllDescendants(f => f.ByControlType(ControlType.List).Or(f.ByControlType(ControlType.DataGrid))).Prepend(r).Where(x => x.Patterns.ItemContainer.IsSupported))
                    if (list.Patterns.ItemContainer.Pattern.FindItemByProperty(null!, Uia.Automation.PropertyLibrary.Element.Name, name.Value) is { } hit && hit.Patterns.VirtualizedItem.IsSupported) { hit.Patterns.VirtualizedItem.Pattern.Realize(); return true; }
            }
            catch (Exception x) when (Uia.Gone(x)) { /* the element vanished while searching */ }
        return false;
    }
    /// <summary>For clicks: the button, not the caption inside it.</summary>
    public static AutomationElement Target(AutomationElement e)
    {
        var w = Uia.Automation.TreeWalkerFactory.GetControlViewWalker();
        var x = e;
        for (var i = 0; i < 3 && x is not null; i++, x = w.GetParent(x))
        {
            var t = x.Properties.ControlType.ValueOrDefault;
            if (t is ControlType.Button or ControlType.CheckBox or ControlType.RadioButton or ControlType.Hyperlink or ControlType.MenuItem or ControlType.TabItem or ControlType.ListItem or ControlType.TreeItem or ControlType.SplitButton) return x;
            if (t is not (ControlType.Text or ControlType.Image)) break;
        }
        return Row(e);
    }
    /// <summary>The cells of a file list say they are text fields. Nobody can type there, so the row is meant.</summary>
    static AutomationElement Row(AutomationElement e)
    {
        if (e.Properties.ControlType.ValueOrDefault != ControlType.Edit || e.Properties.IsKeyboardFocusable.ValueOrDefault && !(e.Patterns.Value.IsSupported && e.Patterns.Value.Pattern.IsReadOnly.ValueOrDefault)) return e;
        var w = Uia.Automation.TreeWalkerFactory.GetControlViewWalker();
        var x = w.GetParent(e);
        for (var i = 0; i < 3 && x is not null; i++, x = w.GetParent(x)) if (x.Properties.ControlType.ValueOrDefault is ControlType.ListItem or ControlType.DataItem or ControlType.TreeItem) return x;
        return e;
    }

    /// <summary>The cell a text field belongs to that a table only shows while somebody types. Null for every other field.</summary>
    /// <param name="self">also take the cell itself, it gets the keys before the field appears</param>
    internal static AutomationElement? Cell(AutomationElement e, bool self = false)
    {
        var x = e.Properties.ControlType.ValueOrDefault == ControlType.Edit ? Uia.Automation.TreeWalkerFactory.GetControlViewWalker().GetParent(e) : self ? e : null;
        if (x is null || !x.Patterns.Value.IsSupported || x.Patterns.Value.Pattern.IsReadOnly.ValueOrDefault) return null;
        // In WPF a field may also stand in the cell all the time. Then the cell has no text of its own.
        return x.Properties.ControlType.ValueOrDefault == ControlType.DataItem || Get(x, "class") == "DataGridCell" && x.Patterns.Value.Pattern.Value.ValueOrDefault is { Length: > 0 } ? x : null;
    }

    /// <summary>A number that only says at which place an entry stands. Another file in the folder, and it means the neighbour.</summary>
    static int Place(string id) => Regex.Match(id, @"^(?:ListViewItem-)?(\d{1,4})$") is { Success: true } m ? int.Parse(m.Groups[1].Value) : -1;
    static bool IsPlace(AutomationElement e, string id)
    {
        // A control with a window of its own has its number from the program.
        if (Place(id) is var n && n < 0 || e.Properties.NativeWindowHandle.ValueOrDefault != 0) return false;
        var w = Uia.Automation.TreeWalkerFactory.GetControlViewWalker(); var t = e.Properties.ControlType.ValueOrDefault;
        AutomationElement? Next(AutomationElement x, bool back) { var y = x; do y = back ? w.GetPreviousSibling(y) : w.GetNextSibling(y); while (y is not null && y.Properties.ControlType.ValueOrDefault != t); return y; }
        // A long list creates only its visible entries, so there the neighbours tell.
        if (t is ControlType.ListItem or ControlType.DataItem or ControlType.TreeItem && (Next(e, true) is { } a && Place(Get(a, "id")) == n - 1 || Next(e, false) is { } b && Place(Get(b, "id")) == n + 1)) return true;
        var at = 0; for (var x = Next(e, true); x is not null && at <= n; x = Next(x, true)) at++;
        return at == n;
    }

    static readonly Regex Volatile = new(@"[0-9a-f]{8}-|\d{5,}", RegexOptions.IgnoreCase);

    /// <summary>Shortest selector that still finds exactly this element.</summary>
    public static string Build(AutomationElement e) => Build(Note(e));
    /// <summary>What a selector is made of. Noted before a click, because the click may remove the element.</summary>
    internal sealed record Facts(AutomationElement Element, string Type, string Id, string Name, string Class, AutomationElement Top, string TopType, string Process, string TopClass, string TopName);
    internal static Facts Note(AutomationElement e)
    {
        var desktop = Uia.Desktop;
        var walker = Uia.Automation.TreeWalkerFactory.GetControlViewWalker();
        var top = e;
        for (var p = walker.GetParent(top); p is not null && !p.Equals(desktop); p = walker.GetParent(top)) top = p;
        string Type(AutomationElement x) => x.Properties.ControlType.ValueOrDefault.ToString();
        string id = Get(e, "id"), name = Label(e);
        if (name.Length > 0 && IsPlace(e, id)) id = "";
        return new(e, Type(e), id, name, Get(e, "class"), top, Type(top), Get(top, "process"), Get(top, "class"), Get(top, "name"));
    }
    internal static string Build(Facts f)
    {
        var (e, t, id, name, c, top) = (f.Element, f.Type, f.Id, f.Name, f.Class, f.Top);
        bool Same(AutomationElement a, AutomationElement b) { try { return a.Equals(b); } catch (Exception x) when (Uia.Gone(x)) { return false; } }
        bool Unique(string s, AutomationElement x) { var l = Parse(s).FindAll(); return l.Count == 1 && Same(l[0], x); }

        var win = f.TopType + "[process=" + Q(f.Process) + "]";
        if (!Unique(win, top) && f.TopClass is { Length: > 0 } cls && !Volatile.IsMatch(cls)) win += "[class=" + Q(cls) + "]";
        if (!Unique(win, top)) win += "[name=" + Q(f.TopName) + "]";
        if (Same(top, e)) return win;

        if (Volatile.IsMatch(id)) id = ""; // WinForms and others hand out a new number on every start
        var tries = new List<string>();
        if (id.Length > 0) tries.Add("[id=" + Q(id) + "]");
        if (name.Length is > 0 and < 120) tries.Add("[name=" + Q(name) + "]");
        if (id.Length > 0 && name.Length is > 0 and < 120) tries.Add("[id=" + Q(id) + "][name=" + Q(name) + "]");
        if (c.Length > 0 && !Volatile.IsMatch(c)) tries.Add("[class=" + Q(c) + "]");
        foreach (var x in tries) if (Unique($"{win} >> {t}{x}", e)) return $"{win} >> {t}{x}";
        var baseSel = $"{win} >> {t}{(name.Length is > 0 and < 120 ? "[name=" + Q(name) + "]" : "")}";
        var at = Parse(baseSel).FindAll().FindIndex(x => Same(x, e));
        // It is gone already, so what is known about it has to do.
        if (at < 0 && tries.Count > 0) return $"{win} >> {t}{(id.Length > 0 && name.Length is > 0 and < 120 ? tries[2] : tries[0])}";
        return baseSel + $"[index={Math.Max(0, at)}]";
    }

    /// <summary>The same choice as in Build, for all elements of a window at once and without asking Windows again.</summary>
    internal static List<Look.Seen> For(string win, List<(string Type, string Name, string Id, string Class)> all)
    {
        var cond = all.Select(e =>
        {
            var id = Volatile.IsMatch(e.Id) ? "" : e.Id;
            var name = e.Name.Length is > 0 and < 120 ? e.Name : "";
            return new[] { id.Length > 0 ? "[id=" + Q(id) + "]" : "", name.Length > 0 ? "[name=" + Q(name) + "]" : "", id.Length > 0 && name.Length > 0 ? "[id=" + Q(id) + "][name=" + Q(name) + "]" : "", e.Class.Length > 0 && !Volatile.IsMatch(e.Class) ? "[class=" + Q(e.Class) + "]" : "" }.Select(x => x.Length > 0 ? e.Type + x : "").ToArray();
        }).ToList();
        var count = cond.SelectMany(x => x).Where(x => x.Length > 0).GroupBy(x => x, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        return [.. all.Select((e, i) =>
        {
            var bas = cond[i][1].Length > 0 ? cond[i][1] : e.Type;
            // Without a name the index counts every element of the type.
            var key = cond[i][1].Length > 0 ? bas : "*" + e.Type;
            var n = seen[key] = seen.GetValueOrDefault(key, -1) + 1;
            if (key[0] != '*') { var t = "*" + e.Type; seen[t] = seen.GetValueOrDefault(t, -1) + 1; }
            return new Look.Seen(e.Type, e.Name, e.Id, win + " >> " + (cond[i].FirstOrDefault(x => x.Length > 0 && count[x] == 1) ?? bas + "[index=" + n + "]"));
        })];
    }

    /// <summary>The same as IsPlace for a whole list.</summary>
    internal static List<(string Type, string Name, string Id, string Class)> Unplaced(List<(string Type, string Name, string Id, string Class)> all)
    {
        int Near(int i, int step) { for (var k = i + step; k >= 0 && k < all.Count; k += step) if (all[k].Type == all[i].Type) return Place(all[k].Id); return -1; }
        return [.. all.Select((e, i) => e.Name.Length > 0 && e.Type is "ListItem" or "DataItem" or "TreeItem" && Place(e.Id) is >= 0 and var n && (n == 0 || Near(i, -1) == n - 1 || Near(i, 1) == n + 1) ? e with { Id = "" } : e)];
    }

    public static string Describe(AutomationElement e)
    {
        var n = Label(e).ReplaceLineEndings(" ").Trim();
        if (n.Length == 0) n = Get(e, "id");
        if (n.Length > 40) n = n[..40].Trim() + "…";
        return e.Properties.ControlType.ValueOrDefault + (n.Length > 0 ? " " + n : "");
    }
}

/// <summary>What a program without eyes needs to know about a window: its elements, each with a selector that finds exactly that one.</summary>
public static class Look
{
    public sealed record Win(string Process, string Title, string Selector);
    public sealed record Seen(string Type, string Name, string Id, string Selector);

    /// <summary>Visible windows, front to back, without our own.</summary>
    public static List<Win> Windows()
    {
        var res = new List<Win>();
        foreach (var h in Native.TopWindows())
            try
            {
                if (Uia.From(h) is not { } e || Selector.Pid(e) == Environment.ProcessId || e.Properties.ClassName.ValueOrDefault is "Progman" or "Shell_TrayWnd") continue;
                if (e.Properties.Name.ValueOrDefault is { Length: > 0 } title) res.Add(new(Selector.ProcessName(Selector.Pid(e)), title, Selector.Build(e)));
            }
            catch (Exception x) when (Uia.Gone(x)) { /* closed while we were looking */ }
        return res;
    }

    /// <summary>The elements in the order UI Automation returns them, the same order the selector's index counts in.</summary>
    public static List<Seen> Elements(AutomationElement window)
    {
        var win = Selector.Build(window);
        List<(string Type, string Name, string Id, string Class)> all;
        var p = Uia.Automation.PropertyLibrary.Element;
        // One call for everything; asking each element on its own takes seconds in large windows.
        var cr = new FlaUI.Core.CacheRequest { TreeScope = TreeScope.Element };
        foreach (var x in new[] { p.Name, p.AutomationId, p.ClassName, p.ControlType, Uia.Automation.PropertyLibrary.Value.Value }) cr.Add(x);
        using (cr.Activate())
            all = [.. window.FindAllDescendants().Select(e => (e.Properties.ControlType.ValueOrDefault.ToString(), Selector.Label(e), e.Properties.AutomationId.ValueOrDefault ?? "", e.Properties.ClassName.ValueOrDefault ?? ""))];
        return Selector.For(win, Selector.Unplaced(all));
    }
}

public static class Uia
{
    static readonly Lazy<UIA3Automation> Lazy = new(() => new() { ConnectionTimeout = TimeSpan.FromSeconds(5), TransactionTimeout = TimeSpan.FromSeconds(10) });
    public static UIA3Automation Automation => Lazy.Value;
    /// <summary>Null when the window has just closed.</summary>
    public static AutomationElement? From(nint h) { try { return Automation.FromHandle(h); } catch (Exception x) when (Gone(x)) { return null; } }
    /// <summary>The window or element vanished, or its program does not answer.</summary>
    public static bool Gone(Exception x) => x is System.Runtime.InteropServices.COMException or FlaUI.Core.Exceptions.FlaUIException or FlaUI.Core.Exceptions.PropertyNotSupportedException or TimeoutException or System.ComponentModel.Win32Exception;
    public static AutomationElement Desktop => Automation.GetDesktop();
    /// <summary>The element at a point. At times UI Automation names the whole desktop for every point, then the window there is searched.</summary>
    public static AutomationElement? At(Point p)
    {
        var e = Automation.FromPoint(p);
        if (e is null || !e.Equals(Desktop) || WindowFromPoint(p) is var h && (h == 0 || From(h) is not { } top || top.Equals(e))) return e;
        for (e = top; ; )
        {
            var inner = e.FindAllChildren().Where(x => !x.Properties.IsOffscreen.ValueOrDefault && x.Properties.BoundingRectangle.ValueOrDefault.Contains(p)).MinBy(x => { var r = x.BoundingRectangle; return (long)r.Width * r.Height; });
            if (inner is null) return e;
            e = inner;
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern nint WindowFromPoint(Point p);
}

public sealed class WindowRef(nint handle) : IProps
{
    public nint Handle => handle;
    public static WindowRef From(nint h) => new(h);
    public AutomationElement Element => Uia.Automation.FromHandle(handle);
    public Rectangle Bounds => Element.BoundingRectangle;
    public string Kind => L.T("Fenster", "Window");
    public IReadOnlyDictionary<string, object?> Props
    {
        get
        {
            if (Uia.From(handle) is not { } e) return new Obj { ["Exists"] = false };
            Rectangle r;
            try { r = e.BoundingRectangle; } catch (Exception x) when (Uia.Gone(x)) { return new Obj { ["Exists"] = false }; }
            return new Obj { ["Exists"] = true, ["Title"] = e.Properties.Name.ValueOrDefault ?? "", ["Process"] = Selector.ProcessName(Selector.Pid(e)), ["Handle"] = (double)handle, ["X"] = (double)r.X, ["Y"] = (double)r.Y, ["Width"] = (double)r.Width, ["Height"] = (double)r.Height };
        }
    }
    public override string ToString()
    {
        try { if (Uia.From(handle) is { } e) return e.Properties.Name.ValueOrDefault ?? ""; } catch (Exception x) when (Uia.Gone(x)) { }
        return L.T("(geschlossen)", "(closed)");
    }
}
