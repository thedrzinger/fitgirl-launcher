# FitGirl Launcher

A Windows desktop launcher for a folder of FitGirl repacks. It scans your library folders, shows each game as a cover tile with Steam details and screenshots, and starts the installer (or the installed game) with one click.

## Features

- **Library scanning**: finds every folder tagged `[FitGirl ... Repack]` (including Switch and HV repacks) across one or more library folders. Everything else is ignored.
- **One tile per game**: the same game found in several folders or variants becomes one tile with a version picker. Your choice is remembered.
- **Steam details**: cover art, screenshots, genres, release date and age rating are pulled from the Steam store. Doubtful matches are flagged with "Is this the right game?", and you can pick the right listing yourself.
- **Cover art fallback**: if Steam has no portrait cover, the launcher can try [SteamGridDB](https://www.steamgriddb.com/) (needs your own API key).
- **Disk space check**: compares the game's install size with the free space on your drives and warns you before installing if it won't fit.
- **Launching**: runs the repack's `setup.exe`, or the installed game's exe once one is recorded.
- **Browsing**: search, A–Z / recently added sort, NEW badges, "Surprise me", and a screenshot viewer with arrow-key navigation.
- **Auto-updates**: checks GitHub Releases for a newer version and installs it when you click "Download and install".

## Installing

1. Go to the [Releases](https://github.com/thedrzinger/fitgirl-launcher/releases) page.
2. Download `FitGirlLauncher-win-Setup.exe` from the latest release and run it.
3. Open **Settings** in the launcher and add the folder (or folders) where your repacks live.

Auto-updates only work in a copy installed with the Setup.exe. A portable zip is also attached to each release.

## Settings and data

Everything is stored locally in `%AppData%\FitGirlLauncher`:

| File | Contents |
|---|---|
| `settings.json` | Library folders, chosen versions, SteamGridDB API key |
| `steam-details.json` | Cached Steam matches and details |
| `art-cache\` | Downloaded cover art |
| `update.log` | Update errors, if any |

## Building from source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows. The code lives on the `source` branch.

```powershell
git clone -b source https://github.com/thedrzinger/fitgirl-launcher.git
cd fitgirl-launcher
dotnet build
dotnet test
dotnet run --project FitGirlLauncher
```

A dev build run this way can't check for updates. Installers are built with [Velopack](https://velopack.io/).

## Disclaimer

This is an unofficial fan project, not affiliated with FitGirl Repacks, Valve/Steam, or SteamGridDB. It only organizes and launches files already on your computer.
