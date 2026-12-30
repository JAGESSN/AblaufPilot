# Der einzige Weg nach GitHub: ein Aufruf = ein Push = eine Version v0.0.X.
# Alle offenen Aenderungen werden ein Commit mit der Nachricht "v0.0.X - Beschreibung".
#   tools/push.ps1 "Beschreibung"
# Schlaegt etwas fehl, bleibt die Versionsnummer unverbraucht.
param([string]$Message, [switch]$DryRun)
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."

function Invoke-Step([string]$Name, [scriptblock]$Do) {
    Write-Host "-- $Name"
    & $Do
    if ($LASTEXITCODE) { throw "$Name fehlgeschlagen." }
}

if ((git branch --show-current) -ne 'development') { throw 'Nur vom Branch development wird gepusht.' }
$Message = $Message.Trim()
if (-not $Message -and -not $DryRun) { throw 'Die Beschreibung fehlt: tools/push.ps1 "Beschreibung"' }
if (-not (git status --porcelain)) { throw 'Es gibt nichts zu pushen.' }

Invoke-Step 'Stand von GitHub holen' { git fetch --quiet --no-tags origin development }
# Ein Push ist genau ein Commit, sonst gaebe es Commits ohne Version in der Nachricht.
if ((git rev-parse HEAD) -ne (git rev-parse FETCH_HEAD)) { throw 'development hier und auf GitHub sind nicht auf demselben Stand.' }

# VERSION auf GitHub zaehlt die Pushes.
$count = [int]((git show FETCH_HEAD:VERSION).Trim() -replace '^0\.0\.', '')
$version = "0.0.$($count + 1)"
$label = "v$version"
$file = "$PWD/VERSION"
$old = [IO.File]::ReadAllText($file)
$done = $false
$committed = $false

try {
    [IO.File]::WriteAllText($file, "$version`n")
    Invoke-Step 'Oberflaeche: Pakete' { npm --prefix ui ci --no-audit --no-fund }
    Invoke-Step 'Oberflaeche: Tests' { npm --prefix ui test }
    Invoke-Step 'Oberflaeche: Build' { npm --prefix ui run build }
    Invoke-Step 'Engine und App: Tests' { dotnet test tests/AblaufPilot.Tests -c Release --nologo -v q }
    if ($DryRun) { Write-Host "Probelauf in Ordnung, $label waere bereit."; return }

    Invoke-Step 'Aenderungen vormerken' { git add -A }
    Invoke-Step 'Commit' { git commit --quiet -m "$label - $Message" }
    $committed = $true

    git push origin HEAD:refs/heads/development
    # Bricht die Verbindung nach dem Annehmen ab, zaehlt der Push trotzdem.
    if ($LASTEXITCODE -and -not ((git ls-remote origin refs/heads/development) -match (git rev-parse HEAD))) { throw 'Push fehlgeschlagen.' }
    $done = $true
    Write-Host "$label ist auf GitHub."
}
finally {
    if (-not $done) {
        if ($committed) {
            git reset --quiet HEAD~1
        }
        [IO.File]::WriteAllText($file, $old)
    }
}
