# Assistent

Der Assistent beantwortet Fragen zum Programm, baut Flows aus einer Beschreibung und ändert vorhandene. Du öffnest ihn auf jeder Seite links unten mit **Assistent** oder mit `Strg+I`. Im Designer sitzt er rechts hinter dem Funkeln-Symbol.

Die KI darin ist ab Werk aus. Sie läuft auf deinem PC, bei einem Anbieter deiner Wahl oder unter einer eigenen Adresse. Ohne sie zeigt dir dasselbe Feld die passenden Stellen im Handbuch.

## Einrichten auf diesem PC

So verlässt nichts deinen Rechner:

1. Installier Ollama. Das ist ein kostenloses Programm, das KI-Modelle auf deinem PC ausführt. Du bekommst es unter `ollama.com`.
2. Öffne in AblaufPilot **Einstellungen** und stell beim Assistenten **Auf diesem PC** ein.
3. AblaufPilot schlägt ein Modell vor, das zu deiner Grafikkarte passt. Klick auf **Laden**. Das sind mehrere Gigabyte.

| Modell | Größe | Passt zu |
| --- | --- | --- |
| `gemma4:e4b` | 6,6 GB | Grafikkarten ab 6 GB, empfohlen |
| `gemma4:e2b` | 4,6 GB | kleineren Grafikkarten. Gut für Fragen, für Flows meist zu schwach |

## Mit Claude

Claude ist ein KI-Dienst von Anthropic und versteht auch lange, verwickelte Wünsche. Stell beim Assistenten **Anbieter** ein und wähl **Claude (Anthropic)**. Du brauchst einen API-Schlüssel oder eine Anmeldung über `ant auth login`, und jede Anfrage kostet Geld. Vor jedem Senden zeigt AblaufPilot genau den Text, der an Anthropic geht. Anthropic bewahrt ihn 30 Tage auf.

Den Schlüssel speichert AblaufPilot verschlüsselt.

## Mit anderen Anbietern

Zur Auswahl stehen außerdem OpenAI, Google Gemini, OpenRouter, NVIDIA NIM, Mistral, Groq, DeepSeek, xAI, Together AI, Fireworks AI, Cerebras, Hugging Face und Cohere.

1. Stell in den **Einstellungen** beim Assistenten **Anbieter** ein und wähl den Dienst aus.
2. Klick auf **Hinterlegen** und füg deinen API-Schlüssel ein. Hast du keinen, führt **Schlüssel im Browser erstellen** zur richtigen Seite.
3. Wähl ein Modell. Die Liste kommt vom Anbieter. Tipp einen Teil des Namens ein, um sie einzugrenzen.

Schlüssel und Modell merkt sich AblaufPilot je Anbieter, du kannst also jederzeit wechseln. Vor jedem Senden siehst du den Text, den Anbieter und das Modell.

- **Kosten:** Je nach Modell und Konto kostet die Nutzung Geld. Die Preise stehen beim Anbieter.
- **Datenschutz:** Was der Anbieter mit deinem Text macht, steht hinter **Datenschutz und Bedingungen**.
- **OpenRouter** reicht deinen Text an den Betreiber des Modells weiter. Manche speichern ihn. Welche Betreiber erlaubt sind, regelst du in deinem Konto bei OpenRouter.

> [!TIP]
> Nimm für Flows ein großes, aktuelles Modell. Kleine Modelle bekommen hier alles auf einmal und kommen damit oft nicht zurecht.

> [!NOTE]
> Mit echten Anfragen geprüft sind OpenRouter und NVIDIA NIM. Die übrigen in diesem Abschnitt sind nach ihrer Dokumentation eingebaut und mit einem nachgestellten Server getestet.

## Eigene Adresse

Hier trägst du jeden Dienst ein, der die Schnittstelle von OpenAI anbietet, zum Beispiel LM Studio, vLLM, Azure OpenAI oder einen Server in deiner Firma.

