# SAP

AblaufPilot bedient SAP auf zwei Wegen. In der Aktionsliste stehen sie unter **SAP** als zwei Reiter:

| Reiter | Wofür |
| --- | --- |
| **SAP GUI** | das Windows-Programm, das über SAP Logon startet |
| **Fiori** | SAP im Browser: Launchpad und Apps |

![SAP in der Aktionsliste, oben die beiden Reiter](../../bilder/sap.png)

> [!WARNING]
> **Stand der Prüfung:** Die SAP-Funktionen wurden nach der öffentlichen Dokumentation von SAP gebaut und nur gegen ein nachgebautes SAP getestet, nicht an einem echten System. Fiori wurde an einem nachgebauten Launchpad und an öffentlichen Beispielen der Oberflächentechnik OpenUI5 geprüft. Probier neue Flows deshalb zuerst in einem Testsystem aus.

## SAP GUI

AblaufPilot nutzt die Skript-Schnittstelle von SAP GUI. Es spricht SAP direkt an, ohne Maus und Bildpositionen. Das SAP-Fenster muss nicht vorn stehen.

### Was eingeschaltet sein muss

SAP lässt Skripte nur zu, wenn sie an zwei Stellen erlaubt sind:

| Wo | Was | Wer |
| --- | --- | --- |
| auf dem Server | Parameter `sapgui/user_scripting` steht auf `TRUE` | die SAP-Administration |
| auf deinem PC | in den Optionen von SAP GUI unter **Barrierefreiheit & Skripting > Skripting** ist es eingeschaltet | du oder die IT |

Fehlt eines davon, sagt die Aktion das. AblaufPilot schaltet diese Einstellungen nie selbst um. Ob Skripte erlaubt sind, entscheidet dein Unternehmen.

Weitere Parameter auf dem Server schränken Skripte ein:

- `sapgui/user_scripting_set_readonly`: Skripte dürfen nur lesen. Ausfüllen und Drücken melden dann einen Fehler.
- `sapgui/user_scripting_disable_recording`: Aufzeichnen ist gesperrt, Abspielen geht weiter.
- `sapgui/user_scripting_per_user`: Nur Benutzer mit der passenden Berechtigung dürfen Skripte nutzen.

Fragt SAP GUI bei jedem Zugriff nach, ob ein Skript zugreifen darf, wartet der Flow auf deine Antwort. Die Nachfrage gehört zu den Skript-Optionen von SAP GUI.

### Anmelden

