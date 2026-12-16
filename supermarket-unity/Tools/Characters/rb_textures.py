"""Convert Rocketbox TGA textures of one avatar into compact mobile textures.

usage: python3 -I rb_textures.py <repo> <avatarDir e.g. Adults/Female_Adult_01> <outDir> <materials comma list>
Writes <part>_c.jpg|png, <part>_n.jpg, <part>_s.jpg and prints a JSON line describing the materials.
"""
import sys, os, json, subprocess, tempfile, shutil
import numpy as np
from PIL import Image, ImageFilter

repo, avatar_dir, out_dir, mats = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4].split(',')
os.makedirs(out_dir, exist_ok=True)

files = subprocess.run(['git', '-C', repo, 'ls-tree', '-r', '--name-only', 'HEAD', '--', f'Assets/Avatars/{avatar_dir}/Textures'],
                       capture_output=True, text=True, check=True).stdout.split('\n')
tex = {os.path.basename(f).lower(): f for f in files if f.lower().endswith('.tga')}

SIZES = {  # part -> (color, normal, spec)
    'body': (1024, 512, 512),
    'head': (1024, 512, 256),
}
DEFAULT_SIZES = (512, 256, 256)

tmp = tempfile.mkdtemp(prefix='rbtex_')

def fetch(name):
    path = tex.get(name.lower())
    if not path:
        return None
    dst = os.path.join(tmp, os.path.basename(path))
    with open(dst, 'wb') as fh:
        subprocess.run(['git', '-C', repo, 'cat-file', '-p', f'HEAD:{path}'], stdout=fh, check=True)
    return dst

def find(code, part, kind, suf):
    cands = [f'{code}_{part}_{kind}{suf}.tga', f'{code}_{part}_opacity_{kind}{suf}.tga']
    for c in cands:
        if c.lower() in tex:
            return c
    return None

def box(img, r):
    """Separable box blur of a 2D float array with edge clamping."""
    out = img
    for axis in (0, 1):
        pad = [(0, 0), (0, 0)]
        pad[axis] = (r + 1, r)
        c = np.cumsum(np.pad(out, pad, mode='edge'), axis=axis)
        n = out.shape[axis]
        if axis == 0:
            out = (c[2 * r + 1:2 * r + 1 + n] - c[:n]) / (2 * r + 1)
        else:
            out = (c[:, 2 * r + 1:2 * r + 1 + n] - c[:, :n]) / (2 * r + 1)
    return out


def dilate(rgb, a):
    """Bleed colour into transparent texels so mip-maps and filtering do not darken edges."""
    w = (a > 8).astype(np.float64)
    acc = rgb * w[..., None]
    out = rgb.copy()
    filled = w > 0
    for radius in (2, 4, 8, 16, 32, 64):
        den = box(w, radius)
        ok = (~filled) & (den > 1e-4)
        if ok.any():
            for k in range(3):
                num = box(acc[..., k], radius)
                ch = out[..., k]
                ch[ok] = num[ok] / den[ok]
            filled = filled | ok
    if (~filled).any():
        out[~filled] = rgb[w > 0].mean(0) if w.sum() > 0 else 128
    return out

result = []
for m in mats:
    code, part = m.split('_', 1)
    suf = ''
    p = part.lower()
    if p.startswith('a_'):
        p, suf = p[2:], '_a'
    sizes = SIZES.get(p, DEFAULT_SIZES)
    entry = {'name': m, 'part': p, 'alpha': False}
    cname = find(code, p, 'color', suf)
    if cname:
        src = fetch(cname)
        im = Image.open(src)
        has_alpha = im.mode == 'RGBA' and np.asarray(im)[..., 3].min() < 250
        size = sizes[0] if not has_alpha else min(sizes[0], 512)
        im = im.resize((size, size), Image.LANCZOS)
        if has_alpha:
            arr = np.asarray(im).astype(np.float32)
            rgb = dilate(arr[..., :3], arr[..., 3])
            outa = np.concatenate([rgb, arr[..., 3:4]], -1).clip(0, 255).astype(np.uint8)
            Image.fromarray(outa, 'RGBA').save(os.path.join(out_dir, f'{p}_c.png'), optimize=True)
            entry['alpha'] = True
        else:
            im.convert('RGB').save(os.path.join(out_dir, f'{p}_c.jpg'), quality=88, optimize=True)
        os.remove(src)
    nname = find(code, p, 'normal', suf)
    if nname:
        src = fetch(nname)
        Image.open(src).convert('RGB').resize((sizes[1], sizes[1]), Image.LANCZOS).save(os.path.join(out_dir, f'{p}_n.jpg'), quality=92, optimize=True)
        os.remove(src)
        entry['normal'] = True
    sname = find(code, p, 'specular', suf)
    if sname:
        src = fetch(sname)
        Image.open(src).convert('L').resize((sizes[2], sizes[2]), Image.LANCZOS).save(os.path.join(out_dir, f'{p}_s.jpg'), quality=85, optimize=True)
        os.remove(src)
        entry['spec'] = True
    entry['color'] = bool(cname)
    result.append(entry)

shutil.rmtree(tmp, ignore_errors=True)
print(json.dumps(result))
