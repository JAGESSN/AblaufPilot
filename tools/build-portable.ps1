# Baut AblaufPilot als eine portable EXE: artifacts/portable/AblaufPilot.exe samt Pruefsumme.
#   powershell -ExecutionPolicy Bypass -File tools/build-portable.ps1
# Laeuft mit Windows PowerShell 5.1 und PowerShell 7, ohne Administratorrechte.
#   -SkipTests       nur bauen
#   -NoDesktopTests  Tests auslassen, die eine echte Desktop-Sitzung brauchen (Buildserver)
[CmdletBinding()]
param([switch]$SkipTests, [switch]$NoDesktopTests)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath "$PSScriptRoot/.."
$watch = [Diagnostics.Stopwatch]::StartNew()

function Invoke-Step([string]$Name, [scriptblock]$Do) {
    Write-Host "-- $Name"
    # Programme schreiben auch Hinweise auf stderr; Windows PowerShell wuerde dabei abbrechen. Es zaehlt der Rueckgabewert.
    $ErrorActionPreference = 'Continue'
    & $Do
    if ($LASTEXITCODE) { throw "$Name fehlgeschlagen." }
}

# Was fehlt, soll gleich am Anfang klar sein.
$missing = @()
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue) -or -not (@(dotnet --list-sdks) -match '^10\.')) { $missing += '.NET SDK 10 (https://dotnet.microsoft.com/download)' }
if (-not (Get-Command node -ErrorAction SilentlyContinue)) { $missing += 'Node.js 24 (https://nodejs.org)' }
elseif ([int]((node --version) -replace '^v(\d+).*', '$1') -lt 22) { $missing += "Node.js 24 (gefunden: $(node --version))" }
if ($missing) { throw "Zum Bauen fehlt noch: $($missing -join ', '). Zum Ausfuehren der fertigen EXE braucht man beides nicht." }

$out = "$PWD/artifacts/portable"
$exe = "$out/AblaufPilot.exe"
# Ein Schreibschutz der letzten EXE steht dem Ersetzen nicht im Weg und heisst nicht, dass sie laeuft.
foreach ($f in $exe, "$exe.sha256") { if (Test-Path -LiteralPath $f) { (Get-Item -LiteralPath $f).IsReadOnly = $false } }
if (Test-Path -LiteralPath $exe) {
    try { [IO.File]::Open($exe, 'Open', 'ReadWrite', 'None').Dispose() }
    catch {
        if ($_.Exception.GetBaseException() -is [UnauthorizedAccessException]) { throw 'artifacts/portable/AblaufPilot.exe laesst sich nicht ersetzen: Dir fehlt das Recht dazu.' }
        throw 'artifacts/portable/AblaufPilot.exe laeuft gerade. Bitte erst beenden, auch im Infobereich.'
    }
}

Invoke-Step 'Oberflaeche: Pakete' { npm --prefix ui ci --no-audit --no-fund }
if (-not $SkipTests) { Invoke-Step 'Oberflaeche: Tests' { npm --prefix ui test } }
Invoke-Step 'Oberflaeche: Build' { npm --prefix ui run build }
if (-not $SkipTests) {
    $filter = @(); if ($NoDesktopTests) { $filter = @('--filter', 'Needs!=Desktop') }
    Invoke-Step 'Engine und App: Tests' { dotnet test tests/AblaufPilot.Tests -c Release --nologo -v q --logger 'console;verbosity=minimal' --logger 'trx;LogFileName=letzter-lauf.trx' @filter }
}

# Erst in einen Zwischenordner, damit ein Fehler die letzte gute EXE nicht mitnimmt.
$work = "$PWD/artifacts/portable-build"
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
Invoke-Step 'EXE packen' { dotnet publish src/AblaufPilot.App -c Release -p:Portable=true -p:DebugType=none -o $work --nologo -v q }
$made = @(Get-ChildItem -LiteralPath $work -Recurse -File)
if ($made.Count -ne 1 -or $made[0].Name -ne 'AblaufPilot.exe') { throw "Erwartet war genau eine Datei, entstanden sind: $($made.Name -join ', ')" }

New-Item $out -ItemType Directory -Force | Out-Null
Copy-Item -LiteralPath $made[0].FullName $exe -Force
Remove-Item -LiteralPath $work -Recurse -Force
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$exe.sha256", "$hash  AblaufPilot.exe`n")

Write-Host ''
Write-Host "AblaufPilot v$((Get-Content VERSION).Trim()) ist fertig ($([math]::Round((Get-Item -LiteralPath $exe).Length / 1MB)) MB, $([math]::Round($watch.Elapsed.TotalSeconds)) s)"
Write-Host "  $((Get-Item -LiteralPath $exe).FullName)"
Write-Host "  SHA-256 $hash"
