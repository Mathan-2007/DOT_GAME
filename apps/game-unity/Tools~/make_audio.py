#!/usr/bin/env python3
"""Synthesise the game's placeholder sound effects and music loop (original, no samples).

Writes 22.05 kHz mono 16-bit WAVs to Assets/Resources/Audio/. Unity converts them to
Ogg Vorbis on import (see Assets/Editor/AudioImportRules.cs). Deterministic: same output
every run. Replace any file with a real recording of the same name at any time.

    python3 Tools~/make_audio.py
"""
import math
import os
import random
import struct
import wave

SR = 22050
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "Audio")
rng = random.Random(20261227)


def silence(sec):
    return [0.0] * int(sec * SR)


def env_adsr(n, a=0.005, d=0.05, s=0.6, r=0.1):
    out = []
    A, D, R = int(a * SR), int(d * SR), int(r * SR)
    for i in range(n):
        if i < A:
            v = i / max(1, A)
        elif i < A + D:
            v = 1 - (1 - s) * (i - A) / max(1, D)
        elif i < n - R:
            v = s
        else:
            v = s * max(0.0, (n - i) / max(1, R))
        out.append(v)
    return out


def tone(freq, sec, wave_kind="sine", decay=None, bend=0.0, harmonics=()):
    n = int(sec * SR)
    out, ph = [], 0.0
    for i in range(n):
        t = i / SR
        f = freq * (1 + bend * t / sec)
        ph += 2 * math.pi * f / SR
        if wave_kind == "sine":
            v = math.sin(ph)
        elif wave_kind == "square":
            v = 1.0 if math.sin(ph) >= 0 else -1.0
            v *= 0.5
        elif wave_kind == "tri":
            v = 2 / math.pi * math.asin(math.sin(ph))
        else:
            v = math.sin(ph)
        for k, amp in harmonics:
            v += amp * math.sin(ph * k)
        if decay:
            v *= math.exp(-t / decay)
        out.append(v)
    return out


def noise(sec, cutoff_from=4000, cutoff_to=4000):
    n = int(sec * SR)
    out, y = [], 0.0
    for i in range(n):
        c = cutoff_from + (cutoff_to - cutoff_from) * i / max(1, n)
        a = 1 - math.exp(-2 * math.pi * c / SR)
        y += a * (rng.uniform(-1, 1) - y)
        out.append(y)
    return out


def mul(a, b):
    return [x * y for x, y in zip(a, b)]


def mix(*tracks):
    n = max(len(t) for t in tracks)
    out = [0.0] * n
    for t in tracks:
        for i, v in enumerate(t):
            out[i] += v
    return out


def place(dst, src, at_sec, gain=1.0):
    o = int(at_sec * SR)
    if len(dst) < o + len(src):
        dst.extend([0.0] * (o + len(src) - len(dst)))
    for i, v in enumerate(src):
        dst[o + i] += v * gain
    return dst


def normalise(x, peak=0.89):
    m = max(1e-9, max(abs(v) for v in x))
    return [v * peak / m for v in x]


def fade_edges(x, ms=4):
    n = int(ms / 1000 * SR)
    for i in range(min(n, len(x))):
        x[i] *= i / n
        x[-1 - i] *= i / n
    return x


def write(name, x, loop=False):
    os.makedirs(OUT, exist_ok=True)
    x = normalise(x)
    if not loop:
        x = fade_edges(x)
    path = os.path.join(OUT, name + ".wav")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, v)) * 32767)) for v in x))
    print(f"{name:12s} {len(x) / SR:5.2f}s")


def note(n):  # MIDI note -> Hz
    return 440.0 * 2 ** ((n - 69) / 12)


def bell(freq, sec, decay=0.35):
    return tone(freq, sec, harmonics=((2.0, 0.35), (3.01, 0.12)), decay=decay)


# ---------------------------------------------------------------- effects
write("tap", tone(1800, 0.035, decay=0.008))
write("lane_whoosh", mul(noise(0.18, 600, 3500), env_adsr(int(0.18 * SR), 0.03, 0.05, 0.7, 0.1)))
write("jump", mul(tone(320, 0.17, "square", bend=1.3), env_adsr(int(0.17 * SR), 0.004, 0.06, 0.5, 0.08)))
write("roll", mix(
    mul(noise(0.26, 1800, 300), env_adsr(int(0.26 * SR), 0.01, 0.08, 0.6, 0.12)),
    [v * 0.6 for v in tone(110, 0.26, decay=0.12, bend=-0.4)]))
