using System.ComponentModel;
using System.Diagnostics;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Scripts, programs, recycle bin and workstation. Nothing here changes the PC, ends foreign programs or puts anything into the recycle bin.</summary>
public sealed class SystemNachTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    [Theory] [InlineData(" ")] [InlineData(".exe")] [InlineData(" .EXE ")]
    public async Task An_empty_process_name_means_no_process(string name)
    {
        // Only asks. Ending processes with such a name would hit all programs of the user.
        foreach (var s in new[] { S("system.ifProcess", "process=" + name), S("system.waitProcess", "process=" + name, "timeout=1") }) Assert.Contains("Prozessname", await _l.Fails(s));
    }
    [Theory] [InlineData(" notepad.EXE ", "notepad")] [InlineData("a.exe.exe", "a.exe")] [InlineData("42", "42")]
    public void A_process_name_is_cut_to_what_Windows_lists(string given, string name) => Assert.Equal(name, SystemActions.ProcessName(given));
    [Theory] [InlineData("")] [InlineData(" ")] [InlineData(".exe")] [InlineData(" \t.EXE ")]
    public void Nothing_left_of_a_process_name_is_an_error(string given) => Assert.Throws<FlowException>(() => SystemActions.ProcessName(given));
}
