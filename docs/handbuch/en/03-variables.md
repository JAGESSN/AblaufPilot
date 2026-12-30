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

> If a number arrives as text such as "1,234.56" from a file, [Convert text to number](aktionen.md#convert-text-to-number) turns it into a real number. Set **Notation** to "English" there, because "German" is the default.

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
| `format(x, pattern)` | date or number as text |
| `if(condition, then, else)` | one of two values |
| `isEmpty(x)` | empty? |
| `number(x)` `text(x)` | turn into a number or text |

## Date and time

`%format(now(), 'dd/MM/yyyy')%` gives today's date. For file names use `%format(now(), 'yyyy-MM-dd')%`, because such names sort correctly.

Subtracting one date from another gives days. [Add to datetime](aktionen.md#add-to-datetime) adds days or months.

## Inputs and outputs

Under **Variables** you decide which values a flow receives at the start and which it returns at the end. You need this when another flow, the [command line](11-command-line.md), a trigger or an agent starts it.

- **Default value** applies when nothing else is given at the start.
- **Sensitive** hides the value on screen and in the log.

> The default value is readable in the flow file, even with "Sensitive". Passwords belong in the [credentials](12-privacy.md#credentials).
