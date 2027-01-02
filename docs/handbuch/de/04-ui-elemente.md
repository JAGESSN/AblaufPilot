# UI-Elemente und Aufzeichnen

Damit ein Flow einen Knopf drücken kann, muss er ihn wiederfinden. Dafür merkt sich AblaufPilot ein **UI-Element**: eine Beschreibung des Knopfs, die unabhängig von seiner Position auf dem Bildschirm ist.

## Aufzeichnen

Der schnellste Weg zu einem Flow, der ein Programm bedient:

1. Klick im Designer oben auf **Aufzeichnen** und wähl **Windows-Programm**, **Webseite**, **SAP GUI** oder **SAP Fiori**.
2. Mach die Schritte einmal vor. Unten am Bildschirm zählt eine Leiste mit.
3. Klick auf **Fertig**. Die Schritte stehen im Flow, die Elemente rechts unter **Elemente**.

![Was du aufzeichnen kannst](../../bilder/aufzeichnen.png)

Aufgezeichnet werden Klicks, Kontrollkästchen, Auswahl, Eingaben in Textfelder, Eingabetaste, Esc, Pfeiltasten, `Entf`, `Pos1`, `Ende`, `Bild auf`, `Bild ab`, F-Tasten und Tastenkombinationen mit Strg. Ein Textfeld wird einmal gelesen, wenn du es verlässt, auch mit `Alt+Tab`.

Im Browser kommen die Auswahl einer Datei und der Rechtsklick dazu, wenn die Seite dabei ein eigenes Menü zeigt. Öffnet sich ein neuer Tab und du arbeitest darin weiter, verbindet sich auch der Flow mit ihm. Schließt du ihn wieder, schließt ihn auch der Flow. Der Browser verrät nur den Namen der Datei. Trag den ganzen Pfad danach im Schritt ein.

- **Einfügen:** Fügst du mit `Strg+V` in ein leeres Feld ein, nimmt der Flow später, was dann in der Zwischenablage liegt. Hast du im Feld schon etwas getippt, wird der fertige Text aufgezeichnet.
- **Pfeiltasten:** In Programmen wird jeder Tastendruck in einer Liste, einer Tabelle oder einem Menü aufgezeichnet, mehrere hintereinander stehen in einem Schritt. Der Flow zählt dann genauso weit. Ändert sich die Reihenfolge der Einträge, klick den Eintrag besser an. In einem Textfeld zählt nur der fertige Text.
- **Klick ohne Element:** Antwortet ein Programm nicht rechtzeitig, steht im Flow ein Kommentar und ein Klick auf die Stelle am Bildschirm. Ersetz ihn am besten durch [UI-Element anklicken](aktionen.md#ui-element-anklicken), denn das Fenster kann beim nächsten Mal woanders liegen.

> [!NOTE]
> Kennwörter werden nie aufgezeichnet. An ihrer Stelle steht ein Hinweis und ein leeres Feld. Setz dort [Zugangsdaten](12-datenschutz.md#zugangsdaten) ein.

Bei einer Webseite gibst du die Adresse an. Ohne Adresse geht es in dem Browser weiter, den AblaufPilot schon geöffnet hat.

Für SAP gelten ein paar Besonderheiten, siehe [Aufzeichnen in SAP GUI](18-sap.md#aufzeichnen-in-sap-gui) und [Aufzeichnen in Fiori](18-sap.md#aufzeichnen-in-fiori).

## Ein Element von Hand wählen

1. Wähl eine Aktion wie [UI-Element anklicken](aktionen.md#ui-element-anklicken) und klick am Feld auf das Fadenkreuz.
2. Zeig auf das Element. Ein blauer Rahmen zeigt, was getroffen wird.
3. Halt `Strg` und klick. `Esc` bricht ab.

Ohne `Strg` bedienst du das Programm ganz normal. So kannst du erst ein Menü öffnen und dann den Eintrag darin wählen.

## Elemente verwalten

Rechts unter **Elemente** stehen alle Elemente des Flows. Umbenennen passt alle Stellen an, die das Element benutzen. Felder aus SAP GUI tragen den Zusatz „SAP“. **Neu auswählen** ersetzt die Beschreibung, wenn sich das Programm geändert hat.

## Selektoren lesen und anpassen

Hinter jedem Element steckt ein Selektor. Für Programme sieht er so aus:

```
Window[process="notepad"] >> Edit[id="15"]
```

Er liest sich von außen nach innen: im Fenster des Prozesses „notepad“ irgendwo ein Eingabefeld mit der Kennung 15.

| Teil | Bedeutung |
| --- | --- |
| `>>` | irgendwo darin |
| `>` | direkt darin |
| `name` `id` `class` `process` | Beschriftung, Kennung, Klasse, Programmname |
| `index` | der wievielte Treffer, ab 0 |
| `=` | genau gleich |
| `*=` `^=` `$=` | enthält, beginnt mit, endet mit |
| `~=` | passt auf einen regulären Ausdruck |

Steht im Selektor etwas, das sich ändert, etwa ein Dateiname im Fenstertitel, kürz es: aus `[name="Liste März - Editor"]` wird `[name$="- Editor"]`.

Für Webseiten sind es CSS-Selektoren wie `#suche` oder `button:text-is("Weiter")`.

## Klicken ohne Maus

[Schaltfläche drücken](aktionen.md#schaltfläche-drücken) und [UI-Element anklicken](aktionen.md#ui-element-anklicken) mit „Auslösen ohne Maus“ lassen den Mauszeiger stehen. Das ist schneller und stört weniger.

## Wenn es kein Element gibt

Manche Programme verraten nichts über ihre Oberfläche, zum Beispiel Fernwartungsfenster oder Spiele. Dann bleiben:

- **Tasten:** [Tasten senden](aktionen.md#tasten-senden) mit Kürzeln wie `{Ctrl+S}`, das ist meist am zuverlässigsten.
- **Text:** [Maus auf Text bewegen (OCR)](aktionen.md#maus-auf-text-bewegen-ocr) sucht eine Beschriftung auf dem Bildschirm.
- **Bild:** [Maus auf Bild bewegen](aktionen.md#maus-auf-bild-bewegen) sucht einen Bildausschnitt.

## Auf das Programm warten

Programme brauchen Zeit. Fast jede Aktion wartet von selbst, bis ihr Element da ist; wie lange, steht in ihren Einstellungen. Zusätzlich gibt es [Auf Element warten](aktionen.md#auf-element-warten) und [Auf Fenster warten](aktionen.md#auf-fenster-warten).

> [!TIP]
> Nimm lieber eine dieser beiden Aktionen als ein festes [Warten](aktionen.md#warten). Dann läuft der Flow weiter, sobald das Programm so weit ist.
