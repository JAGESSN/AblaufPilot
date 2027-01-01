using System.Text;

namespace AblaufPilot.App;

/// <summary>One heading of the manual with the text below it. Slug is the anchor GitHub gives the same heading.</summary>
public sealed record Section(string Slug, int Level, string Title, string Text, string? Action = null);
public sealed record Chapter(string Id, string Title, List<Section> Sections, string Part = "");
public sealed record Hit(string Chapter, string Slug, string Title, string In);

/// <summary>The manual: Markdown from docs/handbuch plus the action reference, which is written from the registry.</summary>
public static class Manual
{
    public const string Reference = "aktionen";
    /// <summary>The order for reading. The files keep their names, so links from outside stay valid. The reference has to be the last one.</summary>
    static readonly (Text2 Name, string[] Chapters)[] Parts =
    [
        (new("Loslegen", "Getting started"), ["00", "01", "02", "14"]), (new("Flows bauen", "Building flows"), ["03", "04", "05", "06", "18", "07", "08"]), (new("KI nutzen", "Using AI"), ["09", "10"]),
        (new("Einrichten und Sicherheit", "Setup and safety"), ["13", "12", "11"]), (new("Nachschlagen", "Look it up"), ["15", "16", "17", "19", Reference]),
    ];
    static List<Chapter> Ordered(List<Chapter> l, string lang) => [.. Parts.SelectMany(p => p.Chapters.SelectMany(n => l.Where(c => c.Id == n || c.Id.StartsWith(n + "-")).Select(c => c with { Part = lang == "en" ? p.Name.En : p.Name.De })))];
    /// <summary>The sign for the kind of a note is for the page, not for a search or a model.</summary>
    public static string Words(string md) => System.Text.RegularExpressions.Regex.Replace(md, @"^> \[!\w+\]\n", "", System.Text.RegularExpressions.RegexOptions.Multiline);
    static readonly Dictionary<string, List<Chapter>> _all = [];
    static readonly Dictionary<(string, int), TextIndex<(Chapter, Section)>> _index = [];

    public static List<Chapter> Chapters(string lang)
    {
        lock (_all)
        {
            if (_all.TryGetValue(lang, out var l)) return l;
            var asm = typeof(Manual).Assembly;
            var start = $"handbuch/{lang}/";
            l = [.. asm.GetManifestResourceNames().Where(n => n.StartsWith(start)).Order(StringComparer.Ordinal).Select(n =>
            {
                using var r = new StreamReader(asm.GetManifestResourceStream(n)!);
                return Split(n[start.Length..^3], r.ReadToEnd());
            })];
            var names = Host.Actions.Actions.Values.GroupBy(a => lang == "en" ? a.Name.En : a.Name.De).ToDictionary(g => g.Key, g => g.Select(a => a.Id).ToList());
            var c = Split(Reference, WriteReference(Host.Actions, lang));
            // The same name in two groups comes in the order of the registry, so each heading finds its own action.
            l.Add(c with { Sections = [.. c.Sections.Select(s => s.Level == 3 && names[s.Title] is { } ids ? s with { Action = Take(ids) } : s)] });
            return _all[lang] = Ordered(l, lang);
        }
        static string Take(List<string> l) { var x = l[0]; l.RemoveAt(0); return x; }
    }

