# Portable EXE and moving

AblaufPilot is a single file. There is nothing to install, and you don't need administrator rights.

## Starting

Put `AblaufPilot.exe` into a folder of your choice and start it. The first start takes a few seconds because the EXE unpacks itself. After that it is fast.

You need 64-bit Windows 10 (version 2004) or later and the WebView2 runtime from Microsoft. Windows 11 comes with it.

> [!NOTE]
> The EXE is not signed. Windows SmartScreen may therefore ask at the first start, and company policies may block it.

## The data folder

Next to the EXE a folder `AblaufPilot-Daten` appears, with flows, settings, credentials and the browser profile. If AblaufPilot may not write there, it uses your user profile and tells you so.

If the PC already has flows from another installation, the empty overview page offers to take them over. The originals stay where they are.

## Moving

This is how you move AblaufPilot with all flows to another folder, a USB stick or another PC:

1. Quit AblaufPilot with **Quit** at its icon in the tray.
2. Copy the EXE and the folder `AblaufPilot-Daten` to the new place.
3. On another PC, enter the credentials again.
4. Renew the setup in your [agents](10-agents.md), because the path has changed.

"Start with Windows" adapts to the new place at the next start. If there are several copies, the switch is on only in the one Windows starts.

## New version

AblaufPilot asks once whether it should look for new versions every day. You can change this at any time in **Settings** under **Updates**. **Look now** there searches right away.

A new version appears on the overview page:

1. **What’s new** opens the page of the version in the browser.
2. **Install** downloads the new EXE, checks it, replaces the old one and restarts AblaufPilot. Name, place and data folder stay. If a flow or a recording is running, click **Restart** afterwards.
3. **Later** hides the notice for this version. You can still install it in the settings.

During the update the folder needs about 250 MB of free space. Connected [agents](10-agents.md) have to be connected again after the restart.

It also works by hand: quit AblaufPilot and replace the EXE.

> [!NOTE]
> The checksum detects damaged downloads. It comes from the same source as the EXE and does not replace a signature.

## Removing

1. Switch off "Start with Windows".
2. Quit AblaufPilot in the tray.
3. Delete the EXE and `AblaufPilot-Daten`. This also deletes all your flows.
4. If you like, delete the unpacked part under `%TEMP%\.net\AblaufPilot` as well, about 310 MB.

## What still needs administrator rights

AblaufPilot runs without them. But Windows only lets administrators do some things:

- [Start service](aktionen.md#start-service), [Stop service](aktionen.md#stop-service), [Pause service](aktionen.md#pause-service) and [Resume service](aktionen.md#resume-service)
- [Block input](aktionen.md#block-input)
- [Set Windows environment variable](aktionen.md#set-windows-environment-variable) and [Delete Windows environment variable](aktionen.md#delete-windows-environment-variable) for "System"
- [Run application](aktionen.md#run-application) with "Run as administrator", where Windows asks you

AblaufPilot cannot operate programs that run as administrator themselves while it was started normally.
