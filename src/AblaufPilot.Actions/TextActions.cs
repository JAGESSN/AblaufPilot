using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;

using Group = AblaufPilot.Core.Group;

namespace AblaufPilot.Actions;

static class TextActions
{
    static readonly TimeSpan RxTime = TimeSpan.FromSeconds(10);
    static CultureInfo Culture(Ctx c) => CultureInfo.GetCultureInfo(c.Text("culture") switch { "en" => "en-US", "inv" => "", _ => "de-DE" });
    static ActionDef Notation(this ActionDef a) => a.Enum("culture", "Schreibweise", "Notation", "de|Deutsch (1.234,56)|German (1.234,56)", "en|Englisch (1,234.56)|English (1,234.56)", "inv|Neutral (1234.56)|Neutral (1234.56)");

    static readonly Regex Iban = new(@"\b[A-Z]{2}\d{2}( ?[A-Z0-9]{4}){2,7}( ?[A-Z0-9]{1,4})?\b", RegexOptions.None, RxTime), IbanNext = new(@"\G [A-Z]{2}\d{2}", RegexOptions.None, RxTime);
    /// <summary>The pattern runs on into the next word, so the check digits decide where an IBAN ends.</summary>
    static List<string> Ibans(string t)
    {
        var l = new List<string>();
        for (var m = Iban.Match(t); m.Success;)
        {
            var end = IbanEnd(t, m);
            if (end == 0)
            {
                // Mistyped or something else. It must not swallow a good one behind it.
                end = m.Index + m.Length;
                var good = Iban.Match(t, m.Index + 1);
                while (good.Success && good.Index < end && IbanEnd(t, good) == 0) good = Iban.Match(t, good.Index + 1);
                if (good.Success && good.Index < end)
                {
                    if (Iban.Match(t[..good.Index].TrimEnd(), m.Index) is { Success: true } bad) l.Add(bad.Value);
                    m = good;
                    continue;
                }
            }
            l.Add(t[m.Index..end]);
            m = Iban.Match(t, end);
        }
        return l;
    }
    /// <summary>0 when no length is valid. One length in 97 fits by chance, so an end right before the next IBAN counts most, then the longest.</summary>
    static int IbanEnd(string t, Match m)
    {
        var best = 0;
        for (var e = m.Index + m.Length; e >= m.Index + 15; e--)
        {
            if (t[e - 1] == ' ' || e < t.Length && char.IsLetterOrDigit(t[e])) continue;
            var s = t[m.Index..e].Replace(" ", "");
            if (s.Length is < 15 or > 34 || (s[4..] + s[..4]).Aggregate(0, (r, x) => (x <= '9' ? r * 10 + x - '0' : r * 100 + x - 'A' + 10) % 97) != 1) continue;
            if (IbanNext.IsMatch(t, e)) return e;
            if (best == 0) best = e;
        }
        return best;
    }

    static double Number(Ctx c)
    {
        var t = c.Text("text").Trim(); var f = Culture(c).NumberFormat;
        // .NET skips thousands separators wherever they are, so 12.5 would become 125 in German.
        var whole = Regex.Match(t, @"\d[\d.,]*").Value.Split(f.NumberDecimalSeparator)[0];
        var grouped = !whole.Contains(f.NumberGroupSeparator) || Regex.IsMatch(whole, $@"^[1-9]\d{{0,2}}({Regex.Escape(f.NumberGroupSeparator)}\d{{3}})+$");
        return grouped && double.TryParse(t, NumberStyles.Any, f, out var d) && double.IsFinite(d) ? d
            : throw new FlowException(L.T($"„{Val.Short(c.Value("text"))}“ ist keine Zahl in der gewählten Schreibweise.", $"\"{Val.Short(c.Value("text"))}\" is not a number in the chosen notation."));
    }

