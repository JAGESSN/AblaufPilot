# Known limits

This is what AblaufPilot cannot do, so that you don't find out halfway through building.

## Not included yet

These areas are planned but not there yet:

- Email and Outlook
- Databases
- FTP and SFTP
- Word
- Work queues
- Active Directory
- Terminal

Also missing: Firefox, attaching to an Excel that is already open, text recognition with Tesseract, .NET scripts, access to SAP without its user interface (RFC, BAPI), and operating single elements in remote windows such as Citrix.

Many of these have a way around: [Run PowerShell script](aktionen.md#run-powershell-script) sends email or queries databases, [Invoke web service](aktionen.md#invoke-web-service) talks to services on the web.

## Left out on purpose

AblaufPilot works locally. SharePoint, Azure, AWS and other cloud services will not be added.

## The way it is built

- Only one flow runs at a time.
- Triggers need AblaufPilot to be running.
- Windows can only be operated in an unlocked session.
- AblaufPilot cannot operate programs that run as administrator.
- Flows from other automation programs cannot be imported.
- The browser is always Edge or Chrome with its own profile.
- Text recognition needs the matching language pack in Windows.
- USB sticks, network drives and drives created with `subst` have no recycle bin. [Delete file(s)](aktionen.md#delete-files) and [Delete folder](aktionen.md#delete-folder) stop there until you choose **Permanently**. The same goes when the recycle bin is turned off, when something is larger than it, or when a path is too long for it (from about 250 characters, also deep inside a folder).
- Some Excel formulas [cannot be recalculated](06-excel-pdf.md#formulas).
- Files can be encrypted and decrypted up to 2 GB each.

## Included, but not tried out by us

These actions are built but have not been tested in a real run yet:

- [Shutdown computer](aktionen.md#shutdown-computer), [Log off user](aktionen.md#log-off-user) and [Lock workstation](aktionen.md#lock-workstation)
- [Empty recycle bin](aktionen.md#empty-recycle-bin)
- [Print document](aktionen.md#print-document)
- [Run Excel macro (needs Excel)](aktionen.md#run-excel-macro-needs-excel)
- Starting, stopping, pausing and resuming Windows services

The actions for **SAP GUI** and **Fiori** have only run against a rebuilt SAP, not on a real system. More under [SAP](18-sap.md).

Test them somewhere nothing can go wrong first.
