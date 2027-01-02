using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace AblaufPilot.Actions;

static class FileActions
{
    static ActionDef EncOption(this ActionDef a, params string[] first) => a.Enum("encoding", "Kodierung", "Encoding", [.. first, "utf8|UTF-8|UTF-8", "utf8bom|UTF-8 mit BOM|UTF-8 with BOM", "utf16|UTF-16|UTF-16", "ansi|Westeuropäisch|Western European", "ascii|ASCII|ASCII"]);
    static ActionDef IfExists(this ActionDef a) => a.Enum("exists", "Wenn Ziel vorhanden", "If target exists", "skip|Überspringen|Skip", "overwrite|Überschreiben|Overwrite", "error|Fehler auslösen|Throw error");

    /// <summary>A single path, a pattern such as C:\Data\*.pdf, a list of files or one path per line.</summary>
    internal static List<string> Files(Ctx c, string p)
    {
        var dir = c.Runner.Host.FlowDir(c.Runner.Flow.Name);
        var res = new List<string>();
        foreach (var item in Val.ToList(c.Value(p)))
        {
            var s = Val.Raw(item).Trim().Trim('"');
            if (s.Length == 0) continue;
            var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(s), dir);
            var name = Path.GetFileName(full);
            if (name.IndexOfAny(['*', '?']) >= 0) NeedDir(Path.GetDirectoryName(full)!);
            if (name.IndexOfAny(['*', '?']) >= 0) res.AddRange(Directory.GetFiles(Path.GetDirectoryName(full)!, name));
            else if (File.Exists(full)) res.Add(full);
            else throw new FlowException(L.T($"Datei nicht gefunden: {full}", $"File not found: {full}"));
        }
        return res;
    }

    /// <summary>False when an existing target is to be skipped.</summary>
    static bool MayWrite(Ctx c, string target) => !Path.Exists(target) || c.Text("exists") switch
    {
        "overwrite" => true, "skip" => false, _ => throw new FlowException(L.T($"Gibt es schon: {target}", $"Already exists: {target}")),
    };

    static string Today(string format)
    {
        try { return DateTime.Now.ToString(format); } catch (FormatException e) { throw new FlowException(L.T($"„{format}“ ist kein gültiges Datumsformat. Beispiel: yyyy-MM-dd", $"\"{format}\" is not a valid date format. Example: yyyy-MM-dd"), e); }
    }
    /// <summary>Windows does not say which file could not be moved.</summary>
    static void MoveFile(string from, string to)
    {
        try { File.Move(from, to, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException && Runner.FileError(e, $"{from} → {to}") is { } t) { throw new FlowException(t, e); }
    }
    static void NeedDir(string d) { if (!Directory.Exists(d)) throw new FlowException(L.T($"Ordner nicht gefunden: {d}", $"Folder not found: {d}")); }

    static ActionDef AlsoProtected(this ActionDef a, string? when = null) => a.Bool("readonly", "Auch schreibgeschützte löschen", "Also delete write-protected files", when: when);
    /// <summary>Deletes for good, or nothing at all when a file is write-protected and has to stay.</summary>
    static void Erase(Ctx c, IEnumerable<FileSystemInfo> items)
    {
        var l = items.DistinctBy(x => x.FullName, StringComparer.OrdinalIgnoreCase).ToList(); var all = c.Bool("readonly");
        if (!all && l.Where(x => x is FileInfo && x.Attributes.HasFlag(FileAttributes.ReadOnly)).ToList() is { Count: > 0 } kept)
            throw new FlowException(L.T($"Es wurde nichts gelöscht, denn {kept.Count} Dateien sind schreibgeschützt, zum Beispiel {kept[0].FullName}. Sollen sie auch weg, schalte „Auch schreibgeschützte löschen“ ein.", $"Nothing was deleted because {kept.Count} files are write-protected, for example {kept[0].FullName}. If they should go too, turn on \"Also delete write-protected files\"."));
        Remove(l, all, c.Ct);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetDriveTypeW(string root);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint QueryDosDeviceW(string drive, [Out] char[] target, uint max);
    /// <summary>Only fixed drives have a recycle bin, and not the letter that SUBST gives to a folder.</summary>
    internal static bool HasBin(uint type, string device) => type == 3 && !device.StartsWith(@"\??\", StringComparison.Ordinal);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetVolumePathNameW(string path, [Out] char[] mount, uint max);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetVolumeNameForVolumeMountPointW(string mount, [Out] char[] name, uint max);
    internal static void NeedBin(string path)
    {
        if (NoBin(path) is { } why) throw new FlowException(why + L.T($" Es wurde nichts gelöscht. Soll „{path}“ trotzdem weg, wähle bei „Löschen“ „Endgültig“.", $" Nothing was deleted. If \"{path}\" should go anyway, choose \"Permanently\" under \"Delete\"."));
    }
    /// <summary>Why the recycle bin cannot take it, or null. Windows would then delete for good and not say so, not even with FOF_WANTNUKEWARNING.</summary>
    internal static string? NoBin(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Plain(path)); var root = Path.GetPathRoot(path)!; var b = new char[1024];
        if (root.StartsWith(@"\\", StringComparison.Ordinal) || !HasBin(GetDriveTypeW(root), new string(b, 0, (int)QueryDosDeviceW(root.TrimEnd('\\'), b, 1024)))) return L.T($"{root} hat keinen Papierkorb.", $"{root} has no recycle bin.");
        static string Text(char[] c) => new(c, 0, Math.Max(0, Array.IndexOf(c, '\0')));
        // A volume can also be mounted in a folder. Each one has a bin of its own.
        var mount = GetVolumePathNameW(path, b, 1024) ? Text(b) : root; var (on, room) = BinOf(GetVolumeNameForVolumeMountPointW(mount, b, 1024) ? Text(b) : "", mount);
        if (!on) return L.T($"Der Papierkorb ist für {mount} ausgeschaltet.", $"The recycle bin is turned off for {mount}.");
        IEnumerable<FileSystemInfo> all = Directory.Exists(path) ? Within(new(path)).Append(new DirectoryInfo(path)) : File.Exists(path) ? [new FileInfo(path)] : [];
        using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
        return TooMuch(path, all.Select(x => (x.FullName, x is FileInfo f ? f.Length : (long?)null)), Path.Combine(mount, "$Recycle.Bin", me.User!.Value, "$R123456"), room);
    }
    /// <summary>What the user has set for the recycle bin of a volume and the policies of the company: whether it is on and how many bytes it holds.</summary>
    static (bool On, long Room) BinOf(string volume, string mount)
    {
        const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\";
        long size; try { size = new DriveInfo(mount).TotalSize; } catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { size = long.MaxValue; }
        using var own = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Explorer + @"Explorer\BitBucket\Volume\" + volume.Replace(@"\\?\Volume", "").TrimEnd('\\'));
        using var user = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Explorer + @"Policies\Explorer"); using var pc = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Explorer + @"Policies\Explorer");
        return Bin(size, own?.GetValue("NukeOnDelete"), own?.GetValue("MaxCapacity"), user?.GetValue("NoRecycleFiles") ?? pc?.GetValue("NoRecycleFiles"), user?.GetValue("RecycleBinSize") ?? pc?.GetValue("RecycleBinSize"));
    }
    /// <param name="max">in MB. Before the first use it is missing, then Windows takes about a twentieth of the drive.</param>
    /// <param name="percent">of the drive, set by the company</param>
    internal static (bool On, long Room) Bin(long drive, object? nuke, object? max, object? never, object? percent)
    {
        var room = max is int mb ? (uint)mb * 1024L * 1024 : drive / 20;
        return (nuke is not (int and not 0) && never is not (int and not 0), percent is int p ? Math.Min(room, drive / 100 * Math.Clamp(p, 0, 100)) : room);
    }
    /// <param name="inBin">where the item will lie. Its path there can be longer than before.</param>
    internal static string? TooMuch(string path, IEnumerable<(string Path, long? Size)> all, string inBin, long room)
    {
        long size = 0;
        foreach (var (p, n) in all)
        {
            // Windows still keeps to MAX_PATH here, for a folder with room for a short file name.
            if (Math.Max(p.Length, p.Length - path.Length + inBin.Length) >= (n is null ? 248 : 260)) return L.T($"Der Pfad ist für den Papierkorb zu lang: {p}.", $"The path is too long for the recycle bin: {p}.");
            size += n ?? 0;
        }
        return size >= room ? L.T("Das ist größer als der Papierkorb.", "This is larger than the recycle bin.") : null;
    }

    /// <summary>Guards recursive deletes against a wrong or empty variable.</summary>
    internal static void NotVital(string d, bool link = false)
    {
        d = Plain(Path.TrimEndingDirectorySeparator(d));
        Environment.SpecialFolder[] vital = [Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.MyPictures];
        var bad = Path.GetDirectoryName(d) is null || vital.Select(Environment.GetFolderPath).Where(v => v.Length > 0).Any(v => v.Equals(d, StringComparison.OrdinalIgnoreCase) || v.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase));
        // A link, a mapped drive or a network share can lead to the same folder. link: only the link itself goes.
        if (!bad && !(link && new DirectoryInfo(d).LinkTarget is not null) && Id(d) is { } id)
            bad = vital.Select(Environment.GetFolderPath).SelectMany(Up).Distinct(StringComparer.OrdinalIgnoreCase).Any(v => Id(v) == id);
        static IEnumerable<string> Up(string v) { for (var p = v; !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p)!) yield return p; }
        if (bad) throw new FlowException(L.T($"„{d}“ ist ein geschützter Systemordner und wird nicht gelöscht oder geleert.", $"\"{d}\" is a protected system folder and will not be deleted or emptied."));
    }

    /// <summary>The usual spelling of a path such as \\?\C:\Data or \\localhost\C$\Data.</summary>
    static string Plain(string p)
    {
        p = System.Text.RegularExpressions.Regex.Replace(p, @"^\\\\[?.]\\(UNC\\)?", m => m.Groups[1].Success ? @"\\" : "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var m = System.Text.RegularExpressions.Regex.Match(p, @"^\\\\([^\\]+)\\([a-z])\$(?=\\|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success && (m.Groups[1].Value.ToLowerInvariant() is "localhost" or "127.0.0.1" or "--1.ipv6-literal.net" || m.Groups[1].Value.Split('.')[0].Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) ? m.Groups[2].Value + ":" + (p.Length > m.Length ? p[m.Length..] : "\\") : p;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct FileId { public uint Attributes; public long Created, Read, Written; public uint Volume, SizeHigh, SizeLow, Links, High, Low; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint how, uint flags, nint template);
    [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out FileId i);
    /// <summary>What tells a folder from all others, however its path is written. Null when it cannot be opened.</summary>
    static (uint, uint, uint)? Id(string dir)
    {
        using var h = CreateFileW(dir, 0, 7, 0, 3, 0x02000000, 0); // only looks at it
        return !h.IsInvalid && GetFileInformationByHandle(h, out var i) ? (i.Volume, i.High, i.Low) : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle h, [Out] char[] path, uint max, uint flags);
    /// <summary>Where a path leads once all links in it are followed. What does not exist yet is added as it is.</summary>
    static string Final(string path)
    {
        for (var (p, rest) = (path, ""); !string.IsNullOrEmpty(p); (p, rest) = (Path.GetDirectoryName(p), Path.Combine(Path.GetFileName(p)!, rest)))
        {
            using var h = CreateFileW(p, 0, 7, 0, 3, 0x02000000, 0); if (h.IsInvalid) continue;
            var name = new char[32768]; var n = GetFinalPathNameByHandleW(h, name, (uint)name.Length, 0);
            return n > 0 && n < name.Length ? Path.TrimEndingDirectorySeparator(Path.Combine(Plain(new(name, 0, (int)n)), rest)) : path;
        }
        return path;
    }
    static void CopyDir(string from, string to, CancellationToken ct)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) { ct.ThrowIfCancellationRequested(); File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true); }
        foreach (var d in Directory.GetDirectories(from))
        {
            if (new DirectoryInfo(d).ResolveLinkTarget(true) is { } t && Inside(d, t.FullName)) throw new FlowException(L.T($"Die Verknüpfung „{d}“ führt im Kreis, der Ordner lässt sich nicht kopieren.", $"The link \"{d}\" leads in circles, the folder cannot be copied."));
            CopyDir(d, Path.Combine(to, Path.GetFileName(d)), ct);
        }
    }
    /// <summary>Everything in a folder, contents first. A link to another folder is listed, but not followed.</summary>
    static IEnumerable<FileSystemInfo> Within(DirectoryInfo d) => d.LinkTarget is not null ? [] : d.EnumerateFileSystemInfos().ToList().SelectMany(x => x is DirectoryInfo s ? Within(s).Append(x) : [x]);
    /// <summary>Deletes for good. The mark "write-protected" protects nothing on a folder, but Windows does not delete it then. all: files with that mark as well.</summary>
    static void Remove(IEnumerable<FileSystemInfo> items, bool all, CancellationToken ct)
    {
        foreach (var x in items.ToList())
        {
            ct.ThrowIfCancellationRequested();
            if ((all || x is DirectoryInfo) && x.Attributes.HasFlag(FileAttributes.ReadOnly)) x.Attributes &= ~FileAttributes.ReadOnly;
            x.Delete();
        }
    }
    internal static bool Inside(string child, string parent) => (child + "\\").StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    public static void Register(Registry r)
    {
        var g = r.Group("file", "Dateien", "Files", "file");
        g.Add("if", "Wenn Datei vorhanden", "If file exists", Shape.If).P("file", "file", "Datei", "File", true).Enum("state", "Prüfen", "Check", "exists|Ist vorhanden|Exists", "missing|Ist nicht vorhanden|Does not exist").If(c => File.Exists(c.Path("file")) == (c.Text("state") == "exists"));
        g.Add("wait", "Auf Datei warten", "Wait for file").P("file", "file", "Datei", "File", true).Enum("state", "Bis sie", "Until it is", "exists|Vorhanden ist|Created", "missing|Gelöscht ist|Deleted").Num("timeout", "Höchstens (s, 0 = unbegrenzt)", "Timeout (s, 0 = none)", "60")
            .Do(c => { var f = c.Path("file"); var want = c.Text("state") == "exists"; return c.WaitFor(() => Task.FromResult(File.Exists(f) == want), c.Num("timeout"), 300); });
        void Transfer(string id, string de, string en, string outName, Action<string, string> act) => g.Add(id, de, en).P("source", "file", "Datei(en), auch *.pdf", "File(s), also *.pdf", true).P("target", "folder", "Zielordner", "Target folder", true).IfExists().Out(outName, "Dateien", "Files").Do(c =>
        {
            var dir = c.Path("target");
            var done = new List<object?>();
            var files = Files(c, "source");
            Directory.CreateDirectory(dir);
            foreach (var f in files)
            {
                c.Ct.ThrowIfCancellationRequested();
                var t = Path.Combine(dir, Path.GetFileName(f));
                if (t.Equals(f, StringComparison.OrdinalIgnoreCase) || !MayWrite(c, t) || Final(t).Equals(Final(f), StringComparison.OrdinalIgnoreCase)) continue;
                act(f, t);
                done.Add(new FileItem(t));
            }
            c.Out(outName, done);
        });
        Transfer("copy", "Datei(en) kopieren", "Copy file(s)", "CopiedFiles", (f, t) => File.Copy(f, t, true));
        Transfer("move", "Datei(en) verschieben", "Move file(s)", "MovedFiles", MoveFile);
        g.Add("delete", "Datei(en) löschen", "Delete file(s)").P("files", "file", "Datei(en), auch *.tmp", "File(s), also *.tmp", true).Enum("mode", "Löschen", "Delete", "recycle|In den Papierkorb|To recycle bin", "permanent|Endgültig|Permanently").AlsoProtected("mode=permanent").Danger().Do(c =>
        {
            var files = Files(c, "files");
            if (c.Text("mode") == "permanent") { Erase(c, files.Select(f => new FileInfo(f))); return; }
            files.ForEach(NeedBin);
            foreach (var f in files) { c.Ct.ThrowIfCancellationRequested(); Native.Recycle(f); }
        });
        g.Add("rename", "Datei(en) umbenennen", "Rename file(s)").P("files", "file", "Datei(en)", "File(s)", true)
            .Enum("mode", "Art", "Scheme", "name|Neuer Name|New name", "prefix|Text voranstellen|Add prefix", "suffix|Text anhängen|Add suffix", "replace|Text ersetzen|Replace text", "extension|Endung ändern|Change extension", "date|Datum anhängen|Add date", "number|Nummerieren|Number sequentially")
            .Text("text", "Text", "Text", true, when: "mode=name|prefix|suffix|replace|extension").Text("with", "Ersetzen durch", "Replace with", when: "mode=replace").Text("format", "Datumsformat", "Date format", true, "yyyy-MM-dd", when: "mode=date").IfExists().Out("RenamedFiles", "Dateien", "Files").Do(c =>
            {
                var n = 0;
                var res = new List<object?>();
                var plan = new List<(string From, string To)>();
                foreach (var f in Files(c, "files").Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    n++;
                    string b = Path.GetFileNameWithoutExtension(f), e = Path.GetExtension(f), t = c.Text("text");
                    var name = c.Text("mode") switch
                    {
                        // Only something that looks like an extension replaces the old one, not the year in "Bericht 30.12.2026".
                        "name" => System.Text.RegularExpressions.Regex.Match(t, @"\.(7z|[a-z][a-z0-9]{0,4}|[A-Z][A-Z0-9]{0,4})$") is { Success: true } x ? t[..x.Index] + (n > 1 ? "_" + n : "") + x.Value : t + (n > 1 ? "_" + n : "") + e,
                        "prefix" => t + b + e, "suffix" => b + t + e, "replace" => b.Replace(t, c.Text("with")) + e, "extension" => b + "." + t.TrimStart('.'),
                        "date" => b + "_" + Today(c.Text("format")) + e, _ => b + "_" + n + e,
                    };
                    FlowStore.CheckName(name, 255);
                    plan.Add((f, Path.Combine(Path.GetDirectoryName(f)!, name)));
                }
                // When overwriting, a file of this very list must not fall victim to another one: it steps aside first.
                var over = c.Text("exists") == "overwrite"; var moved = new Stack<(string Now, string Before)>(); var aside = new Dictionary<string, string>();
                if (over && plan.GroupBy(p => p.To, StringComparer.OrdinalIgnoreCase).FirstOrDefault(x => x.Count() > 1) is { } twice) throw new FlowException(L.T($"Mehrere Dateien bekämen denselben Namen: {twice.Key}. Es wurde nichts umbenannt.", $"Several files would get the same name: {twice.Key}. Nothing was renamed."));
                void Move(string from, string to) { MoveFile(from, to); moved.Push((to, from)); }
                try
                {
                    if (over) foreach (var (f, _) in plan.Where(p => p.From != p.To && plan.Any(q => q.From != p.From && q.To.Equals(p.From, StringComparison.OrdinalIgnoreCase)))) Move(f, aside[f] = f + "." + Guid.NewGuid().ToString("N")[..8]);
                    foreach (var (f, target) in plan)
                    {
                        c.Ct.ThrowIfCancellationRequested();
                        if (target == f || !target.Equals(f, StringComparison.OrdinalIgnoreCase) && !MayWrite(c, target)) continue;
                        Move(aside.GetValueOrDefault(f, f), target);
                        res.Add(new FileItem(target));
                    }
                }
                catch when (aside.Count > 0) { foreach (var (now, before) in moved) File.Move(now, before); throw; }
                c.Out("RenamedFiles", res);
            });
        g.Add("read", "Text aus Datei lesen", "Read text from file").P("file", "file", "Datei", "File", true).Enum("as", "Als", "Store as", "text|Ein Text|Single text", "list|Liste (je Zeile)|List (per line)").EncOption("auto|Automatisch|Automatic").Out("FileContents", "Inhalt", "Contents").Do(async c =>
        {
            var t = await ReadText(c, c.Path("file"));
            c.Out("FileContents", c.Text("as") == "list" ? Lines(t) : t);
        });
        g.Add("write", "Text in Datei schreiben", "Write text to file").P("file", "save", "Datei", "File", true).Multi("text", "Text", "Text").Bool("newline", "Zeilenumbruch anhängen", "Append new line", true).Enum("mode", "Wenn vorhanden", "If file exists", "overwrite|Überschreiben|Overwrite", "append|Anhängen|Append").EncOption().Do(async c =>
        {
            var f = c.Path("file"); var t = c.Text("text") + (c.Bool("newline") ? Environment.NewLine : "");
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            if (c.Text("mode") == "append") await File.AppendAllTextAsync(f, t, Same(c, f, t), c.Ct); else await File.WriteAllTextAsync(f, t, c.Enc(), c.Ct);
        });
        g.Add("readCsv", "CSV-Datei lesen", "Read from CSV file").P("file", "file", "Datei", "File", true).CsvOptions().EncOption("auto|Automatisch|Automatic").Out("CSVTable", "Tabelle", "Table").Do(async c => c.Out("CSVTable", Csv.Parse(await ReadText(c, c.Path("file")), Csv.Sep(c), c.Bool("header"))));
        g.Add("writeCsv", "CSV-Datei schreiben", "Write to CSV file").Text("table", "Tabelle", "Table", true).P("file", "save", "Datei", "File", true).CsvOptions().Enum("mode", "Wenn vorhanden", "If file exists", "overwrite|Überschreiben|Overwrite", "append|Anhängen (ohne Kopfzeile)|Append (without header)").EncOption("utf8bom|UTF-8 mit BOM (für Excel)|UTF-8 with BOM (for Excel)").Do(async c =>
        {
            var f = c.Path("file"); var app = c.Text("mode") == "append" && new FileInfo(f) is { Exists: true, Length: > 0 };
            var sep = Csv.Sep(c);
            if (app && sep == '\0') { using var r = new StreamReader(f, Same(c, f)); var top = new char[65536]; sep = Csv.Detect(new(top, 0, await r.ReadBlockAsync(top, c.Ct))); }
            var t = Csv.Write(Val.RowsOrTable(c.Value("table")), sep, c.Bool("header") && !app && (c.Value("table") is not List<object?> { Count: > 0 } plain || plain[0] is Table or TableRow));
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            if (app && !EndsLine(f)) t = Environment.NewLine + t;
            if (app) await File.AppendAllTextAsync(f, t, Same(c, f, t), c.Ct); else await File.WriteAllTextAsync(f, t, c.Enc(), c.Ct);
        });
        g.Add("info", "Datei-Informationen lesen", "Get file info").P("file", "file", "Datei", "File", true).Out("File", "Datei", "File").Find("größe datum pfad teil part").Do(c =>
        {
            var f = c.Path("file"); c.Out("File", new FileItem(f));
            if (!Path.Exists(f)) c.Log(L.T($"Datei nicht gefunden: {f}", $"File not found: {f}"), "warn");
        });
        g.Add("pathPart", "Teil des Dateipfads lesen", "Get file path part").Text("path", "Pfad", "Path", true).Out("RootPath", "Laufwerk", "Root").Out("Directory", "Ordner", "Directory").Out("FileName", "Dateiname", "File name").Out("FileNameNoExtension", "Name ohne Endung", "Name without extension").Out("FileExtension", "Endung", "Extension").Do(c =>
        {
            var p = c.Text("path").Trim().Trim('"');
            c.Out("RootPath", Path.GetPathRoot(p)); c.Out("Directory", Path.GetDirectoryName(p)); c.Out("FileName", Path.GetFileName(p)); c.Out("FileNameNoExtension", Path.GetFileNameWithoutExtension(p)); c.Out("FileExtension", Path.GetExtension(p));
        });
        g.Add("temp", "Temporäre Datei erstellen", "Get temporary file").Out("TempFile", "Datei", "File").Do(c => c.Out("TempFile", new FileItem(Path.GetTempFileName())));
        g.Add("toBase64", "Datei in Base64 umwandeln", "Convert file to Base64").P("file", "file", "Datei", "File", true).Out("Base64Text", "Base64", "Base64").Do(async c => c.Out("Base64Text", Convert.ToBase64String(await Bytes(c, c.Path("file"), 800_000_000))));
        g.Add("fromBase64", "Base64 in Datei umwandeln", "Convert Base64 to file").Multi("base64", "Base64", "Base64", true).P("file", "save", "Datei", "File", true).IfExists().Do(async c =>
        {
            var f = c.Path("file");
            if (!MayWrite(c, f)) return;
            try { await File.WriteAllBytesAsync(c.Target("file"), Convert.FromBase64String(c.Text("base64")), c.Ct); } catch (FormatException e) { throw new FlowException(L.T("Der Text ist kein gültiges Base64.", "The text is not valid Base64."), e); }
        });
        g.Add("toBinary", "Datei als Binärdaten lesen", "Convert file to binary data").P("file", "file", "Datei", "File", true).Out("BinaryData", "Binärdaten", "Binary data").Do(async c => c.Out("BinaryData", await Bytes(c, c.Path("file"), Array.MaxLength)));
        g.Add("fromBinary", "Binärdaten in Datei schreiben", "Convert binary data to file").Text("data", "Binärdaten", "Binary data", true).P("file", "save", "Datei", "File", true).IfExists().Do(async c =>
        {
            var f = c.Path("file");
            if (MayWrite(c, f)) await File.WriteAllBytesAsync(c.Target("file"), c.Value("data") as byte[] ?? throw new FlowException(L.T("Es werden Binärdaten erwartet.", "Binary data is expected.")), c.Ct);
        });

        g = r.Group("folder", "Ordner", "Folders", "folder");
        g.Add("if", "Wenn Ordner vorhanden", "If folder exists", Shape.If).P("folder", "folder", "Ordner", "Folder", true).Enum("state", "Prüfen", "Check", "exists|Ist vorhanden|Exists", "missing|Ist nicht vorhanden|Does not exist").If(c => Directory.Exists(c.Path("folder")) == (c.Text("state") == "exists"));
        ActionDef Listing(string id, string de, string en) => g.Add(id, de, en).P("folder", "folder", "Ordner", "Folder", true).Text("filter", "Filter (mehrere mit ;)", "Filter (several with ;)", false, "*").Bool("recursive", "Mit Unterordnern", "Include subfolders").Enum("sort", "Sortieren nach", "Sort by", "name|Name|Name", "modified|Änderungsdatum|Last modified", "created|Erstelldatum|Created", "size|Größe|Size").Bool("desc", "Absteigend", "Descending");
        static void List(Ctx c, bool dirs, string o)
        {
            var d = c.Path("folder"); NeedDir(d);
            var opt = new EnumerationOptions { RecurseSubdirectories = c.Bool("recursive"), IgnoreInaccessible = true, MatchType = MatchType.Win32, AttributesToSkip = FileAttributes.System };
            var pats = c.Text("filter").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).DefaultIfEmpty("*");
            var di = new DirectoryInfo(d);
            IEnumerable<FileSystemInfo> l = pats.SelectMany(p => dirs ? di.EnumerateDirectories(p, opt).Cast<FileSystemInfo>() : di.EnumerateFiles(p, opt)).DistinctBy(x => x.FullName);
            Func<FileSystemInfo, IComparable> key = c.Text("sort") switch { "modified" => x => x.LastWriteTime, "created" => x => x.CreationTime, "size" => x => x is FileInfo f ? f.Length : 0L, _ => x => x.FullName.ToUpperInvariant() };
            c.Out(o, (c.Bool("desc") ? l.OrderByDescending(key) : l.OrderBy(key)).Select(x => (object?)new FileItem(x.FullName)).ToList());
        }
        Listing("files", "Dateien im Ordner auflisten", "Get files in folder").Out("Files", "Dateien", "Files").Do(c => List(c, false, "Files"));
        Listing("folders", "Unterordner auflisten", "Get subfolders in folder").Out("Folders", "Ordner", "Folders").Do(c => List(c, true, "Folders"));
        g.Add("create", "Ordner erstellen", "Create folder").P("folder", "folder", "Übergeordneter Ordner", "Parent folder", true).Text("name", "Name", "Name", true).Out("NewFolder", "Ordner", "Folder").Do(c =>
        {
            var d = c.Path("folder"); var t = Path.GetFullPath(Path.Combine(d, c.Text("name"))); var rel = Path.GetRelativePath(d, t);
            if (!Inside(t, d) || rel == ".") throw new FlowException(L.T($"Der Name „{c.Text("name")}“ führt nicht zu einem neuen Ordner in {d}.", $"The name \"{c.Text("name")}\" does not lead to a new folder in {d}."));
            foreach (var p in rel.Split('\\', StringSplitOptions.RemoveEmptyEntries)) FlowStore.CheckName(p.TrimStart(), 255);
            // Windows drops a dot at the end, and with it the folder would get another name.
            foreach (var p in c.Text("name").Split('\\', '/').Select(p => p.Trim())) if (p.EndsWith('.') && p is not ("." or "..")) FlowStore.CheckName(p, 255);
            c.Out("NewFolder", new FileItem(Directory.CreateDirectory(t).FullName));
        });
        g.Add("delete", "Ordner löschen", "Delete folder").P("folder", "folder", "Ordner", "Folder", true).Enum("mode", "Löschen", "Delete", "recycle|In den Papierkorb|To recycle bin", "permanent|Endgültig|Permanently").AlsoProtected("mode=permanent").Danger().Do(c =>
        {
            var d = c.Path("folder"); NeedDir(d); NotVital(d, true);
            if (c.Text("mode") == "permanent") Erase(c, Within(new(d)).Append(new DirectoryInfo(d)));
            else { NeedBin(d); Native.Recycle(d); }
        });
        g.Add("empty", "Ordner leeren", "Empty folder").P("folder", "folder", "Ordner", "Folder", true).AlsoProtected().Danger().Do(c =>
        {
            var d = c.Path("folder"); NeedDir(d); NotVital(d);
            Erase(c, new DirectoryInfo(d).EnumerateFileSystemInfos().SelectMany(x => x is DirectoryInfo s ? Within(s).Append(x) : [x]));
        });
        ActionDef Pair(string id, string de, string en) => g.Add(id, de, en).P("source", "folder", "Ordner", "Folder", true).P("target", "folder", "Zielordner", "Target folder", true).IfExists();
        void Tree(Ctx c, bool move, string o)
        {
            var s = Path.TrimEndingDirectorySeparator(c.Path("source")); NeedDir(s);
            var t = Path.Combine(c.Path("target"), Path.GetFileName(s));
            void Apart(string t, string s) { if (Inside(t, s)) throw new FlowException(move ? L.T("Ein Ordner kann nicht in sich selbst verschoben werden.", "A folder cannot be moved into itself.") : L.T("Ein Ordner kann nicht in sich selbst kopiert werden.", "A folder cannot be copied into itself.")); }
            Apart(t, s);
            if (move) NotVital(s);
            if (!MayWrite(c, t)) { c.Out(o, new FileItem(t)); return; }
            Apart(Final(t), Final(s)); // a link may lead back here
            CopyDir(s, t, c.Ct);
            if (move) Remove(Within(new(s)).Append(new DirectoryInfo(s)), true, default); // the copies keep the mark "write-protected"
            c.Out(o, new FileItem(t));
        }
        Pair("copy", "Ordner kopieren", "Copy folder").Out("CopiedFolder", "Ordner", "Folder").Do(c => Tree(c, false, "CopiedFolder"));
        Pair("move", "Ordner verschieben", "Move folder").Out("MovedFolder", "Ordner", "Folder").Do(c => Tree(c, true, "MovedFolder"));
        g.Add("rename", "Ordner umbenennen", "Rename folder").P("folder", "folder", "Ordner", "Folder", true).Text("name", "Neuer Name", "New name", true).Out("RenamedFolder", "Ordner", "Folder").Do(c =>
        {
            var d = Path.TrimEndingDirectorySeparator(c.Path("folder")); NeedDir(d); FlowStore.CheckName(c.Text("name"), 255);
            var t = Path.Combine(Path.GetDirectoryName(d)!, c.Text("name"));
            if (Path.Exists(t) && !t.Equals(d, StringComparison.OrdinalIgnoreCase)) throw new FlowException(L.T($"Gibt es schon: {t}", $"Already exists: {t}"));
            Directory.Move(d, t); c.Out("RenamedFolder", new FileItem(t));
        });
        g.Add("special", "Besonderen Ordner ermitteln", "Get special folder").Enum("which", "Ordner", "Folder", "Desktop|Desktop|Desktop", "MyDocuments|Dokumente|Documents", "Downloads|Downloads|Downloads", "MyPictures|Bilder|Pictures", "MyMusic|Musik|Music", "MyVideos|Videos|Videos", "UserProfile|Benutzerordner|User profile", "ApplicationData|AppData (Roaming)|AppData (Roaming)", "LocalApplicationData|AppData (Local)|AppData (Local)", "ProgramFiles|Programme|Program files", "Startup|Autostart|Startup", "Temp|Temporär|Temporary", "Flow|Ordner dieses Flows|This flow's folder").Out("SpecialFolderPath", "Pfad", "Path").Do(c => c.Out("SpecialFolderPath", c.Text("which") switch
        {
            "Downloads" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), "Temp" => Path.GetTempPath(), "Flow" => c.Runner.Host.FlowDir(c.Runner.Flow.Name),
            var w => Environment.GetFolderPath(Enum.Parse<Environment.SpecialFolder>(w)),
        }));

        g = r.Group("zip", "Komprimierung", "Compression", "archive");
        g.Add("create", "ZIP-Archiv erstellen", "ZIP files").P("files", "file", "Dateien oder Ordner (einer je Zeile)", "Files or folders (one per line)", true).P("archive", "save", "ZIP-Datei", "ZIP file", true).Enum("level", "Komprimierung", "Compression", "Optimal|Normal|Normal", "SmallestSize|Am kleinsten|Smallest", "Fastest|Am schnellsten|Fastest", "NoCompression|Keine|None").Out("ZipFile", "ZIP-Datei", "ZIP file").Do(async c =>
        {
            var z = c.Path("archive"); var lv = Enum.Parse<CompressionLevel>(c.Text("level")); var dir = c.Runner.Host.FlowDir(c.Runner.Flow.Name);
            var items = new List<(string File, string Entry)>();
            var empty = new List<string>();
            foreach (var item in c.List("files"))
            {
                var given = Environment.ExpandEnvironmentVariables(Val.Raw(item).Trim().Trim('"'));
                if (given.Length == 0) continue;
                var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(given, dir));
                if (Directory.Exists(p)) empty.AddRange(Directory.GetDirectories(p, "*", SearchOption.AllDirectories).Prepend(p).Where(d => !Directory.EnumerateFileSystemEntries(d).Any()).Select(d => (Path.GetFileName(p) + "/" + (d == p ? "" : Path.GetRelativePath(p, d).Replace('\\', '/') + "/"))));
                if (Directory.Exists(p)) items.AddRange(Directory.GetFiles(p, "*", SearchOption.AllDirectories).Select(f => (f, Path.Combine(Path.GetFileName(p), Path.GetRelativePath(p, f)).Replace('\\', '/'))));
                else if (Path.GetFileName(p).IndexOfAny(['*', '?']) >= 0) { NeedDir(Path.GetDirectoryName(p)!); items.AddRange(Directory.GetFiles(Path.GetDirectoryName(p)!, Path.GetFileName(p)).Select(f => (f, Path.GetFileName(f)))); }
                else if (File.Exists(p)) items.Add((p, Path.GetFileName(p)));
                else throw new FlowException(L.T($"Nicht gefunden: {p}", $"Not found: {p}"));
            }
            items.RemoveAll(i => i.File.Equals(z, StringComparison.OrdinalIgnoreCase));
            if (items.Count + empty.Count == 0 && File.Exists(z)) throw new FlowException(L.T($"Es gibt nichts zu packen. Das vorhandene Archiv bleibt, wie es ist: {z}", $"There is nothing to pack. The existing archive stays as it is: {z}"));
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string Free(string e)
            {
                var x = e;
                for (var i = 2; !names.Add(x); i++) x = e[..^Path.GetExtension(e).Length] + $" ({i})" + Path.GetExtension(e);
                return x;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(z)!);
            var part = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".tmp"); // a failure must not cost the archive that is already there
            try
            {
                using (var a = new ZipArchive(File.Create(part), ZipArchiveMode.Create))
                {
                    foreach (var d in empty.Distinct(StringComparer.OrdinalIgnoreCase)) a.CreateEntry(d);
                    foreach (var (f, e) in items)
                    {
                        c.Ct.ThrowIfCancellationRequested();
                        using var from = Shared(f); var n = a.CreateEntry(Free(e), lv); if (File.GetLastWriteTime(f) is { Year: >= 1980 and <= 2107 } w) n.LastWriteTime = w;
                        using var to = n.Open(); await from.CopyToAsync(to, c.Ct);
                    }
                }
                c.Ct.ThrowIfCancellationRequested();
                File.Copy(part, z, true); // moving would bring along the access rights of the temporary folder
            }
            finally { File.Delete(part); }
            c.Out("ZipFile", new FileItem(z));
        });
        g.Add("extract", "ZIP-Archiv entpacken", "Unzip files").P("archive", "file", "ZIP-Datei", "ZIP file", true).P("target", "folder", "Zielordner", "Target folder", true).Bool("overwrite", "Vorhandene überschreiben", "Overwrite existing").Do(async c =>
        {
            var z = c.Path("archive"); var dir = c.Path("target"); var over = c.Bool("overwrite"); var kept = 0;
            // Explorer writes names in the OEM code page and does not mark them. Read as UTF-8 they contain replacement characters.
            bool oem;
            try { using var a = ZipFile.OpenRead(z); oem = a.Entries.Any(e => e.FullName.Contains('\uFFFD')); }
            catch (InvalidDataException e) { throw new FlowException(L.T("Die Datei ist kein lesbares ZIP-Archiv.", "The file is not a readable ZIP archive."), e); }
            using var zip = ZipFile.Open(z, ZipArchiveMode.Read, oem ? Encoding.GetEncoding(Native.GetOEMCP()) : null);
            // Every name is checked before the first file is written.
            var all = zip.Entries.Select(e => (Entry: e, To: InTarget(dir, e.FullName))).ToList();
            if (zip.Entries.Any(e => e.IsEncrypted)) throw new FlowException(L.T("Das Archiv ist mit Kennwort geschützt. Solche Archive kann AblaufPilot nicht entpacken.", "The archive is protected with a password. AblaufPilot cannot extract such archives."));
            Directory.CreateDirectory(dir);
            foreach (var (e, to) in all)
            {
                c.Ct.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (Path.EndsInDirectorySeparator(to)) continue;
                if (!over && File.Exists(to)) kept++; else await Unzip(e, to, c.Ct);
            }
            if (kept > 0) c.Log(L.T($"{kept} Dateien gab es schon, sie wurden nicht überschrieben.", $"{kept} files already existed and were not overwritten."), "warn");
        });
    }

    /// <summary>Where an entry of an archive goes. Characters Windows does not allow become underscores, a name that leads out of the folder is an error.</summary>
    static string InTarget(string dir, string entry)
    {
        var to = Path.GetFullPath(Path.Combine(dir, System.Text.RegularExpressions.Regex.Replace(entry, @"[\x00-\x1F""*:<>?|]", "_")));
        return Inside(to, dir) ? to : throw new FlowException(L.T($"„{entry}“ läge außerhalb des Zielordners. Es wurde nichts entpackt.", $"\"{entry}\" would be outside the target folder. Nothing was extracted."));
    }
    static async Task Unzip(ZipArchiveEntry e, string to, CancellationToken ct)
    {
        var part = Path.Combine(Path.GetDirectoryName(to)!, Guid.NewGuid().ToString("N") + ".tmp"); // a failure must not cost the file that is already there
        try
        {
            var crc = uint.MaxValue; var b = new byte[81920];
            try
            {
                using var from = e.Open(); using var file = File.Create(part);
                for (int n; (n = await from.ReadAsync(b, ct)) > 0; await file.WriteAsync(b.AsMemory(0, n), ct)) foreach (var x in b.AsSpan(0, n)) crc = Crc[(byte)(crc ^ x)] ^ crc >> 8;
            }
            catch (InvalidDataException x) { throw Broken(x); }
            if (~crc != e.Crc32) throw Broken(null); // .NET itself does not compare it
            File.SetLastWriteTime(part, e.LastWriteTime.DateTime);
            File.Move(part, to, true);
        }
        finally { File.Delete(part); }
        FlowException Broken(Exception? x) => new(L.T($"„{e.FullName}“ lässt sich nicht entpacken. Das Archiv ist beschädigt oder benutzt ein Verfahren, das AblaufPilot nicht kennt.", $"\"{e.FullName}\" cannot be extracted. The archive is damaged or uses a method AblaufPilot does not know."), x);
    }
    static readonly uint[] Crc = [.. Enumerable.Range(0, 256).Select(n => { var c = (uint)n; for (var i = 0; i < 8; i++) c = (c & 1) == 0 ? c >> 1 : c >> 1 ^ 0xEDB88320; return c; })];

    /// <summary>The encoding a file already has, so that text appended to it stays readable. The chosen one when the file does not tell.</summary>
    static Encoding Same(Ctx c, string f, string text = "")
    {
        if (new FileInfo(f) is not { Exists: true, Length: > 0 }) return c.Enc();
        var b = new byte[1 << 20]; using var s = Shared(f); var all = b.AsSpan(0, s.ReadAtLeast(b, b.Length, false));
        if (all is [0xEF, 0xBB, 0xBF, ..]) return new UTF8Encoding(false);
        if (all is [0xFF, 0xFE, ..]) return Encoding.Unicode;
        if (all is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode;
        var i = all.IndexOfAnyExceptInRange((byte)1, (byte)127);
        if (i < 0) return c.Text("encoding") == "utf16" ? new UTF8Encoding(false) : c.Enc();
        if (all[i] == 0) return c.Enc(); // UTF-16 without a mark
        if (Rune.DecodeFromUtf8(all[i..], out _, out _) is var d && (d == System.Buffers.OperationStatus.Done || d == System.Buffers.OperationStatus.NeedMoreData && all.Length == b.Length)) return new UTF8Encoding(false);
        var ansi = Encoding.GetEncoding(1252);
        if (ansi.GetString(ansi.GetBytes(text)) != text) c.Log(L.T($"{f} ist „Westeuropäisch“ gespeichert. Zeichen, die es dort nicht gibt, wurden ersetzt.", $"{f} is saved as \"Western European\". Characters that do not exist there were replaced."), "warn");
        return ansi;
    }

    static bool EndsLine(string f)
    {
        using var s = File.OpenRead(f);
        if (s.Length == 0) return true;
        s.Position = Math.Max(0, s.Length - 2);
        int a = s.ReadByte(), b = s.ReadByte(); // UTF-16 ends with 0A 00
        return b is '\n' or '\r' || b <= 0 && a is '\n' or '\r';
    }

    /// <summary>The line break at the very end closes the last line, it does not start another one.</summary>
    static List<object?> Lines(string t)
    {
        t = t.Replace("\r\n", "\n").Replace('\r', '\n');
        if (t.EndsWith('\n')) t = t[..^1]; else if (t.Length == 0) return [];
        return t.Split('\n').ToList<object?>();
    }

    /// <summary>Opens a file even while another program has it open for writing, such as a log file or a CSV file in Excel.</summary>
    static FileStream Shared(string f) => new(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    static async Task<byte[]> Bytes(Ctx c, string f, int max)
    {
        using var s = Shared(f);
        if (s.Length > max) throw new FlowException(L.T($"Die Datei ist zu groß für eine Variable: {f} hat {s.Length / 1e9:0.0} GB, möglich sind hier {max / 1e9:0.0} GB.", $"The file is too big for a variable: {f} has {s.Length / 1e9:0.0} GB, {max / 1e9:0.0} GB are possible here."));
        using var m = new MemoryStream(); await s.CopyToAsync(m, c.Ct); return m.ToArray();
    }
    static async Task<string> ReadText(Ctx c, string f)
    {
        if (!File.Exists(f)) throw new FlowException(L.T($"Datei nicht gefunden: {f}", $"File not found: {f}"));
        var b = await Bytes(c, f, 1_000_000_000);
        if (c.Text("encoding") != "auto") { using var r = new StreamReader(new MemoryStream(b), c.Enc()); return await r.ReadToEndAsync(c.Ct); }
        if (b is [0xEF, 0xBB, 0xBF, ..]) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
        if (b is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        if (b is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(b); } catch (DecoderFallbackException) { return Encoding.GetEncoding(1252).GetString(b); }
    }
}
