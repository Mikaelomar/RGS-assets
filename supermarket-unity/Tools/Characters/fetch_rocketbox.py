"""Copies the Rocketbox files the game uses out of a git clone of github.com/microsoft/Microsoft-Rocketbox.

usage: python3 fetch_rocketbox.py <rocketbox-clone> <work-dir>

A blobless clone is enough (git clone --filter=blob:none --no-checkout ...): every file is read with
`git cat-file`, which downloads only the blobs that are needed. Writes <work>/dl/Avatars/... and
<work>/dl/Animations/... (the paths under Assets/ in the repository).
"""
import json, os, subprocess, sys

here = os.path.dirname(os.path.abspath(__file__))
repo, work = sys.argv[1], sys.argv[2]
avatars = json.load(open(os.path.join(here, 'avatars.json')))['avatars']
spec = json.load(open(os.path.join(here, 'animspec.json')))
paths = [f"dl/Avatars/{a['folder']}/{a['id']}/Export/{a['id']}.fbx" for a in avatars]
paths += [s['fbx'] for s in spec['skeletons']] + [c['file'] for c in spec['clips']]
for rel in dict.fromkeys(paths):
    dst = os.path.join(work, rel)
    if os.path.exists(dst) and os.path.getsize(dst) > 0:
        continue
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    with open(dst + '.part', 'wb') as fh:
        subprocess.run(['git', '-C', repo, 'cat-file', '-p', 'HEAD:Assets/' + rel[len('dl/'):]], stdout=fh, check=True)
    os.replace(dst + '.part', dst)
    print(rel, os.path.getsize(dst), flush=True)
