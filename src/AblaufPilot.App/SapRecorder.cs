using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace AblaufPilot.App;

/// <summary>Reads a script of SAP's own recorder (.vbs) as steps. Nothing in it is run.</summary>
static class SapScript
{
    /// <summary>What only moves things on the screen and changes nothing.</summary>
    static readonly HashSet<string> Idle = new(["maximize", "restore", "iconify", "resizeWorkingPane", "resizeWorkingPaneEx", "caretPosition", "firstVisibleRow", "firstVisibleColumn", "setSelectionIndexes", "topNode", "ensureVisibleHorizontalItem", "triggerModified", "setColumnWidth", "columnWidth", "horizontalScrollbar.position", "deselectAll", "unselectNode", "unselectAll", "clearSelection"], StringComparer.OrdinalIgnoreCase);
    static readonly Regex Ours = new("""^session\.findById\("(?<id>[^"]+)"(?:\s*,\s*\w+)?\)\.(?<rest>.+)$""", RegexOptions.IgnoreCase), Word = new(@"^(?<m>[A-Za-z]+(?:\([^)]*\)(?=\.))?(?:\.[A-Za-z]+)*)\s*(?<eq>=)?\s*(?<args>.*)$", RegexOptions.Singleline);
    // The head every recorded script has: it looks for SAP and the session.
    static readonly Regex Head = new(@"^(Set\s+\w+\s*=\s*(GetObject\(.*\)|\w+\.GetScriptingEngine(\(\))?|\w+\.Children\(.*\)|\w+\.ActiveSession|Nothing)|WScript\.ConnectObject\b.*|Dim\b.*|Option Explicit|On Error .*)$", RegexOptions.IgnoreCase), HeadIf = new(@"^If\s+(Not\s+)?IsObject\(\w+\)\s+Then$", RegexOptions.IgnoreCase);
    // What decides whether, how often or when the lines up to its end run.
    static readonly Regex Opens = new(@"^((?<k>If|For|Do|While|Class)\b|(?<k>Select)\s+Case\b|((Public|Private)\s+)?(Default\s+)?(?<k>Sub|Function|Property)\b)", RegexOptions.IgnoreCase), Ends = new(@"^(End\s*(?<k>If|Select|Sub|Function|Property|Class)|(?<k>Next|Loop|Wend))\b", RegexOptions.IgnoreCase);
    static string Kind(Match m) => m.Groups["k"].Value.ToLowerInvariant() switch { "next" => "for", "loop" => "do", "wend" => "while", var k => k };

    public static string Load(string path) => Decode(File.ReadAllBytes(path));
    internal static string Decode(byte[] b)
    {
        if (b is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        if (b is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(b).TrimStart((char)0xFEFF); } catch (DecoderFallbackException) { return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(b); }
    }

    static readonly Regex Once = new(@"^If\b.*\bThen\b\s*\S", RegexOptions.IgnoreCase); // a condition for the rest of its line
    /// <summary>The single statements, without comments. Bare is the same without what stands in quotes, to look for words of the language.</summary>
    static List<(string Text, string Bare)> Statements(string vbs)
    {
        var all = new List<(string, string)>();
        StringBuilder text = new(), bare = new();
        bool Rem() => text.Length == 3 && text.ToString().Equals("rem", StringComparison.OrdinalIgnoreCase);
        void End()
        {
            if (!Rem() && text.ToString().Trim() is { Length: > 0 } t) all.Add((t, bare.ToString().Trim()));
            text.Clear(); bare.Clear();
        }
        foreach (var line in vbs.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()))
        {
            bool quoted = false, note = false, once = false;
            foreach (var ch in line)
            {
                if (ch == '"') quoted = !quoted;
                else if (!quoted && (ch == '\'' || (ch == ':' || char.IsWhiteSpace(ch)) && Rem())) { note = true; break; }
                else if (!quoted && ch == ':' && !(once = once || Once.IsMatch(bare.ToString()))) { End(); continue; }
                else if (text.Length == 0 && char.IsWhiteSpace(ch)) continue;
                text.Append(ch);
                if (!quoted || ch == '"') bare.Append(ch);
            }
            if (!note && !quoted && line.EndsWith(" _")) { text.Length--; bare.Length--; } // goes on in the next line
            else End();
        }
        End();
        return all;
    }

