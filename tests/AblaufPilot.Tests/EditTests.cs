using System.Text.Json;
using AblaufPilot.App;

namespace AblaufPilot.Tests;

/// <summary>Changes the assistant makes to a flow that exists. The model only names them, everything here is the program's part.</summary>
public class EditTests
{
    static Step S(string id, string action, string p = "", params Step[] inside) => new() { Id = id, Action = action, Params = new(p.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=', 2)).Select(x => KeyValuePair.Create(x[0], x[1]))), Children = inside.Length > 0 ? [.. inside] : null };
    static AiOpen Open(params Step[] steps) => new(new Flow { Name = "T", Subflows = [new() { Name = "Main", Steps = [.. steps] }] }, "Main", []);
    static AiOpen Copying() => Open(S("a", "folder.files", @"folder=C:\In|filter=*.pdf"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")), S("d", "dialog.message", "text=Fertig"));
    static (AiAnswer A, List<string> Wrong) Do(AiOpen o, string wish, string changes) { var r = AiFlow.ReadEdit("{\"changes\":[" + changes + "],\"text\":\"ok\"}", wish, o, []); return (r.Answer, r.Wrong); }
    static string Ids(IEnumerable<Step> l) => string.Join(" ", l.Select(s => (s.Id.Length > 1 ? "+" + s.Action : s.Id) + (s.Children is { Count: > 0 } c ? "(" + Ids(c) + ")" : "")));
    static string Now(AiAnswer a) => a.Edited is null ? "same" : Ids(a.Edited.Main.Steps);

    /// <summary>Large models count the level of new steps from the start of the flow.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void The_level_of_new_steps_counts_from_where_they_go(int up)
    {
        var (a, wrong) = Do(Copying(), "Kopiere die Dateien zusätzlich nach F:\\Zwei, wenn es sie gibt", $$"""{"do":"insert","place":"after","step":3,"steps":[{"action":"file.if","depth":{{up}},"params":[{"name":"file","value":"%CurrentItem%"},{"name":"state","value":"exists"}]},{"action":"file.copy","depth":{{up + 1}},"params":[{"name":"source","value":"%CurrentItem%"},{"name":"target","value":"F:\\Zwei"}]}]}""");
        Assert.Empty(wrong);
        Assert.Equal("a b(c +file.if(+file.copy)) d", Now(a));
    }

    [Fact]
    public void Single_changes_leave_every_other_step_alone()
    {
        var o = Copying();
        var before = JsonSerializer.Serialize(o.Flow, Paths.Json);
        var (a, wrong) = Do(o, "Schreib Erledigt in die Meldung", """{"do":"change","step":4,"params":{"text":"Erledigt"}}""");
        Assert.Empty(wrong);
        Assert.Equal("a b(c) d", Now(a));
        Assert.Equal("Erledigt", a.Edited!.Main.Steps[2].Params["text"]);
        Assert.Equal(before, JsonSerializer.Serialize(o.Flow, Paths.Json)); // the open flow is only a template
        a.Edited.Main.Steps[2].Params["text"] = "Fertig";
        Assert.Equal(before, JsonSerializer.Serialize(a.Edited, Paths.Json));
    }

    [Fact]
    public void Numbers_mean_the_flow_as_shown_even_after_other_changes()
    {
        var (a, wrong) = Do(Copying(), "Warte vorher und lösche die Meldung", """{"do":"insert","place":"before","step":1,"steps":[{"action":"flow.wait","params":{"seconds":"2"}}]},{"do":"remove","step":4}""");
        Assert.Empty(wrong);
        Assert.Equal("+flow.wait a b(c)", Now(a));
    }

    [Fact]
    public void Wrap_and_unwrap_keep_what_is_inside()
    {
        var (a, wrong) = Do(Copying(), "Zeig die Meldung nur, wenn es Dateien gibt", """{"do":"wrap","step":4,"to":4,"with":{"action":"if.if","params":{"left":"%Files.Count%","op":"gt","right":"0"}}}""");
        Assert.Empty(wrong);
        Assert.Equal("a b(c) +if.if(d)", Now(a));
        (a, _) = Do(Open(S("l", "loop.count", "from=1|to=3", S("x", "flow.wait", "seconds=1"), S("y", "dialog.message", "text=Hallo"))), "Nimm die Schleife weg, aber lass die Schritte stehen", """{"do":"unwrap","step":1}""");
        Assert.Equal("x y", Now(a));
    }

    [Fact]
    public void Move_and_copy()
    {
        Assert.Equal("d a b(c)", Now(Do(Copying(), "Meldung an den Anfang", """{"do":"move","step":4,"place":"before","to":1}""").A));
        var (a, _) = Do(Copying(), "Kopier die Meldung an den Anfang", """{"do":"copy","step":4,"place":"before","to":1}""");
        Assert.Equal("+dialog.message a b(c) d", Now(a));
        Assert.Equal(5, FlatFlow.Flatten(a.Edited!.Main.Steps).Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public void Nothing_disappears_that_nobody_wanted_gone()
    {
        var (a, wrong) = Do(Copying(), "Schreib Erledigt in die Meldung", """{"do":"remove","step":2}""");
        Assert.NotEmpty(wrong);
        Assert.Equal("same", Now(a));
        // A new name nobody asked for is not carried out either.
        (a, _) = Do(Copying(), "Schreib Erledigt in die Meldung", """{"do":"rename","old":"Files","new":"Dateien"},{"do":"change","step":4,"params":{"text":"Erledigt"}}""");
        Assert.Equal("%Files%", a.Edited!.Main.Steps[1].Params["list"]);
    }

    [Fact]
    public void Nonsense_changes_nothing_and_is_named()
    {
        foreach (var c in new[] { """{"do":"change","step":99,"params":{"text":"x"}}""", """{"do":"move","step":2,"place":"inside","to":3}""", """{"do":"change","step":4,"params":{"text":"Fertig"}}""", """{"do":"tanzen","step":1}""" })
        {
            var (a, wrong) = Do(Copying(), "Mach etwas", c);
            Assert.NotEmpty(wrong);
            Assert.Equal("same", Now(a));
        }
    }

    [Fact]
    public void Passwords_stay_out_of_what_the_model_sees()
    {
        var with = Host.Actions.Find("web.request") ?? Host.Actions.Actions.Values.First(a => a.Params.Any(p => p.Name == "password"));
        const string name = "password";
        var o = Open(new Step { Id = "a", Action = with.Id, Params = new() { [name] = "geheim123" } });
        Assert.DoesNotContain("geheim123", AiFlow.Situation(o, ""));
        var m = new Ai(() => new() { Provider = "ollama", Model = "x", Url = "http://localhost:11434" }).Prepare("Warte danach", o.Flow, []);
        Assert.Contains("1. " + with.Id, m.User);
        Assert.DoesNotContain("geheim123", m.User);
        // A literal percent sign does not make a variable of it, a real variable stays readable.
        Assert.True(AiFlow.Secret(name, "Geheim%%1") && AiFlow.Secret(name, "100% sicher %a") && !AiFlow.Secret(name, "%Login.Password%"));
        // The mask must never become the new value.
        var (a, _) = Do(o, "Warte danach", "{\"do\":\"change\",\"step\":1,\"params\":{\"" + name + "\":\"•••\"}},{\"do\":\"insert\",\"place\":\"after\",\"step\":1,\"steps\":[{\"action\":\"flow.wait\",\"params\":{\"seconds\":\"1\"}}]}");
        Assert.True(a.Edited is null || a.Edited.Main.Steps[0].Params[name] == "geheim123");
    }

    [Fact]
    public void Lines_written_in_a_new_loop_are_added()
    {
        var (a, _) = Do(Copying(), "Schreib jeden Namen in C:\\liste.txt", """{"do":"insert","place":"after","step":3,"steps":[{"action":"file.write","params":{"file":"C:\\liste.txt","text":"%CurrentItem.Name%","mode":"overwrite"}}]}""");
        Assert.Equal("append", a.Edited!.Main.Steps[1].Children![1].Params["mode"]);
    }

    static AiAnswer Build(string steps, string wish = "") => AiFlow.Read("{\"steps\":[" + steps + "],\"text\":\"\"}", [], [], true, wish).Answer;

    [Fact]
    public void Two_questions_never_share_one_variable()
    {
        var (a, _) = Do(Open(S("a", "dialog.input", "text=Name?"), S("b", "dialog.message", "text=Hallo %UserInput%")), "Frag auch nach dem Alter", """{"do":"insert","place":"after","step":2,"steps":[{"action":"dialog.input","params":{"text":"Alter?"}},{"action":"dialog.message","params":{"text":"%UserInput% Jahre"}}]}""");
        var l = a.Edited!.Main.Steps;
        Assert.Equal("Hallo %UserInput%", l[1].Params["text"]);
        Assert.Equal("UserInput2", l[2].Outputs!["UserInput"]);
        Assert.Equal("%UserInput2% Jahre", l[3].Params["text"]);
        // A telling name that is forgotten further down.
        l = Build("""{"action":"dialog.input","params":{"text":"Stadt?"},"outputs":{"UserInput":"Stadt"}},{"action":"dialog.message","params":{"text":"%UserInput%"}}""").Steps;
        Assert.Equal("%" + (l[0].Outputs?.GetValueOrDefault("UserInput") ?? "UserInput") + "%", l[1].Params["text"]);
    }

    [Fact]
    public void A_counter_starts_before_the_loop()
    {
        const string loop = """{"action":"loop.count","params":{"from":"1","to":"3"},"steps":[{"action":"var.increase","params":{"name":"N"}}]}""", end = """{"action":"dialog.message","params":{"text":"%N%"}}""";
        foreach (var l in new[] { Build(loop + "," + end).Steps, Build(loop + "," + end + """,{"action":"var.set","params":{"name":"N","value":"0"}}""").Steps, Build("""{"action":"var.set","params":{"name":"N","value":"0"}},""" + loop + "," + end).Steps })
            Assert.Equal("var.set loop.count dialog.message", string.Join(" ", l.Select(s => s.Action)));
    }

    [Fact]
    public void An_ending_becomes_the_filter_of_the_list()
    {
        string Flow(string ext, string more = "") => """{"action":"folder.files","params":{"folder":"C:\\In"}},{"action":"loop.foreach","params":{"list":"%Files%"},"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Extension%","op":"eq","right":"EXT"},"steps":[{"action":"file.copy","params":{"source":"%CurrentItem%","target":"D:\\Out"}}]MORE}]}""".Replace("EXT", ext).Replace("MORE", more);
        foreach (var ext in new[] { ".pdf", "pdf" })
        {
            var l = Build(Flow(ext)).Steps;
            Assert.Equal("*.pdf", l[0].Params["filter"]);
            Assert.Equal("file.copy", Assert.Single(l[1].Children!).Action);
        }
        // Something happens with the others, so the condition stays.
        var kept = Build(Flow("pdf", ""","else":[{"action":"flow.log","params":{"text":"x"}}]""")).Steps;
        Assert.Equal(".pdf", kept[1].Children![0].Params["right"]);
        Assert.False(kept[0].Params.ContainsKey("filter"));
    }

    [Fact]
    public void A_second_condition_does_not_replace_the_first()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "if.if", "left=%CurrentItem.Extension%|right=.pdf", S("d", "file.copy", @"source=%CurrentItem%|target=D:\Out"))));
        const string change = """{"do":"change","step":3,"params":{"left":"%CurrentItem.Size%","op":"gt","right":"1048576"}}""";
        Assert.Equal("same", Now(Do(o, "Nur Dateien größer als 1 MB", change).A));
        Assert.Equal("%CurrentItem.Size%", Do(o, "Ändere die Bedingung auf größer als 1 MB", change).A.Edited!.Main.Steps[1].Children![0].Params["left"]);
    }

    [Fact]
    public void A_condition_on_an_answer_stands_behind_the_question()
    {
        var o = Open(new Step { Id = "a", Action = "dialog.input", Params = new() { ["text"] = "Alter?" }, Outputs = new() { ["UserInput"] = "Alter" } });
        var (a, wrong) = Do(o, "Unter 18 Nein, sonst Ja", """{"do":"wrap","step":1,"to":1,"with":{"action":"if.if","params":{"left":"%Alter%","op":"lt","right":"18"}}},{"do":"insert","place":"inside","step":1,"steps":[{"action":"dialog.message","params":{"text":"Nein"}}]},{"do":"insert","place":"else","step":1,"steps":[{"action":"dialog.message","params":{"text":"Ja"}}]}""");
        Assert.Empty(wrong);
        Assert.Equal("a +if.if(+dialog.message) +if.else(+dialog.message)", Now(a));
    }

    [Fact]
    public void Several_things_behind_one_step_keep_their_order()
    {
        var (a, _) = Do(Copying(), "Danach A, dann B", """{"do":"insert","place":"after","step":4,"steps":[{"action":"flow.log","params":{"text":"A"}}]},{"do":"insert","place":"after","step":4,"steps":[{"action":"flow.log","params":{"text":"B"}}]}""");
        Assert.Equal("A B", string.Join(" ", a.Edited!.Main.Steps.Skip(3).Select(s => s.Params["text"])));
    }

    [Fact]
    public void Only_what_a_condition_lets_through_is_counted()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out"), S("d", "flow.log", "text=x")), S("e", "dialog.message", "text=Es waren %Files.Count%"));
        // The model leaves the condition empty next to the steps.
        var (a, _) = Do(o, "Nur die, die größer als 1 MB sind", """{"do":"insert","place":"after","step":4,"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Size%","op":"gt","right":"1048576"}}]}""");
        var l = a.Edited!.Main.Steps;
        Assert.Equal("folder.files var.set loop.foreach dialog.message", string.Join(" ", l.Select(s => s.Action)));
        Assert.Equal("file.copy var.increase flow.log", string.Join(" ", Assert.Single(l[2].Children!).Children!.Select(s => s.Action)));
        Assert.Equal("Es waren %Anzahl%", l[3].Params["text"]);
    }

    [Fact]
    public void Skipping_one_item_leaves_nothing_of_it_behind()
    {
        var o = Open(S("a", "file.read", @"file=C:\n.txt|as=list"), S("b", "loop.foreach", "list=%FileContents%", S("c", "var.set", "name=G|value=Hi %CurrentItem%"), S("d", "file.write", @"file=C:\h.txt|text=%G%|mode=append")));
        // Only the first of two steps that belong together was wrapped: Ben would get the greeting of Anna.
        var l = Do(o, "Skip Ben", """{"do":"wrap","step":3,"to":3,"with":{"action":"if.if","params":{"left":"%CurrentItem%","op":"ne","right":"Ben"}}}""").A.Edited!.Main.Steps[1].Children!;
        Assert.Equal("c d", string.Join(" ", Assert.Single(l).Children!.Select(s => s.Id)));
        // In front of the loop there is no item, and going on when it is not Ben would be the wrong way round.
        l = Do(o, "Skip Ben", """{"do":"insert","place":"before","step":2,"steps":[{"action":"if.if","params":{"left":"%CurrentItem%","op":"ne","right":"Ben"},"steps":[{"action":"loop.next"}]}]}""").A.Edited!.Main.Steps[1].Children!;
        Assert.Equal("if.if var.set file.write", string.Join(" ", l.Select(s => s.Action)));
        Assert.Equal("eq", l[0].Params.GetValueOrDefault("op", "eq"));
        Assert.Equal("loop.next", Assert.Single(l[0].Children!).Action);
        // "Does not begin with" does not exist, so those are skipped.
        l = Do(o, "Überspring alle, die mit B beginnen", """{"do":"wrap","step":3,"to":4,"with":{"action":"if.if","params":{"left":"%CurrentItem%","op":"ne","right":"B"}}}""").A.Edited!.Main.Steps[1].Children!;
        Assert.Equal("if.if var.set file.write", string.Join(" ", l.Select(s => s.Action)));
        Assert.Equal("starts", l[0].Params["op"]);
    }

    [Fact]
    public void The_columns_of_a_named_table_are_known()
    {
        var f = Path.Combine(Path.GetTempPath(), "ap-" + Guid.NewGuid().ToString("n") + ".csv");
        try
        {
            File.WriteAllText(f, "\"Name\";Betrag\r\nAnna;1,5\r\n");
            Assert.Equal("Name|Betrag", string.Join("|", Assert.Single(AiFlow.Columns("Lies " + f + " und zeig alles", null)).Columns));
            Assert.Empty(AiFlow.Columns(@"Lies C:\gibt\es\nicht.csv", null));
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void A_wish_for_more_takes_nothing_away()
    {
        var o = Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "if.if", "left=%CurrentItem.Extension%|right=.pdf", S("d", "file.copy", @"source=%CurrentItem%|target=D:\Out"))));
        // A condition in place of the old one: both have to hold.
        var l = Do(o, "Kopiere nur Dateien, die größer als 1 MB sind", """{"do":"replace","step":3,"steps":[{"action":"if.if","params":{"left":"%CurrentItem.Size%","op":"gt","right":"1048576"},"steps":[{"action":"file.copy","params":{"source":"%CurrentItem%","target":"D:\\Out"}}]}]}""").A.Edited!.Main.Steps[1].Children!;
        Assert.Equal("c", Assert.Single(Assert.Single(l).Children!).Id);
        // Writing the number is no reason to take out the step that writes the lines.
        o = Open(S("a", "file.write", @"file=C:\g.txt|text=%Name%|mode=append"));
        Assert.NotEmpty(Do(o, "Schreib die Anzahl in die letzte Zeile", """{"do":"remove","step":1},{"do":"insert","place":"after","step":1,"steps":[{"action":"file.write","params":{"file":"C:\\g.txt","text":"Anzahl: 3"}}]}""").Wrong);
    }

