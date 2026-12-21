#!/usr/bin/env python3
"""The store's background music: two original, gentle easy-listening pieces written here note by note
("Aisle Bossa", a soft bossa nova, and "Sunny Checkout", a light pop tune), played by FluidSynth with the
Fluid R3 General MIDI soundfont ((c) 2000-2002, 2008 Frank Wen, MIT license) and saved as Ogg Vorbis files
that the game streams (Assets/Resources/Music).

usage: make_store_music.py <folder for the .ogg files> [<preview.mp3>]
needs: fluidsynth, FluidR3_GM.sf2 (Debian/Ubuntu package fluid-soundfont-gm; another path with SF2=...),
ffmpeg with libvorbis and libmp3lame, and the Python packages mido, numpy and scipy.
The humanizing uses fixed seeds, so every run makes the same music.
"""
import os
import subprocess
import sys
import tempfile

import mido
import numpy as np
from scipy.signal import butter, lfilter, sosfilt

SF2 = os.environ.get('SF2', '/usr/share/sounds/sf2/FluidR3_GM.sf2')
SR = 44100
TPB = 480
STEPS = {'C': 0, 'D': 2, 'E': 4, 'F': 5, 'G': 7, 'A': 9, 'B': 11}


def m(name):
    """'C#5' -> MIDI note number (C4 = 60)."""
    k, i = STEPS[name[0]], 1
    while name[i] in '#b':
        k += 1 if name[i] == '#' else -1
        i += 1
    return k + 12 * (int(name[i:]) + 1)


def bars(text):
    """A melody: one line per bar of 'note:beat:length' items, the beat counted from the start of the bar."""
    out = []
    for line in text.strip().splitlines():
        notes = []
        for item in line.split():
            p, b, d = item.split(':')
            notes.append((m(p), float(b), float(d)))
        out.append(notes)
    return out


def slots(chart):
    """(bar, beat in bar, chord, length) of every chord of a chart (a list of bars of (chord, beats))."""
    out = []
    for bi, bar in enumerate(chart):
        t = 0.0
        for chord, length in bar:
            out.append((bi, t, chord, length))
            t += length
    return out


def chord_at(chart, bar, beat):
    t = 0.0
    for chord, length in chart[bar]:
        if beat < t + length - 1e-6:
            return chord
        t += length
    return chart[bar][-1][0]


class Score:
    def __init__(self, bpm, seed):
        self.bpm = bpm
        self.rng = np.random.default_rng(seed)
        self.notes = []  # [beat, channel, pitch, length, velocity]
        self.setup = []

    def channel(self, ch, program, volume, pan, reverb, chorus=0):
        self.setup.append((ch, program, volume, pan, reverb, chorus))

    def note(self, ch, beat, pitch, length, vel, loose=True):
        if loose:
            beat += self.rng.normal(0, 0.007)
        vel = int(np.clip(vel + self.rng.integers(-5, 6), 1, 127))
        self.notes.append([max(0.0, beat), ch, int(pitch), max(0.04, length), vel])

    def chord(self, ch, beat, pitches, length, vel, strum=0.0):
        for i, p in enumerate(pitches):
            self.note(ch, beat + i * strum, p, length - i * strum, vel - (len(pitches) - 1 - i) * 2)

    def save_midi(self, path, tail_beats, only=None):
        # a note struck again on the same channel ends just before the new stroke
        self.notes.sort(key=lambda n: (n[1], n[2], n[0]))
        for a, b in zip(self.notes, self.notes[1:]):
            if a[1] == b[1] and a[2] == b[2] and a[0] + a[3] > b[0] - 0.02:
                a[3] = max(0.03, b[0] - 0.02 - a[0])
        ev = []
        for ch, prog, vol, pan, rev, cho in self.setup:
            if only is not None and ch != only:
                continue
            ev.append((0, 0, mido.Message('program_change', channel=ch, program=prog)))
            for cc, v in ((7, vol), (10, pan), (91, rev), (93, cho)):
                ev.append((0, 0, mido.Message('control_change', channel=ch, control=cc, value=v)))
        end = max(n[0] + n[3] for n in self.notes) * TPB + TPB
        for beat, ch, p, length, vel in self.notes:
            if only is not None and ch != only:
                continue
            on = TPB + int(round(beat * TPB))  # one quiet beat first, for the set-up
            off = on + max(1, int(round(length * TPB)))
            ev.append((on, 2, mido.Message('note_on', channel=ch, note=p, velocity=vel)))
            ev.append((off, 1, mido.Message('note_off', channel=ch, note=p, velocity=0)))
        ev.sort(key=lambda e: (e[0], e[1]))
        mid = mido.MidiFile(ticks_per_beat=TPB)
        tr = mido.MidiTrack()
        mid.tracks.append(tr)
        tr.append(mido.MetaMessage('set_tempo', tempo=mido.bpm2tempo(self.bpm), time=0))
        t = 0
        for tick, _, msg in ev:
            tr.append(msg.copy(time=tick - t))
            t = tick
        tr.append(mido.MetaMessage('end_of_track', time=int(end) - t + int(tail_beats * TPB)))
        mid.save(path)


