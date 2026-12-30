using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using ModelContextProtocol.Server;

namespace AblaufPilot.App;

public sealed class AgentSettings
{
    /// <summary>Off until the user turns it on.</summary>
    public bool Enabled { get; set; }
    /// <summary>build: never start anything | ask: only with the user's yes | free</summary>
    public string Level { get; set; } = "ask";
}

/// <summary>
/// Lets AI agents such as Claude Code, Codex or Hermes work with AblaufPilot over MCP. The agent starts "AblaufPilot.exe mcp", which only passes
/// bytes on to a pipe of the running app. So there is no network port, changes show up live, and approvals appear in the app.
/// </summary>
public sealed class AgentHost : IDisposable
{
    /// <summary>One pipe per data folder, like the single instance.</summary>
    public static string PipeName => "AblaufPilot-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Paths.Data.ToLowerInvariant())))[..16];
    readonly CancellationTokenSource _end = new();
    readonly Func<AgentTools> _tools;
    int _guests;
    public int Guests => _guests;

    /// <param name="tools">makes the tools for one connection</param>
    public AgentHost(Func<AgentTools> tools) { _tools = tools; _ = Task.Run(Listen); }

    async Task Listen()
    {
        while (!_end.IsCancellationRequested)
        {
            // Other Windows users cannot connect.
            NamedPipeServerStream p;
            try { p = new(PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { try { await Task.Delay(1000, _end.Token); } catch (OperationCanceledException) { } continue; }
            try { await p.WaitForConnectionAsync(_end.Token); }
            catch (Exception e) when (e is OperationCanceledException or IOException) { await p.DisposeAsync(); continue; }
            _ = Task.Run(async () => 
            {
                Interlocked.Increment(ref _guests);
                try { await using (p) await Serve(p, p, _tools(), _end.Token); }
                catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
                finally { Interlocked.Decrement(ref _guests); }
            });
        }
    }

    public static async Task Serve(Stream input, Stream output, AgentTools tools, CancellationToken ct)
    {
        var o = new McpServerOptions
        {
            ServerInfo = new() { Name = "ablaufpilot", Title = "AblaufPilot", Version = typeof(AgentHost).Assembly.GetName().Version!.ToString(3) },
            ServerInstructions = AgentTools.Instructions, ToolCollection = [.. tools.All()],
        };
        await using var t = new StreamServerTransport(input, output, "ablaufpilot");
        await using var s = McpServer.Create(t, o);
        try { await s.RunAsync(ct); } finally { tools.Leave(); }
    }

    public void Dispose() => _end.Cancel();
}

/// <summary>The command "AblaufPilot.exe mcp": standard input and output on one side, the running app on the other.</summary>
static class AgentRelay
{
    public static async Task<int> Run()
    {
        using var pipe = new NamedPipeClientStream(".", AgentHost.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            try { await pipe.ConnectAsync(500); }
            catch (TimeoutException) { StartApp(); await pipe.ConnectAsync(30000); }
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { Console.Error.WriteLine("AblaufPilot: " + e.Message); return 1; }
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        // Whichever side closes first ends the relay.
        try { await await Task.WhenAny(Pass(input, pipe), Pass(pipe, output)); } catch (IOException) { }
        Environment.Exit(0); // a blocked read of standard input would keep the process alive
        return 0;
    }
    static async Task Pass(Stream from, Stream to)
    {
        var b = new byte[65536];
        for (int n; (n = await from.ReadAsync(b)) > 0;) { await to.WriteAsync(b.AsMemory(0, n)); await to.FlushAsync(); }
    }

    static void StartApp()
    {
        var exe = Environment.ProcessPath!;
        // Some agents end everything they started when they close. Started by the desktop, AblaufPilot stays and can finish a running flow.
        if (!Home.Given)
            try
            {
                dynamic windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!)!;
                var hwnd = 0;
                windows.FindWindowSW(0, 0, 8, ref hwnd, 1).Document.Application.ShellExecute(exe, "--tray", Path.GetDirectoryName(exe), "open", 1);
                return;
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException or NullReferenceException or ArgumentException) { }
        using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "--tray") { UseShellExecute = true });
    }
}
