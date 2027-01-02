# Browser

AblaufPilot steuert das Edge oder Chrome, das auf deinem PC installiert ist. Eine Erweiterung ist nicht nötig.

## So beginnt ein Web-Flow

1. [Browser starten](aktionen.md#browser-starten) mit der Adresse der Seite.
2. Danach Aktionen wie [Web-Element anklicken](aktionen.md#web-element-anklicken) und [Webformular-Feld ausfüllen](aktionen.md#webformular-feld-ausfüllen).
3. Am Ende auf Wunsch [Browser schließen](aktionen.md#browser-schließen).

Oder du [zeichnest die Schritte auf](04-ui-elemente.md#aufzeichnen).

## Eigenes Profil

Der Browser startet mit einem eigenen Profil, getrennt von deinem normalen. Lesezeichen und Anmeldungen von dort fehlen also. Melde dich einmal im geöffneten Fenster an, dann bleibt die Anmeldung für spätere Läufe erhalten, solange die Webseite sie nicht beendet.

Der Browser bleibt nach dem Lauf offen. Mit [Mit laufendem Browser verbinden](aktionen.md#mit-laufendem-browser-verbinden) macht der nächste Lauf dort weiter. Das geht nur mit Fenstern, die AblaufPilot gestartet hat. Hat der Flow selbst schon einen Browser, sucht die Aktion zuerst dort, auch in einem unsichtbaren.

Öffnet ein Klick einen neuen Tab, verbindet dich dieselbe Aktion mit ihm. Passen mehrere Tabs auf Titel oder Adresse, nimmt sie den ersten. Stell „Passen mehrere“ auf **Nur einen neu geöffneten nehmen, den letzten**, wenn Tabs nicht zählen sollen, die der Flow schon benutzt hat oder die schon vorher offen waren.

> [!NOTE]
> „Unsichtbar im Hintergrund“ benutzt jedes Mal ein leeres Profil. Seiten mit Anmeldung brauchen dort also die Anmeldung im Flow.

## Rückfragen der Seite

Manche Seiten fragen vor dem Löschen oder Senden „Sicher?“. Ohne Einstellung lehnt AblaufPilot solche Fragen ab. Wähl bei [Browser starten](aktionen.md#browser-starten) unter „Rückfragen der Seite“ **Bestätigen**, wenn der Flow sie annehmen soll. Das gilt dann für alle Fragen in diesem Browser, auch nach [Mit laufendem Browser verbinden](aktionen.md#mit-laufendem-browser-verbinden). Dort steht die Einstellung auf „Wie bisher“, und nur eine andere Wahl ändert sie. Beim Aufzeichnen stellt sich das von selbst ein.

## Daten auslesen

- [Web-Element auslesen](aktionen.md#web-element-auslesen) liest einen einzelnen Text, Wert oder Link.
- [Daten von Webseite auslesen](aktionen.md#daten-von-webseite-auslesen) liest eine ganze Tabelle oder Liste.

Zeig für eine Tabelle einfach auf sie, die Spalten erkennt AblaufPilot selbst. Bei wiederkehrenden Einträgen, etwa Suchergebnissen, gibst du an, was du brauchst, eine Spalte je Zeile:

```
Titel=h2
Preis=.price
Link=a@href
```

Hinter dem `@` steht ein Attribut statt des sichtbaren Textes. Gibt es einen Knopf „Nächste Seite“, trag dessen Selektor ein, dann blättert AblaufPilot selbst weiter.

Manche Seiten halten Zeilen bereit, die sie nicht zeigen, etwa nach einem Filter. Mit „Ausgeblendete Zeilen weglassen“ liest AblaufPilot nur, was zu sehen ist.

## Dateien

[Download-Link anklicken](aktionen.md#download-link-anklicken) wartet, bis die Datei vollständig da ist, und legt sie in deinen Ordner. Liegt dort schon eine gleichnamige, wird sie überschrieben. Mit „Neuen Namen vergeben“ bleibt sie, und der Download heißt zum Beispiel `Rechnung (2).pdf`. [Datei auf Webseite hochladen](aktionen.md#datei-auf-webseite-hochladen) übergibt eine Datei ohne Auswahlfenster. [Webseite als PDF speichern](aktionen.md#webseite-als-pdf-speichern) macht aus der Seite ein PDF.

## Wenn etwas nicht gefunden wird

- Lädt die Seite nach? [Auf Webseiten-Inhalt warten](aktionen.md#auf-webseiten-inhalt-warten) davor hilft.
- Heißt der Selektor wie `div:nth-of-type(3)`? Dann hängt er an der Reihenfolge. Wähl das Element neu oder schreib einen festen Namen wie `button:text-is("Weiter")`.
- Bei schwierigen Seiten hilft [JavaScript auf Webseite ausführen](aktionen.md#javascript-auf-webseite-ausführen).

## Schnittstellen statt Webseite

Bietet ein Dienst eine Web-Schnittstelle, ist [Webdienst aufrufen](aktionen.md#webdienst-aufrufen) schneller und stabiler als jeder Klick. Die Antwort macht [JSON in Objekt umwandeln](aktionen.md#json-in-objekt-umwandeln) lesbar. [Aus dem Web herunterladen](aktionen.md#aus-dem-web-herunterladen) holt eine Datei ohne Browser.
