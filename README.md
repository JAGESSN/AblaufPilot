# AblaufPilot

Automatisiert Abläufe unter Windows: Programme, Webseiten, Excel, Dateien und mehr. Läuft ganz auf deinem Computer.

**Frühe Version.** Was geprüft wurde und was offen ist, steht im [Testprotokoll](docs/TESTPROTOKOLL.md).

![Designer mit einem Flow, der Rechnungen prüft](docs/bilder/designer.png)

## Was anders ist

- **Ohne Konto und ohne Cloud.** Flows sind lesbare JSON-Dateien neben dem Programm.
- **Eine einzige EXE.** Ohne Installation und ohne Administratorrechte. Deine Daten liegen daneben und ziehen mit um.
- **Zeitpläne und Auslöser sind dabei.** Nach Uhrzeit, bei neuen Dateien, per Tastenkürzel oder beim Start.
- **Schnell per Tastatur.** `Strg+K` findet jede Aktion und jeden Befehl, `Strg+Z` nimmt alles zurück.
- **Excel-Dateien ohne Excel.** Nur Makros brauchen ein installiertes Excel.
- **Assistent, wenn du willst.** Er beantwortet Fragen zum Programm aus dem Handbuch, schlägt Flows vor und erklärt Fehler, mit einem lokalen Modell über Ollama oder mit Claude und eigenem Schlüssel. Auch kleine Modelle wie Gemma 4 kommen damit zurecht: AblaufPilot zerlegt die Aufgabe, wählt passende Aktionen aus und lässt Fehler nachbessern. Ab Werk ist er aus. Vorschläge laufen nie von allein.
- **KI-Agenten können mitarbeiten.** Claude Code, Codex, Hermes und andere bauen, prüfen und starten Flows über MCP. Vor jedem Start fragt AblaufPilot dich.
- **Handbuch eingebaut.** `F1` öffnet die Hilfe, bei gewählter Aktion gleich deren Eintrag. `Strg+P` druckt ein Kapitel oder alles. Neun Führungen zeigen im Programm, wo du klickst. Hier auf GitHub: [Handbuch](docs/handbuch/de/01-erste-schritte.md).
- **Deutsch und Englisch**, hell und dunkel.

![Befehlspalette im dunklen Design auf Englisch](docs/bilder/palette-dark.png)

## Installieren

Ein fertiges Paket gibt es noch nicht. Mit einem Aufruf entsteht die portable EXE:

```
powershell -ExecutionPolicy Bypass -File tools/build-portable.ps1
```

Danach liegt `artifacts/portable/AblaufPilot.exe` bereit, rund 125 MB groß. Kopier sie, wohin du willst, und starte sie. Zum Bauen brauchst du das .NET SDK 10 und Node.js 24, zum Ausführen nur Windows 10 (2004) oder neuer, 64 Bit, und die WebView2-Laufzeit; bei Windows 11 ist sie dabei.

- Neben der EXE entsteht der Ordner `AblaufPilot-Daten` mit Flows, Einstellungen und Browserprofil. Darf AblaufPilot dort nicht schreiben, nutzt es dein Benutzerprofil und sagt das.
- Der erste Start dauert ein paar Sekunden, weil sich die EXE in den Temp-Ordner entpackt (rund 310 MB).
- Zugangsdaten sind an dein Windows-Konto gebunden. Auf einem anderen PC gibst du sie neu ein.
- Die EXE ist nicht signiert. Windows SmartScreen oder Firmenregeln können deshalb nachfragen oder sie blockieren.

## Gut zu wissen

- Zeitpläne, Datei-Auslöser und Tastenkürzel wirken, solange AblaufPilot läuft, auch im Infobereich der Taskleiste.
- Flows, die Fenster bedienen, brauchen eine angemeldete und entsperrte Sitzung.
- Kennwörter liegen mit Windows für dein Konto verschlüsselt, nie im Flow.
- Browser-Aktionen nutzen das installierte Edge oder Chrome mit eigenem Profil.
- Mit Claude gehen deine Beschreibung und der betroffene Teil des Flows an Anthropic. AblaufPilot zeigt den Text vorher an.

## Kommandozeile

```
AblaufPilot list
AblaufPilot run "Rechnungen" --input Grenze=200
```

Der Rückgabewert ist 0 bei Erfolg.

## KI-Agenten anbinden

Unter Einstellungen → Agenten den Zugriff einschalten und die fertige Einrichtung kopieren. Für Claude Code sieht sie so aus:

```
claude mcp add --scope user ablaufpilot -- "C:\Pfad\zu\AblaufPilot.exe" mcp
```

Der Zugriff ist ab Werk aus. Agenten bauen frei, brauchen aber für jeden Start, jeden Auslöser und den Blick in ein Programmfenster deine Zustimmung. Was ein Agent liest, geht an seinen Anbieter. Ein Agent mit eigenem Zugriff auf die Kommandozeile kann `AblaufPilot run` auch direkt aufrufen.

## Selbst bauen

Nötig sind das .NET SDK 10 und Node.js 24.

```
npm --prefix ui ci
npm --prefix ui run build
dotnet run --project src/AblaufPilot.App
```

Tests: `npm --prefix ui test` und `dotnet test tests/AblaufPilot.Tests`.

| Ordner | Inhalt |
|---|---|
| `src/AblaufPilot.Core` | Flow-Modell, Ausdrücke, Ausführung |
| `src/AblaufPilot.Actions` | alle Aktionen, eine Datei je Bereich |
| `src/AblaufPilot.App` | Fenster, Recorder, Auslöser, Kommandozeile |
| `ui` | Oberfläche (React) |

Eine neue Aktion ist ein Eintrag in `src/AblaufPilot.Actions`. Formular, Suche und Prüfung entstehen daraus von selbst.

## Versionen

`v0.0.X`: X zählt die Commits auf `development`. `tools/commit.ps1 "Beschreibung"` baut, testet und legt den Commit `v0.0.X - Beschreibung` an. `tools/push.ps1` überträgt die Commits.

Genutzte Software anderer: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). AblaufPilot ist unabhängig und gehört nicht zu Microsoft.