    static readonly Regex Hot = new(@"pwd|passw|\bpass|kennw|geheim|secret|token|bcode|ncode|pw(?![a-z])|\bpin\b", RegexOptions.IgnoreCase), Names = new(@"(?<![\w.])[A-Za-z_]\w*"), Dot = new(@"(?<![\w)""])\.[A-Za-z]"), Shown = new("""(?<keep>"(/?app/|wnd\[)[^"]*")|"([^"]|"")*"?|&H[0-9A-F]+|(?<![\w.])\d[\d.]*""", RegexOptions.IgnoreCase);
    /// <summary>Names that say nothing about what belongs together.</summary>
    static readonly HashSet<string> Common = new("session application connection SapGuiAuto WScript If Then Else ElseIf End For Each In To Step Next Do Loop While Wend Until Select Case Sub Function Property Class Call Exit With Set Let Dim Const Public Private Default ByVal ByRef New Not And Or Xor Is Mod Nothing Empty Null True False On Error Resume GoTo MsgBox InputBox CreateObject GetObject IsObject IsEmpty IsNull Chr ChrW Asc Len Left Right Mid Trim LTrim RTrim UCase LCase Replace Split Join InStr CStr CInt CLng CDbl CDate Now Date Time Array UBound LBound Execute Eval vbCr vbLf vbCrLf vbNewLine vbTab".Split(' '), StringComparer.OrdinalIgnoreCase);
    /// <summary>Lines that may hold a password: they speak of one, or share a name with such a line.</summary>
    static bool[] Secrets(List<(string Text, string Bare)> all)
    {
        var hot = new bool[all.Count]; var names = new List<string>[all.Count];
        var by = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        var with = new Stack<int>(); var todo = new Queue<int>();
        for (var i = 0; i < all.Count; i++)
        {
            var (text, bare) = all[i];
            names[i] = [.. Names.Matches(bare).Select(m => m.Value).Where(x => !Common.Contains(x))];
            // ".text" belongs to the field after "With".
            if (Dot.IsMatch(bare) && with.TryPeek(out var outer)) names[i].Add("with " + outer);
            if (Regex.IsMatch(bare, @"^With\b", RegexOptions.IgnoreCase)) { with.Push(i); names[i].Add("with " + i); }
            else if (Regex.IsMatch(bare, @"^End\s+With\b", RegexOptions.IgnoreCase)) with.TryPop(out _);
            foreach (var x in names[i]) if (by.TryGetValue(x, out var l)) l.Add(i); else by[x] = [i];
            if (Hot.IsMatch(text)) { hot[i] = true; todo.Enqueue(i); }
        }
        while (todo.TryDequeue(out var i))
            foreach (var x in names[i])
                if (by.Remove(x, out var l)) foreach (var j in l) if (!hot[j]) { hot[j] = true; todo.Enqueue(j); }
        return hot;
    }

