"""The sound effects of the trailer on one track, all from the game's own sounds: effects.py OUT.wav"""
import os, subprocess, sys, numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt
R = 48000; LEN = 81; A = os.path.expandvars(r"%APPDATA%/Vintagestory/assets/survival/sounds/"); out = np.zeros((LEN * R, 2))
def load(n, rate=1.0):
    raw = subprocess.run(["ffmpeg", "-loglevel", "error", "-i", A + n + ".ogg", "-af", f"asetrate={R}*{rate},aresample={R}" if rate != 1 else "anull", "-ac", "2", "-ar", str(R), "-f", "f32le", "-"], capture_output=True).stdout
    if rate != 1: raw = subprocess.run(["ffmpeg", "-loglevel", "error", "-i", A + n + ".ogg", "-af", f"aresample={R},asetrate={int(R * rate)},aresample={R}", "-ac", "2", "-f", "f32le", "-"], capture_output=True).stdout
    x = np.frombuffer(raw, "<f4").reshape(-1, 2).astype(float); return x / max(1e-6, np.abs(x).max())
def put(n, at, gain, rate=1.0, sec=None, fin=.01, fout=.15, loop=False, low=None):
    x = load(n, rate); 
    if loop: x = np.tile(x, (int(np.ceil(sec * R / len(x))), 1))
    if sec: x = x[: int(sec * R)]
    if low: x = sosfilt(butter(2, low, fs=R, output="sos"), x, axis=0)
    a, b = min(len(x), int(fin * R)), min(len(x), int(fout * R)); x = x.copy(); x[:a] *= np.linspace(0, 1, a)[:, None]; x[-b:] *= np.linspace(1, 0, b)[:, None]; i = int(at * R); x = x[: len(out) - i]; out[i:i + len(x)] += x * gain
# evening at the quay
put("weather/wind-leafy", 0, .35, sec=9.4, fin=1.5, fout=.4); put("environment/creek", 0, .10, sec=4.6, fout=1); put("block/woodcreak_2", 2.2, .22)
# the burner lights
put("torch-ignite", 5.25, .8); put("effect/bellows", 5.3, .7, .8); put("effect/largeexplosion", 5.35, .35, 1.3, low=900); put("environment/fire", 5.4, .9, .85, sec=4.1, fin=.05, fout=.04, loop=True)
put("effect/swoosh", 9.86, .5, .7)
# liftoff, wood and iron
put("effect/gliding", 10, .35, sec=3.6, fin=.2, fout=.5); put("environment/largesplash1", 13.88, .9, .9); put("environment/largesplash2", 13.95, .7, .75); put("effect/bellows", 16.5, .5, .7); put("environment/fire", 16.5, .5, sec=2.4, fout=.4)
put("effect/woodswitch", 19.0, .6); put("effect/gears", 22.0, .9, sec=1.6, fout=.1); put("effect/gliding", 23.5, .5, 1.4, sec=1, fout=.1); put("effect/swoosh", 23.45, .5); put("effect/swoosh", 24.45, .5, .8)
# ropes
put("effect/ropestretch", 26.3, .8); put("block/woodcreak_1", 28.4, .5); put("effect/ropestretch", 29.3, .6, .85); put("weather/wind-leafless", 26, .25, sec=5, fout=.4)
put("effect/ropestretch", 31.0, .9, 1.25, sec=1.1, fout=.04); put("effect/roperip", 32.05, 1.0); put("effect/smallexplosion", 32.05, .35, 1.4); put("environment/largesplash2", 32.6, .9, .8)
# mill, winches, bridge
put("effect/woodswitch", 34.05, .8); put("effect/gears", 34.1, .7, .9, sec=4.3, fout=.3, loop=True); put("block/woodcreak_2", 35.2, .5); put("block/woodcreak_1", 37.1, .5)
put("effect/latch", 38.9, .9); put("block/woodcreak_2", 39.0, .6, 1.4, sec=1.4); put("effect/treefell", 40.75, .0); put("block/largedoor-close", 40.85, 1.0, .75); put("effect/smallexplosion", 40.85, .7, .7, low=700); put("thud", 40.85, 1.0, .6)
# she flies
put("effect/gliding", 42, .7, .9, sec=4, fin=.6, fout=.6); put("effect/gears", 42, .25, 1.2, sec=4, loop=True, fout=.5); put("weather/wind-leafless", 46, .3, sec=7, fin=.4, fout=1); put("block/woodcreak_1", 46.8, .45); put("environment/fire", 46, .35, sec=4, fout=.4)
put("effect/latch", 50.6, .5); put("effect/latch", 51.4, .4, 1.2)
for t in (53, 54, 55): put("effect/swoosh", t - .05, .45, 1.3)
put("effect/gliding", 58, .45, .8, sec=8, fin=1, fout=1); put("effect/ropestretch", 66.2, .8, .9); put("effect/gliding", 68.5, .4, .8, sec=5, fin=.5, fout=1.2); put("effect/deepbell", 74, .8, .8, fout=2)
# quiet things nearer, loud ones held back
def level(x, sec): n = int(sec * R); c = np.cumsum(np.insert((x ** 2).mean(1), 0, 0)); k = np.arange(len(x)); lo, hi = np.maximum(0, k - n // 2), np.minimum(len(x), k + n // 2); return np.sqrt((c[hi] - c[lo]) / (hi - lo) + 1e-12)
lev = level(out, .12); out *= (np.maximum(lev, .004) / .16)[:, None] ** -.62; out = np.tanh(out * 1.05); out *= .92 / np.abs(out).max(); wavfile.write(sys.argv[1], R, (out * 32767).astype(np.int16)); print("written", len(out) / R)
if len(sys.argv) > 3:
    # the music steps back while something is to be heard: effects.py EFFECTS.wav MUSIC.wav MUSIC-BESIDE.wav
    r, m = wavfile.read(sys.argv[2]); m = m.astype(float) / 32768; e = level(out, .10)[: len(m)]; e = np.pad(e, (0, max(0, len(m) - len(e)))); e = sosfilt(butter(1, 5, fs=R, output="sos"), e); m *= (1 / (1 + (np.maximum(0, e - .035) * 9) ** 1.0))[:, None]
    for at, sec, to in ((32.03, .5, .12), (40.84, .3, .35)): a, b = int(at * R), int((at + sec) * R); m[a:b] *= np.concatenate([np.full((b - a) * 2 // 3, to), np.linspace(to, 1, (b - a) - (b - a) * 2 // 3)])[:, None]
    wavfile.write(sys.argv[3], R, (m * 32767).astype(np.int16))
