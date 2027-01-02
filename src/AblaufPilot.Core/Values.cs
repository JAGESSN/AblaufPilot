using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AblaufPilot.Core;

/// <summary>Language of messages and action texts. Set once at start and when the user switches.</summary>
public static class L
{
    public static string Lang { get; set; } = "de";
    public static string T(string de, string en) => Lang == "en" ? en : de;
}

public sealed class FlowException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Objects that expose named properties to expressions, e.g. %Browser.Url%.</summary>
public interface IProps
{
    string Kind { get; }
    IReadOnlyDictionary<string, object?> Props { get; }
}

public sealed class Obj : OrderedDictionary<string, object?>
{
    public Obj() : base(StringComparer.OrdinalIgnoreCase) { }
}

/// <summary>A secret is usable by actions but never shown in variables, logs or errors.</summary>
public sealed class SecretText(object value, IEnumerable<string>? from = null)
{
    /// <summary>The secrets it was put together from. A message may quote just one of them.</summary>
    public IReadOnlyList<string> From { get; } = from is null ? [] : [.. from.Distinct().Take(20)];
    /// <summary>Text, number, yes/no or date, so that calculating with it still works.</summary>
    public object Value => value;
    public string Reveal() => Val.ToText(value);
    public override string ToString() => "••••••";
}

public sealed class Table
{
    public List<string> Columns { get; } = [];
    public List<List<object?>> Rows { get; } = [];

    public Table() { }
    public Table(IEnumerable<string> columns) => Columns.AddRange(columns);

    public void AddRow(IEnumerable<object?> cells)
    {
        var row = cells.ToList();
        while (Columns.Count < row.Count) AddColumn(UniqueName("Column" + (Columns.Count + 1)));
        while (row.Count < Columns.Count) row.Add("");
        Rows.Add(row);
    }

    public void AddColumn(string name, int at = -1)
    {
        if (Columns.Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new FlowException(L.T($"Spalte „{name}“ gibt es schon.", $"Column \"{name}\" already exists."));
        if (at < 0 || at > Columns.Count) at = Columns.Count;
        Columns.Insert(at, name);
        foreach (var r in Rows) r.Insert(at, "");
    }

    public string UniqueName(string name)
    {
        var n = name;
        for (var i = 2; Columns.Contains(n, StringComparer.OrdinalIgnoreCase); i++) n = name + "_" + i;
        return n;
    }

    /// <summary>Accepts a column name or a zero-based index.</summary>
    public int ColumnIndex(object? key)
    {
        if (Val.Open(key) is double d)
        {
            var i = (int)d;
            if (i >= 0 && i < Columns.Count) return i;
            if (Columns.IndexOf(Val.ToText(d)) is var named and >= 0) return named;
        }
        else
        {
            var name = Val.Raw(key);
            var i = Columns.FindIndex(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) return i;
            if (int.TryParse(name, out i) && i >= 0 && i < Columns.Count) return i;
        }
        throw new FlowException(L.T($"Spalte „{Val.ToText(key)}“ gibt es nicht. Vorhanden: {string.Join(", ", Columns)}",
            $"Column \"{Val.ToText(key)}\" does not exist. Available: {string.Join(", ", Columns)}"));
    }

    public Table Clone()
    {
        var t = new Table(Columns);
        foreach (var r in Rows) t.Rows.Add([.. r]);
        return t;
    }
}

public sealed record TableRow(Table Table, List<object?> Cells);

public sealed class FileItem(string path) : IProps
{
    public string FullPath { get; } = Path.GetFullPath(path);
    public string Kind => Directory.Exists(FullPath) ? "Folder" : "File";
    public IReadOnlyDictionary<string, object?> Props
    {
        get
        {
            var isDir = Directory.Exists(FullPath);
            FileSystemInfo i = isDir ? new DirectoryInfo(FullPath) : new FileInfo(FullPath);
            return new Obj
            {
                ["FullName"] = FullPath, ["Name"] = i.Name, ["NameWithoutExtension"] = Path.GetFileNameWithoutExtension(FullPath),
                ["Extension"] = i.Extension, ["Directory"] = Path.GetDirectoryName(FullPath) ?? "", ["Exists"] = i.Exists,
                ["Size"] = i is FileInfo { Exists: true } f ? (double)f.Length : 0d,
                ["CreationTime"] = i.Exists ? i.CreationTime : null, ["LastModified"] = i.Exists ? i.LastWriteTime : null,
            };
        }
    }
    public override string ToString() => FullPath;
}

public static partial class Val
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, WriteIndented = true, MaxDepth = 400, // two for every block inside a block
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Brings any CLR value into the small set of types the engine works with.</summary>
    public static object? Norm(object? v) => v switch
    {
        null or string or double or bool or DateTime or Table or TableRow or Obj or SecretText or FileItem or byte[] or IProps => v,
        List<object?> => v,
        int or long or short or byte or uint or ulong or float or decimal => Convert.ToDouble(v, Inv),
        DateTimeOffset o => o.LocalDateTime,
        DateOnly d => d.ToDateTime(TimeOnly.MinValue),
        TimeSpan t => t.ToString(),
        JsonElement j => FromJson(j),
        IDictionary d => ToObj(d),
        IEnumerable e => e.Cast<object?>().Select(Norm).ToList(),
        _ => v.ToString(),
    };