    public static void Register(Registry r)
    {
        var g = r.Group("text", "Text", "Text", "type");
        ActionDef T(string id, string de, string en) => g.Add(id, de, en).Multi("text", "Text", "Text", id != "append");
        T("append", "Zeile anhängen", "Append line to text").Text("line", "Neue Zeile", "New line").Out("Result", "Text", "Text").Do(c => { var t = c.Text("text"); c.Out("Result", t.Length == 0 ? c.Text("line") : t + Environment.NewLine + c.Text("line")); });
        T("sub", "Teiltext lesen", "Get subtext").Num("start", "Ab Position (ab 0)", "Start index (from 0)", "0").Num("length", "Länge (leer = bis Ende)", "Length (empty = to end)", req: false).Out("Subtext", "Teiltext", "Subtext").Do(c =>
        {
            var t = c.Text("text"); var s = Math.Clamp(c.Int("start"), 0, t.Length);
            var e = c.NumOr("length") is { } n ? s + Math.Clamp((int)n, 0, t.Length - s) : t.Length;
            c.Out("Subtext", t[Val.Cut(t, s)..Val.Cut(t, e)]);
        });
        T("crop", "Text zuschneiden", "Crop text").Enum("mode", "Bereich", "Mode", "between|Zwischen zwei Markierungen|Between two flags", "before|Vor der Markierung|Before the flag", "after|Nach der Markierung|After the flag")
            .Text("start", "Startmarkierung", "Start flag", true, when: "mode=between|after").Text("end", "Endmarkierung", "End flag", true, when: "mode=between|before").Out("CroppedText", "Text", "Text").Out("IsFlagFound", "Gefunden", "Found").Do(c =>
            {
                var t = c.Text("text"); var m = c.Text("mode");
                int a = 0, b = t.Length;
                if (m != "before") { a = t.IndexOf(c.Text("start"), StringComparison.Ordinal); if (a >= 0) a += c.Text("start").Length; }
                if (a >= 0 && m != "after") b = t.IndexOf(c.Text("end"), a, StringComparison.Ordinal);
                var ok = a >= 0 && b >= 0;
                c.Out("CroppedText", ok ? t[a..b] : ""); c.Out("IsFlagFound", ok);
            });
        T("pad", "Text auffüllen", "Pad text").Enum("side", "Seite", "Side", "left|Links|Left", "right|Rechts|Right").Text("char", "Zeichen", "Character", true, "0").Num("length", "Gesamtlänge", "Total length", "10").Out("PaddedText", "Text", "Text")
            .Do(c => { var t = c.Text("text"); var ch = StringInfo.GetNextTextElement(c.Text("char")); var fill = new StringBuilder().Insert(0, ch, Math.Max(0, Math.Clamp(c.Int("length"), 0, 1_000_000) - t.Length)).ToString(); c.Out("PaddedText", c.Text("side") == "left" ? fill + t : t + fill); });
        T("trim", "Leerzeichen entfernen", "Trim text").Enum("side", "Wo", "Where", "both|Beidseitig|Both ends", "start|Am Anfang|Start", "end|Am Ende|End").Out("TrimmedText", "Text", "Text")
            .Do(c => { var t = c.Text("text"); c.Out("TrimmedText", c.Text("side") switch { "start" => t.TrimStart(), "end" => t.TrimEnd(), _ => t.Trim() }); });
        T("reverse", "Text umkehren", "Reverse text").Out("ReversedText", "Text", "Text").Do(c => { var i = StringInfo.GetTextElementEnumerator(c.Text("text")); var l = new List<string>(); while (i.MoveNext()) l.Add(i.GetTextElement()); l.Reverse(); c.Out("ReversedText", string.Concat(l)); });
        T("case", "Groß-/Kleinschreibung ändern", "Change text case").Enum("to", "In", "To", "upper|GROSSBUCHSTABEN|UPPER CASE", "lower|kleinbuchstaben|lower case", "title|Jedes Wort Groß|Title Case", "sentence|Satzanfang groß|Sentence case").Out("TextWithNewCase", "Text", "Text").Do(c =>
        {
            var t = c.Text("text"); var ci = CultureInfo.CurrentCulture;
            c.Out("TextWithNewCase", c.Text("to") switch { "upper" => t.ToUpper(ci), "lower" => t.ToLower(ci), "title" => ci.TextInfo.ToTitleCase(t.ToLower(ci)), _ => Regex.Replace(t.ToLower(ci), @"(^|[.!?]\s+)(\p{L})", m => m.Value.ToUpper(ci)) });
        });
        T("toNumber", "Text in Zahl umwandeln", "Convert text to number").Notation().Out("TextAsNumber", "Zahl", "Number").Do(c => c.Out("TextAsNumber", c.Value("text") switch { double n => n, SecretText => new SecretText(Number(c)), _ => Number(c) }));
        g.Add("fromNumber", "Zahl in Text umwandeln", "Convert number to text").Num("number", "Zahl", "Number").Num("decimals", "Nachkommastellen", "Decimal places", "2").Bool("group", "Tausendertrennzeichen", "Thousands separator", true, when: "culture=de|en").Notation().Out("FormattedNumber", "Text", "Text")
            .Do(c => c.Out("FormattedNumber", Val.Show(c.Num("number"), (c.Bool("group") && c.Text("culture") != "inv" ? "N" : "F") + Math.Clamp(c.Int("decimals"), 0, 20), Culture(c))));
        T("toDate", "Text in Datum umwandeln", "Convert text to datetime").Text("format", "Format (leer = automatisch)", "Format (empty = automatic)").Out("TextAsDateTime", "Datum", "Datetime").Do(c =>
        {
            var f = c.Text("format"); var t = Val.Plain(c.Text("text")).Trim(); var shown = Val.Short(c.Value("text"));
            if (f.Length == 0)
            {
                try { c.Out("TextAsDateTime", Val.ToDate(t)); return; }
                catch (FlowException) { throw new FlowException(L.T($"„{shown}“ ist kein Datum.", $"\"{shown}\" is not a date.")); }
            }
            bool ok; DateTime d;
            try { ok = DateTime.TryParseExact(t, f, CultureInfo.CurrentCulture, DateTimeStyles.None, out d) || DateTime.TryParseExact(t, f, CultureInfo.GetCultureInfo(L.Lang), DateTimeStyles.None, out d); }
            catch (FormatException e) { throw new FlowException(L.T($"„{f}“ ist kein gültiges Format. Beispiel: dd.MM.yyyy", $"\"{f}\" is not a valid format. Example: yyyy-MM-dd"), e); }
            c.Out("TextAsDateTime", ok ? d : throw new FlowException(L.T($"„{shown}“ passt nicht zum Format „{f}“.", $"\"{shown}\" does not match the format \"{f}\".")));
        });
        g.Add("fromDate", "Datum in Text umwandeln", "Convert datetime to text").Text("date", "Datum", "Datetime", true).Text("format", "Format", "Format", true, "dd.MM.yyyy HH:mm").Out("FormattedDateTime", "Text", "Text").Do(c => c.Out("FormattedDateTime", Functions.Format(c.Date("date"), c.Text("format"))));
        g.Add("random", "Zufallstext erzeugen", "Create random text").Num("length", "Länge", "Length", "12").Bool("upper", "Großbuchstaben", "Uppercase", true).Bool("lower", "Kleinbuchstaben", "Lowercase", true).Bool("digits", "Ziffern", "Digits", true).Bool("symbols", "Sonderzeichen", "Symbols").Out("RandomText", "Text", "Text").Do(c =>
        {
            var set = (c.Bool("upper") ? "ABCDEFGHJKLMNPQRSTUVWXYZ" : "") + (c.Bool("lower") ? "abcdefghijkmnpqrstuvwxyz" : "") + (c.Bool("digits") ? "23456789" : "") + (c.Bool("symbols") ? "!#$&*+-=?@_" : "");
            if (set.Length == 0) throw new FlowException(L.T("Mindestens eine Zeichenart auswählen.", "Choose at least one kind of character."));
            c.Out("RandomText", RandomNumberGenerator.GetString(set, Math.Clamp(c.Int("length"), 1, 100_000)));
        });
        g.Add("join", "Liste zu Text verbinden", "Join text").Text("list", "Liste", "List", true).Sep().Out("JoinedText", "Text", "Text").Do(c => c.Out("JoinedText", string.Join(SepOf(c), c.List("list").Select(Val.Raw))));
        T("split", "Text aufteilen", "Split text").Sep().Bool("regex", "Trennzeichen ist Regex", "Separator is a regex", when: "separator=custom").Bool("skipEmpty", "Leere Teile weglassen", "Skip empty parts").Out("TextList", "Liste", "List").Do(c =>
        {
            var t = c.Text("text"); var s = SepOf(c);
            IEnumerable<string> p = c.Text("separator") == "newline" ? t.ReplaceLineEndings("\n").Split('\n') : c.Text("separator") == "custom" && c.Bool("regex") ? Regex.Split(t, s, RegexOptions.None, RxTime) : t.Split(s);
            if (c.Bool("skipEmpty")) p = p.Where(x => x.Length > 0);
            c.Out("TextList", p.ToList());
        });
        T("parse", "Text durchsuchen", "Parse text").Text("find", "Suchen nach", "Text to find", true).Bool("regex", "Regulärer Ausdruck", "Regular expression").Bool("ignoreCase", "Groß-/Kleinschreibung ignorieren", "Ignore case").Out("Position", "Erste Position (-1 = keine)", "First position (-1 = none)").Out("Match", "Erster Treffer", "First match").Out("Matches", "Alle Treffer", "All matches").Find("regex suchen finden").Do(c =>
        {
            var m = Regex.Matches(c.Text("text"), c.Bool("regex") ? c.Text("find") : Regex.Escape(c.Text("find")), c.Bool("ignoreCase") ? RegexOptions.IgnoreCase : RegexOptions.None, RxTime);
            c.Out("Position", m.Count > 0 ? m[0].Index : -1); c.Out("Match", m.Count > 0 ? m[0].Value : ""); c.Out("Matches", m.Select(x => x.Value).ToList());
        });
        T("replace", "Text ersetzen", "Replace text").Text("find", "Suchen nach", "Text to find", true).Text("with", "Ersetzen durch", "Replace with").Bool("regex", "Regulärer Ausdruck", "Regular expression").Bool("ignoreCase", "Groß-/Kleinschreibung ignorieren", "Ignore case").Out("Replaced", "Text", "Text").Do(c =>
        {
            var rx = c.Bool("regex"); var w = c.Text("with");
            c.Out("Replaced", Regex.Replace(c.Text("text"), rx ? c.Text("find") : Regex.Escape(c.Text("find")), rx ? w : w.Replace("$", "$$"), c.Bool("ignoreCase") ? RegexOptions.IgnoreCase : RegexOptions.None, RxTime));
        });
        T("escapeRegex", "Text für Regex maskieren", "Escape text for regular expression").Out("EscapedText", "Text", "Text").Do(c => c.Out("EscapedText", Regex.Escape(c.Text("text"))));
        T("entities", "Muster im Text erkennen", "Recognize entities in text").Enum("kind", "Muster", "Entity", "email|E-Mail-Adressen|Email addresses", "url|Webadressen|URLs", "phone|Telefonnummern|Phone numbers", "date|Datumsangaben|Dates", "number|Zahlen|Numbers", "iban|IBAN|IBAN").Out("Entities", "Treffer", "Matches").Do(c =>
        {
            var p = c.Text("kind") switch
            {
                "email" => @"[\w.+-]+@[\w-]+(\.[\w-]+)+", "url" => @"https?://(\([^\s<>""'()]*\)|[^\s<>""'()])+(?<![.,;:!?])", "phone" => @"(?<![\w.])(\+\d{1,3}|0)([\d ()-]|/(?! ?[0+])){5,}\d", "date" => @"\b(\d{1,2}\.\d{1,2}\.\d{2,4}|\d{4}-\d{2}-\d{2}|\d{1,2}/\d{1,2}/\d{2,4})\b",
                "iban" => "", _ => @"((?<!\d)-)?\d+([.,]\d+)*",
            };
            var t = c.Text("text");
            if (c.Text("kind") == "phone") foreach (var x in Ibans(t).Concat(Ibans(t.ToUpperInvariant())).Where(x => IbanEnd(x, Iban.Match(x)) == x.Length)) t = t.Replace(x, "#", StringComparison.OrdinalIgnoreCase);
            c.Out("Entities", p.Length == 0 ? Ibans(t) : Regex.Matches(t, p, RegexOptions.None, RxTime).Select(x => x.Value).ToList());
        });
        T("html", "HTML oder URL kodieren/dekodieren", "Encode or decode HTML/URL").Enum("mode", "Umwandlung", "Conversion", "encode|HTML kodieren|Encode HTML", "decode|HTML dekodieren|Decode HTML", "urlEncode|URL kodieren|Encode URL", "urlDecode|URL dekodieren|Decode URL").Out("Result", "Text", "Text")
            .Do(c => { var t = c.Text("text"); c.Out("Result", c.Text("mode") switch { "encode" => WebUtility.HtmlEncode(t), "decode" => WebUtility.HtmlDecode(t), "urlEncode" => Uri.EscapeDataString(t), _ => Uri.UnescapeDataString(t) }); });

        g = r.Group("date", "Datum und Uhrzeit", "Date & time", "calendar");
        g.Add("now", "Aktuelles Datum lesen", "Get current date and time").Enum("part", "Inhalt", "Retrieve", "both|Datum und Uhrzeit|Date and time", "date|Nur Datum|Date only").Text("zone", "Zeitzone (leer = diese)", "Time zone (empty = local)").Out("CurrentDateTime", "Datum", "Datetime").Do(c =>
        {
            var z = c.Text("zone");
            DateTime d;
            try { d = z.Length == 0 ? DateTime.Now : TimeZoneInfo.ConvertTime(DateTime.Now, TimeZoneInfo.FindSystemTimeZoneById(z)); }
            catch (Exception e) when (e is not FlowException) { throw new FlowException(L.T($"Zeitzone „{z}“ gibt es nicht. Beispiel: Europe/Berlin", $"Time zone \"{z}\" does not exist. Example: Europe/Berlin"), e); }
            c.Out("CurrentDateTime", c.Text("part") == "date" ? d.Date : d);
        });
        string[] units = ["days|Tage|Days", "seconds|Sekunden|Seconds", "minutes|Minuten|Minutes", "hours|Stunden|Hours", "months|Monate|Months", "years|Jahre|Years"];
        g.Add("add", "Zu Datum addieren", "Add to datetime").Text("date", "Datum", "Datetime", true).Num("amount", "Menge (negativ = zurück)", "Amount (negative = back)", "1").Enum("unit", "Einheit", "Unit", units).Out("ResultedDate", "Datum", "Datetime").Do(c =>
        {
            var d = c.Date("date"); var n = c.Num("amount"); var unit = c.Text("unit");
            if (unit is "months" or "years" && (n = Val.Clean(n)) != Math.Truncate(n)) throw new FlowException(L.T("Bei Monaten und Jahren muss die Menge eine ganze Zahl sein. Für Teile davon nimm Tage.", "For months and years the amount has to be a whole number. Use days for parts of them."));
            try { c.Out("ResultedDate", unit switch { "seconds" => d.AddSeconds(n), "minutes" => d.AddMinutes(n), "hours" => d.AddHours(n), "months" => d.AddMonths((int)n), "years" => d.AddYears((int)n), _ => d.AddDays(n) }); }
            catch (ArgumentOutOfRangeException e) { throw new FlowException(L.T("Das Datum liegt außerhalb des gültigen Bereichs.", "The date is out of range."), e); }
        });
        g.Add("subtract", "Datumsabstand berechnen", "Subtract dates").Text("from", "Datum", "From date", true).Text("minus", "Abziehen", "Subtract date", true).Enum("unit", "In", "Unit", units[..4]).Out("TimeDifference", "Abstand", "Difference").Do(c =>
        {
            var d = c.Date("from") - c.Date("minus");
            c.Out("TimeDifference", c.Text("unit") switch { "seconds" => d.TotalSeconds, "minutes" => d.TotalMinutes, "hours" => d.TotalHours, _ => d.TotalDays });
        });

        Crypto(r.Group("crypto", "Kryptografie", "Cryptography", "lock"));
        Xml(r.Group("xml", "XML", "XML", "code-xml"));
    }

