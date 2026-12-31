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

    [Fact]
    public void One_table_in_a_list_is_that_table()
    {
        var t = new Table(["A"]);
        Assert.Same(t, Val.ToTable(new List<object?> { t }));
        Assert.Throws<FlowException>(() => Val.ToTable(new List<object?> { t, t }));
    }

    [Fact]
    public void Collected_rows_are_a_table_for_reading()
    {
        var t = new Table(["Name", "Bestand"]); t.AddRow(["Schraube", "3"]); t.AddRow(["Nagel", "1"]);
        var r = Val.RowsOrTable(new List<object?> { new TableRow(t, t.Rows[1]) });
        Assert.Equal("Name,Bestand|Nagel,1", string.Join(",", r.Columns) + "|" + string.Join(",", r.Rows[0]));
        Assert.Empty(Val.RowsOrTable(new List<object?>()).Rows);
        Assert.Equal(["x", "y"], Val.RowsOrTable(new List<object?> { "x", "y" }).Rows.Single());
        Assert.Equal(2, Val.RowsOrTable(new List<object?> { new List<object?> { "x" }, new List<object?> { "y" } }).Rows.Count);
        Assert.Throws<FlowException>(() => Val.RowsOrTable("x"));
    }

    [Fact]
    public void Count_names_the_rows_of_a_table()
    {
        var t = new Table(["A"]); t.AddRow(["1"]); t.AddRow(["2"]);
        Assert.Equal("2", Val.ToText(Expr.Eval("%T.Count%", (string _, out object? v) => { v = t; return true; })));
    }

    [Theory]
    [InlineData("%Sum + Cell%", "50")] [InlineData("%Cell + Sum%", "50")] [InlineData("%Cell + Cell%", "5050")] [InlineData("%Sum + Name%", "0Anna")] [InlineData("%Name + Sum%", "Anna0")] [InlineData("%Sum + Empty%", "0")]
    public void A_number_plus_digits_from_a_file_is_a_sum(string text, string right) =>
        Assert.Equal(right, Val.ToText(Expr.Eval(text, (string n, out object? v) => { v = n switch { "Sum" => 0d, "Cell" => "50", "Name" => "Anna", _ => "" }; return true; })));
}
