# Command line

Use it to run flows from scripts, from the Windows Task Scheduler or from other programs.

## Listing and running flows

```
AblaufPilot list
AblaufPilot run "Invoices"
AblaufPilot run "Invoices" --input Limit=200 --input "Customer=Example Ltd"
AblaufPilot run "Invoices" --quiet
```

`--input` fills an [input](03-variables.md#inputs-and-outputs) of the flow and may appear several times. `--quiet` leaves out the log lines. The outputs of the flow appear at the end as `Name=Value`.

`Ctrl+C` cancels the run.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | success |
| 1 | the flow ended with an error |
| 2 | wrong call or flow not found |
| 3 | cancelled with `Ctrl+C` |

### In PowerShell

PowerShell does not wait for a program with a window, and `$LASTEXITCODE` is then wrong. With `| Out-Host` it waits:

```
AblaufPilot run "Invoices" | Out-Host
if ($LASTEXITCODE -ne 0) { "Failed: $LASTEXITCODE" }
```

## Other calls

- `AblaufPilot --tray` starts without a window, in the tray.
- `AblaufPilot mcp` is the entrance for [agents](10-agents.md). The agent calls it itself.

## With the Windows Task Scheduler

If a flow should also run while AblaufPilot is not open, create a task in the Windows Task Scheduler: `AblaufPilot.exe` as the program, `run "Invoices"` as the arguments.
