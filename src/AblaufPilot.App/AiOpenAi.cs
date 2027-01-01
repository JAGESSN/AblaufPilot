using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AblaufPilot.App;

/// <summary>
/// Chat completions, the protocol nearly every provider speaks. They differ in how far they keep to a given shape of the answer,
/// so it is asked for in the strictest way first and then in looser ones. What the answer holds is checked afterwards anyway.
/// </summary>
public sealed class AiOpenAi(HttpMessageHandler? net = null)
{
    // A redirect would carry the text to a server nobody has agreed to.
    readonly HttpClient _http = new(net ?? new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All }) { Timeout = Timeout.InfiniteTimeSpan };
    /// <summary>A model that thinks can be silent for minutes, a lost connection is silent for ever.</summary>
    internal TimeSpan Patience = TimeSpan.FromMinutes(5);
    static readonly string[] Ways = ["json_schema", "json_object", ""];
    readonly ConcurrentDictionary<string, int> _way = new();

    /// <summary>Goes along with the instructions, because some services drop a shape they do not support without a word.</summary>
    public static string Shape(JsonObject schema) => "\n\nThe answer is one JSON object that matches this JSON schema, without any text around it:\n" + schema.ToJsonString();
    static bool Deep(JsonObject schema) => schema.ContainsKey("$defs");

    public async Task<string> Ask(AiProvider p, string? key, string model, string system, IReadOnlyList<AiTurn> turns, JsonObject schema, CancellationToken ct)
    {
        var id = p.Url + " " + model + (Deep(schema) ? " deep" : "");
        for (var way = _way.GetValueOrDefault(id); ; way++)
        {
            var body = new JsonObject
            {
                ["model"] = model, ["stream"] = p.Stream,
                // The large shape for small models only costs room when the server keeps to it by itself.
                ["messages"] = new JsonArray([new JsonObject { ["role"] = "system", ["content"] = system + (Deep(schema) && way == 0 ? "" : Shape(schema)) }, .. turns.Select(t => new JsonObject { ["role"] = t.Role, ["content"] = t.Text })]),
            };
            if (way == 0) body["response_format"] = new JsonObject { ["type"] = Ways[0], ["json_schema"] = new JsonObject { ["name"] = "answer", ["strict"] = !Deep(schema), ["schema"] = schema.DeepClone() } };
            else if (way == 1) body["response_format"] = new JsonObject { ["type"] = Ways[1] };
            var (text, looser) = await Once(p, key, body, way < Ways.Length - 1, ct);
            if (looser) continue;
            _way[id] = way;
            return text;
        }
    }

    /// <returns>the answer, or Looser when this model cannot keep to the shape in this way</returns>
    async Task<(string Text, bool Looser)> Once(AiProvider p, string? key, JsonObject body, bool more, CancellationToken ct)
    {
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct);
        quiet.CancelAfter(Patience);
        try
        {
            using var q = Request(HttpMethod.Post, p, "/chat/completions", key);
            q.Content = JsonContent.Create(body);
            using var r = await _http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, quiet.Token);
            if (!r.IsSuccessStatusCode)
            {
                var problem = await r.Content.ReadAsStringAsync(quiet.Token);
                if (more && (int)r.StatusCode is 400 or 422 && Regex.IsMatch(problem, "response_?format|json_?(schema|object|mode)|structured|guided|schema|strict", RegexOptions.IgnoreCase)) return ("", true);
                throw Explain(p, key, (int)r.StatusCode, problem);
            }
            var text = new StringBuilder(); string? end = null; var done = false;
            void Take(JsonElement j)
            {
                if (j.ValueKind != JsonValueKind.Object) return;
                if (j.TryGetProperty("error", out var e) && e.ValueKind is not JsonValueKind.Null) throw Explain(p, key, e.ValueKind == JsonValueKind.Object && e.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 500, j.GetRawText());
                if (!j.TryGetProperty("choices", out var l) || l.ValueKind != JsonValueKind.Array || l.GetArrayLength() == 0) return;
                var choice = l[0];
                if (choice.TryGetProperty("finish_reason", out var f) && f.ValueKind == JsonValueKind.String) end = f.GetString();
                if (!choice.TryGetProperty("delta", out var m) && !choice.TryGetProperty("message", out m) || m.ValueKind != JsonValueKind.Object) return;
                if (m.TryGetProperty("refusal", out var no) && no.ValueKind == JsonValueKind.String && no.GetString()!.Length > 0) end = "content_filter";
                if (m.TryGetProperty("content", out var t)) text.Append(Plain(t));
            }
            if (r.Content.Headers.ContentType?.MediaType == "text/event-stream")
            {
                using var lines = new StreamReader(await r.Content.ReadAsStreamAsync(quiet.Token));
                while (!done && await lines.ReadLineAsync(quiet.Token) is { } line)
                {
                    quiet.CancelAfter(Patience);
                    if (!line.StartsWith("data:")) continue; // comments keep the connection open
                    var d = line[5..].Trim();
                    if (d == "[DONE]") done = true; else if (d.Length > 0) Take(JsonDocument.Parse(d).RootElement);
                }
            }
            else { Take(JsonDocument.Parse(await r.Content.ReadAsStringAsync(quiet.Token)).RootElement); done = true; }
            if (end == "content_filter") throw new FlowException(L.T($"{p.Name} hat diese Anfrage abgelehnt.", $"{p.Name} declined this request."));
            if (end is "length" or "error" || end is null && !done) throw new FlowException(L.T("Die Antwort kam unvollständig an. Bitte noch einmal versuchen oder den Wunsch aufteilen.", "The answer was incomplete. Please try again or split the request."));
            var answer = Json(text.ToString());
            if (answer.Length > 0) return (answer, false);
            return more ? ("", true) : throw new FlowException(L.T($"{p.Name} hat leer geantwortet. Bitte noch einmal versuchen oder ein anderes Modell wählen.", $"{p.Name} sent an empty answer. Please try again or choose another model."));
        }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested) { throw new FlowException(L.T($"{p.Name} hat zu lange nicht geantwortet. Bitte noch einmal versuchen oder ein anderes Modell wählen.", $"{p.Name} did not answer for too long. Please try again or choose another model."), e); }
        catch (JsonException e) { throw Foreign(p, e); }
        catch (Exception e) when (e is HttpRequestException or IOException) { throw Gone(p, e); }
    }

    /// <summary>The names of the models, those that can keep to a given shape first.</summary>
    public async Task<List<string>> Models(AiProvider p, string? key)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            using var q = Request(HttpMethod.Get, p, "/models", key);
            using var r = await _http.SendAsync(q, limit.Token);
            var t = await r.Content.ReadAsStringAsync(limit.Token);
            if (!r.IsSuccessStatusCode) throw Explain(p, key, (int)r.StatusCode, t);
            var j = JsonDocument.Parse(t).RootElement;
            var l = j.ValueKind == JsonValueKind.Array ? j : j.ValueKind == JsonValueKind.Object && j.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array ? d : throw new JsonException();
            return [.. l.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.Object && m.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                .Select(m => (Id: m.GetProperty("id").GetString()! is var id && id.StartsWith("models/") ? id[7..] : id, Keeps: m.TryGetProperty("supported_parameters", out var s) && s.ValueKind == JsonValueKind.Array && s.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "structured_outputs")))
                .Where(m => !Regex.IsMatch(m.Id, "embed|whisper|\\btts\\b|moderation|dall-e|rerank|transcri|\\bsora\\b|realtime", RegexOptions.IgnoreCase))
                .OrderByDescending(m => m.Keeps).ThenBy(m => m.Id, StringComparer.OrdinalIgnoreCase).Select(m => m.Id).Distinct()];
        }
        catch (OperationCanceledException e) { throw Gone(p, e); }
        catch (JsonException e) { throw Foreign(p, e); }
        catch (Exception e) when (e is HttpRequestException or IOException) { throw Gone(p, e); }
    }

    static HttpRequestMessage Request(HttpMethod how, AiProvider p, string path, string? key)
    {
        var q = new HttpRequestMessage(how, p.Url + path);
        q.Headers.UserAgent.Add(new("AblaufPilot", null));
        if (key is null) return q;
        if (q.RequestUri!.Scheme != "https" && !p.Local) throw new FlowException(L.T("Der Schlüssel geht nur verschlüsselt hinaus. Bitte eine Adresse mit https:// eintragen oder den Schlüssel entfernen.", "The key is only sent encrypted. Please enter an address with https:// or remove the key."));
        q.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return q;
    }

    static FlowException Gone(AiProvider p, Exception e) => new(p.Local ? L.T($"Unter {p.Url} antwortet niemand. Läuft das Programm dort?", $"Nothing answers at {p.Url}. Is the program running there?") : L.T($"{p.Name} ist nicht erreichbar. Besteht eine Internetverbindung?", $"{p.Name} cannot be reached. Is there an internet connection?"), e);
    static FlowException Foreign(AiProvider p, Exception e) => new(L.T($"{p.Name} hat etwas Unerwartetes geantwortet. Stimmt die Adresse?", $"{p.Name} sent something unexpected. Is the address right?"), e);

    /// <summary>Some models send a list of parts, with their thoughts in between.</summary>
    static string Plain(JsonElement t) => t.ValueKind switch
    {
        JsonValueKind.String => t.GetString()!,
        JsonValueKind.Array => string.Concat(t.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("text", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : "")),
        _ => "",
    };
    /// <summary>Without thoughts, a code fence or a sentence around it.</summary>
    internal static string Json(string t)
    {
        t = t.Trim();
        if (!t.StartsWith('{') && t.LastIndexOf("</think>", StringComparison.Ordinal) is var i and >= 0) t = t[(i + 8)..].Trim();
        return t.IndexOf('{') is var a and >= 0 && t.LastIndexOf('}') is var z && z > a ? t[a..(z + 1)] : t;
    }

    /// <summary>The services use the same numbers for different things, so their words count too.</summary>
    internal static FlowException Explain(AiProvider p, string? key, int status, string body)
    {
        var said = Said(body);
        if (!string.IsNullOrEmpty(key)) said = said.Replace(key, "…");
        // Some quote a part of the key.
        said = Regex.Replace(said, @"\b(sk|nvapi|gsk|xai|hf|csk|fw|AIza)[-_]?[\w*.…-]{6,}", "…");
        bool Is(string r) => Regex.IsMatch(body, r, RegexOptions.IgnoreCase);
        var with = said.Length > 0 ? " (" + said + ")" : "";
        return new(
            status is >= 300 and < 400 ? L.T($"{p.Name} leitet auf eine andere Adresse um. Bitte die richtige Adresse eintragen.", $"{p.Name} redirects to another address. Please enter the right address.")
            : status == 401 || status is 400 or 403 && Is("api[ _-]?key|credential|authenticat") ? L.T($"{p.Name} hat den Schlüssel abgelehnt. Bitte in den Einstellungen prüfen.", $"{p.Name} rejected the key. Please check it in the settings.")
            : status == 402 || status is 400 or 403 or 429 && Is("insufficient[_ ](quota|credit|balance|fund)|out of credit|billing|payment") ? L.T($"Das Guthaben bei {p.Name} reicht nicht.", $"Your credit at {p.Name} is not enough.") + with
            : status == 429 ? L.T($"{p.Name} ist gerade ausgelastet oder dein Limit ist erreicht. Bitte später noch einmal oder ein anderes Modell wählen.", $"{p.Name} is busy or your limit is reached. Please try again later or choose another model.")
            : status == 413 || status is 400 or 422 && Is("context[ _]?(length|window)|maximum context|too (long|many tokens)|token limit") ? L.T("Die Anfrage ist für dieses Modell zu lang. Bitte ein Modell mit größerem Kontext wählen.", "The request is too long for this model. Please choose one with a larger context.")
            : status == 404 || status is 400 or 422 && Is("model[^.]{0,60}(not|n't|unknown|invalid)|(invalid|unknown|valid) model") ? L.T($"{p.Name} bietet dieses Modell nicht an, oder dein Schlüssel hat darauf keinen Zugriff.", $"{p.Name} does not offer this model, or your key has no access to it.") + with
            : status >= 500 ? L.T($"{p.Name} hat gerade eine Störung ({status}). Bitte später noch einmal.", $"{p.Name} has a problem right now ({status}). Please try again later.")
            : p.Name + ": " + status + " " + said);
    }
    static string Said(string body)
    {
        string? Find(JsonNode? n) => n switch { JsonArray { Count: > 0 } a => Find(a[0]), JsonObject o => new[] { "error", "message", "detail" }.Select(k => o[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : o[k] is JsonObject or JsonArray ? Find(o[k]) : null).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)), _ => null };
        string t;
        try { t = Find(JsonNode.Parse(body)) ?? ""; } catch (JsonException) { t = ""; }
        t = Regex.Replace(t, @"\s+", " ").Trim();
        return t.Length > 200 ? t[..200] + "…" : t;
    }
}