1. Leg unter **Einstellungen** [Zugangsdaten](12-datenschutz.md#zugangsdaten) für SAP an.
2. Füg [Bei SAP anmelden](aktionen.md#bei-sap-anmelden) ein. Als Eintrag gibst du den Namen an, wie er in SAP Logon steht.
3. Wähl die Zugangsdaten. Bei Single Sign-on bleibt das Feld leer.

Ist SAP schon offen und du bist angemeldet, nimm [Mit laufendem SAP verbinden](aktionen.md#mit-laufendem-sap-verbinden). Sind mehrere Systeme offen, gib das System an, etwa `PRD`. Der genaue Systemname geht vor, danach gilt der Eintrag in SAP Logon oder ein Teil davon. Passen mehrere, bricht der Schritt ab und nennt sie.

Beide Aktionen liefern die Variable `SAP`. Alle weiteren Aktionen nutzen sie von selbst. Die Sitzung bleibt nach dem Flow offen; [SAP-Sitzung schließen](aktionen.md#sap-sitzung-schließen) beendet sie.

Mit `%SAP.Transaction%`, `%SAP.System%`, `%SAP.Client%` und `%SAP.Title%` liest du, wo der Flow gerade ist.

### Transaktion starten

[SAP-Transaktion starten](aktionen.md#sap-transaktion-starten) beendet wie in SAP die laufende Transaktion. Was dort nicht gesichert ist, geht verloren. Das gilt für `VA03` genauso wie für `/nVA03`.

Mit `/oVA03` öffnet SAP die Transaktion in einer neuen Sitzung, die bisherige bleibt unverändert. Die nächsten Schritte arbeiten in der bisherigen Sitzung weiter. Für die neue nimm danach [Mit laufendem SAP verbinden](aktionen.md#mit-laufendem-sap-verbinden) und gib die Transaktion an.

Auch die übrigen Befehle des Befehlsfelds gehen hier: `/n` beendet die Transaktion, `/i` schließt die Sitzung, `/nex` und `/nend` melden ab. `/nex` fragt nicht nach, Ungesichertes geht verloren.

### Aufzeichnen in SAP GUI

1. Öffne SAP und melde dich an.
2. Klick im Designer auf **Aufzeichnen** und wähl **SAP GUI**.
3. Mach den Ablauf einmal vor und klick unten auf **Fertig**.

Aufgezeichnet wird mit dem Rekorder von SAP selbst. Kennwörter kommen nie in den Flow.

### Felder auswählen

Klick an einer SAP-Aktion auf das Fadenkreuz. Zeig in SAP auf das Feld, halt `Strg` und klick. Ohne `Strg` bedienst du SAP normal weiter. `Esc` bricht ab.

Ein SAP-Feld hat eine feste Kennung wie `wnd[0]/usr/ctxtVBAK-VBELN`. Du kannst sie auch direkt eintragen. Ein `*` darin steht für einen beliebigen Teil zwischen zwei Schrägstrichen.

Bei Auswahllisten reicht ein Teil des Textes, wenn er nur zu einem Eintrag passt. Passt er zu mehreren, bricht der Schritt ab und nennt sie.

### SAP-Skripte übernehmen

Hast du schon Skripte aus dem Rekorder von SAP, klick auf **Aufzeichnen > SAP-Skript einfügen (.vbs)**. AblaufPilot liest die Datei und macht Schritte daraus. Das Skript wird dabei nicht ausgeführt. Zeilen, die keinem Schritt entsprechen, stehen als Kommentar im Flow. Haben sie mit einem Kennwort zu tun, steht dort `***` statt der Werte.

Bedingungen, Schleifen und Prozeduren (`If`, `For`, `Do`, `Select Case`, `Sub`) übernimmt AblaufPilot nicht. Die Schritte darin sind im Flow deaktiviert, damit nichts ungewollt läuft. Bau die Bedingung mit [Wenn SAP](aktionen.md#wenn-sap) oder einer Schleife nach und aktivier die Schritte danach.

Nach `On Error Resume Next` läuft ein Skript trotz Fehlern weiter, zum Beispiel wenn ein Fenster nur manchmal erscheint. Die Schritte danach stehen deshalb bei **Bei Fehler** auf **Mit nächster Aktion weitermachen**, bis im Skript `On Error GoTo 0` kommt. Ein Kommentar weist darauf hin.

Das hilft auch, wenn das Aufzeichnen an deinem System nicht klappt: Nimm in SAP auf und füg die Datei ein.

### Tabellen aus SAP

[SAP-Tabelle auslesen](aktionen.md#sap-tabelle-auslesen) liest ALV-Listen, Tabellen in Masken und Bäume. Das Ergebnis ist eine gewöhnliche Datentabelle, die du zum Beispiel [in Excel schreibst](06-excel-pdf.md).

[Zelle in SAP-Tabelle bedienen](aktionen.md#zelle-in-sap-tabelle-bedienen) findet eine Zeile nach ihrer Nummer oder nach einem Inhalt, etwa der Zeile, in der unter „Material“ die Nummer 100-200 steht.

### Meldungen von SAP

Meldet SAP einen Fehler in der Statusleiste, bricht der Schritt mit genau diesem Text ab. Soll der Flow weiterlaufen, schalt an der Aktion **Bei einer Fehlermeldung von SAP abbrechen** aus.

[SAP-Meldung lesen](aktionen.md#sap-meldung-lesen) liefert den Text, etwa eine neue Belegnummer, und die Art: `S` Erfolg, `W` Warnung, `E` Fehler, `A` Abbruch, `I` Hinweis.

## SAP Fiori

Fiori läuft im Browser. Deshalb funktionieren dort auch alle [Browser-Aktionen](05-browser.md). Die Aktionen unter **Fiori** nehmen dir mehr ab:

- Sie finden Felder und Knöpfe über ihre **Beschriftung**, zum Beispiel `Lieferant` oder `Sichern`.
- Sie warten nach jedem Schritt, bis SAP fertig geladen hat.
- Sie lesen Tabellen vollständig, auch wenn Zeilen erst beim Blättern nachkommen.

### Ein erster Fiori-Flow

1. [SAP Fiori öffnen und anmelden](aktionen.md#sap-fiori-öffnen-und-anmelden) mit der Adresse des Launchpads und deinen Zugangsdaten.
2. [Fiori-App öffnen](aktionen.md#fiori-app-öffnen) mit dem Titel der Kachel.
3. [Fiori-Feld ausfüllen](aktionen.md#fiori-feld-ausfüllen) mit der Beschriftung des Felds.
4. [In Fiori klicken](aktionen.md#in-fiori-klicken) mit dem Text auf dem Knopf.
5. [Fiori-Tabelle auslesen](aktionen.md#fiori-tabelle-auslesen).

Verlangt die Anmeldung einen zweiten Faktor, geht sie nicht allein. Melde dich dann im geöffneten Browser selbst an. AblaufPilot nutzt ein eigenes Browserprofil, das sich die Anmeldung merken kann, solange SAP sie gelten lässt.

### Aufzeichnen in Fiori

Klick auf **Aufzeichnen > SAP Fiori** und gib die Adresse an. Ohne Adresse geht es in dem Browser weiter, den AblaufPilot schon geöffnet hat. Die Anmeldung selbst wird nicht aufgezeichnet.

### Wenn eine Beschriftung mehrmals vorkommt

Dann weiß AblaufPilot nicht, welches Feld gemeint ist, und sagt das. Klick am Feld auf das Fadenkreuz und wähl das richtige mit `Strg` und Klick aus.

## Häufige Fehler mit SAP

| Meldung oder Verhalten | Ursache und Lösung |
| --- | --- |
| SAP läuft nicht | SAP Logon starten oder [Bei SAP anmelden](aktionen.md#bei-sap-anmelden) an den Anfang setzen |
| Skripte sind ausgeschaltet | siehe [Was eingeschaltet sein muss](#was-eingeschaltet-sein-muss) |
| SAP erlaubt nur Lesen | der Server lässt Ausfüllen und Drücken durch Skripte nicht zu; nur die SAP-Administration kann das ändern |
| SAP antwortet nicht | in SAP ist vielleicht eine Rückfrage offen, oder die Auswertung dauert länger: **Höchstens warten** erhöhen |
| ein SAP-Feld wird nicht gefunden | die Maske sieht anders aus als beim Aufzeichnen, etwa durch ein zusätzliches Dialogfenster: mit [Wenn SAP](aktionen.md#wenn-sap) abfangen oder das Feld neu auswählen |
| die Kachel ist nicht zu sehen | sie liegt auf einer anderen Seite des Launchpads: dorthin klicken oder statt des Titels das Ziel angeben, etwa `PurchaseOrder-manage`. Mit `#` davor gilt der Name immer als Ziel, nie als Kachel |

## Sicher mit SAP arbeiten

- Probier Flows, die etwas buchen oder ändern, zuerst im Testsystem.
- Gib dem Flow nur die Rechte, die er braucht, am besten über einen eigenen SAP-Benutzer, wenn dein Unternehmen das vorsieht.
- Prüf nach dem Sichern die Meldung, bevor der Flow weitermacht.
- Schreib die Namen von Knöpfen und Kacheln in Fiori vollständig. Ein gekürzter Name geht auch, kostet aber einige Sekunden, weil erst auf einen genau passenden gewartet wird.
- Was der Flow liest, bleibt auf deinem PC. Ausnahmen entstehen nur durch deine eigenen Schritte, einen [Assistenten bei einem Anbieter](09-assistent.md) oder einen [Agenten](10-agenten.md).

## Was noch nicht geht

- Zugriff auf SAP-Daten ohne Oberfläche, etwa über RFC oder BAPI
- SAP GUI für Java und SAP Business Client als eigenes Programm
- SAP in Fernwartungsfenstern wie Citrix, wenn AblaufPilot nicht dort läuft
- Diagramme und eingebettete Office-Dokumente in SAP GUI