    /// <returns>how many lines could not be taken over; each stands as a comment at its place</returns>
    public static int Read(string vbs, Take take)
    {
        var open = 0;
        string? focus = null, menu = null; // what was pointed at last, and the toolbar button whose menu is open
        var at = new Dictionary<string, (string Row, string Col)>(); // the current cell of each grid
        var top = new Dictionary<string, long>(); // how far each table is scrolled: its fields are numbered from the first visible line
        var all = Statements(vbs);
        var lines = all.Select(s => s.Text).ToList();
        var secret = Secrets(all);
        int n = take.Done().Steps.Count, now = 0;
        var off = new List<int>(); // steps that would only run under a condition, in a loop or when called
        var blocks = new Stack<string>();
        bool soft = false, told = false; var careless = new List<int>(); // steps after "On Error Resume Next"
        var before = (At: at, Top: top, Focus: focus, Menu: menu, Soft: soft);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[now = i];
            if (Regex.Match(line, @"^On\s+Error\s+(Resume\s+Next|GoTo\s+0)$", RegexOptions.IgnoreCase) is { Success: true } err) { soft = err.Groups[1].Value[0] is 'R' or 'r'; told &= soft; continue; }
            if (Head.IsMatch(line)) continue;
            if (HeadIf.IsMatch(line) && lines.FindIndex(i + 1, l => !Head.IsMatch(l)) is var end and > 0 && Ends.Match(lines[end]) is { Success: true } e0 && Kind(e0) == "if") { i = end; continue; }
            var bare = all[i].Bare;
            if (Once.IsMatch(bare)) { Lost(line); continue; }
            if (Opens.Match(bare) is { Success: true } o)
            {
                if (blocks.Count == 0) before = (new(at), new(top), focus, menu, soft);
                blocks.Push(Kind(o)); Lost(line, L.T("Von Hand nachtragen, die Schritte darin sind deaktiviert: ", "Add by hand, the steps in it are disabled: ")); continue;
            }
            if (Ends.Match(bare) is { Success: true } e && blocks.Contains(Kind(e)))
            {
                while (blocks.Pop() != Kind(e)) { }
                // What was pointed at in there does not count, because those steps do not run.
                if (blocks.Count == 0) { (at, top, focus, menu, soft) = before; told &= soft; }
                Lost(line); continue;
            }
            if (Regex.Match(line, """^session\.(startTransaction|sendCommand)\s*\(?\s*"([^"]*)"\s*\)?$""", RegexOptions.IgnoreCase) is { Success: true } go) { Start(go.Groups[2].Value); continue; }
            if (Regex.IsMatch(line, @"^session\.endTransaction\b", RegexOptions.IgnoreCase)) { Add("sap.start", "transaction", "SESSION_MANAGER"); continue; }
            if (Ours.Match(line) is not { Success: true } m || Word.Match(m.Groups["rest"].Value) is not { Success: true } w) { Lost(line); continue; }
            string id = SapRef.Short(m.Groups["id"].Value), what = w.Groups["m"].Value, last = id[(id.LastIndexOf('/') + 1)..];
            if (last.StartsWith("pwd", StringComparison.OrdinalIgnoreCase) && what.Equals("text", StringComparison.OrdinalIgnoreCase))
            {
                Add("flow.comment", "text", L.T("Kennwort nicht aufgezeichnet. Zugangsdaten anlegen und hier einsetzen.", "Password not recorded. Create a credential and use it here."));
                Add("sap.fill", "element", El(id), "text", ""); continue;
            }
            if (Idle.Contains(what)) continue;
            if (Values(w.Groups["args"].Value) is not { } a) { Lost(line); continue; }
            string A(int n) => n < a.Count ? a[n] : "";
            bool Yes(int n) => A(n).Equals("true", StringComparison.OrdinalIgnoreCase) || A(n) == "-1";
            var key = what.ToLowerInvariant();

            if (key == "setfocus") { focus = id; continue; }
            if (key == "sendvkey")
            {
                if (focus is { } f && A(0) != "0")
                {
                    if (Cell(f) is { } x) Add("sap.cell", "element", El(x.Table), "action", "click", "row", x.Row, "column", x.Col);
                    else Add("sap.focus", "element", El(f));
                }
                focus = null;
                if (Keys.Contains(A(0))) Add("sap.key", "key", A(0)); else Add("sap.key", "key", "other", "number", A(0));
                continue;
            }
            focus = null;
            // The command field with Enter is how most people start a transaction.
            if (last == "okcd" && key == "text" && Regex.IsMatch(A(0).Trim(), @"^(/[no])?(/\w+/)?\w[\w/]*$|^/i\d*$", RegexOptions.IgnoreCase) && Next(i, out var enter)) { i = enter; Start(A(0)); continue; }

            if (key == "verticalscrollbar.position" && last.StartsWith("tbl")) { if (int.TryParse(A(0), out var p)) top[id] = p; else Lost(line); continue; }
            if (Regex.Match(key, @"^getabsoluterow\((\d+)\)\.selected$") is { Success: true } r && Yes(0)) { Add("sap.cell", "element", El(id), "action", "row", "row", r.Groups[1].Value); continue; }
            if (Cell(id) is { } c)
            {
                if (key is "text" or "selected" or "value") { Add("sap.cell", "element", El(c.Table), "action", "set", "row", c.Row, "column", c.Col, "value", key == "selected" ? YesNo(Yes(0)) : Take.Lit(A(0))); continue; }
                if (key == "press") { Add("sap.cell", "element", El(c.Table), "action", "button", "row", c.Row, "column", c.Col); continue; }
            }
            (string Row, string Col) cur = at.GetValueOrDefault(id, ("0", "0"));
            switch (key)
            {
                case "text": Add("sap.fill", "element", El(id), "text", Take.Lit(A(0))); break;
                case "key" when last.StartsWith("cmb"): Add("sap.select", "element", El(id), "by", "key", "value", Take.Lit(A(0))); break;
                case "value" when last.StartsWith("cmb"): Add("sap.select", "element", El(id), "by", "text", "value", Take.Lit(A(0))); break;
                case "selected" when last.StartsWith("chk") || last.StartsWith("lbl"): Add("sap.check", "element", El(id), "state", Yes(0) ? "on" : "off"); break;
                case "select" when last.StartsWith("rad") || last.StartsWith("tabp"): Add("sap.choose", "element", El(id)); break;
                case "select" when last.StartsWith("menu"): Add("sap.press", "element", El(id)); break;
                case "press": Add("sap.press", "element", El(id)); break;
                case "close" when last.StartsWith("wnd"): Add("sap.press", "element", El(id)); break;
                // ALV grid
                case "currentcellrow": at[id] = (A(0), cur.Col); break;
                case "currentcellcolumn": at[id] = (cur.Row, A(0)); break;
                case "setcurrentcell": at[id] = (A(0), A(1)); break;
                case "selectedrows" when A(0) == "": break;
                case "selectedrows" when Regex.IsMatch(A(0), @"^\d+$"): Add("sap.cell", "element", El(id), "action", "row", "row", A(0)); break;
                case "click": OnCell("click", A(0), A(1)); break;
                case "clickcurrentcell": OnCell("click", cur.Row, cur.Col); break;
                case "doubleclick": OnCell("double", A(0), A(1)); break;
                case "doubleclickcurrentcell": OnCell("double", cur.Row, cur.Col); break;
                case "pressbuttoncurrentcell": OnCell("button", cur.Row, cur.Col); break;
                case "pressbutton" when a.Count == 2 && Regex.IsMatch(A(0), @"^\d+$"): OnCell("button", A(0), A(1)); break;
                case "modifycell": OnCell("set", A(0), A(1), Take.Lit(A(2))); break;
                case "modifycheckbox": OnCell("set", A(0), A(1), YesNo(Yes(2))); break;
                case "pressenter": Add("sap.key", "key", "0"); break;
                case "presstoolbarbutton": Add("sap.toolbar", "element", El(id), "button", Take.Lit(A(0))); break;
                case "pressbutton" when a.Count == 1: Add("sap.toolbar", "element", El(id), "button", Take.Lit(A(0))); break;
                case "presstoolbarcontextbutton" or "presscontextbutton": menu = A(0); break;
                case "selectcontextmenuitem" or "selectcontextmenuitembytext" or "selectmenuitem" or "selectmenuitembytext" when menu is not null: Add("sap.toolbar", "element", El(id), "button", Take.Lit(menu), "item", Take.Lit(A(0))); menu = null; break;
                // tree
                case "expandnode": Node("expand"); break;
                case "collapsenode": Node("collapse"); break;
                case "doubleclicknode": Node("double"); break;
                case "selectnode" or "selectednode": if (!Follows(@"\.doubleClickNode\b")) Node("select"); break;
                case "doubleclickitem": Node("double", A(1)); break;
                case "selectitem": if (!Follows(@"\.(doubleClickItem|clickLink|pressButton)\b")) Node("select", A(1)); break;
                case "clicklink": Node("link", A(1)); break;
                case "pressbutton" when a.Count == 2: Node("button", A(1)); break;
                default: Lost(line); break;
            }

            bool Follows(string rx) => i + 1 < lines.Count && Regex.IsMatch(lines[i + 1], rx, RegexOptions.IgnoreCase);
            void OnCell(string action, string row, string col, string? value = null)
            {
                at[id] = (row, col);
                string[] kv = ["element", El(id), "action", action, "row", row, "column", col];
                Add("sap.cell", value is null ? kv : [.. kv, "value", value]);
            }
            void Node(string action, string column = "")
            {
                string[] kv = ["element", El(id), "by", "key", "path", Take.Lit(A(0)), "action", action];
                Add("sap.tree", column.Length > 0 ? [.. kv, "column", column] : kv);
            }
        }
        if (off.Count + careless.Count > 0) { var steps = take.Done().Steps; foreach (var i in off) steps[i].Disabled = true; foreach (var i in careless) steps[i].OnError = new() { Mode = "continue" }; }
        return open;

