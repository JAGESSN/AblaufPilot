# Bekannte Grenzen

Hier steht, was AblaufPilot nicht kann, damit du es nicht erst beim Bauen merkst.

## Noch nicht enthalten

Diese Bereiche sind geplant, aber noch nicht da:

- E-Mail und Outlook
- Datenbanken
- FTP und SFTP
- Word
- Arbeitswarteschlangen
- Active Directory
- Terminal

Außerdem fehlen: Firefox, das Anbinden an ein schon offenes Excel, die Texterkennung mit Tesseract, .NET-Skripte, der Zugriff auf SAP ohne Oberfläche (RFC, BAPI) und das Bedienen einzelner Elemente in Fernwartungsfenstern wie Citrix.

Für vieles davon gibt es einen Umweg: [PowerShell-Skript ausführen](aktionen.md#powershell-skript-ausführen) verschickt E-Mails oder fragt Datenbanken ab, [Webdienst aufrufen](aktionen.md#webdienst-aufrufen) spricht mit Diensten im Netz.

## Bewusst weggelassen

AblaufPilot arbeitet lokal. SharePoint, Azure, AWS und andere Cloud-Dienste kommen nicht hinein.

## So ist es gebaut

- Es läuft immer nur ein Flow gleichzeitig.
- Auslöser brauchen ein laufendes AblaufPilot.
- Fenster lassen sich nur in einer entsperrten Sitzung bedienen.
- Programme, die als Administrator laufen, kann AblaufPilot nicht bedienen.
- Flows aus anderen Automatisierungsprogrammen lassen sich nicht importieren.
- Der Browser ist immer Edge oder Chrome mit eigenem Profil.
- Texterkennung braucht das passende Sprachpaket in Windows.
- USB-Sticks, Netzlaufwerke und mit `subst` angelegte Laufwerke haben keinen Papierkorb. [Datei(en) löschen](aktionen.md#dateien-löschen) und [Ordner löschen](aktionen.md#ordner-löschen) brechen dort ab, bis du **Endgültig** wählst. Dasselbe gilt, wenn der Papierkorb ausgeschaltet ist, wenn etwas größer ist als er oder wenn ein Pfad zu lang für ihn ist (etwa ab 250 Zeichen, auch tief in einem Ordner).
- Einige Excel-Formeln lassen sich [nicht neu berechnen](06-excel-pdf.md#formeln).
- Dateien verschlüsseln und entschlüsseln geht bis 2 GB je Datei.

## Vorhanden, aber von uns nicht praktisch erprobt

Diese Aktionen sind gebaut, wurden aber noch nicht in einem echten Lauf getestet:

- [Computer herunterfahren](aktionen.md#computer-herunterfahren), [Benutzer abmelden](aktionen.md#benutzer-abmelden) und [Arbeitsstation sperren](aktionen.md#arbeitsstation-sperren)
- [Papierkorb leeren](aktionen.md#papierkorb-leeren)
- [Dokument drucken](aktionen.md#dokument-drucken)
- [Excel-Makro ausführen (braucht Excel)](aktionen.md#excel-makro-ausführen-braucht-excel)
- Windows-Dienste starten, anhalten, pausieren und fortsetzen

Die Aktionen für **SAP GUI** und **Fiori** liefen nur gegen ein nachgebautes SAP, nicht an einem echten System. Mehr dazu unter [SAP](18-sap.md).

Teste sie erst an einer Stelle, an der nichts schiefgehen kann.
