using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace AblaufPilot.Actions;

static class WebActions
{
    static ActionDef Auth(this ActionDef a) => a.Multi("headers", "Kopfzeilen (Name: Wert je Zeile)", "Headers (Name: Value per line)").Text("user", "Benutzername (optional)", "User name (optional)").Text("password", "Kennwort (optional)", "Password (optional)").Num("timeout", "Höchstens warten (s)", "Timeout (s)", "30");

    static async Task<HttpResponseMessage> Send(Ctx c, HttpMethod m, HttpContent? body, HttpClient client, bool follow = true)
    {
        var u = c.Text("url").Trim();
        if (!BrowserRef.HasScheme(u)) u = (u.StartsWith("localhost") || u.StartsWith("127.") ? "http://" : "https://") + u;
        if (!Uri.TryCreate(u, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) throw new FlowException(L.T($"„{u}“ ist keine gültige Webadresse.", $"\"{u}\" is not a valid web address."));
        // Redirects are followed here, because only this way what is secret stays with the server it is meant for.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(c.Ct); limit.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(c.Num("timeout"), 0.1, 86400)));
        client.Timeout = Timeout.InfiniteTimeSpan; var foreign = false;
        for (var n = 0; ; n++)
        {
            var s = await Once(c, m, body, client, uri, foreign, limit.Token); var code = (int)s.StatusCode;
            if (!follow || n == 50 || code is not (300 or 301 or 302 or 303 or 307 or 308) || s.Headers.Location is not { } at) return s;
            var to = new Uri(uri, at);
            if (to.Scheme is not ("http" or "https") || uri.Scheme == "https" && to.Scheme == "http") return s;
            foreign |= to.Host != uri.Host || to.Authority != uri.Authority && !(to.IsDefaultPort && uri.IsDefaultPort);
            if (code == 303 && m != HttpMethod.Head || code < 303 && m == HttpMethod.Post) { m = HttpMethod.Get; body = null; }
            s.Dispose(); uri = to;
        }
    }
    static async Task<HttpResponseMessage> Once(Ctx c, HttpMethod m, HttpContent? body, HttpClient client, Uri uri, bool foreign, CancellationToken limit)
    {
        var q = new HttpRequestMessage(m, uri) { Content = body };
        if (!foreign && c.Text("user").Length > 0) q.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(c.Text("user") + ":" + c.Text("password"))));
        foreach (var line in c.Text("headers").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var i = line.IndexOf(':');
            if (i < 1) throw new FlowException(L.T($"Kopfzeile „{line}“: Name: Wert erwartet.", $"Header \"{line}\": expected Name: Value."));
            string n = line[..i].Trim(), v = line[(i + 1)..].Trim();
            if (foreign && System.Text.RegularExpressions.Regex.IsMatch(n, "auth|cookie|key|token|secret|pass|sess|credential|signature", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
            if (q.Headers.TryAddWithoutValidation(n, v)) continue;
            if (q.Content is null) continue;
            q.Content.Headers.Remove(n); q.Content.Headers.TryAddWithoutValidation(n, v);
        }
        if (!q.Headers.Contains("User-Agent")) q.Headers.TryAddWithoutValidation("User-Agent", "AblaufPilot"); // some services refuse calls without one
        try { return await client.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, limit); }
        catch (OperationCanceledException e) when (!c.Ct.IsCancellationRequested) { throw new FlowException(L.T($"{uri.Host} hat nicht rechtzeitig geantwortet.", $"{uri.Host} did not respond in time.") + (uri.Scheme == "https" && !uri.IsDefaultPort ? L.T(" Kennt der Server nur http, muss die Adresse mit http:// beginnen.", " If the server only knows http, the address has to begin with http://.") : ""), e); }
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.SecureConnectionError) { throw new FlowException(L.T($"Die sichere Verbindung zu {uri.Host} kam nicht zustande. Entweder ist das Zertifikat ungültig, oder der Server kennt nur http. Dann muss die Adresse mit http:// beginnen.", $"The secure connection to {uri.Host} could not be made. Either the certificate is not valid, or the server only knows http. Then the address has to begin with http://."), e); }
        catch (HttpRequestException e) when (e.HttpRequestError is HttpRequestError.ResponseEnded or HttpRequestError.InvalidResponse) { throw new FlowException(L.T($"{uri.Host} hat keine vollständige Antwort geschickt.", $"{uri.Host} did not send a complete response."), e); }
        catch (HttpRequestException e) { throw new FlowException(L.T($"{uri.Host} ist nicht erreichbar: ", $"{uri.Host} cannot be reached: ") + (e.InnerException?.Message ?? e.Message), e); }
    }
    static HttpClient Client() => new(new SocketsHttpHandler { AllowAutoRedirect = false /* see Send */, AutomaticDecompression = DecompressionMethods.All, RequestHeaderEncodingSelector = (_, _) => Encoding.UTF8 });
    static Obj Headers(HttpResponseMessage r) { var o = new Obj(); foreach (var h in r.Headers.Concat(r.Content.Headers)) o[h.Key] = string.Join(", ", h.Value); return o; }
    /// <summary>The content of an answer. The time limit applies to each pause, so large downloads may take longer.</summary>
    static async Task Read(Ctx c, HttpResponseMessage r, Stream to)
    {
        var max = TimeSpan.FromSeconds(Math.Clamp(c.Num("timeout"), 0.1, 86400)); var b = new byte[81920];
        await using var s = await r.Content.ReadAsStreamAsync(c.Ct);
        while (true)
        {
            using var t = CancellationTokenSource.CreateLinkedTokenSource(c.Ct); t.CancelAfter(max); int n;
            try { n = await s.ReadAsync(b, t.Token); }
            catch (OperationCanceledException e) when (!c.Ct.IsCancellationRequested) { var h = r.RequestMessage!.RequestUri!.Host; throw new FlowException(L.T($"{h} hat die Antwort nicht zu Ende geschickt.", $"{h} did not finish sending the response."), e); }
            catch (IOException e) { var h = r.RequestMessage!.RequestUri!.Host; throw new FlowException(L.T($"{h} hat die Antwort nicht zu Ende geschickt.", $"{h} did not finish sending the response."), e); }
            if (n == 0) return;
            await to.WriteAsync(b.AsMemory(0, n), c.Ct);
        }
    }
    /// <summary>The answer as text. Without a usable character set it is UTF-8 if that fits, else what an XML or HTML page says itself, else Western European.</summary>
    static async Task<string> Body(Ctx c, HttpResponseMessage r)
    {
        Encoding? e = null;
        try { if (r.Content.Headers.ContentType?.CharSet?.Trim('"', '\'', ' ') is { Length: > 0 } n) e = Encoding.GetEncoding(n); } catch (ArgumentException) { }
        using var m = new MemoryStream(); await Read(c, r, m); m.Position = 0;
        try { using var s = new StreamReader(m, e ?? new UTF8Encoding(false, true), true, -1, true); return s.ReadToEnd(); }
        catch (DecoderFallbackException)
        {
            var b = m.ToArray(); e = Encoding.GetEncoding(1252);
            var own = System.Text.RegularExpressions.Regex.Match(Encoding.Latin1.GetString(b, 0, Math.Min(b.Length, 2048)), @"<(?:\?xml[^>]*?encoding|meta[^>]*?charset)\s*=\s*[""']?([\w-]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            // Pages that say ISO-8859-1 mean Windows-1252, as every browser reads them.
            if (own.Success && !own.Groups[1].Value.Equals("iso-8859-1", StringComparison.OrdinalIgnoreCase)) try { e = Encoding.GetEncoding(own.Groups[1].Value); } catch (ArgumentException) { }
            return e.GetString(b);
        }
    }
    /// <summary>A file name from a server in a form that Windows takes.</summary>
    internal static string SafeName(string n)
    {
        n = Path.GetFileName(n); foreach (var x in Path.GetInvalidFileNameChars()) n = n.Replace(x, '_');
        n = n.Trim().TrimEnd('.', ' ');
        if (FlowStore.Reserved().IsMatch(n)) n = "_" + n;
        if (n.Length > 200) { var ext = Path.GetExtension(n); if (ext.Length > 20) ext = ""; n = n[..(200 - ext.Length)].TrimEnd('.', ' ') + ext; }
        return n.Length > 0 ? n : "download";
    }
    static async Task<string> SaveTo(Ctx c, HttpResponseMessage r, string target)
    {
        if (Directory.Exists(target) || target.EndsWith('\\'))
        {
            var n = r.Content.Headers.ContentDisposition is { } d ? (d.FileNameStar ?? d.FileName)?.Trim('"') : null;
            // Many servers leave out the quotes around a name with spaces, which .NET does not read.
            if (n is null && r.Content.Headers.TryGetValues("Content-Disposition", out var raw) && System.Text.RegularExpressions.Regex.Match(string.Join(";", raw), @"filename\s*=\s*""?([^"";]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } q) n = q.Groups[1].Value.Trim();
            // Headers arrive as Latin-1, but the name in them is mostly UTF-8.
            if (n is not null && n.All(x => x < 256)) try { n = new UTF8Encoding(false, true).GetString(Encoding.Latin1.GetBytes(n)); } catch (DecoderFallbackException) { }
            target = Path.Combine(target, SafeName(n ?? Uri.UnescapeDataString(r.RequestMessage!.RequestUri!.AbsolutePath)));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // An aborted download must not leave a file that looks complete.
        var part = target + ".part";
        try { await using (var f = File.Create(part)) await Read(c, r, f); File.Move(part, target, true); }
        finally { File.Delete(part); }
        return target;
    }

    /// <summary>A list becomes JSON where JSON is expected, unless its lines already are the JSON text.</summary>
    static string Json(Ctx c)
    {
        var v = c.Value("body"); var s = Val.Raw(v);
        if (v is not List<object?> || !c.Text("contentType").Contains("json", StringComparison.OrdinalIgnoreCase)) return s;
        try { if (s.TrimStart() is ['{' or '[', ..]) { Val.ParseJson(s); return s; } } catch (FlowException) { }
        return Val.ToJson(Val.Bare(v));
    }
    public static void Register(Registry r)
    {
        var g = r.Group("http", "HTTP und Webdienste", "HTTP", "cloud-download");
        g.Add("request", "Webdienst aufrufen", "Invoke web service").Enum("method", "Methode", "Method", "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS").Text("url", "Adresse", "URL", true).Multi("body", "Inhalt", "Request body", when: "method=POST|PUT|PATCH|DELETE").Text("contentType", "Inhaltstyp", "Content type", true, "application/json", when: "method=POST|PUT|PATCH|DELETE").Auth()
            .Bool("redirect", "Weiterleitungen folgen", "Follow redirection", true).Bool("fail", "Statuscode ab 400 als Fehler werten", "Fail on status code 400 or above").P("file", "save", "Antwort in Datei speichern (optional)", "Save response to file (optional)")
            .Out("WebServiceResponse", "Antwort", "Response").Out("StatusCode", "Statuscode", "Status code").Out("WebServiceResponseHeaders", "Antwort-Kopfzeilen", "Response headers").Find("rest api json http get post").Do(async c =>
        {
            var m = new HttpMethod(c.Text("method")); HttpContent? body = null;
            if (m.Method is "POST" or "PUT" or "PATCH" or "DELETE" && Json(c) is { Length: > 0 } b)
            {
                var ct = c.Text("contentType"); var e = Encoding.UTF8;
                try { if (MediaTypeHeaderValue.TryParse(ct, out var mt) && mt.CharSet?.Trim('"') is { Length: > 0 } n) e = Encoding.GetEncoding(n); } catch (ArgumentException) { }
                body = new ByteArrayContent(e.GetBytes(b)); body.Headers.TryAddWithoutValidation("Content-Type", ct.Contains("charset", StringComparison.OrdinalIgnoreCase) ? ct : ct + "; charset=utf-8");
            }
            using var client = Client(); using var s = await Send(c, m, body, client, c.Bool("redirect"));
            c.Out("StatusCode", (double)(int)s.StatusCode); c.Out("WebServiceResponseHeaders", Headers(s));
            if (c.Bool("fail") && (int)s.StatusCode >= 400) throw new FlowException(L.T($"Der Dienst antwortet mit {(int)s.StatusCode} {s.ReasonPhrase}: ", $"The service responded with {(int)s.StatusCode} {s.ReasonPhrase}: ") + Val.Short(await Body(c, s), 300));
            c.Out("WebServiceResponse", c.Text("file").Length > 0 ? new FileItem(await SaveTo(c, s, c.Path("file"))) : await Body(c, s));
        });
        g.Add("download", "Aus dem Web herunterladen", "Download from web").Text("url", "Adresse", "URL", true).Enum("to", "Speichern", "Save", "file|In Datei oder Ordner|To file or folder", "text|Als Text in Variable|As text in variable").P("file", "save", "Datei oder Ordner", "File or folder", true, when: "to=file").Auth().Out("Downloaded", "Datei oder Text", "File or text").Do(async c =>
        {
            using var client = Client(); using var s = await Send(c, HttpMethod.Get, null, client);
            if (!s.IsSuccessStatusCode) throw new FlowException(L.T($"Herunterladen fehlgeschlagen: {(int)s.StatusCode} {s.ReasonPhrase}", $"Download failed: {(int)s.StatusCode} {s.ReasonPhrase}"));
            c.Out("Downloaded", c.Text("to") == "text" ? await Body(c, s) : new FileItem(await SaveTo(c, s, c.Path("file"))));
        });
        g.Add("soap", "SOAP-Dienst aufrufen", "Invoke SOAP web service").Text("url", "Adresse", "URL", true).Text("action", "SOAPAction", "SOAPAction").P("body", "code", "XML des Aufrufs (Umschlag wird ergänzt)", "XML of the call (envelope is added)", true).Enum("version", "Version", "Version", "1.1", "1.2").Auth().Out("SoapResponse", "Antwort (XML)", "Response (XML)").Do(async c =>
        {
            var x = c.Text("body").Trim(); var v12 = c.Text("version") == "1.2";
            if (!System.Text.RegularExpressions.Regex.IsMatch(x, @"<([\w.-]+:)?Envelope[\s>]")) x = $"<soap:Envelope xmlns:soap=\"{(v12 ? "http://www.w3.org/2003/05/soap-envelope" : "http://schemas.xmlsoap.org/soap/envelope/")}\"><soap:Body>{System.Text.RegularExpressions.Regex.Replace(x, @"^<\?xml.*?\?>\s*", "")}</soap:Body></soap:Envelope>";
            var body = new StringContent(x, Encoding.UTF8, v12 ? "application/soap+xml" : "text/xml"); var a = c.Text("action").Trim('"');
            if (v12) { if (a.Length > 0) body.Headers.ContentType!.Parameters.Add(new("action", $"\"{a}\"")); } else body.Headers.TryAddWithoutValidation("SOAPAction", $"\"{a}\"");
            using var client = Client(); using var s = await Send(c, HttpMethod.Post, body, client); var t = await Body(c, s);
            if (!s.IsSuccessStatusCode) throw new FlowException(L.T($"Der Dienst antwortet mit {(int)s.StatusCode}: ", $"The service responded with {(int)s.StatusCode}: ") + Val.Short(t, 300));
            c.Out("SoapResponse", t);
        });
    }
}
