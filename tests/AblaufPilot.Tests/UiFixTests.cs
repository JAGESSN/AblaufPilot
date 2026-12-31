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
    static void Clean() { File.Delete(Paths.In("triggers.json")); File.Delete(Paths.In("history.json")); if (Directory.Exists(Home.Flows)) Directory.Delete(Home.Flows, true); }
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
}
