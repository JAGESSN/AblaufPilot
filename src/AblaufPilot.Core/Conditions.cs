using System.Text.RegularExpressions;

namespace AblaufPilot.Core;

public static class Conditions
{
    public static readonly string[] Ops =
    [
        "eq|ist gleich|equals", "ne|ist nicht gleich|does not equal", "gt|ist größer als|is greater than", "ge|ist größer oder gleich|is greater or equal",
        "lt|ist kleiner als|is less than", "le|ist kleiner oder gleich|is less or equal", "contains|enthält|contains", "notContains|enthält nicht|does not contain",
        "starts|beginnt mit|starts with", "ends|endet mit|ends with", "empty|ist leer|is empty", "notEmpty|ist nicht leer|is not empty",
        "true|ist wahr|is true", "matches|passt auf Regex|matches regex",
    ];

    public static ActionDef Compare(this ActionDef a) => a
        .Text("left", "Erster Wert", "First value").Enum("op", "Vergleich", "Operator", Ops)
        .Text("right", "Zweiter Wert", "Second value", when: "op=eq|ne|gt|ge|lt|le|contains|notContains|starts|ends|matches")
        .Bool("ignoreCase", "Groß-/Kleinschreibung ignorieren", "Ignore case", when: "op=eq|ne|contains|notContains|starts|ends|matches");

    public static bool Test(Ctx c) => Test(c.Value("left"), c.Text("op"), c.Value("right"), c.Bool("ignoreCase"));

    public static bool Test(object? a, string op, object? b, bool ic)
    {
        var cmp = ic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return op switch
        {
            "eq" => Val.AreEqual(a, b, ic), "ne" => !Val.AreEqual(a, b, ic),
            "gt" => Val.Compare(a, b) > 0, "ge" => Val.Compare(a, b) >= 0, "lt" => Val.Compare(a, b) < 0, "le" => Val.Compare(a, b) <= 0,
            "contains" => Has(), "notContains" => !Has(),
            "starts" => Val.Raw(a).StartsWith(Val.Raw(b), cmp), "ends" => Val.Raw(a).EndsWith(Val.Raw(b), cmp),
            "empty" => Val.IsEmpty(a), "notEmpty" => !Val.IsEmpty(a), "true" => Val.ToBool(a),
            "matches" => Regex.IsMatch(Val.Raw(a), Val.Raw(b), ic ? RegexOptions.IgnoreCase : RegexOptions.None, TimeSpan.FromSeconds(5)),
            _ => throw new FlowException(L.T($"Unbekannter Vergleich „{op}“.", $"Unknown operator \"{op}\".")),
        };
        bool Has() => a is List<object?> l ? l.Any(x => Val.AreEqual(x, b, ic)) : Val.Raw(a).Contains(Val.Raw(b), cmp);
    }
}
