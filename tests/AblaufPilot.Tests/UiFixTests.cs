using System.Text.Json;
using System.Windows.Threading;
using AblaufPilot.App;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>What the page asks the host, with a real window thread.</summary>
public sealed class UiFixTests : IDisposable
{
    public UiFixTests() { L.Lang = "de"; Clean(); }
    public void Dispose() => Clean();
    static void Clean() { File.Delete(Paths.In("triggers.json")); File.Delete(Paths.In("history.json")); File.Delete(Paths.In("credentials.json")); if (Directory.Exists(Home.Flows)) Directory.Delete(Home.Flows, true); }
    static void Save(string name, params Step[] s) { var f = F(s); f.Name = name; Host.Store.Save(f); }
    static async Task<bool> Until(Func<bool> f, double secs = 8) { for (var i = 0; i < secs * 20; i++) { if (f()) return true; await Task.Delay(50); } return f(); }

    static Task Desk(Func<Api, Task> work, params Trigger[] at)
    {
        Paths.Write("triggers.json", at.ToList());
        return AblaufPilot.Actions.Native.Sta(() =>
        {
            var d = Dispatcher.CurrentDispatcher; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d));
            Exception? bad = null; var frame = new DispatcherFrame();
            d.BeginInvoke(async () =>
            {
                using var api = new Api((_, _) => { }, f => d.InvokeAsync(f).Task, f => f(), (_, _) => { });
                try { await work(api); } catch (Exception e) { bad = e; } finally { api.Runs.Finish(TimeSpan.FromSeconds(8)); }
                frame.Continue = false;
            });
            Dispatcher.PushFrame(frame);
            return bad is null ? 0 : throw new InvalidOperationException(bad.Message, bad);
        });
    }
    static async Task<JsonElement> Ask(Api api, string method, object args) => JsonDocument.Parse(await api.Handle(JsonSerializer.Serialize(new { id = 1, method, args }))).RootElement;

    [Fact] public Task A_page_that_opens_later_learns_which_flow_is_running()
    {
        Save("Lang", S("flow.wait", "seconds=60"));
        return Desk(async api =>
        {
            Assert.True(await Until(() => api.Runs.Busy)); await Task.Delay(200);
            var run = (await Ask(api, "init", new { })).GetProperty("result").GetProperty("run");
            Assert.Equal("Lang", run.GetProperty("flow").GetString()); Assert.Matches(@"^\d\d:\d\d:\d\d", run.GetProperty("at").GetString());
            api.Runs.Stop(); Assert.True(await Until(() => !api.Runs.Busy));
            Assert.False((await Ask(api, "init", new { })).GetProperty("result").TryGetProperty("run", out var none) && none.ValueKind != JsonValueKind.Null);
        }, new Trigger { Id = "s", Flow = "lang", Kind = "start" });
    }
    [Fact] public Task A_running_flow_and_what_it_calls_keep_their_names()
    {
        Save("Lang", S("flow.wait", "seconds=60"), S("flow.runFlow", "flow=kind")); Save("Kind", S("flow.log", "text=x")); Save("Frei", S("flow.log", "text=x"));
        return Desk(async api =>
        {
            api.Runs.Start("Lang", new());
            foreach (var n in new[] { "LANG", "Kind" }) Assert.Contains("„Lang“ läuft", (await Ask(api, "flow.rename", new { name = n, to = "Neu" })).GetProperty("error").GetString());
            Assert.True(Host.Store.Exists("Lang") && Host.Store.Exists("Kind") && !Host.Store.Exists("Neu"));
            Assert.True((await Ask(api, "flow.rename", new { name = "Frei", to = "Neu" })).TryGetProperty("result", out _));
            api.Runs.Stop(); Assert.True(await Until(() => !api.Runs.Busy));
            Assert.True((await Ask(api, "flow.rename", new { name = "Lang", to = "Kurz" })).TryGetProperty("result", out _));
        });
    }
    [Fact] public Task A_running_flow_and_what_it_calls_cannot_be_deleted()
    {
        // „Kind“ is missing on purpose: nothing of this test may ever reach the recycle bin.
        Save("Lang", S("flow.wait", "seconds=60"), S("flow.runFlow", "flow=kind"));
        return Desk(async api =>
        {
            api.Runs.Start("Lang", new());
            foreach (var n in new[] { "Kind", "LANG" }) Assert.Contains($"„Lang“ läuft gerade. „{n}“", (await Ask(api, "flow.delete", new { name = n })).GetProperty("error").GetString());
            Assert.True(Host.Store.Exists("Lang"));
            api.Runs.Stop(); Assert.True(await Until(() => !api.Runs.Busy));
            Assert.Contains("gibt es nicht", (await Ask(api, "flow.delete", new { name = "Kind" })).GetProperty("error").GetString());
        });
    }
    [Fact] public Task Adding_credentials_does_not_replace_others()
    {
        return Desk(async api =>
        {
            Assert.True((await Ask(api, "credential.set", new { name = "SAP", user = "anna", password = "eins", add = true })).TryGetProperty("result", out _));
            foreach (var p in new[] { "zwei", "" }) Assert.Contains("„SAP“ gibt es schon", (await Ask(api, "credential.set", new { name = " sap ", user = "ben", password = p, add = true })).GetProperty("error").GetString());
            var (user, word) = Secrets.Get("SAP"); Assert.Equal(("anna", "eins"), (user, word.Value));
            Assert.True((await Ask(api, "credential.set", new { name = "SAP", user = "ben", password = "", add = false })).TryGetProperty("result", out _));
            (user, word) = Secrets.Get("SAP"); Assert.Equal(("ben", "eins"), (user, word.Value));
        });
    }
}
