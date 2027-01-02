using System.Diagnostics;
using System.Text.Json;
using Microsoft.Playwright;

namespace AblaufPilot.Actions;

/// <summary>
/// Edge and Chrome are started as normal programs with their own AblaufPilot profile and driven through the
/// DevTools protocol. So they stay open after the run, keep logins and can be attached to again.
/// </summary>
public sealed class BrowserRef : IProps, IAsyncDisposable
{
    static readonly SemaphoreSlim Gate = new(1);
    static IPlaywright? _pw;
    public required IBrowser Browser { get; init; }
    public required IPage Page { get; set; }
    Process? _owned;
    string? _tempProfile;
    /// <summary>Edge or Chrome, and where its profile lies.</summary>
    internal (string Kind, string Profile) At { get; init; }
    bool _done;
    /// <summary>How often a starting browser is asked, every 200 ms.</summary>
    internal static int Tries = 150;

    public string Kind => "Browser";
    public IReadOnlyDictionary<string, object?> Props => new Obj { ["Url"] = Page.Url, ["Title"] = Page.IsClosed ? "" : Page.TitleAsync().GetAwaiter().GetResult(), ["TabCount"] = (double)Page.Context.Pages.Count };
    public override string ToString() => Page.Url;

    static async Task<IPlaywright> Pw()
    {
        await Gate.WaitAsync();
        try { return _pw ??= await Playwright.CreateAsync(); } finally { Gate.Release(); }
    }