        void Add(string action, params string[] kv)
        {
            if (soft && action != "flow.comment")
            {
                if (!told) { told = true; Add("flow.comment", "text", L.T("Im Skript steht hier „On Error Resume Next“. Die folgenden Schritte machen deshalb nach einem Fehler mit der nächsten Aktion weiter.", "The script says \"On Error Resume Next\" here. So the following steps continue with the next action after an error.")); }
                careless.Add(n);
            }
            if (blocks.Count > 0 && action != "flow.comment") off.Add(n); n++; take.Add(action, kv);
        }
        static string YesNo(bool on) => on ? L.T("ja", "yes") : L.T("nein", "no");
        void Start(string typed)
        {
            var (own, code) = SapActions.Code(typed);
            if (code.Length > 0 && SapActions.IsCommand(typed)) { top.Clear(); focus = null; Add("sap.start", "transaction", typed.Trim()); return; }
            if (!own) { top.Clear(); focus = null; } // otherwise this session stays as it is
            Add("sap.start", "transaction", own ? "/o" + Take.Lit(code.ToUpperInvariant()) : code.Length > 0 ? Take.Lit(code.ToUpperInvariant()) : "SESSION_MANAGER");
        }
        void Lost(string line, string? why = null) { open++; Add("flow.comment", "text", (why ?? L.T("Aus dem SAP-Skript nicht übernommen: ", "Not taken over from the SAP script: ")) + Take.Lit(secret[now] ? Shown.Replace(line, m => m.Groups["keep"].Success ? m.Value : "***") : line)); }
        string El(string id) => take.Element(Name(id), "sap", id);
        // Only Enter may follow, and things that do nothing.
        bool Next(int i, out int enter)
        {
            for (enter = i + 1; enter < lines.Count; enter++)
            {
                if (Regex.IsMatch(lines[enter], """^session\.findById\("wnd\[0\]"\)\.sendVKey\s*\(?0\)?$""", RegexOptions.IgnoreCase)) return true;
                if (!Regex.IsMatch(lines[enter], """okcd"\)\.(setFocus|caretPosition)""", RegexOptions.IgnoreCase)) return false;
            }
            return false;
        }
        (string Table, string Row, string Col)? Cell(string id) => Regex.Match(id, @"^(.*/tbl[^/]+)/[^/]+\[(\d+),(\d+)\]$") is { Success: true } m && int.TryParse(m.Groups[3].Value, out var row)
            ? (m.Groups[1].Value, (top.GetValueOrDefault(m.Groups[1].Value) + row).ToString(CultureInfo.InvariantCulture), m.Groups[2].Value) : null;
    }
    static readonly HashSet<string> Keys = [.. "0 1 2 3 4 5 6 7 8 9 10 11 12 15 71 81 82 86".Split(' ')];

    /// <summary>"a""b" + vbCr + "c", numbers and true/false, separated by commas. Null for anything that would have to be calculated.</summary>
    internal static List<string>? Values(string s)
    {
        s = s.Trim();
        if (s.StartsWith('(') && s.EndsWith(')')) s = s[1..^1].Trim();
        var all = new List<string>();
        if (s.Length == 0) return all;
        for (var i = 0; ;)
        {
            var b = new StringBuilder();
            while (true)
            {
                while (i < s.Length && s[i] == ' ') i++;
                if (i < s.Length && s[i] == '"')
                {
                    for (i++; ; i++)
                    {
                        if (i >= s.Length) return null;
                        if (s[i] != '"') b.Append(s[i]); else if (i + 1 < s.Length && s[i + 1] == '"') { b.Append('"'); i++; } else break;
                    }
                    i++;
                }
                else if (Regex.Match(s[i..], @"^(-?\d+(\.\d+)?|true|false|vbCrLf|vbCr|vbLf|vbNewLine|vbTab|chr\((\d+)\))(?![\w.])", RegexOptions.IgnoreCase) is { Success: true } m)
                {
                    // Chr knows the 256 characters of Windows.
                    byte code = 0;
                    if (m.Groups[3].Success && !byte.TryParse(m.Groups[3].Value, out code)) return null;
                    b.Append(m.Value.ToLowerInvariant() switch { "vbcrlf" or "vbcr" or "vblf" or "vbnewline" => "\n", "vbtab" => "\t", var x when x.StartsWith("chr") => code is 10 or 13 ? "\n" : CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString([code]), var x => x });
                    i += m.Length;
                }
                else return null;
                while (i < s.Length && s[i] == ' ') i++;
                if (i < s.Length && s[i] is '+' or '&') { i++; continue; }
                break;
            }
            all.Add(b.ToString());
            if (i >= s.Length) return all;
            if (s[i++] != ',') return null;
        }
    }

    /// <summary>A name people can read, taken from the id: "wnd[0]/usr/ctxtVBAK-VBELN" becomes "VBAK-VBELN".</summary>
    internal static string Name(string id)
    {
        var parts = id.Split('/');
        var box = parts[0] == "wnd[0]" ? "" : L.T(" (Dialog)", " (dialog)");
        var last = parts[^1];
        if (Regex.Match(last, @"^btn\[(\d+)\]$") is { Success: true } b && int.TryParse(b.Groups[1].Value, out var key)) return L.T("Knopf ", "Button ") + KeyName(key) + box;
        if (parts.Length == 1) return L.T("SAP-Fenster", "SAP window") + box;
        if (parts.Contains("mbar")) return L.T("Menü ", "Menu ") + string.Join(".", parts.Where(p => p.StartsWith("menu[")).Select(p => int.TryParse(p[5..].TrimEnd(']'), out var nr) ? (nr + 1L).ToString(CultureInfo.InvariantCulture) : p));
        if (last == "okcd") return L.T("Befehlsfeld", "Command field");
        if (last.StartsWith("shell")) last = parts.LastOrDefault(p => !p.StartsWith("shell")) is { } own && own != "usr" && own != parts[0] ? own : L.T("SAP-Bereich", "SAP area");
        return Regex.Replace(Regex.Replace(last, @"^(ctxt|txt|pwd|cmb|chk|rad|btn|tabs|tabp|lbl|tbl|cntl|ssub|sub)(?=.)", ""), @"\[(\d+),(\d+)\]$", " $2/$1") + box;
    }
    static string KeyName(int n) => n switch { 0 => "Enter", 11 => L.T("Strg+S", "Ctrl+S"), <= 12 => "F" + n, <= 24 => L.T("Umschalt+F", "Shift+F") + (n - 12), <= 36 => L.T("Strg+F", "Ctrl+F") + (n - 24), <= 48 => L.T("Strg+Umschalt+F", "Ctrl+Shift+F") + (n - 36), _ => n.ToString(CultureInfo.InvariantCulture) };
}

