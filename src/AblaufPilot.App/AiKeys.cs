using System.Security.Cryptography;
using System.Text;

namespace AblaufPilot.App;

/// <summary>One encrypted file per provider. A key is never shown again and never part of a message.</summary>
public static class AiKeys
{
    // Claude came first and keeps its file.
    static string At(string provider) => Paths.In(provider == "claude" ? "ai.key" : AiProvider.Find(provider) is not null || provider == "own" ? "ai." + provider + ".key" : throw new FlowException(L.T("Diesen Anbieter gibt es nicht.", "This provider does not exist.")));
    /// <summary>The key for an own address counts for this server only, so a changed address never gets it.</summary>
    static string Mark(string provider, string url) => provider == "own" ? new Uri(AiProvider.Own(url).Url).GetLeftPart(UriPartial.Authority) + "\n" : "";

    public static bool Has(string provider, string url = "")
    {
        if (provider != "own") return File.Exists(At(provider));
        try { return Get(provider, url) is not null; } catch (FlowException) { return false; }
    }
    public static void Set(string provider, string key, string url = "")
    {
        if (key.Trim().Length == 0) { File.Delete(At(provider)); return; }
        if (key.Trim().Any(c => c is < '!' or > '~')) throw new FlowException(L.T("Der Schlüssel enthält Leerzeichen oder Zeichen, die dort nicht vorkommen. Bitte noch einmal kopieren.", "The key contains spaces or characters that do not belong there. Please copy it again."));
        FlowStore.WriteAtomic(At(provider), Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(Mark(provider, url) + key.Trim()), null, DataProtectionScope.CurrentUser)));
    }
    /// <returns>null when there is none for this provider and address</returns>
    public static string? Get(string provider, string url = "")
    {
        if (!File.Exists(At(provider))) return null;
        try
        {
            var text = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(At(provider))), null, DataProtectionScope.CurrentUser));
            var mark = Mark(provider, url);
            return text.StartsWith(mark, StringComparison.Ordinal) ? text[mark.Length..] : null;
        }
        catch (Exception e) when (e is CryptographicException or FormatException) { throw new FlowException(L.T("Der gespeicherte Schlüssel lässt sich mit diesem Windows-Konto nicht lesen.", "The stored key cannot be read with this Windows account."), e); }
    }
}
