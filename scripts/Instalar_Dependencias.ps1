#Requires -Version 5.1
<#
.SYNOPSIS
    Instalador oficial de dependencias para PAD+ (PADPlus).
    Descarga e instala .NET 8 Desktop Runtime, ViGEmBus y HidHide directamente
    desde los repositorios oficiales de Microsoft y Nefarius.
#>

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  PAD+ (PADPlus) - Instalador de Dependencias Oficiales" -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host ""
Write-Host "Repositorios oficiales utilizados:" -ForegroundColor Gray
Write-Host "  - .NET 8 Desktop Runtime : https://dotnet.microsoft.com/en-us/download/dotnet/8.0" -ForegroundColor Gray
Write-Host "  - ViGEmBus (Nefarius)    : https://github.com/nefarius/ViGEmBus/releases" -ForegroundColor Gray
Write-Host "  - HidHide (Nefarius)     : https://github.com/nefarius/HidHide/releases" -ForegroundColor Gray
Write-Host ""

$tempDir = Join-Path $env:TEMP "PADPlus_Deps"
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null

function Install-GitHubRelease {
    param(
        [string]$Name,
        [string]$Repo,
        [string]$PreferredSuffix,
        [string]$FallbackSuffix
    )

    Write-Host "[*] Consultando ultimo release oficial de $Name ($Repo)..." -ForegroundColor Yellow
    $apiUrl = "https://api.github.com/repos/$Repo/releases/latest"
    $release = Invoke-RestMethod -Uri $apiUrl -Headers @{ "User-Agent" = "PADPlus-Installer/1.0" }

    $asset = $release.assets | Where-Object { $_.name -like "*$PreferredSuffix" } | Select-Object -First 1
    if (-not $asset) {
        $asset = $release.assets | Where-Object { $_.name -like "*$FallbackSuffix" } | Select-Object -First 1
    }

    if (-not $asset) {
        Write-Warning "No se encontro un instalador automatico para $Name. Abre manualmente: https://github.com/$Repo/releases"
        return
    }

    $outFile = Join-Path $tempDir $asset.name
    Write-Host "    Descargando $($asset.name) ($($release.tag_name))..." -ForegroundColor Cyan
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $outFile -UseBasicParsing

    Write-Host "    Ejecutando instalador de $Name..." -ForegroundColor Green
    Start-Process -FilePath $outFile -Wait
}

# 1. Verificar / Instalar .NET 8 Desktop Runtime
Write-Host "[1/3] Verificando .NET 8.0 Windows Desktop Runtime..." -ForegroundColor Yellow
$hasNet8Desktop = $false
try {
    $runtimes = & dotnet --list-runtimes 2>$null
    if ($runtimes -match "Microsoft\.WindowsDesktop\.App 8\.") {
        $hasNet8Desktop = $true
    }
} catch {}

if ($hasNet8Desktop) {
    Write-Host "    OK: .NET 8 Desktop Runtime ya esta instalado." -ForegroundColor Green
} else {
    Write-Host "    No detectado. Instalando Microsoft.DotNet.DesktopRuntime.8..." -ForegroundColor Cyan
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if ($winget) {
        winget install --id Microsoft.DotNet.DesktopRuntime.8 --exact --accept-source-agreements --accept-package-agreements
    } else {
        Write-Host "    Consultando metadatos oficiales de Microsoft (.NET 8 Desktop x64)..." -ForegroundColor Cyan
        try {
            $meta = Invoke-RestMethod -Uri "https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/8.0/releases.json" -Headers @{ "User-Agent" = "PADPlus-Installer/1.0" }
            $latestDesktop = $meta.releases[0].'windowsdesktop'.files | Where-Object { $_.rid -eq "win-x64" -and $_.url -like "*.exe" } | Select-Object -First 1
            if ($latestDesktop -and $latestDesktop.url) {
                $dotnetInstaller = Join-Path $tempDir $latestDesktop.name
                Write-Host "    Descargando $($latestDesktop.name)..." -ForegroundColor Cyan
                Invoke-WebRequest -Uri $latestDesktop.url -OutFile $dotnetInstaller -UseBasicParsing
                Start-Process -FilePath $dotnetInstaller -ArgumentList "/install /passive /norestart" -Wait
            } else {
                throw "No se encontro URL win-x64 en releases.json"
            }
        } catch {
            Write-Warning "No se pudo descargar automaticamente .NET 8 Desktop Runtime ($($_.Exception.Message)). Abriendo pagina oficial..."
            Start-Process "https://dotnet.microsoft.com/en-us/download/dotnet/8.0"
        }
    }
}

# 2. Instalar ViGEmBus (Obligatorio)
Write-Host ""
Write-Host "[2/3] ViGEmBus Driver (Obligatorio para emular Xbox 360 / DualShock 4)" -ForegroundColor Yellow
$installVigem = Read-Host "¿Descargar e instalar/actualizar ViGEmBus desde GitHub oficial? (S/n)"
if ([string]::IsNullOrWhiteSpace($installVigem) -or $installVigem -match "^[sSyY]") {
    Install-GitHubRelease -Name "ViGEmBus" -Repo "nefarius/ViGEmBus" -PreferredSuffix ".exe" -FallbackSuffix "x64.msi"
}

# 3. Instalar HidHide (Recomendado)
Write-Host ""
Write-Host "[3/3] HidHide Driver (Recomendado para evitar doble input en juegos y Steam)" -ForegroundColor Yellow
$installHidHide = Read-Host "¿Descargar e instalar/actualizar HidHide desde GitHub oficial? (S/n)"
if ([string]::IsNullOrWhiteSpace($installHidHide) -or $installHidHide -match "^[sSyY]") {
    Install-GitHubRelease -Name "HidHide" -Repo "nefarius/HidHide" -PreferredSuffix "x64.exe" -FallbackSuffix ".exe"
}

Write-Host ""
Write-Host "============================================================" -ForegroundColor Green
Write-Host "  Proceso completado. Si instalaste drivers nuevos, reinicia" -ForegroundColor Green
Write-Host "  Windows antes de abrir PAD+.exe." -ForegroundColor Green
Write-Host "============================================================" -ForegroundColor Green
pause