    /// <summary>The sections that fit a question best. Works for whole sentences.</summary>
    public static List<(Chapter Chapter, Section Section)> Find(string lang, string query, int max)
    {
        // Everything about SAP only weighs in when the question is about it. The terms name every subject, so they only fill what is left.
        var hits = new List<(Chapter, Section)>();
        for (var reach = Registry.AboutSap(query) ? 1 : 0; reach < 3 && hits.Count < max; reach++) hits = [.. hits.Concat(Index(lang, reach).Find(Widen(query), max).Select(h => h.Item)).Distinct().Take(max)];
        return hits;
    }
    /// <summary>0 without SAP, 1 with it, 2 with the terms as well.</summary>
    static TextIndex<(Chapter, Section)> Index(string lang, int reach)
    {
        lock (_index)
            return _index.TryGetValue((lang, reach), out var x) ? x : _index[(lang, reach)] = new(Chapters(lang).Where(c => !c.Id.StartsWith("00-") && (reach > 1 || !c.Id.StartsWith("19-")) && (reach > 0 || !c.Id.EndsWith("-sap"))).OrderBy(c => c.Id, StringComparer.Ordinal).SelectMany(c => c.Sections.Where(s => s.Text.Length > 0 && (reach > 0 || !Registry.IsSap(s.Action)))
                .Select(s => ((c, s), new (string, double)[] { (s.Title, 3), (c.Id == Reference ? "" : c.Title, 1.5), (Words(s.Text), 1) }))));
    }
    // People ask with other words than the manual uses.
    static readonly HashSet<string> Filler = [.. "mein meinen meiner meinem diese dieser dieses diesen diesem macht mache machen machst kann per passiert etwas irgendwas gibt geht warum weshalb welche welcher welches welchen einfach mehr this that these those does did has have get got make makes happens happen something there why any was were".Split(' ')];
    static readonly (string Said, string Meant)[] Same =
    [
        ("anleitung doku dokumentation documentation instructions", "handbuch hilfe manual help"), ("passwort passworter passwords password logins login", "kennworter zugangsdaten credentials"),
        ("speichert gespeichert speicherort abgelegt", "liegen datenordner"), ("stored saved stores saves", "data folder"), ("rechner computer laptop", "pc"), ("aufnehmen nehme aufnahme mitschneiden", "aufzeichnen"),
        ("admin adminrechte admins", "administratorrechte administrator"), ("breakpoint breakpoints", "f9 trying"), ("website site homepage", "web page"), ("wiederholen wiederhole repeat again", "schleife loop each jeden"),
        ("mail mails email emails outlook", "e-mail"), ("findet finden", "gefunden"), ("find finds", "found"), ("feuern feuert ausgelost", "ausloser"), ("tastenkombination tastenkurzel hotkey shortcut", "taste auslöser key trigger"), ("drucke drucken ausdrucken gedruckt print printing", "druckt strg+p prints ctrl+p handbuch manual"), ("absturz abgesturzt fehlgeschlagen crashed failed", "fehler errors"), ("zuruckholen wiederherstellen restore", "versionen versions"),
    ];
    static string Widen(string query)
    {
        var w = TextIndex<int>.Words(query).Where(x => !Filler.Contains(x)).ToList();
        if (w.Count == 0) return query;
        return string.Join(" ", w.Concat(Same.Where(s => s.Said.Split(' ').Any(w.Contains)).Select(s => s.Meant)));
    }