    static Obj ToObj(IDictionary d)
    {
        var o = new Obj();
        foreach (DictionaryEntry e in d) o[e.Key.ToString()!] = Norm(e.Value);
        return o;
    }

    public static string TypeName(object? v) => v switch
    {
        null => L.T("Leer", "Empty"), string => "Text", double => L.T("Zahl", "Number"), bool => L.T("Ja/Nein", "Boolean"),
        DateTime => L.T("Datum", "Date"), Table => L.T("Tabelle", "Table"), TableRow => L.T("Zeile", "Row"),
        List<object?> => L.T("Liste", "List"), Obj => L.T("Objekt", "Object"), SecretText => L.T("Geheim", "Secret"),
        byte[] => L.T("Binär", "Binary"), IProps p => p.Kind, _ => v.GetType().Name,
    };

    public static string NumText(double d) => Math.Abs(d) < 5e-16 ? "0" : d.ToString(Math.Abs(d) < 1e15 ? "0.###############" : "R", Inv); // never "-0"

    /// <summary>A double carries noise behind its 15th digit: 1.005 is stored as 1.00499… and 0.29 * 100 as 28.999… As a decimal it is what people see.</summary>
    static bool Exact(double d, out decimal m) { var ok = d == 0 || Math.Abs(d) is >= 1e-13 and < 1e15; m = ok ? (decimal)d : 0; return ok; }
    public static double Clean(double d) => Exact(d, out var m) ? (double)m : Math.Abs(d) < 5e-16 ? 0 : d; // what is left of 0.1 + 0.2 - 0.3 is nothing
    public static double Round(double d, int digits = 0) => digits < 0 ? throw new FlowException(L.T("Die Anzahl der Nachkommastellen darf nicht negativ sein.", "The number of decimal places must not be negative."))
        : Exact(d, out var m) ? (double)Math.Round(m, Math.Min(digits, 28), MidpointRounding.AwayFromZero) : Math.Round(d, Math.Min(digits, 15), MidpointRounding.AwayFromZero);
    public static string Show(double d, string format, CultureInfo c) => Exact(d, out var m) ? m.ToString(format, c) : d.ToString(format, c);

