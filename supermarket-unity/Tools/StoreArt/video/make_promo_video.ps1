# Makes the Google Play promo video (26 s, 1920x1080, 30 fps, H.264 + AAC) from footage of the real game.
#
# How the footage is made (test build on a phone over USB, see Game/TestBridge.cs):
#   1. Get the store ready: push a cmd.txt with  tips 0 / fixall / tidyboxes / seasonal 0 / xmas 0 / restock,
#      open the store and let the shoppers come in for a while (speed 2 for about 30 s, then speed 1).
#   2. Push camera-path.txt as cmd.txt and record the screen at once:
#        scrcpy --no-window --no-control --no-audio --video-bit-rate=24M --max-fps=60 --record=raw.mp4 --time-limit=32
#   3. python make_video_art.py   (the caption ribbons cap1..cap6.png and the end card endcard.png)
#   4. Find where the shots change in the recording and put the times in $shots below:
#        ffmpeg -i raw.mp4 -vf "select='gt(scene,0.25)',showinfo" -an -f null -
#   5. Run this script (Windows PowerShell 5.1 or PowerShell 7, ffmpeg 7 or newer).
param(
    [Parameter(Mandatory = $true)] [string]$Raw,     # the scrcpy recording, 2340x1080
    [Parameter(Mandatory = $true)] [string]$Art,     # folder with cap1..cap6.png and endcard.png
    [Parameter(Mandatory = $true)] [string]$Music,   # Assets/Resources/Music/sunny_checkout.ogg
    [Parameter(Mandatory = $true)] [string]$Voice,   # Assets/Resources/Announcements/welcome.ogg
    [Parameter(Mandatory = $true)] [string]$Ffmpeg,
    [Parameter(Mandatory = $true)] [string]$Out,
    [string]$Gain = '2'                              # dB on the finished sound mix, before the limiter
)
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetDirectoryName($Out)) 'promo-work'
New-Item -ItemType Directory -Force $work | Out-Null

function Invoke-Ff([string[]]$ffArgs) {
    & $Ffmpeg -hide_banner -v error -y @ffArgs
    if ($LASTEXITCODE -ne 0) { throw ('ffmpeg failed: ' + ($ffArgs -join ' ')) }
}

# Each shot: start in the recording (just after the camera cut), length, caption, caption in, caption out, extra.
# Shots overlap by 0.4 s (cross fades), so each caption comes in after its fade and leaves before the next one.
# Lengths are whole frames at 30 fps.
$shots = @(
    @('0.60',  '5.00', 'cap1.png', '0.70', '4.25', ',fade=t=in:st=0:d=0.5'),   # street and the doors
    @('5.68',  '3.90', 'cap2.png', '0.45', '3.15', ''),                          # checkouts
    @('9.66',  '3.90', 'cap3.png', '0.45', '3.15', ''),                          # fruit and flowers
    @('13.61', '3.90', 'cap4.png', '0.45', '3.15', ''),                          # an aisle
    @('17.59', '3.90', 'cap5.png', '0.45', '3.15', ''),                          # the bakery
    @('21.60', '4.40', 'cap6.png', '0.45', '3.45', '')                           # the whole store from above
)
$i = 0
foreach ($s in $shots) {
    $i++
    # the middle 1920x1080 of the phone's 2340x1080 screen; the caption slides down a little as it fades in
    $g = '[0:v]crop=1920:1080:210:0,fps=30,setpts=PTS-STARTPTS,format=yuv420p{0}[b];' +
         '[1:v]format=rgba,fade=t=in:st={1}:d=0.35:alpha=1,fade=t=out:st={2}:d=0.3:alpha=1[c];' +
         '[b][c]overlay=x=0:y=''-46*pow(max(0,1-(t-{1})/0.35),2)'':eval=frame:shortest=1[v]'
    $g = $g -f $s[5], $s[3], $s[4]
    $gf = Join-Path $work ('shot' + $i + '.txt')
    [IO.File]::WriteAllText($gf, $g)
    Invoke-Ff @('-ss', $s[0], '-t', $s[1], '-i', $Raw, '-loop', '1', '-framerate', '30', '-t', $s[1], '-i', (Join-Path $Art $s[2]),
        '-/filter_complex', $gf, '-map', '[v]', '-an', '-c:v', 'libx264', '-preset', 'medium', '-crf', '14', '-pix_fmt', 'yuv420p',
        '-r', '30', (Join-Path $work ('shot' + $i + '.mp4')))
    'shot ' + $i + ' done'
}

