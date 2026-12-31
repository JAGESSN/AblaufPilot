# Testprotokoll

Geprüfter Stand: **v0.0.350** (Branch `development`), Ausgangspunkt v0.0.231. Abschluss am 31.12.2026.

## Ergebnis

**118 Fehler gefunden und behoben**, jeder in einem eigenen Commit. Alle automatischen Tests sind grün. Das Protokoll belegt, was geprüft wurde. Es beweist nicht, dass das Programm fehlerfrei ist: Bekannte offene Punkte und nicht Geprüftes stehen je Bereich weiter unten.

| Bereich | Versionen | Fehler | hoch | mittel | niedrig |
|---|---|---|---|---|---|
| Kern: Ausdrücke, Variablen, Ablaufsteuerung | v0.0.232–249 | 18 | 6 | 8 | 4 |
| Dateien, Excel, CSV, PDF, ZIP, XML | v0.0.250–269 | 20 | 11 | 5 | 4 |
| System, Konsole, Skripte, Dialoge | v0.0.270–277 | 8 | 3 | 4 | 1 |
| Browser, Webdienste, Web-Aufzeichnung | v0.0.278–295 | 18 | 5 | 10 | 3 |
| Auslöser, Agenten-Anbindung, Kommandozeile, Verlauf | v0.0.296–305 | 10 | 2 | 5 | 3 |
| Oberfläche | v0.0.306–319 | 14 | 1 | 9 | 4 |
| Eingebauter Assistent | v0.0.320–349 | 30 | 7 | 19 | 4 |
| **Summe** | | **118** | **35** | **60** | **23** |

- **hoch:** Daten falsch oder verloren, Absturz, Schutz umgangen oder eine Kernfunktion geht nicht.
- **mittel:** Eine Funktion arbeitet falsch oder bricht ab, meist ohne Datenverlust.
- **niedrig:** Seltener Fall, unklare Meldung oder Schönheitsfehler.

## Vorgehen

Sieben Bereiche wurden parallel geprüft, jeder in einer eigenen Arbeitskopie: Code lesen, Verdacht nachstellen, Test schreiben, beheben. Als Fehler zählt nur, was nachgestellt oder am Code eindeutig belegt ist. Danach wurden die Änderungen durchgesehen, auf `development` zusammengeführt und gemeinsam geprüft.

Umgebung: Windows 11 Pro, 16 GB RAM, Grafikkarte mit 6 GB, Microsoft Edge, Ollama mit `gemma4:e4b`. Alle Läufe benutzten eigene Testordner.

## Schlussprüfung

| Prüfung | Stand | Ergebnis |
|---|---|---|
| Alle Tests für Programmkern, Aktionen und App | v0.0.350 | 815 von 815 bestanden |
| Alle Tests der Oberfläche | v0.0.350 | 70 von 70 bestanden |
| Jeder der 118 Commits einzeln: bauen und die Tests seines Bereichs ausführen | v0.0.232 bis v0.0.349 | 118 von 118 bestanden |
| Portable EXE bauen | v0.0.349 | fehlerfrei |
| „ollama run gemma4“ im sichtbaren CMD-Fenster: Frage stellen, Antwort lesen, Chat verlassen, danach „echo Grüße zurück“ | Kommandozeile und Oberfläche der fertigen EXE | richtig gelesen, Umlaute stimmen, zurück in der Eingabezeile |
| Sichtbarer Edge: Datumsfeld mit „31.12.2026“, verstecktes Kästchen, Tabelle mit verbundener Zelle | Kommandozeile | alle Werte richtig |
| Direkt eingetragenes Kennwort in der Schrittliste | Oberfläche der fertigen EXE | verdeckt |
| Assistent mit `gemma4:e4b`: Schritt am Ende ergänzen und übernehmen, davor und danach „Danke, das passt so“ | Oberfläche der fertigen EXE | richtig ergänzt, kein unsinniger Schritt |

„Kommandozeile“ meint die normal gebaute App mit demselben Code, nicht die portable EXE.

Ein Zwischenfall: Auf v0.0.349 bestand die ganze Testreihe einmal, bei der Wiederholung schlug `Storing_an_element_does_not_tell_what_is_in_a_window` fehl. Der Test benutzte das vorderste fremde Fenster auf dem Bildschirm. Vermutlich hat es sich zwischen zwei Abfragen geschlossen oder seinen Titel geändert; sechs Einzelläufe waren grün. Seit v0.0.350 öffnet der Test ein eigenes Fenster. Am Programm wurde dafür nichts geändert, deshalb zählt v0.0.350 nicht als behobener Fehler. Die Läufe in der fertigen EXE stammen von v0.0.349.

## Geändertes Verhalten

Diese Korrekturen können vorhandene Flows anders laufen lassen als bisher:

- **Rechnen und Runden:** Kaufmännisch gerundet, 0,1 + 0,2 ist gleich 0,3. Schleifen in Zehntelschritten laufen einmal weniger, wenn sie vorher einmal zu oft liefen.
- **Kommandozeile:** Ein unbekannter Name bei `--input` startet den Flow nicht mehr, Rückgabewert 2.
- **Skripte und Programme:** PowerShell-Skripte mit Schreibfehlern und fehlende Arbeitsordner brechen den Flow jetzt ab.
- **Excel:** Speichern unter .csv, .xls oder .pdf wird abgelehnt. Die Zelle „A0“ ist ein Fehler statt A1.
- **Webseiten auslesen:** Verbundene Zellen wiederholen ihren Wert, dadurch verschieben sich Spalten gegenüber früher. Ein „Weiter“-Knopf ohne Wirkung kostet am Ende eine Wartezeit, ab Werk 30 Sekunden.
- **Assistent:** Manche Änderungen brauchen eine Runde mehr mit dem Modell und dauern länger.

## Offene Entscheidungen

Nachgestellt, aber bewusst nicht geändert, weil es mehrere sinnvolle Lösungen gibt:

1. **CSV nach Excel:** Zahlen kommen als Text an, eine Summe ergibt 0. Umwandeln könnte Kennnummern wie 00123 verändern.
2. **Rückfragen einer Webseite („Sicher?“)** werden im Lauf immer mit „Abbrechen“ beantwortet.
3. **Neuer Browser-Tab:** Der Web-Recorder zeichnet den Wechsel nicht auf.
4. **Download-Link** überschreibt eine vorhandene Datei gleichen Namens ohne Meldung.
5. **Papierkorb auf „subst“-Laufwerken:** Windows löscht dort endgültig, das Programm spricht trotzdem vom Papierkorb.
6. **„Ordner löschen – Endgültig“** hält bei schreibgeschützten Dateien an, nachdem ein Teil schon gelöscht ist.
7. **`%Datum + 1%`** hängt still Text an, statt einen Tag zu addieren.
8. **Assistent:** Einige Wünsche setzt er weiterhin falsch um, teils ohne Warnung. Zeitpläne legt er nicht an. Vorschläge vor dem Übernehmen lesen.

## 1. Kern: Ausdrücke, Variablen, Ablaufsteuerung

### Geprüft

| Nr | Was wurde geprüft | Wie | Ergebnis |
|---|---|---|---|
| 1 | Ausdrücke, Werte, Runner, Bedingungen, Validator, FlatFlow, Modell, Register, Suche | Codeprüfung | vollständig gelesen, Verdachtsfälle danach nachgestellt |
| 2 | Steuerungs-, Variablen- und Textaktionen | Codeprüfung | vollständig gelesen, Verdachtsfälle danach nachgestellt |
| 3 | Handbuch Kapitel 02, 03, 07 und 17 gegen das Verhalten | Codeprüfung | Abweichungen stehen unter „Offen“ |
| 4 | Rangfolge, not, Vorzeichen, Ausschnitte, verschachtelte Listen und Objekte | Echter Lauf im Testprojekt | in Ordnung |
| 5 | Runden, Vergleichen, Formatieren, lange Zahlen, Null | Test | Fehler gefunden und behoben |
| 6 | Datum in deutscher, ISO- und US-Schreibweise, Monatsende, Zeitumstellung | Echter Lauf im Testprojekt | in Ordnung; Schrägstrich und Monatsnamen behoben |
| 7 | Tabellen: Zelle setzen, Zeile anfügen, CSV lesen, sortieren, filtern, verbinden, leere Zeilen löschen | Echter Lauf im Testprojekt | in Ordnung bis auf den Punkt unter „Offen“ |
| 8 | Schleifen, Liste während der Schleife ändern, „Gehe zu“ aus Schleifen | Echter Lauf im Testprojekt | in Ordnung |
| 9 | Fehlerbehandlung: Wiederholen, Weiter, Gehe zu, Subflow, Fehlerblock, Flow beenden | Echter Lauf im Testprojekt | in Ordnung; markierte Aktion behoben |
| 10 | Endlose Aufrufe von Subflows (0 bis 50 Ebenen) und von Flow zu Flow (20 Ebenen) | Echter Lauf im Testprojekt | vorher Absturz, jetzt klare Meldung |
| 11 | Geheime Werte in Fehlermeldungen von Wenn, Solange und Fallunterscheidung | Test | Fehler gefunden und behoben |
| 12 | Beschädigte Dateien, Versionen, Umbenennen | Test | Fehler gefunden und behoben |
| 13 | Gleichzeitig speichern (300-mal) und lesen (3 Leser) | Echter Lauf im Testprojekt | vorher 141 Lesefehler, danach Test mit 200 Speicherungen ohne Fehler |
| 14 | Protokoll bei schnell wechselnder Liste (6 Läufe mit je 3000 Zeilen) | Echter Lauf im Testprojekt | vor der Korrektur 32 Zeilen in einem Lauf verloren; danach nur der gezielte Test wiederholt |
| 15 | Fehlalarme des Validators | Test | Fehler gefunden und behoben |
| 16 | Muster im Text erkennen, Suchen und Ersetzen, Teiltext | Echter Lauf im Testprojekt | Webadressen behoben, Zahlen siehe „Offen“ |
| 17 | Abschlusslauf: 11 Testklassen, ohne Fenster-, Browser-, Ton- und Tastaturtests | Test | 422 von 422 bestanden; danach nur die Webadressen geändert und 257 Tests aus 4 Klassen bestanden |

