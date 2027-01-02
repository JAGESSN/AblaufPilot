using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AblaufPilot.App;
using AutomationElement = FlaUI.Core.AutomationElements.AutomationElement;
using WF = System.Windows.Forms;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Windows, elements, mouse, keyboard, recording and dialogs, on windows of our own outside the screen.</summary>
public sealed class FensterFixTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();

    /// <param name="on">on the screen and in front, only for tests that may disturb the user</param>
    static async Task Wpf(Func<UIElement> content, Func<string, Window, Task> test, bool on = false)
    {
        var title = "ap-wpf-" + Guid.NewGuid().ToString("N")[..8]; var up = new TaskCompletionSource<Window>();
        var th = new Thread(() =>
        {
            var w = new Window { Title = title, Left = on ? 60 : -5000, Top = on ? 60 : -3000, Width = 420, Height = 600, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = on, ShowInTaskbar = false, Content = content() };
            w.ContentRendered += (_, _) => up.TrySetResult(w); w.Closed += (_, _) => w.Dispatcher.InvokeShutdown();
            w.Show(); Dispatcher.Run();
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA); th.Start(); var win = await up.Task;
        try { await test($"Window[name=\"{title}\"]", win); } finally { _ = win.Dispatcher.BeginInvoke(win.Close); }
    }
    sealed class Quiet(bool on) : WF.Form { protected override bool ShowWithoutActivation => !on; }
    static async Task Form(Func<WF.Control[]> content, Func<string, WF.Form, Task> test, bool on = false)
    {
        var title = "ap-form-" + Guid.NewGuid().ToString("N")[..8]; var up = new TaskCompletionSource<WF.Form>();
        var th = new Thread(() =>
        {
            var f = new Quiet(on) { Text = title, StartPosition = WF.FormStartPosition.Manual, Location = on ? new(60, 60) : new(-5000, -3000), Size = new(420, 600), ShowInTaskbar = false };
            f.Controls.AddRange(content()); f.Shown += (_, _) => up.SetResult(f); WF.Application.Run(f);
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA); th.Start(); var form = await up.Task;
        try { await test($"Window[name=\"{title}\"]", form); } finally { form.BeginInvoke(form.Close); }
    }
    static T Named<T>(T c, string name) where T : FrameworkElement { c.Name = name; return c; }
    [Fact, Trait("Needs", "Desktop")] public Task A_table_list_of_a_WinForms_program_is_read_with_its_texts() => Form(() =>
    {
        var l = new WF.ListView { Name = "liste", View = WF.View.Details, Width = 300 }; l.Columns.Add("Datei"); l.Columns.Add("Größe");
        for (var i = 1; i <= 30; i++) l.Items.Add(new WF.ListViewItem([$"f{i}.txt", i + " KB"]));
        return [l];
    }, async (win, _) =>
    {
        await _l.Ok(S("ui.extract", $"element={win} >> *[id=\"liste\"]")); var t = Assert.IsType<Table>(_l.Vars["DataFromWindow"]);
        Assert.Equal(["Datei", "Größe"], t.Columns); Assert.Equal(30, t.Rows.Count); Assert.Equal(["f30.txt", "30 KB"], t.Rows[29].Select(Val.ToText));
    });
    [Fact, Trait("Needs", "Desktop")] public async Task Lists_and_sliders_tell_their_value()
    {
        await Wpf(() => new StackPanel { Children = { Named(new ComboBox { ItemsSource = new[] { "Rot", "Blau" }, SelectedIndex = 1 }, "farbe"), Named(new ComboBox { ItemsSource = new[] { "Rot" } }, "leer"), Named(new Slider { Maximum = 10, Value = 2.5 }, "regler") } }, async (win, _) =>
        {
            foreach (var (id, want) in new[] { ("farbe", "Blau"), ("leer", ""), ("regler", "2.5") }) { await _l.Ok(S("ui.get", $"element={win} >> *[id=\"{id}\"]")); Assert.Equal(want, _l["AttributeValue"]); }
        });
        await Form(() => { var g = new WF.DataGridView { Name = "gitter", AllowUserToAddRows = false }; g.Columns.Add("a", "A"); g.Columns.Add("b", "B"); g.Rows.Add("x", null); return [g]; }, async (win, _) =>
        {
            await _l.Ok(S("ui.extract", $"element={win} >> *[id=\"gitter\"]")); Assert.Equal(["x", ""], Assert.IsType<Table>(_l.Vars["DataFromWindow"]).Rows.Single().Select(Val.ToText));
        });
    }
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public Task A_long_list_is_read_and_used_to_its_end() => Wpf(() => new StackPanel { Children = {
        Named(new ListBox { Height = 100, ItemsSource = Enumerable.Range(1, 500).Select(i => "Posten " + i).ToList() }, "liste"), Named(new ComboBox { ItemsSource = Enumerable.Range(1, 200).Select(i => "Wahl " + i).ToList() }, "auswahl"),
        Named(new ListBox { Height = 60, ItemsSource = Enumerable.Range(1, 300).Select(i => "D" + i % 3).ToList() }, "doppelt") } }, async (win, w) =>
    {
        object? Picked() => w.Dispatcher.Invoke(() => ((ListBox)((StackPanel)w.Content).Children[0]).SelectedItem);
        string El(string id) => $"element={win} >> *[id=\"{id}\"]";
        await _l.Ok(S("ui.extract", El("liste"))); var l = Val.ToList(_l.Vars["DataFromWindow"]); Assert.Equal((500, "Posten 500"), (l.Count, Val.ToText(l[^1])));
        await _l.Ok(S("ui.extract", El("auswahl"))); l = Val.ToList(_l.Vars["DataFromWindow"]); Assert.Equal((200, "Wahl 200"), (l.Count, Val.ToText(l[^1])));
        await _l.Ok(S("ui.select", El("liste"), "value=Posten 400")); Assert.Equal("Posten 400", Picked());
        await _l.Ok(S("ui.select", El("liste"), "value=sten 321")); Assert.Equal("Posten 321", Picked());
        await _l.Ok(S("ui.select", El("liste"), "by=index", "value=499")); Assert.Equal("Posten 500", Picked());
        Assert.Contains("gibt es nicht", await _l.Fails(S("ui.select", El("liste"), "value=Posten 501")));
        await _l.Ok(S("ui.radio", $"element={win} >> ListItem[name=\"Posten 250\"]", "timeout=3")); Assert.Equal("Posten 250", Picked());
        Assert.Contains("nicht gefunden", await _l.Fails(S("ui.radio", $"element={win} >> ListItem[name=\"Posten 501\"]", "timeout=0.5")));
        // WPF itself does not tell equal entries apart.
        await _l.Ok(S("ui.extract", El("doppelt"))); Assert.Contains(_l.Events, e => e.Text?.Contains("3 von 300") == true);
    });
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public async Task A_password_field_is_never_read()
    {
        async Task Check(string win, Func<string> now)
        {
            var el = $"element={win} >> Edit[id=\"pw\"]";
            await _l.Ok(S("ui.setText", el, "text=abc")); Assert.Equal("abc", now());
            Assert.Contains("Tastatureingabe nachahmen", await _l.Fails(S("ui.setText", el, "text=XY", "mode=append"))); Assert.Equal("abc", now());
            Assert.Contains("Kennwortfeld", await _l.Fails(S("ui.get", el))); Assert.Contains("Kennwortfeld", await _l.Fails(S("ui.if", el, "state=text", "text=a")));
            await _l.Ok(S("ui.extract", "element=" + win)); Assert.DoesNotContain("verweigert", _l["DataFromWindow"]);
        }
        await Form(() => [new WF.TextBox { Name = "pw", UseSystemPasswordChar = true }], (win, f) => Check(win, () => f.Invoke(() => f.Controls[0].Text)));
        await Wpf(() => new StackPanel { Children = { Named(new PasswordBox(), "pw") } }, (win, w) => Check(win, () => w.Dispatcher.Invoke(() => ((PasswordBox)((StackPanel)w.Content).Children[0]).Password)));
    }
    [Fact, Trait("Needs", "Desktop")] public Task Selected_options_are_read_next_to_a_data_grid() => Form(() =>
    {
        var g = new WF.DataGridView { Name = "gitter", Height = 80 }; g.Columns.Add("a", "A"); g.Rows.Add("x");
        return [g, new WF.CheckBox { Text = "Haken", Checked = true, Top = 100 }, new WF.CheckBox { Text = "Aus", Top = 130 }, new WF.RadioButton { Text = "Wahl", Checked = true, Top = 160 }];
    }, async (win, _) => { await _l.Ok(S("ui.selected", "window=" + win)); Assert.Equal(["Haken", "Wahl"], Val.ToList(_l.Vars["Selected"]).Select(Val.ToText).Order()); });
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public Task Line_breaks_arrive_in_a_Windows_text_field() => Form(() => [new WF.TextBox { Name = "viel", Multiline = true, Height = 90 }, new WF.TextBox { Name = "eins", Top = 100 }], async (win, f) =>
    {
        await _l.Ok(S("ui.setText", $"element={win} >> Edit[id=\"viel\"]", "text=Zeile1\nZeile2"), S("ui.setText", $"element={win} >> Edit[id=\"viel\"]", "text=\nZeile3", "mode=append"), S("ui.setText", $"element={win} >> Edit[id=\"eins\"]", "text=kurz"));
        Assert.Equal(("Zeile1\r\nZeile2\r\nZeile3", "kurz"), f.Invoke(() => (f.Controls[0].Text, f.Controls[1].Text)));
    });
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public Task What_cannot_be_used_says_so() => Form(() =>
        [new WF.Button { Name = "knopf", Text = "Knopf", Enabled = false }, new WF.TextBox { Name = "zu", Text = "alt", Enabled = false, Top = 40 }, new WF.TextBox { Name = "fest", Text = "alt", ReadOnly = true, Top = 80 }, new WF.Button { Name = "spaet", Text = "Später", Enabled = false, Top = 120 }], async (win, f) =>
    {
        string El(string id) => $"element={win} >> *[id=\"{id}\"]";
        foreach (var s in new[] { S("ui.press", El("knopf"), "timeout=0.5"), S("ui.click", El("knopf"), "kind=invoke", "timeout=0.5"), S("ui.click", El("knopf"), "timeout=0.5"), S("ui.setText", El("zu"), "text=neu", "timeout=0.5") }) Assert.Contains("deaktiviert", await _l.Fails(s));
        Assert.Contains("schreibgeschützt", await _l.Fails(S("ui.setText", El("fest"), "text=neu"))); Assert.Contains("schreibgeschützt", await _l.Fails(S("ui.setText", El("fest"), "text=neu", "type=true")));
        Assert.Equal(("alt", "alt"), f.Invoke(() => (f.Controls[1].Text, f.Controls[2].Text)));
        // It may become usable while the step waits.
        var hit = false; f.Invoke(() => f.Controls[3].Click += (_, _) => hit = true); _ = Task.Run(async () => { await Task.Delay(700); f.Invoke(() => f.Controls[3].Enabled = true); });
        await _l.Ok(S("ui.press", El("spaet"), "timeout=5")); for (var i = 0; i < 40 && !hit; i++) await Task.Delay(50); Assert.True(hit);
    });
    [Fact] public void A_menu_entry_with_exactly_this_name_comes_first()
    {
        string At(string part, params string[] names) => UiActions.MenuEntry(names, part) is >= 0 and var i ? names[i] : "";
        Assert.Equal("Speichern", At("Speichern", "Speichern unter...", "Speichern")); Assert.Equal("Speichern\tStrg+S", At("speichern", "Speichern unter...", "Speichern\tStrg+S")); Assert.Equal("Öffnen…", At("Öffnen", "Öffnen und reparieren", "Öffnen…"));
        Assert.Equal("Speichern unter...", At("Speichern u", "Speichern", "Speichern unter...")); Assert.Equal("Beenden", At("Been", "Beenden", "Beenden")); Assert.Equal("", At("Weg", "Datei"));
        var e = Assert.Throws<FlowException>(() => At("Speich", "Speichern unter...", "Speichern", "Datei")).Message; Assert.Contains("Speichern unter, Speichern", e); Assert.DoesNotContain("Datei", e);
    }
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public async Task A_menu_runs_what_the_path_says_and_closes_after_an_error()
    {
        var ran = "";
        await Form(() =>
        {
            var m = new WF.MenuStrip(); var d = new WF.ToolStripMenuItem("Datei");
            foreach (var n in new[] { "Speichern unter...", "Speichern", "Zu" }) d.DropDownItems.Add(n, null, (_, _) => ran += n + ";"); d.DropDownItems[2].Enabled = false; m.Items.Add(d); return [m, new WF.TextBox { Name = "feld", Top = 60 }];
        }, async (win, f) =>
        {
            await _l.Ok(S("ui.menu", "window=" + win, "path=Datei > Speichern")); for (var i = 0; i < 40 && ran.Length == 0; i++) await Task.Delay(50); Assert.Equal("Speichern;", ran);
            Assert.Contains("gibt es nicht", await _l.Fails(S("ui.menu", "window=" + win, "path=Datei > Fehlt"))); Assert.Contains("deaktiviert", await _l.Fails(S("ui.menu", "window=" + win, "path=Datei > Zu")));
            await _l.Ok(S("ui.focus", $"element={win} >> Edit[id=\"feld\"]"), S("keys.send", "keys=zz")); await Task.Delay(300); Assert.Equal("zz", f.Invoke(() => f.Controls.Find("feld", true)[0].Text));
        }, on: true);
    }
    [Fact, Trait("Needs", "Desktop")] public Task An_element_outside_the_visible_part_is_not_taken_for_a_target() => Form(() =>
    {
        var p = new WF.Panel { Name = "bereich", AutoScroll = true, Size = new(200, 100) }; for (var i = 1; i <= 20; i++) p.Controls.Add(new WF.Button { Text = "Knopf " + i, Top = (i - 1) * 40 });
        return [p, new WF.Button { Text = "Darunter", Top = 120, Size = new(200, 300) }];
    }, (win, _) =>
    {
        bool Meets(string name) { var e = Selector.Parse($"{win} >> Button[name=\"{name}\"]").FindAll().Single(); var r = e.BoundingRectangle; return UiActions.Meets(e, new(r.X + r.Width / 2, r.Y + r.Height / 2)); }
        Assert.Equal((true, true, false, false), (Meets("Knopf 1"), Meets("Darunter"), Meets("Knopf 5"), Meets("Knopf 20"))); return Task.CompletedTask;
    });
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public async Task An_element_is_scrolled_into_view_before_the_click()
    {
        var hit = "";
        await Form(() =>
        {
            var p = new WF.Panel { Name = "bereich", AutoScroll = true, Size = new(200, 100) };
            for (var i = 1; i <= 20; i++) { var b = new WF.Button { Text = "Knopf " + i, Top = (i - 1) * 40 }; b.Click += (_, _) => hit = b.Text; p.Controls.Add(b); }
            return [p, new WF.Button { Text = "Davor", Top = 120, Size = new(200, 200) }];
        }, async (win, f) =>
        {
            await _l.Ok(S("ui.click", $"element={win} >> Button[name=\"Knopf 20\"]")); for (var i = 0; i < 40 && hit == ""; i++) await Task.Delay(50); Assert.Equal("Knopf 20", hit);
            f.Invoke(() => { var l = new WF.Label { Text = "Decke", Location = f.Controls[1].Location, Size = f.Controls[1].Size }; f.Controls.Add(l); l.BringToFront(); });
            Assert.Contains("verdeckt", await _l.Fails(S("ui.click", $"element={win} >> Button[name=\"Davor\"]")));
        }, on: true);
        await Wpf(() => { var l = new ListBox { Height = 100, ItemsSource = Enumerable.Range(1, 500).Select(i => "Posten " + i).ToList() }; l.SelectionChanged += (_, _) => hit = (string)l.SelectedItem; return l; }, async (win, _) =>
        {
            await _l.Ok(S("ui.click", $"element={win} >> ListItem[name=\"Posten 400\"]")); for (var i = 0; i < 40 && hit != "Posten 400"; i++) await Task.Delay(50); Assert.Equal("Posten 400", hit);
        }, on: true);
    }
    [Fact, Trait("Needs", "Desktop")] public Task The_program_of_a_window_comes_from_Windows() => Form(() => [new WF.Button { Name = "knopf", Text = "Knopf" }], (win, f) =>
    {
        Assert.Equal("", Selector.ProcessName(0)); // not "Idle"
        var me = Selector.ProcessName(Environment.ProcessId); var w = Selector.Parse(win).FindAll().Single();
        foreach (var e in new[] { w, w.FindAllChildren()[0] }) Assert.Equal(Environment.ProcessId, Selector.Pid(e));
        Assert.Equal(me, WindowRef.From(f.Invoke(() => f.Handle)).Props["Process"]); Assert.StartsWith($"Window[process=\"{me}\"]", Selector.Build(w.FindAllChildren()[0])); return Task.CompletedTask;
    });
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public Task A_minimized_or_maximized_window_takes_its_new_place() => Wpf(() => new TextBlock(), async (win, w) =>
    {
        string W = "window=" + win; (double, double, double, double, WindowState) Now() => w.Dispatcher.Invoke(() => (w.Left, w.Top, w.ActualWidth, w.ActualHeight, w.WindowState));
        var dpi = w.Dispatcher.Invoke(() => System.Windows.Media.VisualTreeHelper.GetDpi(w).DpiScaleX);
        await _l.Ok(S("window.state", W, "state=6"), S("window.move", W, "x=50", "y=60"), S("window.resize", W, "width=700", "height=500")); await Task.Delay(300); Assert.Equal(WindowState.Minimized, Now().Item5);
        await _l.Ok(S("window.state", W, "state=9")); await Task.Delay(400); var n = Now(); Assert.Equal((50, 60, 700, 500, WindowState.Normal), ((int)Math.Round(n.Item1 * dpi), (int)Math.Round(n.Item2 * dpi), (int)Math.Round(n.Item3 * dpi), (int)Math.Round(n.Item4 * dpi), n.Item5));
        await _l.Ok(S("window.state", W, "state=3"), S("window.resize", W, "width=500", "height=300")); await Task.Delay(400); n = Now(); Assert.Equal((500, 300, WindowState.Normal), ((int)Math.Round(n.Item3 * dpi), (int)Math.Round(n.Item4 * dpi), n.Item5));
        await _l.Ok(S("window.state", W, "state=3")); await Task.Delay(400); n = Now(); Assert.Equal(WindowState.Maximized, n.Item5); Assert.True(n.Item3 * dpi > 600);
    }, on: true);
    [Fact] public async Task Faulty_patterns_and_pictures_are_named()
    {
        Assert.Contains("regulärer Ausdruck", await _l.Fails(S("window.if", "window=Window[name~=\"(\"]")));
        File.WriteAllText(_l.At("kein.png"), "Text"); Assert.Contains("kann nicht gelesen werden", await _l.Fails(S("mouse.ifImage", "image=kein.png")));
    }
    [Fact] public async Task Half_a_position_and_an_unknown_layout_are_named()
    {
        // Both fail before anything is sent.
        Assert.Contains("X und Y", await _l.Fails(S("mouse.click", "x=5"))); Assert.Contains("X und Y", await _l.Fails(S("mouse.click", "y=5")));
        foreach (var id in new[] { "zzzz", "0000ffff", "12345678901" }) Assert.Contains("nicht verfügbar", await _l.Fails(S("keys.setLayout", "id=" + id)));
        Assert.True(InputActions.IsLayout("00000407") && InputActions.IsLayout("407") && !InputActions.IsLayout("../x"));
    }
    [Fact, Trait("Needs", "Desktop")] public async Task A_blank_title_means_no_window()
    {
        foreach (var s in new[] { S("window.get", "window=%T%", "focus=false"), S("window.if", "window=%T%") }) Assert.Contains("Leerzeichen", await _l.Fails(S("var.set", "name=T", "value=%' '%"), s));
    }
    [Fact] public async Task A_date_of_the_Explorer_is_a_date()
    {
        // It writes marks for the reading direction between the parts.
        string lrm = ((char)0x200E).ToString(), t = $"{lrm}24.{lrm}12.{lrm}2026 {(char)0x200F}{lrm}10:05"; var want = new DateTime(2026, 12, 24, 10, 5, 0);
        Assert.Equal(want, Val.ToDate(t));
        foreach (var f in new[] { "", "dd.MM.yyyy HH:mm" }) { await _l.Ok(S("text.toDate", "text=" + t, "format=" + f)); Assert.Equal(want, _l.Vars["TextAsDateTime"]); }
    }
    /// <summary>A dialog of the program beside the screen, without the focus.</summary>
    static Task<T?> Ask<T>(Func<Window, Action<T?>, UIElement> build, Action<Window> test, bool on = false, double seconds = 0)
    {
        var end = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var th = new Thread(() =>
        {
            T? got = default;
            try
            {
                var w = Dialogs.Frame<T?>("ap-dialog", false, seconds, build, v => got = v); w.ShowActivated = on; w.ShowInTaskbar = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = on ? 60 : -5000; w.Top = on ? 60 : -3000;
                w.ContentRendered += (_, _) => w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => { try { test(w); } catch (Exception e) { end.TrySetException(e); } w.Close(); });
                w.Closed += (_, _) => w.Dispatcher.InvokeShutdown(); w.Show(); Dispatcher.Run(); end.TrySetResult(got);
            }
            catch (Exception e) { end.TrySetException(e); }
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA); th.Start(); return end.Task;
    }
    static IEnumerable<T> Parts<T>(DependencyObject o) where T : DependencyObject { for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++) { var x = System.Windows.Media.VisualTreeHelper.GetChild(o, i); if (x is T t) yield return t; foreach (var y in Parts<T>(x)) yield return y; } }
    static void Press(UIElement to, System.Windows.Input.Key k, RoutedEvent how) => to.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(to)!, 0, k) { RoutedEvent = how });
    [Fact, Trait("Needs", "Desktop")] public async Task A_date_that_is_none_keeps_the_dialog_open()
    {
        foreach (var label in new[] { "", "Liefertag" })
        {
            var o = await Ask<Obj>((w, done) => DialogActions.Inputs(w, done, "Wann?", [new("date", "date", label, "2026-12-24")]), w =>
            {
                var box = Parts<System.Windows.Controls.Primitives.DatePickerTextBox>(w).Single(); var ok = Parts<Button>(w).Single(b => b.IsDefault);
                // Leaving the field comes before the click.
                void Ok(string typed) { box.Text = typed; box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent)); ok.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
                foreach (var bad in new[] { "99.99.9999", "" }) { Ok(bad); Assert.True(w.IsVisible); Assert.Contains(Parts<TextBlock>(w), t => t.IsVisible && t.Text.Contains("gültiges Datum") && t.Text.Contains(label)); }
                Ok(new DateTime(2026, 12, 31).ToShortDateString()); Assert.False(w.IsVisible);
            });
            Assert.Equal(new DateTime(2026, 12, 31), o!["date"]);
        }
    }
    [Fact, Trait("Needs", "Desktop")] public async Task Enter_in_a_date_field_confirms()
    {
        var o = await Ask<Obj>((w, done) => DialogActions.Inputs(w, done, "Wann?", [new("date", "date", "", "2026-12-24")]), w =>
        {
            var box = Parts<System.Windows.Controls.Primitives.DatePickerTextBox>(w).Single();
            box.Text = "99.99.9999"; Press(box, System.Windows.Input.Key.Enter, System.Windows.Input.Keyboard.KeyDownEvent); Assert.True(w.IsVisible);
            box.Text = new DateTime(2026, 12, 31).ToShortDateString(); Press(box, System.Windows.Input.Key.Enter, System.Windows.Input.Keyboard.KeyDownEvent); Assert.False(w.IsVisible);
        });
        Assert.Equal(new DateTime(2026, 12, 31), o!["date"]);
    }
    [Fact, Trait("Needs", "Desktop")] public async Task The_list_has_the_focus_at_once()
    {
        foreach (var multi in new[] { false, true })
            await Ask<int[]>((w, done) => DialogActions.Choice(w, done, "Was?", ["a", "b"], multi), w => { var at = System.Windows.Input.FocusManager.GetFocusedElement(w); if (multi) Assert.IsType<ListBox>(at); else Assert.Equal("a", Assert.IsType<ListBoxItem>(at).Content); });
        await Ask<int[]>((w, done) => DialogActions.Choice(w, done, "Was?", [], false), w => Assert.True(w.IsVisible));
    }
    [Fact, Trait("Needs", "Desktop")] public Task A_very_long_time_to_close_is_no_error() => Ask<string>((_, _) => new TextBlock(), w => Assert.True(w.IsVisible), seconds: 100_000_000);
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public async Task Esc_closes_the_open_list_first() =>
        await Ask<Obj>((w, done) => DialogActions.Inputs(w, done, "", [new("l", "list", "L", "a;b"), new("d", "date", "D", "")]), w =>
        {
            var l = Parts<ComboBox>(w).Single(); var d = Parts<DatePicker>(w).Single(); void Esc() => Press(w, System.Windows.Input.Key.Escape, System.Windows.Input.Keyboard.PreviewKeyDownEvent);
            l.IsDropDownOpen = true; Esc(); Assert.True(w.IsVisible); l.IsDropDownOpen = false; d.IsDropDownOpen = true; Esc(); Assert.True(w.IsVisible); d.IsDropDownOpen = false; Esc(); Assert.False(w.IsVisible);
        }, on: true);
    static Tracker.Hit Field(string n, string type = "Edit", bool secret = false) => new(null!, default, n, n, type, secret);
    static string[] Seen(Take t) => [.. t.Done().Steps.Select(s => string.Join(" ", new[] { s.Action }.Concat(s.Params.Values)))];
    [Fact] public void Pasted_text_is_recorded_once()
    {
        var text = new Dictionary<string, string> { ["A"] = "", ["B"] = "", ["C"] = "alt" }; var take = new Take([]); var at = "A"; var t = new Typing(take, h => text[h.Name], () => Field(at));
        void Into(string to) { at = to; t.Click(Field(to)); }
        // The program has pasted already when the field is read.
        Into("A"); text["A"] = "x"; t.Typed(); text["A"] = "xPASTE"; t.Key("V", "{Ctrl+V}"); t.Key("Z", "{Ctrl+Z}"); text["A"] = "x"; t.Key("Y", "{Ctrl+Y}"); text["A"] = "xPASTE";
        Into("C"); text["C"] = "altPASTE"; t.Key("V", "{Ctrl+V}"); t.Leave(); Assert.Equal(["ui.setText A xPASTE", "ui.setText C altPASTE"], Seen(take));
        // An empty field takes whatever is in the clipboard when the flow runs.
        take = new([]); t = new(take, h => text[h.Name], () => Field(at)); Into("B"); text["B"] = "PASTE"; t.Key("V", "{Ctrl+V}"); t.Leave();
        Into("C"); t.Key("A", "{Ctrl+A}"); text["C"] = "PASTE"; t.Key("V", "{Ctrl+V}"); t.Leave(); Assert.Equal(["{Ctrl+V}", "{Ctrl+A}", "{Ctrl+V}"], take.Done().Steps.Where(s => s.Action != "ui.focus").Select(s => s.Params.GetValueOrDefault("keys") ?? s.Action));
    }
    [Fact] public void Keys_go_into_the_field_that_was_clicked()
    {
        var text = new Dictionary<string, string> { ["A"] = "", ["B"] = "alt" }; var take = new Take([]); var at = "A"; var t = new Typing(take, h => text[h.Name], () => Field(at));
        t.Click(Field("A")); text["A"] = "PASTE"; t.Key("V", "{Ctrl+V}"); t.Key("Enter", "{Enter}"); at = "B"; t.Click(Field("B")); t.Key("Enter", "{Enter}"); t.Leave();
        Assert.Equal(["ui.focus A", "keys.send {Ctrl+V}", "keys.send {Enter}", "ui.focus B", "keys.send {Enter}"], Seen(take));
    }
    [Fact] public void Enter_in_a_text_of_several_lines_is_typing()
    {
        var text = new Dictionary<string, string> { ["M"] = "", ["E"] = "" }; var take = new Take([]); var at = "M"; var t = new Typing(take, h => text[h.Name], () => Field(at));
        t.Click(Field("M")); text["M"] = "a"; t.Typed(); _ = Task.Run(async () => { await Task.Delay(60); text["M"] = "a\r\n"; }); t.Key("Enter", "{Enter}"); text["M"] = "a\r\nb"; t.Typed();
        // A chat is empty again after Enter, and a dialog may be gone.
        at = "E"; t.Click(Field("E")); text["E"] = "hallo"; t.Typed(); _ = Task.Run(async () => { await Task.Delay(60); text["E"] = ""; }); t.Key("Enter", "{Enter}"); t.Leave();
        Assert.Equal(["ui.setText M a\r\nb", "ui.setText E hallo", "ui.focus E", "keys.send {Enter}"], Seen(take));
    }
    static System.Drawing.Point Middle(string selector) { var r = Selector.Parse(selector).FindAll().Single().BoundingRectangle; return new(r.X + r.Width / 2, r.Y + r.Height / 2); }
    [Fact, Trait("Needs", "Desktop")] public Task Every_click_becomes_a_step() => Form(() => [new WF.Button { Name = "knopf", Text = "Weiter" }, new WF.CheckBox { Name = "haken", Text = "Haken", Checked = true, Top = 40 }, new WF.TextBox { Name = "feld", Text = "alt", Top = 80 }], async (win, f) =>
    {
        // Only the lookup, nothing is clicked for real.
        using var t = new Tracker(false, -1); var take = new Take([]); var typing = new Typing(take, h => h.El.Patterns.Value.Pattern.Value.Value, () => null); var c = new Clicks(take, typing, t, 5000);
        System.Drawing.Point a = Middle(win + " >> Button[name=\"Weiter\"]"), b = Middle(win + " >> CheckBox[name=\"Haken\"]"), e = Middle(win + " >> Edit[id=\"feld\"]");
        var one = c.Down(a.X, a.Y, true); var two = c.Down(b.X, b.Y, false); var three = c.Down(e.X, e.Y, false); var four = c.Down(a.X, a.Y, false);
        var facts = Selector.Note(Selector.Parse(win + " >> Button[name=\"Weiter\"]").FindAll().Single());
        // The click took the button away, and the worker comes late: the text was typed by then.
        f.Invoke(() => { f.Controls[2].Text = "neu"; f.Controls.RemoveAt(0); }); await Task.Delay(100);
        one(); two(); three(); four();
        // The program did not answer in time.
        var slow = new Clicks(take, typing, t, 0); slow.Down(b.X, b.Y, true)(); var d = slow.Down(b.X, b.Y, false); var dd = slow.Down(b.X, b.Y, false); d(); dd();
        var r = take.Done(); string El(int i) => r.Elements.Single(x => x.Name == r.Steps[i].Params["element"]).Selector;
        Assert.Equal(["ui.click", "ui.check", "ui.setText", "ui.press", "flow.comment", "mouse.click", "flow.comment", "mouse.click"], r.Steps.Select(s => s.Action));
        Assert.Contains("Button[id=\"knopf\"]", El(0)); Assert.Equal(El(0), El(3)); Assert.EndsWith(">> Button[id=\"knopf\"][name=\"Weiter\"]", Selector.Build(facts)); Assert.Equal(("on", "neu", "right", "double", b.X.ToString()), (r.Steps[1].Params["state"], r.Steps[2].Params["text"], r.Steps[5].Params["button"], r.Steps[7].Params["event"], r.Steps[7].Params["x"]));
    });
    [Fact] public void A_program_that_does_not_answer_is_passed_over() => Assert.True(Uia.Gone(new System.ComponentModel.Win32Exception(unchecked((int)0x80004005))));
    [Fact, Trait("Needs", "Desktop")] public Task After_scrolling_the_element_now_under_the_pointer_counts() => Wpf(() =>
    {
        var l = new ListBox { Height = 100, ItemsSource = Enumerable.Range(1, 800).Select(i => "Posten " + i).ToList() }; VirtualizingPanel.SetVirtualizationMode(l, VirtualizationMode.Recycling); return l;
    }, async (win, w) =>
    {
        // Lists may use the same entry at the same place again.
        using var t = new Tracker(false, -1); var p = Middle(win + " >> ListItem[name=\"Posten 1\"]"); Assert.Contains("Posten 1", t.At(p.X, p.Y)!.Name); Assert.NotNull(t.Known(p.X, p.Y));
        w.Dispatcher.Invoke(() => ((ListBox)w.Content).ScrollIntoView("Posten 200")); await Task.Delay(200);
        var take = new Take([]); new Clicks(take, new(take, _ => "", () => null), t, 5000).Down(p.X, p.Y, false)(); Assert.DoesNotContain("Posten 1\"", take.Done().Elements.Single().Selector);
        t.Forget(); Assert.Null(t.Known(p.X, p.Y));
    });
    [Fact, Trait("Needs", "Desktop")] public Task A_cell_that_cannot_be_edited_stands_for_its_row() => Wpf(() => new ListBox { Items = { new ListBoxItem { Content = Named(new TextBox { Text = "docs", IsReadOnly = true, Focusable = false }, "zelle") }, new ListBoxItem { Content = Named(new TextBox { Text = "x" }, "feld") } } }, (win, _) =>
    {
        using var t = new Tracker(false, -1); string Type(string id) { var p = Middle($"{win} >> Edit[id=\"{id}\"]"); return t.At(p.X, p.Y)!.Type; }
        Assert.Equal(("ListItem", "Edit"), (Type("zelle"), Type("feld"))); var take = new Take([]); var c = new Clicks(take, new(take, _ => "", () => null), t, 5000); var at = Middle(win + " >> Edit[id=\"zelle\"]");
        var one = c.Down(at.X, at.Y, false); var two = c.Down(at.X, at.Y, false); one(); two(); var s = take.Done().Steps.Single(); Assert.Equal(("ui.click", "double"), (s.Action, s.Params["kind"])); return Task.CompletedTask;
    });
    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")] public Task A_drop_down_list_is_read_with_its_entries() => Form(() => { var l = new WF.ComboBox { Name = "farbe" }; l.Items.AddRange("Rot", "Blau"); return [l]; }, async (win, _) =>
    {
        await _l.Ok(S("ui.extract", $"element={win} >> ComboBox[id=\"farbe\"]")); Assert.Contains("Rot", _l["DataFromWindow"]); Assert.Contains("Blau", _l["DataFromWindow"]); Assert.DoesNotContain("Öffnen", _l["DataFromWindow"]);
    }, on: true);
    [Fact, Trait("Needs", "Desktop")] public Task A_number_that_only_counts_the_entries_is_no_id() => Wpf(() =>
    {
        // The file list of the Explorer numbers its entries like this.
        var l = new ListBox { Width = 200, Height = 300 }; foreach (var n in new[] { "docs", "src", "zzz" }) Entry(l, l.Items.Count, n);
        var k = new StackPanel { Children = { l } }; foreach (var id in new[] { "7", "4711" }) { var b = new Button { Content = "Taste " + id }; System.Windows.Automation.AutomationProperties.SetAutomationId(b, id); k.Children.Add(b); } return k;
    }, async (win, w) =>
    {
        string Build(string name) => Selector.Build(Selector.Parse($"{win} >> *[name=\"{name}\"]").FindAll().First(e => e.Properties.ControlType.ValueOrDefault is not FlaUI.Core.Definitions.ControlType.Text));
        var docs = Build("docs"); Assert.EndsWith(">> ListItem[name=\"docs\"]", docs); Assert.EndsWith(">> ListItem[name=\"zzz\"]", Build("zzz")); Assert.EndsWith(">> Button[id=\"7\"]", Build("Taste 7")); Assert.EndsWith(">> Button[id=\"4711\"]", Build("Taste 4711"));
        Assert.Contains(Look.Elements(Selector.Parse(win).FindAll().Single()), e => e.Type == "ListItem" && e.Selector.EndsWith("[name=\"src\"]"));
        w.Dispatcher.Invoke(() => { var l = (ListBox)((StackPanel)w.Content).Children[0]; l.Items.Clear(); foreach (var n in new[] { "aaa", "docs", "src", "zzz" }) Entry(l, l.Items.Count, n); }); await Task.Delay(200);
        Assert.Equal("docs", Selector.Parse(docs).FindAll().Single().Name);
        // What was stored before goes on as it was.
        Assert.Equal("aaa", Selector.Parse(docs.Replace("name=\"docs\"", "id=\"0\"")).FindAll().Single().Name);
    });
    static void Entry(ListBox l, int id, string name) { var i = new ListBoxItem { Content = name }; System.Windows.Automation.AutomationProperties.SetAutomationId(i, id.ToString()); l.Items.Add(i); }
    [Fact, Trait("Needs", "Desktop")] public Task The_line_of_a_Windows_list_is_no_id() => Form(() => { var l = new WF.ListView { Name = "liste", View = WF.View.Details, Width = 300 }; l.Columns.Add("Datei", 200); foreach (var n in new[] { "a.txt", "b.txt", "b.txt" }) l.Items.Add(n); return [l]; }, (win, _) =>
    {
        string At(int i) => Selector.Build(Selector.Parse(win + " >> ListItem").FindAll()[i]); Assert.EndsWith(">> ListItem[name=\"a.txt\"]", At(0)); Assert.EndsWith(">> ListItem[name=\"b.txt\"][index=1]", At(2)); return Task.CompletedTask;
    });
    [Fact, Trait("Needs", "Desktop")] public Task A_scroll_bar_belongs_to_its_list() => Form(() =>
    {
        var l = new WF.ListView { Name = "liste", View = WF.View.Details, Size = new(300, 120) }; l.Columns.Add("Datei", 200); l.Columns.Add("Art", 300); for (var i = 1; i <= 40; i++) l.Items.Add(new WF.ListViewItem(["f" + i, "Text"])); return [l];
    }, (win, f) =>
    {
        // Some lists name the entry that would lie there, had they no scroll bar.
        var text = Selector.Parse(win + " >> Text[name=\"Text\"]").FindAll()[0]; var all = Selector.Parse(win + " >> ScrollBar").FindAll().SelectMany(b => b.FindAllChildren()).ToList(); Assert.Equal(8, all.Count);
        bool Meets(FlaUI.Core.AutomationElements.AutomationElement e) { var r = e.BoundingRectangle; return UiActions.Meets(e, new(r.X + r.Width / 2, r.Y + r.Height / 2), text); }
        Assert.All(all, e => Assert.True(Meets(e), e.Name)); Assert.False(Meets(Selector.Parse(win + " >> ListItem[name=\"f2\"]").FindAll().Single()));
        f.Invoke(() => { var d = new WF.Panel { Size = new(400, 200) }; f.Controls.Add(d); d.BringToFront(); }); Assert.All(all, e => Assert.False(Meets(e), e.Name)); return Task.CompletedTask;
    });
    [Fact, Trait("Needs", "Desktop")] public async Task A_cover_of_exactly_the_same_size_is_seen()
    {
        bool Meets(string s) { var e = Selector.Parse(s).FindAll().Single(); var r = e.BoundingRectangle; return UiActions.Meets(e, new(r.X + r.Width / 2, r.Y + r.Height / 2)); }
        await Form(() => [new WF.Label { Text = "Decke", Size = new(100, 50) }, new WF.Button { Text = "Knopf", Size = new(100, 50) }, new WF.Button { Text = "Frei", Top = 100 }], (win, _) =>
        {
            Assert.Equal((false, true), (Meets(win + " >> Button[name=\"Knopf\"]"), Meets(win + " >> Button[name=\"Frei\"]"))); return Task.CompletedTask;
        });
    }
    const string OldForm = """
        Add-Type -AssemblyName System.Windows.Forms
        $f = New-Object Windows.Forms.Form -Property @{ Text = 'TITLE'; StartPosition = 'Manual'; Left = -5000; Top = -3000; ShowInTaskbar = $false; WindowState = 'Normal' }
        $y = 0; foreach ($s in 'DropDown', 'DropDownList') { $c = New-Object Windows.Forms.ComboBox -Property @{ Name = $s; DropDownStyle = $s; Top = $y }; $c.Items.AddRange(@('Rot', 'Blau')); $c.Add_SelectedIndexChanged({ $f.Text = 'TITLE ' + $this.Name + ' ' + $this.SelectedItem }); $f.Controls.Add($c); $y += 40 }
        Add-Type -Name W -Namespace N -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);'
        [void][N.W]::ShowWindow($f.Handle, 4); [Windows.Forms.Application]::Run((New-Object Windows.Forms.ApplicationContext))
        """;
    [Fact, Trait("Needs", "Desktop")] public async Task The_lists_of_an_old_program_are_read_and_set()
    {
        // Windows PowerShell brings the old .NET Framework along. The window stays beside the screen and never gets the focus.
        var title = "ap-alt-" + Guid.NewGuid().ToString("N")[..8]; File.WriteAllText(_l.At("f.ps1"), OldForm.Replace("TITLE", title));
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", _l.At("f.ps1")]) { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            foreach (var id in new[] { "DropDown", "DropDownList" })
            {
                var el = $"element=Window[name^=\"{title}\"] >> ComboBox[id=\"{id}\"]"; await _l.Ok(S("ui.extract", el, "timeout=30")); Assert.Equal(["Rot", "Blau"], Val.ToList(_l.Vars["DataFromWindow"]).Select(Val.ToText));
                foreach (var (by, v, want) in new[] { ("text", "blau", "Blau"), ("index", "0", "Rot"), ("text", "Bla", "Blau") }) { await _l.Ok(S("ui.select", el, "by=" + by, "value=" + v)); await _l.Ok(S("ui.get", el)); Assert.Equal(want, _l["AttributeValue"]); await _l.Ok(S("window.wait", $"window={title} {id} {want}", "timeout=5")); }
                Assert.Contains("Vorhanden: Rot, Blau", await _l.Fails(S("ui.select", el, "value=Grün")));
            }
        }
        finally { p.Kill(true); }
    }
    [Fact, Trait("Needs", "Desktop")] public Task An_entry_of_a_program_that_answers_slowly_is_recorded() => Wpf(() => new ListBox { ItemsSource = new[] { "Posten 1", "Posten 2", "Posten 3" } }, async (win, w) =>
    {
        // While the selector is built, a program with many entries answers nothing else for seconds.
        string Slow(Selector.Facts f) { w.Dispatcher.Invoke(() => Thread.Sleep(1500)); return Selector.Build(f); }
        var p = w.Dispatcher.Invoke(() => { var l = (ListBox)w.Content; return Enumerable.Range(0, 3).Select(i => { var x = ((ListBoxItem)l.ItemContainerGenerator.ContainerFromIndex(i)).PointToScreen(new(20, 8)); return new System.Drawing.Point((int)x.X, (int)x.Y); }).ToArray(); });
        var at = new System.Drawing.Point(-9000, -9000); using var t = new Tracker(false, -1, () => at, Slow); var take = new Take([]); var c = new Clicks(take, new(take, _ => "", () => null), t); t.Look(p[0].X, p[0].Y);
        foreach (var x in p) { at = x; await Task.Delay(600); c.Down(x.X, x.Y, false)(); }
        Assert.Equal(["ui.click", "ui.click", "ui.click"], take.Done().Steps.Select(s => s.Action)); Assert.All(take.Done().Elements.Zip([1, 2, 3]), x => Assert.EndsWith($"[name=\"Posten {x.Second}\"]", x.First.Selector));
    });
    [Fact, Trait("Needs", "Desktop")] public async Task What_is_typed_into_a_cell_belongs_to_the_cell()
    {
        // The field in the cell is only there while typing, and on replay nobody types yet.
        async Task Check(string win, FrameworkInvoke ui, Func<AutomationElement> edit, Action<string> type, Action end, Func<string> content)
        {
            var f = edit(); await Task.Delay(300); using var t = new Tracker(false, -1, () => new(-9000, -9000)); var take = new Take([]); var typing = new Typing(take, Tracker.Read, () => null);
            typing.Click(t.Build(Tracker.Of(f))!); ui(() => type("neu")); ui(end); typing.Leave();
            var s = Assert.Single(take.Done().Steps); Assert.Equal(("ui.setText", "neu"), (s.Action, s.Params["text"])); var el = "element=" + take.Done().Elements.Single().Selector; Assert.Empty(Selector.Parse(win + " >> Edit").FindAll());
            await _l.Ok(S("ui.setText", el, "text=nochmal")); var now = ""; ui(() => now = content()); Assert.Equal("nochmal", now);
        }
        await Form(() => { var g = new WF.DataGridView { Name = "gitter", AllowUserToAddRows = false, Size = new(380, 200) }; g.Columns.Add("a", "Name"); g.Columns.Add("b", "Menge"); g.Rows.Add("Apfel", "3"); g.Rows.Add("Birne", null); return [g]; }, (win, f) =>
        {
            var g = (WF.DataGridView)f.Controls[0]; return Check(win, a => f.Invoke(a), () => Uia.From(f.Invoke(() => { g.CurrentCell = g[1, 1]; g.BeginEdit(true); return g.EditingControl!.Handle; }))!, x => g.EditingControl!.Text = x, () => { g.EndEdit(); g.CurrentCell = g[0, 0]; }, () => g[1, 1].Value + "");
        });
        await Wpf(() => { var g = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, ItemsSource = new List<Ware> { new() { Name = "Apfel", Menge = "3" }, new() { Name = "Birne", Menge = "3" } } }; foreach (var n in new[] { "Name", "Menge" }) g.Columns.Add(new DataGridTextColumn { Header = n, Binding = new System.Windows.Data.Binding(n), Width = 100 }); return g; }, (win, w) =>
        {
            var (g, items) = w.Dispatcher.Invoke(() => ((DataGrid)w.Content, (List<Ware>)((DataGrid)w.Content).ItemsSource)); TextBox? b = null;
            return Check(win, a => w.Dispatcher.Invoke(a), () => { w.Dispatcher.Invoke(() => { g.CurrentCell = new(items[1], g.Columns[1]); g.PreparingCellForEdit += (_, e) => b = e.EditingElement as TextBox; g.BeginEdit(); }); return Selector.Parse(win + " >> Edit").FindAll().Single(); }, x => b!.Text = x, () => g.CommitEdit(DataGridEditingUnit.Row, true), () => { g.CommitEdit(DataGridEditingUnit.Row, true); return items[1].Menge; }); // as when the row is left
        });
    }
    delegate void FrameworkInvoke(Action a);
    sealed class Ware { public string Name { get; set; } = ""; public string Menge { get; set; } = ""; }
    [Fact] public void A_cell_is_filled_before_Enter_goes_on()
    {
        // What was typed stands in the cell only once Enter has confirmed it.
        var text = "alt"; var take = new Take([]); var reads = 0; var t = new Typing(take, _ => ++reads > 1 ? "neu" : text, () => new(null!, default, "Z", "Z", "Edit", false, "alt", true)); t.Typed(5); t.Key("Enter", "{Enter}");
        Assert.Equal(["ui.setText neu", "ui.focus ", "keys.send "], take.Done().Steps.Select(s => s.Action + " " + s.Params.GetValueOrDefault("text")));
        take = new([]); t = new(take, _ => "alt", () => new(null!, default, "Z", "Z", "Edit", false, "alt", true)); t.Typed(5); t.Leave(); Assert.Empty(take.Done().Steps);
    }
    [Fact] public void Keys_that_move_in_a_list_are_recorded()
    {
        static string[] Steps(Take t) => [.. t.Done().Steps.Select(s => s.Action + " " + (s.Params.GetValueOrDefault("element") + " " + s.Params.GetValueOrDefault("keys") + s.Params.GetValueOrDefault("text")).Trim())];
        var text = new Dictionary<string, string> { ["A"] = "", ["Zahl"] = "1" }; var take = new Take([]); Tracker.Hit? at = Field("Liste", "List"); var t = new Typing(take, h => text[h.Name], () => at);
        t.Leave(); take.Add("ui.click", "element", "Zeile 1"); t.Move("Down", "{Down}", 7); t.Move("Down", "{Down}", 7); t.Move("Delete", "{Delete}", 7); t.Key("Enter", "{Enter}"); t.Move("End", "{Shift+End}", 7);
        Assert.Equal(["ui.click Zeile 1", "keys.send {Down}{Down}{Delete}", "keys.send {Enter}", "keys.send {Shift+End}"], Steps(take));
        // In a text field only the text counts in the end, also in one that counts up with the arrows.
        take = new([]); t = new(take, h => text[h.Name], () => at); at = Field("A"); t.Typed(8); text["A"] = "ab"; t.Move("Left", "{Left}", 8); t.Move("Home", "{Home}", 8); t.Move("Delete", "{Delete}", 8); text["A"] = "b"; t.Leave();
        t.Tab(at = Field("Zahl")); t.Move("Left", "{Left}", 9); t.Leave(); t.Tab(at); t.Move("Up", "{Up}", 9); text["Zahl"] = "2"; t.Leave(); Assert.Equal(["ui.setText A b", "ui.setText Zahl 2"], Steps(take));
        // Tab itself is no step, so the list needs the focus. A menu takes the keys although the field keeps the focus.
        take = new([]); t = new(take, h => text[h.Name], () => at); t.Tab(at = Field("Liste", "List")); t.Move("Down", "{Down}", 7); t.Move("Down", "{Down}", 7); at = Field("A"); t.Move("Down", "{Down}", 8); t.Leave(); t.Menu = true; t.Move("Down", "{Down}", 8); t.Key("Enter", "{Enter}"); t.Move("Down", "{Down}", 8); t.Move("Down", "{Down}", 8, true);
        Assert.Equal(["ui.focus Liste", "keys.send {Down}{Down}{Down}", "keys.send {Enter}", "keys.send {Down}"], Steps(take));
        // In a table the arrows go to the next cell, unless somebody is typing in this one.
        static Tracker.Hit Cell(string n, string type) => new(null!, default, n, n, type, false, "alt", true);
        take = new([]); t = new(take, h => h.Name == "Z2" ? "neu" : "alt", () => at); at = Cell("Z1", "DataItem"); t.Move("Down", "{Down}", 7); at = Cell("Z2", "DataItem"); t.Typed(7); at = Cell("Z2", "Edit"); t.Move("Left", "{Left}", 8); at = Cell("Z3", "DataItem"); t.Move("Down", "{Down}", 7); t.Leave();
        Assert.Equal(["keys.send {Down}", "ui.setText Z2 neu", "ui.focus Z2", "keys.send {Down}"], Steps(take));
    }
    // ----
}