# ---------------------------------------------------------------------------------------------- the band's parts
def melody(sc, ch, bar0, mel, shift=0, vel=78):
    for bi, notes in enumerate(mel):
        for p, b, d in notes:
            accent = 6 if b == int(b) and int(b) % 2 == 0 else 0
            sc.note(ch, (bar0 + bi) * 4 + b, p + shift, d * 0.96, vel + accent)


def clave_plucks(sc, ch, bar0, chart, voicing, vel, strum):
    """Chords on the bossa clave: beats 1, 2+ and 4 in one bar, 2 and 3+ in the next."""
    for bi in range(len(chart)):
        hits = (0, 1.5, 3) if bi % 2 == 0 else (1, 2.5)
        for k, b in enumerate(hits):
            nxt = hits[k + 1] if k + 1 < len(hits) else 4 + (1 if bi % 2 == 0 else 0)
            c = chord_at(chart, bi, b)
            sc.chord(ch, (bar0 + bi) * 4 + b, voicing[c], min(1.6, nxt - b) * 0.95, vel + (4 if k == 0 else 0), strum)


def pad(sc, ch, bar0, chart, voicing, vel, top=0, up=0):
    for bi, b, c, length in slots(chart):
        notes = voicing[c][-top:] if top else voicing[c]
        sc.chord(ch, (bar0 + bi) * 4 + b, [p + up for p in notes], length - 0.08, vel)


def bass_bossa(sc, ch, bar0, chart, root, vel):
    for bi, b, c, length in slots(chart):
        r = root[c]
        f = r + 7 if r + 7 <= 50 else r - 5
        t = (bar0 + bi) * 4 + b
        sc.note(ch, t, r, 1.4, vel + 6)
        sc.note(ch, t + 1.5, f, 0.45, vel - 6)
        if length >= 4:
            sc.note(ch, t + 2, f, 1.4, vel)
            sc.note(ch, t + 3.5, r, 0.45, vel - 8)


def bass_pop(sc, ch, bar0, chart, root, vel, next_root):
    sl = slots(chart)
    for i, (bi, b, c, length) in enumerate(sl):
        r = root[c]
        f = r + 7 if r + 7 <= 50 else r - 5
        t = (bar0 + bi) * 4 + b
        sc.note(ch, t, r, 1.4, vel + 6)
        sc.note(ch, t + 1.5, r, 0.45, vel - 8)
        if length >= 4:
            nr = root[sl[i + 1][2]] if i + 1 < len(sl) else next_root
            sc.note(ch, t + 2, f, 0.9, vel)
            sc.note(ch, t + 3, nr - 1 if nr != r else f, 0.9, vel - 6)


SHAKER = (48, 30, 38, 30, 46, 30, 38, 30)
HATS = (44, 26, 36, 26, 42, 26, 36, 26)


def drums_bossa(sc, bar0, n, kick=True, stick=True, shaker=True):
    for bi in range(n):
        t = (bar0 + bi) * 4
        if shaker:
            for k in range(8):
                sc.note(9, t + k * 0.5, 70, 0.2, SHAKER[k])
        if stick:
            for b in ((0, 1.5, 3) if bi % 2 == 0 else (1, 2.5)):
                sc.note(9, t + b, 37, 0.2, 56)
        if kick:
            for b, v in ((0, 50), (1.5, 30), (2, 46), (3.5, 30)):
                sc.note(9, t + b, 36, 0.2, v)


