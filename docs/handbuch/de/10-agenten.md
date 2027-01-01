# KI-Agenten anbinden

Agenten wie Claude Code, Codex oder Hermes können AblaufPilot bedienen: Flows bauen, prüfen und mit deiner Zustimmung starten. Du schreibst dem Agenten, was du brauchst, und siehst im Designer zu.

Der Unterschied zum [Assistenten](09-assistent.md): Der Assistent sitzt in AblaufPilot und baut Schritte. Ein Agent ist ein eigenes Programm, das AblaufPilot als Werkzeug benutzt.

## Einrichten

1. Öffne **Einstellungen**, Abschnitt **Agenten**, und schalt den Zugriff ein. Ab Werk ist er aus.
2. Wähl deinen Agenten und kopier die Einrichtung. Der Pfad zu deiner EXE steht schon richtig darin.
3. Führ den Befehl aus oder füg den Text in die Konfiguration des Agenten ein.

Für Claude Code sieht das so aus:

```
claude mcp add --scope user ablaufpilot -- "C:\Pfad\zu\AblaufPilot.exe" mcp
```

Für Hermes gehört das in `config.yaml`:

```
mcp_servers:
  ablaufpilot:
    command: 'C:\Pfad\zu\AblaufPilot.exe'
    args: ['mcp']
```

Jeder andere Agent, der MCP versteht, startet `AblaufPilot.exe` mit dem Argument `mcp`.

> [!NOTE]
> Verschiebst du die EXE, musst du die Einrichtung im Agenten erneuern.

## Agent mit lokalem Modell

Ein Agent kann auch mit einem Modell auf deinem PC arbeiten, etwa Hermes mit Gemma 4 über Ollama. Dann geht nichts an einen KI-Anbieter, es dauert aber Minuten statt Sekunden. Zwei Dinge sind wichtig:

- **Genug Kontext:** Ollama lädt Modelle je nach Grafikkarte mit nur 4096 Token, und das reicht einem Agenten nicht. Leg ein Modell mit `num_ctx 65536` an oder setz `OLLAMA_CONTEXT_LENGTH=65536`.
- **Werkzeuge direkt zeigen:** Hermes versteckt Werkzeuge hinter einer Suche, mit der kleine Modelle schlecht zurechtkommen. In der `config.yaml` schaltest du sie ab:

```
tools:
  tool_search:
    enabled: 'off'
```

Für einfache Wünsche ist der eingebaute [Assistent](09-assistent.md) mit kleinen Modellen schneller, weil er ihnen mehr Arbeit abnimmt.

## Was ein Agent darf

| Was | Ohne Rückfrage | Mit deiner Freigabe |
| --- | --- | --- |
| Flows lesen, bauen, ändern, prüfen | ja | |
| Einen Flow in den Papierkorb legen | ja | |
| Einen Flow starten | | ja |
| Einen Auslöser setzen | | ja |
| Einen Flow ändern, der einen aktiven Auslöser hat | | ja |
| Die Elemente eines Programmfensters ansehen | | ja, je Programm |

Unter **Flows starten und Auslöser setzen** stellst du das um: **Nie**, **Fragen** oder **Frei**.

Von Zugangsdaten erfährt ein Agent nur die Namen, nie Benutzername oder Kennwort. Beim Blick in ein Fenster sieht er Beschriftungen, aber nicht, was in Textfeldern steht. Das gilt auch für SAP GUI: Dort sieht er die Felder der Maske ohne ihren Inhalt.

## Freigaben

Will ein Agent etwas starten, erscheint AblaufPilot mit dem Namen des Agenten, dem Flow und seinen Schritten.

![Claude Code möchte einen Flow starten](../../bilder/freigabe.png)

- **Einmal erlauben** gilt für diesen einen Start.
- **Immer erlauben** gilt für genau diesen Inhalt mit genau diesen Eingaben. Ändert sich etwas, wird wieder gefragt.
- **Ablehnen** sagt dem Agenten, dass du es nicht möchtest.

Dauerfreigaben stehen in den Einstellungen und lassen sich dort zurücknehmen. Bestimmt ein Flow erst beim Laufen, welchen anderen Flow er startet, wird immer gefragt.

## Änderungen zurückholen

Vor jeder Änderung durch einen Agenten sichert AblaufPilot den Flow. In der Übersicht findest du den alten Stand im Menü des Flows unter **Frühere Versionen**. Bearbeitest du den Flow gerade selbst, muss der Agent warten. Das gilt auch für einen Flow, der gerade läuft, und für die Flows, die er aufruft.

## Zwei Grenzen

- Was ein Agent liest, geht an seinen Anbieter. Dazu gehören Inhalte von Flows, Protokolle und Ausgaben.
- Hat ein Agent Zugriff auf die Kommandozeile, kann er `AblaufPilot run` auch direkt aufrufen, ohne Freigabe. Das kann nur der Agent selbst verhindern, über seine eigenen Berechtigungen.
