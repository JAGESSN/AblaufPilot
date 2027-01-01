using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;
using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>PDF, text recognition, XML and encryption: one test per bug.</summary>
public sealed class DokumentFixTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    bool Logged(string text) { lock (_l.Events) return _l.Events.Any(e => e.Level == "warn" && (e.Text ?? "").Contains(text)); }
    static byte[] Jpg(Color c) { using var b = new Bitmap(40, 40); using (var g = Graphics.FromImage(b)) g.Clear(c); using var m = new MemoryStream(); b.Save(m, ImageFormat.Jpeg); return m.ToArray(); }
    void Blank(string f) { using var b = new PdfDocumentBuilder(); b.AddPage(PageSize.A4); File.WriteAllBytes(_l.At(f), b.Build()); }
    void WithImage(string f, Color c) { using var b = new PdfDocumentBuilder(); b.AddPage(PageSize.A4).AddJpeg(Jpg(c), new PdfRectangle(0, 0, 200, 200)); File.WriteAllBytes(_l.At(f), b.Build()); }
    /// <summary>A PDF written by hand; the first object is the catalog.</summary>
    void Raw(string f, string trailer, params (string Dict, byte[]? Data)[] objs)
    {
        using var m = new MemoryStream(); void W(string s) => m.Write(Encoding.Latin1.GetBytes(s));
        var at = new List<long>(); W("%PDF-1.5\n");
        foreach (var (dict, data) in objs)
        {
            at.Add(m.Position); W($"{at.Count} 0 obj\n");
            if (data is null) W(dict); else { W($"<< {dict} /Length {data.Length} >>\nstream\n"); m.Write(data); W("\nendstream"); }
            W("\nendobj\n");
        }
        var x = m.Position; W($"xref\n0 {at.Count + 1}\n0000000000 65535 f \n"); foreach (var o in at) W($"{o:D10} 00000 n \n");
        W($"trailer\n<< /Size {at.Count + 1} /Root 1 0 R {trailer} >>\nstartxref\n{x}\n%%EOF"); File.WriteAllBytes(_l.At(f), m.ToArray());
    }

    [Fact] public async Task Images_from_a_second_pdf_do_not_replace_the_first_ones()
    {
        WithImage("r.pdf", Color.Red); WithImage("b.pdf", Color.Blue);
        await _l.Ok(S("pdf.images", "file=r.pdf", "folder=bilder")); var first = File.ReadAllBytes(_l.At(@"bilder\Bild_1.jpg"));
        await _l.Ok(S("pdf.images", "file=b.pdf", "folder=bilder"));
        Assert.Equal(first, File.ReadAllBytes(_l.At(@"bilder\Bild_1.jpg"))); Assert.EndsWith("Bild_2.jpg", _l["Images"]); Assert.True(File.Exists(_l.At(@"bilder\Bild_2.jpg")));
    }
}
