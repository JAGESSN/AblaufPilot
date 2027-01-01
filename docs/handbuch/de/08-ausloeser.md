# Auslöser

Mit einem Auslöser startet ein Flow von selbst. Das kostet nichts und braucht kein Konto.

> [!NOTE]
> Auslöser wirken nur, solange AblaufPilot läuft. Das Fenster darfst du schließen: Solange ein Auslöser aktiv ist, bleibt AblaufPilot im Infobereich neben der Uhr. Soll es nach dem Anmelden gleich da sein, schalt unter **Einstellungen** „Mit Windows starten“ ein.

## Auslöser anlegen

1. Klick links auf **Auslöser** und dann auf **Neuer Auslöser**.
2. Wähl den Flow und die Art.
3. Füll die Angaben aus und klick auf **Sichern**.

![Ein neuer Zeitplan für montags bis freitags um 8 Uhr](../../bilder/ausloeser.png)

Der Schalter in der Liste setzt einen Auslöser aus, ohne ihn zu löschen.

## Zeitplan

Klick links auf **Auslöser**, dann auf **Neuer Auslöser**, und wähl den Flow und **Zeitplan**. Der Flow läuft dann so, wie du es einstellst:

Zu einer Uhrzeit an bestimmten Tagen, in einem festen Abstand von 1 bis 30 Minuten oder als Cron-Ausdruck. Darunter stehen die nächsten Läufe, so siehst du sofort, ob es stimmt.

Ein Cron-Ausdruck hat fünf Felder: Minute, Stunde, Tag, Monat, Wochentag.

| Ausdruck | Bedeutung |
| --- | --- |
| `0 8 * * 1-5` | montags bis freitags um 8:00 |
| `*/15 * * * *` | alle 15 Minuten |
| `30 17 1 * *` | am Ersten jedes Monats um 17:30 |

> [!NOTE]
> Cron zählt die Minuten in jeder Stunde neu. `*/45` läuft deshalb zur vollen Stunde und um Viertel vor, nicht alle 45 Minuten.

War der PC im Standby, holt AblaufPilot einen Lauf nur nach, wenn er weniger als fünf Minuten zurückliegt. Sonst steht er als verpasst im Verlauf. War AblaufPilot beendet oder der PC aus, wird der Lauf weder nachgeholt noch vermerkt.

## Datei

Der Flow startet, sobald im Ordner eine neue Datei liegt, die zum Muster passt, etwa `*.pdf`. Mehrere Muster trennst du mit einem Semikolon: `*.pdf;*.docx`. AblaufPilot wartet, bis sie fertig kopiert ist. Unterordner werden nicht beobachtet, und die Sperrdateien von Office (`~$…`) zählen nicht.

Der Pfad steht im Flow in `%TriggerFile%`. Die Eingabe legt AblaufPilot selbst an.

Mit **Auch bei Änderungen** startet der Flow auch, wenn sich eine vorhandene Datei ändert. Dazu zählt auch, wenn ein Programm sie beim Speichern durch eine neue mit demselben Namen ersetzt.

> [!WARNING]
> Schreibt der Flow selbst in den beobachteten Ordner, löst er sich womöglich immer wieder aus. Leg Ergebnisse in einen anderen Ordner.

## Taste

Mit einer Tastenkombination kannst du den Flow starten, egal welches Programm gerade vorn ist, zum Beispiel `Strg+Alt+R`. Nötig sind Strg, Alt oder Win und eine weitere Taste. Benutzt schon ein anderes Programm die Kombination, zeigt AblaufPilot das an. `Strg+Umschalt+F12` ist vergeben, damit stoppst du laufende Flows.

## Start

Der Flow läuft, sobald AblaufPilot startet.

## Immer nur einer

Es läuft immer nur ein Flow, weil sich sonst zwei um Maus und Fenster streiten würden. Weitere warten, bis sie an der Reihe sind. Ein Zeitplan oder eine Taste wartet höchstens einmal, neue Dateien zählen einzeln.

## Bildschirm entsperrt lassen

Flows, die Fenster, Maus oder Tastatur bedienen, brauchen eine angemeldete und entsperrte Sitzung. Flows, die nur mit Dateien, Excel oder Webdiensten arbeiten, laufen auch bei gesperrtem Bildschirm, solange der PC nicht schläft.
