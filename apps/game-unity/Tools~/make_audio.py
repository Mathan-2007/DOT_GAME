#!/usr/bin/env python3
"""Synthesise the game's sound effects and music loop (original, no samples, no copyrighted material).

Writes 44.1 kHz mono 16-bit WAVs to Assets/Resources/Audio/. Unity converts them to
Ogg Vorbis on import (see Assets/Editor/AudioImportRules.cs). Deterministic: same output
every run. Replace any file with a real recording of the same name at any time.

Techniques: FM bells, plucked strings (Karplus-Strong), filtered noise with a state-variable
filter, a convolution room reverb and a soft limiter, so the sounds feel full, not beepy.

    pip install numpy
    python3 Tools~/make_audio.py
"""
import os
import struct
import wave

import numpy as np

SR = 44100
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "Audio")
rng = np.random.default_rng(20261227)


# ------------------------------------------------------------------ building blocks
def T(sec):
    return np.arange(int(sec * SR)) / SR


def note(n):  # MIDI -> Hz
    return 440.0 * 2 ** ((n - 69) / 12)


def adsr(n, a=0.005, d=0.05, s=0.7, r=0.1):
    A, D, R = int(a * SR), int(d * SR), int(r * SR)
    S = max(0, n - A - D - R)
    e = np.concatenate([np.linspace(0, 1, A, endpoint=False), np.linspace(1, s, D, endpoint=False),
                        np.full(S, s), np.linspace(s, 0, R)])
    return np.pad(e, (0, max(0, n - len(e))))[:n]


def expdec(sec, tau, attack=0.002):
    t = T(sec)
    return np.minimum(1, t / max(attack, 1e-6)) * np.exp(-t / tau)


def sweep_phase(f0, f1, sec, curve=1.0):
    t = T(sec)
    f = f0 + (f1 - f0) * (t / sec) ** curve
    return 2 * np.pi * np.cumsum(f) / SR


def fm_bell(freq, sec, tau=0.4, ratio=3.5, index=2.2, bright=1.0):
    t = T(sec)
    mod_env = np.exp(-t / (tau * 0.35))
    mod = index * bright * mod_env * np.sin(2 * np.pi * freq * ratio * t)
    car = np.sin(2 * np.pi * freq * t + mod) + 0.25 * np.sin(2 * np.pi * freq * 2.0 * t)
    return car * expdec(sec, tau, 0.001)


def pluck(freq, sec, damp=0.996, bright=0.6):
    """Karplus-Strong plucked string."""
    n, p = int(sec * SR), max(2, int(SR / freq))
    buf = rng.uniform(-1, 1, p)
    buf = bright * buf + (1 - bright) * np.convolve(buf, [0.5, 0.5], "same")
    out = np.empty(n)
    for i in range(n):
        out[i] = buf[i % p]
        buf[i % p] = damp * 0.5 * (buf[i % p] + buf[(i + 1) % p])
    return out * adsr(n, 0.001, 0.02, 1.0, 0.03)


def svf(x, cutoff, q=0.7, mode="lp"):
    """State-variable filter; cutoff may be a number or an array (sweeps)."""
    cut = np.broadcast_to(np.asarray(cutoff, float), x.shape)
    f = 2 * np.sin(np.pi * np.clip(cut, 20, SR / 6) / SR)
    damp = 1 / q
    lp = bp = 0.0
    out = np.empty_like(x)
    for i in range(len(x)):
        hp = x[i] - lp - damp * bp
        bp += f[i] * hp
        lp += f[i] * bp
        out[i] = lp if mode == "lp" else bp if mode == "bp" else hp
    return out


def fft_band(x, lo=0.0, hi=SR / 2):
    """Static band filter in the frequency domain (smooth edges). Fast for long music buffers."""
    X = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    g = np.ones_like(f)
    if lo > 0:
        g *= 1 / (1 + (lo / np.maximum(f, 1)) ** 4)
    if hi < SR / 2:
        g *= 1 / (1 + (f / hi) ** 4)
    return np.fft.irfft(X * g, len(x))


def noise(sec):
    return rng.uniform(-1, 1, int(sec * SR))


def place(dst, src, at, gain=1.0):
    o = int(at * SR)
    if len(dst) < o + len(src):
        dst = np.pad(dst, (0, o + len(src) - len(dst)))
    dst[o:o + len(src)] += src * gain
    return dst


_ir_cache = {}


