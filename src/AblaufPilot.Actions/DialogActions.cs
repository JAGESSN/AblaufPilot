#pragma warning disable WPF0001 // Window.ThemeMode is marked experimental but gives native light and dark dialogs.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AblaufPilot.Actions;

/// <summary>Small native windows. Each dialog owns its thread, so flows also work without the designer.</summary>
static class Dialogs
{
    public static Task<T> Show<T>(Ctx c, string title, bool top, double seconds, Func<Window, Action<T>, UIElement> build, T dismissed)
    {
        return Native.Dialog(() =>
        {
            var res = dismissed;
            var w = Frame<T>(title.Length > 0 ? title : c.Runner.Flow.Name, top, seconds, build, v => res = v);
            w.Loaded += (_, _) => { w.Activate(); UiActions.Raise(new System.Windows.Interop.WindowInteropHelper(w).Handle); };
            w.ShowDialog();
            return res;
        }, c.Ct);
    }
    /// <summary>A list or calendar that is open takes Esc for itself.</summary>
    static bool Open(DependencyObject o)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            if (VisualTreeHelper.GetChild(o, i) is var x && (x is ComboBox { IsDropDownOpen: true } or DatePicker { IsDropDownOpen: true } || Open(x))) return true;
        return false;
    }
    internal static Window Frame<T>(string title, bool top, double seconds, Func<Window, Action<T>, UIElement> build, Action<T> done)
    {
        var w = new Window { Title = title, SizeToContent = SizeToContent.WidthAndHeight, MinWidth = 380, MaxWidth = 720, MaxHeight = SystemParameters.WorkArea.Height * 0.9, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = top, ThemeMode = ThemeMode.System, FontSize = 14 };
        w.Content = new Border { Padding = new Thickness(24), Child = build(w, v => { done(v); w.Close(); }) };
        w.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape && !Open(w)) w.Close(); };
        if (seconds > 0) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Min(seconds, 2_000_000)) }; t.Tick += (_, _) => { t.Stop(); w.Close(); }; t.Start(); }
        return w;
    }
    public static TextBlock Label(string s, bool strong = false) => new() { Text = s, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
    public static StackPanel Buttons(params (string Text, Action Run, bool Main)[] b)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        foreach (var (t, run, main) in b)
        {
            var x = new Button { Content = t, MinWidth = 92, Margin = new Thickness(8, 0, 0, 0), IsDefault = main };
            if (main && Application.Current is null) x.FontWeight = FontWeights.SemiBold;
            x.Click += (_, _) => run();
            p.Children.Add(x);
        }
        return p;
    }
    public static string Ok => L.T("OK", "OK");
    public static string Cancel => L.T("Abbrechen", "Cancel");
}

static class DialogActions
{
    static ActionDef Head(this ActionDef a) => a.Text("title", "Titel", "Title").Bool("top", "Immer im Vordergrund", "Keep always on top", true);
    static string ButtonText(string b) => b switch { "Yes" => L.T("Ja", "Yes"), "No" => L.T("Nein", "No"), "Cancel" => Dialogs.Cancel, "Retry" => L.T("Wiederholen", "Retry"), "Abort" => L.T("Abbrechen", "Abort"), "Ignore" => L.T("Ignorieren", "Ignore"), _ => "OK" };
    static async Task<T> Clip<T>(Func<T> f)
    {
        // Another program may hold the clipboard for a moment.
        for (var i = 0; ; i++)
            try { return await Native.Sta(f); }
            catch (System.Runtime.InteropServices.COMException e) { if (i >= 10) throw new FlowException(L.T("Die Zwischenablage ist durch ein anderes Programm blockiert.", "The clipboard is blocked by another program."), e); await Task.Delay(100); }
    }

