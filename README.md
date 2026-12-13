# Quick Research Trainer

A Windows trainer and in-game mod for Captain of Industry. This release targets **Captain of Industry v0.8.8d**, Steam build **26535502**. The bridge checks the SHA-256 of the loaded game core assembly before registering controls. Other builds are unsupported.

## Install

1. Close the game and any older trainer. Download `QuickResearchTrainerApp-1.5.0.exe` from the [Releases page](https://github.com/SDTarnauceanu/CapIndTrainer/releases).
2. Open the trainer and select **Install / Update Game Bridge**.
3. Start the game and load a save with **Quick Research Trainer** enabled.

| Control | Effect |
| --- | --- |
| Ctrl+Alt+F12 | Finish current research. This enables Sandbox mode if needed. |
| Ctrl+Alt+F11 | Add 100 units to each product type that already has stock. |
| Add Selected Resource | Add the specified amount of the selected product. |
| Freeze Unity | Hold Unity at the specified value while the switch is on. |

The trainer and mod exchange command and status files under `%APPDATA%\Captain of Industry\QuickResearchTrainer` on the same PC.

## Build

Use Windows, a .NET SDK, the .NET Framework 4.8 targeting pack, and a local install of the supported game build. Run these commands from the repository root in PowerShell.

```powershell
$gameInstall = Read-Host "Path to your Captain of Industry install folder"
dotnet build .\QuickResearchTrainer\QuickResearchTrainer.csproj -c Release "-p:COI_ROOT=$gameInstall"
dotnet build .\QuickResearchTrainerApp\QuickResearchTrainerApp.csproj -c Release
```

The app is built at `QuickResearchTrainerApp/bin/Release/net48/QuickResearchTrainerApp.exe`. It embeds the trainer bridge and mod manifest. Game assemblies are referenced from the local installation.

## Release versioning and validation

Git tags and release titles use `YYYYMMDD.HHMM`, generated at publication in the `America/Detroit` time zone (24-hour clock). The internal trainer build remains 1.5.0. This is a single-player testing build; full in-game validation is still required. Use a backup save.
