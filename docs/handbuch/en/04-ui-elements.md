# UI elements and recording

To press a button, a flow has to find it again. For that AblaufPilot remembers a **UI element**: a description of the button that does not depend on its position on the screen.

## Recording

The fastest way to a flow that operates a program:

1. In the designer, click **Record** at the top and choose **Windows app**, **Web page**, **SAP GUI** or **SAP Fiori**.
2. Do the steps once. A bar at the bottom of the screen counts along.
3. Click **Done**. The steps are now in the flow, the elements on the right under **Elements**.

![What you can record](../../bilder/aufzeichnen-en.png)

AblaufPilot records clicks, check boxes, choices, input in text fields, Enter, Esc, the arrow keys, `Del`, `Home`, `End`, `Page Up`, `Page Down`, the F keys and key combinations with Ctrl. A text field is read once, when you leave it, also with `Alt+Tab`.

In the browser, choosing a file is recorded too, and a right click when the page shows a menu of its own. When a new tab opens and you go on in it, the flow connects to it as well. When you close it again, so does the flow. The browser only tells the name of the file. Enter the full path in the step afterwards.

- **Pasting:** When you paste into an empty field with `Ctrl+V`, the flow later uses whatever is in the clipboard then. If you had already typed something in the field, the finished text is recorded.
- **Arrow keys:** In programs, every key press in a list, a table or a menu is recorded, several in a row become one step. The flow then counts just as far. If the order of the entries changes, it is better to click the entry. In a text field only the finished text counts.
- **Click without an element:** When a program does not answer in time, the flow gets a comment and a click at that spot on the screen. It is best to replace it with [Click UI element](aktionen.md#click-ui-element), because the window may be somewhere else next time.

> [!NOTE]
> Passwords are never recorded. A note and an empty field take their place. Put [credentials](12-privacy.md#credentials) there.

For a web page you enter the address. Without an address, recording continues in the browser AblaufPilot already has open.

A few things are different for SAP, see [Recording in SAP GUI](18-sap.md#recording-in-sap-gui) and [Recording in Fiori](18-sap.md#recording-in-fiori).

## Picking an element by hand

1. Select an action such as [Click UI element](aktionen.md#click-ui-element) and click the crosshair at the field.
2. Point at the element. A blue frame shows what you will hit.
3. Hold `Ctrl` and click. `Esc` cancels.

Without `Ctrl` you operate the program as usual. That way you can open a menu first and then pick the entry inside it.

## Managing elements

All elements of the flow are on the right under **Elements**. Renaming one updates every place that uses it. Fields from SAP GUI are marked "SAP". **Pick again** replaces the description when the program has changed.

## Reading and adjusting selectors

Behind every element is a selector. For programs it looks like this:

```
Window[process="notepad"] >> Edit[id="15"]
```

Read it from the outside in: in the window of the process "notepad", anywhere, an input field with the id 15.

| Part | Meaning |
| --- | --- |
| `>>` | anywhere inside |
| `>` | directly inside |
| `name` `id` `class` `process` | caption, id, class, program name |
| `index` | which match, starting at 0 |
| `=` | exactly equal |
| `*=` `^=` `$=` | contains, starts with, ends with |
| `~=` | matches a regular expression |

If the selector contains something that changes, such as a file name in the window title, shorten it: `[name="List March - Editor"]` becomes `[name$="- Editor"]`.

Web pages use CSS selectors such as `#search` or `button:text-is("Next")`.

## Clicking without the mouse

[Press button](aktionen.md#press-button), and [Click UI element](aktionen.md#click-ui-element) with "Invoke without mouse", leave the pointer where it is. That is faster and gets in your way less.

## When there is no element

Some programs reveal nothing about their interface, for example remote desktop windows or games. Then you still have:

- **Keys:** [Send keys](aktionen.md#send-keys) with shortcuts such as `{Ctrl+S}`, usually the most reliable way.
- **Text:** [Move mouse to text on screen (OCR)](aktionen.md#move-mouse-to-text-on-screen-ocr) looks for a caption on the screen.
- **Image:** [Move mouse to image](aktionen.md#move-mouse-to-image) looks for a piece of a picture.

## Waiting for the program

Programs need time. Almost every action waits by itself until its element is there; its settings say for how long. There are also [Wait for window content](aktionen.md#wait-for-window-content) and [Wait for window](aktionen.md#wait-for-window).

> [!TIP]
> Prefer one of these two actions to a fixed [Wait](aktionen.md#wait). The flow then goes on as soon as the program is ready.
