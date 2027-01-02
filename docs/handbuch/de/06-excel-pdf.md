# Excel, CSV und PDF

Excel muss dafür nicht installiert sein. AblaufPilot liest und schreibt die Dateien selbst.

## Eine Excel-Datei bearbeiten

1. [Excel-Datei öffnen](aktionen.md#excel-datei-öffnen) legt die Mappe in `%Excel%` ab. Das Blatt gibst du mit Namen oder Nummer an.
2. Lesen, schreiben, sortieren: Alle weiteren Aktionen benutzen `%Excel%`.
3. [Excel speichern](aktionen.md#excel-speichern).
4. [Excel schließen](aktionen.md#excel-schließen).

> [!WARNING]
> Ohne Speichern gehen Änderungen verloren. Ist die Datei gerade in Excel geöffnet, kann AblaufPilot sie lesen, aber nicht überschreiben.

Unterstützt werden `.xlsx` und `.xlsm`. Alte `.xls`-Dateien speicherst du vorher in Excel als `.xlsx`.

## Tabellen lesen

[Aus Excel lesen](aktionen.md#aus-excel-lesen) liest eine Zelle (`B2`), einen Bereich (`A1:C10`), ganze Spalten (`A:C`, bis zur letzten gefüllten Zeile) oder ohne Angabe das ganze benutzte Blatt. Schalt **Erste Zeile enthält Spaltennamen** ein, dann sprichst du Spalten mit Namen an:

```
%ExcelData[0]['Betrag']%
```

Zeile für Zeile geht es mit [Für jeden Eintrag](aktionen.md#für-jeden-eintrag): Dort heißt der Wert `%CurrentItem['Betrag']%`.

> [!TIP]
> Einzelne Werte findest du ohne Schleife mit [Wert nachschlagen (SVERWEIS)](aktionen.md#wert-nachschlagen-sverweis), passende Zeilen mit [Tabelle filtern](aktionen.md#tabelle-filtern).

## Schreiben

- [In Excel schreiben](aktionen.md#in-excel-schreiben) schreibt einen Wert, eine Tabelle oder eine Formel wie `=SUM(B2:B20)`. Formeln brauchen die englischen Namen und Kommas.
- [Zeilen in Excel anhängen](aktionen.md#zeilen-in-excel-anhängen) setzt eine Zeile unter die letzte benutzte. Mehrere Werte gibst du als Liste an: `%['Apfel', 3, today()]%`.
- [Zellen automatisch ausfüllen](aktionen.md#zellen-automatisch-ausfüllen) überträgt eine Zelle auf einen Bereich. Zahlen zählen dabei hoch: Aus 5 wird 5, 6, 7. Ein Datum oder Text wiederholt sich. Unter **Werte** stellst du ein, dass auch ein Datum weiterzählt oder überall dasselbe steht.
- [Zellen formatieren](aktionen.md#zellen-formatieren) und [Spalten oder Zeilen anpassen](aktionen.md#spalten-oder-zeilen-anpassen) kümmern sich ums Aussehen.

> [!TIP]
> Zahlen aus einer CSV-Datei sind Text, eine Summe darüber ergibt 0. Schalt **Zahlen als Zahlen schreiben** ein, dann werden eindeutige Zahlen wie `1,50`, `2.25` oder `1.234,56` umgewandelt. Text bleiben Nummern mit führenden Nullen wie `00123`, mehr als 15 Ziffern und alles, was zwei Bedeutungen hat, etwa `1.234`.

> [!NOTE]
> Was mit `=` beginnt, ist für Excel eine Formel. Steht so etwas in einer Tabelle oder Liste und ist keine gültige Formel, etwa `=== Summe ===`, schreibt AblaufPilot es als Text und nennt es im Protokoll. Ein einzelner Wert mit einer falschen Formel bleibt ein Fehler. Kommen die Daten aus dem Web oder aus fremden Dateien, schalt **Werte mit „=“ am Anfang als Text schreiben** ein. Dann wird auch aus `=1+1` keine 2. Die Einstellung gibt es beim Schreiben, beim Anhängen und beim Ersetzen.

## Formeln

AblaufPilot berechnet Formeln selbst neu, sobald sich ihre Zellen ändern. Einige kann es nicht berechnen:

- Neuere Funktionen wie `XLOOKUP`, `FILTER` und `LAMBDA` und Formeln über mehrere Blätter hinweg (`Jan:Dez!A1`) behalten das Ergebnis vom letzten Speichern in Excel. Ändert sich etwas, wovon sie abhängen, oder fügst du Zeilen, Spalten oder Blätter ein oder löschst welche, meldet das Lesen einen Fehler. Öffne und speichere die Mappe dann einmal in Excel.
- Ergebnisse von `INDIRECT` und `OFFSET` (INDIREKT und BEREICH.VERSCHIEBEN) stammen immer vom letzten Speichern in Excel. Nach einer Änderung weist das Protokoll einmal darauf hin.

Löschst du Zellen, auf die eine Formel verweist, zeigt sie wie in Excel `#REF!` (im deutschen Excel `#BEZUG!`). Das gilt auch für ein gelöschtes Blatt, selbst wenn danach ein neues Blatt denselben Namen bekommt. Die letzte Datenzeile einer Excel-Tabelle lässt sich nicht löschen, nur leeren.

Beim Suchen und Ersetzen lässt AblaufPilot Zellen mit solchen Formeln aus und nennt sie im Protokoll.

## Makros

[Excel-Makro ausführen (braucht Excel)](aktionen.md#excel-makro-ausführen-braucht-excel) ist die einzige Aktion, die ein installiertes Excel braucht.

## CSV

[CSV-Datei lesen](aktionen.md#csv-datei-lesen) erkennt Trennzeichen und Zeichensatz selbst und liefert dieselbe Art Tabelle wie Excel. [CSV-Datei schreiben](aktionen.md#csv-datei-schreiben) schreibt so, dass Excel Umlaute richtig zeigt.

Eine Datei mit nur einer Spalte und Dezimalkomma (`1,5`) sieht aus wie zwei Spalten. Wähl dann als Trennzeichen **Semikolon**.

## PDF

- [Text aus PDF lesen](aktionen.md#text-aus-pdf-lesen) liefert den Text, auf Wunsch nur bestimmter Seiten.
- [Tabellen aus PDF lesen](aktionen.md#tabellen-aus-pdf-lesen) sucht Tabellen und liefert eine Liste davon. Die erste ist `%ExtractedPDFTables[0]%`.
- [Seiten in neues PDF übernehmen](aktionen.md#seiten-in-neues-pdf-übernehmen) und [PDFs zusammenfügen](aktionen.md#pdfs-zusammenfügen) teilen und verbinden Dateien. Beim Zusammenfügen gilt ein Kennwort für alle geschützten PDFs.
- [Bilder aus PDF entnehmen](aktionen.md#bilder-aus-pdf-entnehmen) speichert die enthaltenen Bilder. Liegen dort schon welche, zählt die Nummer weiter.

Eine Rechnungsnummer oder ein Datum holst du danach mit [Text durchsuchen](aktionen.md#text-durchsuchen) und einem regulären Ausdruck aus dem Text, etwa `Rechnung Nr\. (\d+)`.

> [!NOTE]
> Ein Scan enthält oft nur ein Bild. Dann ist der Text leer, und du brauchst [Text per OCR lesen](aktionen.md#text-per-ocr-lesen) mit einer Bilddatei.

> [!NOTE]
> Ausfüllbare Formulare verlieren beim Übernehmen und Zusammenfügen ihre Felder. Der Flow läuft weiter, im Protokoll steht ein Hinweis.
