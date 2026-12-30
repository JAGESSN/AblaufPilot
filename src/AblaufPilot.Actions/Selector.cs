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

    static string Q(string v) => "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    static string Get(AutomationElement e, string attr) => attr switch
    {
        "name" => e.Properties.Name.ValueOrDefault ?? "", "id" => e.Properties.AutomationId.ValueOrDefault ?? "", "class" => e.Properties.ClassName.ValueOrDefault ?? "",
        _ => ProcessName(e.Properties.ProcessId.ValueOrDefault),
    };
    public static string ProcessName(int pid) { try { using var p = System.Diagnostics.Process.GetProcessById(pid); return p.ProcessName; } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return ""; } }

    static bool Match(AutomationElement e, Level l)
    {
        try
        {
            if (l.Type != "*" && !e.Properties.ControlType.ValueOrDefault.ToString().Equals(l.Type, StringComparison.OrdinalIgnoreCase)) return false;
            return l.Conds.All(c =>
            {
                var v = Get(e, c.Attr);
                const StringComparison ic = StringComparison.OrdinalIgnoreCase;
                return c.Op switch { "*=" => v.Contains(c.Value, ic), "^=" => v.StartsWith(c.Value, ic), "$=" => v.EndsWith(c.Value, ic), "~=" => Regex.IsMatch(v, c.Value, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)), _ => v.Equals(c.Value, ic) };
            });
        }
        catch (Exception x) when (x is System.Runtime.InteropServices.COMException or FlaUI.Core.Exceptions.PropertyNotSupportedException or TimeoutException) { return false; }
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
            catch (System.Runtime.InteropServices.COMException) { /* the element vanished while searching */ }
        }
        return l.Index >= 0 ? (l.Index < res.Count ? [res[l.Index]] : []) : res;
    }

    /// <summary>
    /// Windows come from Windows itself, not from UI Automation: asking the desktop for its children waits for every
    /// program, and a single slow one costs more than a second. This also finds dialogs owned by another window.
    /// </summary>
    static List<AutomationElement> Windows(Level l)
    {
        var res = new List<AutomationElement>();
        foreach (var h in Native.TopWindows())
        {
            if (l.Conds.FirstOrDefault(c => c is { Attr: "process", Op: "=" }) is { } p)
            {
                Native.GetWindowThreadProcessId(h, out var pid);
                if (!ProcessName((int)pid).Equals(p.Value, StringComparison.OrdinalIgnoreCase)) continue;
            }
            if (Uia.From(h) is { } e && Match(e, l)) res.Add(e);
        }
        return l.Index >= 0 ? (l.Index < res.Count ? [res[l.Index]] : []) : res;
    }

    public List<AutomationElement> FindAll()
    {
        var cur = Windows(Levels[0]);
        foreach (var l in Levels.Skip(1)) cur = Step(cur, l);
        return cur;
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
        return e;
    }

    static readonly Regex Volatile = new(@"[0-9a-f]{8}-|\d{5,}", RegexOptions.IgnoreCase);

    /// <summary>Shortest selector that still finds exactly this element.</summary>
    public static string Build(AutomationElement e)
    {
        var desktop = Uia.Desktop;
        var walker = Uia.Automation.TreeWalkerFactory.GetControlViewWalker();
        var top = e;
        for (var p = walker.GetParent(top); p is not null && !p.Equals(desktop); p = walker.GetParent(top)) top = p;
        string Type(AutomationElement x) => x.Properties.ControlType.ValueOrDefault.ToString();
        bool Unique(string s, AutomationElement x) { var f = Parse(s).FindAll(); return f.Count == 1 && f[0].Equals(x); }

        var win = Type(top) + "[process=" + Q(Get(top, "process")) + "]";
        if (!Unique(win, top) && Get(top, "class") is { Length: > 0 } cls && !Volatile.IsMatch(cls)) win += "[class=" + Q(cls) + "]";
        if (!Unique(win, top)) win += "[name=" + Q(Get(top, "name")) + "]";
        if (top.Equals(e)) return win;

        string t = Type(e), id = Get(e, "id"), name = Get(e, "name"), c = Get(e, "class");
        if (Volatile.IsMatch(id)) id = ""; // WinForms and others hand out a new number on every start
        var tries = new List<string>();
        if (id.Length > 0) tries.Add("[id=" + Q(id) + "]");
        if (name.Length is > 0 and < 120) tries.Add("[name=" + Q(name) + "]");
        if (id.Length > 0 && name.Length is > 0 and < 120) tries.Add("[id=" + Q(id) + "][name=" + Q(name) + "]");
        if (c.Length > 0 && !Volatile.IsMatch(c)) tries.Add("[class=" + Q(c) + "]");
        foreach (var x in tries) if (Unique($"{win} >> {t}{x}", e)) return $"{win} >> {t}{x}";
        var baseSel = $"{win} >> {t}{(name.Length is > 0 and < 120 ? "[name=" + Q(name) + "]" : "")}";
        var at = Parse(baseSel).FindAll().FindIndex(x => x.Equals(e));
        return baseSel + $"[index={Math.Max(0, at)}]";
    }

    public static string Describe(AutomationElement e)
    {
        var n = Get(e, "name").ReplaceLineEndings(" ").Trim();
        if (n.Length == 0) n = Get(e, "id");
        if (n.Length > 40) n = n[..40].Trim() + "…";
        return e.Properties.ControlType.ValueOrDefault + (n.Length > 0 ? " " + n : "");
    }
}

public static class Uia
{
    static readonly Lazy<UIA3Automation> Lazy = new(() => new() { ConnectionTimeout = TimeSpan.FromSeconds(5), TransactionTimeout = TimeSpan.FromSeconds(10) });
    public static UIA3Automation Automation => Lazy.Value;
    /// <summary>Null when the window has just closed.</summary>
    public static AutomationElement? From(nint h) { try { return Automation.FromHandle(h); } catch (Exception x) when (x is System.Runtime.InteropServices.COMException or TimeoutException) { return null; } }
    public static AutomationElement Desktop => Automation.GetDesktop();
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
            if (!Native.IsWindow(handle)) return new Obj { ["Exists"] = false };
            var e = Element; var r = e.BoundingRectangle;
            return new Obj { ["Exists"] = true, ["Title"] = e.Properties.Name.ValueOrDefault ?? "", ["Process"] = Selector.ProcessName(e.Properties.ProcessId.ValueOrDefault), ["Handle"] = (double)handle, ["X"] = (double)r.X, ["Y"] = (double)r.Y, ["Width"] = (double)r.Width, ["Height"] = (double)r.Height };
        }
    }
    public override string ToString() => Native.IsWindow(handle) ? Element.Properties.Name.ValueOrDefault ?? "" : L.T("(geschlossen)", "(closed)");
}