def reverb(x, size=1.2, wet=0.25, tone=6000):
    """Convolution with a synthetic room: early reflections + filtered decaying noise tail."""
    key = (size, tone)
    if key not in _ir_cache:
        n = int(size * SR)
        ir = rng.normal(0, 1, n) * np.exp(-np.arange(n) / (SR * size / 6.9))
        ir = fft_band(ir, 150, tone)
        for d, g in ((0.011, 0.5), (0.019, 0.35), (0.027, 0.3), (0.041, 0.2)):
            ir[int(d * SR)] += g * 8
        ir[:int(0.006 * SR)] = 0
        _ir_cache[key] = ir / np.sqrt(np.sum(ir ** 2))
    ir = _ir_cache[key]
    m = len(x) + len(ir) - 1
    nfft = 1 << (m - 1).bit_length()
    y = np.fft.irfft(np.fft.rfft(x, nfft) * np.fft.rfft(ir, nfft), nfft)[:m]
    out = np.pad(x, (0, m - len(x))) + wet * y * (np.max(np.abs(x)) / max(1e-9, np.max(np.abs(y))))
    # trim the silent end
    keep = np.nonzero(np.abs(out) > 2e-3 * np.max(np.abs(out)))[0]
    return out[:keep[-1] + 1] if len(keep) else out


def limit(x, drive=1.4):
    return np.tanh(x * drive) / np.tanh(drive)


def write(name, x, loop=False, peak=0.85):
    os.makedirs(OUT, exist_ok=True)
    x = np.asarray(x, float)
    x = x - np.mean(x) if not loop else x
    x = x * peak / max(1e-9, np.max(np.abs(x)))
    if not loop:  # 3 ms fades so nothing clicks
        k = int(0.003 * SR)
        ramp = np.linspace(0, 1, k)
        x[:k] *= ramp
        x[-k:] *= ramp[::-1]
    path = os.path.join(OUT, name + ".wav")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())
    print(f"{name:12s} {len(x) / SR:5.2f}s")


def sparkle(sec, count, lo=4000, hi=9000, tau=0.05):
    out = np.zeros(int(sec * SR))
    for k in range(count):
        f = rng.uniform(lo, hi)
        g = fm_bell(f, 0.12, tau, ratio=1.41, index=0.6) * rng.uniform(0.3, 1)
        out = place(out, g, rng.uniform(0, sec * 0.8))
    return out[:int(sec * SR)]


# ------------------------------------------------------------------ effects
# UI tap: soft rounded "tock" - short pitch-dropping sine plus a tiny click.
t = T(0.06)
tap = np.sin(sweep_phase(1400, 700, 0.06, 0.5)) * expdec(0.06, 0.012, 0.0005)
tap += 0.15 * svf(noise(0.06), 5000, 0.8, "bp") * expdec(0.06, 0.003, 0.0002)
write("tap", tap, peak=0.7)

# Lane change: airy whoosh, band-passed noise sweeping up then down.
sec = 0.24
e = np.sin(np.pi * np.linspace(0, 1, int(sec * SR))) ** 1.5
cut = 700 + 2600 * np.sin(np.pi * np.linspace(0, 1, int(sec * SR)))
whoosh = svf(noise(sec), cut, 1.6, "bp") * e
write("lane_whoosh", reverb(whoosh, 0.5, 0.12), peak=0.6)

# Jump: springy upward sweep with a little air under it.
sec = 0.26
jump = np.sin(sweep_phase(260, 780, sec, 0.6)) * adsr(int(sec * SR), 0.004, 0.08, 0.45, 0.12)
jump += 0.35 * np.sin(2 * sweep_phase(260, 780, sec, 0.6)) * expdec(sec, 0.05)
jump += 0.4 * svf(noise(sec), np.linspace(1500, 5000, int(sec * SR)), 1.2, "bp") * expdec(sec, 0.07, 0.01)
write("jump", reverb(jump, 0.4, 0.1), peak=0.7)

# Roll / slide: low cloth swoosh sweeping down plus a soft body thump.
sec = 0.34
roll = svf(noise(sec), np.linspace(2400, 300, int(sec * SR)), 1.0, "bp") * adsr(int(sec * SR), 0.02, 0.1, 0.6, 0.15)
roll += 0.8 * np.sin(sweep_phase(120, 55, sec)) * expdec(sec, 0.06)
write("roll", reverb(roll, 0.4, 0.1), peak=0.7)

