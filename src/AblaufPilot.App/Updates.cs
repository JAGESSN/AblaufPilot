using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AblaufPilot.App;

public sealed class UpdateSettings
{
    public string Mode { get; set => field = value ?? "unasked"; } = "unasked"; // unasked | on | off
    /// <summary>The version the user does not want to be reminded of.</summary>
    public string Skipped { get; set => field = value ?? ""; } = "";
}

/// <summary>What the page shows. Stage: idle | checking | found | loading | ready | restarting.</summary>
/// <param name="Locked">the folder of the EXE cannot be written, so there is only a link</param>
public sealed record UpdateState(bool Can, bool Locked, string Stage, string? Version, int Percent, DateTime? Checked);

/// <summary>
/// Replaces the portable EXE by a newer one. Everything happens next to the EXE: download, check, two renames, restart.
/// The data folder is not touched. Without the user's yes nothing is asked of GitHub.
/// </summary>
public sealed class Updates : IDisposable
{
    /// <summary>Kept in the data folder, apart from the settings, because the page writes those as a whole.</summary>
    public sealed class Memory
    {
        public DateTime? Checked { get; set; }
        public string? Version { get; set; }
        public string? Page { get; set; }
        /// <summary>Unpacked files of replaced versions, about 310 MB each.</summary>
        public List<string> Unpacked { get; set => field = value ?? []; } = [];
    }
    sealed record Offer(Version Version, string Page, string Exe, long Size, string Sum);

    const string FileName = "update.json", Product = "AblaufPilot";
    readonly HttpClient _http;
    readonly string _exe, _source, _files;
    readonly Version _now;
    readonly Action<UpdateState> _changed;
    readonly Lock _l = new();
    readonly Memory _m = Paths.Read<Memory>(FileName);
    readonly bool _can, _locked;
    string _stage = "idle";
    int _percent;
    CancellationTokenSource? _load;
    Timer? _timer;

    string New => Path.ChangeExtension(_exe, ".neu.exe");
    string Old => Path.ChangeExtension(_exe, ".vorher.exe");

