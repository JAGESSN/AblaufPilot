using System.Text;

namespace AblaufPilot.Actions;

static class VariableActions
{
    static string Name(Ctx c, string p) => c.Template(p).Trim().Trim('%');
    static T Var<T>(Ctx c, string p, string de, string en) where T : class => c.Runner.TryGet(Name(c, p), out var v) && v is T t ? t
        : throw new FlowException(L.T($"„{Name(c, p)}“ ist {de}.", $"\"{Name(c, p)}\" is not {en}."));
    static List<object?> ListVar(Ctx c) => Var<List<object?>>(c, "list", "keine Liste", "a list");
    static Table TableVar(Ctx c) => Var<Table>(c, "table", "keine Tabelle", "a table");
    /// <summary>For actions that only read: rows collected in a list are a table too. Without rows the columns are unknown.</summary>
    static Table RowsVar(Ctx c) => c.Runner.TryGet(Name(c, "table"), out var v) && v is List<object?> l && l.All(x => x is TableRow) ? Val.RowsOrTable(l) : TableVar(c);
    /// <summary>Re-publishes a value that was changed in place, so the variables pane updates.</summary>
    static void Touch(Ctx c, string p, object v) => c.Runner.Set(Name(c, p), v);
    static readonly IEqualityComparer<object?> Same = EqualityComparer<object?>.Create((a, b) => Val.AreEqual(a, b), Val.Hash);
    static readonly IEqualityComparer<object?> SameIc = EqualityComparer<object?>.Create((a, b) => Val.AreEqual(a, b, true), Val.Hash);

    public static void Register(Registry r)
    {
        var g = r.Group("var", "Variablen", "Variables", "variable");
        g.Add("set", "Variable setzen", "Set variable").P("name", "variable", "Variable", "Variable", true, "NewVar").Multi("value", "Wert", "Value").Find("zuweisen assign")
            .Do(c => c.Runner.Set(Name(c, "name"), c.Template("value") is var t && !t.Contains('%') ? Val.Literal(t) : Val.Copy(c.Value("value"))));
        g.Add("increase", "Variable erhöhen", "Increase variable").P("name", "variable", "Variable", "Variable", true).Num("by", "Um", "By", "1").Do(c => Bump(c, 1));
        g.Add("decrease", "Variable verringern", "Decrease variable").P("name", "variable", "Variable", "Variable", true).Num("by", "Um", "By", "1").Do(c => Bump(c, -1));
        g.Add("truncate", "Zahl kürzen oder runden", "Truncate or round number").Num("value", "Zahl", "Number").Enum("mode", "Ergebnis", "Result", "integer|Ganzzahliger Teil|Integer part", "decimal|Nachkommateil|Decimal part", "round|Runden|Round")
            .Num("digits", "Nachkommastellen", "Decimal places", "2", when: "mode=round").Out("TruncatedValue", "Ergebnis", "Result")
            .Do(c => { var v = Val.Clean(c.Num("value")); c.Out("TruncatedValue", c.Text("mode") switch { "integer" => Math.Truncate(v), "decimal" => Math.Round(v - Math.Truncate(v), 12), _ => Val.Round(v, c.Int("digits")) }); });
        g.Add("random", "Zufallszahl erzeugen", "Generate random number").Num("min", "Kleinste Zahl", "Minimum", "0").Num("max", "Größte Zahl", "Maximum", "100").Num("count", "Anzahl", "Count", "1").Bool("unique", "Keine doppelten", "No duplicates")
            .Out("RandomNumber", "Zufallszahl(en)", "Random number(s)").Do(Random);

        var j = r.Group("json", "JSON & Objekte", "JSON & objects", "braces");
        j.Add("parse", "JSON in Objekt umwandeln", "Convert JSON to object").Multi("json", "JSON", "JSON", true).Out("JsonObject", "Objekt", "Object").Do(c => c.Out("JsonObject", Val.ParseJson(c.Text("json"))));
        j.Add("write", "Objekt in JSON umwandeln", "Convert object to JSON").Text("value", "Objekt", "Object", true).Bool("indent", "Eingerückt", "Indented").Out("Json", "JSON", "JSON").Do(c => c.Out("Json", Val.ToJson(Val.Bare(c.Value("value")), c.Bool("indent"))));
        j.Add("setField", "Feld im Objekt setzen", "Set object field").P("object", "variable", "Objekt", "Object", true).Text("field", "Feld", "Field", true).Text("value", "Wert", "Value")
            .Do(c => { var o = c.Runner.TryGet(Name(c, "object"), out var v) && v is not (null or "") ? Var<Obj>(c, "object", "kein Objekt", "an object") : new Obj(); o[c.Text("field")] = Val.Copy(c.Value("value")); Touch(c, "object", o); });

        Lists(r.Group("list", "Listen", "Lists", "list"));
        Tables(r.Group("table", "Datentabellen", "Data tables", "table"));
    }