    static ActionDef Sep(this ActionDef a) => a.Enum("separator", "Trennzeichen", "Separator", "newline|Neue Zeile|New line", "space|Leerzeichen|Space", "tab|Tabulator|Tab", "comma|Komma|Comma", "semicolon|Semikolon|Semicolon", "none|Ohne|None", "custom|Eigenes|Custom").Text("custom", "Eigenes Trennzeichen", "Custom separator", true, when: "separator=custom");
    static string SepOf(Ctx c) => c.Text("separator") switch { "space" => " ", "tab" => "\t", "comma" => ",", "semicolon" => ";", "none" => "", "custom" => c.Text("custom"), _ => Environment.NewLine };

    // AES-256-GCM with a PBKDF2 key. Layout: "AP1" | salt 16 | nonce 12 | tag 16 | data
    static readonly byte[] Magic = "AP1"u8.ToArray();
    const int Iterations = 600_000;
    internal static byte[] Encrypt(byte[] data, string pw)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16), nonce = RandomNumberGenerator.GetBytes(12), tag = new byte[16], enc = new byte[data.Length];
        using var aes = new AesGcm(Rfc2898DeriveBytes.Pbkdf2(pw, salt, Iterations, HashAlgorithmName.SHA256, 32), 16);
        aes.Encrypt(nonce, data, enc, tag);
        return [.. Magic, .. salt, .. nonce, .. tag, .. enc];
    }
    internal static byte[] Decrypt(byte[] b, string pw)
    {
        if (b.Length < 47 || !b.AsSpan(0, 3).SequenceEqual(Magic)) throw new FlowException(L.T("Die Daten wurden nicht mit AblaufPilot verschlüsselt.", "The data was not encrypted with AblaufPilot."));
        var res = new byte[b.Length - 47];
        using var aes = new AesGcm(Rfc2898DeriveBytes.Pbkdf2(pw, b[3..19], Iterations, HashAlgorithmName.SHA256, 32), 16);
        try { aes.Decrypt(b.AsSpan(19, 12), b.AsSpan(47), b.AsSpan(31, 16), res); }
        catch (CryptographicException e) { throw new FlowException(L.T("Falsches Kennwort oder veränderte Daten.", "Wrong password or modified data."), e); }
        return res;
    }

    /// <summary>Opens a file even while another program has it open for writing.</summary>
    internal static FileStream Open(string f)
    {
        if (!File.Exists(f)) throw new FlowException(L.T($"Datei nicht gefunden: {f}", $"File not found: {f}"));
        try { return new(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
        catch (IOException e) when ((e.HResult & 0xFFFF) == 32) { throw new FlowException(L.T($"Die Datei ist durch ein anderes Programm gesperrt: {f}", $"The file is locked by another program: {f}"), e); }
    }
    /// <summary>The whole file, because AES-GCM only works in one piece. That ends at 2 GB.</summary>
    static async Task<byte[]> Bytes(Ctx c, string f, int more = 0)
    {
        using var s = Open(f);
        if (s.Length > Array.MaxLength - more) throw new FlowException(L.T($"Die Datei ist zu groß, hier sind höchstens 2 GB möglich: {f}", $"The file is too large, the limit here is 2 GB: {f}"));
        var b = new byte[s.Length]; var n = await s.ReadAtLeastAsync(b, b.Length, false, c.Ct);
        return n == b.Length ? b : b[..n];
    }

    static void Crypto(Group g)
    {
        string[] algos = ["SHA256", "SHA384", "SHA512", "SHA1|SHA1 (unsicher)|SHA1 (insecure)", "MD5|MD5 (unsicher)|MD5 (insecure)"];
        static string Hash(Ctx c, byte[] data, bool key)
        {
            var n = new HashAlgorithmName(c.Text("algorithm"));
            try { return Convert.ToHexStringLower(key ? CryptographicOperations.HmacData(n, Encoding.UTF8.GetBytes(c.Text("key")), data) : CryptographicOperations.HashData(n, data)); }
            catch (CryptographicException e) { throw Unknown(n, e); }
        }
        static FlowException Unknown(HashAlgorithmName n, Exception e) => new(L.T($"Das Verfahren „{n.Name}“ gibt es nicht.", $"The algorithm \"{n.Name}\" does not exist."), e);
        static async Task<string> HashFile(Ctx c, bool key)
        {
            var n = new HashAlgorithmName(c.Text("algorithm")); using var s = Open(c.Path("file"));
            try { return Convert.ToHexStringLower(key ? await CryptographicOperations.HmacDataAsync(n, Encoding.UTF8.GetBytes(c.Text("key")), s, c.Ct) : await CryptographicOperations.HashDataAsync(n, s, c.Ct)); }
            catch (CryptographicException e) { throw Unknown(n, e); }
        }
        g.Add("encrypt", "Text verschlüsseln (AES)", "Encrypt text (AES)").Multi("text", "Text", "Text", true).Text("password", "Kennwort", "Password", true).Out("EncryptedText", "Verschlüsselt (Base64)", "Encrypted (Base64)").Do(c => c.Out("EncryptedText", Convert.ToBase64String(Encrypt(Encoding.UTF8.GetBytes(c.Text("text")), c.Text("password")))));
        g.Add("decrypt", "Text entschlüsseln (AES)", "Decrypt text (AES)").Multi("text", "Verschlüsselter Text (Base64)", "Encrypted text (Base64)", true).Text("password", "Kennwort", "Password", true).Out("DecryptedText", "Text", "Text").Do(c =>
        {
            byte[] b;
            try { b = Convert.FromBase64String(c.Text("text").Trim()); } catch (FormatException e) { throw new FlowException(L.T("Der Text ist kein gültiges Base64.", "The text is not valid Base64."), e); }
            c.Out("DecryptedText", Encoding.UTF8.GetString(Decrypt(b, c.Text("password"))));
        });
        g.Add("encryptFile", "Datei verschlüsseln (AES)", "Encrypt file (AES)").P("file", "file", "Datei", "File", true).P("target", "save", "Zieldatei", "Target file", true).Text("password", "Kennwort", "Password", true).Do(async c => await File.WriteAllBytesAsync(c.Target("target"), Encrypt(await Bytes(c, c.Path("file"), 47), c.Text("password")), c.Ct));
        g.Add("decryptFile", "Datei entschlüsseln (AES)", "Decrypt file (AES)").P("file", "file", "Datei", "File", true).P("target", "save", "Zieldatei", "Target file", true).Text("password", "Kennwort", "Password", true).Do(async c => await File.WriteAllBytesAsync(c.Target("target"), Decrypt(await Bytes(c, c.Path("file")), c.Text("password")), c.Ct));
        g.Add("hash", "Prüfsumme von Text", "Hash text").Multi("text", "Text", "Text").Enum("algorithm", "Verfahren", "Algorithm", algos).Out("HashedText", "Prüfsumme", "Hash").Do(c => c.Out("HashedText", Hash(c, Encoding.UTF8.GetBytes(c.Text("text")), false)));
        g.Add("hashFile", "Prüfsumme einer Datei", "Hash from file").P("file", "file", "Datei", "File", true).Enum("algorithm", "Verfahren", "Algorithm", algos).Out("HashedText", "Prüfsumme", "Hash").Do(async c => c.Out("HashedText", await HashFile(c, false)));
        g.Add("hmac", "Text mit Schlüssel signieren (HMAC)", "Hash text with key").Multi("text", "Text", "Text").Text("key", "Schlüssel", "Key", true).Enum("algorithm", "Verfahren", "Algorithm", algos).Out("HashedText", "Signatur", "Hash").Do(c => c.Out("HashedText", Hash(c, Encoding.UTF8.GetBytes(c.Text("text")), true)));
        g.Add("hmacFile", "Datei mit Schlüssel signieren (HMAC)", "Hash from file with key").P("file", "file", "Datei", "File", true).Text("key", "Schlüssel", "Key", true).Enum("algorithm", "Verfahren", "Algorithm", algos).Out("HashedText", "Signatur", "Hash").Do(async c => c.Out("HashedText", await HashFile(c, true)));
    }

    sealed class XmlDoc(XDocument d) : IProps
    {
        public XDocument Doc => d;
        public string Kind => "XML";
        public IReadOnlyDictionary<string, object?> Props => new Obj { ["RootName"] = d.Root?.Name.LocalName ?? "", ["Text"] = d.ToString() };
        public override string ToString() => d.ToString();
    }

    static void Xml(Group g)
    {
        // Indentation goes as always. A space between two elements is text and stays, in running text a line break as well.
        static XDocument Tidy(XDocument d)
        {
            static bool Blank(string s) => s.Trim(' ', '\t', '\r', '\n').Length == 0;
            d.Nodes().OfType<XText>().ToList().ForEach(t => t.Remove());
            foreach (var e in d.Descendants().ToList())
            {
                if (e.IsEmpty || !e.HasElements && !Blank(e.Value)) continue;
                var all = e.Nodes().ToList(); var text = all.Any(x => x is XText t && !Blank(t.Value));
                var keep = all.Where((x, i) => x is not XText { NodeType: XmlNodeType.Text } t || !Blank(t.Value) || i > 0 && i < all.Count - 1 && (text || t.Value.IndexOfAny(['\r', '\n']) < 0)).ToArray();
                if (keep.Length == all.Count || e.AncestorsAndSelf().Select(x => (string?)x.Attribute(XNamespace.Xml + "space")).FirstOrDefault(x => x is not null) == "preserve") continue;
                e.RemoveNodes();
                if (keep.Length > 0) e.Add(keep); else e.Value = "";
            }
            return d;
        }
        static XDocument Parse(string s) { try { return Tidy(XDocument.Parse(s, LoadOptions.PreserveWhitespace)); } catch (System.Xml.XmlException e) { throw new FlowException(L.T("Ungültiges XML: ", "Invalid XML: ") + e.Message, e); } }
        static XDocument Doc(Ctx c) => c.Value("xml") is XmlDoc x ? x.Doc : Parse(c.Text("xml"));
        static string Decode(byte[] b)
        {
            try { using var r = new StreamReader(new MemoryStream(b), new UTF8Encoding(false, true)); return r.ReadToEnd(); } catch (DecoderFallbackException) { return Encoding.GetEncoding(1252).GetString(b); }
        }
        static List<XElement> Find(Ctx c, XDocument d)
        {
            var x = c.Text("xpath"); var l = Query(x, () => d.XPathSelectElements(x, Prefixes(x, d)).ToList());
            if (l.Count > 0) return l;
            var hint = d.Root?.GetDefaultNamespace() is { NamespaceName.Length: > 0 } && !x.Contains("local-name");
            throw new FlowException(L.T($"Kein Element passt auf „{x}“.", $"No element matches \"{x}\".") + (hint ? L.T(" Das Dokument hat einen Namensraum ohne Präfix. Schreibe Elemente dann so: //*[local-name()='name']", " The document has a namespace without a prefix. Write elements like this: //*[local-name()='name']") : ""));
        }
        static T Query<T>(string x, Func<T> run)
        {
            try { return run(); }
            catch (XPathException e) { throw new FlowException(L.T($"Der XPath „{x}“ ist ungültig: ", $"The XPath \"{x}\" is invalid: ") + e.Message, e); }
            catch (InvalidOperationException e) { throw new FlowException(L.T($"Der XPath „{x}“ muss Elemente liefern, kein Attribut und keinen Wert.", $"The XPath \"{x}\" must return elements, not an attribute or a value."), e); }
        }
        static XmlNamespaceManager? Prefixes(string path, XDocument d)
        {
            if (!path.Contains(':')) return null;
            var m = new XmlNamespaceManager(new NameTable());
            foreach (var a in d.Descendants().Attributes()) if (a.Name.Namespace == XNamespace.Xmlns && !m.HasNamespace(a.Name.LocalName)) m.AddNamespace(a.Name.LocalName, a.Value);
            return m;
        }
        static XName Name(XElement e, string s)
        {
            XName Get(string n) { try { return n; } catch (Exception x) when (x is XmlException or ArgumentException) { throw new FlowException(L.T($"„{s}“ ist kein gültiger Name für ein Attribut.", $"\"{s}\" is not a valid attribute name."), x); } }
            var i = s.IndexOf(':');
            if (i <= 0 || s[0] == '{') return Get(s);
            var ns = e.GetNamespaceOfPrefix(s[..i])?.NamespaceName ?? Prefixes(s, e.Document!)!.LookupNamespace(s[..i]);
            return ns is null ? throw new FlowException(L.T($"Das Präfix „{s[..i]}“ ist im Dokument nicht deklariert.", $"The prefix \"{s[..i]}\" is not declared in the document.")) : XNamespace.Get(ns) + Get(s[(i + 1)..]).LocalName;
        }
        // Reads the element as if it stood at its place, with the prefixes and the default namespace there.
        static XElement Element(string s, XElement at)
        {
            var m = new XmlNamespaceManager(new NameTable());
            foreach (var a in at.AncestorsAndSelf().Reverse().Attributes()) if (a.IsNamespaceDeclaration) m.AddNamespace(a.Name.Namespace == XNamespace.Xmlns ? a.Name.LocalName : "", a.Value);
            // The same limits as XDocument.Parse: no external files, entities only up to a size.
            var set = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = 10_000_000 };
            try { using var r = XmlReader.Create(new StringReader(s), set, new XmlParserContext(null, m, null, XmlSpace.None)); return Tidy(XDocument.Load(r, LoadOptions.PreserveWhitespace)).Root!; }
            catch (XmlException e) { throw new FlowException(L.T("Ungültiges XML: ", "Invalid XML: ") + e.Message, e); }
        }
        ActionDef X(string id, string de, string en) => g.Add(id, de, en).Text("xml", "XML-Dokument", "XML document", true).Text("xpath", "XPath", "XPath", true);
        void Change(string id, string de, string en, Func<ActionDef, ActionDef> more, Action<Ctx, List<XElement>> act) =>
            more(X(id, de, en)).Out("XmlDocument", "Dokument", "Document").Do(c => { var d = new XDocument(Doc(c)); act(c, Find(c, d)); c.Out("XmlDocument", new XmlDoc(d)); });

        g.Add("read", "XML aus Datei lesen", "Read XML from file").P("file", "file", "Datei", "File", true).Out("XmlDocument", "Dokument", "Document").Do(async c => 
        {
            var f = c.Path("file");
            // The declaration counts; a file whose declaration is wrong is still readable as text.
            try { using var s = Open(f); c.Out("XmlDocument", new XmlDoc(Tidy(await XDocument.LoadAsync(s, LoadOptions.PreserveWhitespace, c.Ct)))); }
            catch (XmlException) { c.Out("XmlDocument", new XmlDoc(Parse(Decode(await Bytes(c, f))))); }
        });
        g.Add("write", "XML in Datei schreiben", "Write XML to file").Text("xml", "XML-Dokument", "XML document", true).P("file", "save", "Datei", "File", true).Do(c => { if (Doc(c).Root is null) throw new FlowException(L.T("Das Dokument hat kein Wurzelelement mehr und lässt sich nicht speichern.", "The document has no root element any more and cannot be saved.")); using var m = new MemoryStream(); Doc(c).Save(m); File.WriteAllBytes(c.Target("file"), m.ToArray()); });
        X("xpath", "XPath ausführen", "Execute XPath expression").Out("XPathResults", "Ergebnis", "Results").Do(c =>
        {
            var d = Doc(c); var x = c.Text("xpath"); var v = Query(x, () => d.XPathEvaluate(x, Prefixes(x, d)));
            c.Out("XPathResults", v is IEnumerable<object> e ? e.Select(n => (object?)(n switch { XAttribute a => a.Value, XElement { HasElements: true } el => el.ToString(), XElement el => el.Value, XText t => t.Value, _ => n.ToString() })).ToList() : v);
        });
        X("getValue", "Elementwert lesen", "Get XML element value").Out("XmlElementValue", "Wert", "Value").Do(c => c.Out("XmlElementValue", Find(c, Doc(c))[0].Value));
        X("getAttribute", "Attribut lesen", "Get XML element attribute").Text("name", "Attribut", "Attribute", true).Out("XmlAttributeValue", "Wert", "Value").Do(c =>
            c.Out("XmlAttributeValue", Find(c, Doc(c))[0] is var e && e.Attribute(Name(e, c.Text("name"))) is { } a ? a.Value : throw new FlowException(L.T($"Attribut „{c.Text("name")}“ gibt es nicht.", $"Attribute \"{c.Text("name")}\" does not exist."))));
        Change("setValue", "Elementwert setzen", "Set XML element value", a => a.Text("value", "Wert", "Value"), (c, l) => l.ForEach(e => e.Value = c.Text("value")));
        Change("setAttribute", "Attribut setzen", "Set XML element attribute", a => a.Text("name", "Attribut", "Attribute", true).Text("value", "Wert", "Value"), (c, l) => l.ForEach(e => e.SetAttributeValue(Name(e, c.Text("name")), c.Text("value"))));
        Change("removeAttribute", "Attribut entfernen", "Remove XML element attribute", a => a.Text("name", "Attribut", "Attribute", true), (c, l) => l.ForEach(e => e.SetAttributeValue(Name(e, c.Text("name")), null)));
        Change("insert", "Element einfügen", "Insert XML element", a => a.Multi("element", "Neues Element (XML)", "New element (XML)", true), (c, l) => l.ForEach(e => e.Add(Element(c.Text("element"), e))));
        Change("remove", "Element entfernen", "Remove XML element", a => a, (c, l) => l.ForEach(e => e.Remove()));
    }
}
