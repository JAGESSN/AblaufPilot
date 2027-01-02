# All actions

All 325 actions with their settings and results. This chapter is written by the program itself, so it always matches the version.

## Variables

### Set variable

Stores a value under a name, such as text, a number or the result of a calculation like %Price * 1.19%.

**Settings**

- **Variable** (text): default `NewVar`
- **Value** (multi-line text)

Id `var.set`

### Increase variable

Adds an amount to a number variable, for example a counter.

**Settings**

- **Variable** (text, required)
- **By** (number): default `1`

Id `var.increase`

### Decrease variable

Subtracts an amount from a number variable.

**Settings**

- **Variable** (text, required)
- **By** (number): default `1`

Id `var.decrease`

### Truncate or round number

Rounds a number or returns only its integer or decimal part.

**Settings**

- **Number** (number, required)
- **Result** (choice): Integer part · Decimal part · Round; default Integer part
- **Decimal places** (number): default `2`; only with Result = Round

**Result**

- `TruncatedValue`: Result

Id `var.truncate`

### Generate random number

Returns a random number from a range, or a list when the count is above 1.

**Settings**

- **Minimum** (number): default `0`
- **Maximum** (number): default `100`
- **Count** (number): default `1`
- **No duplicates** (on or off): default off

**Result**

- `RandomNumber`: Random number(s)

Id `var.random`

## JSON & objects

### Convert JSON to object

Turns JSON text into an object whose fields you read with %JsonObject.Field%.

**Settings**

- **JSON** (multi-line text, required)

**Result**

- `JsonObject`: Object

Id `json.parse`

### Convert object to JSON

Turns an object, list or table back into JSON text.

**Settings**

- **Object** (text, required)
- **Indented** (on or off): default off

**Result**

- `Json`: JSON

Id `json.write`

### Set object field

Sets or adds a single field in an object.

**Settings**

- **Object** (text, required)
- **Field** (text, required)
- **Value** (text)

Id `json.setField`

## Lists

### Create new list

Creates a list, empty or with one item per line.

**Settings**

- **Items (one per line, optional)** (multi-line text)

**Result**

- `List`: List

Id `list.create`

### Add item to list

Appends an item to the end of a list.

**Settings**

- **List** (text, required)
- **Item** (text)

Id `list.add`

### Remove item from list

Removes an item by its position or by its value.

**Settings**

- **List** (text, required)
- **Remove by** (choice): Index · Value; default Index
- **Index (from 0)** (number): default `0`; only with Remove by = Index
- **Value** (text), only with Remove by = Value
- **All occurrences** (on or off): default off; only with Remove by = Value

Id `list.remove`

### Clear list

Removes all items but keeps the list itself.

**Settings**

- **List** (text, required)

Id `list.clear`

### Sort list

Sorts a list, for objects by one of their fields.

**Settings**

- **List** (text, required)
- **By field/property (optional)** (text)
- **Descending** (on or off): default off

Id `list.sort`

### Shuffle list

Puts the items in random order.

**Settings**

- **List** (text, required)

Id `list.shuffle`

### Reverse list

Reverses the order of the items.

**Settings**

- **List** (text, required)

Id `list.reverse`

### Remove duplicate items

Keeps each item only once.

**Settings**

- **List** (text, required)
- **Ignore case** (on or off): default off

Id `list.distinct`

### Merge lists

Joins two lists into a new one.

**Settings**

- **First list** (text, required)
- **Second list** (text, required)

**Result**

- `OutputList`: List

Id `list.merge`

### Find common list items

Returns the items that occur in both lists.

**Settings**

- **First list** (text, required)
- **Second list** (text, required)

**Result**

- `IntersectionList`: List

Id `list.common`

### Subtract lists

Returns the items of the first list that are missing from the second.

**Settings**

- **First list** (text, required)
- **Second list** (text, required)

**Result**

- `ListDifference`: List

Id `list.subtract`

## Data tables

### Create new data table

Creates an empty table with the given columns.

**Settings**

- **Columns (comma separated)** (text, required)

**Result**

- `DataTable`: Table

Id `table.create`

### Insert row

Inserts a row at the end or at a given position.

**Settings**

- **Table** (text, required)
- **Values (list, object or one per line)** (multi-line text)
- **At index (empty = end)** (number)

Id `table.addRow`

### Delete row

Removes a row from the table. The first row is number 0.

**Settings**

- **Table** (text, required)
- **Row (from 0)** (number): default `0`

Id `table.deleteRow`

### Update table item

Changes the value of a single cell.

**Settings**

- **Table** (text, required)
- **Row (from 0)** (number): default `0`
- **Column (name or index)** (text, required)
- **New value** (text)

Id `table.setCell`

### Insert column

Adds a column and optionally fills it with an initial value.

**Settings**

- **Table** (text, required)
- **Name** (text, required)
- **At index (empty = end)** (number)
- **Initial value** (text)

Id `table.addColumn`

### Delete column

Removes a column and all its values from the table.

**Settings**

- **Table** (text, required)
- **Column (name or index)** (text, required)

Id `table.deleteColumn`

### Retrieve column into list

Returns all values of a column as a list.

**Settings**

- **Table** (text, required)
- **Column (name or index)** (text, required)

**Result**

- `ColumnAsList`: List

Id `table.getColumn`

### Find or replace in table

Looks for text in all cells and optionally replaces it.

**Settings**

- **Table** (text, required)
- **Find** (text, required)
- **Whole cell** (on or off): default off
- **Ignore case** (on or off): default on
- **Replace** (on or off): default off
- **Replace with** (text), only with Replace = on

**Result**

- `Matches`: Matches (row, column)

Id `table.find`

### Filter table

Returns a new table with the rows that meet a condition.

**Settings**

- **Table** (text, required)
- **Column (name or index)** (text, required)
- **Operator** (choice): equals · does not equal · is greater than · is greater or equal · is less than · is less or equal · contains · does not contain · starts with · ends with · is empty · is not empty · is true · matches regex; default equals
- **Value** (text), except with Operator = is empty or is not empty or is true
- **Ignore case** (on or off): default on

**Result**

- `FilteredTable`: Table

Id `table.filter`

### Sort table

Sorts the rows by a column.

**Settings**

- **Table** (text, required)
- **Column (name or index)** (text, required)
- **Descending** (on or off): default off

Id `table.sort`

### Delete empty rows

Removes rows in which all cells are empty.

**Settings**

- **Table** (text, required)

Id `table.deleteEmpty`

### Delete duplicate rows

Keeps only the first of identical rows.

**Settings**

- **Table** (text, required)

Id `table.deleteDuplicates`

### Clear table

Removes all rows but keeps the columns.

**Settings**

- **Table** (text, required)

Id `table.clear`

### Merge tables

Appends the rows of one table to another.

**Settings**

- **First table** (text, required)
- **Second table** (text, required)

**Result**

- `MergedTable`: Table

Id `table.merge`

### Join tables

Combines two tables through a shared key column, such as a customer number.

**Settings**

- **Left table** (text, required)
- **Right table** (text, required)
- **Left key column** (text, required)
- **Right key column** (text, required)
- **Type** (choice): Inner · Left · Full; default Inner

**Result**

- `JoinedTable`: Table

Id `table.join`

### Read CSV text into table

Reads CSV text that is already in a variable. For files use "Read from CSV file".

**Settings**

- **CSV** (multi-line text, required)
- **Separator** (choice): Automatic · Semicolon · Comma · Tab · Pipe; default Automatic
- **First line contains column names** (on or off): default on

**Result**

- `DataTable`: Table

Id `table.fromCsv`

### Convert table to CSV text

Turns a table into CSV text, for example to pass on or display.

**Settings**

- **Table** (text, required)
- **Separator** (choice): Automatic · Semicolon · Comma · Tab · Pipe; default Automatic
- **First line contains column names** (on or off): default on

**Result**

- `CsvText`: Text

Id `table.toText`

## Conditionals

### If

Runs the steps inside only when the comparison is true.

**Settings**

- **First value** (text)
- **Operator** (choice): equals · does not equal · is greater than · is greater or equal · is less than · is less or equal · contains · does not contain · starts with · ends with · is empty · is not empty · is true · matches regex; default equals
- **Second value** (text), except with Operator = is empty or is not empty or is true
- **Ignore case** (on or off): default off; only with Operator = equals or does not equal or contains or does not contain or starts with or ends with or matches regex

Id `if.if`

### Else if

Checks another condition when the previous one was false. Goes directly after "If".

**Settings**

- **First value** (text)
- **Operator** (choice): equals · does not equal · is greater than · is greater or equal · is less than · is less or equal · contains · does not contain · starts with · ends with · is empty · is not empty · is true · matches regex; default equals
- **Second value** (text), except with Operator = is empty or is not empty or is true
- **Ignore case** (on or off): default off; only with Operator = equals or does not equal or contains or does not contain or starts with or ends with or matches regex

Id `if.elseif`

### Else

Runs the steps inside when none of the conditions before was true.

Id `if.else`

### Switch

Compares a value with several cases and runs the first match.

**Settings**

- **Value to check** (text, required)

Id `if.switch`

### Case

One case inside a switch, with its own condition.

**Settings**

- **Operator** (choice): equals · does not equal · is greater than · is greater or equal · is less than · is less or equal · contains · does not contain · starts with · ends with · is empty · is not empty · is true · matches regex; default equals
- **Value** (text), except with Operator = is empty or is not empty or is true
- **Ignore case** (on or off): default off

Id `if.case`

### Default case

Runs inside a switch when no case matched.

Id `if.default`

## Loops

### Loop

Repeats steps while counting from a start to an end value.

**Settings**

- **Start from** (number): default `1`
- **End to** (number): default `10`
- **Increment by** (number): default `1`

**Result**

- `LoopIndex`: Index

Id `loop.count`

### For each

Repeats steps for each item of a list or each row of a table, such as all files in a folder.

**Settings**

- **List or table** (text, required)

**Result**

- `CurrentItem`: Current item

Id `loop.foreach`

### Loop condition

Repeats steps while a condition is true.

**Settings**

- **First value** (text)
- **Operator** (choice): equals · does not equal · is greater than · is greater or equal · is less than · is less or equal · contains · does not contain · starts with · ends with · is empty · is not empty · is true · matches regex; default equals
- **Second value** (text), except with Operator = is empty or is not empty or is true
- **Ignore case** (on or off): default off; only with Operator = equals or does not equal or contains or does not contain or starts with or ends with or matches regex

Id `loop.while`

### Exit loop

Ends the loop at once and continues after it.

Id `loop.exit`

### Next loop

Skips the rest of this pass and starts the next one.

Id `loop.next`

## Flow control

### Wait

Pauses the flow for a fixed time. A wait action that watches a window, element or file is usually better.