# Coin: bright two-note bell "ting-ting" with shimmer.
coin = fm_bell(note(88), 0.25, 0.08, ratio=3.0, index=1.4)
coin = place(coin, fm_bell(note(95), 0.45, 0.16, ratio=3.0, index=1.6), 0.06, 1.0)
coin = place(coin, sparkle(0.3, 3, 6000, 10000), 0.05, 0.25)
write("coin", reverb(coin, 0.7, 0.18), peak=0.75)

# Golden shawarma: the reward sound - rising major arpeggio of bells, a warm chord bloom and sparkles.
chime = np.zeros(int(1.4 * SR))
for k, n_ in enumerate([79, 84, 88, 91, 96]):  # G5 C6 E6 G6 C7
    chime = place(chime, fm_bell(note(n_), 0.9, 0.35, ratio=3.5, index=1.8 + 0.2 * k), k * 0.065, 0.75 + 0.06 * k)
pad = np.zeros(int(1.2 * SR))
for n_ in (60, 64, 67, 72):
    tt = T(1.2)
    saw = sum(np.sin(2 * np.pi * note(n_) * h * tt) / h for h in range(1, 7))
    pad += saw * adsr(len(tt), 0.08, 0.2, 0.6, 0.6)
chime = place(chime, fft_band(pad, 120, 2500), 0.2, 0.12)
chime = place(chime, sparkle(1.0, 14, 5000, 11000, 0.06), 0.15, 0.35)
write("shawarma", reverb(chime, 1.4, 0.3), peak=0.85)

# Crash: heavy body thud, a metallic clank (inharmonic partials) and a debris noise burst.
sec = 0.9
crash = 1.6 * np.sin(sweep_phase(110, 38, sec, 0.5)) * expdec(sec, 0.12, 0.001)
tt = T(sec)
clank = sum(a * np.sin(2 * np.pi * f * tt) * np.exp(-tt / d)
            for f, a, d in ((523, 0.5, 0.18), (1187, 0.35, 0.12), (1931, 0.25, 0.09), (2893, 0.2, 0.06)))
crash += 0.55 * clank
crash += 0.9 * svf(noise(sec), np.linspace(6000, 400, int(sec * SR)), 0.8, "lp") * expdec(sec, 0.1, 0.001)
write("crash", limit(reverb(crash, 1.0, 0.25), 1.8), peak=0.9)

# Run start: rising swoosh into a bright three-note "go!".
start = svf(noise(0.5), np.linspace(400, 6000, int(0.5 * SR)) ** 1.0, 1.3, "bp") * adsr(int(0.5 * SR), 0.35, 0.05, 0.5, 0.1)
start = start * 0.6
for k, n_ in enumerate([72, 76, 79]):
    start = place(start, pluck(note(n_), 0.35, 0.995, 0.8) + 0.4 * fm_bell(note(n_ + 12), 0.35, 0.12), 0.3 + k * 0.08, 0.7)
write("run_start", reverb(start, 0.9, 0.2), peak=0.8)

# Voucher win: a short fanfare - brassy chord swell, a bell melody on top and a sparkle shower.
sec = 2.0
fan = np.zeros(int(sec * SR))
for at, chord in ((0.0, (60, 64, 67)), (0.28, (62, 65, 69)), (0.56, (64, 67, 72, 76))):
    ln = 0.3 if at < 0.5 else 1.3
    tt = T(ln)
    for n_ in chord:
        vib = 1 + 0.004 * np.sin(2 * np.pi * 5.5 * tt) * np.minimum(1, tt / 0.3)
        ph = 2 * np.pi * np.cumsum(note(n_) * vib) / SR
        brass = sum(np.sin(ph * h) / h ** 1.2 for h in range(1, 9))
        brass = svf(brass, 600 + 2600 * adsr(len(tt), 0.06, 0.2, 0.5, 0.3), 0.9, "lp")
        fan = place(fan, brass * adsr(len(tt), 0.03, 0.1, 0.75, 0.25 if ln < 1 else 0.7), at, 0.35)
for k, n_ in enumerate([84, 88, 91, 96]):
    fan = place(fan, fm_bell(note(n_), 1.0, 0.4), 0.56 + k * 0.09, 0.45)
fan = place(fan, sparkle(1.2, 22, 5000, 11000, 0.07), 0.55, 0.3)
write("voucher_win", reverb(fan, 1.6, 0.3), peak=0.85)

