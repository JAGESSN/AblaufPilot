# Finding and handling errors

Not every flow works the first time. Here you see how to find a mistake quickly and how your flow copes with trouble by itself.

## Trying out a flow

- `F5` runs, pauses and resumes.
- `F10` runs exactly one action and pauses again.
- `F9` or a click on the line number sets a **breakpoint**. The flow pauses before it.
- `Alt+F5` runs from the selected action. Inside a switch, only that case runs.
- `Ctrl+Shift+F12` stops the flow from anywhere, even while it is using the mouse and keyboard.

While the flow is paused, the current values are on the right under **Variables**. This is the fastest way to find a mistake.

![A paused flow with the values of its variables on the right](../../bilder/variablen-en.png)

> [!NOTE]
> "Run from here" skips everything before. Variables from earlier actions are then empty.

If the flow is too fast to follow, set a **Delay between actions** in the **Settings**. It also applies in flows that your flow calls. If you pause there, the calling action is marked. `F10` runs a called flow in one go.

## The log

At the bottom under **Log** you see the start and the end with its duration, plus warnings and errors. How long a single action took is shown at the right of its row. [Log message](aktionen.md#log-message) writes lines of your own.

When something fails, AblaufPilot marks the action and shows the reason. **Explain** asks the [assistant](09-assistant.md) for the cause and a solution.

## Catching errors of one action

Every action has **On error** in its settings:

| Choice | Effect |
| --- | --- |
| Stop flow | The flow ends with an error. This is the default. |
| Continue with next action | The error is in the log, nothing else happens. |
| Go to label | Continue at a [Label](aktionen.md#label). |
| Run subflow | First the subflow, then the next action. |

With **Retries** AblaufPilot tries again a few times first. For networks and web pages this is often the best solution.

On a **case** the setting applies to everything inside it. If the comparison itself cannot be evaluated, the setting of the **switch** counts.

## Catching errors of a whole section

Drag the steps into [On block error](aktionen.md#on-block-error). If something in it fails, AblaufPilot repeats the whole block if you want, and then goes on the way you set it. The message is in `%ErrorMessage%`.

Elsewhere, [Get last error](aktionen.md#get-last-error) returns the message of the last error.

## Stopping on purpose

[Throw custom error](aktionen.md#throw-custom-error) stops with your own message, for example when a file is empty. That error can be caught like any other. [Stop flow](aktionen.md#stop-flow), on the other hand, ends at once, with or without an error.

## The history

On the overview page, **History** lists the last 500 runs with reason, duration and result. A click on a failed run opens the flow at the action that failed.
