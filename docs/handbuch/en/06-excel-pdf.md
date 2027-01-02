# Excel, CSV and PDF

Excel does not have to be installed. AblaufPilot reads and writes the files itself.

## Editing an Excel file

1. [Launch Excel](aktionen.md#launch-excel) opens the workbook and puts it into `%Excel%`. You give the sheet by name or number.
2. Read, write, sort: all further actions use `%Excel%`.
3. [Save Excel](aktionen.md#save-excel).
4. [Close Excel](aktionen.md#close-excel).

> [!WARNING]
> Without saving, changes are lost. While the file is open in Excel, AblaufPilot can read it but not overwrite it.

`.xlsx` and `.xlsm` are supported. Save old `.xls` files as `.xlsx` in Excel first.

## Reading tables

[Read from Excel worksheet](aktionen.md#read-from-excel-worksheet) reads a cell (`B2`), a range (`A1:C10`), whole columns (`A:C`, down to the last filled row) or, if you leave it empty, the whole used sheet. Switch on **First line contains column names** and you can address columns by name:

```
%ExcelData[0]['Amount']%
```

To go row by row, use [For each](aktionen.md#for-each). The value is then called `%CurrentItem['Amount']%`.

> [!TIP]
> Without a loop, [Lookup range](aktionen.md#lookup-range) finds single values and [Filter table](aktionen.md#filter-table) finds matching rows.

## Writing

- [Write to Excel worksheet](aktionen.md#write-to-excel-worksheet) writes a value, a table or a formula such as `=SUM(B2:B20)`. Formulas need English function names and commas.
- [Append cells in Excel worksheet](aktionen.md#append-cells-in-excel-worksheet) adds a row below the last used one. Give several values as a list: `%['Apple', 3, today()]%`.
- [Auto fill cells](aktionen.md#auto-fill-cells) extends a cell over a range. Numbers count up: 5 becomes 5, 6, 7. A date or a text is repeated. Under **Values** you can have dates count up too, or the same value everywhere.
- [Format cells](aktionen.md#format-cells) and [Resize columns or rows](aktionen.md#resize-columns-or-rows) take care of the looks.

> [!TIP]
> Numbers from a CSV file are text, and a sum over them gives 0. Switch on **Write numbers as numbers** to convert clear numbers such as `1,50`, `2.25` or `1,234.56`. Numbers with leading zeros such as `00123`, more than 15 digits and anything with two meanings, such as `1,234`, stay text.

> [!NOTE]
> To Excel, anything that starts with `=` is a formula. If a table or list contains such a value and it is not a valid formula, for example `=== Total ===`, AblaufPilot writes it as text and names it in the log. A single value with a wrong formula is still an error. If the data comes from the web or from other people's files, switch on **Write values starting with = as text**. Then `=1+1` does not become 2 either. The setting is there for writing, appending and replacing.

## Formulas

AblaufPilot recalculates formulas itself as soon as their cells change. There are some it cannot calculate:

- Newer functions such as `XLOOKUP`, `FILTER` and `LAMBDA`, and formulas across several sheets (`Jan:Dec!A1`), keep the result of the last save in Excel. If something they depend on changes, or if you insert or delete rows, columns or sheets, reading them gives an error. Open and save the workbook in Excel once in that case.
- Results of `INDIRECT` and `OFFSET` always come from the last save in Excel. After a change, the log points this out once.

If you delete cells a formula refers to, it shows `#REF!`, as in Excel. The same goes for a deleted sheet, even if a new sheet gets the same name later. The last data row of an Excel table cannot be deleted, only cleared.

Find and replace skips cells with such formulas and names them in the log.

## Macros

[Run Excel macro (needs Excel)](aktionen.md#run-excel-macro-needs-excel) is the only action that needs an installed Excel.

## CSV

[Read from CSV file](aktionen.md#read-from-csv-file) recognises the separator and the encoding by itself and returns the same kind of table as Excel. [Write to CSV file](aktionen.md#write-to-csv-file) writes so that Excel shows special characters correctly.

A file with a single column and decimal commas (`1,5`) looks like two columns. Choose **Semicolon** as the separator in that case.

## PDF

- [Extract text from PDF](aktionen.md#extract-text-from-pdf) returns the text, on request only from certain pages.
- [Extract tables from PDF](aktionen.md#extract-tables-from-pdf) looks for tables and returns a list of them. The first one is `%ExtractedPDFTables[0]%`.
- [Extract PDF file pages to new PDF file](aktionen.md#extract-pdf-file-pages-to-new-pdf-file) and [Merge PDF files](aktionen.md#merge-pdf-files) split and join files. When merging, one password applies to all protected PDFs.
- [Extract images from PDF](aktionen.md#extract-images-from-pdf) saves the pictures inside. If there are some already, the numbering continues.

To get an invoice number or a date out of the text afterwards, use [Parse text](aktionen.md#parse-text) with a regular expression such as `Invoice no\. (\d+)`.

> [!NOTE]
> A scan often contains only a picture. The text is then empty, and you need [Extract text with OCR](aktionen.md#extract-text-with-ocr) with an image file.

> [!NOTE]
> Fillable forms lose their fields when pages are extracted or merged. The flow goes on, and the log says so.
