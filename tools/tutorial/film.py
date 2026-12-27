"""The tutorial, put together: film.py shots FOOTAGE | words | sound | director | all FOOTAGE
Every shot is cut from what tests/Robot/src/Lesson.cs has filmed, the words are laid over it as pictures, and Director renders the film. What is said, and when, is all in SHOTS below."""
import json, os, re, subprocess, sys; from concurrent.futures import ThreadPoolExecutor; from pathlib import Path; from PIL import Image, ImageDraw, ImageFont, ImageFilter
R = Path(__file__).resolve().parents[2]; W = R / "run/film/lesson"; OUT = W / "shots"; TXT = W / "words"; TRAILER = R / "run/film"; sys.path.insert(0, str(R / "tools/trailer")); sys.dont_write_bytecode = True
BASE = "eq=contrast=1.05:saturation=1.08"; DECK = "eq=gamma=1.28:contrast=1.08:saturation=1.12"; LIFT = "eq=gamma=1.22:contrast=1.06:saturation=1.15"; FIT = "scale=1920:1080:force_original_aspect_ratio=increase:flags=lanczos,crop=1920:1080"
# name, clip, from second, seconds in the film, speed, look, words: (from, how long, text[, where]). A text that begins with # is a chapter, with > a key, with = a row of a list
SHOTS = json.loads((Path(__file__).parent / "shots.json").read_text("utf-8"))
A = Path(os.path.expandvars(r"%APPDATA%/Vintagestory/assets/game/fonts")); pick = lambda *n: str(next((A / f for f in n if (A / f).exists()), "C:/Windows/Fonts/segoeuib.ttf"))
BOLD, PLAIN, NAME = pick("Montserrat-ExtraBold.ttf", "Montserrat-Bold.ttf"), pick("Montserrat-SemiBold.ttf", "Montserrat-Medium.ttf", "Montserrat-Bold.ttf", "Montserrat-Regular.ttf"), pick("Lora-Bold.ttf", "Lora-Regular.ttf")
CREAM, GOLD = (255, 247, 230), (255, 200, 96)
def words(text, wide, f, d):
    rows = []
    for part in text.split("\n"):
        row = ""
        for w in part.split(" "):
            t = (row + " " + w).strip()
            if d.textlength(t, f) > wide and row: rows.append(row); row = w
            else: row = t
        rows.append(row)
    return rows