write("coin", place(bell(note(88), 0.10, 0.05), bell(note(93), 0.16, 0.08), 0.055, 0.9))

chime = []
for k, n_ in enumerate([84, 88, 91, 96]):  # C6 E6 G6 C7
    place(chime, bell(note(n_), 0.45, 0.22), k * 0.085, 0.8 + 0.05 * k)
write("shawarma", chime)

crash = mix(
    mul(noise(0.55, 5000, 200), env_adsr(int(0.55 * SR), 0.002, 0.1, 0.5, 0.35)),
    [v * 1.4 for v in tone(90, 0.5, decay=0.15, bend=-0.6)])
write("crash", crash)

start = []
for k, n_ in enumerate([72, 76, 79]):
    place(start, mul(tone(note(n_), 0.14, "square"), env_adsr(int(0.14 * SR), 0.003, 0.04, 0.5, 0.06)), k * 0.09, 0.7)
place(start, mul(noise(0.3, 800, 5000), env_adsr(int(0.3 * SR), 0.12, 0.05, 0.6, 0.1)), 0.18, 0.5)
write("run_start", start)

fan = []
for k, n_ in enumerate([72, 76, 79, 84]):
    place(fan, bell(note(n_), 0.9, 0.5), k * 0.11, 0.8)
for n_ in [72, 76, 79, 84]:
    place(fan, mul(tone(note(n_), 0.8, "tri"), env_adsr(int(0.8 * SR), 0.05, 0.1, 0.6, 0.4)), 0.45, 0.35)
write("voucher_win", fan)

heart = []
place(heart, mul(tone(600, 0.18, "square", bend=-0.3), env_adsr(int(0.18 * SR), 0.003, 0.05, 0.5, 0.08)), 0.0, 0.6)
place(heart, mul(tone(420, 0.3, "square", bend=-0.4), env_adsr(int(0.3 * SR), 0.003, 0.08, 0.5, 0.15)), 0.16, 0.6)
place(heart, mul(noise(0.08, 6000, 2000), env_adsr(int(0.08 * SR), 0.001, 0.02, 0.4, 0.04)), 0.16, 0.5)  # crack
write("heart_lost", heart)

# ---------------------------------------------------------------- music loop
# 112 BPM, 4 bars of 4/4, seamless loop. Kick + tabla-like tone drum + shaker + bass + lead.
bpm = 112
beat = 60 / bpm
bars = 4
loop_len = int(bars * 4 * beat * SR)
music = [0.0] * loop_len

def kick():
    return [v * 1.1 for v in tone(110, 0.28, decay=0.07, bend=-0.65)]

def tabla(freq):
    return mul(tone(freq, 0.22, decay=0.06, bend=-0.25, harmonics=((1.5, 0.3),)), env_adsr(int(0.22 * SR), 0.001, 0.03, 0.7, 0.1))

def shaker():
    return mul(noise(0.05, 8000, 8000), env_adsr(int(0.05 * SR), 0.002, 0.01, 0.4, 0.03))

bass_line = [45, 45, 52, 50, 45, 45, 55, 52]  # A minor pentatonic-ish, one note per half bar
lead = [69, 72, 74, 76, 74, 72, 69, 67, 69, 72, 76, 79, 76, 74, 72, 74]  # one per beat

for b in range(bars * 4):
    t = b * beat
    place(music, kick(), t, 0.9 if b % 2 == 0 else 0.6)
    place(music, tabla(330 if b % 4 in (1, 3) else 240), t + beat * 0.5, 0.45)
    if b % 4 == 3:
        place(music, tabla(410), t + beat * 0.75, 0.35)
    for s in range(4):
        place(music, shaker(), t + s * beat / 4, 0.18 if s % 2 else 0.1)
    place(music, mul(tone(note(lead[b]), beat * 0.9, "tri"), env_adsr(int(beat * 0.9 * SR), 0.01, 0.1, 0.5, 0.2)), t, 0.25)
for h in range(bars * 2):
    n_ = bass_line[h % len(bass_line)]
    place(music, mul(tone(note(n_), beat * 1.9, "square"), env_adsr(int(beat * 1.9 * SR), 0.005, 0.15, 0.6, 0.2)), h * beat * 2, 0.22)

# wrap the tail that spilled past the loop end back to the start, so the loop is seamless
tail = music[loop_len:]
music = music[:loop_len]
for i, v in enumerate(tail):
    music[i % loop_len] += v
write("music_loop", music, loop=True)
