# Ein Commit = eine Version v0.2.X, X = Anzahl der Commits auf development.
# Baut, testet und legt alle offenen Aenderungen als "v0.2.X - Beschreibung" ab. Uebertragen wird mit tools/push.ps1.
#   tools/commit.ps1 "Beschreibung"
# Schlaegt etwas fehl, bleibt die Versionsnummer unverbraucht.
param([string]$Message, [switch]$DryRun)
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."

function Invoke-Step([string]$Name, [scriptblock]$Do) {
    Write-Host "-- $Name"
    & $Do
    if ($LASTEXITCODE) { throw "$Name fehlgeschlagen." }
}

if ((git branch --show-current) -ne 'development') { throw 'Commits entstehen nur auf dem Branch development.' }
$Message = "$Message".Trim()
if (-not $Message -and -not $DryRun) { throw 'Die Beschreibung fehlt: tools/commit.ps1 "Beschreibung"' }
if (-not (git status --porcelain)) { throw 'Es gibt nichts zu committen.' }

$version = "0.2.$([int](git rev-list --count HEAD) + 1)"
$file = "$PWD/VERSION"
$old = [IO.File]::ReadAllText($file)
$done = $false

try {
    [IO.File]::WriteAllText($file, "$version`n")
    Invoke-Step 'Oberflaeche: Pakete' { npm --prefix ui ci --no-audit --no-fund }
    Invoke-Step 'Oberflaeche: Tests' { npm --prefix ui test }
    Invoke-Step 'Oberflaeche: Build' { npm --prefix ui run build }
    Invoke-Step 'Engine und App: Tests' { dotnet test tests/AblaufPilot.Tests -c Release --nologo -v q --logger 'console;verbosity=minimal' }
    if ($DryRun) { Write-Host "Probelauf in Ordnung, v$version waere bereit."; return }
    Invoke-Step 'Aenderungen vormerken' { git add -A }
    Invoke-Step 'Commit' { git commit --quiet -m "v$version - $Message" }
    $done = $true
    Write-Host "v$version ist committet."
}
finally {
    if (-not $done) { [IO.File]::WriteAllText($file, $old) }
}