    static void Bump(Ctx c, int sign)
    {
        var n = Name(c, "name");
        c.Runner.TryGet(n, out var v);
        var sum = Val.ToNum(v ?? 0d) + sign * c.Num("by");
        c.Runner.Set(n, v is SecretText || c.Value("by") is SecretText ? new SecretText(sum) : sum);
    }

    static void Random(Ctx c)
    {
        double lo = Math.Ceiling(c.Num("min")), hi = Math.Floor(c.Num("max"));
        if (!(Math.Abs(lo) <= 9e18 && Math.Abs(hi) <= 9e18)) throw new FlowException(L.T("Die kleinste oder größte Zahl ist zu groß, möglich sind höchstens 18 Nullen.", "The minimum or maximum is too large, at most 18 zeros are possible."));
        long min = (long)lo, max = (long)hi;
        var n = c.Int("count");
        if (max < min) throw new FlowException(L.T("Die größte Zahl ist kleiner als die kleinste.", "The maximum is smaller than the minimum."));
        if (n < 1) throw new FlowException(L.T("Die Anzahl muss mindestens 1 sein.", "The count must be at least 1."));
        if (n == 1) { c.Out("RandomNumber", System.Random.Shared.NextInt64(min, max + 1)); return; }
        if (c.Bool("unique") && hi - lo + 1 < n) throw new FlowException(L.T("So viele verschiedene Zahlen gibt es im Bereich nicht.", "The range does not contain that many different numbers."));
        var seen = new HashSet<long>();
        var l = new List<object?>();
        while (l.Count < n) { var x = System.Random.Shared.NextInt64(min, max + 1); if (!c.Bool("unique") || seen.Add(x)) l.Add((double)x); }
        c.Out("RandomNumber", l);
    }

