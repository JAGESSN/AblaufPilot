using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AblaufPilot.Core;

/// <summary>
/// Templates: plain text with %expression% parts, "%%" is a literal percent sign.
/// A template that is exactly one expression keeps the value's type.
/// </summary>
public static class Expr
{
    public delegate bool Lookup(string name, out object? value);

    public static object? Eval(string? template, Lookup vars) => Eval(template, vars, out _);
    /// <param name="hidden">where in a text made of several parts the secret ones stand; null when there are none or the whole value is one expression</param>
    public static object? Eval(string? template, Lookup vars, out List<(int At, int Length)>? hidden)
    {
        hidden = null;
        if (string.IsNullOrEmpty(template)) return "";
        if (!template.Contains('%')) return template;
        var parts = Split(template);
        if (parts is [{ IsExpr: true } only]) return new Parser(only.Text, vars).Run();
        var sb = new StringBuilder();
        var secret = new List<string>();
        foreach (var p in parts)
        {
            if (!p.IsExpr) { sb.Append(p.Text); continue; }
            var v = new Parser(p.Text, vars).Run();
            var at = sb.Length;
            sb.Append(Val.Raw(v));
            if (Val.HasSecret(v)) { (hidden ??= []).Add((at, sb.Length - at)); secret.AddRange(Val.Pieces(v).Take(20)); }
        }
        return hidden is not null ? new SecretText(sb.ToString(), secret) : sb.ToString();
    }

    /// <summary>Checks the syntax and collects the variables that are used.</summary>
    public static string? Check(string? template, ICollection<string> used)
    {
        if (string.IsNullOrEmpty(template) || !template.Contains('%')) return null;
        try
        {
            foreach (var p in Split(template)) if (p.IsExpr) new Parser(p.Text, null) { Used = used }.Run();
            return null;
        }
        catch (FlowException e) { return e.Message; }
    }

    readonly record struct Part(string Text, bool IsExpr);

