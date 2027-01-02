# Ein Commit = eine Version v0.3.X, X = Anzahl der Commits auf development.
# Baut, testet und legt alle offenen Aenderungen als "v0.3.X - Beschreibung" ab. Uebertragen wird mit tools/push.ps1.
#   tools/commit.ps1 "Beschreibung"
# Schlaegt etwas fehl, bleibt die Versionsnummer unverbraucht.
#   -Desktop  auch die Tests, die Fenster nach vorn holen oder Tasten druecken. Vor einem Release und nach Aenderungen an
#             Fenstern, Eingaben oder Konsole. Solange Maus und Tastatur in Ruhe lassen.
#   -Area "KernFixTests|CoreTests"  nur diese Testklassen, fuer viele kleine Commits hintereinander.
#             Vor dem Uebertragen dann einmal alles: tools/commit.ps1 -DryRun
# Sind nur Handbuch, README oder deren Skript geaendert, laufen nur die Tests des Handbuchs.
[CmdletBinding()]
param([string]$Message, [switch]$DryRun, [switch]$Desktop, [string]$Area)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath "$PSScriptRoot/.."

function Invoke-Step([string]$Name, [scriptblock]$Do) {
    Write-Host "-- $Name"
    & $Do
    if ($LASTEXITCODE) { throw "$Name fehlgeschlagen." }
}

if ((git branch --show-current) -ne 'development') { throw 'Commits entstehen nur auf dem Branch development.' }
$Message = "$Message".Trim()
if (-not $Message -and -not $DryRun) { throw 'Die Beschreibung fehlt: tools/commit.ps1 "Beschreibung"' }
if (-not $DryRun -and -not (git status --porcelain)) { throw 'Es gibt nichts zu committen.' }

$docs = -not $Desktop -and -not $DryRun -and -not (git status --porcelain -uall | Where-Object { $_ -notmatch '^.. (docs/.*|[^/]+\.md|\.gitattributes|tools/manual-pdf\.mjs)$' })
if (-not $docs -and -not $Area) {
    Add-Type -AssemblyName System.Windows.Forms
    if ([Windows.Forms.SystemInformation]::PowerStatus.PowerLineStatus -eq 'Offline') { throw 'Der PC laeuft auf Akku. Die Tests dauern mehrere Minuten: bitte erst das Netzteil anschliessen.' }
}
if ($Desktop -and (Get-Process LogonUI -ErrorAction SilentlyContinue)) { throw 'Der Bildschirm ist gesperrt. Die Tests mit Fenstern und Tasten brauchen eine entsperrte Sitzung.' }
# Wer am PC arbeitet, hat Vorrang. Alles, was von hier startet, erbt das.
(Get-Process -Id $PID).PriorityClass = 'BelowNormal'

$version = "0.3.$([int](git rev-list --count HEAD) + 1)"
$file = "$PWD/VERSION"
$old = [IO.File]::ReadAllText($file)
$done = $false

try {
    [IO.File]::WriteAllText($file, "$version`n")
    # Mit -Area nur, wenn die Oberflaeche geaendert ist.
    if (-not $docs -and (-not $Area -or (git status --porcelain -- ui))) {
        Invoke-Step 'Oberflaeche: Pakete' { npm --prefix ui ci --no-audit --no-fund }
        Invoke-Step 'Oberflaeche: Tests' { npm --prefix ui test }
        Invoke-Step 'Oberflaeche: Build' { npm --prefix ui run build }
    }
    $filter = @()
    if ($docs) { $filter = @('--filter', 'FullyQualifiedName~ManualTests'); Write-Host 'Nur Dokumentation geaendert: es laufen nur die Tests des Handbuchs.' }
    elseif ($Area) { $filter = @('--filter', "Disturbs!=User&($(($Area -split '\|' | ForEach-Object { "FullyQualifiedName~$_" }) -join '|'))"); Write-Host "Nur die Tests aus $Area. Vor dem Uebertragen: tools/commit.ps1 -DryRun" }
    elseif (-not $Desktop) { $filter = @('--filter', 'Disturbs!=User'); Write-Host 'Ohne die Tests mit Fenstern und Tasten. Mit ihnen: -Desktop' }
    Invoke-Step 'Engine und App: Tests' { dotnet test tests/AblaufPilot.Tests -c Release --nologo -v q --logger 'console;verbosity=minimal' --logger 'trx;LogFileName=letzter-lauf.trx' @filter }
    if ($DryRun) { Write-Host "Probelauf in Ordnung, v$version waere bereit."; return }
    Invoke-Step 'Aenderungen vormerken' { git add -A }
    Invoke-Step 'Commit' { git commit --quiet -m "v$version - $Message" }
    $done = $true
    Write-Host "v$version ist committet."
}
finally {
    if (-not $done) { [IO.File]::WriteAllText($file, $old) }
}