    static void Lists(Group g)
    {
        ActionDef L1(string id, string de, string en) => g.Add(id, de, en).P("list", "variable", "Liste", "List", true);
        ActionDef L2(string id, string de, string en) => g.Add(id, de, en).Text("first", "Erste Liste", "First list", true).Text("second", "Zweite Liste", "Second list", true);

        g.Add("create", "Neue Liste erstellen", "Create new list").Multi("items", "Einträge (einer je Zeile, optional)", "Items (one per line, optional)").Out("List", "Liste", "List")
            .Do(c => c.Out("List", c.Value("items") is { } v && !Val.IsEmpty(v) ? Val.ToList(v).ToList() : new List<object?>()));
        L1("add", "Eintrag hinzufügen", "Add item to list").Text("item", "Eintrag", "Item").Do(c => { var l = ListVar(c); l.Add(Val.Copy(c.Value("item"))); Touch(c, "list", l); });
        L1("remove", "Eintrag entfernen", "Remove item from list").Enum("by", "Entfernen nach", "Remove by", "index|Position|Index", "value|Wert|Value").Num("index", "Position (ab 0)", "Index (from 0)", "0", when: "by=index")
            .Text("value", "Wert", "Value", when: "by=value").Bool("all", "Alle Vorkommen", "All occurrences", when: "by=value").Do(c =>
            {
                var l = ListVar(c);
                if (c.Text("by") == "index")
                {
                    var i = c.Int("index");
                    if (i < 0 || i >= l.Count) throw new FlowException(L.T($"Position {i} gibt es nicht, die Liste hat {l.Count} Einträge.", $"Index {i} does not exist, the list has {l.Count} items."));
                    l.RemoveAt(i);
                }
                else
                {
                    var v = c.Value("value");
                    if (c.Bool("all")) l.RemoveAll(x => Val.AreEqual(x, v));
                    else if (l.FindIndex(x => Val.AreEqual(x, v)) is var i and >= 0) l.RemoveAt(i);
                }
                Touch(c, "list", l);
            });
        L1("clear", "Liste leeren", "Clear list").Do(c => { var l = ListVar(c); l.Clear(); Touch(c, "list", l); });
        L1("sort", "Liste sortieren", "Sort list").Text("field", "Nach Feld/Eigenschaft (optional)", "By field/property (optional)").Bool("desc", "Absteigend", "Descending").Do(c =>
        {
            var l = ListVar(c);
            var f = c.Text("field");
            object? Key(object? x) => f.Length == 0 ? x : x switch { Obj o => o.GetValueOrDefault(f), TableRow t => t.Cells[t.Table.ColumnIndex(f)], IProps p => p.Props.GetValueOrDefault(f), _ => x };
            Touch(c, "list", (c.Bool("desc") ? l.OrderByDescending(x => Val.Order(Key(x))) : l.OrderBy(x => Val.Order(Key(x)))).ToList());
        });
        L1("shuffle", "Liste mischen", "Shuffle list").Do(c => { var a = ListVar(c).ToArray(); System.Random.Shared.Shuffle(a); Touch(c, "list", a.ToList()); });
        L1("reverse", "Liste umkehren", "Reverse list").Do(c => { var l = ListVar(c).ToList(); l.Reverse(); Touch(c, "list", l); });
        L1("distinct", "Doppelte Einträge entfernen", "Remove duplicate items").Bool("ignoreCase", "Groß-/Kleinschreibung ignorieren", "Ignore case").Do(c => Touch(c, "list", ListVar(c).Distinct(c.Bool("ignoreCase") ? SameIc : Same).ToList()));
        L2("merge", "Listen zusammenführen", "Merge lists").Out("OutputList", "Liste", "List").Do(c => c.Out("OutputList", c.List("first").Concat(c.List("second")).ToList()));
        L2("common", "Gemeinsame Einträge finden", "Find common list items").Out("IntersectionList", "Liste", "List").Do(c => c.Out("IntersectionList", c.List("first").Intersect(c.List("second"), Same).ToList()));
        L2("subtract", "Listen voneinander abziehen", "Subtract lists").Out("ListDifference", "Liste", "List").Do(c => { var b = c.List("second").ToHashSet(Same); c.Out("ListDifference", c.List("first").Where(x => !b.Contains(x)).ToList()); });
    }

