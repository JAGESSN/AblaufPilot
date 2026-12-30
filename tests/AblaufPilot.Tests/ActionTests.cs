using static AblaufPilot.Tests.Lab;

namespace AblaufPilot.Tests;

/// <summary>Actions that need nothing but memory and the test's own temporary folder.</summary>
public sealed class ActionTests : IDisposable
{
    readonly Lab _l = new();
    public void Dispose() => _l.Dispose();
    string J(string v) => Val.ToJson(_l.Vars[v]);

    [Fact]
    public async Task ListsAndTables()
    {
        await _l.Ok(S("list.create", "items=b\na\nb"), S("list.distinct", "list=List"), S("list.add", "list=List", "item=c"), S("list.sort", "list=List"), S("list.reverse", "list=List"), S("list.remove", "list=List", "index=0"),
            S("list.subtract", "first=%{1,2,3}%", "second=%{2}%"), S("list.common", "first=%{1,2,3}%", "second=%{3,2}%"));
        Assert.Equal(("[\"b\",\"a\"]", "[1,3]", "[2,3]"), (J("List"), J("ListDifference"), J("IntersectionList")));
        await _l.Ok(S("table.create", "columns=Name, Preis"), S("table.addRow", "table=DataTable", "values=Tee\n3"), S("table.addRow", "table=DataTable", "values=%{'Preis': 12, 'Name': 'Kaffee'}%"),
            S("table.sort", "table=DataTable", "column=Preis", "desc=true"), S("table.filter", "table=DataTable", "column=Preis", "op=gt", "value=5"), S("table.setCell", "table=DataTable", "row=1", "column=Name", "value=Mate"), S("table.getColumn", "table=DataTable", "column=Name"),
            S("table.create", "columns=Name;Lager").To("DataTable", "B"), S("table.addRow", "table=B", "values=Mate\n9"), S("table.join", "first=%DataTable%", "second=%B%", "firstKey=Name", "secondKey=Name", "mode=left"));
        Assert.Equal("[\"Kaffee\",\"Mate\"]", J("ColumnAsList"));
        Assert.Single(((Table)_l.Vars["FilteredTable"]!).Rows);
        Assert.Equal("9", Val.ToText(((Table)_l.Vars["JoinedTable"]!).Rows[1][3]));
    }

    [Fact]
    public async Task Json()
    {
        await _l.Ok(S("json.parse", "json={\"a\":[1,{\"b\":\"ü\"}]}"), S("var.set", "name=R", "value=%JsonObject.a[1].b%"), S("json.setField", "object=JsonObject", "field=c", "value=%true%"), S("json.write", "value=%JsonObject%"));
        Assert.Equal(("ü", "{\"a\":[1,{\"b\":\"ü\"}],\"c\":true}"), (_l["R"], _l["Json"]));
        Assert.Contains("JSON", await _l.Fails(S("json.parse", "json={")));
    }

    [Fact]
    public async Task Texts()
    {
        await _l.Ok(S("text.pad", "text=7", "length=3"), S("text.crop", "text=a[b]c", "start=[", "end=]"), S("text.toNumber", "text=1.234,56"), S("text.fromNumber", "number=1234.5"), S("text.toDate", "text=24.12.2026"),
            S("text.fromDate", "date=%TextAsDateTime%", "format=yyyy-MM"), S("text.split", "text=a;b;;c", "separator=semicolon", "skipEmpty=true"), S("text.join", "list=%TextList%", "separator=custom", "custom=-"),
            S("text.replace", "text=a.b.c", "find=.", "with=$"), S("text.parse", "text=x12y345", "find=\\d+", "regex=true"), S("text.case", "text=hallo welt", "to=title"), S("text.reverse", "text=abc"), S("text.entities", "text=Mail an a.b@example.com, danke"));
        Assert.Equal(("007", "b", "1234.56", "1.234,50"), (_l["PaddedText"], _l["CroppedText"], _l["TextAsNumber"], _l["FormattedNumber"]));
        Assert.Equal(("a-b-c", "a$b$c", "Hallo Welt", "cba"), (_l["JoinedText"], _l["Replaced"], _l["TextWithNewCase"], _l["ReversedText"]));
        Assert.Equal(("[\"12\",\"345\"]", "[\"a.b@example.com\"]", "2026-12"), (J("Matches"), J("Entities"), _l["FormattedDateTime"]));
    }

    [Fact]
    public async Task Dates()
    {
        await _l.Ok(S("date.add", "date=2026-01-31", "amount=1", "unit=months"), S("date.subtract", "from=2026-03-01", "minus=2026-02-01"), S("date.now", "zone=Europe/Berlin"));
        Assert.Equal(("2026-02-28", "28"), (_l["ResultedDate"], _l["TimeDifference"]));
    }