    static string Exe(string kind)
    {
        string[] roots = [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)];
        var rel = kind == "chrome" ? @"Google\Chrome\Application\chrome.exe" : @"Microsoft\Edge\Application\msedge.exe";
        var name = kind == "chrome" ? "Google Chrome" : "Microsoft Edge";
        return roots.Select(r => Path.Combine(r, rel)).FirstOrDefault(File.Exists) ?? throw new FlowException(L.T($"{name} ist nicht installiert.", $"{name} is not installed."));
    }

    static string Profile(string kind) => Path.Combine(Home.Data, "browser", kind);

    internal static async Task<IBrowser?> TryConnect(string profile)
    {
        var f = Path.Combine(profile, "DevToolsActivePort");
        if (!File.Exists(f)) return null;
        try
        {
            string[] lines;
            using (var s = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) lines = (await s.ReadToEndAsync()).Split('\n');
            return lines.Length < 2 ? null : await (await Pw()).Chromium.ConnectOverCDPAsync($"ws://127.0.0.1:{lines[0].Trim()}{lines[1].Trim()}", new() { Timeout = 5000, IsLocal = true /* else uploads end at 50 MB */ });
        }
        catch (Exception e) when (e is PlaywrightException or IOException or TimeoutException) { return null; }
    }

    // By profile, because every connection to a browser hears the same question.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Accepts = new();
    /// <summary>Questions of web pages are confirmed or declined, or as before with "keep". Without an answer they are left to whoever listens.</summary>
    static void Answer(IBrowser b, string profile, string? how)
    {
        if (how is null) return;
        if (how != "keep") Accepts[profile] = how == "accept";
        b.Contexts[0].Dialog += async (_, d) =>
        {
            try { if (Accepts.GetValueOrDefault(profile) || d.Type == "beforeunload") await d.AcceptAsync(d.Type == "prompt" ? d.DefaultValue : null); else await d.DismissAsync(); }
            catch (PlaywrightException) { /* another connection was faster */ }
        };
    }
    // Tabs that were there when the connection was made or that a step has used. All others are new.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, object> Used = [];
    internal static void Use(params IEnumerable<IPage> pages) { foreach (var p in pages) Used.AddOrUpdate(p, p); }
    public static async Task<BrowserRef> Launch(string kind, string url, bool headless, bool maximized, CancellationToken ct, string? questions = null)
    {
        var exe = Exe(kind);
        var temp = headless ? Path.Combine(Path.GetTempPath(), "AblaufPilot-" + Guid.NewGuid().ToString("N")) : null;
        var profile = temp ?? Profile(kind);
        Directory.CreateDirectory(profile);
        Process? proc = null;
        BrowserRef res;
        try
        {
            var browser = headless ? null : await TryConnect(profile).WaitAsync(ct);
            var fresh = browser is null;
            if (browser is null)
            {
                var port = Path.Combine(profile, "DevToolsActivePort");
                try { File.Delete(port); } catch (IOException) { }
                Accepts.TryRemove(profile, out _);
                var psi = new ProcessStartInfo(exe) { UseShellExecute = true /* else it writes its messages into our console */ };
                foreach (var a in new[] { "--remote-debugging-port=0", "--user-data-dir=" + profile, "--no-first-run", "--no-default-browser-check", "--disable-back-forward-cache" /* a page from it never reports that it has loaded */ }) psi.ArgumentList.Add(a);
                if (headless) psi.ArgumentList.Add("--headless=new");
                if (maximized) psi.ArgumentList.Add("--start-maximized");
                psi.ArgumentList.Add("about:blank");
                proc = Process.Start(psi)!;
                for (var i = 0; i < Tries && browser is null; i++) { await Task.Delay(200, ct); if (File.Exists(port)) browser = await TryConnect(profile).WaitAsync(ct); }
                if (browser is null) throw new FlowException(L.T("Der Browser hat nicht rechtzeitig geantwortet.", "The browser did not respond in time."));
            }
            var ctx = browser.Contexts[0]; Answer(browser, profile, questions);
            var page = fresh && ctx.Pages.Count > 0 ? ctx.Pages[0] : await ctx.NewPageAsync().WaitAsync(ct);
            Use(ctx.Pages);
            res = new() { Browser = browser, Page = page, _owned = headless ? proc : null, _tempProfile = temp, At = (kind, profile) };
            if (!headless) await page.BringToFrontAsync();
        }
        catch when (temp is not null) { await End(proc, temp); throw; }
        if (url.Length > 0) try { await res.Go(url, 60, ct); } catch { await res.DisposeAsync(); throw; }
        return res;
    }

    /// <param name="own">the browsers this flow already uses. Their tabs come first.</param>
    /// <param name="fresh">only a tab that no step has used yet, the last one opened first</param>
    public static async Task<BrowserRef> Attach(string kind, string match, string? questions = null, IEnumerable<BrowserRef>? own = null, bool fresh = false)
    {
        var all = (own ?? []).Where(o => o.At.Kind == kind && o.Browser.IsConnected).DistinctBy(o => o.Browser).Select(o => (B: o.Browser, o.At)).ToList(); var mine = all.Count;
        var other = all.Any(x => x.At.Profile == Profile(kind)) ? null : await TryConnect(Profile(kind));
        if (other is not null) { Answer(other, Profile(kind), questions is null ? null : "keep"); all.Insert(match.Length == 0 ? 0 : mine, (other, (kind, Profile(kind)))); }
        if (all.Count == 0) throw new FlowException(L.T("Es läuft kein von AblaufPilot gestarteter Browser.", "No browser started by AblaufPilot is running."));
        // A tab that was just opened needs a moment, and one of this flow is worth a wait before the same one elsewhere counts.
        IPage? last = null;
        for (var i = 0; i < (match.Length == 0 && !fresh ? 1 : 50); i++, await Task.Delay(200))
        {
            var tabs = all.Take((match.Length > 0 || fresh) && mine > 0 && i < 5 ? mine : all.Count).SelectMany(x => (fresh ? x.B.Contexts.SelectMany(c => c.Pages).Where(p => !Used.TryGetValue(p, out _)).Reverse() : x.B.Contexts.SelectMany(c => c.Pages)).Select(p => (x.B, x.At, p))).ToList();
            if (fresh && i < 25 && tabs.Count > 0 && tabs[0].p.Url is "" or "about:blank") continue; // it only just opens
            foreach (var (b, at, p) in tabs)
                try { if (match.Length == 0 || p.Url.Contains(match, StringComparison.OrdinalIgnoreCase) || (await p.TitleAsync()).Contains(match, StringComparison.OrdinalIgnoreCase))
                    {
                        if (fresh && p != last) { last = p; break; } // the next one may be about to open
                        // The address is there before the page is. A page that never gets ready is taken as it is.
                        // Until then the tab still holds the empty page it began with, and that one is ready all along.
                        for (var end = Environment.TickCount64 + 10000; end - Environment.TickCount64 is > 0 and var left; await Task.Delay(50))
                            try { if (await p.EvaluateAsync<string>("() => document.readyState === 'loading' ? '' : location.href").WaitAsync(TimeSpan.FromMilliseconds(left)) == p.Url) break; }
                            catch (PlaywrightException) when (!p.IsClosed) { } catch (System.TimeoutException) { }
                        if (other is not null && b != other) await other.CloseAsync();
                        if (b == other) Use(b.Contexts.SelectMany(c => c.Pages)); else Use(p);
                        if (questions is "accept" or "dismiss") Accepts[at.Profile] = questions == "accept";
                        return new() { Browser = b, Page = p, At = at };
                    }
                }
                catch (PlaywrightException) { /* the tab is just loading or closing */ }
        }
        if (other is not null) await other.CloseAsync();
        throw new FlowException(!fresh ? L.T($"Kein Tab passt auf „{match}“.", $"No tab matches \"{match}\".") : match.Length == 0 ? L.T("Es hat sich kein neuer Tab geöffnet.", "No new tab has opened.") : L.T($"Kein neuer Tab passt auf „{match}“.", $"No new tab matches \"{match}\"."));
    }

    /// <summary>Another address may also follow later, as in "x.de/login?to=https://y.de".</summary>
    internal static bool HasScheme(string u) => System.Text.RegularExpressions.Regex.IsMatch(u, @"^[A-Za-z][A-Za-z0-9+.-]*://");
    public static string Url(string u, string? dir = null) => (u = u.Trim()).Length > 0 && dir is not null && !HasScheme(u) && Path.GetFullPath(u, dir) is var near && File.Exists(near) ? new Uri(near).AbsoluteUri : HasScheme(u) || u.StartsWith("about:") || u.StartsWith("data:") ? u : File.Exists(u) ? new Uri(Path.GetFullPath(u)).AbsoluteUri : (u.StartsWith("localhost") || u.StartsWith("127.") ? "http://" : "https://") + u;
    public async Task Go(string url, double secs, CancellationToken ct) => await Page.GotoAsync(Url(url), new() { Timeout = (float)(secs * 1000), WaitUntil = WaitUntilState.Load }).WaitAsync(ct);

    public async Task Close()
    {
        if (_done) return;
        if (_owned is null) try { var s = await Browser.NewBrowserCDPSessionAsync(); await s.SendAsync("Browser.close"); } catch (PlaywrightException) { }
        await DisposeAsync();
    }
    /// <summary>Only disconnects from a visible browser; an invisible one is ended, nobody else could.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_done) return;
        _done = true;
        try { await Browser.CloseAsync(); } catch (PlaywrightException) { }
        if (_owned is not null) await End(_owned, _tempProfile!);
    }
    /// <summary>Ends an invisible browser and removes its profile.</summary>
    static async Task End(Process? p, string profile)
    {
        try { p?.Kill(true); using var t = new CancellationTokenSource(5000); if (p is not null) await p.WaitForExitAsync(t.Token); } catch (Exception e) when (e is InvalidOperationException or OperationCanceledException or System.ComponentModel.Win32Exception or AggregateException) { }
        for (var i = 0; i < 50 /* a busy PC needs a while to let go of the files */ && Directory.Exists(profile); i++) try { Directory.Delete(profile, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(200); }
    }
}