def card(path, text, where="low"):
    im = Image.new("RGBA", (1920, 1080), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    def box(x0, y0, x1, y1, a=168, r=18): s = Image.new("RGBA", im.size, (0, 0, 0, 0)); ImageDraw.Draw(s).rounded_rectangle((x0, y0, x1, y1), r, fill=(18, 13, 8, a)); im.alpha_composite(s.filter(ImageFilter.GaussianBlur(1.2)))
    if text.startswith("#"):                                                   # a chapter
        n, t = text[1:].split("|"); f, g = ImageFont.truetype(NAME, 92), ImageFont.truetype(BOLD, 40); w = max(d.textlength(t, f), 300); x = 110; y = 640 if where == "dial" else 430; s = Image.new("RGBA", im.size, (0, 0, 0, 0)); sd = ImageDraw.Draw(s); sd.text((x, y + 48), t, font=f, fill=(0, 0, 0, 230)); sd.text((x, y), n, font=g, fill=(0, 0, 0, 230)); im.alpha_composite(s.filter(ImageFilter.GaussianBlur(9))); im.alpha_composite(s.filter(ImageFilter.GaussianBlur(3)))
        d.text((x, y), n, font=g, fill=GOLD); d.text((x, y + 48), t, font=f, fill=CREAM); d.rectangle((x + 4, y + 172, x + 4 + min(w, 520), y + 177), fill=GOLD)
    elif text.startswith("="):                                                 # a part and what it is made of
        t, *rest = text[1:].split("|"); f, g = ImageFont.truetype(BOLD, 50), ImageFont.truetype(PLAIN, 34); rows = words(rest[0], 620, g, d); wide = next((x for x in range(260, 621, 20) if len(words(rest[0], x, g, d)) == len(rows)), 620); rows = words(rest[0], wide, g, d); w = max(d.textlength(t, f), *(d.textlength(r, g) for r in rows)); x = 1010; y = 180; box(x - 34, y - 26, x + w + 36, y + 76 + 46 * len(rows)); d.text((x, y), t, font=f, fill=GOLD); [d.text((x, y + 70 + 46 * i), r, font=g, fill=CREAM) for i, r in enumerate(rows)]
    elif text.startswith("!"):                                                 # a force on the ship: a name and an arrow from here to there
        t, *q = text[1:].split("|"); x0, y0, x1, y1 = map(float, q[0].split(",")); f = ImageFont.truetype(BOLD, 44); L = ((x1 - x0) ** 2 + (y1 - y0) ** 2) ** .5; ux, uy = (x1 - x0) / L, (y1 - y0) / L; nx, ny = -uy, ux; tip = 46; w = 13; bx, by = x1 - ux * tip, y1 - uy * tip
        shape = [(x0 + nx * w, y0 + ny * w), (bx + nx * w, by + ny * w), (bx + nx * 34, by + ny * 34), (x1, y1), (bx - nx * 34, by - ny * 34), (bx - nx * w, by - ny * w), (x0 - nx * w, y0 - ny * w)]; s = Image.new("RGBA", im.size, (0, 0, 0, 0)); ImageDraw.Draw(s).polygon(shape, fill=(0, 0, 0, 200)); im.alpha_composite(s.filter(ImageFilter.GaussianBlur(7))); d.polygon(shape, fill=GOLD); tw = d.textlength(t, f)
        tx, ty = (x1 + 44, (y0 + y1) / 2 - 28) if abs(uy) > .5 else ((x0 + x1) / 2 - tw / 2, y0 - 92); box(tx - 16, ty - 8, tx + tw + 16, ty + 58, 150, 12); d.text((tx, ty), t, font=f, fill=CREAM)
    elif text.startswith(">"):                                                 # keys
        k, t = text[1:].split("|"); f, g = ImageFont.truetype(BOLD, 38), ImageFont.truetype(PLAIN, 36); kw = d.textlength(k, f) + 44; w = kw + 26 + d.textlength(t, g); x = 80; y = 70; box(x - 20, y - 16, x + w + 24, y + 74); d.rounded_rectangle((x, y, x + kw, y + 58), 10, fill=(250, 240, 218), outline=(120, 90, 50), width=3); d.text((x + 22, y + 5), k, font=f, fill=(50, 34, 16)); d.text((x + kw + 24, y + 6), t, font=g, fill=CREAM)
    else:
        f = ImageFont.truetype(PLAIN, 46); rows = words(text, 1420, f, d); wide = next((x for x in range(500, 1421, 20) if len(words(text, x, f, d)) == len(rows)), 1420); rows = words(text, wide, f, d); high = 60 * len(rows); w = max(d.textlength(r, f) for r in rows); y = {"low": 1010 - high, "top": 60, "mid": 540 - high / 2}[where]; box(960 - w / 2 - 38, y - 18, 960 + w / 2 + 38, y + high + 14, 208)
        for i, r in enumerate(rows): d.text((960 - d.textlength(r, f) / 2, y + 60 * i - 2), r, font=f, fill=CREAM)
    im.save(path)
def clip(foot, name): p = Path(foot) / f"{name}.mp4" if "/" not in name else TRAILER / f"{name}.mp4"; return p
def shot(s, foot):
    o = OUT / f"{s['id']}.mp4"; v = s.get("speed", 1); sec = s["sec"]; enc = ["-c:v", "libx264", "-preset", "medium", "-crf", str(s.get("crf", 15)), "-pix_fmt", "yuv420p", "-r", "30", "-an"]; look = {"deck": DECK, "base": BASE, "lift": LIFT}.get(s.get("look", "base"), s.get("look"))
    if not s.get("clip"): return subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "lavfi", "-i", f"color=0x0b0806:s=1920x1080:r=30:d={sec}", *enc, str(o)]).returncode
    cut = "crop=iw*{2}/1000:iw*{2}/1000*9/16:iw*{0}/1000:ih*{1}/1000,".format(*s["crop"]) if "crop" in s else ""
    src = clip(foot, s["clip"]); vf = f"[0:v]setpts=(PTS-STARTPTS)/{v},fps=30,split[a][b];[a]{cut}{FIT},{look}[m]"
    if "dial" in s:                                                            # one dial, large, beside the view: its middle on the picture and how far round it to cut, in points of the 1920 wide film
        x, y, h = s["dial"]; vf += f";[b]crop={2 * h}:{2 * h}:{x - h}:{y - h},scale=480:480:flags=lanczos,unsharp=5:5:.6,format=rgba,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='if(lte(hypot(X-240,Y-240),234),255,0)'[d];[m][d]overlay=110:120:format=auto[v]"
    else: vf += ";[b]nullsink;[m]null[v]"
    r = subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-ss", str(s.get("from", 0)), "-t", str(sec * v + .5), "-i", str(src), "-filter_complex", vf, "-map", "[v]", "-frames:v", str(round(sec * 30)), *enc, str(o)], capture_output=True, text=True); return r.returncode or r.stderr[:200]
def spots():
    at = 0
    for s in SHOTS: yield at, s; at += s["sec"]
def total(): return sum(s["sec"] for s in SHOTS)
if __name__ == "__main__":
    do = sys.argv[1]; foot = sys.argv[2] if len(sys.argv) > 2 else None; [p.mkdir(parents=True, exist_ok=True) for p in (OUT, TXT)]
    if do in ("shots", "all"):
        with ThreadPoolExecutor(3) as ex: bad = [(s["id"], r) for s, r in zip(SHOTS, ex.map(lambda s: shot(s, foot), SHOTS)) if r]
        print("shots", len(SHOTS), "bad", bad)
    if do in ("words", "all"):
        for f in TXT.glob("*.png"): f.unlink()
        n = 0
        for at, s in spots():
            for k, w in enumerate(s.get("words", [])): card(TXT / f"{s['id']}-{k}.png", *w[2:]); n += 1
        print("words", n)
    if do in ("sound", "all"): subprocess.run([sys.executable, str(R / "tools/tutorial/music.py"), str(W / "music.wav"), f"{total():.1f}"], check=True)
    if do in ("times", "all"):
        for at, s in spots(): print(f"{int(at // 60)}:{at % 60:04.1f} {s['id']} {s['sec']}")
        print("total", total())
