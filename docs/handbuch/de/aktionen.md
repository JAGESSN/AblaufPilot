# Alle Aktionen

Alle 325 Aktionen mit ihren Einstellungen und Ergebnissen. Dieses Kapitel entsteht aus dem Programm selbst und passt deshalb immer zur Version.

## Variablen

### Variable setzen

Legt einen Wert unter einem Namen ab, zum Beispiel Text, Zahl oder das Ergebnis einer Rechnung wie %Preis * 1.19%.

**Einstellungen**

- **Variable** (Text): Standard `NewVar`
- **Wert** (mehrzeiliger Text)

Kennung `var.set`

### Variable erhöhen

Zählt zu einer Zahlenvariable etwas dazu, etwa für einen Zähler.

**Einstellungen**

- **Variable** (Text, Pflicht)
- **Um** (Zahl): Standard `1`

Kennung `var.increase`

### Variable verringern

Zieht von einer Zahlenvariable etwas ab.

**Einstellungen**

- **Variable** (Text, Pflicht)
- **Um** (Zahl): Standard `1`

Kennung `var.decrease`

### Zahl kürzen oder runden

Rundet eine Zahl oder liefert nur den Teil vor oder nach dem Komma.

**Einstellungen**

- **Zahl** (Zahl, Pflicht)
- **Ergebnis** (Auswahl): Ganzzahliger Teil · Nachkommateil · Runden; Standard Ganzzahliger Teil
- **Nachkommastellen** (Zahl): Standard `2`; nur bei Ergebnis = Runden

**Ergebnis**

- `TruncatedValue`: Ergebnis

Kennung `var.truncate`

### Zufallszahl erzeugen

Liefert eine Zufallszahl aus einem Bereich, bei einer Anzahl über 1 eine Liste.

**Einstellungen**

- **Kleinste Zahl** (Zahl): Standard `0`
- **Größte Zahl** (Zahl): Standard `100`
- **Anzahl** (Zahl): Standard `1`
- **Keine doppelten** (ein oder aus): Standard aus

**Ergebnis**

- `RandomNumber`: Zufallszahl(en)

Kennung `var.random`

## JSON & Objekte

### JSON in Objekt umwandeln

Macht aus JSON-Text ein Objekt, dessen Felder du mit %JsonObject.Feld% liest.

**Einstellungen**

- **JSON** (mehrzeiliger Text, Pflicht)

**Ergebnis**

- `JsonObject`: Objekt

Kennung `json.parse`

### Objekt in JSON umwandeln

Macht aus einem Objekt, einer Liste oder Tabelle wieder JSON-Text.

**Einstellungen**

- **Objekt** (Text, Pflicht)
- **Eingerückt** (ein oder aus): Standard aus

**Ergebnis**

- `Json`: JSON

Kennung `json.write`

### Feld im Objekt setzen

Setzt oder ergänzt ein einzelnes Feld in einem Objekt.

**Einstellungen**

- **Objekt** (Text, Pflicht)
- **Feld** (Text, Pflicht)
- **Wert** (Text)

Kennung `json.setField`

## Listen

### Neue Liste erstellen

Legt eine Liste an, leer oder mit einem Eintrag je Zeile.

**Einstellungen**

- **Einträge (einer je Zeile, optional)** (mehrzeiliger Text)

**Ergebnis**

- `List`: Liste

Kennung `list.create`

### Eintrag hinzufügen

Hängt einen Eintrag ans Ende einer Liste an.

**Einstellungen**

- **Liste** (Text, Pflicht)
- **Eintrag** (Text)

Kennung `list.add`

### Eintrag entfernen

Entfernt einen Eintrag nach seiner Position oder nach seinem Wert.

**Einstellungen**

- **Liste** (Text, Pflicht)
- **Entfernen nach** (Auswahl): Position · Wert; Standard Position
- **Position (ab 0)** (Zahl): Standard `0`; nur bei Entfernen nach = Position
- **Wert** (Text), nur bei Entfernen nach = Wert
- **Alle Vorkommen** (ein oder aus): Standard aus; nur bei Entfernen nach = Wert

Kennung `list.remove`

### Liste leeren

Entfernt alle Einträge, die Liste selbst bleibt bestehen.

**Einstellungen**

- **Liste** (Text, Pflicht)

Kennung `list.clear`

### Liste sortieren

Sortiert eine Liste, bei Objekten nach einem ihrer Felder.

**Einstellungen**

- **Liste** (Text, Pflicht)
- **Nach Feld/Eigenschaft (optional)** (Text)
- **Absteigend** (ein oder aus): Standard aus

Kennung `list.sort`

### Liste mischen

Bringt die Einträge in eine zufällige Reihenfolge.

**Einstellungen**

- **Liste** (Text, Pflicht)

Kennung `list.shuffle`

### Liste umkehren

Dreht die Reihenfolge der Einträge um.

**Einstellungen**

- **Liste** (Text, Pflicht)

Kennung `list.reverse`

### Doppelte Einträge entfernen

Behält jeden Eintrag nur einmal.

**Einstellungen**

- **Liste** (Text, Pflicht)
- **Groß-/Kleinschreibung ignorieren** (ein oder aus): Standard aus

Kennung `list.distinct`

### Listen zusammenführen

Hängt zwei Listen zu einer neuen Liste aneinander.

**Einstellungen**

- **Erste Liste** (Text, Pflicht)
- **Zweite Liste** (Text, Pflicht)

**Ergebnis**

- `OutputList`: Liste

Kennung `list.merge`

### Gemeinsame Einträge finden

Liefert die Einträge, die in beiden Listen vorkommen.

**Einstellungen**

- **Erste Liste** (Text, Pflicht)
- **Zweite Liste** (Text, Pflicht)

**Ergebnis**

- `IntersectionList`: Liste

Kennung `list.common`

### Listen voneinander abziehen

Liefert die Einträge der ersten Liste, die in der zweiten fehlen.

**Einstellungen**

- **Erste Liste** (Text, Pflicht)
- **Zweite Liste** (Text, Pflicht)

**Ergebnis**

- `ListDifference`: Liste

Kennung `list.subtract`

## Datentabellen

### Neue Datentabelle erstellen

Legt eine leere Tabelle mit den genannten Spalten an.

**Einstellungen**

- **Spalten (durch Komma getrennt)** (Text, Pflicht)

**Ergebnis**

- `DataTable`: Tabelle

Kennung `table.create`

### Zeile einfügen

Fügt eine Zeile am Ende oder an einer bestimmten Position ein.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Werte (Liste, Objekt oder einer je Zeile)** (mehrzeiliger Text)
- **An Position (leer = Ende)** (Zahl)

Kennung `table.addRow`

### Zeile löschen

Entfernt eine Zeile aus der Tabelle. Die erste Zeile hat die Nummer 0.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Zeile (ab 0)** (Zahl): Standard `0`

Kennung `table.deleteRow`

### Zelle ändern

Ändert den Wert einer einzelnen Zelle.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Zeile (ab 0)** (Zahl): Standard `0`
- **Spalte (Name oder Nummer)** (Text, Pflicht)
- **Neuer Wert** (Text)

Kennung `table.setCell`

### Spalte einfügen

Ergänzt eine Spalte und füllt sie auf Wunsch mit einem Startwert.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Name** (Text, Pflicht)
- **An Position (leer = Ende)** (Zahl)
- **Startwert** (Text)

Kennung `table.addColumn`

### Spalte löschen

Entfernt eine Spalte mit allen Werten aus der Tabelle.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Spalte (Name oder Nummer)** (Text, Pflicht)

Kennung `table.deleteColumn`

### Spalte als Liste lesen

Liefert alle Werte einer Spalte als Liste.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Spalte (Name oder Nummer)** (Text, Pflicht)

**Ergebnis**

- `ColumnAsList`: Liste

Kennung `table.getColumn`

### In Tabelle suchen oder ersetzen

Sucht einen Text in allen Zellen und ersetzt ihn auf Wunsch.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Suchen nach** (Text, Pflicht)
- **Ganze Zelle** (ein oder aus): Standard aus
- **Groß-/Kleinschreibung ignorieren** (ein oder aus): Standard ein
- **Ersetzen** (ein oder aus): Standard aus
- **Ersetzen durch** (Text), nur bei Ersetzen = ein

**Ergebnis**

- `Matches`: Treffer (Zeile, Spalte)

Kennung `table.find`

### Tabelle filtern

Liefert eine neue Tabelle mit den Zeilen, die eine Bedingung erfüllen.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Spalte (Name oder Nummer)** (Text, Pflicht)
- **Vergleich** (Auswahl): ist gleich · ist nicht gleich · ist größer als · ist größer oder gleich · ist kleiner als · ist kleiner oder gleich · enthält · enthält nicht · beginnt mit · endet mit · ist leer · ist nicht leer · ist wahr · passt auf Regex; Standard ist gleich
- **Wert** (Text), außer bei Vergleich = ist leer oder ist nicht leer oder ist wahr
- **Groß-/Kleinschreibung ignorieren** (ein oder aus): Standard ein

**Ergebnis**

- `FilteredTable`: Tabelle

Kennung `table.filter`

### Tabelle sortieren

Sortiert die Zeilen nach einer Spalte.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Spalte (Name oder Nummer)** (Text, Pflicht)
- **Absteigend** (ein oder aus): Standard aus

Kennung `table.sort`

### Leere Zeilen löschen

Entfernt Zeilen, in denen alle Zellen leer sind.

**Einstellungen**

- **Tabelle** (Text, Pflicht)

Kennung `table.deleteEmpty`

### Doppelte Zeilen löschen

Behält von gleichen Zeilen nur die erste.

**Einstellungen**

- **Tabelle** (Text, Pflicht)

Kennung `table.deleteDuplicates`

### Tabelle leeren

Entfernt alle Zeilen, die Spalten bleiben.

**Einstellungen**

- **Tabelle** (Text, Pflicht)

Kennung `table.clear`

### Tabellen zusammenführen

Hängt die Zeilen zweier Tabellen aneinander.

**Einstellungen**

- **Erste Tabelle** (Text, Pflicht)
- **Zweite Tabelle** (Text, Pflicht)

**Ergebnis**

- `MergedTable`: Tabelle

Kennung `table.merge`

### Tabellen verknüpfen

Verbindet zwei Tabellen über eine gemeinsame Schlüsselspalte, etwa eine Kundennummer.

**Einstellungen**

- **Linke Tabelle** (Text, Pflicht)
- **Rechte Tabelle** (Text, Pflicht)
- **Schlüsselspalte links** (Text, Pflicht)
- **Schlüsselspalte rechts** (Text, Pflicht)
- **Art** (Auswahl): Nur Treffer · Alle linken Zeilen · Alle Zeilen; Standard Nur Treffer

**Ergebnis**

- `JoinedTable`: Tabelle

Kennung `table.join`

### CSV-Text in Tabelle umwandeln

Liest CSV-Text, der schon in einer Variable steht. Für Dateien gibt es „CSV-Datei lesen“.

**Einstellungen**

- **CSV** (mehrzeiliger Text, Pflicht)
- **Trennzeichen** (Auswahl): Automatisch · Semikolon · Komma · Tabulator · Senkrechter Strich; Standard Automatisch
- **Erste Zeile enthält Spaltennamen** (ein oder aus): Standard ein

**Ergebnis**

- `DataTable`: Tabelle

Kennung `table.fromCsv`

### Tabelle in CSV-Text umwandeln

Macht aus einer Tabelle CSV-Text, etwa zum Weitergeben oder Anzeigen.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Trennzeichen** (Auswahl): Automatisch · Semikolon · Komma · Tabulator · Senkrechter Strich; Standard Automatisch
- **Erste Zeile enthält Spaltennamen** (ein oder aus): Standard ein

**Ergebnis**

- `CsvText`: Text

Kennung `table.toText`

## Bedingungen

### Wenn

Führt die Schritte darin nur aus, wenn der Vergleich zutrifft.

**Einstellungen**

- **Erster Wert** (Text)
- **Vergleich** (Auswahl): ist gleich · ist nicht gleich · ist größer als · ist größer oder gleich · ist kleiner als · ist kleiner oder gleich · enthält · enthält nicht · beginnt mit · endet mit · ist leer · ist nicht leer · ist wahr · passt auf Regex; Standard ist gleich
- **Zweiter Wert** (Text), außer bei Vergleich = ist leer oder ist nicht leer oder ist wahr
- **Groß-/Kleinschreibung ignorieren** (ein oder aus): Standard aus; nur bei Vergleich = ist gleich oder ist nicht gleich oder enthält oder enthält nicht oder beginnt mit oder endet mit oder passt auf Regex

Kennung `if.if`

### Sonst wenn

Prüft eine weitere Bedingung, wenn die vorherige nicht zutraf. Steht direkt nach „Wenn“.

**Einstellungen**

- **Erster Wert** (Text)
- **Vergleich** (Auswahl): ist gleich · ist nicht gleich · ist größer als · ist größer oder gleich · ist kleiner als · ist kleiner oder gleich · enthält · enthält nicht · beginnt mit · endet mit · ist leer · ist nicht leer · ist wahr · passt auf Regex; Standard ist gleich
- **Zweiter Wert** (Text), außer bei Vergleich = ist leer oder ist nicht leer oder ist wahr
- **Groß-/Kleinschreibung ignorieren** (ein oder aus): Standard aus; nur bei Vergleich = ist gleich oder ist nicht gleich oder enthält oder enthält nicht oder beginnt mit oder endet mit oder passt auf Regex

Kennung `if.elseif`

### Sonst

Führt die Schritte darin aus, wenn keine Bedingung davor zutraf.

Kennung `if.else`

### Fallunterscheidung

Vergleicht einen Wert mit mehreren Fällen und führt den ersten passenden aus.

**Einstellungen**

- **Zu prüfender Wert** (Text, Pflicht)

Kennung `if.switch`

### Fall

Ein Fall innerhalb der Fallunterscheidung mit eigener Bedingung.

**Einstellungen**

- **Vergleich** (Auswahl): ist gleich · ist nicht gleich · ist größer als · ist größer oder gleich · ist kleiner als · ist kleiner oder gleich · enthält · enthält nicht · beginnt mit · endet mit · ist leer · ist nicht leer · ist wahr · passt auf Regex; Standard ist gleich
- **Wert** (Text), außer bei Vergleich = ist leer oder ist nicht leer oder ist wahr
- **Groß-/Kleinschreibung ignorieren** (ein oder aus): Standard aus

Kennung `if.case`

### Standardfall

Läuft in der Fallunterscheidung, wenn kein Fall gepasst hat.

Kennung `if.default`

## Schleifen

### Schleife mit Zähler

Wiederholt Schritte und zählt dabei von einem Startwert bis zu einem Endwert.

**Einstellungen**

- **Von** (Zahl): Standard `1`
- **Bis** (Zahl): Standard `10`
- **Schrittweite** (Zahl): Standard `1`

**Ergebnis**

- `LoopIndex`: Zähler

Kennung `loop.count`

### Für jeden Eintrag

Wiederholt Schritte für jeden Eintrag einer Liste oder jede Zeile einer Tabelle, etwa für alle Dateien eines Ordners.

**Einstellungen**

- **Liste oder Tabelle** (Text, Pflicht)

