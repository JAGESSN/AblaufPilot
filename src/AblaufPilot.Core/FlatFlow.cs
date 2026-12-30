using System.Text.Json;
using System.Text.Json.Serialization;

namespace AblaufPilot.Core;

/// <summary>
/// A flow as a plain list with nesting levels. Language models write this far more reliably than a nested tree,
/// so the assistant and connected agents both use it.
/// </summary>
public sealed class FlatStep
{
    public string? Id { get; set; }
    public string Action { get; set; } = "";
    public int Depth { get; set; }
    [JsonConverter(typeof(LooseMap))] public OrderedDictionary<string, string>? Params { get; set; }
    [JsonConverter(typeof(LooseMap))] public OrderedDictionary<string, string>? Outputs { get; set; }
    public bool? Disabled { get; set; }
    public ErrorPolicy? OnError { get; set; }
}

/// <summary>Something that does not fit. Step counts from 1, 0 means the flow as a whole.</summary>
public sealed record Flaw(int Step, string Action, string? Param, string Message)
{
    public override string ToString() => (Step > 0 ? "#" + Step + " " + Action : Action) + (Param is null ? "" : " [" + Param + "]") + ": " + Message;
}

public static class FlatFlow
{
    public static List<FlatStep> Flatten(IEnumerable<Step>? steps, int depth = 0) => [.. (steps ?? []).SelectMany(s => Flatten(s.Children, depth + 1).Prepend(
        new FlatStep { Id = s.Id, Action = s.Action, Depth = depth, Params = s.Params.Count > 0 ? s.Params : null, Outputs = s.Outputs, Disabled = s.Disabled, OnError = s.OnError }))];

    /// <summary>
    /// Builds the tree. Only known actions, parameters and choices get in; everything left out is reported.
    /// What has just one sensible reading is corrected silently: the label of a choice instead of its value, or an "else" one level too deep.
    /// </summary>
    public static List<Step> Build(Registry reg, IEnumerable<FlatStep> flat, List<Flaw> flaws, bool missingAsComment = false)
    {
        var root = new List<Step>();
        var open = new Stack<(int Depth, Shape Shape, List<Step> Kids)>();
        var ids = new HashSet<string>();
        var n = 0;
        foreach (var r in flat)
        {
            n++;
            var name = (r.Action ?? "").Trim();
            var d = reg.Find(name) ?? reg.Actions.Values.FirstOrDefault(a => a.Id.Equals(name, StringComparison.OrdinalIgnoreCase));
            var s = new Step { Action = d?.Id ?? "flow.comment", Disabled = r.Disabled == true ? true : null, OnError = r.OnError };
            if (r.Id is { Length: > 0 } id && ids.Add(id)) s.Id = id; else ids.Add(s.Id);
            if (d is null)
            {
                var near = reg.Search(name.Replace('.', ' ').Replace('_', ' '), 3).Select(a => a.Id).ToList();
                flaws.Add(new(n, name, null, L.T("Diese Aktion gibt es nicht.", "This action does not exist.") + (near.Count > 0 ? L.T(" Ähnlich: ", " Similar: ") + string.Join(", ", near) : "")));
                s.Params["text"] = L.T("Hier fehlt eine Aktion: ", "An action is missing here: ") + name.Replace("%", "%%");
            }
            else Fill(d, r, s, n, flaws);

            while (open.Count > 0 && open.Peek().Depth >= r.Depth) open.Pop();
            var list = Target();
            Shape? Last() => list.LastOrDefault(x => x.Action != "flow.comment") is { } l ? reg.Find(l.Action)?.Shape : null;
            if (d?.Shape is Shape.Else or Shape.ElseIf && Last() is not (Shape.If or Shape.ElseIf) && open.Count > 0 && open.Peek().Shape is Shape.If or Shape.ElseIf) { open.Pop(); list = Target(); }
            else if (d?.Shape is Shape.Case or Shape.Default && !(open.Count > 0 && open.Peek().Shape == Shape.Switch) && Last() == Shape.Switch) list = list.Last(x => reg.Find(x.Action)?.Shape == Shape.Switch).Children!;
            else if (r.Depth > 0 && (open.Count == 0 || open.Peek().Depth < r.Depth - 1)) flaws.Add(new(n, name, null, L.T($"Ebene {r.Depth} passt nicht, darüber steht kein Schritt, der andere enthalten kann.", $"Depth {r.Depth} does not fit, no step above it can contain others.")));
            if (d is not null || missingAsComment) list.Add(s);
            if (d is not null && d.Shape is not (Shape.Step or Shape.Label or Shape.Comment)) open.Push((r.Depth, d.Shape, s.Children = []));
        }
        return root;
        List<Step> Target() => open.Count > 0 ? open.Peek().Kids : root;
    }

