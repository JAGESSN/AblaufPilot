using System.Text.Json.Serialization;

namespace AblaufPilot.Core;

public sealed record Text2(string De, string En);
public sealed record Option(string Value, string De, string En);

/// <summary>Type: text, multiline, number, bool, enum, file, folder, save, element, image, credential, flow, subflow, label, code, key.</summary>
public sealed record ParamDef(string Name, string Type, Text2 Label)
{
    public bool Required { get; init; }
    public string Default { get; init; } = "";
    public IReadOnlyList<Option>? Options { get; init; }
    /// <summary>"param=value|value": only shown and only required when the other parameter has one of the values.</summary>
    public string? When { get; init; }
}
public sealed record OutputDef(string Name, Text2 Label);

/// <summary>Shape tells the designer and the engine how a step nests.</summary>
public enum Shape { Step, If, ElseIf, Else, Loop, Switch, Case, Default, Region, OnError, Label, Comment }

public sealed class ActionDef
{
    public required string Id { get; init; }
    public required string Group { get; init; }
    public required Text2 Name { get; init; }
    /// <summary>One or two sentences on what the action is for. Help, search, assistant and agents all use this text.</summary>
    public Text2 About { get; set; } = new("", "");
    public Shape Shape { get; init; } = Shape.Step;
    public List<ParamDef> Params { get; } = [];
    public List<OutputDef> Outputs { get; } = [];
    public string Keywords { get; set; } = "";
    /// <summary>Permanently destroys something or ends the session. The assistant preview marks these.</summary>
    public bool Risky { get; set; }
    [JsonIgnore] public Func<Ctx, Task>? Run { get; set; }
    [JsonIgnore] public Func<Ctx, Task<bool>>? Condition { get; set; }

    ActionDef Add(ParamDef p) { Params.Add(p); return this; }
    public ActionDef P(string name, string type, string de, string en, bool req = false, string def = "", string? when = null) =>
        Add(new(name, type, new(de, en)) { Required = req, Default = def, When = when });
    public ActionDef Text(string name, string de, string en, bool req = false, string def = "", string? when = null) => P(name, "text", de, en, req, def, when);
    public ActionDef Multi(string name, string de, string en, bool req = false, string def = "", string? when = null) => P(name, "multiline", de, en, req, def, when);
    public ActionDef Num(string name, string de, string en, string def = "", bool req = true, string? when = null) => P(name, "number", de, en, req, def, when);
    public ActionDef Bool(string name, string de, string en, bool def = false, string? when = null) => P(name, "bool", de, en, false, def ? "true" : "false", when);
    /// <summary>Options as "value|Deutsch|English"; the first one is the default.</summary>
    public ActionDef Enum(string name, string de, string en, params string[] options)
    {
        string? when = null;
        if (options[0].StartsWith("when:")) { when = options[0][5..]; options = options[1..]; }
        var o = options.Select(x => x.Split('|')).Select(x => new Option(x[0], x.Length > 1 ? x[1] : x[0], x.Length > 2 ? x[2] : x.Length > 1 ? x[1] : x[0])).ToList();
        return Add(new(name, "enum", new(de, en)) { Required = true, Default = o[0].Value, Options = o, When = when });
    }
    public ActionDef Out(string name, string de, string en) { Outputs.Add(new(name, new(de, en))); return this; }
    public ActionDef Find(string keywords) { Keywords = keywords; return this; }
    public ActionDef Danger() { Risky = true; return this; }
    public ActionDef Do(Func<Ctx, Task> run) { Run = run; return this; }
    public ActionDef Do(Action<Ctx> run) { Run = c => { run(c); return Task.CompletedTask; }; return this; }
    public ActionDef If(Func<Ctx, Task<bool>> cond) { Condition = cond; return this; }
    public ActionDef If(Func<Ctx, bool> cond) { Condition = c => Task.FromResult(cond(c)); return this; }

    public static bool IsActive(ParamDef p, Func<string, string> get)
    {
        if (p.When is null) return true;
        var i = p.When.IndexOf('=');
        return p.When[(i + 1)..].Split('|').Contains(get(p.When[..i]));
    }
}

public sealed record GroupDef(string Id, Text2 Name, string Icon);

public sealed class Registry
{
    public List<GroupDef> Groups { get; } = [];
    public Dictionary<string, ActionDef> Actions { get; } = [];

    public ActionDef? Find(string id) => Actions.GetValueOrDefault(id);

    TextIndex<ActionDef>? _index;
    /// <summary>Best matching actions for a word or a whole sentence, German or English.</summary>
    public List<ActionDef> Search(string text, int max) => (_index ??= new(Actions.Values.Select(a =>
    {
        var g = Groups.Find(x => x.Id == a.Group)!.Name;
        return (a, new (string, double)[] { (a.Name.De, 3), (a.Name.En, 3), (a.Keywords, 2.5), (g.De + " " + g.En, 2), (a.About.De + " " + a.About.En, 1.2), (string.Join(" ", a.Params.SelectMany(p => (p.Options ?? []).SelectMany(o => new[] { o.De, o.En }).Append(p.Label.De).Append(p.Label.En))), .6) });
    }))).Find(text, max).Select(x => x.Item).ToList();
    public Group Group(string id, string de, string en, string icon)
    {
        Groups.Add(new(id, new(de, en), icon));
        return new(this, id);
    }
}

public sealed class Group(Registry reg, string id)
{
    public ActionDef Add(string name, string de, string en, Shape shape = Shape.Step)
    {
        var a = new ActionDef { Id = id + "." + name, Group = id, Name = new(de, en), Shape = shape };
        reg.Actions.Add(a.Id, a);
        return a;
    }
}
