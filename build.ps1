<#
.SYNOPSIS
    Builds self-contained 710SWL.exe (.NET 10 LTS, win-x64) and compiles the Inno Setup Windows Installer in .\dist\.
.PARAMETER FrameworkDependent
    Build a framework-dependent executable instead of bundling the .NET 10 runtime.
.PARAMETER SkipInstaller
    Publish 710SWL.exe only without compiling the Inno Setup Windows Installer.
.PARAMETER BuildInstaller
    Retained for backward compatibility (the Windows Installer is now built by default unless -SkipInstaller is specified).
#>
param(
    [switch]$FrameworkDependent,
    [switch]$SkipInstaller,
    [switch]$BuildInstaller
)

$ErrorActionPreference = "Stop"
Set-Location -Path $PSScriptRoot

# 1. Read <Version> and <TargetFramework> automatically from FT710Monitor.csproj
[xml]$csproj = Get-Content -Path "FT710Monitor.csproj"
$version = ($csproj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).Trim()
if (-not $version) { $version = "1.0.0" }

$tfm = ($csproj.Project.PropertyGroup.TargetFramework | Where-Object { $_ } | Select-Object -First 1).Trim()
if (-not $tfm) { $tfm = "net10.0-windows" }

$selfContained = -not $FrameworkDependent
$scArgs = if ($selfContained) {
    @(
        "--self-contained",
        "-p:SelfContained=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:EnableCompressionInSingleFile=true"
    )
} else {
    @(
        "--no-self-contained",
        "-p:SelfContained=false"
    )
}

Write-Host "=== Building 710 SWL v$version ($tfm, win-x64) ===" -ForegroundColor Cyan

# 2. Stop any running instance so dotnet publish can overwrite 710SWL.exe
Get-Process -Name "710SWL" -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "Stopping running 710SWL.exe (PID $($_.Id))..." -ForegroundColor Yellow
    Stop-Process -Id $_.Id -Force
}
Start-Sleep -Milliseconds 300

# 3. Publish single-file Release executable
$publishDir = Join-Path $PSScriptRoot "bin\Release\$tfm\win-x64\publish"
if (Test-Path $publishDir) { Remove-Item -Path $publishDir -Recurse -Force }

dotnet publish "FT710Monitor.csproj" -c Release -r win-x64 @scArgs `
    -p:PublishSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$exePath = Join-Path $publishDir "710SWL.exe"
if (-not (Test-Path $exePath)) {
    throw "Expected executable not found at $exePath"
}

# 3b. Stage FTDI FT4222 runtime DLLs (LibFT4222-64.dll + ftd2xx.dll) beside 710SWL.exe
Write-Host "=== Staging FT4222 runtime DLLs ===" -ForegroundColor Cyan
$ft4222WheelUrl = "https://files.pythonhosted.org/packages/37/e7/0ce6994b43b45cfaf20865ede2d2315b034e8d0d5101a6421e7c58769700/ft4222-1.14.0-cp312-cp312-win_amd64.whl"
$ft4222ExpectedSha256 = "DCA2C1585825E87FFD4DC7D3045C9438FD4C9A6DCDAA52D469F370B2DF1302E0"
$ft4222TempZip = Join-Path $env:TEMP "ft4222-1.14.0-win_amd64.zip"
$ft4222ExtractDir = Join-Path $env:TEMP "ft4222-extract"

Invoke-WebRequest -Uri $ft4222WheelUrl -OutFile $ft4222TempZip -UseBasicParsing
$actualWhlHash = (Get-FileHash -Path $ft4222TempZip -Algorithm SHA256).Hash
if ($actualWhlHash -ne $ft4222ExpectedSha256) {
    throw "FT4222 package SHA-256 mismatch! Expected $ft4222ExpectedSha256, got $actualWhlHash"
}

if (Test-Path $ft4222ExtractDir) { Remove-Item -Path $ft4222ExtractDir -Recurse -Force }
Expand-Archive -Path $ft4222TempZip -DestinationPath $ft4222ExtractDir -Force

foreach ($dllName in @("LibFT4222-64.dll", "ftd2xx.dll")) {
    $srcDll = Join-Path $ft4222ExtractDir "ft4222\$dllName"
    if (-not (Test-Path $srcDll)) {
        throw "Expected FT4222 DLL not found in archive: $srcDll"
    }
    Copy-Item -Path $srcDll -Destination (Join-Path $publishDir $dllName) -Force
    Write-Host "  Staged $dllName"
}

Remove-Item -Path $ft4222TempZip -Force -ErrorAction SilentlyContinue
Remove-Item -Path $ft4222ExtractDir -Recurse -Force -ErrorAction SilentlyContinue

# 4. Compile the Inno Setup Windows Installer + SHA-256 checksum
if (-not $SkipInstaller) {
    $distDir = Join-Path $PSScriptRoot "dist"
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null

    $isccCmd = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    $isccPath = if ($isccCmd) {
        $isccCmd.Source
    } elseif (Test-Path "C:\Program Files (x86)\Inno Setup 6\ISCC.exe") {
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
    } elseif (Test-Path "C:\Program Files\Inno Setup 6\ISCC.exe") {
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    } else {
        throw "Inno Setup 6 (ISCC.exe) not found. Install Inno Setup 6 or run with -SkipInstaller."
    }

    $issPath = Join-Path $PSScriptRoot "installer\710SWL.iss"
    Write-Host ""
    Write-Host "=== Building Windows Installer via Inno Setup ===" -ForegroundColor Cyan
    & $isccPath "/DAppVersion=$version" "/DSourceDir=$publishDir" "/DOutputDir=$distDir" $issPath
    if ($LASTEXITCODE -ne 0) {
        throw "ISCC.exe failed with exit code $LASTEXITCODE"
    }

    $setupName = "710SWL-v$version-win-x64-Setup.exe"
    $setupPath = Join-Path $distDir $setupName
    if (-not (Test-Path $setupPath)) {
        throw "Expected installer not found at $setupPath"
    }

    $setupHash = (Get-FileHash -Path $setupPath -Algorithm SHA256).Hash
    Set-Content -Path "$setupPath.sha256" -Value "$setupHash  $setupName" -Encoding ASCII

    $setupSizeMB = [math]::Round((Get-Item $setupPath).Length / 1MB, 2)
    Write-Host ""
    Write-Host "Windows Installer ready:" -ForegroundColor Green
    Write-Host "  Setup   : $setupPath ($setupSizeMB MB)"
    Write-Host "  SHA-256 : $setupHash"
}
