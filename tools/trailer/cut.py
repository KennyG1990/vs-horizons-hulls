"""Cuts the footage into the shots of the trailer, on a grid of half seconds (120 beats a minute): cut.py [names...]"""
import subprocess, sys, os
from concurrent.futures import ThreadPoolExecutor
F = "run/film/"; OUT = F + "shots/"; os.makedirs(OUT, exist_ok=True)
base = "eq=contrast=1.07:saturation=1.14:brightness=0.005"; lift = "eq=gamma=1.32:contrast=1.08:saturation=1.18"; fit = "scale=1920:1080:force_original_aspect_ratio=increase:flags=lanczos,crop=1920:1080"
# name, file, from second, how long in the film, speed, filters
SHOTS = [
 ("s01-house", "b/house", 1.6, 4.5, 1, base + ",eq=brightness=-.03"),
 ("s02-burner", "b/burner", 0, 5.0, 1, "eq=gamma=1.12:contrast=1.1:saturation=1.2"),
 ("s03-black", None, 0, .5, 1, ""),
 ("s04-liftoff", "c/liftoff", .1, 3.5, 2.6, base),
 ("s05-floats", "b/floats", .7, 3.0, 1.7, base),
 ("s06-fill", "b/fill", .9, 2.5, 2.2, base),
 ("s07-overview", "g/overview", 10.5, 3.0, 1, base + ",crop=1672:940:124:62,scale=1920:1080:flags=lanczos"),
 ("s08-gears", "c/gears", .8, 1.5, 1, lift),
 ("s09-propeller", "c/propeller", 2.5, 1.0, 1, lift),
 ("s10-above", "e/above", .3, 1.5, 1, base),
 ("s11-sling", "g/sling", 1.0, 5.0, 1, base),
 ("s12-snap", "b/snap", .15, 3.0, 1, base),
 ("s13-winches", "c/winches", 2.0, 4.5, 3.2, base),
 ("s14-bridge", "b/bridge", .05, 3.5, 1, base),
 ("s15-flyby", "d/flyby", .2, 4.0, 1.5, base),
 ("s16-deck", "d/deck", .1, 4.0, 1.4, base),
 ("s17-helm", "g/helm", 9.0, 3.0, 1, "eq=gamma=1.12:contrast=1.07:saturation=1.16,crop=1780:1001:140:70,scale=1920:1080:flags=lanczos"),
 ("s18-course-a", "c/course-14-1", .5, 1.0, 1, base + ",crop=840:472:510:250,scale=1920:1080:flags=lanczos"),
 ("s19-course-b", "c/course-7-5", .5, 1.0, 1, base + ",crop=840:472:510:604,scale=1920:1080:flags=lanczos"),
 ("s20-course-c", "c/course-13-6", .5, 1.0, 1, "ZOOM-BOOK"),
 ("s21-far", "d/above", 13.6, 2.0, 1, base),
 ("s22-dusk", "e/dusk", 1.0, 4.0, 1.5, "eq=contrast=1.06:saturation=1.18"),
 ("s23-mountains", "d/away", 1.0, 4.0, 1.8, base),
 ("s24-net", "b/fill", 5.9, 2.5, 1, base + ",crop=960:540:480:420,scale=1920:1080:flags=lanczos"),
 ("s25-away", "e/above", 2.6, 5.5, 1.15, "eq=contrast=1.06:saturation=1.22"),
 ("s26-end", "e/dusk", 9.6, 6.0, 1.15, "eq=contrast=1.06:saturation=1.22"),
]
def make(s):
    n, f, at, sec, v, look = s; o = OUT + n + ".mp4"; enc = ["-c:v", "libx264", "-preset", "medium", "-crf", "14", "-pix_fmt", "yuv420p", "-r", "30", "-an"]
    if f is None: return subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "lavfi", "-i", f"color=black:s=1920x1080:r=30:d={sec}", *enc, o]).returncode
    zoom = {"ZOOM-BOOK": base + ",crop=920:518:505:262,scale=1920:1080:flags=lanczos", "ZOOM-OVERVIEW": base + ",crop=1430:804:245:134,scale=1920:1080:flags=lanczos"}
    vf = ",".join(x for x in (f"setpts=(PTS-STARTPTS)/{v}", "fps=30", fit, zoom.get(look, look), f"trim=duration={sec}") if x)
    r = subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-ss", str(at), "-t", str(sec * v + .4), "-i", F + f + ".mp4", "-vf", vf, "-frames:v", str(round(sec * 30)), *enc, o], capture_output=True, text=True); return n + ": " + (r.stderr[-300:] or "ok")
if __name__ == "__main__":
    want = sys.argv[1:]; todo = [s for s in SHOTS if (not want or any(w in s[0] for w in want)) and (s[1] is None or os.path.exists(F + s[1] + ".mp4"))]
    with ThreadPoolExecutor(3) as ex: print([r for r in ex.map(make, todo) if r not in (0,) and not str(r).endswith("ok")]); t = 0
    for s in SHOTS: print(f"{t:5.1f} {s[0]} {s[3]}", "" if s[1] is None or os.path.exists(F + s[1] + ".mp4") else "MISSING"); t += s[3]
    print("total", t)
