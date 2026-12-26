"""Looks for a landscape worth filming: scout.py SEED... makes a survival world for each seed, maps a kilometre round the spawn and paints it to run/test/scout-SEED.png. The world stays in run/test/scout-SEED."""
import json, shutil, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
sys.path.insert(0, str(Path(__file__).parent)); import server as s
def look(seed, port):
    data = s.T / f"scout-{seed}"; env = s.envof(data); out = []
    if data.exists(): shutil.rmtree(data)
    data.mkdir(); subprocess.run([str(s.EXE), "--dataPath", str(data), "--genconfig"], cwd=data, env=env, capture_output=True, timeout=60, creationflags=subprocess.CREATE_NO_WINDOW, check=True)
    p = data / "serverconfig.json"; c = json.loads(p.read_text("utf-8-sig")); c.update(VerifyPlayerAuth=False, AdvertiseServer=False, Port=port, Ip="127.0.0.1"); c["WorldConfig"].update(Seed=str(seed), WorldName="atlas-ship-test-film", PlayStyle="surviveandbuild", WorldType="standard"); p.write_text(json.dumps(c, indent=2), "utf-8")
    s.once(data, port, env, ["/robot scout"], "[robot] DONE", 900, out); f = data / "scout.txt"
    if f.exists(): paint(f, s.T / f"scout-{seed}.png")
    return f"=== {seed}\n" + "\n".join(l for l in dict.fromkeys(out) if "robot" in l or "FAIL" in l)[-600:]
def paint(f, to):
    import numpy as np; from PIL import Image
    head, *rows = f.read_text().splitlines(); sx, sz, far, step, sea, _, _ = map(int, head.split()); h = np.array([[int(q[:-1]) for q in r.split()] for r in rows], float); k = np.array([[q[-1] for q in r.split()] for r in rows])
    gx, gz = np.gradient(h, axis=1), np.gradient(h, axis=0); light = np.clip(.75 - .07 * gx - .07 * gz, .3, 1.3); col = np.zeros(h.shape + (3,)); base = {"g": (120, 160, 80), "t": (50, 100, 45), "w": (50, 100, 190), "s": (240, 240, 250), "r": (140, 135, 130), "x": (0, 0, 0)}
    for c, v in base.items(): col[k == c] = v
    dry = k != "w"; col[dry] = col[dry] * (.55 + .9 * np.clip((h[dry] - sea) / 90, 0, 1))[:, None] + np.clip((h[dry] - sea) / 90, 0, 1)[:, None] * 60; col[dry] *= light[dry][:, None]
    Image.fromarray(np.clip(col, 0, 255).astype("uint8")).resize((h.shape[1] * 4, h.shape[0] * 4), 0).save(to); print(f.parent.name, "sea", sea, "highest", int(h.max()), "water", round(float((k == "w").mean()), 2), "trees", round(float((k == "t").mean()), 2), flush=True)
if __name__ == "__main__":
    with ThreadPoolExecutor(2) as ex: [print(r, flush=True) for r in ex.map(look, sys.argv[1:], range(48041, 48060))]
