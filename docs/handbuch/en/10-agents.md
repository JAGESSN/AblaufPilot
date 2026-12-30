# Connecting AI agents

Agents such as Claude Code, Codex or Hermes can operate AblaufPilot: build flows, check them and, with your consent, run them. You tell the agent what you need and watch in the designer.

How this differs from the [assistant](09-assistant.md): the assistant is inside AblaufPilot and builds steps. An agent is a program of its own that uses AblaufPilot as a tool.

## Setting it up

1. Open **Settings**, section **Agents**, and switch access on. It is off by default.
2. Choose your agent and copy the setup. The path to your EXE is already right.
3. Run the command or add the text to the agent's configuration.

For Claude Code it looks like this:

```
claude mcp add --scope user ablaufpilot -- "C:\Path\to\AblaufPilot.exe" mcp
```

For Hermes this goes into `config.yaml`:

```
mcp_servers:
  ablaufpilot:
    command: 'C:\Path\to\AblaufPilot.exe'
    args: ['mcp']
```

Any other agent that understands MCP starts `AblaufPilot.exe` with the argument `mcp`.

> If you move the EXE, you have to renew the setup in the agent.

## What an agent may do

| What | Without asking | With your approval |
| --- | --- | --- |
| Read, build, change and check flows | yes | |
| Move a flow to the recycle bin | yes | |
| Run a flow | | yes |
| Set a trigger | | yes |
| Change a flow that has an active trigger | | yes |
| See the controls of a program window | | yes, per program |

You change this under **Run flows and set triggers**: **Never**, **Ask** or **Free**.

Of credentials an agent only learns the names, never the user name or password. When it looks at a window it sees captions, but not what is in text fields.

## Approvals

When an agent wants to run something, AblaufPilot appears with the name of the agent, the flow and its steps.

![Claude Code wants to run a flow](../../bilder/freigabe-en.png)

- **Allow once** holds for this one run.
- **Always allow** holds for exactly this content with exactly these inputs. If anything changes, you are asked again.
- **Decline** tells the agent that you don't want it.

Standing approvals are listed in the settings, where you can withdraw them. If a flow only decides while running which other flow it starts, you are asked every time.

## Undoing changes

Before every change by an agent, AblaufPilot keeps a copy of the flow. You find the old state on the overview page in the menu of the flow, under **Earlier versions**. While you are editing the flow yourself, the agent has to wait.

## Two limits

- What an agent reads goes to its provider. That includes the content of flows, logs and outputs.
- An agent with access to the command line can also call `AblaufPilot run` directly, without approval. Only the agent itself can prevent that, through its own permissions.