**Ergebnis**

- `CurrentItem`: Aktueller Eintrag

Kennung `loop.foreach`

### Solange

Wiederholt Schritte, solange eine Bedingung zutrifft.

**Einstellungen**

- **Erster Wert** (Text)
- **Vergleich** (Auswahl): ist gleich · ist nicht gleich · ist größer als · ist größer oder gleich · ist kleiner als · ist kleiner oder gleich · enthält · enthält nicht · beginnt mit · endet mit · ist leer · ist nicht leer · ist wahr · passt auf Regex; Standard ist gleich
- **Zweiter Wert** (Text), außer bei Vergleich = ist leer oder ist nicht leer oder ist wahr
- **Groß-/Kleinschreibung ignorieren** (ein oder aus): Standard aus; nur bei Vergleich = ist gleich oder ist nicht gleich oder enthält oder enthält nicht oder beginnt mit oder endet mit oder passt auf Regex

Kennung `loop.while`

### Schleife verlassen

Beendet die Schleife sofort und macht dahinter weiter.

Kennung `loop.exit`

### Nächster Durchlauf

Überspringt den Rest dieses Durchlaufs und beginnt den nächsten.

Kennung `loop.next`

## Ablaufsteuerung

### Warten

Hält den Flow für eine feste Zeit an. Besser ist meist eine Warte-Aktion, die auf ein Fenster, Element oder eine Datei achtet.

**Einstellungen**

- **Sekunden** (Zahl): Standard `1`

Kennung `flow.wait`

### Kommentar

Eine Notiz im Flow. Sie wird nicht ausgeführt.

**Einstellungen**

- **Text** (mehrzeiliger Text)

Kennung `flow.comment`

### Bereich

Fasst Schritte unter einem Namen zusammen, damit lange Flows übersichtlich bleiben.

**Einstellungen**

- **Name** (Text)

Kennung `flow.region`

### Subflow ausführen

Führt einen Subflow dieses Flows aus und macht danach hier weiter.

**Einstellungen**

- **Subflow** (Subflow, Pflicht)

Kennung `flow.runSubflow`

### Subflow verlassen

Beendet den aktuellen Subflow und kehrt zum aufrufenden Schritt zurück.

Kennung `flow.exitSubflow`

### Anderen Flow ausführen

Startet einen anderen Flow, übergibt Eingaben und liest seine Ausgaben.

**Einstellungen**

- **Flow** (Flow, Pflicht)
- **Eingaben (Objekt oder Name=Wert je Zeile)** (mehrzeiliger Text)

**Ergebnis**

- `FlowOutputs`: Ausgaben

Kennung `flow.runFlow`

### Sprungmarke

Ein Ziel für „Gehe zu“ und für die Fehlerbehandlung.

**Einstellungen**

- **Name** (Text, Pflicht)

Kennung `flow.label`

### Gehe zu

Springt zu einer Sprungmarke im selben Subflow.

**Einstellungen**

- **Sprungmarke** (Sprungmarke, Pflicht)

Kennung `flow.goto`

### Bei Fehler im Block

Fängt Fehler der Schritte darin ab, wiederholt sie auf Wunsch und entscheidet, wie es weitergeht.

**Einstellungen**

- **Block wiederholen (Anzahl)** (Zahl): Standard `0`
- **Wartezeit vor Wiederholung (s)** (Zahl): Standard `2`
- **Danach** (Auswahl): Hinter dem Block weitermachen · Fehler auslösen · Zu Sprungmarke gehen · Subflow ausführen; Standard Hinter dem Block weitermachen
- **Ziel (Sprungmarke oder Subflow)** (Text, Pflicht), nur bei Danach = Zu Sprungmarke gehen oder Subflow ausführen

**Ergebnis**

- `ErrorMessage`: Fehlermeldung

Kennung `flow.onError`

### Eigenen Fehler auslösen

Bricht mit einer eigenen Meldung ab, zum Beispiel wenn eine Prüfung fehlschlägt.

**Einstellungen**

- **Meldung** (Text, Pflicht)

Kennung `flow.throw`

### Letzten Fehler lesen

Liefert die Meldung des zuletzt aufgetretenen Fehlers.

**Ergebnis**

- `LastError`: Fehler

Kennung `flow.lastError`

### Flow beenden

Beendet den ganzen Flow, erfolgreich oder mit Fehler.

**Einstellungen**

- **Ergebnis** (Auswahl): Erfolgreich · Mit Fehler; Standard Erfolgreich
- **Fehlermeldung** (Text), nur bei Ergebnis = Mit Fehler

Kennung `flow.stop`

### Protokollieren

Schreibt eine Zeile ins Laufprotokoll.

**Einstellungen**

- **Nachricht** (mehrzeiliger Text, Pflicht)
- **Stufe** (Auswahl): Info · Warnung · Fehler; Standard Info

Kennung `flow.log`

### Zugangsdaten lesen

Liest Benutzername und Kennwort aus den gespeicherten Zugangsdaten. Das Kennwort bleibt in Anzeige und Protokoll verdeckt.

**Einstellungen**

- **Zugangsdaten** (Zugangsdaten, Pflicht)

**Ergebnis**

- `UserName`: Benutzername
- `Password`: Kennwort

Kennung `flow.credential`

## Browser

### Browser starten

Startet Edge oder Chrome mit eigenem Profil und öffnet auf Wunsch eine Adresse. Damit beginnt fast jede Web-Automatisierung.

**Einstellungen**

- **Browser** (Auswahl): Microsoft Edge · Google Chrome; Standard Microsoft Edge
- **Adresse** (Text)
- **Maximiert** (ein oder aus): Standard aus
- **Unsichtbar im Hintergrund** (ein oder aus): Standard aus
- **Rückfragen der Seite („Sicher?“)** (Auswahl): Ablehnen · Bestätigen; Standard Ablehnen

**Ergebnis**

- `Browser`: Browser

Kennung `browser.launch`

### Mit laufendem Browser verbinden

Verbindet sich mit einem Browser, den AblaufPilot schon gestartet hat, und wählt einen Tab.

**Einstellungen**

- **Browser** (Auswahl): Microsoft Edge · Google Chrome; Standard Microsoft Edge
- **Tab mit Titel oder Adresse (leer = beliebig)** (Text)
- **Passen mehrere** (Auswahl): Den ersten nehmen · Nur einen neu geöffneten nehmen, den letzten; Standard Den ersten nehmen
- **Rückfragen der Seite („Sicher?“)** (Auswahl): Wie bisher · Ablehnen · Bestätigen; Standard Wie bisher

**Ergebnis**

- `Browser`: Browser

Kennung `browser.attach`

### Webseite öffnen

Öffnet eine Adresse im Tab, lädt neu oder blättert vor und zurück.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Navigation** (Auswahl): Zu Adresse · Zurück · Vorwärts · Neu laden; Standard Zu Adresse
- **Adresse** (Text, Pflicht), nur bei Navigation = Zu Adresse
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `browser.goto`

### Neuen Tab öffnen

Öffnet einen weiteren Tab im selben Browser.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Adresse** (Text)

**Ergebnis**

- `NewTab`: Tab

Kennung `browser.newTab`

### Tab schließen

Schließt nur diesen Tab.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`

Kennung `browser.closeTab`

### Browser schließen

Schließt den Browser mit allen Tabs.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`

Kennung `browser.close`

### Web-Element anklicken

Klickt auf einen Link, Knopf oder ein anderes Element der Webseite.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Klickart** (Auswahl): Linksklick · Doppelklick · Rechtsklick · Mittelklick; Standard Linksklick

Kennung `browser.click`

### Webformular-Feld ausfüllen

Schreibt Text in ein Eingabefeld der Webseite, etwa Suche, Name oder Anmeldung.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Text** (mehrzeiliger Text)
- **Eingabe** (Auswahl): Inhalt ersetzen · Zeichenweise tippen; Standard Inhalt ersetzen

Kennung `browser.fill`

### Taste im Web-Element drücken

Drückt eine Taste, während das Element den Fokus hat, etwa Enter zum Absenden.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Taste, z. B. Enter oder Control+A** (Text): Standard `Enter`

Kennung `browser.keys`

### Web-Element fokussieren

Setzt den Eingabefokus auf ein Element der Webseite.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`

Kennung `browser.focus`

### Maus über Web-Element bewegen

Bewegt den Zeiger über ein Element, damit sich etwa ein Menü öffnet.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`

Kennung `browser.hover`

### Web-Kontrollkästchen setzen

Setzt oder entfernt den Haken in einem Kontrollkästchen der Webseite.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Zustand** (Auswahl): Angehakt · Nicht angehakt; Standard Angehakt

Kennung `browser.check`

### Web-Optionsfeld auswählen

Wählt ein Optionsfeld auf der Webseite aus.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`

Kennung `browser.radio`

### Web-Auswahlliste setzen

Wählt einen Eintrag in einer Auswahlliste der Webseite.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Auswählen nach** (Auswahl): Text · Wert · Position; Standard Text
- **Eintrag (mehrere: Liste)** (Text, Pflicht)

Kennung `browser.select`

### Datei auf Webseite hochladen

Übergibt eine Datei an ein Upload-Feld der Webseite.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Datei (mehrere: Liste)** (Datei, Pflicht)

Kennung `browser.upload`

### Download-Link anklicken

Klickt auf einen Download-Link, wartet auf die Datei und speichert sie im Zielordner.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Zielordner** (Ordner, Pflicht)
- **Wenn die Datei schon da ist** (Auswahl): Überschreiben · Neuen Namen vergeben; Standard Überschreiben

**Ergebnis**

- `DownloadedFile`: Datei

Kennung `browser.download`

### Web-Element auslesen

Liest Text, Feldwert, Attribut oder Zustand eines Elements der Webseite.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Merkmal** (Auswahl): Text · Feldwert · HTML-Attribut · HTML · Angehakt · Vorhanden; Standard Text
- **Attributname** (Text): Standard `href`; nur bei Merkmal = HTML-Attribut

**Ergebnis**

- `AttributeValue`: Wert

Kennung `browser.get`

### Daten von Webseite auslesen

Liest Tabellen und wiederkehrende Einträge einer Webseite in eine Datentabelle, auf Wunsch über mehrere Seiten.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Spalten: Name=Selektor[@Attribut] je Zeile (leer = automatisch)** (mehrzeiliger Text)
- **Selektor für „Nächste Seite“ (optional)** (Text)
- **Höchstens Seiten** (Zahl): Standard `10`
- **Ausgeblendete Zeilen weglassen** (ein oder aus): Standard aus

**Ergebnis**

- `DataFromWebPage`: Daten

Kennung `browser.extract`

### Webseite auslesen

Liest Titel, Adresse, sichtbaren Text oder Quelltext der ganzen Seite.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Merkmal** (Auswahl): Titel · Adresse · Seitentext · Quelltext; Standard Titel

**Ergebnis**

- `WebPageProperty`: Wert

Kennung `browser.details`

### JavaScript auf Webseite ausführen

Führt eigenes JavaScript auf der Seite aus und liefert dessen Ergebnis.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **JavaScript, z. B. () => document.title** (Code): Standard `() => document.title`

**Ergebnis**

- `Result`: Ergebnis

Kennung `browser.js`

### Bildschirmfoto der Webseite

Speichert ein Bild der Seite, des sichtbaren Teils oder eines Elements.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Nur dieses Element (optional)** (UI-Element)
- **Ganze Seite** (ein oder aus): Standard aus
- **Bilddatei (.png)** (Datei zum Speichern, Pflicht)

Kennung `browser.screenshot`

### Webseite als PDF speichern

Speichert die Webseite als PDF-Datei.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **PDF-Datei** (Datei zum Speichern, Pflicht)

Kennung `browser.pdf`

### Wenn Webseite enthält

Führt die Schritte darin aus, wenn die Seite ein Element oder einen Text zeigt oder nicht zeigt.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Prüfen, ob** (Auswahl): Sichtbar ist · Nicht sichtbar ist · Seite Text enthält · Seite Text nicht enthält; Standard Sichtbar ist
- **Web-Element** (UI-Element, Pflicht), nur bei Prüfen, ob = Sichtbar ist oder Nicht sichtbar ist
- **Text** (Text, Pflicht), nur bei Prüfen, ob = Seite Text enthält oder Seite Text nicht enthält

Kennung `browser.if`

### Auf Webseiten-Inhalt warten

Wartet, bis ein Element oder Text auf der Seite erscheint oder verschwindet.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Bis** (Auswahl): Sichtbar ist · Nicht sichtbar ist · Seite Text enthält · Seite Text nicht enthält; Standard Sichtbar ist
- **Web-Element** (UI-Element, Pflicht), nur bei Bis = Sichtbar ist oder Nicht sichtbar ist
- **Text** (Text, Pflicht), nur bei Bis = Seite Text enthält oder Seite Text nicht enthält
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `30`

Kennung `browser.wait`

## Fenster

### Fenster holen

Sucht ein geöffnetes Fenster und merkt es sich als Variable für weitere Schritte.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)
- **In den Vordergrund** (ein oder aus): Standard ein

**Ergebnis**

- `Window`: Fenster

Kennung `window.get`

### Aktives Fenster holen

Liefert das Fenster, das gerade im Vordergrund ist.

**Ergebnis**

- `Window`: Fenster

Kennung `window.active`

### Fenster aktivieren

Holt ein Fenster nach vorn, damit Tasten und Klicks dort ankommen.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)

Kennung `window.focus`

### Fensterzustand setzen

Maximiert, minimiert oder stellt ein Fenster wieder her.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)
- **Zustand** (Auswahl): Wiederherstellen · Maximieren · Minimieren; Standard Wiederherstellen

Kennung `window.state`

### Fenster ein-/ausblenden

Blendet ein Fenster aus oder wieder ein, ohne es zu schließen.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)
- **Zustand** (Auswahl): Einblenden · Ausblenden; Standard Einblenden

Kennung `window.visibility`

### Fenster verschieben

Setzt die linke obere Ecke des Fensters an eine Bildschirmposition.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)
- **X** (Zahl): Standard `0`
- **Y** (Zahl): Standard `0`

Kennung `window.move`

### Fenstergröße ändern

Setzt Breite und Höhe des Fensters in Bildpunkten.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)
- **Breite** (Zahl): Standard `1200`
- **Höhe** (Zahl): Standard `800`

Kennung `window.resize`

### Fenster schließen

Schließt ein Fenster wie ein Klick auf das X. Das Programm kann noch nach dem Speichern fragen.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)

Kennung `window.close`

### Wenn Fenster

Führt die Schritte darin aus, wenn ein Fenster geöffnet, nicht geöffnet oder im Vordergrund ist.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)
- **Prüfen** (Auswahl): Ist geöffnet · Ist nicht geöffnet · Ist im Vordergrund; Standard Ist geöffnet

Kennung `window.if`

### Auf Fenster warten

Wartet, bis ein Fenster erscheint, sich schließt oder nach vorn kommt.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)
- **Bis es** (Auswahl): Ist geöffnet · Ist nicht geöffnet · Ist im Vordergrund; Standard Ist geöffnet
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `30`

Kennung `window.wait`

## UI-Automation

### UI-Element anklicken

Klickt auf ein Element eines Programmfensters. „Auslösen ohne Maus“ lässt den Zeiger stehen.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`
- **Klickart** (Auswahl): Linksklick · Doppelklick · Rechtsklick · Mittelklick · Auslösen ohne Maus; Standard Linksklick