**Settings**

- **Seconds** (number): default `1`

Id `flow.wait`

### Comment

A note in the flow. It is not executed.

**Settings**

- **Text** (multi-line text)

Id `flow.comment`

### Region

Groups steps under a name so long flows stay readable.

**Settings**

- **Name** (text)

Id `flow.region`

### Run subflow

Runs a subflow of this flow and then continues here.

**Settings**

- **Subflow** (Subflow, required)

Id `flow.runSubflow`

### Exit subflow

Ends the current subflow and returns to the calling step.

Id `flow.exitSubflow`

### Run flow

Starts another flow, passes inputs and reads its outputs.

**Settings**

- **Flow** (Flow, required)
- **Inputs (object or Name=Value per line)** (multi-line text)

**Result**

- `FlowOutputs`: Outputs

Id `flow.runFlow`

### Label

A target for "Go to" and for error handling.

**Settings**

- **Name** (text, required)

Id `flow.label`

### Go to

Jumps to a label in the same subflow.

**Settings**

- **Label** (label, required)

Id `flow.goto`

### On block error

Catches errors of the steps inside, optionally retries them and decides how to go on.

**Settings**

- **Retry block (times)** (number): default `0`
- **Delay before retry (s)** (number): default `2`
- **Then** (choice): Continue after the block · Throw the error · Go to label · Run subflow; default Continue after the block
- **Target (label or subflow)** (text, required), only with Then = Go to label or Run subflow

**Result**

- `ErrorMessage`: Error message

Id `flow.onError`

### Throw custom error

Fails with your own message, for example when a check does not pass.

**Settings**

- **Message** (text, required)

Id `flow.throw`

### Get last error

Returns the message of the most recent error.

**Result**

- `LastError`: Error

Id `flow.lastError`

### Stop flow

Ends the whole flow, successfully or with an error.

**Settings**

- **Result** (choice): Successful · With error; default Successful
- **Error message** (text), only with Result = With error

Id `flow.stop`

### Log message

Writes a line to the run log.

**Settings**

- **Message** (multi-line text, required)
- **Level** (choice): Info · Warning · Error; default Info

Id `flow.log`

### Get credential

Reads user name and password from the stored credentials. The password stays hidden on screen and in the log.

**Settings**

- **Credential** (credential, required)

**Result**

- `UserName`: User name
- `Password`: Password

Id `flow.credential`

## Browser automation

### Launch browser

Starts Edge or Chrome with its own profile and optionally opens an address. Almost every web automation begins here.

**Settings**

- **Browser** (choice): Microsoft Edge · Google Chrome; default Microsoft Edge
- **Initial URL** (text)
- **Maximized** (on or off): default off
- **Invisible (headless)** (on or off): default off
- **Questions of the page ("Sure?")** (choice): Decline · Confirm; default Decline

**Result**

- `Browser`: Browser

Id `browser.launch`

### Attach to running browser

Connects to a browser that AblaufPilot has already started and picks a tab.

**Settings**

- **Browser** (choice): Microsoft Edge · Google Chrome; default Microsoft Edge
- **Tab with title or URL (empty = any)** (text)
- **If several match** (choice): Take the first · Only take a newly opened one, the last; default Take the first
- **Questions of the page ("Sure?")** (choice): As before · Decline · Confirm; default As before

**Result**

- `Browser`: Browser

Id `browser.attach`

### Go to web page

Opens an address in the tab, reloads it or goes back and forward.

**Settings**

- **Browser** (text): default `%Browser%`
- **Navigate** (choice): To URL · Back · Forward · Reload; default To URL
- **URL** (text, required), only with Navigate = To URL
- **Wait at most (s)** (number): default `60`

Id `browser.goto`

### Create new tab

Opens another tab in the same browser.

**Settings**

- **Browser** (text): default `%Browser%`
- **URL** (text)

**Result**

- `NewTab`: Tab

Id `browser.newTab`

### Close tab

Closes only this tab.

**Settings**

- **Browser** (text): default `%Browser%`

Id `browser.closeTab`

### Close web browser

Closes the browser with all its tabs.

**Settings**

- **Browser** (text): default `%Browser%`

Id `browser.close`

### Click element on web page

Clicks a link, button or other element of the web page.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`
- **Click type** (choice): Left click · Double click · Right click · Middle click; default Left click

Id `browser.click`

### Populate text field on web page

Writes text into an input field of the web page, such as search, name or sign-in.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`
- **Text** (multi-line text)
- **Input** (choice): Replace content · Type characters; default Replace content

Id `browser.fill`

### Press key on web element

Presses a key while the element has the focus, such as Enter to submit.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`
- **Key, e.g. Enter or Control+A** (text): default `Enter`

Id `browser.keys`

### Focus text field on web page

Moves the input focus to an element of the web page.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`

Id `browser.focus`

### Hover mouse over element on web page

Moves the pointer over an element, for example to open a menu.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`

Id `browser.hover`

### Set check box state on web page

Checks or unchecks a checkbox on the web page.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`
- **State** (choice): Checked · Unchecked; default Checked

Id `browser.check`

### Select radio button on web page

Selects a radio button on the web page.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`

Id `browser.radio`

### Set drop-down list value on web page

Selects an entry in a drop-down list on the web page.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`
- **Select by** (choice): Text · Value · Index; default Text
- **Option (several: list)** (text, required)

Id `browser.select`

### Upload file to web page

Hands a file to an upload field of the web page.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`
- **File (several: list)** (file, required)

Id `browser.upload`

### Click download link on web page

Clicks a download link, waits for the file and saves it in the target folder.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`
- **Target folder** (folder, required)
- **If the file already exists** (choice): Overwrite · Use a new name; default Overwrite

**Result**

- `DownloadedFile`: File

Id `browser.download`

### Get details of element on web page

Reads text, field value, attribute or state of an element on the web page.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`
- **Attribute** (choice): Text · Field value · HTML attribute · HTML · Checked · Exists; default Text
- **Attribute name** (text): default `href`; only with Attribute = HTML attribute

**Result**

- `AttributeValue`: Value

Id `browser.get`

### Extract data from web page

Reads tables and repeating entries of a web page into a data table, optionally across several pages.

**Settings**

- **Browser** (text): default `%Browser%`
- **Web element** (UI element, required)
- **Wait at most (s)** (number): default `30`
- **Columns: Name=selector[@attribute] per line (empty = automatic)** (multi-line text)
- **Selector for "next page" (optional)** (text)
- **Maximum pages** (number): default `10`
- **Leave out hidden rows** (on or off): default off

**Result**

- `DataFromWebPage`: Data

Id `browser.extract`

### Get details of web page

Reads title, address, visible text or source of the whole page.

**Settings**

- **Browser** (text): default `%Browser%`
- **Property** (choice): Title · URL · Page text · Source; default Title

**Result**

- `WebPageProperty`: Value

Id `browser.details`

### Run JavaScript function on web page

Runs your own JavaScript on the page and returns its result.

**Settings**

- **Browser** (text): default `%Browser%`
- **JavaScript, e.g. () => document.title** (Code): default `() => document.title`

**Result**

- `Result`: Result

Id `browser.js`

### Take screenshot of web page

Saves a picture of the page, its visible part or one element.

**Settings**

- **Browser** (text): default `%Browser%`
- **Only this element (optional)** (UI element)
- **Full page** (on or off): default off
- **Image file (.png)** (file to save, required)

Id `browser.screenshot`

### Save web page as PDF

Saves the web page as a PDF file.

**Settings**

- **Browser** (text): default `%Browser%`
- **PDF file** (file to save, required)

Id `browser.pdf`

### If web page contains

Runs the steps inside when the page does or does not show an element or text.

**Settings**

- **Browser** (text): default `%Browser%`
- **Check if** (choice): Is visible · Is not visible · Page contains text · Page does not contain text; default Is visible
- **Web element** (UI element, required), only with Check if = Is visible or Is not visible
- **Text** (text, required), only with Check if = Page contains text or Page does not contain text

Id `browser.if`

### Wait for web page content

Waits until an element or text appears on the page or disappears.

**Settings**

- **Browser** (text): default `%Browser%`
- **Until** (choice): Is visible · Is not visible · Page contains text · Page does not contain text; default Is visible
- **Web element** (UI element, required), only with Until = Is visible or Is not visible
- **Text** (text, required), only with Until = Page contains text or Page does not contain text
- **Timeout (s, 0 = none)** (number): default `30`

Id `browser.wait`

## Windows

### Get window

Finds an open window and stores it as a variable for further steps.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)
- **Bring to front** (on or off): default on

**Result**

- `Window`: Window

Id `window.get`

### Get active window

Returns the window that is currently in front.

**Result**

- `Window`: Window

Id `window.active`

### Focus window

Brings a window to the front so keys and clicks reach it.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)

Id `window.focus`

### Set window state

Maximizes, minimizes or restores a window.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)
- **State** (choice): Restored · Maximized · Minimized; default Restored

Id `window.state`

### Set window visibility

Hides a window or shows it again without closing it.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)
- **State** (choice): Visible · Hidden; default Visible

Id `window.visibility`

### Move window

Places the top left corner of the window at a screen position.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)
- **X** (number): default `0`
- **Y** (number): default `0`

Id `window.move`

### Resize window

Sets the width and height of the window in pixels.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)
- **Width** (number): default `1200`
- **Height** (number): default `800`

Id `window.resize`

### Close window

Closes a window like a click on the X. The program may still ask whether to save.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)

Id `window.close`

### If window

Runs the steps inside when a window is open, not open or in front.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)
- **Check** (choice): Is open · Is not open · Is focused; default Is open

Id `window.if`

### Wait for window

Waits until a window appears, closes or comes to the front.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)
- **Until it** (choice): Is open · Is not open · Is focused; default Is open
- **Timeout (s, 0 = none)** (number): default `30`

Id `window.wait`

## UI automation

### Click UI element

Clicks an element of a program window. "Invoke without mouse" leaves the pointer alone.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`
- **Click type** (choice): Left click · Double click · Right click · Middle click · Invoke without mouse; default Left click

Id `ui.click`

### Press button

Triggers a button in a program, if possible without moving the pointer.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`

Id `ui.press`

### Populate text field

Writes text into an input field of a program. Appending to a password only works with "Simulate typing".

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`
- **Text** (multi-line text)
- **Existing text** (choice): Replace · Append; default Replace
- **Simulate typing** (on or off): default off

Id `ui.setText`

### Focus UI element

Moves the input focus to an element of a program.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`

Id `ui.focus`

### Set checkbox state

Checks or unchecks a checkbox in a program.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`
- **State** (choice): Checked · Unchecked; default Checked

Id `ui.check`

### Select radio button

