"""Hands the cut shots, the word pictures and the sound to Director, and lets it render: assemble.py [render]. Costs nothing: nothing is generated."""
import json, os, sys, time; from pathlib import Path; R = Path(__file__).resolve().parents[2]; sys.dont_write_bytecode = True; sys.path[:0] = [str(R / "tools/trailer"), str(R / "tools/tutorial")]; import director as D, film
W = R / "run/film/lesson"; d = D.Director(); keep = W / "director.json"; TITLE = "Nothing to Airship - Vintage Story tutorial"
def ok(r, what):
    if not r.lstrip().startswith(("{", "[")) or '"error"' in r[:300]: print("!!", what, r[:500]); d.close(); sys.exit(1)
    return r
J = lambda tool, what=None, **a: json.loads(ok(d.call(tool, **a), what or tool)); edit = lambda what, *ops: J("edit_timeline", what, slug=slug, ops=list(ops))
if keep.exists(): slug = json.loads(keep.read_text())["slug"]
else: r = J("create_film", title=TITLE); slug = r.get("slug") or r["film"]["slug"]; keep.write_text(json.dumps(dict(slug=slug)))
f = J("get_film", slug=slug); f = f.get("film", f); ids = {s["id"]: f"s{i + 1:02}" for i, s in enumerate(film.SHOTS)}
f.update(title=TITLE, style="Real gameplay footage from Vintage Story with Atlas Core, RopeWerks and Horizons & Hulls. No generated pictures.", locations=[dict(id="world", name="The world of Vintage Story", description="The running game")], scenes=[dict(id="sc01", name="Tutorial", location="world", time="Day and dusk", lighting="The game's own", notes="Filmed in the running game")], brief={**(f.get("brief") or {}), "logline": "How to go from nothing to a flying balloon ship, and what keeps her up.", "length_seconds": round(film.total()), "aspect": "16:9"}, output=dict(width=1920, height=1080, fps=30))
f["edit"] = {**(f.get("edit") or {}), "captions": False, "transition": "cut", "color_match": False, "auto_trim_jumps": False}; f["video"] = {**(f.get("video") or {}), "resolution": "1080p"}; old = {s["id"]: s for s in f.get("shots") or []}
f["shots"] = [{**old.get(ids[s["id"]], {}), "id": ids[s["id"]], "scene": "sc01", "seconds": s["sec"], "location": "world", "characters": [], "action": f"{s['id']}, filmed in the running game", "camera": "", "line": None, "speaker": None} for s in film.SHOTS]; ok(d.call("save_film", slug=slug, film=f), "save"); print("film", slug, len(ids), "shots")
for s in film.SHOTS: ok(d.call("hand_in", slug=slug, kind="clip", id=ids[s["id"]], file_path=str(film.OUT / f"{s['id']}.mp4"), follows_text=False), s["id"])
line = lambda: J("get_timeline", slug=slug)["timeline"]["items"]; have = [i["id"] for i in line() if i["track"] != "film"]
if have: edit("clear", *[dict(op="delete", id=i) for i in have])
edit("reset", dict(op="reset")); rolls = [i for i in line() if i["track"] == "film"]; assert len(rolls) == len(ids), (len(rolls), len(ids)); edit("cuts", *[dict(op="join", id=i["id"], transition="cut", seconds=0) for i in rolls[1:]])
edit("lengths", *[dict(op="trim", id="f-" + ids[s["id"]], **{"in": 0, "out": s["sec"]}) for s in film.SHOTS])
def lay(path, track, start): r = J("add_to_bin", slug=slug, file_path=str(path)); a = r["added"]; r = edit(path.name, dict(op="place", file=a["id"] if isinstance(a, dict) else a, track=track, start=round(start, 2))); return (r.get("made") or [None])[0]
m, e = lay(W / "music-beside.wav", "music", 0), lay(W / "effects.wav", "effects", 0); edit("loud", dict(op="set", id=m, volume=.8, fade_out=3), dict(op="set", id=e, volume=.5))
n = 0
for at, s in film.spots():
    for k, w in enumerate(s.get("words", [])): i = lay(film.TXT / f"{s['id']}-{k}.png", "overlay", at + w[0]); edit("word", dict(op="trim", id=i, **{"in": 0, "out": w[1]}), dict(op="set", id=i, fade_in=.18, fade_out=.22, x=.5, y=.5, size=1.0)); n += 1
last = "f-" + ids[film.SHOTS[-1]["id"]]; edit("end", dict(op="set", id=last, fade_out=1.6)); print("words", n, "seconds", J("get_timeline", slug=slug)["seconds"], "wanted", film.total())
if "render" in sys.argv:
    r = J("assemble_film", slug=slug); j = r.get("job") or r.get("job_id"); print("job", j); t0 = time.time()
    while j:
        q = d.call("job_status", slug=slug, job=j)
        if '"running"' not in q and '"queued"' not in q: print(q[:300].replace("\n", " ")); break
        time.sleep(5)
    print("rendered"); import subprocess   # Director's own check of a film this long never came back, so this looks itself
    out = next(Path(p) for p in ((Path(os.environ.get("DIRECTOR_PROJECTS_DIR") or (Path(R.anchor) / "Director" / "projects")) / slug / "final.mp4"), r.get("path") or r.get("file") or "") if p and Path(p).exists()); print(out, subprocess.run(["ffprobe", "-v", "error", "-show_entries", "stream=width,height,r_frame_rate:format=duration", "-of", "csv=p=0", str(out)], capture_output=True, text=True).stdout.split())
d.close()