/// <summary>A stopped flow does not wait for the browser that is just starting. So the end of the run does, and closes it.</summary>
sealed class Starting(Task<BrowserRef> start) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        BrowserRef b;
        try { b = await start; } catch (Exception) { return; /* the step reported it, and Launch has cleaned up */ }
        await b.DisposeAsync();
    }
}

static class BrowserActions
{
    internal static readonly string[] Kinds = ["edge|Microsoft Edge|Microsoft Edge", "chrome|Google Chrome|Google Chrome"];
    internal static ActionDef Questions(this ActionDef a, params string[] first) => a.Enum("questions", "Rückfragen der Seite („Sicher?“)", "Questions of the page (\"Sure?\")", [.. first, "dismiss|Ablehnen|Decline", "accept|Bestätigen|Confirm"]);
    internal static ActionDef B(this ActionDef a) => a.Text("browser", "Browser", "Browser", true, "%Browser%");
    static ActionDef El(this ActionDef a) => a.P("element", "element", "Web-Element", "Web element", true).Num("timeout", "Höchstens warten (s)", "Wait at most (s)", "30");
    internal static IPage Page(Ctx c)
    {
        var p = c.Handle<BrowserRef>("browser").Page;
        return !p.IsClosed ? p : throw new FlowException(L.T("Der Tab wurde geschlossen.", "The tab was closed."));
    }
    internal static string Sel(Ctx c)
    {
        var e = c.Runner.Element(c.Text("element"));
        if (e.Kind == "sap") throw new FlowException(L.T($"„{e.Name}“ ist ein Feld der SAP GUI. Dafür die Aktionen unter „SAP GUI“ verwenden.", $"\"{e.Name}\" is a field of SAP GUI. Use the actions under \"SAP GUI\" for it."));
        return e.Kind != "desktop" ? e.Selector : throw new FlowException(L.T($"„{e.Name}“ ist ein Desktop-Element. Dafür die UI-Automation verwenden.", $"\"{e.Name}\" is a desktop element. Use UI automation for it."));
    }
    /// <summary>The first frame that contains the element. Embedded pages are searched too.</summary>
    static async Task<IFrame?> Seek(Ctx c, string sel)
    {
        foreach (var f in Page(c).Frames)
            try { if (await f.Locator(sel).CountAsync() > 0) return f; }
            catch (PlaywrightException) when (f.IsDetached || f != Page(c).MainFrame) { /* the embedded page just changed */ }
        return null;
    }
    static async Task<IFrame> In(Ctx c, string sel)
    {
        IFrame? f = null;
        return await c.Until(async () => (f = await Seek(c, sel)) is not null, Ms(c) / 1000, 100) ? f! : throw new TimeoutException();
    }
    static async Task<ILocator> Loc(Ctx c) { var s = Sel(c); return (await In(c, s)).Locator(s).First; }
    /// <summary>A web address, or a file of this PC. A relative one lies in the folder of the flow.</summary>
    static string Url(Ctx c) => c.Text("url").Trim() is { Length: > 0 } u ? BrowserRef.Url(u, c.Runner.Host.FlowDir(c.Runner.Flow.Name)) : "";
    internal static float Ms(Ctx c) => c.Template("timeout") is { Length: > 0 } ? (float)(Math.Max(0.1, c.Num("timeout")) * 1000) : 30000;

    /// <summary>Many pages hide the real box and draw their own next to its label. Then the label is clicked, as a person would.</summary>
    static async Task Check(Ctx c, bool on)
    {
        var l = await Loc(c);
        if (!await l.IsVisibleAsync() && await l.EvaluateAsync<bool>("(e, on) => { const l = [...e.labels ?? []].find(x => x.getClientRects().length); if (!l || e.disabled) return false; if (e.checked !== on) l.click(); return e.checked === on; }", on)) return;
        // A box may vanish when it is ticked, as in a list of tasks. Then it is done, and the next one that fits stays as it is.
        for (var t0 = Stopwatch.StartNew(); ;)
        {
            float Left() => Math.Max(1, Ms(c) - t0.ElapsedMilliseconds);
            var e = await l.ElementHandleAsync(new() { Timeout = Left() });
            await e.EvaluateAsync("e => { e.__apHit = false; e.addEventListener('click', () => e.__apHit = true, { capture: true, once: true }); }");
            try { await e.SetCheckedAsync(on, new() { Timeout = Left() }); return; }
            catch (Exception x) when (x is PlaywrightException or TimeoutException)
            {
                var (gone, hit) = await e.EvaluateAsync<bool[]>("e => [!e.isConnected, e.__apHit]") is [var g, var h] ? (g, h) : default;
                if (gone && hit) return;
                if (!gone || Left() <= 1) throw;
            }
        }
    }

