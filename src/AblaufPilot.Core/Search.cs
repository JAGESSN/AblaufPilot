using System.Globalization;
using System.Text;

namespace AblaufPilot.Core;

/// <summary>Small ranked text search. Unlike the search box it does not need every word, so it also works for whole sentences.</summary>
public sealed class TextIndex<T>
{
    static readonly HashSet<string> Stop = [.. "der die das den dem des ein eine einen einem einer und oder aber auch auf aus bei bis damit dann dass denn dich dir du er es fur hat ich ihr im in ins ist kann man mein meine mich mir mit nach nicht noch nur ob schon sich sie sind so uber um von vom vor was wenn wer werden wie will wird wo zu zum zur alle allen alles jede jeden jedes jeder soll bitte immer mal a an and are as at be but by can do does each every for from how i if into is it its me my of on or please should so that the then this to up want what when where which will with you your all".Split(' ')];
    readonly List<(T Item, Dictionary<string, double> Words)> _docs = [];
    readonly Dictionary<string, double> _rare = [];

    /// <summary>Fields are texts with a weight, for example the title with 3 and the body with 1.</summary>
    public TextIndex(IEnumerable<(T Item, (string Text, double Weight)[] Fields)> docs)
    {
        foreach (var (item, fields) in docs)
        {
            var w = new Dictionary<string, double>();
            foreach (var (text, weight) in fields)
                foreach (var t in Words(text)) w[t] = Math.Max(w.GetValueOrDefault(t), weight);
            _docs.Add((item, w));
        }
        foreach (var g in _docs.SelectMany(d => d.Words.Keys).GroupBy(x => x)) _rare[g.Key] = Math.Log(1 + _docs.Count / (double)g.Count());
    }

    public static List<string> Words(string s)
    {
        var l = new List<string>();
        var b = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) { b.Append(c == 'ß' ? "ss" : char.ToLowerInvariant(c)); continue; }
            Flush();
        }
        Flush();
        return l;
        void Flush() { if (b.Length > 1 && b.ToString() is var w && !Stop.Contains(w)) l.Add(w); b.Clear(); }
    }

    /// <summary>1 for the same word, less for a shared stem ("speichern", "gespeichert") or a part of a compound ("Datei" in "Dateipfad").</summary>
    static double Like(string q, string w)
    {
        if (q == w) return 1;
        var (s, l) = q.Length < w.Length ? (q, w) : (w, q);
        if (s.Length < 4) return 0;
        var n = 0;
        while (n < s.Length && s[n] == l[n]) n++;
        if (n >= 4 && n >= s.Length - 2) return l.Length - n <= 3 ? .8 : .5;
        return l.Contains(s, StringComparison.Ordinal) ? .45 : 0;
    }

    public List<(T Item, double Score)> Find(string query, int max)
    {
        var q = Words(query).Distinct().ToList();
        // Rare words say more than common ones.
        return [.. _docs.Select(d => (d.Item, Score: q.Sum(w => d.Words.Max(x => (double?)(Like(w, x.Key) * x.Value * _rare[x.Key])) ?? 0)))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).Take(max)];
    }
}