def drums_pop(sc, bar0, n, kick=True, stick=True):
    for bi in range(n):
        t = (bar0 + bi) * 4
        open_hat = (bar0 + bi) % 4 == 3
        for k in range(8):
            if open_hat and k == 7:
                sc.note(9, t + 3.5, 46, 0.4, 30)
            else:
                sc.note(9, t + k * 0.5, 42, 0.2, HATS[k])
        if stick:
            sc.note(9, t + 1, 37, 0.2, 50)
            sc.note(9, t + 3, 37, 0.2, 52)
        if kick:
            sc.note(9, t, 36, 0.2, 56)
            sc.note(9, t + 2, 36, 0.2, 50)
            if bi % 2 == 1:
                sc.note(9, t + 2.5, 36, 0.2, 34)


def guitar_arp(sc, ch, bar0, chart, voicing, vel):
    order = (0, 2, 1, 3, 2, 1, 3, 2)
    for bi in range(len(chart)):
        for k in range(8):
            c = chord_at(chart, bi, k * 0.5)
            v = voicing[c]
            sc.note(ch, (bar0 + bi) * 4 + k * 0.5, v[order[k] % len(v)], 1.1, vel + (6 if k % 2 == 0 else 0))


# ---------------------------------------------------------------------------------------------- the pieces
def aisle_bossa():
    """A soft bossa nova in F major: vibraphone and flute over nylon guitar, Rhodes, bass and brushes."""
    sc = Score(bpm=100, seed=11)
    GTR, EP, VIB, BASS, STR, FL, EPM, DR = 0, 1, 2, 3, 4, 5, 6, 9
    sc.channel(GTR, 24, 100, 84, 50, 10)
    sc.channel(EP, 4, 100, 44, 55, 40)
    sc.channel(VIB, 11, 100, 70, 62, 0)
    sc.channel(BASS, 32, 100, 64, 18, 0)
    sc.channel(STR, 49, 100, 54, 85, 25)
    sc.channel(FL, 73, 100, 58, 62, 0)
    sc.channel(EPM, 4, 100, 56, 58, 35)
    sc.channel(DR, 40, 100, 64, 38, 0)
    # loudness of each part while it plays, in dB against the tune (the stems are mixed to these)
    mix = {VIB: 0, FL: -1, EPM: 0, GTR: -6, EP: -9, BASS: -4, STR: -11, DR: -8}
    V = {'Fmaj9': [52, 55, 57, 60], 'Gm9': [53, 57, 58, 62], 'C13': [52, 57, 58, 62], 'Am9': [55, 59, 60, 64],
         'D13': [54, 59, 60, 64], 'Dm9': [53, 57, 60, 64], 'Bbmaj9': [57, 60, 62, 65], 'Eb13': [55, 60, 61, 65]}
    R = {'Fmaj9': 41, 'Gm9': 43, 'C13': 36, 'Am9': 45, 'D13': 38, 'Dm9': 38, 'Bbmaj9': 34, 'Eb13': 39}
    intro = [[('Fmaj9', 4)], [('Gm9', 2), ('C13', 2)], [('Fmaj9', 4)], [('Gm9', 2), ('C13', 2)]]
    a = [[('Fmaj9', 4)], [('Gm9', 2), ('C13', 2)], [('Fmaj9', 4)], [('Am9', 2), ('D13', 2)],
         [('Gm9', 4)], [('C13', 4)], [('Am9', 2), ('Dm9', 2)], [('Gm9', 2), ('C13', 2)]]
    a2 = [[('Fmaj9', 4)], [('Gm9', 2), ('C13', 2)], [('Fmaj9', 4)], [('Am9', 2), ('D13', 2)],
          [('Gm9', 4)], [('Bbmaj9', 2), ('C13', 2)], [('Fmaj9', 2), ('Dm9', 2)], [('Gm9', 2), ('C13', 2)]]
    b = [[('Bbmaj9', 4)], [('Eb13', 4)], [('Am9', 4)], [('D13', 4)],
         [('Gm9', 4)], [('C13', 4)], [('Fmaj9', 2), ('Dm9', 2)], [('Gm9', 2), ('C13', 2)]]
    mel_a = bars('''
        A5:0:1.5 G5:1.5:.5 A5:2:1 C6:3:1
        Bb5:0:2 A5:2:1 G5:3:1
        F5:0:1.5 E5:1.5:.5 F5:2:.5 A5:2.5:1.5
        G5:0:1.5 E5:1.5:.5 F#5:2:2
        Bb5:0:1.5 A5:1.5:.5 Bb5:2:1 D6:3:1
        C6:0:2 Bb5:2:1 G5:3:1
        A5:0:1.5 G5:1.5:.5 F5:2:1.5 E5:3.5:.5
        F5:0:1 G5:1:1 E5:2:2''')
    mel_a2 = bars('''
        A5:0:1.5 G5:1.5:.5 A5:2:1 C6:3:1
        D6:0:1.5 C6:1.5:.5 Bb5:2:1 G5:3:1
        A5:0:2.5 C6:2.5:1.5
        E6:0:1.5 D6:1.5:.5 C6:2:1 A5:3:1
        Bb5:0:1 A5:1:.5 G5:1.5:.5 F5:2:1 D5:3:1
        F5:0:1.5 D5:1.5:.5 E5:2:2
        F5:0:3 A5:3:1
        A5:0:1 G5:1:1 E5:2:1 C5:3:1''')
    mel_b = bars('''
        D5:0:1 F5:1:1 A5:2:2
        G5:0:1.5 F5:1.5:.5 Db5:2:2
        C5:0:1 E5:1:1 G5:2:2
        F#5:0:1.5 E5:1.5:.5 C5:2:2
        Bb4:0:1 D5:1:1 F5:2:1 A5:3:1
        G5:0:2 E5:2:1 Bb4:3:1
        A4:0:1.5 C5:1.5:.5 F5:2:2
        D5:0:1 F5:1:1 E5:2:1 G5:3:1''')
    tag = bars('''
        C6:0:2 A5:2:2
        Bb5:0:2 G5:2:2
        A5:0:3 G5:3:.5 F5:3.5:.5
        G5:0:1 A5:1:1 E5:2:2''')
    plan = [(intro, None, VIB, 0, 'gtr bass shaker kick'),
            (a, mel_a, VIB, 0, 'gtr bass shaker kick stick'),
            (a2, mel_a2, VIB, 0, 'gtr bass shaker kick stick eppad'),
            (b, mel_b, FL, 0, 'epcomp bass shaker kick stick strings'),
            (a, mel_a, VIB, 0, 'gtr bass shaker kick stick eppad strings'),
            (a, mel_a, EPM, -12, 'gtr bass shaker kick stick'),
            (a2, mel_a2, VIB, 0, 'gtr bass shaker kick stick eppad strings'),
            (intro, tag, VIB, 0, 'gtr bass shaker kick stick strings')]
    bar = 0
    for chart, mel, mch, shift, parts in plan:
        p = parts.split()
        if 'gtr' in p:
            clave_plucks(sc, GTR, bar, chart, V, 54, 0.035)
        if 'epcomp' in p:
            clave_plucks(sc, EP, bar, chart, V, 50, 0.0)
        if 'eppad' in p:
            pad(sc, EP, bar, chart, V, 38)
        if 'strings' in p:
            pad(sc, STR, bar, chart, V, 44, top=3, up=12)
        if 'bass' in p:
            bass_bossa(sc, BASS, bar, chart, R, 72)
        drums_bossa(sc, bar, len(chart), 'kick' in p, 'stick' in p, 'shaker' in p)
        if mel:
            melody(sc, mch, bar, mel, shift, 80)
        bar += len(chart)
    t = bar * 4  # the last chord rings out
    sc.note(BASS, t, 41, 5, 76)
    sc.chord(GTR, t, [48, 52, 55, 57, 60, 64], 6, 56, 0.07)
    sc.chord(EP, t, V['Fmaj9'], 6, 44)
    sc.chord(STR, t, [65, 69, 72, 76], 6, 48)
    sc.chord(VIB, t + 0.25, [77, 81, 84, 88], 5, 62, 0.25)
    sc.note(9, t, 36, 0.3, 44)
    return sc, 12, mix


