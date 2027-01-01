# Triggers

With a trigger, a flow starts by itself. This costs nothing and needs no account.

> [!NOTE]
> Triggers only work while AblaufPilot is running. You may close the window: as long as a trigger is active, AblaufPilot stays in the tray next to the clock. If it should be there right after you sign in, switch on "Start with Windows" in the **Settings**.

## Creating a trigger

1. Click **Triggers** on the left, then **New trigger**.
2. Choose the flow and the kind.
3. Fill in the details and click **Save**.

![A new schedule for Monday to Friday at 8:00](../../bilder/ausloeser-en.png)

The switch in the list turns a trigger off without deleting it.

## Schedule

Click **Triggers** on the left, then **New trigger**, and choose the flow and **Schedule**. The flow then runs the way you set it:

At a time on certain days, at a fixed interval of 1 to 30 minutes, or as a cron expression. The next runs are shown below, so you see at once whether it is right.

A cron expression has five fields: minute, hour, day, month, weekday.

| Expression | Meaning |
| --- | --- |
| `0 8 * * 1-5` | Monday to Friday at 8:00 |
| `*/15 * * * *` | every 15 minutes |
| `30 17 1 * *` | on the first of each month at 17:30 |

> [!NOTE]
> Cron counts the minutes anew in every hour. `*/45` therefore runs on the hour and at a quarter to, not every 45 minutes.

If the PC was asleep, AblaufPilot only catches up on a run that is less than five minutes old. Otherwise the history lists it as missed. If AblaufPilot was closed or the PC was off, the run is neither caught up on nor listed.

## File

The flow starts as soon as a new file that matches the pattern, such as `*.pdf`, is in the folder. Separate several patterns with a semicolon: `*.pdf;*.docx`. AblaufPilot waits until it has been copied completely. Subfolders are not watched, and the lock files of Office (`~$…`) do not count.

The flow finds the path in `%TriggerFile%`. AblaufPilot creates this input itself.

With **Also on changes** the flow also starts when an existing file changes. That includes a program replacing it with a new one of the same name when saving.

> [!WARNING]
> If the flow itself writes to the watched folder, it may trigger itself again and again. Put results into another folder.

## Key

You can start the flow with a keyboard shortcut, whatever program is in front, for example `Ctrl+Alt+R`. It needs Ctrl, Alt or Win and one more key. If another program already uses the shortcut, AblaufPilot tells you. `Ctrl+Shift+F12` is taken, it stops running flows.

## Start

The flow runs as soon as AblaufPilot starts.

## One at a time

Only one flow runs at a time, because two would fight over the mouse and the windows. Others wait for their turn. A schedule or a key waits at most once, new files count one by one.

## Keep the screen unlocked

Flows that use windows, the mouse or the keyboard need a signed-in, unlocked session. Flows that only work with files, Excel or web services also run while the screen is locked, as long as the PC is not asleep.
