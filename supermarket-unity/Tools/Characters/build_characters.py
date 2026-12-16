"""Builds Assets/Resources/Characters: the avatars' FBX files, their textures converted for phones, the
characters.json manifest and the anims.bytes animation pack.

usage: python3 build_characters.py <rocketbox-clone> <work-dir> [--skip-anims]
Run fetch_rocketbox.py with the same arguments first.
"""
import json, os, shutil, subprocess, sys

here = os.path.dirname(os.path.abspath(__file__))
repo, work = sys.argv[1], os.path.abspath(sys.argv[2])
out_root = os.environ.get('CHARACTERS_OUT') or os.path.normpath(os.path.join(here, '..', '..', 'Assets', 'Resources', 'Characters'))
avatars = json.load(open(os.path.join(here, 'avatars.json')))['avatars']

# meshes and materials (in sub-mesh order) as three.js reads them
lst = os.path.join(work, 'avatars.txt')
with open(lst, 'w') as fh:
    for a in avatars:
        fh.write(f"Avatars/{a['folder']}/{a['id']}/Export/{a['id']}.fbx\n")
res = subprocess.run(['node', os.path.join(here, 'rbtool.cjs'), 'inspect', work, lst], capture_output=True, text=True, check=True)
rows = {}
for line in res.stdout.splitlines():
    cols = line.split('\t')
    if len(cols) == 3:
        rows[cols[0][:-len('.fbx')]] = cols

manifest = {'version': 1, 'source': 'Microsoft Rocketbox Avatar Library (MIT License)', 'avatars': []}
os.makedirs(out_root, exist_ok=True)
for a in avatars:
    aid, folder = a['id'], a['folder']
    _, height, meshes = rows[aid]
    meshes = meshes.split(' | ')
    assert len(meshes) == 1, (aid, meshes)
    mesh, tris, mats = meshes[0].split(':')
    dst = os.path.join(out_root, aid)
    os.makedirs(dst, exist_ok=True)
    shutil.copyfile(os.path.join(work, 'dl', 'Avatars', folder, aid, 'Export', aid + '.fbx'), os.path.join(dst, aid + '.fbx'))
    out = subprocess.run([sys.executable, '-I', os.path.join(here, 'rb_textures.py'), repo, f'{folder}/{aid}', dst, mats.replace('+', ',')],
                         capture_output=True, text=True, check=True).stdout
    entries = json.loads(out.strip().splitlines()[-1])
    for e in entries:
        if e['part'] in a['hide']:
            e['hide'] = True
    words = aid.split('_')
    gender = 'f' if 'Female' in words[:2] else 'm'
    manifest['avatars'].append({'id': aid, 'gender': gender, 'roles': a['roles'], 'height': float(height) / 100.0,
                                'tris': int(tris), 'mesh': mesh, 'mats': entries})
    print(aid, gender, a['roles'], tris, [e['part'] + ('*' if e.get('alpha') else '') for e in entries], flush=True)
with open(os.path.join(out_root, 'characters.json'), 'w') as fh:
    json.dump(manifest, fh, indent=1)

if '--skip-anims' not in sys.argv:
    subprocess.run(['node', os.path.join(here, 'rbtool.cjs'), 'anims', work, os.path.join(here, 'animspec.json'),
                    os.path.join(out_root, 'anims.bytes')], check=True)
