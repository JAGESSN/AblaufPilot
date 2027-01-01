# Examples

To rebuild yourself, from easy to harder. The paths are placeholders, so put in your own.

> [!TIP]
> Try everything with a few copies first.

## Sorting PDFs by month

A full folder becomes one subfolder per month.

1. [Get files in folder](aktionen.md#get-files-in-folder): folder `C:\Inbox`, filter `*.pdf`
2. [For each](aktionen.md#for-each): list `%Files%`. The next two actions go inside.
3. [Create folder](aktionen.md#create-folder): parent folder `C:\Archive`, name `%format(CurrentItem.LastModified, 'yyyy-MM')%`
4. [Move file(s)](aktionen.md#move-files): file `%CurrentItem%`, target folder `%NewFolder%`

If the folder for the month already exists, it is simply used. If a file with the same name is already there, the original stays where it is, because "Skip" is set.

## Collecting open items from Excel

All rows above 100 go into a file of their own.

1. [Launch Excel](aktionen.md#launch-excel): `C:\Lists\Items.xlsx`
2. [Read from Excel worksheet](aktionen.md#read-from-excel-worksheet): range empty, **First line contains column names** on
3. [Close Excel](aktionen.md#close-excel)
4. [Filter table](aktionen.md#filter-table): table `%ExcelData%`, column `Amount`, "is greater than", value `100`
5. [Write to CSV file](aktionen.md#write-to-csv-file): table `%FilteredTable%`, file `C:\Lists\Open.csv`
6. [Display message](aktionen.md#display-message): `%FilteredTable.RowsCount% items found.`

## Getting a table from a web page

1. [Launch browser](aktionen.md#launch-browser): address of the page
2. [Extract data from web page](aktionen.md#extract-data-from-web-page): point at the table with the crosshair, leave the columns empty
3. [Write to CSV file](aktionen.md#write-to-csv-file): table `%DataFromWebPage%`
4. [Close web browser](aktionen.md#close-web-browser)

## Renaming new files at once

Every file that lands in the folder gets the date in front of its name and moves to the archive.

1. Create a [trigger](08-triggers.md#file) of the kind **File** on the folder `C:\Inbox`. It adds the input `TriggerFile` to the flow.
2. [Rename file(s)](aktionen.md#rename-files): file `%TriggerFile%`, scheme "Add prefix", text `%format(today(), 'yyyy-MM-dd')% `
3. [Move file(s)](aktionen.md#move-files): file `%RenamedFiles[0]%`, target folder `C:\Archive`

> [!WARNING]
> Don't use the watched folder as the target. Otherwise the renamed file counts as new again.

## A small form

1. [Display custom form](aktionen.md#display-custom-form) with one field per line: name, type, label and default, separated by vertical bars
2. [If](aktionen.md#if): `%ButtonPressed%` equals `OK`
3. Inside it [Launch Excel](aktionen.md#launch-excel), [Append cells in Excel worksheet](aktionen.md#append-cells-in-excel-worksheet) with `%[CustomFormData.Customer, CustomFormData.Quantity, today()]%`, [Save Excel](aktionen.md#save-excel) and [Close Excel](aktionen.md#close-excel)

## Dealing with errors

Sometimes a web page cannot be reached. The flow tries three times and then tells you.

1. [On block error](aktionen.md#on-block-error): retry block `2`, delay `30`
2. Inside it [Download from web](aktionen.md#download-from-web)
3. After the block [If](aktionen.md#if): `%isEmpty(ErrorMessage)%` equals `false`
4. Inside it [Display message](aktionen.md#display-message): `That did not work: %ErrorMessage%`

Put [Set variable](aktionen.md#set-variable) with `ErrorMessage` and an empty value before all this. Otherwise the variable does not exist when everything goes well.