    static List<Part> Split(string s)
    {
        var parts = new List<Part>();
        var lit = new StringBuilder();
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] != '%') { lit.Append(s[i]); continue; }
            if (i + 1 < s.Length && s[i + 1] == '%') { lit.Append('%'); i++; continue; }
            var end = i + 1;
            char quote = '\0';
            for (; end < s.Length; end++)
            {
                var c = s[end];
                if (quote != '\0') { if (c == quote) quote = '\0'; }
                else if (c is '\'' or '"') quote = c;
                else if (c == '%') break;
            }
            if (end >= s.Length) throw new FlowException(L.T("Ein %-Zeichen ist nicht geschlossen. Für ein echtes Prozentzeichen %% schreiben.", "A % is not closed. Write %% for a literal percent sign."));
            if (lit.Length > 0) { parts.Add(new(lit.ToString(), false)); lit.Clear(); }
            parts.Add(new(s[(i + 1)..end], true));
            i = end;
        }
        if (lit.Length > 0) parts.Add(new(lit.ToString(), false));
        return parts;
    }

    enum T { Num, Str, Id, Op, End }
    readonly record struct Tok(T Type, string Text, int Pos);

    sealed class Parser
    {
        readonly List<Tok> _t = [];
        readonly string _src;
        readonly Lookup? _vars; // null: check only
        int _i, _depth;
        public ICollection<string>? Used;

        public Parser(string src, Lookup? vars) { _src = src; _vars = vars; Lex(); }

        FlowException Err(string de, string en) => new(L.T($"Ausdruck „{_src.Trim()}“: {de}", $"Expression \"{_src.Trim()}\": {en}"));

        void Lex()
        {
            for (var i = 0; i < _src.Length;)
            {
                var c = _src[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                var start = i;
                if (char.IsAsciiDigit(c))
                {
                    while (i < _src.Length && (char.IsAsciiDigit(_src[i]) || _src[i] == '.' && i + 1 < _src.Length && char.IsAsciiDigit(_src[i + 1]))) i++;
                    _t.Add(new(T.Num, _src[start..i], start));
                }
                else if (c is '\'' or '"')
                {
                    var sb = new StringBuilder();
                    for (i++; ; i++)
                    {
                        if (i >= _src.Length) throw Err("Anführungszeichen fehlt am Ende", "missing closing quote");
                        if (_src[i] == c) { if (i + 1 < _src.Length && _src[i + 1] == c) { sb.Append(c); i++; continue; } i++; break; }
                        sb.Append(_src[i]);
                    }
                    _t.Add(new(T.Str, sb.ToString(), start));
                }
                else if (char.IsLetter(c) || c == '_')
                {
                    while (i < _src.Length && (char.IsLetterOrDigit(_src[i]) || _src[i] == '_')) i++;
                    _t.Add(new(T.Id, _src[start..i], start));
                }
                else
                {
                    var two = i + 1 < _src.Length ? _src.Substring(i, 2) : "";
                    var op = two is "<=" or ">=" or "<>" or "!=" or "==" ? two : c.ToString();
                    if (op.Length == 1 && !"+-*/()[]{},.:=<>^".Contains(c)) throw Err($"unerwartetes Zeichen „{c}“", $"unexpected character \"{c}\"");
                    i += op.Length;
                    _t.Add(new(T.Op, op, start));
                }
            }
            _t.Add(new(T.End, "", _src.Length));
        }

        Tok Cur => _t[_i];
        bool Op(string s) { if (Cur.Type == T.Op && Cur.Text == s) { _i++; return true; } return false; }
        bool Word(string s) { if (Cur.Type == T.Id && Cur.Text.Equals(s, StringComparison.OrdinalIgnoreCase)) { _i++; return true; } return false; }
        void Need(string s) { if (!Op(s)) throw Err($"„{s}“ erwartet", $"expected \"{s}\""); }

        int _skip; // above 0: read over a part whose result does not matter
        bool Dry => _vars is null || _skip > 0;
        void Skip(Func<object?> part) { _skip++; try { part(); } finally { _skip--; } }

        public object? Run()
        {
            if (Cur.Type == T.End) throw Err("ist leer", "is empty");
            var v = Or();
            if (Cur.Type != T.End) throw Err($"unerwartet: „{Cur.Text}“", $"unexpected \"{Cur.Text}\"");
            return v;
        }

        object? Or()
        {
            if (++_depth > 100) throw Err("zu tief verschachtelt", "nested too deeply");
            var a = And();
            while (Word("or")) { if (Dry) And(); else if (Val.ToBool(a)) { Skip(And); a = true; } else a = Val.ToBool(And()); }
            _depth--;
            return a;
        }
        object? And()
        {
            var a = Not();
            while (Word("and")) { if (Dry) Not(); else if (!Val.ToBool(a)) { Skip(Not); a = false; } else a = Val.ToBool(Not()); }
            return a;
        }
        object? Not() { var n = 0; while (Word("not")) n++; var v = Cmp(); return n == 0 || Dry ? v : Val.ToBool(v) == (n % 2 == 0); }

        object? Cmp()
        {
            var a = Add();
            while (Cur.Type == T.Op && Cur.Text is "=" or "==" or "<>" or "!=" or "<" or ">" or "<=" or ">=")
            {
                var op = Cur.Text; _i++;
                var b = Add();
                if (Dry) continue;
                a = op switch
                {
                    "=" or "==" => Val.AreEqual(a, b), "<>" or "!=" => !Val.AreEqual(a, b),
                    "<" => Val.Compare(a, b) < 0, ">" => Val.Compare(a, b) > 0,
                    "<=" => Val.Compare(a, b) <= 0, _ => Val.Compare(a, b) >= 0,
                };
            }
            return a;
        }

        object? Add()
        {
            var a = Mul();
            while (true)
            {
                if (Op("+"))
                {
                    var b = Mul();
                    if (Dry) continue;
                    if (Val.Open(a) is DateTime && Val.Open(b) is double) throw Err("Zu einem Datum lässt sich so keine Zahl addieren. Nimm dafür die Aktion „Zu Datum addieren“", "a number cannot be added to a date this way. Use the action \"Add to datetime\"");
                    // Like in comparisons, digits next to a number are a number: 0 + "50" is 50. Two texts are joined.
                    a = Val.Open(a) is var p && Val.Open(b) is var q && (p is double && q is double or string || p is string && q is double) && Val.TryNum(p, out var x) && Val.TryNum(q, out var y) ? Sealed(x + y, a, b)
                        : a is List<object?> l ? l.Concat(b is List<object?> m ? m : [b]).ToList()
                        : Val.HasSecret(a) || Val.HasSecret(b) ? new SecretText(Val.Raw(a) + Val.Raw(b), Val.Pieces(a).Concat(Val.Pieces(b)))
                        : Val.ToText(a) + Val.ToText(b);
                }
                else if (Op("-")) { var b = Mul(); if (!Dry) a = Sealed(Val.Open(a) is DateTime p && Val.Open(b) is DateTime q ? (p - q).TotalDays : Val.ToNum(a) - Val.ToNum(b), a, b); }
                else return a;
            }
        }

        /// <summary>What is calculated from a secret is secret again.</summary>
        static object Sealed(double r, object? a, object? b) => a is SecretText || b is SecretText ? new SecretText(r) : r;

        object? Mul()
        {
            var a = Unary();
            while (true)
            {
                if (Op("*")) { var b = Unary(); if (!Dry) a = Sealed(Val.ToNum(a) * Val.ToNum(b), a, b); }
                else if (Op("/"))
                {
                    var b = Unary();
                    if (Dry) continue;
                    var d = Val.ToNum(b);
                    if (d == 0) throw Err("Division durch null", "division by zero");
                    a = Sealed(Val.ToNum(a) / d, a, b);
                }
                else if (Word("mod"))
                {
                    var b = Unary();
                    if (Dry) continue;
                    var d = Val.ToNum(b);
                    if (d == 0) throw Err("Division durch null", "division by zero");
                    a = Sealed(Val.ToNum(a) % d, a, b);
                }
                else return a;
            }
        }

        object? Unary()
        {
            if (++_depth > 100) throw Err("zu tief verschachtelt", "nested too deeply");
            try { if (Op("-")) { var v = Unary(); return Dry ? v : Sealed(-Val.ToNum(v), v, null); } return Postfix(); }
            finally { _depth--; }
        }

        object? Postfix()
        {
            var v = Primary();
            while (true)
            {
                if (Op("."))
                {
                    if (Cur.Type != T.Id) throw Err("Eigenschaft nach „.“ erwartet", "expected a property after \".\"");
                    var name = Cur.Text; _i++;
                    if (!Dry) v = Prop(v, name);
                }
                else if (Op("["))
                {
                    object? from = null, to = null;
                    var slice = false;
                    if (Op(":")) { slice = true; if (!(Cur.Type == T.Op && Cur.Text == "]")) to = Or(); }
                    else { from = Or(); if (Op(":")) { slice = true; if (!(Cur.Type == T.Op && Cur.Text == "]")) to = Or(); } }
                    Need("]");
                    if (!Dry) v = slice ? Slice(v, from, to) : Index(v, from);
                }
                else return v;
            }
        }

        object? Primary()
        {
            var t = Cur;
            if (t.Type == T.Num) { _i++; return double.TryParse(t.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) ? num : throw Err($"„{t.Text}“ ist keine Zahl. Text und Datum gehören in Anführungszeichen", $"\"{t.Text}\" is not a number. Text and dates belong in quotes"); }
            if (t.Type == T.Str) { _i++; return t.Text; }
            if (Op("(")) { var v = Or(); Need(")"); return v; }
            if (Op("[")) return Items("]");
            if (Op("{")) return Brace();
            if (t.Type == T.Id)
            {
                _i++;
                switch (t.Text.ToLowerInvariant()) { case "true": return true; case "false": return false; case "null": return null; }
                if (!Dry && t.Text.Equals("if", StringComparison.OrdinalIgnoreCase) && Op("("))
                {
                    var yes = Val.ToBool(Or()); object? res = null;
                    Need(","); if (yes) res = Or(); else Skip(Or);
                    Need(","); if (yes) Skip(Or); else res = Or();
                    Need(")");
                    return res;
                }
                if (Op("(")) { var args = Items(")"); return Dry ? CheckFn(t.Text, _vars is null ? args.Count : 9) : Fn(t.Text, args); }
                if (Dry) { Used?.Add(t.Text); return null; }
                return _vars!(t.Text, out var val) ? val
                    : throw new FlowException(L.T($"Variable „{t.Text}“ gibt es noch nicht.", $"Variable \"{t.Text}\" does not exist yet."));
            }
            throw Err(t.Type == T.End ? "endet zu früh" : $"unerwartet: „{t.Text}“", t.Type == T.End ? "ends too early" : $"unexpected \"{t.Text}\"");
        }

        List<object?> Items(string close)
        {
            var l = new List<object?>();
            if (Op(close)) return l;
            do l.Add(Or()); while (Op(","));
            Need(close);
            return l;
        }

        /// <summary>{1, 2} list, {'a': 1} object, {^['H1','H2'], [1, 2]} table with headers.</summary>
        object? Brace()
        {
            if (Op("}")) return new Obj();
            if (Op("^"))
            {
                Need("[");
                var t = new Table(Items("]").Select(Val.ToText));
                while (Op(",")) { Need("["); t.AddRow(Items("]")); }
                Need("}");
                return t;
            }
            var first = Or();
            if (Op(":"))
            {
                var o = new Obj { [Val.ToText(first)] = Or() };
                while (Op(",")) { var k = Or(); Need(":"); o[Val.ToText(k)] = Or(); }
                Need("}");
                return o;
            }
            var l = new List<object?> { first };
            while (Op(",")) l.Add(Or());
            Need("}");
            return l;
        }

        object? Index(object? v, object? key)
        {
            switch (v)
            {
                case SecretText s: return Val.Seal(Index(s.Value, key));
                case Obj o: return o.TryGetValue(Val.Raw(key), out var r) ? r : throw Err($"Feld „{Val.ToText(key)}“ fehlt", $"field \"{Val.ToText(key)}\" is missing");
                case TableRow row: return row.Cells[row.Table.ColumnIndex(key)];
                case Table t: return new TableRow(t, t.Rows[At(key, t.Rows.Count)]);
                case List<object?> l: return l[At(key, l.Count)];
                case string s: var at = Val.Cut(s, At(key, s.Length)); return s.Substring(at, at + 1 < s.Length && char.IsSurrogatePair(s[at], s[at + 1]) ? 2 : 1);
                default: throw Err($"{Val.TypeName(v)} hat keine Einträge", $"{Val.TypeName(v)} has no items");
            }
        }

        int At(object? key, int count)
        {
            var i = (int)Val.ToNum(key);
            if (i < 0) i += count;
            return i >= 0 && i < count ? i : throw Err($"Position {Val.ToText(key)} liegt außerhalb (0 bis {count - 1})", $"index {Val.ToText(key)} is out of range (0 to {count - 1})");
        }

        object? Slice(object? v, object? from, object? to)
        {
            if (v is SecretText x) return Val.Seal(Slice(x.Value, from, to));
            var n = v switch { List<object?> l => l.Count, Table t => t.Rows.Count, string s => s.Length, _ => throw Err("Bereich nicht möglich", "slicing is not possible") };
            int Bound(object? b, int d) { if (b is null) return d; var i = (int)Val.ToNum(b); return Math.Clamp(i < 0 ? i + n : i, 0, n); }
            int a = Bound(from, 0), e = Math.Max(a, Bound(to, n));
            if (v is string str) return str[Val.Cut(str, a)..Val.Cut(str, e)];
            if (v is List<object?> li) return li[a..e];
            var src = (Table)v!;
            var res = new Table(src.Columns);
            res.Rows.AddRange(src.Rows[a..e]);
            return res;
        }

        object? Prop(object? v, string name)
        {
            if (v is SecretText q) return Prop(q.Value, name) is var y && name.ToLowerInvariant() is "length" or "isempty" ? y : Val.Seal(y);
            if (v is Obj o) return Index(o, name);
            if (v is TableRow r && r.Table.Columns.Contains(name, StringComparer.OrdinalIgnoreCase)) return Index(r, name);
            if (v is IProps p) return p.Props.TryGetValue(name, out var x) ? Val.Norm(x)
                : throw Err($"„{name}“ gibt es nicht. Möglich: {string.Join(", ", p.Props.Keys)}", $"\"{name}\" does not exist. Available: {string.Join(", ", p.Props.Keys)}");
            var n = name.ToLowerInvariant();
            object? res = (v, n) switch
            {
                (_, "isempty") => Val.IsEmpty(v),
                (string s, "length") => s.Length, (string s, "toupper") => s.ToUpper(), (string s, "tolower") => s.ToLower(), (string s, "trimmed") => s.Trim(),
                (List<object?> l, "count") => l.Count,
                (Table t, "rowscount" or "count") => t.Rows.Count, (Table t, "columnscount") => t.Columns.Count, (Table t, "columns" or "columnheadersrow") => t.Columns.Cast<object?>().ToList(),
                (DateTime d, "year") => d.Year, (DateTime d, "month") => d.Month, (DateTime d, "day") => d.Day, (DateTime d, "hour") => d.Hour,
                (DateTime d, "minute") => d.Minute, (DateTime d, "second") => d.Second, (DateTime d, "dayofyear") => d.DayOfYear,
                (DateTime d, "dayofweek") => CultureInfo.GetCultureInfo(L.Lang).DateTimeFormat.GetDayName(d.DayOfWeek),
                (byte[] b, "size") => b.Length,
                _ => throw Err($"{Val.TypeName(v)} hat keine Eigenschaft „{name}“", $"{Val.TypeName(v)} has no property \"{name}\""),
            };
            return Val.Norm(res);
        }

        object? CheckFn(string name, int count = 9) => Functions.Names.Contains(name) ? count >= Functions.Least(name) ? null : throw Few(name) : throw Err($"Funktion „{name}“ gibt es nicht", $"function \"{name}\" does not exist");
        FlowException Few(string name) => Err($"„{name}“ hat zu wenige oder ungültige Angaben", $"\"{name}\" has too few or invalid arguments");

        object? Fn(string name, List<object?> a)
        {
            CheckFn(name);
            try { return Val.Norm(Functions.Call(name.ToLowerInvariant(), a)); }
            catch (ArgumentOutOfRangeException) { throw Few(name); }
        }
    }
}

