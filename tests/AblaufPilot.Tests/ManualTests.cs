using System.Text.RegularExpressions;
using AblaufPilot.App;

namespace AblaufPilot.Tests;

public class ManualTests
{
    static string Docs([System.Runtime.CompilerServices.CallerFilePath] string me = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(me)!, "../../docs/handbuch"));

    [Theory, InlineData("de"), InlineData("en")]
    public void EveryLinkAndPictureLeadsSomewhere(string lang)
    {
        var all = Manual.Chapters(lang);
        Assert.True(all.Count >= 3);
        var bad = new List<string>();
        foreach (var c in all)
            foreach (var s in c.Sections)
                foreach (Match m in Regex.Matches(s.Text, @"\]\(([^)]+)\)"))
                {
                    var (to, at) = m.Groups[1].Value.Split('#') is [var a, var b] ? (a, b) : (m.Groups[1].Value, "");
                    if (to.EndsWith(".png")) { if (!File.Exists(Path.Combine(Docs(), lang, to))) bad.Add($"{c.Id}: {to}"); continue; }
                    var goal = to == "" ? c : all.Find(x => x.Id + ".md" == to);
                    if (goal is null || at != "" && goal.Sections.All(x => x.Slug != at)) bad.Add($"{c.Id} / {s.Title}: {m.Groups[1].Value}");
                }
        Assert.Empty(bad);
    }

    /// <summary>The copy for GitHub is written here when an action changed; then the second run is green.</summary>
    [Theory, InlineData("de"), InlineData("en")]
    public void TheReferenceInTheRepositoryIsCurrent(string lang)
    {
        var file = Path.Combine(Docs(), lang, Manual.Reference + ".md");
        var now = Manual.WriteReference(Host.Actions, lang);
        if (File.Exists(file) && File.ReadAllText(file).ReplaceLineEndings("\n") == now) return;
        File.WriteAllText(file, now);
        Assert.Fail($"{file} war veraltet und ist neu geschrieben. Bitte noch einmal testen.");
    }

    [Theory, InlineData("de"), InlineData("en")]
    public void EveryActionHasItsOwnPlace(string lang)
    {
        var s = Manual.Chapters(lang)[^1].Sections;
        Assert.Equal(Host.Actions.Actions.Keys.Order(), s.Where(x => x.Action is not null).Select(x => x.Action!).Order());
        Assert.All(s.Where(x => x.Action is not null), x => Assert.Contains("`" + x.Action + "`", x.Text));
        Assert.Equal(s.Count, s.Select(x => x.Slug).Distinct().Count());
    }

    /// <summary>The button "Show me" stands at these headings, in both languages.</summary>
    [Fact]
    public void EveryTourBelongsToAHeading()
    {
        var code = File.ReadAllText(Path.Combine(Docs(), "../../ui/src/tours.ts"));
        var at = Regex.Matches(code, @"'(\d\d-[\w-]+)#([\w-]+)'").Select(m => (Chapter: m.Groups[1].Value, Slug: m.Groups[2].Value)).ToList();
        Assert.True(at.Count >= 18);
        var known = new[] { "de", "en" }.SelectMany(l => Manual.Chapters(l)).SelectMany(c => c.Sections.Select(s => (c.Id, s.Slug))).ToHashSet();
        Assert.Empty(at.Where(x => !known.Contains(x)));
    }

    [Fact]
    public void BothLanguagesHaveTheSameChaptersAndNoneIsForgotten()
    {
        List<Chapter> de = Manual.Chapters("de"), en = Manual.Chapters("en");
        Assert.Equal(de.Select(c => c.Id[..2]), en.Select(c => c.Id[..2]));
        Assert.Equal(de.Select(c => c.Sections.Count(s => s.Level == 2)), en.Select(c => c.Sections.Count(s => s.Level == 2)));
        foreach (var (lang, l) in new[] { ("de", de), ("en", en) })
        {
            Assert.Equal(Directory.GetFiles(Path.Combine(Docs(), lang), "*.md").Length, l.Count);
            Assert.Equal(5, l.Select(c => c.Part).Distinct().Count()); Assert.Equal(Manual.Reference, l[^1].Id);
            // The first paragraph is what a reader sees of the chapter: words, not a list.
            Assert.All(l, c => Assert.Matches(@"^[\p{L}„\d]", c.Sections[0].Text));
            Assert.All(l.SelectMany(c => c.Sections).SelectMany(s => Regex.Matches(s.Text, @"^> \[!(\w+)\]", RegexOptions.Multiline)), m => Assert.Contains(m.Groups[1].Value, new[] { "TIP", "NOTE", "WARNING" }));
        }
        Assert.DoesNotContain("[!", Manual.Words("> [!NOTE]\n> x"));
    }

    [Fact]
    public void ThePdfNamesTheProgramAndKeepsItsLength()
    {
        var pdf = System.Text.Encoding.Latin1.GetBytes(@"1 0 obj <</Creator (Mozilla/5.0 \(Windows NT 10.0\) Edg/1) /Title (x)>>");
        var now = System.Text.Encoding.Latin1.GetString(ManualPdf.Named(pdf));
        Assert.Equal(pdf.Length, now.Length);
        Assert.Matches(@"/Creator \(AblaufPilot +\) /Title \(x\)>>$", now);
        Assert.DoesNotContain("Mozilla", now);
        Assert.Equal("ohne"u8.ToArray(), ManualPdf.Named("ohne"u8.ToArray()));
    }

    [Fact]
    public void AnOpenPdfIsNotDamagedBySavingAgain()
    {
        var dir = Directory.CreateTempSubdirectory("handbuch");
        try
        {
            var file = Path.Combine(dir.FullName, "Handbuch.pdf");
            ManualPdf.Save(file, [1, 2]); ManualPdf.Save(file, [3]);
            Assert.Equal([3], File.ReadAllBytes(file));
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Contains("Handbuch.pdf", Assert.Throws<FlowException>(() => ManualPdf.Save(file, [4])).Message);
            Assert.Equal([3], File.ReadAllBytes(file));
            Assert.Single(dir.GetFiles());
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void HeadingsInsideCodeAreText()
    {
        var c = Manual.Split("x", "# A\n\n## B, c & D!\n```\n# no\n```\n## B, c & D!\n");
        Assert.Equal(["a", "b-c--d", "b-c--d-1"], c.Sections.Select(s => s.Slug));
        Assert.Contains("# no", c.Sections[1].Text);
    }

    [Theory, InlineData("Wie drucke ich das Handbuch?", "Hilfe finden"), InlineData("Welche Taste hält den Flow an?", "Flow ausführen"), InlineData("Wie drücke ich F8 in SAP?", "SAP-Taste drücken")]
    public void AQuestionFindsItsSection(string q, string title) => Assert.Contains(Manual.Find("de", q, 5), h => h.Section.Title == title);
}
