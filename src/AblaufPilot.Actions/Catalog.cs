namespace AblaufPilot.Actions;

public static class Catalog
{
    /// <summary>All actions, in the order the designer shows the groups.</summary>
    public static Registry Create()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance); // Windows-1252 and the like are not built in
        var r = new Registry();
        VariableActions.Register(r);
        ControlActions.Register(r);
        BrowserActions.Register(r);
        UiActions.Register(r);
        SapActions.Register(r);
        SapWebActions.Register(r);
        InputActions.Register(r);
        ExcelActions.Register(r);
        FileActions.Register(r);
        TextActions.Register(r);
        DocumentActions.Register(r);
        DialogActions.Register(r);
        WebActions.Register(r);
        ScriptActions.Register(r);
        SystemActions.Register(r);
        using var s = new StreamReader(typeof(Catalog).Assembly.GetManifestResourceStream("Descriptions.txt")!);
        while (s.ReadLine() is { } line)
            if (line.Length > 0 && line[0] != '#' && line.Split(" | ") is [var id, var de, var en]) r.Actions[id].About = new(de, en);
        return r;
    }
}