### Gefundene Fehler, alle behoben

| Version | Auswirkung für den Benutzer | Nachweis | Schwere |
|---|---|---|---|
| v0.0.232 | AblaufPilot stürzte ab (Stapelüberlauf), sobald ein Subflow sich innerhalb verschachtelter Blöcke endlos selbst aufrief. Jetzt kommt eine Meldung. | Endless_calls_inside_blocks_end_with_a_message; vorher Absturz bei 3 Ebenen, danach 0 bis 50 Ebenen geprüft | hoch |
| v0.0.233 | Ein geheimer Wert als fehlerhaftes Regex-Muster stand bei „Solange“ und in der Fallunterscheidung lesbar in der Fehlermeldung. | A_broken_secret_pattern_is_not_quoted | hoch |
| v0.0.234 | „Feld im Objekt setzen“ ersetzte eine Liste, einen Text oder eine Tabellenzeile stillschweigend durch ein neues Objekt. | Setting_a_field_never_throws_other_data_away | hoch |
| v0.0.235 | Eine frühere Version ließ sich nicht zurückholen, wenn flow.json oder elements.json beschädigt war. Die beschädigte Datei bleibt als Kopie erhalten. | A_damaged_flow_can_go_back_to_an_earlier_version | hoch |
| v0.0.237 | Beträge wurden falsch gerundet: round(1.005, 2) ergab 1, floor(0.29 * 100) ergab 28, „1,005“ wurde als 1,00 formatiert. | Money_is_rounded_as_on_paper, Actions_round_as_on_paper | hoch |
| v0.0.238 | 0,1 + 0,2 war nicht gleich 0,3. Eine Schleife bis 1 in Zehntelschritten lief einmal zu oft. | Numbers_that_look_equal_are_equal, A_loop_in_tenths_ends_in_time | hoch |
| v0.0.240 | Einzelne lange Nummern aus JSON wurden zu 1.2E+17. | Long_ids_never_turn_into_powers_of_ten | mittel |
| v0.0.247 | Änderte ein Flow eine Liste sehr schnell, fehlten Protokollzeilen (gemessen: 2968 von 3000 in einem von 6 Läufen). | No_log_line_is_lost_while_a_list_changes (stellt den Fehler gezielt nach) | mittel |
| v0.0.248 | Öffnen oder Starten genau während des Speicherns schlug fehl, weil Windows die Datei sperrte. | A_flow_can_be_read_while_it_is_saved | mittel |
| v0.0.243 | Bei Fehlern in einem Subflow war nur der Aufruf markiert. Kam dieselbe Meldung schon einmal, war die falsche Aktion markiert. | An_error_in_a_subflow_names_the_step_inside, The_same_message_again_names_the_right_step | mittel |
| v0.0.246 | Fehlte eine Sprungmarke, war eine frühere Aktion oder keine markiert. | A_missing_label_names_the_goto | niedrig |
| v0.0.236 | Umbenennen eines beschädigten Flows meldete einen Fehler, obwohl der Ordner schon umbenannt war. | A_damaged_flow_can_be_renamed (prüft den Speicher; dass Auslöser und Aufrufe mitgehen, folgt aus der Codeprüfung) | mittel |
| v0.0.244 | Das Format dd/MM/yyyy schrieb auf Deutsch Punkte statt Schrägstriche. | A_date_looks_like_its_format | mittel |
| v0.0.245 | Monatsnamen ließen sich nicht zurücklesen, wenn Windows eine andere Sprache hat als AblaufPilot. | Month_names_can_be_read_back | mittel |
| v0.0.241 | Prozentzeichen in Kommentaren und Bereichsnamen wurden als Fehler gemeldet. | A_note_may_contain_anything | mittel |
| v0.0.242 | Eine Sprungmarke in einem abgeschalteten Block galt als doppelt. | A_label_in_a_disabled_block_does_not_count | niedrig |
| v0.0.239 | Null wurde manchmal als -0 angezeigt. | Zero_has_no_sign | niedrig |
| v0.0.249 | Webadressen aus einem Text enthielten den Punkt oder die Klammer dahinter. | A_web_address_ends_before_the_punctuation | niedrig |

### Offen

- `%Datum + 1%` ergibt still einen aneinandergehängten Text wie „2026-12-311“. Eine Änderung könnte bestehende Flows treffen; das Handbuch nennt „Zu Datum addieren“.
- Ein geheimer Wert in einem XML-Dokument bleibt lesbar. Das Handbuch beschreibt das so.
- „Anderen Flow ausführen“ übergeht einen unbekannten Eingabenamen ohne Hinweis. Eine Meldung könnte bestehende Flows abbrechen lassen.
- „Feld im Objekt setzen“ auf CurrentItem ändert auch das Element in der Liste. Flows können darauf bauen.
- Start ab einer unbekannten Aktion läuft von vorn. Ob das über die Oberfläche erreichbar ist, ist nicht belegt.
- Spalte mit Zahl als Name (`%2024%`): Die Zahl gilt als Position, die Meldung lautet „Spalte 2024 gibt es nicht. Vorhanden: 2024“. Als Text geschrieben funktioniert es. Nur die Meldung ist verwirrend.
- „Muster im Text erkennen“ mit Zahlen liest aus 2026-12-31 die Werte 2026, -12 und -31. Eine eindeutige Regel für das Minus fehlt.
- Einige Meldungen sind englisch: ungültiges Muster in match(), XML-Wert an einem Attribut, negative Stellenzahl beim Runden, negative Wartezeit im Fehlerblock. Geringe Auswirkung.
- `round(x, -2)` wird nicht unterstützt. Das wäre eine neue Funktion.
- Eine Flow-Variable mit Prozentzeichen im Namen führt zu einem Fehlalarm im Validator. Seltener Fall.

### Nicht geprüft

- Bedienung in der laufenden Anwendung, etwa der Sprung zur markierten Aktion in einem Subflow: nur im Code gelesen.
- Abbrechen in sehr engen Schleifen und Stromausfall beim Speichern: nicht nachgestellt.
- Englische Oberfläche: nur bei Monatsnamen getestet.

## 2. Dateien, Excel, CSV, PDF, ZIP, XML

### Geprüft

