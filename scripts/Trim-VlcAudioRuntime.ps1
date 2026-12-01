[CmdletBinding()]
param(
    [string]$PublishDirectory = "publish",
    [int]$MaximumZipSizeMb = 25
)

$ErrorActionPreference = "Stop"
$publishPath = (Resolve-Path -LiteralPath $PublishDirectory).Path
$vlcRoot = Join-Path $publishPath "libvlc"
$x64Root = Join-Path $vlcRoot "win-x64"
$pluginsRoot = Join-Path $x64Root "plugins"

if (-not (Test-Path -LiteralPath (Join-Path $x64Root "libvlc.dll"))) {
    throw "The x64 libVLC runtime was not found in '$x64Root'."
}

# YouBex Player is x64 and music-only. Drop the duplicate 32-bit runtime,
# VLC translations, scripting engine, and link-time import libraries.
$removePaths = @(
    (Join-Path $vlcRoot "win-x86"),
    (Join-Path $x64Root "locale"),
    (Join-Path $x64Root "lua"),
    (Join-Path $x64Root "libvlc.lib"),
    (Join-Path $x64Root "libvlccore.lib")
)
foreach ($path in $removePaths) {
    if (Test-Path -LiteralPath $path) {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}

# Retain only the native VLC modules required for local music playback,
# audio output callbacks, metadata, equalizer, channel modes and playlists.
$keepPluginFolders = @(
    "access",
    "audio_filter",
    "audio_mixer",
    "audio_output",
    "codec",
    "control",
    "demux",
    "logger",
    "meta_engine",
    "misc",
    "packetizer",
    "stream_filter"
)

Get-ChildItem -LiteralPath $pluginsRoot -Directory | Where-Object {
    $_.Name -notin $keepPluginFolders
} | Remove-Item -Recurse -Force

# Narrow the plugin sets further. libavcodec is retained for audio formats
# that do not have a dedicated small VLC decoder (e.g. WMA/APE/ALAC/WV).
$pluginAllowLists = @{
    access = @(
        "libfilesystem_plugin.dll",
        "libaccess_imem_plugin.dll"
    )
    audio_filter = @(
        "libequalizer_plugin.dll",
        "libparam_eq_plugin.dll",
        "libsimple_channel_mixer_plugin.dll",
        "libscaletempo_plugin.dll",
        "libscaletempo_pitch_plugin.dll",
        "libcompressor_plugin.dll",
        "libnormvol_plugin.dll"
    )
    codec = @(
        "liba52_plugin.dll",
        "libadpcm_plugin.dll",
        "libaes3_plugin.dll",
        "libaraw_plugin.dll",
        "libavcodec_plugin.dll",
        "libdca_plugin.dll",
        "libdmo_plugin.dll",
        "libfaad_plugin.dll",
        "libflac_plugin.dll",
        "libg711_plugin.dll",
        "liblpcm_plugin.dll",
        "libmft_plugin.dll",
        "libmpg123_plugin.dll",
        "libopus_plugin.dll",
        "libspeex_plugin.dll",
        "libtwolame_plugin.dll",
        "libuleaddvaudio_plugin.dll",
        "libvorbis_plugin.dll"
    )
    demux = @(
        "libaiff_plugin.dll",
        "libasf_plugin.dll",
        "libau_plugin.dll",
        "libcaf_plugin.dll",
        "libes_plugin.dll",
        "libflacsys_plugin.dll",
        "libmp4_plugin.dll",
        "libmpc_plugin.dll",
        "libogg_plugin.dll",
        "libplaylist_plugin.dll",
        "librawaud_plugin.dll",
        "libtta_plugin.dll",
        "libvoc_plugin.dll",
        "libwav_plugin.dll",
        "libmpgv_plugin.dll"
    )
    misc = @(
        "liblogger_plugin.dll"
    )
    packetizer = @(
        "libpacketizer_a52_plugin.dll",
        "libpacketizer_dts_plugin.dll",
        "libpacketizer_flac_plugin.dll",
        "libpacketizer_mlp_plugin.dll",
        "libpacketizer_mpeg4audio_plugin.dll",
        "libpacketizer_mpegaudio_plugin.dll",
        "libpacketizer_copy_plugin.dll"
    )
}

foreach ($folderName in $pluginAllowLists.Keys) {
    $folderPath = Join-Path $pluginsRoot $folderName
    if (-not (Test-Path -LiteralPath $folderPath)) {
        throw "Required VLC plugin folder '$folderName' is missing."
    }

    $allowed = $pluginAllowLists[$folderName]
    Get-ChildItem -LiteralPath $folderPath -File -Filter "*.dll" |
        Where-Object { $_.Name -notin $allowed } |
        Remove-Item -Force
}

# Remove non-binary extras (for example Blu-ray Java support). They are not
# used by this local, audio-only player.
Get-ChildItem -LiteralPath $pluginsRoot -File -Recurse |
    Where-Object { $_.Extension -ne ".dll" } |
    Remove-Item -Force

$requiredFiles = @(
    (Join-Path $x64Root "libvlc.dll"),
    (Join-Path $x64Root "libvlccore.dll"),
    (Join-Path $pluginsRoot "codec/libavcodec_plugin.dll"),
    (Join-Path $pluginsRoot "codec/libmpg123_plugin.dll"),
    (Join-Path $pluginsRoot "codec/libflac_plugin.dll"),
    (Join-Path $pluginsRoot "audio_filter/libequalizer_plugin.dll")
)
foreach ($file in $requiredFiles) {
    if (-not (Test-Path -LiteralPath $file)) {
        throw "Required audio runtime file missing after trimming: $file"
    }
}

# Check the actual compressed package size before uploading the artifact.
$sizeCheck = Join-Path $env:RUNNER_TEMP "YouBexPlayer-audio-size-check.zip"
if (Test-Path -LiteralPath $sizeCheck) {
    Remove-Item -LiteralPath $sizeCheck -Force
}
Compress-Archive -Path (Join-Path $publishPath "*") -DestinationPath $sizeCheck -CompressionLevel Optimal
$zipSize = (Get-Item -LiteralPath $sizeCheck).Length
$zipMb = [math]::Round($zipSize / 1MB, 2)
Write-Host "Trimmed audio-only package size: $zipMb MB"
Remove-Item -LiteralPath $sizeCheck -Force

if ($zipSize -gt ($MaximumZipSizeMb * 1MB)) {
    throw "The trimmed package is $zipMb MB, above the $MaximumZipSizeMb MB target."
}