def sunny_checkout():
    """A light, happy pop tune in C major: marimba and Rhodes over nylon guitar, bass and a soft jazz kit."""
    sc = Score(bpm=92, seed=23)
    GTR, EP, MAR, BASS, STR, VIB, EPM, DR = 0, 1, 2, 3, 4, 5, 6, 9
    sc.channel(GTR, 24, 100, 80, 48, 15)
    sc.channel(EP, 4, 100, 46, 55, 40)
    sc.channel(MAR, 12, 100, 60, 55, 0)
    sc.channel(BASS, 33, 100, 64, 15, 0)
    sc.channel(STR, 49, 100, 52, 85, 25)
    sc.channel(VIB, 11, 100, 72, 62, 0)
    sc.channel(EPM, 4, 100, 56, 58, 35)
    sc.channel(DR, 32, 100, 64, 35, 0)
    mix = {MAR: 0, EPM: 0, VIB: -10, GTR: -7, EP: -10, BASS: -4, STR: -11, DR: -8}
    V = {'Cmaj9': [52, 55, 59, 62], 'Am9': [55, 59, 60, 64], 'Dm9': [53, 57, 60, 64], 'G13': [53, 57, 59, 64],
         'Em9': [55, 59, 62, 66], 'A13': [55, 59, 61, 66], 'Fmaj9': [52, 55, 57, 60], 'G7sus': [53, 57, 60, 62]}
    R = {'Cmaj9': 36, 'Am9': 33, 'Dm9': 38, 'G13': 43, 'Em9': 40, 'A13': 45, 'Fmaj9': 41, 'G7sus': 43}
    intro = [[('Cmaj9', 4)], [('Am9', 4)], [('Dm9', 4)], [('G13', 4)]]
    a = [[('Cmaj9', 4)], [('Am9', 4)], [('Dm9', 4)], [('G13', 4)],
         [('Em9', 4)], [('A13', 4)], [('Dm9', 4)], [('G13', 4)]]
    a2 = [[('Cmaj9', 4)], [('Am9', 4)], [('Dm9', 4)], [('G13', 4)],
          [('Em9', 4)], [('A13', 4)], [('Dm9', 2), ('G13', 2)], [('Cmaj9', 4)]]
    b = [[('Fmaj9', 4)], [('G13', 4)], [('Em9', 4)], [('Am9', 4)],
         [('Dm9', 4)], [('G13', 4)], [('Cmaj9', 2), ('Am9', 2)], [('Dm9', 2), ('G7sus', 2)]]
    mel_a = bars('''
        E5:0:.5 G5:.5:.5 C6:1:1 B5:2:1 G5:3:1
        A5:0:1.5 G5:1.5:.5 E5:2:2
        F5:0:.5 A5:.5:.5 D6:1:1 C6:2:1 A5:3:1
        B5:0:1.5 A5:1.5:.5 G5:2:2
        G5:0:.5 B5:.5:.5 E6:1:1 D6:2:1 B5:3:1
        C#6:0:1.5 B5:1.5:.5 A5:2:1 G5:3:1
        F5:0:1 A5:1:1 C6:2:1 A5:3:1
        B5:0:1 D6:1:1 G5:2:2''')
    mel_a2 = mel_a[:4] + bars('''
        G5:0:1.5 E5:1.5:.5 B5:2:2
        A5:0:1 C#6:1:1 E6:2:1 C#6:3:1
        D6:0:1.5 C6:1.5:.5 B5:2:1 A5:3:1
        G5:0:1 E5:1:1 C5:2:2''')
    mel_b = bars('''
        A5:0:1 C6:1:1 E6:2:2
        D6:0:1 B5:1:1 G5:2:2
        G5:0:1 B5:1:1 D6:2:2
        C6:0:1 A5:1:1 E5:2:2
        F5:0:1 A5:1:1 C6:2:1.5 D6:3.5:.5
        B5:0:2 G5:2:1 F5:3:1
        E5:0:1.5 G5:1.5:.5 C6:2:2
        A5:0:1 F5:1:1 D6:2:1 C6:3:1''')
    tag = bars('''
        E5:0:1 G5:1:1 C6:2:2
        C6:0:1 A5:1:1 E5:2:2
        F5:0:1 A5:1:1 D6:2:2
        B5:0:1 A5:1:1 G5:2:1 F5:3:1''')
    plan = [(intro, None, MAR, False, 'gtr bass hats stick'),
            (a, mel_a, MAR, False, 'gtr bass hats stick kick'),
            (a2, mel_a2, MAR, False, 'gtr bass hats stick kick eppad'),
            (b, mel_b, EPM, False, 'gtr bass hats stick kick strings'),
            (a, mel_a, MAR, True, 'gtr bass hats stick kick eppad strings'),
            (a2, mel_a2, MAR, True, 'gtr bass hats stick kick eppad strings'),
            (intro, tag, MAR, False, 'gtr bass hats stick kick')]
    bar = 0
    for i, (chart, mel, mch, vib, parts) in enumerate(plan):
        p = parts.split()
        nxt = R[plan[i + 1][0][0][0][0]] if i + 1 < len(plan) else R['Cmaj9']
        if 'gtr' in p:
            guitar_arp(sc, GTR, bar, chart, V, 44)
        if 'eppad' in p:
            pad(sc, EP, bar, chart, V, 36)
        if 'strings' in p:
            pad(sc, STR, bar, chart, V, 42, top=3, up=12)
        if 'bass' in p:
            bass_pop(sc, BASS, bar, chart, R, 72, nxt)
        drums_pop(sc, bar, len(chart), 'kick' in p, 'stick' in p)
        if mel:
            melody(sc, mch, bar, mel, 0, 86 if mch == MAR else 80)
            if vib:
                melody(sc, VIB, bar, mel, -12, 46)
        bar += len(chart)
    t = bar * 4
    sc.note(BASS, t, 36, 5, 76)
    sc.chord(GTR, t, [48, 52, 55, 59, 62, 64], 6, 52, 0.07)
    sc.chord(EP, t, V['Cmaj9'], 6, 42)
    sc.chord(STR, t, [64, 67, 71, 74], 6, 46)
    sc.chord(MAR, t + 0.25, [72, 76, 79, 84, 88], 2, 80, 0.25)
    sc.note(9, t, 36, 0.3, 44)
    return sc, 12, mix