Kennung `ui.click`

### Schaltfläche drücken

Löst eine Schaltfläche in einem Programm aus, möglichst ohne den Mauszeiger zu bewegen.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`

Kennung `ui.press`

### Textfeld ausfüllen

Schreibt Text in ein Eingabefeld eines Programms. An ein Kennwort lässt sich nur mit „Tastatureingabe nachahmen“ etwas anhängen.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`
- **Text** (mehrzeiliger Text)
- **Vorhandener Text** (Auswahl): Ersetzen · Anhängen; Standard Ersetzen
- **Tastatureingabe nachahmen** (ein oder aus): Standard aus

Kennung `ui.setText`

### Element fokussieren

Setzt den Eingabefokus auf ein Element eines Programms.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`

Kennung `ui.focus`

### Kontrollkästchen setzen

Setzt oder entfernt den Haken in einem Kontrollkästchen eines Programms.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`
- **Zustand** (Auswahl): Angehakt · Nicht angehakt; Standard Angehakt

Kennung `ui.check`

### Optionsfeld auswählen

Wählt ein Optionsfeld in einem Programm aus.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`

Kennung `ui.radio`

### Auswahlliste setzen

Wählt einen Eintrag in einer Auswahlliste eines Programms.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`
- **Auswählen nach** (Auswahl): Text · Position; Standard Text
- **Eintrag** (Text, Pflicht)

Kennung `ui.select`

### Registerkarte auswählen

Wechselt in einem Programmfenster zu einer Registerkarte.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`

Kennung `ui.tab`

### Menüeintrag auswählen

Öffnet ein Menü des Fensters und wählt einen Eintrag nach seinem Pfad. Der Anfang eines Eintrags genügt, wenn er eindeutig ist.

**Einstellungen**

- **Fenster (Element, Titel oder %Window%)** (UI-Element, Pflicht)
- **Menüpfad, z. B. Datei > Speichern** (Text, Pflicht)

Kennung `ui.menu`

### Baumknoten auf-/zuklappen

Klappt einen Knoten in einer Baumansicht auf oder zu.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`
- **Aktion** (Auswahl): Aufklappen · Zuklappen; Standard Aufklappen

Kennung `ui.expand`

### Maus über Element bewegen

Bewegt den Zeiger über ein Element, ohne zu klicken.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`

Kennung `ui.hover`

### Element ziehen und ablegen

Zieht ein Element auf ein anderes und lässt es dort los.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`
- **Zielelement** (UI-Element, Pflicht)

Kennung `ui.drag`

### Element auslesen

Liest Text, Name, Zustand oder Position eines Elements in einem Programm.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`
- **Merkmal** (Auswahl): Text oder Wert · Name · Angehakt/ausgewählt · Aktiviert · Vorhanden · Position und Größe; Standard Text oder Wert

**Ergebnis**

- `AttributeValue`: Wert

Kennung `ui.get`

### Ausgewählte Optionen lesen

Liefert die Namen aller angehakten Kästchen und gewählten Optionen in einem Fenster.

**Einstellungen**

- **Fenster oder Bereich** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`

**Ergebnis**

- `Selected`: Namen

Kennung `ui.selected`

### Daten aus Tabelle oder Liste lesen

Liest eine Tabelle oder Liste aus einem Programmfenster in eine Datentabelle, höchstens 10.000 Einträge einer langen Liste.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`

**Ergebnis**

- `DataFromWindow`: Daten

Kennung `ui.extract`

### Bildschirmfoto eines Elements

Speichert ein Bild nur von diesem Element.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `10`
- **Bilddatei (.png)** (Datei zum Speichern, Pflicht)

Kennung `ui.screenshot`

### Wenn Fenster Element enthält

Führt die Schritte darin aus, wenn ein Element vorhanden, aktiviert ist oder einen Text enthält.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Prüfen, ob es** (Auswahl): Vorhanden ist · Nicht vorhanden ist · Aktiviert ist · Text enthält; Standard Vorhanden ist
- **Text** (Text, Pflicht), nur bei Prüfen, ob es = Text enthält

Kennung `ui.if`

### Auf Element warten

Wartet, bis ein Element erscheint, verschwindet, bedienbar ist oder einen Text zeigt.

**Einstellungen**

- **UI-Element** (UI-Element, Pflicht)
- **Bis es** (Auswahl): Vorhanden ist · Nicht vorhanden ist · Aktiviert ist · Text enthält; Standard Vorhanden ist
- **Text** (Text, Pflicht), nur bei Bis es = Text enthält
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `30`

Kennung `ui.wait`

## SAP GUI

### Bei SAP anmelden

Öffnet einen Eintrag aus SAP Logon und meldet sich mit gespeicherten Zugangsdaten an. Damit beginnt fast jeder SAP-Ablauf.

**Einstellungen**

- **Eintrag in SAP Logon** (Text, Pflicht)
- **Zugangsdaten (leer bei Single Sign-on)** (Zugangsdaten)
- **Mandant (leer = Vorgabe)** (Text)
- **Sprache, z. B. DE (leer = Vorgabe)** (Text)
- **Wenn der Benutzer schon angemeldet ist** (Auswahl): Abbrechen · Zusätzlich anmelden; Standard Abbrechen
- **Höchstens warten (s)** (Zahl): Standard `90`

**Ergebnis**

- `SAP`: SAP-Sitzung

Kennung `sap.login`

### Mit laufendem SAP verbinden

Verbindet sich mit einer SAP-Sitzung, die schon offen und angemeldet ist.

**Einstellungen**

- **System oder Eintrag in SAP Logon (leer = beliebig)** (Text)
- **Transaktion (leer = beliebig)** (Text)
- **Höchstens warten (s)** (Zahl): Standard `30`

**Ergebnis**

- `SAP`: SAP-Sitzung

Kennung `sap.attach`

### Neue SAP-Sitzung öffnen

Öffnet eine weitere Sitzung (Modus) desselben SAP-Systems.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **Höchstens warten (s)** (Zahl): Standard `30`

**Ergebnis**

- `NewSAP`: Neue Sitzung

Kennung `sap.newSession`

### SAP-Sitzung schließen

Schließt eine SAP-Sitzung oder meldet sich ganz vom System ab. Ungesicherte Eingaben gehen verloren.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **Schließen** (Auswahl): Nur diese Sitzung · Alle Sitzungen dieses Systems (abmelden); Standard Nur diese Sitzung
- **Höchstens warten (s)** (Zahl): Standard `30`

Kennung `sap.close`

### SAP-Transaktion starten

Startet eine Transaktion über ihren Code, etwa VA03 oder ME23N.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **Transaktionscode, z. B. VA03** (Text, Pflicht)
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.start`

### SAP-Taste drücken

Drückt eine SAP-Taste wie Enter, F8 zum Ausführen oder Strg+S zum Sichern, ohne dass das Fenster vorn sein muss.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **Taste** (Auswahl): Enter · F3 – Zurück · F8 – Ausführen · Strg+S – Sichern · F12 – Abbrechen · Umschalt+F3 – Beenden · F4 – Werte anzeigen · F2 – Auswählen · F1 – Hilfe · F5 · F6 · F7 · F9 · F10 · Strg+F – Suchen · Strg+P – Drucken · Bild auf · Bild ab · Andere (Nummer); Standard Enter
- **Nummer der Taste (VKey)** (Zahl): Standard `0`; nur bei Taste = Andere (Nummer)
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.key`

### SAP-Menü wählen

Wählt einen Eintrag der SAP-Menüleiste nach seinem Pfad.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **Menüpfad, z. B. System > Status** (Text, Pflicht)
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.menu`

### SAP-Feld ausfüllen

Schreibt Text in ein Eingabefeld einer SAP-Maske.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Text** (mehrzeiliger Text)
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.fill`

### SAP-Schaltfläche drücken

Drückt eine Schaltfläche einer SAP-Maske. In Listen löst die Aktion die Zeile aus wie ein Doppelklick.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.press`

### SAP-Auswahlliste setzen

Wählt einen Eintrag in einer Auswahlliste einer SAP-Maske.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Auswählen nach** (Auswahl): Text · Schlüssel; Standard Text
- **Eintrag** (Text, Pflicht)
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.select`

### SAP-Häkchen setzen

Setzt oder entfernt ein Häkchen auf einer SAP-Maske.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Zustand** (Auswahl): Angehakt · Nicht angehakt; Standard Angehakt
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.check`

### SAP-Registerkarte oder Option wählen

Wählt eine Registerkarte oder ein Optionsfeld auf einer SAP-Maske.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.choose`

### Cursor in SAP-Feld setzen

Setzt den Cursor in ein SAP-Feld, etwa vor F4 oder F2.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.focus`

### SAP-Feld auslesen

Liest Text, Schlüssel, Häkchen oder Zustand eines SAP-Felds.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Merkmal** (Auswahl): Text · Schlüssel der Auswahlliste · Angehakt oder gewählt · Änderbar · Kurzinfo · Vorhanden; Standard Text
- **Höchstens warten (s)** (Zahl): Standard `60`

**Ergebnis**

- `SapValue`: Wert

Kennung `sap.get`

### SAP-Tabelle auslesen

Liest eine ALV-Liste, eine Tabelle oder einen Baum aus SAP vollständig in eine Datentabelle, etwa für Excel.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Spaltennamen** (Auswahl): Überschriften · Technische Namen; Standard Überschriften
- **Höchstens Zeilen (0 = alle)** (Zahl): Standard `0`
- **Höchstens warten (s)** (Zahl): Standard `300`

**Ergebnis**

- `SapTable`: Tabelle

Kennung `sap.table`

### Zelle in SAP-Tabelle bedienen

Findet eine Zeile in einer SAP-Tabelle und klickt, markiert, liest oder füllt dort eine Zelle.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Aktion** (Auswahl): Doppelklick · Anklicken · Zeile markieren · Wert eintragen · Knopf in der Zelle drücken · Wert lesen; Standard Doppelklick
- **Zeile suchen nach** (Auswahl): Nummer (ab 0) · Inhalt einer Spalte; Standard Nummer (ab 0)
- **Zeile** (Zahl): Standard `0`; nur bei Zeile suchen nach = Nummer (ab 0)
- **Suchen in Spalte** (Text, Pflicht), nur bei Zeile suchen nach = Inhalt einer Spalte
- **Gesuchter Inhalt** (Text, Pflicht), nur bei Zeile suchen nach = Inhalt einer Spalte
- **Spalte (Überschrift, technischer Name oder Nummer ab 0)** (Text, Pflicht), außer bei Aktion = Zeile markieren
- **Wert (bei Häkchen: ja oder nein)** (Text), nur bei Aktion = Wert eintragen
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

**Ergebnis**

- `SapCell`: Wert

Kennung `sap.cell`

### Knopf in SAP-Symbolleiste drücken

