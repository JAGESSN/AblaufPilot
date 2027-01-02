using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using Xl = DocumentFormat.OpenXml.Spreadsheet;

namespace AblaufPilot.Actions;

public sealed class ExcelRef(XLWorkbook wb, string path) : IProps, IAsyncDisposable
{
    public XLWorkbook Book => wb;
    public string FilePath { get; set; } = path;
    public IXLWorksheet Sheet { get; set; } = wb.Worksheets.First();
    public string Kind => "Excel";
    public IReadOnlyDictionary<string, object?> Props => new Obj { ["Path"] = FilePath, ["ActiveSheet"] = Sheet.Name, ["SheetCount"] = (double)wb.Worksheets.Count };
    public override string ToString() => FilePath.Length > 0 ? FilePath : L.T("Neue Mappe", "New workbook");
    public bool Closed { get; private set; }
    public ValueTask DisposeAsync() { Closed = true; wb.Dispose(); return default; }

    /// <summary>Writes a warning to the log of the running action.</summary>
    public Action<string>? Warn { get; set; }
    /// <summary>Cells changed since formulas were last checked.</summary>
    readonly List<Area> _changes = [];
    readonly Dictionary<string, bool> _unknown = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<(IXLWorksheet, int, string), FormulaInfo> _infos = [];
    readonly Dictionary<string, (string? Sheet, (int Y1, int X1, int Y2, int X2) Box)[]> _refs = [];
    List<IXLCell>? _formulas; List<IXLCell> _clock = [], _loose = []; Dictionary<FormulaInfo, List<IXLCell>> _blind = [];
    readonly Dictionary<(IXLWorksheet, int, int), XLCellValue> _results = []; List<(IXLCell Cell, string Formula)> _swaps = [];
    bool _tracked, _lost, _settled, _edited, _warned; int _alone; DateTime _day;