    static void Fill(ActionDef d, FlatStep r, Step s, int n, List<Flaw> flaws)
    {
        foreach (var (k, given) in r.Params ?? [])
        {
            var p = d.Params.Find(x => x.Name.Equals(k, StringComparison.OrdinalIgnoreCase));
            if (p is null) { flaws.Add(new(n, d.Id, k, L.T("Diesen Parameter gibt es nicht und er wurde weggelassen. Möglich: ", "This parameter does not exist and was left out. Possible: ") + (d.Params.Count > 0 ? string.Join(", ", d.Params.Select(x => x.Name)) : "–"))); continue; }
            var v = given ?? "";
            if (!v.Contains('%'))
            {
                bool Same(string x) => x.Equals(v.Trim(), StringComparison.OrdinalIgnoreCase);
                var fit = p.Type switch
                {
                    "enum" => (p.Options!.FirstOrDefault(o => o.Value == v) ?? p.Options!.FirstOrDefault(o => Same(o.Value) || Same(o.De) || Same(o.En)))?.Value,
                    "bool" => v.Trim().ToLowerInvariant() switch { "true" or "yes" or "ja" or "1" => "true", "false" or "no" or "nein" or "0" or "" => "false", _ => null },
                    _ => v,
                };
                if (fit is null) { flaws.Add(new(n, d.Id, p.Name, L.T($"„{v}“ passt nicht und wurde weggelassen. Möglich: ", $"\"{v}\" does not fit and was left out. Possible: ") + (p.Type == "bool" ? "true, false" : string.Join(", ", p.Options!.Select(o => o.Value))))); continue; }
                v = fit;
            }
            if (v != p.Default) s.Params[p.Name] = v;
        }
        foreach (var (k, given) in r.Outputs ?? [])
        {
            var o = d.Outputs.Find(x => x.Name.Equals(k, StringComparison.OrdinalIgnoreCase));
            if (o is null) flaws.Add(new(n, d.Id, k, L.T("Dieses Ergebnis gibt es nicht. Möglich: ", "This output does not exist. Possible: ") + (d.Outputs.Count > 0 ? string.Join(", ", d.Outputs.Select(x => x.Name)) : "–")));
            else if (given?.Trim('%', ' ') is { Length: > 0 } v && v != o.Name) (s.Outputs ??= [])[o.Name] = v;
        }
    }

    /// <summary>The findings of the validator with step numbers as in the flat list of the subflow.</summary>
    public static List<(string Level, string Subflow, Flaw Flaw)> Check(Registry reg, Flow flow, IEnumerable<UiElement> elements)
    {
        var at = flow.Subflows.SelectMany(f => Flatten(f.Steps).Select((s, i) => (s.Id, s.Action, Nr: i + 1))).DistinctBy(x => x.Id).ToDictionary(x => x.Id!);
        return [.. Validator.Check(reg, flow, elements).Select(i => (i.Level, i.Subflow, new Flaw(at[i.StepId].Nr, at[i.StepId].Action, i.Param, i.Message)))];
    }

    /// <summary>One line per action: id (name): parameters -> outputs.</summary>
    public static string Line(ActionDef a) => a.Id + " (" + a.Name.En + ")"
        + (a.Params.Count > 0 ? ": " + string.Join(", ", a.Params.Select(p => p.Name + (p.Type == "enum" ? "=" + string.Join("|", p.Options!.Select(o => o.Value)) : p.Type == "bool" ? "=" + p.Default + "|" + (p.Default == "true" ? "false" : "true") : (p.Required ? "*" : "") + (p.Default.Length > 0 ? "=" + p.Default : "")) + (p.When is null ? "" : "[" + p.When + "]"))) : "")
        + (a.Outputs.Count > 0 ? " -> " + string.Join(", ", a.Outputs.Select(o => o.Name)) : "");
    public const string LineLegend = "* marks required, = shows the default, | separates allowed values (the first is the default), [x=y] means only used then.";
}

/// <summary>Accepts {"a": 1} as well as [{"name": "a", "value": "1"}]; both occur when models write JSON. Values become text.</summary>
public sealed class LooseMap : JsonConverter<OrderedDictionary<string, string>>
{
    public override OrderedDictionary<string, string> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var e = JsonElement.ParseValue(ref reader);
        var r = new OrderedDictionary<string, string>();
        if (e.ValueKind == JsonValueKind.Object) foreach (var p in e.EnumerateObject()) r[p.Name] = Text(p.Value);
        else if (e.ValueKind == JsonValueKind.Array)
            foreach (var x in e.EnumerateArray())
                if (x.ValueKind == JsonValueKind.Object && x.TryGetProperty("name", out var k) && k.GetString() is { } key) r[key] = x.TryGetProperty("value", out var v) ? Text(v) : "";
                else throw new JsonException();
        else if (e.ValueKind != JsonValueKind.Null) throw new JsonException();
        return r;
    }
    static string Text(JsonElement v) => v.ValueKind switch { JsonValueKind.String => v.GetString()!, JsonValueKind.Null => "", JsonValueKind.True => "true", JsonValueKind.False => "false", _ => v.GetRawText() };
    public override void Write(Utf8JsonWriter w, OrderedDictionary<string, string> value, JsonSerializerOptions options)
    {
        w.WriteStartObject();
        foreach (var (k, v) in value) w.WriteString(k, v);
        w.WriteEndObject();
    }
}
