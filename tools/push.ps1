# Der einzige Weg nach GitHub: ein Aufruf = ein Push = eine Version v0.0.X.
# Vorher alles committen. Schlaegt etwas fehl, bleibt die Versionsnummer unverbraucht.
param([switch]$DryRun)
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."

function Invoke-Step([string]$Name, [scriptblock]$Do) {
    Write-Host "-- $Name"
    & $Do
    if ($LASTEXITCODE) { throw "$Name fehlgeschlagen." }
}

if ((git branch --show-current) -ne 'development') { throw 'Nur vom Branch development wird gepusht.' }
if (git status --porcelain) { throw 'Es gibt Aenderungen ohne Commit.' }

$remote = @(git ls-remote origin)
if ($LASTEXITCODE) { throw 'GitHub ist nicht erreichbar.' }
$first = -not ($remote -match 'refs/heads/')
if (-not $first) {
    Invoke-Step 'Stand von GitHub holen' { git fetch --quiet origin development }
    git merge-base --is-ancestor FETCH_HEAD HEAD
    if ($LASTEXITCODE) { throw 'development auf GitHub hat Commits, die hier fehlen. Erst zusammenfuehren.' }
}

# Die Tags auf GitHub sind die Wahrheit ueber die Zahl der Pushes.
$count = 0
foreach ($line in $remote) {
    if ($line -match 'refs/tags/v0\.0\.(\d+)$') { $count = [Math]::Max($count, [int]$Matches[1]) }
}
$version = "0.0.$($count + 1)"
$tag = "v$version"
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
    if ($DryRun) { Write-Host "Probelauf in Ordnung, $tag waere bereit."; return }

    Invoke-Step 'Version festhalten' { git commit --quiet -m $tag -- VERSION }
    $committed = $true
    Invoke-Step 'Tag setzen' { git tag $tag }

    $refs = @('HEAD:refs/heads/development', "refs/tags/$tag")
    if ($first) { $refs = @('HEAD:refs/heads/main', 'HEAD:refs/heads/test') + $refs }
    git push --atomic origin @refs
    # Bricht die Verbindung nach dem Annehmen ab, zaehlt der Push trotzdem.
    if ($LASTEXITCODE -and -not (git ls-remote origin "refs/tags/$tag")) { throw 'Push fehlgeschlagen.' }
    $done = $true
    if ($first) { git branch -f main HEAD; git branch -f test HEAD }
    git fetch --quiet origin
    git branch --quiet --set-upstream-to=origin/development development
    Write-Host "$tag ist auf GitHub."
}
finally {
    if (-not $done) {
        if ($committed) {
            if (git tag -l $tag) { git tag -d $tag | Out-Null }
            git reset --quiet HEAD~1
        }
        [IO.File]::WriteAllText($file, $old)
    }
}
