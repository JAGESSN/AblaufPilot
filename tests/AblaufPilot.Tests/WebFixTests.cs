using System.Net;
using System.Text;
using AblaufPilot.App;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Bugs around web services, invisible browsers and the web recorder. Only talks to servers of its own on this PC.</summary>
public sealed class WebFixTests : IDisposable
{
    readonly Lab _l = new();
    readonly List<HttpListener> _srv = [];
    public void Dispose() { foreach (var s in _srv) s.Close(); _l.Dispose(); }
    string J(string v) => Val.ToJson(_l.Vars[v]);
    /// <summary>A small server; the handler gets the body as bytes and answers. Returns http://localhost:port</summary>
    string Serve(Func<HttpListenerContext, byte[], Task> on)
    {
        for (var i = 0; ; i++)
        {
            var port = 20000 + Random.Shared.Next(20000); var s = new HttpListener(); s.Prefixes.Add($"http://localhost:{port}/");
            try { s.Start(); } catch (HttpListenerException) when (i < 5) { continue; }
            _srv.Add(s);
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var c = await s.GetContextAsync();
                        _ = Task.Run(async () => { try { using var m = new MemoryStream(); await c.Request.InputStream.CopyToAsync(m); await on(c, m.ToArray()); c.Response.Close(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { } });
                    }
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
            });
            return $"http://localhost:{port}";
        }
    }
    static Task Say(HttpListenerContext c, string text, string type = "text/html; charset=utf-8", Encoding? enc = null) { c.Response.ContentType = type; return c.Response.OutputStream.WriteAsync((enc ?? Encoding.UTF8).GetBytes(text)).AsTask(); }
    string Page(string html, string name = "s.html") { File.WriteAllText(_l.At(name), "<!doctype html><meta charset=utf-8>" + html); return _l.At(name); }
    static Step Open(string url) => S("browser.launch", "headless=true", "url=" + url);

    [Fact] public async Task An_address_may_contain_another_one()
    {
        Assert.Equal("https://example.de/login?ziel=https://x.de", BrowserRef.Url("example.de/login?ziel=https://x.de"));
        Assert.DoesNotContain("keine gültige", await _l.Fails(S("http.request", "url=127.0.0.1:1/?ziel=http://x.de", "timeout=3")));
    }
    [Fact] public async Task The_body_is_sent_in_the_named_charset()
    {
        byte[] got = []; string? type = ""; var u = Serve((c, b) => { got = b; type = c.Request.ContentType; return Say(c, "ok"); });
        await _l.Ok(S("http.request", "url=" + u, "method=POST", "body=ort=Köln", "contentType=application/x-www-form-urlencoded; charset=ISO-8859-1"));
        Assert.Equal(Encoding.Latin1.GetBytes("ort=Köln"), got);
        await _l.Ok(S("http.request", "url=" + u, "method=POST", "body=ort=Köln", "contentType=text/plain; Charset=utf-8")); Assert.Equal("text/plain; Charset=utf-8", type); Assert.Equal("ort=Köln"u8.ToArray(), got);
    }
    [Fact] public async Task Sign_in_survives_a_redirect_on_the_same_server()
    {
        var seen = new List<string>();
        var u = Serve((c, b) =>
        {
            lock (seen) seen.Add(c.Request.HttpMethod + " " + c.Request.RawUrl + " " + c.Request.Headers["Authorization"]);
            if (c.Request.RawUrl == "/api") { c.Response.StatusCode = 307; c.Response.RedirectLocation = "/api/"; return Task.CompletedTask; }
            if (c.Request.Headers["Authorization"] is null) { c.Response.StatusCode = 401; return Task.CompletedTask; }
            return Say(c, "drin " + Encoding.UTF8.GetString(b));
        });
        await _l.Ok(S("http.request", "url=" + u + "/api", "method=POST", "body=x", "user=a", "password=b")); Assert.True("drin x" == _l["WebServiceResponse"], string.Join(" | ", seen));
        await _l.Ok(S("http.request", "url=" + u + "/api", "headers=Authorization: Bearer t")); Assert.True("drin " == _l["WebServiceResponse"], string.Join(" | ", seen));
    }
    [Fact] public async Task Sign_in_is_not_passed_on_to_another_server()
    {
        string? auth = "?"; var other = Serve((c, _) => { auth = c.Request.Headers["Authorization"]; c.Response.StatusCode = 401; return Task.CompletedTask; });
        var u = Serve((c, _) => { c.Response.Redirect(other + "/x"); return Task.CompletedTask; });
        await _l.Ok(S("http.request", "url=" + u, "user=a", "password=b")); Assert.Null(auth); Assert.Equal("401", _l["StatusCode"]);
    }
    [Fact] public async Task Umlauts_are_read_without_a_named_charset()
    {
        var u = Serve((c, _) => c.Request.RawUrl == "/csv" ? Say(c, "Name\nMüller", "text/csv", Encoding.Latin1) : Say(c, "<?xml version=\"1.0\" encoding=\"iso-8859-1\"?><a>Müller</a>", "application/xml", Encoding.Latin1));
        await _l.Ok(S("http.download", "url=" + u + "/csv", "to=text")); Assert.Equal("Name\nMüller", _l["Downloaded"]);
        await _l.Ok(S("http.request", "url=" + u + "/xml")); Assert.Contains("Müller", _l["WebServiceResponse"]);
        u = Serve((c, _) => Say(c, "<meta charset=windows-1250><p>Ł", "text/html", Encoding.GetEncoding(1250))); await _l.Ok(S("http.request", "url=" + u)); Assert.EndsWith("Ł", _l["WebServiceResponse"]);
    }
    [Fact] public async Task Soap_wraps_what_is_no_envelope()
    {
        var got = ""; var u = Serve((c, b) => { got = Encoding.UTF8.GetString(b); return Say(c, "<ok/>", "text/xml"); });
        await _l.Ok(S("http.soap", "url=" + u, "body=<GetEnvelope xmlns=\"urn:x\"/>")); Assert.StartsWith("<soap:Envelope", got);
        await _l.Ok(S("http.soap", "url=" + u, "body=<?xml version=\"1.0\"?>\n<Get xmlns=\"urn:x\"/>")); System.Xml.Linq.XDocument.Parse(got);
        var own = "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\"><s:Body/></s:Envelope>"; await _l.Ok(S("http.soap", "url=" + u, "body=" + own)); Assert.Equal(own, got);
    }
    [Theory] [InlineData("attachment; filename=\"Übersicht.pdf\"", "Übersicht.pdf")] [InlineData("attachment; filename=Meine Datei.pdf", "Meine Datei.pdf")] [InlineData("attachment; filename=\"a.pdf\"; filename*=UTF-8''%C3%9C.pdf", "Ü.pdf")] [InlineData("inline", "bericht")]
    public async Task Downloads_get_the_name_the_server_says(string head, string want)
    {
        using var tcp = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); tcp.Start();
        _ = Task.Run(async () => { using var c = await tcp.AcceptTcpClientAsync(); var n = c.GetStream(); _ = await n.ReadAsync(new byte[4096]); await n.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 1\r\nContent-Disposition: " + head + "\r\n\r\nx")); await n.FlushAsync(); await Task.Delay(500); });
        Directory.CreateDirectory(_l.At("ziel"));
        await _l.Ok(S("http.download", $"url=http://127.0.0.1:{((IPEndPoint)tcp.LocalEndpoint).Port}/bericht", "file=" + _l.At("ziel")));
        Assert.Equal(want, Path.GetFileName(Directory.GetFiles(_l.At("ziel")).Single()));
    }

    [Theory] [InlineData("ajax")] [InlineData("seite")] [InlineData("leer")]
    public async Task Slow_next_pages_are_not_read_twice(string kind)
    {
        var u = Serve(async (c, _) =>
        {
            var n = int.Parse(c.Request.QueryString["n"] ?? "1"); if (n > 1) await Task.Delay(1300);
            await Say(c, c.Request.Url!.AbsolutePath == "/daten" ? $"<tr><td>{n}</td></tr>" : $"<!doctype html><table id=t><tbody><tr><td>{n}</td></tr></tbody></table>" + (n >= 3 ? "" : kind == "seite" ? $"<a id=w href='/?n={n + 1}'>Weiter</a>" :
                "<button id=w onclick=\"n++; if (n == 3) this.remove(); " + (kind == "leer" ? "document.querySelector('tbody').innerHTML = ''; " : "") + "fetch('/daten?n=' + n).then(r => r.text()).then(t => document.querySelector('tbody').innerHTML = t)\">Weiter</button><script>var n = 1</script>"));
        });
        await _l.Ok(Open(u), S("browser.extract", "element=#t", "next=#w")); Assert.Equal("[{\"Column1\":1},{\"Column1\":2},{\"Column1\":3}]", J("DataFromWebPage").Replace("\"1\"", "1").Replace("\"2\"", "2").Replace("\"3\"", "3"));
    }
    [Fact] public async Task A_next_button_that_does_nothing_ends_the_reading()
    {
        await _l.Ok(Open(Page("<ul><li>a<li>b</ul><button id=w>Weiter</button>")), S("browser.extract", "element=css=li", "next=#w", "timeout=2")); Assert.Equal("[\"a\",\"b\"]", J("DataFromWebPage"));
    }
    [Fact] public async Task Merged_cells_do_not_shift_the_columns()
    {
        await _l.Ok(Open(Page("<table id=t><tr><th>Ort<th>Name<th>Betrag<tr><td rowspan=2>Köln<td>A<td>1<tr><td>B<td>2<tr><td colspan=2>Summe<td>3</table>")), S("browser.extract", "element=#t"));
        Assert.Equal("[{\"Ort\":\"Köln\",\"Name\":\"A\",\"Betrag\":\"1\"},{\"Ort\":\"Köln\",\"Name\":\"B\",\"Betrag\":\"2\"},{\"Ort\":\"Summe\",\"Name\":\"Summe\",\"Betrag\":\"3\"}]", J("DataFromWebPage"));
    }
    [Fact] public async Task Typing_breaks_each_line_once()
    {
        File.WriteAllText(_l.At("t.txt"), "a\r\nb");
        await _l.Ok(Open(Page("<textarea id=t></textarea>")), S("file.read", "file=t.txt"), S("browser.fill", "element=#t", "text=%FileContents%", "mode=type"), S("browser.get", "element=#t", "what=value")); Assert.Equal("a\nb", _l["AttributeValue"]);
    }
    [Fact] public async Task A_download_may_open_a_new_tab()
    {
        var u = Serve((c, _) => { if (c.Request.Url!.AbsolutePath != "/d") return Say(c, "<a id=d target=_blank href=/d>Laden</a>"); c.Response.AddHeader("Content-Disposition", "attachment; filename=a.txt"); return Say(c, "inhalt", "application/octet-stream"); });
        await _l.Ok(Open(u), S("browser.download", "element=#d", "folder=" + _l.Dir, "timeout=6")); Assert.Equal("inhalt", File.ReadAllText(_l.At("a.txt")));
    }
    [Fact] public async Task Large_files_can_be_uploaded()
    {
        using (var f = File.Create(_l.At("gross.bin"))) f.SetLength(60L << 20);
        await _l.Ok(Open(Page("<input type=file id=f>")), S("browser.upload", "element=#f", "file=gross.bin"), S("browser.js", "code=() => document.querySelector('#f').files[0].name + document.querySelector('#f').files[0].size")); Assert.Equal("gross.bin62914560", _l["Result"]);
    }
    [Fact] public async Task Check_boxes_hidden_behind_their_label_can_be_set()
    {
        await _l.Ok(Open(Page("<style>input{display:none}</style><input type=checkbox id=a><label for=a>A</label><input type=radio id=wahl><label for=wahl>R</label>")), S("browser.check", "element=#a", "timeout=3"), S("browser.check", "element=#a", "timeout=3"), S("browser.radio", "element=#wahl", "timeout=3"), S("browser.js", "code=() => a.checked + ' ' + wahl.checked")); Assert.Equal("true true", _l["Result"]);
        await _l.Ok(Open(_l.At("s.html")), S("browser.check", "element=#a", "timeout=3"), S("browser.check", "element=#a", "state=off", "timeout=3"), S("browser.js", "code=() => a.checked")); Assert.Equal("False", _l["Result"]);
    }
    [Theory] [InlineData("browser.check", "checkbox")] [InlineData("browser.radio", "radio")]
    public async Task A_box_that_vanishes_when_ticked_is_ticked_once(string action, string type)
    {
        foreach (var on in new[] { "onclick", "onchange" })
        {
            await _l.Ok(Open(Page(string.Concat("abc".Select(x => $"<p><input type={type} {on}=\"document.title += '{x}' + this.checked; this.parentNode.remove()\"></p>")))), S(action, "element=p:nth-of-type(2) > input", "timeout=5"), S("browser.js", "code=() => document.title")); Assert.Equal("btrue", _l["Result"]);
        }
    }
    [Fact] public async Task Waiting_survives_a_page_that_keeps_reloading()
    {
        var n = 0; var u = Serve((c, _) => Say(c, ++n < 60 ? "<body>warte<script>setTimeout(() => location.href = '/?' + Math.random(), 5)</script>" : "<b id=da>fertig</b>"));
        for (var i = 0; i < 3; i++) { n = 0; await _l.Ok(Open(u), S("browser.wait", "element=#da", "timeout=20"), S("browser.get", "element=#da")); Assert.Equal("fertig", _l["AttributeValue"]); }
    }

    static List<string> Seen(Take t) { var r = t.Done(); return r.Steps.Select(s => s.Action + " " + r.Elements.FirstOrDefault(e => e.Name == s.Params.GetValueOrDefault("element"))?.Selector + " " + (s.Params.GetValueOrDefault("text") ?? s.Params.GetValueOrDefault("option") ?? s.Params.GetValueOrDefault("kind"))).ToList(); }
    static async Task<List<string>> Settled(Take t) { var n = -1; for (var i = 0; i < 20 && t.Done().Steps.Count != n || i < 3; i++) { n = t.Done().Steps.Count; await Task.Delay(300); } return Seen(t); }
    async Task<List<string>> Record(string url, Func<Microsoft.Playwright.IPage, Task> act)
    {
        await using var b = await BrowserRef.Launch("edge", url, true, false, default);
        var t = new Take([]); await Recorder.Listen(b.Page.Context, "record", Recorder.Writer(t)); await act(b.Page); return await Settled(t);
    }
    [Fact] public async Task A_button_that_vanishes_with_the_click_keeps_its_name() =>
        Assert.Equal(["browser.click button:text-is(\"Akzeptieren\") "], await Record(Page("<div><button onclick='this.parentNode.remove()'>Akzeptieren</button></div>"), p => p.ClickAsync("button")));
    [Fact] public async Task A_link_to_the_next_page_keeps_its_name()
    {
        var u = Serve((c, _) => Say(c, c.Request.Url!.AbsolutePath == "/2" ? "<p>zwei</p>" : "<p><a id=weiter href=/2>Weiter</a></p>"));
        for (var i = 0; i < 5; i++) Assert.Equal(["browser.click #weiter "], await Record(u, p => p.ClickAsync("a")));
    }
    [Fact] public async Task Fields_with_an_input_mask_are_recorded() =>
        Assert.Equal(["browser.fill #i 12 34", "browser.click #b "], await Record(Page("<input id=i oninput=\"this.value = this.value.replace(/\\D/g, '').replace(/(..)(?=.)/g, '$1 ')\"><button id=b>x</button>"), async p => { await p.ClickAsync("#i"); await p.Keyboard.TypeAsync("1234"); await p.ClickAsync("#b"); }));
    [Fact] public async Task A_double_click_is_recorded_as_one() =>
        Assert.Equal(["browser.click #b ", "browser.click #a double"], await Record(Page("<button id=a>x</button><button id=b>y</button>"), async p => { await p.ClickAsync("#b"); await p.DblClickAsync("#a"); }));
    [Fact] public async Task Several_chosen_entries_are_all_recorded()
    {
        var r = await Record(Page("<select id=s multiple><option>a<option>b<option>c</select>"), p => p.SelectOptionAsync("#s", ["a", "c"])); Assert.Equal("browser.select #s", r.Single()[..17]);
        await _l.Ok(Open(_l.At("s.html")), S("browser.select", "element=#s", "option=" + r[0][18..]), S("browser.js", "code=() => [...s.selectedOptions].map(o => o.label).join()")); Assert.Equal("a,c", _l["Result"]);
    }
    [Fact] public async Task A_question_of_the_page_stays_open_while_recording()
    {
        await using var b = await BrowserRef.Launch("edge", Page("<button onclick=\"document.title = confirm('Sicher?')\">Weg</button>"), true, false, default);
        // A second connection plays the person who answers a little later.
        var profile = (string)typeof(BrowserRef).GetField("_tempProfile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(b)!;
        var person = (await BrowserRef.TryConnect(profile))!.Contexts[0].Pages[0]; person.Dialog += async (_, d) => { await Task.Delay(1500); try { await d.AcceptAsync(); } catch (Microsoft.Playwright.PlaywrightException) { } };
        await Recorder.Listen(b.Page.Context, "record", Recorder.Writer(new Take([])));
        await b.Page.ClickAsync("button"); await Task.Delay(500); Assert.Equal("true", await b.Page.TitleAsync());
    }
    [Fact] public async Task Text_typed_last_is_recorded()
    {
        await using var b = await BrowserRef.Launch("edge", Page("<input id=i><input id=k type=password>"), true, false, default);
        var t = new Take([]); await Recorder.Listen(b.Page.Context, "record", Recorder.Writer(t));
        await b.Page.ClickAsync("#k"); await b.Page.Keyboard.TypeAsync("geheim"); await b.Page.ClickAsync("#i"); await b.Page.Keyboard.TypeAsync("abc"); await Recorder.Quiet(b.Page.Context);
        var s = Seen(t); Assert.Equal(["browser.fill #k ", "browser.fill #i abc"], s.Skip(1)); Assert.DoesNotContain("geheim", string.Join("|", s));
    }
    [Fact] public async Task Editable_text_is_recorded() =>
        Assert.Equal(["browser.click #e ", "browser.fill #e abc", "browser.click #b "], await Record(Page("<div contenteditable id=e></div><button id=b>x</button>"), async p => { await p.ClickAsync("#e"); await p.Keyboard.TypeAsync("abc"); await p.ClickAsync("#b"); }));
    [Fact] public async Task Date_fields_take_dates_as_people_write_them()
    {
        await _l.Ok(Open(Page("<input type=date id=d><input type=datetime-local id=z><input type=time id=u><input type=date id=l value=2026-01-01>")), S("browser.fill", "element=#d", "text=31.12.2026"), S("browser.fill", "element=#z", "text=31.12.2026 08:05"), S("browser.fill", "element=#u", "text=8:05"), S("browser.fill", "element=#l"), S("browser.js", "code=() => [d.value, z.value, u.value, l.value].join('|')"));
        Assert.Equal("2026-12-31|2026-12-31T08:05|08:05|", _l["Result"]);
        await _l.Ok(Open(_l.At("s.html")), S("browser.fill", "element=#d", "text=2026-12-31"), S("browser.fill", "element=#u", "text=08:05:07"), S("browser.js", "code=() => [d.value, u.value].join('|')")); Assert.Equal("2026-12-31|08:05:07", _l["Result"]);
        Assert.Contains("kein Datum", await _l.Fails(Open(_l.At("s.html")), S("browser.fill", "element=#d", "text=bald")));
    }
    [Fact] public async Task An_invisible_browser_removes_its_profile_even_when_files_are_free_late()
    {
        var b = await BrowserRef.Launch("edge", "", true, false, default);
        var profile = (string)typeof(BrowserRef).GetField("_tempProfile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(b)!;
        var held = new FileStream(Path.Combine(profile, "belegt"), FileMode.Create, FileAccess.Write, FileShare.None); _ = Task.Delay(4000).ContinueWith(_ => held.Dispose());
        await b.DisposeAsync(); Assert.False(Directory.Exists(profile));
    }
}
