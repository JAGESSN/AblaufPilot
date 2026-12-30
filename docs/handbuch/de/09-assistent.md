# Assistent

Der Assistent beantwortet Fragen zum Programm und baut Flows aus einer Beschreibung. Du öffnest ihn auf jeder Seite links unten mit **Assistent** oder mit `Strg+I`. Im Designer sitzt er rechts hinter dem Funkeln-Symbol.

Die KI darin ist ab Werk aus und lässt sich ganz auf deinem PC betreiben. Ohne sie zeigt dir dasselbe Feld die passenden Stellen im Handbuch.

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

## Fragen stellen

Schreib deine Frage und drück die Eingabetaste, zum Beispiel „Wie lege ich einen Zeitplan an?“. Du kannst nachfragen, und im Designer weiß der Assistent, welche Aktion gewählt ist.

![Eine Antwort mit der Stelle im Handbuch](../../bilder/frage.png)

Er antwortet nur aus diesem Handbuch. Unter der Antwort steht die Stelle, ein Klick öffnet sie. Findet er nichts Passendes, sagt er das, statt zu raten.

Passt eine [Führung](01-erste-schritte.md#führungen) zu deiner Frage, steht darunter **Zeig es mir**. Sie führt dich Schritt für Schritt durchs Programm, auch wenn die KI aus ist.

Unten im Feld siehst du, ob er deinen Text als **Frage** oder als **Flow bauen** versteht. Ein Klick darauf stellt es um. Das Gespräch endet, wenn du AblaufPilot beendest.

## Einen Flow beschreiben

Schreib in dasselbe Feld, was passieren soll.

Gut funktionieren Wünsche, die Ort, Sache und Ziel nennen:

```
Nimm alle PDFs aus C:\Eingang, setz das heutige Datum
vor den Namen und verschieb sie nach C:\Archiv.
```

Der Assistent zerlegt den Wunsch, baut die Schritte und prüft sie. Danach siehst du den Vorschlag. Riskante Aktionen wie Löschen sind markiert. Unter **Das musst du noch richten** steht, was er nicht wissen konnte, etwa ein Element auf dem Bildschirm.

![Ein Vorschlag des Assistenten](../../bilder/assistent.png)

**Einfügen** setzt die Schritte in den Flow. Ist keiner offen, legt der Assistent einen neuen an. `Strg+Z` nimmt sie zurück. Der Assistent startet nie etwas selbst. Vorhandene Dateien überschreiben oder endgültig löschen lässt er lokale Modelle nur, wenn du es im Wunsch schreibst.

## Wie gut ist er?

**Fragen:** Gemessen mit 60 Fragen auf einem Laptop mit 6 GB Grafikspeicher, 13 davon ohne Antwort im Handbuch. „Richtig“ heißt: Er nennt die richtige Stelle. Den Wortlaut jeder Antwort haben wir nicht bewertet. An diesen Fragen haben wir Suche und Handbuch verbessert, neue Fragen treffen also etwas seltener: Bei 14 Fragen, die beim ersten Durchgang neu waren, lagen die Modelle 11- und 12-mal richtig.

| Modell | Richtig | Gibt zu, dass nichts dazu dasteht | Dauer meist |
| --- | --- | --- | --- |
| `gemma4:e2b` | 41 von 47 | 13 von 13 | 1 Sekunde |
| `gemma4:e4b` | 47 von 47 | 13 von 13 | 2 Sekunden |

Die erste Frage dauert länger, weil Ollama das Modell erst lädt. Auch eine Antwort mit der richtigen Stelle kann ungenau sein. Wenn es darauf ankommt, lies dort nach.

**Flows:** Gemessen mit 46 Aufgaben auf einem Laptop mit 6 GB Grafikspeicher. „Richtig“ heißt: gültiger Flow mit den erwarteten Aktionen. Ob auch jeder Wert darin stimmt, wurde nicht gemessen. 30 der Aufgaben kannten wir beim Entwickeln, 16 waren neu.

| Modell | Gültig | Richtig | Dauer meist |
| --- | --- | --- | --- |
| `gemma4:e2b` | 44 von 46 | 37 bis 40 von 46 | 3 Sekunden |
| `gemma4:e4b` | 46 von 46 | 44 bis 45 von 46 | 6 Sekunden |

Einzelne Wünsche dauerten bis zu 25 Sekunden. Mit dem kleineren Modell geht also bis zu jeder fünfte Wunsch daneben. Lies den Vorschlag, bevor du ihn startest, und teil große Aufgaben in mehrere Wünsche.

## In kleinen Schritten arbeiten

Diese Einstellung ist an und macht kleine Modelle erst brauchbar: AblaufPilot stellt ihnen viele kleine Fragen statt einer großen. Schalt sie nur bei großen lokalen Modellen aus, die auf einmal mehr überblicken.

## Fehler erklären lassen

Bricht ein Flow ab, steht unten **Erklären**. Der Assistent bekommt die Meldung und die Einstellungen der betroffenen Aktion und nennt Ursache und Lösung. Hier nutzt er auch, was das Modell über Windows weiß, denn nicht jede Ursache steht im Handbuch.