    public static Chapter Split(string id, string md)
    {
        var l = new List<Section>();
        var used = new Dictionary<string, int>();
        var text = new StringBuilder();
        var (title, level, code) = ("", 1, false);
        foreach (var line in md.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith("```")) code = !code;
            var n = code ? 0 : line.TakeWhile(c => c == '#').Count();
            if (n is 0 or > 3 || line.Length <= n || line[n] != ' ') { text.Append(line).Append('\n'); continue; }
            Put();
            (title, level) = (line[(n + 1)..].Trim(), n);
        }
        Put();
        return new(id, l.Count > 0 ? l[0].Title : id, l);
        void Put()
        {
            if (title == "") return;
            var slug = Slug(title);
            var again = used.GetValueOrDefault(slug);
            used[slug] = again + 1;
            l.Add(new(again > 0 ? $"{slug}-{again}" : slug, level, title, text.ToString().Trim()));
            text.Clear();
        }
    }

    /// <summary>GitHub's rule: lower case, spaces become hyphens, punctuation goes.</summary>
    public static string Slug(string title) => string.Concat(title.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_').Select(c => c == ' ' ? '-' : c));

    public static string WriteReference(Registry r, string lang)
    {
        string T(string de, string en) => lang == "en" ? en : de;
        string X(Text2 x) => T(x.De, x.En);
        var b = new StringBuilder();
        void L(string s = "") => b.Append(s).Append('\n');
        L(T("# Alle Aktionen", "# All actions"));
        L();
        L(T($"Alle {r.Actions.Count} Aktionen mit ihren Einstellungen und Ergebnissen. Dieses Kapitel entsteht aus dem Programm selbst und passt deshalb immer zur Version.",
            $"All {r.Actions.Count} actions with their settings and results. This chapter is written by the program itself, so it always matches the version."));
        foreach (var g in r.Groups)
        {
            L(); L("## " + X(g.Name));
            foreach (var a in r.Actions.Values.Where(a => a.Group == g.Id))
            {
                L(); L("### " + X(a.Name)); L(); L(X(a.About));
                if (a.Risky) { L(); L(T("> [!WARNING]\n> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.", "> [!WARNING]\n> This action deletes for good or ends something. The assistant and agents point that out first.")); }
                if (a.Params.Count > 0)
                {
                    L(); L(T("**Einstellungen**", "**Settings**")); L();
                    foreach (var p in a.Params) L("- " + Param(a, p));
                }
                if (a.Outputs.Count > 0)
                {
                    L(); L(T("**Ergebnis**", "**Result**")); L();
                    foreach (var o in a.Outputs) L($"- `{o.Name}`: {X(o.Label)}");
                }
                L(); L(T("Kennung", "Id") + $" `{a.Id}`");
            }
        }
        return b.ToString();

        string Param(ActionDef a, ParamDef p)
        {
            var kind = p.Type switch
            {
                "number" => T("Zahl", "number"), "bool" => T("ein oder aus", "on or off"), "file" => T("Datei", "file"), "folder" => T("Ordner", "folder"), "save" => T("Datei zum Speichern", "file to save"),
                "element" => T("UI-Element", "UI element"), "image" => T("Bild", "image"), "credential" => T("Zugangsdaten", "credential"), "flow" => "Flow", "subflow" => "Subflow", "label" => T("Sprungmarke", "label"),
                "code" => "Code", "key" => T("Tasten", "keys"), "multiline" => T("mehrzeiliger Text", "multi-line text"), "enum" => T("Auswahl", "choice"), _ => T("Text", "text"),
            };
            var s = $"**{X(p.Label)}** ({kind}{(p.Required && p.Default == "" ? T(", Pflicht", ", required") : "")})";
            var def = p.Type == "bool" ? (p.Default == "true" ? T("ein", "on") : T("aus", "off")) : p.Options?.FirstOrDefault(o => o.Value == p.Default) is { } d ? T(d.De, d.En) : p.Default == "" ? "" : "`" + p.Default.ReplaceLineEndings(" ") + "`";
            if (p.Options is { } os) s += ": " + string.Join(" · ", os.Select(o => T(o.De, o.En)));
            if (def != "") s += (p.Options is null ? ": " : "; ") + T("Standard ", "default ") + def;
            if (p.When is { } w)
            {
                var i = w.IndexOf('=');
                var on = a.Params.First(q => q.Name == w[..i]);
                var with = w[(i + 1)..].Split('|');
                // Eleven of fourteen values read better as "except with" the other three.
                var most = on.Options is { } all && with.Length > 3 && with.Length > all.Count / 2;
                if (most) with = [.. on.Options!.Select(o => o.Value).Except(with)];
                s += (p.Options is null && def == "" ? ", " : "; ") + (most ? T("außer bei ", "except with ") : T("nur bei ", "only with ")) + X(on.Label) + " = " + string.Join(T(" oder ", " or "), with.Select(v => on.Options?.FirstOrDefault(o => o.Value == v) is { } o ? T(o.De, o.En) : v == "true" ? T("ein", "on") : v == "false" ? T("aus", "off") : v));
            }
            return s;
        }
    }
}