Selects a radio button in a program.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`

Id `ui.radio`

### Set drop-down list value

Selects an entry in a drop-down list of a program.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`
- **Select by** (choice): Text · Index; default Text
- **Item** (text, required)

Id `ui.select`

### Select tab

Switches to a tab inside a program window.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`

Id `ui.tab`

### Select menu option

Opens a menu of the window and picks an entry by its path. The beginning of an entry is enough if only one begins like that.

**Settings**

- **Window (element, title or %Window%)** (UI element, required)
- **Menu path, e.g. File > Save** (text, required)

Id `ui.menu`

### Expand/collapse tree node

Expands or collapses a node in a tree view.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`
- **Action** (choice): Expand · Collapse; default Expand

Id `ui.expand`

### Hover mouse over UI element

Moves the pointer over an element without clicking.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`

Id `ui.hover`

### Drag and drop UI element

Drags one element onto another and drops it there.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`
- **Target element** (UI element, required)

Id `ui.drag`

### Get details of UI element

Reads text, name, state or position of an element in a program.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`
- **Attribute** (choice): Text or value · Name · Checked/selected · Enabled · Exists · Location and size; default Text or value

**Result**

- `AttributeValue`: Value

Id `ui.get`

### Get selected checkboxes/radio buttons

Returns the names of all checked boxes and selected options in a window.

**Settings**

- **Window or area** (UI element, required)
- **Wait at most (s)** (number): default `10`

**Result**

- `Selected`: Names

Id `ui.selected`

### Extract data from window

Reads a table or list from a program window into a data table, at most 10,000 entries of a long list.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`

**Result**

- `DataFromWindow`: Data

Id `ui.extract`

### Take screenshot of UI element

Saves a picture of just this element.

**Settings**

- **UI element** (UI element, required)
- **Wait at most (s)** (number): default `10`
- **Image file (.png)** (file to save, required)

Id `ui.screenshot`

### If window contains

Runs the steps inside when an element exists, is enabled or contains a text.

**Settings**

- **UI element** (UI element, required)
- **Check if it** (choice): Exists · Does not exist · Is enabled · Contains text; default Exists
- **Text** (text, required), only with Check if it = Contains text

Id `ui.if`

### Wait for window content

Waits until an element appears, disappears, becomes usable or shows a text.

**Settings**

- **UI element** (UI element, required)
- **Until it** (choice): Exists · Does not exist · Is enabled · Contains text; default Exists
- **Text** (text, required), only with Until it = Contains text
- **Timeout (s, 0 = none)** (number): default `30`

Id `ui.wait`

## SAP GUI

### Sign in to SAP

Opens an entry of SAP Logon and signs in with a stored credential. Almost every SAP flow begins here.

**Settings**

- **Entry in SAP Logon** (text, required)
- **Credential (empty for single sign-on)** (credential)
- **Client (empty = default)** (text)
- **Language, e.g. EN (empty = default)** (text)
- **If the user is already signed in** (choice): Stop · Sign in as well; default Stop
- **Wait at most (s)** (number): default `90`

**Result**

- `SAP`: SAP session

Id `sap.login`

### Connect to running SAP

Connects to an SAP session that is already open and signed in.

**Settings**

- **System or entry in SAP Logon (empty = any)** (text)
- **Transaction (empty = any)** (text)
- **Wait at most (s)** (number): default `30`

**Result**

- `SAP`: SAP session

Id `sap.attach`

### Open new SAP session

Opens another session of the same SAP system.

**Settings**

- **SAP session** (text): default `%SAP%`
- **Wait at most (s)** (number): default `30`

**Result**

- `NewSAP`: New session

Id `sap.newSession`

### Close SAP session

Closes an SAP session or signs out of the system. Unsaved entries are lost.

**Settings**

- **SAP session** (text): default `%SAP%`
- **Close** (choice): Only this session · All sessions of this system (sign out); default Only this session
- **Wait at most (s)** (number): default `30`

Id `sap.close`

### Start SAP transaction

Starts a transaction by its code, such as VA03 or ME23N.

**Settings**

- **SAP session** (text): default `%SAP%`
- **Transaction code, e.g. VA03** (text, required)
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.start`

### Press SAP key

Presses an SAP key such as Enter, F8 to execute or Ctrl+S to save; the window need not be in front.

**Settings**

- **SAP session** (text): default `%SAP%`
- **Key** (choice): Enter · F3 – Back · F8 – Execute · Ctrl+S – Save · F12 – Cancel · Shift+F3 – Exit · F4 – Show values · F2 – Choose · F1 – Help · F5 · F6 · F7 · F9 · F10 · Ctrl+F – Find · Ctrl+P – Print · Page up · Page down · Other (number); default Enter
- **Number of the key (VKey)** (number): default `0`; only with Key = Other (number)
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.key`

### Choose SAP menu

Picks an entry of the SAP menu bar by its path.

**Settings**

- **SAP session** (text): default `%SAP%`
- **Menu path, e.g. System > Status** (text, required)
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.menu`

### Fill SAP field

Writes text into an input field of an SAP screen.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Text** (multi-line text)
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.fill`

### Press SAP button

Presses a button on an SAP screen. In lists it triggers the line like a double click.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.press`

### Set SAP drop-down list

Selects an entry in a drop-down list of an SAP screen.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Select by** (choice): Text · Key; default Text
- **Item** (text, required)
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.select`

### Set SAP checkbox

Checks or unchecks a checkbox on an SAP screen.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **State** (choice): Checked · Unchecked; default Checked
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.check`

### Choose SAP tab or option

Selects a tab or a radio button on an SAP screen.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.choose`

### Put cursor in SAP field

Puts the cursor in an SAP field, for example before F4 or F2.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Wait at most (s)** (number): default `60`

Id `sap.focus`

### Read SAP field

Reads text, key, checkbox or state of an SAP field.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Attribute** (choice): Text · Key of the drop-down list · Checked or selected · Changeable · Tooltip · Exists; default Text
- **Wait at most (s)** (number): default `60`

**Result**

- `SapValue`: Value

Id `sap.get`

### Read SAP table

Reads an ALV list, a table or a tree from SAP completely into a data table, for example for Excel.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Column names** (choice): Titles · Technical names; default Titles
- **Maximum rows (0 = all)** (number): default `0`
- **Wait at most (s)** (number): default `300`

**Result**

- `SapTable`: Table

Id `sap.table`

### Use cell in SAP table

Finds a row in an SAP table and clicks, selects, reads or fills a cell there.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Action** (choice): Double click · Click · Select row · Enter value · Press button in the cell · Read value; default Double click
- **Find row by** (choice): Number (from 0) · Content of a column; default Number (from 0)
- **Row** (number): default `0`; only with Find row by = Number (from 0)
- **Search in column** (text, required), only with Find row by = Content of a column
- **Content to find** (text, required), only with Find row by = Content of a column
- **Column (title, technical name or number from 0)** (text, required), except with Action = Select row
- **Value (for checkboxes: yes or no)** (text), only with Action = Enter value
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

**Result**

- `SapCell`: Value

Id `sap.cell`

### Press button in SAP toolbar

