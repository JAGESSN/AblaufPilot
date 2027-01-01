using System.Drawing;
using System.Runtime.InteropServices;

namespace AblaufPilot.Actions;

static class InputActions
{
    static readonly string[] Buttons = ["left|Links|Left", "right|Rechts|Right", "middle|Mitte|Middle"];

    static Bitmap LoadImage(Ctx c)
    {
        var f = c.Path("image");
        if (!File.Exists(f)) throw new FlowException(L.T($"Bild nicht gefunden: {f}", $"Image not found: {f}"));
        using var m = new MemoryStream(File.ReadAllBytes(f));
        try { using var b = new Bitmap(m); return new Bitmap(b); } catch (ArgumentException e) { throw new FlowException(L.T($"Die Bilddatei kann nicht gelesen werden: {f}", $"The image file cannot be read: {f}"), e); }
    }
    static Rectangle? OnScreen(Bitmap needle, double tol)
    {
        var s = Native.Screen;
        using var shot = Native.Capture(s);
        if (Native.FindImage(shot, needle, tol) is not { } r) return null;
        r.Offset(s.Location);
        return r;
    }
    static ActionDef ImageOption(this ActionDef a) => a.P("image", "image", "Bild", "Image", true).Num("tolerance", "Toleranz (%)", "Tolerance (%)", "5");
    static async Task<Rectangle> WaitImage(Ctx c)
    {
        using var img = LoadImage(c);
        Rectangle? r = null;
        var tol = c.Num("tolerance");
        if (!await c.Until(() => Task.FromResult((r = OnScreen(img, tol)) is not null), Math.Max(0.1, c.Num("timeout")), 300))
            throw new FlowException(L.T("Das Bild ist auf dem Bildschirm nicht zu finden.", "The image was not found on the screen."));
        return r!.Value;
    }
    static async Task MoveAndClick(Ctx c, Rectangle r)
    {
        int x = r.X + r.Width / 2, y = r.Y + r.Height / 2;
        await Native.MoveTo(x, y, true, c.Ct);
        c.Out("X", x); c.Out("Y", y);
        if (c.Text("click") is var k && k != "none") await Native.Click(k == "right" ? "right" : "left", k == "double" ? 2 : 1, c.Ct);
    }
    static ActionDef ClickOption(this ActionDef a) => a.Enum("click", "Danach klicken", "Then click", "none|Nein|No", "left|Linksklick|Left click", "double|Doppelklick|Double click", "right|Rechtsklick|Right click").Out("X", "X", "X").Out("Y", "Y", "Y");

    /// <summary>Windows takes the current layout for an unknown one and says nothing.</summary>
    internal static bool IsLayout(string id)
    {
        if (id.Length is 0 or > 8 || !id.All(char.IsAsciiHexDigit)) return false;
        using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Keyboard Layouts\" + id.PadLeft(8, '0')); return k is not null;
    }

