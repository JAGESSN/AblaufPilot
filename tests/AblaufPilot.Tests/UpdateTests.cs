using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using AblaufPilot.App;

namespace AblaufPilot.Tests;

/// <summary>A made-up GitHub and an EXE that is only a file.</summary>
public sealed class UpdateTests : IDisposable
{
    const string Files = "https://example.invalid/releases/";
    static readonly string Real = typeof(Updates).Assembly.Location; // carries the product name and a version
    static readonly string Version = typeof(Updates).Assembly.GetName().Version!.ToString(3);
    readonly string _dir = Directory.CreateTempSubdirectory("ablauf pilot ü ").FullName;
    readonly List<string> _asked = [];
    readonly List<UpdateState> _states = [];
    byte[] _new = File.ReadAllBytes(Real);
    string _tag = "v" + Version, _files = Files;
    string? _sum;
    long? _size;
    HttpStatusCode _status = HttpStatusCode.OK;
    Func<Stream>? _body;
    string Exe => Path.Combine(_dir, "Mein Pilot.exe");
    string Beside(string end) => Path.Combine(_dir, "Mein Pilot" + end);

    public UpdateTests() { L.Lang = "de"; File.WriteAllText(Exe, "alt"); File.Delete(Paths.In("update.json")); }
    public void Dispose() { File.Delete(Paths.In("update.json")); Directory.Delete(_dir, true); }

