using System.Diagnostics;

namespace AblaufPilot.Tests;

/// <summary>tools/build-portable.ps1 with Windows PowerShell 5.1. node, npm and dotnet are only stand-ins that build nothing.</summary>
public sealed class BuildScriptTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("ablaufpilot-bau-").FullName;
    string _root;
    string Exe => Path.Combine(_root, "artifacts", "portable", "AblaufPilot.exe");
    string Calls => Path.Combine(_dir, "aufrufe.txt");

    public BuildScriptTests()
    {
        _root = Path.Combine(_dir, "bau ü");
        Directory.CreateDirectory(Path.Combine(_root, "tools")); Directory.CreateDirectory(Path.Combine(_dir, "bin"));
        foreach (var s in new[] { "build-portable", "commit", "push" }) File.Copy(Path.Combine(Repo(), "tools", s + ".ps1"), Path.Combine(_root, "tools", s + ".ps1"));
        File.WriteAllText(Path.Combine(_root, "VERSION"), "1.2.3\n");
        void Fake(string name, string text) => File.WriteAllText(Path.Combine(_dir, "bin", name + ".cmd"), "@echo off\r\necho " + name + " %*>>\"" + Calls + "\"\r\n" + text);
        Fake("node", "echo v24.0.0\r\n"); Fake("npm", "exit /b 0\r\n");
        Fake("dotnet", "if \"%1\"==\"--list-sdks\" echo 10.0.100 [x]\r\nif not \"%1\"==\"publish\" exit /b 0\r\n:next\r\nif \"%~1\"==\"-o\" (mkdir \"%~2\" & echo neu>\"%~2\\AblaufPilot.exe\" & exit /b 0)\r\nshift\r\ngoto next\r\n");
    }
    public void Dispose() { foreach (var f in Directory.GetFiles(_dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_dir, true); }
    static string Repo() { var d = AppContext.BaseDirectory; while (!File.Exists(Path.Combine(d, "VERSION"))) d = Path.GetDirectoryName(d)!; return d; }

    async Task<(int Code, string Text)> Run(string script, params string[] args)
    {
        var i = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(_root, "tools", script + ".ps1"), .. args]) { CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        i.Environment["PATH"] = Path.Combine(_dir, "bin") + ";" + Environment.SystemDirectory;
        using var p = Process.Start(i)!;
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync(); await p.WaitForExitAsync();
        // PowerShell breaks its error lines where it likes.
        return (p.ExitCode, (await o + await e).Replace("\r\n", ""));
    }

    [Theory] [InlineData("build-portable")] [InlineData("commit")] [InlineData("push")]
    public async Task A_mistyped_switch_stops_the_script_before_it_does_anything(string script)
    {
        var (code, text) = await Run(script, "-SkipTets");
        Assert.NotEqual(0, code); Assert.Contains("SkipTets", text); Assert.DoesNotContain("development", text); Assert.False(File.Exists(Calls));
    }

    [Fact]
    public async Task A_write_protected_exe_is_replaced_and_one_in_use_is_named()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Exe)!);
        foreach (var f in new[] { Exe, Exe + ".sha256" }) { File.WriteAllText(f, "alt"); File.SetAttributes(f, FileAttributes.ReadOnly); }
        var (code, text) = await Run("build-portable", "-SkipTests");
        Assert.True(code == 0, text); Assert.Equal("neu", File.ReadAllText(Exe).Trim()); Assert.Contains("AblaufPilot.exe", File.ReadAllText(Exe + ".sha256"));
        File.Delete(Calls);
        using (File.Open(Exe, FileMode.Open, FileAccess.Read, FileShare.Read)) (code, text) = await Run("build-portable", "-SkipTests");
        Assert.NotEqual(0, code); Assert.Contains("laeuft gerade", text); Assert.DoesNotContain("npm", File.ReadAllText(Calls));
    }

    [Fact]
    public async Task The_path_may_contain_brackets()
    {
        var to = Path.Combine(_dir, "bau [1]"); Directory.Move(_root, to); _root = to;
        foreach (var round in new[] { 1, 2 }) // the second time an EXE is already there
        {
            var (code, text) = await Run("build-portable", "-SkipTests");
            Assert.True(code == 0, text); Assert.Equal("neu", File.ReadAllText(Exe).Trim()); Assert.Contains("v1.2.3", text);
        }
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts", "portable-build")));
        foreach (var s in new[] { "commit", "push" }) Assert.DoesNotContain("Set-Location", (await Run(s)).Text);
    }
}