    static void Tables(Group g)
    {
        ActionDef T1(string id, string de, string en) => g.Add(id, de, en).P("table", "variable", "Tabelle", "Table", true);

        g.Add("create", "Neue Datentabelle erstellen", "Create new data table").Text("columns", "Spalten (durch Komma getrennt)", "Columns (comma separated)", true).Out("DataTable", "Tabelle", "Table").Do(c =>
        {
            var t = new Table();
            foreach (var n in c.Value("columns") is List<object?> l ? l.Select(Val.ToText) : c.Text("columns").Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)) t.AddColumn(n);
            c.Out("DataTable", t);
        });
        T1("addRow", "Zeile einfügen", "Insert row").Multi("values", "Werte (Liste, Objekt oder einer je Zeile)", "Values (list, object or one per line)").Num("at", "An Position (leer = Ende)", "At index (empty = end)", req: false).Do(c =>
        {
            var t = TableVar(c);
            var v = Val.Copy(c.Value("values"));
            List<object?> row;
            // Columns of the same name belong together. A row with other columns goes in by position.
            if (v is TableRow r0 && r0.Table.Columns.All(n => t.Columns.Contains(n, StringComparer.OrdinalIgnoreCase))) { var named = new Obj(); for (var i = 0; i < r0.Cells.Count; i++) named[r0.Table.Columns[i]] = r0.Cells[i]; v = named; }
            if (v is Obj o) { row = Enumerable.Repeat<object?>("", t.Columns.Count).ToList(); foreach (var k in o) row[t.ColumnIndex(k.Key)] = k.Value; }
            else row = Val.ToList(v).ToList();
            if (row.Count > t.Columns.Count) throw new FlowException(L.T($"{row.Count} Werte passen nicht in {t.Columns.Count} Spalten.", $"{row.Count} values do not fit into {t.Columns.Count} columns."));
            var at = c.NumOr("at") is { } n ? (int)n : t.Rows.Count;
            t.AddRow(row);
            if (at < t.Rows.Count - 1) { var x = t.Rows[^1]; t.Rows.RemoveAt(t.Rows.Count - 1); t.Rows.Insert(Math.Max(0, at), x); }
            Touch(c, "table", t);
        });
        T1("deleteRow", "Zeile löschen", "Delete row").Num("row", "Zeile (ab 0)", "Row (from 0)", "0").Do(c => { var t = TableVar(c); t.Rows.RemoveAt(RowAt(c, t)); Touch(c, "table", t); });
        T1("setCell", "Zelle ändern", "Update table item").Num("row", "Zeile (ab 0)", "Row (from 0)", "0").Text("column", "Spalte (Name oder Nummer)", "Column (name or index)", true).Text("value", "Neuer Wert", "New value")
            .Do(c => { var t = TableVar(c); t.Rows[RowAt(c, t)][t.ColumnIndex(c.Value("column"))] = Val.Copy(c.Value("value")); Touch(c, "table", t); });
        T1("addColumn", "Spalte einfügen", "Insert column").Text("name", "Name", "Name", true).Num("at", "An Position (leer = Ende)", "At index (empty = end)", req: false).Text("value", "Startwert", "Initial value").Do(c =>
        {
            var t = TableVar(c);
            t.AddColumn(c.Text("name"), c.NumOr("at") is { } n ? (int)n : t.Columns.Count);
            var i = t.ColumnIndex(c.Text("name"));
            var start = c.Value("value");
            foreach (var row in t.Rows) row[i] = Val.Copy(start);
            Touch(c, "table", t);
        });
        T1("deleteColumn", "Spalte löschen", "Delete column").Text("column", "Spalte (Name oder Nummer)", "Column (name or index)", true)
            .Do(c => { var t = TableVar(c); var i = t.ColumnIndex(c.Value("column")); t.Columns.RemoveAt(i); t.Rows.ForEach(x => x.RemoveAt(i)); Touch(c, "table", t); });
        T1("getColumn", "Spalte als Liste lesen", "Retrieve column into list").Text("column", "Spalte (Name oder Nummer)", "Column (name or index)", true).Out("ColumnAsList", "Liste", "List")
            .Do(c => { var t = RowsVar(c); if (t.Columns.Count == 0) { c.Out("ColumnAsList", new List<object?>()); return; } var i = t.ColumnIndex(c.Value("column")); c.Out("ColumnAsList", t.Rows.Select(x => x[i]).ToList()); });
        T1("find", "In Tabelle suchen oder ersetzen", "Find or replace in table").Text("find", "Suchen nach", "Find", true).Bool("whole", "Ganze Zelle", "Whole cell").Bool("ignoreCase", "Groß-/Kleinschreibung ignorieren", "Ignore case", true)
            .Bool("replace", "Ersetzen", "Replace").Text("with", "Ersetzen durch", "Replace with", when: "replace=true").Out("Matches", "Treffer (Zeile, Spalte)", "Matches (row, column)").Do(c =>
            {
                var t = c.Bool("replace") ? TableVar(c) : RowsVar(c);
                var find = c.Text("find");
                bool whole = c.Bool("whole"), rep = c.Bool("replace");
                var cmp = c.Bool("ignoreCase") ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                var hits = new Table(["Row", "Column"]);
                for (var y = 0; y < t.Rows.Count; y++)
                    for (var x = 0; x < t.Columns.Count; x++)
                    {
                        var (old, s) = (t.Rows[y][x], Val.Raw(t.Rows[y][x]));
                        var hit = whole ? s.Equals(find, cmp) : s.Contains(find, cmp); var num = !hit && Val.ByComma(old, find);
                        if (!hit && !num) continue;
                        hits.AddRow([(double)y, t.Columns[x]]);
                        if (!rep) continue;
                        var with = c.Value("with");
                        var now = Val.Replaced(Val.Open(old), num ? Val.Meant(with) : whole ? with : s.Replace(find, Val.Raw(with), cmp));
                        t.Rows[y][x] = !whole && !num && (old is SecretText || Val.HasSecret(with)) ? Val.Seal(now) : now;
                    }
                if (rep) Touch(c, "table", t);
                c.Out("Matches", hits);
            });
        T1("filter", "Tabelle filtern", "Filter table").Text("column", "Spalte (Name oder Nummer)", "Column (name or index)", true).Enum("op", "Vergleich", "Operator", Conditions.Ops).Text("value", "Wert", "Value", when: "op=eq|ne|gt|ge|lt|le|contains|notContains|starts|ends|matches")
            .Bool("ignoreCase", "Groß-/Kleinschreibung ignorieren", "Ignore case", true).Out("FilteredTable", "Tabelle", "Table").Do(c =>
            {
                var t = RowsVar(c); if (t.Columns.Count == 0 && t.Rows.Count == 0) { c.Out("FilteredTable", new Table()); return; }
                var i = t.ColumnIndex(c.Value("column"));
                var res = new Table(t.Columns);
                var (op, v, ic) = (c.Text("op"), c.Value("value"), c.Bool("ignoreCase"));
                res.Rows.AddRange(t.Rows.Where(x => Conditions.Test(x[i], op, v, ic)).Select(x => x.ToList()));
                c.Out("FilteredTable", res);
            });
        T1("sort", "Tabelle sortieren", "Sort table").Text("column", "Spalte (Name oder Nummer)", "Column (name or index)", true).Bool("desc", "Absteigend", "Descending").Do(c =>
        {
            if (c.Runner.TryGet(Name(c, "table"), out var v) && v is List<object?> l && l.All(x => x is TableRow))
            {
                if (l.Count == 0) return;
                var at = Val.RowsOrTable(l).ColumnIndex(c.Value("column")); Val.SortKey Key(object? x) => Val.Order(((TableRow)x!).Cells[at]);
                Touch(c, "table", (c.Bool("desc") ? l.OrderByDescending(Key) : l.OrderBy(Key)).ToList()); return;
            }
            var t = TableVar(c);
            var i = t.ColumnIndex(c.Value("column"));
            var s = (c.Bool("desc") ? t.Rows.OrderByDescending(x => Val.Order(x[i])) : t.Rows.OrderBy(x => Val.Order(x[i]))).ToList();
            t.Rows.Clear(); t.Rows.AddRange(s);
            Touch(c, "table", t);
        });
        T1("deleteEmpty", "Leere Zeilen löschen", "Delete empty rows").Do(c => { var t = TableVar(c); t.Rows.RemoveAll(x => x.All(v => string.IsNullOrWhiteSpace(Val.Raw(v)))); Touch(c, "table", t); });
        T1("deleteDuplicates", "Doppelte Zeilen löschen", "Delete duplicate rows").Do(c => { var t = TableVar(c); var seen = new HashSet<string>(); t.Rows.RemoveAll(x => !seen.Add(Val.ToJson(Val.Bare(x)))); Touch(c, "table", t); });
        T1("clear", "Tabelle leeren", "Clear table").Do(c => { var t = TableVar(c); t.Rows.Clear(); Touch(c, "table", t); });
        g.Add("merge", "Tabellen zusammenführen", "Merge tables").Text("first", "Erste Tabelle", "First table", true).Text("second", "Zweite Tabelle", "Second table", true).Out("MergedTable", "Tabelle", "Table").Do(c =>
        {
            Table a = Rows(c, "first").Clone(), b = Rows(c, "second");
            foreach (var n in b.Columns.Where(n => !a.Columns.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList()) a.AddColumn(n);
            foreach (var row in b.Rows) { var x = Enumerable.Repeat<object?>("", a.Columns.Count).ToList(); for (var i = 0; i < b.Columns.Count; i++) x[a.ColumnIndex(b.Columns[i])] = row[i]; a.Rows.Add(x); }
            c.Out("MergedTable", a);
        });
        g.Add("join", "Tabellen verknüpfen", "Join tables").Text("first", "Linke Tabelle", "Left table", true).Text("second", "Rechte Tabelle", "Right table", true).Text("firstKey", "Schlüsselspalte links", "Left key column", true).Text("secondKey", "Schlüsselspalte rechts", "Right key column", true)
            .Enum("mode", "Art", "Type", "inner|Nur Treffer|Inner", "left|Alle linken Zeilen|Left", "full|Alle Zeilen|Full").Out("JoinedTable", "Tabelle", "Table").Do(Join);
        g.Add("fromCsv", "CSV-Text in Tabelle umwandeln", "Read CSV text into table").Multi("csv", "CSV", "CSV", true).CsvOptions().Out("DataTable", "Tabelle", "Table").Do(c => c.Out("DataTable", Csv.Parse(c.Text("csv"), Csv.Sep(c), c.Bool("header"))));
        g.Add("toText", "Tabelle in CSV-Text umwandeln", "Convert table to CSV text").Text("table", "Tabelle", "Table", true).CsvOptions().Out("CsvText", "Text", "Text").Do(c => c.Out("CsvText", Csv.Write(Rows(c, "table"), Csv.Sep(c), c.Bool("header"))));
    }

