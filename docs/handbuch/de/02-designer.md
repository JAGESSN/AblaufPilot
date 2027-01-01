# Designer

Hier baust du Flows. Du musst nichts speichern: Jede Änderung ist sofort gesichert. Klappt das einmal nicht, etwa weil ein anderes Programm die Datei sperrt, sagt AblaufPilot es, versucht es weiter und lässt den Flow so lange offen.

## Aktionen einfügen

Drei Wege führen zum Ziel:

- **Doppelklick** auf eine Aktion links. Sie landet hinter der gewählten Aktion.
- **Ziehen** an die Stelle, an der sie stehen soll. Eine Linie zeigt, wo sie landet.
- **Suchen und Eingabe:** `Strg+F` springt in die Suche, die Eingabetaste fügt den ersten Treffer ein.

Die Suche kennt auch Begriffe, die nicht im Namen stehen. Für „SVERWEIS“ findet sie [Wert nachschlagen (SVERWEIS)](aktionen.md#wert-nachschlagen-sverweis), für „Papierkorb“ die Aktionen zum Löschen.

## Aktionen ordnen

Zieh Aktionen mit der Maus oder schieb sie mit `Alt+Pfeil hoch` und `Alt+Pfeil runter`. Mit `Strg` oder `Umschalt` wählst du mehrere aus. Ein Rechtsklick zeigt alles, was mit der Auswahl geht.

Kopierte Aktionen kannst du auch in einen anderen Flow einfügen. Ihre UI-Elemente kommen mit. Eingefügt wird hinter der letzten ausgewählten Aktion. Ist in einer Fallunterscheidung ein Fall ausgewählt, landen sie in diesem Fall.

> [!TIP]
> Mit `Strg+E` schaltest du eine Aktion ab, ohne sie zu löschen. Der Flow überspringt sie dann. Das hilft beim Ausprobieren. Schaltest du ein **Wenn** ab, laufen auch seine **Sonst**-Zweige nicht.

## Blöcke

Manche Aktionen enthalten andere, zum Beispiel [Wenn](aktionen.md#wenn), [Für jeden Eintrag](aktionen.md#für-jeden-eintrag) oder [Bei Fehler im Block](aktionen.md#bei-fehler-im-block). Zieh die Schritte hinein, die dazugehören. Ein eigener Ende-Schritt ist nicht nötig.

- **+ Sonst** unter einem Wenn legt den Zweig für den anderen Fall an.
- **+ Fall** ergänzt eine [Fallunterscheidung](aktionen.md#fallunterscheidung).
- `Pfeil links` klappt einen Block zu, `Pfeil rechts` wieder auf.
- [Bereich](aktionen.md#bereich) fasst Schritte unter einer Überschrift zusammen und ändert am Ablauf nichts.

## Subflows

Ein Subflow ist ein eigener Abschnitt im selben Flow. Er lohnt sich, wenn du dieselben Schritte mehrmals brauchst oder ein Flow lang wird.

1. Klick oben neben „Haupt“ auf **+**.
2. Gib dem Subflow einen Namen. Umbenennen geht später per Doppelklick auf den Reiter.
3. Füg an der passenden Stelle [Subflow ausführen](aktionen.md#subflow-ausführen) ein und wähl ihn aus.

Alle Subflows teilen sich dieselben Variablen. „Haupt“ läuft immer zuerst und lässt sich nicht löschen. Ein anderer Subflow kann nicht „Haupt“ oder „Main“ heißen.

Einen ganz anderen Flow startest du mit [Anderen Flow ausführen](aktionen.md#anderen-flow-ausführen). Er hat eigene Variablen und bekommt Werte nur über seine [Ein- und Ausgaben](03-variablen.md#ein--und-ausgaben). Benennst du einen Flow in der App um, passt AblaufPilot die Flows an, die ihn aufrufen. Solange ein Flow läuft, lassen er und die Flows, die er aufruft, sich nicht umbenennen.

## Einstellungen einer Aktion

Rechts stehen die Felder der gewählten Aktion.

- **{ }** fügt eine Variable ein.
- **%** bei einer Auswahl oder einem Schalter nimmt den Wert aus einer Variable.
- Das **Fadenkreuz** wählt ein Element auf dem Bildschirm, siehe [UI-Elemente](04-ui-elemente.md).
- Das **Ordnersymbol** öffnet die Dateiauswahl.
- **Ergebnis speichern in** benennt die Variable, in der das Ergebnis landet.
- **Bei Fehler** legt fest, was passiert, wenn es schiefgeht, siehe [Fehler](07-fehler.md).

Fehlt etwas oder ist ein Wert falsch, steht der Hinweis direkt am Feld und unten in der Leiste. Ein Klick darauf springt zur Stelle.

## Rückgängig und frühere Versionen

`Strg+Z` nimmt jede Änderung zurück, auch Vorschläge des Assistenten. `Strg+Y` stellt sie wieder her.

Bevor ein Agent einen Flow ändert, sichert AblaufPilot den alten Stand. Du findest ihn in der Übersicht im Menü des Flows unter **Frühere Versionen**. Beim Zurückholen wird auch der jetzige Stand gesichert. Aufgehoben werden die letzten 50.

## Befehle

`Strg+K` öffnet eine Suche über alles: Befehle, Aktionen, andere Flows und Texte im offenen Flow.
