namespace AblaufPilot.App;

/// <summary>A service on the internet. All but Claude speak the chat completions protocol of OpenAI.</summary>
/// <param name="Url">what comes before /chat/completions and /models</param>
/// <param name="Stream">false where an answer in a fixed shape cannot arrive bit by bit</param>
public sealed record AiProvider(string Id, string Name, string Url, string KeyPage, string Terms, bool Stream = true)
{
    /// <summary>In the order of the menu. An address belongs in here only when the provider documents it.</summary>
    public static readonly IReadOnlyList<AiProvider> All =
    [
        new("claude", "Claude (Anthropic)", "", "https://platform.claude.com/settings/keys", "https://www.anthropic.com/legal/privacy"),
        new("openai", "OpenAI", "https://api.openai.com/v1", "https://platform.openai.com/api-keys", "https://openai.com/policies/row-privacy-policy/"),
        new("gemini", "Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai", "https://aistudio.google.com/apikey", "https://ai.google.dev/gemini-api/terms"),
        new("openrouter", "OpenRouter", "https://openrouter.ai/api/v1", "https://openrouter.ai/settings/keys", "https://openrouter.ai/privacy"),
        new("nvidia", "NVIDIA NIM", "https://integrate.api.nvidia.com/v1", "https://build.nvidia.com/settings/api-keys", "https://www.nvidia.com/en-us/about-nvidia/privacy-policy/"),
        new("mistral", "Mistral", "https://api.mistral.ai/v1", "https://console.mistral.ai/api-keys", "https://mistral.ai/terms"),
        new("groq", "Groq", "https://api.groq.com/openai/v1", "https://console.groq.com/keys", "https://groq.com/privacy-policy", Stream: false),
        new("deepseek", "DeepSeek", "https://api.deepseek.com", "https://platform.deepseek.com/api_keys", "https://cdn.deepseek.com/policies/en-US/deepseek-privacy-policy.html"),
        new("xai", "xAI", "https://api.grok.com/v1", "https://console.x.ai", "https://x.ai/legal/privacy-policy"),
        new("together", "Together AI", "https://api.together.ai/v1", "https://api.together.ai/settings/api-keys", "https://www.together.ai/privacy"),
        new("fireworks", "Fireworks AI", "https://api.fireworks.ai/inference/v1", "https://app.fireworks.ai/settings/users/api-keys", "https://fireworks.ai/privacy-policy"),
        new("cerebras", "Cerebras", "https://api.cerebras.ai/v1", "https://cloud.cerebras.ai", "https://www.cerebras.ai/privacy-policy"),
        new("huggingface", "Hugging Face", "https://router.huggingface.co/v1", "https://huggingface.co/settings/tokens", "https://huggingface.co/docs/inference-providers/security"),
        new("cohere", "Cohere", "https://api.cohere.ai/compatibility/v1", "https://dashboard.cohere.com/api-keys", "https://cohere.com/privacy"),
    ];
    public static AiProvider? Find(string id) => All.FirstOrDefault(p => p.Id == id);
    /// <summary>A server of the user's choice that speaks the same protocol.</summary>
    public static AiProvider Own(string url) => new("own", Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? new Uri(url.Trim()).Host
        : throw new FlowException(L.T("Die Adresse des KI-Dienstes ist ungültig.", "The address of the AI service is not valid.")), url.Trim().TrimEnd('/'), "", "");
    public bool Local => Url.Length > 0 && new Uri(Url).IsLoopback;
}
