// Reference reader/player for the RBAN animation pack (mirrors the C# runtime).
export function parseRBAN(buf) {
  const dv = new DataView(buf); let o = 0;
  const u8 = () => dv.getUint8(o++);
  const u16 = () => { const v = dv.getUint16(o, true); o += 2; return v; };
  const u32 = () => { const v = dv.getUint32(o, true); o += 4; return v; };
  const i16 = () => { const v = dv.getInt16(o, true); o += 2; return v; };
  const f32 = () => { const v = dv.getFloat32(o, true); o += 4; return v; };
  const str = () => { const n = u8(); let s = ''; for (let i = 0; i < n; i++) s += String.fromCharCode(u8()); return s; };
  const magic = String.fromCharCode(u8(), u8(), u8(), u8());
  if (magic !== 'RBAN') throw new Error('bad magic');
  const version = u32();
  const nb = u16(); const bones = []; for (let i = 0; i < nb; i++) bones.push(str());
  const nsk = u8(); const skeletons = {};
  for (let s = 0; s < nsk; s++) {
    const name = str(); const pos = [], rot = [];
    for (let b = 0; b < nb; b++) { pos.push([f32(), f32(), f32()]); rot.push([f32(), f32(), f32(), f32()]); }
    skeletons[name] = { pos, rot };
  }
  const nc = u16(); const clips = {};
  for (let c = 0; c < nc; c++) {
    const name = str(); const flags = u8(); const fps = f32(); const frames = u16(); const speed = f32(); const duration = f32();
    const isConst = []; for (let b = 0; b < nb; b++) isConst.push(u8() === 1);
    const constQ = new Array(nb).fill(null);
    for (let b = 0; b < nb; b++) if (isConst[b]) constQ[b] = [i16() / 32767, i16() / 32767, i16() / 32767, i16() / 32767];
    const animIdx = []; for (let b = 0; b < nb; b++) if (!isConst[b]) animIdx.push(b);
    const root = new Float32Array(frames * 3); const rot = new Int16Array(frames * animIdx.length * 4);
    for (let f = 0; f < frames; f++) {
      root[f * 3] = f32(); root[f * 3 + 1] = f32(); root[f * 3 + 2] = f32();
      for (let k = 0; k < animIdx.length; k++) for (let j = 0; j < 4; j++) rot[(f * animIdx.length + k) * 4 + j] = i16();
    }
    clips[name] = { name, loop: !!(flags & 1), trimmed: !!(flags & 2), fps, frames, speed, duration, isConst, constQ, animIdx, root, rot };
  }
  return { version, bones, skeletons, clips, bytes: o };
}
export function samplePose(clip, t, nb) {
  const n = clip.frames; let f = t * clip.fps; let i0, i1, a;
  if (clip.loop) { f = ((f % n) + n) % n; i0 = Math.floor(f); i1 = (i0 + 1) % n; a = f - i0; }
  else { f = Math.max(0, Math.min(n - 1, f)); i0 = Math.floor(f); i1 = Math.min(n - 1, i0 + 1); a = f - i0; }
  const rots = new Array(nb); const k2 = clip.animIdx.length;
  for (let b = 0; b < nb; b++) if (clip.isConst[b]) rots[b] = clip.constQ[b];
  clip.animIdx.forEach((b, k) => {
    const p = (i0 * k2 + k) * 4, q = (i1 * k2 + k) * 4; const r = clip.rot;
    let x1 = r[q] / 32767, y1 = r[q + 1] / 32767, z1 = r[q + 2] / 32767, w1 = r[q + 3] / 32767;
    const x0 = r[p] / 32767, y0 = r[p + 1] / 32767, z0 = r[p + 2] / 32767, w0 = r[p + 3] / 32767;
    if (x0 * x1 + y0 * y1 + z0 * z1 + w0 * w1 < 0) { x1 = -x1; y1 = -y1; z1 = -z1; w1 = -w1; }
    let x = x0 + (x1 - x0) * a, y = y0 + (y1 - y0) * a, z = z0 + (z1 - z0) * a, w = w0 + (w1 - w0) * a;
    const l = Math.hypot(x, y, z, w); rots[b] = [x / l, y / l, z / l, w / l];
  });
  const R = clip.root; const root = [R[i0 * 3] + (R[i1 * 3] - R[i0 * 3]) * a, R[i0 * 3 + 1] + (R[i1 * 3 + 1] - R[i0 * 3 + 1]) * a, R[i0 * 3 + 2] + (R[i1 * 3 + 2] - R[i0 * 3 + 2]) * a];
  return { rots, root };
}