    internal sealed record Field(string Name, string Type, string Label, string Extra);
    static List<Field> Fields(string s) => s.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(l =>
    {
        var p = l.Split('|', StringSplitOptions.TrimEntries);
        var t = p.Length > 1 && p[1].Length > 0 ? p[1].ToLowerInvariant() : "text";
        if (t is not ("text" or "multiline" or "password" or "number" or "date" or "check" or "list" or "file" or "folder")) throw new FlowException(L.T($"Feldart „{t}“ ist unbekannt. Möglich: text, multiline, password, number, date, check, list, file, folder", $"Field type \"{t}\" is unknown. Possible: text, multiline, password, number, date, check, list, file, folder"));
        return new Field(p[0], t, p.Length > 2 && p[2].Length > 0 ? p[2] : p[0], p.Length > 3 ? string.Join('|', p[3..]) : "");
    }).ToList();

    static (UIElement Ui, Func<object?> Get) Control(Field f)
    {
        switch (f.Type)
        {
            case "check": { var x = new CheckBox { Content = f.Label, IsChecked = f.Extra.ToLowerInvariant() is "true" or "1" or "ja" or "yes" or "wahr" }; return (x, () => x.IsChecked == true); }
            case "password": { var x = new PasswordBox { MinWidth = 340 }; return (x, () => new SecretText(x.Password)); }
            case "date": { var x = new DatePicker { SelectedDate = f.Extra.Length > 0 ? Val.ToDate(f.Extra) : DateTime.Today }; var bad = false; x.DateValidationError += (_, _) => bad = true; x.SelectedDateChanged += (_, _) => bad = false; return (x, () => { var wrong = bad; bad = false; return wrong ? null : x.SelectedDate; }); } // after a wrong date the field shows the old one again
            case "list": { var x = new ComboBox { MinWidth = 340, ItemsSource = f.Extra.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), SelectedIndex = 0 }; return (x, () => x.SelectedItem as string ?? ""); }
            case "file" or "folder":
            {
                var x = new TextBox { Text = f.Extra, MinWidth = 280 }; var b = new Button { Content = "…", Margin = new Thickness(8, 0, 0, 0) };
                b.Click += (_, _) =>
                {
                    if (f.Type == "file") { var d = new Microsoft.Win32.OpenFileDialog(); if (d.ShowDialog(Window.GetWindow(b)) == true) x.Text = d.FileName; }
                    else { var d = new Microsoft.Win32.OpenFolderDialog(); if (d.ShowDialog(Window.GetWindow(b)) == true) x.Text = d.FolderName; }
                };
                var p = new DockPanel(); DockPanel.SetDock(b, Dock.Right); p.Children.Add(b); p.Children.Add(x);
                return (p, () => x.Text);
            }
            default:
            {
                var x = new TextBox { Text = f.Extra, MinWidth = 340 };
                if (f.Type == "multiline") { x.AcceptsReturn = true; x.MinHeight = 96; x.MaxHeight = 320; x.TextWrapping = TextWrapping.Wrap; x.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
                return (x, () => f.Type == "number" ? Val.Typed(x.Text) : x.Text);
            }
        }
    }

