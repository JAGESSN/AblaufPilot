# Designer

This is where you build flows. There is nothing to save: every change is stored at once. If that fails, for example because another program locks the file, AblaufPilot tells you, keeps trying and leaves the flow open until then.

## Adding actions

There are three ways:

- **Double-click** an action on the left. It lands after the selected action.
- **Drag** it to where it belongs. A line shows where it will land.
- **Search and Enter:** `Ctrl+F` goes to the search, Enter adds the first result.

The search also knows words that are not in the name. For "VLOOKUP" it finds [Lookup range](aktionen.md#lookup-range), for "recycle bin" the actions that delete.

## Arranging actions

Drag actions with the mouse or move them with `Alt+Up` and `Alt+Down`. Hold `Ctrl` or `Shift` to select several. A right-click shows everything you can do with the selection.

You can paste copied actions into another flow, too. Their UI elements come along. They land after the last selected action. If a case of a switch is selected, they go into that case.

> [!TIP]
> `Ctrl+E` switches an action off without deleting it. The flow then skips it, which helps while you try things out. If you switch off an **If**, its **Else** branches do not run either.

## Blocks

Some actions contain others, for example [If](aktionen.md#if), [For each](aktionen.md#for-each) or [On block error](aktionen.md#on-block-error). Drag the steps that belong there inside. You don't need a separate End step.

- **+ Else** below an If adds the branch for the other case.
- **+ Case** extends a [Switch](aktionen.md#switch).
- `Left` collapses a block, `Right` expands it again.
- [Region](aktionen.md#region) groups steps under a heading and changes nothing about how they run.

## Subflows

A subflow is a separate section of the same flow. It pays off when you need the same steps several times or when a flow gets long.

1. Click **+** at the top, next to "Main".
2. Give the subflow a name. To rename it later, double-click its tab.
3. Add [Run subflow](aktionen.md#run-subflow) where you need it and choose the subflow.

All subflows share the same variables. "Main" always runs first and cannot be deleted. No other subflow can be called "Main" or "Haupt".

To start an entirely different flow, use [Run flow](aktionen.md#run-flow). It has its own variables and only receives values through its [inputs and outputs](03-variables.md#inputs-and-outputs). When you rename a flow in the app, AblaufPilot adjusts the flows that call it. While a flow is running, it and the flows it calls cannot be renamed.

## Settings of an action

The fields of the selected action are on the right.

- **{ }** inserts a variable.
- **%** next to a choice or a switch takes the value from a variable.
- The **crosshair** picks an element on the screen, see [UI elements](04-ui-elements.md).
- The **folder icon** opens the file dialog.
- **Save result in** names the variable that receives the result.
- **On error** decides what happens when something goes wrong, see [Errors](07-errors.md).

If something is missing or a value is wrong, you see it right at the field and in the bar at the bottom. A click there takes you to the spot.

## Undo and earlier versions

`Ctrl+Z` takes back any change, including proposals from the assistant. `Ctrl+Y` brings it back.

Before an agent changes a flow, AblaufPilot keeps the old state. You find it on the overview page, in the menu of the flow under **Earlier versions**. Going back also keeps the current state. The last 50 are kept.

## Commands

`Ctrl+K` searches everything: commands, actions, other flows and text in the open flow.