    /// <summary>A table, or rows that were collected in a list.</summary>
    static Table Rows(Ctx c, string p) => c.Value(p) is var v && (v is TableRow || v is List<object?> l && l.All(x => x is TableRow)) ? Val.RowsOrTable(v) : Val.ToTable(v);

    static int RowAt(Ctx c, Table t)
    {
        var i = c.Int("row");
        return i >= 0 && i < t.Rows.Count ? i : throw new FlowException(L.T($"Zeile {i} gibt es nicht, die Tabelle hat {t.Rows.Count} Zeilen.", $"Row {i} does not exist, the table has {t.Rows.Count} rows."));
    }

    static void Join(Ctx c)
    {
        Table a = Rows(c, "first"), b = Rows(c, "second");
        int ka = a.ColumnIndex(c.Value("firstKey")), kb = b.ColumnIndex(c.Value("secondKey"));
        var mode = c.Text("mode");
        var res = new Table(a.Columns);
        foreach (var n in b.Columns) res.AddColumn(res.UniqueName(n));
        // "1" and "01" are different texts, but both equal the number 1. So rows are found by hash and then compared one by one.
        var right = b.Rows.ToLookup(x => Val.Hash(x[kb]));
        var used = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var x in a.Rows)
        {
            var any = false;
            foreach (var y in right[Val.Hash(x[ka])].Where(y => Val.AreEqual(x[ka], y[kb]))) { any = true; used.Add(y); res.Rows.Add([.. x, .. y]); }
            if (mode != "inner" && !any) res.Rows.Add([.. x, .. Enumerable.Repeat<object?>("", b.Columns.Count)]);
        }
        if (mode == "full") foreach (var y in b.Rows.Where(y => !used.Contains(y))) res.Rows.Add([.. Enumerable.Repeat<object?>("", a.Columns.Count), .. y]);
        c.Out("JoinedTable", res);
    }
}