# ---------------------------------------------------------------------------------------------- sound
def render(sc, tail_beats, tmp, only=None):
    mid, wav = os.path.join(tmp, 'song.mid'), os.path.join(tmp, 'song.wav')
    sc.save_midi(mid, tail_beats, only)
    subprocess.run(['fluidsynth', '-n', '-i', '-q', '-r', str(SR), '-g', '0.5',
                    '-o', 'synth.reverb.active=1', '-o', 'synth.reverb.room-size=0.6', '-o', 'synth.reverb.damp=0.4',
                    '-o', 'synth.reverb.width=0.9', '-o', 'synth.reverb.level=0.6', '-o', 'synth.chorus.active=1',
                    '-o', 'audio.file.format=float', '-F', wav, SF2, mid], check=True, stdout=subprocess.DEVNULL)
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', wav, '-f', 'f32le', '-ac', '2', '-ar', str(SR), '-'],
                         check=True, capture_output=True).stdout
    return np.frombuffer(raw, dtype='<f4').reshape(-1, 2).astype(np.float64)


def active_db(x):
    """Loudness of a part while it plays: the power of its 0.4 s windows that are no more than 30 dB down."""
    win = int(0.4 * SR)
    mono = x.mean(axis=1)
    power = np.array([np.mean(mono[i:i + win] ** 2) for i in range(0, len(mono) - win, win)])
    loud = power[power > power.max() * 1e-3]
    return 10 * np.log10(loud.mean())