    public static void Register(Registry r)
    {
        var g = r.Group("mouse", "Maus", "Mouse", "mouse");
        g.Add("click", "Maus klicken", "Send mouse click").Enum("button", "Taste", "Button", Buttons).Enum("event", "Art", "Event", "click|Klick|Click", "double|Doppelklick|Double click", "down|Drücken|Press", "up|Loslassen|Release")
            .Num("x", "X (leer = aktuelle Position)", "X (empty = current)", req: false).Num("y", "Y", "Y", req: false).Do(async c =>
            {
                var (x, y) = (c.NumOr("x"), c.NumOr("y"));
                if (x is null != y is null) throw new FlowException(L.T("Für eine feste Stelle braucht es X und Y. Lass beide leer, um an der aktuellen Position zu klicken.", "A fixed spot needs both X and Y. Leave both empty to click at the current position."));
                if (x is { } px && y is { } py) await Native.MoveTo((int)px, (int)py, false, c.Ct);
                var b = c.Text("button");
                switch (c.Text("event")) { case "down": Native.MouseButton(b, true); c.Runner.Own(new Held(b switch { "right" => 2, "middle" => 4, _ => 1 }, () => Native.MouseButton(b, false))); break; case "up": Native.MouseButton(b, false); break; case var e: await Native.Click(b, e == "double" ? 2 : 1, c.Ct); break; }
            });
        g.Add("move", "Maus bewegen", "Move mouse").Num("x", "X", "X", "0").Num("y", "Y", "Y", "0").Enum("relativeTo", "Bezogen auf", "Relative to", "screen|Bildschirm|Screen", "window|Aktives Fenster|Active window", "mouse|Aktuelle Position|Current position").Bool("smooth", "Fließend bewegen", "Move smoothly", true).Do(async c =>
        {
            int x = c.Int("x"), y = c.Int("y");
            var rel = c.Text("relativeTo");
            if (rel == "mouse") { x += Native.Cursor.X; y += Native.Cursor.Y; }
            else if (rel == "window") { var w = WindowRef.From(Native.GetForegroundWindow()).Bounds; x += w.X; y += w.Y; }
            await Native.MoveTo(x, y, c.Bool("smooth"), c.Ct);
        });
        g.Add("position", "Mausposition lesen", "Get mouse position").Out("X", "X", "X").Out("Y", "Y", "Y").Do(c => { var p = Native.Cursor; c.Out("X", p.X); c.Out("Y", p.Y); });
        g.Add("scroll", "Mausrad drehen", "Scroll mouse wheel").Num("amount", "Rasten (negativ = nach unten)", "Notches (negative = down)", "-3").Bool("horizontal", "Waagerecht", "Horizontal").Do(c => Native.Wheel(Math.Clamp(c.Int("amount"), -1000, 1000) * 120, c.Bool("horizontal")));
        g.Add("drag", "Mit der Maus ziehen", "Drag with mouse").Num("fromX", "Von X", "From X").Num("fromY", "Von Y", "From Y").Num("toX", "Nach X", "To X").Num("toY", "Nach Y", "To Y").Do(async c =>
        {
            await Native.MoveTo(c.Int("fromX"), c.Int("fromY"), true, c.Ct);
            Native.MouseButton("left", true);
            try { await Task.Delay(80, c.Ct); await Native.MoveTo(c.Int("toX"), c.Int("toY"), true, c.Ct); await Task.Delay(80, c.Ct); }
            finally { Native.LetGo(() => Native.MouseButton("left", false)); }
        });
        g.Add("toImage", "Maus auf Bild bewegen", "Move mouse to image").ImageOption().Num("timeout", "Höchstens suchen (s)", "Search for at most (s)", "10").ClickOption().Do(async c => await MoveAndClick(c, await WaitImage(c)));
        g.Add("toText", "Maus auf Text bewegen (OCR)", "Move mouse to text on screen (OCR)").Text("text", "Text", "Text", true).Num("timeout", "Höchstens suchen (s)", "Search for at most (s)", "10").ClickOption().Do(async c =>
        {
            Rectangle? hit = null;
            var t = c.Text("text");
            if (!await c.Until(async () => (hit = await Ocr.FindOnScreen(t)) is not null, Math.Max(0.1, c.Num("timeout")), 300)) throw new FlowException(L.T($"Der Text „{t}“ ist auf dem Bildschirm nicht zu finden.", $"The text \"{t}\" was not found on the screen."));
            await MoveAndClick(c, hit!.Value);
        });
        g.Add("wait", "Auf Mauszustand warten", "Wait for mouse").Enum("state", "Bis der Zeiger", "Until pointer", "moves|Sich bewegt|Moves", "wait|Beschäftigt ist|Becomes busy", "ready|Bereit ist|Is ready").Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30").Do(c =>
        {
            var p = Native.Cursor;
            return c.WaitFor(() => Task.FromResult(c.Text("state") switch { "moves" => Native.Cursor != p, "wait" => CursorBusy(), _ => !CursorBusy() }), c.Num("timeout"), 50);
        });
        g.Add("ifImage", "Wenn Bild sichtbar", "If image", Shape.If).ImageOption().Enum("state", "Prüfen", "Check", "visible|Ist sichtbar|Is visible", "hidden|Ist nicht sichtbar|Is not visible").If(c => { using var i = LoadImage(c); return OnScreen(i, c.Num("tolerance")) is not null == (c.Text("state") == "visible"); });
        g.Add("waitImage", "Auf Bild warten", "Wait for image").ImageOption().Enum("state", "Bis es", "Until it", "visible|Erscheint|Appears", "hidden|Verschwindet|Disappears").Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "30")
            .Do(async c => { using var i = LoadImage(c); var want = c.Text("state") == "visible"; var tol = c.Num("tolerance"); await c.WaitFor(() => Task.FromResult(OnScreen(i, tol) is not null == want), c.Num("timeout"), 300); });

        g = r.Group("keys", "Tastatur", "Keyboard", "keyboard");
        g.Add("send", "Tasten senden", "Send keys").Multi("keys", "Text und Tasten, z. B. Hallo{Enter}{Ctrl+S}", "Text and keys, e.g. Hello{Enter}{Ctrl+S}", true).Num("delay", "Pause zwischen Tasten (ms)", "Delay between keys (ms)", "10").Do(c => Native.SendKeys(c.Text("keys"), Math.Clamp(c.Int("delay"), 0, 60000), c.Ct));
        g.Add("press", "Taste drücken oder loslassen", "Press or release key").P("key", "key", "Taste(n), z. B. Ctrl+Shift", "Key(s), e.g. Ctrl+Shift", true).Enum("action", "Aktion", "Action", "down|Drücken und halten|Press and hold", "up|Loslassen|Release").Do(c => 
        {
            var down = c.Text("action") == "down";
            foreach (var k in Native.Combo(c.Text("key"))) { Native.Key(k, down); if (down) c.Runner.Own(new Held(k, () => Native.Key(k, false))); }
        });
        g.Add("toggle", "Feststelltaste setzen", "Set key state").Enum("key", "Taste", "Key", "CapsLock|Feststelltaste|Caps Lock", "NumLock|Num|Num Lock", "ScrollLock|Rollen|Scroll Lock").Enum("state", "Zustand", "State", "on|An|On", "off|Aus|Off").Do(async c =>
        {
            var k = Native.Vk(c.Text("key"));
            if ((Native.GetKeyState(k) & 1) == 1 != (c.Text("state") == "on")) await Native.Press([k], c.Ct);
        });
        g.Add("waitShortcut", "Auf Tastenkombination warten", "Wait for shortcut key").P("key", "key", "Tasten, z. B. Ctrl+F9", "Keys, e.g. Ctrl+F9", true).Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "0").Do(c => { var k = Native.Combo(c.Text("key")); return c.WaitFor(() => Task.FromResult(k.All(x => Native.GetAsyncKeyState(x) < 0)), c.Num("timeout"), 20); });
        g.Add("getLayout", "Tastaturlayout lesen", "Get keyboard identifier").Out("KeyboardLayoutId", "Layout", "Layout").Do(c => c.Out("KeyboardLayoutId", (Native.GetKeyboardLayout(Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _)) & 0xFFFF).ToString("X8")));
        g.Add("setLayout", "Tastaturlayout setzen", "Set keyboard identifier").Text("id", "Layout, z. B. 00000407 (Deutsch)", "Layout, e.g. 00000409 (US)", true, "00000407").Do(c => { var id = c.Text("id").Trim(); var h = IsLayout(id) ? Native.LoadKeyboardLayout(id.PadLeft(8, '0'), 1) : 0; if (h == 0) throw new FlowException(L.T("Dieses Layout ist nicht verfügbar.", "This layout is not available.")); Native.PostMessage(Native.GetForegroundWindow(), 0x50, 0, h); });
        g.Add("block", "Maus und Tastatur sperren", "Block input").Enum("state", "Eingaben", "Input", "on|Sperren|Block", "off|Freigeben|Unblock").Do(c =>
        {
            var on = c.Text("state") == "on";
            if (!Blocker.Set(on)) throw new FlowException(L.T("Dafür muss AblaufPilot als Administrator laufen.", "AblaufPilot must run as administrator for this."));
            if (on) c.Runner.Own(new Unblock());
        });
    }
    /// <summary>Nothing stays pressed when a flow ends or stops between pressing and releasing.</summary>
    sealed class Held(int vk, Action release) : IAsyncDisposable { public ValueTask DisposeAsync() { Native.LetGo(() => { if (Native.Locked) throw new FlowException(""); if (Native.GetAsyncKeyState(vk) < 0) release(); }); return default; } }
    sealed class Unblock : IAsyncDisposable { public ValueTask DisposeAsync() { Blocker.Set(false); return default; } }

    static bool CursorBusy()
    {
        var i = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        GetCursorInfo(ref i);
        return i.hCursor == LoadCursor(0, 32514) || i.hCursor == LoadCursor(0, 32650);
    }
    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public nint hCursor; public int x, y; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO i);
    [DllImport("user32.dll")] static extern nint LoadCursor(nint inst, nint id);
}
