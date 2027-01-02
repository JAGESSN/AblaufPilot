# Troubleshooting

Something does not work? Find the heading that fits your problem. Below it is what to check, one thing after the other.

## An element is not found

- **Is the window open?** Put [Wait for window](aktionen.md#wait-for-window) before the action.
- **Has the program changed?** Pick the element again under **Elements**.
- **Does the selector contain something that changes**, such as a date in the window title? [Shorten it](04-ui-elements.md#reading-and-adjusting-selectors).
- **Does the program run as administrator?** Then AblaufPilot cannot reach it. Start the program normally.

## A click misses or does nothing

Use [Press button](aktionen.md#press-button) or "Invoke without mouse". And keep your hands off the mouse during the run.

- **"out of view or covered":** AblaufPilot scrolls the element into view by itself. This message appears when something still lies above it, or when the window is beside the screen.
- **"disabled":** The element is greyed out. Often another window in front of it is still waiting for an answer.
- **"read-only":** A person cannot enter anything in this field either.

## The flow does not stop

`Ctrl+Shift+F12` stops it from anywhere. Usually a [Loop condition](aktionen.md#loop-condition) is missing something that makes the condition false at some point.

If you quit AblaufPilot while a flow is running, it stops the flow first. The run is listed as stopped in the **History**.

## A trigger did not fire

- Was AblaufPilot running at that time? Its icon must be visible in the tray.
- Is the switch in the list on, and is there a red note?
- Was another flow running? Then the next one waits.
- Was the PC asleep? Then the run is listed as missed in the **History**.

## Numbers or dates are wrong

For calculating, `1,234.56` only becomes a number with [Convert text to number](aktionen.md#convert-text-to-number), and "English" has to be set as the notation there. Greater, less, filtering and sorting understand it as it is. AblaufPilot understands dates such as `2026-12-31`. For other notations, enter the format in [Convert text to datetime](aktionen.md#convert-text-to-datetime).

## Excel says the file is locked

It is open in Excel. Close it there or save under another name.

## The browser asks you to sign in

AblaufPilot uses a browser profile of its own. Sign in there once, see [Browser](05-browser.md#its-own-profile).

## SAP reports an error

Whether scripts are switched off, SAP only allows reading or a field is missing: causes and solutions are under [Common problems with SAP](18-sap.md#common-problems-with-sap).

## The assistant does not answer

- Is Ollama running? Its icon is in the tray.
- Is a model chosen in the settings?
- The first request takes longer because the model has to load.
- Is it very slow on your PC? Use the smaller model.

With a provider or an address of your own:

- **The key is rejected:** create a new one at the provider and add it in the settings. Keys can expire.
- **Credit or limit:** free models are often busy. Wait a moment, choose another model or check your credit at the provider.
- **The model does not exist:** choose it from the list. Not every model in it is open to every account.
- **The answer is not readable or cut off:** use a larger model or split the request.
- **Your own address does not answer:** is the program running there, and does the address end in `/v1`?

## The agent does not find AblaufPilot

- Is access switched on in the settings?
- Have you moved the EXE? Then [set the agent up again](10-agents.md#setting-it-up).
- Restart the agent after setting it up.

## AblaufPilot does not start

- **WebView2 is missing:** AblaufPilot says so instead of opening a window. You get the runtime from Microsoft for free, the message names the address. Active triggers keep working from the tray, otherwise AblaufPilot ends.
- **"The path of the data folder is too long":** move the EXE and the data folder to a folder with a shorter path. Up to about 200 characters are fine.
- **"The window cannot be opened":** the message names the reason, such as a full disk.
- **SmartScreen holds the EXE back:** it is not signed. If you are sure where it came from, continue through "More info".
- **Your company blocks it:** only your IT department can allow it.

## An update does not work

- **"GitHub cannot be reached right now":** check the internet connection. Company networks sometimes block GitHub.
- **"AblaufPilot may not write to this folder":** move the EXE and the data folder to a folder of their own, or download the new version yourself.
- **"The new version could not be started":** the current one keeps running. Often a virus scanner has blocked the new file.
- **Is the EXE gone** because the PC or the USB stick failed during the update? Rename `AblaufPilot.vorher.exe` in the same folder to `AblaufPilot.exe`.

## AblaufPilot reports a damaged file

A crash of the PC or another program can damage a file with triggers, settings or credentials. AblaufPilot then starts afresh with it and keeps the old file with the ending `.defekt`. If you have a backup, quit AblaufPilot and put it in its place.

## A flow is gone or broken

Deleted flows are in the Windows recycle bin. After a change by an agent, **Earlier versions** in the menu of the flow helps.