Drückt einen Knopf in der Symbolleiste einer ALV-Liste, auch mit Eintrag in seinem Menü.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Knopf (Text, Kurzinfo oder Kennung)** (Text, Pflicht)
- **Eintrag im Menü des Knopfs (optional)** (Text)
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.toolbar`

### Eintrag im SAP-Baum wählen

Wählt einen Eintrag in einem SAP-Baum nach seinem Pfad und klappt ihn dabei auf.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **SAP-Feld** (UI-Element, Pflicht)
- **Suchen nach** (Auswahl): Pfad · Kennung des Knotens; Standard Pfad
- **Pfad, z. B. Favoriten > Aufträge, oder Kennung** (Text, Pflicht)
- **Aktion** (Auswahl): Doppelklick · Markieren · Aufklappen · Zuklappen · Verknüpfung in der Spalte anklicken · Knopf in der Spalte drücken; Standard Doppelklick
- **Spalte (technischer Name, nur bei Bäumen mit Spalten)** (Text), außer bei Aktion = Aufklappen oder Zuklappen
- **Bei einer Fehlermeldung von SAP abbrechen** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `sap.tree`

### SAP-Meldung lesen

Liest die Meldung in der Statusleiste von SAP, etwa eine neue Belegnummer.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **Höchstens warten (s)** (Zahl): Standard `30`

**Ergebnis**

- `SapMessage`: Meldung
- `SapMessageType`: Art (S, W, E, A, I)
- `SapMessageId`: Nummer, z. B. V1 311

Kennung `sap.status`

### Wenn SAP

Führt die Schritte darin aus, wenn SAP ein Feld, ein Dialogfenster, eine Meldung oder eine Transaktion zeigt.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **Prüfen, ob** (Auswahl): SAP-Feld vorhanden ist · SAP-Feld nicht vorhanden ist · Ein Dialogfenster offen ist · Kein Dialogfenster offen ist · SAP einen Fehler meldet · Meldung Text enthält · Fenstertitel Text enthält · Transaktion Text ist; Standard SAP-Feld vorhanden ist
- **SAP-Feld** (UI-Element, Pflicht), nur bei Prüfen, ob = SAP-Feld vorhanden ist oder SAP-Feld nicht vorhanden ist
- **Text** (Text, Pflicht), nur bei Prüfen, ob = Meldung Text enthält oder Fenstertitel Text enthält oder Transaktion Text ist

Kennung `sap.if`

### Auf SAP warten

Wartet, bis SAP ein Feld, ein Dialogfenster, eine Meldung oder eine Transaktion zeigt.

**Einstellungen**

- **SAP-Sitzung** (Text): Standard `%SAP%`
- **Bis** (Auswahl): SAP-Feld vorhanden ist · SAP-Feld nicht vorhanden ist · Ein Dialogfenster offen ist · Kein Dialogfenster offen ist · SAP einen Fehler meldet · Meldung Text enthält · Fenstertitel Text enthält · Transaktion Text ist; Standard SAP-Feld vorhanden ist
- **SAP-Feld** (UI-Element, Pflicht), nur bei Bis = SAP-Feld vorhanden ist oder SAP-Feld nicht vorhanden ist
- **Text** (Text, Pflicht), nur bei Bis = Meldung Text enthält oder Fenstertitel Text enthält oder Transaktion Text ist
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `60`

Kennung `sap.wait`

## SAP Fiori

### SAP Fiori öffnen und anmelden

Öffnet das Fiori-Launchpad oder eine SAP-App im Browser und meldet sich mit gespeicherten Zugangsdaten an. Damit beginnt fast jeder Fiori-Ablauf.

**Einstellungen**

- **Adresse des Launchpads oder der App** (Text, Pflicht)
- **Zugangsdaten (leer bei Single Sign-on)** (Zugangsdaten)
- **Mandant (leer = Vorgabe)** (Text)
- **Sprache, z. B. DE (leer = Vorgabe)** (Text)
- **Browser** (Auswahl): Microsoft Edge · Google Chrome; Standard Microsoft Edge
- **Unsichtbar im Hintergrund** (ein oder aus): Standard aus
- **Rückfragen der Seite („Sicher?“)** (Auswahl): Ablehnen · Bestätigen; Standard Ablehnen
- **Höchstens warten (s)** (Zahl): Standard `90`

**Ergebnis**

- `Browser`: Browser

Kennung `fiori.login`

### Fiori-App öffnen

Öffnet eine App im Launchpad über den Titel ihrer Kachel oder ihr Ziel, etwa PurchaseOrder-manage.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Titel der Kachel oder Ziel, z. B. PurchaseOrder-manage** (Text, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `fiori.app`

### Fiori-Feld ausfüllen

Schreibt Text in ein Feld einer Fiori-App, das über seine Beschriftung gefunden wird.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Beschriftung oder Web-Element** (UI-Element, Pflicht)
- **Text** (mehrzeiliger Text)
- **Danach** (Auswahl): Feld verlassen · Enter drücken; Standard Feld verlassen
- **Abbrechen, wenn SAP den Wert nicht annimmt** (ein oder aus): Standard ein
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `fiori.fill`

### In Fiori klicken

Klickt in einer Fiori-App auf einen Knopf, Link, Reiter oder Listeneintrag und wartet, bis SAP fertig ist.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Beschriftung oder Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `fiori.press`

### In Fiori-Liste auswählen

Wählt einen oder mehrere Einträge in einer Auswahlliste einer Fiori-App.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Beschriftung oder Web-Element** (UI-Element, Pflicht)
- **Eintrag (mehrere: Liste)** (Text, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `fiori.select`

### Fiori-Häkchen setzen

Schaltet ein Häkchen, einen Schalter oder ein Optionsfeld einer Fiori-App.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Beschriftung oder Web-Element** (UI-Element, Pflicht)
- **Zustand** (Auswahl): An · Aus; Standard An
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `fiori.check`

### Fiori-Feld auslesen

Liest den Inhalt eines Felds einer Fiori-App über seine Beschriftung.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Beschriftung oder Web-Element** (UI-Element, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `60`

**Ergebnis**

- `FioriValue`: Wert

Kennung `fiori.get`

### Fiori-Tabelle auslesen

Liest eine Tabelle oder Liste einer Fiori-App vollständig in eine Datentabelle, auch wenn sie erst beim Blättern nachlädt.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Tabelle als Web-Element (leer = die einzige)** (UI-Element)
- **Höchstens Zeilen** (Zahl): Standard `5000`
- **Höchstens warten (s)** (Zahl): Standard `60`

**Ergebnis**

- `FioriTable`: Tabelle

Kennung `fiori.table`

### Zeile in Fiori-Tabelle bedienen

Sucht eine Zeile in einer Fiori-Tabelle und öffnet oder markiert sie oder drückt einen Knopf darin.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Tabelle als Web-Element (leer = die einzige)** (UI-Element)
- **Zeile, in der steht** (Text, Pflicht)
- **In Spalte (leer = egal)** (Text)
- **Aktion** (Auswahl): Öffnen (anklicken) · Markieren · Knopf in der Zeile drücken; Standard Öffnen (anklicken)
- **Beschriftung des Knopfs** (Text, Pflicht), nur bei Aktion = Knopf in der Zeile drücken
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `fiori.row`

### Fiori-Meldung lesen

Liest die Meldung einer Fiori-App, etwa eine neue Belegnummer oder einen Fehler.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Höchstens warten (s)** (Zahl): Standard `10`

**Ergebnis**

- `MessageText`: Text der Meldung (leer = keine)
- `MessageType`: Art (S, W, E, I)

Kennung `fiori.message`

### Warten, bis Fiori geladen hat

Wartet, bis eine Fiori-App fertig geladen hat und auf Wunsch ein bestimmter Text zu sehen ist.

**Einstellungen**

- **Browser** (Text): Standard `%Browser%`
- **Und dieser Text zu sehen ist (optional)** (Text)
- **Höchstens warten (s)** (Zahl): Standard `60`

Kennung `fiori.wait`

## Maus

### Maus klicken

Klickt an der aktuellen Stelle oder an festen Bildschirmkoordinaten. Zuverlässiger ist „UI-Element anklicken“.

**Einstellungen**

- **Taste** (Auswahl): Links · Rechts · Mitte; Standard Links
- **Art** (Auswahl): Klick · Doppelklick · Drücken · Loslassen; Standard Klick
- **X (leer = aktuelle Position)** (Zahl)
- **Y** (Zahl)

Kennung `mouse.click`

### Maus bewegen

Bewegt den Mauszeiger zu einer Position auf dem Bildschirm oder im Fenster.

**Einstellungen**

- **X** (Zahl): Standard `0`
- **Y** (Zahl): Standard `0`
- **Bezogen auf** (Auswahl): Bildschirm · Aktives Fenster · Aktuelle Position; Standard Bildschirm
- **Fließend bewegen** (ein oder aus): Standard ein

Kennung `mouse.move`

### Mausposition lesen

Liefert die aktuelle Position des Mauszeigers.

**Ergebnis**

- `X`: X
- `Y`: Y

Kennung `mouse.position`

### Mausrad drehen

Dreht das Mausrad, um nach oben, unten oder zur Seite zu blättern.

**Einstellungen**

- **Rasten (negativ = nach unten)** (Zahl): Standard `-3`
- **Waagerecht** (ein oder aus): Standard aus

Kennung `mouse.scroll`

### Mit der Maus ziehen

Drückt die linke Taste, zieht von einem Punkt zum anderen und lässt los.

**Einstellungen**

- **Von X** (Zahl, Pflicht)
- **Von Y** (Zahl, Pflicht)
- **Nach X** (Zahl, Pflicht)
- **Nach Y** (Zahl, Pflicht)

Kennung `mouse.drag`

### Maus auf Bild bewegen

Sucht ein Bild auf dem Bildschirm und bewegt die Maus dorthin, auf Wunsch mit Klick. Hilft, wenn es kein UI-Element gibt.

**Einstellungen**

- **Bild** (Bild, Pflicht)
- **Toleranz (%)** (Zahl): Standard `5`
- **Höchstens suchen (s)** (Zahl): Standard `10`
- **Danach klicken** (Auswahl): Nein · Linksklick · Doppelklick · Rechtsklick; Standard Nein

**Ergebnis**

- `X`: X
- `Y`: Y

Kennung `mouse.toImage`

### Maus auf Text bewegen (OCR)

Sucht per Texterkennung ein Wort auf dem Bildschirm und bewegt die Maus dorthin.

**Einstellungen**

- **Text** (Text, Pflicht)
- **Höchstens suchen (s)** (Zahl): Standard `10`
- **Danach klicken** (Auswahl): Nein · Linksklick · Doppelklick · Rechtsklick; Standard Nein

**Ergebnis**

- `X`: X
- `Y`: Y

Kennung `mouse.toText`

### Auf Mauszustand warten

Wartet, bis sich der Zeiger bewegt oder die Sanduhr erscheint oder verschwindet.

**Einstellungen**

- **Bis der Zeiger** (Auswahl): Sich bewegt · Beschäftigt ist · Bereit ist; Standard Sich bewegt
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `30`

Kennung `mouse.wait`

### Wenn Bild sichtbar

Führt die Schritte darin aus, wenn ein Bild auf dem Bildschirm zu sehen ist oder nicht.

**Einstellungen**

- **Bild** (Bild, Pflicht)
- **Toleranz (%)** (Zahl): Standard `5`
- **Prüfen** (Auswahl): Ist sichtbar · Ist nicht sichtbar; Standard Ist sichtbar

Kennung `mouse.ifImage`

### Auf Bild warten

Wartet, bis ein Bild auf dem Bildschirm erscheint oder verschwindet.

**Einstellungen**

- **Bild** (Bild, Pflicht)
- **Toleranz (%)** (Zahl): Standard `5`
- **Bis es** (Auswahl): Erscheint · Verschwindet; Standard Erscheint
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `30`

Kennung `mouse.waitImage`

## Tastatur

### Tasten senden

Tippt Text und Tastenkombinationen in das aktive Fenster.

**Einstellungen**

- **Text und Tasten, z. B. Hallo{Enter}{Ctrl+S}** (mehrzeiliger Text, Pflicht)
- **Pause zwischen Tasten (ms)** (Zahl): Standard `10`

Kennung `keys.send`

### Taste drücken oder loslassen

Hält eine Taste gedrückt oder lässt sie los, etwa Shift während mehrerer Klicks.

**Einstellungen**

- **Taste(n), z. B. Ctrl+Shift** (Tasten, Pflicht)
- **Aktion** (Auswahl): Drücken und halten · Loslassen; Standard Drücken und halten

Kennung `keys.press`

### Feststelltaste setzen

Schaltet Feststell-, Num- oder Rollen-Taste ein oder aus.

**Einstellungen**

- **Taste** (Auswahl): Feststelltaste · Num · Rollen; Standard Feststelltaste
- **Zustand** (Auswahl): An · Aus; Standard An

Kennung `keys.toggle`

### Auf Tastenkombination warten

Hält den Flow an, bis jemand eine bestimmte Tastenkombination drückt.

**Einstellungen**

- **Tasten, z. B. Ctrl+F9** (Tasten, Pflicht)
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `0`

Kennung `keys.waitShortcut`

### Tastaturlayout lesen

Liefert die Kennung des aktuellen Tastaturlayouts.

**Ergebnis**

- `KeyboardLayoutId`: Layout

Kennung `keys.getLayout`

### Tastaturlayout setzen

Stellt das Tastaturlayout um, etwa auf Deutsch oder Englisch.

**Einstellungen**

- **Layout, z. B. 00000407 (Deutsch)** (Text): Standard `00000407`

Kennung `keys.setLayout`

### Maus und Tastatur sperren

Sperrt Maus und Tastatur, damit niemand den Flow stört, oder gibt sie frei. Windows verlangt dafür Administratorrechte.

**Einstellungen**

- **Eingaben** (Auswahl): Sperren · Freigeben; Standard Sperren

Kennung `keys.block`

## Excel

### Excel-Datei öffnen

Öffnet eine Excel-Datei oder legt eine neue an, auch ohne installiertes Excel. Weitere Excel-Schritte arbeiten mit %Excel%.

**Einstellungen**

- **Mappe** (Auswahl): Vorhandene öffnen · Neue erstellen; Standard Vorhandene öffnen
- **Datei (.xlsx, .xlsm)** (Datei, Pflicht), nur bei Mappe = Vorhandene öffnen
- **Blatt (leer = erstes)** (Text)

**Ergebnis**

- `Excel`: Excel-Mappe

Kennung `excel.open`

### Excel speichern

Speichert die Änderungen in derselben oder einer neuen Datei.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Speichern unter (leer = gleiche Datei)** (Datei zum Speichern)

Kennung `excel.save`

### Excel schließen

Gibt die Mappe frei. Nicht gespeicherte Änderungen gehen verloren, außer „Vorher speichern“ ist an.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Vorher speichern** (ein oder aus): Standard aus

Kennung `excel.close`

### Aus Excel lesen

Liest eine Zelle, einen Bereich oder das ganze benutzte Blatt. Ein Bereich wird zur Tabelle.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Bereich, z. B. B2 oder A1:C10** (Text)
- **Erste Zeile enthält Spaltennamen** (ein oder aus): Standard aus
- **Als formatierten Text** (ein oder aus): Standard aus

**Ergebnis**

- `ExcelData`: Daten

Kennung `excel.read`

### In Excel schreiben

Schreibt einen Wert, eine Liste, Tabelle oder Formel ab einer Zelle ins Blatt.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Wert, Liste, Tabelle oder =Formel** (mehrzeiliger Text)
- **Ab Zelle** (Text): Standard `A1`
- **Spaltennamen mitschreiben (bei Tabellen)** (ein oder aus): Standard aus
- **Zahlen als Zahlen schreiben** (ein oder aus): Standard aus
- **Werte mit „=“ am Anfang als Text schreiben** (ein oder aus): Standard aus

Kennung `excel.write`

### Zeilen in Excel anhängen

Schreibt eine Zeile oder Tabelle unter die letzte benutzte Zeile.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Tabelle, Zeile oder Liste** (Text, Pflicht)
- **Zahlen als Zahlen schreiben** (ein oder aus): Standard aus
- **Werte mit „=“ am Anfang als Text schreiben** (ein oder aus): Standard aus

**Ergebnis**

- `FirstRow`: Erste neue Zeile

Kennung `excel.append`

### Formel aus Excel lesen

Liest die Formel einer Zelle statt ihres Ergebnisses.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Bereich, z. B. B2 oder A1:C10** (Text): Standard `A1`

**Ergebnis**

- `CellFormula`: Formel

Kennung `excel.formula`

### Erste freie Zeile und Spalte

Liefert die erste leere Zeile und Spalte hinter den vorhandenen Daten.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`

**Ergebnis**

- `FirstFreeColumn`: Spalte
- `FirstFreeRow`: Zeile

Kennung `excel.free`

### Erste freie Zeile in Spalte

Liefert die erste leere Zeile in einer bestimmten Spalte.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Spalte (Buchstabe oder Nummer)** (Text): Standard `A`

**Ergebnis**

- `FirstFreeRowOnColumn`: Zeile

Kennung `excel.freeInColumn`

### Leere Zelle finden

Liefert die erste leere Zelle in einem Bereich.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Bereich, z. B. B2 oder A1:C10** (Text): Standard `A1:A1000`

**Ergebnis**

- `EmptyCell`: Zelle

Kennung `excel.emptyCell`

### Spaltenname ermitteln

Macht aus einer Spaltennummer den Buchstaben, etwa 28 zu AB.

**Einstellungen**

- **Spaltennummer** (Zahl): Standard `1`

**Ergebnis**

- `ColumnName`: Name

Kennung `excel.columnName`

### Benutzten Bereich ermitteln

Liefert den Bereich, in dem das Blatt Daten enthält, etwa A1:F200.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`

**Ergebnis**

- `Range`: Bereich

Kennung `excel.used`

### Bereich einer Excel-Tabelle

Liefert den Bereich einer benannten Excel-Tabelle.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Name der Tabelle** (Text, Pflicht)

**Ergebnis**

- `Range`: Bereich

Kennung `excel.tableRange`

### Alle Blätter auflisten

Liefert die Namen aller Blätter als Liste.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`

**Ergebnis**

- `SheetNames`: Namen

Kennung `excel.sheets`

### Aktives Blatt lesen

