<div align="center">

<a href="../../releases/latest"><img src="docs/startseite/titel-en.png" alt="AblaufPilot: the designer in light and dark appearance" width="100%"></a>

# AblaufPilot

**Automates recurring work on Windows: programs, web pages, Excel, PDF and files.**

![License: MIT](https://img.shields.io/badge/License-MIT-1f66f0)
![Windows 10 | 11](https://img.shields.io/badge/Windows-10%20%7C%2011-1f66f0)
![.NET 10](https://img.shields.io/badge/.NET-10-1f66f0)
![Languages: German, English](https://img.shields.io/badge/Languages-DE%20%7C%20EN-1f66f0)

**[Download](../../releases/latest)** · [Manual](docs/handbuch/en/00-guide.md) ([PDF](docs/handbuch/AblaufPilot-Manual.pdf)) · [All actions](docs/handbuch/en/aktionen.md) · [Deutsch](README.md)

</div>

---

## Why AblaufPilot

| | |
|---|---|
| **Local** | No account, no cloud, no usage data. Flows are readable JSON files on your PC. |
| **One file** | One portable EXE, no installation, no administrator rights. |
| **325 actions** | In 32 areas, from tables to text recognition. |
| **Triggers included** | By time, on new files, by keyboard shortcut or at startup. |
| **Optional assistant** | With a local model through Ollama, with a provider such as Claude, OpenAI, Gemini, OpenRouter or NVIDIA NIM, or with an address of your own. Off by default. |

## What you can automate

| Area | Examples |
|---|---|
| **Programs and windows** | Click, type, read, record, mouse and keyboard |
| **Web** | Control Edge and Chrome, fill in forms, extract tables, call web services |
| **SAP** | Operate and record SAP GUI and Fiori, read tables. So far only tested against a rebuilt SAP, see the [manual](docs/handbuch/en/18-sap.md) |
| **Excel and data** | Read and write Excel files without Excel installed, CSV, JSON, XML, data tables |
| **Documents** | Read, merge and split PDFs, text recognition (OCR) |
| **Files and folders** | Copy, rename, sort, zip, watch |
| **System** | CMD sessions, PowerShell, Python, processes, Windows services |
| **Logic** | Conditions, loops, subflows, error handling, single step and breakpoints |

## In use

<table>
<tr>
<td width="50%" valign="top"><img src="docs/bilder/assistent-en.png" alt="Proposal from the assistant"></td>
<td width="50%" valign="top"><img src="docs/bilder/ausloeser-en.png" alt="New schedule"></td>
</tr>
<tr>
<td valign="top"><b>Describe it.</b> The assistant proposes steps. Only what you approve is inserted and run.</td>
<td valign="top"><b>Runs on schedule.</b> Schedules and other triggers work while AblaufPilot is running, also in the notification area.</td>
</tr>
</table>

## Get started

1. Download `AblaufPilot.exe` from [Releases](../../releases/latest) and put it into a folder of its own.
2. Start it. The first start takes a few seconds because the file unpacks itself.
3. Build the first flow with the [first steps](docs/handbuch/en/01-first-steps.md). `F1` opens the manual, `Ctrl+K` finds every action.

If you want, AblaufPilot tells you about new versions and installs them with one click, see [New version](docs/handbuch/en/13-portable.md#new-version).

**Requirements:** Windows 10 (version 2004) or later, 64-bit, and the WebView2 runtime. It is included in Windows 11.

> [!NOTE]
> The EXE is not signed. Windows SmartScreen may ask on the first start, and company policies may block it. Every release includes the SHA-256 checksum for comparison.

## Privacy and control

- **Credentials** are encrypted by Windows for your user account. They are never part of a flow.
- **Data only leaves your PC** if a flow calls web pages or services, or if you set up an AI provider, an agent, a model download or the search for updates. You see the text before every request to an AI provider. Windows and the WebView2 runtime follow your Windows settings.
- **AI agents** such as Claude Code can build flows over MCP. Access is off by default, and AblaufPilot asks you before an agent runs a flow unless you set it otherwise.

More: [Credentials and privacy](docs/handbuch/en/12-privacy.md) · [Connect AI agents](docs/handbuch/en/10-agents.md)

## Status

AblaufPilot is an early version. What is missing is listed in the [known limits](docs/handbuch/en/17-limits.md). The [test record](docs/TESTPROTOKOLL.md) (German) shows what was checked and what is open.

Try new flows with copies of your data first. Only automate programs and websites whose terms of use allow it.

## For developers

<details>
<summary><b>Build and test</b></summary>

You need the .NET SDK 10 and Node.js 24.

```powershell
# Portable EXE into artifacts/portable
powershell -ExecutionPolicy Bypass -File tools/build-portable.ps1

# Run from source
npm --prefix ui ci
npm --prefix ui run build
dotnet run --project src/AblaufPilot.App

# Tests
npm --prefix ui test
dotnet test tests/AblaufPilot.Tests

# Make the manual PDFs again
node tools/manual-pdf.mjs
```

</details>

<details>
<summary><b>Structure</b></summary>

| Folder | Content |
|---|---|
| `src/AblaufPilot.Core` | Flow model, expressions, execution |
| `src/AblaufPilot.Actions` | All actions, one file per area |
| `src/AblaufPilot.App` | Windows, recorder, triggers, command line |
| `ui` | User interface (React) |

A new action is one entry in `src/AblaufPilot.Actions`. Form, search, validation and manual entry are generated from it.

</details>

<details>
<summary><b>Command line</b></summary>

```
AblaufPilot list
AblaufPilot run "Check invoices" --input Limit=200
```

The exit code is 0 on success. Details in the [manual](docs/handbuch/en/11-command-line.md).

</details>

<details>
<summary><b>Versions</b></summary>

`v0.3.X`: X counts the commits on `development`. `tools/commit.ps1 "description"` builds, tests and creates the commit (with `-Desktop` also the tests that use windows and the keyboard), `tools/push.ps1` uploads it.

</details>

## License and trademarks

AblaufPilot is released under the [MIT License](LICENSE) and provided without warranty. Third-party software included keeps its own licenses, see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). AI models and services you set up yourself have their own terms.

<sub>AblaufPilot is an independent project. It is not affiliated with, endorsed or reviewed by the owners of the trademarks mentioned. Microsoft, Windows, Excel, Edge and PowerShell are trademarks of the Microsoft group of companies, Chrome is a trademark of Google LLC, Claude is a trademark of Anthropic, OpenAI is a trademark of OpenAI, Gemini is a trademark of Google LLC, NVIDIA is a trademark of NVIDIA Corporation, and SAP and SAP Fiori are trademarks of SAP SE. All other names belong to their respective owners and are used only to describe how AblaufPilot works with these products.</sub>
