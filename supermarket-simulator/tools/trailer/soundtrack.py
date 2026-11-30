#!/usr/bin/env python3
"""Original synthesized soundtrack + sound effects for the trailer, cut to the captured timeline.

usage: soundtrack.py timeline.json out.wav
120 BPM (one bar = 2 s); every shot starts on a bar line. All sounds are generated here (no samples).
"""
import json
import sys
import wave

import numpy as np
from scipy.signal import butter, fftconvolve, lfilter, sosfilt

SR = 44100
BEAT = 0.5
BAR = 2.0
rng = np.random.default_rng(1234)

tl = json.load(open(sys.argv[1]))
OUT = sys.argv[2]
TOTAL = tl['frames'] / tl['fps']
N = int(TOTAL * SR) + SR  # one spare second, trimmed at the end
shots = tl['timeline']


def midi_hz(m):
    return 440.0 * 2 ** ((m - 69) / 12)


def tt(dur):
    return np.arange(int(dur * SR)) / SR


def lp(x, fc, order=2):
    return sosfilt(butter(order, min(fc, SR * 0.45) / (SR / 2), output='sos'), x)


def hp(x, fc, order=2):
    return sosfilt(butter(order, fc / (SR / 2), btype='high', output='sos'), x)


def bp(x, f1, f2, order=2):
    return sosfilt(butter(order, [f1 / (SR / 2), min(f2, SR * 0.45) / (SR / 2)], btype='band', output='sos'), x)


class Bus:
    def __init__(self):
        self.L = np.zeros(N)
        self.R = np.zeros(N)

    def add(self, sig, t, gain=1.0, pan=0.0, sig_r=None):
        i = int(round(t * SR))
        if i >= N or i < 0:
            return
        j = min(N, i + len(sig))
        a = (pan + 1) * np.pi / 4
        gl, gr = gain * np.cos(a) * np.sqrt(2), gain * np.sin(a) * np.sqrt(2)
        self.L[i:j] += sig[: j - i] * gl
        self.R[i:j] += (sig if sig_r is None else sig_r)[: j - i] * gr


drums, bass, pad, pluckb, lead, fx, sfx, amb = (Bus() for _ in range(8))

# ------------------------------------------------------------------ instruments


def kick():
    t = tt(0.42)
    f = 46 + 120 * np.exp(-t * 30)
    s = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 7.0)
    click = hp(rng.standard_normal(len(t)), 2000) * np.exp(-t * 500) * 0.25
    return np.tanh((s + click) * 1.4) * 0.85


def clap():
    t = tt(0.32)
    n = bp(rng.standard_normal(len(t)), 900, 4200)
    e = np.zeros(len(t))
    for d in (0.0, 0.011, 0.022):
        e += np.where(t >= d, np.exp(-np.maximum(t - d, 0) * 95), 0) * 0.45
    e += np.exp(-t * 18) * 0.55
    body = np.sin(2 * np.pi * 190 * t) * np.exp(-t * 35) * 0.25
    return (n * e + body) * 0.95


def snare():
    t = tt(0.22)
    n = bp(rng.standard_normal(len(t)), 1200, 7000) * np.exp(-t * 26)
    body = np.sin(2 * np.pi * 200 * t) * np.exp(-t * 30) * 0.4
    return (n + body) * 0.7


def hat(open_=False):
    t = tt(0.32 if open_ else 0.06)
    n = hp(rng.standard_normal(len(t)), 7500)
    return n * np.exp(-t * (8.5 if open_ else 75)) * 0.33


def crash():
    t = tt(2.2)
    n = hp(rng.standard_normal(len(t)), 4500)
    return n * np.exp(-t * 2.2) * 0.32


def bass_note(m, dur):
    t = tt(dur + 0.03)
    f = midi_hz(m)
    saw = 2 * ((t * f) % 1) - 1
    sub = np.sin(2 * np.pi * f * t)
    s = lp(0.55 * saw, 900) + 0.85 * sub
    e = np.minimum(1, t / 0.004) * np.exp(-t * 2.2) * np.clip((dur - t) / 0.03 + 1, 0, 1)
    return np.tanh(s * e * 1.3) * 0.55


