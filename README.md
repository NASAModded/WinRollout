# WinRollout

A native **WinUI 3** manager for Windows 11 Controlled Feature Rollouts (CFR).

## Features
- **Build-aware rollout catalog:** Automatically detects your Windows 11 build (including 25H2 / 26H2) and filters out older-build rollouts.
- **Native Windows Feature Management APIs:** Reads and writes directly to Windows' kernel Runtime store (`ntdll.dll`) and obfuscated Boot registry store (`HKLM\SYSTEM\CurrentControlSet\Control\FeatureManagement\Overrides`).
- **17,000+ documented feature names:** Bundles ViVe's feature dictionary with human-readable names and one-click online refresh.
- **My Enabled Features + Automatic Microsoft Rollout Graduation:** Tracks every feature you enable separately, and automatically removes it from *My Enabled Features* (back to Windows Default) once Microsoft officially rolls it out.
- **One-click In-App Backups:** Save and restore feature override snapshots inside the app without a file picker.
- **Built-in GitHub Auto-Updater:** Automatically checks `NASAModded/WinRollout` releases and installs updates in place.

## Download & Install
Download the latest `WinRollout-Setup-*-x64.exe` installer from the [Releases](https://github.com/NASAModded/WinRollout/releases) page.

## Building Locally
```powershell
dotnet build WinRollout.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64
```

To build the Windows installer locally (requires Inno Setup 6):
```powershell
ISCC.exe /DAppVersion=1.0.0 installer\WinRollout.iss
```
