# Zugangsdaten und Datenschutz

Deine Flows und Daten liegen auf deinem PC. Dieses Kapitel zeigt, wie du Kennwörter sicher ablegst und wann überhaupt etwas den Rechner verlässt.

## Zugangsdaten

Kennwörter gehören nicht in einen Flow, sondern in die Zugangsdaten:

1. Öffne **Einstellungen**, Abschnitt **Zugangsdaten**, und klick auf **+**.
2. Gib einen Namen, den Benutzernamen und das Kennwort ein.
3. Füg im Flow [Zugangsdaten lesen](aktionen.md#zugangsdaten-lesen) ein und wähl den Namen aus.
4. Benutz `%UserName%` und `%Password%` in den folgenden Aktionen.

![Neue Zugangsdaten eintragen](../../bilder/zugangsdaten.png)

Bei SAP entfallen die Schritte 3 und 4: [Bei SAP anmelden](aktionen.md#bei-sap-anmelden) und [SAP Fiori öffnen und anmelden](aktionen.md#sap-fiori-öffnen-und-anmelden) nehmen die Zugangsdaten direkt.

Zum Ändern klick in der Liste auf den Eintrag, das **+** nimmt nur neue Namen an. Änderst du nur den Benutzernamen, lass das Kennwortfeld leer: Dann bleibt das alte Kennwort. Beim Namen ist Groß- und Kleinschreibung egal: „sap“ und „SAP“ sind dieselben Zugangsdaten.

Windows verschlüsselt die Kennwörter für dein Benutzerkonto. Im Protokoll und bei den Variablen steht nur `••••••`.

> [!NOTE]
> Auf einem anderen PC oder in einem anderen Windows-Konto lassen sie sich nicht öffnen. Dort gibst du sie neu ein.

Schreibt ein Flow ein Kennwort selbst in eine Datei oder in ein sichtbares Feld, steht es dort lesbar. Wird aus vertraulichen Werten ein Text gebildet, etwa JSON, ist der ganze Text vertraulich.

## Was deinen PC verlässt

AblaufPilot braucht kein Konto und keine Cloud und sammelt keine Nutzungsdaten. Ohne deine Zustimmung sendet es nichts. Daten gehen hinaus, wenn du es so einstellst:

- **Dein Flow** ruft Webseiten oder Dienste auf.
- **Der Assistent mit einem Anbieter** sendet den Text, den du vorher siehst, an diesen Anbieter, zum Beispiel Anthropic oder OpenAI. OpenRouter reicht ihn an den Betreiber des Modells weiter. Auch die Liste der Modelle kommt von dort. Mit Ollama auf deinem PC bleibt alles hier.
- **Der Assistent mit eigener Adresse** sendet an den Server, den du einträgst.
- **Ein Agent** gibt weiter, was er liest, siehe [Agenten](10-agenten.md#zwei-grenzen).
- **Der Download eines Modells** kommt von Ollama.
- **Updates** kommen von GitHub, sobald du die tägliche Suche einschaltest oder selbst suchst. GitHub erfährt dabei deine IP-Adresse und den Programmnamen, aber nichts über dich oder deine Flows.

Die Oberfläche nutzt die WebView2-Laufzeit von Microsoft, einen Bestandteil von Windows. SmartScreen und das Senden von Absturzberichten hat AblaufPilot darin abgeschaltet. Diagnosedaten der Laufzeit richten sich nach deiner Windows-Einstellung unter **Datenschutz und Sicherheit → Diagnose und Feedback**; erforderliche Daten sendet Windows unabhängig davon. Für Edge, Chrome und andere Programme, die ein Flow bedient, gelten die Regeln ihrer Anbieter.

## Wo deine Daten liegen

Den Ort zeigt **Einstellungen** unter **Deine Daten**. Bei der portablen EXE ist es der Ordner `AblaufPilot-Daten` daneben, sonst dein Benutzerprofil.

Jeder Flow ist dort ein eigener Ordner mit lesbaren Dateien. Zum Sichern oder Weitergeben kopierst du ihn einfach. Zugangsdaten sind nicht dabei.

## Fremde Flows

Ein Flow kann alles, was du am PC kannst: Dateien löschen, Programme starten, Daten verschicken. Sieh dir einen Flow aus fremder Hand an, bevor du ihn startest, besonders Skripte, Webdienste und Löschaktionen.