- Die **Adresse** reicht bis einschließlich `/v1`, zum Beispiel `http://localhost:1234/v1`. Bei Azure OpenAI endet sie auf `/openai/v1`.
- Ein **API-Schlüssel** ist nur nötig, wenn der Dienst einen verlangt. Er gilt nur für diesen Server. Ohne `https` sendet AblaufPilot ihn nur an deinen eigenen PC.
- Für kleine Modelle schaltest du **In kleinen Schritten arbeiten** ein.
- Für Ollama nimm lieber **Auf diesem PC**. Dort antwortet dasselbe Modell deutlich schneller.

Liegt die Adresse auf deinem PC (`localhost`), entfällt die Anzeige vor dem Senden. Ob das Programm dort den Text selbst weitergibt, weiß AblaufPilot nicht.

## Fragen stellen

Schreib deine Frage und drück die Eingabetaste, zum Beispiel „Wie lege ich einen Zeitplan an?“. Du kannst nachfragen, und im Designer weiß der Assistent, welche Aktion gewählt ist.

![Eine Antwort mit der Stelle im Handbuch](../../bilder/frage.png)

Er antwortet nur aus diesem Handbuch. Unter der Antwort steht die Stelle, ein Klick öffnet sie. Findet er nichts Passendes, sagt er das, statt zu raten.

