# YouBex Player

**A personal Windows music player — libVLC playback + an original circular audio visualizer.**

YouBex Player is a standalone music-player project. It uses the VLC multimedia engine through **libVLC / LibVLCSharp** and renders its own circular spectrum from the decoded audio samples. The interface and visualizer are original YouBex work, inspired by the circular music-visualizer concept.

## Current build

- Windows x64 desktop app (WPF, .NET 8)
- VLC/libVLC 3.0.18 native engine, trimmed to x64 audio codecs and required music components
- No bundled 32-bit runtime, VLC GUI, video renderers, subtitles, video filters or VLC visualizer modules
- Music-only playback (video files are intentionally filtered out)
- Live 72-band FFT spectrum rendered as a circular ring
- Add songs with the file picker or drag and drop
- Queue, play/pause, previous/next, seek, volume and mute
- M3U playlist open/save, shuffle, repeat playlist and repeat track
- libVLC equalizer presets and bands, audio-track/channel selection, playback speed and output-device selection
- Keyboard shortcuts: Space, M, arrows, Ctrl+O, Ctrl+E, Ctrl+H and Ctrl+R
- Supports MP3, FLAC, WAV, M4A, AAC, OGG, OPUS, WMA, AIFF, APE, MPC, ALAC and WV

The app initializes Windows audio output only when the first song starts, so a missing default output device does not prevent the main window from opening. It also validates the bundled VLC library folder and writes startup diagnostics. The app uses the VLC engine package directly. You do not need to launch the VLC desktop interface while YouBex Player is running.

## Windows shell integration

The installer adds **Play with YouBex Player** to the MP3 right-click menu and passes the selected file to the player. Startup diagnostics are written to `%LOCALAPPDATA%\YouBexPlayer\startup.log`.

## Get a Windows build

1. Open the repository's **Actions** tab.
2. Open the latest successful **Build YouBex Player (Windows)** run.
3. Download the `YouBexPlayer-win-x64-ultralite` artifact (the build fails CI if its compressed package exceeds 25 MB).
4. Extract the ZIP and run `YouBexPlayer.exe`.

This ultra-light build uses the installed **.NET 8 Desktop Runtime (x64)**. The ZIP is checked against a 25 MB limit before upload; after extraction, keep the folder together because the trimmed x64 VLC audio engine and its plugins ship beside the app. The EXE uses the transparent multi-resolution `icon.ico` at the repository root.

## Build locally

Install the .NET 8 SDK with the Windows desktop workload, then run PowerShell from the repository root:

```powershell
dotnet restore .\src\YouBexPlayer\YouBexPlayer.csproj
dotnet run --project .\src\YouBexPlayer\YouBexPlayer.csproj
```

To publish the lightweight framework-dependent Windows x64 build used by CI (requires the .NET 8 Desktop Runtime x64):

```powershell
dotnet publish .\src\YouBexPlayer\YouBexPlayer.csproj -c Release -r win-x64 --self-contained false -o .\publish
```

## Credits and notices

- **VLC / libVLC** — multimedia engine by the VideoLAN community. This project uses the `VideoLAN.LibVLC.Windows` 3.0.18 package. libVLC is licensed under LGPL-2.1-or-later. [VideoLAN source](https://github.com/videolan/vlc) · [VideoLAN legal information](https://docs.videolan.me/vlc-user/en/support/faq/legalconcerns.html)
- **LibVLCSharp** — .NET bindings for libVLC, by VideoLAN contributors. [Source](https://code.videolan.org/videolan/LibVLCSharp)
- **NAudio** — .NET audio output library. [Source and licence](https://github.com/naudio/NAudio)
- **Avee Player** — circular-visualizer design inspiration only. The YouBex application source does not reference or reuse files from the separate `Avee Player Installer/` folder in this repository, and does not copy Avee's player logic or visualizer templates. YouBex Player is not affiliated with or endorsed by Avee Player.

YouBex Player is an independent project. “VLC” and “Avee Player” are referenced only to identify third-party software and design inspiration; this project is not an official product of either project.

## Licensing

The YouBex source code is provided for personal use while the project is under development. Third-party components remain under their own licences. The VLC package can contain individual plugins with separate licence terms; review the included notices and applicable source obligations before sharing or redistributing a compiled build. This repository's credit notes are not a substitute for those licence texts.
