using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Cronos;

namespace AblaufPilot.App;

public sealed class Trigger
{
    public string Id { get; set => field = value ?? Step.NewId(); } = Step.NewId();
    public string Flow { get; set => field = value ?? ""; } = "";
    public string Kind { get; set => field = value ?? "schedule"; } = "schedule"; // schedule | file | hotkey | start
    public bool Enabled { get; set; } = true;
    public string Cron { get; set => field = value ?? ""; } = "0 8 * * 1-5";
    public string Folder { get; set => field = value ?? ""; } = "";
    public string Pattern { get; set => field = value ?? ""; } = "*.*";
    public bool Changed { get; set; } // also when an existing file changes, not only for new ones
    public string Hotkey { get; set => field = value ?? ""; } = "";
}

public sealed record TriggerInfo(Trigger Trigger, DateTimeOffset? Next, string? Problem);

/// <summary>One line per finished run, newest 500 are kept. Reason: "@manual", "@cli", "@hotkey", "@start", "@schedule", the file that triggered the run or the agent that started it.</summary>
public sealed record Past(string Flow, DateTime At, double Ms, string State, string? Error, string? ErrorStep, string Reason);
public static class History
{
    const string FileName = "history.json";
    static readonly Lock Gate = new();
    public static List<Past> All() { lock (Gate) return Load(); }
    static List<Past> Load() => [.. Paths.Read<List<Past?>>(FileName).OfType<Past>().Where(p => p is { Flow: not null, State: not null, Reason: not null })];
    public static void Add(Past p)
    {
        // An error may quote a whole web page or file. The full text stands in the log of the run.
        if (p.Error is { Length: > 2000 } all) p = p with { Error = all[..2000] + "…" };
        lock (Gate)
        {
            // The command line writes the same file, several programs at once when tasks start at the same time.
            using var other = new Mutex(false, @"Local\" + AgentHost.PipeName + "-history");
            bool mine; try { mine = other.WaitOne(5000); } catch (AbandonedMutexException) { mine = true; }
            // A run must not fail because of its history. Backups and virus scanners hold the file only for a moment.
            for (var i = 0; i < 5; i++)
                try
                {
                    var l = Load();
                    l.Insert(0, p);
                    if (l.Count > 500) l.RemoveRange(500, l.Count - 500);
                    Paths.Write(FileName, l);
                    break;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
            if (mine) other.ReleaseMutex();
        }
    }
}

/// <summary>
/// Starts flows by schedule, new files, hotkey or with the app. Works while AblaufPilot runs, if only in the tray.
/// Everything goes through one queue, because two flows would fight for mouse and windows.
/// </summary>
public sealed class Triggers : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(nint h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint how, uint flags, nint template);
    [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, [Out] uint[] info);
    const string FileName = "triggers.json";
    const int StopKey = 1;

    readonly Runs _runs;
    readonly Action<string, bool> _tell;
    readonly System.Windows.Interop.HwndSource _keys;
    readonly CancellationTokenSource _end = new();
    readonly BlockingCollection<(Trigger T, string Reason, string? File)> _queue = [];
    readonly ConcurrentDictionary<string, byte> _waiting = new();
    readonly Dictionary<string, string> _problems = [];
    readonly Dictionary<string, FileSystemWatcher> _watch = []; // by trigger id
    readonly Dictionary<string, (uint, uint, uint)?> _place = [];
    readonly Dictionary<int, Trigger> _hot = [];
    readonly Lock _l = new();
    readonly Dictionary<string, DateTimeOffset> _next = [];
    readonly Func<(DateTimeOffset At, TimeZoneInfo Zone)> _clock;
    List<Trigger> _all = [.. Paths.Read<List<Trigger?>>(FileName).OfType<Trigger>()];

    /// <param name="tell">message for the user, true when it is a problem</param>
    /// <param name="clock">another clock for the schedules</param>
    public Triggers(Runs runs, Action<string, bool> tell, Func<(DateTimeOffset At, TimeZoneInfo Zone)>? clock = null)
    {
        _runs = runs; _tell = tell; _clock = clock ?? (() => (DateTimeOffset.Now, TimeZoneInfo.Local));
        _keys = new(new System.Windows.Interop.HwndSourceParameters("AblaufPilotKeys") { ParentWindow = -3, WindowStyle = 0 });
        _keys.AddHook((nint _, int msg, nint w, nint _, ref bool done) =>
        {
            if (msg != 0x312) return 0;
            done = true;
            if (w == StopKey) _runs.Stop();
            else if (_hot.TryGetValue((int)w, out var t)) Queue(t, "@hotkey");
            return 0;
        });
        // A flow that moves the mouse has to be stoppable without the mouse.
        // By the time this runs, the next flow may have started already.
        _runs.Changed += _ => _keys.Dispatcher.BeginInvoke(() => { if (_runs.Busy) RegisterHotKey(_keys.Handle, StopKey, 0x4006, 0x7B); else UnregisterHotKey(_keys.Handle, StopKey); });
        Apply();
        _ = Task.Run(Clock);
        _ = Task.Run(Rewatch);
        _ = Task.Factory.StartNew(Work, TaskCreationOptions.LongRunning);
        foreach (var t in _all.Where(t => t.Enabled && t.Kind == "start")) Queue(t, "@start");
    }

    public bool Any { get { lock (_l) return _all.Any(t => t.Enabled && t.Kind != "start"); } }

    public List<TriggerInfo> List()
    {
        lock (_l) return _all.Select(t => t.Enabled && Gone(t) is { } g ? new TriggerInfo(t, null, g) : new(t, t.Enabled && _next.TryGetValue(t.Id, out var n) ? n : null, _problems.GetValueOrDefault(t.Id))).ToList();
    }
    /// <summary>Looked up every time, because a flow can be deleted and come back from the recycle bin.</summary>
    static string? Gone(Trigger t)
    {
        try { return Host.Store.Exists(t.Flow) ? null : L.T("Diesen Flow gibt es nicht mehr.", "This flow no longer exists."); }
        catch (FlowException e) { return e.Message; }
    }

    static CronExpression Cron(string s)
    {
        try { return CronExpression.Parse(s.Trim()); }
        catch (CronFormatException e) when (s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length == 5)
        {
            throw new FlowException(L.T($"Im Zeitplan „{s}“ passt ein Wert nicht. Möglich sind Minute 0–59, Stunde 0–23, Tag 1–31, Monat 1–12 und Wochentag 0–7 (0 und 7 sind Sonntag).", $"A value in the schedule \"{s}\" does not fit. Possible are minute 0–59, hour 0–23, day 1–31, month 1–12 and weekday 0–7 (0 and 7 are Sunday)."), e);
        }
        catch (CronFormatException e) { throw new FlowException(L.T($"Der Zeitplan „{s}“ ist ungültig. Er braucht fünf Felder: Minute Stunde Tag Monat Wochentag.", $"The schedule \"{s}\" is not valid. It needs five fields: minute hour day month weekday."), e); }
    }
    public static IEnumerable<DateTimeOffset> Upcoming(string cron, int n) => Cron(cron).GetOccurrences(DateTimeOffset.Now, DateTimeOffset.Now.AddYears(5), TimeZoneInfo.Local).Take(n);

    /// <param name="old">An F key alone was possible once. It works on, but no other program gets that key.</param>
    static (uint Mod, uint Key) Hotkey(string s, bool old = false)
    {
        uint mod = 0; var key = 0;
        foreach (var k in Native.Combo(s))
            switch (k) { case 0x11: mod |= 2; break; case 0x12: mod |= 1; break; case 0x10: mod |= 4; break; case 0x5B: mod |= 8; break; default: key = key == 0 ? k : -1; break; }
        if (key <= 0 || mod is 0 or 4 && (!old || key is < 0x70 or > 0x87)) throw new FlowException(L.T("Ein Tastenkürzel braucht Strg, Alt oder Win und eine weitere Taste, z. B. Ctrl+Alt+R.", "A hotkey needs Ctrl, Alt or Win and one more key, e.g. Ctrl+Alt+R."));
        if (mod == 6 && key == 0x7B) throw new FlowException(L.T("Strg+Umschalt+F12 stoppt laufende Flows und ist deshalb vergeben.", "Ctrl+Shift+F12 stops running flows and is therefore taken."));
        return (mod | 0x4000, (uint)key);
    }

    /// <summary>Must run on the window thread, hotkeys belong to it.</summary>
    /// <returns>true when the flow got a new variable</returns>
    public bool Set(Trigger t)
    {
        var grown = false;
        Check(t);
        // The flow gets the file as an input, so it needs a place for it.
        if (t.Enabled && t.Kind == "file" && Host.Store.Load(t.Flow) is var f && !f.Variables.Any(v => v.Name.Equals("TriggerFile", StringComparison.OrdinalIgnoreCase)))
        {
            f.Variables.Add(new() { Name = "TriggerFile", Description = L.T("Pfad der Datei, die den Flow ausgelöst hat", "Path of the file that started the flow") });
            Host.Store.Save(f); grown = true;
        }
        lock (_l) { var i = _all.FindIndex(x => x.Id == t.Id); if (i < 0) _all.Add(t); else _all[i] = t; }
        Save();
        return grown;
    }
    public static void Check(Trigger t)
    {
        if (!t.Enabled) return; // switching off must always work, also when the folder or the flow is gone
        if (!Host.Store.Exists(t.Flow)) throw new FlowException(L.T("Bitte einen Flow wählen.", "Please choose a flow."));
        if (t.Kind == "schedule" && Cron(t.Cron).GetNextOccurrence(DateTimeOffset.Now, TimeZoneInfo.Local) is null) throw new FlowException(L.T($"Der Zeitplan „{t.Cron}“ trifft nie zu. Bitte Tag und Monat prüfen.", $"The schedule \"{t.Cron}\" never comes true. Please check day and month."));
        if (t.Kind == "hotkey") Hotkey(t.Hotkey);
        if (t.Kind == "file" && Hopeless(t.Pattern) is { } why) throw new FlowException(why);
        if (t.Kind == "file" && !Directory.Exists(t.Folder)) throw new FlowException(L.T($"Den Ordner „{t.Folder}“ gibt es nicht.", $"The folder \"{t.Folder}\" does not exist."));
    }
    public void Remove(string id) { lock (_l) _all.RemoveAll(t => t.Id == id); Save(); }
    public void Renamed(string from, string to) { lock (_l) foreach (var t in _all.Where(t => t.Flow.Equals(from, StringComparison.OrdinalIgnoreCase))) t.Flow = to; Save(); }
    void Save() { lock (_l) Paths.Write(FileName, _all); Apply(); }

    void Apply()
    {
        foreach (var id in _hot.Keys) UnregisterHotKey(_keys.Handle, id);
        Unwatch();
        lock (_l)
        {
            _hot.Clear(); _problems.Clear(); _next.Clear();
            var n = 10; var (now, zone) = _clock();
            foreach (var t in _all.Where(t => t.Enabled))
                try
                {
                    if (t.Kind == "schedule" && Cron(t.Cron).GetNextOccurrence(now, zone) is { } at) _next[t.Id] = at;
                    else if (t.Kind == "hotkey")
                    {
                        var (mod, key) = Hotkey(t.Hotkey, true);
                        if (_hot.Values.FirstOrDefault(x => Hotkey(x.Hotkey, true) == (mod, key)) is { } mine) throw new FlowException(L.T($"Dieses Tastenkürzel startet schon „{mine.Flow}“.", $"This hotkey already starts \"{mine.Flow}\"."));
                        if (!RegisterHotKey(_keys.Handle, ++n, mod, key)) throw new FlowException(L.T("Dieses Tastenkürzel benutzt schon ein anderes Programm.", "Another program already uses this hotkey."));
                        _hot[n] = t;
                        if ((mod & 0xB) == 0) _problems[t.Id] = L.T("Das funktioniert weiter, aber andere Programme bekommen diese Taste nicht mehr. Besser ist eine Kombination mit Strg, Alt oder Win.", "This still works, but other programs no longer get this key. A combination with Ctrl, Alt or Win is better.");
                    }
                    else if (t.Kind == "file") { Watch(t); if (Hopeless(t.Pattern) is { } why) _problems[t.Id] = why; }
                }
                catch (Exception e) when (e is FlowException or ArgumentException or IOException or UnauthorizedAccessException) { _problems[t.Id] = t.Kind == "file" ? Trouble(t.Folder, e) : e.Message; }
        }
    }

    void Unwatch() { List<FileSystemWatcher> l; lock (_l) { l = [.. _watch.Values]; _watch.Clear(); } foreach (var w in l) w.Dispose(); }
    /// <summary>Which folder it really is, whatever its name. Null when that cannot be said.</summary>
    static (uint, uint, uint)? Place(string folder)
    {
        using var h = CreateFileW(folder, 0, 7, 0, 3, 0x02000000, 0);
        var i = new uint[13]; // BY_HANDLE_FILE_INFORMATION: 7 is the drive, 11 and 12 the number of the folder there
        return !h.IsInvalid && GetFileInformationByHandle(h, i) && (i[11] | i[12]) != 0 ? (i[7], i[11], i[12]) : null;
    }
    /// <summary>A stick, network drive or folder that was gone may be back. A watcher follows a renamed folder, so a new one of the old name needs a new watcher.</summary>
    async Task Rewatch()
    {
        while (!_end.IsCancellationRequested)
        {
            await Task.Delay(5000);
            List<(Trigger, FileSystemWatcher?, (uint, uint, uint)?)> l; lock (_l) l = [.. _all.Where(t => t.Enabled && t.Kind == "file").Select(t => (t, _watch.GetValueOrDefault(t.Id), _place.GetValueOrDefault(t.Id)))];
            foreach (var (t, w, place) in l)
                try
                {
                    // Asking for a lost network drive takes long, so nothing else waits for it.
                    if (!Directory.Exists(t.Folder)) { if (w is not null) Lose(t, w, Trouble(t.Folder, new DirectoryNotFoundException())); continue; }
                    if (w is not null && (place is null || Place(t.Folder) is not { } now || now == place)) continue;
                    lock (_l)
                    {
                        if (_end.IsCancellationRequested || Now(t) is null || _watch.GetValueOrDefault(t.Id) != w) continue;
                        Watch(t); if (w is null) _problems.Remove(t.Id);
                    }
                    w?.Dispose();
                }
                catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { /* stays shown as a problem, the next round tries again */ }
        }
    }
    /// <summary>Windows says "access denied" for a folder that was deleted, .NET only speaks English.</summary>
    static string Trouble(string folder, Exception e) =>
        e is System.ComponentModel.Win32Exception { NativeErrorCode: 5 } || !Directory.Exists(folder) ? L.T($"Den Ordner „{folder}“ gibt es gerade nicht. Sobald er wieder da ist, geht es weiter.", $"The folder \"{folder}\" is not there right now. As soon as it is back, this goes on.")
        : e is FileNotFoundException or UnauthorizedAccessException ? L.T($"AblaufPilot darf den Ordner „{folder}“ nicht lesen.", $"AblaufPilot is not allowed to read the folder \"{folder}\".") : e.Message;
    void Watch(Trigger t)
    {
        var w = new FileSystemWatcher(t.Folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
        foreach (var p in Patterns(t.Pattern)) w.Filters.Add(p);
        // Many programs save into a second file and put it in the place of the old one. That is a change, not a new file.
        // Firefox, however, keeps the place for a download with an empty file.
        var gone = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase); var empty = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        void Left(string path)
        {
            foreach (var x in gone) if (Environment.TickCount64 - x.Value > 500) gone.TryRemove(x);
            if (!empty.TryRemove(path, out byte _)) gone[path] = Environment.TickCount64;
        }
        bool Replaced(string path) => gone.TryRemove(path, out var at) && Environment.TickCount64 - at <= 500;
        void Hit(string path) { if (Scratch(Path.GetFileName(path)) && !w.Filters.Any(f => f.StartsWith('~')) || !_waiting.TryAdd(t.Id + path, 0)) return; _ = Task.Run(async () => { if (await Ready(t, path) is { } size) { if (size == 0) empty[path] = 0; Queue(t, Path.GetFileName(path), path); } else _waiting.TryRemove(t.Id + path, out byte _); }); }
        w.Created += (_, e) => Hit(e.FullPath);
        w.Deleted += (_, e) => Left(e.FullPath);
        // Windows also reports files that only fitted under their old name.
        w.Renamed += (_, e) => { Left(e.OldFullPath); if ((w.Filters.Count == 0 || w.Filters.Any(f => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(f, Path.GetFileName(e.FullPath)))) && (!Replaced(e.FullPath) || t.Changed)) Hit(e.FullPath); };
        if (t.Changed) w.Changed += (_, e) => Hit(e.FullPath);
        w.Error += (_, e) =>
        {
            // Too many files at once: Windows has dropped some, but goes on reporting.
            if (e.GetException() is InternalBufferOverflowException) { _tell(t.Flow + ": " + L.T("Es kamen so viele Dateien auf einmal, dass Windows nicht alle gemeldet hat.", "So many files came at once that Windows did not report all of them."), true); return; }
            Lose(t, w, Trouble(t.Folder, e.GetException()));
        };
        w.EnableRaisingEvents = true;
        _watch[t.Id] = w; _place[t.Id] = Place(t.Folder);
    }
    static string[] Patterns(string s) => s.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    /// <summary>Why no file will ever fit, or null.</summary>
    static string? Hopeless(string pattern)
    {
        if (pattern.Split(',', StringSplitOptions.TrimEntries) is { Length: > 1 } l && l.All(p => p.StartsWith("*."))) return L.T("Mehrere Muster trennst du mit einem Semikolon, z. B. *.pdf;*.docx.", "Separate several patterns with a semicolon, e.g. *.pdf;*.docx.");
        foreach (var p in Patterns(pattern))
            if (p.IndexOfAny(['\\', '/', ':', '"', '<', '>', '|']) >= 0) return L.T($"Das Muster „{p}“ passt auf keinen Dateinamen. Es darf keinen Ordner enthalten, Unterordner werden nicht beobachtet.", $"The pattern \"{p}\" fits no file name. It must not contain a folder, subfolders are not watched.");
            else if (System.Text.RegularExpressions.Regex.IsMatch(p, @"^\.?[A-Za-z0-9]{3,4}$")) return L.T($"„{p}“ passt nur auf eine Datei, die genau so heißt. Meinst du *.{p.TrimStart('.')}?", $"\"{p}\" only fits a file with exactly this name. Do you mean *.{p.TrimStart('.')}?");
        return null;
    }
    /// <summary>What Office puts next to a document: while it is open, and for a moment while Word saves. Only a pattern that begins with ~ means them.</summary>
    static bool Scratch(string name) => name.StartsWith("~$") || name.StartsWith("~WR", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
    void Lose(Trigger t, FileSystemWatcher w, string why)
    {
        lock (_l) { if (_watch.GetValueOrDefault(t.Id) != w) return; _watch.Remove(t.Id); _problems[t.Id] = why; }
        w.Dispose(); _tell(t.Flow + ": " + why, true);
    }
    /// <summary>The trigger as it is now, null when it is gone, paused or meant for something else by now.</summary>
    Trigger? Now(Trigger t) { lock (_l) return _all.Find(x => x.Id == t.Id && x.Enabled && x.Kind == t.Kind && (t.Kind != "file" || x.Folder == t.Folder && x.Pattern == t.Pattern)); }
    /// <summary>A copied file appears long before it is complete, so wait until nobody writes to it. Its size, or null when there is nothing to wait for.</summary>
    async Task<long?> Ready(Trigger t, string path)
    {
        // Large files take their time, so only the end of the trigger or of the file ends the waiting.
        for (var i = 0; !_end.IsCancellationRequested; i++)
        {
            await Task.Delay(i == 0 ? 300 : i < 600 ? 500 : 2000);
            if (Now(t) is null) return null;
            if (!File.Exists(path)) return null;
            try { using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); return s.Length; }
            catch (IOException) { } catch (UnauthorizedAccessException) { return null; }
        }
        return null;
    }

    async Task Clock()
    {
        var (last, home) = _clock(); var n = 0;
        while (!_end.IsCancellationRequested)
        {
            await Task.Delay(500);
            if (++n % 20 == 0) TimeZoneInfo.ClearCachedData(); // otherwise .NET keeps the time zone of the start
            var (now, zone) = _clock();
            // Set back, the clock reaches the time that was planned much too late. The few seconds Windows corrects must not start a flow twice.
            var moved = last - now >= TimeSpan.FromMinutes(1) || !zone.Equals(home); last = now; home = zone;
            lock (_l)
                foreach (var t in _all.Where(t => t.Enabled && t.Kind == "schedule"))
                {
                    if (!_next.TryGetValue(t.Id, out var at) || at > now) { if (moved && Cron(t.Cron).GetNextOccurrence(now, zone) is { } sooner) _next[t.Id] = sooner; continue; }
                    if (Cron(t.Cron).GetNextOccurrence(now, zone) is { } nx) _next[t.Id] = nx; else _next.Remove(t.Id);
                    // After standby a run from hours ago would come as a surprise.
                    if (now - at < TimeSpan.FromMinutes(5)) Queue(t, "@schedule");
                    else History.Add(new(t.Flow, at.LocalDateTime, 0, "missed", null, null, "@schedule"));
                }
        }
    }

    void Queue(Trigger t, string reason, string? file = null)
    {
        if (Gone(t) is not null) { _waiting.TryRemove(t.Id + file, out byte _); return; } // the list of triggers says why
        // The same trigger waits only once, new files each count.
        if (file is null && !_waiting.TryAdd(t.Id, 0)) return;
        if (!_queue.IsAddingCompleted) _queue.Add((t, reason, file));
    }
    async Task Work()
    {
        try
        {
            foreach (var (t, reason, file) in _queue.GetConsumingEnumerable(_end.Token))
            {
                var o = new RunOptions(); var at = DateTime.Now;
                if (file is not null) o.Inputs["TriggerFile"] = file;
                Task? run = null;
                try
                {
                    // Waiting for another flow takes time, the trigger may be gone or changed by now.
                    while (Now(t) is { } now && (run = _runs.TryStart(now.Flow, o, reason)) is null) await Task.Delay(200, _end.Token);
                    _waiting.TryRemove(t.Id + file, out byte _);
                    if (run is not null) await run;
                }
                catch (Exception e) when (e is not OperationCanceledException) 
                {
                    _waiting.TryRemove(t.Id + file, out byte _);
                    // A run that began writes its own entry.
                    if (run is null) History.Add(new(t.Flow, at, 0, "failed", Runner.Describe(e), null, reason));
                    _tell(t.Flow + ": " + Runner.Describe(e), true);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Dispose() { _end.Cancel(); Unwatch(); foreach (var id in _hot.Keys) UnregisterHotKey(_keys.Handle, id); _keys.Dispose(); }
}
