# Problemlösung

Etwas klappt nicht? Such dir die Überschrift, die zu deinem Problem passt. Darunter steht, was du der Reihe nach prüfen kannst.

## Ein Element wird nicht gefunden

- **Ist das Fenster offen?** Setz [Auf Fenster warten](aktionen.md#auf-fenster-warten) davor.
- **Hat sich das Programm geändert?** Wähl das Element unter **Elemente** neu aus.
- **Steht im Selektor etwas Veränderliches**, etwa ein Datum im Fenstertitel? [Kürz ihn](04-ui-elemente.md#selektoren-lesen-und-anpassen).
- **Läuft das Programm als Administrator?** Dann kommt AblaufPilot nicht heran. Starte das Programm normal.

## Ein Klick trifft daneben oder bewirkt nichts

Nimm [Schaltfläche drücken](aktionen.md#schaltfläche-drücken) oder „Auslösen ohne Maus“. Und lass während des Laufs die Hände von der Maus.

- **„nicht zu sehen oder verdeckt“:** AblaufPilot rollt das Element selbst ins Bild. Diese Meldung kommt, wenn danach noch etwas davor liegt oder das Fenster neben dem Bildschirm steht.
- **„deaktiviert“:** Das Element ist grau. Oft wartet davor noch ein anderes Fenster auf eine Antwort.
- **„schreibgeschützt“:** In dieses Feld kann auch ein Mensch nichts eintragen.

## Der Flow hört nicht auf

`Strg+Umschalt+F12` stoppt ihn von überall. Meist fehlt in einer Schleife [Solange](aktionen.md#solange) etwas, das die Bedingung irgendwann falsch werden lässt.

Beendest du AblaufPilot, während ein Flow läuft, stoppt es ihn vorher. Der Lauf steht als gestoppt im **Verlauf**.

## Ein Auslöser hat nicht ausgelöst

- Lief AblaufPilot zu der Zeit? Das Symbol im Infobereich muss zu sehen sein.
- Ist der Schalter in der Liste an, und steht dort ein roter Hinweis?
- Lief gerade ein anderer Flow? Dann wartet der nächste.
- War der PC im Standby? Dann steht der Lauf als verpasst im **Verlauf**.

## Zahlen oder Daten stimmen nicht

Zum Rechnen wird aus `1.234,56` erst mit [Text in Zahl umwandeln](aktionen.md#text-in-zahl-umwandeln) eine Zahl. Größer, kleiner, Filtern und Sortieren verstehen es auch so. Daten wie `31.12.2026` versteht AblaufPilot. Bei anderen Schreibweisen gibst du in [Text in Datum umwandeln](aktionen.md#text-in-datum-umwandeln) das Format an.

## Excel meldet, die Datei sei gesperrt

Sie ist in Excel offen. Schließ sie dort oder speicher unter einem anderen Namen.

## Der Browser fragt nach der Anmeldung

AblaufPilot benutzt ein eigenes Browserprofil. Melde dich dort einmal an, siehe [Browser](05-browser.md#eigenes-profil).

## SAP meldet einen Fehler

Ob Skripte ausgeschaltet sind, SAP nur Lesen erlaubt oder ein Feld fehlt: Die Ursachen und Lösungen stehen unter [Häufige Fehler mit SAP](18-sap.md#häufige-fehler-mit-sap).

## Der Assistent antwortet nicht

- Läuft Ollama? Sein Symbol steht im Infobereich.
- Ist in den Einstellungen ein Modell gewählt?
- Die erste Anfrage dauert länger, weil das Modell erst geladen wird.
- Ist der PC sehr langsam dabei? Nimm das kleinere Modell.

Mit einem Anbieter oder einer eigenen Adresse:

- **Der Schlüssel wird abgelehnt:** Erstell beim Anbieter einen neuen und hinterleg ihn in den Einstellungen. Schlüssel können ablaufen.
- **Guthaben oder Limit:** Kostenlose Modelle sind oft ausgelastet. Warte kurz, wähl ein anderes Modell oder prüf dein Guthaben beim Anbieter.
- **Das Modell gibt es nicht:** Wähl es aus der Liste. Nicht jedes Modell darin ist für jedes Konto freigegeben.
- **Die Antwort ist nicht lesbar oder abgeschnitten:** Nimm ein größeres Modell oder teil den Wunsch auf.
- **Die eigene Adresse antwortet nicht:** Läuft das Programm dort, und endet die Adresse auf `/v1`?

## Der Agent findet AblaufPilot nicht

- Ist der Zugriff in den Einstellungen eingeschaltet?
- Hast du die EXE verschoben? Dann [richte den Agenten neu ein](10-agenten.md#einrichten).
- Starte den Agenten nach dem Einrichten neu.

## AblaufPilot startet nicht

- **WebView2 fehlt:** AblaufPilot sagt das statt ein Fenster zu öffnen. Du bekommst die Laufzeit kostenlos bei Microsoft, die Adresse steht in der Meldung. Aktive Auslöser arbeiten im Infobereich weiter, sonst beendet sich AblaufPilot.
- **„Der Pfad zum Datenordner ist zu lang“:** Verschieb die EXE samt Datenordner in einen Ordner mit kürzerem Pfad. Bis rund 200 Zeichen sind in Ordnung.
- **„Das Fenster lässt sich nicht öffnen“:** Die Meldung nennt den Grund, etwa einen vollen Datenträger.
- **SmartScreen hält die EXE auf:** Sie ist nicht signiert. Bist du dir sicher, woher sie stammt, geht es über „Weitere Informationen“ weiter.
- **Die Firma blockiert sie:** Das kann nur deine IT freigeben.

## Ein Update klappt nicht

- **„GitHub ist gerade nicht erreichbar“:** Prüf die Internetverbindung. Firmennetze sperren GitHub manchmal.
- **„In diesen Ordner darf AblaufPilot nicht schreiben“:** Verschieb die EXE samt Datenordner in einen eigenen Ordner, oder lade die neue Version selbst herunter.
- **„Die neue Version ließ sich nicht starten“:** Die bisherige läuft weiter. Oft hat ein Virenscanner die neue Datei gesperrt.
- **Die EXE ist weg**, weil der PC oder der Stick mitten im Update ausfiel? Benenn `AblaufPilot.vorher.exe` im selben Ordner in `AblaufPilot.exe` um.

## AblaufPilot meldet eine beschädigte Datei

Ein Absturz des PCs oder ein anderes Programm kann eine Datei mit Auslösern, Einstellungen oder Zugangsdaten beschädigen. AblaufPilot fängt dann damit leer an und hebt die alte Datei mit der Endung `.defekt` auf. Hast du eine Sicherung, beende AblaufPilot und leg sie an ihren Platz.

## Ein Flow ist weg oder kaputt

Gelöschte Flows liegen im Papierkorb von Windows. Nach der Änderung durch einen Agenten hilft **Frühere Versionen** im Menü des Flows.
