using System.IO.Pipes;
using System.Windows.Threading;
using AblaufPilot.App;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Runs and triggers as in the app, with a real window thread.</summary>
public sealed class TriggerTests : IDisposable
{
    readonly string _in = Directory.CreateTempSubdirectory("ablaufpilot-watch-").FullName;
    readonly List<string> _told = [];
    public TriggerTests() { L.Lang = "de"; Clean(); }
    public void Dispose() { Clean(); Directory.Delete(_in, true); }
    static void Clean() { File.Delete(Paths.In("triggers.json")); File.Delete(Paths.In("history.json")); if (Directory.Exists(Home.Flows)) Directory.Delete(Home.Flows, true); }
    static void Save(string name, params Step[] s) { var f = F(s); f.Name = name; Host.Store.Save(f); }
    static int Ran(string flow) => History.All().Count(p => p.Flow == flow);
    static async Task<bool> Until(Func<bool> f, double secs = 8) { for (var i = 0; i < secs * 20; i++) { if (f()) return true; await Task.Delay(50); } return f(); }

    /// <summary>Does the work on a window thread that keeps handling messages.</summary>
    Task Desk(Func<Runs, Triggers, Task> work, params Trigger[] at) => Desk(null, work, at);
    Task Desk(Func<(DateTimeOffset, TimeZoneInfo)>? clock, Func<Runs, Triggers, Task> work, params Trigger[] at)
    {
        Paths.Write("triggers.json", at.ToList());
        return AblaufPilot.Actions.Native.Sta(() =>
        {
            var d = Dispatcher.CurrentDispatcher; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d));
            Exception? bad = null; var frame = new DispatcherFrame();
            d.BeginInvoke(async () =>
            {
                var runs = new Runs((_, _) => { });
                using var t = new Triggers(runs, (s, _) => { lock (_told) _told.Add(s); }, clock);
                try { await work(runs, t); } catch (Exception e) { bad = e; }
                frame.Continue = false;
            });
            Dispatcher.PushFrame(frame);
            return bad is null ? 0 : throw new InvalidOperationException(bad.Message, bad);
        });
    }
    Trigger Watch(string flow, string pattern = "*.*") => new() { Id = flow, Flow = flow, Kind = "file", Folder = _in, Pattern = pattern };
    void Drop(string name) => File.WriteAllText(Path.Combine(_in, name), "x");

    [Fact] public Task New_files_start_a_flow()
    {
        Save("A", S("flow.log", "text=%TriggerFile%"));
        return Desk(async (_, _) => { Drop("eins.txt"); Assert.True(await Until(() => Ran("A") == 1)); }, Watch("A"));
    }
    [Fact] public Task A_folder_that_comes_back_is_watched_again()
    {
        Save("A", S("flow.log", "text=x"));
        return Desk(async (_, t) =>
        {
            Directory.Delete(_in, true); Assert.True(await Until(() => t.List()[0].Problem is not null));
            Directory.CreateDirectory(_in); Assert.True(await Until(() => t.List()[0].Problem is null, 12));
            Drop("eins.txt"); Assert.True(await Until(() => Ran("A") == 1));
        }, Watch("A"));
    }
    [Fact] public Task A_folder_missing_at_the_start_is_watched_once_it_is_there()
    {
        Save("A", S("flow.log", "text=x")); Directory.Delete(_in, true);
        return Desk(async (_, t) => { Assert.NotNull(t.List()[0].Problem); Directory.CreateDirectory(_in); Assert.True(await Until(() => t.List()[0].Problem is null, 12)); Drop("eins.txt"); Assert.True(await Until(() => Ran("A") == 1)); }, Watch("A"));
    }
    [Fact] public async Task The_page_hears_of_the_end_only_after_the_last_step()
    {
        // A slow page must not get the last lines after the end, it would drop them.
        var seen = new List<string>(); var slow = 1; Save("A", S("flow.log", "text=eins"), S("flow.wait", "seconds=0.1"));
        var r = new Runs((n, d) => { if (n == "steps" && Interlocked.Exchange(ref slow, 0) == 1) Thread.Sleep(800); lock (seen) seen.Add(n + System.Text.Json.JsonSerializer.Serialize(d)); });
        await r.TryStart("A", new(), "@manual")!; await Until(() => false, 1.2);
        lock (seen) { Assert.Contains(seen, x => x.Contains("eins")); Assert.Contains("finished", seen[^1]); }
    }
    [Fact] public async Task Stopping_a_flow_blocks_nobody()
    {
        // Without a window thread the rest of the run went on inside Stop, which held the lock all the time.
        Save("A", S("flow.log", "text=x")); var free = false; Runs r = null!;
        r = new((n, d) => { if (n == "run" && System.Text.Json.JsonSerializer.Serialize(d).Contains("finished")) free = Task.Run(() => r.Busy).Wait(3000); });
        var run = r.TryStart("A", new() { Step = true }, "@manual")!; await Task.Delay(500); // waits before the first step
        await Task.Run(r.Stop); Assert.True((await run).Cancelled); Assert.True(free);
    }
    [Fact] public async Task A_fast_flow_loses_no_log_lines_and_no_times()
    {
        var seen = new List<string>(); Save("A", S("flow.wait", "seconds=0"), S("loop.count", "from=1", "to=1500").With(S("flow.log", "text=Zeile %LoopIndex%.")));
        var first = Host.Store.Load("A").Subflows[0].Steps[0].Id;
        // While the page is busy, everything gathers.
        var r = new Runs((n, d) => { if (n != "steps") return; Thread.Sleep(1500); lock (seen) seen.Add(System.Text.Json.JsonSerializer.Serialize(d)); });
        await r.TryStart("A", new(), "@manual")!; var all = string.Join("\n", seen);
        Assert.Empty(Enumerable.Range(1, 1500).Where(i => !all.Contains($"Zeile {i}."))); Assert.Contains(first, all);
    }
    [Fact] public Task A_file_renamed_away_from_the_pattern_does_not_count()
    {
        Save("A", S("flow.log", "text=x")); Drop("a.pdf");
        return Desk(async (_, _) => { File.Move(Path.Combine(_in, "a.pdf"), Path.Combine(_in, "a.txt")); Assert.False(await Until(() => Ran("A") > 0, 2)); Drop("b.pdf"); Assert.True(await Until(() => Ran("A") == 1)); }, Watch("A", "*.pdf"));
    }
    [Theory] [InlineData(true)] [InlineData(false)] public Task A_removed_or_paused_trigger_no_longer_starts_what_was_waiting(bool remove)
    {
        Save("Lang", S("flow.wait", "seconds=2")); Save("A", S("flow.log", "text=x"));
        return Desk(async (r, t) =>
        {
            r.Start("Lang", new()); Drop("a.txt"); await Task.Delay(900);
            if (remove) t.Remove("A"); else { var w = Watch("A"); w.Enabled = false; t.Set(w); }
            Assert.True(await Until(() => Ran("Lang") == 1)); Assert.False(await Until(() => Ran("A") > 0, 1.5));
        }, Watch("A"));
    }
    [Fact] public Task A_locked_history_does_not_harm_the_run()
    {
        Save("A", S("flow.log", "text=x")); Paths.Write("history.json", new List<Past>());
        return Desk(async (r, _) =>
        {
            using (File.Open(Paths.In("history.json"), FileMode.Open, FileAccess.Read, FileShare.None)) Assert.True((await r.TryStart("A", new(), "@manual")!).Ok);
        });
    }
    [Fact] public Task An_unreadable_flow_does_not_silence_the_triggers()
    {
        Save("A", S("flow.log", "text=x"));
        return Desk(async (_, _) =>
        {
            using (File.Open(Path.Combine(Host.Store.Dir("A"), "flow.json"), FileMode.Open, FileAccess.Read, FileShare.None)) { Drop("a.txt"); await Task.Delay(2000); }
            Drop("b.txt"); Assert.True(await Until(() => Ran("A") > 0)); lock (_told) Assert.NotEmpty(_told);
        }, Watch("A"));
    }
    [Fact] public async Task The_end_of_a_run_is_reported_before_the_next_one_starts()
    {
        Save("A", S("flow.log", "text=x")); Save("B", S("flow.log", "text=x")); var seen = new List<string>(); Task? next = null;
        var r = new Runs((n, d) => { if (n == "run") lock (seen) seen.Add(System.Text.Json.JsonSerializer.Serialize(d)); });
        r.Changed += on => { if (!on) next ??= r.TryStart("B", new(), "@manual"); };
        await r.TryStart("A", new(), "@manual")!; await next!;
        Assert.Equal(["started A", "finished A", "started B", "finished B"], seen.Select(x => (x.Contains("started") ? "started " : "finished ") + (x.Contains("\"A\"") ? "A" : "B")));
    }
    [Fact] public async Task Agents_can_connect_after_the_connection_was_busy()
    {
        AgentHost h;
        using (new NamedPipeServerStream(AgentHost.PipeName, PipeDirection.InOut, 1)) { h = new AgentHost(() => throw new InvalidOperationException("x")); await Task.Delay(500); }
        using (h)
        {
            using (var c = new NamedPipeClientStream(".", AgentHost.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous)) { await c.ConnectAsync(5000); await Task.Delay(300); }
            Assert.Equal(0, h.Guests);
        }
    }
    [Fact] public void Renaming_a_flow_also_renames_it_where_it_is_called()
    {
        Save("Kind", S("flow.log", "text=x")); Save("Chef", S("loop.count", "from=1", "to=1").With(S("flow.runFlow", "flow=kind"))); 
        Host.Rename("Kind", "Neu"); Assert.Equal("Neu", Host.Store.Load("Chef").Subflows[0].Steps[0].Children![0].Params["flow"]);
    }
    [Fact] public Task Quitting_ends_the_running_flow_properly()
    {
        Save("Lang", S("flow.wait", "seconds=60"));
        return Desk(async (r, _) =>
        {
            r.Start("Lang", new()); await Task.Delay(300);
            r.Finish(TimeSpan.FromSeconds(8));
            Assert.False(r.Busy); Assert.Equal("stopped", History.All().Single().State);
        });
    }
    [Fact] public void A_damaged_version_does_not_hide_the_others()
    {
        Save("A", S("flow.log", "text=x")); Host.Store.Backup("A", "eins"); Host.Store.Backup("A", "zwei");
        File.WriteAllText(Directory.GetFiles(Path.Combine(Host.Store.Dir("A"), ".versionen")).Order().First(), "{}");
        Assert.Equal("zwei", Assert.Single(Host.Store.Versions("A")).By);
    }
    [Fact] public void Settings_with_gaps_fall_back_to_the_defaults()
    {
        File.WriteAllText(Paths.In("settings.json"), "{\"ai\":null,\"agents\":null,\"language\":null,\"theme\":null}");
        try { var s = Paths.Read<Settings>("settings.json"); Assert.Equal(("de", "system", "off", "ask"), (s.Language, s.Theme, s.Ai.Provider, s.Agents.Level)); }
        finally { File.Delete(Paths.In("settings.json")); }
    }
    [Fact] public void Changing_the_user_name_keeps_the_password()
    {
        Secrets.Set("Regression", "alt", "geheim");
        try { Secrets.Set("Regression", "neu", ""); var (user, pw) = Secrets.Get("Regression"); Assert.Equal(("neu", "geheim"), (user, pw.Reveal())); }
        finally { Secrets.Delete("Regression"); }
    }
    [Fact] public void Credentials_are_found_whatever_the_case()
    {
        string[] Ours() => [.. Secrets.Names.Where(n => n.StartsWith("Regress", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)];
        string Read(string n) { var (user, pw) = Secrets.Get(n); return user + "/" + pw.Reveal(); }
        try
        {
            Secrets.Set("Regress", "a", "eins"); Secrets.Set("REGRESS", "b", "");
            Assert.Equal(["Regress"], Ours()); Assert.Equal("b/eins", Read("regress"));
            // Two entries from before both stay, and the exact spelling counts first.
            var all = Paths.Read<Dictionary<string, Secrets.Entry>>("credentials.json"); all["regress"] = new() { User = "c", Data = all["Regress"].Data }; Paths.Write("credentials.json", all);
            Assert.Equal(["Regress", "regress"], Ours()); Assert.Equal("c/eins", Read("regress")); Assert.Equal("b/eins", Read("Regress"));
            Secrets.Set("regress", "d", "zwei"); Assert.Equal("d/zwei", Read("regress")); Assert.Equal("b/eins", Read("Regress")); Assert.Equal("b/eins", Read("REGRESS"));
            Secrets.Delete("regress"); Assert.Equal(["Regress"], Ours());
        }
        finally { foreach (var n in Ours()) Secrets.Delete(n); }
    }
    [Fact] public Task A_broken_trigger_can_be_switched_off() => Desk((_, t) =>
    {
        t.Set(new() { Id = "x", Flow = "Weg", Kind = "file", Folder = Path.Combine(_in, "weg"), Enabled = false });
        Assert.False(t.List().Single().Trigger.Enabled); return Task.CompletedTask;
    }, new Trigger { Id = "x", Flow = "Weg", Kind = "file", Folder = Path.Combine(_in, "weg") });
    [Fact] public void The_stop_key_cannot_become_a_trigger()
    {
        Save("A", S("flow.log", "text=x"));
        Assert.Contains("F12", Assert.Throws<FlowException>(() => Triggers.Check(new() { Flow = "A", Kind = "hotkey", Hotkey = "Ctrl+Shift+F12" })).Message);
        Triggers.Check(new() { Flow = "A", Kind = "hotkey", Hotkey = "Ctrl+Alt+F12" });
    }
    [Fact] public Task Nothing_new_starts_while_quitting()
    {
        Save("Lang", S("flow.wait", "seconds=60")); Save("A", S("flow.log", "text=x"));
        return Desk(async (r, _) =>
        {
            r.Start("Lang", new()); Drop("a.txt"); await Task.Delay(900);
            r.Finish(TimeSpan.FromSeconds(8)); Assert.False(await Until(() => Ran("A") > 0, 1.5));
        }, Watch("A"));
    }
    [Fact] public Task A_file_trigger_reports_that_it_changed_the_flow()
    {
        Save("A", S("flow.log", "text=x"));
        return Desk((_, t) => { Assert.True(t.Set(Watch("A"))); Assert.False(t.Set(Watch("A"))); Assert.Contains(Host.Store.Load("A").Variables, v => v.Name == "TriggerFile"); return Task.CompletedTask; });
    }
    [Fact] public Task A_changed_file_trigger_forgets_the_old_folder()
    {
        Save("A", S("flow.log", "text=x")); var other = Directory.CreateDirectory(Path.Combine(_in, "neu")).FullName;
        return Desk(async (_, t) =>
        {
            using (var w = File.Create(Path.Combine(_in, "gross.bin"))) { await Task.Delay(900); var n = Watch("A"); n.Folder = other; t.Set(n); }
            Assert.False(await Until(() => Ran("A") > 0, 2)); File.WriteAllText(Path.Combine(other, "a.txt"), "x"); Assert.True(await Until(() => Ran("A") == 1));
        }, Watch("A"));
    }
    [Fact] public Task A_start_that_fails_reports_that_nothing_runs()
    {
        Save("A", S("flow.log", "text=x")); File.WriteAllText(Path.Combine(Host.Store.Dir("A"), "flow.json"), "{");
        return Desk((r, _) => { var seen = new List<bool>(); r.Changed += seen.Add; Assert.Throws<FlowException>(() => r.Start("A", new())); Assert.Equal([false], seen); Assert.False(r.Busy); return Task.CompletedTask; });
    }
    // ----
    [Fact] public Task A_schedule_goes_on_when_the_clock_is_set_back()
    {
        Save("A", S("flow.log", "text=x")); var now = new DateTimeOffset(2030, 5, 6, 12, 0, 30, default);
        return Desk(() => (now, TimeZoneInfo.Utc), async (_, t) =>
        {
            now = now.AddMinutes(1); Assert.True(await Until(() => Ran("A") == 1));
            // Windows corrects the clock by a few seconds all the time. That must not start the flow twice.
            now = now.AddSeconds(-40); await Task.Delay(1200); now = now.AddSeconds(20); await Task.Delay(1200); Assert.Equal(1, Ran("A"));
            now = now.AddHours(-1); Assert.True(await Until(() => t.List()[0].Next < now.AddMinutes(1.1))); now = now.AddMinutes(1); Assert.True(await Until(() => Ran("A") == 2));
        }, new Trigger { Id = "A", Flow = "A", Kind = "schedule", Cron = "* * * * *" });
    }
    [Fact] public Task A_schedule_follows_a_new_time_zone()
    {
        Save("A", S("flow.log", "text=x")); var now = new DateTimeOffset(2030, 5, 6, 12, 0, 30, default); var zone = TimeZoneInfo.CreateCustomTimeZone("A", TimeSpan.FromHours(1), "A", "A");
        return Desk(() => (now, zone), async (_, t) =>
        {
            Assert.Equal(new DateTime(2030, 5, 7, 11, 3, 0), t.List()[0].Next!.Value.UtcDateTime);
            zone = TimeZoneInfo.Utc; Assert.True(await Until(() => t.List()[0].Next!.Value.UtcDateTime == new DateTime(2030, 5, 6, 12, 3, 0)));
            now = now.AddMinutes(3); Assert.True(await Until(() => Ran("A") == 1));
        }, new Trigger { Id = "A", Flow = "A", Kind = "schedule", Cron = "3 12 * * *" });
    }
}
