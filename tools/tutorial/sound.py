"""The tutorial's sounds, the game's own, each tied to a shot, so they move along when the cut changes. sound.py EFFECTS.wav MUSIC.wav MUSIC-BESIDE.wav"""
import json, os, subprocess, sys, numpy as np; from pathlib import Path; from scipy.io import wavfile; from scipy.signal import butter, sosfilt
R = 48000; A = os.path.expandvars(r"%APPDATA%/Vintagestory/assets/survival/sounds/"); SHOTS = json.loads(Path(__file__).with_name("shots.json").read_text("utf-8")); LEN = sum(s["sec"] for s in SHOTS); out = np.zeros((int(LEN * R) + R, 2)); at0, sec0, t = {}, {}, 0; kept = {}
for s in SHOTS: at0[s["id"]], sec0[s["id"]] = t, s["sec"]; t += s["sec"]
def load(n, rate):
    if (n, rate) not in kept:
        p = subprocess.run(["ffmpeg", "-loglevel", "error", "-i", A + n + ".ogg", "-af", f"aresample={R},asetrate={int(R * rate)},aresample={R}", "-ac", "2", "-f", "f32le", "-"], capture_output=True); x = np.frombuffer(p.stdout, "<f4").reshape(-1, 2).astype(float); assert len(x), n; kept[n, rate] = x / max(1e-6, np.abs(x).max())
    return kept[n, rate]
def put(shot, n, at, gain, rate=1.0, sec=None, fin=.02, fout=.2, loop=False):
    if shot not in at0: return
    x = load(n, rate); sec = sec0[shot] - at if sec == "all" else sec
    if loop or sec and sec * R > len(x) and loop is not None: x = np.tile(x, (int(np.ceil(sec * R / len(x))), 1)) if sec else x
    if sec: x = x[: int(sec * R)]
    a, b = min(len(x), int(fin * R)), min(len(x), int(fout * R)); x = x.copy(); x[:a] *= np.linspace(0, 1, a)[:, None]; x[-b:] *= np.linspace(1, 0, b)[:, None]; i = int((at0[shot] + at) * R); x = x[: len(out) - i]; out[i:i + len(x)] += x * gain
wind = lambda s, g=.22: put(s, "weather/wind-leafy", 0, g, sec="all", fin=.6, fout=.6)
for s in ("a1", "a3", "b1", "b3", "c1", "f3", "h4", "i1"): wind(s)
for s in ("f4", "g1", "g2", "g3", "g4", "g5", "g6", "h1", "h2"): put(s, "effect/gliding", 0, .2, .85, sec="all", fin=.5, fout=.5)
for k in range(10): put("b2", "block/chop2" if (Path(A) / "block/chop2.ogg").exists() else "effect/woodswitch", .5 + k * .62, .6, .9 + .05 * (k % 3))
for k in range(26): put("c1", "effect/woodswitch", .8 + k * 1.22, .3, .9 + .07 * (k % 4))
put("d2", "effect/woodswitch", .3, .6); [put("d2", "effect/swoosh", 1.2 + k * 1.05, .3, .7) for k in range(8)]
put("d3", "torch-ignite", .4, .7); put("d3", "effect/bellows", .8, .6, .7); put("d3", "environment/fire", .5, .6, sec="all"); put("d4", "environment/fire", 0, .4, sec="all", fout=2); [put("d4", "effect/bellows", 1 + 4 * k, .35, .6 + .05 * (k % 3)) for k in range(6)]
put("e1", "effect/gears", 0, .6, .95, sec="all", loop=True); put("f1", "effect/ropestretch", 1.6, .6); put("f1", "effect/latch", 1.2, .6); put("f2", "environment/fire", 4.4, .5, sec="all"); put("f3", "block/woodcreak_1", .5, .5); put("f3", "effect/bellows", 1.5, .4, .7)
put("h1", "effect/latch", 2, .5); put("h1", "effect/ropestretch", 2.6, .5, .9); put("h2", "effect/swoosh", 2.4, .6, .8); [put(s, "effect/ropestretch", .8 + 1.9 * k, .35, .9 + .08 * (k % 3), sec=1.2) for s in ("h3", "h5", "a2") for k in range(int((sec0.get(s, 0) - 1) / 1.9))]
put("h6", "effect/swoosh", 1.2, .5, .75); put("i1", "effect/gliding", 0, .3, .8, sec="all", fin=1, fout=2.5); put("a3", "effect/deepbell", .7, .5, .8, fout=1.5)
def level(x, sec): n = int(sec * R); c = np.cumsum(np.insert((x ** 2).mean(1), 0, 0)); k = np.arange(len(x)); lo, hi = np.maximum(0, k - n // 2), np.minimum(len(x), k + n // 2); return np.sqrt((c[hi] - c[lo]) / (hi - lo) + 1e-12)
lev = level(out, .15); out *= (np.maximum(lev, .006) / .12)[:, None] ** -.5; out = np.tanh(out); out *= .8 / np.abs(out).max(); wavfile.write(sys.argv[1], R, (out * 32767).astype(np.int16))
r, m = wavfile.read(sys.argv[2]); m = m.astype(float) / 32768
if r != R: from scipy.signal import resample_poly; from math import gcd; g = gcd(R, r); m = resample_poly(m, R // g, r // g, axis=0)
e = level(out, .2)[: len(m)]; e = np.pad(e, (0, max(0, len(m) - len(e)))); e = sosfilt(butter(1, 2, fs=R, output="sos"), e); m *= (1 / (1 + np.maximum(0, e - .05) * 4))[:, None]; wavfile.write(sys.argv[3], R, (np.clip(m, -1, 1) * 32767).astype(np.int16)); print("sounds", round(LEN, 1), "s")