Liefert Name und Nummer des Blatts, mit dem gerade gearbeitet wird.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`

**Ergebnis**

- `SheetName`: Name
- `SheetIndex`: Nummer

Kennung `excel.activeSheet`

### Blatt wechseln

Wechselt das Blatt, auf das sich die folgenden Schritte beziehen.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Blatt (Name oder Nummer)** (Text, Pflicht)

Kennung `excel.setSheet`

### Blatt hinzufügen

Legt ein neues Blatt in der Mappe an.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Name** (Text, Pflicht)
- **Position** (Auswahl): Am Ende · Am Anfang; Standard Am Ende

Kennung `excel.addSheet`

### Blatt umbenennen

Gibt einem Blatt einen neuen Namen.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Blatt** (Text, Pflicht)
- **Neuer Name** (Text, Pflicht)

Kennung `excel.renameSheet`

### Blatt kopieren

Legt eine Kopie eines Blatts in derselben Mappe an.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Blatt** (Text, Pflicht)
- **Name der Kopie** (Text, Pflicht)

Kennung `excel.copySheet`

### Blatt löschen

Entfernt ein Blatt mit seinem Inhalt aus der Mappe.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Blatt** (Text, Pflicht)

Kennung `excel.deleteSheet`

### Zeile in Excel einfügen

Fügt eine leere Zeile vor der angegebenen Zeile ein.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Vor Zeile** (Zahl): Standard `1`

Kennung `excel.insertRow`

### Zeile in Excel löschen

Entfernt eine ganze Zeile, die folgenden rücken nach.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Zeile** (Zahl): Standard `1`

Kennung `excel.deleteRow`

### Spalte in Excel einfügen

Fügt eine leere Spalte vor der angegebenen Spalte ein.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Spalte (Buchstabe oder Nummer)** (Text): Standard `A`

Kennung `excel.insertColumn`

### Spalte in Excel löschen

Entfernt eine ganze Spalte, die folgenden rücken nach.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Spalte (Buchstabe oder Nummer)** (Text): Standard `A`

Kennung `excel.deleteColumn`

### Zellen in Excel löschen

Entfernt Zellen und schiebt die Nachbarzellen nach. Zum bloßen Leeren gibt es „Zellen in Excel leeren“.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Bereich, z. B. B2 oder A1:C10** (Text, Pflicht)
- **Zellen verschieben** (Auswahl): Nach oben · Nach links; Standard Nach oben

Kennung `excel.deleteCells`

### Zellen in Excel leeren

Leert Inhalt, Formatierung oder beides, ohne Zellen zu verschieben.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Bereich, z. B. B2 oder A1:C10** (Text, Pflicht)
- **Leeren** (Auswahl): Nur Inhalt · Nur Formatierung · Alles; Standard Nur Inhalt

Kennung `excel.clear`

### Zellen in Excel kopieren

Kopiert einen Bereich an eine andere Stelle, auch auf ein anderes Blatt.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Bereich, z. B. B2 oder A1:C10** (Text, Pflicht)
- **Ab Zelle** (Text, Pflicht)
- **Zielblatt (leer = aktives)** (Text)

Kennung `excel.copy`

### Zellen automatisch ausfüllen

Überträgt eine Ausgangszelle auf einen Bereich. Formeln passen sich an. Zahlen zählen je Zelle um 1 hoch, auf Wunsch auch ein Datum um einen Tag, oder alle Zellen bekommen denselben Wert.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Ausgangszelle** (Text, Pflicht)
- **Bereich, z. B. B2 oder A1:C10** (Text, Pflicht)
- **Werte** (Auswahl): Zahlen hochzählen · Überall gleich · Zahlen und Datum hochzählen; Standard Zahlen hochzählen

Kennung `excel.fill`

### In Excel suchen oder ersetzen

Sucht einen Text im Blatt und ersetzt ihn auf Wunsch.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Suchen nach** (Text, Pflicht)
- **Ganze Zelle** (ein oder aus): Standard aus
- **Groß-/Kleinschreibung beachten** (ein oder aus): Standard aus
- **Ersetzen** (ein oder aus): Standard aus
- **Ersetzen durch** (Text), nur bei Ersetzen = ein
- **Werte mit „=“ am Anfang als Text schreiben** (ein oder aus): Standard aus; nur bei Ersetzen = ein
- **Bereich, z. B. B2 oder A1:C10** (Text)

**Ergebnis**

- `Cells`: Gefundene Zellen

Kennung `excel.find`

### Wert nachschlagen (SVERWEIS)

Sucht einen Wert in der ersten Spalte und liefert den Wert aus einer anderen Spalte derselben Zeile, wie SVERWEIS.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Suchwert** (Text, Pflicht)
- **Bereich, z. B. B2 oder A1:C10** (Text)
- **Rückgabe aus Spalte Nr. im Bereich** (Zahl): Standard `2`

**Ergebnis**

- `LookupResult`: Ergebnis
- `Found`: Gefunden

Kennung `excel.lookup`

### Zellen in Excel sortieren

Sortiert die Zeilen eines Bereichs nach einer Spalte.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Bereich, z. B. B2 oder A1:C10** (Text)
- **Nach Spalte Nr. im Bereich** (Zahl): Standard `1`
- **Absteigend** (ein oder aus): Standard aus
- **Erste Zeile ist Überschrift** (ein oder aus): Standard ein

Kennung `excel.sort`

### Zellen in Excel filtern

Setzt einen Filter im Blatt, sodass nur passende Zeilen sichtbar bleiben.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Bereich, z. B. B2 oder A1:C10** (Text)
- **Spalte Nr. im Bereich** (Zahl): Standard `1`
- **Vergleich** (Auswahl): ist gleich · ist nicht gleich · ist größer als · ist kleiner als · enthält · beginnt mit; Standard ist gleich
- **Wert** (Text, Pflicht)

Kennung `excel.filter`

### Filter in Excel aufheben

Hebt den Filter auf und zeigt wieder alle Zeilen.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`

Kennung `excel.clearFilter`

### Zellen formatieren

Setzt Füllfarbe, Schriftfarbe, Fettdruck und Zahlenformat.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Bereich, z. B. B2 oder A1:C10** (Text, Pflicht)
- **Füllfarbe, z. B. #FFF2CC** (Text)
- **Schriftfarbe** (Text)
- **Fett** (ein oder aus): Standard aus
- **Zahlenformat, z. B. #,##0.00** (Text)

Kennung `excel.format`

### Spalten oder Zeilen anpassen

Passt Spaltenbreite oder Zeilenhöhe an, automatisch oder auf ein festes Maß.

**Einstellungen**

- **Excel-Mappe** (Text): Standard `%Excel%`
- **Anpassen** (Auswahl): Spalten · Zeilen; Standard Spalten
- **Größe (leer = automatisch)** (Zahl)
- **Bereich, z. B. B2 oder A1:C10** (Text)

Kennung `excel.resize`

### Excel-Makro ausführen (braucht Excel)

Führt ein Makro einer .xlsm-Datei aus. Nur hierfür muss Excel installiert sein. Stoppst du den Flow, gehen nicht gespeicherte Änderungen verloren.

**Einstellungen**

- **Datei (.xlsm)** (Datei, Pflicht)
- **Makro** (Text, Pflicht)
- **Argumente (eines je Zeile)** (mehrzeiliger Text)
- **Danach speichern** (ein oder aus): Standard ein

**Ergebnis**

- `MacroResult`: Rückgabe

Kennung `excel.macro`

## Dateien

### Wenn Datei vorhanden

Führt die Schritte darin aus, wenn es eine Datei gibt oder nicht gibt.

**Einstellungen**

- **Datei** (Datei, Pflicht)
- **Prüfen** (Auswahl): Ist vorhanden · Ist nicht vorhanden; Standard Ist vorhanden

Kennung `file.if`

### Auf Datei warten

Wartet, bis eine Datei erscheint oder verschwindet.

**Einstellungen**

- **Datei** (Datei, Pflicht)
- **Bis sie** (Auswahl): Vorhanden ist · Gelöscht ist; Standard Vorhanden ist
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `60`

Kennung `file.wait`

### Datei(en) kopieren

Kopiert eine oder mehrere Dateien in einen Ordner. Platzhalter wie *.pdf sind erlaubt.

**Einstellungen**

- **Datei(en), auch *.pdf** (Datei, Pflicht)
- **Zielordner** (Ordner, Pflicht)
- **Wenn Ziel vorhanden** (Auswahl): Überspringen · Überschreiben · Fehler auslösen; Standard Überspringen

**Ergebnis**

- `CopiedFiles`: Dateien

Kennung `file.copy`

### Datei(en) verschieben

Verschiebt eine oder mehrere Dateien in einen anderen Ordner.

**Einstellungen**

- **Datei(en), auch *.pdf** (Datei, Pflicht)
- **Zielordner** (Ordner, Pflicht)
- **Wenn Ziel vorhanden** (Auswahl): Überspringen · Überschreiben · Fehler auslösen; Standard Überspringen

**Ergebnis**

- `MovedFiles`: Dateien

Kennung `file.move`

### Datei(en) löschen

Löscht Dateien, normalerweise in den Papierkorb. „Endgültig“ lässt sich nicht zurücknehmen.

> [!WARNING]
> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.

**Einstellungen**

- **Datei(en), auch *.tmp** (Datei, Pflicht)
- **Löschen** (Auswahl): In den Papierkorb · Endgültig; Standard In den Papierkorb
- **Auch schreibgeschützte löschen** (ein oder aus): Standard aus; nur bei Löschen = Endgültig

Kennung `file.delete`

### Datei(en) umbenennen

Benennt Dateien um: neuer Name, Zusatz, Ersetzung, Datum, Nummer oder andere Endung.

**Einstellungen**

- **Datei(en)** (Datei, Pflicht)
- **Art** (Auswahl): Neuer Name · Text voranstellen · Text anhängen · Text ersetzen · Endung ändern · Datum anhängen · Nummerieren; Standard Neuer Name
- **Text** (Text, Pflicht), außer bei Art = Datum anhängen oder Nummerieren
- **Ersetzen durch** (Text), nur bei Art = Text ersetzen
- **Datumsformat** (Text): Standard `yyyy-MM-dd`; nur bei Art = Datum anhängen
- **Wenn Ziel vorhanden** (Auswahl): Überspringen · Überschreiben · Fehler auslösen; Standard Überspringen

**Ergebnis**

- `RenamedFiles`: Dateien

Kennung `file.rename`

### Text aus Datei lesen

Liest den Inhalt einer Textdatei, als ein Text oder Zeile für Zeile.

**Einstellungen**

- **Datei** (Datei, Pflicht)
- **Als** (Auswahl): Ein Text · Liste (je Zeile); Standard Ein Text
- **Kodierung** (Auswahl): Automatisch · UTF-8 · UTF-8 mit BOM · UTF-16 · Westeuropäisch · ASCII; Standard Automatisch

**Ergebnis**

- `FileContents`: Inhalt

Kennung `file.read`

### Text in Datei schreiben

Schreibt Text in eine Datei oder hängt ihn an. Fehlt sie, wird sie angelegt.

**Einstellungen**

- **Datei** (Datei zum Speichern, Pflicht)
- **Text** (mehrzeiliger Text)
- **Zeilenumbruch anhängen** (ein oder aus): Standard ein
- **Wenn vorhanden** (Auswahl): Überschreiben · Anhängen; Standard Überschreiben
- **Kodierung** (Auswahl): UTF-8 · UTF-8 mit BOM · UTF-16 · Westeuropäisch · ASCII; Standard UTF-8

Kennung `file.write`

### CSV-Datei lesen

Liest eine CSV-Datei in eine Tabelle und erkennt das Trennzeichen selbst.

**Einstellungen**

- **Datei** (Datei, Pflicht)
- **Trennzeichen** (Auswahl): Automatisch · Semikolon · Komma · Tabulator · Senkrechter Strich; Standard Automatisch
- **Erste Zeile enthält Spaltennamen** (ein oder aus): Standard ein
- **Kodierung** (Auswahl): Automatisch · UTF-8 · UTF-8 mit BOM · UTF-16 · Westeuropäisch · ASCII; Standard Automatisch

**Ergebnis**

- `CSVTable`: Tabelle

Kennung `file.readCsv`

### CSV-Datei schreiben

Schreibt eine Tabelle als CSV-Datei, die auch Excel richtig öffnet.

**Einstellungen**

- **Tabelle** (Text, Pflicht)
- **Datei** (Datei zum Speichern, Pflicht)
- **Trennzeichen** (Auswahl): Automatisch · Semikolon · Komma · Tabulator · Senkrechter Strich; Standard Automatisch
- **Erste Zeile enthält Spaltennamen** (ein oder aus): Standard ein
- **Wenn vorhanden** (Auswahl): Überschreiben · Anhängen (ohne Kopfzeile); Standard Überschreiben
- **Kodierung** (Auswahl): UTF-8 mit BOM (für Excel) · UTF-8 · UTF-8 mit BOM · UTF-16 · Westeuropäisch · ASCII; Standard UTF-8 mit BOM (für Excel)

Kennung `file.writeCsv`

### Datei-Informationen lesen

Liefert Größe, Datum, Name und Pfadteile einer Datei.

**Einstellungen**

- **Datei** (Datei, Pflicht)

**Ergebnis**

- `File`: Datei

Kennung `file.info`

### Teil des Dateipfads lesen

Zerlegt einen Pfad in Ordner, Dateiname und Endung, ohne dass es die Datei geben muss.

**Einstellungen**

- **Pfad** (Text, Pflicht)

**Ergebnis**

- `RootPath`: Laufwerk
- `Directory`: Ordner
- `FileName`: Dateiname
- `FileNameNoExtension`: Name ohne Endung
- `FileExtension`: Endung

Kennung `file.pathPart`

### Temporäre Datei erstellen

Legt eine leere Datei mit eindeutigem Namen im temporären Ordner an.

**Ergebnis**

- `TempFile`: Datei

Kennung `file.temp`

### Datei in Base64 umwandeln

Liest eine Datei als Base64-Text, etwa für einen Webdienst.

**Einstellungen**

- **Datei** (Datei, Pflicht)

**Ergebnis**

- `Base64Text`: Base64

Kennung `file.toBase64`

### Base64 in Datei umwandeln

Speichert Base64-Text wieder als Datei.

**Einstellungen**

- **Base64** (mehrzeiliger Text, Pflicht)
- **Datei** (Datei zum Speichern, Pflicht)
- **Wenn Ziel vorhanden** (Auswahl): Überspringen · Überschreiben · Fehler auslösen; Standard Überspringen

Kennung `file.fromBase64`

### Datei als Binärdaten lesen

Liest den rohen Inhalt einer Datei in eine Variable.

**Einstellungen**

- **Datei** (Datei, Pflicht)

**Ergebnis**

- `BinaryData`: Binärdaten

Kennung `file.toBinary`

### Binärdaten in Datei schreiben

Schreibt rohe Daten aus einer Variable in eine Datei.

**Einstellungen**

- **Binärdaten** (Text, Pflicht)
- **Datei** (Datei zum Speichern, Pflicht)
- **Wenn Ziel vorhanden** (Auswahl): Überspringen · Überschreiben · Fehler auslösen; Standard Überspringen

Kennung `file.fromBinary`

## Ordner

### Wenn Ordner vorhanden

Führt die Schritte darin aus, wenn es einen Ordner gibt oder nicht gibt.

**Einstellungen**

- **Ordner** (Ordner, Pflicht)
- **Prüfen** (Auswahl): Ist vorhanden · Ist nicht vorhanden; Standard Ist vorhanden

Kennung `folder.if`

### Dateien im Ordner auflisten

Liefert die Dateien eines Ordners als Liste, gefiltert und sortiert. Danach passt „Für jeden Eintrag“.

**Einstellungen**

- **Ordner** (Ordner, Pflicht)
- **Filter (mehrere mit ;)** (Text): Standard `*`
- **Mit Unterordnern** (ein oder aus): Standard aus
- **Sortieren nach** (Auswahl): Name · Änderungsdatum · Erstelldatum · Größe; Standard Name
- **Absteigend** (ein oder aus): Standard aus

**Ergebnis**

- `Files`: Dateien

Kennung `folder.files`

### Unterordner auflisten

Liefert die Unterordner eines Ordners als Liste.