public static class Functions
{
    public static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "upper", "lower", "trim", "len", "round", "floor", "ceil", "abs", "min", "max", "contains", "startsWith", "endsWith",
        "replace", "split", "join", "now", "today", "format", "if", "isEmpty", "number", "text", "match",
    };

    /// <summary>How many values a function needs at least.</summary>
    public static int Least(string name) => name.ToLowerInvariant() switch { "now" or "today" => 0, "contains" or "startswith" or "endswith" or "split" or "format" or "match" => 2, "replace" or "if" => 3, _ => 1 };

    /// <summary>Works on the real value of a secret, and what is made from it stays secret. Secret text is refused where a number belongs.</summary>
    public static object? Call(string name, List<object?> a)
    {
        // Counting reveals nothing and must not look at every cell of a large table.
        if (name is "if" or "isempty" || name == "len" && a is [List<object?> or Table, ..] || !a.Any(Val.HasSecret)) return Plain(name, a);
        var number = name is "number" or "round" or "floor" or "ceil" or "abs" or "min" or "max";
        try
        {
            if (number && a.Any(SecretWord)) throw new FlowException("");
            var v = Plain(name, a.Select(Val.Bare).ToList());
            return number ? Val.Seal(v) : Val.Hide(v, a.SelectMany(Val.Pieces).Take(20).ToList());
        }
        // The original message may quote the secret.
        catch (Exception e) when (e is not ArgumentOutOfRangeException) { throw new FlowException(L.T($"„{name}“ ist mit diesem geheimen Wert nicht möglich.", $"\"{name}\" is not possible with this secret value.")); }
    }

    static bool SecretWord(object? v) => v is SecretText { Value: string } || v is List<object?> l && l.Any(SecretWord);

    static object? Plain(string name, List<object?> a) => name switch
    {
        "upper" => Val.ToText(a[0]).ToUpper(), "lower" => Val.ToText(a[0]).ToLower(), "trim" => Val.ToText(a[0]).Trim(),
        "len" => a[0] is List<object?> l ? l.Count : a[0] is Table t ? t.Rows.Count : Val.ToText(a[0]).Length,
        "round" => Val.Round(Val.ToNum(a[0]), a.Count > 1 ? (int)Val.ToNum(a[1]) : 0),
        "floor" => Math.Floor(Val.Clean(Val.ToNum(a[0]))), "ceil" => Math.Ceiling(Val.Clean(Val.ToNum(a[0]))), "abs" => Math.Abs(Val.ToNum(a[0])),
        "min" => Nums(a).Min(), "max" => Nums(a).Max(),
        "contains" => a[0] is List<object?> l ? l.Any(x => Val.AreEqual(x, a[1])) : Val.ToText(a[0]).Contains(Val.ToText(a[1]), StringComparison.OrdinalIgnoreCase),
        "startswith" => Val.ToText(a[0]).StartsWith(Val.ToText(a[1]), StringComparison.OrdinalIgnoreCase),
        "endswith" => Val.ToText(a[0]).EndsWith(Val.ToText(a[1]), StringComparison.OrdinalIgnoreCase),
        "replace" => Val.ToText(a[1]) is { Length: > 0 } f ? Val.ToText(a[0]).Replace(f, Val.ToText(a[2])) : Val.ToText(a[0]),
        "split" => Val.ToText(a[0]).Split(Val.ToText(a[1])).ToList(),
        "join" => string.Join(a.Count > 1 ? Val.ToText(a[1]) : ", ", Val.ToList(a[0]).Select(Val.ToText)),
        "now" => DateTime.Now, "today" => DateTime.Today,
        "format" => Format(a[0], Val.ToText(a[1])),
        "if" => Val.ToBool(a[0]) ? a[1] : a[2],
        "isempty" => Val.IsEmpty(a[0]), "number" => Val.ToNum(a[0]), "text" => Val.ToText(a[0]),
        "match" => Regex.Match(Val.ToText(a[0]), Val.ToText(a[1]), RegexOptions.None, TimeSpan.FromSeconds(5)).Value,
        _ => throw new FlowException(name),
    };

    static IEnumerable<double> Nums(List<object?> a)
    {
        var n = (a is [List<object?> l] ? l : a).Select(x => Val.ToNum(x)).ToList();
        return n.Count > 0 ? n : throw new FlowException(L.T("Die Liste ist leer.", "The list is empty."));
    }

    public static string Format(object? v, string f)
    {
        var c = (CultureInfo)CultureInfo.GetCultureInfo(L.Lang == "en" ? "en-US" : "de-DE").Clone();
        c.DateTimeFormat.DateSeparator = "/"; // .NET would write dd/MM/yyyy with dots in German
        // "3.5" would also pass as 3 May; the pattern tells which one is meant.
        var n = v is double d ? d : v is string s && (f.IndexOfAny([.. "dMyHhmst"]) < 0 || Regex.IsMatch(Regex.Replace(f, "\"[^\"]*\"|'[^']*'|\\\\.", ""), "[0#]")) ? Val.Typed(s) : null;
        try { return n is { } x ? Val.Show(x, f, c) : Val.ToDate(v).ToString(f, c); }
        catch (FormatException e) { throw new FlowException(L.T($"Format „{f}“ ist ungültig.", $"Format \"{f}\" is invalid."), e); }
    }
}
