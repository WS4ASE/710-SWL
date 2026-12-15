<#
.SYNOPSIS
    Builds 710SWL.exe and packages a versioned release ZIP in .\dist\.
.PARAMETER SelfContained
    Include the .NET 8 runtime inside 710SWL.exe (larger file, no runtime install required).
#>
param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
Set-Location -Path $PSScriptRoot

# 1. Read <Version> automatically from FT710Monitor.csproj
[xml]$csproj = Get-Content -Path "FT710Monitor.csproj"
$version = ($csproj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).Trim()
if (-not $version) { $version = "1.0.0" }

$suffix = if ($SelfContained) { "win-x64-standalone" } else { "win-x64" }
$scArgs = if ($SelfContained) {
    @("--self-contained", "-p:SelfContained=true")
} else {
    @("--no-self-contained", "-p:SelfContained=false")
}

Write-Host "=== Building 710 SWL v$version ($suffix) ===" -ForegroundColor Cyan

# 2. Stop any running instance so dotnet publish can overwrite 710SWL.exe
Get-Process -Name "710SWL" -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "Stopping running 710SWL.exe (PID $($_.Id))..." -ForegroundColor Yellow
    Stop-Process -Id $_.Id -Force
}
Start-Sleep -Milliseconds 300

# 3. Publish single-file Release executable
$publishDir = Join-Path $PSScriptRoot "bin\Release\net8.0-windows\win-x64\publish"
if (Test-Path $publishDir) { Remove-Item -Path $publishDir -Recurse -Force }

dotnet publish "FT710Monitor.csproj" -c Release -r win-x64 @scArgs -p:PublishSingleFile=true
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

$hash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash
$hashLine = "$hash  $zipName"
Set-Content -Path "$zipPath.sha256" -Value $hashLine -Encoding ASCII

$sizeMB = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)
Write-Host ""
Write-Host "Release package ready:" -ForegroundColor Green
Write-Host "  Archive : $zipPath ($sizeMB MB)"
Write-Host "  SHA-256 : $hash"

