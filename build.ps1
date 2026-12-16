<#
.SYNOPSIS
    Builds 710SWL.exe (.NET 10 LTS) and packages versioned release artifacts in .\dist\.
.PARAMETER FrameworkDependent
    Build a small framework-dependent executable instead of bundling the .NET 10 runtime.
.PARAMETER BuildInstaller
    Compile the Inno Setup Windows installer (710SWL-v<version>-win-x64-Setup.exe) in addition to the ZIP.
#>
param(
    [switch]$FrameworkDependent,
    [switch]$BuildInstaller
)

$ErrorActionPreference = "Stop"
Set-Location -Path $PSScriptRoot

# 1. Read <Version> and <TargetFramework> automatically from 710SWL.Desktop.csproj
$csprojPath = Join-Path $PSScriptRoot "src\710SWL.Desktop\710SWL.Desktop.csproj"
[xml]$csproj = Get-Content -Path $csprojPath
$version = ($csproj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).Trim()
if (-not $version) { $version = "2.0.0" }

$tfm = ($csproj.Project.PropertyGroup.TargetFramework | Where-Object { $_ } | Select-Object -First 1).Trim()
if (-not $tfm) { $tfm = "net10.0" }

$selfContained = -not $FrameworkDependent
$suffix = if ($selfContained) { "win-x64-standalone" } else { "win-x64" }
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

Write-Host "=== Building 710 SWL v$version ($tfm, $suffix) ===" -ForegroundColor Cyan

# 2. Stop any running instance so dotnet publish can overwrite 710SWL.exe
Get-Process -Name "710SWL" -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "Stopping running 710SWL.exe (PID $($_.Id))..." -ForegroundColor Yellow
    Stop-Process -Id $_.Id -Force
}
Start-Sleep -Milliseconds 300

# 3. Publish single-file Release executable
$publishDir = Join-Path $PSScriptRoot "src\710SWL.Desktop\bin\Release\$tfm\win-x64\publish"
if (Test-Path $publishDir) { Remove-Item -Path $publishDir -Recurse -Force }

dotnet publish $csprojPath -c Release -r win-x64 @scArgs `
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

# 4. Stage release files in a clean temporary folder
$distDir = Join-Path $PSScriptRoot "dist"
$stageDir = Join-Path $distDir "stage_710SWL"
if (Test-Path $stageDir) { Remove-Item -Path $stageDir -Recurse -Force }
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

Copy-Item -Path $exePath -Destination $stageDir
foreach ($doc in @("README.md", "HELP.md", "CHANGELOG.md", "LICENSE")) {
    $docPath = Join-Path $PSScriptRoot $doc
    if (Test-Path $docPath) {
        Copy-Item -Path $docPath -Destination $stageDir
    }
}

# 5. Create versioned ZIP archive and SHA-256 hash
$zipName = "710SWL-v$version-$suffix.zip"
$zipPath = Join-Path $distDir $zipName
if (Test-Path $zipPath) { Remove-Item -Path $zipPath -Force }

Compress-Archive -Path "$stageDir\*" -DestinationPath $zipPath -CompressionLevel Optimal
Remove-Item -Path $stageDir -Recurse -Force

$zipHash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash
Set-Content -Path "$zipPath.sha256" -Value "$zipHash  $zipName" -Encoding ASCII

$zipSizeMB = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)
Write-Host ""
Write-Host "Standalone ZIP ready:" -ForegroundColor Green
Write-Host "  Archive : $zipPath ($zipSizeMB MB)"
Write-Host "  SHA-256 : $zipHash"

# 6. Optionally compile the Inno Setup Windows installer
if ($BuildInstaller) {
    $isccCmd = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    $isccPath = if ($isccCmd) {
        $isccCmd.Source
    } elseif (Test-Path "C:\Program Files (x86)\Inno Setup 6\ISCC.exe") {
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
    } elseif (Test-Path "C:\Program Files\Inno Setup 6\ISCC.exe") {
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    } else {
        throw "Inno Setup 6 (ISCC.exe) not found. Install Inno Setup 6 or run without -BuildInstaller."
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
