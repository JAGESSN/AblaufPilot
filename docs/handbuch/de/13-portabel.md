# Portable EXE und Umzug

AblaufPilot ist eine einzige Datei. Es gibt nichts zu installieren, und Administratorrechte sind nicht nötig.

## Starten

Leg `AblaufPilot.exe` in einen Ordner deiner Wahl und starte sie. Der erste Start dauert einige Sekunden, weil sich die EXE entpackt. Danach geht es schnell.

Nötig sind Windows 10 (Version 2004) oder neuer mit 64 Bit und die WebView2-Laufzeit von Microsoft. Bei Windows 11 ist sie dabei.

> [!NOTE]
> Die EXE ist nicht signiert. Windows SmartScreen kann deshalb beim ersten Start nachfragen, und Firmenregeln können sie blockieren.

## Der Datenordner

Neben der EXE entsteht der Ordner `AblaufPilot-Daten` mit Flows, Einstellungen, Zugangsdaten und Browserprofil. Darf AblaufPilot dort nicht schreiben, benutzt es dein Benutzerprofil und sagt dir das.

Gibt es auf dem PC schon Flows aus einer anderen Installation, bietet die leere Übersicht an, sie zu übernehmen. Die Originale bleiben, wo sie sind.

## Umziehen

So kommt AblaufPilot mit allen Flows in einen anderen Ordner, auf einen Stick oder auf einen anderen PC:

1. Beende AblaufPilot über das Symbol im Infobereich mit **Beenden**.
2. Kopier die EXE und den Ordner `AblaufPilot-Daten` an den neuen Ort.
3. Gib auf einem anderen PC die Zugangsdaten neu ein.
4. Erneuere die Einrichtung in deinen [Agenten](10-agenten.md), denn der Pfad hat sich geändert.

„Mit Windows starten“ passt sich beim nächsten Start selbst an den neuen Ort an. Gibt es mehrere Kopien, ist der Schalter nur in der an, die Windows startet.

## Neue Version

AblaufPilot fragt einmal, ob es täglich nach neuen Versionen sehen soll. Das änderst du jederzeit in den **Einstellungen** unter **Updates**. Dort suchst du mit **Jetzt suchen** auch selbst.

Gibt es eine neue Version, steht sie in der Übersicht:

1. **Was ist neu** öffnet die Seite der Version im Browser.
2. **Installieren** lädt die neue EXE, prüft sie, ersetzt die alte und startet AblaufPilot neu. Name, Ort und Datenordner bleiben. Läuft gerade ein Flow oder eine Aufnahme, klickst du danach auf **Neu starten**.
3. **Später** blendet den Hinweis auf diese Version aus. In den Einstellungen bleibt sie installierbar.

Während des Updates braucht der Ordner rund 250 MB freien Platz. Verbundene [Agenten](10-agenten.md) musst du nach dem Neustart neu verbinden.

Von Hand geht es auch: Beende AblaufPilot und ersetz die EXE.

> [!NOTE]
> Die Prüfsumme erkennt beschädigte Downloads. Sie kommt aus derselben Quelle wie die EXE und ersetzt keine Signatur.

## Entfernen

1. Schalt „Mit Windows starten“ aus.
2. Beende AblaufPilot im Infobereich.
3. Lösch die EXE und `AblaufPilot-Daten`. Damit sind auch alle Flows weg.
4. Auf Wunsch löschst du noch den entpackten Teil unter `%TEMP%\.net\AblaufPilot`, rund 310 MB.

## Was trotzdem Administratorrechte braucht

AblaufPilot läuft ohne. Einige Dinge erlaubt Windows aber nur Administratoren:

- Windows-Dienste [starten](aktionen.md#dienst-starten), [anhalten](aktionen.md#dienst-anhalten), [pausieren](aktionen.md#dienst-pausieren) und [fortsetzen](aktionen.md#dienst-fortsetzen)
- [Maus und Tastatur sperren](aktionen.md#maus-und-tastatur-sperren)
- [Umgebungsvariable setzen](aktionen.md#umgebungsvariable-setzen) und [Umgebungsvariable löschen](aktionen.md#umgebungsvariable-löschen) für „System“
- [Programm starten](aktionen.md#programm-starten) mit „Als Administrator“, dann fragt Windows nach

Programme, die selbst als Administrator laufen, kann AblaufPilot nicht bedienen, solange es normal gestartet ist.