    public static string ToText(object? v) => v switch
    {
        null => "", string s => s, double d => Math.Abs(d) is >= 1e15 and <= 1e22 && d == Math.Floor(d) ? d.ToString("F0", Inv) : NumText(d), bool b => b ? "True" : "False",
        DateTime t => t.ToString(t.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm:ss", Inv),
        List<object?> l => string.Join(Environment.NewLine, l.Select(ToText)),
        Obj or Table or TableRow => ToJson(v),
        byte[] b => Convert.ToBase64String(b),
        _ => v.ToString() ?? "",
    };

    public static bool TryNum(object? v, out double d)
    {
        switch (v)
        {
            case double x: d = x; return true;
            case bool b: d = b ? 1 : 0; return true;
            case SecretText x: return TryNum(x.Value, out d);
            case string s:
                // "NaN" and "Infinity" are words here, and 1e999 is more than a number can hold.
                if (double.TryParse(s.Trim(), NumberStyles.Float, Inv, out d) && double.IsFinite(d)) return true;
                d = 0; return false;
            default: d = 0; return false;
        }
    }

    /// <summary>A number as people type it in the current language, e.g. 1.234,5 in German. Null when it is none.</summary>
    public static double? Typed(string s)
    {
        s = s.Trim();
        if (L.Lang == "en") { if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^[+-]?\d{1,3}(,\d{3})+(\.\d+)?$")) s = s.Replace(",", ""); }
        else if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^[+-]?(\d*|\d{1,3}(\.\d{3})+),\d+$") || System.Text.RegularExpressions.Regex.IsMatch(s, @"^[+-]?\d{1,3}(\.\d{3}){2,}$")) s = s.Replace(".", "").Replace(',', '.');
        return TryNum(s, out var n) && double.IsFinite(n) ? n : null;
    }

    /// <summary>A typed-in value: "5" means the number, "007" or "1.50" would lose something and stay text.</summary>
    public static object? Literal(string s) => TryNum(s, out var n) && NumText(n) == s ? n : s;

    public static double ToNum(object? v, string what = "") => TryNum(v, out var d) ? d
        : throw new FlowException(L.T($"{what}„{Short(v)}“ ist keine Zahl.", $"{what}\"{Short(v)}\" is not a number."));

    public static bool ToBool(object? v)
    {
        switch (v)
        {
            case bool b: return b;
            case double d: return d != 0;
            case null: return false;
            case string s:
                s = s.Trim().ToLowerInvariant();
                if (s is "true" or "1" or "ja" or "yes" or "wahr") return true;
                if (s is "" or "false" or "0" or "nein" or "no" or "falsch") return false;
                break;
            case SecretText x: try { return ToBool(x.Reveal()); } catch (FlowException) { break; } // the message below shows dots
        }
        throw new FlowException(L.T($"„{Short(v)}“ ist weder Ja noch Nein.", $"\"{Short(v)}\" is neither true nor false."));
    }

    /// <summary>Without the marks for the reading direction that Windows puts between the parts of a date.</summary>
    public static string Plain(string s) => s.Replace(((char)0x200E).ToString(), "").Replace(((char)0x200F).ToString(), "");
    public static DateTime ToDate(object? v)
    {
        if (v is DateTime t) return t;
        if (v is SecretText x)
            try { return ToDate(x.Value); }
            catch (FlowException) { throw new FlowException(L.T($"„{x}“ ist kein Datum.", $"\"{x}\" is not a date.")); }
        var s = Plain(ToText(v)).Trim();
        if (DateTime.TryParse(s, Inv, DateTimeStyles.None, out var r) && !s.Contains('.')) return r;
        if (DateTime.TryParse(s, CultureInfo.GetCultureInfo("de-DE"), DateTimeStyles.None, out r)) return r;
        if (DateTime.TryParse(s, Inv, DateTimeStyles.None, out r)) return r;
        throw new FlowException(L.T($"„{Short(v)}“ ist kein Datum.", $"\"{Short(v)}\" is not a date."));
    }

    public static List<object?> ToList(object? v) => v switch
    {
        List<object?> l => l,
        Table t => t.Rows.Select(r => (object?)new TableRow(t, r)).ToList(),
        TableRow r => r.Cells,
        Obj o => o.Values.ToList(),
        null or "" => [],
        // The line break at the end of a file begins no further line.
        string s => (s.EndsWith('\n') ? s[..^1] : s).Split('\n').Select(x => (object?)x.TrimEnd('\r')).ToList(),
        SecretText { Value: string s } x => ToList(s).Select(l => (object?)new SecretText(l!, Pieces(x))).ToList(),
        _ => [v],
    };

    /// <summary>A list with just one table, as a PDF gives it, means that table.</summary>
    public static Table ToTable(object? v) => (v is List<object?> { Count: 1 } l ? l[0] : v) as Table
        ?? throw new FlowException(L.T($"Es wird eine Tabelle erwartet, nicht {TypeName(v)}.", $"A table is expected, not {TypeName(v)}."));

    /// <summary>For actions that only read: rows collected in a list are a table too.</summary>
    public static Table RowsOrTable(object? v)
    {
        if (v is TableRow only) v = new List<object?> { only };
        // Plain values in a list are one row, lists in a list are several.
        if (v is List<object?> { Count: > 0 } p && !p.Any(x => x is Table or TableRow or Obj))
        {
            var one = new Table();
            if (p.All(x => x is List<object?>)) foreach (var r in p) one.AddRow((List<object?>)r!); else if (!p.Any(x => x is List<object?>)) one.AddRow(p); else return ToTable(v);
            return one;
        }
        if (v is not List<object?> l || !l.All(x => x is TableRow r && r.Table.Columns.SequenceEqual(((TableRow)l[0]!).Table.Columns))) return ToTable(v);
        var t = new Table(l.Count > 0 ? ((TableRow)l[0]!).Table.Columns : []);
        foreach (var r in l) t.AddRow(((TableRow)r!).Cells);
        return t;
    }

    public static bool AreEqual(object? a, object? b, bool ignoreCase = false)
    {
        if (a is SecretText || b is SecretText) return AreEqual(Bare(a), Bare(b), ignoreCase);
        if (a is bool || b is bool) { try { return ToBool(a) == ToBool(b); } catch (FlowException) { return false; } }
        if ((a is double || b is double) && Num(a, out var x) && Num(b, out var y)) return Clean(x) == Clean(y);
        if (a is DateTime || b is DateTime) { try { return ToDate(a) == ToDate(b); } catch (FlowException) { return false; } }
        return string.Equals(Raw(a), Raw(b), ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>A number, or a text that is one by the same rules as in Order.</summary>
    static bool Num(object? v, out double d) => TryNum(v, out d) || v is string s && CommaNum(s, out d);
    /// <summary>For searching: 9,50 finds the number 9.5, though its text is different.</summary>
    public static bool ByComma(object? v, string find) => Open(v) is double d && CommaNum(find, out var n) && Clean(d) == n;
    /// <summary>What replaces a number found that way: 8,25 is meant as a number too.</summary>
    public static object? Meant(object? with) => Num(Open(with), out var n) ? n : with;

    /// <summary>Null when there is no order: an empty value is neither before nor after a number or a date.</summary>
    public static int? Compare(object? a, object? b)
    {
        if (a is SecretText || b is SecretText)
            try { return Compare(Bare(a), Bare(b)); }
            catch (FlowException) { throw new FlowException(L.T("Der geheime Wert lässt sich nicht mit einem Datum vergleichen.", "The secret value cannot be compared with a date.")); }
        if (IsEmpty(a) != IsEmpty(b) && Order(IsEmpty(a) ? b : a).Rank is 1 or 2) return null;
        if (a is DateTime || b is DateTime) return ToDate(a).CompareTo(ToDate(b));
        return Order(a).CompareTo(Order(b));
    }

    /// <summary>What takes the place of a value after find and replace: a number stays a number and a date a date when it can.</summary>
    public static object? Replaced(object? old, object? now) => now is not string s ? now : old is double && TryNum(s, out var n) ? n : old is DateTime && IsDate(s, out var d) ? d : now;

    /// <summary>An independent copy, so changing one variable never changes another.</summary>
    public static object? Copy(object? v) => Map(v, x => x);

    /// <summary>Equal values, as AreEqual sees them, share a hash: 1 and "1.0", a date and its text, True and "true".</summary>
    public static int Hash(object? v)
    {
        var o = Order(v);
        return o.Rank < 3 ? Clean(o.Num).GetHashCode() : bool.TryParse(o.Text, out var b) ? (b ? 1d : 0d).GetHashCode() : o.Text.ToUpperInvariant().GetHashCode();
    }

    /// <summary>Order for sorting and comparing: empty, numbers, dates, text. Never fails and stays consistent for mixed values.</summary>
    public static SortKey Order(object? v)
    {
        v = Open(v);
        if (v is DateTime d) return new(2, d.Ticks, "");
        if (IsEmpty(v)) return new(0, 0, "");
        if (TryNum(v, out var n)) return new(1, Clean(n), "");
        var s = ToText(v);
        return CommaNum(s, out n) ? new(1, n, "") : IsDate(s, out d) ? new(2, d.Ticks, "") : new(3, 0, s);
    }
    /// <summary>A text that can only be a number with a comma: 9,50 or 1.234,56 or 1,234.56. "1,234" is 1.234 or 1234, depending on the country, and stays text.</summary>
    static bool CommaNum(string s, out double d)
    {
        s = s.Trim();
        var de = German().IsMatch(s);
        d = 0;
        return (de || English().IsMatch(s)) && TryNum(de ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", ""), out d) && (d = Clean(d)) is var _;
    }
    [System.Text.RegularExpressions.GeneratedRegex(@"^[+-]?((?![1-9][0-9]{0,2},[0-9]{3}$)[0-9]+,[0-9]+|[1-9][0-9]{0,2}(\.[0-9]{3})+,[0-9]+|[1-9][0-9]{0,2}(\.[0-9]{3}){2,})$")] private static partial System.Text.RegularExpressions.Regex German();
    [System.Text.RegularExpressions.GeneratedRegex(@"^[+-]?[1-9][0-9]{0,2}((,[0-9]{3})+\.[0-9]+|(,[0-9]{3}){2,})$")] private static partial System.Text.RegularExpressions.Regex English();
    /// <summary>A text that is a complete date, e.g. 2026-12-30 or 30.12.2026 08:15.</summary>
    static bool IsDate(string s, out DateTime d)
    {
        d = default;
        return IsoDate().IsMatch(s) && DateTime.TryParse(s, s.Contains('.') ? CultureInfo.GetCultureInfo("de-DE") : Inv, DateTimeStyles.None, out d);
    }
    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(\d{4}-\d{1,2}-\d{1,2}|\d{1,2}\.\d{1,2}\.\d{4})(\D|$)")] private static partial System.Text.RegularExpressions.Regex IsoDate();

    public readonly record struct SortKey(int Rank, double Num, string Text) : IComparable<SortKey>
    {
        public int CompareTo(SortKey o) => Rank != o.Rank ? Rank.CompareTo(o.Rank) : Rank == 3 ? string.Compare(Text, o.Text, StringComparison.CurrentCultureIgnoreCase) : Num.CompareTo(o.Num);
    }

    /// <summary>Text including revealed secrets. Only for passing a value into an action.</summary>
    public static string Raw(object? v) => ToText(HasSecret(v) ? Bare(v) : v);

    /// <summary>What a list, object, table or row holds.</summary>
    public static IEnumerable<object?> Parts(object? v) => v switch { List<object?> l => l, Obj o => o.Values, Table t => t.Rows, TableRow r => r.Cells, _ => [] };
    /// <summary>All secrets in a value, for the secret that is made from it.</summary>
    public static IEnumerable<string> Pieces(object? v) => v is SecretText s ? s.Reveal() is { Length: <= 8000 } own ? s.From.Append(own) : s.From : Parts(v).SelectMany(Pieces);
    public static bool HasSecret(object? v) => v is SecretText || Parts(v).Any(HasSecret);
    /// <summary>The value with its secrets revealed. Whatever is made from it has to go through Hide.</summary>
    public static object? Bare(object? v) => Map(v, Open);
    /// <summary>A copy in which every single value went through the function.</summary>
    static object? Map(object? v, Func<object?, object?> f)
    {
        switch (v)
        {
            case List<object?> l: return l.Select(x => Map(x, f)).ToList();
            case Obj o: var res = new Obj(); foreach (var k in o) res[k.Key] = Map(k.Value, f); return res;
            case Table t: var n = new Table(t.Columns); foreach (var r in t.Rows) n.Rows.Add([.. r.Select(x => Map(x, f))]); return n;
            case TableRow r: return new TableRow(new Table(r.Table.Columns), [.. r.Cells.Select(x => Map(x, f))]);
            default: return f(v);
        }
    }
    /// <summary>Like Seal, but also for what lists, tables and objects hold. When all of it is secret already, the value itself comes back, so a loop keeps its rows.</summary>
    public static object? SealAll(object? v)
    {
        static bool Shows(object? x) => x is string or double or bool or DateTime || Parts(x).Any(Shows);
        v = Norm(v);
        return Shows(v) ? Map(v, Seal) : v;
    }
    /// <summary>Makes texts secret, also those in a list. Yes/no and numbers stay plain.</summary>
    public static object? Hide(object? v, IEnumerable<string>? from = null) => Norm(v) switch { string s => new SecretText(s, from), DateTime d => new SecretText(d, from), List<object?> l => l.Select(x => Hide(x, from)).ToList(), var x => x };
    /// <summary>Like Bare, but leaves lists alone.</summary>
    public static object? Open(object? v) => v is SecretText s ? s.Value : v;
    /// <summary>A single value becomes secret, a number too. Lists, tables and objects stay as they are.</summary>
    public static object? Seal(object? v) => Norm(v) is var n && n is string or double or bool or DateTime ? new SecretText(n) : n;

    public static bool IsEmpty(object? v) => v switch
    {
        null => true, string s => s.Length == 0, List<object?> l => l.Count == 0, Table t => t.Rows.Count == 0,
        Obj o => o.Count == 0, SecretText s => s.Reveal().Length == 0, _ => false,
    };

    /// <summary>A position that does not fall inside an emoji, which takes two characters.</summary>
    public static int Cut(string s, int i) => i > 0 && i < s.Length && char.IsSurrogatePair(s[i - 1], s[i]) ? i - 1 : i;

    public static string Short(object? v, int max = 80)
    {
        var s = ToText(v).ReplaceLineEndings(" ");
        return s.Length > max ? s[..Cut(s, max)] + "…" : s;
    }

    static object? Plain(object? v) => v switch
    {
        Table t => t.Rows.Select(r => RowObj(t, r)).ToList(),
        TableRow r => RowObj(r.Table, r.Cells),
        List<object?> l => l.Select(Plain).ToList(),
        Obj o => PlainObj(o),
        DateTime d => d.ToString("s"),
        double d when d == Math.Floor(d) && Math.Abs(d) < 9.2e18 => (long)d,
        double d when !double.IsFinite(d) => null,
        null or string or bool or double => v,
        _ => ToText(v),
    };
    static Dictionary<string, object?> PlainObj(Obj o) => o.ToDictionary(k => k.Key, k => Plain(k.Value));
    static Dictionary<string, object?> RowObj(Table t, List<object?> r)
    {
        var d = new Dictionary<string, object?>();
        for (var i = 0; i < t.Columns.Count; i++) d[t.Columns[i]] = Plain(r[i]);
        return d;
    }

    static readonly JsonSerializerOptions Tight = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public static string ToJson(object? v, bool indent = false) =>
        JsonSerializer.Serialize(Plain(v), indent ? new JsonSerializerOptions(Tight) { WriteIndented = true } : Tight);

    public static object? ParseJson(string s)
    {
        try { using var d = JsonDocument.Parse(s); return FromJson(d.RootElement); }
        catch (JsonException e) { throw new FlowException(L.T("Ungültiges JSON: ", "Invalid JSON: ") + e.Message, e); }
    }

    public static object? FromJson(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                var o = new Obj();
                foreach (var p in e.EnumerateObject()) o[p.Name] = FromJson(p.Value);
                return o;
            case JsonValueKind.Array: return e.EnumerateArray().Select(FromJson).ToList();
            case JsonValueKind.String: return e.GetString();
            case JsonValueKind.Number:
                // Long ids do not fit into a number exactly; as text no digit is lost.
                var n = e.GetDouble();
                var raw = e.GetRawText();
                return raw.Length > 15 && raw.AsSpan().TrimStart('-').IndexOfAnyExceptInRange('0', '9') < 0 && System.Numerics.BigInteger.Parse(raw, Inv) != new System.Numerics.BigInteger(n) ? raw : n;
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            default: return null;
        }
    }

    /// <summary>Compact, size-limited view of a value for the variables pane.</summary>
    public static object Preview(object? v)
    {
        const int maxRows = 200;
        return v switch
        {
            Table t => new { type = TypeName(v), text = $"{t.Rows.Count} × {t.Columns.Count}", columns = t.Columns.ToArray(), rows = t.Rows.Take(maxRows).Select(r => r.Select(c => Short(c, 200)).ToArray()).ToArray(), total = t.Rows.Count },
            List<object?> l => new { type = TypeName(v), text = L.T($"{l.Count} Einträge", $"{l.Count} items"), rows = l.Take(maxRows).Select(c => new[] { Short(c, 500) }).ToArray(), total = l.Count },
            TableRow r => new { type = TypeName(v), text = Short(v, 200), columns = r.Table.Columns.ToArray(), rows = new[] { r.Cells.Select(c => Short(c, 200)).ToArray() }, total = 1 },
            Obj o => new { type = TypeName(v), text = L.T($"{o.Count} Felder", $"{o.Count} fields"), rows = o.Take(maxRows).Select(k => new[] { k.Key, Short(k.Value, 500) }).ToArray(), total = o.Count },
            byte[] b => new { type = TypeName(v), text = $"{b.Length} Bytes" },
            _ => new { type = TypeName(v), text = ToText(v) is { Length: > 4000 } s ? s[..Cut(s, 4000)] + "…" : ToText(v) },
        };
    }
}