def pad_chord(ms, dur, bright=2400):
    t = tt(dur + 0.3)
    outs = []
    for side in range(2):
        s = np.zeros(len(t))
        for m in ms:
            f = midi_hz(m)
            for det in (-0.11, 0.0, 0.11):
                ff = f * 2 ** (det / 12)
                s += 2 * ((t * ff + rng.random()) % 1) - 1
        s = lp(s / (len(ms) * 3), bright)
        e = np.minimum(1, t / 0.12) * np.clip((dur + 0.3 - t) / 0.3, 0, 1)
        outs.append(s * e * 0.55)
    return outs


def pluck(m, dur=0.22):
    t = tt(dur)
    f = midi_hz(m)
    raw = 0.5 * np.sign(np.sin(2 * np.pi * f * t)) + 0.5 * (2 * ((t * f) % 1) - 1)
    k = np.exp(-t * 30)
    s = lp(raw, 4200) * k + lp(raw, 1100) * (1 - k)
    return s * np.exp(-t * 13) * np.minimum(1, t / 0.002) * 0.45


def bell(m, dur=0.9, ratio=3.5, idx=2.0):
    t = tt(dur)
    f = midi_hz(m)
    mod = np.sin(2 * np.pi * f * ratio * t) * idx * np.exp(-t * 8)
    s = np.sin(2 * np.pi * f * t + mod) + 0.25 * np.sin(2 * np.pi * 2 * f * t) * np.exp(-t * 6)
    return s * np.minimum(1, t / 0.003) * np.exp(-t * 4.0) * 0.42


def glock(m, dur=1.4):
    t = tt(dur)
    f = midi_hz(m)
    s = np.zeros(len(t))
    for r, a, d in ((1, 1.0, 2.8), (2.76, 0.45, 6), (5.4, 0.22, 10), (8.93, 0.1, 14)):
        s += a * np.sin(2 * np.pi * f * r * t) * np.exp(-t * d)
    return s * np.minimum(1, t / 0.0015) * 0.32


def sleigh():
    t = tt(0.16)
    s = np.zeros(len(t))
    for _ in range(7):
        f = rng.uniform(4800, 9500)
        d = rng.uniform(0, 0.02)
        s += np.where(t > d, np.sin(2 * np.pi * f * (t - d)) * np.exp(-np.maximum(t - d, 0) * rng.uniform(25, 45)), 0)
    s += hp(rng.standard_normal(len(t)), 6000) * np.exp(-t * 40) * 0.6
    return s * 0.09


def riser(dur):
    t = tt(dur)
    n = rng.standard_normal(len(t))
    out = np.zeros(len(t))
    seg = int(0.05 * SR)
    for i in range(0, len(t), seg):
        k = i / len(t)
        fc = 400 + 7000 * k ** 2
        out[i:i + seg] = bp(n[i:i + seg + 0], fc * 0.7, fc * 1.3, 1)
    return out * (t / dur) ** 1.6 * 0.35


# ------------------------------------------------------------------ arrangement
CH = {
    'C': dict(root=36, pad=[60, 64, 67], arp=[72, 76, 79, 84]),
    'G': dict(root=43, pad=[59, 62, 67], arp=[71, 74, 79, 83]),
    'Am': dict(root=45, pad=[60, 64, 69], arp=[72, 76, 81, 84]),
    'F': dict(root=41, pad=[60, 65, 69], arp=[72, 77, 81, 84]),
    'Dm': dict(root=38, pad=[62, 65, 69], arp=[74, 77, 81, 86]),
}
PROG = ['C', 'G', 'Am', 'F']
MELODY = {  # (beat, midi, beats) per chord of the hook
    'C': [(0, 76, .5), (.5, 79, .5), (1, 84, 1), (2, 83, .5), (2.5, 79, .5), (3, 76, 1)],
    'G': [(0, 74, .5), (.5, 79, .5), (1, 83, 1), (2, 81, .5), (2.5, 79, .5), (3, 74, 1)],
    'Am': [(0, 72, .5), (.5, 76, .5), (1, 81, 1), (2, 79, .5), (2.5, 76, .5), (3, 72, .5), (3.5, 74, .5)],
    'F': [(0, 77, .5), (.5, 76, .5), (1, 74, .5), (1.5, 72, .5), (2, 74, 1.5), (3.5, 79, .5)],
}
MELODY_B = {  # answer phrase, a little higher
    'C': [(0, 79, .5), (.5, 84, .5), (1, 88, .5), (1.5, 86, .5), (2, 84, 1), (3, 79, .5), (3.5, 81, .5)],
    'G': [(0, 83, .5), (.5, 81, .5), (1, 79, 1), (2, 74, .5), (2.5, 79, .5), (3, 83, 1)],
    'Am': [(0, 84, .5), (.5, 83, .5), (1, 81, .5), (1.5, 79, .5), (2, 76, 1), (3, 81, .5), (3.5, 79, .5)],
    'F': [(0, 77, .5), (.5, 81, .5), (1, 84, 1), (2, 83, .5), (2.5, 81, .5), (3, 79, 1)],
}

