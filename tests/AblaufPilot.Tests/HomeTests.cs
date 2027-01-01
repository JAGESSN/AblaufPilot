namespace AblaufPilot.Tests;

public class HomeTests
{
    [Fact]
    public void TheGivenFolderHoldsEverything()
    {
        Assert.True(Home.Given); Assert.False(Home.Portable); Assert.False(Home.Stuck); Assert.Null(Home.Earlier);
        Assert.Equal(Path.Combine(Home.Data, "Flows"), Home.Flows);
        Assert.Equal(Home.Data, AblaufPilot.App.Paths.Data);
    }

    [Theory] [InlineData("\\")] [InlineData("/")] [InlineData("")] [InlineData("\\.")]
    public void TheEndOfTheGivenFolderMakesNoDifference(string end)
    {
        Assert.Equal(@"C:\Daten\Ablauf", Home.Folder(@"C:\Daten\Ablauf" + end)); Assert.Equal(@"C:\", Home.Folder(@"C:\"));
    }

    [Fact]
    public void WritingIsTriedWithoutLeavingAnything()
    {
        var d = Directory.CreateTempSubdirectory().FullName;
        Assert.True(Home.CanWrite(d)); Assert.Empty(Directory.GetFileSystemEntries(d));
        File.WriteAllText(Path.Combine(d, "datei"), "");
        Assert.False(Home.CanWrite(Path.Combine(d, "datei", "x")));
        Directory.Delete(d, true);
    }

    [Fact]
    public void EarlierFlowsAreCopiedAndNothingIsOverwritten()
    {
        string a = Directory.CreateTempSubdirectory().FullName, b = Directory.CreateTempSubdirectory().FullName;
        FlowStore old = new(a), now = new(b);
        foreach (var n in new[] { "Eins", "Zwei" }) old.Save(new() { Name = n, Description = "alt" });
        File.WriteAllText(Path.Combine(old.Dir("Eins"), "bild-1.png"), "x");
        now.Save(new() { Name = "Zwei", Description = "neu" });
        Assert.Equal(1, now.Adopt(a));
        Assert.True(File.Exists(Path.Combine(now.Dir("Eins"), "bild-1.png")));
        Assert.Equal("neu", now.Load("Zwei").Description);
        Assert.True(old.Exists("Eins"));
        Assert.Equal(2, Directory.GetDirectories(b).Length);
        Directory.Delete(a, true); Directory.Delete(b, true);
    }
}
