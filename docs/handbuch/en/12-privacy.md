# Credentials and privacy

Your flows and data are on your PC. This chapter shows how to store passwords safely and when anything leaves the computer at all.

## Credentials

Passwords don't belong in a flow but in the credentials:

1. Open **Settings**, section **Credentials**, and click **+**.
2. Enter a name, the user name and the password.
3. In the flow, add [Get credential](aktionen.md#get-credential) and choose the name.
4. Use `%UserName%` and `%Password%` in the actions that follow.

![Entering new credentials](../../bilder/zugangsdaten-en.png)

SAP does not need steps 3 and 4: [Sign in to SAP](aktionen.md#sign-in-to-sap) and [Open SAP Fiori and sign in](aktionen.md#open-sap-fiori-and-sign-in) take the credentials directly.

To change an entry, click it in the list; **+** only takes new names. If you only change the user name, leave the password field empty: the old password then stays. Upper and lower case do not matter in the name: "sap" and "SAP" are the same credentials.

Windows encrypts the passwords for your user account. The log and the variables only show `••••••`.

> [!NOTE]
> They cannot be opened on another PC or in another Windows account. Enter them again there.

If a flow itself writes a password to a file or into a visible field, it is readable there. Text made from sensitive values, such as JSON, is sensitive as a whole.

## What leaves your PC

AblaufPilot needs no account and no cloud and collects no usage data. It sends nothing without your consent. Data leaves if you set it up that way:

- **Your flow** opens web pages or calls services.
- **The assistant with a provider** sends the text you see beforehand to that provider, for example Anthropic or OpenAI. OpenRouter passes it on to the operator of the model. The list of models comes from there as well. With Ollama on your PC everything stays here.
- **The assistant with an address of your own** sends to the server you enter.
- **An agent** passes on what it reads, see [Agents](10-agents.md#two-limits).
- **The download of a model** comes from Ollama.
- **Updates** come from GitHub once you switch on the daily search or look yourself. GitHub learns your IP address and the name of the program, but nothing about you or your flows.

The user interface uses the WebView2 runtime by Microsoft, a component of Windows. AblaufPilot turns off SmartScreen and the sending of crash reports in it. Diagnostic data of the runtime follows your Windows setting under **Privacy & security → Diagnostics & feedback**; Windows sends required data regardless. Edge, Chrome and other programs a flow operates follow the rules of their providers.

## Where your data is

**Settings** shows the place under **Your data**. For the portable EXE it is the folder `AblaufPilot-Daten` next to it, otherwise your user profile.

Every flow is a folder of its own there, with readable files. To back one up or pass it on, just copy it. Credentials are not included.

## Flows from others

A flow can do anything you can do on the PC: delete files, start programs, send data. Look at a flow from someone else before you run it, especially scripts, web services and actions that delete.