def render_mixed(sc, tail_beats, mix, tmp):
    """Every part on its own (reverb and chorus are linear, so the sum is the same as one render), each set to
    its loudness in the mix."""
    out = None
    for ch in sorted(mix):
        x = render(sc, tail_beats, tmp, ch)
        x = x * 10 ** ((-20 + mix[ch] - active_db(x)) / 20)
        if out is None:
            out = x
        else:
            n = max(len(out), len(x))
            out = np.pad(out, ((0, n - len(out)), (0, 0))) + np.pad(x, ((0, n - len(x)), (0, 0)))
    return out


def shelf(f0, db, high):
    """A shelving equalizer (RBJ cookbook, slope 1): boost or cut above (high) or below f0."""
    a = 10 ** (db / 40)
    w = 2 * np.pi * f0 / SR
    cw, al = np.cos(w), np.sin(w) / 2 * np.sqrt(2)
    k = 1 if high else -1
    b = [a * ((a + 1) + k * (a - 1) * cw + 2 * np.sqrt(a) * al), -2 * k * a * ((a - 1) + k * (a + 1) * cw),
         a * ((a + 1) + k * (a - 1) * cw - 2 * np.sqrt(a) * al)]
    d = [(a + 1) - k * (a - 1) * cw + 2 * np.sqrt(a) * al, 2 * k * ((a - 1) - k * (a + 1) * cw),
         (a + 1) - k * (a - 1) * cw - 2 * np.sqrt(a) * al]
    return np.array(b) / d[0], np.array(d) / d[0]


