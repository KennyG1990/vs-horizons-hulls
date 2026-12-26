"""Music for the tutorial, by sums: plucked strings, a low string and a soft whistle, 88 beats a minute, G major. It stays in the background. music.py OUT.wav SECONDS"""
import sys, numpy as np
from scipy.signal import butter, sosfilt, lfilter, fftconvolve
from scipy.io import wavfile
R = 44100; LEN = float(sys.argv[2]); BEAT = 60 / 88; BAR = 4 * BEAT; N = int((LEN + 6) * R); dry = np.zeros((N, 2)); wet = np.zeros((N, 2)); rng = np.random.default_rng(11)
hz = lambda m: 440 * 2 ** ((m - 69) / 12)
def lp(x, f, o=2): return sosfilt(butter(o, f, fs=R, output="sos"), x, axis=0)
def hp(x, f, o=2): return sosfilt(butter(o, f, "highpass", fs=R, output="sos"), x, axis=0)
def put(x, at, gain, pan=0.0, send=.25):
    i = max(0, int(at * R))
    if i >= N: return
    x = np.stack([x * np.sqrt(.5 * (1 - pan)), x * np.sqrt(.5 * (1 + pan))], 1)[: N - i]; dry[i:i + len(x)] += x * gain; wet[i:i + len(x)] += x * gain * send
notes = {}
def string(m, sec=2.6, soft=.5):
    """A plucked string: noise going round and round in a loop as long as the note, a little duller every time."""
    k = (m, round(sec, 1), soft)
    if k in notes: return notes[k]
    n = int(sec * R); p = R / hz(m); d = int(p - .5); frac = p - .5 - d; x = np.zeros(n); x[:d] = lp(rng.uniform(-1, 1, d * 3), 1200 + 5200 * soft)[d:d * 2]; loss = .9965 if m > 60 else .9978
    a = np.zeros(d + 3); a[0] = 1; g = loss * .5; a[d] -= g * (1 - frac); a[d + 1] -= g; a[d + 2] -= g * frac; y = lfilter([1], a, x); y = hp(y, 70); y *= np.minimum(1, (n - np.arange(n)) / (.25 * R)); y /= max(1e-6, np.abs(y).max()); notes[k] = y; return y
def low(m, sec): n = int(sec * R); t = np.arange(n) / R; f = hz(m); y = np.sin(2 * np.pi * f * t) + .35 * np.sin(4 * np.pi * f * t) * np.exp(-t * 1.5) + .12 * np.sin(6 * np.pi * f * t) * np.exp(-t * 3); return y * np.minimum(1, t / .012) * np.exp(-t / 1.4) * np.minimum(1, (n - np.arange(n)) / (.1 * R)) * .8
def bow(ms, sec):
    n = int(sec * R); t = np.arange(n) / R; y = np.zeros(n)
    for m in ms:
        for k in range(1, 7): y += np.sin(2 * np.pi * hz(m) * k * t * (1 + .0006 * rng.standard_normal()) + rng.random() * 6) / k ** 1.7
    return lp(y / len(ms), 1500) * np.minimum(1, t / 1.1) * np.minimum(1, (n - np.arange(n)) / (1.1 * R)) * .5
def whistle(m, sec):
    n = int(sec * R); t = np.arange(n) / R; f = hz(m) * (1 + .005 * np.sin(2 * np.pi * 5 * t) * np.minimum(1, t / .35)); ph = 2 * np.pi * np.cumsum(f) / R; y = np.sin(ph) + .12 * np.sin(2 * ph) + .03 * lp(rng.standard_normal(n), 4000); return y * np.minimum(1, t / .06) * np.minimum(1, (n - np.arange(n)) / (.16 * R)) * .5
# G  D/F#  Em  C   and a second part  C  G  Am  D
A = [(43, (59, 62, 67)), (42, (57, 62, 66)), (40, (59, 64, 67)), (36, (60, 64, 67))]; B = [(36, (60, 64, 67)), (43, (59, 62, 67)), (45, (60, 64, 69)), (38, (57, 62, 66))]
walk = [0, 2, 1, 2, 3, 2, 1, 2]; tune = [[(0, 74, 1.5), (1.5, 71, .5), (2, 69, 1), (3, 71, 1)], [(0, 69, 3)], [(0, 71, 1.5), (1.5, 67, .5), (2, 64, 1), (3, 67, 1)], [(0, 67, 3)], [(0, 72, 1.5), (1.5, 71, .5), (2, 67, 2)], [(0, 71, 2), (2, 74, 2)], [(0, 76, 1.5), (1.5, 74, .5), (2, 72, 1), (3, 69, 1)], [(0, 69, 3.4)]]
bars = int(LEN / BAR) + 1
for b in range(bars):
    at = b * BAR; part = b // 8; form = A if (b // 4) % 2 == 0 else B; root, ch = form[b % 4]; quiet = part % 4 == 0; tones = [*ch, ch[0] + 12]; last = b >= bars - 2
    if last: put(string(root + 12, 5, .3), at, .30); [put(string(m, 5, .35), at + i * .09, .22, (i - 1) * .3) for i, m in enumerate(ch)]; put(low(root, 4), at, .16); break
    for i, w in enumerate(walk):
        if quiet and i % 2 and b % 2 == 0: continue
        put(string(tones[w], 2.2, .35 + .25 * (i % 4 == 0)), at + i * BEAT / 2 + rng.normal(0, .006), (.20 if i % 4 else .26) * rng.uniform(.88, 1.06), -.25 + .12 * w)
    put(low(root, 2.4), at, .11, 0, .08); put(low(root + (7 if b % 2 else 0), 1.6), at + 2.5 * BEAT, .065, 0, .08)
    if part % 4 in (1, 2, 3): put(bow([m - 12 for m in ch[1:]] + [ch[0]], BAR + 1.1), at, .055 if part % 4 == 1 else .075, .15, .5)
    if part % 4 == 2 or part % 8 == 5: [put(whistle(m, d * BEAT * .96), at + s * BEAT, .062, .2, .7) for s, m, d in tune[b % 8]]
    if part % 4 == 3:
        for i in (1, 3): n = int(.09 * R); put(hp(rng.standard_normal(n), 3000) * np.exp(-np.arange(n) / R / .018), at + i * BEAT, .035, .3, .3)
n = int(1.9 * R); t = np.arange(n) / R; room = np.stack([rng.standard_normal(n), rng.standard_normal(n)], 1) * np.exp(-t / .42)[:, None]; room = lp(hp(room, 250), 5200); room /= np.sqrt((room ** 2).sum(0)); tail = np.stack([fftconvolve(wet[:, c], room[:, c])[:N] for c in (0, 1)], 1)
y = (dry + tail * .8)[: int(LEN * R)]; y[: int(.8 * R)] *= np.linspace(0, 1, int(.8 * R))[:, None]; e = int(3.5 * R); y[-e:] *= np.linspace(1, 0, e)[:, None] ** 1.4; y /= np.abs(y).max(); wavfile.write(sys.argv[1], R, (np.tanh(y * 1.15) * .72 * 32767).astype(np.int16)); print("written", y.shape[0] / R, "s, rms", round(float(20 * np.log10(np.sqrt((y ** 2).mean()))), 1), "dB")
