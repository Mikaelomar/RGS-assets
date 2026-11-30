#!/usr/bin/env python3
"""Merge capture timelines, build soundtracks and encode the three trailer versions.

  trailer_16x9.mp4          1920x1080, full length (YouTube / Google Play promo video)
  trailer_9x16.mp4          1080x1920, the same cut framed for phones (TikTok, Reels, Shorts)
  trailer_appstore_30s.mp4  1920x886, 30 s cut for the App Store app preview
"""
import glob
import json
import os
import subprocess
import sys

SP = os.path.dirname(os.path.abspath(__file__))  # this folder: soundtrack.py, overlay images
WORK = os.environ.get('TRAILER_OUT', os.path.join(SP, 'out'))
FR = f'{WORK}/frames_16x9'
OUT = sys.argv[1] if len(sys.argv) > 1 else f'{WORK}/video'
os.makedirs(OUT, exist_ok=True)
ORDER = ['enter', 'aisle', 'checkout', 'stock', 'order', 'truck', 'staff', 'grow', 'xmas', 'end']
DUR = {'enter': 4, 'aisle': 4, 'checkout': 6, 'stock': 4, 'order': 4, 'truck': 4, 'staff': 4, 'grow': 6, 'xmas': 4, 'end': 6}


def run(cmd):
    print('+', ' '.join(cmd)[:220])
    subprocess.run(cmd, check=True)


# ---- merged timeline: shot starts from the fixed durations, cues from whichever run captured each shot
start, t = {}, 0.0
for n in ORDER:
    start[n] = t
    t += DUR[n]
total = t
cues = {}
for f in sorted(glob.glob(f'{FR}/timeline*.json')):
    d = json.load(open(f))
    shots_here = {s['name'] for s in d['timeline']}
    for n in shots_here:
        cues[n] = [e for e in d['sfx'] if e['shot'] == n]  # later files override earlier ones
missing = [n for n in ORDER if n not in cues]
if missing:
    sys.exit(f'no cue list for shots {missing}: run trailer.mjs --norender --shots=...')
nframes = len(glob.glob(f'{FR}/f_*.jpg'))
if nframes < int(total * 30):
    sys.exit(f'only {nframes} frames, need {int(total * 30)}')
full = {'aspect': '16x9', 'fps': 30, 'frames': int(total * 30), 'timeline': [{'name': n, 'start': start[n], 'dur': DUR[n]} for n in ORDER],
        'sfx': [e for n in ORDER for e in cues[n]]}
json.dump(full, open(f'{OUT}/timeline_full.json', 'w'), indent=1)

# ---- 16:9 master
run(['python3', f'{SP}/soundtrack.py', f'{OUT}/timeline_full.json', f'{OUT}/music_full.wav'])
run(['ffmpeg', '-hide_banner', '-loglevel', 'error', '-y', '-i', f'{OUT}/music_full.wav', '-af', 'loudnorm=I=-14:TP=-1.5:LRA=11', '-ar', '48000', f'{OUT}/music_full_norm.wav'])
run(['ffmpeg', '-hide_banner', '-loglevel', 'error', '-y', '-framerate', '30', '-i', f'{FR}/f_%05d.jpg', '-i', f'{OUT}/music_full_norm.wav',
     '-frames:v', str(int(total * 30)), '-c:v', 'libx264', '-preset', 'slow', '-crf', '17', '-pix_fmt', 'yuv420p', '-profile:v', 'high', '-level', '4.2',
     '-c:a', 'aac', '-b:a', '256k', '-ar', '48000', '-shortest', '-movflags', '+faststart', f'{OUT}/trailer_16x9.mp4'])

# ---- 9:16 for phones: gameplay in a rounded frame over a blurred copy, logo on top, call to action below
fc = ('[0:v]split=2[a][b];'
      '[a]scale=-2:1920,crop=1080:1920,boxblur=28:2,eq=brightness=-0.16:saturation=1.15[bg];'
      '[b]scale=1032:580:flags=lanczos,format=rgba[v];'
      '[2:v]format=gray,scale=1032:580[m];'
      '[v][m]alphamerge[vr];'
      '[bg][vr]overlay=24:652:format=auto[t];'
      '[t][1:v]overlay=0:0:format=auto,format=yuv420p[out]')
run(['ffmpeg', '-hide_banner', '-loglevel', 'error', '-y', '-i', f'{OUT}/trailer_16x9.mp4', '-loop', '1', '-i', f'{SP}/vertical_overlay.png', '-loop', '1', '-i', f'{SP}/vmask.png',
     '-filter_complex', fc, '-map', '[out]', '-map', '0:a', '-t', str(total), '-c:v', 'libx264', '-preset', 'slow', '-crf', '18', '-profile:v', 'high',
     '-c:a', 'copy', '-movflags', '+faststart', f'{OUT}/trailer_9x16.mp4'])

# ---- App Store preview: 30 s cut, 1920x886, no mention of other platforms
CUT = ['enter', 'checkout', 'stock', 'order', 'grow', 'end']
assert sum(DUR[n] for n in CUT) == 30
segs = []
tl_cut, sfx_cut, t = [], [], 0.0
for n in CUT:
    tl_cut.append({'name': n, 'start': t, 'dur': DUR[n]})
    sfx_cut += cues[n]
    segs.append((start[n], DUR[n]))
    t += DUR[n]
json.dump({'aspect': '16x9', 'fps': 30, 'frames': 900, 'timeline': tl_cut, 'sfx': sfx_cut}, open(f'{OUT}/timeline_30s.json', 'w'), indent=1)
run(['python3', f'{SP}/soundtrack.py', f'{OUT}/timeline_30s.json', f'{OUT}/music_30s.wav'])
run(['ffmpeg', '-hide_banner', '-loglevel', 'error', '-y', '-i', f'{OUT}/music_30s.wav', '-af', 'loudnorm=I=-14:TP=-1.5:LRA=11', '-ar', '48000', f'{OUT}/music_30s_norm.wav'])
parts = ''.join(f'[0:v]trim=start={s}:duration={d},setpts=PTS-STARTPTS[s{i}];' for i, (s, d) in enumerate(segs))
fc = (parts + ''.join(f'[s{i}]' for i in range(len(segs))) + f'concat=n={len(segs)}:v=1:a=0[cut];'
      '[cut]split=2[c1][c2];'
      '[c1]scale=1920:-2,crop=1920:886,boxblur=24:2,eq=brightness=-0.14[bg];'
      '[c2]scale=1574:886:flags=lanczos[fg];'
      '[bg][fg]overlay=173:0,format=yuv420p[out]')
run(['ffmpeg', '-hide_banner', '-loglevel', 'error', '-y', '-i', f'{OUT}/trailer_16x9.mp4', '-i', f'{OUT}/music_30s_norm.wav', '-filter_complex', fc,
     '-map', '[out]', '-map', '1:a', '-t', '30', '-r', '30', '-c:v', 'libx264', '-preset', 'slow', '-crf', '17', '-profile:v', 'high', '-level', '4.0',
     '-c:a', 'aac', '-b:a', '256k', '-ar', '48000', '-movflags', '+faststart', f'{OUT}/trailer_appstore_30s.mp4'])
for f in ('trailer_16x9.mp4', 'trailer_9x16.mp4', 'trailer_appstore_30s.mp4'):
    p = f'{OUT}/{f}'
    print(f, f'{os.path.getsize(p) / 1e6:.1f} MB')