# Life lost: two soft falling notes and a glassy crack.
heart = np.zeros(int(0.8 * SR))
for k, (f0, f1) in enumerate(((660, 600), (494, 420))):
    sec = 0.32
    tone = np.sin(sweep_phase(f0, f1, sec)) + 0.3 * np.sin(2 * sweep_phase(f0, f1, sec))
    heart = place(heart, tone * adsr(int(sec * SR), 0.005, 0.08, 0.5, 0.18), k * 0.2, 0.6)
tt = T(0.25)
crack = sum(np.sin(2 * np.pi * f * tt) * np.exp(-tt / 0.04) for f in (2310, 3170, 4420, 5630))
crack += 2 * svf(noise(0.25), 7000, 0.8, "hp") * np.exp(-tt / 0.015)
heart = place(heart, crack, 0.2, 0.25)
write("heart_lost", reverb(heart, 0.9, 0.2), peak=0.75)

# ------------------------------------------------------------------ music loop
# 116 BPM, 8 bars of 4/4 in A minor (Am - F - C - G), seamless loop.
# Kick + snare + hats + tabla-like tone drum, ducked sub bass, warm pad, plucked lead.
bpm = 116
beat = 60 / bpm
bars = 8
L = int(bars * 4 * beat * SR)
drums = np.zeros(L)
bass = np.zeros(L)
pad = np.zeros(L)
lead = np.zeros(L)


def kick():
    sec = 0.35
    k = np.sin(sweep_phase(150, 45, sec, 0.35)) * expdec(sec, 0.11, 0.001)
    return k + 0.3 * svf(noise(sec), 3000, 0.8, "bp") * expdec(sec, 0.004, 0.0003)


def snare():
    sec = 0.25
    body = np.sin(sweep_phase(240, 180, sec)) * expdec(sec, 0.05)
    return 0.6 * body + 0.8 * svf(noise(sec), 4500, 0.7, "bp") * expdec(sec, 0.07, 0.001)


def hat(open_=False):
    sec = 0.2 if open_ else 0.06
    return svf(noise(sec), 8500, 0.9, "hp") * expdec(sec, 0.06 if open_ else 0.012, 0.0005)


def tabla(freq):
    sec = 0.3
    ph = sweep_phase(freq * 1.15, freq, sec, 0.3)
    return (np.sin(ph) + 0.35 * np.sin(1.5 * ph) + 0.15 * np.sin(2.76 * ph)) * expdec(sec, 0.07, 0.001)


K, S, H, HO, TL, TH = kick(), snare(), hat(), hat(True), tabla(180), tabla(290)
for b in range(bars * 4):
    t0 = b * beat
    bar, inbar = divmod(b, 4)
    drums = place(drums, K, t0, 1.0)
    if inbar == 1 or inbar == 3:
        drums = place(drums, S, t0, 0.55)
    if inbar == 2 and bar % 2 == 1:
        drums = place(drums, K, t0 + beat * 0.75, 0.6)
    for s in range(2):
        drums = place(drums, HO if (s == 1 and inbar == 3) else H, t0 + s * beat / 2, 0.22 if s else 0.14)
    drums = place(drums, TL if inbar % 2 == 0 else TH, t0 + beat * 0.5, 0.28)
    if bar % 4 == 3 and inbar == 3:  # small tabla fill every 4 bars
        for k, f in enumerate((290, 250, 210, 180)):
            drums = place(drums, tabla(f), t0 + k * beat / 4, 0.3)

chords = [(57, 60, 64), (53, 57, 60), (48, 52, 55), (55, 59, 62)]  # Am F C G
roots = [45, 41, 36, 43]
for bar in range(bars):
    c, r = chords[bar % 4], roots[bar % 4]
    t0 = bar * 4 * beat
    # bass: root on 1 and the "and" of 2, octave on 4
    for at, n_, ln in ((0, r, 1.4), (1.5, r, 0.9), (3, r + 12, 0.45), (3.5, r + 7, 0.45)):
        tt = T(ln * beat)
        ph = 2 * np.pi * note(n_) * tt
        tone = np.sin(ph) + 0.4 * np.sin(2 * ph) + 0.15 * np.sin(3 * ph)
        bass = place(bass, tone * adsr(len(tt), 0.004, 0.08, 0.7, 0.06), t0 + at * beat, 0.5)
    # pad: detuned saws, low-passed
    tt = T(4 * beat)
    for n_ in c:
        for det in (-0.08, 0.08):
            f = note(n_ + 12) * 2 ** (det / 12)
            saw = sum(np.sin(2 * np.pi * f * h * tt) / h for h in range(1, 8))
            pad = place(pad, saw * adsr(len(tt), 0.25, 0.3, 0.8, 0.4), t0, 0.06)

