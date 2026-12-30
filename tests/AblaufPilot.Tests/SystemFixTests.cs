using System.Diagnostics;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Bugs around windows, consoles, input and browsers. Only touches windows and processes the test starts itself.</summary>
public sealed class SystemFixTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    static Step W(string command, params string[] more) => S("cmd.write", ["session=%CmdSession%", "command=" + command, .. more]);
    static Step Wait(string text, string timeout = "10") => S("cmd.wait", "session=%CmdSession%", "text=" + text, "timeout=" + timeout);
    static Step Read() => S("cmd.read", "session=%CmdSession%");

    [Theory] [InlineData("Müller Übersicht")] [InlineData("Łódź Привет 日本 😀")]
    public async Task Cmd_session_keeps_every_character(string text)
    {
        Directory.CreateDirectory(_l.At(text));
        await _l.Ok(S("cmd.open"), W("echo " + text), Read()); Assert.Contains(">" + text + "\n", _l["CmdOutput"]);
        await _l.Ok(S("cmd.open"), W($"cd \"{text}\""), W("cd"), Read()); Assert.Contains(">" + _l.At(text) + "\n", _l["CmdOutput"]);
    }
    [Fact] public async Task Cmd_session_answers_questions_and_keeps_its_state()
    {
        await _l.Ok(S("cmd.open"), W("set /p N=Name?"), Wait("Name?"), W("Jö", "enter=false"), W("rg\tX"), W("echo [%%N%%]\necho zwei"), W("cmd /c exit 3"), W("echo Code %%errorlevel%% ä"), W("dir gibtsnicht"), Read());
        Assert.Matches(@"(?s)Name\?.*>\[Jörg\tX\]\n.*>zwei\n.*>Code 3 ä\n", _l["CmdOutput"]);
    }
}
