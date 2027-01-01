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

    [Fact] public async Task Files_over_two_gigabytes_get_a_hash_and_a_clear_message_when_encrypting()
    {
        using (var s = File.Create(_l.At("big.bin"))) s.SetLength(Array.MaxLength + 1L);
        await _l.Ok(S("crypto.hashFile", "file=big.bin", "algorithm=SHA1")); Assert.Equal(40, _l["HashedText"].Length);
        Assert.Contains("2 GB", await _l.Fails(S("crypto.encryptFile", "file=big.bin", "target=x.bin", "password=pw"))); Assert.Contains("2 GB", await _l.Fails(S("crypto.decryptFile", "file=big.bin", "target=x.bin", "password=pw")));
        Assert.False(File.Exists(_l.At("x.bin")));
    }
    [Fact] public async Task Files_give_the_same_hash_as_text_and_old_encrypted_files_open()
    {
        File.WriteAllText(_l.At("a.txt"), "abc");
        foreach (var a in new[] { "SHA256", "SHA384", "SHA512", "SHA1", "MD5" })
            { await _l.Ok(S("crypto.hash", "text=abc", "algorithm=" + a).To("HashedText", "T"), S("crypto.hashFile", "file=a.txt", "algorithm=" + a), S("crypto.hmac", "text=abc", "key=kü", "algorithm=" + a).To("HashedText", "K"), S("crypto.hmacFile", "file=a.txt", "key=kü", "algorithm=" + a).To("HashedText", "F")); Assert.Equal(_l["T"], _l["HashedText"]); Assert.Equal(_l["K"], _l["F"]); }
        // Written by version 0.3.377.
        File.WriteAllBytes(_l.At("alt.bin"), Convert.FromBase64String("QVAxLESAp1dtGFWuvYJnDM+0tABgvz5tQpmMgcswGVQIBS7t5IW+U4XzbWwP7Z3RMNOVElKc"));
        await _l.Ok(S("crypto.decryptFile", "file=alt.bin", "target=neu.txt", "password=pw")); Assert.Equal("Grüße", File.ReadAllText(_l.At("neu.txt")));
        File.WriteAllBytes(_l.At("leer"), []); await _l.Ok(S("crypto.encryptFile", "file=leer", "target=l.bin", "password=pw"), S("crypto.decryptFile", "file=l.bin", "target=l.txt", "password=pw")); Assert.Empty(File.ReadAllBytes(_l.At("l.txt")));
    }
}