KICK, CLAP, SNARE, HAT, OHAT, CRASH = kick(), clap(), snare(), hat(), hat(True), crash()


def shot_at(t):
    for s in shots:
        if s['start'] - 1e-6 <= t < s['start'] + s['dur'] - 1e-6:
            return s
    return shots[-1]


nbars = int(np.ceil(TOTAL / BAR))
kick_times = []
main_bar_counter = 0
for k in range(nbars):
    t0 = k * BAR
    s = shot_at(t0 + 0.01)
    name = s['name']
    local_bar = int(round((t0 - s['start']) / BAR))
    shot_bars = int(round(s['dur'] / BAR))
    if name == 'end':
        if local_bar == 0:
            # final hit, then a long ringing chord with the hook's first notes
            for m in [48, 60, 64, 67, 72, 76]:
                pad.add(bell(m, 3.5, 2.0, 1.2), t0, 0.32)
            L_, R_ = pad_chord([60, 64, 67, 74], 5.4, 2000)
            pad.add(L_, t0, 0.9, sig_r=R_)
            bass.add(bass_note(36, 3.5), t0, 1.1)
            drums.add(KICK, t0, 1.2)
            drums.add(CRASH, t0, 1.0)
            for i, (b, m) in enumerate([(1.0, 76), (1.5, 79), (2.0, 84), (3.0, 88), (4.0, 84)]):
                lead.add(bell(m, 1.6), t0 + b * BEAT * 2, 0.5)
        continue
    if name == 'xmas':
        chord = ['C', 'G'][local_bar % 2]
        c = CH[chord]
        L_, R_ = pad_chord(c['pad'], BAR, 2000)
        pad.add(L_, t0, 0.75, sig_r=R_)
        for b in range(4):
            drums.add(KICK, t0 + b * BEAT, 0.85 if b % 2 == 0 else 0.55)
            if b % 2 == 1:
                drums.add(CLAP, t0 + b * BEAT, 0.6)
        for e in range(8):
            fx.add(sleigh(), t0 + e * BEAT / 2, 1.0 if e % 2 == 0 else 0.7, pan=0.35)
        for e in range(8):
            bass.add(bass_note(c['root'] + (12 if e % 4 == 2 else 0), BEAT / 2 * 0.9), t0 + e * BEAT / 2, 0.8)
        mel = [(0, 79, .5), (.5, 76, .5), (1, 79, .5), (1.5, 84, .5), (2, 83, 1), (3, 79, 1)] if local_bar % 2 == 0 else \
              [(0, 81, .5), (.5, 79, .5), (1, 77, .5), (1.5, 74, .5), (2, 79, 1), (3, 72, 1)]
        for b, m, d in mel:
            lead.add(glock(m + 12, 1.6), t0 + b * BEAT, 0.55)
        continue
    if name == 'grow':
        chord = ['F', 'G', 'G'][min(2, local_bar)]
        c = CH[chord]
        L_, R_ = pad_chord(c['pad'], BAR, 1600 + 900 * local_bar)
        pad.add(L_, t0, 0.8, sig_r=R_)
        drums.add(CRASH, t0, 0.8)
        for b in range(4):
            drums.add(KICK, t0 + b * BEAT, 1.0)
            kick_times.append(t0 + b * BEAT)
            # chord stabs on the beat
            for m in c['pad']:
                pluckb.add(pluck(m + 12, 0.18), t0 + b * BEAT, 0.5)
        # snare build
        if local_bar >= 1:
            step = BEAT / 2 if local_bar == 1 else BEAT / 4
            n = int(BAR / step)
            for i in range(n):
                drums.add(SNARE, t0 + i * step, 0.25 + 0.55 * (i / n) * (local_bar / 2))
        if local_bar == shot_bars - 1:
            fx.add(riser(BAR), t0, 0.9)
        for e in range(8):
            bass.add(bass_note(c['root'], BEAT / 2 * 0.9), t0 + e * BEAT / 2, 0.85)
        continue
    # ---- main groove
    chord = PROG[main_bar_counter % 4]
    main_bar_counter += 1
    c = CH[chord]
    L_, R_ = pad_chord(c['pad'], BAR)
    pad.add(L_, t0, 0.62, sig_r=R_)
    for b in range(4):
        drums.add(KICK, t0 + b * BEAT, 1.0)
        kick_times.append(t0 + b * BEAT)
        if b in (1, 3):
            drums.add(CLAP, t0 + b * BEAT, 0.62)
    for e in range(8):
        if e % 2 == 1:
            drums.add(OHAT if (e == 7 and k % 2 == 1) else HAT, t0 + e * BEAT / 2, 0.55, pan=0.25)
    for e in range(16):
        if e % 4 == 2:
            drums.add(HAT, t0 + e * BEAT / 4, 0.18, pan=-0.2)
    pattern = [0, 0, 12, 0, 0, 0, 12, 7]
    for e in range(8):
        bass.add(bass_note(c['root'] + pattern[e], BEAT / 2 * 0.86), t0 + e * BEAT / 2, 0.85)
    arp_idx = [0, 1, 2, 3, 2, 1, 2, 3, 0, 1, 2, 3, 2, 3, 2, 1]
    for e in range(16):
        pluckb.add(pluck(c['arp'][arp_idx[e]]), t0 + e * BEAT / 4, 0.22, pan=-0.35 if e % 2 else 0.35)
    if k == 0:
        drums.add(CRASH, t0, 0.8)
    # lead hook: not under the checkout beeps
    if name != 'checkout':
        mel = (MELODY if (main_bar_counter - 1) // 4 % 2 == 0 else MELODY_B)[chord]
        for b, m, d in mel:
            lead.add(bell(m, max(0.5, d * BEAT * 2.2)), t0 + b * BEAT, 0.5)
    # small fill into the next shot
    nxt = shot_at(t0 + BAR + 0.01)
    if nxt is not s and local_bar == shot_bars - 1:
        for i in range(4):
            drums.add(SNARE, t0 + 3 * BEAT + i * BEAT / 4, 0.18 + i * 0.08)

# ------------------------------------------------------------------ sound effects


def sfx_beep():
    t = tt(0.11)
    s = np.sin(2 * np.pi * 1950 * t) + 0.25 * np.sign(np.sin(2 * np.pi * 1950 * t))
    return s * np.minimum(1, t / 0.003) * np.clip((0.11 - t) / 0.015, 0, 1) * 0.32


def sfx_pop():
    t = tt(0.1)
    f = 520 + 520 * np.exp(-t * 45)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 40) * 0.5


