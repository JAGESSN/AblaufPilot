# Credentials and privacy

## Credentials

Passwords don't belong in a flow but in the credentials:

1. Open **Settings**, section **Credentials**, and click **+**.
2. Enter a name, the user name and the password.
3. In the flow, add [Get credential](aktionen.md#get-credential) and choose the name.
4. Use `%UserName%` and `%Password%` in the actions that follow.

If you only change the user name later, leave the password field empty: the old password then stays.

Windows encrypts the passwords for your user account. The log and the variables only show `••••••`.

> They cannot be opened on another PC or in another Windows account. Enter them again there.

If a flow itself writes a password to a file or into a visible field, it is readable there. Text made from sensitive values, such as JSON, is sensitive as a whole.

## What leaves your PC

AblaufPilot itself sends nothing to the internet: no account, no cloud, no usage data. Data only leaves if you set it up that way:

- **Your flow** opens web pages or calls services.
- **The assistant with Claude** sends the text you see beforehand to Anthropic. With a model on your PC everything stays here.
- **An agent** passes on what it reads, see [Agents](10-agents.md#two-limits).
- **The download of a model** comes from Ollama.

## Where your data is

**Settings** shows the place under **Your data**. For the portable EXE it is the folder `AblaufPilot-Daten` next to it, otherwise your user profile.

Every flow is a folder of its own there, with readable files. To back one up or pass it on, just copy it. Credentials are not included.

## Flows from others

A flow can do anything you can do on the PC: delete files, start programs, send data. Look at a flow from someone else before you run it, especially scripts, web services and actions that delete.