    [Fact]
    public async Task FilesAndZip()
    {
        await _l.Ok(S("file.write", "file=a.txt", "text=Zeile ä", "newline=false"), S("file.write", "file=a.txt", "text=\nzwei", "mode=append", "newline=false"), S("file.read", "file=a.txt", "as=list"),
            S("file.copy", "source=*.txt", "target=sub"), S("file.rename", "files=sub\\a.txt", "mode=suffix", "text=_neu"), S("file.move", "source=sub\\*.txt", "target=ziel"), S("folder.files", "folder=.", "recursive=true", "filter=*.txt"),
            S("zip.create", "files=ziel\na.txt", "archive=x.zip"), S("zip.extract", "archive=x.zip", "target=raus"), S("file.info", "file=raus\\ziel\\a_neu.txt"), S("var.set", "name=N", "value=%File.Name%"));
        Assert.Equal(("[\"Zeile ä\",\"zwei\"]", "a_neu.txt"), (J("FileContents"), _l["N"]));
        Assert.Equal(2, ((List<object?>)_l.Vars["Files"]!).Count);
        Assert.Equal("Zeile ä\nzwei", File.ReadAllText(_l.At(@"raus\ziel\a_neu.txt")));
        await _l.Ok(S("file.if", "file=a.txt").With(S("var.set", "name=Da", "value=1")), S("file.delete", "files=" + _l.At("a.txt"), "mode=permanent"));
        Assert.True(_l.Vars.ContainsKey("Da") && !File.Exists(_l.At("a.txt")));
        Assert.Contains("nicht gefunden", await _l.Fails(S("file.read", "file=weg.txt")));
    }

    [Fact]
    public async Task CsvFiles()
    {
        File.WriteAllText(_l.At("in.csv"), "Name;Ort\r\n\"Meier; Söhne\";Köln\r\n\"Zeile\n2\";\"\"\"X\"\"\"\r\n", System.Text.Encoding.Latin1);
        await _l.Ok(S("file.readCsv", "file=in.csv"), S("file.writeCsv", "table=%CSVTable%", "file=out.csv"), S("file.readCsv", "file=out.csv").To("CSVTable", "Neu"));
        Assert.Equal("[{\"Name\":\"Meier; Söhne\",\"Ort\":\"Köln\"},{\"Name\":\"Zeile\\n2\",\"Ort\":\"\\\"X\\\"\"}]", J("CSVTable"));
        Assert.Equal(J("CSVTable"), J("Neu"));
    }

    [Fact]
    public async Task Crypto()
    {
        await _l.Ok(S("crypto.encrypt", "text=Grüße", "password=pw"), S("crypto.decrypt", "text=%EncryptedText%", "password=pw"), S("crypto.hash", "text=abc"));
        Assert.Equal(("Grüße", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"), (_l["DecryptedText"], _l["HashedText"]));
        Assert.Contains("Kennwort", await _l.Fails(S("crypto.decrypt", "text=" + _l["EncryptedText"], "password=falsch")));
    }

    [Fact]
    public async Task Xml()
    {
        await _l.Ok(S("var.set", "name=X", "value=<a><b id=\"1\">eins</b><b>zwei</b></a>"), S("xml.xpath", "xml=%X%", "xpath=//b"), S("xml.getAttribute", "xml=%X%", "xpath=//b", "name=id"),
            S("xml.setValue", "xml=%X%", "xpath=//b[2]", "value=2"), S("xml.remove", "xml=%XmlDocument%", "xpath=//b[1]"), S("xml.write", "xml=%XmlDocument%", "file=x.xml"));
        Assert.Equal(("[\"eins\",\"zwei\"]", "1"), (J("XPathResults"), _l["XmlAttributeValue"]));
        Assert.Contains("<b>2</b>", File.ReadAllText(_l.At("x.xml")));
    }

    [Fact]
    public async Task Excel()
    {
        await _l.Ok(S("excel.open", "mode=new", "sheet=Daten"), S("var.set", "name=T", "value=%{^['Name', 'Menge'], ['Tee', 3], ['Kaffee', 12], ['Mate', 7]}%"), S("excel.write", "value=%T%", "header=true"),
            S("excel.write", "value==SUM(B2:B4)", "cell=B5"), S("excel.read", "range=B5").To("ExcelData", "Summe"), S("excel.free"), S("excel.sort", "range=A1:B4", "column=2"), S("excel.read", "range=A1:B4", "header=true"),
            S("excel.lookup", "value=Kaffee", "range=A2:B4"), S("excel.find", "find=Mate", "replace=true", "with=Chai"), S("excel.fill", "source=B5", "range=B5:C5"), S("excel.formula", "range=C5"),
            S("excel.addSheet", "name=Zwei"), S("excel.append", "value=%{1,2}%"), S("excel.append", "value=%{3,4}%"), S("excel.format", "range=A1", "fill=#FFCC00", "bold=true"), S("excel.resize"), S("excel.save", "file=aus.xlsx"), S("excel.close"),
            S("excel.open", "file=aus.xlsx", "sheet=Zwei").To("Excel", "E2"), S("excel.read", "excel=%E2%", "range=A2").To("ExcelData", "Drei"), S("excel.setSheet", "excel=%E2%", "sheet=Daten"), S("excel.read", "excel=%E2%", "range=A1:A5").To("ExcelData", "Spalte"));
        Assert.Equal(("22", "3", "6", "12"), (_l["Summe"], _l["FirstFreeColumn"], _l["FirstFreeRow"], _l["LookupResult"]));
        Assert.Equal("[{\"Name\":\"Tee\",\"Menge\":3},{\"Name\":\"Mate\",\"Menge\":7},{\"Name\":\"Kaffee\",\"Menge\":12}]", J("ExcelData"));
        Assert.Equal(("=SUM(C2:C4)", "3"), (_l["CellFormula"], _l["Drei"]));
        Assert.Contains("Chai", J("Spalte"));
        Assert.Contains("Blatt", await _l.Fails(S("excel.open", "file=aus.xlsx", "sheet=weg")));
        Assert.Contains("Bereich", await _l.Fails(S("excel.open", "file=aus.xlsx"), S("excel.read", "range=Quatsch!!")));
    }
}
