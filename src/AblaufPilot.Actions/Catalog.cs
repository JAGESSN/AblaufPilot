namespace AblaufPilot.Actions;

public static class Catalog
{
    /// <summary>All actions, in the order the designer shows the groups.</summary>
    public static Registry Create()
    {
        var r = new Registry();
        VariableActions.Register(r);
        ControlActions.Register(r);
        BrowserActions.Register(r);
        UiActions.Register(r);
        InputActions.Register(r);
        ExcelActions.Register(r);
        FileActions.Register(r);
        TextActions.Register(r);
        DocumentActions.Register(r);
        DialogActions.Register(r);
        WebActions.Register(r);
        ScriptActions.Register(r);
        SystemActions.Register(r);
        return r;
    }
}
