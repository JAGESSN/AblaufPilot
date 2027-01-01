using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AblaufPilot.App;

namespace AblaufPilot.Tests;

/// <summary>A made-up provider. What it gets and what it answers is all that counts here.</summary>
public sealed class AiProviderTests : IDisposable
{
    const string Key = "sk-geheim-1234567890abcdef";
    const string Good = """{"text":"Fertig.","variables":[],"steps":[{"action":"dialog.message","depth":0,"params":[{"name":"text","value":"Hallo"}],"outputs":[]}]}""";
    readonly List<(HttpRequestMessage Head, JsonNode? Body)> _got = [];
    readonly Queue<Func<HttpResponseMessage>> _next = new();
    public AiProviderTests() { L.Lang = "de"; Clear(); }
    public void Dispose() => Clear();
    static void Clear() { foreach (var f in Directory.GetFiles(Paths.Data, "ai*.key")) File.Delete(f); }

    sealed class Net(Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> f) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => await f(r, r.Content is null ? "" : await r.Content.ReadAsStringAsync(c), c);
    }
    HttpMessageHandler Server => new Net((r, b, _) => { _got.Add((r, b.Length > 0 ? JsonNode.Parse(b) : null)); return Task.FromResult(_next.Dequeue()()); });
    void Say(string body, int status = 200, string type = "application/json") => _next.Enqueue(() => new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, type) });
    static string Whole(string content, string end = "stop") => new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = content }, ["finish_reason"] = end }) }.ToJsonString();
    void Stream(params string[] parts) => Say(": wait\n\n" + string.Concat(parts.Select(p => "data: " + new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["content"] = p } }) }.ToJsonString() + "\n\n")) + "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\ndata: {\"choices\":[],\"usage\":{}}\n\ndata: [DONE]\n\n", type: "text/event-stream");
    static AiSettings On(string provider = "openai", string model = "modell") => new() { Provider = provider, Model = model };
    Ai Make(AiSettings s) => new(() => s, null, Server);
    async Task<AiAnswer> Build(AiSettings s) { var ai = Make(s); return (AiAnswer)(await ai.Send(ai.Prepare("Zeig Hallo", null, []).Id))!; }
    async Task<string> Fails(AiSettings s) => (await Assert.ThrowsAsync<FlowException>(() => Build(s))).Message;
    string? Format(int i) => _got[i].Body!["response_format"]?["type"]!.GetValue<string>();

    [Fact]
    public void Every_provider_has_what_it_needs()
    {
        Assert.Equal(AiProvider.All.Count, AiProvider.All.Select(p => p.Id).Distinct().Count());
        foreach (var p in AiProvider.All)
        {
            Assert.DoesNotContain(p.Id, new[] { "off", "own", "ollama" });
            foreach (var u in new[] { p.Url, p.KeyPage, p.Terms }.Where(u => u.Length > 0 || p.Id != "claude")) { Assert.Equal("https", new Uri(u).Scheme); Assert.False(u.EndsWith('/') && u == p.Url); }
        }
    }

    [Fact]
    public async Task The_request_goes_where_it_should_and_looks_as_shown()
    {
        foreach (var p in AiProvider.All.Where(p => p.Id != "claude"))
        {
            _got.Clear(); AiKeys.Set(p.Id, Key); Say(Whole(Good));
            var ai = Make(On(p.Id)); var m = ai.Prepare("Zeig Hallo", null, []);
            Assert.True(m.External); Assert.Contains(p.Name, m.Target); Assert.Contains("modell", m.Target);
            Assert.Equal("dialog.message", Assert.Single(((AiAnswer)(await ai.Send(m.Id))!).Steps).Action);
            var (head, body) = Assert.Single(_got);
            Assert.Equal(p.Url + "/chat/completions", head.RequestUri!.ToString());
            Assert.Equal("Bearer " + Key, head.Headers.Authorization!.ToString());
            Assert.Equal("AblaufPilot", head.Headers.UserAgent.ToString());
            Assert.Equal(("modell", m.System, m.User), (body!["model"]!.GetValue<string>(), body["messages"]![0]!["content"]!.GetValue<string>(), body["messages"]![1]!["content"]!.GetValue<string>()));
            Assert.Equal("json_schema", Format(0)); Assert.True(body["response_format"]!["json_schema"]!["strict"]!.GetValue<bool>());
        }
    }

    [Fact]
    public async Task An_answer_in_pieces_is_put_together()
    {
        AiKeys.Set("openai", Key); Stream(Good[..20], Good[20..50], Good[50..]);
        Assert.Equal("Fertig.", (await Build(On())).Text);
    }

    [Fact]
    public async Task A_model_that_cannot_keep_to_the_shape_is_asked_in_a_looser_way()
    {
        AiKeys.Set("deepseek", Key);
        Say("""{"error":{"message":"This response_format type is unavailable now"}}""", 400); Say("""{"error":{"message":"json_object is not supported"}}""", 422); Say(Whole(Good));
        var s = On("deepseek"); var ai = Make(s);
        await ai.Send(ai.Prepare("Zeig Hallo", null, []).Id);
        Assert.Equal(["json_schema", "json_object", null], new[] { 0, 1, 2 }.Select(Format));
        Say(Whole(Good)); await ai.Send(ai.Prepare("Zeig Hallo", null, []).Id);
        Assert.Equal(4, _got.Count); Assert.Null(Format(3)); // remembered
        s.Model = "anderes"; Say(Whole(Good)); await ai.Send(ai.Prepare("Zeig Hallo", null, []).Id);
        Assert.Equal("json_schema", Format(4));
    }

    [Theory]
    [InlineData("<think>Erst {so}, dann so.</think>\n@")] [InlineData("```json\n@\n```")] [InlineData("Gern, hier ist es: @ Viel Erfolg!")]
    public async Task Words_around_the_answer_do_no_harm(string around)
    {
        AiKeys.Set("openai", Key); Say(Whole(around.Replace("@", Good)));
        Assert.Single((await Build(On())).Steps);
    }

    [Fact]
    public async Task An_answer_in_parts_loses_its_thoughts()
    {
        AiKeys.Set("mistral", Key);
        Say(new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "thinking", ["thinking"] = new JsonArray() }, new JsonObject { ["type"] = "text", ["text"] = Good }) }, ["finish_reason"] = "stop" }) }.ToJsonString());
        Assert.Single((await Build(On("mistral"))).Steps);
    }

    [Theory]
    [InlineData(401, """{"error":{"message":"Incorrect API key provided: sk-geheim-1234567890abcdef"}}""", "Schlüssel abgelehnt")]
    [InlineData(400, """[{"error":{"code":400,"message":"Please pass a valid API key"}}]""", "Schlüssel abgelehnt")]
    [InlineData(402, """{"error":{"message":"Payment required"}}""", "Guthaben")]
    [InlineData(429, """{"error":{"message":"You exceeded your current quota","code":"insufficient_quota"}}""", "Guthaben")]
    [InlineData(429, """{"error":{"message":"Provider returned error"}}""", "ausgelastet")]
    [InlineData(404, "404 page not found", "bietet dieses Modell nicht an")]
    [InlineData(400, """{"error":{"message":"foo/bar is not a valid model ID","code":400}}""", "bietet dieses Modell nicht an")]
    [InlineData(400, """{"error":{"message":"This model's maximum context length is 8192 tokens"}}""", "zu lang")]
    [InlineData(503, "<html>", "Störung (503)")]
    [InlineData(307, "", "leitet auf eine andere Adresse um")]
    [InlineData(418, """{"detail":"Teekanne sk-geheim-1234567890abcdef"}""", "418 Teekanne …")]
    public async Task A_refusal_is_explained_and_never_shows_the_key(int status, string body, string expected)
    {
        AiKeys.Set("openai", Key); Say(body, status);
        var said = await Fails(On());
        Assert.Contains(expected, said); Assert.DoesNotContain("geheim", said); Assert.Single(_got);
    }

    [Fact]
    public async Task Half_empty_and_declined_answers_are_no_proposals()
    {
        AiKeys.Set("openai", Key);
        Say(Whole(Good[..40], "length")); Assert.Contains("unvollständig", await Fails(On()));
        Say("data: {\"choices\":[{\"delta\":{\"content\":\"{\"}}]}\n\n", type: "text/event-stream"); Assert.Contains("unvollständig", await Fails(On()));
        Say(Whole("", "content_filter")); Assert.Contains("abgelehnt", await Fails(On()));
        Say("""{"choices":[{"message":{"content":null,"refusal":"No."},"finish_reason":"stop"}]}"""); Assert.Contains("abgelehnt", await Fails(On()));
        Say("data: {\"error\":{\"code\":429,\"message\":\"busy\"}}\n\n", type: "text/event-stream"); Assert.Contains("ausgelastet", await Fails(On()));
        for (var i = 0; i < 3; i++) Say(Whole("   ")); Assert.Contains("leer geantwortet", await Fails(On()));
        Say("<html>Anmelden</html>", type: "text/html"); Assert.Contains("Unerwartetes", await Fails(On()));
        _next.Enqueue(() => throw new HttpRequestException("x")); Assert.Contains("nicht erreichbar", await Fails(On()));
    }

    [Fact]
    public async Task Cancelling_and_silence_end_the_wait()
    {
        AiKeys.Set("openai", Key);
        var never = new Net(async (_, _, c) => { await Task.Delay(Timeout.Infinite, c); return null!; });
        var s = On(); var ai = new Ai(() => s, null, never); var run = ai.Send(ai.Prepare("Zeig Hallo", null, []).Id);
        ai.Cancel(); Assert.Null(await run.WaitAsync(TimeSpan.FromSeconds(20)));
        var open = new AiOpenAi(never) { Patience = TimeSpan.FromMilliseconds(50) };
        Assert.Contains("zu lange", (await Assert.ThrowsAsync<FlowException>(() => open.Ask(AiProvider.Find("openai")!, Key, "m", "s", [new("user", "u")], AiFlow.WideSchema, default))).Message);
    }

    [Fact]
    public async Task What_was_shown_goes_to_the_provider_that_was_shown()
    {
        AiKeys.Set("openai", Key); AiKeys.Set("groq", "anderer-schluessel");
        var s = On(); var ai = new Ai(() => s, null, Server); var m = ai.Prepare("Zeig Hallo", null, []);
        s = On("groq", "x"); Say(Whole(Good)); await ai.Send(m.Id);
        Assert.Equal("api.openai.com", _got[0].Head.RequestUri!.Host); Assert.Equal("Bearer " + Key, _got[0].Head.Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task Without_a_key_or_a_model_nothing_is_sent()
    {
        Assert.Contains("fehlt noch der API-Schlüssel", await Fails(On()));
        AiKeys.Set("openai", Key); Assert.Contains("Modell wählen", await Fails(On(model: " ")));
        Assert.Contains("gibt es nicht", await Fails(On("quatsch")));
        Assert.Empty(_got);
    }

    [Fact]
    public void Keys_are_encrypted_apart_and_gone_when_removed()
    {
        AiKeys.Set("openai", " " + Key + " "); AiKeys.Set("claude", "claude-schluessel");
        Assert.Equal((Key, "claude-schluessel"), (AiKeys.Get("openai"), AiKeys.Get("claude")));
        Assert.DoesNotContain("geheim", File.ReadAllText(Paths.In("ai.openai.key"))); Assert.True(File.Exists(Paths.In("ai.key")));
        Assert.False(AiKeys.Has("groq"));
        AiKeys.Set("openai", ""); Assert.False(AiKeys.Has("openai")); Assert.True(AiKeys.Has("claude"));
        foreach (var bad in new[] { "a b", "a\nb", "schlüssel" }) Assert.Throws<FlowException>(() => AiKeys.Set("openai", bad));
        Assert.Throws<FlowException>(() => AiKeys.Set("../x", "y"));
    }

    [Fact]
    public async Task The_key_of_an_own_address_stays_with_its_server()
    {
        AiKeys.Set("own", Key, "https://ki.firma.example/v1");
        Assert.True(AiKeys.Has("own", "https://ki.firma.example/v2")); Assert.False(AiKeys.Has("own", "https://ki.firma.example.evil.test/v1")); Assert.False(AiKeys.Has("own", "http://ki.firma.example/v1"));
        var s = On("own"); s.OwnUrl = "https://andere.example/v1/"; Say(Whole(Good)); await Build(s);
        Assert.Equal("https://andere.example/v1/chat/completions", _got[0].Head.RequestUri!.ToString()); Assert.Null(_got[0].Head.Headers.Authorization);
        AiKeys.Set("own", Key, "http://ki.firma.example/v1"); s.OwnUrl = "http://ki.firma.example/v1";
        Assert.Contains("https://", await Fails(s)); Assert.Single(_got);
        s.OwnUrl = "ki.firma"; Assert.Contains("ungültig", await Fails(s));
    }

    [Fact]
    public void Only_an_own_address_on_this_PC_needs_no_look_first()
    {
        var s = On("own"); s.OwnUrl = "http://localhost:1234/v1"; Assert.False(Make(s).Prepare("Zeig Hallo", null, []).External);
        s.OwnUrl = "http://192.168.1.5:1234/v1"; Assert.True(Make(s).Prepare("Zeig Hallo", null, []).External);
    }

    [Fact]
    public async Task The_models_come_with_the_fitting_ones_first()
    {
        AiKeys.Set("openrouter", Key);
        Say("""{"data":[{"id":"b/ohne","supported_parameters":["max_tokens"]},{"id":"c/mit","supported_parameters":["structured_outputs"]},{"id":"x/embed-1"},{"id":"models/a-gemini"}]}""");
        Assert.Equal(["c/mit", "a-gemini", "b/ohne"], await Make(On("openrouter")).Models());
        Say("""[{"id":"eins"}]"""); Assert.Equal(["eins"], await Make(On("openrouter")).Models());
        Say("{}", 401); await Assert.ThrowsAsync<FlowException>(() => Make(On("openrouter")).Models());
    }

    [Fact]
    public void Settings_from_before_still_count()
    {
        var s = JsonSerializer.Deserialize<Settings>("""{"ai":{"provider":"claude","url":"http://localhost:11434","model":"","stepwise":true}}""", Paths.Json)!.Ai;
        Assert.Equal(("claude", "", 0, false), (s.Provider, s.OwnUrl, s.Models.Count, s.OwnStepwise));
        s = JsonSerializer.Deserialize<Settings>("""{"ai":{"provider":"openai","models":null,"ownUrl":null}}""", Paths.Json)!.Ai; Assert.Empty(s.Models); Assert.Equal("", s.OwnUrl);
        Assert.Contains("Anthropic", Make(On("claude", "")).Prepare("Zeig Hallo", null, []).Target);
    }
}
