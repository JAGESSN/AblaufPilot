using System.Reflection;

namespace AblaufPilot.Core;

/// <summary>
/// The one place that knows where everything is kept. ABLAUFPILOT_HOME wins, a portable build keeps its data next to the EXE,
/// otherwise flows are in the user folder and settings in AppData.
/// </summary>
public static class Home
{
    static readonly string? Set = Environment.GetEnvironmentVariable("ABLAUFPILOT_HOME") is { Length: > 0 } h ? Folder(h) : null;
    /// <summary>Set by tools/build-portable.ps1.</summary>
    public static readonly bool Built = Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>().Any(a => a is { Key: "Portable", Value: "true" }) == true;
    static readonly string Beside = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? ".", "AblaufPilot-Daten");
    static readonly string User = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AblaufPilot");

    /// <summary>One spelling for one folder: the window, the command line and agents find each other by it.</summary>
    public static string Folder(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static bool Given => Set is not null;
    public static bool Portable { get; } = Set is null && Built && CanWrite(Beside);
    /// <summary>The portable build sits in a folder where this user may not write.</summary>
    public static bool Stuck { get; } = Set is null && Built && !Portable;

    public static string Data { get; } = Set ?? (Portable ? Beside : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AblaufPilot"));
    public static string Flows { get; } = Path.Combine(Set ?? (Portable ? Beside : User), "Flows");
    /// <summary>Flows of an earlier, not portable use, which a portable build can take over.</summary>
    public static string? Earlier => Portable && Directory.Exists(Path.Combine(User, "Flows")) ? Path.Combine(User, "Flows") : null;

    public static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            using var _ = new FileStream(Path.Combine(folder, ".probe-" + Guid.NewGuid().ToString("N")), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { return false; }
    }
}
