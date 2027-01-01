using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Outline;

namespace AblaufPilot.App;

/// <summary>A heading in the printed manual and the page it came to stand on.</summary>
public sealed record PdfPlace(string Title, int Page);

/// <summary>The manual as a PDF. The browser cannot put page numbers into the contents, so the page asks once where everything went and prints again.</summary>
public static class ManualPdf
{
    public static List<PdfPlace> Places(byte[] pdf)
    {
        using var d = PdfDocument.Open(pdf);
        return d.TryGetBookmarks(out var b) ? [.. b.GetNodes().OfType<DocumentBookmarkNode>().Select(n => new PdfPlace(n.Title, n.PageNumber))] : [];
    }

    /// <summary>The browser writes its whole version as the creator. The name of the program belongs there. The length stays, because a PDF finds its parts by position.</summary>
    public static byte[] Named(byte[] pdf)
    {
        var at = pdf.AsSpan().IndexOf("/Creator ("u8);
        if (at < 0) return pdf;
        int from = at + 10, to = from;
        // Brackets inside the text are escaped.
        while (to < pdf.Length && pdf[to] != ')') to += pdf[to] == '\\' ? 2 : 1;
        var name = "AblaufPilot"u8;
        if (to >= pdf.Length || to - from < name.Length) return pdf;
        var r = (byte[])pdf.Clone();
        r.AsSpan(from, to - from).Fill((byte)' ');
        name.CopyTo(r.AsSpan(from));
        return r;
    }

    /// <summary>The old file stays whole when the new one cannot be written.</summary>
    public static void Save(string path, byte[] pdf)
    {
        var part = path + ".neu";
        try { File.WriteAllBytes(part, Named(pdf)); File.Move(part, path, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(part); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            throw new FlowException(L.T($"„{Path.GetFileName(path)}“ lässt sich nicht speichern. Ist die Datei noch geöffnet?", $"\"{Path.GetFileName(path)}\" cannot be saved. Is the file still open?"));
        }
    }
}