melody = [  # (beat offset, midi, beats) - 2-bar phrases over the progression
    (0, 76, 0.5), (0.5, 79, 0.5), (1, 81, 1), (2.5, 79, 0.5), (3, 76, 1),
    (4, 77, 0.5), (4.5, 76, 0.5), (5, 72, 1), (6, 74, 0.5), (6.5, 76, 1.5),
    (8, 79, 0.5), (8.5, 76, 0.5), (9, 72, 1), (10.5, 74, 0.5), (11, 76, 1),
    (12, 74, 0.5), (12.5, 71, 0.5), (13, 74, 1), (14, 79, 0.75), (14.75, 76, 1.25),
]
for rep in range(bars // 4):
    for at, n_, ln in melody:
        p = pluck(note(n_), ln * beat + 0.25, 0.997, 0.55) + 0.25 * fm_bell(note(n_), ln * beat + 0.25, 0.2, 2.0, 0.8)
        lead = place(lead, p, rep * 16 * beat + at * beat, 0.32)

# side-chain: bass and pad duck on every kick, for the pumping runner feel
duck = np.ones(L)
d = 1 - 0.55 * np.exp(-T(beat) / 0.09)
for b in range(bars * 4):
    o = int(b * beat * SR)
    duck[o:o + len(d)] = d[:max(0, min(len(d), L - o))]


def wrap(x):  # fold anything that spilled past the loop end back to the start (seamless loop)
    out = x[:L].copy()
    tail = x[L:]
    out[:len(tail)] += tail
    return out


drums, bass, pad, lead = wrap(drums), wrap(bass), wrap(pad), wrap(lead)
bass = fft_band(bass, 30, 900)
pad = fft_band(pad, 150, 2200)
lead_wet = wrap(reverb(lead, 1.3, 0.35))
music = drums + bass * duck + pad * duck + lead_wet
music = wrap(np.concatenate([music, np.zeros(0)]))
write("music_loop", limit(music, 1.3), loop=True, peak=0.8)

# ------------------------------------------------------------------ power-ups (after the music, so the
# random stream of every sound above stays the same and their files do not change)

# Power-up pickup: a quick rising "power on" sweep into a bright bell chord.
sec = 0.7
pw = 0.6 * np.sin(sweep_phase(300, 1500, 0.28, 0.7)) * adsr(int(0.28 * SR), 0.005, 0.05, 0.8, 0.08)
pw = np.pad(pw, (0, int(sec * SR) - len(pw)))
for k, n_ in enumerate([84, 88, 91]):
    pw = place(pw, fm_bell(note(n_), 0.5, 0.2, ratio=2.0, index=1.2), 0.18 + k * 0.04, 0.5)
pw = place(pw, sparkle(0.5, 8, 6000, 11000, 0.04), 0.2, 0.3)
write("powerup", reverb(pw, 1.0, 0.22), peak=0.8)

# Jetpack ignition: a thump and a rushing roar that settles.
sec = 0.9
jet = 0.9 * np.sin(sweep_phase(90, 45, 0.25)) * expdec(0.25, 0.06)
jet = np.pad(jet, (0, int(sec * SR) - len(jet)))
roar = svf(noise(sec), np.linspace(900, 2600, int(sec * SR)), 0.9, "bp") + 0.6 * svf(noise(sec), 300, 0.8, "lp")
jet += roar * adsr(int(sec * SR), 0.03, 0.2, 0.6, 0.4)
write("jetpack", limit(reverb(jet, 0.8, 0.15), 1.4), peak=0.8)

# Jetpack loop: steady thrust rumble with a slow flutter (seamless 2 s loop).
sec = 2.0
tt = T(sec)
thrust = svf(noise(sec), 700, 0.7, "lp") + 0.5 * svf(noise(sec), 1800, 1.2, "bp")
thrust *= 0.8 + 0.2 * np.sin(2 * np.pi * 3.0 * tt)  # 3 Hz flutter: whole cycles in 2 s
write("jetpack_loop", thrust, loop=True, peak=0.5)

# Spring shoes jump: a cartoon "boing" (pitch wobble) with a metal spring twang.
sec = 0.5
f = 220 + 380 * (1 - np.exp(-T(sec) / 0.06)) + 60 * np.sin(2 * np.pi * 14 * T(sec)) * np.exp(-T(sec) / 0.2)
boing = np.sin(2 * np.pi * np.cumsum(f) / SR) * expdec(sec, 0.18, 0.003)
boing += 0.3 * sum(np.sin(2 * np.pi * fr * T(sec)) * np.exp(-T(sec) / 0.12) for fr in (1320, 2210, 3050))
write("spring", reverb(boing, 0.5, 0.12), peak=0.75)

# Magnet on: an electric hum that swells with a zap on top.
sec = 0.6
tt = T(sec)
hum = sum(np.sin(2 * np.pi * 110 * h * tt) / h for h in range(1, 8)) * adsr(int(sec * SR), 0.05, 0.15, 0.6, 0.3)
zap = svf(noise(sec), np.linspace(8000, 1200, int(sec * SR)), 2.5, "bp") * expdec(sec, 0.08, 0.002)
write("magnet", reverb(0.5 * hum + 0.7 * zap, 0.6, 0.15), peak=0.75)

# Shield on: a soft glassy "bubble" rising chord.
sec = 0.8
sh = np.zeros(int(sec * SR))
for k, n_ in enumerate([76, 83, 88]):
    sh = place(sh, fm_bell(note(n_), 0.6, 0.3, ratio=1.5, index=0.9), k * 0.05, 0.55)
sh = place(sh, np.sin(sweep_phase(400, 900, 0.3)) * expdec(0.3, 0.1) * 0.4, 0.0, 1.0)
write("shield_on", reverb(sh, 1.2, 0.3), peak=0.75)

# Shield saves you: a bright glass shatter and a whoosh.
sec = 0.8
tt = T(sec)
shatter = sum(np.sin(2 * np.pi * fr * tt) * np.exp(-tt / d) for fr, d in ((2637, 0.2), (3520, 0.15), (4699, 0.1), (5920, 0.08), (7040, 0.06)))
shatter += 1.5 * svf(noise(sec), 6000, 0.8, "hp") * expdec(sec, 0.05, 0.001)
shatter += 0.6 * svf(noise(sec), np.linspace(3000, 500, int(sec * SR)), 1.0, "bp") * adsr(int(sec * SR), 0.01, 0.1, 0.4, 0.4)
write("shield_break", limit(reverb(shatter, 1.0, 0.25), 1.5), peak=0.85)

# Power-up running out: two soft falling notes.
pe = np.zeros(int(0.6 * SR))
for k, n_ in enumerate([79, 72]):
    pe = place(pe, fm_bell(note(n_), 0.4, 0.15, ratio=2.0, index=0.8), k * 0.14, 0.6)
write("power_end", reverb(pe, 0.8, 0.2), peak=0.6)

# Landing on a roof: a short metallic thud.
sec = 0.3
land = np.sin(sweep_phase(160, 60, sec)) * expdec(sec, 0.05) + 0.3 * sum(np.sin(2 * np.pi * fr * T(sec)) * np.exp(-T(sec) / 0.05) for fr in (420, 910, 1530))
write("land", reverb(land, 0.5, 0.1), peak=0.7)

# Oncoming tram: a two-tone street-tram horn with a bell ding, so you hear it coming.
sec = 0.9
tt = T(sec)
env = adsr(int(sec * SR), 0.02, 0.08, 0.8, 0.25)
horn = sum(svf(np.sign(np.sin(2 * np.pi * f * tt)) * 0.5, 1800, 0.9, "lp") for f in (349.2, 440.0)) * env
horn = place(horn, fm_bell(note(93), 0.5, 0.25, ratio=3.0, index=1.6), 0.0, 0.5)
write("horn", reverb(horn, 1.4, 0.3), peak=0.7)

# Bumping the side of a vehicle: a dull thump and a shoe scuff.
sec = 0.35
tt = T(sec)
thump = np.sin(sweep_phase(120, 55, sec)) * expdec(sec, 0.06)
scuff = svf(noise(sec), np.linspace(2500, 700, int(sec * SR)), 1.2, "bp") * expdec(sec, 0.09, 0.004)
write("stumble", reverb(thump + 0.6 * scuff, 0.4, 0.1), peak=0.75)

# Pulling up onto a roof: a short rising whoosh with a light tap.
sec = 0.3
whoosh = svf(noise(sec), np.linspace(700, 3200, int(sec * SR)), 1.5, "bp") * adsr(int(sec * SR), 0.03, 0.08, 0.5, 0.12)
tap = np.sin(sweep_phase(300, 140, 0.12)) * expdec(0.12, 0.03)
write("climb", reverb(place(whoosh, tap, 0.16, 0.8), 0.5, 0.12), peak=0.6)
