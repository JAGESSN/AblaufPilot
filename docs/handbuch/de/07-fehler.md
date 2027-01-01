# Fehler finden und behandeln

Nicht jeder Flow läuft beim ersten Mal. Hier siehst du, wie du einen Fehler schnell findest und wie dein Flow mit Störungen allein zurechtkommt.

## Einen Flow ausprobieren

- `F5` startet, hält an und setzt fort.
- `F10` führt genau eine Aktion aus und hält dann wieder.
- `F9` oder ein Klick auf die Zeilennummer setzt einen **Haltepunkt**. Der Flow hält davor an.
- `Alt+F5` startet ab der gewählten Aktion. In einer Fallunterscheidung läuft dann nur dieser Fall.
- `Strg+Umschalt+F12` stoppt den Flow von überall, auch wenn er gerade Maus und Tastatur bedient.

Solange der Flow steht, siehst du rechts unter **Variablen** die aktuellen Werte. Das ist der schnellste Weg, einen Fehler zu finden.

![Ein angehaltener Flow, rechts die Werte der Variablen](../../bilder/variablen.png)

> [!NOTE]
> „Ab hier ausführen“ überspringt alles davor. Variablen aus früheren Aktionen sind dann leer.

Läuft der Flow zu schnell zum Zuschauen, stell unter **Einstellungen** eine **Pause zwischen Aktionen** ein. Sie gilt auch in Flows, die dein Flow aufruft. Hältst du dort an, ist die aufrufende Aktion markiert. `F10` führt einen aufgerufenen Flow in einem Zug aus.

## Das Protokoll

Unten unter **Protokoll** stehen Start und Ende mit Dauer, dazu Warnungen und Fehler. Wie lange eine einzelne Aktion brauchte, steht rechts in ihrer Zeile. Eigene Zeilen schreibst du mit [Protokollieren](aktionen.md#protokollieren).

Bei einem Fehler markiert AblaufPilot die Aktion und zeigt den Grund. **Erklären** fragt den [Assistenten](09-assistent.md) nach Ursache und Lösung.

## Fehler an einer Aktion abfangen

In den Einstellungen jeder Aktion steht **Bei Fehler**:

| Auswahl | Wirkung |
| --- | --- |
| Flow anhalten | Der Flow endet mit Fehler. So ist es voreingestellt. |
| Mit nächster Aktion weitermachen | Der Fehler steht im Protokoll, sonst passiert nichts. |
| Zu Sprungmarke gehen | Weiter an einer [Sprungmarke](aktionen.md#sprungmarke). |
| Subflow ausführen | Erst der Subflow, dann die nächste Aktion. |

Mit **Wiederholen** versucht es AblaufPilot vorher noch einige Male. Das ist oft die beste Lösung bei Netzwerk und Webseiten.

An einem **Fall** gilt die Einstellung für alles, was darin steht. Lässt sich schon der Vergleich nicht auswerten, zählt die Einstellung der **Fallunterscheidung**.

## Fehler in einem ganzen Abschnitt abfangen

Zieh die Schritte in [Bei Fehler im Block](aktionen.md#bei-fehler-im-block). Geht darin etwas schief, wiederholt AblaufPilot auf Wunsch den ganzen Block und macht danach so weiter, wie du es einstellst. Die Meldung steht in `%ErrorMessage%`.

An anderer Stelle liefert [Letzten Fehler lesen](aktionen.md#letzten-fehler-lesen) die Meldung des letzten Fehlers.

## Selbst abbrechen

[Eigenen Fehler auslösen](aktionen.md#eigenen-fehler-auslösen) bricht mit deiner Meldung ab, wenn zum Beispiel eine Datei leer ist. Der Fehler lässt sich abfangen wie jeder andere. [Flow beenden](aktionen.md#flow-beenden) hört dagegen sofort auf, mit oder ohne Fehler.

## Der Verlauf

In der Übersicht unter **Verlauf** stehen die letzten 500 Läufe mit Grund, Dauer und Ergebnis. Ein Klick auf einen fehlgeschlagenen Lauf öffnet den Flow an der Stelle, an der es hakte.
