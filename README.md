# YouBex Player

**A Windows music player with a custom YouBex interface, powered by VLC itself.**

YouBex Player uses VLC's native Windows audio output for the actual music. A second silent libVLC decoder supplies PCM samples to the original circular spectrum artwork; this visualizer-only callback path never replaces the main player's sound output.

## Current build

- Windows x64 desktop app (WPF, .NET 8)
- Full VLC 3.0.18 x64 runtime and original plugin set
- VLC-native audio output and codec/demux pipeline
- A video-reference-inspired neon plasma ring visualizer with a central YouBex logo medallion, flowing multicolour light bands and an animated deep-space background; fed by a silent, callback-only libVLC decoder
- VLC-native master volume (0–200%), wheel-adjustable volume slider, mute, equalizer, audio-track, channel and playback-speed controls
- Audio output device selection through libVLC when the active VLC audio backend exposes device enumeration
- Music file picker and drag-and-drop queue
- M3U playlist open/save, shuffle, repeat playlist and repeat track
- Windows Explorer **Open with → YouBex Player** registration for every supported music format
- MP3 Explorer action: **Play with YouBex Player**
- MP3, FLAC, WAV, M4A, AAC, OGG, OPUS, WMA, AIFF, APE, MPC, ALAC and WV

The main player uses VLC's native Windows audio output. A separate silent libVLC player decodes the same track into PCM callbacks for the audio-reactive plasma ribbons only; those callbacks do not replace the main player's audio output. The WPF visualizer recreates the supplied video's dark medallion, glowing irregular rings, sweeping light trails and particle-filled background without embedding a video surface.

## Requirements

- Windows 10/11 x64.
- .NET 8 Desktop Runtime x64.

## Windows shell integration

The installer registers **YouBex Player** in Windows **Open with** for MP3, FLAC, WAV, M4A, AAC, OGG, OPUS, WMA, AIFF, APE, MPC, ALAC and WV. It also keeps the direct **Play with YouBex Player** MP3 context-menu action. Selected files are passed to the app when opened from Explorer. Startup diagnostics are written to `%LOCALAPPDATA%\YouBexPlayer\startup.log`.

## Get a Windows build

1. Open the repository's **Actions** tab.
2. Open the latest successful **Build YouBex Player — Full VLC runtime** run.
3. Download the `YouBexPlayer-v0.4.1-full-vlc` artifact.
4. Extract the complete folder and run `YouBexPlayer.exe`.

The full x64 VLC runtime and its plugins are shipped beside the app. Do not remove the VLC plugin folders; native audio output and the silent visualizer decoder both depend on them.

## Build locally

Install the .NET 8 SDK with the Windows desktop workload, then run PowerShell from the repository root:

```powershell
dotnet restore .\src\YouBexPlayer\YouBexPlayer.csproj
dotnet run --project .\src\YouBexPlayer\YouBexPlayer.csproj
```

To publish the framework-dependent Windows x64 build (requires the .NET 8 Desktop Runtime x64):

```powershell
dotnet publish .\src\YouBexPlayer\YouBexPlayer.csproj -c Release -r win-x64 --self-contained false -o .\publish
```

## Credits and notices

- **VLC / libVLC** — multimedia engine by the VideoLAN community. This project uses the `VideoLAN.LibVLC.Windows` 3.0.18 package. libVLC is licensed under LGPL-2.1-or-later. [VideoLAN source](https://github.com/videolan/vlc) · [VideoLAN legal information](https://docs.videolan.me/vlc-user/en/support/faq/legalconcerns.html)
- **LibVLCSharp** — .NET bindings by VideoLAN contributors. [Source](https://code.videolan.org/videolan/LibVLCSharp)
- **Visualizer:** original YouBex WPF drawing based on the video reference supplied for this project. The referenced video is not bundled into the application.

YouBex Player is an independent UI project and is not an official VideoLAN product.

## Licensing

Third-party components remain under their own licences. VLC plugins can carry additional notices and obligations; retain the full upstream notices and review the applicable source and licensing terms before redistribution.
