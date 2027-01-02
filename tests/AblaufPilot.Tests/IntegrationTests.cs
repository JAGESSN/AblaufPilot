using System.Drawing;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Real browser, real windows and real processes, but only ones the test itself starts. Never touches mouse or clipboard.</summary>
public sealed class IntegrationTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    string J(string v) => Val.ToJson(_l.Vars[v]);

    [Fact]
    public async Task Scripts()
    {
        await _l.Ok(S("script.powershell", "code=Write-Output 'Grüße'").To("ScriptOutput", "Ps"), S("script.cmd", "code=echo Käse").To("ScriptOutput", "Cmd"));
        Assert.Equal(("Grüße", "Käse"), (_l["Ps"], _l["Cmd"]));
        Assert.Contains("Code 3", await _l.Fails(S("script.powershell", "code=exit 3")));
        await _l.Ok(S("script.cmd", "code=exit /b 5", "fail=false"));
        Assert.Equal("5", _l["ExitCode"]);
        Assert.Contains("zu lange", await _l.Fails(S("script.powershell", "code=Start-Sleep 30", "timeout=1")));
    }

    [Fact]
    public async Task CmdSession()
    {
        await _l.Ok(S("cmd.open", "window=hidden"), S("cmd.write", "session=%CmdSession%", "command=set X=42"), S("cmd.write", "session=%CmdSession%", "command=echo Wert_%%X%%"), S("cmd.wait", "session=%CmdSession%", "text=Wert_42", "timeout=10"), S("cmd.read", "session=%CmdSession%"));
        Assert.Contains("Wert_42", _l["CmdOutput"]);
    }

    [Fact]
    public async Task ProcessStartsAndIsWaitedFor()
    {
        await _l.Ok(S("system.run", "app=cmd.exe", "args=/c exit 7", "style=hidden", "wait=exit", "timeout=20"), S("workstation.getResolution"));
        Assert.Equal("7", _l["AppExitCode"]);
        Assert.True((double)_l.Vars["ScreenWidth"]! > 0);
    }

    [Fact]
    public async Task Http()
    {
        var port = 20000 + Random.Shared.Next(20000);
        using var srv = new HttpListener();
        srv.Prefixes.Add($"http://localhost:{port}/"); srv.Start();
        _ = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var c = await srv.GetContextAsync();
                    var body = await new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEndAsync();
                    c.Response.StatusCode = c.Request.Url!.AbsolutePath == "/weg" ? 404 : 200;
                    var b = Encoding.UTF8.GetBytes($"{c.Request.HttpMethod}|{body}|{c.Request.Headers["X-Test"]}|{c.Request.Headers["Authorization"]}");
                    await c.Response.OutputStream.WriteAsync(b); c.Response.Close();
                }
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
        });
        var u = $"url=http://localhost:{port}";
        await _l.Ok(S("http.request", u, "method=POST", "body={\"ä\":1}", "headers=X-Test: ja", "user=a", "password=b"), S("http.download", u + "/datei.txt", "file=d.txt"));
        Assert.Equal("POST|{\"ä\":1}|ja|Basic YTpi", _l["WebServiceResponse"]);
        Assert.StartsWith("GET", File.ReadAllText(_l.At("d.txt")));
        Assert.Contains("404", await _l.Fails(S("http.download", u + "/weg", "file=e.txt")));
        Assert.False(File.Exists(_l.At("e.txt")) || File.Exists(_l.At("e.txt.part")));
    }

    [Fact]
    public async Task BrowserAndPdf()
    {
        File.WriteAllText(_l.At("seite.html"), """
            <!doctype html><meta charset="utf-8"><title>Testseite</title><h1>Rechnung</h1>
            <input id="name"><select id="art"><option>Post<option>Kurier</select><input type="checkbox" id="ok">
            <button id="go" onclick="setTimeout(()=>document.getElementById('out').textContent=[document.getElementById('name').value,document.getElementById('art').value,document.getElementById('ok').checked].join('|'),300)">Los</button><p id="out"></p>
            <table id="t" style="border-spacing:60px 4px"><tr><th>Artikel<th>Preis<tr><td>Tee<td>3<tr><td>Kaffee<td>12</table>
            """);
        _l.Elements.Add(new() { Name = "Namensfeld", Kind = "web", Selector = "#name" });
        await _l.Ok(S("browser.launch", "headless=true", "url=" + _l.At("seite.html")), S("browser.fill", "element=Namensfeld", "text=Jürgen"), S("browser.select", "element=#art", "option=Kurier"), S("browser.check", "element=#ok"), S("browser.click", "element=#go"),
            S("browser.wait", "state=text", "text=Jürgen|", "timeout=10"), S("browser.get", "element=#out"), S("browser.extract", "element=#t"), S("browser.details"), S("browser.js", "code=() => ({a: [1, 2]})"),
            S("browser.if", "state=visible", "element=#go").With(S("var.set", "name=Da", "value=1")), S("browser.pdf", "file=s.pdf"), S("browser.screenshot", "file=s.png"), S("browser.close"),
            S("pdf.merge", "files=s.pdf\ns.pdf", "target=zwei.pdf"), S("pdf.extract", "file=zwei.pdf", "pages=2", "target=eins.pdf"), S("pdf.text", "file=eins.pdf"), S("pdf.tables", "file=eins.pdf"));
        Assert.Equal(("Jürgen|Kurier|true", "Testseite", "{\"a\":[1,2]}"), (_l["AttributeValue"], _l["WebPageProperty"], J("Result")));
        Assert.Equal("[{\"Artikel\":\"Tee\",\"Preis\":\"3\"},{\"Artikel\":\"Kaffee\",\"Preis\":\"12\"}]", J("DataFromWebPage"));
        Assert.True(_l.Vars.ContainsKey("Da"));
        Assert.Contains("Rechnung", _l["ExtractedPDFText"]);
        Assert.Contains("\"Artikel\":\"Kaffee\",\"Preis\":\"12\"", J("ExtractedPDFTables"));
        Assert.Contains("Seite", await _l.Fails(S("pdf.text", "file=eins.pdf", "pages=9")));
    }

    [Fact, Trait("Needs", "Desktop")]
    public async Task OcrReadsAnImage()
    {
        using (var b = new Bitmap(500, 120))
        {
            using var g = Graphics.FromImage(b); using var f = new Font("Segoe UI", 20);
            g.Clear(Color.White); g.DrawString("Rechnung Nummer 4711", f, Brushes.Black, 20, 30);
            b.Save(_l.At("o.png"));
            var hit = Ocr.Find(await Ocr.Read(b), "Nummer");
            Assert.True(hit is { X: > 100 and < 300 }, hit?.ToString());
        }
        await _l.Ok(S("ocr.text", "source=file", "file=o.png"));
        Assert.Contains("4711", _l["OcrText"]);
    }

    [Fact]
    public void VanishedElementsAreNoError()
    {
        // FlaUI wraps the error Windows reports when a window closes during the search.
        Assert.True(Uia.Gone(new FlaUI.Core.Exceptions.ElementNotAvailableException()));
        Assert.Null(Uia.From(0x7FFFFFF0));
        Assert.Equal(false, WindowRef.From(0x7FFFFFF0).Props["Exists"]);
    }

    [Fact, Trait("Needs", "Desktop"), Trait("Disturbs", "User")]
    public async Task UiAutomationDrivesAWindow()
    {
        var title = "AblaufPilot Testfenster " + Guid.NewGuid().ToString("N")[..6];
        Window? w = null;
        var ready = new TaskCompletionSource();
        var th = new Thread(() =>
        {
            var box = new TextBox(); AutomationProperties.SetAutomationId(box, "eingabe");
            var check = new CheckBox { Content = "Einverstanden" };
            var list = new ComboBox { ItemsSource = new[] { "Rot", "Blau" } }; AutomationProperties.SetAutomationId(list, "farbe");
            var res = new TextBox { IsReadOnly = true }; AutomationProperties.SetAutomationId(res, "ergebnis");
            var go = new Button { Content = "Übernehmen" };
            go.Click += (_, _) => res.Text = $"{box.Text}|{check.IsChecked}|{list.SelectedItem}";
            var p = new StackPanel(); foreach (UIElement x in new UIElement[] { box, check, list, go, res }) p.Children.Add(x);
            w = new Window { Title = title, Width = 320, Height = 240, ShowActivated = false, Content = p };
            w.Loaded += (_, _) => ready.SetResult();
            w.ShowDialog();
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA); th.Start();
        await ready.Task;
        try
        {
            string win = $"Window[name=\"{title}\"]", box = $"{win} >> Edit[id=\"eingabe\"]", go = $"{win} >> Button[name=\"Übernehmen\"]";
            await _l.Ok(S("window.wait", "window=" + title, "timeout=10"), S("ui.setText", "element=" + box, "text=Hallo {Welt}"), S("ui.check", $"element={win} >> CheckBox"), S("ui.select", $"element={win} >> ComboBox[id=\"farbe\"]", "value=Blau"),
                S("ui.press", "element=" + go), S("ui.get", $"element={win} >> Edit[id=\"ergebnis\"]"), S("ui.if", "element=" + go).With(S("var.set", "name=Da", "value=1")), S("window.get", "window=" + title, "focus=false"), S("var.set", "name=Titel", "value=%Window.Title%"));
            Assert.Equal(("Hallo {Welt}|True|Blau", title), (_l["AttributeValue"], _l["Titel"]));
            Assert.True(_l.Vars.ContainsKey("Da"));
            var el = Selector.Parse(go).FindAll().Single();
            Assert.Equal(el, Selector.Parse(Selector.Build(el)).FindAll().Single());
            Assert.Contains("nicht gefunden", await _l.Fails(S("ui.press", $"element={win} >> Button[name=\"Weg\"]", "timeout=0.5")));
            await _l.Ok(S("window.close", "window=" + title), S("window.wait", "window=" + title, "state=closed", "timeout=10"));
        }
        finally { _ = w!.Dispatcher.BeginInvoke(w.Close); }
    }
}
