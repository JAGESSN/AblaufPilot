# Variables and expressions

A variable is a named place for a value. Actions put their results there, later actions use them.

## Using variables

Write the name between percent signs, in any field and also in the middle of a text:

```
Hello %UserInput%, you have %Files.Count% files.
```

The **{ }** button at a field inserts a variable. Upper and lower case make no difference in names. For a real percent sign, write two: `%%`.

[Set variable](aktionen.md#set-variable) creates one of your own. All of them are listed on the right under **Variables**. After a run you see their values there, and a click shows lists and tables in full. If you set a variable to a list or table, it gets a copy of its own. Changing one leaves the other as it is.

## Calculating and comparing

You can calculate between the percent signs:

| Expression | Result |
| --- | --- |
| `%Price * 1.19%` | price plus 19 % |
| `%Quantity > 10 and Country = 'DE'%` | true or false |
| `%(A + B) / 2%` | average |
| `%FirstName + ' ' + LastName%` | text, joined |

- Calculate: `+` `-` `*` `/` and `mod` for the remainder
- Compare: `=` `<>` `<` `>` `<=` `>=`
- Combine: `and` `or` `not`, plus brackets. Once the left part settles the result, the right part is not evaluated. So `%List.Count > 0 and List[0] = 'A'%` also works with an empty list.
- Text goes in single or double quotes: `'text'`
- `+` adds as soon as one side is a number and the other looks like one. Two texts are joined. Values from a CSV file or an input dialog are text: `10` and `5` would become `105`. To calculate with two such values, write `%number(A) + number(B)%`. A sum that starts with the number 0 counts on correctly. A number you type into [Set variable](aktionen.md#set-variable) is a number.
- If a value is empty, `<`, `>`, `<=` and `>=` never match a number or a date.
- `<`, `>`, `<=` and `>=`, filtering and sorting all use the same order: numbers first, then dates, then text. A text counts as a date too when it clearly is one, such as `31.12.2026` or `2026-12-31`, and as a number when it has a comma as in `9,50`, `1.234,56` or `1,234.56`. `1,234` could mean two things and stays text. With `=` and `<>` such a text counts as a number too when the other side is a number: `9,50` equals the number 9.5. The same goes for finding, looking up and joining, and for lists. Two texts have to match exactly, so `9,50` and `9,5` are different.

> [!NOTE]
> If a number arrives as text such as "1,234.56" from a file, [Convert text to number](aktionen.md#convert-text-to-number) turns it into a real number. Thousands separators have to be in the right place, anything else is an error. Very long numbers from JSON, such as customer numbers, stay text so that no digit is lost. Set **Notation** to "English" there, because "German" is the default.

## Lists and tables

Counting starts at 0.

| Expression | Meaning |
| --- | --- |
| `%List[0]%` | first item |
| `%List[-1]%` | last item |
| `%List[1:3]%` | second and third item |
| `%List.Count%` | number of items |
| `%Table[0]['Name']%` | column "Name" in the first row |
| `%CurrentItem['Name']%` | column "Name" of the current row in a loop |
| `%Table.RowsCount%` | number of rows |

This is how you write values of your own: list `%['a', 'b']%`, object `%{'Name': 'Test'}%`, table `%{^['Name', 'Quantity'], ['Apple', 3]}%`.

You read an object by name: `%CustomFormData.Customer%` or `%Answer['Customer']%`.

## Properties

| Kind | Properties |
| --- | --- |
| Text | `Length` `ToUpper` `ToLower` `Trimmed` |
| List | `Count` |
| Table | `RowsCount` `ColumnsCount` `Columns` |
| Date | `Year` `Month` `Day` `Hour` `Minute` `Second` `DayOfWeek` `DayOfYear` |
| File, folder | `FullName` `Name` `NameWithoutExtension` `Extension` `Directory` `Exists` `Size` `CreationTime` `LastModified` |
| Anything | `IsEmpty` |

Example: `%CurrentItem.NameWithoutExtension%` in a loop over files.

## Functions

| Function | Effect |
| --- | --- |
| `upper(t)` `lower(t)` `trim(t)` | upper case, lower case, no spaces at the ends |
| `len(x)` | length of a text, list or table |
| `contains(x, s)` | contains? For lists: is the item in it? |
| `startsWith(t, s)` `endsWith(t, s)` | starts with, ends with |
| `replace(t, old, new)` | replace text |
| `split(t, separator)` `join(list, separator)` | split, join |
| `match(t, pattern)` | first match of a regular expression |
| `round(n, digits)` `floor(n)` `ceil(n)` `abs(n)` | round, round down, round up, absolute value |
| `min(...)` `max(...)` | smallest, largest value |
| `now()` `today()` | now, today |
| `format(x, pattern)` | date or number as text, even if the number is text |
| `if(condition, then, else)` | one of two values |
| `isEmpty(x)` | empty? |
| `number(x)` `text(x)` | turn into a number or text |

## Date and time

`%format(now(), 'dd/MM/yyyy')%` gives today's date. For file names use `%format(now(), 'yyyy-MM-dd')%`, because such names sort correctly.

Subtracting one date from another gives days. [Add to datetime](aktionen.md#add-to-datetime) adds days or months. `%Date + 1%` does not work and gives a message. You may append text, as in `%Date + ' h'%`.

## Inputs and outputs

Under **Variables** you decide which values a flow receives at the start and which it returns at the end. You need this when another flow, the [command line](11-command-line.md), a trigger or an agent starts it.

- **Default value** applies when nothing else is given at the start.
- **Sensitive** hides the value on screen and in the log, even when the flow sets it itself. You can compare it and calculate with it, and the result stays hidden. In lists, tables and objects every value is hidden then, only XML documents stay readable.

> [!WARNING]
> The default value is readable in the flow file, even with "Sensitive". Passwords belong in the [credentials](12-privacy.md#credentials).
