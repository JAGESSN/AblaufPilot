using System.Diagnostics;
using System.Runtime.InteropServices;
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
    public ValueTask DisposeAsync() { wb.Dispose(); return default; }

    /// <summary>Set by actions that change cells, for the formulas ClosedXML does not follow.</summary>
    public bool Changed { get; set; }
    bool _tracked, _blind, _lost;
    readonly Dictionary<string, bool> _unknown = new(StringComparer.OrdinalIgnoreCase);
    List<IXLCell> Formulas => [.. wb.Worksheets.SelectMany(s => s.CellsUsed(XLCellsUsedOptions.Contents, c => c.HasFormula))];
    /// <summary>ClosedXML knows no dependencies for table references, sheet ranges and references made at run time.</summary>
    static readonly Regex Blind = new(@"\w\[|\b(INDIRECT|OFFSET)\(|:[\w.]+!|:[^'!]*'!", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Brings all formulas up to date. Stored results count until something they depend on changes.</summary>
    public void Calc()
    {
        var all = Formulas;
        if (all.Count == 0) return;
        if (!_tracked) Track(all);
        else if (Changed) foreach (var c in all.Where(c => _lost || Blind.IsMatch(c.FormulaA1))) Touch(c);
        (_blind, Changed) = (_lost || all.Any(c => Blind.IsMatch(c.FormulaA1)), false);
        // Reading one outdated cell calculates the whole workbook. After an error the next attempt goes on behind the failed cell.
        var old = all.Where(c => c.NeedsRecalculation).ToList();
        for (var i = 0; i <= old.Count && !_lost && old.FirstOrDefault(c => c.NeedsRecalculation) is { } o; i++) Run(o);
        // Formulas that cannot be calculated stay outdated together with their dependents, otherwise #NAME? would pass for a result.
        foreach (var c in old.Where(c => c.NeedsRecalculation || c.CachedValue.IsError && c.CachedValue.GetError() == XLError.NameNotRecognized || Unknown(c).Any()).ToList()) Touch(c);
    }
    /// <summary>Functions ClosedXML cannot calculate, and tables on other sheets, which it looks up on the wrong one.</summary>
    IEnumerable<string> Unknown(IXLCell c)
    {
        var f = Regex.Replace(c.FormulaA1, "\"[^\"]*\"|'[^']*'", "");
        foreach (Match m in Regex.Matches(f, @"([\p{L}_][\w.]*)\("))
        {
            var n = m.Groups[1].Value;
            if (!_unknown.TryGetValue(n, out var u))
            {
                try { u = c.Worksheet.Evaluate(n + "()") is { IsError: true } v && v.GetError() == XLError.NameNotRecognized; } catch (Exception e) when (e is not OutOfMemoryException) { } // known, only the arguments are missing
                _unknown[n] = u;
            }
            if (u) yield return Regex.Replace(n, @"^(_xlfn\.|_xlws\.)+", "");
        }
        foreach (Match m in Regex.Matches(f, @"([\p{L}_][\w.]*)\[")) if (!c.Worksheet.Tables.Any(t => t.Name.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase))) yield return m.Groups[1].Value;
    }
    /// <summary>Throws when one of the cells has no valid result.</summary>
    public void Need(IEnumerable<IXLCell> cells)
    {
        if (cells.FirstOrDefault(c => c.NeedsRecalculation) is not { } c) return;
        var why = string.Join(", ", Unknown(c).Distinct()) is { Length: > 0 } u ? $" ({u})" : "";
        throw new FlowException(L.T($"Die Formel in {c.Address} lässt sich hier nicht berechnen{why}, und ein gültiges gespeichertes Ergebnis gibt es nicht. Bitte die Mappe einmal in Excel öffnen und speichern.", $"The formula in {c.Address} cannot be calculated here{why}, and there is no valid stored result. Please open and save the workbook in Excel once."));
    }
    /// <summary>For library calls that calculate on their own: what cannot be calculated is outdated again afterwards. Returns these cells.</summary>
    public List<IXLCell> Keep(Action a)
    {
        Calc(); var open = Formulas.Where(c => c.NeedsRecalculation).ToList();
        try { a(); } finally { foreach (var c in open) Touch(c); }
        return open;
    }
    public void Save(string f)
    {
        var all = Formulas; if (all.Count > 0) wb.FullCalculationOnLoad = true;
        // Without evaluating, ClosedXML writes no results at all. Those that are not valid or change by themselves are taken out again.
        var drop = Keep(() => wb.SaveAs(f, false, true)).Concat(all.Where(c => Regex.IsMatch(c.FormulaA1, @"\b(TODAY|NOW|RAND|RANDBETWEEN)\(", RegexOptions.IgnoreCase))).ToLookup(c => c.Worksheet.Name, c => c.Address.ToString());
        if (drop.Count == 0) return;
        using var d = SpreadsheetDocument.Open(f, true); var book = d.WorkbookPart!;
        foreach (var s in book.Workbook!.Descendants<Xl.Sheet>().Where(s => drop.Contains(s.Name!.Value!)))
        {
            var cells = drop[s.Name!.Value!].ToHashSet();
            foreach (var c in ((WorksheetPart)book.GetPartById(s.Id!.Value!)).Worksheet!.Descendants<Xl.Cell>().Where(c => cells.Contains(c.CellReference!.Value!))) { c.CellValue = null; c.DataType = null; }
        }
    }
    /// <summary>Call before reading. A single outdated cell is noticed while reading, only blind formulas are not.</summary>
    public void Refresh() { if (Changed && _blind) Calc(); }

    /// <summary>ClosedXML marks dependent formulas only after its first calculation, so one cell far outside is calculated and removed again.</summary>
    void Track(List<IXLCell> all)
    {
        var old = all.Where(c => c.NeedsRecalculation).ToList();
        var s = all[0].Worksheet; var far = s.Cell(XLHelper.MaxRowNumber, Math.Min((s.LastColumnUsed(XLCellsUsedOptions.All)?.ColumnNumber() ?? 0) + 1, XLHelper.MaxColumnNumber));
        far.FormulaA1 = "0"; Run(far); far.Clear(XLClearOptions.Contents);
        if (_lost && Changed) old = all;
        foreach (var c in old) Touch(c);
        _tracked = true;
    }
    /// <summary>One formula ClosedXML cannot even parse stops it from following any.</summary>
    void Run(IXLCell c) { try { _ = c.Value; } catch (Exception e) when (e is not OutOfMemoryException) { _lost |= e.GetType().Name.Contains("Pars"); } }
    /// <summary>Marks a formula and everything that depends on it as outdated. Inserting no data changes nothing but tells the dependents.</summary>
    static void Touch(IXLCell c) { c.InvalidateFormula(); c.InsertData(Array.Empty<object[]>()); }
}

