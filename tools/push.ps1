# Uebertraegt die fertigen Commits nach GitHub, ausschliesslich auf den Branch development.
# Commits entstehen vorher mit tools/commit.ps1.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath "$PSScriptRoot/.."

if ((git branch --show-current) -ne 'development') { throw 'Nur vom Branch development wird gepusht.' }
if (git status --porcelain) { throw 'Es gibt offene Aenderungen. Erst tools/commit.ps1 "Beschreibung" ausfuehren.' }
git fetch --quiet --no-tags origin development
if ($LASTEXITCODE) { throw 'GitHub ist nicht erreichbar.' }
$remote = git rev-parse FETCH_HEAD
git merge-base --is-ancestor $remote HEAD
if ($LASTEXITCODE) { throw 'Auf GitHub gibt es Commits, die hier fehlen. Bitte erst zusammenfuehren.' }

$commits = @(git rev-list --reverse "$remote..HEAD")
if (-not $commits) { throw 'Es gibt nichts zu pushen.' }
# Jeder Commit traegt seine eigene Nummer in Nachricht und VERSION.
foreach ($c in $commits) {
    # Bis Commit 351 lief die Reihe 0.0, bis 357 die Reihe 0.1, bis 375 die Reihe 0.2, danach 0.3.
    $count = [int](git rev-list --count $c)
    $expected = "0.$([int]($count -gt 351) + [int]($count -gt 357) + [int]($count -gt 375)).$count"
    $subject = git log -1 --format=%s $c
    $found = "$(git show "${c}:VERSION")".Trim()
    if ($found -ne $expected -or -not $subject.StartsWith("v$expected - ")) { throw "Commit '$subject' muesste v$expected sein (VERSION: $found)." }
}

git push origin HEAD:refs/heads/development
# Bricht die Verbindung nach dem Annehmen ab, ist trotzdem alles uebertragen.
if ($LASTEXITCODE -and -not ((git ls-remote origin refs/heads/development) -match (git rev-parse HEAD))) { throw 'Push fehlgeschlagen.' }
Write-Host "$($commits.Count) Commit(s) uebertragen, Stand v$((Get-Content VERSION).Trim())."
