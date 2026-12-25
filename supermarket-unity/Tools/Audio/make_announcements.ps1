# Makes the store announcements (Assets/Resources/Announcements/<id>.ogg) from announcements.txt with an offline
# text-to-speech voice, then gives them a soft store-speaker sound.
#
# Needs (all free, nothing is sent anywhere):
#   sherpa-onnx  https://github.com/k2-fsa/sherpa-onnx/releases  (win-x64-static-MD-Release, sherpa-onnx-offline-tts.exe)
#   Kokoro v1.0  https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models  (kokoro-multi-lang-v1_0, Apache-2.0)
#   ffmpeg       https://github.com/BtbN/FFmpeg-Builds/releases  (with libvorbis)
#
# Usage (PowerShell, from this folder):
#   .\make_announcements.ps1 -Tts <sherpa-onnx-offline-tts.exe> -Model <kokoro-multi-lang-v1_0 folder> -Ffmpeg <ffmpeg.exe>
#
# extra-en.txt adds the word forms the Kokoro lexicon does not have (vegetables, arrived, ...): a word missing from
# both lexicons is skipped silently, so the script stops when that happens. Its first line is a placeholder, so
# a byte order mark that a Windows editor may put at the start of the file cannot spoil a real word.
param(
    [Parameter(Mandatory = $true)][string]$Tts,
    [Parameter(Mandatory = $true)][string]$Model,
    [Parameter(Mandatory = $true)][string]$Ffmpeg,
    [string]$Out = "$PSScriptRoot\..\..\Assets\Resources\Announcements",
    [double]$Speed = 1.12
)
$ErrorActionPreference = 'Stop'
$raw = Join-Path $env:TEMP 'sm-announcements'
New-Item -ItemType Directory -Force $raw | Out-Null
New-Item -ItemType Directory -Force $Out | Out-Null
$lexicon = "$Model\lexicon-us-en.txt,$PSScriptRoot\extra-en.txt"
# store speaker: no rumble or hiss, a little room echo, even loudness (-18 LUFS), a short lead-in and tail
$af = 'highpass=f=140,lowpass=f=7800,aecho=0.9:0.5:37|69:0.10|0.06,' +
      'acompressor=threshold=-24dB:ratio=2.5:attack=6:release=160:makeup=2,' +
      'loudnorm=I=-18:TP=-2:LRA=8,adelay=120:all=1,apad=pad_dur=0.45'

foreach ($line in Get-Content -Encoding UTF8 "$PSScriptRoot\announcements.txt") {
    if ($line -match '^\s*(#|$)') { continue }
    $id, $sid, $text = $line.Split('|')
    $wav = "$raw\$id.wav"
    $log = & $Tts "--kokoro-model=$Model\model.onnx" "--kokoro-voices=$Model\voices.bin" `
        "--kokoro-tokens=$Model\tokens.txt" "--kokoro-lexicon=$lexicon" --num-threads=4 "--sid=$sid" `
        "--kokoro-length-scale=$Speed" --tts-silence-scale=0.35 "--output-filename=$wav" $text 2>&1 | Out-String
    $missing = [regex]::Matches($log, "OOV word skipped: '([^']+)'") | ForEach-Object { $_.Groups[1].Value }
    if ($missing) { throw "$id`: add these words to extra-en.txt: $($missing -join ', ')" }
    & $Ffmpeg -hide_banner -v error -y -i $wav -af $af -ar 32000 -ac 1 -c:a libvorbis -q:a 4 "$Out\$id.ogg"
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed for $id" }
    Write-Host "$id ok"
}
