using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AblaufPilot.App;

public sealed record AiPast(string Question, string Answer);
/// <summary>An answer from the manual. Without Found the places are only the nearest ones.</summary>
public sealed record AiReply(bool Found, string Text, List<Hit> Places);
/// <summary>A question together with the only sections the model may answer from.</summary>
public sealed record AiQuestion(string System, string User, List<(Chapter Chapter, Section Section)> Sections, List<string> Words, bool Free = false);

/// <summary>Answers questions about the program. The program looks up the manual, the model only puts the found sections into an answer.</summary>
public static class AiHelp
{
    const int Room = 13000, Longest = 3200;

    static string Clean(string md) => Regex.Replace(Regex.Replace(Manual.Words(md), @"^!\[.*$", "", RegexOptions.Multiline), @"\[([^\]]+)\]\([^)]+\)", "$1").Trim();

    static string System => $"""
        You are the help of AblaufPilot, a Windows program that automates work with flows. You answer from numbered sections of its manual and from nothing else.
        Answer with JSON:
        - "quote": the sentence from the sections that answers the question, copied word for word. Empty if there is none.
        - "sections": the numbers of the sections that really answer the question, the best one first. Empty if none does.
        - "answer": the answer in {(L.Lang == "en" ? "English" : "German, addressing the user with \"du\"")}. One to five short sentences, or numbered steps when something has to be done in order. For "how do I" questions give the steps of the manual, not a description of the feature. Names of buttons, menus and actions exactly as in the manual, in **bold**. Keys in `backticks`.
        Rules:
        - The sections were found by a word search. Many do not fit. Do not use a section only because it shares a word with the question.
        - If the sections do not answer the question, "quote", "sections" and "answer" are empty. Never guess, never use other knowledge, and never offer what the manual does not mention.
        - If the manual says that something is not possible, that is an answer.
        """;

    /// <param name="where">what the user sees: page, chosen action, last error</param>
    /// <param name="action">id of the chosen action</param>
    public static AiQuestion Ask(string question, IReadOnlyList<AiPast> past, string where, string? action)
    {
        // "And in English?" says too little for a search, the question before it says the rest.
        var words = TextIndex<int>.Words(question);
        var text = past.Count > 0 && words.Count < 5 ? question + " " + past[^1].Question : question;
        // The reference has hundreds of short sections that share a word with anything. It gets its own few places.
        var all = Manual.Find(L.Lang, text, 60).Select((x, i) => (x.Chapter, x.Section, i)).ToList();
        var found = all.Where(x => x.Chapter.Id != Manual.Reference).Take(5).Concat(all.Where(x => x.Chapter.Id == Manual.Reference).Take(3)).OrderBy(x => x.i).Select(x => (x.Chapter, x.Section)).ToList();
        var here = action is null ? default : Manual.Chapters(L.Lang)[^1].Sections.Select(s => (Manual.Chapters(L.Lang)[^1], s)).FirstOrDefault(x => x.s.Action == action);
        if (here.s is not null && !found.Any(f => f.Section == here.s)) found.Insert(Math.Min(3, found.Count), here);
        var b = new StringBuilder("Sections of the manual:\n");
        var used = new List<(Chapter, Section)>();
        foreach (var (c, s) in found)
        {
            var t = Clean(s.Text);
            // The id is for flows and agents, a reader has no use for it.
            if (s.Action is not null) t = t[..Math.Max(0, t.LastIndexOf('\n'))].Trim();
            if (t.Length > Longest) t = t[..Longest] + " …";
            if (used.Count > 0 && b.Length + t.Length > Room) continue;
            used.Add((c, s));
            b.Append($"\n[{used.Count}] {(s.Action is not null ? (L.Lang == "en" ? "The action " : "Die Aktion ") + s.Title : s.Title == c.Title ? c.Title : c.Title + ": " + s.Title)}\n").Append(t).Append('\n');
        }
        if (past.Count > 0)
        {
            b.Append("\nConversation so far:\n");
            foreach (var p in past.TakeLast(3)) b.Append("User: ").AppendLine(p.Question).Append("You: ").AppendLine(p.Answer.Length > 500 ? p.Answer[..500] + " …" : p.Answer);
        }
        if (where.Length > 0) b.Append("\nWhat the user sees right now, only for questions about \"this\" or \"here\":\n").AppendLine(where.Trim());
        b.Append("\nQuestion: ").Append(question.Trim());
        return new(System, b.ToString(), used, words);
    }

    /// <summary>The section the quoted words come from, counted from 1, or 0 when they are invented. Small slips in copying are fine.</summary>
    static int Origin(string quote, AiQuestion q)
    {
        var w = TextIndex<int>.Words(quote);
        if (w.Count == 0) return 0;
        var (share, at) = q.Sections.Select((s, i) => (TextIndex<int>.Words(s.Section.Title + " " + s.Section.Text).ToHashSet() is var have ? w.Count(have.Contains) / (double)w.Count : 0, i + 1)).MaxBy(x => x.Item1);
        return share >= .75 ? at : 0;
    }