# The end card: the key art with the tagline, slowly zooming in, fading out at the very end.
$eg = '[0:v]scale=3840:2160:flags=lanczos,zoompan=z=''1+0.045*on/107'':x=''iw/2-(iw/zoom/2)'':y=''ih/2-(ih/zoom/2)'':d=1:s=1920x1080:fps=30,' +
      'fade=t=out:st=3.15:d=0.45,format=yuv420p[v]'
$egf = Join-Path $work 'end.txt'
[IO.File]::WriteAllText($egf, $eg)
Invoke-Ff @('-loop', '1', '-framerate', '30', '-t', '3.6', '-i', (Join-Path $Art 'endcard.png'), '-/filter_complex', $egf, '-map', '[v]',
    '-c:v', 'libx264', '-preset', 'medium', '-crf', '14', '-pix_fmt', 'yuv420p', '-r', '30', (Join-Path $work 'shot7.mp4'))
'end card done'

# The sound: the store chime (the game's own three soft bell notes, C E G, as GameAudio makes them), the welcome
# announcement over the music (the music dips under the voice), the chime again on the end card, the music fading out.
$note = 'gte(t,{0})*min(1,(t-{0})/0.012)*(0.11*sin(2*PI*{1}*(t-{0}))*exp(-5.657*max(0,t-{0}-0.012))+0.025*sin(4*PI*{1}*(t-{0}))*exp(-9.39*max(0,t-{0}-0.012)))'
$chime = ($note -f '0', '523.25') + '+' + ($note -f '0.36', '659.25') + '+' + ($note -f '0.72', '783.99')
$st = 'aformat=sample_fmts=fltp:sample_rates=48000:channel_layouts=stereo'
$fg = ''
for ($k = 0; $k -le 6; $k++) { $fg += '[' + $k + ':v]fps=30,format=yuv420p,setsar=1[v' + $k + '];' }
$fg += '[v0][v1]xfade=transition=fade:duration=0.4:offset=4.6[x1];' +
       '[x1][v2]xfade=transition=fade:duration=0.4:offset=8.1[x2];' +
       '[x2][v3]xfade=transition=fade:duration=0.4:offset=11.6[x3];' +
       '[x3][v4]xfade=transition=fade:duration=0.4:offset=15.1[x4];' +
       '[x4][v5]xfade=transition=fade:duration=0.4:offset=18.6[x5];' +
       '[x5][v6]xfade=transition=fade:duration=0.6:offset=22.4,format=yuv420p[v];' +
       '[7:a]atrim=0:26,asetpts=PTS-STARTPTS,' + $st + ',volume=''1-0.5*clip((t-1.1)/0.4,0,1)*clip((7.6-t)/0.8,0,1)'':eval=frame,' +
       'afade=t=in:st=0:d=0.6,afade=t=out:st=24:d=2[m];' +
       '[8:a]' + $st + ',adelay=1400:all=1[w];' +
       'aevalsrc=''1.6*(' + $chime + ')'':s=48000:d=2.4,' + $st + ',adelay=250:all=1[c1];' +
       'aevalsrc=''1.2*(' + $chime + ')'':s=48000:d=2.4,' + $st + ',adelay=22700:all=1[c2];' +
       '[m][w][c1][c2]amix=inputs=4:duration=first:normalize=0,volume=' + $Gain + 'dB,' +
       'alimiter=limit=0.84:attack=5:release=80:level=0[a]'
$fgf = Join-Path $work 'final.txt'
[IO.File]::WriteAllText($fgf, $fg)
$in = @()
for ($k = 1; $k -le 7; $k++) { $in += @('-i', (Join-Path $work ('shot' + $k + '.mp4'))) }
$in += @('-i', $Music, '-i', $Voice)
Invoke-Ff ($in + @('-/filter_complex', $fgf, '-map', '[v]', '-map', '[a]', '-c:v', 'libx264', '-preset', 'slow', '-crf', '18',
    '-profile:v', 'high', '-pix_fmt', 'yuv420p', '-r', '30', '-g', '60', '-c:a', 'aac', '-b:a', '192k', '-ar', '48000',
    '-movflags', '+faststart', $Out))
'video done: ' + $Out