    sealed record Area(IXLWorksheet S, int Y1, int X1, int Y2, int X2)
    {
        public bool Hits(Area o) => S == o.S && Y1 <= o.Y2 && o.Y1 <= Y2 && X1 <= o.X2 && o.X1 <= X2;
        public bool Covers(Area o) => S == o.S && Y1 <= o.Y1 && o.Y2 <= Y2 && X1 <= o.X1 && o.X2 <= X2;
        public bool Has(IXLCell c) => S == c.Worksheet && c.Address is var a && a.RowNumber >= Y1 && a.RowNumber <= Y2 && a.ColumnNumber >= X1 && a.ColumnNumber <= X2;
    }
    static Area Of(IXLRangeBase r) { var a = r.RangeAddress; return new(a.Worksheet!, a.FirstAddress.RowNumber, a.FirstAddress.ColumnNumber, a.LastAddress.RowNumber, a.LastAddress.ColumnNumber); }
    /// <summary>What a formula depends on. Text: the formula with tables and names replaced by their cells. Blind: ClosedXML does not notice changes. Foreign: ClosedXML would look on the wrong sheet. Exact: all cells it reads are known. Clock: depends on time or chance. Rows: depends on hidden rows. Missing: names a sheet that does not exist.</summary>
    sealed class FormulaInfo
    {
        public string Text = ""; public readonly List<Area> Areas = []; public readonly List<string> Unknown = [];
        public bool Blind, Foreign, Clock, Rows, Missing, Exact = true;
        public bool Loose => Unknown.Count > 0 && (Clock || Unknown.Exists(u => u.ToUpperInvariant() is "INDIRECT" or "OFFSET"));
        public void Add(FormulaInfo o) { Areas.AddRange(o.Areas); Unknown.AddRange(o.Unknown); Blind |= o.Blind; Foreign |= o.Foreign; Clock |= o.Clock; Rows |= o.Rows; Missing |= o.Missing; Exact &= o.Exact; }
    }
    const string Name = @"[\p{L}_\\][\w.\\]*", Cells = @"(?:\$?[A-Za-z]{1,3}\$?\d+(?::\$?[A-Za-z]{1,3}\$?\d+)?|\$?[A-Za-z]{1,3}:\$?[A-Za-z]{1,3}|\$?\d+:\$?\d+)(?![\w.(\[!])";
    static readonly Regex Token = new($@"""[^""]*""|(?:(?:'(?:[^']|'')+'|[\p{{L}}_\d][\w.]*)!)?\#[A-Z][A-Z/0]*[!?A]|(?<ext>(?:'[^'\[]*\[[^']*'|\[[^\]]*\][\w.]*)![\w.$:]+)|(?:(?<sheet>'(?:[^']|'')+'|[\p{{L}}_\d][\w.]*(?::[\w.]+)?)!)?(?:(?<table>{Name})(?<part>\[(?:[^\[\]]|\[[^\[\]]*\])*\])|(?<fn>{Name})\(|(?<ref>{Cells})|(?<name>{Name}))|\d[\d.]*(?:E[+-]?\d+)?", RegexOptions.Compiled);

    FormulaInfo Info(IXLCell c)
    {
        var f = c.FormulaA1; var row = f.Contains("[#This Row]") || f.Contains("[@") ? c.Address.RowNumber : 0;
        if (!_infos.TryGetValue((c.Worksheet, row, f), out var i)) _infos[(c.Worksheet, row, f)] = i = Resolve(c.Worksheet, row, f, 0);
        return i;
    }
    FormulaInfo Resolve(IXLWorksheet s, int row, string f, int depth)
    {
        var r = new FormulaInfo();
        string Cell(IXLRangeBase g, bool whole = false)
        {
            var a = g.RangeAddress; r.Areas.Add(Of(g));
            return $"'{a.Worksheet!.Name.Replace("'", "''")}'!{a.FirstAddress.ToStringFixed()}:{a.LastAddress.ToStringFixed()}";
        }
        r.Text = Token.Replace(f, m =>
        {
            string G(string g) => m.Groups[g].Value; bool Is(string g) => m.Groups[g].Success;
            var sheet = G("sheet"); if (sheet.StartsWith('\'')) sheet = sheet[1..^1].Replace("''", "'");
            if (Is("ext")) r.Exact = false;
            else if (Is("fn"))
            {
                r.Clock |= G("fn").ToUpperInvariant() is "TODAY" or "NOW" or "RAND" or "RANDBETWEEN"; r.Rows |= G("fn").ToUpperInvariant() is "SUBTOTAL" or "AGGREGATE";
                if (Unknown(s, G("fn"))) r.Unknown.Add(Regex.Replace(G("fn"), @"^(_xlfn\.|_xlws\.)+", ""));
            }
            else if (Is("table"))
            {
                r.Blind = true;
                if (Table(G("table")) is not { } t) { r.Exact = false; return m.Value; }
                var all = Cell(Part(t, G("part"), row, out var plain)); if (t.Worksheet == s) return m.Value;
                r.Foreign = true; r.Exact &= plain; return all;
            }
            else if (Is("ref"))
            {
                var ends = sheet.Length == 0 ? [s] : sheet.Split(':').Select(n => wb.TryGetWorksheet(n, out var w) ? w : null).ToList();
                r.Missing |= ends.Contains(null);
                if (ends.Contains(null) || ends.Count > 2) { r.Exact = false; return m.Value; }
                if (ends.Count == 2) { r.Blind = true; r.Exact = false; }
                foreach (var w in wb.Worksheets.Where(w => w.Position >= ends.Min(e => e!.Position) && w.Position <= ends.Max(e => e!.Position))) Cell(w.Range(G("ref"))!);
            }
            else if (Is("name"))
            {
                IXLWorksheet? at = s; if (sheet.Length > 0) wb.TryGetWorksheet(sheet, out at);
                if ((at?.DefinedNames.FirstOrDefault(Same) ?? wb.DefinedNames.FirstOrDefault(Same)) is { } d)
                {
                    if (depth > 8) { r.Exact = false; return m.Value; }
                    var i = Resolve(s, row, d.RefersTo.TrimStart('='), depth + 1); r.Add(i);
                    if (i.Blind) return Regex.IsMatch(i.Text, @"^('[^']+'![$\w:]+|[\w.]+\[[^\[\]]*\])$") ? i.Text : $"({i.Text})";
                }
                else if (Table(G("name")) is { } t) { r.Blind = r.Foreign = true; return Cell(t.DataRange); }
                bool Same(IXLDefinedName d) => d.Name.Equals(G("name"), StringComparison.OrdinalIgnoreCase);
            }
            return m.Value;
        });
        // SUMIF and AVERAGEIF take as many cells as they check, however many are given.
        var plain = Token.Replace(f, m => new string('x', m.Length - 1) + (m.Groups["fn"].Success ? '(' : 'x'));
        foreach (Match m in Token.Matches(f).Where(m => m.Groups["fn"].Value.ToUpperInvariant() is "SUMIF" or "AVERAGEIF"))
        {
            var cuts = new List<int> { m.Index + m.Length }; var end = cuts[0];
            for (var open = 1; end < f.Length && (open += plain[end] is '(' or '{' ? 1 : plain[end] is ')' or '}' ? -1 : 0) > 0; end++) if (open == 1 && plain[end] == ',') cuts.Add(end + 1);
            if (cuts.Count != 3 || depth > 8 || Resolve(s, row, f[cuts[0]..(cuts[1] - 1)], depth + 1).Areas is not [var check] || Resolve(s, row, f[cuts[2]..end], depth + 1).Areas is not [var sum]) continue;
            var size = sum with { Y2 = Math.Min(sum.Y1 + check.Y2 - check.Y1, XLHelper.MaxRowNumber), X2 = Math.Min(sum.X1 + check.X2 - check.X1, XLHelper.MaxColumnNumber) };
            if (!sum.Covers(size)) { r.Areas.Add(size); r.Blind = true; }
        }
        // What is left between the known parts must not form a reference, as in A1:INDEX(B:B,3) or A1#.
        if (Token.Replace(f, m => m.Groups["fn"].Success ? "(" : "").AsSpan().IndexOfAny(":#[") >= 0) r.Exact = false;
        return r;
    }
    bool Unknown(IXLWorksheet s, string name)
    {
        if (_unknown.TryGetValue(name, out var u)) return u;
        try { u = s.Evaluate(name + "()") is { IsError: true } v && v.GetError() == XLError.NameNotRecognized; } catch (Exception e) when (e is not OutOfMemoryException) { } // known, only the arguments are missing
        return _unknown[name] = u;
    }
    IXLTable? Table(string name) => wb.Worksheets.SelectMany(s => s.Tables).FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    /// <summary>The cells of Table[Column] or Table[[A]:[B]]. Other forms may give more cells than needed. plain: exactly these cells.</summary>
    static IXLRangeBase Part(IXLTable t, string part, int row, out bool plain)
    {
        var a = t.RangeAddress; int X(string n) => t.Fields.FirstOrDefault(f => f.Name.Equals(n.Trim(), StringComparison.OrdinalIgnoreCase)) is { } f ? a.FirstAddress.ColumnNumber + f.Index : 0;
        var ends = Regex.Match(part, @"^\[\[([^\[\]#@]+)\]:\[([^\[\]#@]+)\]\]$") is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) : (part[1..^1], part[1..^1]);
        var (one, two) = (X(ends.Item1), X(ends.Item2)); plain = one > 0 && two > 0 || part == "[]";
        if (plain && t.DataRange is { } d) return one > 0 ? t.Worksheet.Range(d.RangeAddress.FirstAddress.RowNumber, Math.Min(one, two), d.RangeAddress.LastAddress.RowNumber, Math.Max(one, two)) : d;
        plain = false;
        var cols = Regex.Matches(part, @"\[@?([^\[\]@]+)\]|@([^\[\]]+)").Select(m => m.Groups[1].Value + m.Groups[2].Value).Where(n => !n.StartsWith('#')).Select(X).ToList();
        if (cols.Count == 0 || cols.Contains(0)) cols = [a.FirstAddress.ColumnNumber, a.LastAddress.ColumnNumber];
        var here = row >= a.FirstAddress.RowNumber && row <= a.LastAddress.RowNumber && (part.Contains("[#This Row]") || part.Contains('@'));
        return t.Worksheet.Range(here ? row : a.FirstAddress.RowNumber, cols.Min(), here ? row : a.LastAddress.RowNumber, cols.Max());
    }

    /// <summary>For actions that change the content of these cells. Call it before the change.</summary>
    public void Changed(IXLWorksheet s, int row, int column, int rows = 1, int columns = 1) 
    {
        Track(); int y = Math.Clamp(row + rows - 1, row, XLHelper.MaxRowNumber), x = Math.Clamp(column + columns - 1, column, XLHelper.MaxColumnNumber);
        if (s.Range(row, column, y, x).CellsUsed(XLCellsUsedOptions.Contents, c => c.HasFormula && Info(c).Missing).Any()) Forget();
        _changes.Add(new(s, row, column, y, x)); _edited = true; _settled = false;
    }
    /// <summary>ClosedXML fails when it is to move or replace a formula it follows and whose sheet does not exist. A sheet that comes and goes makes it follow none and treat all as outdated until the next calculation.</summary>
    void Forget() => Spare().Delete();
    /// <summary>For deleting a sheet. ClosedXML leaves the formulas as they are, and they would take a new sheet of that name for the old one.</summary>
    public void Drop(IXLWorksheet s)
    {
        Moved(); Forget(); var formulas = wb.Worksheets.Where(w => w != s).SelectMany(w => w.CellsUsed(XLCellsUsedOptions.Contents, c => c.HasFormula)).ToList();
        string Cut(string f) => Token.Replace(f, m =>
        {
            string G(string g) => m.Groups[g].Value; var ends = SheetIn(m).Split(':');
            if (ends.Length == 1) return m.Groups["fn"].Success || !ends[0].Equals(s.Name, StringComparison.OrdinalIgnoreCase) && (ends[0].Length > 0 || G("table") + G("name") is not { Length: > 0 } t || Table(t)?.Worksheet != s) ? m.Value : "#REF!";
            var i = Array.FindIndex(ends, n => n.Equals(s.Name, StringComparison.OrdinalIgnoreCase)); if (i < 0 || !wb.TryGetWorksheet(ends[1 - i], out var o)) return m.Value;
            if (o == s) return "#REF!";
            ends[i] = wb.Worksheets.First(w => w.Position == s.Position + Math.Sign(o.Position - s.Position)).Name; // the sheets in between remain
            return $"'{string.Join(":", ends.Distinct()).Replace("'", "''")}'!{G("ref")}";
        });
        foreach (var c in formulas)
        {
            var f = Cut(c.FormulaA1); if (f == c.FormulaA1) continue;
            if (!c.HasArrayFormula) c.FormulaA1 = f; else if (c.FormulaReference.FirstAddress.Equals(c.Address)) c.Worksheet.Range(c.FormulaReference).FormulaArrayA1 = f;
        }
        foreach (var n in wb.DefinedNames.Concat(wb.Worksheets.SelectMany(w => w.DefinedNames)).ToList()) if (Cut(n.RefersTo) is var f && f != n.RefersTo) n.RefersTo = f;
        s.Delete(); Moved();
    }
    public void Changed(IXLRangeBase r, bool formulas = true) { var a = r.RangeAddress; Changed(a.Worksheet!, a.FirstAddress.RowNumber, a.FirstAddress.ColumnNumber, a.RowSpan, a.ColumnSpan); if (formulas) FormulasChanged(); }
    public void FormulasChanged() { _formulas = null; _settled = false; }
    /// <summary>Call it after sorting, which swaps cells without telling the formulas over them.</summary>
    public void Sorted(IXLRange r) { foreach (var c in r.Cells()) Touch(c); }
    /// <summary>For actions that hide or show rows. ClosedXML does not notice that at all.</summary>
    public void RowsChanged() { foreach (var c in Formulas().Where(c => Info(c).Rows).ToList()) { Changed(c.Worksheet, c.Address.RowNumber, c.Address.ColumnNumber); Touch(c); } }
    /// <summary>For actions that move cells or change sheets. ClosedXML then treats all formulas as outdated.</summary>
    public void Moved() { if (_infos.Values.Any(i => i.Missing)) Forget(); FormulasChanged(); _infos.Clear(); _edited = true; }
    /// <summary>For actions that insert or delete cells. What ClosedXML would adjust wrongly is worked out before and set afterwards.</summary>
    public void Shift(Action a, IXLRangeBase at, bool left, bool insert = false)
    {
        if (!insert && at.Worksheet.Tables.FirstOrDefault(t => t.DataRange is { } r && Of(at).Covers(Of(r)) && !Of(at).Covers(Of(t))) is { } last)
            throw new FlowException(L.T($"Die Tabelle „{last.Name}“ braucht mindestens eine Datenzeile, deshalb lässt sich die letzte nicht löschen. Zum Leeren bitte „Zellen in Excel leeren“ verwenden.", $"The table \"{last.Name}\" needs at least one data row, so the last one cannot be deleted. To empty it, use \"Clear cells in Excel worksheet\"."));
        Moved(); var after = Adjust(at, left, insert); if (at.Worksheet.AutoFilter is { IsEnabled: true } f) after.Add(MoveFilter(f, Of(at), left, insert));
        try { a(); if (insert && left) NameColumns(at.Worksheet); } finally { foreach (var set in after) set(); }
    }
    /// <summary>ClosedXML gives a filter a broken range when more than its cells are deleted, and leaves its conditions at their column numbers.</summary>
    static Action MoveFilter(IXLAutoFilter f, Area d, bool left, bool insert)
    {
        var g = Of(f.Range); if (!insert && d.Covers(g)) { f.Clear(); return () => { }; }
        if (left ? d.Y1 > g.Y1 || d.Y2 < g.Y2 : d.X1 > g.X1 || d.X2 < g.X2) return () => { };
        var (a, b) = left ? Slide(g.X1, g.X2, d.X1, d.X2, insert, XLHelper.MaxColumnNumber) : Slide(g.Y1, g.Y2, d.Y1, d.Y2, insert, XLHelper.MaxRowNumber);
        return () =>
        {
            (left ? d.S.Range(g.Y1, a, g.Y2, b) : d.S.Range(a, g.X1, b, g.X2)).SetAutoFilter();
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance; // the library has no other way to move a condition
            if (!left || f.GetType().GetField("_columns", hidden)?.GetValue(f) is not System.Collections.IDictionary all) return;
            var old = all.Keys.Cast<int>().Select(n => (At: g.X1 + n - 1, Column: all[n]!)).ToList(); all.Clear();
            foreach (var (x, c) in old.Where(o => insert || o.At < d.X1 || o.At > d.X2)) { var n = Slide(x, x, d.X1, d.X2, insert, XLHelper.MaxColumnNumber).Item1 - a + 1; c.GetType().GetField("_column", hidden)?.SetValue(c, n); all[n] = c; }
        };
    }
    /// <summary>What stays behind after clearing the filter of a table would make saving fail.</summary>
    public static void Unfilter(IXLTable t)
    {
        t.AutoFilter.Clear(); (t.AutoFilter.GetType().GetField("_columns", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(t.AutoFilter) as System.Collections.IDictionary)?.Clear();
    }
    /// <summary>ClosedXML numbers new table columns by their position, even when another column already has that name.</summary>
    static void NameColumns(IXLWorksheet s)
    {
        foreach (var t in s.Tables.Where(t => t.ShowHeaderRow))
        {
            var heads = s.Range(t.RangeAddress).FirstRow().Cells().ToList(); var names = heads.Select(c => c.GetString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < heads.Count; i++) if (heads[i].Value.IsBlank) { var n = i + 1; while (!names.Add("Column" + n)) n++; heads[i].Value = "Column" + n; }
        }
    }
    /// <summary>Prepares formulas for inserting or deleting at these cells, where ClosedXML makes mistakes: references to deleted cells would point to their neighbours, whole columns and rows would not grow, array formulas would become normal ones, and names would keep only their cell references. Returns what sets them right afterwards.</summary>
    List<Action> Adjust(IXLRangeBase at, bool left, bool insert)
    {
        var d = Of(at);
        var beyond = left ? d with { X2 = XLHelper.MaxColumnNumber } : d with { Y2 = XLHelper.MaxRowNumber };
        var open = new List<string>(); var tables = d.S.Tables.Any(); IXLWorksheet? spare = null; var after = new List<Action>(); var taken = new List<IXLCell>();
        foreach (var c in wb.Worksheets.SelectMany(s => s.CellsUsed(XLCellsUsedOptions.Contents, c => c.HasFormula)).ToList())
        {
            var old = c.FormulaA1; var ok = true;
            if (c.HasArrayFormula)
            {
                var r = c.FormulaReference; if (r.FirstAddress.RowNumber != c.Address.RowNumber || r.FirstAddress.ColumnNumber != c.Address.ColumnNumber) continue;
                var g = new Area(c.Worksheet, r.FirstAddress.RowNumber, r.FirstAddress.ColumnNumber, r.LastAddress.RowNumber, r.LastAddress.ColumnNumber); if (!insert && d.Covers(g)) continue;
                var cells = c.Worksheet.Range(r); var to = g; ok = !c.Worksheet.MergedRanges.Any(m => m.Intersects(cells)) && !c.Worksheet.Tables.Any(t => t.Intersects(cells)); // the library refuses array formulas there
                if (beyond.Hits(g))
                {
                    if (left ? d.Y1 > g.Y1 || d.Y2 < g.Y2 : d.X1 > g.X1 || d.X2 < g.X2) ok = false; // torn apart
                    if (left) { var (x1, x2) = Slide(g.X1, g.X2, d.X1, d.X2, insert, XLHelper.MaxColumnNumber); to = g with { X1 = x1, X2 = x2 }; } else { var (y1, y2) = Slide(g.Y1, g.Y2, d.Y1, d.Y2, insert, XLHelper.MaxRowNumber); to = g with { Y1 = y1, Y2 = y2 }; }
                }
                if (ok)
                {
                    var f = Adjust(c.Worksheet, old, d, beyond, left, insert, ref ok); spare ??= Spare();
                    try { spare.Range("A1").FormulaArrayA1 = f; after.Add(() => to.S.Range(to.Y1, to.X1, to.Y2, to.X2).FormulaArrayA1 = f); taken.AddRange(cells.Cells()); } catch (Exception e) when (e is not OutOfMemoryException) { ok = false; }
                    ok &= to.Y2 - to.Y1 == g.Y2 - g.Y1 && to.X2 - to.X1 == g.X2 - g.X1;
                }
            }
            else if (!d.Has(c) || insert)
            {
                if (!Names(c.Worksheet, old, d, beyond, left, insert, tables)) continue;
                var f = Adjust(c.Worksheet, old, d, beyond, left, insert, ref ok); int y = c.Address.RowNumber, x = c.Address.ColumnNumber;
                if (beyond.Has(c)) { if (left) x = Slide(x, x, d.X1, d.X2, insert, XLHelper.MaxColumnNumber).Item1; else y = Slide(y, y, d.Y1, d.Y2, insert, XLHelper.MaxRowNumber).Item1; }
                after.Add(() => c.Worksheet.Cell(y, x).FormulaA1 = f);
            }
            if (!ok) open.Add($"{c.Worksheet.Name}!{c.Address}");
        }
        foreach (var c in taken) c.FormulaA1 = "";
        spare?.Delete();
        foreach (var n in wb.DefinedNames.Concat(wb.Worksheets.SelectMany(s => s.DefinedNames)))
        {
            var ok = true; var f = Adjust(d.S, n.RefersTo, d, beyond, left, insert, ref ok);
            n.RefersTo = $"'{d.S.Name.Replace("'", "''")}'!$A$1"; after.Add(() => n.RefersTo = f); // it stops halfway at a name without any cell
            if (!ok) open.Add(n.Name);
        }
        if (open.Count == 0) return after;
        var all = string.Join(", ", open.Take(10)) + (open.Count > 10 ? " …" : "");
        Warn?.Invoke(L.T($"Nach dem Einfügen oder Löschen sind diese Formeln möglicherweise nicht richtig angepasst. Bitte prüfen: {all}", $"After inserting or deleting, these formulas may not be adjusted correctly. Please check: {all}"));
        return after;
    }
    /// <summary>Where a to b end up after inserting or deleting p to q.</summary>
    static (int, int) Slide(int a, int b, int p, int q, bool insert, int max)
    {
        var n = q - p + 1; return insert ? (Math.Min(a >= p ? a + n : a, max), Math.Min(b >= p ? b + n : b, max)) : (a > q ? a - n : Math.Min(a, p), b > q ? b - n : b >= p ? p - 1 : b);
    }
    static string SheetIn(Match m) => m.Groups["sheet"].Value is ['\'', ..] s ? s[1..^1].Replace("''", "'") : m.Groups["sheet"].Value;
    static readonly Regex Ends = new(@"^(\$?)([A-Za-z]*)(\$?)(\d*)(:?)(\$?)([A-Za-z]*)(\$?)(\d*)$", RegexOptions.Compiled);
    static (int Y1, int X1, int Y2, int X2) Box(GroupCollection p)
    {
        int X(int i, int none) => p[i].Length > 0 ? XLHelper.GetColumnNumberFromLetter(p[i].Value.ToUpperInvariant()) : none; int Y(int i, int none) => p[i].Length > 0 ? int.Parse(p[i].Value) : none;
        var (y, x) = (Y(4, 1), X(2, 1)); return p[5].Length == 0 ? (y, x, y, x) : (y, x, Y(9, XLHelper.MaxRowNumber), X(7, XLHelper.MaxColumnNumber));
    }
    /// <summary>Whether a formula can need a change. What it says is remembered, so deleting many single rows stays fast.</summary>
    bool Names(IXLWorksheet s, string f, Area d, Area beyond, bool left, bool insert, bool tables)
    {
        if (!_refs.TryGetValue(f, out var refs))
        {
            if (_refs.Count > 100000) _refs.Clear();
            _refs[f] = refs = [.. Token.Matches(f).Where(m => m.Groups["ref"].Success || m.Groups["table"].Success || m.Groups["name"].Success).Select(m => m.Groups["ref"].Success ? (SheetIn(m), Box(Ends.Match(m.Groups["ref"].Value).Groups)) : ((string?)null, default))];
        }
        foreach (var (sheet, (y1, x1, y2, x2)) in refs)
        {
            if (sheet is null) { if (tables && !insert) return true; continue; }
            var own = Own(sheet) || sheet.Contains(':') || insert && (left ? y1 == 1 && y2 == XLHelper.MaxRowNumber : x1 == 1 && x2 == XLHelper.MaxColumnNumber); if (insert && !own || !(sheet.Length == 0 ? s == d.S : sheet.Contains(':') || sheet.Equals(d.S.Name, StringComparison.OrdinalIgnoreCase))) continue;
            var w = own ? beyond : d; if (Math.Min(y1, y2) <= w.Y2 && Math.Max(y1, y2) >= w.Y1 && Math.Min(x1, x2) <= w.X2 && Math.Max(x1, x2) >= w.X1) return true;
        }
        return false;
    }
    /// <summary>ClosedXML does not move references to a sheet with an apostrophe in its name.</summary>
    static bool Own(string sheet) => sheet.Contains('\'');
    /// <summary>The formula as it has to be afterwards: a reference to deleted cells only becomes #REF!, others keep the rest and move along. ok: false when a reference would need a change that is not known here.</summary>
    string Adjust(IXLWorksheet s, string f, Area d, Area beyond, bool left, bool insert, ref bool ok)
    {
        var fine = true;
        var r = Token.Replace(f, m =>
        {
            string G(string g) => m.Groups[g].Value;
            if (m.Groups["table"].Success || m.Groups["name"].Success)
            {
                if (Table(G("table") + G("name")) is not { } t || t.Worksheet != d.S || insert) return m.Value;
                IXLRangeAddress whole = t.RangeAddress, part = Part(t, m.Groups["part"].Success ? G("part") : "[]", 0, out _).RangeAddress;
                bool Gone(int x1, int x2) => d.Covers(new(d.S, whole.FirstAddress.RowNumber, x1, whole.LastAddress.RowNumber, x2)); int first = part.FirstAddress.ColumnNumber, last = part.LastAddress.ColumnNumber;
                var named = Regex.IsMatch(Regex.Replace(G("part"), @"\[#[^\]]*\]", ""), @"[^\[\],:@\s]"); // [[A]:[C]] needs both columns
                return named ? Gone(first, first) || Gone(last, last) ? "#REF!" : m.Value : Gone(first, last) ? "#REF!" : m.Value;
            }
            if (!m.Groups["ref"].Success) return m.Value;
            var sheet = SheetIn(m); var ends = sheet.Length == 0 ? [s] : sheet.Split(':').Select(n => wb.TryGetWorksheet(n, out var w) ? w : null).ToList();
            if (ends.Contains(null) || !(ends.Min(e => e!.Position) <= d.S.Position && ends.Max(e => e!.Position) >= d.S.Position)) return m.Value;
            var p = Ends.Match(G("ref")).Groups; var (y1, x1, y2, x2) = Box(p);
            var g = new Area(d.S, Math.Min(y1, y2), Math.Min(x1, x2), Math.Max(y1, y2), Math.Max(x1, x2)); var hit = !insert && d.Hits(g);
            if (ends.Count > 1) { if (hit || ends[1] == d.S && beyond.Hits(g)) fine = false; return m.Value; }
            if (!beyond.Hits(g)) return m.Value;
            // An end of a range such as A1:INDEX(B:B,2), whose other end is not known here.
            if (hit && (x1 > x2 || y1 > y2 || f[..m.Index].TrimEnd().EndsWith(':') || f[(m.Index + m.Length)..].TrimStart().StartsWith(':'))) { fine = false; return m.Value; }
            if (hit && d.Covers(g)) return "#REF!";
            if (left && p[2].Length > 0 && d.Y1 <= g.Y1 && d.Y2 >= g.Y2) (x1, x2) = Slide(x1, x2, d.X1, d.X2, insert, XLHelper.MaxColumnNumber);
            else if (!left && p[4].Length > 0 && d.X1 <= g.X1 && d.X2 >= g.X2) (y1, y2) = Slide(y1, y2, d.Y1, d.Y2, insert, XLHelper.MaxRowNumber);
            string Col(int i, int x) => p[i].Length > 0 ? XLHelper.GetColumnLetterFromNumber(x) : ""; string Row(int i, int y) => p[i].Length > 0 ? y.ToString() : "";
            return m.Value[..^G("ref").Length] + p[1].Value + Col(2, x1) + p[3].Value + Row(4, y1) + p[5].Value + p[6].Value + Col(7, x2) + p[8].Value + Row(9, y2);
        });
        ok &= fine; return r;
    }
    IXLWorksheet Spare() => wb.AddWorksheet("T_" + Guid.NewGuid().ToString("N")[..20]);
    /// <summary>Call at the start of an action.</summary>
    public void Begin(Action<string> warn) { Warn = warn; _alone = 0; }

    List<IXLCell> Formulas()
    {
        if (_formulas is not null) return _formulas;
        _formulas = [.. wb.Worksheets.SelectMany(s => s.CellsUsed(XLCellsUsedOptions.Contents, c => c.HasFormula))]; (_clock, _loose, _blind) = ([], [], []);
        foreach (var c in _formulas)
        {
            var i = Info(c);
            if (i.Loose) _loose.Add(c); else if (i.Clock) _clock.Add(c);
            if (!i.Blind && !_lost) continue;
            if (!_blind.TryGetValue(i, out var l)) _blind[i] = l = [];
            l.Add(c);
        }
        return _formulas;
    }
    /// <summary>ClosedXML marks dependent formulas only after its first calculation, so one cell far outside is calculated and removed again. Without this, writing would go unnoticed.</summary>
    void Track()
    {
        if (_tracked || Formulas() is not { Count: > 0 } all) return;
        _tracked = true;
        var s = all[0].Worksheet; var far = s.Cell(XLHelper.MaxRowNumber, Math.Min((s.LastColumnUsed(XLCellsUsedOptions.All)?.ColumnNumber() ?? 0) + 1, XLHelper.MaxColumnNumber));
        far.FormulaA1 = "0"; Settle([.. all.Where(c => c.NeedsRecalculation), far]); far.Clear(XLClearOptions.Contents);
    }
    /// <summary>Marks what ClosedXML does not notice itself: formulas over the current time, tables and several sheets.</summary>
    void Check()
    {
        if (_changes.Count == 0 && _day == DateTime.Today) return;
        var all = Formulas();
        if (_clock.Count > 0 || all.Exists(c => c.NeedsRecalculation)) Track();
        foreach (var c in _clock.Where(c => !c.NeedsRecalculation)) if (Alone(c) is not { } v || !(v.IsUnifiedNumber && c.CachedValue.IsUnifiedNumber ? v.GetUnifiedNumber() == c.CachedValue.GetUnifiedNumber() : v.Equals(c.CachedValue))) Touch(c);
        // An outdated formula in a table outdates the formulas over it, and those can be in a table again.
        var open = _blind.Where(b => b.Value.Exists(c => !c.NeedsRecalculation)).ToList();
        while (open.Count > 0)
        {
            var old = all.Where(c => c.NeedsRecalculation).ToList();
            var hit = open.Where(b => b.Key.Areas.Exists(a => _changes.Exists(a.Hits) || old.Exists(a.Has))).ToHashSet();
            if (hit.Count == 0) break;
            foreach (var c in hit.SelectMany(b => b.Value)) Touch(c);
            open.RemoveAll(hit.Contains);
        }
        _changes.Clear(); _day = DateTime.Today; _settled = false;
        if (!_warned && _loose.FirstOrDefault(c => !c.NeedsRecalculation && (_edited || Info(c).Clock)) is { } l)
        {
            _warned = true; var f = string.Join(", ", Info(l).Unknown.Distinct());
            Warn?.Invoke(L.T($"Die Formel in {l.Address} ({f}) lässt sich hier nicht berechnen, und ob ihr Ergebnis noch stimmt, ist nicht feststellbar. Es gilt der Stand vom letzten Speichern in Excel, auch für alles, was darauf aufbaut.", $"The formula in {l.Address} ({f}) cannot be calculated here, and whether its result is still right cannot be determined. The state of the last save in Excel applies, also to everything based on it."));
        }
    }
    /// <summary>Brings all formulas up to date. Stored results count until something they depend on changes.</summary>
    public void Calc()
    {
        Check(); if (_settled) return;
        Settle([.. Formulas().Where(c => c.NeedsRecalculation)]); _settled = true;
    }
    /// <summary>ClosedXML looks for tables only on the sheet of the formula. While it calculates, formulas over tables of other sheets name the cells instead. Afterwards they and what builds on them are outdated for it, so their results are kept here. use: runs while all results are in place.</summary>
    void Settle(List<IXLCell> old, Action? use = null)
    {
        _results.Clear(); _swaps = _lost ? [] : [.. old.Where(c => !c.HasArrayFormula && Info(c) is { Foreign: true, Exact: true, Unknown.Count: 0 }).Select(c => (c, c.FormulaA1))];
        try
        {
            foreach (var (c, _) in _swaps) c.FormulaA1 = Info(c).Text;
            // Reading one outdated cell calculates the whole workbook. After an error the next attempt goes on behind the failed cell.
            for (var i = 0; i <= old.Count && !_lost && old.Find(c => c.NeedsRecalculation) is { } o; i++) Run(o);
            // Formulas that cannot be calculated stay outdated together with their dependents, otherwise #NAME? would pass for a result.
            foreach (var c in old.Where(c => c.NeedsRecalculation || IsNoName(c.CachedValue) || Info(c) is { Foreign: true } or { Unknown.Count: > 0 }).ToList()) Touch(c);
            use?.Invoke();
            if (_swaps.Count > 0) foreach (var c in old.Where(c => !c.NeedsRecalculation)) _results[Key(c)] = c.CachedValue;
        }
        finally { foreach (var (c, f) in _swaps) c.FormulaA1 = f; }
    }
    static (IXLWorksheet, int, int) Key(IXLCell c) => (c.Worksheet, c.Address.RowNumber, c.Address.ColumnNumber);
    /// <summary>One formula ClosedXML cannot even parse stops it from following any, then all are followed here.</summary>
    void Run(IXLCell c) { try { _ = c.Value; } catch (Exception e) when (e is not OutOfMemoryException) { if (e.GetType().Name.Contains("Pars")) { _lost = true; _formulas = null; } } }
    static bool IsNoName(XLCellValue v) => v.IsError && v.GetError() == XLError.NameNotRecognized;
    /// <summary>Marks a formula and everything that depends on it as outdated. Inserting no data changes nothing but tells the dependents.</summary>
    static void Touch(IXLCell c) { c.InvalidateFormula(); c.InsertData(Array.Empty<object[]>()); }

    /// <summary>The result of a single formula, or null when it needs other outdated formulas or cannot be calculated.</summary>
    XLCellValue? Alone(IXLCell c)
    {
        var i = Info(c);
        if (!i.Exact || i.Unknown.Count > 0 || c.HasArrayFormula || Formulas().Exists(f => i.Areas.Exists(a => a.Has(f)) && f.NeedsRecalculation)) return null;
        try { var v = c.Worksheet.Evaluate(i.Text, c.Address.ToString()); return IsNoName(v) ? null : (XLCellValue?)v; } catch (Exception e) when (e is not OutOfMemoryException) { return null; }
    }
    /// <summary>The valid value of a cell, or null. ClosedXML can only calculate the whole workbook, so the first outdated cells of an action are tried on their own.</summary>
    public XLCellValue? Get(IXLCell c)
    {
        if (!c.HasFormula) return c.CachedValue;
        Check();
        if (c.NeedsRecalculation && !(_settled && _results.ContainsKey(Key(c))) && !Info(c).Clock && _alone++ < 100 && Alone(c) is { } v) return v;
        if (c.NeedsRecalculation) Calc();
        return !c.NeedsRecalculation ? c.CachedValue : _results.TryGetValue(Key(c), out var r) ? r : Alone(c);
    }
    public FlowException Outdated(IXLCell c)
    {
        var why = string.Join(", ", Info(c).Unknown.Distinct()) is { Length: > 0 } u ? $" ({u})" : "";
        return new(L.T($"Die Formel in {c.Address} lässt sich hier nicht berechnen{why}, und ein gültiges gespeichertes Ergebnis gibt es nicht. Bitte die Mappe einmal in Excel öffnen und speichern.", $"The formula in {c.Address} cannot be calculated here{why}, and there is no valid stored result. Please open and save the workbook in Excel once."));
    }
    /// <summary>For library calls that read these cells on their own.</summary>
    public void Need(IEnumerable<IXLCell> cells) { Calc(); if (cells.FirstOrDefault(c => c.NeedsRecalculation) is { } c) throw Outdated(c); }
    /// <summary>For library calls that calculate on their own: what cannot be calculated is outdated again afterwards. Returns these cells.</summary>
    public List<IXLCell> Keep(Action a)
    {
        Check(); List<IXLCell> open = [];
        Settle([.. Formulas().Where(c => c.NeedsRecalculation)], () => { open = [.. Formulas().Where(c => c.NeedsRecalculation)]; try { a(); } finally { foreach (var c in open) Touch(c); } });
        _settled = true; return open;
    }
    public void Save(string f)
    {
        if (Formulas().Count > 0) wb.FullCalculationOnLoad = true;
        // Without evaluating, ClosedXML writes no results at all. Those that are not valid are taken out again.
        // In memory, because the library would otherwise need the file it saved last again for the next save.
        var m = new MemoryStream();
        var drop = Keep(() => wb.SaveAs(m, false, true)).ToLookup(c => c.Worksheet.Name, c => c.Address.ToString());
        var back = _swaps.ToLookup(x => x.Cell.Worksheet.Name, x => (At: x.Cell.Address.ToString()!, x.Formula));
        if (drop.Count > 0 || back.Count > 0) { var own = new MemoryStream(); m.WriteTo(own); m = own; Clean(m, drop, back); }
        // The library keeps the kind of the opened file, and Excel refuses a file whose kind does not fit its extension.
        var kind = Path.GetExtension(f).ToLowerInvariant() switch { ".xlsm" => DocumentFormat.OpenXml.SpreadsheetDocumentType.MacroEnabledWorkbook, ".xltx" => DocumentFormat.OpenXml.SpreadsheetDocumentType.Template, ".xltm" => DocumentFormat.OpenXml.SpreadsheetDocumentType.MacroEnabledTemplate, _ => DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook };
        bool other; using (var d = SpreadsheetDocument.Open(m, false)) other = d.DocumentType != kind;
        if (other)
        {
            var own = new MemoryStream(); m.WriteTo(own); m = own;
            using var d = SpreadsheetDocument.Open(m, true); d.ChangeDocumentType(kind);
            if (kind is DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook or DocumentFormat.OpenXml.SpreadsheetDocumentType.Template && d.WorkbookPart!.VbaProjectPart is { } v) d.WorkbookPart.DeletePart(v);
        }
        using var file = File.Create(f); m.WriteTo(file);
    }
    static void Clean(MemoryStream m, ILookup<string, string?> drop, ILookup<string, (string At, string Formula)> back)
    {
        using var d = SpreadsheetDocument.Open(m, true); var book = d.WorkbookPart!;
        foreach (var s in book.Workbook!.Descendants<Xl.Sheet>().Where(s => drop.Contains(s.Name!.Value!) || back.Contains(s.Name!.Value!)))
        {
            var cells = drop[s.Name!.Value!].ToHashSet(); var formulas = back[s.Name!.Value!].ToDictionary(x => x.At, x => x.Formula);
            foreach (var c in ((WorksheetPart)book.GetPartById(s.Id!.Value!)).Worksheet!.Descendants<Xl.Cell>())
            {
                if (cells.Contains(c.CellReference!.Value!)) { c.CellValue = null; c.DataType = null; }
                if (formulas.TryGetValue(c.CellReference!.Value!, out var old)) c.CellFormula!.Text = old;
            }
        }
    }
}

/// <summary>Works on .xlsx files directly, so no Excel installation is needed. Only macros need Excel itself.</summary>
static class ExcelActions
{
    static ActionDef E(this ActionDef a) => a.Text("excel", "Excel-Mappe", "Excel workbook", true, "%Excel%");
    static ActionDef RangeOption(this ActionDef a, string def = "", bool req = true) => a.Text("range", "Bereich, z. B. B2 oder A1:C10", "Range, e.g. B2 or A1:C10", req, def);
    static ExcelRef X(Ctx c) { var x = c.Handle<ExcelRef>("excel"); if (x.Closed) throw new FlowException(L.T("Diese Excel-Mappe ist schon geschlossen. Bitte vorher wieder öffnen.", "This workbook is already closed. Please open it again first.")); x.Begin(t => c.Log(t, "warn")); return x; }
    static ExcelRef Move(Ctx c) { var x = X(c); x.Moved(); return x; }
    static IXLRange Rng(Ctx c, string p = "range")
    {
        var t = c.Text(p).Trim();
        var s = X(c).Sheet;
        if (t.Length == 0) return s.RangeUsed() ?? s.Range("A1:A1")!;
        // The library ignores the sheet and takes the active one.
        if (Regex.Match(t, "^(?:'((?:[^']|'')+)'|([^'!]+))!([^!]+)$") is { Success: true } m) { s = SheetOf(X(c).Book, (m.Groups[1].Value + m.Groups[2].Value).Replace("''", "'")); t = m.Groups[3].Value; }
        FlowException Bad(Exception? e) => new(L.T($"„{t}“ ist kein gültiger Bereich. Beispiele: B2, A1:C10", $"\"{t}\" is not a valid range. Examples: B2, A1:C10"), e);
        if (Regex.IsMatch(t, @"(^|:)\$?[A-Za-z]{1,3}\$?0+(:|$)")) throw Bad(null); // the library takes row 0 for row 1
        try
        {
            var r = s.Range(t) ?? throw Bad(null); IXLAddress a = r.RangeAddress.FirstAddress, b = r.RangeAddress.LastAddress;
            return a.RowNumber <= b.RowNumber && a.ColumnNumber <= b.ColumnNumber ? r : r.Worksheet.Range(Math.Min(a.RowNumber, b.RowNumber), Math.Min(a.ColumnNumber, b.ColumnNumber), Math.Max(a.RowNumber, b.RowNumber), Math.Max(a.ColumnNumber, b.ColumnNumber));
        }
        catch (Exception e) when (e is ArgumentException or FormatException or IndexOutOfRangeException or OverflowException) { throw Bad(e); }
    }
    /// <summary>Whole columns or rows end where the data ends, otherwise A:A means a million rows.</summary>
    static IXLRange Data(Ctx c)
    {
        var r = Rng(c); var s = r.Worksheet;
        if (r.RowCount() < XLHelper.MaxRowNumber && r.ColumnCount() < XLHelper.MaxColumnNumber) return r;
        IXLRangeAddress a = r.RangeAddress; int y1 = a.FirstAddress.RowNumber, x1 = a.FirstAddress.ColumnNumber;
        return s.Range(y1, x1, Math.Clamp(s.LastRowUsed()?.RowNumber() ?? 1, y1, a.LastAddress.RowNumber), Math.Clamp(s.LastColumnUsed()?.ColumnNumber() ?? 1, x1, a.LastAddress.ColumnNumber));
    }
    /// <summary>Whole columns or rows, else nothing. They have a style of their own, which also holds for their empty cells. So nobody has to style a million cells.</summary>
    static List<IXLRangeBase> Lines(IXLRange r)
    {
        IXLAddress a = r.RangeAddress.FirstAddress, b = r.RangeAddress.LastAddress;
        return r.RowCount() == XLHelper.MaxRowNumber ? [.. r.Worksheet.Columns(a.ColumnNumber, b.ColumnNumber)] : r.ColumnCount() == XLHelper.MaxColumnNumber ? [.. r.Worksheet.Rows(a.RowNumber, b.RowNumber)] : [];
    }
    /// <summary>For parts of columns and rows that have a style: gives their cells one of their own, also the empty ones.</summary>
    static void Looks(IXLRange r, Func<IXLCell, IXLStyle> look)
    {
        if (Lines(r).Count > 0) return;
        var s = r.Worksheet; IXLAddress a = r.RangeAddress.FirstAddress, b = r.RangeAddress.LastAddress;
        foreach (var x in s.ColumnsUsed(XLCellsUsedOptions.All).Select(x => x.ColumnNumber()).Where(x => x >= a.ColumnNumber && x <= b.ColumnNumber && !s.Column(x).Style.Equals(s.Style)).ToList()) Set(s.Range(a.RowNumber, x, b.RowNumber, x));
        foreach (var y in s.RowsUsed(XLCellsUsedOptions.All).Select(y => y.RowNumber()).Where(y => y >= a.RowNumber && y <= b.RowNumber && !s.Row(y).Style.Equals(s.Style)).ToList()) Set(s.Range(y, a.ColumnNumber, y, b.ColumnNumber));
        void Set(IXLRange part) { foreach (var c in part.Cells()) c.Style = look(c); }
    }
    /// <summary>The new name of a sheet. self: the sheet that is being renamed.</summary>
    static string SheetName(Ctx c, IXLWorksheet? self = null)
    {
        var n = CheckSheet(c.Text("name"));
        if (X(c).Book.Worksheets.Contains(n) && !n.Equals(self?.Name, StringComparison.OrdinalIgnoreCase)) throw new FlowException(L.T($"Ein Blatt namens „{n}“ gibt es schon.", $"A sheet named \"{n}\" already exists."));
        return n;
    }
    static string CheckSheet(string n)
    {
        if (string.IsNullOrWhiteSpace(n) || n.Length > 31 || n.IndexOfAny([':', '\\', '/', '?', '*', '[', ']']) >= 0 || n[0] == '\'' || n[^1] == '\'')
            throw new FlowException(L.T($"„{n}“ ist als Blattname nicht erlaubt. Möglich sind 1 bis 31 Zeichen ohne : \\ / ? * [ ] und ohne ' am Rand.", $"\"{n}\" is not allowed as a sheet name. Use 1 to 31 characters without : \\ / ? * [ ] and without ' at the ends."));
        return n;
    }
    static IXLWorksheet SheetOf(Ctx c, string p)
    {
        return SheetOf(X(c).Book, c.Text(p));
    }
    static IXLWorksheet SheetOf(XLWorkbook b, string name)
    {
        if (b.Worksheets.Contains(name)) return b.Worksheet(name);
        if (int.TryParse(name, out var n) && n >= 1 && n <= b.Worksheets.Count) return b.Worksheet(n);
        var all = string.Join(", ", b.Worksheets.Select(s => s.Name));
        throw new FlowException(L.T($"Blatt „{name}“ gibt es nicht. Vorhanden: {all}", $"Sheet \"{name}\" does not exist. Available: {all}"));
    }
    static object? Read(ExcelRef x, IXLCell c, bool text)
    {
        var v = x.Get(c) ?? throw x.Outdated(c);
        if (text && !c.NeedsRecalculation) return c.GetFormattedString();
        if (text) { using var b = new XLWorkbook(); var t = b.AddWorksheet().Cell(1, 1); t.Value = v; t.Style = c.Style; return t.GetFormattedString(); }
        // A calculated date is a plain number, while a stored one is a date.
        if (c.HasFormula && v.IsNumber && v.GetNumber() is >= 0 and < 2958466 and var n)
            switch (NumberKind(c.Style.NumberFormat))
            {
                case XLDataType.DateTime: return DateTime.FromOADate(n < 60 ? n + 1 : n); // Excel counts a 29 February 1900 that never was
                case XLDataType.TimeSpan: return TimeSpan.FromMilliseconds(Math.Round(n * 86400000)).ToString();
            }
        return v.Type switch { XLDataType.Number => v.GetNumber(), XLDataType.Boolean => v.GetBoolean(), XLDataType.DateTime => v.GetDateTime(), XLDataType.Blank => "", XLDataType.TimeSpan => v.GetTimeSpan().ToString(), XLDataType.Error => v.ToString(), _ => v.GetText() };
    }
    /// <summary>What a number means in this format, by the same rules ClosedXML uses for stored numbers.</summary>
    static XLDataType NumberKind(IXLNumberFormat n)
    {
        if (n.NumberFormatId is 14 or 15 or 16 or 22) return XLDataType.DateTime;
        if (n.NumberFormatId is >= 18 and <= 21 or >= 45 and <= 47) return XLDataType.TimeSpan;
        var m = Regex.Match(Regex.Replace(n.Format.ToLowerInvariant(), "\"[^\"]*\"|\\[[^]]*]", ""), "[0#?ydhs]|m+([^a-z0-9]*s)?");
        return m.Value switch { "y" or "d" => XLDataType.DateTime, "h" or "s" => XLDataType.TimeSpan, ['m', ..] v => v[^1] == 's' ? XLDataType.TimeSpan : XLDataType.DateTime, _ => XLDataType.Number };
    }
    /// <summary>Rows collected in a list are a table, not one cell each.</summary>
    static object? Rows(object? v)
    {
        if (v is List<object?> { Count: > 0 } o && o.All(x => x is Obj))
        {
            var u = new Table(o.SelectMany(x => ((Obj)x!).Keys).Distinct(StringComparer.OrdinalIgnoreCase)); foreach (var x in o) u.AddRow(u.Columns.Select(k => ((Obj)x!).GetValueOrDefault(k)).ToList()); return u;
        }
        if (v is not List<object?> { Count: > 0 } l || !l.All(x => x is TableRow or List<object?>)) return v;
        var t = new Table(l[0] is TableRow r ? r.Table.Columns : []); foreach (var x in l) t.AddRow(Val.ToList(x)); return t;
    }
    static ActionDef Numbers(this ActionDef a) => a.Bool("numbers", "Zahlen als Zahlen schreiben", "Write numbers as numbers");
    /// <summary>A text that can only mean one number, written the German or the English way. 00123 and 1,234 stay text, like more digits than Excel can hold.</summary>
    static object? Number(object? v)
    {
        if (Val.Open(v) is not string s || s.Count(char.IsAsciiDigit) > 15) return v;
        bool Is(string p) => Regex.IsMatch(s, $@"^-?{p}\z");
        var t = Is(@"(0|[1-9][0-9]*)([.,][0-9]+)?") && !Is(@"[1-9][0-9]{0,2}[.,][0-9]{3}") ? s.Replace(',', '.')
            : Is(@"[1-9][0-9]{0,2}((\.[0-9]{3})+,[0-9]+|(\.[0-9]{3}){2,})") ? s.Replace(".", "").Replace(',', '.')
            : Is(@"[1-9][0-9]{0,2}((,[0-9]{3})+\.[0-9]+|(,[0-9]{3}){2,})") ? s.Replace(",", "") : null;
        return t is null ? v : double.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
    }
    static ActionDef AsText(this ActionDef a, string? when = null) => a.Bool("asText", "Werte mit „=“ am Anfang als Text schreiben", "Write values starting with = as text", when: when);
    /// <summary>For data: what starts with = but is no formula is written as text and counted, instead of losing all the rest.</summary>
    sealed class Cells(Ctx c, ExcelRef x)
    {
        readonly bool _text = c.Bool("asText"); int _kept; string _first = "";
        public void Put(IXLCell to, object? v)
        {
            try { ExcelActions.Put(x, to, v, _text); }
            catch (FlowException) when (!_text && v is string { Length: > 1 } s && s[0] == '=') { ExcelActions.Put(x, to, v, true); if (_kept++ == 0) _first = L.T($"„{Val.Short(s)}“ in {to.Address}", $"\"{Val.Short(s)}\" in {to.Address}"); }
        }
        public void Report()
        {
            if (_kept > 0) c.Log(_kept == 1 ? L.T($"1 Wert beginnt mit „=“, ist aber keine gültige Formel und wurde als Text geschrieben: {_first}.", $"1 value starts with = but is not a valid formula and was written as text: {_first}.")
                : L.T($"{_kept} Werte beginnen mit „=“, sind aber keine gültigen Formeln und wurden als Text geschrieben, zum Beispiel {_first}.", $"{_kept} values start with = but are not valid formulas and were written as text, for example {_first}."), "warn");
        }
    }
    static void Put(ExcelRef x, IXLCell c, object? v, bool asText = false)
    {
        var formula = !asText && v is string { Length: > 1 } f && f[0] == '=';
        if (formula)
            try { ClosedXML.Parser.FormulaConverter.ToR1C1(((string)v!)[1..], 1, 1); } // the library itself would write the file with most of the broken ones
            catch (Exception e) when (e is not OutOfMemoryException) { throw NoFormula(e); }
        FlowException NoFormula(Exception e) => new(L.T($"„{v}“ ist keine gültige Formel. Formeln brauchen englische Namen und Kommas, z. B. =SUM(A1,B2).", $"\"{v}\" is not a valid formula. Formulas need English names and commas, e.g. =SUM(A1,B2)."), e);
        if (formula || c.HasFormula) x.FormulasChanged();
        if (formula && v is string s)
        {
            try { c.FormulaA1 = s[1..]; return; }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                try { c.FormulaA1 = ""; } catch (InvalidOperationException) { } // the broken formula is gone, ClosedXML only misses it in its list
                throw NoFormula(e);
            }
        }
        switch (Val.Open(v))
        {
            case null: c.Value = Blank.Value; break;
            case double d when double.IsFinite(d): c.Value = d; break;
            case bool b: c.Value = b; break;
            case DateTime t: c.Value = t; break;
            default:
                var text = Val.Raw(v);
                if (text.Length > 32767) throw new FlowException(L.T($"Der Text für {c.Address} hat {text.Length} Zeichen, in eine Zelle passen höchstens 32.767.", $"The text for {c.Address} has {text.Length} characters, a cell holds 32,767 at most."));
                c.Value = text; break;
        }
    }
    static void Fits(IXLAddress at, int rows, int columns)
    {
        if (at.RowNumber + rows - 1 > XLHelper.MaxRowNumber || at.ColumnNumber + columns - 1 > XLHelper.MaxColumnNumber) throw new FlowException(L.T($"{rows} Zeilen und {columns} Spalten ab {at} ragen über den Rand des Blatts. Es endet bei XFD1048576.", $"{rows} rows and {columns} columns starting at {at} go beyond the edge of the sheet. It ends at XFD1048576."));
    }
    static int Col(Ctx c)
    {
        var t = c.Text("column").Trim();
        var n = int.TryParse(t, out var i) ? i : t.Length is > 0 and <= 3 && t.All(char.IsAsciiLetter) ? t.ToUpperInvariant().Aggregate(0, (a, ch) => a * 26 + ch - 'A' + 1) : 0;
        return n is >= 1 and <= 16384 ? n : throw new FlowException(L.T($"„{t}“ ist keine Spalte. Beispiele: A, 3", $"\"{t}\" is not a column. Examples: A, 3"));
    }
    /// <summary>The number of a column within a range.</summary>
    static int Within(Ctx c, IXLRange r, bool beyond = false)
    {
        int n = c.Int("column"), all = r.ColumnCount(); var (de, en) = (all == 1 ? "1 Spalte" : $"{all} Spalten", all == 1 ? "1 column" : $"{all} columns");
        if (n < 1 || n > all && !beyond) throw new FlowException(L.T($"Spalte Nr. {n} gibt es im Bereich {r.RangeAddress} nicht, er hat {de}. Gezählt wird ab 1.", $"There is no column no. {n} in the range {r.RangeAddress}, it has {en}. Counting starts at 1."));
        if (n > all) c.Log(L.T($"Spalte Nr. {n} liegt außerhalb des Bereichs {r.RangeAddress}, er hat {de}.", $"Column no. {n} lies outside the range {r.RangeAddress}, it has {en}."), "warn");
        return n;
    }
    static int Row(Ctx c)
    {
        var n = c.Int("row");
        return n is >= 1 and <= XLHelper.MaxRowNumber ? n : throw new FlowException(L.T($"{n} ist keine Zeile. Die erste Zeile ist 1.", $"{n} is not a row. The first row is 1."));
    }
    static ActionDef Column(this ActionDef a) => a.Text("column", "Spalte (Buchstabe oder Nummer)", "Column (letter or number)", true, "A");
    static XLColor Color(string s)
    {
        try { return XLColor.FromHtml(s.StartsWith('#') ? s : "#" + s); }
        catch (Exception e) when (e is FormatException or ArgumentException or OverflowException) { throw new FlowException(L.T($"„{s}“ ist keine Farbe. Beispiel: #FFCC00", $"\"{s}\" is not a color. Example: #FFCC00"), e); }
    }

    public static void Register(Registry r)
    {
        var g = r.Group("excel", "Excel", "Excel", "sheet");
        g.Add("open", "Excel-Datei öffnen", "Launch Excel").Enum("mode", "Mappe", "Workbook", "open|Vorhandene öffnen|Open existing", "new|Neue erstellen|Create new").P("file", "file", "Datei (.xlsx, .xlsm)", "File (.xlsx, .xlsm)", true, when: "mode=open").Text("sheet", "Blatt (leer = erstes)", "Sheet (empty = first)").Out("Excel", "Excel-Mappe", "Excel workbook").Find("starten launch tabelle").Do(c =>
        {
            XLWorkbook b; var f = ""; var sh = c.Text("sheet");
            if (c.Text("mode") == "new") { b = new XLWorkbook(); b.AddWorksheet(sh.Length > 0 ? CheckSheet(sh) : L.T("Tabelle1", "Sheet1")); }
            else
            {
                f = c.Path("file");
                if (!File.Exists(f)) throw new FlowException(L.T($"Datei nicht gefunden: {f}", $"File not found: {f}"));
                if (Path.GetExtension(f).ToLowerInvariant() is not (".xlsx" or ".xlsm" or ".xltx" or ".xltm")) throw new FlowException(L.T("Nur .xlsx- und .xlsm-Dateien werden unterstützt. Ältere .xls-Dateien bitte vorher umwandeln.", "Only .xlsx and .xlsm files are supported. Please convert older .xls files first."));
                var m = new MemoryStream();
                using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) s.CopyTo(m);
                m.Position = 0;
                try { b = new XLWorkbook(m); } catch (Exception e) when (!IsBook(m.ToArray())) { throw new FlowException(L.T("Die Datei ist keine Excel-Mappe, beschädigt oder mit Kennwort geschützt.", "The file is not an Excel workbook, is damaged or is protected with a password."), e); }
                catch (Exception e) when (e is not OutOfMemoryException) { throw new FlowException(L.T("Die Excel-Datei kann nicht gelesen werden: ", "The Excel file cannot be read: ") + e.Message, e); }
            }
            var x = new ExcelRef(b, f);
            c.Runner.Own(x); c.Out("Excel", x);
            if (f.Length > 0 && sh.Length > 0) x.Sheet = SheetOf(b, sh);
        });
        static bool IsBook(byte[] file)
        {
            try
            {
                using var z = new System.IO.Compression.ZipArchive(new MemoryStream(file)); if (z.GetEntry("[Content_Types].xml") is not { } e) return false;
                using var r = new StreamReader(e.Open()); var t = r.ReadToEnd(); return t.Contains("spreadsheetml") || t.Contains("ms-excel");
            }
            catch (InvalidDataException) { return false; }
        }
        static void Save(ExcelRef x, string f)
        {
            if (f.Length == 0) throw new FlowException(L.T("Die Mappe ist neu und braucht einen Dateinamen.", "The workbook is new and needs a file name."));
            if (Path.GetExtension(f).ToLowerInvariant() is not (".xlsx" or ".xlsm" or ".xltx" or ".xltm")) throw new FlowException(L.T("Excel-Mappen werden als .xlsx oder .xlsm gespeichert. Für .csv bitte „CSV-Datei schreiben“ verwenden.", "Excel workbooks are saved as .xlsx or .xlsm. For .csv, use \"Write to CSV file\"."));
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            try { x.Save(f); } catch (IOException e) { throw new FlowException(L.T($"„{f}“ ist gesperrt. Ist die Datei in Excel geöffnet?", $"\"{f}\" is locked. Is the file open in Excel?"), e); }
            catch (UnauthorizedAccessException e) { throw new FlowException(L.T($"„{f}“ ist schreibgeschützt oder darf hier nicht gespeichert werden.", $"\"{f}\" is write-protected or may not be saved here."), e); }
            x.FilePath = f;
        }
        g.Add("save", "Excel speichern", "Save Excel").E().P("file", "save", "Speichern unter (leer = gleiche Datei)", "Save as (empty = same file)").Do(c => Save(X(c), c.Text("file").Length > 0 ? c.Path("file") : X(c).FilePath));
        g.Add("close", "Excel schließen", "Close Excel").E().Bool("save", "Vorher speichern", "Save first").Do(async c => { if (!c.Bool("save") && c.Handle<ExcelRef>("excel").Closed) return; var x = X(c); if (c.Bool("save")) Save(x, x.FilePath); await x.DisposeAsync(); });
        g.Add("read", "Aus Excel lesen", "Read from Excel worksheet").E().RangeOption(req: false).Bool("header", "Erste Zeile enthält Spaltennamen", "First line contains column names").Bool("text", "Als formatierten Text", "As formatted text").Out("ExcelData", "Daten", "Data").Do(c =>
        {
            var given = Rng(c); var single = c.Text("range").Trim().Length > 0 && given.RowCount() == 1 && given.ColumnCount() == 1;
            if ((c.Text("range").Trim().Length == 0 || given.RowCount() == XLHelper.MaxRowNumber || given.ColumnCount() == XLHelper.MaxColumnNumber) && given.Worksheet.RangeUsed() is null) { c.Out("ExcelData", new Table()); return; }
            var x = X(c); var rg = Data(c); bool tx = c.Bool("text"), head = c.Bool("header");
            if (single) { c.Out("ExcelData", Read(x, rg.FirstCell(), tx)); return; }
            var t = new Table();
            for (var i = 1; i <= rg.ColumnCount(); i++) t.AddColumn(t.UniqueName(head && Val.ToText(Read(x, rg.Cell(1, i), false)) is { Length: > 0 } n ? n : "Column" + i));
            for (var y = head ? 2 : 1; y <= rg.RowCount(); y++) { if (y % 500 == 0) c.Ct.ThrowIfCancellationRequested(); var yy = y; t.Rows.Add(Enumerable.Range(1, t.Columns.Count).Select(i => Read(x, rg.Cell(yy, i), tx)).ToList()); }
            c.Out("ExcelData", t);
        });
        g.Add("write", "In Excel schreiben", "Write to Excel worksheet").E().Multi("value", "Wert, Liste, Tabelle oder =Formel", "Value, list, table or =formula").Text("cell", "Ab Zelle", "Start at cell", true, "A1").Bool("header", "Spaltennamen mitschreiben (bei Tabellen)", "Include column names (tables)").Numbers().AsText().Do(c =>
        {
            object? N(object? a) => c.Bool("numbers") ? Number(a) : a;
            var o = Rng(c, "cell").FirstCell(); var x = X(c); var given = c.Value("value"); var v = Rows(given); var head = c.Bool("header") && !(given is List<object?> { Count: > 0 } l0 && l0[0] is not (TableRow or Obj));
            var (h, w) = v switch { Table t => (t.Rows.Count + 1, Math.Max(t.Columns.Count, t.Rows.Select(r => r.Count).DefaultIfEmpty().Max())), TableRow r => (1, r.Cells.Count), List<object?> l => (l.Count, 1), _ => (1, 1) };
            var s = o.Worksheet; if (v is Table && !head) h--; Fits(o.Address, h, w);
            var merged = s.MergedRanges.Where(m => m.RangeAddress is var a && a.LastAddress.RowNumber >= o.Address.RowNumber && a.FirstAddress.RowNumber < o.Address.RowNumber + h && a.LastAddress.ColumnNumber >= o.Address.ColumnNumber && a.FirstAddress.ColumnNumber < o.Address.ColumnNumber + w).Select(m => (m.RangeAddress.ToString(), m.Cells().Skip(1).Select(k => k.Address).ToList())).ToList();
            IXLCell At(int dy, int dx) => s.Cell(o.Address.RowNumber + dy, o.Address.ColumnNumber + dx);
            foreach (var (m, hidden) in merged)
            {
                object? For(int dy, int dx) => dy < 0 || dx < 0 ? null : v switch { Table t => (head ? dy - 1 : dy) is var i && i < 0 ? t.Columns.ElementAtOrDefault(dx) : t.Rows.ElementAtOrDefault(i)?.ElementAtOrDefault(dx), TableRow t => dy == 0 ? t.Cells.ElementAtOrDefault(dx) : null, List<object?> l => dx == 0 ? l.ElementAtOrDefault(dy) : null, _ => dy == 0 && dx == 0 ? v : null };
                if (hidden.FirstOrDefault(a => Val.Raw(For(a.RowNumber - o.Address.RowNumber, a.ColumnNumber - o.Address.ColumnNumber)).Length > 0) is not { } at) continue;
                if (v is not (Table or TableRow or List<object?>)) throw new FlowException(L.T($"{at} gehört zu den verbundenen Zellen {m}. Sichtbar ist dort nur die erste, bitte dorthin schreiben.", $"{at} belongs to the merged cells {m}. Only the first one is visible there, please write to that one."));
                c.Log(L.T($"Der Wert in {at} ist nicht zu sehen, denn die Zellen {m} sind verbunden.", $"The value in {at} cannot be seen because the cells {m} are merged."), "warn");
            }
            x.Changed(s, o.Address.RowNumber, o.Address.ColumnNumber, h, w);
            var cells = new Cells(c, x);
            switch (v)
            {
                case Table t:
                    var y = 0;
                    if (head) { for (var i = 0; i < t.Columns.Count; i++) cells.Put(At(0, i), t.Columns[i]); y = 1; }
                    foreach (var row in t.Rows) { if (y % 500 == 0) c.Ct.ThrowIfCancellationRequested(); for (var i = 0; i < row.Count; i++) cells.Put(At(y, i), N(row[i])); y++; }
                    break;
                case TableRow tr: for (var i = 0; i < tr.Cells.Count; i++) cells.Put(At(0, i), N(tr.Cells[i])); break;
                case List<object?> l: for (var i = 0; i < l.Count; i++) cells.Put(At(i, 0), N(l[i])); break;
                case string q when Val.TryNum(q, out var n) && q == Val.NumText(n): Put(x, o, n); break;
                default: Put(x, o, N(v), c.Bool("asText")); break;
            }
            cells.Report();
        });
        g.Add("append", "Zeilen in Excel anhängen", "Append cells in Excel worksheet").E().Text("value", "Tabelle, Zeile oder Liste", "Table, row or list", true).Numbers().AsText().Out("FirstRow", "Erste neue Zeile", "First new row").Do(c =>
        {
            var x = X(c); var s = x.Sheet; var y = (s.LastRowUsed()?.RowNumber() ?? 0) + 1;
            c.Out("FirstRow", y);
            var given = c.Value("value"); var cells = new Cells(c, x);
            List<List<object?>> rows = Rows(given) switch { Table t => t.Rows, TableRow t => [t.Cells], var v => [Val.Open(v) is string { Length: > 0 } ? [v] : Val.ToList(v)] };
            var wide = rows.Select(r => r.Count).DefaultIfEmpty().Max(); if (rows.Count > 0 && y + rows.Count - 1 > XLHelper.MaxRowNumber || wide > XLHelper.MaxColumnNumber) throw new FlowException(L.T($"{rows.Count} Zeilen und {wide} Spalten passen nicht mehr aufs Blatt, sie ragen über den Rand.", $"{rows.Count} rows and {wide} columns do not fit on the sheet, they go beyond its edge."));
            x.Changed(s, y, 1, rows.Count, wide);
            foreach (var row in rows) { if (y % 500 == 0) c.Ct.ThrowIfCancellationRequested(); for (var i = 0; i < row.Count; i++) { var v = c.Bool("numbers") ? Number(row[i]) : row[i]; if (given is string) Put(x, s.Cell(y, i + 1), v, c.Bool("asText")); else cells.Put(s.Cell(y, i + 1), v); } y++; }
            cells.Report();
        });
        g.Add("formula", "Formel aus Excel lesen", "Read formula from Excel").E().RangeOption("A1").Out("CellFormula", "Formel", "Formula").Do(c => { var cell = Rng(c).FirstCell(); c.Out("CellFormula", cell.HasFormula ? "=" + cell.FormulaA1 : ""); });
        g.Add("free", "Erste freie Zeile und Spalte", "Get first free column/row").E().Out("FirstFreeColumn", "Spalte", "Column").Out("FirstFreeRow", "Zeile", "Row").Do(c => { var s = X(c).Sheet; c.Out("FirstFreeColumn", (s.LastColumnUsed()?.ColumnNumber() ?? 0) + 1); c.Out("FirstFreeRow", (s.LastRowUsed()?.RowNumber() ?? 0) + 1); });
        g.Add("freeInColumn", "Erste freie Zeile in Spalte", "Get first free row on column").E().Column().Out("FirstFreeRowOnColumn", "Zeile", "Row").Do(c => c.Out("FirstFreeRowOnColumn", (X(c).Sheet.Column(Col(c)).LastCellUsed()?.Address.RowNumber ?? 0) + 1));
        g.Add("emptyCell", "Leere Zelle finden", "Get empty cell").E().RangeOption("A1:A1000").Out("EmptyCell", "Zelle", "Cell").Do(c => c.Out("EmptyCell", Rng(c).Cells(x => x.IsEmpty()).FirstOrDefault()?.Address.ToString() ?? ""));
        g.Add("columnName", "Spaltenname ermitteln", "Get column name").Num("number", "Spaltennummer", "Column number", "1").Out("ColumnName", "Name", "Name").Do(c => { var n = c.Int("number"); if (n is < 1 or > 16384) throw new FlowException(L.T("Spalten gehen von 1 bis 16384.", "Columns range from 1 to 16384.")); c.Out("ColumnName", XLHelper.GetColumnLetterFromNumber(n)); });
        g.Add("used", "Benutzten Bereich ermitteln", "Get used range").E().Out("Range", "Bereich", "Range").Do(c => c.Out("Range", X(c).Sheet.RangeUsed()?.RangeAddress.ToString() ?? ""));
        g.Add("tableRange", "Bereich einer Excel-Tabelle", "Get table range").E().Text("name", "Name der Tabelle", "Table name", true).Out("Range", "Bereich", "Range").Do(c =>
        {
            foreach (var s in X(c).Book.Worksheets) if (s.Tables.FirstOrDefault(t => t.Name.Equals(c.Text("name"), StringComparison.OrdinalIgnoreCase)) is { } t) { X(c).Sheet = s; c.Out("Range", t.RangeAddress.ToString()); return; }
            throw new FlowException(L.T($"Tabelle „{c.Text("name")}“ gibt es nicht.", $"Table \"{c.Text("name")}\" does not exist."));
        });

        g.Add("sheets", "Alle Blätter auflisten", "Get all Excel worksheets").E().Out("SheetNames", "Namen", "Names").Do(c => c.Out("SheetNames", X(c).Book.Worksheets.Select(s => s.Name).ToList()));
        g.Add("activeSheet", "Aktives Blatt lesen", "Get active Excel worksheet").E().Out("SheetName", "Name", "Name").Out("SheetIndex", "Nummer", "Index").Do(c => { c.Out("SheetName", X(c).Sheet.Name); c.Out("SheetIndex", X(c).Sheet.Position); });
        g.Add("setSheet", "Blatt wechseln", "Set active Excel worksheet").E().Text("sheet", "Blatt (Name oder Nummer)", "Sheet (name or number)", true).Do(c => { X(c).Sheet = SheetOf(c, "sheet"); X(c).Sheet.SetTabActive(); });
        g.Add("addSheet", "Blatt hinzufügen", "Add new worksheet").E().Text("name", "Name", "Name", true).Enum("at", "Position", "Position", "end|Am Ende|Last", "start|Am Anfang|First").Do(c =>
        {
            var b = Move(c).Book; var n = SheetName(c);
            X(c).Sheet = c.Text("at") == "start" ? b.AddWorksheet(n, 1) : b.AddWorksheet(n);
        });
        g.Add("renameSheet", "Blatt umbenennen", "Rename Excel worksheet").E().Text("sheet", "Blatt", "Sheet", true).Text("name", "Neuer Name", "New name", true).Do(c => { var s = SheetOf(c, "sheet"); s.Name = SheetName(c, s); Move(c); });
        g.Add("copySheet", "Blatt kopieren", "Copy Excel worksheet").E().Text("sheet", "Blatt", "Sheet", true).Text("name", "Name der Kopie", "Name of the copy", true).Do(c => { Move(c); SheetOf(c, "sheet").CopyTo(SheetName(c)); });
        g.Add("deleteSheet", "Blatt löschen", "Delete Excel worksheet").E().Text("sheet", "Blatt", "Sheet", true).Do(c =>
        {
            var x = X(c); var s = SheetOf(c, "sheet");
            if (x.Book.Worksheets.Count == 1) throw new FlowException(L.T("Das letzte Blatt kann nicht gelöscht werden.", "The last sheet cannot be deleted."));
            var act = s.Name == x.Sheet.Name; x.Drop(s); if (act) x.Sheet = x.Book.Worksheets.First();
        });

        g.Add("insertRow", "Zeile in Excel einfügen", "Insert row to Excel worksheet").E().Num("row", "Vor Zeile", "Before row", "1").Do(c => { var r = X(c).Sheet.Row(Row(c)); X(c).Shift(() => r.InsertRowsAbove(1), r, false, true); });
        g.Add("deleteRow", "Zeile in Excel löschen", "Delete row from Excel worksheet").E().Num("row", "Zeile", "Row", "1").Do(c => { var r = X(c).Sheet.Row(Row(c)); X(c).Shift(r.Delete, r, false); });
        g.Add("insertColumn", "Spalte in Excel einfügen", "Insert column to Excel worksheet").E().Column().Do(c => { var r = X(c).Sheet.Column(Col(c)); X(c).Shift(() => r.InsertColumnsBefore(1), r, true, true); });
        g.Add("deleteColumn", "Spalte in Excel löschen", "Delete column from Excel worksheet").E().Column().Do(c => { var r = X(c).Sheet.Column(Col(c)); X(c).Shift(r.Delete, r, true); });
        g.Add("deleteCells", "Zellen in Excel löschen", "Delete from Excel worksheet").E().RangeOption().Enum("shift", "Zellen verschieben", "Shift cells", "up|Nach oben|Up", "left|Nach links|Left").Do(c => { var r = Rng(c); var left = c.Text("shift") != "up"; X(c).Shift(() => r.Delete(left ? XLShiftDeletedCells.ShiftCellsLeft : XLShiftDeletedCells.ShiftCellsUp), r, left); });
        g.Add("clear", "Zellen in Excel leeren", "Clear cells in Excel worksheet").E().RangeOption().Enum("what", "Leeren", "Clear", "contents|Nur Inhalt|Contents", "formats|Nur Formatierung|Formats", "all|Alles|All").Do(c => { var g = Rng(c); if (c.Text("what") != "formats") X(c).Changed(g); g.Clear(c.Text("what") switch { "formats" => XLClearOptions.AllFormats, "all" => XLClearOptions.All, _ => XLClearOptions.Contents }); if (c.Text("what") != "contents") { var plain = g.Worksheet.Style; foreach (var x in Lines(g)) x.Style = plain; Looks(g, x => { x.Style = plain; x.Style.NumberFormat.Format = "General"; return x.Style; /* an empty cell without any format would not be saved */ }); } });
        g.Add("copy", "Zellen in Excel kopieren", "Copy and paste cells").E().RangeOption().Text("target", "Ab Zelle", "Paste at cell", true).Text("sheet", "Zielblatt (leer = aktives)", "Target sheet (empty = active)").Do(c => { var s = c.Text("sheet").Length > 0 ? SheetOf(c, "sheet") : X(c).Sheet; var from = Rng(c); var all = Data(c); var act = X(c).Sheet;
            X(c).Sheet = s;
            try { var to = Rng(c, "target").FirstCell(); s = to.Worksheet; Fits(to.Address, all.RowCount(), all.ColumnCount()); X(c).Changed(s, to.Address.RowNumber, to.Address.ColumnNumber, from.RowCount(), from.ColumnCount()); X(c).FormulasChanged(); int dy = Math.Abs(to.Address.RowNumber - from.RangeAddress.FirstAddress.RowNumber), dx = Math.Abs(to.Address.ColumnNumber - from.RangeAddress.FirstAddress.ColumnNumber);
                Looks(from, x => x.Style); var looks = new List<Action>();
                if (Lines(from) is { Count: > 0 } lines && (from.RowCount() == XLHelper.MaxRowNumber ? dy : dx) == 0)
                    foreach (var (x, look, i) in lines.Select((x, i) => (x, x.Style, i)))
                    {
                        IXLRangeBase there = x is IXLColumn ? s.Column(to.Address.ColumnNumber + i) : s.Row(to.Address.RowNumber + i);
                        if (!look.Equals(from.Worksheet.Style) || !there.Style.Equals(s.Style)) looks.Add(() => there.Style = look);
                    }
                if (from.Worksheet != s || dy >= from.RowCount() || dx >= from.ColumnCount()) { looks.ForEach(l => l()); from.CopyTo(to); return; }
                // The library empties the target first, and with it the part of the source below it.
                using var b = new XLWorkbook(); var held = b.AddWorksheet().Range(from.RangeAddress.ToString()!); from.CopyTo(held.FirstCell()); looks.ForEach(l => l()); held.CopyTo(to); } finally { X(c).Sheet = act; } });
        g.Add("fill", "Zellen automatisch ausfüllen", "Auto fill cells").E().Text("source", "Ausgangszelle", "Source cell", true).RangeOption().Enum("mode", "Werte", "Values", "count|Zahlen hochzählen|Count numbers up", "same|Überall gleich|Same everywhere", "dates|Zahlen und Datum hochzählen|Count numbers and dates up").Do(c =>
        {
            var mode = c.Text("mode"); var s = Rng(c, "source").FirstCell(); var a = s.Address; X(c).Changed(Rng(c));
            foreach (var cell in Rng(c).Cells())
            {
                var b = cell.Address; var step = b.RowNumber - a.RowNumber + b.ColumnNumber - a.ColumnNumber;
                if (b.RowNumber == a.RowNumber && b.ColumnNumber == a.ColumnNumber) continue;
                if (s.HasFormula) cell.FormulaR1C1 = s.FormulaR1C1;
                else if (s.Value.IsNumber && mode != "same") cell.Value = s.Value.GetNumber() + step;
                else if (s.Value.IsDateTime && mode == "dates") cell.Value = s.Value.GetDateTime().AddDays(step);
                else cell.Value = s.Value;
                cell.Style = s.Style;
            }
        });
        g.Add("find", "In Excel suchen oder ersetzen", "Find and replace cells").E().Text("find", "Suchen nach", "Text to find", true).Bool("whole", "Ganze Zelle", "Whole cell").Bool("matchCase", "Groß-/Kleinschreibung beachten", "Match case").Bool("replace", "Ersetzen", "Replace").Text("with", "Ersetzen durch", "Replace with", when: "replace=true").AsText("replace=true").RangeOption(req: false).Out("Cells", "Gefundene Zellen", "Cells found").Do(c =>
        {
            var f = c.Text("find"); var cmp = c.Bool("matchCase") ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase; var hits = new List<object?>(); var x = X(c); var cells = Rng(c).CellsUsed().ToList();
            if (c.Bool("replace") && cells.RemoveAll(cell => x.Get(cell) is null) is > 0 and var skipped) c.Log(L.T($"{skipped} Formeln lassen sich hier nicht berechnen und wurden nicht durchsucht.", $"{skipped} formulas cannot be calculated here and were not searched."), "warn");
            var put = new Cells(c, x);
            // Everything is read before the first replacement, which can outdate formulas further down.
            foreach (var (cell, v) in cells.Select(cell => (cell, Read(x, cell, false))).ToList())
            {
                var t = Val.ToText(v);
                var hit = c.Bool("whole") ? t.Equals(f, cmp) : t.Contains(f, cmp); var num = !hit && Val.ByComma(v, f);
                if (!hit && !num) continue;
                hits.Add(cell.Address.ToString());
                if (c.Bool("replace") && !cell.HasFormula) { x.Changed(cell.AsRange(), false); if (num || c.Bool("whole")) Put(x, cell, Val.Replaced(v, num ? Val.Meant(c.Value("with")) : c.Value("with")), c.Bool("asText")); else put.Put(cell, Val.Replaced(v, t.Replace(f, c.Text("with"), cmp))); }
            }
            put.Report();
            c.Out("Cells", hits);
        });
        g.Add("lookup", "Wert nachschlagen (SVERWEIS)", "Lookup range").E().Text("value", "Suchwert", "Lookup value", true).RangeOption(req: false).Num("column", "Rückgabe aus Spalte Nr. im Bereich", "Return from column no. in range", "2").Out("LookupResult", "Ergebnis", "Result").Out("Found", "Gefunden", "Found").Do(c =>
        {
            var v = c.Value("value"); var x = X(c); var d = Data(c); var n = Within(c, d, true); var hit = d.Rows().FirstOrDefault(r => Val.AreEqual(Read(x, r.Cell(1), false), v, true));
            c.Out("LookupResult", hit is null ? "" : Read(x, hit.Cell(n), false)); c.Out("Found", hit is not null);
        });
        g.Add("sort", "Zellen in Excel sortieren", "Sort cells").E().RangeOption(req: false).Num("column", "Nach Spalte Nr. im Bereich", "By column no. in range", "1").Bool("desc", "Absteigend", "Descending").Bool("header", "Erste Zeile ist Überschrift", "First row is header", true).Do(c =>
        {
            var x = Data(c);
            if (c.Bool("header")) { if (x.RowCount() < 3) return; x = x.Worksheet.Range(x.Cell(2, 1), x.LastCell()); }
            var merged = x.Worksheet.MergedRanges.Where(m => m.Intersects(x)).Select(m => m.RangeAddress).ToList();
            if (merged.Any(m => m.RowSpan > 1) || merged.GroupBy(m => (m.FirstAddress.ColumnNumber, m.LastAddress.ColumnNumber)).Any(k => k.Count() != x.RowCount())) throw new FlowException(L.T($"Im Bereich sind Zellen verbunden, zum Beispiel {merged[0]}. So lässt er sich nicht sortieren. Bitte die Verbindung vorher in Excel aufheben.", $"Cells in the range are merged, for example {merged[0]}. It cannot be sorted like this. Please unmerge them in Excel first."));
            X(c).Need(x.Column(Within(c, x)).Cells());
            X(c).Changed(x);
            if (x.CellsUsed(XLCellsUsedOptions.All, k => k.HasHyperlink).Any()) c.Log(L.T("Links bleiben beim Sortieren in ihrer alten Zelle und passen danach vielleicht nicht mehr zur Zeile.", "Links stay in their old cell when sorting and may no longer match their row."), "warn");
            x.Sort(c.Int("column"), c.Bool("desc") ? XLSortOrder.Descending : XLSortOrder.Ascending);
            X(c).Sorted(x);
        });
        g.Add("filter", "Zellen in Excel filtern", "Filter cells").E().RangeOption(req: false).Num("column", "Spalte Nr. im Bereich", "Column no. in range", "1").Enum("op", "Vergleich", "Operator", "eq|ist gleich|equals", "ne|ist nicht gleich|does not equal", "gt|ist größer als|is greater than", "lt|ist kleiner als|is less than", "contains|enthält|contains", "starts|beginnt mit|starts with").Text("value", "Wert", "Value", true).Do(c =>
        {
            X(c).Need(Data(c).Column(Within(c, Data(c))).Cells());
            var rg = Rng(c); var at = rg.RangeAddress.FirstAddress.ColumnNumber + c.Int("column") - 1; int First(IXLTable x) => x.RangeAddress.FirstAddress.ColumnNumber;
            // A table has its own filter, the one of the sheet cannot lie on it.
            var own = rg.Worksheet.Tables.FirstOrDefault(x => x.ShowHeaderRow && x.Intersects(rg) && at >= First(x) && at <= x.RangeAddress.LastAddress.ColumnNumber); if (own is not null) { ExcelRef.Unfilter(own); own.ShowAutoFilter = true; }
            var f = own is not null ? own.AutoFilter.Column(at - First(own) + 1) : rg.SetAutoFilter().Column(c.Int("column")); var t = c.Text("value"); var given = c.Value("value"); var op = c.Text("op");
            var key = Val.Order(given); var date = key.Rank == 2; var num = date || key.Rank == 1 && Val.Open(given) is not bool; var n = date ? new DateTime((long)key.Num).ToOADate() : key.Num; // dates are numbers in the file
            // Excel compares sizes only between numbers. Numbers and dates that are text need a list of what stays visible.
            if (num && op is "eq" or "ne" or "gt" or "lt")
            {
                var all = (own is not null ? own.DataRange.Column(at - First(own) + 1).Cells() : Data(c).Column(c.Int("column")).Cells().Skip(1)).ToList();
                if (all.Any(x => x.CachedValue is { IsText: true } v && v.GetText() is var s && Val.Order(s).Rank == key.Rank && (op is "gt" or "lt" || !Val.TryNum(s, out _))))
                {
                    bool Equal(string s) => Val.TryNum(s, out _) ? s.Equals(t, StringComparison.OrdinalIgnoreCase) : Val.AreEqual(s, given, true);
                    bool Fits(XLCellValue v) => op switch
                    {
                        "gt" or "lt" => (v.IsUnifiedNumber ? Val.Clean(v.GetUnifiedNumber()).CompareTo(n) : v.IsText && Val.Order(v.GetText()).Rank == key.Rank ? Val.Compare(v.GetText(), given) : 0) is { } o && (op == "gt" ? o > 0 : o < 0),
                        _ => (v.IsUnifiedNumber ? Val.Clean(v.GetUnifiedNumber()) == n : v.IsText && Equal(v.GetText())) == (op == "eq"),
                    };
                    f.Clear(true); var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // the filter would compare each cell with the whole list, so the rows are hidden here
                    foreach (var x in all) if (!Fits(x.CachedValue)) x.WorksheetRow().Hide(); else if (keep.Add(x.GetFormattedString())) f.AddFilter(x.GetFormattedString(), false);
                    if (keep.Count == 0) f.GreaterThan(double.MaxValue);
                    X(c).RowsChanged(); return;
                }
            }
            // Equal numbers are compared as they are shown, so 3 would not find 3.00.
            var shown = !date && !num || !date && !Data(c).Column(c.Int("column")).Cells().Any(x => x.CachedValue is { IsUnifiedNumber: true } v && v.GetUnifiedNumber() == n && x.GetFormattedString() != Val.NumText(n));
            switch (op)
            {
                case "ne": if (num) f.NotEqualTo(n); else f.NotEqualTo(t); break;
                case "gt": f.GreaterThan(num ? n : c.Num("value")); break;
                case "lt": f.LessThan(num ? n : c.Num("value")); break;
                case "contains": f.Contains(t); break;
                case "starts": f.BeginsWith(t); break;
                default: if (!shown) f.Between(n, n); else if (num) f.EqualTo(n); else f.EqualTo(t); break;
            }
            X(c).RowsChanged();
        });
        g.Add("clearFilter", "Filter in Excel aufheben", "Clear filters").E().Do(c => { var s = X(c).Sheet; if (s.AutoFilter.IsEnabled) s.AutoFilter.Clear(); foreach (var t in s.Tables) ExcelRef.Unfilter(t); foreach (var row in s.RowsUsed(XLCellsUsedOptions.All)) row.Unhide(); X(c).RowsChanged(); });
        g.Add("format", "Zellen formatieren", "Format cells").E().RangeOption().Text("fill", "Füllfarbe, z. B. #FFF2CC", "Fill color, e.g. #FFF2CC").Text("color", "Schriftfarbe", "Font color").Bool("bold", "Fett", "Bold").Text("number", "Zahlenformat, z. B. #,##0.00", "Number format, e.g. #,##0.00").Find("farbe color").Do(c =>
        {
            var g = Rng(c); var lines = Lines(g);
            foreach (var s in lines.Count > 0 ? lines.Select(x => x.Style) : [g.Style])
            {
                if (c.Text("fill") is { Length: > 0 } f) s.Fill.BackgroundColor = Color(f);
                if (c.Text("color") is { Length: > 0 } k) s.Font.FontColor = Color(k);
                if (c.Bool("bold")) s.Font.Bold = true;
                if (c.Text("number") is { Length: > 0 } n) s.NumberFormat.Format = n;
            }
        });
        g.Add("resize", "Spalten oder Zeilen anpassen", "Resize columns or rows").E().Enum("what", "Anpassen", "Resize", "columns|Spalten|Columns", "rows|Zeilen|Rows").Num("size", "Größe (leer = automatisch)", "Size (empty = automatic)", req: false).RangeOption(req: false).Do(c =>
        {
            var g = Rng(c); var a = g.RangeAddress; var s = a.Worksheet!; var z = c.NumOr("size"); var max = c.Text("what") == "columns" ? 255 : 409;
            if (z is not (null or >= 0) || z > max) throw new FlowException(L.T($"Die Größe geht von 0 bis {max}.", $"The size ranges from 0 to {max}."));
            if (c.Text("what") == "columns") { var k = s.Columns(a.FirstAddress.ColumnNumber, a.LastAddress.ColumnNumber); if (z is { } w) k.Width = w; else X(c).Keep(() => k.AdjustToContents()); }
            // All rows of the sheet: the empty ones follow its default height.
            else if (g.RowCount() == XLHelper.MaxRowNumber) { var k = s.RowsUsed(XLCellsUsedOptions.All); if (z is { } h) { s.RowHeight = h; foreach (var x in k) x.Height = h; } else X(c).Keep(() => { foreach (var x in k) x.AdjustToContents(); }); }
            else { var k = s.Rows(a.FirstAddress.RowNumber, a.LastAddress.RowNumber); if (z is { } h) k.Height = h; else X(c).Keep(() => k.AdjustToContents()); }
        });
        g.Add("macro", "Excel-Makro ausführen (braucht Excel)", "Run Excel macro (needs Excel)").P("file", "file", "Datei (.xlsm)", "File (.xlsm)", true).Text("macro", "Makro", "Macro", true).Multi("args", "Argumente (eines je Zeile)", "Arguments (one per line)").Bool("save", "Danach speichern", "Save afterwards", true).Out("MacroResult", "Rückgabe", "Return value").Do(async c =>
        {
            var type = Type.GetTypeFromProgID("Excel.Application") ?? throw new FlowException(L.T("Für Makros muss Microsoft Excel installiert sein.", "Macros need Microsoft Excel to be installed."));
            string f = c.Path("file"), m = c.Text("macro"); var save = c.Bool("save");
            object[] args = c.Text("args").Length == 0 ? [] : c.List("args").Select(x => (object)Val.Raw(x)).ToArray();
            try { c.Out("MacroResult", await Native.Sta(() => Macro(type, f, m, args, save, c.Ct))); }
            catch (Exception) when (c.Ct.IsCancellationRequested) { throw new OperationCanceledException(c.Ct); /* Excel was ended in the middle of a call */ }
        });
    }

    /// <summary>Excel answers no request while a macro runs, so stopping ends its process. Only the one started here, never one the user has open.</summary>
    internal static object? Macro(Type type, string file, string macro, object[] args, bool save, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var before = Process.GetProcessesByName("EXCEL").Select(p => { using (p) return p.Id; }).ToHashSet();
        dynamic app = Activator.CreateInstance(type)!; dynamic? books = null, wb = null; Process? own = null; var shared = false;
        void Kill() { try { own?.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
        using var stop = ct.Register(Kill);
        try
        {
            Native.GetWindowThreadProcessId((nint)(int)app.Hwnd, out var pid);
            shared = before.Contains((int)pid);
            if (pid != 0 && !shared) own = Process.GetProcessById((int)pid);
            ct.ThrowIfCancellationRequested();
            app.DisplayAlerts = false;
            books = app.Workbooks; wb = books.Open(file);
            object? res = type.InvokeMember("Run", System.Reflection.BindingFlags.InvokeMethod, null, (object)app, [macro, .. args]);
            wb.Close(save);
            if (res is null || !Marshal.IsComObject(res)) return res;
            Marshal.FinalReleaseComObject(res); return null; // a cell or sheet is gone together with Excel
        }
        finally
        {
            try { if (!shared) app.Quit(); } catch (Exception e) when (e is COMException or InvalidCastException) { }
            foreach (object? o in new object?[] { wb, books, app }) if (o is not null && Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o);
            try { if (own?.WaitForExit(10_000) == false) Kill(); } catch (InvalidOperationException) { }
            own?.Dispose();
        }
    }
}
