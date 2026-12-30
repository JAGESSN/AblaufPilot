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
    Task Desk(Func<Runs, Triggers, Task> work, params Trigger[] at)
    {
        Paths.Write("triggers.json", at.ToList());
        return AblaufPilot.Actions.Native.Sta(() =>
        {
            var d = Dispatcher.CurrentDispatcher; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d));
            Exception? bad = null; var frame = new DispatcherFrame();
            d.BeginInvoke(async () =>
            {
                var runs = new Runs((_, _) => { });
                using var t = new Triggers(runs, (s, _) => { lock (_told) _told.Add(s); });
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
    [Fact] public Task A_file_renamed_away_from_the_pattern_does_not_count()
    {
        Save("A", S("flow.log", "text=x")); Drop("a.pdf");
        return Desk(async (_, _) => { File.Move(Path.Combine(_in, "a.pdf"), Path.Combine(_in, "a.txt")); Assert.False(await Until(() => Ran("A") > 0, 2)); Drop("b.pdf"); Assert.True(await Until(() => Ran("A") == 1)); }, Watch("A", "*.pdf"));
    }
    // ----
}
