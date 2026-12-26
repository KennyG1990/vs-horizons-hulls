"""The tutorial, put together: film.py shots FOOTAGE | words | sound | director | all FOOTAGE
Every shot is cut from what tests/Robot/src/Lesson.cs has filmed, the words are laid over it as pictures, and Director renders the film. What is said, and when, is all in SHOTS below."""
import json, os, re, subprocess, sys; from concurrent.futures import ThreadPoolExecutor; from pathlib import Path; from PIL import Image, ImageDraw, ImageFont, ImageFilter
R = Path(__file__).resolve().parents[2]; W = R / "run/film/lesson"; OUT = W / "shots"; TXT = W / "words"; TRAILER = R / "run/film"; sys.path.insert(0, str(R / "tools/trailer")); sys.dont_write_bytecode = True
BASE = "eq=contrast=1.05:saturation=1.08"; DECK = "eq=gamma=1.28:contrast=1.08:saturation=1.12"; FIT = "scale=1920:1080:force_original_aspect_ratio=increase:flags=lanczos,crop=1920:1080"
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
        n, t = text[1:].split("|"); f, g = ImageFont.truetype(NAME, 92), ImageFont.truetype(BOLD, 40); w = max(d.textlength(t, f), 300); x = 110; y = 430; s = Image.new("RGBA", im.size, (0, 0, 0, 0)); sd = ImageDraw.Draw(s); sd.text((x, y + 48), t, font=f, fill=(0, 0, 0, 230)); sd.text((x, y), n, font=g, fill=(0, 0, 0, 230)); im.alpha_composite(s.filter(ImageFilter.GaussianBlur(9))); im.alpha_composite(s.filter(ImageFilter.GaussianBlur(3)))
        d.text((x, y), n, font=g, fill=GOLD); d.text((x, y + 48), t, font=f, fill=CREAM); d.rectangle((x + 4, y + 172, x + 4 + min(w, 520), y + 177), fill=GOLD)
    elif text.startswith("="):                                                 # a part and what it is made of
        t, *rest = text[1:].split("|"); f, g = ImageFont.truetype(BOLD, 50), ImageFont.truetype(PLAIN, 34); rows = words(rest[0], 620, g, d); w = max(d.textlength(t, f), *(d.textlength(r, g) for r in rows)); x = 1010; y = 180; box(x - 34, y - 26, x + w + 36, y + 76 + 46 * len(rows)); d.text((x, y), t, font=f, fill=GOLD); [d.text((x, y + 70 + 46 * i), r, font=g, fill=CREAM) for i, r in enumerate(rows)]
    elif text.startswith(">"):                                                 # keys
        k, t = text[1:].split("|"); f, g = ImageFont.truetype(BOLD, 38), ImageFont.truetype(PLAIN, 36); kw = d.textlength(k, f) + 44; w = kw + 26 + d.textlength(t, g); x = 80; y = 70; box(x - 20, y - 16, x + w + 24, y + 74); d.rounded_rectangle((x, y, x + kw, y + 58), 10, fill=(250, 240, 218), outline=(120, 90, 50), width=3); d.text((x + 22, y + 5), k, font=f, fill=(50, 34, 16)); d.text((x + kw + 24, y + 6), t, font=g, fill=CREAM)
    else:
        f = ImageFont.truetype(PLAIN, 46); rows = words(text, 1420, f, d); high = 60 * len(rows); w = max(d.textlength(r, f) for r in rows); y = {"low": 1010 - high, "top": 60, "mid": 540 - high / 2}[where]; box(960 - w / 2 - 38, y - 18, 960 + w / 2 + 38, y + high + 14)
        for i, r in enumerate(rows): d.text((960 - d.textlength(r, f) / 2, y + 60 * i - 2), r, font=f, fill=CREAM)
    im.save(path)
def clip(foot, name): p = Path(foot) / f"{name}.mp4" if "/" not in name else TRAILER / f"{name}.mp4"; return p
def shot(s, foot):
    o = OUT / f"{s['id']}.mp4"; v = s.get("speed", 1); sec = s["sec"]; enc = ["-c:v", "libx264", "-preset", "medium", "-crf", "15", "-pix_fmt", "yuv420p", "-r", "30", "-an"]; look = {"deck": DECK, "base": BASE}.get(s.get("look", "base"), s.get("look"))
    if not s.get("clip"): return subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "lavfi", "-i", f"color=0x0b0806:s=1920x1080:r=30:d={sec}", *enc, str(o)]).returncode
    src = clip(foot, s["clip"]); vf = f"[0:v]setpts=(PTS-STARTPTS)/{v},fps=30,split[a][b];[a]{FIT},{look}[m]"
    if "dial" in s:                                                            # one dial, large, beside the view: where it is on the picture, in thousandths
        x, y, w = s["dial"]; vf += f";[b]crop=iw*{w}/1000:iw*{w}/1000:iw*{x}/1000:ih*{y}/1000,scale=560:560:flags=lanczos,format=rgba,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='if(lte(hypot(X-280,Y-280),272),255,0)'[d];[m]drawbox=0:0:0:0[n];[n][d]overlay=120:210:format=auto[v]"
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