def sfx_key():
    t = tt(0.03)
    return (hp(rng.standard_normal(len(t)), 2500) * np.exp(-t * 300) * 0.5 + np.sin(2 * np.pi * 2400 * t) * np.exp(-t * 200) * 0.3)


def sfx_click():
    t = tt(0.04)
    return np.sin(2 * np.pi * 1500 * t) * np.exp(-t * 160) * 0.4 + hp(rng.standard_normal(len(t)), 3000) * np.exp(-t * 400) * 0.2


def sfx_approved():
    out = np.zeros(int(0.6 * SR))
    for d, f, l in ((0.0, 1046.5, 0.18), (0.12, 1568.0, 0.45)):
        t = tt(l)
        s = (np.sin(2 * np.pi * f * t) + 0.3 * np.sin(4 * np.pi * f * t)) * np.minimum(1, t / 0.004) * np.exp(-t * 7)
        i = int(d * SR)
        out[i:i + len(s)] += s * 0.33
    return out


def sfx_chaching():
    out = np.zeros(int(1.6 * SR))
    t = tt(0.12)
    cha = bp(rng.standard_normal(len(t)), 1500, 6000) * np.exp(-t * 30) * 0.35
    out[: len(cha)] += cha
    t = tt(1.4)
    ding = np.zeros(len(t))
    for r, a, d in ((1, 1, 3.2), (2.02, 0.5, 5), (3.01, 0.3, 7), (4.17, 0.18, 9)):
        ding += a * np.sin(2 * np.pi * 2093 * r * t) * np.exp(-t * d)
    i = int(0.09 * SR)
    out[i:i + len(ding)] += ding * np.minimum(1, t / 0.002) * 0.22
    for _ in range(9):  # coins
        tc = tt(0.08)
        f = rng.uniform(3500, 6500)
        j = int(rng.uniform(0.12, 0.5) * SR)
        out[j:j + len(tc)] += np.sin(2 * np.pi * f * tc) * np.exp(-tc * 60) * 0.06
    return out


