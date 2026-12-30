# AblaufPilot

Automatisiert Abläufe unter Windows: Programme, Webseiten, Excel, Dateien und mehr. Läuft ganz auf deinem Computer.

**Frühe Version.**

![Designer mit einem Flow, der Rechnungen prüft](docs/bilder/designer.png)

## Was anders ist

- **Ohne Konto und ohne Cloud.** Flows sind lesbare JSON-Dateien in `%USERPROFILE%\AblaufPilot\Flows`.
- **Zeitpläne und Auslöser sind dabei.** Nach Uhrzeit, bei neuen Dateien, per Tastenkürzel oder beim Start.
- **Schnell per Tastatur.** `Strg+K` findet jede Aktion und jeden Befehl, `Strg+Z` nimmt alles zurück.
- **Excel-Dateien ohne Excel.** Nur Makros brauchen ein installiertes Excel.
- **Assistent, wenn du willst.** Er schlägt Flows vor und erklärt Fehler, mit einem lokalen Modell über Ollama oder mit Claude und eigenem Schlüssel. Ab Werk ist er aus. Vorschläge laufen nie von allein.
- **Deutsch und Englisch**, hell und dunkel.

![Befehlspalette im dunklen Design auf Englisch](docs/bilder/palette-dark.png)

## Installieren

1. Unter [Releases](https://github.com/JAGESSN/AblaufPilot/releases) die ZIP-Datei laden und entpacken.
2. `AblaufPilot.exe` starten.

Du brauchst Windows 10 (2004) oder neuer, 64 Bit, und die WebView2-Laufzeit; bei Windows 11 ist sie dabei. Die Datei ist nicht signiert, deshalb kann Windows SmartScreen warnen.

## Gut zu wissen

- Zeitpläne, Datei-Auslöser und Tastenkürzel wirken, solange AblaufPilot läuft, auch im Infobereich der Taskleiste.
- Flows, die Fenster bedienen, brauchen eine angemeldete und entsperrte Sitzung.
- Kennwörter liegen mit Windows verschlüsselt im Benutzerprofil, nie im Flow.
- Browser-Aktionen nutzen das installierte Edge oder Chrome mit eigenem Profil.
- Mit Claude gehen deine Beschreibung und der betroffene Teil des Flows an Anthropic. AblaufPilot zeigt den Text vorher an.

## Kommandozeile

```
AblaufPilot list
AblaufPilot run "Rechnungen" --input Grenze=200
```

Der Rückgabewert ist 0 bei Erfolg.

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

`v0.0.X`: X zählt die Pushes nach GitHub. `tools/push.ps1` baut, testet, setzt die Version und pusht den Branch `development`.

Genutzte Software anderer: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). AblaufPilot ist unabhängig und gehört nicht zu Microsoft.
