# Variablen und Ausdrücke

Eine Variable ist ein benannter Platz für einen Wert. Aktionen legen dort ihre Ergebnisse ab, spätere Aktionen benutzen sie.

## Variablen benutzen

Schreib den Namen zwischen Prozentzeichen, in jedes Feld und auch mitten in einen Text:

```
Hallo %UserInput%, du hast %Files.Count% Dateien.
```

Der Knopf **{ }** am Feld fügt eine Variable ein. Groß- und Kleinschreibung ist bei Namen egal. Ein echtes Prozentzeichen schreibst du doppelt: `%%`.

Mit [Variable setzen](aktionen.md#variable-setzen) legst du selbst eine an. Rechts unter **Variablen** siehst du alle. Nach einem Lauf stehen dort die Werte, ein Klick zeigt Listen und Tabellen ganz. Setzt du eine Variable auf eine Liste oder Tabelle, bekommt sie eine eigene Kopie. Änderst du die eine, bleibt die andere, wie sie ist.

## Rechnen und vergleichen

Zwischen den Prozentzeichen darf gerechnet werden:

| Ausdruck | Ergebnis |
| --- | --- |
| `%Preis * 1.19%` | Preis mit 19 % Aufschlag |
| `%Menge > 10 and Land = 'DE'%` | wahr oder falsch |
| `%(A + B) / 2%` | Mittelwert |
| `%Vorname + ' ' + Nachname%` | Text, zusammengesetzt |

- Rechnen: `+` `-` `*` `/` und `mod` für den Rest
- Vergleichen: `=` `<>` `<` `>` `<=` `>=`
- Verknüpfen: `and` `or` `not`, dazu Klammern. Steht das Ergebnis nach dem linken Teil fest, wird der rechte nicht mehr ausgewertet. So geht `%Liste.Count > 0 and Liste[0] = 'A'%` auch bei einer leeren Liste gut.
- Text steht in einfachen oder doppelten Anführungszeichen: `'Text'`
- `+` addiert, sobald eine Seite eine Zahl ist und die andere wie eine aussieht. Zwei Texte hängt es aneinander. Werte aus einer CSV-Datei oder einem Eingabefenster sind Text: Aus `10` und `5` würde `105`. Zum Rechnen mit zwei solchen Werten schreibst du `%number(A) + number(B)%`. Eine Summe, die mit der Zahl 0 beginnt, zählt richtig weiter. Eine Zahl, die du in [Variable setzen](aktionen.md#variable-setzen) einträgst, ist eine Zahl.
- Ist ein Wert leer, trifft `<`, `>`, `<=` oder `>=` gegen eine Zahl oder ein Datum nie zu.
- Bei `<`, `>`, `<=` und `>=`, beim Filtern und beim Sortieren gilt dieselbe Reihenfolge: erst Zahlen, dann Daten, dann Text. Auch ein Text zählt als Datum, wenn er eindeutig eines ist, etwa `31.12.2026` oder `2026-12-31`, und als Zahl, wenn er ein Komma wie in `9,50` oder `1.234,56` hat. `1,234` ist mehrdeutig und bleibt Text, `1.500` ist wie überall 1,5. Auch mit `=` und `<>` zählt so ein Text als Zahl, wenn auf der anderen Seite eine Zahl steht: `9,50` ist gleich der Zahl 9,5. Dasselbe gilt beim Suchen, Nachschlagen und Verknüpfen und in Listen. Zwei Texte müssen genau übereinstimmen, `9,50` und `9,5` sind also verschieden.

> [!NOTE]
> Zahlen schreibst du im Ausdruck mit Punkt, also `1.19`. Kommt eine Zahl als Text wie „1.234,56“ aus einer Datei, macht [Text in Zahl umwandeln](aktionen.md#text-in-zahl-umwandeln) daraus eine echte Zahl. Tausenderpunkte müssen dabei richtig stehen: „12.5“ ist in deutscher Schreibweise ein Fehler und nicht 125. Sehr lange Zahlen aus JSON, etwa Kundennummern, bleiben Text, damit keine Ziffer verloren geht.

## Listen und Tabellen

Gezählt wird ab 0.

| Ausdruck | Bedeutung |
| --- | --- |
| `%Liste[0]%` | erster Eintrag |
| `%Liste[-1]%` | letzter Eintrag |
| `%Liste[1:3]%` | zweiter und dritter Eintrag |
| `%Liste.Count%` | Anzahl der Einträge |
| `%Tabelle[0]['Name']%` | Spalte „Name“ in der ersten Zeile |
| `%CurrentItem['Name']%` | Spalte „Name“ der aktuellen Zeile in einer Schleife |
| `%Tabelle.RowsCount%` | Anzahl der Zeilen |

Eigene Werte schreibst du so: Liste `%['a', 'b']%`, Objekt `%{'Name': 'Test'}%`, Tabelle `%{^['Name', 'Menge'], ['Apfel', 3]}%`.

Ein Objekt liest du über den Namen: `%CustomFormData.Kunde%` oder `%Antwort['Kunde']%`.

## Eigenschaften

| Art | Eigenschaften |
| --- | --- |
| Text | `Length` `ToUpper` `ToLower` `Trimmed` |
| Liste | `Count` |
| Tabelle | `RowsCount` `ColumnsCount` `Columns` |
| Datum | `Year` `Month` `Day` `Hour` `Minute` `Second` `DayOfWeek` `DayOfYear` |
| Datei, Ordner | `FullName` `Name` `NameWithoutExtension` `Extension` `Directory` `Exists` `Size` `CreationTime` `LastModified` |
| alles | `IsEmpty` |

Beispiel: `%CurrentItem.NameWithoutExtension%` in einer Schleife über Dateien.

## Funktionen

| Funktion | Wirkung |
| --- | --- |
| `upper(t)` `lower(t)` `trim(t)` | groß, klein, ohne Leerzeichen am Rand |
| `len(x)` | Länge eines Textes, einer Liste oder Tabelle |
| `contains(x, s)` | enthält? Bei Listen: gibt es den Eintrag? |
| `startsWith(t, s)` `endsWith(t, s)` | beginnt mit, endet mit |
| `replace(t, alt, neu)` | Text ersetzen |
| `split(t, trenner)` `join(liste, trenner)` | aufteilen, zusammensetzen |
| `match(t, muster)` | erster Treffer eines regulären Ausdrucks |
| `round(z, stellen)` `floor(z)` `ceil(z)` `abs(z)` | runden, abrunden, aufrunden, Betrag |
| `min(...)` `max(...)` | kleinster, größter Wert |
| `now()` `today()` | jetzt, heute |
| `format(x, muster)` | Datum oder Zahl als Text, auch wenn die Zahl als Text vorliegt |
| `if(bedingung, dann, sonst)` | einer von zwei Werten |
| `isEmpty(x)` | leer? |
| `number(x)` `text(x)` | in Zahl oder Text umwandeln |

## Datum und Uhrzeit

`%format(now(), 'dd.MM.yyyy')%` ergibt das heutige Datum, wie du es schreibst. Für Dateinamen passt `%format(now(), 'yyyy-MM-dd')%`, weil sich solche Namen richtig sortieren.

Zieht man zwei Daten voneinander ab, kommen Tage heraus. Mit [Zu Datum addieren](aktionen.md#zu-datum-addieren) rechnest du Tage oder Monate dazu. `%Datum + 1%` geht nicht und bringt eine Meldung. Einen Text wie in `%Datum + ' Uhr'%` darfst du anhängen.

## Ein- und Ausgaben

Unter **Variablen** legst du fest, welche Werte ein Flow beim Start bekommt und welche er am Ende zurückgibt. Gebraucht wird das, wenn ein anderer Flow, die [Kommandozeile](11-kommandozeile.md), ein Auslöser oder ein Agent ihn startet.

- **Standardwert** gilt, wenn beim Start nichts anderes angegeben ist.
- **Vertraulich** verdeckt den Wert in Anzeige und Protokoll, auch wenn der Flow ihn selbst setzt. Vergleichen und rechnen geht damit, das Ergebnis bleibt verdeckt. In Listen, Tabellen und Objekten ist dann jeder Wert verdeckt, nur XML-Dokumente bleiben lesbar.

> [!WARNING]
> Der Standardwert steht lesbar in der Flow-Datei, auch bei „Vertraulich“. Kennwörter gehören in die [Zugangsdaten](12-datenschutz.md#zugangsdaten).