static class Csv
{
    public static ActionDef CsvOptions(this ActionDef a) => a.Enum("separator", "Trennzeichen", "Separator", "auto|Automatisch|Automatic", "semicolon|Semikolon|Semicolon", "comma|Komma|Comma", "tab|Tabulator|Tab", "pipe|Senkrechter Strich|Pipe").Bool("header", "Erste Zeile enthält Spaltennamen", "First line contains column names", true);
    public static char Sep(Ctx c) => c.Text("separator") switch { "semicolon" => ';', "comma" => ',', "tab" => '\t', "pipe" => '|', _ => '\0' };

    /// <summary>Excel's own way to name the separator, a first line such as sep=;</summary>
    static bool SepLine(string s) => s.Length > 5 && s.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && s[5] is '\r' or '\n';
    public static char Detect(string s)
    {
        if (SepLine(s)) return s[4];
        // Separators inside quotes are text, and a quoted title may span lines.
        var found = new Dictionary<char, int> { [';'] = 0, [','] = 0, ['\t'] = 0, ['|'] = 0 };
        s = s.TrimStart('\r', '\n');
        var inside = false; var decimals = 0;
        for (var i = 0; i < s.Length; i++)
        {
            var ch = s[i];
            if (ch == ',' && !inside && i > 0 && i + 1 < s.Length && char.IsAsciiDigit(s[i - 1]) && char.IsAsciiDigit(s[i + 1])) decimals++;
            if (ch == '"') inside = !inside;
            else if (!inside && ch == '\n') break;
            else if (!inside && found.ContainsKey(ch)) found[ch]++;
        }
        if (found[';'] + found['\t'] + found['|'] > 0) found[','] -= decimals;
        return found.MaxBy(x => x.Value).Key;
    }

