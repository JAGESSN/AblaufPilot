using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AblaufPilot.App;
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
    // ----
}
