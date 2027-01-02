# SAP

AblaufPilot works with SAP in two ways. The action list shows them under **SAP** as two tabs:

| Tab | What for |
| --- | --- |
| **SAP GUI** | the Windows program that starts from SAP Logon |
| **Fiori** | SAP in the browser: launchpad and apps |

![SAP in the action list with its two tabs](../../bilder/sap-en.png)

> [!WARNING]
> **How this was tested:** The SAP features were built from SAP's public documentation and tested only against a rebuilt SAP, not on a real system. Fiori was checked with a rebuilt launchpad and with public samples of the OpenUI5 interface technology. Try new flows in a test system first.

## SAP GUI

AblaufPilot uses the scripting interface of SAP GUI. It talks to SAP directly, without the mouse or screen positions. The SAP window need not be in front.

### What has to be switched on

SAP only allows scripts when they are permitted in two places:

| Where | What | Who |
| --- | --- | --- |
| on the server | the parameter `sapgui/user_scripting` is `TRUE` | the SAP administrators |
| on your PC | it is enabled in the options of SAP GUI under **Accessibility & Scripting > Scripting** | you or your IT |

If one is missing, the action says so. AblaufPilot never changes these settings itself. Whether scripts are allowed is up to your company.

More server parameters limit scripts:

- `sapgui/user_scripting_set_readonly`: scripts may only read. Filling and pressing then report an error.
- `sapgui/user_scripting_disable_recording`: recording is blocked, playing back still works.
- `sapgui/user_scripting_per_user`: only users with the right authorization may use scripts.

If SAP GUI asks each time whether a script may connect, the flow waits for your answer. That question belongs to the scripting options of SAP GUI.

### Signing in