**Einstellungen**

- **Ordner** (Ordner, Pflicht)
- **Filter (mehrere mit ;)** (Text): Standard `*`
- **Mit Unterordnern** (ein oder aus): Standard aus
- **Sortieren nach** (Auswahl): Name · Änderungsdatum · Erstelldatum · Größe; Standard Name
- **Absteigend** (ein oder aus): Standard aus

**Ergebnis**

- `Folders`: Ordner

Kennung `folder.folders`

### Ordner erstellen

Legt einen neuen Ordner an, auch mehrere Ebenen wie 2027\Januar. Fehlt der übergeordnete Ordner, entsteht er mit.

**Einstellungen**

- **Übergeordneter Ordner** (Ordner, Pflicht)
- **Name** (Text, Pflicht)

**Ergebnis**

- `NewFolder`: Ordner

Kennung `folder.create`

### Ordner löschen

Löscht einen Ordner mit Inhalt, normalerweise in den Papierkorb. „Endgültig“ lässt sich nicht zurücknehmen.

> [!WARNING]
> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.

**Einstellungen**

- **Ordner** (Ordner, Pflicht)
- **Löschen** (Auswahl): In den Papierkorb · Endgültig; Standard In den Papierkorb
- **Auch schreibgeschützte löschen** (ein oder aus): Standard aus; nur bei Löschen = Endgültig

Kennung `folder.delete`

### Ordner leeren

Löscht alles in einem Ordner endgültig, der Ordner selbst bleibt.

> [!WARNING]
> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.

**Einstellungen**

- **Ordner** (Ordner, Pflicht)
- **Auch schreibgeschützte löschen** (ein oder aus): Standard aus

Kennung `folder.empty`

### Ordner kopieren

Kopiert einen Ordner mit Inhalt an einen anderen Ort.

**Einstellungen**

- **Ordner** (Ordner, Pflicht)
- **Zielordner** (Ordner, Pflicht)
- **Wenn Ziel vorhanden** (Auswahl): Überspringen · Überschreiben · Fehler auslösen; Standard Überspringen

**Ergebnis**

- `CopiedFolder`: Ordner

Kennung `folder.copy`

### Ordner verschieben

Verschiebt einen Ordner mit Inhalt an einen anderen Ort.

**Einstellungen**

- **Ordner** (Ordner, Pflicht)
- **Zielordner** (Ordner, Pflicht)
- **Wenn Ziel vorhanden** (Auswahl): Überspringen · Überschreiben · Fehler auslösen; Standard Überspringen

**Ergebnis**

- `MovedFolder`: Ordner

Kennung `folder.move`

### Ordner umbenennen

Gibt einem Ordner einen neuen Namen.

**Einstellungen**

- **Ordner** (Ordner, Pflicht)
- **Neuer Name** (Text, Pflicht)

**Ergebnis**

- `RenamedFolder`: Ordner

Kennung `folder.rename`

### Besonderen Ordner ermitteln

Liefert den Pfad eines bekannten Ordners wie Desktop, Dokumente oder Downloads.

**Einstellungen**

- **Ordner** (Auswahl): Desktop · Dokumente · Downloads · Bilder · Musik · Videos · Benutzerordner · AppData (Roaming) · AppData (Local) · Programme · Autostart · Temporär · Ordner dieses Flows; Standard Desktop

**Ergebnis**

- `SpecialFolderPath`: Pfad

Kennung `folder.special`

## Komprimierung

### ZIP-Archiv erstellen

Packt Dateien oder Ordner in ein ZIP-Archiv.

**Einstellungen**

- **Dateien oder Ordner (einer je Zeile)** (Datei, Pflicht)
- **ZIP-Datei** (Datei zum Speichern, Pflicht)
- **Komprimierung** (Auswahl): Normal · Am kleinsten · Am schnellsten · Keine; Standard Normal

**Ergebnis**

- `ZipFile`: ZIP-Datei

Kennung `zip.create`

### ZIP-Archiv entpacken

Entpackt ein ZIP-Archiv in einen Ordner. Vorhandene Dateien bleiben, wenn du das Überschreiben nicht einschaltest. Archive mit Kennwort gehen nicht.

**Einstellungen**

- **ZIP-Datei** (Datei, Pflicht)
- **Zielordner** (Ordner, Pflicht)
- **Vorhandene überschreiben** (ein oder aus): Standard aus

Kennung `zip.extract`

## Text

### Zeile anhängen

Hängt eine neue Zeile an einen Text an.

**Einstellungen**

- **Text** (mehrzeiliger Text)
- **Neue Zeile** (Text)

**Ergebnis**

- `Result`: Text

Kennung `text.append`

### Teiltext lesen

Schneidet ab einer Position eine Anzahl Zeichen heraus.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Ab Position (ab 0)** (Zahl): Standard `0`
- **Länge (leer = bis Ende)** (Zahl)

**Ergebnis**

- `Subtext`: Teiltext

Kennung `text.sub`

### Text zuschneiden

Holt den Text zwischen, vor oder nach bestimmten Wörtern heraus, etwa den Betrag hinter „Summe:“.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Bereich** (Auswahl): Zwischen zwei Markierungen · Vor der Markierung · Nach der Markierung; Standard Zwischen zwei Markierungen
- **Startmarkierung** (Text, Pflicht), nur bei Bereich = Zwischen zwei Markierungen oder Nach der Markierung
- **Endmarkierung** (Text, Pflicht), nur bei Bereich = Zwischen zwei Markierungen oder Vor der Markierung

**Ergebnis**

- `CroppedText`: Text
- `IsFlagFound`: Gefunden

Kennung `text.crop`

### Text auffüllen

Füllt einen Text links oder rechts auf eine feste Länge auf, etwa 7 zu 0007.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Seite** (Auswahl): Links · Rechts; Standard Links
- **Zeichen** (Text): Standard `0`
- **Gesamtlänge** (Zahl): Standard `10`

**Ergebnis**

- `PaddedText`: Text

Kennung `text.pad`

### Leerzeichen entfernen

Entfernt Leerzeichen und Zeilenumbrüche am Rand eines Textes.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Wo** (Auswahl): Beidseitig · Am Anfang · Am Ende; Standard Beidseitig

**Ergebnis**

- `TrimmedText`: Text

Kennung `text.trim`

### Text umkehren

Dreht die Reihenfolge der Zeichen um.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)

**Ergebnis**

- `ReversedText`: Text

Kennung `text.reverse`

### Groß-/Kleinschreibung ändern

Wandelt in Groß- oder Kleinbuchstaben oder große Anfangsbuchstaben um.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **In** (Auswahl): GROSSBUCHSTABEN · kleinbuchstaben · Jedes Wort Groß · Satzanfang groß; Standard GROSSBUCHSTABEN

**Ergebnis**

- `TextWithNewCase`: Text

Kennung `text.case`

### Text in Zahl umwandeln

Macht aus Text wie 1.234,56 eine Zahl, mit der man rechnen kann.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Schreibweise** (Auswahl): Deutsch (1.234,56) · Englisch (1,234.56) · Neutral (1234.56); Standard Deutsch (1.234,56)

**Ergebnis**

- `TextAsNumber`: Zahl

Kennung `text.toNumber`

### Zahl in Text umwandeln

Schreibt eine Zahl mit festen Nachkommastellen und Trennzeichen.

**Einstellungen**

- **Zahl** (Zahl, Pflicht)
- **Nachkommastellen** (Zahl): Standard `2`
- **Tausendertrennzeichen** (ein oder aus): Standard ein; nur bei Schreibweise = Deutsch (1.234,56) oder Englisch (1,234.56)
- **Schreibweise** (Auswahl): Deutsch (1.234,56) · Englisch (1,234.56) · Neutral (1234.56); Standard Deutsch (1.234,56)

**Ergebnis**

- `FormattedNumber`: Text

Kennung `text.fromNumber`

### Text in Datum umwandeln

Macht aus Text ein Datum, mit dem man rechnen kann.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Format (leer = automatisch)** (Text)

**Ergebnis**

- `TextAsDateTime`: Datum

Kennung `text.toDate`

### Datum in Text umwandeln

Schreibt ein Datum in einem bestimmten Format, etwa yyyy-MM-dd für Dateinamen.

**Einstellungen**

- **Datum** (Text, Pflicht)
- **Format** (Text): Standard `dd.MM.yyyy HH:mm`

**Ergebnis**

- `FormattedDateTime`: Text

Kennung `text.fromDate`

### Zufallstext erzeugen

Erzeugt eine zufällige Zeichenfolge aus den gewählten Zeichenarten.

**Einstellungen**

- **Länge** (Zahl): Standard `12`
- **Großbuchstaben** (ein oder aus): Standard ein
- **Kleinbuchstaben** (ein oder aus): Standard ein
- **Ziffern** (ein oder aus): Standard ein
- **Sonderzeichen** (ein oder aus): Standard aus

**Ergebnis**

- `RandomText`: Text

Kennung `text.random`

### Liste zu Text verbinden

Verbindet die Einträge einer Liste zu einem Text mit Trennzeichen.

**Einstellungen**

- **Liste** (Text, Pflicht)
- **Trennzeichen** (Auswahl): Neue Zeile · Leerzeichen · Tabulator · Komma · Semikolon · Ohne · Eigenes; Standard Neue Zeile
- **Eigenes Trennzeichen** (Text, Pflicht), nur bei Trennzeichen = Eigenes

**Ergebnis**

- `JoinedText`: Text

Kennung `text.join`

### Text aufteilen

Zerlegt einen Text an einem Trennzeichen in eine Liste, etwa in Zeilen.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Trennzeichen** (Auswahl): Neue Zeile · Leerzeichen · Tabulator · Komma · Semikolon · Ohne · Eigenes; Standard Neue Zeile
- **Eigenes Trennzeichen** (Text, Pflicht), nur bei Trennzeichen = Eigenes
- **Trennzeichen ist Regex** (ein oder aus): Standard aus; nur bei Trennzeichen = Eigenes
- **Leere Teile weglassen** (ein oder aus): Standard aus

**Ergebnis**

- `TextList`: Liste

Kennung `text.split`

### Text durchsuchen

Sucht einen Text oder ein Muster und liefert Fundstelle und Treffer.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Suchen nach** (Text, Pflicht)
- **Regulärer Ausdruck** (ein oder aus): Standard aus
- **Groß-/Kleinschreibung ignorieren** (ein oder aus): Standard aus

**Ergebnis**

- `Position`: Erste Position (-1 = keine)
- `Match`: Erster Treffer
- `Matches`: Alle Treffer

Kennung `text.parse`

### Text ersetzen

Ersetzt alle Vorkommen eines Textes oder Musters.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Suchen nach** (Text, Pflicht)
- **Ersetzen durch** (Text)
- **Regulärer Ausdruck** (ein oder aus): Standard aus
- **Groß-/Kleinschreibung ignorieren** (ein oder aus): Standard aus

**Ergebnis**

- `Replaced`: Text

Kennung `text.replace`

### Text für Regex maskieren

Bereitet einen Text so vor, dass er in einem regulären Ausdruck wörtlich gilt.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)

**Ergebnis**

- `EscapedText`: Text

Kennung `text.escapeRegex`

### Muster im Text erkennen

Findet E-Mail-Adressen, Webadressen, Telefonnummern, Datumsangaben, Zahlen oder IBANs in einem Text.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Muster** (Auswahl): E-Mail-Adressen · Webadressen · Telefonnummern · Datumsangaben · Zahlen · IBAN; Standard E-Mail-Adressen

**Ergebnis**

- `Entities`: Treffer

Kennung `text.entities`

### HTML oder URL kodieren/dekodieren

Wandelt Sonderzeichen für HTML oder Webadressen um und zurück.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Umwandlung** (Auswahl): HTML kodieren · HTML dekodieren · URL kodieren · URL dekodieren; Standard HTML kodieren

**Ergebnis**

- `Result`: Text

Kennung `text.html`

## Datum und Uhrzeit

### Aktuelles Datum lesen

Liefert das heutige Datum, auf Wunsch mit Uhrzeit und in einer anderen Zeitzone.

**Einstellungen**

- **Inhalt** (Auswahl): Datum und Uhrzeit · Nur Datum; Standard Datum und Uhrzeit
- **Zeitzone (leer = diese)** (Text)

**Ergebnis**

- `CurrentDateTime`: Datum

Kennung `date.now`

### Zu Datum addieren

Zählt Tage, Stunden, Monate oder andere Einheiten zu einem Datum dazu.

**Einstellungen**

- **Datum** (Text, Pflicht)
- **Menge (negativ = zurück)** (Zahl): Standard `1`
- **Einheit** (Auswahl): Tage · Sekunden · Minuten · Stunden · Monate · Jahre; Standard Tage

**Ergebnis**

- `ResultedDate`: Datum

Kennung `date.add`

### Datumsabstand berechnen

Berechnet, wie viele Tage, Stunden, Minuten oder Sekunden zwischen zwei Daten liegen.

**Einstellungen**

- **Datum** (Text, Pflicht)
- **Abziehen** (Text, Pflicht)
- **In** (Auswahl): Tage · Sekunden · Minuten · Stunden; Standard Tage

**Ergebnis**

- `TimeDifference`: Abstand

Kennung `date.subtract`

## Kryptografie

### Text verschlüsseln (AES)

Verschlüsselt einen Text mit einem Kennwort.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)
- **Kennwort** (Text, Pflicht)

**Ergebnis**

- `EncryptedText`: Verschlüsselt (Base64)

Kennung `crypto.encrypt`

### Text entschlüsseln (AES)

Macht einen mit AblaufPilot verschlüsselten Text wieder lesbar.

**Einstellungen**

- **Verschlüsselter Text (Base64)** (mehrzeiliger Text, Pflicht)
- **Kennwort** (Text, Pflicht)

**Ergebnis**

- `DecryptedText`: Text

Kennung `crypto.decrypt`

### Datei verschlüsseln (AES)

Legt eine mit Kennwort verschlüsselte Kopie einer Datei an.

**Einstellungen**

- **Datei** (Datei, Pflicht)
- **Zieldatei** (Datei zum Speichern, Pflicht)
- **Kennwort** (Text, Pflicht)

Kennung `crypto.encryptFile`

### Datei entschlüsseln (AES)

Entschlüsselt eine mit AblaufPilot verschlüsselte Datei.

**Einstellungen**

- **Datei** (Datei, Pflicht)
- **Zieldatei** (Datei zum Speichern, Pflicht)
- **Kennwort** (Text, Pflicht)

Kennung `crypto.decryptFile`

### Prüfsumme von Text

Berechnet eine Prüfsumme, mit der sich Änderungen an einem Text erkennen lassen.

**Einstellungen**

- **Text** (mehrzeiliger Text)
- **Verfahren** (Auswahl): SHA256 · SHA384 · SHA512 · SHA1 (unsicher) · MD5 (unsicher); Standard SHA256

**Ergebnis**

- `HashedText`: Prüfsumme

Kennung `crypto.hash`

### Prüfsumme einer Datei

Berechnet die Prüfsumme einer Datei, etwa zum Vergleich nach einem Download.

**Einstellungen**

- **Datei** (Datei, Pflicht)
- **Verfahren** (Auswahl): SHA256 · SHA384 · SHA512 · SHA1 (unsicher) · MD5 (unsicher); Standard SHA256

