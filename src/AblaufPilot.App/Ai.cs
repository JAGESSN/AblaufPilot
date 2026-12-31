using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Beta.Messages;

namespace AblaufPilot.App;

public sealed class AiSettings
{
    public string Provider { get; set; } = "off"; // off | ollama | claude
    public string Url { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "";
    /// <summary>Several short requests instead of one large one. Small local models need it.</summary>
    public bool Stepwise { get; set; } = true;
}
public sealed record AiMessage(string Id, string System, string User, string Target, bool External)
{
    [System.Text.Json.Serialization.JsonIgnore] public AiTask Task { get; init; } = null!;
    /// <summary>Set for a question about the program instead of a wish for a flow.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public AiQuestion? Question { get; init; }
}
/// <summary>The same request in parts, for the way with several short questions.</summary>
/// <param name="Open">the flow to be changed, null when there is nothing to change yet</param>
public sealed record AiTask(string Wish, string Facts, IReadOnlyList<UiElement> Elements, IReadOnlyList<string> Known, AiOpen? Open);
/// <summary>A proposal. Nothing of it runs or lands in the flow until the user inserts it.</summary>
public sealed record AiAnswer(string Text, List<FlowVar> Variables, List<Step> Steps, List<string> Notes, bool Risky)
{
    /// <summary>The whole flow with the changes, instead of new steps.</summary>
    public Flow? Edited { get; init; }
}

/// <param name="stage">plan, build or repair, for the display</param>
public sealed class Ai(Func<AiSettings> settings, Action<string>? stage = null)
{
    const string KeyFile = "ai.key", Claude = "claude-opus-5-6";
    static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    AiMessage? _ready;
    CancellationTokenSource? _cts;

