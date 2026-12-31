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

    [Fact] public async Task Typing_breaks_each_line_once()
    {
        File.WriteAllText(_l.At("t.txt"), "a\r\nb");
        await _l.Ok(Open(Page("<textarea id=t></textarea>")), S("file.read", "file=t.txt"), S("browser.fill", "element=#t", "text=%FileContents%", "mode=type"), S("browser.get", "element=#t", "what=value")); Assert.Equal("a\nb", _l["AttributeValue"]);
    }

    static List<string> Seen(Take t) { var r = t.Done(); return r.Steps.Select(s => s.Action + " " + r.Elements.FirstOrDefault(e => e.Name == s.Params.GetValueOrDefault("element"))?.Selector + " " + (s.Params.GetValueOrDefault("text") ?? s.Params.GetValueOrDefault("option") ?? s.Params.GetValueOrDefault("kind"))).ToList(); }
    static async Task<List<string>> Settled(Take t) { var n = -1; for (var i = 0; i < 20 && t.Done().Steps.Count != n || i < 3; i++) { n = t.Done().Steps.Count; await Task.Delay(300); } return Seen(t); }
    async Task<List<string>> Record(string url, Func<Microsoft.Playwright.IPage, Task> act)
    {
        await using var b = await BrowserRef.Launch("edge", url, true, false, default);
        var t = new Take([]); await Recorder.Listen(b.Page.Context, "record", Recorder.Writer(t)); await act(b.Page); return await Settled(t);
    }
}