| Nr | Was wurde geprüft | Wie | Ergebnis |
|---|---|---|---|
| 1 | FileActions, DocumentActions, ExcelActions, CSV und XML | Codeprüfung | Grundlage für die folgenden Versuche; Texterkennung und Makros nur gelesen |
| 2 | Textdateien: UTF-16 BE, von anderem Programm geöffnet, Anhängen | Test | 2 Fehler behoben, Anhängen in Ordnung |
| 3 | CSV: Trennzeichen, Dezimalkomma, sep=, Anhängen, Leerzeichen, Ja/Nein-Werte | Test | 3 Fehler behoben, Rest in Ordnung |
| 4 | Dateien und Ordner: Platzhalter, *.*, fehlende Ordner, Namen mit Punkt, Umbenennen mehrerer Dateien, Verschieben mit Schreibschutz | Test | Fehler behoben, Umbenennen mehrerer Dateien ohne Verlust |
| 5 | Sehr lange Pfade: schreiben, lesen, packen, entpacken, auflisten | Test (einmaliger Versuch) | in Ordnung |
| 6 | ZIP: Fehler mittendrin, offene Dateien, beschädigtes Archiv, Zeitstempel | Test | Fehler behoben |
| 7 | PDF: in eine der Quelldateien zusammenfügen, Seiten in dieselbe Datei, Seitenangaben 2- und 1,1 | Test (einmaliger Versuch) | in Ordnung |
| 8 | Excel-Bereiche: Blattname, Name auf anderem Blatt, A0, umgekehrt, ungültig | Test | Fehler behoben |
| 9 | Excel: überlappend kopieren, auch in einer Excel-Tabelle | Test | Fehler behoben |
| 10 | Excel: sortieren mit Umlauten, Leerzellen, Formeln, Tabellen, Kommentaren, Links | Test (einmaliger Versuch) | in Ordnung bis auf Links, siehe Offen |
| 11 | Excel: Zeile einfügen und löschen bei verbundenen Zellen, bedingter Formatierung, Gültigkeitsregeln | Test (einmaliger Versuch) | in Ordnung |
| 12 | Excel: Blatt umbenennen und kopieren mit Formeln, nach oben ausfüllen, Teiltext ersetzen, formatierter Text (deutsch) | Test (einmaliger Versuch) | in Ordnung |
| 13 | Excel: Datum mit Uhrzeit, Datum vor 1900, Steuerzeichen speichern und lesen | Test (einmaliger Versuch) | in Ordnung |
| 14 | Excel speichern: neu, mehrfach, verschobene Datei, Vorlage, Makro-Mappe, fremde Endung, schreibgeschützt, gesperrt | Test | Fehler behoben, Sperre wird gemeldet |
| 15 | XML schreiben mit unerlaubtem Zeichen | Test | Fehler behoben |
| 16 | Gegenprobe: die neuen Tests (ohne den letzten) gegen den alten Programmstand | Test | 25 Testfälle schlagen dort fehl |
| 17 | Abschluss: gefilterte Tests des Bereichs samt Handbuchtests | Test | 352 von 352 bestanden |

„Einmaliger Versuch“ heißt: mit einem Testablauf ausgeführt, aber nicht als dauerhafter Test abgelegt.

### Gefundene Fehler, alle behoben

| Version | Auswirkung für den Benutzer | Nachweis (Testname oder Schritte) | Schwere |
|---|---|---|---|
| v0.0.250 | Beim Kopieren überlappender Bereiche (A1:A4 nach A2) waren Werte verloren oder falsch | Excel_cells_can_be_copied_over_themselves | hoch |
| v0.0.251 | Speichern unter neuem Namen brach mit „ist gesperrt“ ab, wenn die zuletzt gespeicherte Datei verschoben war | Excel_can_be_saved_again_after_the_last_file_was_moved | hoch |
| v0.0.252 | Aus .xltx oder .xlsm gespeicherte .xlsx hatten intern die falsche Dateiart. Excel lehnt solche Dateien nach allgemeiner Kenntnis ab, hier nicht mit Excel geprüft | Excel_files_are_what_their_extension_says | hoch |
| v0.0.253 | „Speichern unter x.csv“ schrieb eine Excel-Mappe mit falscher Endung und meldete Erfolg | Excel_is_not_saved_under_a_foreign_extension | mittel |
| v0.0.254 | „Daten!A1“ las und überschrieb die Zelle auf dem aktiven Blatt; ebenso schrieb ein Name, der auf ein anderes Blatt zeigt, ins aktive Blatt | Excel_ranges_can_name_a_sheet | hoch |
| v0.0.255 | „A0“ (etwa A%Zeile% mit Zeile = 0) überschrieb A1; umgekehrte Bereiche lieferten nichts | Excel_row_zero_is_an_error_and_ranges_may_be_reversed | hoch |
| v0.0.256 | Gesammelte Tabellenzeilen standen als JSON-Text in einer Zelle | Excel_takes_collected_rows_and_lists_of_lists | hoch |
| v0.0.257 | Filter in Excel-Tabellen brach ab, „größer als“ mit Datum brach ab, „ist gleich“ blendete bei Datum und bei Zahlen wie 3,00 alle Zeilen aus | Excel_filters_tables_and_dates | hoch |
| v0.0.258 | An eine Komma-CSV wurden Zeilen mit Semikolon angehängt, die Datei war danach uneinheitlich | Csv_append_keeps_the_separator_of_the_file | hoch |
| v0.0.259 | 1,50;2,30 ohne Kopfzeile wurde am Komma zerlegt | Csv_commas_in_numbers_do_not_separate | hoch |
| v0.0.260 | „sep=,“ wurde zur Überschrift, die echten Spaltennamen zur Datenzeile | Csv_may_name_its_separator_in_the_first_line | mittel |
| v0.0.261 | UTF-16 BE wurde als Zeichensalat gelesen | Text_in_big_endian_utf16_is_read | niedrig |
| v0.0.262 | *.* ließ Dateien ohne Endung und fast alle Ordner weg | Listing_everything_includes_names_without_an_extension | mittel |
| v0.0.263 | Eine Protokoll- oder CSV-Datei, in die ein anderes Programm gerade schreibt, ließ sich nicht lesen | Files_another_program_is_writing_can_be_read | mittel |
| v0.0.264 | Ein Fehler beim Packen ersetzte das alte Archiv durch ein unvollständiges; eine zum Schreiben geöffnete Datei löste den Fehler aus | A_failed_zip_keeps_the_old_archive_and_open_files_are_packed | hoch |
| v0.0.265 | Verschieben brach nach dem Kopieren ab und ließ den Quellordner stehen | Folders_with_write_protected_files_can_be_moved | mittel |
| v0.0.266 | Ein unerlaubtes Zeichen im Wert ließ die vorhandene XML-Datei abgeschnitten zurück | A_failed_xml_file_keeps_the_old_one | hoch |
| v0.0.267 | Aus b.pdf wurde „Angebot Fa.Huber“ ohne .pdf | Renaming_keeps_the_extension_after_a_name_with_a_dot | niedrig |
| v0.0.268 | Englische Systemmeldungen; Pfad in Anführungszeichen ergab a.txt mit Anführungszeichen | Missing_folders_and_broken_archives_are_explained | niedrig |
| v0.0.269 | Englische Systemmeldungen | Folders_that_exist_and_write_protected_workbooks_are_explained | niedrig |

Alle Tests stehen in der Klasse DateiFixTests.

### Offen

Nachgestellt, aber nicht geändert:

- **Zahlen aus CSV sind in Excel Text.** Nach „CSV lesen“ und „In Excel schreiben“ ergibt `=SUM(...)` 0. Eine Umwandlung könnte Kennnummern verändern und braucht eine Entscheidung.
- **Sortieren lässt Links zurück.** Hyperlinks bleiben an ihrer alten Zelle und zeigen danach auf die falsche Zeile. Ursache ist die Excel-Bibliothek, eine kleine Korrektur gibt es nicht.
- **„Ordner löschen – Endgültig“ bricht bei schreibgeschützten Dateien ab** und hat dann schon einen Teil gelöscht. Ob Schreibschutz hier schützen soll, ist zu entscheiden.
- **„Ordner kopieren“ mit „Überspringen“** setzt keine Ergebnisvariable, wenn das Ziel schon da ist. Der nächste Schritt mit `%CopiedFolder%` scheitert.
- **„Zellen automatisch ausfüllen“** wiederholt ein Datum, während Zahlen weiterzählen.
- **Objekte aus JSON** landen beim Schreiben nach Excel als JSON-Text in einer Zelle.
- **Einzelne Meldungen sind noch englisch**, etwa bei gesperrten Dateien, über 32.767 Zeichen in einer Zelle, ungültigem Blattnamen beim Anlegen einer neuen Mappe und Spalte 0 beim Nachschlagen.

### Nicht geprüft

- Öffnen der gespeicherten Mappen in Microsoft Excel und Excel-Makros: Excel ist auf dem Testgerät nicht installiert. Geprüft ist nur die Dateiart im Inneren.
- Papierkorb-Aktionen: nicht ausgelöst, um den echten Papierkorb nicht zu verändern.
- Netzlaufwerke und Verschieben auf ein anderes Laufwerk: keine Testumgebung.
- Mappen mit dem Datumssystem 1904: Ein Versuch ergab bei einer Formel ein um vier Jahre verschobenes Datum, die Testdatei stammt aber nicht aus Excel. Daher nicht als Fehler gewertet.
- Spalten in einer gefilterten Excel-Tabelle einfügen oder löschen.
- Tabellen und Bilder aus PDF sowie Texterkennung: nur Code gelesen.

## 3. System, Konsole, Skripte, Dialoge

### Geprüft

