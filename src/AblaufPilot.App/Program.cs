using System.Runtime.InteropServices;

namespace AblaufPilot.App;

static class Program
{
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["console", var pid]) return ConsoleHelper.Run(int.Parse(pid));
        // Started by the version before it, see Updates.
        if (args is ["--after", var old, .. var rest] && int.TryParse(old, out var before)) { Updates.TakeOver(before); args = rest; }
        string? held = null;
        try { L.Lang = Paths.Read<Settings>("settings.json").Language; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { held = Runner.Describe(e); }
        if (args is ["mcp"]) return AgentRelay.Run().GetAwaiter().GetResult();
        if (args.Length > 0 && args is not ["--tray"])
        {
            AttachConsole(-1);
            // Redirected output has no code page, so other programs get UTF-8.
            if (Console.IsOutputRedirected) Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            if (Console.IsErrorRedirected) Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
            // Without the settings only the language is missing.
            if (held is not null) Console.Error.WriteLine(held);
            foreach (var t in Paths.Damaged.Values) Console.Error.WriteLine(t);
            Paths.Tell = Console.Error.WriteLine;
            return Cli(args).GetAwaiter().GetResult();
        }
        // One instance per data folder, otherwise every trigger would fire twice. A second start brings the first to the front.
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AblaufPilot-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Paths.Data.ToLowerInvariant())))[..16], out var first);
        if (!first) { AllowSetForegroundWindow(-1); if (args.Length == 0) wake.Set(); return 0; }
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; System.Windows.MessageBox.Show(Runner.Describe(e.Exception), "AblaufPilot"); };
        MainWindow w;
        // Starting without settings or triggers would overwrite them with empty ones.
        try { w = new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Windows.MessageBox.Show(L.T("AblaufPilot kann nicht starten.\n\n", "AblaufPilot cannot start.\n\n") + Runner.Describe(e) + L.T("\n\nSchließ das andere Programm und starte AblaufPilot dann noch einmal.", "\n\nClose the other program, then start AblaufPilot again."), "AblaufPilot", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            return 1;
        }
        ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => w.Dispatcher.BeginInvoke(w.Front), null, -1, false);
        // Only once the program runs, because without a window it may end right away.
        if (args.Length == 0) w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send, () => w.Up());
        return app.Run();
    }

    /// <summary>Exit codes: 0 success, 1 the flow failed, 2 wrong usage, 3 cancelled with Ctrl+C.</summary>
    static async Task<int> Cli(string[] a)
    {
        if (a is ["list"]) { foreach (var f in Host.Store.List()) Console.WriteLine(f.Name); return 0; }
        if (a.Length < 2 || a[0] != "run") return Usage();
        var inputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var quiet = false;
        for (var i = 2; i < a.Length; i++)
        {
            if (a[i] == "--quiet") quiet = true;
            else if (a[i] == "--input" && i + 1 < a.Length && a[i + 1].IndexOf('=') is var p and > 0) { inputs[a[i + 1][..p]] = a[i + 1][(p + 1)..]; i++; }
            else return Usage();
        }
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        Flow flow;
        try { flow = Host.Store.Load(a[1]); } catch (Exception e) { Console.Error.WriteLine(Runner.Describe(e)); return 2; }
        // A typing mistake would otherwise run the flow with its default values.
        if (inputs.Keys.FirstOrDefault(k => !flow.Variables.Any(v => v.Direction != "out" && v.Name.Equals(k, StringComparison.OrdinalIgnoreCase))) is { } wrong)
        {
            var names = string.Join(", ", flow.Variables.Where(v => v.Direction != "out").Select(v => v.Name));
            Console.Error.WriteLine(L.T($"Die Eingabe „{wrong}“ gibt es in „{flow.Name}“ nicht. Vorhanden: {names}", $"\"{flow.Name}\" has no input \"{wrong}\". Available: {names}"));
            return 2;
        }
        var r = new Runner(Host.Actions, flow, new Host(), new() { Inputs = inputs });
        if (!quiet) r.Event += e => { if (e.Kind == RunEventKind.Log) Console.WriteLine($"{DateTime.Now:HH:mm:ss} {e.Level,-5} {e.Text}"); };
        var at = DateTime.Now;
        var res = await r.RunAsync(cts.Token);
        History.Add(new(flow.Name, at, res.Duration.TotalMilliseconds, res.Ok ? "ok" : res.Cancelled ? "stopped" : "failed", res.Error, res.ErrorStep, "@cli"));
        foreach (var o in res.Outputs) Console.WriteLine($"{o.Key}={Val.ToText(o.Value)}");
        if (res.Cancelled) return 3;
        if (!res.Ok) Console.Error.WriteLine(res.Error);
        return res.Ok ? 0 : 1;
    }
    static int Usage() { Console.Error.WriteLine(L.T("AblaufPilot run <Flow> [--input Name=Wert]… [--quiet]", "AblaufPilot run <flow> [--input name=value]… [--quiet]") + "\nAblaufPilot list\nAblaufPilot mcp"); return 2; }
}