**Ergebnis**

- `HashedText`: Prüfsumme

Kennung `crypto.hashFile`

### Text mit Schlüssel signieren (HMAC)

Berechnet eine Signatur aus Text und geheimem Schlüssel, wie sie manche Webdienste verlangen.

**Einstellungen**

- **Text** (mehrzeiliger Text)
- **Schlüssel** (Text, Pflicht)
- **Verfahren** (Auswahl): SHA256 · SHA384 · SHA512 · SHA1 (unsicher) · MD5 (unsicher); Standard SHA256

**Ergebnis**

- `HashedText`: Signatur

Kennung `crypto.hmac`

### Datei mit Schlüssel signieren (HMAC)

Berechnet eine Signatur aus Datei und geheimem Schlüssel.

**Einstellungen**

- **Datei** (Datei, Pflicht)
- **Schlüssel** (Text, Pflicht)
- **Verfahren** (Auswahl): SHA256 · SHA384 · SHA512 · SHA1 (unsicher) · MD5 (unsicher); Standard SHA256

**Ergebnis**

- `HashedText`: Signatur

Kennung `crypto.hmacFile`

## XML

### XML aus Datei lesen

Liest eine XML-Datei als Dokument für weitere XML-Schritte.

**Einstellungen**

- **Datei** (Datei, Pflicht)

**Ergebnis**

- `XmlDocument`: Dokument

Kennung `xml.read`

### XML in Datei schreiben

Speichert ein XML-Dokument als Datei.

**Einstellungen**

- **XML-Dokument** (Text, Pflicht)
- **Datei** (Datei zum Speichern, Pflicht)

Kennung `xml.write`

### XPath ausführen

Liefert alle Stellen, auf die ein XPath-Ausdruck passt.

**Einstellungen**

- **XML-Dokument** (Text, Pflicht)
- **XPath** (Text, Pflicht)

**Ergebnis**

- `XPathResults`: Ergebnis

Kennung `xml.xpath`

### Elementwert lesen

Liest den Inhalt eines XML-Elements.

**Einstellungen**

- **XML-Dokument** (Text, Pflicht)
- **XPath** (Text, Pflicht)

**Ergebnis**

- `XmlElementValue`: Wert

Kennung `xml.getValue`

### Attribut lesen

Liest ein Attribut eines XML-Elements.

**Einstellungen**

- **XML-Dokument** (Text, Pflicht)
- **XPath** (Text, Pflicht)
- **Attribut** (Text, Pflicht)

**Ergebnis**

- `XmlAttributeValue`: Wert

Kennung `xml.getAttribute`

### Elementwert setzen

Ändert den Inhalt eines XML-Elements.

**Einstellungen**

- **XML-Dokument** (Text, Pflicht)
- **XPath** (Text, Pflicht)
- **Wert** (Text)

**Ergebnis**

- `XmlDocument`: Dokument

Kennung `xml.setValue`

### Attribut setzen

Setzt oder ergänzt ein Attribut eines XML-Elements.

**Einstellungen**

- **XML-Dokument** (Text, Pflicht)
- **XPath** (Text, Pflicht)
- **Attribut** (Text, Pflicht)
- **Wert** (Text)

**Ergebnis**

- `XmlDocument`: Dokument

Kennung `xml.setAttribute`

### Attribut entfernen

Entfernt ein Attribut eines XML-Elements.

**Einstellungen**

- **XML-Dokument** (Text, Pflicht)
- **XPath** (Text, Pflicht)
- **Attribut** (Text, Pflicht)

**Ergebnis**

- `XmlDocument`: Dokument

Kennung `xml.removeAttribute`

### Element einfügen

Fügt ein neues Element in das gefundene Element ein.

**Einstellungen**

- **XML-Dokument** (Text, Pflicht)
- **XPath** (Text, Pflicht)
- **Neues Element (XML)** (mehrzeiliger Text, Pflicht)

**Ergebnis**

- `XmlDocument`: Dokument

Kennung `xml.insert`

### Element entfernen

Entfernt ein Element mit seinem Inhalt aus dem Dokument.

**Einstellungen**

- **XML-Dokument** (Text, Pflicht)
- **XPath** (Text, Pflicht)

**Ergebnis**

- `XmlDocument`: Dokument

Kennung `xml.remove`

## PDF

### Text aus PDF lesen

Liest den Text einer PDF-Datei. Gescannte Seiten ohne Textebene brauchen „Text per OCR lesen“.

**Einstellungen**

- **PDF-Datei** (Datei, Pflicht)
- **Seiten, z. B. 1-3, 5 (leer = alle)** (Text)
- **Kennwort (optional)** (Text)

**Ergebnis**

- `ExtractedPDFText`: Text

Kennung `pdf.text`

### Tabellen aus PDF lesen

Erkennt Tabellen in einer PDF-Datei und liefert sie als Datentabellen.

**Einstellungen**

- **PDF-Datei** (Datei, Pflicht)
- **Seiten, z. B. 1-3, 5 (leer = alle)** (Text)
- **Kennwort (optional)** (Text)
- **Erste Zeile enthält Spaltennamen** (ein oder aus): Standard ein

**Ergebnis**

- `ExtractedPDFTables`: Tabellen

Kennung `pdf.tables`

### Bilder aus PDF entnehmen

Speichert die Bilder aus einer PDF-Datei in einen Ordner.

**Einstellungen**

- **PDF-Datei** (Datei, Pflicht)
- **Seiten, z. B. 1-3, 5 (leer = alle)** (Text)
- **Kennwort (optional)** (Text)
- **Zielordner** (Ordner, Pflicht)
- **Namensanfang** (Text): Standard `Bild`

**Ergebnis**

- `Images`: Bilddateien

Kennung `pdf.images`

### Seiten in neues PDF übernehmen

Übernimmt ausgewählte Seiten in eine neue PDF-Datei.

**Einstellungen**

- **PDF-Datei** (Datei, Pflicht)
- **Seiten, z. B. 1-3, 5 (leer = alle)** (Text)
- **Kennwort (optional)** (Text)
- **Neue PDF-Datei** (Datei zum Speichern, Pflicht)

Kennung `pdf.extract`

### PDFs zusammenfügen

Fügt mehrere PDF-Dateien in der angegebenen Reihenfolge zu einer zusammen.

**Einstellungen**

- **PDF-Dateien (Liste oder eine je Zeile)** (mehrzeiliger Text, Pflicht)
- **Neue PDF-Datei** (Datei zum Speichern, Pflicht)
- **Kennwort für geschützte PDFs (optional)** (Text)

Kennung `pdf.merge`

## Texterkennung (OCR)

### Text per OCR lesen

Erkennt Text in einem Bild oder auf dem Bildschirm mit der Texterkennung von Windows.

**Einstellungen**

- **Quelle** (Auswahl): Ganzer Bildschirm · Aktives Fenster · Bildschirmbereich · Bilddatei; Standard Ganzer Bildschirm
- **Bereich: X, Y, Breite, Höhe** (Text, Pflicht), nur bei Quelle = Bildschirmbereich
- **Sprache, z. B. de-DE (leer = Windows)** (Text)
- **Bilddatei** (Bild, Pflicht), nur bei Quelle = Bilddatei

**Ergebnis**

- `OcrText`: Text

Kennung `ocr.text`

### Wenn Text auf dem Bildschirm

Führt die Schritte darin aus, wenn ein Text auf dem Bildschirm zu lesen ist oder nicht.

**Einstellungen**

- **Text** (Text, Pflicht)
- **Prüfen, ob er** (Auswahl): Vorhanden ist · Nicht vorhanden ist; Standard Vorhanden ist
- **Quelle** (Auswahl): Ganzer Bildschirm · Aktives Fenster · Bildschirmbereich; Standard Ganzer Bildschirm
- **Bereich: X, Y, Breite, Höhe** (Text, Pflicht), nur bei Quelle = Bildschirmbereich
- **Sprache, z. B. de-DE (leer = Windows)** (Text)

Kennung `ocr.if`

### Auf Text auf dem Bildschirm warten

Wartet, bis ein Text auf dem Bildschirm erscheint oder verschwindet.

**Einstellungen**

- **Text** (Text, Pflicht)
- **Bis er** (Auswahl): Vorhanden ist · Nicht vorhanden ist; Standard Vorhanden ist
- **Quelle** (Auswahl): Ganzer Bildschirm · Aktives Fenster · Bildschirmbereich; Standard Ganzer Bildschirm
- **Bereich: X, Y, Breite, Höhe** (Text, Pflicht), nur bei Quelle = Bildschirmbereich
- **Sprache, z. B. de-DE (leer = Windows)** (Text)
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `30`

Kennung `ocr.wait`

## Dialoge

### Meldung anzeigen

Zeigt ein Meldungsfenster und liefert, welche Schaltfläche gedrückt wurde. Bei „Ja, Nein“ und bei „Abbrechen, Wiederholen, Ignorieren“ bleibt das Ergebnis leer, wenn das Fenster ohne Wahl geschlossen wird, etwa mit Esc.

**Einstellungen**

- **Titel** (Text)
- **Immer im Vordergrund** (ein oder aus): Standard ein
- **Meldung** (mehrzeiliger Text, Pflicht)
- **Symbol** (Auswahl): Keines · Information · Frage · Warnung · Fehler; Standard Keines
- **Schaltflächen** (Auswahl): OK · OK, Abbrechen · Ja, Nein · Ja, Nein, Abbrechen · Wiederholen, Abbrechen · Abbrechen, Wiederholen, Ignorieren; Standard OK
- **Automatisch schließen nach (s, 0 = nie)** (Zahl): Standard `0`

**Ergebnis**

- `ButtonPressed`: Gedrückte Schaltfläche

Kennung `dialog.message`

### Eingabe abfragen

Fragt nach einem Text, einer Zahl oder einem Kennwort.

**Einstellungen**

- **Titel** (Text)
- **Immer im Vordergrund** (ein oder aus): Standard ein
- **Frage** (Text, Pflicht)
- **Vorgabe** (Text)
- **Eingabeart** (Auswahl): Einzeilig · Mehrzeilig · Kennwort · Zahl; Standard Einzeilig

**Ergebnis**

- `UserInput`: Eingabe
- `ButtonPressed`: Gedrückte Schaltfläche

Kennung `dialog.input`

### Datum auswählen lassen

Lässt ein Datum im Kalender auswählen.

**Einstellungen**

- **Titel** (Text)
- **Immer im Vordergrund** (ein oder aus): Standard ein
- **Frage** (Text, Pflicht)
- **Vorgabe (leer = heute)** (Text)

**Ergebnis**

- `SelectedDate`: Datum
- `ButtonPressed`: Gedrückte Schaltfläche

Kennung `dialog.date`

### Aus Liste auswählen lassen

Lässt einen oder mehrere Einträge aus einer Liste auswählen.

**Einstellungen**

- **Titel** (Text)
- **Immer im Vordergrund** (ein oder aus): Standard ein
- **Frage** (Text, Pflicht)
- **Einträge (Liste oder einer je Zeile)** (mehrzeiliger Text, Pflicht)
- **Mehrfachauswahl** (ein oder aus): Standard aus

**Ergebnis**

- `SelectedItem`: Auswahl
- `SelectedIndex`: Position(en)
- `ButtonPressed`: Gedrückte Schaltfläche

Kennung `dialog.list`

### Datei auswählen lassen

Lässt eine Datei zum Öffnen oder Speichern auswählen.

**Einstellungen**

- **Titel** (Text)
- **Dialog** (Auswahl): Öffnen · Speichern; Standard Öffnen
- **Startordner** (Ordner)
- **Filter, z. B. *.xlsx;*.csv** (Text)
- **Mehrere Dateien** (ein oder aus): Standard aus; nur bei Dialog = Öffnen

**Ergebnis**

- `SelectedFile`: Datei(en)
- `ButtonPressed`: Gedrückte Schaltfläche

Kennung `dialog.file`

### Ordner auswählen lassen

Lässt einen Ordner auswählen.

**Einstellungen**

- **Titel** (Text)
- **Startordner** (Ordner)

**Ergebnis**

- `SelectedFolder`: Ordner
- `ButtonPressed`: Gedrückte Schaltfläche

Kennung `dialog.folder`

### Eigenes Formular anzeigen

Zeigt ein eigenes Formular mit mehreren Feldern und liefert alle Eingaben auf einmal.

**Einstellungen**

- **Titel** (Text)
- **Immer im Vordergrund** (ein oder aus): Standard ein
- **Überschrift** (Text)
- **Felder je Zeile: Name | Art | Beschriftung | Vorgabe oder a;b;c** (mehrzeiliger Text): Standard `Kunde | text | Kundenname Menge | number | Menge | 1 Versand | list | Versandart | Post;Kurier Eilig | check | Eilauftrag`

**Ergebnis**

- `CustomFormData`: Eingaben
- `ButtonPressed`: Gedrückte Schaltfläche

Kennung `dialog.form`

## Zwischenablage

### Text aus Zwischenablage lesen

Liest den Text, der gerade in der Zwischenablage liegt.

**Ergebnis**

- `ClipboardText`: Text

Kennung `clipboard.get`

### Text in Zwischenablage legen

Legt Text in die Zwischenablage, zum Einfügen mit Strg+V.

**Einstellungen**

- **Text** (mehrzeiliger Text, Pflicht)

Kennung `clipboard.set`

### Zwischenablage leeren

Leert die Zwischenablage, etwa nach vertraulichem Inhalt.

Kennung `clipboard.clear`

## HTTP und Webdienste

### Webdienst aufrufen

Ruft eine Web-Schnittstelle auf und liefert Antwort und Statuscode.

**Einstellungen**

- **Methode** (Auswahl): GET · POST · PUT · PATCH · DELETE · HEAD · OPTIONS; Standard GET
- **Adresse** (Text, Pflicht)
- **Inhalt** (mehrzeiliger Text), außer bei Methode = GET oder HEAD oder OPTIONS
- **Inhaltstyp** (Text): Standard `application/json`; außer bei Methode = GET oder HEAD oder OPTIONS
- **Kopfzeilen (Name: Wert je Zeile)** (mehrzeiliger Text)
- **Benutzername (optional)** (Text)
- **Kennwort (optional)** (Text)
- **Höchstens warten (s)** (Zahl): Standard `30`
- **Weiterleitungen folgen** (ein oder aus): Standard ein
- **Statuscode ab 400 als Fehler werten** (ein oder aus): Standard aus
- **Antwort in Datei speichern (optional)** (Datei zum Speichern)

**Ergebnis**

- `WebServiceResponse`: Antwort
- `StatusCode`: Statuscode
- `WebServiceResponseHeaders`: Antwort-Kopfzeilen

Kennung `http.request`

### Aus dem Web herunterladen

Lädt eine Datei oder Seite direkt von einer Adresse, ohne Browser.

**Einstellungen**

- **Adresse** (Text, Pflicht)
- **Speichern** (Auswahl): In Datei oder Ordner · Als Text in Variable; Standard In Datei oder Ordner
- **Datei oder Ordner** (Datei zum Speichern, Pflicht), nur bei Speichern = In Datei oder Ordner
- **Kopfzeilen (Name: Wert je Zeile)** (mehrzeiliger Text)
- **Benutzername (optional)** (Text)
- **Kennwort (optional)** (Text)
- **Höchstens warten (s)** (Zahl): Standard `30`

