# Zugangsdaten und Datenschutz

## Zugangsdaten

Kennwörter gehören nicht in einen Flow, sondern in die Zugangsdaten:

1. Öffne **Einstellungen**, Abschnitt **Zugangsdaten**, und klick auf **+**.
2. Gib einen Namen, den Benutzernamen und das Kennwort ein.
3. Füg im Flow [Zugangsdaten lesen](aktionen.md#zugangsdaten-lesen) ein und wähl den Namen aus.
4. Benutz `%UserName%` und `%Password%` in den folgenden Aktionen.

Änderst du später nur den Benutzernamen, lass das Kennwortfeld leer: Dann bleibt das alte Kennwort.

Windows verschlüsselt die Kennwörter für dein Benutzerkonto. Im Protokoll und bei den Variablen steht nur `••••••`.

> Auf einem anderen PC oder in einem anderen Windows-Konto lassen sie sich nicht öffnen. Dort gibst du sie neu ein.

Schreibt ein Flow ein Kennwort selbst in eine Datei oder in ein sichtbares Feld, steht es dort lesbar. Wird aus vertraulichen Werten ein Text gebildet, etwa JSON, ist der ganze Text vertraulich.

## Was deinen PC verlässt

AblaufPilot selbst schickt nichts ins Internet: kein Konto, keine Cloud, keine Nutzungsdaten. Daten gehen nur hinaus, wenn du es so einstellst:

- **Dein Flow** ruft Webseiten oder Dienste auf.
- **Der Assistent mit Claude** sendet den Text, den du vorher siehst, an Anthropic. Mit einem Modell auf deinem PC bleibt alles hier.
- **Ein Agent** gibt weiter, was er liest, siehe [Agenten](10-agenten.md#zwei-grenzen).
- **Der Download eines Modells** kommt von Ollama.

## Wo deine Daten liegen

Den Ort zeigt **Einstellungen** unter **Deine Daten**. Bei der portablen EXE ist es der Ordner `AblaufPilot-Daten` daneben, sonst dein Benutzerprofil.

Jeder Flow ist dort ein eigener Ordner mit lesbaren Dateien. Zum Sichern oder Weitergeben kopierst du ihn einfach. Zugangsdaten sind nicht dabei.

## Fremde Flows

Ein Flow kann alles, was du am PC kannst: Dateien löschen, Programme starten, Daten verschicken. Sieh dir einen Flow aus fremder Hand an, bevor du ihn startest, besonders Skripte, Webdienste und Löschaktionen.
