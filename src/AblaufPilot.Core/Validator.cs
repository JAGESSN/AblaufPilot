namespace AblaufPilot.Core;

public sealed record Issue(string Level, string Subflow, string StepId, string? Param, string Message);

public static class Validator
{
    public static List<Issue> Check(Registry reg, Flow flow, IEnumerable<UiElement> elements)
    {
        var issues = new List<Issue>();
        var known = new HashSet<string>(flow.Variables.Select(v => v.Name.Trim().Trim('%')), StringComparer.OrdinalIgnoreCase);
        var elementNames = elements.Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var s in flow.Subflows) Collect(s.Steps);

        void Collect(List<Step> steps)
        {
            foreach (var s in steps)
            {
                if (s.Disabled == true) continue;
                if (reg.Find(s.Action) is { } d)
                {
                    foreach (var o in d.Outputs) known.Add(s.Outputs is { } so && so.TryGetValue(o.Name, out var n) ? n.Trim().Trim('%') : o.Name);
                    foreach (var p in d.Params.Where(p => p.Type == "variable" && d.Group is not ("list" or "table"))) known.Add(s.Params.GetValueOrDefault(p.Name, p.Default).Trim().Trim('%'));
                }
                if (s.Children is { } c) Collect(c);
            }
        }

        foreach (var sub in flow.Subflows)
        {
            var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Labels(sub.Steps);
            Walk(sub.Steps, false, null, []);

            void Labels(List<Step> steps)
            {
                foreach (var s in steps)
                {
                    if (s.Disabled == true) continue;
                    if (reg.Find(s.Action)?.Shape == Shape.Label && !labels.Add(s.Params.GetValueOrDefault("name", "")))
                        issues.Add(new("error", sub.Name, s.Id, "name", L.T("Diese Sprungmarke gibt es doppelt.", "This label exists twice.")));
                    if (s.Children is { } c) Labels(c);
                }
            }

            // A jump reaches labels beside the step and beside the blocks around it, never inside another block.
            void Walk(List<Step> steps, bool inLoop, Shape? parent, HashSet<string> around)
            {
                var reach = new HashSet<string>(around, StringComparer.OrdinalIgnoreCase);
                foreach (var s in steps) if (s.Disabled != true && reg.Find(s.Action)?.Shape == Shape.Label) reach.Add(s.Params.GetValueOrDefault("name", ""));
                var chain = false;
                foreach (var s in steps)
                {
                    if (s.Disabled == true) { if (reg.Find(s.Action)?.Shape == Shape.If) chain = true; continue; }
                    void Add(string level, string? p, string de, string en) => issues.Add(new(level, sub.Name, s.Id, p, L.T(de, en)));
                    var d = reg.Find(s.Action);
                    if (d is null) { Add("error", null, $"Unbekannte Aktion „{s.Action}“.", $"Unknown action \"{s.Action}\"."); chain = false; continue; }
                    if (d.Shape is Shape.Else or Shape.ElseIf && !chain) Add("error", null, "Braucht direkt davor ein „Wenn“.", "Needs an \"If\" directly before it.");
                    if (d.Shape != Shape.Comment) chain = d.Shape is Shape.If or Shape.ElseIf;
                    if (d.Shape is Shape.Case or Shape.Default && parent != Shape.Switch) Add("error", null, "Gehört in eine Fallunterscheidung.", "Belongs inside a switch.");
                    if (parent == Shape.Switch && d.Shape is not (Shape.Case or Shape.Default or Shape.Comment)) Add("error", null, "In einer Fallunterscheidung sind nur Fälle erlaubt.", "Only cases are allowed inside a switch.");
                    if (s.Action is "loop.exit" or "loop.next" && !inLoop) Add("error", null, "Nur innerhalb einer Schleife möglich.", "Only possible inside a loop.");

                    string Get(string n) => s.Params.TryGetValue(n, out var v) ? v : d.Params.FirstOrDefault(x => x.Name == n)?.Default ?? "";
                    // The text of a comment and the name of a region are only shown, never evaluated.
                    foreach (var p in d.Shape is Shape.Comment or Shape.Region ? [] : d.Params)
                    {
                        if (!ActionDef.IsActive(p, Get)) continue;
                        var v = Get(p.Name);
                        if (p.Required && (p.Type is "text" or "multiline" ? v.Length == 0 : string.IsNullOrWhiteSpace(v))) { Add("error", p.Name, $"„{p.Label.De}“ fehlt.", $"\"{p.Label.En}\" is missing."); continue; }
                        var used = new List<string>();
                        if (Expr.Check(v, used) is { } err) { Add("error", p.Name, err, err); continue; }
                        foreach (var u in used.Distinct(StringComparer.OrdinalIgnoreCase).Where(u => !known.Contains(u)))
                            Add("error", p.Name, $"Variable „{u}“ wird nirgends gesetzt.", $"Variable \"{u}\" is never set.");
                        // Unlike a number or an object, a list or table has to exist before it can be changed.
                        if (p.Type == "variable" && d.Group is "list" or "table" && used.Count == 0 && v.Trim().Trim('%') is { Length: > 0 } own && !known.Contains(own)) Add("error", p.Name, $"Variable „{own}“ wird nirgends gesetzt.", $"Variable \"{own}\" is never set.");
                        if (v.Contains('%') || v.Length == 0) continue;
                        if (p.Type == "enum" && p.Options!.All(o => o.Value != v)) Add("error", p.Name, $"„{v}“ ist keine gültige Auswahl.", $"\"{v}\" is not a valid choice.");
                        if (p.Type == "number" && !Val.TryNum(v, out _)) Add("error", p.Name, $"„{v}“ ist keine Zahl.", $"\"{v}\" is not a number.");
                        if (p.Type == "subflow" && flow.Subflows.All(x => !x.Name.Equals(v, StringComparison.OrdinalIgnoreCase))) Add("error", p.Name, $"Subflow „{v}“ gibt es nicht.", $"Subflow \"{v}\" does not exist.");
                        if (p.Type == "label" && s.Action == "flow.goto") Label(p.Name, v);
                        if (p.Type == "element" && !s.Action.StartsWith("fiori.") && !elementNames.Contains(v) && v.IndexOfAny(['[', '#', '.', '=', '/', '>']) < 0)
                            Add("warn", p.Name, $"Kein UI-Element heißt „{v}“. Es wird als Selektor verwendet.", $"No UI element is named \"{v}\". It is used as a selector.");
                    }
                    if (s.Action == "flow.onError" && Get("target") is { Length: > 0 } aim && !aim.Contains('%'))
                    {
                        if (Get("then") == "goto") Label("target", aim);
                        if (Get("then") == "subflow" && flow.Subflows.All(x => !x.Name.Equals(aim, StringComparison.OrdinalIgnoreCase))) Add("error", "target", $"Subflow „{aim}“ gibt es nicht.", $"Subflow \"{aim}\" does not exist.");
                    }
                    if (s.OnError is { Mode: "goto" } g) Label(null, g.Target ?? "");
                    if (s.OnError is { Mode: "subflow" } h && flow.Subflows.All(x => !x.Name.Equals(h.Target, StringComparison.OrdinalIgnoreCase))) Add("error", null, "Fehlerbehandlung: Den Subflow gibt es nicht.", "Error handling: the subflow does not exist.");
                    void Label(string? p, string v)
                    {
                        if (!labels.Contains(v)) Add("error", p, $"Sprungmarke „{v}“ gibt es nicht.", $"Label \"{v}\" does not exist.");
                        else if (!reach.Contains(v)) Add("error", p, $"Sprungmarke „{v}“ liegt in einem anderen Block. Erreichbar sind nur Marken im selben oder in einem umgebenden Block.", $"Label \"{v}\" is inside another block. Only labels in the same or a surrounding block can be reached.");
                    }
                    if (s.Children is { } c) Walk(c, inLoop || d.Shape == Shape.Loop, d.Shape, reach);
                }
            }
        }
        return issues;
    }
}