    [Fact]
    public void Once_and_every_time_are_told_apart()
    {
        // Behind the loop although every single file is meant.
        Assert.Equal("flow.wait file.copy", string.Join(" ", Do(Files(), "Warte vor jedem Kopieren 1 Sekunde", """{"do":"insert","place":"after","step":2,"steps":[{"action":"flow.wait","params":{"seconds":"1"}}]}""").A.Edited!.Main.Steps[1].Children!.Select(s => s.Action)));
        // Asked for every file although once is meant.
        var l = Do(Files(), "Frag vorher, ob kopiert werden soll", """{"do":"insert","place":"before","step":3,"steps":[{"action":"dialog.message","params":{"text":"Kopieren?","buttons":"Yes,No"}}]},{"do":"wrap","step":3,"to":3,"with":{"action":"if.if","params":{"left":"%ButtonPressed%","right":"Yes"}}}""").A.Edited!.Main.Steps;
        Assert.Equal("folder.files dialog.message if.if", string.Join(" ", l.Select(s => s.Action)));
        Assert.Equal("c", Assert.Single(Assert.Single(l[2].Children!).Children!).Id);
        static AiOpen Files() => Open(S("a", "folder.files", @"folder=C:\In"), S("b", "loop.foreach", "list=%Files%", S("c", "file.copy", @"source=%CurrentItem%|target=D:\Out")));
    }
}
