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

    const string Soap = "<s:E xmlns:s='urn:s'><s:B><n:c xmlns:n='urn:n' n:k='1' xml:lang='de'>n</n:c></s:B></s:E>";
    [Fact] public async Task Xml_prefixes_of_the_document_work_in_xpath_and_attribute_names()
    {
        await _l.Ok(S("xml.getValue", "xml=" + Soap, "xpath=/s:E/s:B/n:c"), S("xml.xpath", "xml=" + Soap, "xpath=//n:c/@n:k"), S("xml.getAttribute", "xml=" + Soap, "xpath=//n:c", "name=n:k"), S("xml.getAttribute", "xml=" + Soap, "xpath=//n:c", "name=xml:lang").To("XmlAttributeValue", "Sprache"),
            S("xml.setAttribute", "xml=" + Soap, "xpath=//n:c", "name=n:k", "value=2"), S("xml.setAttribute", "xml=%XmlDocument%", "xpath=//n:c", "name=s:neu", "value=3"), S("xml.removeAttribute", "xml=%XmlDocument%", "xpath=//n:c", "name=xml:lang"));
        Assert.Equal(("n", "1", "1", "de"), (_l["XmlElementValue"], _l["XPathResults"], _l["XmlAttributeValue"], _l["Sprache"]));
        Assert.Contains("n:k=\"2\" s:neu=\"3\"", _l["XmlDocument"]); Assert.DoesNotContain("lang", _l["XmlDocument"]);
        Assert.Contains("x", await _l.Fails(S("xml.getValue", "xml=" + Soap, "xpath=//x:c"))); Assert.Contains("Präfix „x“", await _l.Fails(S("xml.setAttribute", "xml=" + Soap, "xpath=//n:c", "name=x:y", "value=1")));
    }
    [Fact] public async Task Inserted_xml_takes_over_the_namespaces_of_its_place()
    {
        await _l.Ok(S("xml.insert", "xml=<a xmlns='urn:x' xmlns:n='urn:n'/>", "xpath=/*", "element=<b><n:c/></b>")); var d = XDocument.Parse(_l["XmlDocument"]);
        Assert.Equal((XNamespace)"urn:x" + "b", d.Root!.Elements().Single().Name); Assert.DoesNotContain("xmlns=\"\"", _l["XmlDocument"]); Assert.NotNull(d.Descendants((XNamespace)"urn:n" + "c").Single());
        await _l.Ok(S("xml.insert", "xml=<a/>", "xpath=/a", "element=<b x='1'>t</b>")); Assert.Equal("<a><b x=\"1\">t</b></a>", XDocument.Parse(_l["XmlDocument"]).ToString(SaveOptions.DisableFormatting));
        Assert.Contains("local-name()", await _l.Fails(S("xml.getValue", "xml=<a xmlns='urn:x'><b/></a>", "xpath=//b")));
    }
    [Fact] public async Task Inserted_xml_cannot_read_files_or_grow_without_limit()
    {
        File.WriteAllText(_l.At("geheim.txt"), "geheim4711"); var uri = new Uri(_l.At("geheim.txt")).AbsoluteUri;
        await _l.Try(S("xml.insert", "xml=<a/>", "xpath=/a", $"element=<!DOCTYPE b [<!ENTITY e SYSTEM '{uri}'>]><b>&e;</b>")); Assert.DoesNotContain("4711", _l.Vars.TryGetValue("XmlDocument", out var v) ? Val.ToText(v) : "");
        var bomb = "<!DOCTYPE b [<!ENTITY a '" + new string('x', 1000) + "'>" + string.Concat(Enumerable.Range(0, 5).Select(i => $"<!ENTITY {(char)('b' + i)} '{string.Concat(Enumerable.Repeat($"&{(char)('a' + i)};", 10))}'>")) + "]><b>&f;</b>";
        Assert.Contains("Ungültiges XML", await _l.Fails(S("xml.insert", "xml=<a/>", "xpath=/a", "element=" + bomb)));
    }

    [Fact] public async Task Files_another_program_is_writing_can_be_read()
    {
        File.WriteAllText(_l.At("a.xml"), "<a>1</a>"); Blank("a.pdf"); using (var b = new Bitmap(60, 60)) b.Save(_l.At("a.png"));
        FileStream Busy(string f, FileShare s) => new(_l.At(f), FileMode.Open, FileAccess.ReadWrite, s);
        using (Busy("a.xml", FileShare.ReadWrite)) using (Busy("a.pdf", FileShare.ReadWrite)) using (Busy("a.png", FileShare.ReadWrite))
            await _l.Ok(S("crypto.hashFile", "file=a.xml"), S("crypto.hmacFile", "file=a.xml", "key=k"), S("crypto.encryptFile", "file=a.xml", "target=a.bin", "password=pw"), S("xml.read", "file=a.xml"), S("pdf.text", "file=a.pdf"), S("pdf.merge", "files=a.pdf", "target=b.pdf"), S("ocr.text", "source=file", "file=a.png"));
        using (Busy("a.xml", FileShare.None)) Assert.Contains("gesperrt", await _l.Fails(S("crypto.hashFile", "file=a.xml")));
        foreach (var s in new[] { S("crypto.hashFile", "file=nix"), S("crypto.encryptFile", "file=nix", "target=x", "password=pw"), S("xml.read", "file=nix"), S("ocr.text", "source=file", "file=nix") }) Assert.Contains("Datei nicht gefunden", await _l.Fails(s));
    }

    [Theory] [InlineData("")] [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"?>")]
    public async Task Xml_in_windows_encoding_without_saying_so_keeps_its_umlauts(string declaration)
    {
        File.WriteAllText(_l.At("a.xml"), declaration + "<a>Müller</a>", Encoding.Latin1);
        await _l.Ok(S("xml.read", "file=a.xml"), S("xml.getValue", "xml=%XmlDocument%", "xpath=/a")); Assert.Equal("Müller", _l["XmlElementValue"]);
    }

    [Fact] public async Task Spaces_between_xml_elements_survive()
    {
        File.WriteAllText(_l.At("a.xml"), "<r>\n  <p><b>Hallo</b> <i>Welt</i></p>\n  <q>Text <b>a</b>\n<i>b</i></q>\n</r>");
        await _l.Ok(S("xml.read", "file=a.xml"), S("xml.write", "xml=%XmlDocument%", "file=b.xml"), S("xml.read", "file=b.xml"), S("xml.getValue", "xml=%XmlDocument%", "xpath=//p"), S("xml.getValue", "xml=%XmlDocument%", "xpath=//q").To("XmlElementValue", "Q"), S("xml.getValue", "xml=<p><b>Hallo</b> <i>Welt</i></p>", "xpath=/p").To("XmlElementValue", "T"));
        Assert.Equal(("Hallo Welt", "Text a\nb", "Hallo Welt"), (_l["XmlElementValue"], _l["Q"], _l["T"])); Assert.Contains("</b> <i>", File.ReadAllText(_l.At("b.xml")));
    }
    // Indentation is not content: everything else must come out as it always did.
    [Theory] [InlineData("<a>\n  <b>1</b>\n  <b> </b>\n  <c>\n  </c>\n  <d/>\n</a>")] [InlineData("<!-- k -->\n<a> <!-- k --> <b/>\r\n\t<c x=\"1\"></c> </a>\n")] [InlineData("<a xml:space=\"preserve\">\n <b> </b>\n</a>")] [InlineData("<a><![CDATA[ ]]></a>")] [InlineData("<a>\n<b><![CDATA[\n]]></b>\n</a>")] [InlineData("<a>\n <s xml:space=\"preserve\">\n <t/>\n </s>\n</a>")]
    public async Task Indented_xml_is_read_as_before(string xml)
    {
        File.WriteAllText(_l.At("a.xml"), xml); await _l.Ok(S("xml.read", "file=a.xml"), S("var.set", "name=X", "value=%XmlDocument%"));
        static string Same(string s) => s.Replace("<!-- k --> <b", "<!-- k --><b").ReplaceLineEndings("\n"); var old = XDocument.Parse(xml);
        if (!xml.Contains("k -->")) Assert.Equal(old.ToString().ReplaceLineEndings("\n"), _l["XmlDocument"].ReplaceLineEndings("\n"));
        Assert.Equal(old.Root!.ToString(SaveOptions.DisableFormatting).ReplaceLineEndings("\n"), Same(XDocument.Parse(_l["XmlDocument"]).Root!.ToString(SaveOptions.DisableFormatting)));
    }
    [Fact] public async Task A_large_indented_xml_file_is_still_read_quickly()
    {
        File.WriteAllText(_l.At("a.xml"), "<a>\n" + string.Concat(Enumerable.Range(0, 200_000).Select(i => $"  <b i=\"{i}\">{i}</b>\n")) + "</a>"); var w = System.Diagnostics.Stopwatch.StartNew();
        await _l.Ok(S("xml.read", "file=a.xml"), S("xml.xpath", "xml=%XmlDocument%", "xpath=count(//b)"), S("var.set", "name=XmlDocument", "value=0")); Assert.Equal("200000", _l["XPathResults"]); Assert.True(w.ElapsedMilliseconds < 15_000, w.ElapsedMilliseconds + " ms");
    }

    [Fact] public void Text_recognition_finds_single_signs()
    {
        List<Ocr.Word> w = [new("Summe", new(0, 0, 50, 10), 0), new("99,50", new(60, 0, 40, 10), 0), new("€", new(110, 0, 10, 10), 0)];
        Assert.Equal(new Rectangle(110, 0, 10, 10), Ocr.Find(w, "€")); Assert.Equal(new Rectangle(60, 0, 40, 10), Ocr.Find(w, " , ")); Assert.Null(Ocr.Find(w, "$"));
        Assert.Equal(new Rectangle(0, 0, 100, 10), Ocr.Find(w, "summe: 99.50")); Assert.Throws<FlowException>(() => Ocr.Find(w, " "));
    }

    static Bitmap Words(string text) { var b = new Bitmap(900, 200); using var g = Graphics.FromImage(b); using var f = new Font("Arial", 48, GraphicsUnit.Pixel); g.Clear(Color.White); g.DrawString(text, f, Brushes.Black, 10, 10); return b; }
    [Theory, Trait("Needs", "Desktop")] [InlineData(3, RotateFlipType.Rotate180FlipNone)] [InlineData(6, RotateFlipType.Rotate270FlipNone)] [InlineData(8, RotateFlipType.Rotate90FlipNone)] [InlineData(5, RotateFlipType.Rotate90FlipX)] [InlineData(2, RotateFlipType.RotateNoneFlipX)]
    public async Task Text_recognition_turns_phone_photos_upright(int orientation, RotateFlipType stored)
    {
        using (var b = Words("Rechnung Nummer 4711"))
        {
            b.RotateFlip(stored); var p = (PropertyItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
            (p.Id, p.Type, p.Len, p.Value) = (0x0112, 3, 2, [(byte)orientation, 0]); b.SetPropertyItem(p); b.Save(_l.At("f.jpg"), ImageFormat.Jpeg);
        }
        await _l.Ok(S("ocr.text", "source=file", "file=f.jpg")); Assert.Contains("4711", _l["OcrText"]);
    }

    [Fact, Trait("Needs", "Desktop")] public async Task Text_recognition_reads_every_page_of_a_tiff()
    {
        using (var a = Words("Erste Seite")) using (var b = Words("Zweite Seite"))
        {
            static EncoderParameters Flag(EncoderValue v) => new(1) { Param = [new(System.Drawing.Imaging.Encoder.SaveFlag, (long)v)] };
            a.Save(_l.At("m.tif"), ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/tiff"), Flag(EncoderValue.MultiFrame)); a.SaveAdd(b, Flag(EncoderValue.FrameDimensionPage)); a.SaveAdd(Flag(EncoderValue.Flush));
        }
        await _l.Ok(S("ocr.text", "source=file", "file=m.tif")); Assert.Contains("Erste", _l["OcrText"]); Assert.Contains("\n\nZweite", _l["OcrText"].ReplaceLineEndings("\n"));
    }

    [Fact] public async Task Jpeg_images_packed_once_more_in_a_pdf_are_found()
    {
        using var z = new MemoryStream(); using (var s = new ZLibStream(z, CompressionLevel.Optimal, true)) s.Write(Jpg(Color.Red));
        Raw("p.pdf", "", ("<< /Type /Catalog /Pages 2 0 R >>", null), ("<< /Type /Pages /Kids [3 0 R] /Count 1 >>", null), ("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /XObject << /I 5 0 R >> >> /Contents 4 0 R >>", null), ("", "q 400 0 0 100 50 500 cm /I Do Q"u8.ToArray()),
            ("/Type /XObject /Subtype /Image /Width 40 /Height 40 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter [/FlateDecode /DCTDecode]", z.ToArray()));
        await _l.Ok(S("pdf.images", "file=p.pdf", "folder=b")); Assert.Equal(Jpg(Color.Red), File.ReadAllBytes(_l.At(@"b\Bild_1.jpg")));
    }

    [Theory] [InlineData("../raus")] [InlineData("a:b")] [InlineData("a?")] public async Task The_name_of_pdf_images_cannot_leave_the_folder(string prefix)
    {
        WithImage("r.pdf", Color.Red); Assert.Contains("kein gültiger Name", await _l.Fails(S("pdf.images", "file=r.pdf", "folder=b", "prefix=" + prefix))); Assert.Empty(Directory.GetFiles(_l.Dir, "*.jpg", SearchOption.AllDirectories));
        await _l.Ok(S("pdf.images", "file=r.pdf", "folder=b", "prefix=Bild v1.")); Assert.True(File.Exists(_l.At(@"b\Bild v1._1.jpg")));
    }

    [Fact] public async Task Merging_names_the_bad_pdf_and_takes_a_password()
    {
        Blank("a.pdf"); File.WriteAllText(_l.At("kaputt.pdf"), "nix"); Locked("zu.pdf", "abc");
        Assert.Contains("kaputt.pdf", await _l.Fails(S("pdf.merge", "files=a.pdf\nkaputt.pdf", "target=m.pdf"))); Assert.Contains("zu.pdf", await _l.Fails(S("pdf.merge", "files=a.pdf\nzu.pdf", "target=m.pdf")));
        await _l.Ok(S("pdf.merge", "files=a.pdf\nzu.pdf", "target=m.pdf", "password=abc"), S("pdf.text", "file=m.pdf", "pages=2")); Assert.Contains("Streng geheim", _l["ExtractedPDFText"]);
    }
    /// <summary>The oldest PDF protection (RC4, 40 bit), because it fits in a few lines.</summary>
    void Locked(string f, string password)
    {
        static byte[] Md5(byte[] b) => System.Security.Cryptography.MD5.HashData(b); static string Hex(byte[] b) => "<" + Convert.ToHexString(b) + ">";
        static byte[] Rc4(byte[] k, byte[] d)
        {
            var s = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(); var o = new byte[d.Length]; int i, j = 0;
            for (i = 0; i < 256; i++) { j = (j + s[i] + k[i % k.Length]) & 255; (s[i], s[j]) = (s[j], s[i]); }
            i = j = 0; for (var n = 0; n < d.Length; n++) { i = (i + 1) & 255; j = (j + s[i]) & 255; (s[i], s[j]) = (s[j], s[i]); o[n] = (byte)(d[n] ^ s[(s[i] + s[j]) & 255]); }
            return o;
        }
        var pad = Convert.FromHexString("28BF4E5E4E758A4164004E56FFFA01082E2E00B6D0683E802F0CA9FE6453697A"); byte[] Pad(string s) => [.. Encoding.Latin1.GetBytes(s).Concat(pad).Take(32)];
        var id = Md5("id"u8.ToArray()); var owner = Rc4(Md5(Pad("owner"))[..5], Pad(password)); var key = Md5([.. Pad(password), .. owner, .. BitConverter.GetBytes(-4), .. id])[..5];
        Raw(f, $"/Encrypt 6 0 R /ID [{Hex(id)}{Hex(id)}]", ("<< /Type /Catalog /Pages 2 0 R >>", null), ("<< /Type /Pages /Kids [3 0 R] /Count 1 >>", null), ("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /Font << /F 5 0 R >> >> /Contents 4 0 R >>", null),
            ("", Rc4(Md5([.. key, 4, 0, 0, 0, 0])[..10], "BT /F 20 Tf 50 700 Td (Streng geheim) Tj ET"u8.ToArray())), ("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", null), ($"<< /Filter /Standard /V 1 /R 2 /O {Hex(owner)} /U {Hex(Rc4(key, pad))} /P -4 >>", null));
    }

    [Fact] public async Task Losing_a_pdf_form_is_said_in_the_log()
    {
        Raw("form.pdf", "", ("<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>", null), ("<< /Type /Pages /Kids [3 0 R] /Count 1 >>", null), ("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R /Annots [5 0 R] >>", null), ("", "q Q"u8.ToArray()),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /V (Mustermann) /Rect [50 600 300 630] /P 3 0 R >>", null));
        Blank("a.pdf"); await _l.Ok(S("pdf.extract", "file=a.pdf", "target=b.pdf"), S("pdf.merge", "files=a.pdf", "target=c.pdf")); Assert.False(Logged("ausfüll"));
        await _l.Ok(S("pdf.extract", "file=form.pdf", "target=d.pdf")); Assert.True(Logged("form.pdf")); _l.Events.Clear();
        await _l.Ok(S("pdf.merge", "files=a.pdf\nform.pdf", "target=e.pdf")); Assert.True(Logged("form.pdf"));
    }

    [Fact] public async Task An_empty_text_can_be_encrypted()
    {
        await _l.Ok(S("var.set", "name=v", "value="), S("crypto.encrypt", "text=%v%", "password=pw"), S("crypto.decrypt", "text=%EncryptedText%", "password=pw")); Assert.Equal("", _l["DecryptedText"]);
        Assert.Contains("fehlt", await _l.Fails(S("crypto.encrypt", "text=", "password=pw")));
    }

    [Fact] public async Task Xml_and_screen_area_mistakes_are_explained_in_german()
    {
        const string x = "xml=<a><b k='1'>t</b></a>";
        foreach (var s in new[] { S("xml.getValue", x, "xpath=//b/@k"), S("xml.getValue", x, "xpath=count(//b)") }) Assert.Contains("Elemente", await _l.Fails(s));
        foreach (var s in new[] { S("xml.getValue", x, "xpath=//["), S("xml.xpath", x, "xpath=//[") }) Assert.Contains("XPath „//[“ ist ungültig", await _l.Fails(s));
        foreach (var n in new[] { "a b", "1", ":a", "xml:" }) Assert.Contains("kein gültiger Name", await _l.Fails(S("xml.setAttribute", x, "xpath=//b", "name=" + n, "value=1")));
        File.WriteAllText(_l.At("x.xml"), "<alt/>"); Assert.Contains("Wurzelelement", await _l.Fails(S("xml.remove", x, "xpath=/a"), S("xml.write", "xml=%XmlDocument%", "file=x.xml"))); Assert.Equal("<alt/>", File.ReadAllText(_l.At("x.xml")));
        Assert.Contains("Bereich ist zu groß", await _l.Fails(S("ocr.text", "source=area", "area=0,0,100000,100000")));
    }
}
