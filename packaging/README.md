# Packaging notes

This directory contains Windows packaging assets for **markquill**:

- `markquill.iss` — Inno Setup script that installs `markquill.exe`, creates Start Menu entries, and includes an uninstaller.

## Inputs

The script expects a published win-x64 app directory. By default:

- `SourceDir`: `../artifacts/publish/markquill-win-x64`
- `OutputDir`: `../artifacts/installer`

You can override both values at compile time via `iscc` defines.

## Manual installer build

```powershell
iscc "/DAppVersion=0.5.0" "/DSourceDir=C:\path\to\publish" "/DOutputDir=C:\path\to\installer" .\packaging\markquill.iss
```

## Recommended path

Use the root script instead so publish + zip + installer stay consistent:

```powershell
pwsh ./scripts/package-windows.ps1 -Version 0.5.0
```
