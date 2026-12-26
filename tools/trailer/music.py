"""Trailer music by sums: 120 beats a minute, D minor. Quiet start, a stop at 9.5 s, the drop at 10 s, a break, and a big end. music.py OUT.wav"""
import sys, numpy as np
from scipy.signal import fftconvolve, butter, sosfilt
from scipy.io import wavfile
R = 48000; BEAT = .5; BAR = 2.0; LEN = 90.0; rng = np.random.default_rng(7); N = int(LEN * R); mix = np.zeros((N, 2)); wet = np.zeros((N, 2))
t_of = lambda n: np.arange(int(n)) / R
hz = lambda m: 440 * 2 ** ((m - 69) / 12)
def lp(x, f, o=2): return sosfilt(butter(o, min(f, R * .45), fs=R, output="sos"), x, axis=0)
def hp(x, f, o=2): return sosfilt(butter(o, f, "highpass", fs=R, output="sos"), x, axis=0)
def put(x, at, gain=1.0, pan=0.0, send=.2):
    i = int(at * R); 
    if i >= N or i < 0: return
    if x.ndim == 1: x = np.stack([x * np.sqrt(.5 * (1 - pan)), x * np.sqrt(.5 * (1 + pan))], 1) * 1.2
    x = x[: N - i]; mix[i:i + len(x)] += x * gain; wet[i:i + len(x)] += x * gain * send
def saw(f, n, det=.006, voices=5):
    out = np.zeros((int(n), 2)); t = t_of(n)
    for v in range(voices):
        k = (v / (voices - 1) - .5) * 2 if voices > 1 else 0; ph = (t * f * (1 + det * k) + rng.random()) % 1; s = 2 * ph - 1; p = .5 + .5 * k * .8; out[:, 0] += s * np.sqrt(1 - p); out[:, 1] += s * np.sqrt(p)
    return out / voices
def env(n, a, d, s=0.0, r=.05, hold=None):
    t = t_of(n); e = np.where(t < a, t / max(a, 1e-4), s + (1 - s) * np.exp(-(t - a) / d)); rel = int(r * R); e[-rel:] *= np.linspace(1, 0, rel) ** 1.5; return e
def sweep(f0, f1, tau, n): t = t_of(n); return np.sin(2 * np.pi * np.cumsum(f1 + (f0 - f1) * np.exp(-t / tau)) / R)
def boom(big=1.0): n = 1.7 * R; x = sweep(120, 38, .06, n) * np.exp(-t_of(n) / (.42 * big)) + .25 * lp(rng.standard_normal(int(n)), 900) * np.exp(-t_of(n) / .05); return np.tanh(x * 1.8) * .9
def taiko(f=85): n = .6 * R; x = sweep(f * 2.1, f, .03, n) * np.exp(-t_of(n) / .16) + .5 * lp(rng.standard_normal(int(n)), 1700) * np.exp(-t_of(n) / .03); return np.tanh(x * 1.6) * .7
def snare(): n = .45 * R; return hp(rng.standard_normal(int(n)), 1400) * np.exp(-t_of(n) / .09) * .38 + sweep(260, 170, .02, n) * np.exp(-t_of(n) / .07) * .5
def hat(open_=False): n = (.25 if open_ else .06) * R; return hp(rng.standard_normal(int(n)), 7500) * np.exp(-t_of(n) / (.09 if open_ else .018)) * .16
def crash(): n = 3.2 * R; x = hp(np.stack([rng.standard_normal(int(n)), rng.standard_normal(int(n))], 1), 3800); return x * np.exp(-t_of(n) / .9)[:, None] * .16
def braam(m, sec=2.6):
    n = sec * R; x = sum(saw(hz(k), n, .009, 7) * g for k, g in ((m, 1), (m + 12, .9), (m + 19, .55), (m + 24, .35))); t = t_of(n); a = lp(x, 260, 2); b = lp(x, 1500, 2); w = (np.exp(-t / .5) * np.minimum(1, t / .02))[:, None]; x = a * (1 - w) + b * w; return np.tanh(x * 2.6) * env(n, .015, 1.6, .2, .5)[:, None] * .75