/// <summary>Picking and recording in SAP GUI. SAP records itself: it writes a script, which is read and deleted again.</summary>
static class SapRecorder
{
    [DllImport("user32.dll")] static extern nint WindowFromPoint(System.Drawing.Point p);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint h, uint what);

    /// <summary>Where SAP GUI puts recorded scripts. Exchanged in tests.</summary>
    internal static string[] Folders = [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"SAP\SAP GUI\Scripts"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"SAP\SAP GUI\Scripts"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"SAP\SAP GUI\Scripts")];

    internal static Task<(SapRef Session, string File)> Begin() => Sap.Run(() =>
    {
        var s = Sap.Attach("", "");
        if (Ole.Try(() => Ole.Flag(Ole.Get(s.Session, "Info")!, "ScriptingModeRecordingDisabled"))) throw new FlowException(Off);
        var file = $"AblaufPilot_{Guid.NewGuid():N}.vbs";
        if (Ole.Flag(s.Session, "Record")) throw new FlowException(L.T("In dieser SAP-Sitzung läuft schon eine Aufzeichnung. Bitte zuerst beenden.", "This SAP session is already being recorded. Please stop that first."));
        Ole.Set(s.Session, "RecordFile", file);
        Ole.Try(() => { Ole.Set(s.Session, "SaveAsUnicode", true); return true; });
        Ole.Set(s.Session, "Record", true);
        return (s, file);
    }, 30, default);
    static string Off => L.T("Der SAP-Server erlaubt das Aufzeichnen nicht (Parameter sapgui/user_scripting_disable_recording). Zuständig ist die SAP-Administration. Felder einzeln auswählen geht weiterhin.", "The SAP server does not allow recording (parameter sapgui/user_scripting_disable_recording). The SAP administrators are in charge of it. Picking single fields still works.");

    /// <summary>Stops the recording and returns the script. It is deleted in any case, because it holds what was typed.</summary>
    internal static async Task<string?> End(SapRef s, string file)
    {
        try { await Sap.Run(() => { Ole.Set(s.Session, "Record", false); return 0; }, 15, default); }
        catch (FlowException) { /* signed out meanwhile; what was recorded until then may still have been written */ }
        for (var i = 0; i < 25; i++, await Task.Delay(200))
            foreach (var p in Folders.Select(f => Path.Combine(f, file)).Where(File.Exists))
                try { var t = SapScript.Load(p); File.Delete(p); return t; } catch (IOException) { /* still being written */ }
        return null;
    }

    /// <param name="attach">the flow does not connect to SAP yet</param>
    public static async Task<Recording?> Record(IEnumerable<string> taken, bool attach)
    {
        var (s, file) = await Begin();
        var end = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bar = new HintBar(L.T("SAP zeichnet auf: ", "SAP is recording: ") + s, (L.T("Verwerfen", "Discard"), () => end.TrySetResult(false)), (L.T("Fertig", "Done"), () => end.TrySetResult(true)));
        bar.Show();
        bool keep;
        try { keep = await end.Task; } finally { bar.Close(); }
        var script = await End(s, file);
        if (!keep) return null;
        if (script is null) throw new FlowException(L.T($"SAP hat aufgezeichnet, aber das Skript „{file}“ ist nicht zu finden. Ausweg: in SAP selbst aufzeichnen und die Datei mit „SAP-Skript einfügen“ übernehmen.", $"SAP has recorded, but the script \"{file}\" cannot be found. Instead, record in SAP itself and take the file over with \"Insert SAP script\"."));
        return Import(script, taken, attach).Take;
    }
    internal static (Recording Take, int Lost) Import(string script, IEnumerable<string> taken, bool attach)
    {
        var steps = new Take(taken);
        if (attach) steps.Add("sap.attach");
        var lost = SapScript.Read(script, steps);
        var r = steps.Done();
        return (r.Steps.Count == (attach ? 1 : 0) ? new([], []) : r, lost);
    }

    internal sealed record Hit(string Id, string Name, System.Drawing.Rectangle Box);
    /// <summary>The SAP field at a point of the screen.</summary>
    internal static Hit? At(int x, int y)
    {
        var root = GetAncestor(WindowFromPoint(new(x, y)), 2);
        foreach (var s in Sap.Sessions(Sap.NeedEngine()))
        {
            // Another window may lie on top of SAP.
            if (!Ole.Items(Ole.Get(s.Session, "Children")).Any(w => (nint)Convert.ToInt64(Ole.Get(w, "Handle")) == root) || Ole.Flag(s.Session, "Busy")) continue;
            return Under(s, x, y);
        }
        return null;
    }
    internal static Hit? Under(SapRef s, int x, int y)
    {
        if (Ole.Call(s.Session, "FindByPosition", x, y, false) is not { } found || Ole.Items(found).FirstOrDefault()?.ToString() is not { Length: > 0 } id) return null;
        id = SapRef.Short(id);
        return s.Find(id) is { } o ? new(id, Describe(o, id), new(Ole.Int(o, "ScreenLeft"), Ole.Int(o, "ScreenTop"), Ole.Int(o, "Width"), Ole.Int(o, "Height"))) : null;
    }
    /// <summary>The fields of an SAP window without what stands in them. Null when the title belongs to no window of SAP.</summary>
    internal static async Task<List<Look.Seen>?> Fields(string title, CancellationToken ct)
    {
        try
        {
            return await Sap.Run(() =>
            {
                if (Sap.Engine() is not { } app) return null;
                foreach (var s in Sap.Sessions(app).Where(s => !Ole.Flag(s.Session, "Busy")))
                    if (Ole.Items(Ole.Get(s.Session, "Children")).FirstOrDefault(w => Ole.Text(w, "Text") == title) is { } w) { var l = new List<Look.Seen>(); Down(w, l); return l; }
                return null;
            }, 15, ct);
        }
        catch (FlowException) { return null; } // not ready for scripts: the window is then read like any other
        static void Down(object at, List<Look.Seen> l)
        {
            foreach (var o in Ole.Try(() => Ole.Items(Ole.Get(at, "Children")).ToList()) ?? [])
            {
                if (l.Count >= 1000) return;
                var (type, id) = (Ole.Text(o, "Type"), SapRef.Short(Ole.Text(o, "Id")));
                // Labels of lists hold data, and the boxes around the fields cannot be used themselves.
                if (type is not ("GuiLabel" or "GuiStatusbar" or "GuiStatusPane" or "GuiTitlebar" or "GuiMenubar" or "GuiToolbar" or "GuiUserArea" or "GuiTabStrip" or "GuiBox") && !type.Contains("Container")) l.Add(new(type, Describe(o, id), "", id));
                // The cells of a table are used through the table.
                if (type is not "GuiTableControl") Down(o, l);
            }
        }
    }
    static string Describe(object o, string id)
    {
        string T(string p) => Ole.Try(() => Ole.Text(o, p))?.Trim() ?? "";
        var type = T("Type");
        string[] tries = type is "GuiButton" or "GuiTab" or "GuiCheckBox" or "GuiRadioButton" or "GuiMenu" ? [T("Text"), T("Tooltip"), T("DefaultTooltip")]
            : type is "GuiTextField" or "GuiCTextField" or "GuiPasswordField" or "GuiComboBox" ? [Ole.Try(() => Ole.Text(Ole.Get(o, "LeftLabel")!, "Text"))?.Trim() ?? "", T("Tooltip"), T("DefaultTooltip")] : [];
        // Icons stand in the text as @0A@.
        return tries.Select(t => Regex.Replace(t, "@[^@]*@", "").Trim()).FirstOrDefault(t => t.Length is > 0 and <= 60) ?? SapScript.Name(id);
    }

    /// <summary>Ctrl+click takes the field under the pointer, Esc gives up. Must be called on the window thread.</summary>
    public static async Task<UiElement?> Pick()
    {
        await Sap.Run(() => Sap.Attach("", ""), 15, default); // says at once what is missing
        var done = new TaskCompletionSource<UiElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bar = new HintBar(L.T("In SAP: Strg halten und auf das Feld klicken", "In SAP: hold Ctrl and click the field"), (L.T("Abbrechen", "Cancel"), () => done.TrySetResult(null)));
        bar.Show();
        var frame = new Frame(); frame.Show();
        using var stop = new CancellationTokenSource();
        async Task<Hit?> Look(int x, int y) { try { return await Sap.Run(() => At(x, y), 5, stop.Token); } catch (Exception e) when (e is FlowException or OperationCanceledException or COMException) { return null; } }
        _ = Task.Run(async () =>
        {
            var old = new System.Drawing.Point(-1, -1);
            while (!stop.IsCancellationRequested)
            {
                var p = Native.Cursor;
                if (p != old) { old = p; if (await Look(p.X, p.Y) is { } hit) _ = frame.Dispatcher.BeginInvoke(() => { if (!stop.IsCancellationRequested) frame.Around(hit.Box, hit.Name); }); }
                await Task.Delay(80);
            }
        });
        var eat = false;
        using var h = new Hooks((m, x, y) =>
        {
            if (m == 0x202 && eat) { eat = false; return true; }
            if (m != 0x201 || !Hooks.Down(0x11)) return false;
            eat = true;
            _ = Task.Run(async () => { if (await Look(x, y) is { } hit) done.TrySetResult(new() { Name = hit.Name, Kind = "sap", Selector = hit.Id }); });
            return true;
        }, (vk, down) => { if (vk != 0x1B) return false; if (down) done.TrySetResult(null); return true; });
        try { return await done.Task; } finally { stop.Cancel(); frame.Close(); bar.Close(); }
    }
}
