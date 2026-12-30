# Assistent

Beschreib in einem Satz, was passieren soll, und der Assistent baut die Schritte dafür. Er ist ab Werk aus und lässt sich ganz auf deinem PC betreiben.

## Einrichten auf diesem PC

So verlässt nichts deinen Rechner:

1. Installier Ollama. Das ist ein kostenloses Programm, das KI-Modelle auf deinem PC ausführt. Du bekommst es unter `ollama.com`.
2. Öffne in AblaufPilot **Einstellungen** und stell beim Assistenten **Auf diesem PC** ein.
3. AblaufPilot schlägt ein Modell vor, das zu deiner Grafikkarte passt. Klick auf **Laden**. Das sind mehrere Gigabyte.

| Modell | Größe | Passt zu |
| --- | --- | --- |
| `gemma4:e2b` | 4,6 GB | kleineren Grafikkarten |
| `gemma4:e4b` | 6,6 GB | stärkeren Grafikkarten, genauer |

## Mit Claude

Claude ist ein KI-Dienst von Anthropic und versteht auch lange, verwickelte Wünsche. Du brauchst einen API-Schlüssel oder eine Anmeldung über `ant auth login`, und jede Anfrage kostet Geld. Vor jedem Senden zeigt AblaufPilot genau den Text, der an Anthropic geht. Anthropic bewahrt ihn 30 Tage auf.

Den Schlüssel speichert AblaufPilot verschlüsselt.

## Einen Flow beschreiben

Der Assistent sitzt im Designer rechts hinter dem Funkeln-Symbol. Schreib, was passieren soll, und drück die Eingabetaste.

Gut funktionieren Wünsche, die Ort, Sache und Ziel nennen:

```
Nimm alle PDFs aus C:\Eingang, setz das heutige Datum
vor den Namen und verschieb sie nach C:\Archiv.
```

Der Assistent zerlegt den Wunsch, baut die Schritte und prüft sie. Danach siehst du den Vorschlag. Riskante Aktionen wie Löschen sind markiert. Unter **Das musst du noch richten** steht, was er nicht wissen konnte, etwa ein Element auf dem Bildschirm.

![Ein Vorschlag des Assistenten](../../bilder/assistent.png)

**Einfügen** setzt die Schritte in den Flow. `Strg+Z` nimmt sie zurück. Der Assistent startet nie etwas selbst. Vorhandene Dateien überschreiben oder endgültig löschen lässt er lokale Modelle nur, wenn du es im Wunsch schreibst.

## Wie gut ist er?

Gemessen mit 46 Aufgaben auf einem Laptop mit 6 GB Grafikspeicher. „Richtig“ heißt: gültiger Flow mit den erwarteten Aktionen. Ob auch jeder Wert darin stimmt, wurde nicht gemessen. 30 der Aufgaben kannten wir beim Entwickeln, 16 waren neu.

| Modell | Gültig | Richtig | Dauer meist |
| --- | --- | --- | --- |
| `gemma4:e2b` | 44 von 46 | 37 bis 40 von 46 | 3 Sekunden |
| `gemma4:e4b` | 46 von 46 | 44 bis 45 von 46 | 6 Sekunden |

Einzelne Wünsche dauerten bis zu 25 Sekunden. Mit dem kleineren Modell geht also bis zu jeder fünfte Wunsch daneben. Lies den Vorschlag, bevor du ihn startest, und teil große Aufgaben in mehrere Wünsche.

## In kleinen Schritten arbeiten

Diese Einstellung ist an und macht kleine Modelle erst brauchbar: AblaufPilot stellt ihnen viele kleine Fragen statt einer großen. Schalt sie nur bei großen lokalen Modellen aus, die auf einmal mehr überblicken.

## Fehler erklären lassen

Bricht ein Flow ab, steht unten **Erklären**. Der Assistent bekommt die Meldung und die betroffene Aktion und nennt Ursache und Lösung.