    /// <summary>One form for input, date, list and custom dialogs. Null when the user cancelled.</summary>
    static Task<Obj?> Form(Ctx c, string message, List<Field> fields) => Dialogs.Show<Obj?>(c, c.Text("title"), c.Bool("top"), 0, (w, done) => Inputs(w, done, message, fields), null);
    internal static UIElement Inputs(Window w, Action<Obj?> done, string message, List<Field> fields)
    {
        var p = new StackPanel();
        if (message.Length > 0) p.Children.Add(Dialogs.Label(message, fields.Count > 1));
        var err = Dialogs.Label(""); err.Foreground = Brushes.IndianRed; err.Visibility = Visibility.Collapsed;
        var ctl = fields.Select(f => (f, c: Control(f))).ToList();
        foreach (var (f, x) in ctl)
        {
            if (f.Type != "check" && f.Label.Length > 0) p.Children.Add(new TextBlock { Text = f.Label, Margin = new Thickness(0, 8, 0, 4) });
            System.Windows.Automation.AutomationProperties.SetName(x.Ui, f.Label.Length > 0 ? f.Label : message);
            System.Windows.Automation.AutomationProperties.SetAutomationId(x.Ui, f.Name);
            if (f.Type == "check") ((FrameworkElement)x.Ui).Margin = new Thickness(0, 10, 0, 0);
            p.Children.Add(x.Ui);
        }
        p.Children.Add(err);
        void Ok()
        {
            var o = new Obj();
            foreach (var (f, x) in ctl)
            {
                var v = x.Get();
                if (v is null) { err.Text = (f.Type, f.Label) switch { ("date", "") => L.T("Gib ein gültiges Datum ein.", "Enter a valid date."), ("date", _) => L.T($"„{f.Label}“ braucht ein gültiges Datum.", $"\"{f.Label}\" needs a valid date."), (_, "") => L.T("Gib eine Zahl ein.", "Enter a number."), _ => L.T($"„{f.Label}“ muss eine Zahl sein.", $"\"{f.Label}\" must be a number.") }; err.Visibility = Visibility.Visible; x.Ui.Focus(); return; }
                o[f.Name] = v;
            }
            done(o);
        }
        p.Children.Add(Dialogs.Buttons((Dialogs.Cancel, () => done(null), false), (Dialogs.Ok, Ok, true)));
        foreach (var d in ctl.Select(x => x.c.Ui).OfType<DatePicker>())
        {
            // The field keeps Enter for itself. In the open calendar it only picks the day.
            var open = false; d.PreviewKeyDown += (_, _) => open = d.IsDropDownOpen;
            d.AddHandler(UIElement.KeyDownEvent, new System.Windows.Input.KeyEventHandler((_, e) => { if (e.Key == System.Windows.Input.Key.Enter && e.Handled && !open) Ok(); }), true);
        }
        if (ctl.Count > 0) w.ContentRendered += (_, _) => { ctl[0].c.Ui.Focus(); if (ctl[0].c.Ui is TextBox t) t.SelectAll(); };
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p };
    }
    internal static UIElement Choice(Window w, Action<int[]?> done, string text, List<object?> items, bool multi)
    {
        var p = new StackPanel(); p.Children.Add(Dialogs.Label(text));
        var l = new ListBox { MaxHeight = 360, MinWidth = 340, SelectionMode = multi ? SelectionMode.Extended : SelectionMode.Single };
        foreach (var i in items) l.Items.Add(new ListBoxItem { Content = Val.ToText(i) });
        if (items.Count > 0 && !multi) l.SelectedIndex = 0;
        void Ok() => done(l.Items.Cast<ListBoxItem>().Select((x, i) => (x, i)).Where(x => x.x.IsSelected).Select(x => x.i).ToArray());
        l.MouseDoubleClick += (_, _) => { if (l.SelectedIndex >= 0) Ok(); };
        p.Children.Add(l); p.Children.Add(Dialogs.Buttons((Dialogs.Cancel, () => done(null), false), (Dialogs.Ok, Ok, true)));
        w.ContentRendered += (_, _) => { if (l.SelectedItem is ListBoxItem x) x.Focus(); else l.Focus(); };
        return p;
    }

    public static void Register(Registry r)
    {
        var g = r.Group("dialog", "Dialoge", "Message boxes", "message-square");
        g.Add("message", "Meldung anzeigen", "Display message").Head().Multi("text", "Meldung", "Message", true).Enum("icon", "Symbol", "Icon", "none|Keines|None", "info|Information|Information", "question|Frage|Question", "warning|Warnung|Warning", "error|Fehler|Error")
            .Enum("buttons", "Schaltflächen", "Buttons", "OK|OK|OK", "OK,Cancel|OK, Abbrechen|OK, Cancel", "Yes,No|Ja, Nein|Yes, No", "Yes,No,Cancel|Ja, Nein, Abbrechen|Yes, No, Cancel", "Retry,Cancel|Wiederholen, Abbrechen|Retry, Cancel", "Abort,Retry,Ignore|Abbrechen, Wiederholen, Ignorieren|Abort, Retry, Ignore")
            .Num("seconds", "Automatisch schließen nach (s, 0 = nie)", "Close automatically after (s, 0 = never)", "0").Out("ButtonPressed", "Gedrückte Schaltfläche", "Button pressed").Find("messagebox nachricht hinweis popup").Do(async c =>
        {
            var b = c.Text("buttons").Split(','); var icon = c.Text("icon"); var text = Val.ToText(c.Value("text"));
            c.Out("ButtonPressed", await Dialogs.Show(c, c.Text("title"), c.Bool("top"), c.Num("seconds"), (_, done) =>
            {
                var p = new StackPanel(); var row = new DockPanel();
                if (icon != "none")
                {
                    var (glyph, col) = icon switch { "warning" => (0xE7BA, "#D98200"), "error" => (0xEA39, "#D13438"), "question" => (0xE9CE, "#0A6CFF"), _ => (0xE946, "#0A6CFF") };
                    var i = new TextBlock { Text = ((char)glyph).ToString(), FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 28, Foreground = (Brush)new BrushConverter().ConvertFromString(col)!, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top };
                    DockPanel.SetDock(i, Dock.Left); row.Children.Add(i);
                }
                row.Children.Add(new ScrollViewer { Content = Dialogs.Label(text), MaxHeight = SystemParameters.WorkArea.Height * 0.6, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                p.Children.Add(row);
                p.Children.Add(Dialogs.Buttons(b.Select((x, i) => (ButtonText(x), (Action)(() => done(x)), i == 0)).ToArray()));
                return p;
            }, b.Contains("Cancel") ? "Cancel" : b.Length == 1 ? "OK" : ""));
        });
        g.Add("input", "Eingabe abfragen", "Display input dialog").Head().Text("text", "Frage", "Message", true).Text("default", "Vorgabe", "Default value").Enum("type", "Eingabeart", "Input type", "text|Einzeilig|Single line", "multiline|Mehrzeilig|Multiline", "password|Kennwort|Password", "number|Zahl|Number").Out("UserInput", "Eingabe", "User input").Out("ButtonPressed", "Gedrückte Schaltfläche", "Button pressed").Do(async c =>
        {
            var o = await Form(c, c.Text("text"), [new("input", c.Text("type"), "", c.Text("type") == "password" ? "" : c.Text("default"))]);
            c.Out("UserInput", o is null ? "" : o["input"]); c.Out("ButtonPressed", o is null ? "Cancel" : "OK");
        });
        g.Add("date", "Datum auswählen lassen", "Display select date dialog").Head().Text("text", "Frage", "Message", true).Text("default", "Vorgabe (leer = heute)", "Default (empty = today)").Out("SelectedDate", "Datum", "Date").Out("ButtonPressed", "Gedrückte Schaltfläche", "Button pressed").Do(async c =>
        {
            var d = c.Value("default") is null or "" ? "" : c.Date("default").ToString("yyyy-MM-dd");
            var o = await Form(c, c.Text("text"), [new("date", "date", "", d)]);
            c.Out("SelectedDate", o is null ? "" : o["date"]); c.Out("ButtonPressed", o is null ? "Cancel" : "OK");
        });
        g.Add("list", "Aus Liste auswählen lassen", "Display select from list dialog").Head().Text("text", "Frage", "Message", true).Multi("items", "Einträge (Liste oder einer je Zeile)", "Items (list or one per line)", true).Bool("multi", "Mehrfachauswahl", "Allow multiple selection").Out("SelectedItem", "Auswahl", "Selected item(s)").Out("SelectedIndex", "Position(en)", "Index(es)").Out("ButtonPressed", "Gedrückte Schaltfläche", "Button pressed").Do(async c =>
        {
            var v = c.Value("items"); var items = v is string s ? s.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList<object?>() : Val.ToList(v); var multi = c.Bool("multi");
            var idx = await Dialogs.Show<int[]?>(c, c.Text("title"), c.Bool("top"), 0, (w, done) => Choice(w, done, c.Text("text"), items, multi), null);
            c.Out("ButtonPressed", idx is null ? "Cancel" : "OK"); idx ??= [];
            c.Out("SelectedItem", multi ? idx.Select(i => items[i]).ToList() : idx.Length > 0 ? items[idx[0]] : "");
            c.Out("SelectedIndex", multi ? idx.Select(i => (object?)(double)i).ToList() : idx.Length > 0 ? (double)idx[0] : -1d);
        });
        g.Add("file", "Datei auswählen lassen", "Display select file dialog").Text("title", "Titel", "Title").Enum("mode", "Dialog", "Dialog", "open|Öffnen|Open", "save|Speichern|Save").P("folder", "folder", "Startordner", "Initial folder").Text("filter", "Filter, z. B. *.xlsx;*.csv", "Filter, e.g. *.xlsx;*.csv").Bool("multi", "Mehrere Dateien", "Multiple files", when: "mode=open").Out("SelectedFile", "Datei(en)", "File(s)").Out("ButtonPressed", "Gedrückte Schaltfläche", "Button pressed").Do(async c =>
        {
            string title = c.Text("title"), filter = c.Text("filter"), dir = c.Text("folder").Length > 0 ? c.Path("folder") : ""; bool multi = c.Bool("multi") && c.Text("mode") == "open", save = c.Text("mode") == "save";
            var f = await Native.Dialog(() =>
            {
                Microsoft.Win32.FileDialog d = save ? new Microsoft.Win32.SaveFileDialog() : new Microsoft.Win32.OpenFileDialog { Multiselect = multi };
                if (title.Length > 0) d.Title = title;
                if (filter.Length > 0) d.Filter = $"{filter}|{filter}|{L.T("Alle Dateien", "All files")}|*.*";
                if (dir.Length > 0) d.InitialDirectory = dir;
                return d.ShowDialog() == true ? d.FileNames : null;
            }, c.Ct);
            c.Out("ButtonPressed", f is null ? "Cancel" : "OK");
            c.Out("SelectedFile", multi ? (f ?? []).Select(x => (object?)new FileItem(x)).ToList() : f is null ? "" : new FileItem(f[0]));
        });
        g.Add("folder", "Ordner auswählen lassen", "Display select folder dialog").Text("title", "Titel", "Title").P("folder", "folder", "Startordner", "Initial folder").Out("SelectedFolder", "Ordner", "Folder").Out("ButtonPressed", "Gedrückte Schaltfläche", "Button pressed").Do(async c =>
        {
            string title = c.Text("title"), dir = c.Text("folder").Length > 0 ? c.Path("folder") : "";
            var f = await Native.Dialog(() => { var d = new Microsoft.Win32.OpenFolderDialog(); if (title.Length > 0) d.Title = title; if (dir.Length > 0) d.InitialDirectory = dir; return d.ShowDialog() == true ? d.FolderName : null; }, c.Ct);
            c.Out("ButtonPressed", f is null ? "Cancel" : "OK"); c.Out("SelectedFolder", f is null ? "" : new FileItem(f));
        });
        g.Add("form", "Eigenes Formular anzeigen", "Display custom form").Head().Text("text", "Überschrift", "Heading").Multi("fields", "Felder je Zeile: Name | Art | Beschriftung | Vorgabe oder a;b;c", "Fields per line: name | type | label | default or a;b;c", true, "Kunde | text | Kundenname\nMenge | number | Menge | 1\nVersand | list | Versandart | Post;Kurier\nEilig | check | Eilauftrag").Out("CustomFormData", "Eingaben", "Form data").Out("ButtonPressed", "Gedrückte Schaltfläche", "Button pressed").Do(async c =>
        {
            var o = await Form(c, c.Text("text"), Fields(c.Text("fields")));
            c.Out("CustomFormData", o ?? new Obj()); c.Out("ButtonPressed", o is null ? "Cancel" : "OK");
        });

        g = r.Group("clipboard", "Zwischenablage", "Clipboard", "clipboard");
        g.Add("get", "Text aus Zwischenablage lesen", "Get clipboard text").Out("ClipboardText", "Text", "Text").Do(async c => c.Out("ClipboardText", await Clip(() => Clipboard.ContainsText() ? Clipboard.GetText() : Clipboard.ContainsFileDropList() ? string.Join("\n", Clipboard.GetFileDropList().Cast<string>()) : "")));
        g.Add("set", "Text in Zwischenablage legen", "Set clipboard text").Multi("text", "Text", "Text", true).Do(async c => { var t = c.Text("text"); await Clip(() => { Clipboard.SetDataObject(t, true); return 0; }); });
        g.Add("clear", "Zwischenablage leeren", "Clear clipboard contents").Do(c => Clip(() => { Clipboard.Clear(); return 0; }));
    }
}