    static string Meta(string key) => typeof(Updates).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == key).Value!;

    public Updates(Action<UpdateState> changed) : this(changed, Home.Built, Environment.ProcessPath!, typeof(Updates).Assembly.GetName().Version!, Meta("UpdateSource"), Meta("UpdateFiles")) { }

    /// <param name="files">where pages and downloads must be, everything else is refused</param>
    internal Updates(Action<UpdateState> changed, bool can, string exe, Version now, string source, string files, HttpMessageHandler? net = null)
    {
        (_changed, _can, _exe, _now, _source, _files) = (changed, can, exe, Short(now), source, files);
        _locked = can && !Home.CanWrite(Path.GetDirectoryName(exe)!);
        _http = new(net ?? new HttpClientHandler()) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(Product);
        if (can && Parse(_m.Version) is { } v && v > _now) _stage = "found"; else _m.Version = null;
    }
    public void Dispose() { _timer?.Dispose(); _load?.Cancel(); _http.Dispose(); }

    public UpdateState State { get { lock (_l) return new(_can, _locked, _stage, _m.Version, _percent, _m.Checked); } }
    void Set(string stage, int percent = 0) { lock (_l) { _stage = stage; _percent = percent; } _changed(State); }
    /// <summary>From one of these stages to the next, or false when something else is going on.</summary>
    bool Move(string to, params string[] from) { lock (_l) { if (!from.Contains(_stage)) return false; _stage = to; _percent = 0; } _changed(State); return true; }

    static Version Short(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    internal static Version? Parse(string? tag) => Version.TryParse(tag?.TrimStart('v'), out var v) && v.Build >= 0 ? Short(v) : null;

    // ---- looking

    /// <summary>Tidies up once this version has run for a moment, and looks once a day, but only after a yes.</summary>
    public void Watch(Func<UpdateSettings> settings, Action<string> tell)
    {
        if (_can) _timer = new(async _ => { Clean(); if (await Daily(settings())) tell(L.T($"AblaufPilot {State.Version} ist da.", $"AblaufPilot {State.Version} is available.")); }, null, TimeSpan.FromSeconds(20), TimeSpan.FromHours(1));
    }
    /// <summary>True when there is a version the user has not heard of. Problems stay silent, the next hour tries again.</summary>
    internal async Task<bool> Daily(UpdateSettings s)
    {
        if (!_can || s.Mode != "on" || _m.Checked is { } at && DateTime.Now - at is var gone && gone >= TimeSpan.Zero && gone < TimeSpan.FromHours(24)) return false;
        var known = _m.Version;
        try { await Check(); } catch (Exception) { return false; } // also when the program ends meanwhile
        return State is { Stage: "found", Version: { } v } && v != known && v != s.Skipped;
    }

    public async Task<UpdateState> Check()
    {
        if (!_can || !Move("checking", "idle", "found")) return State;
        try { Take(await Ask(default)); }
        finally { Set(_m.Version is null ? "idle" : "found"); }
        return State;
    }
    void Take(Offer o)
    {
        lock (_l) { _m.Checked = DateTime.Now; (_m.Version, _m.Page) = o.Version > _now ? (o.Version.ToString(), o.Page) : (null, null); }
        Paths.Write(FileName, _m);
    }

    async Task<Offer> Ask(CancellationToken stop)
    {
        using var late = CancellationTokenSource.CreateLinkedTokenSource(stop);
        late.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using var r = await _http.GetAsync(_source, late.Token);
            if (r.StatusCode == HttpStatusCode.NotFound) throw new FlowException(L.T("Zurzeit sind keine Updates abrufbar.", "No updates are available at the moment."));
            if (r.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) throw new FlowException(L.T("GitHub nimmt gerade keine weiteren Anfragen an. Versuch es in einer Stunde wieder.", "GitHub accepts no more requests right now. Try again in an hour."));
            r.EnsureSuccessStatusCode();
            using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync(late.Token));
            var e = d.RootElement;
            var files = e.GetProperty("assets").EnumerateArray().ToDictionary(a => a.GetProperty("name").GetString()!, a => (Url: a.GetProperty("browser_download_url").GetString()!, Size: a.GetProperty("size").GetInt64()));
            var o = new Offer(Parse(e.GetProperty("tag_name").GetString()) ?? throw new FormatException(), e.GetProperty("html_url").GetString()!, files[Product + ".exe"].Url, files[Product + ".exe"].Size, files[Product + ".exe.sha256"].Url);
            if (!new[] { o.Page, o.Exe, o.Sum }.All(u => u.StartsWith(_files, StringComparison.Ordinal))) throw new FormatException();
            return o;
        }
        catch (Exception x) when (x is HttpRequestException or IOException || x is OperationCanceledException && !stop.IsCancellationRequested) { throw Away(x); }
        catch (Exception x) when (x is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentException) { throw new FlowException(L.T("Die Antwort von GitHub ist unvollständig. Versuch es später wieder.", "The answer from GitHub is incomplete. Try again later."), x); }
    }
    static FlowException Away(Exception x) => new(L.T("GitHub ist gerade nicht erreichbar. Prüf die Internetverbindung.", "GitHub cannot be reached right now. Check the internet connection."), x);

    public void OpenPage()
    {
        // Only ever a page of this project, whatever the remembered file says.
        var page = _m.Page is { } p && p.StartsWith(_files, StringComparison.Ordinal) ? p : _files;
        using var _ = Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
    }

    // ---- loading

    public void Cancel() => _load?.Cancel();

    /// <summary>Downloads and checks the new EXE. False when the user cancelled.</summary>
    public async Task<bool> Load()
    {
        if (!_can || _locked) throw new FlowException(L.T("In diesen Ordner darf AblaufPilot nicht schreiben. Lade die neue Version selbst herunter.", "AblaufPilot may not write to this folder. Download the new version yourself."));
        if (!Move("loading", "found")) return false;
        using var cts = _load = new();
        try
        {
            var o = await Ask(cts.Token);
            Take(o);
            if (_m.Version is null) throw new FlowException(L.T("Du hast schon die neueste Version.", "You already have the latest version."));
            Room(o.Size);
            var sum = Encoding.ASCII.GetString(await Fetch(o.Sum, 1000, null, cts.Token)).Split(' ', '\n', '\r')[0];
            byte[] got;
            await using (var to = new FileStream(New, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                await Fetch(o.Exe, o.Size, to, cts.Token);
                to.Flush(true); to.Position = 0;
                got = await SHA256.HashDataAsync(to, cts.Token);
            }
            var info = FileVersionInfo.GetVersionInfo(New);
            if (!Convert.ToHexString(got).Equals(sum, StringComparison.OrdinalIgnoreCase) || info.ProductName != Product || Parse(info.ProductVersion?.Split('+')[0]) != o.Version)
                throw new FlowException(L.T("Der Download ist beschädigt und wurde verworfen. Versuch es noch einmal.", "The download is damaged and was discarded. Try again."));
            Set("ready");
            return true;
        }
        catch (Exception x)
        {
            try { File.Delete(New); } catch (Exception y) when (y is IOException or UnauthorizedAccessException) { }
            Set(_m.Version is null ? "idle" : "found");
            if (x is OperationCanceledException && cts.IsCancellationRequested) return false;
            if (x is HttpRequestException or HttpIOException or OperationCanceledException) throw Away(x);
            throw;
        }
        finally { _load = null; }
    }
    /// <summary>Null when the drive does not tell, as with a network folder.</summary>
    internal static long? Free(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace; } catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { return null; }
    }
    void Room(long size)
    {
        if (Free(_exe) is { } free && free < size + (20 << 20)) throw new FlowException(L.T($"Für das Update fehlt Platz: {size >> 20} MB nötig, {free >> 20} MB frei.", $"Not enough space for the update: {size >> 20} MB needed, {free >> 20} MB free."));
    }
    /// <summary>At most the announced size, and never a minute without any data.</summary>
    async Task<byte[]> Fetch(string url, long max, Stream? to, CancellationToken stop)
    {
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop);
        quiet.CancelAfter(TimeSpan.FromMinutes(1));
        using var r = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, quiet.Token);
        r.EnsureSuccessStatusCode();
        await using var from = await r.Content.ReadAsStreamAsync(quiet.Token);
        // A torn connection and a full disk are both an IOException, so this one is told apart here.
        async Task<int> Next(byte[] to) { try { return await from.ReadAsync(to, quiet.Token); } catch (IOException e) { throw Away(e); } }
        using var small = new MemoryStream();
        var b = new byte[1 << 17];
        long all = 0;
        for (int n, last = 0; (n = await Next(b)) > 0;)
        {
            if ((all += n) > max) throw new FlowException(L.T("Der Download ist größer als angekündigt und wurde verworfen.", "The download is larger than announced and was discarded."));
            await (to ?? small).WriteAsync(b.AsMemory(0, n), quiet.Token);
            quiet.CancelAfter(TimeSpan.FromMinutes(1));
            if (to is not null && (int)(all * 100 / max) is var p && p != last) Set("loading", last = p);
        }
        return small.ToArray();
    }

    // ---- replacing

    /// <summary>
    /// Puts the new EXE in the place of the running one and starts it. Windows allows renaming a running program.
    /// When anything fails, the old EXE is back in its place and this throws.
    /// </summary>
    /// <param name="start">true once the new version runs</param>
    public async Task Replace(Func<string, Task<bool>> start)
    {
        if (!Move("restarting", "ready")) throw new FlowException(L.T("Es ist kein Update bereit.", "No update is ready."));
        try
        {
            await Patient(() => Remove(Old));
            await Patient(() => File.Move(_exe, Old));
            var ok = false;
            try { await Patient(() => File.Move(New, _exe)); ok = await start(_exe); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
            if (!ok)
            {
                await Patient(() => { if (File.Exists(_exe)) File.Delete(_exe); });
                await Patient(() => File.Move(Old, _exe));
                throw new FlowException(L.T("Die neue Version ließ sich nicht starten. Es bleibt bei der bisherigen.", "The new version could not be started. The current one stays."));
            }
            lock (_l) { _m.Version = _m.Page = null; if (!_m.Unpacked.Contains(AppContext.BaseDirectory)) _m.Unpacked.Add(AppContext.BaseDirectory); }
            Paths.Write(FileName, _m);
        }
        catch (Exception e)
        {
            // The checked download is still good when the running EXE could not be moved.
            Set(File.Exists(New) ? "ready" : "found");
            if (e is IOException or UnauthorizedAccessException) throw new FlowException(L.T("Die EXE ließ sich nicht ersetzen. ", "The EXE could not be replaced. ") + Runner.Describe(e), e);
            throw;
        }
    }
    /// <summary>A write-protected EXE takes its protection along when it is renamed, and Windows does not delete such a file.</summary>
    static void Remove(string f) { if (File.Exists(f)) File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
    /// <summary>Virus scanners hold a new file for a moment.</summary>
    static async Task Patient(Action a)
    {
        for (var i = 0; ; i++)
            try { a(); return; }
            catch (Exception e) when (i < 15 && (e is IOException or UnauthorizedAccessException)) { await Task.Delay(200); }
    }

    static string Signal(int pid) => @"Local\AblaufPilot-update-" + pid;
    /// <summary>Starts the new version, which reports back and then waits for this one to end.</summary>
    public static async Task<bool> Launch(string exe, bool tray)
    {
        using var up = new EventWaitHandle(false, EventResetMode.ManualReset, Signal(Environment.ProcessId));
        var i = new ProcessStartInfo(exe, $"--after {Environment.ProcessId}{(tray ? " --tray" : "")}") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        i.Environment["DOTNET_DISABLE_GUI_ERRORS"] = "1"; // a broken EXE ends instead of asking
        using var p = Process.Start(i)!;
        // Unpacking takes a while on a slow drive.
        for (var t = Stopwatch.StartNew(); t.Elapsed < TimeSpan.FromMinutes(3); await Task.Delay(100))
        {
            if (up.WaitOne(0)) return true;
            if (p.HasExited) return false;
        }
        p.Kill(); await p.WaitForExitAsync();
        return false;
    }
    /// <summary>The other side of Launch: this is the new version.</summary>
    public static void TakeOver(int pid)
    {
        Environment.SetEnvironmentVariable("DOTNET_DISABLE_GUI_ERRORS", null); // not for programs that flows start
        if (EventWaitHandle.TryOpenExisting(Signal(pid), out var up)) using (up) up.Set();
        try { using var p = Process.GetProcessById(pid); if (p.ProcessName.Length > 0) p.WaitForExit(60000); } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
    }

    /// <summary>Removes what the previous version left behind. What is still in use waits for the next hour.</summary>
    void Clean() => Clean(Path.Combine(Path.GetTempPath(), ".net"));
    internal void Clean(string temp)
    {
        lock (_l) if (!_can || _stage is not ("idle" or "found")) return; // later stages need these files
        foreach (var f in new[] { Old, New }) try { Remove(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (_m.Unpacked.Count == 0) return;
        var left = _m.Unpacked.Where(d => !Gone(d, temp)).ToList();
        lock (_l) _m.Unpacked = left;
        Paths.Write(FileName, _m);
    }
    /// <summary>Deletes only %TEMP%\.net\name\id, and never the folder this program runs from.</summary>
    static bool Gone(string folder, string temp)
    {
        try
        {
            var d = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            if (!Path.TrimEndingDirectorySeparator(Path.GetFullPath(temp)).Equals(Path.GetDirectoryName(Path.GetDirectoryName(d)), StringComparison.OrdinalIgnoreCase)) return true;
            if (d.Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase) || !Directory.Exists(d)) return true;
            // Renaming fails while any program runs from there, so nothing is half deleted.
            var aside = d + ".alt";
            Directory.Move(d, aside);
            Directory.Delete(aside, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        catch (Exception e) when (e is ArgumentException or NotSupportedException) { return true; }
    }
}
