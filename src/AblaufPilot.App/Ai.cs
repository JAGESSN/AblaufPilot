using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
}
public sealed record AiMessage(string Id, string System, string User, string Target, bool External);
/// <summary>A proposal. Nothing of it runs or lands in the flow until the user inserts it.</summary>
public sealed record AiAnswer(string Text, List<FlowVar> Variables, List<Step> Steps, List<string> Notes, bool Risky);

public sealed class Ai(Func<AiSettings> settings)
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
    Uri Address(string path) => Uri.TryCreate(settings().Url.TrimEnd('/') + path, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? new(settings().Url.TrimEnd('/') + path)
        : throw new FlowException(L.T("Die Adresse des KI-Dienstes ist ungültig.", "The address of the AI service is not valid."));

    /// <summary>Builds exactly what will be sent, so it can be shown first.</summary>
    public AiMessage Prepare(string kind, string wish, Flow? flow, List<UiElement> elements, string? stepId, string? error)
    {
        var s = settings();
        if (s.Provider == "off") throw new FlowException(L.T("Der Assistent ist ausgeschaltet. Du kannst ihn in den Einstellungen einschalten.", "The assistant is turned off. You can turn it on in the settings."));
        if (s.Provider == "ollama" && s.Model.Length == 0) throw new FlowException(L.T("Bitte in den Einstellungen ein Modell wählen.", "Please choose a model in the settings."));
        var b = new StringBuilder();
        if (kind == "error")
        {
            b.AppendLine("A step of my flow failed. Explain the likely cause in a few sentences and how to fix it. Return replacement steps only when they really help.");
            var st = flow?.Subflows.SelectMany(x => All(x.Steps)).FirstOrDefault(x => x.Id == stepId);
            if (st is not null)
            {
                b.Append("Action: ").AppendLine(st.Action);
                // As written in the flow, so variables appear by name and never with their value.
                foreach (var p in st.Params) b.Append("  ").Append(p.Key).Append(" = ").AppendLine(p.Value);
            }
            b.Append("Error message: ").AppendLine(error);
            if (wish.Length > 0) b.Append("My remark: ").AppendLine(wish);
        }
        else b.AppendLine(wish);
        if (flow is not null)
        {
            var vars = flow.Variables.Select(v => v.Name).Concat(flow.Subflows.SelectMany(x => All(x.Steps)).SelectMany(x => Host.Actions.Find(x.Action)?.Outputs.Select(o => x.Outputs?.GetValueOrDefault(o.Name) ?? o.Name) ?? [])).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (vars.Count > 0) b.Append("Variables that exist: ").AppendLine(string.Join(", ", vars));
            if (elements.Count > 0) b.Append("UI elements that exist: ").AppendLine(string.Join(", ", elements.Select(e => e.Name + " (" + e.Kind + ")")));
        }
        var claude = s.Provider == "claude";
        return _ready = new(Step.NewId(), System, b.ToString().Trim(), claude ? "Anthropic (Claude, " + (s.Model.Length > 0 ? s.Model : Claude) + ")" : s.Model + ", " + Address("").Host, claude || !Address("").IsLoopback);
    }

    static IEnumerable<Step> All(List<Step>? l) => l?.SelectMany(s => All(s.Children).Prepend(s)) ?? [];

    static string System => $"""
        You build flows for AblaufPilot, a Windows desktop automation tool. Answer with JSON only: a short "text" for the user in {(L.Lang == "en" ? "English" : "German")}, "variables" (inputs the flow needs from outside, usually empty) and "steps".
        "steps" is a flat list in order. "depth" is the nesting level: a step inside a loop, condition, case or group has the depth of that step plus one. else and elseif have the same depth as their if. case and default sit inside switch.
        Use only the actions listed below, with their exact ids and parameter names. Leave out parameters that keep their default. "outputs" renames results; without it a result is stored in a variable with the listed output name.
        Parameter values are text. Variables and calculations go between percent signs: %Name%, %Count + 1%, %List[0]%, %Row['Column']%, %upper(Name)%. A literal percent sign is %%. Functions: {string.Join(", ", Functions.Names)}.
        Never put passwords into a flow. Do not invent UI elements: if a needed element does not exist, use a clear name for it and say in "text" that it has to be picked. Prefer actions that do not delete anything. If something is unclear, choose the simplest reading and mention it in "text".

        Actions, as id (name): parameters -> outputs. * marks required, = shows the default, | separates allowed values, [x=y] means only used then.
        {Catalogue.Value}
        """;
    static readonly Lazy<string> Catalogue = new(() => string.Join("\n", Host.Actions.Actions.Values.Select(a => a.Id + " (" + a.Name.En + ")"
        + (a.Params.Count > 0 ? ": " + string.Join(", ", a.Params.Select(p => p.Name + (p.Type == "enum" ? "=" + string.Join("|", p.Options!.Select(o => o.Value)) : p.Type == "bool" ? "=" + p.Default + "|" + (p.Default == "true" ? "false" : "true") : (p.Required ? "*" : "") + (p.Default.Length > 0 ? "=" + p.Default : "")) + (p.When is null ? "" : "[" + p.When + "]"))) : "")
        + (a.Outputs.Count > 0 ? " -> " + string.Join(", ", a.Outputs.Select(o => o.Name)) : ""))));

    static object Obj(params (string Name, object Type)[] p) => new Dictionary<string, object> { ["type"] = "object", ["properties"] = p.ToDictionary(x => x.Name, x => x.Type), ["required"] = p.Select(x => x.Name).ToArray(), ["additionalProperties"] = false };
    static object Arr(object item) => new { type = "array", items = item };
    static readonly object Str = new { type = "string" };
    static readonly Dictionary<string, JsonElement> Schema = JsonSerializer.SerializeToElement(Obj(("text", Str), ("variables", Arr(Obj(("name", Str), ("default", Str)))),
        ("steps", Arr(Obj(("action", Str), ("depth", new { type = "integer" }), ("params", Arr(Obj(("name", Str), ("value", Str)))), ("outputs", Arr(Obj(("name", Str), ("value", Str))))))))).Deserialize<Dictionary<string, JsonElement>>()!;

    public void Cancel() => _cts?.Cancel();
    public async Task<AiAnswer?> Send(string id)
    {
        if (_ready is not { } m || m.Id != id) throw new FlowException(L.T("Die Anfrage ist veraltet. Bitte noch einmal senden.", "The request is outdated. Please send it again."));
        _cts?.Cancel();
        using var cts = _cts = new();
        try { return Read(settings().Provider == "claude" ? await AskClaude(m, cts.Token) : await AskOllama(m, cts.Token)); }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return null; }
        finally { if (_cts == cts) _cts = null; }
    }

    async Task<string> AskOllama(AiMessage m, CancellationToken ct)
    {
        try
        {
            using var r = await Http.PostAsJsonAsync(Address("/api/chat"), new
            {
                model = settings().Model, stream = false, format = Schema, options = new { num_ctx = 32768, temperature = 0.2 },
                messages = new[] { new { role = "system", content = m.System }, new { role = "user", content = m.User } },
            }, ct);
            var t = await r.Content.ReadAsStringAsync(ct);
            if (!r.IsSuccessStatusCode) throw new FlowException("Ollama: " + (int)r.StatusCode + " " + t[..Math.Min(t.Length, 300)]);
            return JsonDocument.Parse(t).RootElement.GetProperty("message").GetProperty("content").GetString() ?? "";
        }
        catch (HttpRequestException e) { throw new FlowException(L.T($"Ollama antwortet nicht unter {settings().Url}. Läuft es?", $"Ollama does not answer at {settings().Url}. Is it running?"), e); }
    }

    async Task<string> AskClaude(AiMessage m, CancellationToken ct)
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
                System = m.System, Messages = [new BetaUserMessageParam { Content = m.User }],
                OutputConfig = new BetaOutputConfig { Effort = Effort.Medium, Format = new BetaJsonOutputFormat { Schema = Schema } },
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

    sealed record Pair(string Name, string? Value);
    sealed record RawStep(string Action, int Depth, List<Pair>? Params, List<Pair>? Outputs);
    sealed record RawVar(string Name, string? Default);
    sealed record Raw(string? Text, List<RawVar>? Variables, List<RawStep>? Steps);

    /// <summary>A model can be wrong about anything, so only known actions, parameters and values pass.</summary>
    public static AiAnswer Read(string json)
    {
        Raw raw;
        try { raw = JsonSerializer.Deserialize<Raw>(json, Paths.Json) ?? throw new JsonException(); }
        catch (JsonException e) { throw new FlowException(L.T("Die Antwort des Modells war nicht lesbar. Bitte noch einmal versuchen.", "The model's answer was not readable. Please try again."), e); }
        var notes = new List<string>();
        var root = new List<Step>();
        var open = new Stack<(int Depth, List<Step> Kids)>();
        var risky = false;
        foreach (var r in raw.Steps ?? [])
        {
            var def = Host.Actions.Find(r.Action ?? "");
            var st = new Step { Action = def?.Id ?? "flow.comment" };
            if (def is null) { st.Params["text"] = L.T("Hier fehlt eine Aktion: ", "An action is missing here: ") + (r.Action ?? "").Replace("%", "%%"); notes.Add(L.T($"Die Aktion „{r.Action}“ gibt es nicht.", $"The action \"{r.Action}\" does not exist.")); }
            else
            {
                risky |= def.Risky;
                foreach (var p in r.Params ?? [])
                {
                    var d = def.Params.Find(x => x.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase));
                    var v = p.Value ?? "";
                    var ok = d is not null && (v.Contains('%') || d.Type switch { "enum" => d.Options!.Any(o => o.Value == v), "bool" => v is "true" or "false", _ => true });
                    if (!ok) notes.Add(L.T($"{def.Name.De}: „{p.Name} = {v}“ passt nicht und wurde weggelassen.", $"{def.Name.En}: \"{p.Name} = {v}\" does not fit and was left out."));
                    else if (v != d!.Default) st.Params[d.Name] = v;
                }
                foreach (var o in r.Outputs ?? [])
                    if (def.Outputs.Find(x => x.Name.Equals(o.Name, StringComparison.OrdinalIgnoreCase)) is { } d && o.Value?.Trim('%') is { Length: > 0 } v && v != d.Name) (st.Outputs ??= [])[d.Name] = v;
            }
            while (open.Count > 0 && open.Peek().Depth >= r.Depth) open.Pop();
            (open.Count > 0 ? open.Peek().Kids : root).Add(st);
            if (def?.Shape is not (null or Shape.Step or Shape.Label or Shape.Comment)) open.Push((r.Depth, st.Children = []));
        }
        var vars = (raw.Variables ?? []).Where(v => !string.IsNullOrWhiteSpace(v.Name)).Select(v => new FlowVar { Name = v.Name.Trim('%', ' '), Default = v.Default ?? "" }).ToList();
        return new(raw.Text ?? "", vars, root, notes, risky);
    }
}
