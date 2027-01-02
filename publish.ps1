# Pubblicazione Metronome per Windows x64 (self-contained, singolo file)
# Uso:  powershell -ExecutionPolicy Bypass -File publish.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root "publish"

# Risolve dotnet anche se non e' nel PATH della shell corrente
$cmd = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnet = $null
if ($cmd) { $dotnet = $cmd.Source }
if (-not $dotnet) {
    $candidate = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
    if (Test-Path $candidate) { $dotnet = $candidate }
    else { throw "dotnet SDK non trovato: installare .NET SDK 10 o aggiungerlo al PATH." }
}
Write-Host "dotnet: $dotnet"

& $dotnet publish (Join-Path $root "src\Metronome.App\Metronome.App.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $out

if ($LASTEXITCODE -ne 0) { throw "publish fallita (exit code $LASTEXITCODE)" }

Write-Host ""
Write-Host "Output: $out\Metronome.exe"

# Regola permanente: la cartella Z:\hidametro deve sempre contenere l'ultima versione.
$deploy = "Z:\hidametro"
if (Test-Path "Z:\") {
    New-Item -ItemType Directory -Force -Path $deploy | Out-Null
    Copy-Item (Join-Path $out "Metronome.exe") (Join-Path $deploy "Metronome.exe") -Force
    Write-Host "Deploy aggiornato: $deploy\Metronome.exe"
} else {
    Write-Host "Attenzione: unita' Z: non raggiungibile, deploy in $deploy saltato (copiare manualmente)."
}
