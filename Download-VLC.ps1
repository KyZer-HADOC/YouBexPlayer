$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$uri = 'https://get.videolan.org/vlc/3.0.24/win64/vlc-3.0.24-win64.exe'
$outFile = Join-Path $PSScriptRoot 'VLC-3.0.24-win64.exe'

Write-Host 'Downloading VLC Media Player 3.0.24 (64-bit)...'
try {
    Invoke-WebRequest -Uri $uri -OutFile $outFile
    if (-not (Test-Path -LiteralPath $outFile) -or (Get-Item -LiteralPath $outFile).Length -eq 0) {
        throw 'The downloaded installer is missing or empty.'
    }
    Write-Host "Download complete: $outFile" -ForegroundColor Green
}
catch {
    if (Test-Path -LiteralPath $outFile) {
        Remove-Item -LiteralPath $outFile -Force -ErrorAction SilentlyContinue
    }
    Write-Error "VLC download failed: $($_.Exception.Message)"
    exit 1
}