def sfx_drawer():
    t = tt(0.32)
    n = lp(rng.standard_normal(len(t)), 1800) * np.sin(np.pi * t / 0.32) * 0.25
    th = np.sin(2 * np.pi * 110 * t) * np.exp(-np.maximum(t - 0.26, 0) * 40) * (t > 0.26) * 0.5
    return n + th


def sfx_thud():
    t = tt(0.3)
    s = np.sin(2 * np.pi * (70 + 60 * np.exp(-t * 30)) * t) * np.exp(-t * 16)
    n = lp(rng.standard_normal(len(t)), 900) * np.exp(-t * 30) * 0.5
    return (s + n) * 0.55


def sfx_whoosh():
    d = 0.5
    t = tt(d)
    n = rng.standard_normal(len(t))
    out = np.zeros(len(t))
    seg = int(0.025 * SR)
    for i in range(0, len(t), seg):
        k = i / len(t)
        fc = 350 + 4200 * k
        out[i:i + seg] = bp(n[i:i + seg], fc * 0.6, fc * 1.4, 1)
    return out * np.sin(np.pi * t / d) ** 1.5 * 0.55


def sfx_hit():
    t = tt(1.6)
    boom = np.sin(2 * np.pi * np.cumsum(42 + 60 * np.exp(-t * 12)) / SR) * np.exp(-t * 3.2)
    n = lp(rng.standard_normal(len(t)), 1500) * np.exp(-t * 12) * 0.5
    return np.tanh((boom + n) * 1.2) * 0.55 + crash()[: len(t)] * 0.6


def sfx_truck():
    d = 4.2
    t = tt(d)
    f0 = 34 + 6 * np.clip(1 - t / 2.4, 0, 1)
    buzz = 2 * ((np.cumsum(f0) / SR) % 1) - 1
    rum = lp(rng.standard_normal(len(t)), 220) * 1.4
    s = lp(buzz, 400) * 0.7 + rum
    env = np.clip(t / 0.6, 0, 1) * (0.55 + 0.45 * np.clip(1 - (t - 2.4) / 0.8, 0, 1))
    return s * env * 0.42


def sfx_brake():
    t = tt(0.7)
    return hp(rng.standard_normal(len(t)), 3000) * np.exp(-t * 6) * np.minimum(1, t / 0.02) * 0.22


SFX = {'beep': sfx_beep, 'pop': sfx_pop, 'key': sfx_key, 'click': sfx_click, 'approved': sfx_approved, 'chaching': sfx_chaching,
       'drawer': sfx_drawer, 'thud': sfx_thud, 'whoosh': sfx_whoosh, 'hit': sfx_hit, 'truck': sfx_truck, 'brake': sfx_brake}
start_of = {s['name']: s['start'] for s in shots}
for e in tl['sfx']:
    if e['shot'] not in start_of or e['kind'] not in SFX:
        continue
    at = start_of[e['shot']] + e['t']
    if at >= TOTAL:
        continue
    pan = {'truck': -0.2, 'thud': -0.3, 'brake': -0.4}.get(e['kind'], 0.0)
    sfx.add(SFX[e['kind']](), at, e.get('gain', 1), pan=pan)
# sliding doors as we walk in
if 'enter' in start_of:
    sfx.add(sfx_whoosh(), start_of['enter'] + 1.35, 0.35)