    /// <summary>Why a step failed. The cause is not in the manual, so the model may use what it knows about Windows here.</summary>
    /// <param name="remark">what the user adds, may be empty</param>
    public static AiQuestion Explain(Step? step, string error, string remark)
    {
        var d = step is null ? null : Host.Actions.Find(step.Action);
        string X(Text2 x) => L.T(x.De, x.En);
        var b = new StringBuilder();
        var used = new List<(Chapter, Section)>();
        if (d is not null)
        {
            b.Append("Failed action: ").AppendLine(X(d.Name));
            // As written in the flow, so variables appear by name and never with their value.
            foreach (var p in d.Params) if (step!.Params.TryGetValue(p.Name, out var v) && v.Length > 0) b.Append("  ").Append(X(p.Label)).Append(" = ").AppendLine(p.Options?.FirstOrDefault(o => o.Value == v) is { } o ? L.T(o.De, o.En) : AiFlow.Shown(p.Name, v));
            var r = Manual.Chapters(L.Lang)[^1];
            if (r.Sections.FirstOrDefault(s => s.Action == d.Id) is { } own) used.Add((r, own));
        }
        b.Append("Error message: ").AppendLine(error);
        if (remark.Length > 0) b.Append("The user adds: ").AppendLine(remark);
        used.AddRange(Manual.Find(L.Lang, error + " " + (d is null ? "" : X(d.Name)), 20).Where(x => x.Chapter.Id != Manual.Reference && x.Chapter.Id[..2] is "16" or "07").Take(2));
        b.Append("\nSections of the manual that may help:\n");
        foreach (var ((_, s), i) in used.Select((x, i) => (x, i + 1))) b.Append($"\n[{i}] {s.Title}\n").Append(Clean(s.Text) is var t && t.Length > 1500 ? t[..1500] + " …" : t).Append('\n');
        return new($"""
            You help users of AblaufPilot, a Windows program that automates work with flows. A step of a flow failed. Say in plain words what most likely went wrong and what to do about it.
            Answer with JSON:
            - "sections": the numbers of the manual sections that help with exactly this error. Often there is none.
            - "answer": two to four short sentences in {(L.Lang == "en" ? "English" : "German, addressing the user with \"du\", never \"Sie\"")}. First the cause, then the solution. Name actions and settings as they are called above, in **bold**. Use the real path or name from the step. If a setting of this action solves it, say which one.
            """, b.ToString().Trim(), used, [], true);
    }

    internal static JsonObject Schema(int n, bool free)
    {
        var r = new JsonObject
        {
            ["type"] = "object", ["additionalProperties"] = false, ["required"] = free ? new JsonArray("sections", "answer") : new JsonArray("quote", "sections", "answer"),
            ["properties"] = new JsonObject { ["sections"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "integer", ["enum"] = new JsonArray([.. Enumerable.Range(1, Math.Max(1, n)).Select(i => (JsonNode)i)]) } }, ["answer"] = new JsonObject { ["type"] = "string" } },
        };
        // The proof comes first, so the answer is written with it in view.
        if (!free) ((JsonObject)r["properties"]!).Insert(0, "quote", new JsonObject { ["type"] = "string" });
        return r;
    }

    public static async Task<AiReply> Answer(AiChat chat, AiQuestion q, CancellationToken ct)
    {
        List<Hit> Places(IEnumerable<int> l) => [.. l.Distinct().Where(i => i >= 1 && i <= q.Sections.Count).Select(i => q.Sections[i - 1]).Select(x => new Hit(x.Chapter.Id, x.Section.Slug, x.Section.Title, x.Chapter.Title))];
        // The nearest sections help only when they share a whole word with the question.
        AiReply Nothing() => new(false, "", Places(Enumerable.Range(1, q.Sections.Count).Where(i => TextIndex<int>.Words(q.Sections[i - 1].Section.Title + " " + q.Sections[i - 1].Section.Text).Intersect(q.Words).Any()).Take(3)));
        if (q.Sections.Count == 0 && !q.Free) return Nothing();
        try
        {
            var j = JsonNode.Parse(await chat(q.System, [new("user", q.User)], Schema(q.Sections.Count, q.Free), ct));
            var text = (j?["answer"]?.GetValue<string>() ?? "").Trim();
            if (q.Free) return new(text.Length > 0, text, Places((j?["sections"]?.AsArray().Select(x => x!.GetValue<int>()) ?? []).Take(2)));
            // Models copy a sentence more reliably than they name its number, so the quote decides which section comes first.
            var from = Origin(j?["quote"]?.GetValue<string>() ?? "", q);
            var places = Places((j?["sections"]?.AsArray().Select(x => x!.GetValue<int>()) ?? []).Prepend(from));
            // Numbered steps in one line are still a list.
            if (text.StartsWith("1. ")) text = Regex.Replace(text, @"(?<=\S) (?=\d\. \S)", "\n");
            // An answer with invented words as proof would be a guess.
            return from == 0 || text.Length == 0 || Regex.IsMatch(text, @"(keine Informationen|nicht im Handbuch|(does|do) not (contain|mention|provide)|no information)", RegexOptions.IgnoreCase) ? Nothing() : new(true, text, places[..Math.Min(3, places.Count)]);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new FlowException(L.T("Die Antwort war nicht lesbar. Bitte noch einmal fragen.", "The answer could not be read. Please ask again."), e); }
    }
}
