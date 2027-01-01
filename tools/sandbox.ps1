# Startet die Windows-Sandbox als Testumgebung: ohne Netzwerk, ohne gemeinsame Zwischenablage, ohne Mikrofon.
#   tools/sandbox.ps1 -Source <fertig gebaute Arbeitskopie> -Exchange <leerer Ordner>
# Quelle und .NET sind darin nur lesbar. Beschreibbar ist allein der Austauschordner.
# Auftraege: <Exchange>/auftrag/<name>.ps1 ablegen. Die Ausgabe steht danach in <Exchange>/ergebnis/<name>.txt,
# der Rueckgabewert in <name>.ende. In der Sandbox liegt die Arbeitskopie unter C:\ap.
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Exchange, [int]$MemoryMB = 4096)
$ErrorActionPreference = 'Stop'
if (Get-Process WindowsSandbox*, WindowsSandboxRemoteSession -ErrorAction SilentlyContinue) { throw 'Es laeuft schon eine Sandbox.' }
$Source = (Resolve-Path $Source).Path
foreach ($d in 'auftrag', 'ergebnis') { New-Item -ItemType Directory -Force "$Exchange/$d" | Out-Null }
$Exchange = (Resolve-Path $Exchange).Path

@'
$ErrorActionPreference = 'Continue'
$x = 'C:\austausch'
$env:DOTNET_ROOT = 'C:\dotnet'; $env:PATH = "C:\dotnet;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'
robocopy C:\quelle C:\ap /MIR /NFL /NDL /NJH /NP /R:1 /W:1 | Out-File "$x\ergebnis\_kopie.txt"
"bereit $(Get-Date -Format s)" | Out-File "$x\ergebnis\_bereit.txt"
while ($true) {
    foreach ($job in Get-ChildItem "$x\auftrag\*.ps1" | Sort-Object Name) {
        $name = $job.BaseName; $local = "C:\auftrag-$name.ps1"
        Copy-Item $job.FullName $local -Force; Remove-Item $job.FullName -Force
        powershell -NoProfile -ExecutionPolicy Bypass -File $local *> "$x\ergebnis\$name.txt"
        "$LASTEXITCODE" | Out-File "$x\ergebnis\$name.ende" -Encoding ascii
    }
    Start-Sleep -Milliseconds 500
}
'@ | Set-Content "$Exchange/arbeiter.ps1" -Encoding UTF8

$dotnet = Split-Path (Get-Command dotnet).Source
function Folder($HostPath, $Inside, $ReadOnly) { "<MappedFolder><HostFolder>$([Security.SecurityElement]::Escape($HostPath))</HostFolder><SandboxFolder>$Inside</SandboxFolder><ReadOnly>$ReadOnly</ReadOnly></MappedFolder>" }
@"
<Configuration>
  <Networking>Disable</Networking><ClipboardRedirection>Disable</ClipboardRedirection><AudioInput>Disable</AudioInput>
  <VideoInput>Disable</VideoInput><PrinterRedirection>Disable</PrinterRedirection><MemoryInMB>$MemoryMB</MemoryInMB>
  <MappedFolders>$(Folder $Source 'C:\quelle' 'true')$(Folder $dotnet 'C:\dotnet' 'true')$(Folder $Exchange 'C:\austausch' 'false')</MappedFolders>
  <LogonCommand><Command>powershell -NoProfile -WindowStyle Minimized -ExecutionPolicy Bypass -File C:\austausch\arbeiter.ps1</Command></LogonCommand>
</Configuration>
"@ | Set-Content "$Exchange/ablaufpilot.wsb" -Encoding UTF8
Start-Process "$Exchange/ablaufpilot.wsb"
Write-Host "Sandbox startet, Austausch ueber $Exchange"