    public static bool HasKey => File.Exists(Paths.In(KeyFile));
    public static void SetKey(string key)
    {
        if (key.Trim().Length == 0) { File.Delete(Paths.In(KeyFile)); return; }
        FlowStore.WriteAtomic(Paths.In(KeyFile), Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser)));
    }

    public async Task<List<string>> Models()
    {
        try { return (await Http.GetFromJsonAsync<JsonElement>(Address("/api/tags"), new CancellationTokenSource(4000).Token)).GetProperty("models").EnumerateArray().Select(m => m.GetProperty("name").GetString()!).ToList(); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException) { return []; }
    }
    /// <summary>The graphics card decides which model answers quickly. Sizes and choice come from the measurements in tests/AblaufPilot.AiEval.</summary>
    public static object Advice()
    {
        long vram = 0;
        using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
            foreach (var n in k?.GetSubKeyNames().Where(n => n.All(char.IsDigit)) ?? [])
                try { using var c = k!.OpenSubKey(n); if (c?.GetValue("HardwareInformation.qwMemorySize") is long v) vram = Math.Max(vram, v); }
                catch (System.Security.SecurityException) { /* not for us */ }
        var big = vram >= 5_500_000_000;
        return new { model = big ? "gemma4:e4b" : "gemma4:e2b", size = big ? 6.6 : 4.6, vram = Math.Round(vram / 1073741824.0) };
    }
    CancellationTokenSource? _pull;
    public void StopPull() => _pull?.Cancel();
    /// <summary>Lets Ollama download a model. False when stopped; Ollama goes on from there next time.</summary>
    public async Task<bool> Pull(string model, Action<double> progress)
    {
        _pull?.Cancel();
        using var cts = _pull = new();
        try
        {
            using var q = new HttpRequestMessage(HttpMethod.Post, Address("/api/pull")) { Content = JsonContent.Create(new { model }) };
            using var r = await Http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            using var lines = new StreamReader(await r.Content.ReadAsStreamAsync(cts.Token));
            var last = -1;
            while (await lines.ReadLineAsync(cts.Token) is { } line)
            {
                if (line.Length == 0) continue;
                var j = JsonDocument.Parse(line).RootElement;
                if (j.TryGetProperty("error", out var e)) throw new FlowException("Ollama: " + e.GetString());
                if (j.TryGetProperty("total", out var t) && t.GetDouble() > 1e8 && j.TryGetProperty("completed", out var c) && (int)(c.GetDouble() / t.GetDouble() * 100) is var p && p != last) progress(last = p);
                if (j.TryGetProperty("status", out var s) && s.GetString() == "success") return true;
            }
            throw new FlowException(L.T("Das Laden wurde unterbrochen. Beim nächsten Versuch geht es dort weiter.", "The download was interrupted. It continues from there next time."));
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return false; }
        catch (HttpRequestException e) { throw new FlowException(L.T($"Ollama antwortet nicht unter {settings().Url}. Läuft es?", $"Ollama does not answer at {settings().Url}. Is it running?"), e); }
        finally { if (_pull == cts) _pull = null; }
    }

    Uri Address(string path) => Uri.TryCreate(settings().Url.TrimEnd('/') + path, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? new(settings().Url.TrimEnd('/') + path)
        : throw new FlowException(L.T("Die Adresse des KI-Dienstes ist ungültig.", "The address of the AI service is not valid."));

    AiSettings Usable()
    {
        var s = settings();
        if (s.Provider == "off") throw new FlowException(L.T("Der Assistent ist ausgeschaltet. Du kannst ihn in den Einstellungen einschalten.", "The assistant is turned off. You can turn it on in the settings."));
        if (s.Provider == "ollama" && s.Model.Length == 0) throw new FlowException(L.T("Bitte in den Einstellungen ein Modell wählen.", "Please choose a model in the settings."));
        return s;
    }
    AiMessage Ready(AiSettings s, string system, string user) => new(Step.NewId(), system, user, s.Provider == "claude" ? "Anthropic (Claude, " + (s.Model.Length > 0 ? s.Model : Claude) + ")" : s.Model + ", " + Address("").Host, s.Provider == "claude" || !Address("").IsLoopback);
    /// <summary>A question about the program, together with the sections of the manual that may answer it.</summary>
    public AiMessage PrepareQuestion(string question, IReadOnlyList<AiPast> past, string where, string? action)
    {
        var s = Usable();
        var q = AiHelp.Ask(question, past, where, action);
        return _ready = Ready(s, q.System, q.User) with { Question = q };
    }

    public AiMessage PrepareError(Flow? flow, string stepId, string error, string remark)
    {
        var s = Usable();
        var q = AiHelp.Explain(flow?.Subflows.SelectMany(x => AiFlow.All(x.Steps)).FirstOrDefault(x => x.Id == stepId), error, remark);
        return _ready = Ready(s, q.System, q.User) with { Question = q };
    }

    /// <summary>Builds exactly what will be sent, so it can be shown first.</summary>
    public AiMessage Prepare(string wish, Flow? flow, List<UiElement> elements, string sub = "Main", IReadOnlyList<string>? selected = null)
    {
        var s = Usable();
        var facts = "";
        var vars = flow is null ? [] : flow.Variables.Select(v => v.Name).Concat(flow.Subflows.SelectMany(x => AiFlow.All(x.Steps)).SelectMany(x => Host.Actions.Find(x.Action) is not { } d ? [] : d.Outputs.Select(o => x.Outputs?.GetValueOrDefault(o.Name) ?? o.Name).Concat(d.Params.Where(p => p.Type == "variable").Select(p => x.Params.GetValueOrDefault(p.Name, ""))))).Select(n => n.Trim().Trim('%')).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (vars.Count > 0) facts += "Variables that exist: " + string.Join(", ", vars) + "\n";
        if (elements.Count > 0) facts += "UI elements that exist: " + string.Join(", ", elements.Select(e => e.Name + " (" + e.Kind + ")")) + "\n";
        // The names of the columns make the difference between a guess and a flow that runs. They stay on this computer.
        if (s.Provider == "ollama" && Address("").IsLoopback) foreach (var (file, cols) in AiFlow.Columns(wish, flow)) facts += "Columns of " + file + ": " + string.Join(", ", cols) + ". In a loop over this table a value is %CurrentItem['" + cols[0] + "']%, %CurrentItem% alone is the whole row.\n";
        var small = s is { Provider: "ollama", Stepwise: true };
        var open = flow is null ? null : new AiOpen(flow, sub, selected ?? []);
        if (open?.Subflow.Steps.Count is null or 0) open = null;
        return _ready = Ready(s, small ? AiFlow.SmallSystem : open is null ? AiFlow.WideSystem : AiFlow.EditWideSystem, ((open is null ? "" : AiFlow.Situation(open, wish) + "\n\nThe user wants: ") + wish.Trim() + "\n" + facts).Trim()) with { Task = new(wish.Trim(), facts.Trim(), elements, vars, open) };
    }

    public void Cancel() => _cts?.Cancel();
    /// <returns>AiReply for a question, AiAnswer for a wish, null when cancelled</returns>
    public async Task<object?> Send(string id)
    {
        if (_ready is not { } m || m.Id != id) throw new FlowException(L.T("Die Anfrage ist veraltet. Bitte noch einmal senden.", "The request is outdated. Please send it again."));
        _cts?.Cancel();
        using var cts = _cts = new();
        var s = settings();
        try
        {
            var go = stage ?? (_ => { });
            if (m.Question is { } q) return await AiHelp.Answer(s.Provider == "claude" ? AskClaude : (sys, t, f, c) => AskOllama(sys, t, f, 8192, c), q, cts.Token);
            // A long flow needs more room than the short requests for a new one.
            AiChat ollama = (sys, t, f, c) => AskOllama(sys, t, f, s.Stepwise ? AiFlow.Room(sys, t) : 32768, c);
            var small = s is { Provider: "ollama", Stepwise: true };
            var a = m.Task.Open is { } open
                ? small ? await AiFlow.Edit(ollama, m.Task.Wish, m.Task.Facts, open, m.Task.Elements, m.Task.Known, go, cts.Token)
                    : await AiFlow.EditAtOnce(s.Provider == "claude" ? AskClaude : ollama, m.Task.Wish, m.User, open, m.Task.Elements, go, cts.Token)
                : small ? await AiFlow.Small(ollama, m.Task.Wish, m.Task.Facts, m.Task.Elements, m.Task.Known, go, cts.Token)
                : await AiFlow.Wide(s.Provider == "claude" ? AskClaude : ollama, m.User, m.Task.Elements, m.Task.Known, go, cts.Token);
            // Nothing came of it, whatever the model says about it.
            if (m.Task.Open is not null && a.Edited is null && a.Steps.Count == 0) return a with { Text = L.T("Dadurch ändert sich am Flow nichts: Entweder ist es schon so eingebaut, oder ich habe dich nicht richtig verstanden. Dann beschreib es bitte genauer, am besten mit der Nummer des Schritts.", "This changes nothing in the flow: either it is already built that way, or I got you wrong. In that case please describe it in more detail, best with the number of the step.") };
            // Small models like to repeat the wish instead of saying something about it.
            if (a.Edited is not null && (a.Text.Trim().Length == 0 || m.Task.Wish.Contains(a.Text.Trim().TrimEnd('.'), StringComparison.OrdinalIgnoreCase))) return a with { Text = L.T("Das würde ich ändern. Sieh es kurz durch, bevor du es übernimmst.", "This is what I would change. Have a quick look before you apply it.") };
            return a.Steps.Count > 0 && (a.Text.Trim().Length == 0 || m.Task.Wish.Contains(a.Text.Trim().TrimEnd('.'), StringComparison.OrdinalIgnoreCase)) ? a with { Text = L.T("Das ist mein Vorschlag. Sieh ihn kurz durch, bevor du ihn einfügst.", "This is my proposal. Have a quick look before you insert it.") } : a;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return null; }
        finally { if (_cts == cts) _cts = null; }
    }

    async Task<string> AskOllama(string system, IReadOnlyList<AiTurn> turns, JsonObject schema, int context, CancellationToken ct)
    {
        try
        {
            using var r = await Http.PostAsJsonAsync(Address("/api/chat"), new
            {
                model = settings().Model, stream = false, format = schema, think = false, options = new { num_ctx = context, temperature = 0.2, num_predict = 4000 }, keep_alive = "10m",
                messages = turns.Select(t => new { role = t.Role, content = t.Text }).Prepend(new { role = "system", content = system }),
            }, ct);
            var t = await r.Content.ReadAsStringAsync(ct);
            if (!r.IsSuccessStatusCode) throw new FlowException("Ollama: " + (int)r.StatusCode + " " + t[..Math.Min(t.Length, 300)]);
            return JsonDocument.Parse(t).RootElement.GetProperty("message").GetProperty("content").GetString() ?? "";
        }
        catch (HttpRequestException e) { throw new FlowException(L.T($"Ollama antwortet nicht unter {settings().Url}. Läuft es?", $"Ollama does not answer at {settings().Url}. Is it running?"), e); }
    }

    async Task<string> AskClaude(string system, IReadOnlyList<AiTurn> turns, JsonObject schema, CancellationToken ct)
    {
        var s = settings();
        var client = new AnthropicClient();
        if (HasKey)
            try { client = new() { ApiKey = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(Paths.In(KeyFile))), null, DataProtectionScope.CurrentUser)) }; }
            catch (CryptographicException e) { throw new FlowException(L.T("Der gespeicherte Schlüssel lässt sich mit diesem Windows-Konto nicht lesen.", "The stored key cannot be read with this Windows account."), e); }
        BetaMessage r;
        try
        {
            r = await client.Beta.Messages.CreateStreaming(new MessageCreateParams
            {
                Model = s.Model.Length > 0 ? s.Model : Claude, MaxTokens = 32000,
                // A declined request is answered by the recommended other model instead of failing.
                Betas = ["server-side-fallback-2026-07-01"], Fallbacks = new Default(),
                System = system, Messages = [.. turns.Select(t => (BetaMessageParam)(t.Role == "user" ? new BetaUserMessageParam { Content = t.Text } : new BetaAssistantMessageParam { Content = t.Text }))],
                OutputConfig = new BetaOutputConfig { Effort = Effort.Medium, Format = new BetaJsonOutputFormat { Schema = schema.Deserialize<Dictionary<string, JsonElement>>()! } },
            }, ct).Aggregate();
        }
        catch (AnthropicUnauthorizedException e) { throw new FlowException(L.T("Claude hat die Anmeldung abgelehnt. Bitte den Schlüssel in den Einstellungen prüfen.", "Claude rejected the sign-in. Please check the key in the settings."), e); }
        catch (AnthropicNotFoundException e) { throw new FlowException(L.T("Dieses Claude-Modell gibt es nicht.", "This Claude model does not exist."), e); }
        catch (AnthropicRateLimitException e) { throw new FlowException(L.T("Claude ist gerade ausgelastet oder dein Limit ist erreicht. Bitte später noch einmal.", "Claude is busy or your limit is reached. Please try again later."), e); }
        catch (AnthropicIOException e) { throw new FlowException(L.T("Claude ist nicht erreichbar. Besteht eine Internetverbindung?", "Claude cannot be reached. Is there an internet connection?"), e); }
        catch (AnthropicApiException e) { throw new FlowException("Claude: " + e.Message, e); }
        var why = r.StopReason?.Raw();
        if (why == "refusal") throw new FlowException(L.T("Claude hat diese Anfrage abgelehnt.", "Claude declined this request."));
        if (why != "end_turn") throw new FlowException(L.T("Die Antwort kam unvollständig an. Bitte noch einmal versuchen oder den Wunsch aufteilen.", "The answer was incomplete. Please try again or split the request."));
        return r.Content.Select(c => c.TryPickText(out var t) ? t.Text : null).LastOrDefault(t => t is not null) ?? "";
    }

}