    public static Table Parse(string s, char sep, bool header)
    {
        if (s.Length > 0 && s[0] == (char)0xFEFF) s = s[1..];
        if (sep == '\0') sep = Detect(s);
        if (SepLine(s)) s = s[5..];
        var rows = new List<List<object?>>();
        var row = new List<object?>();
        var cell = new StringBuilder();
        bool quoted = false, any = false;
        for (var i = 0; i < s.Length; i++)
        {
            var ch = s[i];
            if (quoted)
            {
                if (ch != '"') cell.Append(ch);
                else if (i + 1 < s.Length && s[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (ch == '"' && cell.Length == 0) { quoted = true; any = true; }
            else if (ch == sep) { row.Add(cell.ToString()); cell.Clear(); any = true; }
            else if (ch is '\r' or '\n')
            {
                if (ch == '\r' && i + 1 < s.Length && s[i + 1] == '\n') i++;
                End();
            }
            else { cell.Append(ch); any = true; }
        }
        End();
        void End() { if (any) { row.Add(cell.ToString()); rows.Add(row); } row = []; cell.Clear(); any = false; }

        var t = new Table();
        if (header && rows.Count > 0)
        {
            foreach (var h in rows[0]) t.AddColumn(t.UniqueName(Val.ToText(h) is { Length: > 0 } n ? n : "Column" + (t.Columns.Count + 1)));
            rows.RemoveAt(0);
        }
        foreach (var x in rows) t.AddRow(x);
        return t;
    }

    public static string Write(Table t, char sep, bool header)
    {
        if (sep == '\0') sep = ';';
        string Q(string v) => v.Length == 0 && t.Columns.Count == 1 ? "\"\"" : v.IndexOfAny([sep, '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
        var sb = new StringBuilder();
        if (header) sb.AppendJoin(sep, t.Columns.Select(Q)).AppendLine();
        foreach (var r in t.Rows) sb.AppendJoin(sep, r.Select(x => Q(Val.Raw(x)))).AppendLine();
        return sb.ToString();
    }
}
