param(
    [string]$Version = "0.5.0-dev",
    [string]$Configuration = "Release",
    [string]$RuntimeIdentifier = "win-x64",
    [switch]$SkipInstaller,
    [switch]$Clean
)

$ErrorActionPreference = "Stop"

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Resolve-Path (Join-Path $scriptRoot "..")
$projectPath = Join-Path $repoRoot "src/Markquill.App/Markquill.App.csproj"
$artifactsRoot = Join-Path $repoRoot "artifacts"
$publishDir = Join-Path $artifactsRoot "publish/markquill-$RuntimeIdentifier"
$portableDir = Join-Path $artifactsRoot "portable"
$installerDir = Join-Path $artifactsRoot "installer"
$portableZip = Join-Path $portableDir "markquill-$Version-$RuntimeIdentifier-portable.zip"
$innoScript = Join-Path $repoRoot "packaging/markquill.iss"

if ($Clean -and (Test-Path $artifactsRoot)) {
    Remove-Item -Recurse -Force $artifactsRoot
}

New-Item -ItemType Directory -Force -Path $publishDir | Out-Null
New-Item -ItemType Directory -Force -Path $portableDir | Out-Null
New-Item -ItemType Directory -Force -Path $installerDir | Out-Null

Write-Host "Publishing markquill ($Version) for $RuntimeIdentifier..."
dotnet publish $projectPath `
    -c $Configuration `
    -r $RuntimeIdentifier `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:PublishReadyToRun=true `
    -p:PublishTrimmed=false `
    -p:Version=$Version `
    -p:InformationalVersion=$Version `
    -o $publishDir

if (Test-Path $portableZip) {
    Remove-Item -Force $portableZip
}

Write-Host "Creating portable zip: $portableZip"
Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $portableZip -Force

if (-not $SkipInstaller) {
    if (Get-Command iscc.exe -ErrorAction SilentlyContinue) {
        Write-Host "Building installer with Inno Setup..."
        & iscc.exe "/DAppVersion=$Version" "/DSourceDir=$publishDir" "/DOutputDir=$installerDir" $innoScript
    }
    elseif (Get-Command iscc -ErrorAction SilentlyContinue) {
        Write-Host "Building installer with Inno Setup..."
        & iscc "/DAppVersion=$Version" "/DSourceDir=$publishDir" "/DOutputDir=$installerDir" $innoScript
    }
    else {
        Write-Warning "Inno Setup compiler (iscc) not found. Portable zip was created; installer build skipped."
    }
}

Write-Host "Done."
Write-Host "Publish folder: $publishDir"
Write-Host "Portable zip:  $portableZip"
if (-not $SkipInstaller) {
    Write-Host "Installer dir: $installerDir"
}
