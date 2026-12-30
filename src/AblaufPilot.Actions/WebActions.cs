using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace AblaufPilot.Actions;

static class WebActions
{
    static ActionDef Auth(this ActionDef a) => a.Multi("headers", "Kopfzeilen (Name: Wert je Zeile)", "Headers (Name: Value per line)").Text("user", "Benutzername (optional)", "User name (optional)").Text("password", "Kennwort (optional)", "Password (optional)").Num("timeout", "Höchstens warten (s)", "Timeout (s)", "30");

    static async Task<HttpResponseMessage> Send(Ctx c, HttpMethod m, HttpContent? body, HttpClient client)
    {
        var u = c.Text("url").Trim();
        if (!u.Contains("://")) u = "https://" + u;
        if (!Uri.TryCreate(u, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) throw new FlowException(L.T($"„{u}“ ist keine gültige Webadresse.", $"\"{u}\" is not a valid web address."));
        var q = new HttpRequestMessage(m, uri) { Content = body };
        if (c.Text("user").Length > 0) q.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(c.Text("user") + ":" + c.Text("password"))));
        foreach (var line in c.Text("headers").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var i = line.IndexOf(':');
            if (i < 1) throw new FlowException(L.T($"Kopfzeile „{line}“: Name: Wert erwartet.", $"Header \"{line}\": expected Name: Value."));
            string n = line[..i].Trim(), v = line[(i + 1)..].Trim();
            if (q.Headers.TryAddWithoutValidation(n, v)) continue;
            if (q.Content is null) continue;
            q.Content.Headers.Remove(n); q.Content.Headers.TryAddWithoutValidation(n, v);
        }
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(c.Num("timeout"), 0.1, 86400));
        try { return await client.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, c.Ct); }
        catch (TaskCanceledException e) when (!c.Ct.IsCancellationRequested) { throw new FlowException(L.T($"{uri.Host} hat nicht rechtzeitig geantwortet.", $"{uri.Host} did not respond in time."), e); }
        catch (HttpRequestException e) { throw new FlowException(L.T($"{uri.Host} ist nicht erreichbar: ", $"{uri.Host} cannot be reached: ") + (e.InnerException?.Message ?? e.Message), e); }
    }
    static HttpClient Client(bool redirect = true) => new(new SocketsHttpHandler { AllowAutoRedirect = redirect, AutomaticDecompression = DecompressionMethods.All });
    static Obj Headers(HttpResponseMessage r) { var o = new Obj(); foreach (var h in r.Headers.Concat(r.Content.Headers)) o[h.Key] = string.Join(", ", h.Value); return o; }
    /// <summary>The answer as text. Servers often name the character set wrongly, then UTF-8 is the best guess.</summary>
    static async Task<string> Body(HttpResponseMessage r, CancellationToken ct)
    {
        Encoding e = Encoding.UTF8;
        try { if (r.Content.Headers.ContentType?.CharSet?.Trim('"', '\'', ' ') is { Length: > 0 } n) e = Encoding.GetEncoding(n); } catch (ArgumentException) { }
        using var s = new StreamReader(await r.Content.ReadAsStreamAsync(ct), e, true);
        return await s.ReadToEndAsync(ct);
    }
    static async Task<string> SaveTo(HttpResponseMessage r, string target, CancellationToken ct)
    {
        if (Directory.Exists(target) || target.EndsWith('\\'))
        {
            var n = r.Content.Headers.ContentDisposition is { } d ? (d.FileNameStar ?? d.FileName)?.Trim('"') : null;
            n = Path.GetFileName(n ?? Uri.UnescapeDataString(r.RequestMessage!.RequestUri!.AbsolutePath));
            foreach (var x in Path.GetInvalidFileNameChars()) n = n.Replace(x, '_');
            target = Path.Combine(target, n.Length > 0 ? n : "download");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // An aborted download must not leave a file that looks complete.
        var part = target + ".part";
        try { await using (var f = File.Create(part)) await r.Content.CopyToAsync(f, ct); File.Move(part, target, true); }
        finally { File.Delete(part); }
        return target;
    }

    public static void Register(Registry r)
    {
        var g = r.Group("http", "HTTP und Webdienste", "HTTP", "cloud-download");
        g.Add("request", "Webdienst aufrufen", "Invoke web service").Enum("method", "Methode", "Method", "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS").Text("url", "Adresse", "URL", true).Multi("body", "Inhalt", "Request body", when: "method=POST|PUT|PATCH|DELETE").Text("contentType", "Inhaltstyp", "Content type", true, "application/json", when: "method=POST|PUT|PATCH|DELETE").Auth()
            .Bool("redirect", "Weiterleitungen folgen", "Follow redirection", true).Bool("fail", "Statuscode ab 400 als Fehler werten", "Fail on status code 400 or above").P("file", "save", "Antwort in Datei speichern (optional)", "Save response to file (optional)")
            .Out("WebServiceResponse", "Antwort", "Response").Out("StatusCode", "Statuscode", "Status code").Out("WebServiceResponseHeaders", "Antwort-Kopfzeilen", "Response headers").Find("rest api json http get post").Do(async c =>
        {
            var m = new HttpMethod(c.Text("method")); HttpContent? body = null;
            if (m.Method is "POST" or "PUT" or "PATCH" or "DELETE" && Val.Raw(c.Value("body")) is { Length: > 0 } b)
            {
                body = new ByteArrayContent(Encoding.UTF8.GetBytes(b));
                var ct = c.Text("contentType"); body.Headers.TryAddWithoutValidation("Content-Type", ct.Contains("charset") ? ct : ct + "; charset=utf-8");
            }
            using var client = Client(c.Bool("redirect")); using var s = await Send(c, m, body, client);
            c.Out("StatusCode", (double)(int)s.StatusCode); c.Out("WebServiceResponseHeaders", Headers(s));
            if (c.Bool("fail") && (int)s.StatusCode >= 400) throw new FlowException(L.T($"Der Dienst antwortet mit {(int)s.StatusCode} {s.ReasonPhrase}: ", $"The service responded with {(int)s.StatusCode} {s.ReasonPhrase}: ") + Val.Short(await Body(s, c.Ct), 300));
            c.Out("WebServiceResponse", c.Text("file").Length > 0 ? new FileItem(await SaveTo(s, c.Path("file"), c.Ct)) : await Body(s, c.Ct));
        });
        g.Add("download", "Aus dem Web herunterladen", "Download from web").Text("url", "Adresse", "URL", true).Enum("to", "Speichern", "Save", "file|In Datei oder Ordner|To file or folder", "text|Als Text in Variable|As text in variable").P("file", "save", "Datei oder Ordner", "File or folder", true, when: "to=file").Auth().Out("Downloaded", "Datei oder Text", "File or text").Do(async c =>
        {
            using var client = Client(); using var s = await Send(c, HttpMethod.Get, null, client);
            if (!s.IsSuccessStatusCode) throw new FlowException(L.T($"Herunterladen fehlgeschlagen: {(int)s.StatusCode} {s.ReasonPhrase}", $"Download failed: {(int)s.StatusCode} {s.ReasonPhrase}"));
            c.Out("Downloaded", c.Text("to") == "text" ? await Body(s, c.Ct) : new FileItem(await SaveTo(s, c.Path("file") + (c.Text("file").TrimEnd().EndsWith('\\') ? "\\" : ""), c.Ct)));
        });
        g.Add("soap", "SOAP-Dienst aufrufen", "Invoke SOAP web service").Text("url", "Adresse", "URL", true).Text("action", "SOAPAction", "SOAPAction").P("body", "code", "XML des Aufrufs (Umschlag wird ergänzt)", "XML of the call (envelope is added)", true).Enum("version", "Version", "Version", "1.1", "1.2").Auth().Out("SoapResponse", "Antwort (XML)", "Response (XML)").Do(async c =>
        {
            var x = c.Text("body").Trim(); var v12 = c.Text("version") == "1.2";
            if (!x.Contains("Envelope")) x = $"<soap:Envelope xmlns:soap=\"{(v12 ? "http://www.w3.org/2003/05/soap-envelope" : "http://schemas.xmlsoap.org/soap/envelope/")}\"><soap:Body>{x}</soap:Body></soap:Envelope>";
            var body = new StringContent(x, Encoding.UTF8, v12 ? "application/soap+xml" : "text/xml"); var a = c.Text("action").Trim('"');
            if (v12) { if (a.Length > 0) body.Headers.ContentType!.Parameters.Add(new("action", $"\"{a}\"")); } else body.Headers.TryAddWithoutValidation("SOAPAction", $"\"{a}\"");
            using var client = Client(); using var s = await Send(c, HttpMethod.Post, body, client); var t = await Body(s, c.Ct);
            if (!s.IsSuccessStatusCode) throw new FlowException(L.T($"Der Dienst antwortet mit {(int)s.StatusCode}: ", $"The service responded with {(int)s.StatusCode}: ") + Val.Short(t, 300));
            c.Out("SoapResponse", t);
        });
    }
}