1. Create a [credential](12-privacy.md#credentials) for SAP under **Settings**.
2. Add [Sign in to SAP](aktionen.md#sign-in-to-sap). The entry is the name shown in SAP Logon.
3. Choose the credential. With single sign-on, leave it empty.

If SAP is already open and you are signed in, use [Connect to running SAP](aktionen.md#connect-to-running-sap). If several systems are open, name the system, for example `PRD`. The exact system name goes first, then the entry in SAP Logon or a part of it. If several match, the step stops and lists them.

Both actions return the variable `SAP`. All other actions use it by themselves. The session stays open after the flow; [Close SAP session](aktionen.md#close-sap-session) ends it.

`%SAP.Transaction%`, `%SAP.System%`, `%SAP.Client%` and `%SAP.Title%` tell you where the flow is.

### Starting a transaction

As in SAP itself, [Start SAP transaction](aktionen.md#start-sap-transaction) ends the current transaction. Anything not saved there is lost. This is the same for `VA03` and `/nVA03`.

With `/oVA03`, SAP opens the transaction in a new session and leaves the previous one as it is. The next steps go on in the previous session. For the new one, use [Connect to running SAP](aktionen.md#connect-to-running-sap) afterwards and enter the transaction.

The other commands of the command field work here too: `/n` ends the transaction, `/i` closes the session, `/nex` and `/nend` sign out. `/nex` does not ask, and unsaved work is lost.

### Recording in SAP GUI

1. Open SAP and sign in.
2. Click **Record** in the designer and choose **SAP GUI**.
3. Show the task once and click **Done** at the bottom.

SAP's own recorder does the recording. Passwords never get into the flow.

### Choosing fields

Click the crosshair in an SAP action. Point at the field in SAP, hold `Ctrl` and click. Without `Ctrl` you keep using SAP as usual. `Esc` cancels.

An SAP field has a fixed ID such as `wnd[0]/usr/ctxtVBAK-VBELN`. You can also enter it directly. A `*` in it stands for any part between two slashes.

In drop-down lists, a part of the text is enough if it matches one item only. If it matches several, the step stops and lists them.

### Using SAP scripts

If you already have scripts from SAP's recorder, click **Record > Insert SAP script (.vbs)**. AblaufPilot reads the file and turns it into steps. The script is not run. Lines that match no step are in the flow as comments. If they have to do with a password, they show `***` instead of the values.

AblaufPilot does not take over conditions, loops and procedures (`If`, `For`, `Do`, `Select Case`, `Sub`). The steps in them are disabled in the flow so that nothing runs by accident. Rebuild the condition with [If SAP](aktionen.md#if-sap) or a loop, then enable the steps.

After `On Error Resume Next`, a script goes on despite errors, for example when a window only appears sometimes. So the steps after it have **On error** set to **Continue with next action**, until the script says `On Error GoTo 0`. A comment points this out.

This also helps when recording does not work on your system: record in SAP and insert the file.

### Tables from SAP

[Read SAP table](aktionen.md#read-sap-table) reads ALV lists, tables on screens and trees. The result is an ordinary data table that you can [write to Excel](06-excel-pdf.md), for example.

[Use cell in SAP table](aktionen.md#use-cell-in-sap-table) finds a row by its number or by content, such as the row with 100-200 under "Material".

### Messages from SAP

When SAP reports an error in the status bar, the step stops with exactly that text. If the flow should go on, turn off **Stop when SAP reports an error** in the action.

[Read SAP message](aktionen.md#read-sap-message) returns the text, such as a new document number, and the type: `S` success, `W` warning, `E` error, `A` abort, `I` information.

## SAP Fiori

Fiori runs in the browser, so all [browser actions](05-browser.md) work there too. The actions under **Fiori** do more for you:

- They find fields and buttons by their **label**, for example `Supplier` or `Save`.
- After each step they wait until SAP has finished loading.
- They read tables completely, even if rows only arrive while scrolling.

### A first Fiori flow

1. [Open SAP Fiori and sign in](aktionen.md#open-sap-fiori-and-sign-in) with the address of the launchpad and your credential.
2. [Open Fiori app](aktionen.md#open-fiori-app) with the title of the tile.
3. [Fill Fiori field](aktionen.md#fill-fiori-field) with the label of the field.
4. [Click in Fiori](aktionen.md#click-in-fiori) with the text on the button.
5. [Read Fiori table](aktionen.md#read-fiori-table).

If signing in needs a second factor, it cannot happen on its own. Sign in yourself in the open browser. AblaufPilot uses its own browser profile, which can remember the sign-in for as long as SAP accepts it.

### Recording in Fiori

Click **Record > SAP Fiori** and enter the address. Without an address, recording continues in the browser AblaufPilot already has open. The sign-in itself is not recorded.

### When a label appears more than once

AblaufPilot then cannot tell which field is meant and says so. Click the crosshair at the field and choose the right one with `Ctrl` and a click.

## Common problems with SAP

| Message or behavior | Cause and solution |
| --- | --- |
| SAP is not running | start SAP Logon, or put [Sign in to SAP](aktionen.md#sign-in-to-sap) first |
| scripts are switched off | see [What has to be switched on](#what-has-to-be-switched-on) |
| SAP only allows reading | the server does not let scripts fill or press; only the SAP administrators can change that |
| SAP does not answer | a question may be open in SAP, or the report takes longer: increase **Wait at most** |
| an SAP field is not found | the screen differs from the recording, for example because of an extra dialog: handle it with [If SAP](aktionen.md#if-sap) or choose the field again |
| the tile is not visible | it is on another page of the launchpad: click there, or give the target instead of the title, such as `PurchaseOrder-manage`. With `#` in front, the name is always a target, never a tile |

## Working safely with SAP

- Try flows that post or change something in the test system first.
- Give the flow only the rights it needs, ideally through its own SAP user if your company provides for that.
- Check the message after saving before the flow goes on.
- Write the names of buttons and tiles in Fiori in full. A shortened name works too but costs some seconds, because an exact match is waited for first.
- What the flow reads stays on your PC. Exceptions come only from your own steps, an [assistant at a provider](09-assistant.md) or an [agent](10-agents.md).

## Not possible yet

- access to SAP data without the interface, such as RFC or BAPI
- SAP GUI for Java, and SAP Business Client as a program of its own
- SAP in remote windows such as Citrix, unless AblaufPilot runs there
- charts and embedded Office documents in SAP GUI
