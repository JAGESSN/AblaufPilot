using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Writer;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace AblaufPilot.Actions;

/// <summary>Windows' own text recognition. Runs locally, nothing leaves the computer.</summary>
public static class Ocr
{
    public sealed record Word(string Text, Rectangle Box, int Line);

    static OcrEngine Engine(string lang)
    {
        var e = lang.Length > 0 && Language.IsWellFormed(lang) ? OcrEngine.TryCreateFromLanguage(new Language(lang)) : lang.Length > 0 ? null : OcrEngine.TryCreateFromUserProfileLanguages();
        if (e is not null) return e;
        var have = string.Join(", ", OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag));
        if (have.Length == 0) have = L.T("keins", "none");
        if (lang.Length == 0) throw new FlowException(L.T($"Für die Sprachen deines Windows ist keine Texterkennung installiert. Füge in den Windows-Einstellungen unter „Zeit und Sprache“ eine Sprache mit Texterkennung hinzu. Vorhanden: {have}", $"No text recognition is installed for your Windows languages. Add a language with text recognition in the Windows settings under \"Time & language\". Available: {have}"));
        throw new FlowException(L.T($"Für die Texterkennung fehlt das Windows-Sprachpaket „{lang}“. Vorhanden: {have}", $"The Windows language pack \"{lang}\" for text recognition is missing. Available: {have}"));
    }

    public static async Task<List<Word>> Read(Bitmap src, string lang = "")
    {
        var engine = Engine(lang);
        // Small screen text is recognised far better when enlarged.
        var max = (double)OcrEngine.MaxImageDimension;
        var scale = Math.Min(2, max / Math.Max(src.Width, src.Height));
        using var b = new Bitmap(Math.Max(40, (int)(src.Width * scale)), Math.Max(40, (int)(src.Height * scale)), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
        {
            g.Clear(System.Drawing.Color.White);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, 0, 0, (int)(src.Width * scale), (int)(src.Height * scale));
        }
        var d = b.LockBits(new(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        var bytes = new byte[b.Width * b.Height * 4];
        try { for (var y = 0; y < b.Height; y++) System.Runtime.InteropServices.Marshal.Copy(d.Scan0 + y * d.Stride, bytes, y * b.Width * 4, b.Width * 4); }
        finally { b.UnlockBits(d); }
        using var sb = SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(), BitmapPixelFormat.Bgra8, b.Width, b.Height, BitmapAlphaMode.Premultiplied);
        var res = await engine.RecognizeAsync(sb);
        return res.Lines.SelectMany((l, i) => l.Words.Select(w => new Word(w.Text, new((int)(w.BoundingRect.X / scale), (int)(w.BoundingRect.Y / scale), (int)(w.BoundingRect.Width / scale), (int)(w.BoundingRect.Height / scale)), i))).ToList();
    }

    public static string Join(IEnumerable<Word> words) => string.Join("\n", words.GroupBy(w => w.Line).Select(l => string.Join(" ", l.Select(w => w.Text))));

    static string Norm(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Ignores spaces, punctuation and case, because recognition often gets those wrong.</summary>
    public static Rectangle? Find(List<Word> words, string text)
    {
        // Signs alone are compared as they are.
        Func<string, string> norm = Norm(text).Length > 0 ? Norm : s => string.Concat(s.Where(x => !char.IsWhiteSpace(x)));
        var want = norm(text);
        if (want.Length == 0) throw new FlowException(L.T("Der gesuchte Text besteht nur aus Leerzeichen.", "The text to find consists of spaces only."));
        foreach (var line in words.GroupBy(w => w.Line).Select(g => g.ToList()))
            for (var i = 0; i < line.Count; i++)
            {
                var sb = "";
                for (var j = i; j < line.Count; j++)
                {
                    sb += norm(line[j].Text);
                    if (!sb.Contains(want)) continue;
                    var from = i;
                    while (from < j && string.Concat(line.Skip(from + 1).Take(j - from).Select(w => norm(w.Text))).Contains(want)) from++;
                    return line.Skip(from).Take(j - from + 1).Select(w => w.Box).Aggregate(Rectangle.Union);
                }
            }
        return null;
    }

    public static async Task<Rectangle?> FindOnScreen(string text, string lang = "", Rectangle? area = null)
    {
        var a = area ?? Native.Screen;
        using var b = Native.Capture(a);
        if (Find(await Read(b, lang), text) is not { } r) return null;
        r.Offset(a.Location);
        return r;
    }
}

static class DocumentActions
{
    static List<int> Pages(string spec, int count)
    {
        if (spec.Trim().Length == 0) return Enumerable.Range(1, count).ToList();
        var res = new List<int>();
        foreach (var part in spec.Split(',', ';').Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            var ab = part.Split('-');
            if (!int.TryParse(ab[0], out var a) || ab.Length > 2) throw Bad();
            var b = a;
            if (ab.Length == 2) { if (ab[1].Trim().Length == 0) b = count; else if (!int.TryParse(ab[1], out b)) throw Bad(); }
            if (a < 1 || b < a || b > count) throw new FlowException(L.T($"Seite „{part}“ gibt es nicht. Das PDF hat {count} Seiten.", $"Page \"{part}\" does not exist. The PDF has {count} pages."));
            res.AddRange(Enumerable.Range(a, b - a + 1));
            FlowException Bad() => new(L.T($"Seitenangabe „{part}“ ist ungültig. Beispiel: 1-3, 5", $"Page range \"{part}\" is invalid. Example: 1-3, 5"));
        }
        return res;
    }
    static ActionDef Pdf(this ActionDef a) => a.P("file", "file", "PDF-Datei", "PDF file", true).Text("pages", "Seiten, z. B. 1-3, 5 (leer = alle)", "Pages, e.g. 1-3, 5 (empty = all)").Text("password", "Kennwort (optional)", "Password (optional)");

    static UglyToad.PdfPig.PdfDocument Open(Ctx c) => Open(c.Path("file"), c.Text("password"));
    static UglyToad.PdfPig.PdfDocument Open(string f, string password)
    {
        using var s = TextActions.Open(f); using var m = new MemoryStream(); s.CopyTo(m);
        try { return UglyToad.PdfPig.PdfDocument.Open(m.ToArray(), new ParsingOptions { Password = password, UseLenientParsing = true }); }
        catch (UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException e) { throw new FlowException(L.T($"Das PDF ist geschützt. Das Kennwort fehlt oder ist falsch: {f}", $"The PDF is protected. The password is missing or wrong: {f}"), e); }
        catch (UglyToad.PdfPig.Core.PdfDocumentFormatException e) { throw new FlowException(L.T($"Die Datei ist kein lesbares PDF: {f}", $"The file is not a readable PDF: {f}"), e); }
    }

    /// <summary>Finds runs of lines that split into the same kind of columns. Good for simple tables, not for nested ones.</summary>
    static List<Table> Tables(Page page, bool header)
    {
        var words = page.GetWords().Where(w => w.Text.Trim().Length > 0).OrderByDescending(w => w.BoundingBox.Bottom).ToList();
        var lines = new List<List<UglyToad.PdfPig.Content.Word>>();
        foreach (var w in words)
        {
            var h = Math.Max(4, w.BoundingBox.Height);
            if (lines.Count > 0 && Math.Abs(lines[^1][0].BoundingBox.Bottom - w.BoundingBox.Bottom) < h * 0.6) lines[^1].Add(w); else lines.Add([w]);
        }
        var split = lines.Select(l =>
        {
            var cells = new List<(double L, double R, string T)>();
            foreach (var w in l.OrderBy(x => x.BoundingBox.Left))
            {
                var b = w.BoundingBox;
                var gap = Math.Max(6, w.Letters.Average(x => x.PointSize) * 0.9);
                if (cells.Count > 0 && b.Left - cells[^1].R < gap) cells[^1] = (cells[^1].L, b.Right, cells[^1].T + " " + w.Text); else cells.Add((b.Left, b.Right, w.Text));
            }
            return cells;
        }).ToList();
        var res = new List<Table>();
        for (var i = 0; i < split.Count; i++)
        {
            if (split[i].Count < 2) continue;
            var j = i;
            while (j < split.Count && split[j].Count >= 2) j++;
            if (j - i < 2) { i = j; continue; }
            var block = split.GetRange(i, j - i);
            // Columns are the merged horizontal extents of all cells in the block.
            var cols = new List<(double L, double R)>();
            foreach (var cell in block.SelectMany(x => x).OrderBy(x => x.L))
                if (cols.Count > 0 && cell.L <= cols[^1].R) cols[^1] = (cols[^1].L, Math.Max(cols[^1].R, cell.R)); else cols.Add((cell.L, cell.R));
            i = j;
            if (cols.Count < 2) continue;
            var rows = block.Select(r => cols.Select(k => (object?)string.Join(" ", r.Where(x => x.L >= k.L && x.L <= k.R).Select(x => x.T))).ToList()).ToList();
            var t = new Table();
            for (var n = 0; n < cols.Count; n++) t.AddColumn(t.UniqueName(header && Val.ToText(rows[0][n]) is { Length: > 0 } s ? s : "Column" + (n + 1)));
            foreach (var r in rows.Skip(header ? 1 : 0)) t.AddRow(r);
            res.Add(t);
        }
        return res;
    }

    /// <summary>A JPEG can be packed once more, e.g. [FlateDecode DCTDecode]. Everything before the JPEG is undone here.</summary>
    static byte[] Unpacked(IPdfImage img)
    {
        var raw = img.RawBytes.ToArray(); var all = UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance;
        try
        {
            var f = all.GetFilters(img.ImageDictionary);
            if (f.Count > 1 && f[^1] is UglyToad.PdfPig.Filters.DctDecodeFilter) for (var i = 0; i < f.Count - 1; i++) raw = f[i].Decode(raw, img.ImageDictionary, all, i).ToArray();
        }
        catch (Exception) { } // unreadable: counted as skipped by the caller
        return raw;
    }

    // The builder copies pages, not the form of the document.
    static void WarnForm(Ctx c, UglyToad.PdfPig.PdfDocument d, string f)
    {
        bool form; try { form = d.TryGetForm(out var x) && x.Fields.Count > 0; } catch (Exception) { return; } // unreadable form, nothing to lose
        if (form) c.Log(L.T($"Formularfelder lassen sich im neuen PDF nicht mehr ausfüllen: {f}", $"Form fields can no longer be filled in in the new PDF: {f}"), "warn");
    }

    static void Save(PdfDocumentBuilder b, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, b.Build());
    }

    public static void Register(Registry r)
    {
        var g = r.Group("pdf", "PDF", "PDF", "file-text");
        g.Add("text", "Text aus PDF lesen", "Extract text from PDF").Pdf().Out("ExtractedPDFText", "Text", "Text").Do(c =>
        {
            using var d = Open(c); var sb = new StringBuilder();
            foreach (var n in Pages(c.Text("pages"), d.NumberOfPages)) { c.Ct.ThrowIfCancellationRequested(); if (sb.Length > 0) sb.Append("\n\n"); sb.Append(ContentOrderTextExtractor.GetText(d.GetPage(n)).ReplaceLineEndings("\n").Trim()); }
            if (sb.ToString().Trim().Length == 0) c.Log(L.T("Das PDF enthält keinen Text, vermutlich ist es ein Scan. Die Bilder lassen sich entnehmen und per OCR lesen.", "The PDF contains no text, it is probably a scan. You can extract the images and read them with OCR."), "warn");
            c.Out("ExtractedPDFText", sb.ToString());
        });
        g.Add("tables", "Tabellen aus PDF lesen", "Extract tables from PDF").Pdf().Bool("header", "Erste Zeile enthält Spaltennamen", "First line contains column names", true).Out("ExtractedPDFTables", "Tabellen", "Tables").Do(c =>
        {
            using var d = Open(c);
            c.Out("ExtractedPDFTables", Pages(c.Text("pages"), d.NumberOfPages).SelectMany(n => Tables(d.GetPage(n), c.Bool("header"))).ToList<object?>());
        });
        g.Add("images", "Bilder aus PDF entnehmen", "Extract images from PDF").Pdf().P("folder", "folder", "Zielordner", "Target folder", true).Text("prefix", "Namensanfang", "Name prefix", true, "Bild").Out("Images", "Bilddateien", "Image files").Do(c =>
        {
            var pre = c.Text("prefix");
            if (pre.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new FlowException(L.T($"„{pre}“ ist kein gültiger Name. Nicht erlaubt sind \\ / : * ? \" < > |", $"\"{pre}\" is not a valid name. Not allowed: \\ / : * ? \" < > |"));
            using var d = Open(c); var res = new List<object?>(); var dir = c.Path("folder"); int skipped = 0, no = 0;
            Directory.CreateDirectory(dir);
            foreach (var n in Pages(c.Text("pages"), d.NumberOfPages))
                foreach (var img in d.GetPage(n).GetImages())
                {
                    c.Ct.ThrowIfCancellationRequested();
                    byte[]? data = null; var ext = ".png";
                    var raw = Unpacked(img);
                    if (raw.Length > 3 && raw[0] == 0xFF && raw[1] == 0xD8) { data = raw; ext = ".jpg"; }
                    else if (img.TryGetPng(out var png)) data = png;
                    if (data is null) { skipped++; continue; }
                    string f;
                    do f = Path.Combine(dir, $"{pre}_{++no}"); while (Path.Exists(f + ".jpg") || Path.Exists(f + ".png"));
                    f += ext;
                    File.WriteAllBytes(f, data); res.Add(new FileItem(f));
                }
            if (skipped > 0) c.Log(L.T($"{skipped} Bilder haben ein nicht unterstütztes Format und wurden ausgelassen.", $"{skipped} images have an unsupported format and were skipped."), "warn");
            c.Out("Images", res);
        });
        g.Add("extract", "Seiten in neues PDF übernehmen", "Extract PDF file pages to new PDF file").Pdf().P("target", "save", "Neue PDF-Datei", "New PDF file", true).Find("split teilen").Do(c =>
        {
            using var s = Open(c); using var b = new PdfDocumentBuilder(); WarnForm(c, s, c.Path("file"));
            foreach (var n in Pages(c.Text("pages"), s.NumberOfPages)) b.AddPage(s, n);
            Save(b, c.Path("target"));
        });
        g.Add("merge", "PDFs zusammenfügen", "Merge PDF files").Multi("files", "PDF-Dateien (Liste oder eine je Zeile)", "PDF files (list or one per line)", true).P("target", "save", "Neue PDF-Datei", "New PDF file", true).Text("password", "Kennwort für geschützte PDFs (optional)", "Password for protected PDFs (optional)").Do(c =>
        {
            using var b = new PdfDocumentBuilder();
            var root = c.Runner.Host.FlowDir(c.Runner.Flow.Name);
            var v = c.Value("files");
            var files = v is string s ? s.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : Val.ToList(v).Select(Val.ToText).ToArray();
            if (files.Length == 0) throw new FlowException(L.T("Es wurden keine PDF-Dateien angegeben.", "No PDF files were given."));
            // The builder reads page contents lazily, so the sources stay open until it is saved.
            var open = new List<UglyToad.PdfPig.PdfDocument>();
            try
            {
                foreach (var f in files) { c.Ct.ThrowIfCancellationRequested(); var d = Open(Path.GetFullPath(Environment.ExpandEnvironmentVariables(f.Trim().Trim('"')), root), c.Text("password")); open.Add(d); WarnForm(c, d, f); for (var n = 1; n <= d.NumberOfPages; n++) b.AddPage(d, n); }
                Save(b, c.Path("target"));
            }
            finally { open.ForEach(d => d.Dispose()); }
        });

        g = r.Group("ocr", "Texterkennung (OCR)", "OCR", "scan-text");
        string[] src = ["screen|Ganzer Bildschirm|Entire screen", "window|Aktives Fenster|Foreground window", "area|Bildschirmbereich|Screen area", "file|Bilddatei|Image file"];
        ActionDef Src(ActionDef a, bool file) => a.Enum("source", "Quelle", "Source", file ? src : src[..3]).Text("area", "Bereich: X, Y, Breite, Höhe", "Area: X, Y, width, height", true, when: "source=area").Text("lang", "Sprache, z. B. de-DE (leer = Windows)", "Language, e.g. de-DE (empty = Windows)");
        static Rectangle Area(Ctx c)
        {
            switch (c.Text("source"))
            {
                case "window": return Rectangle.Intersect(Native.Screen, WindowRef.From(Native.GetForegroundWindow()).Bounds);
                case "area":
                    var n = c.Text("area").Split(',', ';').Select(x => (int)Val.ToNum(x.Trim())).ToArray();
                    return n.Length == 4 ? new(n[0], n[1], n[2], n[3]) : throw new FlowException(L.T("Der Bereich braucht vier Zahlen: X, Y, Breite, Höhe", "The area needs four numbers: X, Y, width, height"));
                default: return Native.Screen;
            }
        }
        // Phones store photos as the sensor sees them and only note how to turn them.
        static Bitmap? Upright(Bitmap b)
        {
            if (!b.PropertyIdList.Contains(0x0112) || b.GetPropertyItem(0x0112)?.Value is not [> 1 and <= 8 and var o, ..]) return null;
            var p = new Bitmap(b); // turning the original would lose its other pages
            p.RotateFlip(o switch { 2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone, 4 => RotateFlipType.Rotate180FlipX, 5 => RotateFlipType.Rotate90FlipX, 6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX, _ => RotateFlipType.Rotate270FlipNone });
            return p;
        }
        Src(g.Add("text", "Text per OCR lesen", "Extract text with OCR"), true).P("file", "image", "Bilddatei", "Image file", true, when: "source=file").Out("OcrText", "Text", "Text").Do(async c =>
        {
            Bitmap b;
            using var s = c.Text("source") == "file" ? TextActions.Open(c.Path("file")) : null;
            if (s is null) b = Native.Capture(Area(c));
            else try { b = new Bitmap(s); } catch (ArgumentException e) { throw new FlowException(L.T("Die Bilddatei kann nicht gelesen werden.", "The image file cannot be read."), e); }
            using (b)
            {
                var pages = b.FrameDimensionsList.Contains(FrameDimension.Page.Guid) ? b.GetFrameCount(FrameDimension.Page) : 1; var res = new List<string>();
                for (var i = 0; i < pages; i++)
                {
                    c.Ct.ThrowIfCancellationRequested();
                    if (pages > 1) b.SelectActiveFrame(FrameDimension.Page, i);
                    using var p = Upright(b);
                    res.Add(Ocr.Join(await Ocr.Read(p ?? b, c.Text("lang"))));
                }
                c.Out("OcrText", string.Join("\n\n", res.Where(x => x.Length > 0)));
            }
        });
        string[] st = ["exists|Vorhanden ist|Exists", "missing|Nicht vorhanden ist|Does not exist"];
        static async Task<bool> Has(Ctx c)
        {
            var hit = await Ocr.FindOnScreen(c.Text("text"), c.Text("lang"), Area(c));
            return hit is not null == (c.Text("state") == "exists");
        }
        Src(g.Add("if", "Wenn Text auf dem Bildschirm", "If text on screen (OCR)", Shape.If).Text("text", "Text", "Text", true).Enum("state", "Prüfen, ob er", "Check if it", st), false).If(Has);
        Src(g.Add("wait", "Auf Text auf dem Bildschirm warten", "Wait for text on screen (OCR)").Text("text", "Text", "Text", true).Enum("state", "Bis er", "Until it", st), false).Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30").Do(c => c.WaitFor(() => Has(c), c.Num("timeout"), 500));
    }
}