**Ergebnis**

- `Downloaded`: Datei oder Text

Kennung `http.download`

### SOAP-Dienst aufrufen

Ruft einen SOAP-Webdienst mit XML auf.

**Einstellungen**

- **Adresse** (Text, Pflicht)
- **SOAPAction** (Text)
- **XML des Aufrufs (Umschlag wird ergänzt)** (Code, Pflicht)
- **Version** (Auswahl): 1.1 · 1.2; Standard 1.1
- **Kopfzeilen (Name: Wert je Zeile)** (mehrzeiliger Text)
- **Benutzername (optional)** (Text)
- **Kennwort (optional)** (Text)
- **Höchstens warten (s)** (Zahl): Standard `30`

**Ergebnis**

- `SoapResponse`: Antwort (XML)

Kennung `http.soap`

## Skripte

### PowerShell-Skript ausführen

Führt ein PowerShell-Skript aus und liefert Ausgabe, Fehler und Rückgabewert.

**Einstellungen**

- **Skript (%Variable% wird ersetzt, %% ergibt %)** (Code): Standard `Get-Date`
- **Arbeitsordner (leer = Flow-Ordner)** (Ordner)
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `0`
- **Bei Fehlercode abbrechen** (ein oder aus): Standard ein

**Ergebnis**

- `ScriptOutput`: Ausgabe
- `ScriptError`: Fehlerausgabe
- `ExitCode`: Exitcode

Kennung `script.powershell`

### DOS-Befehl ausführen

Führt Befehle der Eingabeaufforderung oder eine Batch-Folge aus.

**Einstellungen**

- **Skript (%Variable% wird ersetzt, %% ergibt %)** (Code): Standard `dir`
- **Arbeitsordner (leer = Flow-Ordner)** (Ordner)
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `0`
- **Bei Fehlercode abbrechen** (ein oder aus): Standard ein

**Ergebnis**

- `ScriptOutput`: Ausgabe
- `ScriptError`: Fehlerausgabe
- `ExitCode`: Exitcode

Kennung `script.cmd`

### VBScript ausführen

Führt ein VBScript mit dem Windows Script Host aus.

**Einstellungen**

- **Skript (%Variable% wird ersetzt, %% ergibt %)** (Code): Standard `WScript.Echo "Hallo"`
- **Arbeitsordner (leer = Flow-Ordner)** (Ordner)
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `0`
- **Bei Fehlercode abbrechen** (ein oder aus): Standard ein

**Ergebnis**

- `ScriptOutput`: Ausgabe
- `ScriptError`: Fehlerausgabe
- `ExitCode`: Exitcode

Kennung `script.vbs`

### JScript ausführen

Führt ein JScript mit dem Windows Script Host aus, nicht im Browser.

**Einstellungen**

- **Skript (%Variable% wird ersetzt, %% ergibt %)** (Code): Standard `WScript.Echo("Hallo");`
- **Arbeitsordner (leer = Flow-Ordner)** (Ordner)
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `0`
- **Bei Fehlercode abbrechen** (ein oder aus): Standard ein

**Ergebnis**

- `ScriptOutput`: Ausgabe
- `ScriptError`: Fehlerausgabe
- `ExitCode`: Exitcode

Kennung `script.js`

### Python-Skript ausführen

Führt ein Python-Skript aus. Python muss installiert sein.

**Einstellungen**

- **Skript (%Variable% wird ersetzt, %% ergibt %)** (Code): Standard `print("Hallo")`
- **Arbeitsordner (leer = Flow-Ordner)** (Ordner)
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `0`
- **Bei Fehlercode abbrechen** (ein oder aus): Standard ein
- **Python-Programm (leer = automatisch)** (Datei)

**Ergebnis**

- `ScriptOutput`: Ausgabe
- `ScriptError`: Fehlerausgabe
- `ExitCode`: Exitcode

Kennung `script.python`

## CMD-Sitzung

### CMD-Sitzung öffnen

Öffnet eine Eingabeaufforderung, die über mehrere Schritte offen bleibt. Im Fenster kannst du auch selbst tippen, zum Beispiel im Chat von „ollama run“. Nach dem Flow bleibt es offen, mit allem, was darin läuft. „CMD-Sitzung schließen“ schließt es. Das Fenster zeigt alles, auch Kennwörter in Befehlen. Unsichtbar endet die Sitzung mit dem Flow, und Ausgaben werden Zeichen für Zeichen gelesen.

**Einstellungen**

- **Arbeitsordner (leer = Flow-Ordner)** (Ordner)
- **Fenster** (Auswahl): Im Vordergrund · Minimiert · Unsichtbar; Standard Im Vordergrund

**Ergebnis**

- `CmdSession`: Sitzung

Kennung `cmd.open`

### In CMD-Sitzung schreiben

Schickt einen Befehl an die offene Sitzung. Eine Zeile darf höchstens 8190 Zeichen lang sein. Blöcke in Klammern laufen erst, wenn die letzte Klammer geschlossen ist.

**Einstellungen**

- **Sitzung** (Text): Standard `%CmdSession%`
- **Befehl** (Text, Pflicht)
- **Eingabetaste senden** (ein oder aus): Standard ein

Kennung `cmd.write`

### Aus CMD-Sitzung lesen

Liest, was die Sitzung seit dem letzten Lesen ausgegeben hat. Mit Fenster ist das der Text, der dort steht, samt den eingegebenen Befehlen und höchstens 9999 Zeilen. Schreibt ein Programm ununterbrochen, endet das Lesen nach der eingestellten Zeit mit dem, was bis dahin da war.

**Einstellungen**

- **Sitzung** (Text): Standard `%CmdSession%`
- **Warten, bis so lange nichts mehr kommt (s)** (Zahl): Standard `0.5`
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `300`

**Ergebnis**

- `CmdOutput`: Ausgabe

Kennung `cmd.read`

### Auf Text in CMD-Sitzung warten

Wartet, bis die Sitzung einen bestimmten Text ausgibt. Es zählt nur, was seit dem letzten Schreiben kam.

**Einstellungen**

- **Sitzung** (Text): Standard `%CmdSession%`
- **Text** (Text, Pflicht)
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `30`

Kennung `cmd.wait`

### CMD-Sitzung schließen

Beendet die Sitzung und schließt ihr Fenster.

**Einstellungen**

- **Sitzung** (Text): Standard `%CmdSession%`

Kennung `cmd.close`

## System

### Programm starten

Startet ein Programm oder öffnet ein Dokument oder eine Adresse mit dem passenden Programm.

**Einstellungen**

- **Programm, Dokument oder Adresse** (Datei, Pflicht)
- **Argumente** (Text)
- **Arbeitsordner** (Ordner)
- **Fenster** (Auswahl): Normal · Maximiert · Minimiert · Versteckt; Standard Normal
- **Danach** (Auswahl): Sofort weitermachen · Warten, bis es bereit ist · Warten, bis es beendet ist; Standard Sofort weitermachen
- **Höchstens warten (s, 0 = unbegrenzt)** (Zahl): Standard `0`; nur bei Danach = Warten, bis es bereit ist oder Warten, bis es beendet ist
- **Als Administrator** (ein oder aus): Standard aus

**Ergebnis**

- `AppProcessId`: Prozess-ID
- `Window`: Fenster
- `AppExitCode`: Exitcode

Kennung `system.run`

### Prozess beenden

Beendet einen Prozess sofort. Nicht gespeicherte Arbeit darin geht verloren.

> [!WARNING]
> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.

**Einstellungen**

- **Prozessname oder ID** (Text, Pflicht)

Kennung `system.kill`

### Wenn Prozess

Führt die Schritte darin aus, wenn ein Programm läuft oder nicht läuft.

**Einstellungen**

- **Prozessname oder ID** (Text, Pflicht)
- **Prüfen** (Auswahl): Läuft · Läuft nicht; Standard Läuft

Kennung `system.ifProcess`

### Auf Prozess warten

Wartet, bis ein Programm läuft oder beendet ist.

**Einstellungen**

- **Prozessname oder ID** (Text, Pflicht)
- **Bis er** (Auswahl): Läuft · Läuft nicht; Standard Läuft
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `30`

Kennung `system.waitProcess`

### Ping

Prüft, ob ein anderer Rechner im Netz antwortet, und misst die Zeit.

**Einstellungen**

- **Rechnername oder IP** (Text, Pflicht)
- **Höchstens warten (s)** (Zahl): Standard `5`

**Ergebnis**

- `PingResult`: Ergebnis
- `RoundTripTime`: Antwortzeit (ms)

Kennung `system.ping`

### Umgebungsvariable lesen

Liest eine Umgebungsvariable von Windows, etwa PATH.

**Einstellungen**

- **Name** (Text, Pflicht)

**Ergebnis**

- `EnvironmentVariableValue`: Wert

Kennung `system.getEnv`

### Umgebungsvariable setzen

Setzt eine Umgebungsvariable. „System“ braucht Administratorrechte.

**Einstellungen**

- **Name** (Text, Pflicht)
- **Wert** (Text, Pflicht)
- **Gültig für** (Auswahl): Benutzer · System · Nur dieser Lauf; Standard Benutzer

Kennung `system.setEnv`

### Umgebungsvariable löschen

Entfernt eine Umgebungsvariable. „System“ braucht Administratorrechte.

> [!WARNING]
> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.

**Einstellungen**

- **Name** (Text, Pflicht)
- **Gültig für** (Auswahl): Benutzer · System · Nur dieser Lauf; Standard Benutzer

Kennung `system.deleteEnv`

## Windows-Dienste

### Wenn Dienst

Führt die Schritte darin je nach Zustand eines Windows-Dienstes aus.

**Einstellungen**

- **Dienst (Name oder Anzeigename)** (Text, Pflicht)
- **Prüfen, ob er** (Auswahl): Läuft · Angehalten ist · Pausiert ist · Installiert ist · Nicht installiert ist; Standard Läuft

Kennung `service.if`

### Auf Dienst warten

Wartet, bis ein Windows-Dienst einen bestimmten Zustand erreicht.

**Einstellungen**

- **Dienst (Name oder Anzeigename)** (Text, Pflicht)
- **Bis er** (Auswahl): Läuft · Angehalten ist · Pausiert ist · Installiert ist · Nicht installiert ist; Standard Läuft
- **Höchstens (s, 0 = unbegrenzt)** (Zahl): Standard `30`

Kennung `service.wait`

### Dienst starten

Startet einen Windows-Dienst. Meist sind Administratorrechte nötig.

**Einstellungen**

- **Dienst (Name oder Anzeigename)** (Text, Pflicht)

Kennung `service.start`

### Dienst anhalten

Hält einen Windows-Dienst an. Meist sind Administratorrechte nötig.

**Einstellungen**

- **Dienst (Name oder Anzeigename)** (Text, Pflicht)

Kennung `service.stop`

### Dienst pausieren

Pausiert einen Windows-Dienst, der das unterstützt. Meist sind Administratorrechte nötig.

**Einstellungen**

- **Dienst (Name oder Anzeigename)** (Text, Pflicht)

Kennung `service.pause`

### Dienst fortsetzen

Setzt einen pausierten Windows-Dienst fort. Meist sind Administratorrechte nötig.

**Einstellungen**

- **Dienst (Name oder Anzeigename)** (Text, Pflicht)

Kennung `service.resume`

## Arbeitsstation

### Bildschirmfoto aufnehmen

Speichert ein Bild des Bildschirms oder aktiven Fensters in einer Datei oder der Zwischenablage.

**Einstellungen**

- **Aufnehmen** (Auswahl): Alle Bildschirme · Hauptbildschirm · Aktives Fenster; Standard Alle Bildschirme
- **Speichern in** (Auswahl): Datei · Zwischenablage; Standard Datei
- **Bilddatei (.png)** (Datei zum Speichern, Pflicht), nur bei Speichern in = Datei

Kennung `workstation.screenshot`

### Dokument drucken

Druckt ein Dokument mit dem Programm, das für den Dateityp eingerichtet ist.

**Einstellungen**

- **Dokument** (Datei, Pflicht)

Kennung `workstation.print`

### Standarddrucker lesen

Liefert den Namen des Standarddruckers.

**Ergebnis**

- `PrinterName`: Drucker

Kennung `workstation.getPrinter`

### Standarddrucker festlegen

Macht einen vorhandenen Drucker zum Standarddrucker.

**Einstellungen**

- **Drucker** (Text, Pflicht)

Kennung `workstation.setPrinter`

### Desktop anzeigen

Minimiert alle Fenster oder stellt sie wieder her.

**Einstellungen**

- **Aktion** (Auswahl): Alle Fenster minimieren · Fenster wiederherstellen; Standard Alle Fenster minimieren

Kennung `workstation.desktop`

### Ton abspielen

Spielt einen Windows-Hinweiston oder eine WAV-Datei ab.

**Einstellungen**

- **Ton** (Auswahl): Hinweis · Warnung · Fehler · WAV-Datei; Standard Hinweis
- **WAV-Datei** (Datei, Pflicht), nur bei Ton = WAV-Datei

Kennung `workstation.sound`

### Bildschirmauflösung lesen

Liefert Breite, Höhe und Bildwiederholrate des Bildschirms.

**Ergebnis**

- `ScreenWidth`: Breite
- `ScreenHeight`: Höhe
- `ScreenFrequency`: Bildwiederholrate

Kennung `workstation.getResolution`

### Bildschirmauflösung setzen

Stellt die Auflösung des Hauptbildschirms um.

**Einstellungen**

- **Breite** (Zahl): Standard `1920`
- **Höhe** (Zahl): Standard `1080`

Kennung `workstation.setResolution`

### Bildschirmschoner steuern

Schaltet den Bildschirmschoner ein oder aus oder startet ihn sofort.

**Einstellungen**

- **Aktion** (Auswahl): Einschalten · Ausschalten · Starten; Standard Einschalten

Kennung `workstation.screensaver`

### Papierkorb leeren

Löscht den Inhalt des Papierkorbs endgültig.

> [!WARNING]
> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.

Kennung `workstation.recycleBin`

### Arbeitsstation sperren

Sperrt Windows. Danach können Schritte keine Fenster mehr bedienen.

> [!WARNING]
> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.

Kennung `workstation.lock`

### Benutzer abmelden

Meldet dich bei Windows ab. Nicht gespeicherte Arbeit kann verloren gehen.

> [!WARNING]
> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.

Kennung `workstation.logoff`

### Computer herunterfahren

Fährt den Computer nach einem Vorlauf herunter, startet neu oder versetzt ihn in den Ruhezustand.

> [!WARNING]
> Diese Aktion löscht endgültig oder beendet etwas. Assistent und Agenten weisen vorher darauf hin.

**Einstellungen**

- **Aktion** (Auswahl): Herunterfahren · Neu starten · Ruhezustand; Standard Herunterfahren
- **Vorlauf (s)** (Zahl): Standard `30`; nur bei Aktion = Herunterfahren oder Neu starten
- **Programme zwangsweise schließen** (ein oder aus): Standard aus

Kennung `workstation.shutdown`
