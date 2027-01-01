namespace AblaufPilot.Actions;

static class ControlActions
{
    public static void Register(Registry r)
    {
        var g = r.Group("if", "Bedingungen", "Conditionals", "split");
        g.Add("if", "Wenn", "If", Shape.If).Compare().If(Conditions.Test);
        g.Add("elseif", "Sonst wenn", "Else if", Shape.ElseIf).Compare().If(Conditions.Test);
        g.Add("else", "Sonst", "Else", Shape.Else);
        g.Add("switch", "Fallunterscheidung", "Switch", Shape.Switch).Text("value", "Zu prüfender Wert", "Value to check", true);
        g.Add("case", "Fall", "Case", Shape.Case).Enum("op", "Vergleich", "Operator", Conditions.Ops).Text("value", "Wert", "Value", when: "op=eq|ne|gt|ge|lt|le|contains|notContains|starts|ends|matches").Bool("ignoreCase", "Groß-/Kleinschreibung ignorieren", "Ignore case");
        g.Add("default", "Standardfall", "Default case", Shape.Default);

        g = r.Group("loop", "Schleifen", "Loops", "repeat");
        g.Add("count", "Schleife mit Zähler", "Loop", Shape.Loop).Num("from", "Von", "Start from", "1").Num("to", "Bis", "End to", "10").Num("step", "Schrittweite", "Increment by", "1").Out("LoopIndex", "Zähler", "Index");
        g.Add("foreach", "Für jeden Eintrag", "For each", Shape.Loop).Text("list", "Liste oder Tabelle", "List or table", true).Out("CurrentItem", "Aktueller Eintrag", "Current item");
        g.Add("while", "Solange", "Loop condition", Shape.Loop).Compare().Find("while bedingung");
        g.Add("exit", "Schleife verlassen", "Exit loop").Find("break");
        g.Add("next", "Nächster Durchlauf", "Next loop").Find("continue");

        g = r.Group("flow", "Ablaufsteuerung", "Flow control", "workflow");
        g.Add("wait", "Warten", "Wait").Num("seconds", "Sekunden", "Seconds", "1").Find("pause sleep delay").Do(c => Task.Delay(TimeSpan.FromSeconds(Math.Clamp(c.Num("seconds"), 0, 4_000_000)), c.Ct));
        g.Add("comment", "Kommentar", "Comment", Shape.Comment).Multi("text", "Text", "Text");
        g.Add("region", "Bereich", "Region", Shape.Region).Text("name", "Name", "Name");
        g.Add("runSubflow", "Subflow ausführen", "Run subflow").P("subflow", "subflow", "Subflow", "Subflow", true);
        g.Add("exitSubflow", "Subflow verlassen", "Exit subflow").Find("return");
        g.Add("runFlow", "Anderen Flow ausführen", "Run flow").P("flow", "flow", "Flow", "Flow", true).Multi("inputs", "Eingaben (Objekt oder Name=Wert je Zeile)", "Inputs (object or Name=Value per line)").Out("FlowOutputs", "Ausgaben", "Outputs").Do(RunFlow);
        g.Add("label", "Sprungmarke", "Label", Shape.Label).Text("name", "Name", "Name", true);
        g.Add("goto", "Gehe zu", "Go to").P("label", "label", "Sprungmarke", "Label", true);
        g.Add("onError", "Bei Fehler im Block", "On block error", Shape.OnError).Num("retries", "Block wiederholen (Anzahl)", "Retry block (times)", "0").Num("delay", "Wartezeit vor Wiederholung (s)", "Delay before retry (s)", "2")
            .Enum("then", "Danach", "Then", "continue|Hinter dem Block weitermachen|Continue after the block", "stop|Fehler auslösen|Throw the error", "goto|Zu Sprungmarke gehen|Go to label", "subflow|Subflow ausführen|Run subflow")
            .Text("target", "Ziel (Sprungmarke oder Subflow)", "Target (label or subflow)", true, when: "then=goto|subflow").Out("ErrorMessage", "Fehlermeldung", "Error message").Find("try catch");
        g.Add("throw", "Eigenen Fehler auslösen", "Throw custom error").Text("message", "Meldung", "Message", true).Do((Action<Ctx>)(c => throw new FlowException(c.Text("message"))));
        g.Add("lastError", "Letzten Fehler lesen", "Get last error").Out("LastError", "Fehler", "Error").Do(c => c.Out("LastError", c.Runner.LastError ?? ""));
        g.Add("stop", "Flow beenden", "Stop flow").Enum("result", "Ergebnis", "Result", "ok|Erfolgreich|Successful", "error|Mit Fehler|With error").Text("message", "Fehlermeldung", "Error message", when: "result=error");
        g.Add("log", "Protokollieren", "Log message").Multi("text", "Nachricht", "Message", true).Enum("level", "Stufe", "Level", "info|Info|Info", "warn|Warnung|Warning", "error|Fehler|Error").Do(c => c.Log(Val.ToText(c.Value("text")), c.Text("level")));
        g.Add("credential", "Zugangsdaten lesen", "Get credential").P("name", "credential", "Zugangsdaten", "Credential", true).Out("UserName", "Benutzername", "User name").Out("Password", "Kennwort", "Password").Do(c =>
        {
            var (u, p) = c.Runner.Host.Credential(c.Text("name"));
            c.Out("UserName", u); c.Out("Password", p);
        });
    }

    static async Task RunFlow(Ctx c)
    {
        var inputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (c.Value("inputs") is Obj o) foreach (var k in o) inputs[k.Key] = k.Value;
        else
            foreach (var line in c.Template("inputs").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var i = line.IndexOf('=');
                if (i < 1) throw new FlowException(L.T($"Eingabe „{line}“: Name=Wert erwartet.", $"Input \"{line}\": expected Name=Value."));
                inputs[line[..i].Trim()] = c.Runner.Eval(line[(i + 1)..].Trim());
            }
        var name = c.Text("flow");
        var res = await c.Runner.RunChild(name, inputs, c.Show("flow"));
        c.Ct.ThrowIfCancellationRequested();
        if (!res.Ok) throw new FlowException($"{name}: {res.Error}");
        var outs = new Obj();
        foreach (var k in res.Outputs) outs[k.Key] = k.Value;
        c.Out("FlowOutputs", outs);
    }
}
