using System.Runtime.InteropServices;

namespace AblaufPilot.FakeSap;

// StandardOleMarshalObject: calls from outside arrive on the thread of the window, one after the other, as in a program with a user interface.
// The objects of the SAP GUI Scripting API 8.00, as far as AblaufPilot uses them: same names, same types, same error numbers.

static class Gui
{
    public static Exception Err(int number, string text) => new COMException(text, unchecked((int)0x800A0000) + number);
    /// <summary>"GuiComponentType" of the documentation.</summary>
    public static int Number(string type) => type switch { "GuiApplication" => 10, "GuiConnection" => 11, "GuiSession" => 12, "GuiMainWindow" => 21, "GuiModalWindow" => 22, "GuiLabel" => 30, "GuiTextField" => 31, "GuiCTextField" => 32, "GuiPasswordField" => 33, "GuiComboBox" => 34, "GuiOkCodeField" => 35, "GuiButton" => 40, "GuiRadioButton" => 41, "GuiCheckBox" => 42, "GuiCustomControl" => 50, "GuiContainerShell" => 51, "GuiUserArea" => 74, "GuiTableControl" => 80, "GuiTabStrip" => 90, "GuiTab" => 91, "GuiToolbar" => 101, "GuiTitlebar" => 102, "GuiStatusbar" => 103, "GuiMenu" => 110, "GuiMenubar" => 111, "GuiShell" => 122, "GuiScrollContainer" => 72, _ => -1 };
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Coll : StandardOleMarshalObject
{
    internal List<object> List = [];
    public Coll() { }
    internal Coll(IEnumerable<object> items) => List.AddRange(items);
    public int Count => List.Count;
    public int Length => List.Count;
    public object ElementAt(int index) => index >= 0 && index < List.Count ? List[index] : throw Gui.Err(614, "The enumerator of the collection cannot find an element with the specified index.");
    public object Item(object index) => ElementAt(Convert.ToInt32(index));
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Node : StandardOleMarshalObject
{
    internal string FullId = "", TypeName = "";
    internal Node? Up;
    internal List<Node> Kids = [];
    internal Session? Ses;
    internal Rectangle Box;
    internal bool Edit = true;

    public string Id => FullId;
    public string Name { get; internal set; } = "";
    public string Type => TypeName;
    public int TypeAsNumber => Gui.Number(TypeName);
    public bool ContainerType => Kids.Count > 0;
    public object? Parent => Up;
    public virtual object Children => new Coll(Kids);

    internal T Add<T>(string part, string type, T node) where T : Node
    {
        node.FullId = FullId + "/" + part; node.TypeName = type; node.Up = this; node.Ses ??= Ses;
        node.Name = System.Text.RegularExpressions.Regex.Replace(part, "^(wnd|usr|txt|ctxt|pwd|cmb|chk|rad|btn|tabs|tabp|lbl|tbl|cntl|sub|ssub|menu|mbar|tbar|titl|sbar)(?=.)", "");
        Kids.Add(node);
        return node;
    }
    internal Node? At(string id)
    {
        if (id.StartsWith(FullId + "/")) id = id[(FullId.Length + 1)..];
        return All().FirstOrDefault(n => n.FullId == FullId + "/" + id);
    }
    internal IEnumerable<Node> All() => Kids.SelectMany(k => k.All().Prepend(k));
    public object? FindById(string id, object? raise = null) => At(id) ?? (raise is false ? null : throw Gui.Err(619, "The control could not be found by id."));
    public object? FindByName(string name, string type) => All().FirstOrDefault(n => n.Name == name && n.TypeName == type) ?? throw Gui.Err(620, "The control could not be found by name.");
}

/// <summary>Everything one can see.</summary>
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Visual : Node
{
    internal string Value = "";
    public virtual string Text { get => Value; set { Change(); Value = value; Ses!.Note(this, $".text = \"{value.Replace("\"", "\"\"")}\""); } }
    public string Tooltip { get; internal set; } = "";
    public bool Changeable => Edit && !Ses!.Fake.ReadOnly;
    public int ScreenLeft => Ses!.Fake.Origin(this).X + Box.X;
    public int ScreenTop => Ses!.Fake.Origin(this).Y + Box.Y;
    public int Width => Box.Width;
    public int Height => Box.Height;
    public void SetFocus() { Ses!.Focus = this; Ses.Note(this, ".setFocus"); }
    public bool Visualize(bool on, object? inner = null) => true;
    internal void Change()
    {
        if (Ses!.Fake.ReadOnly) throw Gui.Err(637, "Permission denied.");
        if (!Edit) throw Gui.Err(609, "The property is read-only.");
    }
    internal void Use() { if (Ses!.Fake.ReadOnly) throw Gui.Err(637, "Permission denied."); }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Secret : Visual { public override string Text { get => ""; set { Change(); Value = value; } } }

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Button : Visual
{
    internal Action? Do;
    public void Press() { Use(); Ses!.Note(this, ".press"); Ses.Server(Do); }
    public void Select() { Use(); Ses!.Note(this, ".select"); Ses.Server(Do); }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Tick : Visual
{
    internal bool On;
    public bool Selected { get => On; set { Change(); On = value; Ses!.Note(this, $".selected = {(value ? "true" : "false")}"); } }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Radio : Visual
{
    internal bool On;
    public bool Selected => On;
    public void Select() { Change(); foreach (var r in Up!.Kids.OfType<Radio>()) r.On = r == this; Ses!.Note(this, ".select"); }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Entry : StandardOleMarshalObject { internal string K = "", V = ""; public string Key => K; public string Value => V; public int Pos { get; internal set; } }

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Combo : Visual
{
    internal List<Entry> Items = [];
    internal string Now = "";
    public object Entries => new Coll(Items);
    public override string Text { get => Items.Find(e => e.K == Now)?.V ?? ""; set => throw Gui.Err(609, "The property is read-only."); }
    public string Key { get => Now; set { Change(); if (Items.All(e => e.K != value)) throw Gui.Err(613, "The method got an invalid argument."); Now = value; Ses!.Note(this, $".key = \"{value}\""); } }
    public new string Value { get => Text; set => Key = Items.Find(e => e.V == value)?.K ?? throw Gui.Err(613, "The method got an invalid argument."); }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Status : Visual
{
    internal string Kind = "", Cls = "", Nr = "";
    public string MessageType => Kind;
    public string MessageId => Cls;
    public string MessageNumber => Nr;
    public bool MessageAsPopup => false;
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Win : Visual
{
    public void SendVKey(int key)
    {
        Use();
        if (key is not (0 or 2 or 3 or 4 or 8 or 11 or 12 or 15)) throw Gui.Err(617, "The virtual key is not enabled.");
        Ses!.Note(this, $".sendVKey {key}"); Ses.Server(() => Ses.Key(this, key));
    }
    public bool IsVKeyAllowed(int key) => key is 0 or 2 or 3 or 4 or 8 or 11 or 12 or 15;
    public int Handle => (int)Ses!.View!.Handle;
    public void Maximize() => Ses!.Note(this, ".maximize");
    public void ResizeWorkingPane(int w, int h, bool split) => Ses!.Note(this, $".resizeWorkingPane {w},{h},{(split ? "true" : "false")}");
    public void Close() { Ses!.Note(this, ".close"); Ses.Shut(this); }
}

/// <summary>ALV grid. Rows that were never in view come back empty, as in SAP.</summary>
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Grid : Visual
{
    internal string[] Cols = [], Titles = [], Kinds = [];
    internal List<object[]> Data = [];
    internal HashSet<int> Loaded = [];
    internal List<(string Id, string Text, string Tip, string Type)> Bar = [];
    internal Action<int, string>? Open;
    internal Action<string>? Pressed;
    int _first; string _rows = "", _menu = "";

    public string SubType => "GridView";
    public int RowCount => Data.Count;
    public int ColumnCount => Cols.Length;
    public int VisibleRowCount => 10;
    public object ColumnOrder => new Coll(Cols);
    public int FirstVisibleRow { get => _first; set { if (value < 0 || value >= Data.Count) throw Gui.Err(640, "Wrong row index."); _first = value; Load(); } }
    internal void Load() { for (var i = _first; i < _first + 10; i++) Loaded.Add(i); }
    int C(string col) => Array.IndexOf(Cols, col) is var i and >= 0 ? i : throw Gui.Err(639, "Wrong column name.");
    int Rw(int row) => row >= 0 && row < Data.Count ? row : throw Gui.Err(640, "Wrong row index.");
    public object GetColumnTitles(string col) => new Coll([Titles[C(col)][..Math.Min(4, Titles[C(col)].Length)], Titles[C(col)]]);
    public string GetDisplayedColumnTitle(string col) => Titles[C(col)][..Math.Min(4, Titles[C(col)].Length)];
    public string GetCellType(int row, string col) => Kinds[C(col)];
    public string GetCellValue(int row, string col) { var (r, c) = (Rw(row), C(col)); return Loaded.Contains(r) ? Convert.ToString(Data[r][c])! : ""; }
    public bool GetCellCheckBoxChecked(int row, string col) => Data[Rw(row)][C(col)] is true;
    public void ModifyCell(int row, string col, string value) { Change(); Data[Rw(row)][C(col)] = value; Ses!.Note(this, $".modifyCell {row},\"{col}\",\"{value}\""); }
    public void ModifyCheckBox(int row, string col, bool on) { Change(); Data[Rw(row)][C(col)] = on; Ses!.Note(this, $".modifyCheckbox {row},\"{col}\",{(on ? "true" : "false")}"); }
    public int CurrentCellRow { get; set; }
    public string CurrentCellColumn { get; set; } = "";
    public string SelectedRows { get => _rows; set { _rows = value; Ses!.Note(this, $".selectedRows = \"{value}\""); } }
    public void SetCurrentCell(int row, string col) { CurrentCellRow = Rw(row); C(col); CurrentCellColumn = col; Ses!.Note(this, $".setCurrentCell {row},\"{col}\""); }
    public void Click(int row, string col) { Use(); SetCurrentCell(row, col); }
    public void DoubleClick(int row, string col) { Use(); CurrentCellRow = Rw(row); CurrentCellColumn = col; C(col); DoubleClickCurrentCell(); }
    public void DoubleClickCurrentCell() { Use(); Ses!.Note(this, ".doubleClickCurrentCell"); Ses.Server(() => Open?.Invoke(CurrentCellRow, CurrentCellColumn)); }
    public void PressButton(int row, string col) { Use(); Ses!.Server(() => Ses.Say("S", $"Knopf in Zeile {Rw(row)}")); }
    public int ToolbarButtonCount => Bar.Count;
    public string GetToolbarButtonId(int i) => Bar[i].Id;
    public string GetToolbarButtonText(int i) => Bar[i].Text;
    public string GetToolbarButtonTooltip(int i) => Bar[i].Tip;
    public string GetToolbarButtonType(int i) => Bar[i].Type;
    public void PressToolbarButton(string id) { Use(); Ses!.Note(this, $".pressToolbarButton \"{id}\""); Ses.Server(() => Pressed?.Invoke(id)); }
    public void PressToolbarContextButton(string id) { Use(); _menu = id; Ses!.Note(this, $".pressToolbarContextButton \"{id}\""); }
    public void SelectContextMenuItem(string code) { if (_menu.Length == 0 || code != "&XXL") throw Gui.Err(613, "The method got an invalid argument."); _menu = ""; Ses!.Note(this, $".selectContextMenuItem \"{code}\""); Ses.Server(() => Pressed?.Invoke(code)); }
    public void SelectContextMenuItemByText(string text) { if (text != "Tabellenkalkulation...") throw Gui.Err(613, "The method got an invalid argument."); SelectContextMenuItem("&XXL"); }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Bar : StandardOleMarshalObject
{
    internal TableCtl Of = null!;
    public int Minimum => 0;
    public int Maximum => Math.Max(0, Of.Data.Count - Of.VisibleRowCount);
    public int PageSize => Of.VisibleRowCount;
    public int Range => Of.Data.Count;
    public int Position { get => Of.Top; set { if (value < 0 || value > Maximum) throw Gui.Err(613, "The method got an invalid argument."); Of.Ses!.Server(() => Of.Ses!.Screen!.Redo(Of, value)); } }
}
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class TableCol : StandardOleMarshalObject { public string Title { get; internal set; } = ""; public string Name { get; internal set; } = ""; public string Tooltip => ""; }
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class TableRow : StandardOleMarshalObject { internal TableCtl Of = null!; internal int Nr; public bool Selectable => true; public bool Selected { get => Of.Marked.Contains(Nr); set { if (value) Of.Marked.Add(Nr); else Of.Marked.Remove(Nr); Of.Ses!.Note(Of, $".getAbsoluteRow({Nr}).selected = {(value ? "true" : "false")}"); } } }

/// <summary>Table control. Every scroll asks the server and builds the cells anew; old objects are dead then.</summary>
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class TableCtl : Visual
{
    internal List<string[]> Data = [];
    internal string[] Heads = [];
    internal HashSet<int> Marked = [];
    internal int Top;
    internal bool Dead;
    void Live() { if (Dead) throw Gui.Err(621, "The object invoked has disconnected from its clients."); }
    public int RowCount { get { Live(); return Data.Count; } }
    public int VisibleRowCount { get { Live(); return 5; } }
    public object Columns => new Coll(Heads.Select((h, i) => new TableCol { Title = h, Name = "COL" + i }));
    public object VerticalScrollbar { get { Live(); return new Bar { Of = this }; } }
    public object GetCell(int row, int col) { Live(); return Kids.FirstOrDefault(k => k.FullId.EndsWith($"[{col},{row}]")) ?? throw Gui.Err(619, "The control could not be found by id."); }
    public object GetAbsoluteRow(int i) { Live(); return i >= Top && i < Top + 5 ? new TableRow { Of = this, Nr = i } : throw Gui.Err(640, "Wrong row index."); }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class TreeCtl : Visual
{
    internal List<(string Key, string Up, string Text, int Level, bool Late)> Nodes = [];
    internal HashSet<string> Open = [];
    internal Action<string>? Opened;
    internal string Marked = "";
    public string SubType => "Tree";
    internal int Kind;
    public int GetTreeType() => Kind;
    public object GetColumnNames() => new Coll(["C1", "C2"]);
    public string GetColumnTitleFromName(string n) => n == "C1" ? "Auftrag" : "Text";
    public string GetItemText(string k, string c) => N(k).Text + "/" + c;
    public void SelectItem(string k, string c) { N(k); Item(c); Ses!.Note(this, $".selectItem \"{k}\",\"{c}\""); }
    public void ClickLink(string k, string c) { Use(); N(k); Item(c); Ses!.Server(() => Ses.Say("S", $"Link {k} {c}")); }
    public void PressButton(string k, string c) { Use(); N(k); Item(c); Ses!.Server(() => Ses.Say("S", $"Knopf {k} {c}")); }
    public void DoubleClickItem(string k, string c) { Use(); N(k); Item(c); Ses!.Server(() => Ses.Say("S", $"Doppelklick {k} {c}")); }
    static void Item(string c) { if (c is not ("C1" or "C2")) throw Gui.Err(613, "The method got an invalid argument."); }
    public object GetAllNodeKeys() => new Coll(Nodes.Where(n => !n.Late || Open.Contains(n.Up)).Select(n => (object)n.Key));
    (string Key, string Up, string Text, int Level, bool Late) N(string k) => Nodes.Find(n => n.Key == k) is { Key: not null } n ? n : throw Gui.Err(613, "The method got an invalid argument.");
    public string GetNodeTextByKey(string k) => N(k).Text;
    public string GetParent(string k) => N(k).Up;
    public int GetHierarchyLevel(string k) => N(k).Level;
    public void ExpandNode(string k) { N(k); Ses!.Note(this, $".expandNode \"{k}\""); Ses.Server(() => Open.Add(k)); }
    public void CollapseNode(string k) { N(k); Ses!.Note(this, $".collapseNode \"{k}\""); Open.Remove(k); }
    public void SelectNode(string k) { N(k); Marked = k; Ses!.Note(this, $".selectedNode = \"{k}\""); }
    public void DoubleClickNode(string k) { Use(); N(k); Ses!.Note(this, $".doubleClickNode \"{k}\""); Ses.Server(() => Opened?.Invoke(k)); }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class ToolCtl : Visual
{
    string _menu = "";
    public string SubType => "Toolbar";
    public int ButtonCount => 2;
    public string GetButtonId(int i) => i == 0 ? "SAVE" : "MORE";
    public string GetButtonText(int i) => i == 0 ? "Merken" : "";
    public string GetButtonTooltip(int i) => i == 0 ? "Merken" : "Weitere";
    public void PressButton(string id) { Use(); Ses!.Note(this, $".pressButton \"{id}\""); Ses.Server(() => Ses.Say("S", "gedrückt " + id)); }
    public void PressContextButton(string id) { Use(); _menu = id; Ses!.Note(this, $".pressContextButton \"{id}\""); }
    public void SelectMenuItem(string code) { if (_menu.Length == 0 || code != "DEL") throw Gui.Err(613, "The method got an invalid argument."); _menu = ""; Ses!.Note(this, $".selectMenuItem \"{code}\""); Ses.Server(() => Ses.Say("S", "Menü " + code)); }
    public void SelectMenuItemByText(string t) { if (t != "Löschen") throw Gui.Err(613, "The method got an invalid argument."); SelectMenuItem("DEL"); }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Info : StandardOleMarshalObject
{
    internal Session S = null!;
    public string SystemName => S.Con.Description.StartsWith("QAS") ? "QAS" : S.Con.Description.StartsWith("PRD") ? "PRD" : "FAK"; public string Client => S.Client; public string User => S.User; public string Language => S.Lang;
    public string Transaction => S.Tcode; public string Program => "Z" + S.Tcode; public int ScreenNumber => 100; public int SessionNumber => S.Number;
    public int RoundTrips => S.Trips; public bool ScriptingModeReadOnly => S.Fake.ReadOnly; public bool ScriptingModeRecordingDisabled => S.Fake.NoRecord;
}
