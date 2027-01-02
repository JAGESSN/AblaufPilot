using System.Net;
using System.Text;
using AblaufPilot.App;
using Microsoft.Playwright;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Second round of bugs around the browser, Fiori, web services and the web recorder. Invisible, with servers of its own on this PC.</summary>
public sealed class BrowserFixTests : IDisposable
{
    readonly Lab _l = new();
    readonly List<HttpListener> _srv = [];
    public BrowserFixTests() => SapWebActions.Patience = 2;
    public void Dispose() { foreach (var s in _srv) s.Close(); _l.Dispose(); }
    string J(string v) => Val.ToJson(_l.Vars[v]);
    /// <summary>A small server. Returns http://localhost:port</summary>
    string Serve(Func<HttpListenerContext, byte[], Task> on)
    {
        for (var i = 0; ; i++)
        {
            var port = 20000 + Random.Shared.Next(20000); var s = new HttpListener(); s.Prefixes.Add($"http://localhost:{port}/");
            try { s.Start(); } catch (HttpListenerException) when (i < 5) { continue; }
            _srv.Add(s);
            _ = Task.Run(async () =>
            {
                try { while (true) { var c = await s.GetContextAsync(); _ = Task.Run(async () => { try { using var m = new MemoryStream(); await c.Request.InputStream.CopyToAsync(m); await on(c, m.ToArray()); c.Response.Close(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { } }); } }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
            });
            return $"http://localhost:{port}";
        }
    }
    static Task Say(HttpListenerContext c, string text, string type = "text/html; charset=utf-8") { c.Response.ContentType = type; return c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes((type.StartsWith("text/html") ? "<!doctype html><meta charset=utf-8>" : "") + text)).AsTask(); }
    /// <summary>Pages by their path.</summary>
    string Site(params (string Path, string Html)[] pages) => Serve((c, _) => Say(c, pages.FirstOrDefault(p => p.Path == c.Request.Url!.AbsolutePath).Html ?? ""));
    string Page(string html, string name = "s.html") { File.WriteAllText(_l.At(name), "<!doctype html><meta charset=utf-8>" + html); return _l.At(name); }
    static Step Open(string url) => S("browser.launch", "headless=true", "url=" + url);
    static Step Js(string code) => S("browser.js", "code=() => " + code);

    static async Task<Recording> Record(string url, Func<IPage, Task> act, Action<Take>? before = null)
    {
        await using var b = await BrowserRef.Launch("edge", url, true, false, default);
        var t = new Take([]); before?.Invoke(t); await Recorder.Listen(b.Page.Context, "record", Recorder.Writer(t, b.Page), Recorder.Asked(t)); await act(b.Page);
        var n = -1; for (var i = 0; i < 20 && t.Done().Steps.Count != n || i < 2; i++) { n = t.Done().Steps.Count; await Task.Delay(300); }
        await Recorder.Quiet(b.Page.Context); await Task.Delay(200); return t.Done();
    }
    static string Steps(Recording r) => string.Join(" / ", r.Steps.Select(s => s.Action + " " + (r.Elements.FirstOrDefault(e => e.Name == s.Params.GetValueOrDefault("element"))?.Selector ?? s.Params.GetValueOrDefault("element")) + string.Concat(s.Params.Where(p => p.Key != "element").Select(p => " " + p.Key + "=" + p.Value))));
    /// <summary>Plays a recording and returns what the page says then.</summary>
    async Task<string> Play(string url, Recording r, string ask) { _l.Elements.Clear(); _l.Elements.AddRange(r.Elements); await _l.Ok([Open(url), .. r.Steps, Js(ask)]); return _l["Result"]; }

    const string Secret = "Hunter2!x";
    [Fact] public async Task What_is_typed_never_names_an_element()
    {
        var u = Page("<input type=password id=pw><input id=t><textarea id=ta></textarea><div contenteditable id=ed></div><div contenteditable><p>alt</p></div><button>OK</button>");
        var r = await Record(u, async p =>
        {
            foreach (var x in new[] { "#pw", "#t", "#ta", "#ed", "p" }) { await p.ClickAsync(x); await p.Keyboard.TypeAsync(Secret); }
            await p.ClickAsync("p"); await p.ClickAsync("button");
        });
        Assert.DoesNotContain(r.Elements, e => (e.Name + e.Selector).Contains("Hunter2"));
        Assert.Equal(4, r.Steps.Count(s => s.Params.GetValueOrDefault("text")?.Contains(Secret) == true)); // the other four fields, without the password
        Assert.Contains(r.Elements, e => e is { Name: "pw", Selector: "#pw" });
    }
    [Theory] [InlineData("this.type = 'text'; this.type = 'text'")] [InlineData("")]
    public async Task A_password_shown_as_text_stays_secret(string focus)
    {
        var u = Page("<label>Kennwort <input type=password id=pw title='' onfocus=\"" + focus + "\"></label><button id=eye onclick=\"pw.type = 'text'\">o</button><button id=ok>OK</button>");
        var r = await Record(u, async p => { await p.ClickAsync("#eye"); await p.ClickAsync("#pw"); await p.Keyboard.TypeAsync(Secret); await p.EvaluateAsync("pw.title = pw.value"); await p.ClickAsync("#ok"); });
        Assert.DoesNotContain("Hunter2", Steps(r) + Val.ToJson(r.Elements.SelectMany(e => new[] { e.Name, e.Selector }).Cast<object?>().ToList())); Assert.Contains("flow.comment", Steps(r));
    }
    [Fact] public async Task Fiori_fields_are_not_named_after_their_content()
    {
        var u = Page("<div data-sap-ui=x><input class=a><input class=b></div>");
        var r = await Record(u, async p => { await p.ClickAsync(".a"); await p.Keyboard.TypeAsync(Secret); await p.ClickAsync(".b"); });
        Assert.DoesNotContain(r.Elements, e => (e.Name + e.Selector).Contains("Hunter2")); Assert.StartsWith("fiori.fill", Steps(r));
    }
    [Fact, Trait("Needs", "Desktop")] public async Task A_program_that_names_a_field_after_its_content_does_not_name_the_element()
    {
        var ready = new TaskCompletionSource<(System.Windows.Window W, nint H)>();
        var th = new Thread(() =>
        {
            var box = new System.Windows.Controls.TextBox { Text = Secret }; System.Windows.Automation.AutomationProperties.SetName(box, Secret);
            var w = new System.Windows.Window { Title = "ap-feld", Width = 200, Height = 100, Left = -5000, WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false, Content = box };
            w.Loaded += (_, _) => ready.SetResult((w, new System.Windows.Interop.WindowInteropHelper(w).Handle)); w.Closed += (_, _) => w.Dispatcher.InvokeShutdown(); w.Show(); System.Windows.Threading.Dispatcher.Run();
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA); th.Start(); var (win, h) = await ready.Task;
        try
        {
            var w = Uia.From(h)!; var e = w.FindFirstDescendant(f => f.ByControlType(FlaUI.Core.Definitions.ControlType.Edit))!;
            Assert.Equal("Edit", Selector.Describe(e)); Assert.DoesNotContain("Hunter2", Selector.Build(e)); Assert.DoesNotContain(Look.Elements(w), x => (x.Name + x.Selector).Contains("Hunter2"));
        }
        finally { _ = win.Dispatcher.BeginInvoke(win.Close); }
    }
    [Fact] public async Task A_click_beside_the_content_is_no_step()
    {
        var u = Page("<button id=b onclick=\"document.title += '!'\">B</button><p>Text</p>");
        var r = await Record(u, async p => { await p.ClickAsync("#b"); await p.Mouse.ClickAsync(700, 600); await p.ClickAsync("body", new() { Position = new() { X = 500, Y = 3 } }); });
        Assert.Equal("browser.click #b", Steps(r)); Assert.Equal("!", await Play(u, r, "document.title"));
        r = await Record(Page("<div data-sap-ui=x>Viel Text</div>"), p => p.Mouse.ClickAsync(700, 600)); Assert.Empty(r.Steps);
    }
    const string Cards = "<x-karte id=h1></x-karte><x-karte id=h2></x-karte><script>customElements.define('x-karte', class extends HTMLElement { constructor() { super(); this.attachShadow({ mode: 'open' }).innerHTML = '<p>x</p><button>OK</button><div id=box><button>Mehr</button><input type=checkbox><select><option>a<option>b</select></div>'; this.shadowRoot.querySelectorAll('button').forEach(b => b.onclick = () => document.title += this.id + b.textContent); } })</script>";
    [Fact] public async Task Buttons_of_equal_components_are_told_apart()
    {
        var u = Page(Cards); var r = await Record(u, async p => { await p.ClickAsync("#h2 >> text=OK"); await p.ClickAsync("#h2 >> text=Mehr"); });
        Assert.Equal("h2OKh2Mehr", await Play(u, r, "document.title"));
    }
    [Fact] public async Task The_same_field_in_an_embedded_page_is_told_apart()
    {
        var inner = "<input name=q><button onclick=\"top.document.title += 'innen' + frameElement.id + document.querySelector('input').value\">OK</button>";
        var u = Site(("/", "<input name=q><button onclick=\"document.title += 'aussen'\">OK</button><iframe id=a src=/i></iframe><iframe id=b src=/i></iframe>"), ("/i", inner));
        var r = await Record(u, async p => { foreach (var f in new[] { p.Frames[2], p.Frames[0] }) { await f.ClickAsync("input"); await p.Keyboard.TypeAsync("abc"); await f.ClickAsync("button"); } });
        Assert.Equal(await Play(u, r, "document.title"), "innen" + "b" + "abcaussen");
    }
    [Fact] public async Task Choices_inside_components_are_recorded()
    {
        var u = Page(Cards); var r = await Record(u, async p => { await p.ClickAsync("#h2 input"); await p.SelectOptionAsync("#h2 select", "b"); await p.SelectOptionAsync("#h2 select", "a"); await p.SelectOptionAsync("#h2 select", "b"); });
        Assert.Equal("browser.check,browser.select,browser.select,browser.select", string.Join(",", r.Steps.Select(s => s.Action)));
        Assert.Equal("true|b", await Play(u, r, "h2.shadowRoot.querySelector('input').checked + '|' + h2.shadowRoot.querySelector('select').value"));
    }
    [Fact] public async Task A_button_keeps_its_name_when_the_text_stands_in_an_inner_element()
    {
        var u = Page("<button onclick='document.title = 1'><i></i><span>Speichern</span></button><button onclick='document.title = 2'><span>Löschen</span></button>");
        var r = await Record(u, p => p.ClickAsync("text=Löschen")); Assert.Equal("browser.click button:has(:text-is(\"Löschen\"))", Steps(r)); Assert.Equal("2", await Play(u, r, "document.title"));
        r = await Record(Page("<div><button onclick='this.parentNode.remove()'><span>Weg</span></button></div>"), p => p.ClickAsync("button")); Assert.Equal("browser.click button:has(:text-is(\"Weg\"))", Steps(r));
    }
    [Fact] public async Task Keys_that_are_commands_are_recorded()
    {
        var u = Page("<input id=i onkeydown=\"if (event.key === 'Escape') this.value += 'esc'; if (event.ctrlKey && event.key === 's') { event.preventDefault(); document.title += 's' + this.value } if (event.key === 'F2') document.title += 'f2'; if (event.ctrlKey && event.key === 'Enter') document.title += 'los'\"><button id=b>B</button>");
        var r = await Record(u, async p => { await p.ClickAsync("#i"); await p.Keyboard.TypeAsync("ab"); foreach (var k in new[] { "Control+a", "End", "Control+c", "Control+s", "F2", "Control+Enter", "Escape" }) await p.Keyboard.PressAsync(k); await p.Keyboard.TypeAsync("c"); await p.ClickAsync("#b"); });
        Assert.Equal("browser.fill #i text=ab / browser.keys #i key=Control+s / browser.keys #i key=F2 / browser.keys #i key=Control+Enter / browser.keys #i key=Escape / browser.fill #i text=abescc / browser.click #b", Steps(r));
        Assert.Equal("sabf2los|abescc", await Play(u, r, "document.title + '|' + i.value"));
        u = Page("<script>addEventListener('keydown', e => { if (e.key === 'Escape') document.title = 'zu' })</script>"); r = await Record(u, p => p.Keyboard.PressAsync("Escape")); Assert.Equal("zu", await Play(u, r, "document.title")); Assert.Equal("Seite", r.Elements.Single().Name);
        r = await Record(u, p => p.Keyboard.PressAsync("F5")); Assert.Equal("browser.goto  action=reload", Steps(r));
    }
    [Fact] public async Task Keys_in_Fiori_fields_are_recorded()
    {
        var u = Page("<div data-sap-ui=x><label for=i>Menge</label><input id=i onkeydown=\"if (event.key === 'F4') document.title = 'Hilfe'\"></div>");
        var r = await Record(u, async p => { await p.ClickAsync("#i"); await p.Keyboard.PressAsync("F4"); }); Assert.Equal("Hilfe", await Play(u, r, "document.title"));
    }
    /// <summary>What the title says after recording must also stand there after playing.</summary>
    async Task Same(string html, Func<IPage, Task> act, string want)
    {
        var u = Page("<title>:</title><script>function log(s) { document.title += ' ' + s }</script>" + html); var was = "";
        var r = await Record(u, async p => { await act(p); await Task.Delay(300); was = await p.TitleAsync(); }); Assert.Equal(": " + want, was);
        try { Assert.Equal(was, await Play(u, r, "document.title")); } catch (Exception e) { throw new Exception(Steps(r), e); }
    }
    const string Two = "<ul><li>Anna <button title=Entfernen onclick=\"log('Anna'); this.parentNode.remove()\">x</button></li><li>Bert <button title=Entfernen onclick=\"log('Bert'); this.parentNode.remove()\">x</button></li></ul>";
    [Fact] public async Task What_was_clicked_is_told_from_what_is_left_after_the_click()
    {
        await Same("<div><button onclick=\"log('SEITE')\">Speichern</button></div><div id=d><button onclick=\"log('DIALOG'); d.remove()\">Speichern</button></div>", p => p.ClickAsync("#d button"), "DIALOG");
        await Same(Two, p => p.ClickAsync("li:nth-child(2) button"), "Bert");
        await Same("<div id=l></div><script>let d = ['A', 'B', 'C']; const draw = () => { l.innerHTML = d.map(x => '<div class=row><span>' + x + '</span> <button>Weg</button></div>').join(''); l.querySelectorAll('button').forEach((b, i) => b.onclick = () => { log(d[i]); d.splice(i, 1); draw() }) }; draw()</script>",
            async p => { for (var i = 0; i < 2; i++) await p.ClickAsync(".row:nth-child(2) button"); }, "B C");
        // A page that reacts when the button goes down.
        await Same(Two.Replace("onclick=", "onmousedown=\"this.title = 'Weg'\" onclick="), p => p.ClickAsync("li:nth-child(2) button"), "Bert");
        // By keyboard.
        await Same(Two, async p => { await p.FocusAsync("li:nth-child(2) button"); await p.Keyboard.PressAsync("Enter"); }, "Bert");
        // A text that stands there twice until one of them goes.
        await Same("<div><a href=# onclick=\"log('eins')\">Mehr</a></div><div id=z><a href=# onclick=\"log('zwei'); z.remove()\">Mehr</a></div>", p => p.ClickAsync("#z a"), "zwei");
    }
    [Fact] public async Task Choices_that_vanish_are_told_from_what_is_left()
    {
        string Rows(string field, string on) => string.Concat(new[] { "a", "b" }.Select(x => $"<p id=p_{x}0000>" + field.Replace("ON", $"{on}=\"log('{x}' + (/box|radio/.test(this.type) ? this.checked : this.value)); this.closest('p').remove()\"") + "</p>"));
        foreach (var on in new[] { "onclick", "onchange" }) await Same(Rows("<input type=checkbox name=c ON>", on), p => p.ClickAsync("p:nth-of-type(2) input"), "btrue");
        await Same(Rows("<input type=radio name=c ON>", "onclick"), p => p.ClickAsync("p:nth-of-type(2) input"), "btrue");
        await Same(Rows("<label><input type=checkbox name=c ON>Fertig</label>", "onchange"), p => p.ClickAsync("p:nth-of-type(2) label"), "btrue");
        await Same(Rows("<select name=c ON><option>x<option>y</select>", "onchange"), p => p.SelectOptionAsync("p:nth-of-type(2) select", "y"), "by");
        await Same(Rows("<input name=c ON>", "onchange") + "<button id=ok>OK</button>", async p => { await p.ClickAsync("p:nth-of-type(2) input"); await p.Keyboard.TypeAsync("z"); await p.Keyboard.PressAsync("Tab"); await p.ClickAsync("#ok"); }, "bz");
        await Same(Rows("<input name=c ON>", "onkeyup"), async p => { await p.ClickAsync("p:nth-of-type(2) input"); await p.Keyboard.PressAsync("F2"); }, "b");
    }
    [Fact] public async Task A_double_click_stays_one_when_the_first_click_changes_the_button()
    {
        await Same("<button onclick=\"this.textContent = 'Zu'\" ondblclick=\"log('doppelt')\">Auf</button><button>Zu</button>", p => p.DblClickAsync("button >> nth=0"), "doppelt");
        // Two quick clicks on different entries are no double click.
        await Same("<ul></ul><script>let d = ['A', 'B', 'C', 'D']; const u = document.querySelector('ul'), draw = () => { u.innerHTML = d.map(x => '<li><button>Weg</button></li>').join(''); u.querySelectorAll('button').forEach((b, i) => b.onclick = () => { log(d[i]); d.splice(i, 1); draw() }) }; draw()</script>",
            async p => { var b = (await p.Locator("li:nth-child(2) button").BoundingBoxAsync())!; await p.Mouse.DblClickAsync(b.X + 5, b.Y + 5); }, "B C");
    }
    [Fact] public async Task What_vanishes_in_components_and_embedded_pages_is_told_apart()
    {
        await Same("<x-l></x-l><script>customElements.define('x-l', class extends HTMLElement { constructor() { super(); this.attachShadow({ mode: 'open' }).innerHTML = '<p>1 <button>Weg</button></p><p>2 <button>Weg</button></p>'; this.shadowRoot.querySelectorAll('button').forEach((b, i) => b.onclick = () => { log(i); b.parentNode.remove() }) } })</script>", p => p.ClickAsync("x-l p:nth-of-type(2) button"), "1");
        string F(int n) => $"<iframe id=f{n} srcdoc=\"<button onclick='parent.log({n}); frameElement.remove()'>OK</button>\"></iframe>";
        await Same(F(1) + F(2), p => p.Frames[2].ClickAsync("button"), "2");
        // A button that stands twice in the embedded page until it is clicked.
        await Same("<iframe srcdoc=\"<p><button onclick='parent.log(1)'>OK</button></p><p><button onclick='parent.log(2); this.remove()'>OK</button></p>\"></iframe>", p => p.Frames[1].ClickAsync("p:nth-of-type(2) button"), "2");
    }
    [Fact] public async Task A_Fiori_button_of_a_closed_dialog_is_told_from_the_one_behind_it() =>
        await Same("<div data-sap-ui=x><button onclick=\"log('SEITE')\">Sichern</button><div id=d><button onclick=\"log('ZWEI'); d.remove()\">Sichern</button></div></div>", p => p.ClickAsync("#d button"), "ZWEI");
    [Fact] public async Task Typed_text_comes_before_the_click_that_uses_it()
    {
        const string send = " onclick=\"log('<' + m.value + '>'); m.value = ''\">Senden</button>";
        // The button leaves the focus where it is.
        foreach (var field in new[] { "<input id=m>", "<textarea id=m></textarea>" })
            await Same(field + "<button onmousedown='event.preventDefault()'" + send, async p => { foreach (var x in new[] { "Hallo", "Hallo", "du" }) { await p.ClickAsync("#m"); await p.Keyboard.TypeAsync(x); await p.ClickAsync("button"); } }, "<Hallo> <Hallo> <du>");
        Assert.EndsWith("browser.fill #m text= / browser.click #b", Steps(await Record(Page("<input id=m type=password><button id=b onmousedown='event.preventDefault()'>B</button>"), async p => { await p.ClickAsync("#m"); await p.Keyboard.TypeAsync("x"); await p.ClickAsync("#b"); })));
        // The field stays as it is and is left later.
        var r = await Record(Page("<input id=m><button id=b onmousedown='event.preventDefault()'>B</button><button id=c>C</button>"), async p => { await p.ClickAsync("#m"); await p.Keyboard.TypeAsync("x"); await p.ClickAsync("#b"); await p.ClickAsync("#c"); }); Assert.Equal("browser.fill #m text=x / browser.click #b / browser.click #c", Steps(r));
        // The page already sends when the button goes down.
        foreach (var keep in new[] { "event.preventDefault()", "" }) await Same("<input id=m><button onmousedown=\"m.dataset.v = m.value; m.value = ''; " + keep + "\" onclick=\"log('<' + (m.dataset.v || m.value) + '>')\">Senden</button>", async p => { await p.ClickAsync("#m"); await p.Keyboard.TypeAsync("Hallo"); await p.ClickAsync("button"); }, "<Hallo>");
        // Editable text, a check box, a choice and a field in an embedded page.
        await Same("<div contenteditable id=m>alt</div><button onmousedown='event.preventDefault()' onclick='log(m.innerText)'>OK</button>", async p => { await p.ClickAsync("#m"); await p.Keyboard.PressAsync("Control+a"); await p.Keyboard.TypeAsync("neu"); await p.ClickAsync("button"); }, "neu");
        await Same("<input id=m><input type=checkbox id=h onmousedown='event.preventDefault()' onchange='log(m.value)'>", async p => { await p.ClickAsync("#m"); await p.Keyboard.TypeAsync("a"); await p.ClickAsync("#h"); }, "a");
        await Same("<iframe srcdoc='<input id=m oninput=parent.v=this.value>'></iframe><button onmousedown='event.preventDefault()' onclick='log(v)'>OK</button>", async p => { await p.Frames[1].ClickAsync("#m"); await p.Keyboard.TypeAsync("innen"); await p.ClickAsync("button"); }, "innen");
    }
    [Fact] public async Task Enter_in_a_text_of_several_lines_is_a_step_when_the_page_reacts_to_it()
    {
        static async Task Write(IPage p, params string[] texts) { await p.ClickAsync("#c"); foreach (var x in texts) { await p.Keyboard.TypeAsync(x); await p.Keyboard.PressAsync("Enter"); } await p.ClickAsync("#x"); }
        const string get = "<script>const get = () => c.matches('div') ? c.innerText : c.value</script>", end = "<button id=x>X</button>" + get, sends = "if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); log('<' + get() + '>'); c.value = c.innerText = '' }";
        foreach (var field in new[] { "<textarea id=c></textarea>", "<div contenteditable id=c style='min-height:20px'></div>" })
        {
            await Same(field + end + "<script>c.onkeydown = e => { " + sends + " }</script>", p => Write(p, "Hallo", "Hallo", "du"), "<Hallo> <Hallo> <du>");
            // It stays in the field.
            await Same(field + end + "<script>c.onkeydown = e => { " + sends.Replace("c.value = c.innerText = ''", "") + " }</script>", p => Write(p, "ab"), "<ab>");
            // Emptied only when the key is let go.
            await Same(field + end + "<script>c.onkeyup = e => { " + sends.Replace("get()", "get().trim()") + " }</script>", p => Write(p, "Hallo"), "<Hallo>");
            // Lines, also those the page adds itself.
            await Same(field + get + "<button id=x onclick=\"log(get().replace(/\\n+/g, '/'))\">X</button>", async p => { await p.ClickAsync("#c"); await p.Keyboard.TypeAsync("a"); await p.Keyboard.PressAsync("Enter"); await p.Keyboard.TypeAsync("b"); await p.ClickAsync("#x"); }, "a/b");
        }
        var r = await Record(Page("<textarea id=c></textarea>" + end + "<script>c.onkeydown = e => { if (e.key === 'Enter') { e.preventDefault(); c.value += '\\n' } }</script>"), p => Write(p, "a")); Assert.Equal("browser.fill #c text=a\n / browser.click #x", Steps(r).Replace("browser.click #c / ", ""));
        await Same("<textarea id=c></textarea><script>c.onkeydown = e => { if (e.key === 'Enter' && e.shiftKey) { e.preventDefault(); log('<' + c.value + '>') } }</script>", async p => { await p.ClickAsync("#c"); await p.Keyboard.TypeAsync("a"); await p.Keyboard.PressAsync("Shift+Enter"); }, "<a>");
        // The same text twice in a field of one line.
        await Same("<input id=c>" + end + "<script>c.onkeydown = e => { " + sends.Replace("c.innerText = ", "") + " }</script>", p => Write(p, "rot", "rot"), "<rot> <rot>");
        // Enter leads to another page.
        var u = Site(("/", "<textarea id=c></textarea><script>c.onkeydown = e => { if (e.key === 'Enter') { e.preventDefault(); location = '/2?' + c.value } }</script>"), ("/2", "<script>document.title = location.search</script>"));
        r = await Record(u, async p => { await p.ClickAsync("#c"); await p.Keyboard.TypeAsync("ab"); await p.Keyboard.PressAsync("Enter"); await p.WaitForURLAsync("**/2?ab"); }); Assert.Equal("browser.fill #c text=ab / browser.keys #c key=Enter", Steps(r).Replace("browser.click #c / ", "")); r.Steps.Add(S("flow.wait", "seconds=1")); Assert.Equal("?ab", await Play(u, r, "document.title"));
    }
    [Fact] public async Task A_suggestion_taken_when_the_button_goes_down_stays_the_text_of_the_field()
    {
        foreach (var keep in new[] { "e.preventDefault(); ", "" })
            await Same("<input id=k autocomplete=off><ul id=s></ul><button onclick='log(k.value)'>OK</button><script>k.oninput = () => { s.innerHTML = '<li>Müller GmbH</li>'; s.firstChild.onmousedown = e => { " + keep + "k.value = 'Müller GmbH'; s.innerHTML = '' } }</script>",
                async p => { await p.ClickAsync("#k"); await p.Keyboard.TypeAsync("Mü"); await p.ClickAsync("li"); await p.ClickAsync("button"); }, "Müller GmbH");
    }
    [Fact] public async Task A_right_click_is_recorded()
    {
        var u = Page("<div id=c oncontextmenu=\"document.title = 'rechts'; return false\">Hier</div>"); var r = await Record(u, p => p.ClickAsync("#c", new() { Button = MouseButton.Right }));
        Assert.Equal("browser.click #c kind=right", Steps(r)); Assert.Equal("rechts", await Play(u, r, "document.title"));
    }
    [Fact] public async Task A_chosen_file_is_recorded_as_an_upload()
    {
        var u = Page("<input type=file id=f multiple hidden><button id=b onclick=\"f.click()\">Datei</button>"); File.WriteAllText(_l.At("100%.txt"), "x"); File.WriteAllText(_l.At("b.txt"), "y");
        var r = await Record(u, async p => { var c = await p.RunAndWaitForFileChooserAsync(() => p.ClickAsync("#b")); await c.SetFilesAsync([_l.At("100%.txt"), _l.At("b.txt")]); });
        Assert.Equal(["flow.comment", "browser.upload"], r.Steps.Select(s => s.Action)); Assert.Contains("100%%.txt", r.Steps[0].Params["text"]);
        Assert.Equal("100%.txt,b.txt", await Play(u, r, "[...f.files].map(x => x.name).join()"));
        File.Delete(_l.At("b.txt")); Assert.Contains("Datei nicht gefunden", await _l.Fails([Open(u), .. r.Steps]));
    }
    [Theory] [InlineData("browser.launch")] [InlineData("browser.attach")]
    public async Task Questions_of_a_page_are_answered_as_chosen(string by)
    {
        var u = Page("<button id=b onclick=\"document.title = confirm('Sicher?') + '|' + prompt('Name?', 'abc')\">B</button>");
        foreach (var (answer, want) in new[] { ("", "false|null"), ("dismiss", "false|null"), ("accept", "true|abc") })
        {
            string[] q = answer.Length > 0 ? ["questions=" + answer] : [];
            if (by == "browser.launch") await _l.Ok(S(by, ["headless=true", "url=" + u, .. q]), S("browser.click", "element=#b"), Js("document.title"));
            else await Running(u, async b => { await b.Browser.CloseAsync(); /* only disconnects */ await _l.Ok(S(by, q), S("browser.click", "element=#b"), Js("document.title")); });
            Assert.Equal(want, _l["Result"]);
        }
    }
    [Fact] public async Task Attaching_leaves_the_answer_to_questions_as_it_is()
    {
        var u = Page("<button id=b onclick=\"document.title = confirm('Sicher?')\">B</button>");
        await Running(u, async b =>
        {
            await b.Browser.CloseAsync();
            foreach (var (q, want) in new[] { ("questions=accept", "true"), ("match=", "true"), ("questions=dismiss", "false"), ("match=", "false") })
            {
                await _l.Ok(S("browser.attach", q), S("browser.click", "element=#b"), Js("document.title")); Assert.Equal(want, _l["Result"]);
            }
        });
        // The recorder says it when it starts in a browser that is already open.
        var r = await Record(u, async p => { p.Dialog += (_, d) => _ = d.DismissAsync(); await p.ClickAsync("#b"); await Task.Delay(300); }, t => t.Add("browser.attach")); Assert.StartsWith("browser.attach  questions=dismiss / browser.click", Steps(r));
    }
    /// <summary>An invisible browser that can be attached to like a visible one.</summary>
    static async Task Running(string url, Func<BrowserRef, Task> run)
    {
        await using var b = await BrowserRef.Launch("edge", url, true, false, default);
        var temp = (string)typeof(BrowserRef).GetField("_tempProfile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(b)!;
        var at = Path.Combine(Home.Data, "browser", "edge", "DevToolsActivePort"); Directory.CreateDirectory(Path.GetDirectoryName(at)!);
        using (var from = new FileStream(Path.Combine(temp, "DevToolsActivePort"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var to = File.Create(at)) from.CopyTo(to);
        try { await run(b); } finally { File.Delete(at); }
    }
    [Fact] public async Task An_answer_given_while_recording_is_kept()
    {
        var u = Page("<button id=b onclick=\"document.title += confirm('Sicher?')\">B</button><button id=c onclick=\"prompt('Name?')\">C</button>"); void Start(Take t) => t.Add("browser.launch", "headless", "true");
        static Func<IPage, Task> Click(params (string At, bool Yes)[] l) => async p => { var yes = false; p.Dialog += (_, d) => _ = yes ? d.AcceptAsync("x") : d.DismissAsync(); foreach (var (at, y) in l) { yes = y; await p.ClickAsync(at); await Task.Delay(300); } };
        Assert.DoesNotContain("questions", Steps(await Record(u, Click(("#b", false)), Start)));
        var r = await Record(u, Click(("#b", true)), Start); Assert.StartsWith("browser.launch  headless=true questions=accept / browser.click", Steps(r)); Assert.Equal(2, r.Steps.Count);
        r = await Record(u, Click(("#b", true), ("#b", false)), Start); Assert.Contains("anders beantwortet", Steps(r));
        r = await Record(u, Click(("#c", true)), Start); Assert.Contains("nicht aufgezeichnet", Steps(r));
    }
    [Fact] public async Task A_new_tab_is_recorded()
    {
        var u = Site(("/", "<title>Start</title><a id=n href=/neu target=_blank rel=noopener>Neu</a><button id=b>B</button>"), ("/neu", "<title>Neu</title><button id=x>X</button>"), ("/eigen", "<button id=y>Y</button>"));
        var r = await Record(u + "/", async p =>
        {
            var q = await p.Context.RunAndWaitForPageAsync(() => p.ClickAsync("#n")); await q.WaitForLoadStateAsync(); await Task.Delay(1000); await q.ClickAsync("#x"); await p.ClickAsync("#b"); await q.ClickAsync("#x");
            var own = await p.Context.NewPageAsync(); await own.GotoAsync(u + "/eigen"); await Task.Delay(1000); await own.ClickAsync("#y");
        });
        var h = u["http://".Length..];
        Assert.Equal($"browser.click #n / browser.attach  match={h}/neu which=new / browser.click #x browser=%Tab2% / browser.click #b / browser.click #x browser=%Tab2% / browser.newTab  url={u}/eigen / browser.click #y browser=%Tab3%", Steps(r));
        Assert.Equal("Tab2", r.Steps[1].Outputs!["Browser"]); Assert.Equal("Tab3", r.Steps[5].Outputs!["NewTab"]);
    }
    const string Orders = "<title>Liste</title><a id=a href=/d?kunde=anna target=_blank rel=opener>Anna</a><a id=b href=/d?kunde=bert target=_blank rel=opener>Bert</a><a id=c href=/d target=_blank rel=opener>C</a>", Order = "<title>Auftrag</title><button id=ok onclick=\"opener.document.title += location.search + '!'\">Freigeben</button><button id=zu onclick=\"opener.document.title += 'zu'; setTimeout(() => close(), 300)\">Zu</button>";
    static async Task<IPage> Opens(IPage p, string link) { var q = await p.Context.RunAndWaitForPageAsync(() => p.ClickAsync(link)); await q.WaitForLoadStateAsync(); await Task.Delay(300); return q; }
    static async Task Closes(IPage p, string button) { try { await p.ClickAsync(button); } catch (PlaywrightException) { /* gone with the click */ } for (var i = 0; i < 50 && !p.IsClosed; i++) await Task.Delay(100); await Task.Delay(300); }
    [Fact] public async Task A_closed_tab_is_closed_when_played_and_the_next_one_is_a_new_one()
    {
        var u = Site(("/", Orders), ("/d", Order));
        var r = await Record(u, async p => { foreach (var x in new[] { "#a", "#b" }) { var q = await Opens(p, x); await q.ClickAsync("#ok"); await Task.Delay(300); await q.CloseAsync(); await Task.Delay(300); } });
        Assert.Equal("click,attach,click,closeTab,click,attach,click,closeTab", string.Join(",", r.Steps.Select(s => s.Action.Split('.')[1]))); Assert.Equal("%Tab2%", r.Steps[3].Params["browser"]);
        Assert.Equal("Liste?kunde=anna!?kunde=bert!", await Play(u, r, "document.title"));
        // Left open, both tabs fit. Even two with the same address are told apart, because the second one is new.
        r = await Record(u, async p => { foreach (var x in new[] { "#a", "#b" }) await (await Opens(p, x)).ClickAsync("#ok"); }); Assert.Equal("Liste?kunde=anna!?kunde=bert!", await Play(u, r, "document.title"));
        r = await Record(u, async p => { foreach (var x in new[] { "#c", "#c" }) await (await Opens(p, x)).ClickAsync("#ok"); }); Assert.DoesNotContain("flow.comment", Steps(r));
        r.Steps.Add(S("browser.closeTab", "browser=%Tab2%")); r.Steps.Add(S("browser.click", "element=#ok", "browser=%Tab3%")); Assert.Equal("Liste!!!", await Play(u, r, "document.title"));
        // One that was only looked at.
        r = await Record(u, async p => { await (await Opens(p, "#a")).CloseAsync(); await (await Opens(p, "#b")).ClickAsync("#ok"); }); Assert.Equal("Liste?kunde=bert!", await Play(u, r, "document.title"));
    }
    [Fact] public async Task A_tab_that_closes_itself_is_not_closed_by_a_step()
    {
        var u = Site(("/", Orders), ("/d", Order));
        var r = await Record(u, async p => { await Closes(await Opens(p, "#a"), "#zu"); await (await Opens(p, "#b")).ClickAsync("#ok"); });
        Assert.DoesNotContain("closeTab", Steps(r)); Assert.Equal("Listezu?kunde=bert!", await Play(u, r, "document.title"));
        // A tab that closes at once with the first click in it.
        u = Site(("/", Orders), ("/d", "<button id=x onclick=\"opener.document.title += 'x'; close()\">X</button>"));
        r = await Record(u, async p => { await Closes(await Opens(p, "#a"), "#x"); }); Assert.Equal("Listex", await Play(u, r, "document.title"));
        // Closing the whole browser at the end is no step.
        r = await Record(u, async p => { await (await Opens(p, "#a")).CloseAsync(); await p.ClickAsync("#b"); await Task.Delay(500); foreach (var x in p.Context.Pages.Reverse().ToList()) await x.CloseAsync(); }); Assert.DoesNotContain("closeTab", Steps(r));
    }
    [Fact] public async Task A_tab_is_the_first_that_fits_or_a_new_one()
    {
        var u = Site(("/", Orders), ("/d", "<title>A</title>"), ("/e", "<title>B</title>")); Step New(string url, string to) => S("browser.newTab", "url=" + u + url).To("NewTab", to);
        await _l.Ok(Open(u), New("/d", "A"), New("/d?2", "B"), S("browser.attach", "match=/d"), Js("location.search")); Assert.Equal("", _l["Result"]);
        await _l.Ok(Open(u), New("/d", "X"), S("browser.closeTab", "browser=%X%"), S("browser.closeTab", "browser=%X%")); // closed already, which is what was wanted
        Assert.Contains("neuer Tab", await _l.Fails(Open(u), New("/d", "A"), S("browser.attach", "match=/d", "which=new")));
        await Running(u + "/d?alt", async b =>
        {
            await _l.Ok(S("browser.attach", "match=/d", "which=new"), Js("window.open('/d?neu') && 1"), S("browser.attach", "match=/d", "which=new"), Js("location.search")); Assert.Equal("?neu", _l["Result"]);
        });
    }
    [Fact] public async Task A_tab_that_opens_late_is_found()
    {
        var u = Site(("/", "<title>Start</title>"), ("/neu", "<title>Neu</title>"));
        await Running(u + "/", async b =>
        {
            async Task Later() { await Task.Delay(2000); await (await b.Page.Context.NewPageAsync()).GotoAsync(u + "/neu"); }
            var late = Later(); await _l.Ok(S("browser.attach", "match=/neu"), Js("document.title")); Assert.Equal("Neu", _l["Result"]); await late;
        });
    }
    [Fact] public async Task A_tab_of_the_browser_of_the_flow_comes_first()
    {
        var u = Site(("/", "<title>Start</title><a id=n href=/neu?ich target=_blank rel=noopener>Neu</a>"), ("/neu", "<title>Neu</title>"), ("/fremd", "<title>Fremd</title>"));
        Step[] flow = [Open(u), S("browser.click", "element=#n"), S("browser.attach", "match=/neu"), Js("location.search")];
        await _l.Ok(flow); Assert.Equal("?ich", _l["Result"]);
        await _l.Ok(Open(u), S("browser.attach"), Js("document.title")); Assert.Equal("Start", _l["Result"]);
        // The question is answered by the browser of the flow, and closing it closes that one.
        await _l.Ok([.. flow, S("browser.attach", "match=/neu", "questions=accept"), Js("confirm('?')"), S("browser.close")]); Assert.Equal("True", _l["Result"]);
        await Running(u + "/neu?fremd", async b =>
        {
            await _l.Ok(flow); Assert.Equal("?ich", _l["Result"]);
            await b.Page.GotoAsync(u + "/fremd"); await _l.Ok(Open(u), S("browser.attach", "match=/fremd"), Js("document.title")); Assert.Equal("Fremd", _l["Result"]);
        });
    }
    [Fact] public async Task A_tab_still_loading_is_waited_for()
    {
        var u = Serve(async (c, _) =>
        {
            if (c.Request.Url!.AbsolutePath != "/neu") { await Say(c, "<title>Start</title>"); return; }
            c.Response.ContentType = "text/html"; c.Response.SendChunked = true; var o = c.Response.OutputStream;
            await o.WriteAsync(System.Text.Encoding.ASCII.GetBytes("<title>Neu</title>" + new string(' ', 4000))); await o.FlushAsync(); await Task.Delay(1500); await o.WriteAsync("<p id=x>da</p>"u8.ToArray()); c.Response.Close();
        });
        await Running(u + "/", async b =>
        {
            var tab = await b.Page.Context.NewPageAsync(); var load = tab.GotoAsync(u + "/neu"); await _l.Ok(S("browser.attach", "match=/neu"), Js("document.getElementById('x')?.innerText ?? ''")); Assert.Equal("da", _l["Result"]); await load;
        });
    }
    [Fact] public async Task Back_works_for_pages_kept_in_memory()
    {
        var u = Site(("/a", "<title>A</title>"), ("/b", "<title>B</title>"));
        await _l.Ok(Open(u + "/a"), S("browser.goto", "url=" + u + "/b"), S("browser.goto", "action=back", "timeout=8"), Js("document.title")); Assert.Equal("A", _l["Result"]);
        u = Serve(async (c, _) => await (c.Request.Url!.AbsolutePath == "/" ? Say(c, "x") : Task.Delay(4000)));
        Assert.Contains("Die Seite war nicht rechtzeitig", await _l.Fails(Open(u), Js("history.pushState(0, '', '/langsam')"), S("browser.goto", "action=reload", "timeout=1")));
    }
    [Theory]
    [InlineData("date", "31.12.2026", "2026-12-31")] [InlineData("date", "2026-02-30", null)] [InlineData("date", "", "")]
    [InlineData("month", "31.12.2026", "2026-12")] [InlineData("month", "2026-11", "2026-11")] [InlineData("month", "Dezember 2026", "2026-12")]
    [InlineData("week", "31.12.2026", "2026-W53")] [InlineData("week", "2026-W07", "2026-W07")]
    [InlineData("time", "25:00", null)] [InlineData("time", "8:05", "08:05")] [InlineData("time", "08:05", "08:05")]
    [InlineData("time", "31.12.2026", null)] [InlineData("time", "31.12.2026 14:30", "14:30")] [InlineData("time", "2:30 PM", "14:30")] [InlineData("date", "14:30", null)] [InlineData("month", "14:30", null)] [InlineData("week", "14:30", null)] [InlineData("datetime-local", "14:30", null)]
    [InlineData("week", "2026-9", "2026-W09")] [InlineData("week", "2026-W9", "2026-W09")] [InlineData("week", "2026W09", "2026-W09")] [InlineData("week", "KW 9 2026", "2026-W09")] [InlineData("week", "KW9/2026", "2026-W09")] [InlineData("week", "9/2026", "2026-W09")] [InlineData("week", "9. KW 2026", "2026-W09")] [InlineData("week", "2025-53", null)] [InlineData("week", "2025-W53", null)]
    [InlineData("time", "%ResultedDate%", "00:00")] [InlineData("date", "%ResultedDate%", "2026-12-31")]
    [InlineData("number", "3,5", "3.5")] [InlineData("number", "1.5", "1.5")] [InlineData("number", "abc", null)]
    [InlineData("range", "70", "70")] [InlineData("range", "abc", null)] [InlineData("range", "500", null)]
    [InlineData("color", "#FF0000", "#ff0000")] [InlineData("color", "rot", null)]
    public async Task Fields_with_one_spelling_take_a_value_or_say_so(string type, string text, string? want)
    {
        var u = Page($"<label for=i>Feld</label><input id=i type={type} step=any>"); var step = S("browser.fill", "element=#i", "text=" + text);
        if (want is null) { var e = await _l.Fails(Open(u), step); Assert.Contains(text, e); Assert.DoesNotContain("Error", e); return; }
        await _l.Ok(S("date.add", "date=2026-12-30", "amount=1"), Open(u), step, Js("i.value")); Assert.Equal(want, _l["Result"]);
        if (type == "date" && text.Length > 0) { await _l.Ok(S("date.add", "date=2026-12-30", "amount=1"), Open(Page("<div data-sap-ui=x><label for=i>Feld</label><input id=i type=date></div>")), S("fiori.fill", "element=Feld", "text=" + text), Js("i.value")); Assert.Equal(want, _l["Result"]); }
    }
    [Theory]
    [InlineData("50.0", "50", "0 100 1")] [InlineData("50,0", "50", "0 100 1")] [InlineData("007", "7", "0 100 1")] [InlineData("0.50", "0.5", "0 1 0.1")] [InlineData("1.0", "1", "0 1 0.1")] [InlineData("-5,0", "-5", "-10 10 1")]
    [InlineData("50.5", null, "0 100 1")] [InlineData("101,0", null, "0 100 1")]
    public async Task A_slider_takes_every_spelling_of_a_number(string text, string? want, string range)
    {
        var r = range.Split(' '); var u = Page($"<input id=i type=range min={r[0]} max={r[1]} step={r[2]}>"); var step = S("browser.fill", "element=#i", "text=" + text);
        if (want is null) { Assert.Contains($"nimmt „{text}“ nicht an", await _l.Fails(Open(u), step)); return; }
        await _l.Ok(Open(u), step, Js("i.value")); Assert.Equal(want, _l["Result"]);
    }
    [Fact] public async Task An_empty_list_has_no_entries()
    {
        foreach (var (html, want) in new[] { ("<ul></ul>", "[]"), ("<ul><li>a</li></ul>", "[\"a\"]"), ("<ul><li>a</li><li>b</li></ul>", "[\"a\",\"b\"]") })
        {
            await _l.Ok(Open(Page(html)), S("browser.extract", "element=ul")); Assert.Equal(want, J("DataFromWebPage").Replace(" ", "").ReplaceLineEndings(""));
        }
    }
    const string Heads = "<table><thead><tr><th rowspan=2>Ort<th colspan=2>Umsatz<tr><th>2025<th>2026</thead><tr><td>Köln<td>1<td>2<tr style='display:none'><td>Weg<td>3<td>4</table>";
    [Fact] public async Task A_table_head_of_two_rows_names_the_columns()
    {
        await _l.Ok(Open(Page(Heads)), S("browser.extract", "element=table")); var t = (Table)_l.Vars["DataFromWebPage"]!;
        Assert.Equal(["Ort", "Umsatz 2025", "Umsatz 2026"], t.Columns); Assert.Equal(2, t.Rows.Count); Assert.Equal("Köln", t.Rows[0][0]);
        await _l.Ok(Open(Page("<table><tr><th colspan=2>Bericht<tr><th>A<th>B<tr><td>1<td>2</table>")), S("browser.extract", "element=table")); Assert.Equal(["A", "B"], ((Table)_l.Vars["DataFromWebPage"]!).Columns);
    }
    [Theory]
    [InlineData("<tr><th>Name<th>Preis<tr><th>Apfel<th>1<tr><th>Birne<th>2", "Name|Preis", "Apfel|1 Birne|2")]
    [InlineData("<tr><th>Ort<th>Wert<tr><th colspan=2>Nord<tr><td>Kiel<td>1", "Ort|Wert", "Nord| Kiel|1")]
    [InlineData("<thead><tr><th>Ort<th>Wert</thead><tbody><tr><th colspan=2>Nord<tr><td>Kiel<td>1", "Ort|Wert", "Nord| Kiel|1")]
    [InlineData("<thead><tr><th>Ort<th>Wert</thead><tbody><tr><th>Kiel<th>1", "Ort|Wert", "Kiel|1")]
    [InlineData("<tr><th rowspan=2>Ort<th colspan=2>Umsatz<tr><th>2025<th>2026<tr><th>Kiel<th>1<th>2", "Ort|Umsatz 2025|Umsatz 2026", "Kiel|1|2")]
    [InlineData("<tr><th colspan=2>Bericht<tr><th>A<th>B<tr><th>1<th>2", "A|B", "1|2")]
    public async Task Rows_of_head_cells_below_the_head_are_data(string rows, string head, string want)
    {
        foreach (var (html, step, name) in new[] { ("<table>", "browser.extract", "DataFromWebPage"), ("<div data-sap-ui=x></div><table>", "fiori.table", "FioriTable") })
        {
            await _l.Ok(Open(Page(html.Replace("<table", "<table id=t") + rows + "</table>")), S(step, "element=#t")); var t = (Table)_l.Vars[name]!;
            Assert.Equal(head, string.Join("|", t.Columns)); Assert.Equal(want, string.Join(" ", t.Rows.Select(r => string.Join("|", r))));
        }
    }
    [Fact] public async Task Hidden_rows_can_be_left_out()
    {
        await _l.Ok(Open(Page(Heads)), S("browser.extract", "element=table", "shown=true")); var t = (Table)_l.Vars["DataFromWebPage"]!;
        Assert.Equal(3, t.Columns.Count); Assert.Equal("Köln", Assert.Single(t.Rows)[0]);
        await _l.Ok(Open(Page("<ul><li>a<li hidden>b<li>c</ul>")), S("browser.extract", "element=ul", "shown=true")); Assert.DoesNotContain("b", J("DataFromWebPage"));
        await _l.Ok(S("browser.launch", "headless=true", "url=" + _l.At("s.html")), S("browser.extract", "element=li", "fields=T=", "shown=true")); Assert.Equal(2, ((Table)_l.Vars["DataFromWebPage"]!).Rows.Count);
    }
    [Fact] public async Task Columns_take_the_same_selectors_as_elements()
    {
        var u = Page("<div class=r><b>Preis</b><i>1</i><a href=x>Mehr</a><a href=y>Kaufen</a></div><div class=r><b>Preis</b><i>2</i><a href=z>Kaufen</a></div>");
        await _l.Ok(Open(u), S("browser.extract", "element=.r", "fields=P=i\nL=a:text-is(\"Kaufen\")@href\nM=a:text-is(\"Mehr\")")); var t = (Table)_l.Vars["DataFromWebPage"]!;
        Assert.Equal(["1|y|Mehr", "2|z|"], t.Rows.Select(r => string.Join("|", r)));    }
    [Theory]
    [InlineData("browser.fill", "#b", "text=x", "kein Textfeld")] [InlineData("browser.fill", "#p", "text=x", "kein Textfeld")] [InlineData("browser.check", "#r", "state=off", "Optionsfeld")]
    [InlineData("browser.keys", "#b", "key=Quatsch", "Taste „Quatsch“")] [InlineData("browser.click", "#b[[", "timeout=2", "Selektor")] [InlineData("browser.select", "#b", "option=x", "keine Auswahlliste")]
    [InlineData("browser.check", "#p", "state=on", "Kontrollkästchen")] [InlineData("browser.upload", "#b", "file=s.html", "Datei")] [InlineData("browser.get", "#p", "what=value", "kein Eingabefeld")] [InlineData("browser.extract", "#p", "fields=P=i[[", "Selektor")]
    public async Task Mistakes_are_explained(string action, string element, string more, string want)
    {
        var e = await _l.Fails(Open(Page("<button id=b>B</button><p id=p>P</p><input type=radio id=r checked>")), S(action, "element=" + element, more));
        Assert.Contains(want, e); Assert.DoesNotContain("Error", e); Assert.DoesNotContain("Async", e);
    }
    [Fact] public async Task Addresses_that_lead_nowhere_are_explained()
    {
        var u = Serve((c, _) => { if (c.Request.Url!.AbsolutePath == "/d") c.Response.AddHeader("Content-Disposition", "attachment; filename=a.txt"); return Say(c, "x", c.Request.Url.AbsolutePath == "/d" ? "application/octet-stream" : "text/html"); });
        Assert.Contains("Aus dem Web herunterladen", await _l.Fails(Open(u), S("browser.goto", "url=" + u + "/d")));
        Assert.Contains("nicht erreichbar", await _l.Fails(Open(u), S("browser.goto", "url=http://127.0.0.1:20001")));
        await _l.Ok(Open(u), S("browser.screenshot", "file=bild")); Assert.Equal(0x89, File.ReadAllBytes(_l.At("bild"))[0]);
    }
    [Fact] public async Task A_missing_entry_of_a_choice_is_named()
    {
        var html = "<label for=s>Land</label><select id=s><option value=1>Deutschland<option value=2>Österreich</select>";
        foreach (var (by, x) in new[] { ("text", "Italien"), ("value", "7"), ("index", "5") }) { var e = await _l.Fails(Open(Page(html)), S("browser.select", "element=#s", "by=" + by, "option=" + x, "timeout=2")); Assert.Contains(x, e); Assert.Contains(by == "value" ? "1, 2" : "Deutschland, Österreich", e); }
        Assert.Contains("Deutschland", await _l.Fails(Open(Page("<div data-sap-ui=x>" + html + "</div>")), S("fiori.select", "element=Land", "option=Italien", "timeout=3")));
    }
    [Fact] public async Task A_file_beside_the_flow_is_opened_as_a_page()
    {
        Page("<title>Da</title>", "1.html");
        await _l.Ok(Open(" 1.html "), Js("document.title")); Assert.Equal("Da", _l["Result"]);
        await _l.Ok(S("browser.launch", "headless=true"), S("browser.goto", "url=1.html"), Js("document.title")); Assert.Equal("Da", _l["Result"]);
        await _l.Ok(S("browser.launch", "headless=true"), S("browser.newTab", "url=  " + _l.At("1.html")), S("browser.js", "browser=%NewTab%", "code=() => document.title")); Assert.Equal("Da", _l["Result"]);
    }
    [Theory] [InlineData("nul", "_nul")] [InlineData("..", "download")] [InlineData("  ", "download")] [InlineData("com1.txt", "_com1.txt")] [InlineData("a. ", "a")] [InlineData("LANG", "")]
    public async Task Any_name_a_server_gives_ends_up_as_a_file(string name, string want)
    {
        if (name == "LANG") { name = new string('x', 300) + ".txt"; want = new string('x', 196) + ".txt"; }
        var u = Serve((c, _) => { c.Response.AddHeader("Content-Disposition", $"attachment; filename=\"{name}\""); return Say(c, "abc", "application/octet-stream"); });
        await _l.Ok(S("http.download", "url=" + u, "file=" + _l.Dir)); Assert.Equal("abc", File.ReadAllText(Path.Combine(_l.Dir, want)));
    }
    [Fact] public async Task A_download_can_get_a_new_name()
    {
        var n = 0; var u = Serve((c, _) => { if (c.Request.Url!.AbsolutePath == "/") return Say(c, "<a id=a href=/d>x</a>"); if (c.Request.Url.AbsolutePath != "/d") return Task.CompletedTask; c.Response.AddHeader("Content-Disposition", "attachment; filename=a.txt"); return Say(c, "v" + ++n, "application/octet-stream"); });
        Step Load(params string[] p) => S("browser.download", ["element=#a", "folder=" + _l.Dir, .. p]);
        await _l.Ok(Open(u), Load(), Load()); Assert.Equal("v2", File.ReadAllText(_l.At("a.txt"))); Assert.False(File.Exists(_l.At("a (2).txt")));
        await _l.Ok(Open(u), Load("exists=rename"), Load("exists=rename")); Assert.Equal(["v2", "v3", "v4"], new[] { "a.txt", "a (2).txt", "a (3).txt" }.Select(x => File.ReadAllText(_l.At(x)))); Assert.EndsWith("a (3).txt", _l["DownloadedFile"]);
    }
    [Fact] public async Task Text_is_found_wherever_it_can_be_seen()
    {
        var u = Site(("/", "<x-a></x-a><iframe src=/i></iframe><iframe src=/h hidden></iframe><script>customElements.define('x-a', class extends HTMLElement { constructor() { super(); this.attachShadow({ mode: 'open' }).innerHTML = '<style>.unsichtbar{}</style><p>Im Baustein</p>'; } })</script>"), ("/i", "Im Rahmen"), ("/h", "Versteckt"));
        await _l.Ok(Open(u), S("browser.wait", "state=text", "text=im rahmen", "timeout=5"), S("browser.wait", "state=text", "text=im baustein", "timeout=2"), S("browser.wait", "state=noText", "text=versteckt", "timeout=2"), S("browser.wait", "state=noText", "text=unsichtbar", "timeout=2"));
        await _l.Fails(Open(u), S("browser.wait", "state=noText", "text=im rahmen", "timeout=2"));
    }
    [Fact] public async Task A_list_goes_out_as_json()
    {
        var got = ""; var u = Serve((c, b) => { got = Encoding.UTF8.GetString(b); return Say(c, "ok", "text/plain"); });
        foreach (var (body, type, want) in new[] { ("%split('x|a', '|')%", "application/json", "[\"x\",\"a\"]"), ("%split('x|a', '|')%", "text/plain", "x\r\na"), ("%split('{|}', '|')%", "application/json", "{\r\n}"), ("[1]", "application/json", "[1]") })
        {
            await _l.Ok(S("http.request", "method=POST", "url=" + u, "body=" + body, "contentType=" + type)); Assert.Equal(want, got);
        }
    }
    [Fact] public async Task Secret_headers_stay_with_their_server()
    {
        string Saw(HttpListenerContext c) => string.Join(",", new[] { "Cookie", "Authorization", "X-Api-Key", "X-Access-Token", "X-Ort" }.Where(n => c.Request.Headers[n] is not null)) + "|" + c.Request.HttpMethod;
        var foreign = ""; var other = Serve((c, _) => { foreign = Saw(c); return Say(c, "fremd", "text/plain"); }); var own = "";
        var u = Serve((c, _) =>
        {
            var p = c.Request.Url!.AbsolutePath; own = Saw(c);
            if (p == "/") return Say(c, "da", "text/plain");
            c.Response.StatusCode = p == "/fremd307" ? 307 : 302; c.Response.RedirectLocation = p switch { "/da" => "/?a=1", "/ring" => "/ring", _ => other + "/x" };
            return Task.CompletedTask;
        });
        const string h = "headers=Cookie: a=b\nX-Api-Key: k\nX-Access-Token: t\nX-Ort: o";
        await _l.Ok(S("http.request", "url=" + u + "/fremd", h, "user=u", "password=p")); Assert.Equal("fremd", _l["WebServiceResponse"]); Assert.Equal("X-Ort|GET", foreign);
        await _l.Ok(S("http.request", "method=POST", "body=x", "url=" + u + "/fremd307", h)); Assert.Equal("X-Ort|POST", foreign);
        await _l.Ok(S("http.request", "method=POST", "body=x", "url=" + u + "/da", h, "user=u", "password=p")); Assert.Equal("da", _l["WebServiceResponse"]); Assert.Equal("Cookie,Authorization,X-Api-Key,X-Access-Token,X-Ort|GET", own);
        await _l.Ok(S("http.request", "url=" + u + "/fremd", "redirect=false")); Assert.Equal("302", _l["StatusCode"]);
        await _l.Ok(S("http.request", "url=" + u + "/ring")); Assert.Equal("302", _l["StatusCode"]);
    }
    [Fact] public async Task Calls_name_the_program_and_nothing_else()
    {
        var got = ""; var u = Serve((c, _) => { got = c.Request.UserAgent ?? ""; return Say(c, "ok", "text/plain"); });
        await _l.Ok(S("http.request", "url=" + u)); Assert.Equal("AblaufPilot", got);
        await _l.Ok(S("http.download", "url=" + u, "to=text", "headers=User-Agent: Eigener/1")); Assert.Equal("Eigener/1", got);
    }
    [Fact] public async Task Web_service_mistakes_are_explained()
    {
        string? got = null;
        var u = Serve(async (c, _) => { got = Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(c.Request.Headers["X-Ort"] ?? "")); if (c.Request.Url!.AbsolutePath == "/ab") { c.Response.ContentLength64 = 100; await c.Response.OutputStream.WriteAsync(new byte[10]); await c.Response.OutputStream.FlushAsync(); c.Response.Abort(); } else await Say(c, "ok", "text/plain"); });
        Assert.Contains("nicht zu Ende", await _l.Fails(S("http.request", "url=" + u + "/ab")));
        await _l.Ok(S("http.request", "url=" + u["http://".Length..], "headers=X-Ort: Köln")); Assert.Equal("ok", _l["WebServiceResponse"]); Assert.Equal("Köln", got);
        // A server that only speaks http, as far as https is concerned.
        var t = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); t.Start(); _ = t.AcceptSocketAsync();
        try { Assert.Contains("http://", await _l.Fails(S("http.request", "url=https://127.0.0.1:" + ((IPEndPoint)t.LocalEndpoint).Port, "timeout=2"))); } finally { t.Stop(); }
    }
    [Fact] public async Task A_Fiori_list_that_does_not_load_on_is_reported()
    {
        const string more = "<div data-sap-ui=x><div class=sapMList id=l><ul id=u><li class=sapMLIB>A</li></ul><div class=sapMGrowingList><div class=sapMGrowingListTrigger onclick=\"weiter(this)\">Weitere</div></div></div></div>";
        Assert.Contains("nur 1", await _l.Fails(Open(Page(more + "<script>weiter = () => {}</script>")), S("fiori.table", "timeout=3")));
        // While it loads, the list shows no button, and the answer takes longer than a request normally counts.
        var was = SapWebActions.Live; SapWebActions.Live = 500;
        try
        {
            var u = Serve(async (c, _) => { if (c.Request.Url!.AbsolutePath == "/mehr") { await Task.Delay(5000); await Say(c, "B", "text/plain"); } else await Say(c, more + "<script>weiter = async b => { b.hidden = true; const t = await (await fetch('/mehr')).text(); u.insertAdjacentHTML('beforeend', '<li class=sapMLIB>' + t + '</li>'); }</script>"); });
            await _l.Ok(Open(u), S("fiori.table", "timeout=20")); Assert.Equal(2, ((Table)_l.Vars["FioriTable"]!).Rows.Count);
        }
        finally { SapWebActions.Live = was; }
    }
    [Fact] public async Task A_new_Fiori_message_goes_before_a_fixed_note()
    {
        var u = Page("<div data-sap-ui=x><div class=sapMMsgStrip><span class=sapMMsgStripMessage>Testsystem</span></div><button onclick=\"setTimeout(() => t.hidden = false, 900)\">Sichern</button><button onclick=\"m.push({ getType: () => 'Error', getMessage: () => 'Periode gesperrt' })\">Buchen</button><div id=t class=sapMMessageToast hidden>Beleg 4711 gesichert</div></div><script>m = []; sap = { ui: { require: n => n.endsWith('Messaging') ? { getMessageModel: () => ({ getData: () => m }) } : undefined } }</script>");
        await _l.Ok(Open(u), S("fiori.press", "element=Sichern"), S("fiori.message")); Assert.Equal("Beleg 4711 gesichert|S", _l["MessageText"] + "|" + _l["MessageType"]);
        await _l.Ok(Open(u), S("fiori.press", "element=Buchen"), S("fiori.message")); Assert.Equal("Periode gesperrt|E", _l["MessageText"] + "|" + _l["MessageType"]);
        foreach (var t in new[] { "10", "1" }) { await _l.Ok(Open(u), S("fiori.message", "timeout=" + t)); Assert.Equal("Testsystem|I", _l["MessageText"] + "|" + _l["MessageType"]); }
    }
    [Fact] public async Task A_choice_is_not_made_in_another_list_of_the_page()
    {
        var u = Page("<div data-sap-ui=x><ul role=listbox><li role=option onclick=\"document.title = 'falsch'\">Deutschland</ul><label for=c>Land</label><div class=sapMInputBase><input id=c role=combobox><div class=sapMInputBaseIconContainer><span role=button onclick='pop.hidden = false'>v</span></div></div><div id=pop class=sapMPopover hidden><ul role=listbox><li role=option onclick=\"c.value = 'Deutschland'; pop.hidden = true\">Deutschland</ul></div></div>");
        await _l.Ok(Open(u), S("fiori.select", "element=Land", "option=Deutschland"), Js("document.title + '|' + c.value")); Assert.Equal("|Deutschland", _l["Result"]);
        Assert.Contains("gibt es nicht", await _l.Fails(Open(u), S("fiori.select", "element=Land", "option=Italien", "timeout=2")));
    }
    [Fact] public async Task A_tile_with_a_hyphen_is_opened()
    {
        static string Tile(string t) => "<div class=sapMGT onclick='document.title += this.innerText'><span class=sapMGTHdrTxt>" + t + "</span></div>";
        var u = Page("<div data-sap-ui=x id=d>" + Tile("E-Mail") + Tile("Bestellungen verwalten") + "</div><script>sap = { ushell: {} }; setTimeout(() => d.insertAdjacentHTML('beforeend', " + Val.ToJson(Tile("Bestellungen")) + "), 1500)</script>");
        async Task<string> App(string a) { await _l.Ok(Open(u), S("fiori.app", "app=" + a), Js("document.title + location.hash")); return _l["Result"]; }
        Assert.Equal("E-Mail", await App("E-Mail")); Assert.Equal("#PurchaseOrder-manage", await App("PurchaseOrder-manage")); Assert.Equal("#E-Mail", await App("#E-Mail"));
        Assert.Equal("Bestellungen", await App("Bestellungen"));
        u = Page("<div data-sap-ui=x>" + Tile("Bestellungen verwalten") + "</div>"); Assert.Equal("Bestellungen verwalten", await App("Bestellungen"));
    }
    [Fact] public async Task A_name_with_a_hyphen_is_looked_for_among_the_tiles_first()
    {
        static string Tile(string t) => "<div class=sapMGT onclick='document.title += this.innerText'><span class=sapMGTHdrTxt>" + t + "</span></div>";
        async Task<string> App(string u, string a) { await _l.Ok(Open(u), S("fiori.app", "app=" + a), Js("document.title + location.hash")); return _l["Result"]; }
        string Pad(string now, string ushell = "{}", string late = "") => Page("<div data-sap-ui=x id=d>" + now + "</div><script>sap = { ushell: " + ushell + " }; setTimeout(() => d.insertAdjacentHTML('beforeend', " + Val.ToJson(late) + "), 2000)</script>");
        Assert.Equal("S-Bahn Tickets", await App(Pad(Tile("S-Bahn Tickets")), "S-Bahn"));
        Assert.Equal("E-Mail", await App(Pad(Tile("E-Mail Archiv"), late: Tile("E-Mail")), "E-Mail"));
        // The launchpad knows its targets: nothing to wait for.
        foreach (var service in new[] { "isNavigationSupported: async t => t.map(x => ({ supported: x.target.semanticObject + x.target.action === 'PurchaseOrdermanage' }))", "isIntentSupported: async t => ({ [t[0]]: { supported: t[0] === '#PurchaseOrder-manage' } })" })
        {
            var u = Pad(Tile("PurchaseOrder-manage alt") + Tile("S-Bahn Tickets"), "{ Container: { getServiceAsync: async n => { if (n !== 'CrossApplicationNavigation') throw 1; return { " + service + " } } } }");
            Assert.Equal("#PurchaseOrder-manage?A=1", await App(u, "PurchaseOrder-manage?A=1")); Assert.Equal("#PurchaseOrder-manage", await App(u, "PurchaseOrder-manage")); Assert.Equal("S-Bahn Tickets", await App(u, "S-Bahn"));
        }
    }
    [Theory, InlineData(true), InlineData(false)]
    public async Task A_list_that_is_already_open_is_opened_anew(bool tells)
    {
        var u = Page("<div data-sap-ui=x><label class=sapMLabel for=i>Ort</label><div class='sapMInputBase sapMComboBoxBase'><input id=i role=combobox><div class=sapMInputBaseIconContainer><span role=button id=a>v</span></div></div><div class=sapMPopover id=p style='display:none'><ul role=listbox></ul></div></div>"
            + "<script>const show = (on, q) => { p.style.display = on ? '' : 'none'; " + (tells ? "i.setAttribute('aria-expanded', on); " : "") + "p.firstChild.innerHTML = ['Köln', 'Kiel', 'Bonn'].filter(x => x.startsWith(q)).map(x => '<li role=option>' + x + '</li>').join('') }; i.oninput = () => show(true, i.value); a.onclick = () => show(p.style.display === 'none', ''); p.onclick = e => { i.value = e.target.innerText; show(false, '') }</script>");
        await _l.Ok(Open(u), S("fiori.fill", "element=Ort", "text=K"), S("fiori.select", "element=Ort", "option=Bonn", "timeout=5"), Js("i.value")); Assert.Equal("Bonn", _l["Result"]);
        await _l.Ok(Open(u), S("fiori.fill", "element=Ort", "text=K"), S("fiori.select", "element=Ort", "option=Kiel", "timeout=5"), Js("i.value")); Assert.Equal("Kiel", _l["Result"]);
        await _l.Ok(Open(u), S("fiori.select", "element=Ort", "option=Kiel"), S("fiori.select", "element=Ort", "option=Bonn"), Js("i.value")); Assert.Equal("Bonn", _l["Result"]);
    }
    [Fact] public async Task Selecting_a_row_never_takes_the_mark_out()
    {
        const string box = "<td><input type=checkbox", aria = "<td><div role=checkbox style='width:9px;height:9px' onclick=\"this.setAttribute('aria-checked', this.getAttribute('aria-checked') !== 'true')\"";
        var u = Page($"<div data-sap-ui=x><table><tr><th>M<th>Name<tr>{box} checked><td>Anna<tr>{box}><td>Bert<tr>{aria} aria-checked=true></div><td>Cleo<tr>{aria} aria-checked=false></div><td>Dora</table></div>");
        await _l.Ok([Open(u), .. new[] { "Anna", "Bert", "Cleo", "Dora" }.Select(n => S("fiori.row", "value=" + n, "action=mark")), Js("[...document.querySelectorAll('input, [role=checkbox]')].map(x => x.checked ?? x.getAttribute('aria-checked')).join()")]);
        Assert.Equal("true,true,true,true", _l["Result"]);
    }
    [Fact] public async Task Merged_cells_do_not_shift_the_columns_of_a_Fiori_table()
    {
        var u = Page("<div data-sap-ui=x><table><thead><tr><th rowspan=2>Ort<th colspan=2>Person<tr><th>Name<th>Betrag</thead><tr><td rowspan=2>Köln<td>A<td>1<tr><td>B<td>2</table></div>");
        await _l.Ok(Open(u), S("fiori.table"), S("fiori.row", "value=B", "column=Person Name")); var t = (Table)_l.Vars["FioriTable"]!;
        Assert.Equal(["Ort", "Person Name", "Person Betrag"], t.Columns); Assert.Equal(["Köln|A|1", "Köln|B|2"], t.Rows.Select(r => string.Join("|", r)));
    }
    [Fact] public async Task An_empty_Fiori_list_has_no_rows()
    {
        foreach (var html in new[] { "<div class=sapMList><ul><li class='sapMLIB sapMListNoData' id=l-nodata>Keine Daten</ul></div>", "<div class=sapMList><table class=sapMListTbl><thead><tr><th class=sapMListTblCell>Material</thead><tr class=sapMLIB id=l-nodata><td class=sapMListTblCell>Keine Daten</table></div>" })
        {
            await _l.Ok(Open(Page("<div data-sap-ui=x>" + html + "</div>")), S("fiori.table")); Assert.Empty(((Table)_l.Vars["FioriTable"]!).Rows);
        }
    }
    [Fact] public async Task A_button_with_a_longer_name_is_only_a_last_resort()
    {
        var u = Page("<div data-sap-ui=x id=d><button onclick=\"document.title = 'falsch'\">Senden an alle</button><button onclick=\"document.title = 'kurz'\">Löschen und alle Positionen entfernen</button></div><script>setTimeout(() => d.insertAdjacentHTML('beforeend', '<button onclick=\"document.title = 1\">Senden</button>'), 1200)</script>");
        await _l.Ok(Open(u), S("fiori.press", "element=Senden"), Js("document.title")); Assert.Equal("1", _l["Result"]);
        await _l.Ok(Open(u), S("fiori.press", "element=Löschen"), Js("document.title")); Assert.Equal("kurz", _l["Result"]); Assert.Contains(_l.Events, e => e.Text?.Contains("Löschen und alle Positionen entfernen") == true);
        await _l.Ok(Open(u), S("fiori.press", "element=Löschen", "timeout=1")); // the time may be up before
        await using var b = await BrowserRef.Launch("edge", u, true, false, default); Assert.Equal(0, await b.Page.EvaluateAsync<int>("(" + SapWebActions.Fits + ")('Löschen', 'press')")); // the recorder has to keep the element
    }
}
