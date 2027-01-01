# Beispiele

Zum Nachbauen, vom Einfachen zum Schwierigen. Die Pfade sind Platzhalter, setz deine eigenen ein.

> [!TIP]
> Probier alles zuerst mit ein paar Kopien aus.

## PDFs nach Monat sortieren

Aus einem vollen Ordner wird ein Unterordner je Monat.

1. [Dateien im Ordner auflisten](aktionen.md#dateien-im-ordner-auflisten): Ordner `C:\Eingang`, Filter `*.pdf`
2. [Für jeden Eintrag](aktionen.md#für-jeden-eintrag): Liste `%Files%`. Die nächsten zwei Aktionen kommen hinein.
3. [Ordner erstellen](aktionen.md#ordner-erstellen): Übergeordneter Ordner `C:\Archiv`, Name `%format(CurrentItem.LastModified, 'yyyy-MM')%`
4. [Datei(en) verschieben](aktionen.md#dateien-verschieben): Datei `%CurrentItem%`, Zielordner `%NewFolder%`

Gibt es den Monatsordner schon, wird er einfach benutzt. Liegt dort bereits eine Datei gleichen Namens, bleibt das Original liegen, weil „Überspringen“ eingestellt ist.

## Offene Posten aus Excel sammeln

Alle Zeilen über 100 Euro landen in einer eigenen Datei.

1. [Excel-Datei öffnen](aktionen.md#excel-datei-öffnen): `C:\Listen\Posten.xlsx`
2. [Aus Excel lesen](aktionen.md#aus-excel-lesen): Bereich leer, **Erste Zeile enthält Spaltennamen** ein
3. [Excel schließen](aktionen.md#excel-schließen)
4. [Tabelle filtern](aktionen.md#tabelle-filtern): Tabelle `%ExcelData%`, Spalte `Betrag`, „ist größer als“, Wert `100`
5. [CSV-Datei schreiben](aktionen.md#csv-datei-schreiben): Tabelle `%FilteredTable%`, Datei `C:\Listen\Offen.csv`
6. [Meldung anzeigen](aktionen.md#meldung-anzeigen): `%FilteredTable.RowsCount% Posten gefunden.`

## Eine Tabelle von einer Webseite holen

1. [Browser starten](aktionen.md#browser-starten): Adresse der Seite
2. [Daten von Webseite auslesen](aktionen.md#daten-von-webseite-auslesen): mit dem Fadenkreuz auf die Tabelle zeigen, Spalten leer lassen
3. [CSV-Datei schreiben](aktionen.md#csv-datei-schreiben): Tabelle `%DataFromWebPage%`
4. [Browser schließen](aktionen.md#browser-schließen)

## Neue Dateien sofort umbenennen

Jede Datei, die im Ordner landet, bekommt das Datum vorangestellt und wandert ins Archiv.

1. Leg einen [Auslöser](08-ausloeser.md#datei) der Art **Datei** auf den Ordner `C:\Eingang` an. Er ergänzt im Flow die Eingabe `TriggerFile`.
2. [Datei(en) umbenennen](aktionen.md#dateien-umbenennen): Datei `%TriggerFile%`, Art „Text voranstellen“, Text `%format(today(), 'yyyy-MM-dd')% `
3. [Datei(en) verschieben](aktionen.md#dateien-verschieben): Datei `%RenamedFiles[0]%`, Zielordner `C:\Archiv`

> [!WARNING]
> Nimm als Ziel nicht den beobachteten Ordner. Sonst zählt die umbenannte Datei wieder als neu.

## Ein kleines Formular

1. [Eigenes Formular anzeigen](aktionen.md#eigenes-formular-anzeigen) mit einem Feld je Zeile: Name, Art, Beschriftung und Vorgabe, getrennt durch senkrechte Striche
2. [Wenn](aktionen.md#wenn): `%ButtonPressed%` ist gleich `OK`
3. Darin [Excel-Datei öffnen](aktionen.md#excel-datei-öffnen), [Zeilen in Excel anhängen](aktionen.md#zeilen-in-excel-anhängen) mit `%[CustomFormData.Kunde, CustomFormData.Menge, today()]%`, [Excel speichern](aktionen.md#excel-speichern) und [Excel schließen](aktionen.md#excel-schließen)

## Mit Fehlern umgehen

Eine Webseite ist manchmal nicht erreichbar. Der Flow versucht es dreimal und meldet sich dann.

1. [Bei Fehler im Block](aktionen.md#bei-fehler-im-block): Block wiederholen `2`, Wartezeit `30`
2. Darin [Aus dem Web herunterladen](aktionen.md#aus-dem-web-herunterladen)
3. Hinter dem Block [Wenn](aktionen.md#wenn): `%isEmpty(ErrorMessage)%` ist gleich `false`
4. Darin [Meldung anzeigen](aktionen.md#meldung-anzeigen): `Hat nicht geklappt: %ErrorMessage%`

Setz davor [Variable setzen](aktionen.md#variable-setzen) mit `ErrorMessage` und leerem Wert. Sonst gibt es die Variable nicht, wenn alles gut geht.
