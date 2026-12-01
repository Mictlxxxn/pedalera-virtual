<#
.SYNOPSIS
  Publica una versión nueva de Pedalera Virtual.

.DESCRIPTION
  Modo normal (recomendado): sube los cambios y crea la etiqueta vX.Y.Z en GitHub. GitHub Actions compila,
  ejecuta la autoprueba, empaqueta con Velopack y publica la release. Las apps instaladas se actualizan solas.
  No hace falta compilar ni ejecutar nada en esta PC.

  Modo -Local: compila y empaqueta aquí (requiere .NET 9 SDK y vpk) y, con -Subir, publica desde esta PC.

.EXAMPLE
  .\publicar.ps1 -Version 1.1.0 -Notas "Grabador y metrónomo"
  .\publicar.ps1 -Version 1.1.0 -Local -Subir -Notas "Grabador y metrónomo"
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Notas = "",
    [switch]$Local,
    [switch]$Subir,
    # Solo en modo -Local: parámetros de signtool para firmar con un certificado en tarjeta/token,
    # por ejemplo: '/n "Tu Nombre" /tr http://time.certum.pl /td sha256 /fd sha256'  (ver FIRMA.md)
    [string]$FirmaParams = "",
    [string]$Repo = "Mictlxxxn/pedalera-virtual"
)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $raiz
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "La versión debe tener el formato X.Y.Z (por ejemplo 1.1.0)." }
$tag = "v$Version"
if (-not $Notas) { $Notas = "Versión $Version" }

if (-not $Local) {
    Write-Host "==> Publicando $tag a través de GitHub Actions..." -ForegroundColor Cyan
    $pendientes = git status --porcelain
    if ($pendientes) {
        Write-Host "Hay cambios sin confirmar; se incluyen en esta versión." -ForegroundColor Yellow
        git add -A
        git commit -m "Versión $Version`n`n$Notas"
    }
    if (git tag -l $tag) { throw "La etiqueta $tag ya existe. Usa un número de versión mayor." }
    git tag -a $tag -m $Notas
    git push origin main
    git push origin $tag
    Write-Host ""
    Write-Host "Etiqueta $tag subida. GitHub Actions está compilando y publicando la release:" -ForegroundColor Green
    Write-Host "   https://github.com/$Repo/actions" -ForegroundColor Yellow
    Write-Host "En unos minutos aparecerá en https://github.com/$Repo/releases/tag/$tag" -ForegroundColor Yellow
    Write-Host "Puedes seguirla con:  gh run watch --repo $Repo" -ForegroundColor DarkGray
    return
}

# ---------------- Modo local ----------------
$proyecto = Join-Path $raiz "PedaleraVirtual"
$publish = Join-Path $raiz "build\publish"
$releases = Join-Path $raiz "Releases"

Write-Host "==> Compilando v$Version (Release, win-x64, autocontenido)..." -ForegroundColor Cyan
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish $proyecto -c Release -r win-x64 --self-contained true -o $publish `
    -p:Version=$Version -p:PublishReadyToRun=true -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Falló la compilación." }

Write-Host "==> Empaquetando con Velopack..." -ForegroundColor Cyan
$notasFile = Join-Path $raiz "build\notas.md"
Set-Content -Path $notasFile -Value $Notas -Encoding utf8
$argsVpk = @("pack", "-u", "PedaleraVirtual", "-v", $Version, "-p", $publish, "-e", "PedaleraVirtual.exe",
             "--packTitle", "Pedalera Virtual", "--packAuthors", "Pedalera Virtual", "-o", $releases,
             "--shortcuts", "Desktop,StartMenu", "--releaseNotes", $notasFile)
$icono = Join-Path $proyecto "icono.ico"
if (Test-Path $icono) { $argsVpk += @("-i", $icono) }
if ($FirmaParams) {
    $argsVpk += @("--signParams", $FirmaParams)
    Write-Host "==> Se firmará con signtool: $FirmaParams" -ForegroundColor Cyan
} else {
    Write-Host "Aviso: el instalador saldrá SIN firmar (ver FIRMA.md)." -ForegroundColor Yellow
}
& vpk @argsVpk
if ($LASTEXITCODE -ne 0) { throw "Falló vpk pack." }
if ($FirmaParams) {
    $sig = Get-AuthenticodeSignature (Join-Path $releases "PedaleraVirtual-win-Setup.exe")
    Write-Host "Firma del instalador: $($sig.Status) — $($sig.SignerCertificate.Subject)" -ForegroundColor Green
    if ($sig.Status -ne 'Valid') { throw "La firma del instalador no es válida." }
}

Write-Host ""
Write-Host "Archivos generados en $releases :" -ForegroundColor Green
Get-ChildItem $releases | ForEach-Object { Write-Host ("   {0,-45} {1,10:N0} KB" -f $_.Name, ($_.Length / 1KB)) }

if ($Subir) {
    Write-Host ""
    Write-Host "==> Publicando release $tag en GitHub ($Repo)..." -ForegroundColor Cyan
    $token = (gh auth token)
    if (-not $token) { throw "GitHub CLI no está autenticado. Ejecuta: gh auth login" }
    & vpk upload github --repoUrl "https://github.com/$Repo" --token $token --publish --releaseName "Pedalera Virtual v$Version" --tag $tag -o $releases
    if ($LASTEXITCODE -ne 0) { throw "Falló la subida a GitHub." }
    Write-Host "Release publicada: https://github.com/$Repo/releases/tag/$tag" -ForegroundColor Green
}