    sealed class Net(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(f(r));
    }
    HttpResponseMessage Answer(HttpRequestMessage r)
    {
        var u = r.RequestUri!.ToString();
        _asked.Add(u);
        Assert.Equal("AblaufPilot", r.Headers.UserAgent.ToString());
        if (_status != HttpStatusCode.OK) return new(_status);
        if (u.EndsWith("latest")) return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { tag_name = _tag, html_url = _files + "tag/" + _tag, assets = new[] {
            new { name = "AblaufPilot.exe", browser_download_url = _files + "AblaufPilot.exe", size = _size ?? _new.Length }, new { name = "AblaufPilot.exe.sha256", browser_download_url = _files + "AblaufPilot.exe.sha256", size = 80L } } })) };
        if (u.EndsWith(".sha256")) return new(HttpStatusCode.OK) { Content = new StringContent((_sum ?? Convert.ToHexString(SHA256.HashData(_new)).ToLowerInvariant()) + "  AblaufPilot.exe\n") };
        return new(HttpStatusCode.OK) { Content = _body is { } b ? new StreamContent(b()) : new ByteArrayContent(_new) };
    }
    Updates Make(string now = "0.0.1", bool can = true) => new(s => { lock (_states) _states.Add(s); }, can, Exe, System.Version.Parse(now), "https://example.invalid/latest", Files, new Net(Answer));
    static readonly UpdateSettings On = new() { Mode = "on" };
    void Untouched() { Assert.Equal("alt", File.ReadAllText(Exe)); Assert.Equal([Exe], Directory.GetFileSystemEntries(_dir)); }

    [Theory, InlineData("0.1.99", "v0.1.352", true), InlineData("0.1.352", "v0.1.352", false), InlineData("0.2.0", "v0.1.352", false), InlineData("0.1.352", "v1.0.0", true), InlineData("0.1.357", "v0.2.358", true)]
    public async Task Only_a_higher_version_is_offered(string now, string tag, bool offered)
    {
        _tag = tag;
        using var u = Make(now);
        var s = await u.Check();
        Assert.Equal(offered ? "found" : "idle", s.Stage);
        Assert.Equal(offered ? tag[1..] : null, s.Version);
        Assert.NotNull(s.Checked);
    }

    [Fact]
    public async Task Nothing_is_asked_without_a_yes_and_then_once_a_day()
    {
        using var u = Make();
        foreach (var m in new[] { "unasked", "off" }) Assert.False(await u.Daily(new() { Mode = m }));
        Assert.Empty(_asked);
        Assert.True(await u.Daily(On)); Assert.False(await u.Daily(On));
        Assert.Single(_asked);
        // The next start still knows it and asks nobody.
        using var again = Make();
        Assert.Equal("found", again.State.Stage);
        Assert.False(await again.Daily(On)); Assert.Single(_asked);
    }

    [Fact]
    public async Task A_skipped_version_is_not_announced()
    {
        using var u = Make();
        Assert.False(await u.Daily(new() { Mode = "on", Skipped = Version }));
        Assert.Equal("found", u.State.Stage);
    }

    [Fact]
    public async Task A_build_that_is_not_portable_never_asks()
    {
        using var u = Make(can: false);
        Assert.False((await u.Check()).Can); Assert.False(await u.Daily(On)); Assert.Empty(_asked);
        await Assert.ThrowsAsync<FlowException>(u.Load);
    }

    [Theory, InlineData(HttpStatusCode.NotFound), InlineData(HttpStatusCode.Forbidden), InlineData(HttpStatusCode.InternalServerError)]
    public async Task Problems_are_told_by_hand_and_silent_every_day(HttpStatusCode status)
    {
        _status = status;
        using var u = Make();
        Assert.False(await u.Daily(On));
        await Assert.ThrowsAsync<FlowException>(u.Check);
        Assert.Equal("idle", u.State.Stage); Assert.Null(u.State.Checked);
    }

    [Fact]
    public async Task Downloads_from_elsewhere_are_refused()
    {
        _files = "https://example.com/releases/";
        using var u = Make();
        await Assert.ThrowsAsync<FlowException>(u.Check);
        Assert.Single(_asked);
    }

    [Fact]
    public async Task A_good_download_takes_the_place_and_the_name_of_the_exe()
    {
        using var u = Make();
        await u.Check();
        Assert.True(await u.Load());
        Assert.Equal("ready", u.State.Stage);
        var started = "";
        await u.Replace(x => { started = x; Assert.Equal(_new, File.ReadAllBytes(x)); return Task.FromResult(true); });
        Assert.Equal(Exe, started);
        Assert.Equal("alt", File.ReadAllText(Beside(".vorher.exe")));
        Assert.Contains(_states, s => s is { Stage: "loading", Percent: 100 });
        using var next = Make(Version);
        Assert.Equal("idle", next.State.Stage);
        next.Clean(Path.GetTempPath());
        Assert.Equal([Exe], Directory.GetFileSystemEntries(_dir));
    }

    [Fact]
    public async Task A_write_protected_exe_can_be_updated_again_and_again()
    {
        File.SetAttributes(Exe, FileAttributes.ReadOnly);
        for (var i = 0; i < 2; i++)
        {
            using var u = Make();
            await u.Check(); await u.Load();
            await u.Replace(_ => Task.FromResult(true));
            File.SetAttributes(Exe, FileAttributes.ReadOnly);
        }
        Assert.Equal(_new, File.ReadAllBytes(Beside(".vorher.exe")));
        File.SetAttributes(Beside(".vorher.exe"), FileAttributes.ReadOnly);
        using (var next = Make(Version)) next.Clean(Path.GetTempPath());
        Assert.Equal([Exe], Directory.GetFileSystemEntries(_dir));
        File.SetAttributes(Exe, FileAttributes.Normal);
    }

    [Fact]
    public async Task A_version_that_does_not_start_is_taken_back()
    {
        using var u = Make();
        await u.Check(); await u.Load();
        await Assert.ThrowsAsync<FlowException>(() => u.Replace(_ => Task.FromResult(false)));
        Untouched(); Assert.Equal("found", u.State.Stage);
        await u.Load();
        await Assert.ThrowsAsync<FlowException>(() => u.Replace(_ => throw new System.ComponentModel.Win32Exception(193)));
        Untouched();
    }

    [Fact]
    public async Task An_exe_in_use_stays_and_the_download_waits()
    {
        using var u = Make();
        await u.Check(); await u.Load();
        using (File.Open(Exe, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var text = (await Assert.ThrowsAsync<FlowException>(() => u.Replace(_ => Task.FromResult(true)))).Message;
            Assert.Contains("Von einem anderen Programm geöffnet", text); Assert.DoesNotContain("process", text);
        }
        Assert.Equal("ready", u.State.Stage); Assert.Equal("alt", File.ReadAllText(Exe));
        await u.Replace(_ => Task.FromResult(true));
    }

    [Theory, InlineData("sum"), InlineData("size"), InlineData("other"), InlineData("version")]
    public async Task A_wrong_file_is_thrown_away(string what)
    {
        if (what == "sum") _sum = new('0', 64);
        if (what == "size") _size = 1000;
        if (what == "other") _new = [1, 2, 3];
        if (what == "version") _tag = "v99.0.0";
        using var u = Make();
        await u.Check();
        await Assert.ThrowsAsync<FlowException>(u.Load);
        Untouched(); Assert.Equal("found", u.State.Stage);
    }

    [Fact]
    public async Task A_torn_download_leaves_nothing()
    {
        _body = () => new Torn(_new);
        using var u = Make();
        await u.Check();
        Assert.Contains("GitHub ist gerade nicht erreichbar", (await Assert.ThrowsAsync<FlowException>(u.Load)).Message);
        Untouched(); Assert.Equal("found", u.State.Stage);
    }
    sealed class Torn(byte[] b) : MemoryStream(b)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> to, CancellationToken c = default) => Position > 200000 ? throw new IOException("weg") : base.ReadAsync(to, c);
    }

    [Fact]
    public async Task Cancelling_leaves_nothing()
    {
        Updates? u = null;
        using (u = new(s => { if (s is { Stage: "loading", Percent: > 0 }) u!.Cancel(); }, true, Exe, new(0, 0, 1), "https://example.invalid/latest", Files, new Net(Answer)))
        {
            await u.Check();
            Assert.False(await u.Load());
            Untouched(); Assert.Equal("found", u.State.Stage);
        }
    }

    [Fact]
    public void Only_unpacked_versions_are_deleted()
    {
        string temp = Path.Combine(_dir, ".net"), old = Path.Combine(temp, "AblaufPilot", "abc"), busy = Path.Combine(temp, "AblaufPilot", "def"), mine = Path.Combine(_dir, "Wichtig"), up = Path.Combine(temp, "AblaufPilot");
        foreach (var d in new[] { old, busy, mine }) { Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "x"), "x"); }
        Paths.Write("update.json", new Updates.Memory { Unpacked = [old + "\\", busy, mine, up, Path.Combine(old, "..", "..", "..", "Wichtig"), "", AppContext.BaseDirectory] });
        using (var u = Make())
        using (File.OpenRead(Path.Combine(busy, "x"))) u.Clean(temp);
        Assert.False(Directory.Exists(old)); Assert.True(File.Exists(Path.Combine(busy, "x"))); Assert.True(File.Exists(Path.Combine(mine, "x"))); Assert.True(Directory.Exists(up));
        Assert.Equal([busy], Paths.Read<Updates.Memory>("update.json").Unpacked);
        using (var u = Make()) u.Clean(temp);
        Assert.False(Directory.Exists(busy));
    }

    [Fact]
    public void No_flow_starts_during_the_restart()
    {
        var r = new Runs((_, _) => { });
        Assert.True(r.TryClose());
        Assert.Null(r.TryStart("egal", new(), "@manual"));
        r.Reopen();
        Assert.Throws<FlowException>(() => r.Start("gibt es nicht", new()));
    }
}
