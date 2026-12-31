using AblaufPilot.App;
namespace AblaufPilot.Tests;

/// <summary>Values that nearly fit an action, and must neither fail nor quietly do harm.</summary>
public class ListsAndTablesTests
{
    [Fact]
    public void A_text_action_without_text_is_refused()
    {
        // It used to work on an empty text, and the file written afterwards was empty.
        var flow = new Flow { Name = "T", Subflows = [new() { Name = "Main", Steps = [new() { Id = "a", Action = "text.replace", Params = new() { ["find"] = "a", ["with"] = "b" } }] }] };
        Assert.Contains(Validator.Check(Host.Actions, flow, []), x => x.Level == "error" && x.Param == "text");
        flow.Subflows[0].Steps[0].Params["text"] = "%Empty%"; flow.Variables.Add(new() { Name = "Empty" });
        Assert.DoesNotContain(Validator.Check(Host.Actions, flow, []), x => x.Level == "error");
    }

    [Fact]
    public void The_last_line_break_is_no_line()
    {
        Assert.Equal(["a", "b"], Val.ToList("a\r\nb\r\n"));
        Assert.Equal(["a", "", "b"], Val.ToList("a\n\nb"));
        Assert.Empty(Val.ToList(""));
    }
}
