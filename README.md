# YouBex Player

<p align="center">
  <img src="https://raw.githubusercontent.com/KyZer-HADOC/YouBexPlayer/main/icon.ico" width="96" alt="YouBex Player icon">
</p>

<h1 align="center">YouBex Player</h1>
<p align="center"><strong>A music-only Windows player with a neon visualizer and VLC-powered audio.</strong></p>

<p align="center">
  <a href="https://github.com/KyZer-HADOC/YouBexPlayer/releases/latest"><img src="https://img.shields.io/github/v/release/KyZer-HADOC/YouBexPlayer?display_name=tag&style=for-the-badge" alt="Latest release"></a>
  <a href="https://github.com/KyZer-HADOC/YouBexPlayer/releases"><img src="https://img.shields.io/github/downloads/KyZer-HADOC/YouBexPlayer/total?style=for-the-badge" alt="Downloads"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-5865F2?style=for-the-badge" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/architecture-x64-8A2BE2?style=for-the-badge" alt="x64">
</p>

<p align="center">
  <a href="https://github.com/KyZer-HADOC/YouBexPlayer/releases/latest"><strong>Download latest version</strong></a>
  ·
  <a href="https://github.com/KyZer-HADOC/YouBexPlayer/issues">Report a bug</a>
  ·
  <a href="https://github.com/KyZer-HADOC/YouBexPlayer/actions">Builds</a>
</p>

---

## ✨ About

**YouBex Player** is a lightweight-style, music-focused desktop player for Windows. It combines a custom dark YouBex interface, a multi-layer bass-reactive neon visualizer and VLC's native audio engine.

The main player sends music directly through VLC's native Windows audio output. A separate silent libVLC decoder provides audio samples for the WPF visualizer, so visualizer processing does not replace the main player's sound output.

> **Current stable release: v0.4.5 — Full VLC**
>
> v0.4.5 keeps the latest neon visualizer improvements and adds a native in-app promo window for the YouBex Gems reward.

## ⬇️ Download

