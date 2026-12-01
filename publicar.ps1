<#
.SYNOPSIS
  Genera el instalador de Pedalera Virtual y, opcionalmente, publica la release en GitHub.

.EXAMPLE
  .\publicar.ps1 -Version 1.0.1
  .\publicar.ps1 -Version 1.0.1 -Subir -Notas "Nuevo pedal octavador"

.NOTES
  Requiere: .NET 9 SDK, la herramienta vpk (dotnet tool install -g vpk) y, para -Subir, GitHub CLI autenticado (gh auth login).
  La app instalada en otros equipos detectará la nueva versión sola y la aplicará al reiniciar.
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [switch]$Subir,
    [string]$Notas = "",
    [string]$Repo = "Mictlxxxn/pedalera-virtual"
)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $MyInvocation.MyCommand.Path
$proyecto = Join-Path $raiz "PedaleraVirtual"
$publish = Join-Path $raiz "build\publish"
$releases = Join-Path $raiz "Releases"

Write-Host "==> Compilando v$Version (Release, win-x64, autocontenido)..." -ForegroundColor Cyan
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish $proyecto -c Release -r win-x64 --self-contained true -o $publish `
    -p:Version=$Version -p:PublishReadyToRun=true -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Falló la compilación." }

Write-Host "==> Empaquetando con Velopack..." -ForegroundColor Cyan
$icono = Join-Path $proyecto "icono.ico"
$argsVpk = @("pack", "-u", "PedaleraVirtual", "-v", $Version, "-p", $publish, "-e", "PedaleraVirtual.exe",
             "--packTitle", "Pedalera Virtual", "--packAuthors", "Pedalera Virtual", "-o", $releases, "--shortcuts", "Desktop,StartMenu")
if (Test-Path $icono) { $argsVpk += @("-i", $icono) }
if ($Notas) {
    $notasFile = Join-Path $raiz "build\notas.md"
    Set-Content -Path $notasFile -Value $Notas -Encoding utf8
    $argsVpk += @("--releaseNotes", $notasFile)
}
& vpk @argsVpk
if ($LASTEXITCODE -ne 0) { throw "Falló vpk pack." }

Write-Host ""
Write-Host "Archivos generados en $releases :" -ForegroundColor Green
Get-ChildItem $releases | ForEach-Object { Write-Host ("   {0,-45} {1,10:N0} KB" -f $_.Name, ($_.Length / 1KB)) }
Write-Host ""
Write-Host "   PedaleraVirtual-win-Setup.exe   -> instalador para otro PC (no necesita .NET)" -ForegroundColor Yellow
Write-Host "   PedaleraVirtual-win-Portable.zip -> versión portable sin instalación (sin auto-actualización)" -ForegroundColor Yellow

if ($Subir) {
    Write-Host ""
    Write-Host "==> Publicando release v$Version en GitHub ($Repo)..." -ForegroundColor Cyan
    $token = (gh auth token)
    if (-not $token) { throw "GitHub CLI no está autenticado. Ejecuta: gh auth login" }
    & vpk upload github --repoUrl "https://github.com/$Repo" --token $token --publish --releaseName "Pedalera Virtual v$Version" --tag "v$Version" -o $releases
    if ($LASTEXITCODE -ne 0) { throw "Falló la subida a GitHub." }
    Write-Host "Release publicada: https://github.com/$Repo/releases/tag/v$Version" -ForegroundColor Green
    Write-Host "Las apps instaladas se actualizarán solas la próxima vez que se abran." -ForegroundColor Green
}