Passt eine [Führung](01-erste-schritte.md#führungen) zu deiner Frage, steht darunter **Zeig es mir**. Sie führt dich Schritt für Schritt durchs Programm, auch wenn die KI aus ist.

Unten im Feld siehst du, ob er deinen Text als **Frage**, als **Flow bauen** oder als **Flow ändern** versteht. Ein Klick darauf stellt es um. Das Gespräch endet, wenn du AblaufPilot beendest.

## Einen Flow beschreiben

Schreib in dasselbe Feld, was passieren soll.

Gut funktionieren Wünsche, die Ort, Sache und Ziel nennen:

```
Nimm alle PDFs aus C:\Eingang, setz das heutige Datum
vor den Namen und verschieb sie nach C:\Archiv.
```

Der Assistent zerlegt den Wunsch, baut die Schritte und prüft sie. Danach siehst du den Vorschlag. Riskante Aktionen wie Löschen sind markiert. Unter **Das musst du noch richten** steht, was er nicht wissen konnte, etwa ein Element auf dem Bildschirm.

**Einfügen** setzt die Schritte in den Flow. Ist keiner offen, legt der Assistent einen neuen an. `Strg+Z` nimmt sie zurück. Der Assistent startet nie etwas selbst. Vorhandene Dateien überschreiben oder endgültig löschen lässt er lokale Modelle nur, wenn du es im Wunsch schreibst.

Nennst du eine CSV-Datei auf deinem PC, liest AblaufPilot für lokale Modelle ihre erste Zeile. So kennt der Assistent die Spalten. An einen Anbieter im Internet geht diese Zeile nicht.

![Ein Vorschlag des Assistenten](../../bilder/assistent.png)

## Einen Flow ändern

Öffne den Flow und schreib, was anders werden soll:

```
Kopiere nur Dateien, die größer als 1 MB sind.
Zeig am Ende an, wie viele es waren.
Lösche Schritt 4.
```

Schreib einen Wunsch nach dem anderen. Der Assistent zeigt dir zuerst, was sich ändert: Neues mit einem Plus, Entferntes durchgestrichen, bei geänderten Werten alt und neu. Erst **Übernehmen** ändert den Flow, und `Strg+Z` nimmt es zurück.

- Schritte nennst du am sichersten mit ihrer Nummer. „Dieser Schritt“ meint den markierten.
- Einen Vorschlag, den du noch nicht übernommen hast, kannst du mit dem nächsten Wunsch weiter ändern.
- Hast du den Flow inzwischen selbst geändert, passt der Vorschlag nicht mehr. Dann steht dort **Noch einmal fragen**.
- Nach einem Abbruch genügt „Behebe den Fehler“. Der Assistent bekommt die Meldung dazu.
- Er ändert immer den Teil des Flows, den du gerade siehst.

Den Inhalt von Passwortfeldern bekommt der Assistent nicht zu sehen. Schreib Passwörter deshalb nicht in andere Felder, etwa in den Text einer Eingabe, sondern nimm dafür Zugangsdaten.

## Fehler erklären lassen

Bricht ein Flow ab, steht unten **Erklären**. Der Assistent bekommt die Meldung und die Einstellungen der betroffenen Aktion und nennt Ursache und Lösung. Hier nutzt er auch, was das Modell über Windows weiß, denn nicht jede Ursache steht im Handbuch.

## Wie gut ist er?

**Fragen:** Gemessen auf einem Laptop mit 6 GB Grafikspeicher, `gemma4:e4b` mit 59 Fragen, 12 davon ohne Antwort im Handbuch, `gemma4:e2b` mit einer früheren Version und 60 Fragen. „Richtig“ heißt: Er nennt die richtige Stelle. Den Wortlaut jeder Antwort haben wir nicht bewertet. An diesen Fragen haben wir Suche und Handbuch verbessert, neue Fragen treffen also etwas seltener: Bei 14 Fragen, die beim ersten Durchgang neu waren, lagen die Modelle 11- und 12-mal richtig.

| Modell | Richtig | Gibt zu, dass nichts dazu dasteht | Dauer meist |
| --- | --- | --- | --- |
| `gemma4:e2b` | 41 von 47 | 13 von 13 | 1 Sekunde |
| `gemma4:e4b` | 45 von 47 | 11 von 12 | 2 Sekunden |

Die erste Frage dauert länger, weil Ollama das Modell erst lädt. Auch eine Antwort mit der richtigen Stelle kann ungenau sein. Wenn es darauf ankommt, lies dort nach.

**Neue Flows:** Gemessen auf demselben Laptop, `gemma4:e4b` mit 58 Aufgaben, `gemma4:e2b` früher mit 54 davon. „Richtig“ heißt: gültiger Flow mit den erwarteten Aktionen und ohne erfundene. Ob auch jeder Wert darin stimmt, wurde nicht gemessen. An diesen Aufgaben haben wir den Assistenten verbessert, neue Wünsche gelingen also etwas seltener.

| Modell | Gültig | Richtig | Dauer meist |
| --- | --- | --- | --- |
| `gemma4:e4b` | 58 von 58 | 57 von 58 | 5 Sekunden |
| `gemma4:e2b` | 49 von 54 | 43 von 54 | 2 Sekunden |

**Änderungen:** `gemma4:e4b` setzte 64 von 68 Änderungen richtig um, meist in 3 Sekunden. Auch daran haben wir ihn verbessert. Von zehn Wünschen, die beim ersten Durchgang neu waren, gelangen 7. `gemma4:e2b` schaffte 37 von 58, damit lohnt sich das Ändern kaum.

**Bei einem Anbieter:** Mit `qwen/qwen4-35b-a3b` bei NVIDIA NIM waren 46 von 58 neuen Flows und 65 von 68 Änderungen richtig, meist in 17 und 4 Sekunden. Bei einem Teil der übrigen Flows kam nur eine zusätzliche Meldung dazu. Andere Modelle schneiden anders ab.

Lies den Vorschlag also, bevor du ihn übernimmst, und probier den Flow zuerst mit unwichtigen Dateien aus. Teil große Aufgaben in mehrere Wünsche.

## In kleinen Schritten arbeiten

Bei Ollama ist diese Einstellung an, bei einer eigenen Adresse aus. Sie macht kleine Modelle erst brauchbar: AblaufPilot stellt ihnen viele kleine Fragen statt einer großen. Schalt sie nur bei großen lokalen Modellen aus, die auf einmal mehr überblicken.