| Package | Download | Size |
|---|---|---:|
| **Windows Installer** | [YouBexPlayer-Setup-v0.4.5.exe](https://github.com/KyZer-HADOC/YouBexPlayer/releases/download/v0.4.5/YouBexPlayer-Setup-v0.4.5.exe) | ~75 MB |
| **Portable package** | [YouBexPlayer-v0.4.5-Full-VLC-win-x64.zip](https://github.com/KyZer-HADOC/YouBexPlayer/releases/download/v0.4.5/YouBexPlayer-v0.4.5-Full-VLC-win-x64.zip) | ~150 MB |

[View the full v0.4.5 release and changelog »](https://github.com/KyZer-HADOC/YouBexPlayer/releases/tag/v0.4.5)

### Install

1. Download the **Windows Installer** above.
2. Close any older YouBex Player window.
3. Run `YouBexPlayer-Setup-v0.4.5.exe` and complete setup.
4. Launch **YouBex Player** from the Start menu or desktop shortcut.

The installer uses the same application identity and install location as previous versions, so running the new installer upgrades the existing installation.

### Portable version

1. Download the portable ZIP.
2. Extract the **entire** ZIP into a folder.
3. Run `YouBexPlayer.exe` from that folder.

Keep the bundled `libvlc` folder and its plugin subfolders beside the app. Do not remove or move them; VLC playback and visualizer decoding depend on those files.

## 🎨 Features

### Bass-reactive neon visualizer (v0.4.5)

- Multi-layer dark stage with drifting dust, soft bokeh lights, ambient rays and a cinematic vignette.
- 72-band logarithmic spectrum analysis drives the neon ring, secondary rings and spectrum bars around the YouBex logo disc.
- Kick, snare and hi-hat onsets are detected separately; bass hits trigger expanding shock rings, flying neon shards and subtle camera zoom/shake.
- Eleven selectable neon colour themes, with layered visual effects. Click the visualizer stage to cycle themes.
- Spectrum history is timestamped against the track timeline so the visualizer follows the main player's media position instead of reacting to decoder-ahead audio.
- The primary VLC player keeps native Windows audio output; a separate silent libVLC decoder supplies PCM samples to the visualizer.
- This is an original WPF implementation inspired by the supplied reference description. It does not include Avee Player source code, templates or original assets.

### KyZer Gems promo

- Open the **💎 PROMO** button in the player toolbar.
- Promo code: `YouBex-9845` — **300 Gems**.
- Use **Copy Code** to copy the code, or **Open Gems Shop** to visit the shop.
- Sign in to your KyZer account on the Gems Shop page, then redeem the code.

### Music playback

- VLC-native audio output and VLC decoding engine.
- Supports common music formats: **MP3, FLAC, WAV, M4A, AAC, OGG, OPUS, WMA, AIFF, AIF, APE, MPC, ALAC and WV**.
- Add music through the file picker or drag and drop.
- Select a track with a **single click** to play it.
- Clicking the currently playing track again does not restart it; a paused track resumes.

### Audio controls

- Master volume from **0% to 200%**.
- Click the volume slider to jump to a level; drag it for fine control.
- Scroll the mouse wheel over the volume slider to adjust volume.
- Mute, equalizer, playback speed, channel and audio output device controls.
- The available output-device list depends on the active VLC audio backend.

> Going above 100% can cause clipping or distortion, depending on the recording and speakers.

### Playlist and library

- Add multiple music files to the queue.
- Open **M3U and M3U8** playlists; save **M3U** playlists. Relative paths, local file URIs, UTF-8 playlists and filenames containing spaces are supported.
- Shuffle playback.
- Repeat the current track or the full playlist.

### Windows Explorer integration

The installer registers YouBex Player in Windows **Open with** for all supported audio formats. It also adds a direct **Play with YouBex Player** action to the MP3 right-click menu.

## 🖥️ System requirements

- Windows 10 or Windows 11, 64-bit.
- .NET 8 Desktop Runtime, x64.
- A Windows-compatible audio output device.

[Download .NET 8 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)

## 🛠️ Build from source

### Requirements

- .NET 8 SDK.
- Windows 10/11 x64.
- Internet access during NuGet restore.

### Run locally

Open PowerShell at the repository root:

```powershell
dotnet restore .\src\YouBexPlayer\YouBexPlayer.csproj
dotnet run --project .\src\YouBexPlayer\YouBexPlayer.csproj
```

### Publish a Windows x64 build

```powershell
dotnet publish .\src\YouBexPlayer\YouBexPlayer.csproj -c Release -r win-x64 --self-contained false -o .\publish
```

The published application expects the .NET 8 Desktop Runtime x64 on the target PC. Keep the complete VLC runtime and plugin folders in the published output.

## 🧰 Troubleshooting

- **App does not start:** install or repair the .NET 8 Desktop Runtime x64, then launch again.
- **No sound:** open YouBex Player's audio settings and check the selected VLC output device. Also confirm that Windows is sending audio to the intended playback device.
- **Visualizer does not animate:** make sure the full VLC runtime and plugin folders are present. Do not run the executable separately from the portable ZIP's files.
- **Need startup details:** check the log at `%LOCALAPPDATA%\YouBexPlayer\startup.log`.

When reporting a bug, include the app version, a short description of what happened and the relevant part of the startup log. Do not post private audio files or personal information.

## 🙌 Credits

- **VLC / libVLC** — multimedia engine and native audio playback by the [VideoLAN project](https://github.com/videolan/vlc).
- **LibVLCSharp** — .NET bindings for libVLC by the [LibVLCSharp contributors](https://code.videolan.org/videolan/LibVLCSharp).
- **Visualizer style inspiration** — Avee Player and the visual reference shared for this project. The YouBex visualizer is an independent WPF recreation; it does not embed Avee Player or the reference video.
- **YouBex Player interface and integration** — built for the YouBex Player project.

YouBex Player is an independent project and is not an official VideoLAN or Avee Player product.

## 📄 Third-party licences

Third-party libraries and VLC components remain subject to their respective licences and notices. Review and retain the upstream licensing information when redistributing the application. See the [VideoLAN legal information](https://docs.videolan.me/vlc-user/en/support/faq/legalconcerns.html).

---

<p align="center">
  <strong>YouBex Player</strong><br>
  Made for music. Powered by VLC.
</p>
