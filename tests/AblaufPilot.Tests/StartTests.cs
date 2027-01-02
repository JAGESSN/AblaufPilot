using System.Windows;
using System.Windows.Interop;
using AblaufPilot.App;

namespace AblaufPilot.Tests;

/// <summary>How the program starts. No window is ever shown here.</summary>
public sealed class StartTests
{
    [Theory]
    [InlineData(0, 0, 965, 583, -237, -158, 1440, 900, 0, 0, 965, 583)] // 1206x779 at 125 %
    [InlineData(0, 0, 1536, 824, 48, -38, 1440, 900, 48, 0, 1440, 824)] // 1920x1080 at 125 %
    [InlineData(-1280, 40, 1280, 680, -900, 300, 1440, 900, -1280, 40, 1280, 680)] // a second screen on the left
    [InlineData(0, 0, 1920, 1040, 240, 70, 1440, 900, 240, 70, 1440, 900)]
    [InlineData(0, 0, 1920, 1040, 1500, 900, 1000, 700, 1500, 900, 1000, 700)] // moved half out on purpose
    [InlineData(0.1, 0.2, 964.7, 583.3, 5, 5, 1440, 900, 0.1, 0.2, 964.7, 583.3)]
    public void A_window_never_gets_larger_than_the_screen(double ax, double ay, double aw, double ah, double x, double y, double w, double h, double tx, double ty, double tw, double th)
    {
        var (min, at) = MainWindow.Fit(new Rect(ax, ay, aw, ah), new Rect(x, y, w, h));
        Assert.Equal((tx, ty, tw, th), (Math.Round(at.X, 6), Math.Round(at.Y, 6), at.Width, at.Height));
        // Windows cuts off a maximised window that may not be as small as the screen.
        Assert.Equal(new Size(Math.Min(960, aw), Math.Min(600, ah)), min);
    }

    [Theory] [InlineData("de", "fehlt")] [InlineData("en", "missing")]
    public void A_missing_WebView2_is_named_before_any_window_opens(string lang, string word)
    {
        var d = Directory.CreateTempSubdirectory("ablaufpilot-ohne-webview2-").FullName; L.Lang = lang;
        try { var why = MainWindow.Blocked(d)!; Assert.Contains("WebView2", why); Assert.Contains(word, why); Assert.Contains("https://developer.microsoft.com/microsoft-edge/webview2/", why); }
        finally { L.Lang = "de"; Directory.Delete(d, true); }
    }

    [Theory]
    [InlineData("\"C:\\a b\\AblaufPilot.exe\" --tray", true)] [InlineData("\"c:\\A B\\ablaufpilot.EXE\" --tray", true)]
    [InlineData("\"C:\\b\\AblaufPilot.exe\" --tray", false)] [InlineData("C:\\a b\\AblaufPilot.exe", false)] [InlineData("", false)] [InlineData(null, false)]
    public void Starting_with_Windows_is_on_only_for_the_copy_that_is_started(string? entry, bool on) => Assert.Equal(on, Api.Starts(entry, @"C:\a b\AblaufPilot.exe"));

    [Fact]
    public void A_path_that_is_too_long_for_WebView2_is_named()
    {
        L.Lang = "de";
        Assert.Contains("zu lang", MainWindow.Blocked(profile: new('x', 238)));
        Assert.DoesNotContain("zu lang", MainWindow.Blocked(profile: new('x', 237)) ?? "");
    }

    [Fact]
    public void A_window_that_cannot_open_says_why_in_plain_words()
    {
        L.Lang = "de";
        var e = new System.Runtime.InteropServices.COMException("Starten des Servers fehlgeschlagen", unchecked((int)0x80080005));
        Assert.Contains("voll", MainWindow.Why(e, 1000)); Assert.DoesNotContain("Servers", MainWindow.Why(e, 1000));
        foreach (var free in new long?[] { null, 1L << 33 }) { var t = MainWindow.Why(e, free); Assert.DoesNotContain("voll", t); Assert.Contains("WebView2", t); Assert.Contains("Servers", t); }
    }

    [Fact]
    public Task The_window_fits_before_it_is_shown() => AblaufPilot.Actions.Native.Sta(() =>
    {
        var w = new Window { Width = 20000, Height = 20000, MinWidth = 15000, MinHeight = 15000, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        w.SourceInitialized += (_, _) => MainWindow.Fit(w);
        var h = new WindowInteropHelper(w).EnsureHandle();
        try
        {
            Assert.False(w.IsVisible);
            var area = System.Windows.Forms.Screen.FromHandle(h).WorkingArea; var d = System.Windows.Media.VisualTreeHelper.GetDpi(w);
            Assert.Equal((area.X / d.DpiScaleX, area.Y / d.DpiScaleY, area.Width / d.DpiScaleX, area.Height / d.DpiScaleY), (w.Left, w.Top, w.Width, w.Height));
            Assert.InRange(w.MinWidth, 1, 960); Assert.InRange(w.MinHeight, 1, 600);
        }
        finally { w.Close(); }
        return 0;
    });
}