def riser(sec):
    n = int(sec * R); t = t_of(n) / sec; x = np.stack([rng.standard_normal(n), rng.standard_normal(n)], 1); out = np.zeros_like(x); parts = 24
    for i in range(parts): a, b = n * i // parts, n * (i + 1) // parts; out[a:b] = hp(lp(x[a:b], 700 + 9000 * (i / parts) ** 2), 200 + 1500 * i / parts)
    tone = np.sin(2 * np.pi * np.cumsum(180 * 2 ** (t * 2.6)) / R)[:, None] * .12; return (out * .3 + tone) * (t ** 2.2)[:, None]
def pluck(m, sec=.24, bright=2600): n = sec * R; x = saw(hz(m), n, .005, 3) + .5 * saw(hz(m + 12), n, .004, 3); e = env(n, .004, .09, .12, .03); return lp(x, bright) * e[:, None] * .5
def pad(ms, sec, cut=1300, a=.5): n = sec * R; x = sum(saw(hz(m), n, .008, 5) for m in ms) / len(ms); return lp(x, cut) * np.minimum(1, t_of(n) / a)[:, None] * env(n, .001, 99, 1, .5)[:, None] * .8
def horn(m, sec):
    n = int(sec * R); t = t_of(n); f = hz(m) * (1 + .004 * np.sin(2 * np.pi * 5.2 * t) * np.minimum(1, t / .4)); ph = 2 * np.pi * np.cumsum(f) / R; br = np.minimum(1, t / .09); x = sum(np.sin(ph * k) * (.75 ** (k - 1)) * br ** (k * .6) for k in range(1, 10)); return np.tanh(x * .5) * env(n, .05, 3, .7, .14)
D, F, G, A, Bb, C = 38, 41, 43, 45, 46, 48
chords = [(38, (62, 65, 69)), (34, (58, 62, 65)), (41, (60, 65, 69)), (36, (60, 64, 67))]                  # Dm  Bb  F  C, one bar each
def groove(a, b, full=1, hats=True, lead=False, high=False):
    for i, at in enumerate(np.arange(a, b - .01, BAR)):
        root, ch = chords[i % 4]; last = at + BAR > b - .01
        put(boom(), at, .62, 0, .2); put(taiko(80), at + .75, .55, -.3); put(taiko(95), at + 1.0, .7, .2); put(taiko(80), at + 1.5, .6, -.2); put(taiko(110), at + 1.75, .5, .4)
        if full: put(snare(), at + .5, .6, 0, .3); put(snare(), at + 1.5, .7, 0, .3)
        if hats: [put(hat(k % 4 == 2), at + k * .25, .8 + .4 * (k % 2), .35 * (-1) ** k, .05) for k in range(8)]
        if last: [put(taiko(70 + 12 * k), at + 1 + k * .125, .4 + .06 * k, (-1) ** k * .4) for k in range(8)]
        for k in range(16): m = (root + 24, root + 24, root + 31, root + 24, root + 36, root + 24, root + 31, root + 36)[k % 8]; put(pluck(m, .2, 1900 + 700 * full + (900 if high else 0)), at + k * .125, .95 * (1.25 if k % 4 == 0 else .9), (-.5, .5)[k % 2], .22)
        bass = lp(saw(hz(root), BAR * R, .004, 3), 420); duck = np.ones(int(BAR * R)); [duck.__setitem__(slice(int(q * R), int(q * R) + 9000), np.linspace(.2, 1, 9000)) for q in (0, .75, 1.0, 1.5)]; put(np.tanh(bass * 2.4) * duck[:, None] * .5, at, .34, 0, .04)
        if full: put(pad([m for m in ch], BAR + .3, 1500 + (1200 if high else 0), .06), at, .6 if not high else .72, 0, .4)
        if high: put(pad([m + 12 for m in ch], BAR + .3, 3000, .05), at, .3, 0, .45)
def theme(at, up=0, g=.42):
    for m, s, d in ((62, 0, 1.5), (65, 1.5, .5), (69, 2, 1.5), (67, 3.5, .5), (65, 4, 1), (67, 5, .5), (69, 5.5, .5), (72, 6, 1.75), (74, 8, 2), (69, 10, 1), (70, 11, 1), (69, 12, 1.5), (67, 13.5, .5), (69, 14, 1.9)): put(horn(m + up, d * 1.0 + .1), at + s, g, -.1, .45); put(horn(m + up - 12, d + .1), at + s, g * .6, .15, .4)