| Nr | Was wurde geprüft | Wie | Ergebnis |
| --- | --- | --- | --- |
| 1 | Ausgangszustand der Systemtests (35 Tests) vor allen Änderungen | Test | alle bestanden |
| 2 | CMD-Fenster: gleicher Text mehrmals, „cls“, voller Puffer (über 9999 Zeilen) | Test, echter Lauf | Fehler gefunden, behoben |
| 3 | CMD-Fenster: Größe während der Sitzung ändern | Test, echter Lauf | Fehler gefunden, behoben |
| 4 | CMD-Fenster: schnelle Ausgabe beim Lesen (6000 und 15 000 Zeilen, auch mit breiten Zeichen) | Test, echter Lauf | nach der Korrektur vollständig. Der alte Stand wurde hierfür nicht einzeln gemessen |
| 5 | CMD-Fenster: Zeile mit 8180 Zeichen | echter Lauf | vollständig |
| 6 | CMD-Fenster: Umlaute bei rund 30 Windows-Programmen, bei „type“ und bei „echo … > Datei“ | Test, echter Lauf | Fehler gefunden, behoben. Ausnahmen siehe „Offen“ |
| 7 | CMD-Fenster: Abbruch während des Öffnens (9 Zeitpunkte von 1 bis 600 ms) | echter Lauf | keine Prozesse übrig |
| 8 | CMD-Fenster: Benutzer schließt das Fenster, während „ping“ läuft | echter Lauf | Schreiben meldet „Die CMD-Sitzung ist beendet.“, nichts bleibt übrig |
| 9 | CMD-Fenster: fünf Sitzungen zugleich, dazu sichtbare und unsichtbare Sitzung in einem Flow | echter Lauf | jede liest nur ihre eigene Ausgabe |
| 10 | CMD-Fenster: Markieren im Fenster, Vollbildprogramme | echter Lauf | kein Hänger, danach wird richtig gelesen |
| 11 | CMD-Fenster über die Kommandozeile („run“), auch mit Eingabe in ein Python-Programm | echter Lauf | in Ordnung, Umlaute richtig |
| 12 | Strg+C bei „run“ mit CMD-Fenster | echter Lauf | Rückgabewert 3. Das Fenster bleibt mit seinem Programm offen, so steht es im Handbuch |
| 13 | CMD-Fenster über einen MCP-Client mit Rückfrage und über den Startweg der Auslöser | Test (vorübergehend) | in Ordnung. Die Zeitsteuerung selbst wurde nicht ausgelöst |
| 14 | Skripte: PowerShell, DOS, VBScript, JScript, Python (Umlaute, Fehler, Exitcode, Zeitlimit, Sprungmarken, Arbeitsordner) | Test, echter Lauf | vier Fehler gefunden, behoben |
| 15 | Skripte mit besonderen Zeichen im Ordner für temporäre Dateien (Leerzeichen & ! ^ % ; ' und Klammern) | Test, echter Lauf | Fehler bei DOS-Befehlen gefunden, behoben |
| 16 | Programm starten: Exitcode, Variablen, relative Pfade, Zeitlimit, fehlendes Programm, fehlender Ordner | Test, echter Lauf | zwei Fehler gefunden, behoben |
| 17 | Prozess warten und beenden, Umgebungsvariablen (nur eigener Prozess), Ping, Dienste (nur lesend) | echter Lauf | in Ordnung |
| 18 | Bildschirmfoto, Auflösung und Standarddrucker lesen, kaputte Tondatei, Drucken einer fehlenden Datei | echter Lauf | in Ordnung, verständliche Meldungen |
| 19 | Dialoge: Formular, Liste, Datum, Zahleneingabe, Meldung | Test, echter Lauf | ein Fehler im Formular gefunden, behoben |
| 20 | Tasten senden: unbekannte Taste, offene Klammer | echter Lauf | verständliche Meldungen, nichts gesendet |
| 21 | Fenster, UI-Elemente, Selektoren, Maus und Tastatur, Windows-Schnittstellen | Codeprüfung, vorhandene Tests | nichts Neues gefunden |
| 22 | Abschluss: Tests des Bereichs, Skripttests, UiFixTests, Aktualität der Aktionsreferenz | Test | 51 von 51 bestanden |

### Gefundene Fehler, alle behoben

| Version | Auswirkung für den Benutzer | Nachweis | Schwere |
| --- | --- | --- | --- |
| v0.0.270 | Im CMD-Fenster wurde nach „cls“, bei vollem Puffer oder nach dem Ändern der Größe nichts oder alles noch einmal gelesen. „Auf Text warten“ lief dann ins Leere. | Cmd_window_keeps_its_place_when_the_same_text_comes_again, Cmd_window_keeps_its_place_when_its_size_changes | hoch |
| v0.0.272 | VBScript und JScript mit „WScript.Echo“ brachen ohne Meldung ab: keine Ausgabe, Exitcode 0, der Flow lief als erfolgreich weiter. Schon die Vorgabe der Aktion war betroffen. | VBScript_and_JScript_return_their_output_and_code | hoch |
| v0.0.271 | Im CMD-Fenster waren Umlaute aus UTF-8-Dateien falsch, und „echo … > Datei“ schrieb eine andere Kodierung als die unsichtbare Sitzung. | Cmd_window_uses_UTF_8_like_the_hidden_session | mittel |
| v0.0.274 | Ein PowerShell-Skript mit einem Schreibfehler lief gar nicht, galt aber als erfolgreich. | A_PowerShell_script_with_a_typing_error_fails | hoch |
| v0.0.273 | „DOS-Befehl ausführen“ scheiterte immer, wenn der Pfad des Benutzerordners Zeichen wie & enthält. | A_DOS_command_runs_from_any_folder_for_temporary_files | mittel |
| v0.0.275 | Fehlte der angegebene Arbeitsordner, liefen Skripte und Programme ohne Hinweis in einem anderen Ordner. | A_missing_working_folder_is_reported | mittel |
| v0.0.276 | „Programm starten“ fand eine Datei im Flow-Ordner nicht, wenn nur ihr Name angegeben war. | A_document_in_the_flow_folder_opens_by_its_name | niedrig |
| v0.0.277 | Ein Kästchen im eigenen Formular blieb leer, wenn die Vorgabe eine Ja/Nein-Variable war. | A_form_takes_a_boolean_variable_as_the_default_of_a_checkbox | mittel |

Jeder genannte Test schlug mit dem alten Code fehl. Ausnahme: Für v0.0.273 wurde der Fehler zuerst in einem echten Lauf gezeigt und der Test danach geschrieben.

### Offen

- **Emojis im CMD-Fenster** werden als � gelesen. Windows gibt sie über seine Konsolenschnittstelle nicht heraus. Der Text daneben stimmt, die unsichtbare Sitzung liest sie richtig.
- **„arp -?“ und „route -?“** zeigen im CMD-Fenster seit v0.0.271 � statt Umlauten, weil sie UTF-8 nicht beherrschen. Dafür stimmen UTF-8-Dateien und Programme wie Python.
- **Tabulator in „In CMD-Sitzung schreiben“** löst im Fenster die Ergänzung von Dateinamen aus, statt als Zeichen anzukommen. Eine Korrektur nähme sie auch dem Benutzer weg.
- **Laufzeitfehler in VBScript** (zum Beispiel Division durch Null) brechen den Flow nicht ab, weil Windows dafür den Exitcode 0 liefert. Die Meldung steht seit v0.0.272 in der Fehlerausgabe. Ein Abbruch würde vorhandene Flows ändern.
- **AblaufPilot wird gewaltsam beendet** (Task-Manager): Das CMD-Fenster bleibt mit seinem Programm offen, so wie nach jedem Flow.

### Nicht geprüft

- Herunterfahren, Abmelden, Sperren, Dienste starten oder anhalten, Auflösung oder Drucker ändern, systemweite Variablen: hätten den laufenden PC verändert.
- Echte Maus- und Tastatureingaben über die vorhandenen Tests hinaus: der PC war möglicherweise in Benutzung.
- „Als Administrator starten“: braucht eine Bestätigung am Bildschirm.
- Andere Windows-Versionen, andere Anzeigesprachen, mehrere Bildschirme: standen nicht zur Verfügung.

## 4. Browser, Webdienste, Web-Aufzeichnung

### Geprüft

| Nr | Was wurde geprüft | Wie | Ergebnis |
| --- | --- | --- | --- |
| 1 | Browser-, Web-Aktionen, Recorder und Overlay gelesen, Browser-Kapitel des Handbuchs verglichen | Codeprüfung | Verdachtsfälle danach einzeln nachgestellt |
| 2 | Adressen, Zeichensätze, Weiterleitung mit Anmeldung, Dateinamen, SOAP | Test mit lokalem Server | 6 Fehler, behoben |
| 3 | Anmeldung wird nicht an einen anderen Server weitergegeben | Test mit lokalem Server | in Ordnung |
| 4 | Status 500 mit und ohne „als Fehler werten“, HEAD, nicht erreichbarer Server | echter Lauf, lokal | in Ordnung |
| 5 | Zeitüberschreitung bei stockender Antwort, unübliche Zeichensatznamen | Test | in Ordnung |
| 6 | Ausfüllen, Tippen, Datumsfelder, Kontrollkästchen, Auswahl, Hochladen | Test, unsichtbares Edge | 4 Fehler, behoben |
| 7 | Tabellen und Listen auslesen, Blättern (Nachladen, neue Seite, geleerte Tabelle, Ladeklasse) | Test und echter Lauf, unsichtbares Edge | 2 Fehler, behoben |
| 8 | Eingebettete Seiten (srcdoc), Shadow DOM, Zurück, JavaScript-Formen, falscher Selektor | echter Lauf, unsichtbares Edge | in Ordnung |
| 9 | Download über einen Link, der einen neuen Tab öffnet | Test, unsichtbares Edge | in Ordnung |
| 10 | Warten auf einer Seite, die sich ständig neu lädt | Test, unsichtbares Edge | in Ordnung |
| 11 | Verbinden mit einem gerade aufgehenden Tab | echter Lauf, unsichtbares Edge | in Ordnung |
| 12 | Anhalten beim Laden, Blättern und in hängendem JavaScript | echter Lauf, unsichtbares Edge | 3 Läufe endeten zusammen nach rund 19 s, davon je 6 s bis zum Anhalten |
| 13 | Aufräumen des unsichtbaren Browsers: 12 Läufe nacheinander, dann 72 Starts mit je 6 gleichzeitig | echter Lauf | nacheinander sauber, unter Last 8 Ordner nicht rechtzeitig gelöscht, behoben |
| 14 | Web-Recorder: Klick, Doppelklick, Eingabe, Eingabemaske, Kennwort, Mehrfachauswahl, Rückfrage, Link zur nächsten Seite | Test, unsichtbares Edge | 5 Fehler, behoben; Eingabemaske, Kennwort und Link in Ordnung |
| 15 | Windows-Recorder und Overlay | Codeprüfung; Tippen auch per Test | keine Fehler gefunden |

Abschlusslauf: 52 gefilterte Tests des Bereichs (WebFixTests, ManualTests, ausgewählte IntegrationTests und RegressionTests), alle grün.

### Gefundene Fehler, alle behoben

| Version | Auswirkung für den Benutzer | Nachweis (Testname oder Schritte) | Schwere |
| --- | --- | --- | --- |
| v0.0.278 | Zeichenweise getippter Text aus Windows-Dateien bekam doppelte Zeilenumbrüche | Typing_breaks_each_line_once | mittel |
| v0.0.279 | Adressen wie firma.de/login?ziel=https://… wurden als ungültig abgelehnt | An_address_may_contain_another_one | niedrig |
| v0.0.280 | Umlaute kamen beim Dienst falsch an, wenn der Inhaltstyp z. B. ISO-8859-1 nannte | The_body_is_sent_in_the_named_charset | mittel |
| v0.0.281 | Nach einer Weiterleitung auf demselben Server ging die Anmeldung verloren (Status 401) | Sign_in_survives_a_redirect_on_the_same_server | hoch |
| v0.0.282 | Umlaute in CSV/XML/HTML-Antworten ohne genannten Zeichensatz wurden zu „�“ | Umlauts_are_read_without_a_named_charset | mittel |
| v0.0.283 | Aufrufe mit XML-Kopfzeile oder Elementen wie GetEnvelope gingen als ungültiges SOAP hinaus | Soap_wraps_what_is_no_envelope | niedrig |
| v0.0.284 | Dateinamen mit Umlaut wurden unleserlich, unquotierte Namen mit Leerzeichen ignoriert | Downloads_get_the_name_the_server_says | niedrig |
| v0.0.285 | Bei langsamem Blättern wurde dieselbe Seite mehrfach gelesen, spätere fehlten; ein wirkungsloser „Weiter“-Knopf vervielfachte die Daten | Slow_next_pages_are_not_read_twice, A_next_button_that_does_nothing_ends_the_reading | hoch |
| v0.0.286 | Werte standen bei verbundenen Zellen in der falschen Spalte | Merged_cells_do_not_shift_the_columns | hoch |
| v0.0.287 | Hochladen über 50 MB brach mit einer englischen Meldung ab | Large_files_can_be_uploaded | mittel |
| v0.0.288 | Hinter der Beschriftung versteckte Kästchen und Optionsfelder liefen in die Zeitüberschreitung | Check_boxes_hidden_behind_their_label_can_be_set | mittel |
| v0.0.289 | Knöpfe, die mit dem Klick verschwinden, wurden nur nach ihrer Position gemerkt | A_button_that_vanishes_with_the_click_keeps_its_name | mittel |
| v0.0.290 | Ein Doppelklick wurde als zwei einzelne Klicks aufgezeichnet | A_double_click_is_recorded_as_one | mittel |
| v0.0.291 | Von mehreren gewählten Einträgen wurde nur der erste aufgezeichnet | Several_chosen_entries_are_all_recorded | mittel |
| v0.0.292 | Zuletzt getippter Text fehlte nach „Fertig“; Text in frei bearbeitbaren Feldern fehlte ganz | Text_typed_last_is_recorded, Editable_text_is_recorded | hoch |
| v0.0.293 | Rückfragen der Seite wurden beim Aufzeichnen sofort mit „Abbrechen“ beantwortet | A_question_of_the_page_stays_open_while_recording | mittel |
| v0.0.294 | Datumsfelder blieben bei „31.12.2026“ ohne Meldung leer | Date_fields_take_dates_as_people_write_them | hoch |
| v0.0.295 | Unter Last blieben Profilordner des unsichtbaren Browsers im Temp-Verzeichnis liegen | An_invisible_browser_removes_its_profile_even_when_files_are_free_late | mittel |

Jeder genannte Test schlug vor der Korrektur fehl.

### Offen

- Rückfragen der Seite („Sicher?“) werden im laufenden Flow immer mit „Abbrechen“ beantwortet. Aufgezeichnete Flows mit einer solchen Rückfrage tun beim Abspielen also nicht dasselbe. Nötig wäre eine Einstellung oder Aktion, das ist eine neue Funktion.
- Öffnet ein Link einen neuen Tab, zeichnet der Recorder die Schritte darin ohne Tabwechsel auf. Beim Abspielen werden sie im ersten Tab gesucht. Eine Korrektur braucht eine Entscheidung, wie der Tab wiedergefunden wird.
- „Download-Link anklicken“ überschreibt eine vorhandene Datei mit gleichem Namen ohne Meldung. Nicht geändert, weil Flows sich darauf verlassen können.
- Webdienst-Aufrufe senden keinen User-Agent. Manche Dienste könnten das ablehnen; hier nur das Fehlen belegt.
- „Seite Text enthält“ findet Text in eingebetteten Seiten nicht, die Element-Aktionen dagegen schon.
- „Webseite öffnen“ mit einer Adresse, die einen Download auslöst, endet mit der englischen Meldung „Download is starting“.
- Spaltenangaben bei „Daten von Webseite auslesen“ nehmen nur reines CSS, nicht :text-is(…).
- „3,5“ in einem Zahlenfeld einer Webseite wird mit englischer Meldung abgelehnt.
- Knöpfe, deren Text in einem inneren Element steht, merkt sich der Web-Recorder nur nach ihrer Position.

### Nicht geprüft

- Hinweisleiste, Rahmen und eine echte Aufnahme von Hand: braucht jemanden am Bildschirm. Der sichtbare Browser lief nur in einem Ablauf der Schlussprüfung.
- PDF aus dem sichtbaren Browser: nicht nachgestellt.
- Google Chrome: alle Läufe mit Microsoft Edge.
- HTTPS, Zertifikate und Proxy: nur lokale Server ohne Verschlüsselung.

## 5. Auslöser, Agenten-Anbindung, Kommandozeile, Verlauf

### Geprüft

| Nr | Was wurde geprüft | Wie | Ergebnis |
|---|---|---|---|
| 1 | Freigabe umgehen über den Windows-Kurznamen eines Flow-Ordners | Test | Fehler gefunden, behoben |
| 2 | Vertrauliche Standardwerte beim Ändern durch einen Agenten | Test | Fehler gefunden, behoben |
| 3 | save_element ohne Zustimmung zum Ansehen eines Programms | Test | Fehler gefunden, behoben |
| 4 | Größe des Verlaufs bei einer Fehlermeldung von 1 MB | Test | Fehler gefunden, behoben |
| 5 | 12 gleichzeitige Läufe über die Kommandozeile, davor 5 einzelne | Echter Lauf und Test | Vorher 9 von 17 Einträgen im Verlauf, behoben |
| 6 | Rückgabewerte der Kommandozeile: Erfolg, Fehler, beschädigter oder fehlender Flow, fehlender Name, reservierter Name | Echter Lauf | In Ordnung (0, 1, 2) |
| 7 | Falsch geschriebener Eingabename auf der Kommandozeile | Echter Lauf und Test | Fehler gefunden, behoben |
| 8 | Auslöser, dessen Flow gelöscht wird und wiederkommt | Test; das Löschen auch im echten Lauf | Fehler gefunden, behoben |
| 9 | Auslöserdatei mit leeren Angaben (4 Varianten) | Test | Fehler gefunden, behoben |
| 10 | Flow-Liste für Agenten bei 150 Flows und 3 Auslösern | Test | Vorher 21 s, danach 3 s samt Vorbereitung |
| 11 | Agent über „AblaufPilot mcp“, Programm nicht vorher gestartet: speichern, starten, Auslöser setzen, Listen lesen | Echter Lauf | In Ordnung, verbunden nach 1,9 s |
| 12 | Zeitplan „jede Minute“ | Echter Lauf | Ein Termin, pünktlich zur vollen Minute gestartet |
| 13 | Zeitplan 31. Februar | Echter Lauf und Test | Wurde still angenommen, behoben |
| 14 | Berechnung bei Zeitumstellung, Monatsende und Jahreswechsel | Einmaliger Test nur der Rechenbibliothek mit den Daten 2026 | In Ordnung: 02:30 läuft im März um 03:00, im Oktober einmal |
| 15 | 300 und 1500 neue Dateien auf einmal, auch mit langen Namen | Einmaliger Test | In Ordnung: je Datei genau ein Lauf |
| 16 | Stopp-Tastenkombination als Auslöser | Echter Lauf | Wird abgelehnt |
| 17 | Papierkorb auf einem mit „subst“ angelegten Laufwerk, Vergleich mit C: | Echter Lauf des gleichen Windows-Aufrufs, nicht über die Oberfläche | Fehler bestätigt, siehe Offen |
| 18 | Api, Runs, Triggers, Approvals, AgentHost, AgentRuns, AgentTools, Data, Manual, Program, MainWindow, Home | Codeprüfung | Auffälligkeiten einzeln nachgestellt (oben) oder unter Nicht geprüft |
| 19 | tools/*.ps1 außer icon.ps1 | Codeprüfung, nicht ausgeführt | Kein Fehler nachgewiesen |
| 20 | Abschluss: gefilterte Tests | Test | 133 von 133 bestanden |
| 21 | Abschluss: Tests der Oberfläche | Test | 65 von 65 bestanden |

### Gefundene Fehler, alle behoben

Tests in tests/AblaufPilot.Tests/AppFixTests.cs.

| Version | Auswirkung für den Benutzer | Nachweis | Schwere |
|---|---|---|---|
| v0.0.296 | Ein Agent konnte einen Flow mit Auslöser ohne Rückfrage ändern | Test: Flow über Kurznamen ändern | hoch |
| v0.0.297 | Ein Agent konnte einen vertraulichen Standardwert sichtbar machen, oder der Wert ging verloren | Test: Variable mit Maske speichern | hoch |
| v0.0.298 | Ein Agent erfuhr ohne Zustimmung, ob ein Element in einem Fenster existiert | Storing_an_element_does_not_tell_what_is_in_a_window | mittel |
| v0.0.299 | Eine lange Fehlermeldung machte den Verlauf 1 MB groß | Test: Fehlermeldung mit 1 MB | mittel |
| v0.0.300 | Ein Tippfehler im Eingabenamen startete den Flow mit dem Standardwert, Rückgabewert 0 | „run“ mit falsch geschriebenem --input | mittel |
| v0.0.301 | Gleichzeitige Läufe fehlten im Verlauf | 12 Läufe über die Kommandozeile gleichzeitig | mittel |
| v0.0.302 | Ein Auslöser zeigte nicht an, dass sein Flow gelöscht ist | Test: Flow löschen und zurückholen | mittel |
| v0.0.303 | Leere Angaben in der Auslöserdatei verhinderten den Start der Auslöser | Test mit 4 Varianten | niedrig |
| v0.0.304 | Die Flow-Liste für Agenten dauerte 21 s | Test: 150 Flows, 3 Auslöser | niedrig |
| v0.0.305 | Ein Zeitplan, der nie eintritt, wurde ohne Hinweis gespeichert | A_schedule_that_never_comes_is_refused | niedrig |

### Offen

- **Papierkorb:** Auf dem subst-Laufwerk löscht Windows endgültig und meldet trotzdem Erfolg; auf C: landete der Ordner im Papierkorb. Das Programm würde in beiden Fällen den Papierkorb nennen. Nicht behoben, weil zu entscheiden ist, ob dann gefragt, gewarnt oder abgebrochen wird, und weil auch Dateiaktionen betroffen sind.

### Nicht geprüft

- Echter USB-Stick und Netzlaufwerk: nicht vorhanden bzw. nicht benutzt.
- Zeitumstellung, Wechsel der Zeitzone und Standby im laufenden Programm: hätte das System verändert.
- Autostart: hätte das echte Benutzerprofil verändert.
- Freigabedialog in der Oberfläche von Hand: nur über Tests geprüft.
- Dateiauslöser bei Programmen, die beim Speichern umbenennen (Office), und bei Browser-Downloads: nur im Code gesehen.
- Strg+C auf der Kommandozeile (Rückgabewert 3): nur im Code gesehen.
- Datenordner einmal mit und einmal ohne Schrägstrich am Ende angegeben (zwei Instanzen möglich): nur im Code gesehen.

## 6. Oberfläche

### Geprüft

| Nr | Was wurde geprüft | Wie | Ergebnis |
|---|---|---|---|
| 1 | Gesamter Code unter ui/src (ohne tours.ts) und die Schnittstelle in Api.cs | Codeprüfung | Verdachtsliste, danach einzeln nachgestellt |
| 2 | Vorhandene und neue Tests der Oberfläche | Test (vitest) | vorher 65, am Ende 69 Tests bestanden |
| 3 | Bau der Oberfläche mit Typprüfung | npm run build | fehlerfrei |
| 4 | Fehlerbehandlung einer Aktion: Ziel umbenannt, Abstand als Kommazahl | echter Lauf | 2 Fehler, behoben |
| 5 | Auslöser: Formular, Flow fehlt, Wechsel der Art nahe am unteren Rand, Tastatur | echter Lauf | 2 Fehler, behoben |
| 6 | Kennwort in Schrittliste, Befehlssuche und Vorschlag des Assistenten | echter Lauf und Test | Fehler, behoben |
| 7 | Auswahl mit Umschalt+Pfeil und Umschalt+Ende | echter Lauf und Test | Fehler, behoben |
| 8 | Zuklappen eines Blocks mit gewählter Aktion, danach Pfeil und Entf | echter Lauf | Fehler, behoben |
| 9 | Ziehen: mehrere Aktionen in einen leeren Block, Wenn samt Sonst, Abbruch mit Esc, aus der Bibliothek in einen Block | echter Lauf | in Ordnung |
| 10 | Aktion am alten Platz loslassen | echter Lauf und Test | Fehler, behoben |
| 11 | Kopieren, Ausschneiden, Einfügen, auch in einen anderen Flow mit UI-Element | echter Lauf | in Ordnung |
| 12 | Rückgängig und Wiederholen beim Tippen, Schreibmarke mitten im Text | echter Lauf | in Ordnung |
| 13 | Rückgängig nach Umbenennen von UI-Element und Subflow | echter Lauf und Test (Subflow) | 2 Fehler, behoben |
| 14 | Menüs und Aufklappfenster: Esc, Auswahl, Klick daneben, Fokus danach, Variable einfügen | echter Lauf | Fehler beim Fokus, behoben |
| 15 | Aufklappfenster, wenn das Programm in den Hintergrund geht | echter Lauf (Ereignis ausgelöst) | Fehler, behoben |
| 16 | Frühere Versionen bei der untersten Karte | echter Lauf | Fehler, behoben |
| 17 | Viele Subflows: Sprung zu einem Hinweis, neuer Subflow | echter Lauf | Fehler, behoben |
| 18 | Hilfe: Suche, Sprung zu je zwei Abschnitten aus 17 Kapiteln und zu Aktionen, zurück, schließen | echter Lauf mit dem deutschen Handbuch | Fehler beim Sprung, behoben |
| 19 | Flow umbenennen bei langsamem Host und gleichzeitiger Änderung | echter Lauf | in Ordnung, nichts verloren |
| 20 | Speichern schlägt fehl, Flow schließen, danach klappt es wieder | echter Lauf | in Ordnung, Flow bleibt offen |
| 21 | Ein Agent ändert den offenen Flow, Rückgängig aus der Meldung | echter Lauf | in Ordnung |
| 22 | Haltepunkt in einem anderen Subflow, F5, F10, Umschalt+F5 | echter Lauf | in Ordnung |
| 23 | Anfrage eines Agenten: viele Einträge, Sperre gegen versehentliches Ja bei der nächsten Anfrage | echter Lauf, Bild | in Ordnung |
| 24 | Assistent: Flow gewechselt, während die Antwort läuft | echter Lauf | in Ordnung |
| 25 | Führung „Dein erster Flow“, erste zwei Stationen, Esc | echter Lauf | in Ordnung |
| 26 | Englische Texte auf den Hauptseiten und in den Reitern rechts, Sprachwechsel im Designer | echter Lauf | in Ordnung bis auf die Trennleisten, behoben |
| 27 | Namen der Felder für Vorleseprogramme | echter Lauf | Fehler, behoben |
| 28 | Dunkles Design, langer Flow-Name, lange Texte, langer Fehlertext, Fenster 1000 × 640 | echter Lauf, Bilder (Fehlertext nur Maße) | in Ordnung, nichts läuft über |
| 29 | Weniger Bewegung: Menü und Protokoll | echter Lauf | in Ordnung |
| 30 | Flow mit 1500 Aktionen, gebaute Fassung | echter Lauf, gemessen | etwa 54 ms je Zeichen, 18 ms je Pfeiltaste |

### Gefundene Fehler, alle behoben

| Version | Auswirkung für den Benutzer | Nachweis (Testname oder Schritte) | Schwere |
|---|---|---|---|
| v0.0.306 | Ein direkt eingetragenes Kennwort stand lesbar in der Schrittliste und war über Strg+K zu finden. | „a password in a step is hidden in lists, a variable is not“; Aktion mit Kennwort anlegen, Liste ansehen | hoch |
| v0.0.307 | „1.5“ oder „0.5“ als Abstand zwischen Wiederholungen wurde zu 5 Sekunden. Mit Komma ging es. | Bei Fehler, Wiederholen 2, Abstand „1.5“ tippen | mittel |
| v0.0.308 | Zeigte ein Fehlerziel, eine Auswahl oder ein Auslöser auf etwas, das es nicht mehr gibt, stand im Feld ein anderer Eintrag. Gab es nur diesen einen, ließ er sich nicht wählen. | Fehlerziel „A“, Sprungmarke in „B“ umbenennen, Feld ansehen | mittel |
| v0.0.309 | Die Liste früherer Versionen lag bei unteren Karten außerhalb des Fensters. | Fenster 1000 × 600, unterste Karte, Frühere Versionen | mittel |
| v0.0.310 | Nach Esc oder einem Menübefehl reagierte die Schrittliste nicht mehr auf die Tastatur. | Rechtsklick, Esc, Pfeil runter | mittel |
| v0.0.311 | Umschalt+Ende wählte nur die erste und die letzte Aktion, Umschalt+Pfeil zurück verkleinerte nicht. | „selects everything between the fixed end and the target“ | mittel |
| v0.0.312 | Nach dem Zuklappen löschte Entf eine unsichtbare Aktion im Block. | Aktion im Block wählen, Block zuklappen, Entf | mittel |
| v0.0.313 | Eine Aktion kurz anheben und am alten Platz loslassen verwarf alles, was sich wiederholen ließ. | „dropping something where it already is changes nothing“ | mittel |
| v0.0.314 | Nach dem Rückgängigmachen zeigte das Formular eines UI-Elements den neuen Namen und benannte es beim Verlassen erneut um. | Element umbenennen, Strg+Z im Feld „Art“, Namensfeld anklicken und verlassen | mittel |
| v0.0.315 | Das Formular für ein UI-Element oder eine Variable ging zu, sobald man in ein anderes Programm wechselte. | Formular öffnen, Fenster verliert den Fokus | niedrig |
| v0.0.316 | Bei vielen Subflows blieb der Reiter des gezeigten Subflows außer Sicht. | 13 Subflows, neuen anlegen oder Hinweis anklicken | niedrig |
| v0.0.317 | Ein Treffer in der Hilfe sprang in langen Kapiteln an die falsche Stelle, zum Beispiel bei „Datum und Uhrzeit“. | Hilfe, Suche nach der Überschrift, Treffer anklicken | mittel |
| v0.0.318 | Zwölf Felder in kleinen Formularen hatten für Vorleseprogramme keinen Namen, die Trennleisten hießen „left“, „right“ und „drawer“. | Prüfung aller sichtbaren Felder im Browser | niedrig |
| v0.0.319 | Rückgängig nach dem Umbenennen eines Subflows sprang in den Haupt-Flow. | „undoing the rename of a subflow keeps that subflow open“ | niedrig |

### Offen

- **Befehle während eines Laufs:** Endet ein Flow, während die Befehle (Strg+K) offen sind, verschiebt sich die Liste und ein anderer Befehl ist markiert. Nicht behoben, weil dafür die Markierung umgebaut werden müsste. Niedrig.
- **Subflow namens „Haupt“:** Der Name wird angenommen, dann gibt es zwei Reiter „Haupt“. Nicht behoben, weil ein Verbot vorhandene Flows treffen könnte. Niedrig.
- **F5 zweimal sehr schnell:** Antwortet der Host langsam (nachgestellt mit 300 ms), geht der Start zweimal an ihn. Was das Programm daraus macht, ist nicht geprüft.
- **Menü und Strg+K:** Ein offenes Rechtsklickmenü bleibt unter den Befehlen stehen, bis man klickt oder Esc drückt. Niedrig.
- **Kennwort im Eingabefeld:** Rechts im Feld der Aktion bleibt es lesbar. Das ist so gebaut, weil dort auch Variablen stehen.

### Nicht geprüft

- Die meisten Punkte im fertigen Programm: Sie liefen in der gebauten Oberfläche mit nachgebautem Programmkern. In der fertigen EXE liefen nur die Abläufe aus der Schlussprüfung.
- Aufzeichnen, Element auf dem Bildschirm zeigen und Bildauswahl: brauchen das echte Programm und sichtbare Fenster.
- Drucken des Handbuchs und die übrigen Führungen: aus Zeitgründen nicht im Browser geprüft.
- Ein echtes Vorleseprogramm und hoher Kontrast.
- Die englische Fassung des Handbuchs in der Hilfe.

## 7. Eingebauter Assistent

### Geprüft

| Nr | Was wurde geprüft | Wie | Ergebnis |
|---|---|---|---|
| 1 | 60 eigene Wünsche, nicht aus der Auswertung (deutsch und englisch, neue Flows, Änderungen, mehrere Runden, vage, mit Tippfehlern, großer Flow) | echter Lauf mit dem Modell, Flow gelesen, harmlose Flows in einem Testordner ausgeführt | Letzter kompletter Durchgang: 41 richtig, 19 falsch, unvollständig oder zu vage. Danach zwei weitere Fehler behoben und drei Korrekturen erweitert |
| 2 | 10 dieser Wünsche nach den letzten Korrekturen noch einmal (f07, f10, e06, n05, n13, c12, c14, c16, c17, c22) | echter Lauf | 8 richtig, c14 nur zur Hälfte, c22 falsch, aber mit Warnung |
| 3 | Vorhandene Auswertung „Erstellen" mit dem Endstand | echter Lauf | 57/58, gleich wie vorher (57/58) |
| 4 | Vorhandene Auswertung „Ändern" mit dem Endstand | echter Lauf | 64/68, gleich wie vorher (64/68) |
| 5 | Die 4 falschen Fälle aus „Ändern" (27, 32, 45, 58) mit altem und neuem Stand verglichen | echter Lauf | Alle 4 sind auch im alten Stand falsch. Fall 27 ist jetzt weiter vom Ziel entfernt, gibt dafür aber einen Hinweis aus |
| 6 | Kennwörter und Schlüssel in Nachbesserungen an das Modell | Test | Leck gefunden und behoben |
| 7 | Kennwörter in Flow-Übersicht, Fehlererklärung und Standardwerten von Variablen | Codeprüfung | Kennwortfelder und Anmeldezeilen in Kopfzeilen werden verdeckt, von Variablen geht nur der Name an das Modell |
| 8 | Jede der 29 Korrekturen einzeln: neuer Test ohne Korrektur rot, mit Korrektur grün | Test | bei allen 29 bestätigt |
| 9 | AssistantRepairTests, EditTests und AppTests am Ende | Test | 140 bestanden, 0 fehlgeschlagen |

### Gefundene Fehler, alle behoben

| Version | Auswirkung für den Benutzer | Nachweis | Schwere |
|---|---|---|---|
| v0.0.320 | Der Assistent schickt verborgene Kennwörter und Schlüssel auch dann nicht an das Modell, wenn er eine Änderung nachbessert | Hidden_values_stay_hidden_in_what_goes_back_to_the_model | hoch |
| v0.0.321 | „Nur PDFs“ und „Lass die Bilder weg“ wirken bei Änderungen durch den Assistenten auch dann, wenn er die Bedingung zuerst an die falsche Stelle setzt | A_condition_with_a_step_that_does_nothing_is_put_around_the_copying | hoch |
| v0.0.322 | „Überspring …“ entfernt bei Änderungen durch den Assistenten keinen vorhandenen Schritt mehr | Skipping_one_entry_never_loses_the_step | hoch |
| v0.0.323 | Der Assistent prüft den Namen einer Datei im Zielordner richtig, statt den ganzen Pfad an den Ordner anzuhängen | The_path_of_a_file_never_ends_up_inside_another_path | mittel |
| v0.0.324 | Mehrere Spalten in einem Text schreibt der Assistent mit richtig gesetzten Prozentzeichen | Percent_signs_around_several_columns_are_put_right | mittel |
| v0.0.325 | „Sonst nichts“ in einem Wunsch fügt keinen erfundenen Schritt mehr ein | Otherwise_nothing_needs_no_steps | niedrig |
| v0.0.326 | „Starte das Programm, falls es nicht läuft“ startet es wirklich dann, wenn es nicht läuft | A_program_is_started_when_it_does_not_run | mittel |
| v0.0.327 | Eine neue Excel-Mappe vom Assistenten wird unter dem gewünschten Namen gespeichert | A_new_workbook_gets_its_name_when_it_is_saved | mittel |
| v0.0.328 | Der Assistent nummeriert auch die Einträge einer Liste richtig durch | The_number_of_an_entry_is_counted | mittel |
| v0.0.329 | Namen, die der Assistent in einer Schleife sammelt, stehen danach untereinander statt als Formel im Text | Texts_are_collected_line_by_line | mittel |
| v0.0.330 | Ersetzt der Assistent Text in einer Datei, kommt am Ende keine leere Zeile mehr dazu | A_file_written_back_gets_no_extra_line | niedrig |
| v0.0.331 | Prüft ein Flow vom Assistenten den Statuscode eines Webdienstes, bricht er bei einer Fehlerantwort nicht schon vorher ab | A_status_that_is_checked_does_not_stop_the_flow_before | mittel |
| v0.0.332 | Eine Kopie unter neuem Namen wird auch dann eine Datei statt eines Ordners, wenn der Assistent das Ziel vorher in eine Variable schreibt | A_target_given_by_a_variable_is_a_folder_too | mittel |
| v0.0.333 | Eine Meldung mit allen Einträgen einer Liste erscheint einmal statt einmal je Eintrag | All_names_in_one_message_are_shown_once | mittel |
| v0.0.334 | Der Assistent bessert nach, wenn genannte Dateiarten fehlen, ein Flow nicht wie gewünscht aufhört oder Dateien in ihren eigenen Ordner kopiert würden | What_the_wish_names_and_the_flow_misses_is_sent_back | mittel |
| v0.0.335 | Bleibt bei einem neuen Flow etwas offen, sagt der Assistent das, statt ihn als fertig auszugeben | What_could_not_be_cleared_up_is_said | mittel |
| v0.0.336 | Bei zwei Änderungswünschen in einem Satz fällt der zweite seltener unter den Tisch | The_second_half_of_a_wish_is_asked_for_again | mittel |
| v0.0.337 | Bedingungen zur Dateiendung stimmen auch, wenn der Assistent die Eigenschaft anders nennt | Endings_by_another_name_work_too | mittel |
| v0.0.338 | „Die Dateien im Ziel sollen ein Datum im Namen haben“ benennt die Kopien um und nicht mehr die Originale | A_new_name_for_the_copy_does_not_replace_the_copying | hoch |
| v0.0.339 | „Frag mich zuerst nach dem Ordner“ ersetzt keinen Schritt mehr, den der Flow noch braucht | Asking_first_keeps_what_the_other_steps_need | hoch |
| v0.0.340 | Vertauscht oder sortiert der Assistent Schritte, achtet er darauf, dass ihre Werte vorher da sind | Steps_that_come_before_their_values_are_sent_back | mittel |
| v0.0.341 | „Verschieben statt kopieren“ wird auch dann umgesetzt, wenn der Assistent zuerst nur eine Einstellung ändert | A_planned_kind_of_step_has_to_be_there | mittel |
| v0.0.342 | Mehrere Ausnahmen zugleich („ohne jpg und png“) gelten für das vorhandene Kopieren, statt daneben noch einmal zu kopieren | The_steps_inside_two_conditions_are_the_ones_that_were_there | hoch |
| v0.0.343 | Ein ZIP-Archiv verschiebt der Assistent als Datei und nicht als Ordner | An_archive_is_moved_as_a_file | mittel |
| v0.0.344 | „Die neueste Datei“ nimmt die neueste und nicht die älteste | The_first_of_a_sorted_list_is_taken | hoch |
| v0.0.345 | „Warte vorher eine Sekunde“ wartet vor dem Schritt und nicht danach | Waiting_before_something_is_not_the_last_step | niedrig |
| v0.0.346 | Der Assistent hängt sich nicht mehr minutenlang auf, wenn das Modell beim Schlusssatz kein Ende findet | The_sentence_for_the_user_has_an_end | mittel |
| v0.0.347 | Zeilenumbrüche in Texten vom Assistenten werden Zeilenumbrüche und stehen nicht als \n in der Datei | A_line_break_in_a_text_is_a_line_break | niedrig |
| v0.0.348 | „Statt der Meldung …“ setzt den neuen Schritt an die Stelle der Meldung und nicht in die Schleife davor | Instead_of_the_message_means_its_place | mittel |
| v0.0.349 | „Danke, das passt so“ baut keine Schritte mehr in den Flow, sondern wird freundlich beantwortet | „thanks are no wish for a flow“, dazu echter Lauf in der fertigen EXE | mittel |

### Offen

Alle Punkte bis auf die letzten beiden kamen in echten Läufen vor. Sie sind nicht behoben, weil eine allgemeine Korrektur ohne neue Funktion oder Sonderfall nicht in Sicht war.

- **„Nimm die Wartezeit raus und lösche am Schluss das Protokoll" (c11)** entfernt einen Schritt, der ins Protokoll schreibt, statt die Datei zu löschen. Ohne Warnung.
- **„Move the pdfs … and don't wait afterwards" (c14):** Verschieben klappt, das Warten bleibt drin. Ohne Warnung.
- **„Ersetz in config.json alpha durch beta" (f05)** legt ein neues Feld „alpha" an, statt den Wert zu ersetzen. Ohne Warnung.
- **„Für jeden Ort eine Datei mit den Namen" (n15)** schreibt ganze Zeilen als JSON statt nur die Namen und legt überflüssige Ordner an. Ohne Warnung.
- **„Alle Namen groß, sortiert speichern" (e07)** behält nur den letzten Namen, der Lauf bricht ab.
- **„Every 10 minutes …" (e09)** wartet einmal 10 Minuten und wiederholt nichts. **„Jeden Montag …" (n14)** behauptet den Zeitplan nur im Text.
- **Leere Zeilen in einer Namensliste (e02)** lassen „für jeden Namen einen Ordner" mit „Name fehlt" abbrechen.
- **„In der Schleife Bonn statt Köln prüfen" (c07)** ändert die Bedingung, die Beschriftungen nennen weiter Köln.
- **Falsch, aber mit Warnung:** Summe einer Excel-Spalte (n07), Schleifen vertauschen (c22), „falls der Ordner leer ist, hör auf" (c19), Rückgängig per Frage (c20), „Räum mal auf" (n16, sehr vage und als riskant markiert).
- **Zählen im großen Flow (c12)** war in einem Durchgang falsch und im nächsten richtig. Das Modell schwankt.
- **Geheimnisse in anderen Feldern** (Webadresse, Text, Wert einer Variable) sieht das Modell. Nur durch Codeprüfung festgestellt. Das Handbuch warnt in Kapitel 9 davor. Mehr zu verdecken würde das bisherige Verhalten ändern.

### Nicht geprüft

- Andere Modelle als gemma4:e4b und bezahlte Dienste: nicht vorgesehen.
- Flows mit Dialogen zum Auswählen, Webzugriff oder Programmstart: nur gelesen, nicht ausgeführt.
- Alle 60 Wünsche mit dem Endstand: nach den letzten Korrekturen liefen nur 10 davon und die beiden Auswertungen. Jeder Wunsch lief mit einem festen Startwert, andere Antworten des Modells sind möglich.