# ambience beds: murmur inside, street outside
murmur = bp(rng.standard_normal(N), 250, 1400)
mod = lp(rng.standard_normal(N), 1.5)
mod = 0.6 + 0.4 * mod / (np.abs(mod).max() + 1e-9)
street = lp(rng.standard_normal(N), 700)
inside = {'aisle', 'checkout', 'stock', 'order', 'staff'}
outside = {'truck', 'grow', 'xmas', 'end'}
for s in shots:
    i, j = int(s['start'] * SR), int((s['start'] + s['dur']) * SR)
    if s['name'] in inside or s['name'] == 'enter':
        amb.L[i:j] += murmur[i:j] * mod[i:j] * 0.05
        amb.R[i:j] += np.roll(murmur, 977)[i:j] * mod[i:j] * 0.05
    if s['name'] in outside or s['name'] == 'enter':
        g = 0.05 if s['name'] != 'end' else 0.03
        amb.L[i:j] += street[i:j] * g
        amb.R[i:j] += np.roll(street, 1531)[i:j] * g

# ------------------------------------------------------------------ mix
# sidechain pump on pad / bass / plucks from the kick
pump = np.ones(N)
for kt in kick_times:
    i = int(kt * SR)
    t = tt(0.32)
    seg = 1 - 0.45 * np.exp(-t * 14)
    j = min(N, i + len(seg))
    pump[i:j] = np.minimum(pump[i:j], seg[: j - i])
for b in (pad, bass, pluckb):
    b.L *= pump
    b.R *= pump

# reverb send for lead / plucks / claps
ir_t = tt(1.6)
ir_l = rng.standard_normal(len(ir_t)) * np.exp(-ir_t * 3.6)
ir_r = rng.standard_normal(len(ir_t)) * np.exp(-ir_t * 3.6)
ir_l, ir_r = lp(ir_l, 6000), lp(ir_r, 6000)
ir_l /= np.sqrt((ir_l ** 2).sum())
ir_r /= np.sqrt((ir_r ** 2).sum())
send_l = lead.L * 0.5 + pluckb.L * 0.35 + drums.L * 0.06 + fx.L * 0.3
send_r = lead.R * 0.5 + pluckb.R * 0.35 + drums.R * 0.06 + fx.R * 0.3
rev_l = fftconvolve(send_l, ir_l)[:N] * 0.55
rev_r = fftconvolve(send_r, ir_r)[:N] * 0.55

music_l = drums.L * 0.9 + bass.L * 0.85 + pad.L * 0.42 + pluckb.L * 0.75 + lead.L * 0.9 + fx.L + rev_l
music_r = drums.R * 0.9 + bass.R * 0.85 + pad.R * 0.42 + pluckb.R * 0.75 + lead.R * 0.9 + fx.R + rev_r
music_l = hp(music_l, 30)
music_r = hp(music_r, 30)

# duck the music a little under sound effects
env = lp(np.abs(sfx.L) + np.abs(sfx.R), 8)
duck = 1 - np.clip(env * 2.2, 0, 0.3)
mix_l = music_l * duck * 0.8 + sfx.L * 1.0 + amb.L
mix_r = music_r * duck * 0.8 + sfx.R * 1.0 + amb.R

# fade in a touch, fade out at the very end
n_total = int(TOTAL * SR)
mix_l, mix_r = mix_l[:n_total], mix_r[:n_total]
fade = np.ones(n_total)
fi = int(0.03 * SR)
fade[:fi] = np.linspace(0, 1, fi)
fo = int(1.2 * SR)
fade[-fo:] = np.linspace(1, 0, fo) ** 1.5
mix_l *= fade
mix_r *= fade

# soft limiter and normalise to -1 dBFS
peak = max(np.abs(mix_l).max(), np.abs(mix_r).max())
drive = 1.6 / peak
mix_l = np.tanh(mix_l * drive)
mix_r = np.tanh(mix_r * drive)
peak = max(np.abs(mix_l).max(), np.abs(mix_r).max())
g = 10 ** (-1 / 20) / peak
pcm = np.empty((n_total, 2), dtype=np.int16)
pcm[:, 0] = np.clip(mix_l * g * 32767, -32768, 32767).astype(np.int16)
pcm[:, 1] = np.clip(mix_r * g * 32767, -32768, 32767).astype(np.int16)
with wave.open(OUT, 'wb') as w:
    w.setnchannels(2)
    w.setsampwidth(2)
    w.setframerate(SR)
    w.writeframes(pcm.tobytes())
print(f'wrote {OUT}: {TOTAL:.2f}s, {len(tl["sfx"])} sfx cues')