    /// <summary>Playwright waits for a missing entry until the time is up and then does not say what was missing.</summary>
    internal static async Task Option(string by, List<string> wanted, Func<IEnumerable<SelectOptionValue>, Task> set, Func<string, Task<string[]>> ask)
    {
        try { await set(wanted.Select(x => by switch { "value" => new SelectOptionValue { Value = x }, "index" => new SelectOptionValue { Index = int.Parse(x) }, _ => new SelectOptionValue { Label = x } })); }
        catch (TimeoutException)
        {
            static string Flat(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var all = (await ask("e => [...e.options ?? []].map(o => " + (by == "value" ? "o.value" : "o.label") + ")")).Select(Flat).ToArray();
            if (wanted.FirstOrDefault(x => by == "index" ? int.Parse(x) < 0 || int.Parse(x) >= all.Length : !all.Contains(Flat(x))) is not { } w) throw;
            var has = string.Join(", ", all.Take(20));
            throw new FlowException(by == "index" ? L.T($"Den Eintrag an Position {w} gibt es nicht. Die Liste hat {all.Length}, gezählt ab 0: {has}", $"There is no entry at index {w}. The list has {all.Length}, counted from 0: {has}") : L.T($"Den Eintrag „{w}“ gibt es nicht. Vorhanden: {has}", $"There is no entry \"{w}\". Available: {has}"));
        }
    }

    /// <summary>Some fields only take one spelling and silently stay empty with any other.</summary>
    internal static async Task Put(Ctx c, string type, string t, Func<string, Task> fill, Func<Task<string>> read)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture; var s = t.Trim();
        var shape = type switch { "date" => @"^\d{4}-\d\d-\d\d$", "datetime-local" => @"^\d{4}-\d\d-\d\dT\d\d:\d\d", "time" => @"^\d\d:\d\d", "month" => @"^\d{4}-\d\d$", "week" => @"^\d{4}-W\d\d$", "number" or "range" => @"^-?\d+(\.\d+)?$", "color" => "", _ => null };
        if (shape is null || s.Length == 0) { await fill(t); return; }
        // A text that names only a date has no time, and one that names only a time has no date.
        DateTime Day() => System.Text.RegularExpressions.Regex.IsMatch(s, @"^\d{1,2}(:\d\d){1,2}(\.\d+)?( ?[ap]\.?m\.?)?$|^\d{1,2} ?[ap]\.?m\.?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? throw No() : c.Date("text");
        string Week()
        {
            if (System.Text.RegularExpressions.Regex.Match(s, @"^(?<y>\d{4}) ?([-/ ]|[-/]? ?(KW|W) ?)(?<w>\d\d?)$|^(KW|W)? ?(?<w>\d\d?)\.? ?(KW)? ?[-/ ] ?(?<y>\d{4})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is not { Success: true } m) { var d = Day(); return $"{System.Globalization.ISOWeek.GetYear(d):0000}-W{System.Globalization.ISOWeek.GetWeekOfYear(d):00}"; }
            int y = int.Parse(m.Groups["y"].Value), w = int.Parse(m.Groups["w"].Value); return y > 0 && w >= 1 && w <= System.Globalization.ISOWeek.GetWeeksInYear(y) ? $"{y:0000}-W{w:00}" : throw No();
        }
        if (!System.Text.RegularExpressions.Regex.IsMatch(s, shape)) s = type switch
        {
            "number" or "range" => System.Text.RegularExpressions.Regex.IsMatch(s, @"^-?(\d+|\d{1,3}(\.\d{3})+),\d+$") ? s.Replace(".", "").Replace(',', '.') : c.Num("text").ToString("R", inv), "month" => Day().ToString("yyyy-MM", inv), "date" => Day().ToString("yyyy-MM-dd", inv),
            "time" => c.Date("text") is var d && d.TimeOfDay == default && c.Value("text") is not DateTime && !System.Text.RegularExpressions.Regex.IsMatch(s, @"\d:\d|\d ?[ap]\.?m", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? throw No() : d.ToString("HH:mm", inv),
            "week" => Week(), _ => Day().ToString("yyyy-MM-ddTHH:mm", inv),
        };
        // A slider gives back the number in its shortest spelling.
        if (type == "range" && decimal.TryParse(s, System.Globalization.NumberStyles.Float, inv, out var at)) s = at.ToString("0.############################", inv);
        if (type == "color") s = s.ToLowerInvariant();
        try { await fill(s); } catch (PlaywrightException e) when (e.Message.Contains("Malformed value")) { s = ""; }
        if (s.Length == 0 || await read() is var now && (now.Length == 0 || type is "color" or "range" && now != s))
            throw No();
        FlowException No() => new(type == "color" ? L.T($"Das Farbfeld nimmt „{t}“ nicht an. Farben schreibt man dort wie #ff0000.", $"The colour field does not accept \"{t}\". Colours are written like #ff0000 there.") : L.T($"Das Feld nimmt „{t}“ nicht an.", $"The field does not accept \"{t}\"."));
    }

    /// <summary>Turns Playwright's long log output into one readable sentence.</summary>
    internal static ActionDef Web(this ActionDef a, Func<Ctx, Task> run) => a.Do(async c =>
    {
        try { await run(c).WaitAsync(c.Ct); }
        catch (TimeoutException e) { var n = c.Template("element") is { Length: > 0 } x ? x : c.Template("url"); throw new FlowException(n.Length > 0 ? L.T($"„{n}“ war nicht rechtzeitig bereit.", $"\"{n}\" was not ready in time.") : L.T("Die Seite war nicht rechtzeitig bereit.", "The page was not ready in time."), e); }
        catch (PlaywrightException e) { throw new FlowException(Plain(c, e.Message), e); }
    });
    static string Plain(Ctx c, string m)
    {
        bool Has(params string[] s) => s.Any(x => m.Contains(x, StringComparison.OrdinalIgnoreCase));
        var n = c.Template("element"); var first = System.Text.RegularExpressions.Regex.Replace(m.Split('\n')[0], @"^(\w+\.\w+Async: )?(Error: )?", "");
        if (Has("has been closed", "Target closed", "Browser closed")) return L.T("Der Tab oder der Browser wurde geschlossen.", "The tab or the browser was closed.");
        if (Has("Download is starting")) return L.T("Diese Adresse zeigt keine Seite, sondern lädt eine Datei herunter. Dafür „Aus dem Web herunterladen“ verwenden.", "This address shows no page but downloads a file. Use \"Download from web\" for it.");
        if (System.Text.RegularExpressions.Regex.Match(m, @"net::(ERR_\w+)") is { Success: true } e) return e.Groups[1].Value switch
        {
            "ERR_NAME_NOT_RESOLVED" => L.T("Die Adresse wurde nicht gefunden. Ist sie richtig geschrieben und besteht eine Verbindung?", "The address was not found. Is it spelled correctly and is there a connection?"),
            "ERR_INTERNET_DISCONNECTED" => L.T("Es besteht keine Verbindung zum Internet.", "There is no internet connection."),
            "ERR_FILE_NOT_FOUND" => L.T("Diese Datei gibt es nicht.", "This file does not exist."),
            "ERR_TOO_MANY_REDIRECTS" => L.T("Die Seite leitet immer wieder weiter.", "The page keeps redirecting."),
            var x when x.StartsWith("ERR_CERT") || x.StartsWith("ERR_SSL") => L.T($"Die sichere Verbindung (https) kam nicht zustande ({x}).", $"The secure connection (https) could not be made ({x})."),
            var x => L.T($"Die Seite ist nicht erreichbar ({x}).", $"The page cannot be reached ({x})."),
        };
        if (Has("invalid URL")) return L.T("Das ist keine gültige Webadresse.", "This is not a valid web address.");
        if (Has("Unknown key")) return L.T($"Die Taste „{c.Text("key")}“ gibt es nicht. Beispiele: Enter, Escape, F5, Control+A.", $"There is no key \"{c.Text("key")}\". Examples: Enter, Escape, F5, Control+A.");
        if (n.Length == 0) return first;
        if (Has("is not a valid selector", "Unexpected token", "Unsupported token", "Unexpected end", "while parsing", "Unknown engine")) return L.T($"Der Selektor von „{n}“ oder einer Spalte ist ungültig: ", $"The selector of \"{n}\" or of a column is not valid: ") + first;
        if (Has("input[type=number]")) return L.T($"„{n}“ nimmt nur Zahlen an.", $"\"{n}\" only takes numbers.");
        if (Has("is not a <select>")) return L.T($"„{n}“ ist keine Auswahlliste.", $"\"{n}\" is not a drop-down list.");
        if (Has("Cannot uncheck radio")) return L.T($"Ein Optionsfeld wie „{n}“ lässt sich nicht abwählen. Stattdessen ein anderes auswählen.", $"A radio button such as \"{n}\" cannot be cleared. Select another one instead.");
        if (Has("Not a checkbox")) return L.T($"„{n}“ ist kein Kontrollkästchen oder Optionsfeld.", $"\"{n}\" is not a check box or radio button.");
        if (Has("not an HTMLInputElement", "input[type=file]")) return L.T($"„{n}“ ist kein Feld, das eine Datei annimmt.", $"\"{n}\" is not a field that takes a file.");
        if (Has("Non-multiple file input")) return L.T($"„{n}“ nimmt nur eine einzelne Datei an.", $"\"{n}\" only takes a single file.");
        if (Has("cannot be filled", "not an <input>, <textarea>, <select> or")) return L.T($"„{n}“ ist kein Textfeld.", $"\"{n}\" is not a text field.");
        if (Has("not an <input>")) return L.T($"„{n}“ ist kein Eingabefeld.", $"\"{n}\" is not an input field.");
        return first;
    }

    public static void Register(Registry r)
    {
        var g = r.Group("browser", "Browser", "Browser automation", "globe");
        g.Add("launch", "Browser starten", "Launch browser").Enum("kind", "Browser", "Browser", Kinds).Text("url", "Adresse", "Initial URL").Bool("maximized", "Maximiert", "Maximized").Bool("headless", "Unsichtbar im Hintergrund", "Invisible (headless)").Questions().Out("Browser", "Browser", "Browser").Find("edge chrome internet web seite öffnen open").Web(async c =>
        {
            var start = BrowserRef.Launch(c.Text("kind"), Url(c), c.Bool("headless"), c.Bool("maximized"), c.Ct, c.Text("questions"));
            c.Runner.Own(new Starting(start)); c.Out("Browser", await start);
        });
        g.Add("attach", "Mit laufendem Browser verbinden", "Attach to running browser").Enum("kind", "Browser", "Browser", Kinds).Text("match", "Tab mit Titel oder Adresse (leer = beliebig)", "Tab with title or URL (empty = any)").Enum("which", "Passen mehrere", "If several match", "first|Den ersten nehmen|Take the first", "new|Nur einen neu geöffneten nehmen, den letzten|Only take a newly opened one, the last").Questions("keep|Wie bisher|As before").Out("Browser", "Browser", "Browser").Web(async c =>
        {
            var own = c.Runner.Snapshot().Values.OfType<BrowserRef>().ToList();
            var b = await BrowserRef.Attach(c.Text("kind"), c.Text("match"), c.Text("questions"), own, c.Text("which") == "new");
            if (!own.Any(o => o.Browser == b.Browser)) c.Runner.Own(b); // else the run that started it ends it
            c.Out("Browser", b);
        });
        g.Add("goto", "Webseite öffnen", "Go to web page").B().Enum("action", "Navigation", "Navigate", "url|Zu Adresse|To URL", "back|Zurück|Back", "forward|Vorwärts|Forward", "reload|Neu laden|Reload").Text("url", "Adresse", "URL", true, when: "action=url").Num("timeout", "Höchstens warten (s)", "Wait at most (s)", "60").Web(async c =>
        {
            var p = Page(c);
            switch (c.Text("action"))
            {
                case "back": await p.GoBackAsync(new() { Timeout = Ms(c) }); break;
                case "forward": await p.GoForwardAsync(new() { Timeout = Ms(c) }); break;
                case "reload": await p.ReloadAsync(new() { Timeout = Ms(c) }); break;
                default: await c.Handle<BrowserRef>("browser").Go(Url(c), c.Num("timeout"), c.Ct); break;
            }
        });
        g.Add("newTab", "Neuen Tab öffnen", "Create new tab").B().Text("url", "Adresse", "URL").Out("NewTab", "Tab", "Tab").Web(async c =>
        {
            var b = c.Handle<BrowserRef>("browser");
            var t = new BrowserRef { Browser = b.Browser, At = b.At, Page = await b.Page.Context.NewPageAsync() };
            BrowserRef.Use(t.Page);
            if (Url(c) is { Length: > 0 } u) try { await t.Go(u, 60, c.Ct); } catch { await t.Page.CloseAsync(); throw; }
            c.Out("NewTab", t);
        });
        g.Add("closeTab", "Tab schließen", "Close tab").B().Web(async c => { var p = c.Handle<BrowserRef>("browser").Page; if (!p.IsClosed) await p.CloseAsync(); });
        g.Add("close", "Browser schließen", "Close web browser").B().Web(c => c.Handle<BrowserRef>("browser").Close());
        g.Add("click", "Web-Element anklicken", "Click element on web page").B().El().Enum("kind", "Klickart", "Click type", "left|Linksklick|Left click", "double|Doppelklick|Double click", "right|Rechtsklick|Right click", "middle|Mittelklick|Middle click").Find("link button schaltfläche press").Web(async c =>
        {
            var l = await Loc(c); var k = c.Text("kind");
            if (k == "double") await l.DblClickAsync(new() { Timeout = Ms(c) });
            else await l.ClickAsync(new() { Timeout = Ms(c), Button = k switch { "right" => MouseButton.Right, "middle" => MouseButton.Middle, _ => MouseButton.Left } });
        });
        g.Add("fill", "Webformular-Feld ausfüllen", "Populate text field on web page").B().El().Multi("text", "Text", "Text").Enum("mode", "Eingabe", "Input", "replace|Inhalt ersetzen|Replace content", "type|Zeichenweise tippen|Type characters").Web(async c =>
        {
            var t = c.Text("text").Replace("\r\n", "\n"); // else each line break is typed twice
            if (c.Text("mode") == "type") await (await Loc(c)).PressSequentiallyAsync(t, new() { Delay = 15, Timeout = Ms(c) + t.Length * 40 });
            else
            {
                var l = await Loc(c);
                await Put(c, await l.EvaluateAsync<string>("e => e.type ?? ''"), t, x => l.FillAsync(x, new() { Timeout = Ms(c) }), () => l.InputValueAsync(new() { Timeout = Ms(c) }));
            }
        });
        g.Add("keys", "Taste im Web-Element drücken", "Press key on web element").B().El().Text("key", "Taste, z. B. Enter oder Control+A", "Key, e.g. Enter or Control+A", true, "Enter").Web(async c => await (await Loc(c)).PressAsync(c.Text("key"), new() { Timeout = Ms(c) }));
        g.Add("focus", "Web-Element fokussieren", "Focus text field on web page").B().El().Web(async c => await (await Loc(c)).FocusAsync(new() { Timeout = Ms(c) }));
        g.Add("hover", "Maus über Web-Element bewegen", "Hover mouse over element on web page").B().El().Web(async c => await (await Loc(c)).HoverAsync(new() { Timeout = Ms(c) }));
        g.Add("check", "Web-Kontrollkästchen setzen", "Set check box state on web page").B().El().Enum("state", "Zustand", "State", "on|Angehakt|Checked", "off|Nicht angehakt|Unchecked").Web(c => Check(c, c.Text("state") == "on"));
        g.Add("radio", "Web-Optionsfeld auswählen", "Select radio button on web page").B().El().Web(c => Check(c, true));
        g.Add("select", "Web-Auswahlliste setzen", "Set drop-down list value on web page").B().El().Enum("by", "Auswählen nach", "Select by", "text|Text|Text", "value|Wert|Value", "index|Position|Index").Text("option", "Eintrag (mehrere: Liste)", "Option (several: list)", true).Web(async c =>
        {
            var l = await Loc(c); var by = c.Text("by");
            await Option(by, [.. c.List("option").Select(x => by == "index" ? ((int)Val.ToNum(x)).ToString() : Val.Raw(x))], o => l.SelectOptionAsync(o, new() { Timeout = Ms(c) }), js => l.EvaluateAsync<string[]>(js));
        });
        g.Add("upload", "Datei auf Webseite hochladen", "Upload file to web page").B().El().P("file", "file", "Datei (mehrere: Liste)", "File (several: list)", true).Web(async c =>
        {
            string[] files = c.Value("file") is string && Directory.Exists(c.Path("file")) ? [c.Path("file")] : [.. FileActions.Files(c, "file")];
            await (await Loc(c)).SetInputFilesAsync(files, new() { Timeout = Ms(c) });
        });
        g.Add("download", "Download-Link anklicken", "Click download link on web page").B().El().P("folder", "folder", "Zielordner", "Target folder", true).Enum("exists", "Wenn die Datei schon da ist", "If the file already exists", "overwrite|Überschreiben|Overwrite", "rename|Neuen Namen vergeben|Use a new name").Out("DownloadedFile", "Datei", "File").Web(async c =>
        {
            var d = await Page(c).RunAndWaitForDownloadAsync(async () => await (await Loc(c)).ClickAsync(new() { Timeout = Ms(c) }), new() { Timeout = Ms(c) });
            var f = Path.Combine(c.Path("folder"), WebActions.SafeName(d.SuggestedFilename));
            if (c.Text("exists") == "rename") { var was = f; for (var i = 2; Path.Exists(f); i++) f = Path.Combine(Path.GetDirectoryName(was)!, $"{Path.GetFileNameWithoutExtension(was)} ({i}){Path.GetExtension(was)}"); }
            try { await d.SaveAsAsync(f); } catch (PlaywrightException e) when (e.Message.Contains("cancel", StringComparison.OrdinalIgnoreCase)) { throw new FlowException(L.T("Der Download wurde abgebrochen.", "The download was aborted."), e); }
            c.Out("DownloadedFile", new FileItem(f));
        });
        g.Add("get", "Web-Element auslesen", "Get details of element on web page").B().El().Enum("what", "Merkmal", "Attribute", "text|Text|Text", "value|Feldwert|Field value", "attribute|HTML-Attribut|HTML attribute", "html|HTML|HTML", "checked|Angehakt|Checked", "exists|Vorhanden|Exists").Text("attribute", "Attributname", "Attribute name", true, "href", when: "what=attribute").Out("AttributeValue", "Wert", "Value").Web(async c =>
        {
            var w = c.Text("what");
            if (w == "exists") { c.Out("AttributeValue", await Seek(c, Sel(c)) is not null); return; }
            var l = await Loc(c); var t = Ms(c);
            c.Out("AttributeValue", w switch
            {
                "value" => await l.InputValueAsync(new() { Timeout = t }), "attribute" => await l.GetAttributeAsync(c.Text("attribute"), new() { Timeout = t }) ?? "",
                "html" => await l.EvaluateAsync<string>("e => e.outerHTML", null, new() { Timeout = t }), "checked" => await l.IsCheckedAsync(new() { Timeout = t }), _ => (object)await l.InnerTextAsync(new() { Timeout = t }),
            });
        });
        g.Add("extract", "Daten von Webseite auslesen", "Extract data from web page").B().El().Multi("fields", "Spalten: Name=Selektor[@Attribut] je Zeile (leer = automatisch)", "Columns: Name=selector[@attribute] per line (empty = automatic)").Text("next", "Selektor für „Nächste Seite“ (optional)", "Selector for \"next page\" (optional)").Num("pages", "Höchstens Seiten", "Maximum pages", "10").Bool("shown", "Ausgeblendete Zeilen weglassen", "Leave out hidden rows").Out("DataFromWebPage", "Daten", "Data").Web(Extract);
        g.Add("details", "Webseite auslesen", "Get details of web page").B().Enum("what", "Merkmal", "Property", "title|Titel|Title", "url|Adresse|URL", "text|Seitentext|Page text", "html|Quelltext|Source").Out("WebPageProperty", "Wert", "Value").Web(async c => { var p = Page(c); c.Out("WebPageProperty", c.Text("what") switch { "url" => p.Url, "text" => await p.InnerTextAsync("body"), "html" => await p.ContentAsync(), _ => await p.TitleAsync() }); });
        g.Add("js", "JavaScript auf Webseite ausführen", "Run JavaScript function on web page").B().P("code", "code", "JavaScript, z. B. () => document.title", "JavaScript, e.g. () => document.title", true, "() => document.title").Out("Result", "Ergebnis", "Result").Web(async c =>
        {
            // Serialised in the page, because Playwright adds its own "$id" fields to returned objects.
            var js = "async () => { let r = (" + c.Text("code").Trim().TrimEnd(';') + "\n); if (typeof r === 'function') r = await r(); return JSON.stringify(await r) ?? null; }";
            c.Out("Result", await Page(c).EvaluateAsync<string?>(js) is { } s ? Val.ParseJson(s) : null);
        });
        g.Add("screenshot", "Bildschirmfoto der Webseite", "Take screenshot of web page").B().P("element", "element", "Nur dieses Element (optional)", "Only this element (optional)").Bool("full", "Ganze Seite", "Full page").P("file", "save", "Bilddatei (.png)", "Image file (.png)", true).Web(async c =>
        {
            var f = c.Path("file"); var type = Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" ? ScreenshotType.Jpeg : ScreenshotType.Png;
            if (c.Text("element").Length > 0) await (await Loc(c)).ScreenshotAsync(new() { Path = f, Type = type });
            else await Page(c).ScreenshotAsync(new() { Path = f, FullPage = c.Bool("full"), Type = type });
        });
        g.Add("pdf", "Webseite als PDF speichern", "Save web page as PDF").B().P("file", "save", "PDF-Datei", "PDF file", true).Web(c => Page(c).PdfAsync(new() { Path = c.Path("file"), PrintBackground = true }));

        string[] st = ["visible|Sichtbar ist|Is visible", "hidden|Nicht sichtbar ist|Is not visible", "text|Seite Text enthält|Page contains text", "noText|Seite Text nicht enthält|Page does not contain text"];
        // Embedded pages and components count as well, as far as a person can see them.
        static async Task<bool> Shows(IPage p, string t)
        {
            bool In(string s) => s.Contains(t, StringComparison.OrdinalIgnoreCase);
            if (In(await p.InnerTextAsync("body"))) return true;
            foreach (var f in p.Frames)
                try
                {
                    var seen = true; for (var x = f; seen && x.ParentFrame is not null; x = x.ParentFrame) seen = await (await x.FrameElementAsync()).IsVisibleAsync();
                    if (seen && In(await f.EvaluateAsync<string>("top => { const deep = r => [...r.querySelectorAll('*')].flatMap(e => e.shadowRoot ? [e.shadowRoot, ...deep(e.shadowRoot)] : []); return [top ? '' : document.body?.innerText, ...deep(document).flatMap(s => [...s.children].filter(e => e.getClientRects().length).map(e => e.innerText))].join('\\n'); }", f == p.MainFrame))) return true;
                }
                catch (PlaywrightException) when (!p.IsClosed) { /* this page just changed */ }
            return false;
        }
        static async Task<bool> Has(Ctx c)
        {
            var p = Page(c); var s = c.Text("state");
            if (s is "text" or "noText") return await Shows(p, c.Text("text")) == (s == "text");
            var sel = Sel(c); var f = await Seek(c, sel);
            return (f is not null && await f.Locator(sel).First.IsVisibleAsync()) == (s == "visible");
        }
        g.Add("if", "Wenn Webseite enthält", "If web page contains", Shape.If).B().Enum("state", "Prüfen, ob", "Check if", st).P("element", "element", "Web-Element", "Web element", true, when: "state=visible|hidden").Text("text", "Text", "Text", true, when: "state=text|noText").If(Has);
        g.Add("wait", "Auf Webseiten-Inhalt warten", "Wait for web page content").B().Enum("state", "Bis", "Until", st).P("element", "element", "Web-Element", "Web element", true, when: "state=visible|hidden").Text("text", "Text", "Text", true, when: "state=text|noText").Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30").Web(c => c.WaitFor(() => Has(c), c.Num("timeout"), 250));
    }

    const string ExtractJs = "(els, { fields, shown }) => { " + SapWebActions.Heads + """
          const vis = e => !shown || e.getClientRects().length > 0; els = els.filter(vis);
          if (!els.length) return { rows: [] };
          const text = e => (e?.innerText ?? e?.textContent ?? '').trim();
          if (fields.length) return { rows: els.map(e => fields.map(f => { const x = f.mark ? [...e.querySelectorAll('*')].find(y => y.__apCol?.[f.mark]) : f.sel ? e.querySelector(f.sel) : e; return x ? (f.attr ? x.getAttribute(f.attr) ?? '' : text(x)) : ''; })) };
          const t = els[0].closest('table') ?? els[0].querySelector('table');
          if (t) { const rows = [...t.rows].map(() => []);
            // A merged cell counts for every row and column it covers; one that is alone in its row is just a line of text.
            [...t.rows].forEach((r, y) => { let x = 0; for (const c of r.cells) { while (rows[y][x] !== undefined) x++; const s = text(c), w = r.cells.length > 1 ? c.colSpan : 1, h = c.rowSpan || rows.length; for (let i = y; i < Math.min(y + h, rows.length); i++) for (let j = x; j < x + w; j++) rows[i][j] ??= s; } });
            rows.forEach((r, y) => rows[y] = Array.from(r, s => s ?? '')); 
            // A head of several rows gives names like "Sales 2025". A title over the whole table is no name.
            const k = heads(t);
            const top = rows.splice(0, k).filter((_, y) => k === 1 || t.rows[y].cells.length > 1);
            return { head: top.length ? top[0].map((_, j) => [...new Set(top.map(r => r[j] ?? ''))].filter(Boolean).join(' ')) : null, rows: rows.filter((_, y) => vis(t.rows[y + k])) }; }
          const items = els.length > 1 ? els : els[0].children.length > 1 || els[0].matches('ul, ol, [role=list]') ? [...els[0].children] : els;
          return { list: items.filter(vis).map(text) };
        }
        """;

    // What a list shows now. Kept in the page before turning over, so the next page can be told from the old one.
    const string ShowsJs = "const shows = e => e.textContent + [...e.querySelectorAll('[href],[src]')].map(x => x.getAttribute('href') ?? x.getAttribute('src')).join(); ";

    static async Task Extract(Ctx c)
    {
        var page = Page(c);
        var sel = Sel(c);
        var fields = c.Text("fields").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=', 2)).Where(x => x.Length == 2)
            .Select(x => (Name: x[0].Trim(), M: System.Text.RegularExpressions.Regex.Match(x[1], @"^(.*?)(?:@\s*([\w:.-]+)\s*)?$"))).Select(x => new Dictionary<string, object> { ["name"] = x.Name, ["sel"] = x.M.Groups[1].Value.Trim(), ["attr"] = x.M.Groups[2].Value, ["mark"] = "" }).ToArray();
        var next = c.Text("next");
        var res = new Table(fields.Select(f => (string)f["name"]));
        var plain = new List<object?>(); var list = false;
        for (var n = 0; n < Math.Max(1, c.Int("pages")); n++)
        {
            var frame = await In(c, sel);
            // Pages themselves only know plain CSS. What goes beyond it is looked up first and marked.
            foreach (var f in fields.Where(f => (string)f["sel"] != ""))
                if (!await frame.EvaluateAsync<bool>("s => { try { document.createDocumentFragment().querySelector(s); return true; } catch { return false; } }", f["sel"]))
                    await frame.Locator(sel).Locator((string)f["sel"]).EvaluateAllAsync("(els, n) => els.forEach(e => (e.__apCol ??= {})[n] = 1)", f["mark"] = Guid.NewGuid().ToString("N"));
            var j = await frame.Locator(sel).EvaluateAllAsync<JsonElement>(ExtractJs, new { fields, shown = c.Bool("shown") });
            if (j.TryGetProperty("list", out var l)) { list = true; plain.AddRange((List<object?>)Val.FromJson(l)!); }
            else
            {
                if (j.TryGetProperty("head", out var h) && h.ValueKind == JsonValueKind.Array && res.Columns.Count == 0)
                    foreach (var x in h.EnumerateArray()) res.AddColumn(res.UniqueName(x.GetString() is { Length: > 0 } s ? s : "Column" + (res.Columns.Count + 1)));
                foreach (var row in j.GetProperty("rows").EnumerateArray()) res.AddRow((List<object?>)Val.FromJson(row)!);
            }
            if (next.Length == 0) break;
            var btn = frame.Locator(next).First;
            if (await btn.CountAsync() == 0 || !await btn.IsVisibleAsync() || !await btn.IsEnabledAsync()) break;
            await frame.Locator(sel).EvaluateAllAsync("els => { " + ShowsJs + "els.forEach(e => e.__apOld = shows(e)); }");
            await btn.ClickAsync(new() { Timeout = Ms(c) });
            var turned = await c.Until(async () =>
            {
                try { return await Seek(c, sel) is { } f && await f.Locator(sel).EvaluateAllAsync<bool>("els => { " + ShowsJs + "const t = els[0]?.closest('table') ?? els[0]?.querySelector('table'); return els.some(e => e.__apOld !== shows(e)) && (t ? !!t.querySelector('td') : els.some(e => shows(e).trim())); }"); }
                catch (PlaywrightException) when (!page.IsClosed) { return false; /* the page is just changing */ }
            }, Ms(c) / 1000, 100);
            if (!turned) { if (await Seek(c, sel) is null) throw new TimeoutException(); break; } // the button leads nowhere: that was the last page
            await page.WaitForLoadStateAsync(LoadState.Load); await Task.Delay(400, c.Ct);
        }
        c.Out("DataFromWebPage", list ? plain : res);
    }
}