Presses a button in the toolbar of an ALV list, including an entry in its menu.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Button (text, tooltip or id)** (text, required)
- **Entry in the button's menu (optional)** (text)
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.toolbar`

### Choose entry in SAP tree

Picks an entry in an SAP tree by its path, expanding it on the way.

**Settings**

- **SAP session** (text): default `%SAP%`
- **SAP field** (UI element, required)
- **Find by** (choice): Path · Key of the node; default Path
- **Path, e.g. Favorites > Orders, or key** (text, required)
- **Action** (choice): Double click · Select · Expand · Collapse · Click link in the column · Press button in the column; default Double click
- **Column (technical name, only for trees with columns)** (text), except with Action = Expand or Collapse
- **Stop when SAP reports an error** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `sap.tree`

### Read SAP message

Reads the message in the SAP status bar, such as a new document number.

**Settings**

- **SAP session** (text): default `%SAP%`
- **Wait at most (s)** (number): default `30`

**Result**

- `SapMessage`: Message
- `SapMessageType`: Type (S, W, E, A, I)
- `SapMessageId`: Number, e.g. V1 311

Id `sap.status`

### If SAP

Runs the steps inside when SAP shows a field, a dialog window, a message or a transaction.

**Settings**

- **SAP session** (text): default `%SAP%`
- **Check if** (choice): SAP field exists · SAP field does not exist · A dialog window is open · No dialog window is open · SAP reports an error · Message contains text · Window title contains text · Transaction is text; default SAP field exists
- **SAP field** (UI element, required), only with Check if = SAP field exists or SAP field does not exist
- **Text** (text, required), only with Check if = Message contains text or Window title contains text or Transaction is text

Id `sap.if`

### Wait for SAP

Waits until SAP shows a field, a dialog window, a message or a transaction.

**Settings**

- **SAP session** (text): default `%SAP%`
- **Until** (choice): SAP field exists · SAP field does not exist · A dialog window is open · No dialog window is open · SAP reports an error · Message contains text · Window title contains text · Transaction is text; default SAP field exists
- **SAP field** (UI element, required), only with Until = SAP field exists or SAP field does not exist
- **Text** (text, required), only with Until = Message contains text or Window title contains text or Transaction is text
- **Timeout (s, 0 = none)** (number): default `60`

Id `sap.wait`

## SAP Fiori

### Open SAP Fiori and sign in

Opens the Fiori launchpad or an SAP app in the browser and signs in with a stored credential. Almost every Fiori flow begins here.

**Settings**

- **Address of the launchpad or app** (text, required)
- **Credential (empty for single sign-on)** (credential)
- **Client (empty = default)** (text)
- **Language, e.g. EN (empty = default)** (text)
- **Browser** (choice): Microsoft Edge · Google Chrome; default Microsoft Edge
- **Invisible (headless)** (on or off): default off
- **Questions of the page ("Sure?")** (choice): Decline · Confirm; default Decline
- **Wait at most (s)** (number): default `90`

**Result**

- `Browser`: Browser

Id `fiori.login`

### Open Fiori app

Opens an app in the launchpad by the title of its tile or its target, such as PurchaseOrder-manage.

**Settings**

- **Browser** (text): default `%Browser%`
- **Title of the tile or target, e.g. PurchaseOrder-manage** (text, required)
- **Wait at most (s)** (number): default `60`

Id `fiori.app`

### Fill Fiori field

Writes text into a field of a Fiori app, found by its label.

**Settings**

- **Browser** (text): default `%Browser%`
- **Label or web element** (UI element, required)
- **Text** (multi-line text)
- **Afterwards** (choice): Leave the field · Press Enter; default Leave the field
- **Stop when SAP does not accept the value** (on or off): default on
- **Wait at most (s)** (number): default `60`

Id `fiori.fill`

### Click in Fiori

Clicks a button, link, tab or list entry in a Fiori app and waits until SAP is done.

**Settings**

- **Browser** (text): default `%Browser%`
- **Label or web element** (UI element, required)
- **Wait at most (s)** (number): default `60`

Id `fiori.press`

### Select in Fiori list

Selects one or more entries in a drop-down list of a Fiori app.

**Settings**

- **Browser** (text): default `%Browser%`
- **Label or web element** (UI element, required)
- **Entry (several: list)** (text, required)
- **Wait at most (s)** (number): default `60`

Id `fiori.select`

### Set Fiori checkbox

Sets a checkbox, a switch or a radio button of a Fiori app.

**Settings**

- **Browser** (text): default `%Browser%`
- **Label or web element** (UI element, required)
- **State** (choice): On · Off; default On
- **Wait at most (s)** (number): default `60`

Id `fiori.check`

### Read Fiori field

Reads the content of a field of a Fiori app by its label.

**Settings**

- **Browser** (text): default `%Browser%`
- **Label or web element** (UI element, required)
- **Wait at most (s)** (number): default `60`

**Result**

- `FioriValue`: Value

Id `fiori.get`

### Read Fiori table

Reads a table or list of a Fiori app completely into a data table, even if it only loads while scrolling.

**Settings**

- **Browser** (text): default `%Browser%`
- **Table as web element (empty = the only one)** (UI element)
- **Maximum rows** (number): default `5000`
- **Wait at most (s)** (number): default `60`

**Result**

- `FioriTable`: Table

Id `fiori.table`

### Use row in Fiori table

Finds a row in a Fiori table and opens it, selects it or presses a button in it.

**Settings**

- **Browser** (text): default `%Browser%`
- **Table as web element (empty = the only one)** (UI element)
- **Row that contains** (text, required)
- **In column (empty = any)** (text)
- **Action** (choice): Open (click) · Select · Press button in the row; default Open (click)
- **Label of the button** (text, required), only with Action = Press button in the row
- **Wait at most (s)** (number): default `60`

Id `fiori.row`

### Read Fiori message

Reads the message of a Fiori app, such as a new document number or an error.

**Settings**

- **Browser** (text): default `%Browser%`
- **Wait at most (s)** (number): default `10`

**Result**

- `MessageText`: Text of the message (empty = none)
- `MessageType`: Type (S, W, E, I)

Id `fiori.message`

### Wait until Fiori has loaded

Waits until a Fiori app has finished loading and, if wanted, a certain text is visible.

**Settings**

- **Browser** (text): default `%Browser%`
- **And this text is visible (optional)** (text)
- **Wait at most (s)** (number): default `60`

Id `fiori.wait`

## Mouse

### Send mouse click

Clicks at the current spot or at fixed screen coordinates. "Click UI element" is more reliable.

**Settings**

- **Button** (choice): Left · Right · Middle; default Left
- **Event** (choice): Click · Double click · Press · Release; default Click
- **X (empty = current)** (number)
- **Y** (number)

Id `mouse.click`

### Move mouse

Moves the mouse pointer to a position on the screen or in the window.

**Settings**

- **X** (number): default `0`
- **Y** (number): default `0`
- **Relative to** (choice): Screen · Active window · Current position; default Screen
- **Move smoothly** (on or off): default on

Id `mouse.move`

### Get mouse position

Returns the current position of the mouse pointer.

**Result**

- `X`: X
- `Y`: Y

Id `mouse.position`

### Scroll mouse wheel

Turns the mouse wheel to scroll up, down or sideways.

**Settings**

- **Notches (negative = down)** (number): default `-3`
- **Horizontal** (on or off): default off

Id `mouse.scroll`

### Drag with mouse

Presses the left button, drags from one point to another and releases.

**Settings**

- **From X** (number, required)
- **From Y** (number, required)
- **To X** (number, required)
- **To Y** (number, required)

Id `mouse.drag`

### Move mouse to image

Finds a picture on the screen and moves the mouse there, optionally clicking. Helps when there is no UI element.

**Settings**

- **Image** (image, required)
- **Tolerance (%)** (number): default `5`
- **Search for at most (s)** (number): default `10`
- **Then click** (choice): No · Left click · Double click · Right click; default No

**Result**

- `X`: X
- `Y`: Y

Id `mouse.toImage`

### Move mouse to text on screen (OCR)

Finds a word on the screen with text recognition and moves the mouse there.

**Settings**

- **Text** (text, required)
- **Search for at most (s)** (number): default `10`
- **Then click** (choice): No · Left click · Double click · Right click; default No

**Result**

- `X`: X
- `Y`: Y

Id `mouse.toText`

### Wait for mouse

Waits until the pointer moves or the busy cursor appears or disappears.

**Settings**

- **Until pointer** (choice): Moves · Becomes busy · Is ready; default Moves
- **Timeout (s, 0 = none)** (number): default `30`

Id `mouse.wait`

### If image

Runs the steps inside when a picture is or is not visible on the screen.

**Settings**

- **Image** (image, required)
- **Tolerance (%)** (number): default `5`
- **Check** (choice): Is visible · Is not visible; default Is visible

Id `mouse.ifImage`

### Wait for image

Waits until a picture appears on the screen or disappears.

**Settings**

- **Image** (image, required)
- **Tolerance (%)** (number): default `5`
- **Until it** (choice): Appears · Disappears; default Appears
- **Timeout (s, 0 = none)** (number): default `30`

Id `mouse.waitImage`

## Keyboard

### Send keys

Types text and key combinations into the active window.

**Settings**

- **Text and keys, e.g. Hello{Enter}{Ctrl+S}** (multi-line text, required)
- **Delay between keys (ms)** (number): default `10`

Id `keys.send`

### Press or release key

Holds a key down or releases it, such as Shift during several clicks.

**Settings**

- **Key(s), e.g. Ctrl+Shift** (keys, required)
- **Action** (choice): Press and hold · Release; default Press and hold

Id `keys.press`

### Set key state

Turns Caps Lock, Num Lock or Scroll Lock on or off.

**Settings**

- **Key** (choice): Caps Lock · Num Lock · Scroll Lock; default Caps Lock
- **State** (choice): On · Off; default On

Id `keys.toggle`

### Wait for shortcut key

Pauses the flow until someone presses a certain key combination.

**Settings**

- **Keys, e.g. Ctrl+F9** (keys, required)
- **Timeout (s, 0 = none)** (number): default `0`

Id `keys.waitShortcut`

### Get keyboard identifier

Returns the ID of the current keyboard layout.

**Result**

- `KeyboardLayoutId`: Layout

Id `keys.getLayout`

### Set keyboard identifier

Switches the keyboard layout, for example to German or English.

**Settings**

- **Layout, e.g. 00000409 (US)** (text): default `00000407`

Id `keys.setLayout`

### Block input

Blocks mouse and keyboard so nobody disturbs the flow, or releases them. Windows requires administrator rights.

**Settings**

- **Input** (choice): Block · Unblock; default Block

Id `keys.block`

## Excel

### Launch Excel

Opens an Excel file or creates a new one, even without Excel installed. Further Excel steps work with %Excel%.

**Settings**

- **Workbook** (choice): Open existing · Create new; default Open existing
- **File (.xlsx, .xlsm)** (file, required), only with Workbook = Open existing
- **Sheet (empty = first)** (text)

**Result**

- `Excel`: Excel workbook

Id `excel.open`

### Save Excel

Saves the changes to the same or a new file.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Save as (empty = same file)** (file to save)

Id `excel.save`

### Close Excel

Releases the workbook. Unsaved changes are lost unless "Save first" is on.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Save first** (on or off): default off

Id `excel.close`

### Read from Excel worksheet

Reads a cell, a range or the whole used sheet. A range becomes a table.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Range, e.g. B2 or A1:C10** (text)
- **First line contains column names** (on or off): default off
- **As formatted text** (on or off): default off

**Result**

- `ExcelData`: Data

Id `excel.read`

### Write to Excel worksheet

Writes a value, list, table or formula to the sheet, starting at a cell.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Value, list, table or =formula** (multi-line text)
- **Start at cell** (text): default `A1`
- **Include column names (tables)** (on or off): default off
- **Write numbers as numbers** (on or off): default off
- **Write values starting with = as text** (on or off): default off

Id `excel.write`

### Append cells in Excel worksheet

Writes a row or table below the last used row.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Table, row or list** (text, required)
- **Write numbers as numbers** (on or off): default off
- **Write values starting with = as text** (on or off): default off

**Result**

- `FirstRow`: First new row

Id `excel.append`

### Read formula from Excel

Reads the formula of a cell instead of its result.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Range, e.g. B2 or A1:C10** (text): default `A1`

**Result**

- `CellFormula`: Formula

Id `excel.formula`

### Get first free column/row

Returns the first empty row and column after the existing data.

**Settings**

- **Excel workbook** (text): default `%Excel%`

**Result**

- `FirstFreeColumn`: Column
- `FirstFreeRow`: Row

Id `excel.free`

### Get first free row on column

Returns the first empty row in a certain column.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Column (letter or number)** (text): default `A`

**Result**

- `FirstFreeRowOnColumn`: Row

Id `excel.freeInColumn`

### Get empty cell

Returns the first empty cell in a range.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Range, e.g. B2 or A1:C10** (text): default `A1:A1000`

**Result**

- `EmptyCell`: Cell

Id `excel.emptyCell`

### Get column name

Turns a column number into its letters, such as 28 into AB.

**Settings**

- **Column number** (number): default `1`

**Result**

- `ColumnName`: Name

Id `excel.columnName`

### Get used range

Returns the range that contains data, such as A1:F200.

**Settings**

- **Excel workbook** (text): default `%Excel%`

**Result**

- `Range`: Range

Id `excel.used`

### Get table range

Returns the range of a named Excel table.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Table name** (text, required)

**Result**

- `Range`: Range

Id `excel.tableRange`

### Get all Excel worksheets

Returns the names of all sheets as a list.

**Settings**

- **Excel workbook** (text): default `%Excel%`

**Result**

- `SheetNames`: Names

Id `excel.sheets`

### Get active Excel worksheet

Returns name and number of the sheet currently in use.

**Settings**

- **Excel workbook** (text): default `%Excel%`

**Result**

- `SheetName`: Name
- `SheetIndex`: Index

Id `excel.activeSheet`

### Set active Excel worksheet

Switches the sheet that the following steps refer to.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Sheet (name or number)** (text, required)

Id `excel.setSheet`

### Add new worksheet

Creates a new sheet in the workbook.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Name** (text, required)
- **Position** (choice): Last · First; default Last

Id `excel.addSheet`

### Rename Excel worksheet

Gives a sheet a new name.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Sheet** (text, required)
- **New name** (text, required)

Id `excel.renameSheet`

### Copy Excel worksheet

Creates a copy of a sheet in the same workbook.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Sheet** (text, required)
- **Name of the copy** (text, required)

Id `excel.copySheet`

### Delete Excel worksheet

Removes a sheet and its contents from the workbook.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Sheet** (text, required)

Id `excel.deleteSheet`

### Insert row to Excel worksheet

Inserts an empty row before the given row.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Before row** (number): default `1`

Id `excel.insertRow`

### Delete row from Excel worksheet

Removes an entire row; the following rows move up.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Row** (number): default `1`

Id `excel.deleteRow`

### Insert column to Excel worksheet

Inserts an empty column before the given column.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Column (letter or number)** (text): default `A`

Id `excel.insertColumn`

### Delete column from Excel worksheet

Removes an entire column; the following columns move over.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Column (letter or number)** (text): default `A`

Id `excel.deleteColumn`

### Delete from Excel worksheet

Removes cells and shifts the neighbours. To only empty them use "Clear cells in Excel worksheet".

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Range, e.g. B2 or A1:C10** (text, required)
- **Shift cells** (choice): Up · Left; default Up

Id `excel.deleteCells`

### Clear cells in Excel worksheet

Clears contents, formatting or both without moving cells.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Range, e.g. B2 or A1:C10** (text, required)
- **Clear** (choice): Contents · Formats · All; default Contents

Id `excel.clear`

### Copy and paste cells

Copies a range to another place, also on another sheet.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Range, e.g. B2 or A1:C10** (text, required)
- **Paste at cell** (text, required)
- **Target sheet (empty = active)** (text)

Id `excel.copy`

### Auto fill cells

Extends a source cell over a range. Formulas adapt. Numbers go up by 1 per cell, a date by one day if you choose so, or all cells get the same value.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Source cell** (text, required)
- **Range, e.g. B2 or A1:C10** (text, required)
- **Values** (choice): Count numbers up · Same everywhere · Count numbers and dates up; default Count numbers up

Id `excel.fill`

### Find and replace cells

Looks for text in the sheet and optionally replaces it.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Text to find** (text, required)
- **Whole cell** (on or off): default off
- **Match case** (on or off): default off
- **Replace** (on or off): default off
- **Replace with** (text), only with Replace = on
- **Write values starting with = as text** (on or off): default off; only with Replace = on
- **Range, e.g. B2 or A1:C10** (text)

**Result**

- `Cells`: Cells found

Id `excel.find`

### Lookup range

Looks up a value in the first column and returns the value from another column of that row, like VLOOKUP.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Lookup value** (text, required)
- **Range, e.g. B2 or A1:C10** (text)
- **Return from column no. in range** (number): default `2`

**Result**

- `LookupResult`: Result
- `Found`: Found

Id `excel.lookup`

### Sort cells

Sorts the rows of a range by a column.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Range, e.g. B2 or A1:C10** (text)
- **By column no. in range** (number): default `1`
- **Descending** (on or off): default off
- **First row is header** (on or off): default on

Id `excel.sort`

### Filter cells

Sets a filter in the sheet so only matching rows stay visible.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Range, e.g. B2 or A1:C10** (text)
- **Column no. in range** (number): default `1`
- **Operator** (choice): equals · does not equal · is greater than · is less than · contains · starts with; default equals
- **Value** (text, required)

Id `excel.filter`

### Clear filters

Removes the filter and shows all rows again.

**Settings**

- **Excel workbook** (text): default `%Excel%`

Id `excel.clearFilter`

### Format cells

Sets fill colour, font colour, bold and number format.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Range, e.g. B2 or A1:C10** (text, required)
- **Fill color, e.g. #FFF2CC** (text)
- **Font color** (text)
- **Bold** (on or off): default off
- **Number format, e.g. #,##0.00** (text)

Id `excel.format`

### Resize columns or rows

Adjusts column width or row height, automatically or to a fixed size.

**Settings**

- **Excel workbook** (text): default `%Excel%`
- **Resize** (choice): Columns · Rows; default Columns
- **Size (empty = automatic)** (number)
- **Range, e.g. B2 or A1:C10** (text)

Id `excel.resize`

### Run Excel macro (needs Excel)

Runs a macro of an .xlsm file. Only this action needs Excel to be installed. If you stop the flow, unsaved changes are lost.

**Settings**

- **File (.xlsm)** (file, required)
- **Macro** (text, required)
- **Arguments (one per line)** (multi-line text)
- **Save afterwards** (on or off): default on

**Result**

- `MacroResult`: Return value

Id `excel.macro`

## Files

### If file exists

Runs the steps inside when a file exists or does not exist.

**Settings**

- **File** (file, required)
- **Check** (choice): Exists · Does not exist; default Exists

Id `file.if`

### Wait for file

Waits until a file appears or disappears.

**Settings**

- **File** (file, required)
- **Until it is** (choice): Created · Deleted; default Created
- **Timeout (s, 0 = none)** (number): default `60`

Id `file.wait`

### Copy file(s)

Copies one or more files to a folder. Wildcards such as *.pdf are allowed.

**Settings**

- **File(s), also *.pdf** (file, required)
- **Target folder** (folder, required)
- **If target exists** (choice): Skip · Overwrite · Throw error; default Skip

**Result**

- `CopiedFiles`: Files

Id `file.copy`

### Move file(s)

Moves one or more files to another folder.

**Settings**

- **File(s), also *.pdf** (file, required)
- **Target folder** (folder, required)
- **If target exists** (choice): Skip · Overwrite · Throw error; default Skip

**Result**

- `MovedFiles`: Files

Id `file.move`

### Delete file(s)

Deletes files, normally to the recycle bin. "Permanently" cannot be undone.

> [!WARNING]
> This action deletes for good or ends something. The assistant and agents point that out first.

**Settings**

- **File(s), also *.tmp** (file, required)
- **Delete** (choice): To recycle bin · Permanently; default To recycle bin
- **Also delete write-protected files** (on or off): default off; only with Delete = Permanently

Id `file.delete`

### Rename file(s)

Renames files: new name, prefix or suffix, replacement, date, number or another extension.

**Settings**

- **File(s)** (file, required)
- **Scheme** (choice): New name · Add prefix · Add suffix · Replace text · Change extension · Add date · Number sequentially; default New name
- **Text** (text, required), except with Scheme = Add date or Number sequentially
- **Replace with** (text), only with Scheme = Replace text
- **Date format** (text): default `yyyy-MM-dd`; only with Scheme = Add date
- **If target exists** (choice): Skip · Overwrite · Throw error; default Skip

**Result**

- `RenamedFiles`: Files

Id `file.rename`

### Read text from file

Reads the contents of a text file, as one text or line by line.

**Settings**

- **File** (file, required)
- **Store as** (choice): Single text · List (per line); default Single text
- **Encoding** (choice): Automatic · UTF-8 · UTF-8 with BOM · UTF-16 · Western European · ASCII; default Automatic

**Result**

- `FileContents`: Contents

Id `file.read`

### Write text to file

Writes text to a file or appends it. The file is created if missing.

**Settings**

- **File** (file to save, required)
- **Text** (multi-line text)
- **Append new line** (on or off): default on
- **If file exists** (choice): Overwrite · Append; default Overwrite
- **Encoding** (choice): UTF-8 · UTF-8 with BOM · UTF-16 · Western European · ASCII; default UTF-8

Id `file.write`

### Read from CSV file

Reads a CSV file into a table and detects the separator itself.

**Settings**

- **File** (file, required)
- **Separator** (choice): Automatic · Semicolon · Comma · Tab · Pipe; default Automatic
- **First line contains column names** (on or off): default on
- **Encoding** (choice): Automatic · UTF-8 · UTF-8 with BOM · UTF-16 · Western European · ASCII; default Automatic

**Result**

- `CSVTable`: Table

Id `file.readCsv`

### Write to CSV file

Writes a table as a CSV file that Excel also opens correctly.

**Settings**

- **Table** (text, required)
- **File** (file to save, required)
- **Separator** (choice): Automatic · Semicolon · Comma · Tab · Pipe; default Automatic
- **First line contains column names** (on or off): default on
- **If file exists** (choice): Overwrite · Append (without header); default Overwrite
- **Encoding** (choice): UTF-8 with BOM (for Excel) · UTF-8 · UTF-8 with BOM · UTF-16 · Western European · ASCII; default UTF-8 with BOM (for Excel)

Id `file.writeCsv`

### Get file info

Returns size, date, name and path parts of a file.

**Settings**

- **File** (file, required)

**Result**

- `File`: File

Id `file.info`

### Get file path part

Splits a path into folder, file name and extension; the file does not have to exist.

**Settings**

- **Path** (text, required)

**Result**

- `RootPath`: Root
- `Directory`: Directory
- `FileName`: File name
- `FileNameNoExtension`: Name without extension
- `FileExtension`: Extension

Id `file.pathPart`

### Get temporary file

Creates an empty file with a unique name in the temporary folder.

**Result**

- `TempFile`: File

Id `file.temp`

### Convert file to Base64

Reads a file as Base64 text, for example for a web service.

**Settings**

- **File** (file, required)

**Result**

- `Base64Text`: Base64

Id `file.toBase64`

### Convert Base64 to file

Saves Base64 text as a file again.

**Settings**

- **Base64** (multi-line text, required)
- **File** (file to save, required)
- **If target exists** (choice): Skip · Overwrite · Throw error; default Skip

Id `file.fromBase64`

### Convert file to binary data

Reads the raw contents of a file into a variable.

**Settings**

- **File** (file, required)

**Result**

- `BinaryData`: Binary data

Id `file.toBinary`

### Convert binary data to file

Writes raw data from a variable to a file.

**Settings**

- **Binary data** (text, required)
- **File** (file to save, required)
- **If target exists** (choice): Skip · Overwrite · Throw error; default Skip

Id `file.fromBinary`

## Folders

### If folder exists

Runs the steps inside when a folder exists or does not exist.

**Settings**

- **Folder** (folder, required)
- **Check** (choice): Exists · Does not exist; default Exists

Id `folder.if`

### Get files in folder

Returns the files of a folder as a list, filtered and sorted. "For each" fits well afterwards.

**Settings**

- **Folder** (folder, required)
- **Filter (several with ;)** (text): default `*`
- **Include subfolders** (on or off): default off
- **Sort by** (choice): Name · Last modified · Created · Size; default Name
- **Descending** (on or off): default off

**Result**

- `Files`: Files

Id `folder.files`

### Get subfolders in folder

Returns the subfolders of a folder as a list.

**Settings**

- **Folder** (folder, required)
- **Filter (several with ;)** (text): default `*`
- **Include subfolders** (on or off): default off
- **Sort by** (choice): Name · Last modified · Created · Size; default Name
- **Descending** (on or off): default off

**Result**

- `Folders`: Folders

Id `folder.folders`

### Create folder

Creates a new folder, also several levels such as 2027\January. The parent folder is created if missing.

**Settings**

- **Parent folder** (folder, required)
- **Name** (text, required)

**Result**

- `NewFolder`: Folder

Id `folder.create`

### Delete folder

Deletes a folder with its contents, normally to the recycle bin. "Permanently" cannot be undone.

> [!WARNING]
> This action deletes for good or ends something. The assistant and agents point that out first.

**Settings**

- **Folder** (folder, required)
- **Delete** (choice): To recycle bin · Permanently; default To recycle bin
- **Also delete write-protected files** (on or off): default off; only with Delete = Permanently

Id `folder.delete`

### Empty folder

Permanently deletes everything inside a folder but keeps the folder itself.

> [!WARNING]
> This action deletes for good or ends something. The assistant and agents point that out first.

**Settings**

- **Folder** (folder, required)
- **Also delete write-protected files** (on or off): default off

Id `folder.empty`

### Copy folder

Copies a folder and its contents to another place.

**Settings**

- **Folder** (folder, required)
- **Target folder** (folder, required)
- **If target exists** (choice): Skip · Overwrite · Throw error; default Skip

**Result**

- `CopiedFolder`: Folder

Id `folder.copy`

### Move folder

Moves a folder and its contents to another place.

**Settings**

- **Folder** (folder, required)
- **Target folder** (folder, required)
- **If target exists** (choice): Skip · Overwrite · Throw error; default Skip

**Result**

- `MovedFolder`: Folder

Id `folder.move`

### Rename folder

Gives a folder a new name.

**Settings**

- **Folder** (folder, required)
- **New name** (text, required)

**Result**

- `RenamedFolder`: Folder

Id `folder.rename`

### Get special folder

Returns the path of a well-known folder such as Desktop, Documents or Downloads.

**Settings**

- **Folder** (choice): Desktop · Documents · Downloads · Pictures · Music · Videos · User profile · AppData (Roaming) · AppData (Local) · Program files · Startup · Temporary · This flow's folder; default Desktop

**Result**

- `SpecialFolderPath`: Path

Id `folder.special`

## Compression

### ZIP files

Packs files or folders into a ZIP archive.

**Settings**

- **Files or folders (one per line)** (file, required)
- **ZIP file** (file to save, required)
- **Compression** (choice): Normal · Smallest · Fastest · None; default Normal

**Result**

- `ZipFile`: ZIP file

Id `zip.create`

### Unzip files

Extracts a ZIP archive to a folder. Existing files stay unless you turn on overwriting. Archives with a password are not supported.

**Settings**

- **ZIP file** (file, required)
- **Target folder** (folder, required)
- **Overwrite existing** (on or off): default off

Id `zip.extract`

## Text

### Append line to text

Adds a new line to a text.

**Settings**

- **Text** (multi-line text)
- **New line** (text)

**Result**

- `Result`: Text

Id `text.append`

### Get subtext

Takes a number of characters starting at a position.

**Settings**

- **Text** (multi-line text, required)
- **Start index (from 0)** (number): default `0`
- **Length (empty = to end)** (number)

**Result**

- `Subtext`: Subtext

Id `text.sub`

### Crop text

Extracts the text between, before or after certain words, such as the amount after "Total:".

**Settings**

- **Text** (multi-line text, required)
- **Mode** (choice): Between two flags · Before the flag · After the flag; default Between two flags
- **Start flag** (text, required), only with Mode = Between two flags or After the flag
- **End flag** (text, required), only with Mode = Between two flags or Before the flag

**Result**

- `CroppedText`: Text
- `IsFlagFound`: Found

Id `text.crop`

### Pad text

Pads a text on the left or right to a fixed length, such as 7 to 0007.

**Settings**

- **Text** (multi-line text, required)
- **Side** (choice): Left · Right; default Left
- **Character** (text): default `0`
- **Total length** (number): default `10`

**Result**

- `PaddedText`: Text

Id `text.pad`

### Trim text

Removes spaces and line breaks at the ends of a text.

**Settings**

- **Text** (multi-line text, required)
- **Where** (choice): Both ends · Start · End; default Both ends

**Result**

- `TrimmedText`: Text

Id `text.trim`

### Reverse text

Reverses the order of the characters.

**Settings**

- **Text** (multi-line text, required)

**Result**

- `ReversedText`: Text

Id `text.reverse`

### Change text case

Converts to upper or lower case or capital first letters.

**Settings**

- **Text** (multi-line text, required)
- **To** (choice): UPPER CASE · lower case · Title Case · Sentence case; default UPPER CASE

**Result**

- `TextWithNewCase`: Text

Id `text.case`

### Convert text to number

Turns text such as 1,234.56 into a number you can calculate with.

**Settings**

- **Text** (multi-line text, required)
- **Notation** (choice): German (1.234,56) · English (1,234.56) · Neutral (1234.56); default German (1.234,56)

**Result**

- `TextAsNumber`: Number

Id `text.toNumber`

### Convert number to text

Writes a number with fixed decimals and separators.

**Settings**

- **Number** (number, required)
- **Decimal places** (number): default `2`
- **Thousands separator** (on or off): default on; only with Notation = German (1.234,56) or English (1,234.56)
- **Notation** (choice): German (1.234,56) · English (1,234.56) · Neutral (1234.56); default German (1.234,56)

**Result**

- `FormattedNumber`: Text

Id `text.fromNumber`

### Convert text to datetime

Turns text into a date you can calculate with.

**Settings**

- **Text** (multi-line text, required)
- **Format (empty = automatic)** (text)

**Result**

- `TextAsDateTime`: Datetime

Id `text.toDate`

### Convert datetime to text

Writes a date in a certain format, such as yyyy-MM-dd for file names.

**Settings**

- **Datetime** (text, required)
- **Format** (text): default `dd.MM.yyyy HH:mm`

**Result**

- `FormattedDateTime`: Text

Id `text.fromDate`

### Create random text

Creates a random string from the chosen kinds of characters.

**Settings**

- **Length** (number): default `12`
- **Uppercase** (on or off): default on
- **Lowercase** (on or off): default on
- **Digits** (on or off): default on
- **Symbols** (on or off): default off

**Result**

- `RandomText`: Text

Id `text.random`

### Join text

Joins the items of a list into one text with a separator.

**Settings**

- **List** (text, required)
- **Separator** (choice): New line · Space · Tab · Comma · Semicolon · None · Custom; default New line
- **Custom separator** (text, required), only with Separator = Custom

**Result**

- `JoinedText`: Text

Id `text.join`

### Split text

Splits a text at a separator into a list, for example into lines.

**Settings**

- **Text** (multi-line text, required)
- **Separator** (choice): New line · Space · Tab · Comma · Semicolon · None · Custom; default New line
- **Custom separator** (text, required), only with Separator = Custom
- **Separator is a regex** (on or off): default off; only with Separator = Custom
- **Skip empty parts** (on or off): default off

**Result**

- `TextList`: List

Id `text.split`

### Parse text

Looks for a text or pattern and returns position and matches.

**Settings**

- **Text** (multi-line text, required)
- **Text to find** (text, required)
- **Regular expression** (on or off): default off
- **Ignore case** (on or off): default off

**Result**

- `Position`: First position (-1 = none)
- `Match`: First match
- `Matches`: All matches

Id `text.parse`

### Replace text

Replaces all occurrences of a text or pattern.

**Settings**

- **Text** (multi-line text, required)
- **Text to find** (text, required)
- **Replace with** (text)
- **Regular expression** (on or off): default off
- **Ignore case** (on or off): default off

**Result**

- `Replaced`: Text

Id `text.replace`

### Escape text for regular expression

Prepares a text so it is taken literally in a regular expression.

**Settings**

- **Text** (multi-line text, required)

**Result**

- `EscapedText`: Text

Id `text.escapeRegex`

### Recognize entities in text

Finds email addresses, web addresses, phone numbers, dates, numbers or IBANs in a text.

**Settings**

- **Text** (multi-line text, required)
- **Entity** (choice): Email addresses · URLs · Phone numbers · Dates · Numbers · IBAN; default Email addresses

**Result**

- `Entities`: Matches

Id `text.entities`

### Encode or decode HTML/URL

Converts special characters for HTML or web addresses and back.

**Settings**

- **Text** (multi-line text, required)
- **Conversion** (choice): Encode HTML · Decode HTML · Encode URL · Decode URL; default Encode HTML

**Result**

- `Result`: Text

Id `text.html`

## Date & time

### Get current date and time

Returns today's date, optionally with the time and in another time zone.

**Settings**

- **Retrieve** (choice): Date and time · Date only; default Date and time
- **Time zone (empty = local)** (text)

**Result**

- `CurrentDateTime`: Datetime

Id `date.now`

### Add to datetime

Adds days, hours, months or other units to a date.

**Settings**

- **Datetime** (text, required)
- **Amount (negative = back)** (number): default `1`
- **Unit** (choice): Days · Seconds · Minutes · Hours · Months · Years; default Days

**Result**

- `ResultedDate`: Datetime

Id `date.add`

### Subtract dates

Calculates how many days, hours, minutes or seconds lie between two dates.

**Settings**

- **From date** (text, required)
- **Subtract date** (text, required)
- **Unit** (choice): Days · Seconds · Minutes · Hours; default Days

**Result**

- `TimeDifference`: Difference

Id `date.subtract`

## Cryptography

### Encrypt text (AES)

Encrypts a text with a password.

**Settings**

- **Text** (multi-line text, required)
- **Password** (text, required)

**Result**

- `EncryptedText`: Encrypted (Base64)

Id `crypto.encrypt`

### Decrypt text (AES)

Makes a text encrypted by AblaufPilot readable again.

**Settings**

- **Encrypted text (Base64)** (multi-line text, required)
- **Password** (text, required)

**Result**

- `DecryptedText`: Text

Id `crypto.decrypt`

### Encrypt file (AES)

Creates a password-encrypted copy of a file.

**Settings**

- **File** (file, required)
- **Target file** (file to save, required)
- **Password** (text, required)

Id `crypto.encryptFile`

### Decrypt file (AES)

Decrypts a file encrypted by AblaufPilot.

**Settings**

- **File** (file, required)
- **Target file** (file to save, required)
- **Password** (text, required)

Id `crypto.decryptFile`

### Hash text

Calculates a checksum that reveals changes to a text.

**Settings**

- **Text** (multi-line text)
- **Algorithm** (choice): SHA256 · SHA384 · SHA512 · SHA1 (insecure) · MD5 (insecure); default SHA256

**Result**

- `HashedText`: Hash

Id `crypto.hash`

### Hash from file

Calculates the checksum of a file, for example to compare after a download.

**Settings**

- **File** (file, required)
- **Algorithm** (choice): SHA256 · SHA384 · SHA512 · SHA1 (insecure) · MD5 (insecure); default SHA256

**Result**

- `HashedText`: Hash

Id `crypto.hashFile`

### Hash text with key

Calculates a signature from text and a secret key, as some web services require.

**Settings**

- **Text** (multi-line text)
- **Key** (text, required)
- **Algorithm** (choice): SHA256 · SHA384 · SHA512 · SHA1 (insecure) · MD5 (insecure); default SHA256

**Result**

- `HashedText`: Hash

Id `crypto.hmac`

### Hash from file with key

Calculates a signature from a file and a secret key.

**Settings**

- **File** (file, required)
- **Key** (text, required)
- **Algorithm** (choice): SHA256 · SHA384 · SHA512 · SHA1 (insecure) · MD5 (insecure); default SHA256

**Result**

- `HashedText`: Hash

Id `crypto.hmacFile`

## XML

### Read XML from file

Reads an XML file as a document for further XML steps.

**Settings**

- **File** (file, required)

**Result**

- `XmlDocument`: Document

Id `xml.read`

### Write XML to file

Saves an XML document as a file.

**Settings**

- **XML document** (text, required)
- **File** (file to save, required)

Id `xml.write`

### Execute XPath expression

Returns everything that matches an XPath expression.

**Settings**

- **XML document** (text, required)
- **XPath** (text, required)

**Result**

- `XPathResults`: Results

Id `xml.xpath`

### Get XML element value

Reads the content of an XML element.

**Settings**

- **XML document** (text, required)
- **XPath** (text, required)

**Result**

- `XmlElementValue`: Value

Id `xml.getValue`

### Get XML element attribute

Reads an attribute of an XML element.

**Settings**

- **XML document** (text, required)
- **XPath** (text, required)
- **Attribute** (text, required)

**Result**

- `XmlAttributeValue`: Value

Id `xml.getAttribute`

### Set XML element value

Changes the content of an XML element.

**Settings**

- **XML document** (text, required)
- **XPath** (text, required)
- **Value** (text)

**Result**

- `XmlDocument`: Document

Id `xml.setValue`

### Set XML element attribute

Sets or adds an attribute of an XML element.

**Settings**

- **XML document** (text, required)
- **XPath** (text, required)
- **Attribute** (text, required)
- **Value** (text)

**Result**

- `XmlDocument`: Document

Id `xml.setAttribute`

### Remove XML element attribute

Removes an attribute of an XML element.

**Settings**

- **XML document** (text, required)
- **XPath** (text, required)
- **Attribute** (text, required)

**Result**

- `XmlDocument`: Document

Id `xml.removeAttribute`

### Insert XML element

Inserts a new element into the element that was found.

**Settings**

- **XML document** (text, required)
- **XPath** (text, required)
- **New element (XML)** (multi-line text, required)

**Result**

- `XmlDocument`: Document

Id `xml.insert`

### Remove XML element

Removes an element and its contents from the document.

**Settings**

- **XML document** (text, required)
- **XPath** (text, required)

**Result**

- `XmlDocument`: Document

Id `xml.remove`

## PDF

### Extract text from PDF

Reads the text of a PDF file. Scanned pages without a text layer need "Extract text with OCR".

**Settings**

- **PDF file** (file, required)
- **Pages, e.g. 1-3, 5 (empty = all)** (text)
- **Password (optional)** (text)

**Result**

- `ExtractedPDFText`: Text

Id `pdf.text`

### Extract tables from PDF

Detects tables in a PDF file and returns them as data tables.

**Settings**

- **PDF file** (file, required)
- **Pages, e.g. 1-3, 5 (empty = all)** (text)
- **Password (optional)** (text)
- **First line contains column names** (on or off): default on

**Result**

- `ExtractedPDFTables`: Tables

Id `pdf.tables`

### Extract images from PDF

Saves the pictures of a PDF file to a folder.

**Settings**

- **PDF file** (file, required)
- **Pages, e.g. 1-3, 5 (empty = all)** (text)
- **Password (optional)** (text)
- **Target folder** (folder, required)
- **Name prefix** (text): default `Bild`

**Result**

- `Images`: Image files

Id `pdf.images`

### Extract PDF file pages to new PDF file

Copies selected pages to a new PDF file.

**Settings**

- **PDF file** (file, required)
- **Pages, e.g. 1-3, 5 (empty = all)** (text)
- **Password (optional)** (text)
- **New PDF file** (file to save, required)

Id `pdf.extract`

### Merge PDF files

Combines several PDF files into one, in the given order.

**Settings**

- **PDF files (list or one per line)** (multi-line text, required)
- **New PDF file** (file to save, required)
- **Password for protected PDFs (optional)** (text)

Id `pdf.merge`

## OCR

### Extract text with OCR

Recognizes text in a picture or on the screen with Windows text recognition.

**Settings**

- **Source** (choice): Entire screen · Foreground window · Screen area · Image file; default Entire screen
- **Area: X, Y, width, height** (text, required), only with Source = Screen area
- **Language, e.g. de-DE (empty = Windows)** (text)
- **Image file** (image, required), only with Source = Image file

**Result**

- `OcrText`: Text

Id `ocr.text`

### If text on screen (OCR)

Runs the steps inside when a text is or is not readable on the screen.

**Settings**

- **Text** (text, required)
- **Check if it** (choice): Exists · Does not exist; default Exists
- **Source** (choice): Entire screen · Foreground window · Screen area; default Entire screen
- **Area: X, Y, width, height** (text, required), only with Source = Screen area
- **Language, e.g. de-DE (empty = Windows)** (text)

Id `ocr.if`

### Wait for text on screen (OCR)

Waits until a text appears on the screen or disappears.

**Settings**

- **Text** (text, required)
- **Until it** (choice): Exists · Does not exist; default Exists
- **Source** (choice): Entire screen · Foreground window · Screen area; default Entire screen
- **Area: X, Y, width, height** (text, required), only with Source = Screen area
- **Language, e.g. de-DE (empty = Windows)** (text)
- **Timeout (s, 0 = none)** (number): default `30`

Id `ocr.wait`

## Message boxes

### Display message

Shows a message window and returns which button was pressed. With "Yes, No" and "Abort, Retry, Ignore" the result stays empty when the window is closed without a choice, for example with Esc.

**Settings**

- **Title** (text)
- **Keep always on top** (on or off): default on
- **Message** (multi-line text, required)
- **Icon** (choice): None · Information · Question · Warning · Error; default None
- **Buttons** (choice): OK · OK, Cancel · Yes, No · Yes, No, Cancel · Retry, Cancel · Abort, Retry, Ignore; default OK
- **Close automatically after (s, 0 = never)** (number): default `0`

**Result**

- `ButtonPressed`: Button pressed

Id `dialog.message`

### Display input dialog

Asks for a text, a number or a password.

**Settings**

- **Title** (text)
- **Keep always on top** (on or off): default on
- **Message** (text, required)
- **Default value** (text)
- **Input type** (choice): Single line · Multiline · Password · Number; default Single line

**Result**

- `UserInput`: User input
- `ButtonPressed`: Button pressed

Id `dialog.input`

### Display select date dialog

Lets the user pick a date from a calendar.

**Settings**

- **Title** (text)
- **Keep always on top** (on or off): default on
- **Message** (text, required)
- **Default (empty = today)** (text)

**Result**

- `SelectedDate`: Date
- `ButtonPressed`: Button pressed

Id `dialog.date`

### Display select from list dialog

Lets the user pick one or more entries from a list.

**Settings**

- **Title** (text)
- **Keep always on top** (on or off): default on
- **Message** (text, required)
- **Items (list or one per line)** (multi-line text, required)
- **Allow multiple selection** (on or off): default off

**Result**

- `SelectedItem`: Selected item(s)
- `SelectedIndex`: Index(es)
- `ButtonPressed`: Button pressed

Id `dialog.list`

### Display select file dialog

Lets the user choose a file to open or save.

**Settings**

- **Title** (text)
- **Dialog** (choice): Open · Save; default Open
- **Initial folder** (folder)
- **Filter, e.g. *.xlsx;*.csv** (text)
- **Multiple files** (on or off): default off; only with Dialog = Open

**Result**

- `SelectedFile`: File(s)
- `ButtonPressed`: Button pressed

Id `dialog.file`

### Display select folder dialog

Lets the user choose a folder.

**Settings**

- **Title** (text)
- **Initial folder** (folder)

**Result**

- `SelectedFolder`: Folder
- `ButtonPressed`: Button pressed

Id `dialog.folder`

### Display custom form

Shows your own form with several fields and returns all entries at once.

**Settings**

- **Title** (text)
- **Keep always on top** (on or off): default on
- **Heading** (text)
- **Fields per line: name | type | label | default or a;b;c** (multi-line text): default `Kunde | text | Kundenname Menge | number | Menge | 1 Versand | list | Versandart | Post;Kurier Eilig | check | Eilauftrag`

**Result**

- `CustomFormData`: Form data
- `ButtonPressed`: Button pressed

Id `dialog.form`

## Clipboard

### Get clipboard text

Reads the text currently on the clipboard.

**Result**

- `ClipboardText`: Text

Id `clipboard.get`

### Set clipboard text

Puts text on the clipboard, ready to paste with Ctrl+V.

**Settings**

- **Text** (multi-line text, required)

Id `clipboard.set`

### Clear clipboard contents

Empties the clipboard, for example after confidential content.

Id `clipboard.clear`

## HTTP

### Invoke web service

Calls a web API and returns the response and status code.

**Settings**

- **Method** (choice): GET · POST · PUT · PATCH · DELETE · HEAD · OPTIONS; default GET
- **URL** (text, required)
- **Request body** (multi-line text), except with Method = GET or HEAD or OPTIONS
- **Content type** (text): default `application/json`; except with Method = GET or HEAD or OPTIONS
- **Headers (Name: Value per line)** (multi-line text)
- **User name (optional)** (text)
- **Password (optional)** (text)
- **Timeout (s)** (number): default `30`
- **Follow redirection** (on or off): default on
- **Fail on status code 400 or above** (on or off): default off
- **Save response to file (optional)** (file to save)

**Result**

- `WebServiceResponse`: Response
- `StatusCode`: Status code
- `WebServiceResponseHeaders`: Response headers

Id `http.request`

### Download from web

Downloads a file or page straight from an address, without a browser.

**Settings**

- **URL** (text, required)
- **Save** (choice): To file or folder · As text in variable; default To file or folder
- **File or folder** (file to save, required), only with Save = To file or folder
- **Headers (Name: Value per line)** (multi-line text)
- **User name (optional)** (text)
- **Password (optional)** (text)
- **Timeout (s)** (number): default `30`

**Result**

- `Downloaded`: File or text

Id `http.download`

### Invoke SOAP web service

Calls a SOAP web service with XML.

**Settings**

- **URL** (text, required)
- **SOAPAction** (text)
- **XML of the call (envelope is added)** (Code, required)
- **Version** (choice): 1.1 · 1.2; default 1.1
- **Headers (Name: Value per line)** (multi-line text)
- **User name (optional)** (text)
- **Password (optional)** (text)
- **Timeout (s)** (number): default `30`

**Result**

- `SoapResponse`: Response (XML)

Id `http.soap`

## Scripting

### Run PowerShell script

Runs a PowerShell script and returns output, errors and exit code.

**Settings**

- **Script (%Variable% is replaced, %% gives %)** (Code): default `Get-Date`
- **Working folder (empty = flow folder)** (folder)
- **Timeout (s, 0 = none)** (number): default `0`
- **Fail on error exit code** (on or off): default on

**Result**

- `ScriptOutput`: Output
- `ScriptError`: Error output
- `ExitCode`: Exit code

Id `script.powershell`

### Run DOS command

Runs command prompt commands or a batch sequence.

**Settings**

- **Script (%Variable% is replaced, %% gives %)** (Code): default `dir`
- **Working folder (empty = flow folder)** (folder)
- **Timeout (s, 0 = none)** (number): default `0`
- **Fail on error exit code** (on or off): default on

**Result**

- `ScriptOutput`: Output
- `ScriptError`: Error output
- `ExitCode`: Exit code

Id `script.cmd`

### Run VBScript

Runs a VBScript with Windows Script Host.

**Settings**

- **Script (%Variable% is replaced, %% gives %)** (Code): default `WScript.Echo "Hallo"`
- **Working folder (empty = flow folder)** (folder)
- **Timeout (s, 0 = none)** (number): default `0`
- **Fail on error exit code** (on or off): default on

**Result**

- `ScriptOutput`: Output
- `ScriptError`: Error output
- `ExitCode`: Exit code

Id `script.vbs`

### Run JavaScript

Runs a JScript with Windows Script Host, not in the browser.

**Settings**

- **Script (%Variable% is replaced, %% gives %)** (Code): default `WScript.Echo("Hallo");`
- **Working folder (empty = flow folder)** (folder)
- **Timeout (s, 0 = none)** (number): default `0`
- **Fail on error exit code** (on or off): default on

**Result**

- `ScriptOutput`: Output
- `ScriptError`: Error output
- `ExitCode`: Exit code

Id `script.js`

### Run Python script

Runs a Python script. Python must be installed.

**Settings**

- **Script (%Variable% is replaced, %% gives %)** (Code): default `print("Hallo")`
- **Working folder (empty = flow folder)** (folder)
- **Timeout (s, 0 = none)** (number): default `0`
- **Fail on error exit code** (on or off): default on
- **Python program (empty = automatic)** (file)

**Result**

- `ScriptOutput`: Output
- `ScriptError`: Error output
- `ExitCode`: Exit code

Id `script.python`

## CMD session

### Open CMD session

Opens a command prompt that stays open across several steps. You can type in the window yourself, for example in the chat of "ollama run". After the flow it stays open with everything that runs in it. "Close CMD session" closes it. The window shows everything, including passwords in commands. When hidden, the session ends with the flow, and output is read character by character.

**Settings**

- **Working folder (empty = flow folder)** (folder)
- **Window** (choice): In the foreground · Minimized · Hidden; default In the foreground

**Result**

- `CmdSession`: Session

Id `cmd.open`

### Write to CMD session

Sends a command to the open session. A line can have at most 8190 characters. Blocks in brackets only run once the last bracket is closed.

**Settings**

- **Session** (text): default `%CmdSession%`
- **Command** (text, required)
- **Send Enter after command** (on or off): default on

Id `cmd.write`

### Read from CMD session

Reads what the session has printed since the last read. With a window that is the text shown there, including the commands typed, at most 9999 lines. If a program writes without end, reading stops after the set time with what has arrived so far.

**Settings**

- **Session** (text): default `%CmdSession%`
- **Wait until silent for (s)** (number): default `0.5`
- **Timeout (s, 0 = none)** (number): default `300`

**Result**

- `CmdOutput`: Output

Id `cmd.read`

### Wait for text on CMD session

Waits until the session prints a certain text. Only output since the last write counts.

**Settings**

- **Session** (text): default `%CmdSession%`
- **Text** (text, required)
- **Timeout (s, 0 = none)** (number): default `30`

Id `cmd.wait`

### Close CMD session

Ends the session and closes its window.

**Settings**

- **Session** (text): default `%CmdSession%`

Id `cmd.close`

## System

### Run application

Starts a program or opens a document or address with its default program.

**Settings**

- **Application, document or address** (file, required)
- **Arguments** (text)
- **Working folder** (folder)
- **Window** (choice): Normal · Maximized · Minimized · Hidden; default Normal
- **After launch** (choice): Continue immediately · Wait until loaded · Wait until it completes; default Continue immediately
- **Timeout (s, 0 = none)** (number): default `0`; only with After launch = Wait until loaded or Wait until it completes
- **Run as administrator** (on or off): default off

**Result**

- `AppProcessId`: Process ID
- `Window`: Window
- `AppExitCode`: Exit code

Id `system.run`

### Terminate process

Ends a process at once. Unsaved work in it is lost.

> [!WARNING]
> This action deletes for good or ends something. The assistant and agents point that out first.

**Settings**

- **Process name or ID** (text, required)

Id `system.kill`

### If process

Runs the steps inside when a program is or is not running.

**Settings**

- **Process name or ID** (text, required)
- **Check** (choice): Is running · Is not running; default Is running

Id `system.ifProcess`

### Wait for process

Waits until a program is running or has ended.

**Settings**

- **Process name or ID** (text, required)
- **Until it** (choice): Is running · Is not running; default Is running
- **Timeout (s, 0 = none)** (number): default `30`

Id `system.waitProcess`

### Ping

Checks whether another computer on the network answers and measures the time.

**Settings**

- **Host name or IP** (text, required)
- **Timeout (s)** (number): default `5`

**Result**

- `PingResult`: Result
- `RoundTripTime`: Round trip time (ms)

Id `system.ping`

### Get Windows environment variable

Reads a Windows environment variable, such as PATH.

**Settings**

- **Name** (text, required)

**Result**

- `EnvironmentVariableValue`: Value

Id `system.getEnv`

### Set Windows environment variable

Sets an environment variable. "System" requires administrator rights.

**Settings**

- **Name** (text, required)
- **Value** (text, required)
- **Scope** (choice): User · System · This process only; default User

Id `system.setEnv`

### Delete Windows environment variable

Removes an environment variable. "System" requires administrator rights.

> [!WARNING]
> This action deletes for good or ends something. The assistant and agents point that out first.

**Settings**

- **Name** (text, required)
- **Scope** (choice): User · System · This process only; default User

Id `system.deleteEnv`

## Windows services

### If service

Runs the steps inside depending on the state of a Windows service.

**Settings**

- **Service (name or display name)** (text, required)
- **Check if it** (choice): Is running · Is stopped · Is paused · Is installed · Is not installed; default Is running

Id `service.if`

### Wait for service

Waits until a Windows service reaches a certain state.

**Settings**

- **Service (name or display name)** (text, required)
- **Until it** (choice): Is running · Is stopped · Is paused · Is installed · Is not installed; default Is running
- **Timeout (s, 0 = none)** (number): default `30`

Id `service.wait`

### Start service

Starts a Windows service. Administrator rights are usually required.

**Settings**

- **Service (name or display name)** (text, required)

Id `service.start`

### Stop service

Stops a Windows service. Administrator rights are usually required.

**Settings**

- **Service (name or display name)** (text, required)

Id `service.stop`

### Pause service

Pauses a Windows service that supports it. Administrator rights are usually required.

**Settings**

- **Service (name or display name)** (text, required)

Id `service.pause`

### Resume service

Resumes a paused Windows service. Administrator rights are usually required.

**Settings**

- **Service (name or display name)** (text, required)

Id `service.resume`

## Workstation

### Take screenshot

Saves a picture of the screen or active window to a file or the clipboard.

**Settings**

- **Capture** (choice): All screens · Primary screen · Foreground window; default All screens
- **Save to** (choice): File · Clipboard; default File
- **Image file (.png)** (file to save, required), only with Save to = File

Id `workstation.screenshot`

### Print document

Prints a document with the program registered for its file type.

**Settings**

- **Document** (file, required)

Id `workstation.print`

### Get default printer

Returns the name of the default printer.

**Result**

- `PrinterName`: Printer

Id `workstation.getPrinter`

### Set default printer

Makes an existing printer the default printer.

**Settings**

- **Printer** (text, required)

Id `workstation.setPrinter`

### Show desktop

Minimizes all windows or restores them.

**Settings**

- **Action** (choice): Minimize all windows · Restore windows; default Minimize all windows

Id `workstation.desktop`

### Play sound

Plays a Windows sound or a WAV file.

**Settings**

- **Sound** (choice): Information · Warning · Error · WAV file; default Information
- **WAV file** (file, required), only with Sound = WAV file

Id `workstation.sound`

### Get screen resolution

Returns width, height and refresh rate of the screen.

**Result**

- `ScreenWidth`: Width
- `ScreenHeight`: Height
- `ScreenFrequency`: Refresh rate

Id `workstation.getResolution`

### Set screen resolution

Changes the resolution of the primary screen.

**Settings**

- **Width** (number): default `1920`
- **Height** (number): default `1080`

Id `workstation.setResolution`

### Control screen saver

Turns the screen saver on or off or starts it right away.

**Settings**

- **Action** (choice): Enable · Disable · Start; default Enable

Id `workstation.screensaver`

### Empty recycle bin

Permanently deletes the contents of the recycle bin.

> [!WARNING]
> This action deletes for good or ends something. The assistant and agents point that out first.

Id `workstation.recycleBin`

### Lock workstation

Locks Windows. After that, steps can no longer control windows.

> [!WARNING]
> This action deletes for good or ends something. The assistant and agents point that out first.

Id `workstation.lock`

### Log off user

Signs you out of Windows. Unsaved work can be lost.

> [!WARNING]
> This action deletes for good or ends something. The assistant and agents point that out first.

Id `workstation.logoff`

### Shutdown computer

Shuts the computer down after a delay, restarts it or hibernates.

> [!WARNING]
> This action deletes for good or ends something. The assistant and agents point that out first.

**Settings**

- **Action** (choice): Shut down · Restart · Hibernate; default Shut down
- **Delay (s)** (number): default `30`; only with Action = Shut down or Restart
- **Force programs to close** (on or off): default off

Id `workstation.shutdown`