def master(x, target_db=-20.0):
    """Trim, take out the rumble a phone cannot play, soften the top a little, set the loudness, fade out."""
    level = np.abs(x).max(axis=1)
    loud = np.nonzero(level > level.max() * 10 ** (-62 / 20))[0]
    x = x[max(0, loud[0] - int(0.02 * SR)):loud[-1] + 1]
    x = sosfilt(butter(2, 45 / (SR / 2), 'high', output='sos'), x, axis=0)
    for f0, db, high in ((140, -3, False), (7500, -2.5, True)):
        b, a = shelf(f0, db, high)
        x = lfilter(b, a, x, axis=0)
    win = int(0.4 * SR)
    mono = x.mean(axis=1)
    power = np.array([np.mean(mono[i:i + win] ** 2) for i in range(0, len(mono) - win, win)])
    gated = power[power > power.max() * 10 ** (-20 / 10)]
    gain = 10 ** (target_db / 20) / np.sqrt(gated.mean())
    x = x * gain
    t = 0.75  # soft limit: nothing reaches full scale
    over = np.abs(x) > t
    x[over] = np.sign(x[over]) * (t + (1 - t) * np.tanh((np.abs(x[over]) - t) / (1 - t)))
    fade = int(1.5 * SR)
    x[-fade:] *= (0.5 + 0.5 * np.cos(np.linspace(0, np.pi, fade)))[:, None]
    x[:64] *= np.linspace(0, 1, 64)[:, None]
    return x, gain


def encode(x, path, codec):
    pcm = np.clip(x, -1, 1).astype('<f4').tobytes()
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'f32le', '-ar', str(SR), '-ac', '2', '-i', '-', *codec, path],
                   input=pcm, check=True)


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    made = []
    with tempfile.TemporaryDirectory() as tmp:
        for name, piece in (('aisle_bossa', aisle_bossa), ('sunny_checkout', sunny_checkout)):
            sc, tail, mix = piece()
            x, gain = master(render_mixed(sc, tail, mix, tmp))
            encode(x, os.path.join(out, name + '.ogg'), ['-c:a', 'libvorbis', '-q:a', '6'])
            made.append(x)
            rms = 20 * np.log10(np.sqrt(np.mean(x ** 2)))
            print(f'{name}: {len(x) / SR:.1f} s, {len(sc.notes)} notes, rms {rms:.1f} dBFS, '
                  f'peak {20 * np.log10(np.abs(x).max()):.1f} dBFS, gain {gain:.2f}')
    if len(sys.argv) > 2:
        gap = np.zeros((2 * SR, 2))
        encode(np.concatenate([made[0], gap, made[1]]), sys.argv[2], ['-c:a', 'libmp3lame', '-q:a', '2'])
        print('preview', sys.argv[2])


if __name__ == '__main__':
    main()
