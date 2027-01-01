<div align="center">

<a href="../../releases/latest"><img src="docs/startseite/titel.png" alt="AblaufPilot: der Designer in heller und dunkler Darstellung" width="100%"></a>

# AblaufPilot

**Automatisiert wiederkehrende Arbeit unter Windows: Programme, Webseiten, Excel, PDF und Dateien.**

![Lizenz: MIT](https://img.shields.io/badge/Lizenz-MIT-1f66f0)
![Windows 10 | 11](https://img.shields.io/badge/Windows-10%20%7C%2011-1f66f0)
![.NET 10](https://img.shields.io/badge/.NET-10-1f66f0)
![Sprachen: Deutsch, Englisch](https://img.shields.io/badge/Sprachen-DE%20%7C%20EN-1f66f0)

**[Herunterladen](../../releases/latest)** · [Handbuch](docs/handbuch/de/00-wegweiser.md) ([PDF](docs/handbuch/AblaufPilot-Handbuch.pdf)) · [Alle Aktionen](docs/handbuch/de/aktionen.md) · [English](README.en.md)

</div>

---

## Warum AblaufPilot

| | |
|---|---|
| **Lokal** | Kein Konto, keine Cloud, keine Nutzungsdaten. Flows sind lesbare JSON-Dateien auf deinem PC. |
| **Eine Datei** | Eine portable EXE, ohne Installation und ohne Administratorrechte. |
| **325 Aktionen** | In 32 Bereichen, von der Tabelle bis zur Texterkennung. |
| **Auslöser inklusive** | Nach Uhrzeit, bei neuen Dateien, per Tastenkürzel oder beim Start. |
| **Assistent auf Wunsch** | Mit einem lokalen Modell über Ollama, mit einem Anbieter wie Claude, OpenAI, Gemini, OpenRouter oder NVIDIA NIM oder mit eigener Adresse. Ab Werk ausgeschaltet. |

## Was sich automatisieren lässt

| Bereich | Beispiele |
|---|---|
| **Programme und Fenster** | Klicken, eingeben, auslesen, aufzeichnen, Maus und Tastatur |
| **Web** | Edge und Chrome steuern, Formulare ausfüllen, Tabellen auslesen, Webdienste aufrufen |
| **SAP** | SAP GUI und Fiori bedienen, aufzeichnen, Tabellen auslesen. Bisher nur an einem nachgebauten SAP getestet, siehe [Handbuch](docs/handbuch/de/18-sap.md) |
| **Excel und Daten** | Excel-Dateien ohne installiertes Excel lesen und schreiben, CSV, JSON, XML, Datentabellen |
| **Dokumente** | PDF lesen, zusammenführen und aufteilen, Texterkennung (OCR) |
| **Dateien und Ordner** | Kopieren, umbenennen, sortieren, packen, überwachen |
| **System** | CMD-Sitzungen, PowerShell, Python, Prozesse, Windows-Dienste |
| **Logik** | Bedingungen, Schleifen, Subflows, Fehlerbehandlung, Einzelschritt und Haltepunkte |

## Im Einsatz

<table>
<tr>
<td width="50%" valign="top"><img src="docs/bilder/assistent.png" alt="Vorschlag des Assistenten"></td>
<td width="50%" valign="top"><img src="docs/bilder/ausloeser.png" alt="Neuer Zeitplan"></td>
</tr>
<tr>
<td valign="top"><b>Beschreiben statt suchen.</b> Der Assistent schlägt Schritte vor. Übernommen und gestartet wird nur, was du freigibst.</td>
<td valign="top"><b>Läuft nach Plan.</b> Zeitpläne und andere Auslöser wirken, solange AblaufPilot läuft, auch im Infobereich.</td>
</tr>
</table>

## Loslegen

1. `AblaufPilot.exe` unter [Releases](../../releases/latest) herunterladen und in einen eigenen Ordner legen.
2. Starten. Der erste Start dauert einige Sekunden, weil sich die Datei entpackt.
3. Mit der [ersten Führung](docs/handbuch/de/01-erste-schritte.md) den ersten Flow bauen. `F1` öffnet das Handbuch, `Strg+K` findet jede Aktion.

Neue Versionen meldet AblaufPilot auf Wunsch selbst und installiert sie mit einem Klick, siehe [Neue Version](docs/handbuch/de/13-portabel.md#neue-version).

**Voraussetzungen:** Windows 10 (Version 2004) oder neuer mit 64 Bit und die WebView2-Laufzeit. Bei Windows 11 ist sie dabei.

> [!NOTE]
> Die EXE ist nicht signiert. Windows SmartScreen kann beim ersten Start nachfragen, und Firmenregeln können sie blockieren. Zum Vergleichen liegt jedem Release die SHA-256-Prüfsumme bei.

## Datenschutz und Kontrolle

- **Zugangsdaten** verschlüsselt Windows für dein Benutzerkonto. Sie stehen nie im Flow.
- **Daten verlassen den PC nur,** wenn ein Flow Webseiten oder Dienste aufruft oder du einen KI-Anbieter, einen Agenten, einen Modell-Download oder die Suche nach Updates einrichtest. Vor jeder Anfrage an einen KI-Anbieter siehst du den Text. Für Windows und die WebView2-Laufzeit gelten deine Windows-Einstellungen.
- **KI-Agenten** wie Claude Code können Flows über MCP bauen. Der Zugriff ist ab Werk aus, und vor dem Start eines Flows fragt AblaufPilot dich, solange du nichts anderes einstellst.

Mehr dazu: [Zugangsdaten und Datenschutz](docs/handbuch/de/12-datenschutz.md) · [KI-Agenten anbinden](docs/handbuch/de/10-agenten.md)

## Stand

AblaufPilot ist eine frühe Version. Was noch fehlt, steht offen in den [bekannten Grenzen](docs/handbuch/de/17-grenzen.md). Was geprüft wurde und was offen ist, steht im [Testprotokoll](docs/TESTPROTOKOLL.md).

Probiere neue Flows zuerst mit Kopien deiner Daten aus. Automatisiere nur Programme und Webseiten, deren Nutzungsbedingungen das erlauben.

## Für Entwickler

<details>
<summary><b>Bauen und testen</b></summary>

Nötig sind das .NET SDK 10 und Node.js 24.

```powershell
# Portable EXE nach artifacts/portable
powershell -ExecutionPolicy Bypass -File tools/build-portable.ps1

# Aus dem Quelltext starten
npm --prefix ui ci
npm --prefix ui run build
dotnet run --project src/AblaufPilot.App

# Tests
npm --prefix ui test
dotnet test tests/AblaufPilot.Tests

# Handbuch als PDF neu erzeugen
node tools/manual-pdf.mjs
```

</details>

<details>
<summary><b>Aufbau</b></summary>

| Ordner | Inhalt |
|---|---|
| `src/AblaufPilot.Core` | Flow-Modell, Ausdrücke, Ausführung |
| `src/AblaufPilot.Actions` | Alle Aktionen, eine Datei je Bereich |
| `src/AblaufPilot.App` | Fenster, Recorder, Auslöser, Kommandozeile |
| `ui` | Oberfläche (React) |

Eine neue Aktion ist ein Eintrag in `src/AblaufPilot.Actions`. Formular, Suche, Prüfung und Handbucheintrag entstehen daraus.

</details>

<details>
<summary><b>Kommandozeile</b></summary>

```
AblaufPilot list
AblaufPilot run "Rechnungen prüfen" --input Grenze=200
```

Der Rückgabewert ist 0 bei Erfolg. Details im [Handbuch](docs/handbuch/de/11-kommandozeile.md).

</details>

<details>
<summary><b>Versionen</b></summary>

`v0.2.X`: X zählt die Commits auf `development`. `tools/commit.ps1 "Beschreibung"` baut, testet und legt den Commit an (mit `-Desktop` auch die Tests, die Fenster und Tastatur benutzen), `tools/push.ps1` überträgt ihn.

</details>

## Lizenz und Marken

AblaufPilot steht unter der [MIT-Lizenz](LICENSE) und wird ohne Gewähr bereitgestellt. Mitgelieferte Software anderer Urheber behält ihre eigenen Lizenzen, siehe [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). KI-Modelle und Dienste, die du selbst einrichtest, haben eigene Bedingungen.

<sub>AblaufPilot ist ein unabhängiges Projekt und steht in keiner Verbindung zu den Inhabern der genannten Marken; es wird von ihnen weder unterstützt noch geprüft. Microsoft, Windows, Excel, Edge und PowerShell sind Marken der Microsoft-Unternehmensgruppe, Chrome ist eine Marke von Google LLC, Claude ist eine Marke von Anthropic, OpenAI eine Marke von OpenAI, Gemini eine Marke von Google LLC, NVIDIA eine Marke der NVIDIA Corporation und SAP und SAP Fiori sind Marken der SAP SE. Alle weiteren Namen gehören ihren jeweiligen Inhabern und dienen nur dazu, die Zusammenarbeit mit diesen Produkten zu beschreiben.</sub>
