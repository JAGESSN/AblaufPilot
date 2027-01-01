# Kommandozeile

Damit startest du Flows aus Skripten, aus der Aufgabenplanung von Windows oder aus anderen Programmen.

## Flows auflisten und starten

```
AblaufPilot list
AblaufPilot run "Rechnungen"
AblaufPilot run "Rechnungen" --input Grenze=200 --input "Kunde=Muster GmbH"
AblaufPilot run "Rechnungen" --quiet
```

`--input` füllt eine [Eingabe](03-variablen.md#ein--und-ausgaben) des Flows und darf mehrmals vorkommen. `--quiet` lässt die Protokollzeilen weg. Die Ausgaben des Flows erscheinen am Ende als `Name=Wert`.

`Strg+C` bricht den Lauf ab.

## Rückgabewerte

| Wert | Bedeutung |
| --- | --- |
| 0 | erfolgreich |
| 1 | der Flow endete mit einem Fehler |
| 2 | falscher Aufruf oder Flow nicht gefunden |
| 3 | mit `Strg+C` abgebrochen |

### In PowerShell

PowerShell wartet nicht auf ein Programm mit Fenster, und `$LASTEXITCODE` stimmt dann nicht. Mit `| Out-Host` wartet es:

```
AblaufPilot run "Rechnungen" | Out-Host
if ($LASTEXITCODE -ne 0) { "Fehlgeschlagen: $LASTEXITCODE" }
```

## Weitere Aufrufe

- `AblaufPilot --tray` startet ohne Fenster im Infobereich.
- `AblaufPilot mcp` ist der Zugang für [Agenten](10-agenten.md). Der Agent ruft ihn selbst auf.

## Mit der Aufgabenplanung von Windows

Soll ein Flow auch laufen, wenn AblaufPilot nicht offen ist, leg in der Windows-Aufgabenplanung eine Aufgabe an: als Programm die `AblaufPilot.exe`, als Argumente `run "Rechnungen"`.
