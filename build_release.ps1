<#
.SYNOPSIS
    Empaquetador oficial de Releases para PAD+ (PADPlus).
.EXAMPLE
    .\build_release.ps1
    .\build_release.ps1 -Version "1.1.0" -IncludeStandalone
#>
param(
    [string]$Version = "1.0.0",
    [switch]$IncludeStandalone
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root "PADPlus\PADPlus.csproj"
$distDir = Join-Path $root "dist"

New-Item -ItemType Directory -Path $distDir -Force | Out-Null

function Package-Build {
    param(
        [string]$Label,
        [string]$OutFolder,
        [string]$ZipName,
        [string[]]$PublishArgs
    )

    if (Test-Path $OutFolder) { Remove-Item $OutFolder -Recurse -Force }
    Write-Host "[*] Publicando $Label..." -ForegroundColor Cyan
    & dotnet publish $proj -c Release -r win-x64 -o $OutFolder @PublishArgs
    if ($LASTEXITCODE -ne 0) { throw "Error al publicar $Label" }

    # Copiar instalador de dependencias y README
    Copy-Item (Join-Path $root "scripts\Instalar_Dependencias.ps1") $OutFolder -Force
    Copy-Item (Join-Path $root "scripts\Instalar_Dependencias.bat") $OutFolder -Force
    Copy-Item (Join-Path $root "README.md") $OutFolder -Force
    Copy-Item (Join-Path $root "LICENSE") $OutFolder -Force

    # Asegurar hidapi.dll x64
    Copy-Item (Join-Path $root "PADPlus\x64\hidapi.dll") (Join-Path $OutFolder "hidapi.dll") -Force

    # En la compilacion portable ligera omitimos instaladores offline pesados de Drivers\
    # (se descargan actualizados desde GitHub oficial via Instalar_Dependencias.bat o el gestor integrado)
    if ($Label -like "*Portable*") {
        $driversStage = Join-Path $OutFolder "Drivers"
        if (Test-Path $driversStage) {
            Get-ChildItem $driversStage -Include *.exe, *.msi -Recurse | Remove-Item -Force -ErrorAction SilentlyContinue
        }
    }

    $zipPath = Join-Path $distDir $ZipName
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    Write-Host "[*] Empaquetando $ZipName..." -ForegroundColor Green
    Compress-Archive -Path (Join-Path $OutFolder "*") -DestinationPath $zipPath -Force
    Write-Host "    Listo: $zipPath" -ForegroundColor Green
}

# 1. Portable ligero (requiere .NET 8 Desktop Runtime — se instala con Instalar_Dependencias.bat)
$portableDir = Join-Path $distDir "stage-portable"
Package-Build `
    -Label "Portable (win-x64)" `
    -OutFolder $portableDir `
    -ZipName "PADPlus-v$Version-win-x64-portable.zip" `
    -PublishArgs @("--self-contained", "false", "/p:Platform=x64")

# 2. Standalone opcional (incluye .NET 8 embebido, sin instalar .NET)
if ($IncludeStandalone) {
    $standaloneDir = Join-Path $distDir "stage-standalone"
    Package-Build `
        -Label "Standalone Self-Contained (win-x64)" `
        -OutFolder $standaloneDir `
        -ZipName "PADPlus-v$Version-win-x64-standalone.zip" `
        -PublishArgs @("--self-contained", "true", "-p:PublishSingleFile=false", "/p:Platform=x64")
}

Write-Host ""
Write-Host "Empaquetado completado en: $distDir" -ForegroundColor Cyan