# quiet start
put(pad([38, 50, 57], 9.6, 420, 3), 0, .5, 0, .6)
for at, m in ((1, 74), (2.5, 69), (4, 77), (5.5, 76), (7, 74)): n = 2.4 * R; put(np.sin(2 * np.pi * hz(m) * t_of(n)) * np.exp(-t_of(n) / .7) * .22 + np.sin(4 * np.pi * hz(m) * t_of(n)) * np.exp(-t_of(n) / .3) * .06, at, 1, .2 * (-1) ** int(at), .8)
put(riser(2.4), 7.1, .8, 0, .3)
# the drop, 10 s
put(braam(26, 3.4), 10, 1.0, 0, .35); put(crash(), 10, 1, 0, .4); put(boom(1.6), 10, 1.0, 0, .4)
groove(10, 26, 1); put(braam(26, 2.4), 18, .55, 0, .3); put(riser(2), 24, .55)
# ropes, 26 s: tighter, with room for the snap
put(crash(), 26, .8); groove(26, 34, 0, True); put(braam(22, 2.2), 26, .7); put(riser(1.6), 32.2, .6)
put(boom(1.6), 34, 1); put(crash(), 34, .9); groove(34, 50, 1, True, False, True); theme(34, 0, .3); put(riser(2), 48, .5)
# a breath, 50 s
put(boom(1.8), 50, 1, 0, .5); put(crash(), 50, .7, 0, .5)
for i, at in enumerate((50, 52, 54, 56)): put(pad([m for m in chords[i][1]] + [chords[i][0] + 12], 2.4, 900 + 350 * i, .3), at, .75, 0, .6); put(boom(), at, .5, 0, .4); [put(pluck(chords[i][0] + 36 + (0, 7, 12, 7)[k % 4], .3, 1600 + 300 * i), at + k * .25, .4, (-.4, .4)[k % 2], .5) for k in range(8)]
put(riser(3), 55, .9); [put(snare(), 56 + k * .125, .12 + .035 * k, 0, .2) for k in range(16)]
# the big end, 58 s
put(braam(26, 3.4), 58, 1.0, 0, .35); put(crash(), 58, 1.1, 0, .4); put(boom(1.8), 58, 1.1, 0, .4); groove(58, 74, 1, True, True, True); theme(58, 12, .3); theme(58, 0, .32); put(crash(), 66, .9); put(braam(26, 2.4), 66, .6)
# last hit and the ring after it
put(riser(1.5), 72.5, .6); put(braam(26, 4.5), 74, 1.15, 0, .5); put(boom(2.2), 74, 1.2, 0, .5); put(crash(), 74, 1.2, 0, .6); put(pad([50, 57, 62, 66, 69], 5.5, 2200, .02), 74, .7, 0, .7)
# the room
ir_n = int(2.6 * R); ir = np.stack([rng.standard_normal(ir_n), rng.standard_normal(ir_n)], 1) * np.exp(-t_of(ir_n) / .55)[:, None]; ir = hp(lp(ir, 6500), 180); ir /= np.sqrt((ir ** 2).sum(0)); room = np.stack([fftconvolve(wet[:, c], ir[:, c])[:N] for c in (0, 1)], 1)
out = mix + room * .85; stop = (int(9.5 * R), int(10 * R)); fade = np.ones(N); fade[stop[0]:stop[1]] = np.linspace(1, 0, stop[1] - stop[0]) ** .3 * 0 + np.linspace(1, 0, stop[1] - stop[0]) ** 6; out *= fade[:, None]
out = hp(out, 34); out = out + .9 * hp(out, 1800, 1) - .28 * lp(out, 140, 1); lev = np.sqrt(lp(out.mean(1) ** 2, 1.2, 1).clip(1e-9)); out *= (1 / np.maximum(1, lev / .2) ** .3)[:, None]; out = np.tanh(out * 1.1); out /= np.abs(out).max() / .97; end = int(81 * R); out = out[:end]; out[-int(1.5 * R):] *= np.linspace(1, 0, int(1.5 * R))[:, None]
wavfile.write(sys.argv[1], R, (out * 32767).astype(np.int16)); print("written", len(out) / R, "s, loudness", round(20 * np.log10(np.sqrt((out ** 2).mean())), 1))