/// <summary>Works on .xlsx files directly, so no Excel installation is needed. Only macros need Excel itself.</summary>
static class ExcelActions
{
    static ActionDef E(this ActionDef a) => a.Text("excel", "Excel-Mappe", "Excel workbook", true, "%Excel%");
    static ActionDef RangeOption(this ActionDef a, string def = "", bool req = true) => a.Text("range", "Bereich, z. B. B2 oder A1:C10", "Range, e.g. B2 or A1:C10", req, def);
    static ExcelRef X(Ctx c) => c.Handle<ExcelRef>("excel");
    /// <summary>For actions that change cells.</summary>
    static ExcelRef Edit(Ctx c) { var x = X(c); x.Changed = true; return x; }
    static IXLRange Rng(Ctx c, string p = "range")
    {
        var t = c.Text(p).Trim();
        var s = X(c).Sheet;
        if (t.Length == 0) return s.RangeUsed() ?? s.Range("A1:A1")!;
        FlowException Bad(Exception? e) => new(L.T($"„{t}“ ist kein gültiger Bereich. Beispiele: B2, A1:C10", $"\"{t}\" is not a valid range. Examples: B2, A1:C10"), e);
        try { return s.Range(t) ?? throw Bad(null); }
        catch (Exception e) when (e is ArgumentException or FormatException or IndexOutOfRangeException) { throw Bad(e); }
    }
    /// <summary>Whole columns or rows end where the data ends, otherwise A:A means a million rows.</summary>
    static IXLRange Data(Ctx c)
    {
        var r = Rng(c); var s = r.Worksheet;
        if (r.RowCount() < XLHelper.MaxRowNumber && r.ColumnCount() < XLHelper.MaxColumnNumber) return r;
        IXLRangeAddress a = r.RangeAddress; int y1 = a.FirstAddress.RowNumber, x1 = a.FirstAddress.ColumnNumber;
        return s.Range(y1, x1, Math.Clamp(s.LastRowUsed()?.RowNumber() ?? 1, y1, a.LastAddress.RowNumber), Math.Clamp(s.LastColumnUsed()?.ColumnNumber() ?? 1, x1, a.LastAddress.ColumnNumber));
    }
    /// <summary>The new name of a sheet. self: the sheet that is being renamed.</summary>
    static string SheetName(Ctx c, IXLWorksheet? self = null)
    {
        var n = c.Text("name");
        if (string.IsNullOrWhiteSpace(n) || n.Length > 31 || n.IndexOfAny([':', '\\', '/', '?', '*', '[', ']']) >= 0 || n[0] == '\'' || n[^1] == '\'')
            throw new FlowException(L.T($"„{n}“ ist als Blattname nicht erlaubt. Möglich sind 1 bis 31 Zeichen ohne : \\ / ? * [ ] und ohne ' am Rand.", $"\"{n}\" is not allowed as a sheet name. Use 1 to 31 characters without : \\ / ? * [ ] and without ' at the ends."));
        if (X(c).Book.Worksheets.Contains(n) && !n.Equals(self?.Name, StringComparison.OrdinalIgnoreCase)) throw new FlowException(L.T($"Ein Blatt namens „{n}“ gibt es schon.", $"A sheet named \"{n}\" already exists."));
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
        if (c.NeedsRecalculation) { x.Calc(); x.Need([c]); }
        if (text) return c.GetFormattedString();
        var v = c.CachedValue;
        // A calculated date is a plain number, while a stored one is a date.
        if (c.HasFormula && v.IsNumber && v.GetNumber() is >= 0 and < 2958466 and var n)
            switch (NumberKind(c.Style.NumberFormat))
            {
                case XLDataType.DateTime: return DateTime.FromOADate(n < 60 ? n + 1 : n); // Excel counts a 29 February 1900 that never was
                case XLDataType.TimeSpan: return TimeSpan.FromMilliseconds(Math.Round(n * 86400000)).ToString();
            }
        return v.Type switch { XLDataType.Number => v.GetNumber(), XLDataType.Boolean => v.GetBoolean(), XLDataType.DateTime => v.GetDateTime(), XLDataType.Blank => "", XLDataType.TimeSpan => v.GetTimeSpan().ToString(), XLDataType.Error => c.GetFormattedString(), _ => v.GetText() };
    }
    /// <summary>What a number means in this format, by the same rules ClosedXML uses for stored numbers.</summary>
    static XLDataType NumberKind(IXLNumberFormat n)
    {
        if (n.NumberFormatId is 14 or 15 or 16 or 22) return XLDataType.DateTime;
        if (n.NumberFormatId is >= 18 and <= 21 or >= 45 and <= 47) return XLDataType.TimeSpan;
        var m = Regex.Match(Regex.Replace(n.Format.ToLowerInvariant(), "\"[^\"]*\"|\\[[^]]*]", ""), "[0#?ydhs]|m+([^a-z0-9]*s)?");
        return m.Value switch { "y" or "d" => XLDataType.DateTime, "h" or "s" => XLDataType.TimeSpan, ['m', ..] v => v[^1] == 's' ? XLDataType.TimeSpan : XLDataType.DateTime, _ => XLDataType.Number };
    }
    static void Put(IXLCell c, object? v)
    {
        if (v is string s && s.StartsWith('=') && s.Length > 1)
        {
            try { c.FormulaA1 = s[1..]; return; }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                try { c.FormulaA1 = ""; } catch (InvalidOperationException) { } // the broken formula is gone, ClosedXML only misses it in its list
                throw new FlowException(L.T($"„{s}“ ist keine gültige Formel. Formeln brauchen englische Namen und Kommas, z. B. =SUM(A1,B2).", $"\"{s}\" is not a valid formula. Formulas need English names and commas, e.g. =SUM(A1,B2)."), e);
            }
        }
        switch (Val.Open(v))
        {
            case null: c.Value = Blank.Value; break;
            case double d when double.IsFinite(d): c.Value = d; break;
            case bool b: c.Value = b; break;
            case DateTime t: c.Value = t; break;
            default: c.Value = Val.Raw(v); break;
        }
    }
    static int Col(Ctx c)
    {
        var t = c.Text("column").Trim();
        var n = int.TryParse(t, out var i) ? i : t.Length is > 0 and <= 3 && t.All(char.IsAsciiLetter) ? XLHelper.GetColumnNumberFromLetter(t.ToUpperInvariant()) : 0;
        return n is >= 1 and <= 16384 ? n : throw new FlowException(L.T($"„{t}“ ist keine Spalte. Beispiele: A, 3", $"\"{t}\" is not a column. Examples: A, 3"));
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
            if (c.Text("mode") == "new") { b = new XLWorkbook(); b.AddWorksheet(sh.Length > 0 ? sh : L.T("Tabelle1", "Sheet1")); }
            else
            {
                f = c.Path("file");
                if (!File.Exists(f)) throw new FlowException(L.T($"Datei nicht gefunden: {f}", $"File not found: {f}"));
                if (Path.GetExtension(f).ToLowerInvariant() is not (".xlsx" or ".xlsm" or ".xltx" or ".xltm")) throw new FlowException(L.T("Nur .xlsx- und .xlsm-Dateien werden unterstützt. Ältere .xls-Dateien bitte vorher umwandeln.", "Only .xlsx and .xlsm files are supported. Please convert older .xls files first."));
                var m = new MemoryStream();
                using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) s.CopyTo(m);
                m.Position = 0;
                try { b = new XLWorkbook(m); } catch (Exception e) when (e is not OutOfMemoryException) { throw new FlowException(L.T("Die Excel-Datei kann nicht gelesen werden: ", "The Excel file cannot be read: ") + e.Message, e); }
            }
            var x = new ExcelRef(b, f);
            c.Runner.Own(x); c.Out("Excel", x);
            x.Calc();
            if (f.Length > 0 && sh.Length > 0) x.Sheet = SheetOf(b, sh);
        });
        static void Save(ExcelRef x, string f)
        {
            if (f.Length == 0) throw new FlowException(L.T("Die Mappe ist neu und braucht einen Dateinamen.", "The workbook is new and needs a file name."));
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            try { x.Save(f); } catch (IOException e) { throw new FlowException(L.T($"„{f}“ ist gesperrt. Ist die Datei in Excel geöffnet?", $"\"{f}\" is locked. Is the file open in Excel?"), e); }
            x.FilePath = f;
        }
        g.Add("save", "Excel speichern", "Save Excel").E().P("file", "save", "Speichern unter (leer = gleiche Datei)", "Save as (empty = same file)").Do(c => Save(X(c), c.Text("file").Length > 0 ? c.Path("file") : X(c).FilePath));
        g.Add("close", "Excel schließen", "Close Excel").E().Bool("save", "Vorher speichern", "Save first").Do(async c => { var x = X(c); if (c.Bool("save")) Save(x, x.FilePath); await x.DisposeAsync(); });
        g.Add("read", "Aus Excel lesen", "Read from Excel worksheet").E().RangeOption(req: false).Bool("header", "Erste Zeile enthält Spaltennamen", "First line contains column names").Bool("text", "Als formatierten Text", "As formatted text").Out("ExcelData", "Daten", "Data").Do(c =>
        {
            if (c.Text("range").Trim().Length == 0 && X(c).Sheet.RangeUsed() is null) { c.Out("ExcelData", new Table()); return; }
            var x = X(c); var rg = Data(c); bool tx = c.Bool("text"), head = c.Bool("header"); x.Refresh();
            if (rg.RowCount() == 1 && rg.ColumnCount() == 1 && c.Text("range").Length > 0) { c.Out("ExcelData", Read(x, rg.FirstCell(), tx)); return; }
            var t = new Table();
            for (var i = 1; i <= rg.ColumnCount(); i++) t.AddColumn(t.UniqueName(head && Val.ToText(Read(x, rg.Cell(1, i), false)) is { Length: > 0 } n ? n : "Column" + i));
            for (var y = head ? 2 : 1; y <= rg.RowCount(); y++) { if (y % 500 == 0) c.Ct.ThrowIfCancellationRequested(); var yy = y; t.Rows.Add(Enumerable.Range(1, t.Columns.Count).Select(i => Read(x, rg.Cell(yy, i), tx)).ToList()); }
            c.Out("ExcelData", t);
        });
        g.Add("write", "In Excel schreiben", "Write to Excel worksheet").E().Multi("value", "Wert, Liste, Tabelle oder =Formel", "Value, list, table or =formula").Text("cell", "Ab Zelle", "Start at cell", true, "A1").Bool("header", "Spaltennamen mitschreiben (bei Tabellen)", "Include column names (tables)").Do(c =>
        {
            var o = Rng(c, "cell").FirstCell(); Edit(c);
            IXLCell At(int dy, int dx) => X(c).Sheet.Cell(o.Address.RowNumber + dy, o.Address.ColumnNumber + dx);
            switch (c.Value("value"))
            {
                case Table t:
                    var y = 0;
                    if (c.Bool("header")) { for (var i = 0; i < t.Columns.Count; i++) Put(At(0, i), t.Columns[i]); y = 1; }
                    foreach (var row in t.Rows) { for (var i = 0; i < row.Count; i++) Put(At(y, i), row[i]); y++; }
                    break;
                case TableRow tr: for (var i = 0; i < tr.Cells.Count; i++) Put(At(0, i), tr.Cells[i]); break;
                case List<object?> l: for (var i = 0; i < l.Count; i++) Put(At(i, 0), l[i]); break;
                case string s when Val.TryNum(s, out var n) && s == Val.NumText(n): Put(o, n); break;
                case var v: Put(o, v); break;
            }
        });
        g.Add("append", "Zeilen in Excel anhängen", "Append cells in Excel worksheet").E().Text("value", "Tabelle, Zeile oder Liste", "Table, row or list", true).Out("FirstRow", "Erste neue Zeile", "First new row").Do(c =>
        {
            var s = Edit(c).Sheet; var y = (s.LastRowUsed()?.RowNumber() ?? 0) + 1;
            c.Out("FirstRow", y);
            List<List<object?>> rows = c.Value("value") switch { Table t => t.Rows, TableRow t => [t.Cells], var v => [Val.ToList(v)] };
            foreach (var row in rows) { for (var i = 0; i < row.Count; i++) Put(s.Cell(y, i + 1), row[i]); y++; }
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
            var b = X(c).Book; var n = SheetName(c);
            X(c).Sheet = c.Text("at") == "start" ? b.AddWorksheet(n, 1) : b.AddWorksheet(n);
        });
        g.Add("renameSheet", "Blatt umbenennen", "Rename Excel worksheet").E().Text("sheet", "Blatt", "Sheet", true).Text("name", "Neuer Name", "New name", true).Do(c => { var s = SheetOf(c, "sheet"); s.Name = SheetName(c, s); });
        g.Add("copySheet", "Blatt kopieren", "Copy Excel worksheet").E().Text("sheet", "Blatt", "Sheet", true).Text("name", "Name der Kopie", "Name of the copy", true).Do(c => { SheetOf(c, "sheet").CopyTo(SheetName(c)); });
        g.Add("deleteSheet", "Blatt löschen", "Delete Excel worksheet").E().Text("sheet", "Blatt", "Sheet", true).Do(c =>
        {
            var x = X(c); var s = SheetOf(c, "sheet");
            if (x.Book.Worksheets.Count == 1) throw new FlowException(L.T("Das letzte Blatt kann nicht gelöscht werden.", "The last sheet cannot be deleted."));
            var act = s.Name == x.Sheet.Name; s.Delete(); if (act) x.Sheet = x.Book.Worksheets.First();
        });

        g.Add("insertRow", "Zeile in Excel einfügen", "Insert row to Excel worksheet").E().Num("row", "Vor Zeile", "Before row", "1").Do(c => { X(c).Sheet.Row(Row(c)).InsertRowsAbove(1); });
        g.Add("deleteRow", "Zeile in Excel löschen", "Delete row from Excel worksheet").E().Num("row", "Zeile", "Row", "1").Do(c => X(c).Sheet.Row(Row(c)).Delete());
        g.Add("insertColumn", "Spalte in Excel einfügen", "Insert column to Excel worksheet").E().Column().Do(c => { X(c).Sheet.Column(Col(c)).InsertColumnsBefore(1); });
        g.Add("deleteColumn", "Spalte in Excel löschen", "Delete column from Excel worksheet").E().Column().Do(c => X(c).Sheet.Column(Col(c)).Delete());
        g.Add("deleteCells", "Zellen in Excel löschen", "Delete from Excel worksheet").E().RangeOption().Enum("shift", "Zellen verschieben", "Shift cells", "up|Nach oben|Up", "left|Nach links|Left").Do(c => { Rng(c).Delete(c.Text("shift") == "up" ? XLShiftDeletedCells.ShiftCellsUp : XLShiftDeletedCells.ShiftCellsLeft); });
        g.Add("clear", "Zellen in Excel leeren", "Clear cells in Excel worksheet").E().RangeOption().Enum("what", "Leeren", "Clear", "contents|Nur Inhalt|Contents", "formats|Nur Formatierung|Formats", "all|Alles|All").Do(c => { Rng(c).Clear(c.Text("what") switch { "formats" => XLClearOptions.AllFormats, "all" => XLClearOptions.All, _ => XLClearOptions.Contents }); Edit(c); });
        g.Add("copy", "Zellen in Excel kopieren", "Copy and paste cells").E().RangeOption().Text("target", "Ab Zelle", "Paste at cell", true).Text("sheet", "Zielblatt (leer = aktives)", "Target sheet (empty = active)").Do(c => { var s = c.Text("sheet").Length > 0 ? SheetOf(c, "sheet") : X(c).Sheet; var from = Rng(c); var act = Edit(c).Sheet;
            X(c).Sheet = s;
            try { from.CopyTo(Rng(c, "target").FirstCell()); } finally { X(c).Sheet = act; } });
        g.Add("fill", "Zellen automatisch ausfüllen", "Auto fill cells").E().Text("source", "Ausgangszelle", "Source cell", true).RangeOption().Do(c =>
        {
            var s = Rng(c, "source").FirstCell(); var a = s.Address; Edit(c);
            foreach (var cell in Rng(c).Cells())
            {
                var b = cell.Address;
                if (b.RowNumber == a.RowNumber && b.ColumnNumber == a.ColumnNumber) continue;
                if (s.HasFormula) cell.FormulaR1C1 = s.FormulaR1C1;
                else if (s.Value.IsNumber) cell.Value = s.Value.GetNumber() + (b.RowNumber - a.RowNumber) + (b.ColumnNumber - a.ColumnNumber);
                else cell.Value = s.Value;
                cell.Style = s.Style;
            }
        });
        g.Add("find", "In Excel suchen oder ersetzen", "Find and replace cells").E().Text("find", "Suchen nach", "Text to find", true).Bool("whole", "Ganze Zelle", "Whole cell").Bool("matchCase", "Groß-/Kleinschreibung beachten", "Match case").Bool("replace", "Ersetzen", "Replace").Text("with", "Ersetzen durch", "Replace with", when: "replace=true").RangeOption(req: false).Out("Cells", "Gefundene Zellen", "Cells found").Do(c =>
        {
            var f = c.Text("find"); var cmp = c.Bool("matchCase") ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase; var hits = new List<object?>(); var x = X(c); x.Calc(); var cells = Rng(c).CellsUsed().ToList();
            if (!c.Bool("replace")) x.Need(cells);
            else if (cells.RemoveAll(cell => cell.NeedsRecalculation) is > 0 and var skipped) c.Log(L.T($"{skipped} Formeln lassen sich hier nicht berechnen und wurden nicht durchsucht.", $"{skipped} formulas cannot be calculated here and were not searched."), "warn");
            // Everything is read before the first replacement, which can outdate formulas further down.
            foreach (var (cell, v) in cells.Select(cell => (cell, Read(x, cell, false))).ToList())
            {
                var t = Val.ToText(v);
                if (c.Bool("whole") ? !t.Equals(f, cmp) : !t.Contains(f, cmp)) continue;
                hits.Add(cell.Address.ToString());
                if (c.Bool("replace") && !cell.HasFormula) Put(cell, Val.Replaced(v, c.Bool("whole") ? c.Value("with") : t.Replace(f, c.Text("with"), cmp)));
            }
            if (c.Bool("replace")) Edit(c);
            c.Out("Cells", hits);
        });
        g.Add("lookup", "Wert nachschlagen (SVERWEIS)", "Lookup range").E().Text("value", "Suchwert", "Lookup value", true).RangeOption(req: false).Num("column", "Rückgabe aus Spalte Nr. im Bereich", "Return from column no. in range", "2").Out("LookupResult", "Ergebnis", "Result").Out("Found", "Gefunden", "Found").Do(c =>
        {
            var v = c.Value("value"); var x = X(c); x.Refresh(); var hit = Data(c).Rows().FirstOrDefault(r => Val.AreEqual(Read(x, r.Cell(1), false), v, true));
            c.Out("LookupResult", hit is null ? "" : Read(x, hit.Cell(c.Int("column")), false)); c.Out("Found", hit is not null);
        });
        g.Add("sort", "Zellen in Excel sortieren", "Sort cells").E().RangeOption(req: false).Num("column", "Nach Spalte Nr. im Bereich", "By column no. in range", "1").Bool("desc", "Absteigend", "Descending").Bool("header", "Erste Zeile ist Überschrift", "First row is header", true).Do(c =>
        {
            var x = Data(c); Edit(c).Calc();
            if (c.Bool("header")) { if (x.RowCount() < 3) return; x = X(c).Sheet.Range(x.Cell(2, 1), x.LastCell()); }
            X(c).Need(x.Column(c.Int("column")).Cells());
            x.Sort(c.Int("column"), c.Bool("desc") ? XLSortOrder.Descending : XLSortOrder.Ascending); Edit(c);
        });
        g.Add("filter", "Zellen in Excel filtern", "Filter cells").E().RangeOption(req: false).Num("column", "Spalte Nr. im Bereich", "Column no. in range", "1").Enum("op", "Vergleich", "Operator", "eq|ist gleich|equals", "ne|ist nicht gleich|does not equal", "gt|ist größer als|is greater than", "lt|ist kleiner als|is less than", "contains|enthält|contains", "starts|beginnt mit|starts with").Text("value", "Wert", "Value", true).Do(c =>
        {
            X(c).Calc(); X(c).Need(Data(c).Column(c.Int("column")).Cells());
            var f = Rng(c).SetAutoFilter().Column(c.Int("column")); var t = c.Text("value"); var num = Val.TryNum(t, out var n);
            switch (c.Text("op"))
            {
                case "ne": if (num) f.NotEqualTo(n); else f.NotEqualTo(t); break;
                case "gt": f.GreaterThan(c.Num("value")); break;
                case "lt": f.LessThan(c.Num("value")); break;
                case "contains": f.Contains(t); break;
                case "starts": f.BeginsWith(t); break;
                default: if (num) f.EqualTo(n); else f.EqualTo(t); break;
            }
        });
        g.Add("clearFilter", "Filter in Excel aufheben", "Clear filters").E().Do(c => { var s = X(c).Sheet; if (s.AutoFilter.IsEnabled) s.AutoFilter.Clear(); foreach (var row in s.RowsUsed(XLCellsUsedOptions.All)) row.Unhide(); });
        g.Add("format", "Zellen formatieren", "Format cells").E().RangeOption().Text("fill", "Füllfarbe, z. B. #FFF2CC", "Fill color, e.g. #FFF2CC").Text("color", "Schriftfarbe", "Font color").Bool("bold", "Fett", "Bold").Text("number", "Zahlenformat, z. B. #,##0.00", "Number format, e.g. #,##0.00").Find("farbe color").Do(c =>
        {
            var s = Rng(c).Style;
            if (c.Text("fill") is { Length: > 0 } f) s.Fill.BackgroundColor = Color(f);
            if (c.Text("color") is { Length: > 0 } k) s.Font.FontColor = Color(k);
            if (c.Bool("bold")) s.Font.Bold = true;
            if (c.Text("number") is { Length: > 0 } n) s.NumberFormat.Format = n;
        });
        g.Add("resize", "Spalten oder Zeilen anpassen", "Resize columns or rows").E().Enum("what", "Anpassen", "Resize", "columns|Spalten|Columns", "rows|Zeilen|Rows").Num("size", "Größe (leer = automatisch)", "Size (empty = automatic)", req: false).RangeOption(req: false).Do(c =>
        {
            var s = X(c).Sheet; var a = Rng(c).RangeAddress; var z = c.NumOr("size");
            if (c.Text("what") == "columns") { var k = s.Columns(a.FirstAddress.ColumnNumber, a.LastAddress.ColumnNumber); if (z is { } w) k.Width = w; else X(c).Keep(() => k.AdjustToContents()); }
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
