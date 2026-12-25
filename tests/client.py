"""Let the player robot play in the real client (headless dev editor) with the same zips the test world uses. Needs the vs-live repo beside this one. Usage: client.py sail show build"""
import importlib.util, json, os, re, sys, time, uuid, shutil
from pathlib import Path
REPO = Path(__file__).resolve().parents[1]; T = REPO / "run/test"; MODS = REPO.parent; ROOT = MODS / "vs-live"
os.environ["VSLIVE_API_PORT"] = "47810"; sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "scripts/harness/hotload8"))
import test as h
spec = importlib.util.spec_from_file_location("cb1", ROOT / "scripts/harness/crossbow1/test.py"); cb1 = importlib.util.module_from_spec(spec); spec.loader.exec_module(cb1)
assert not h.repo_processes("VsLive.Editor", "VsLive.Engine"), "dev editor already running"
part = sys.argv[1]; tag = uuid.uuid4().hex[:6]; run = T / f"client-{part}-{tag}"; (run / "data").mkdir(parents=True); shots = run / "shots"; shots.mkdir()
shutil.copytree(T / "mods-robot", run / "data/Mods")
blank = run / "blank"; (blank / "assets/hullsblank/lang").mkdir(parents=True); (blank / "assets/hullsblank/lang/en.json").write_text("{}")
(blank / "modinfo.json").write_text(json.dumps(dict(type="content", modid="hullsblank", name="Blank", version="0.0.1", dependencies={"game": "1.22.0"})))
env = os.environ.copy()
env.update(VSLIVE_DATA_PATH=str(run / "data"), VSLIVE_PREFS_PATH=str(run / "prefs.json"), VSLIVE_MCP_AGENTS_PATH=str(run / "agents.json"), VSLIVE_LAYOUT_PROFILE="hulls-" + tag, VSLIVE_MUTE="1", VSLIVE_HEADLESS="1", VSLIVE_SCRUB_SIGNIN="1")
for k in ("VSLIVE_TEST_WORLD", "VSLIVE_MCP_TOKEN"): env.pop(k, None)
for k in ("VSLIVE_DATA_PATH", "VSLIVE_PREFS_PATH", "VSLIVE_MCP_AGENTS_PATH"): os.environ[k] = env[k]
world = "atlas-ship-test-" + tag; log = run / "data/Logs/client-main.log"; t0 = time.time()
say = lambda *a: print(f"[{time.time() - t0:4.0f}s]", *a, flush=True)
ed = cb1.launch_editor(world, blank, env, play=True)
try:
    h.ready(world); say("in world")
    for c in ("/gamemode creative", "/time set 11:00", "/weather setprecip -1"): h.api("command", {"text": c})
    h.api("viewport", {"mode": "free", "cameraMode": "firstperson"}); time.sleep(4)
    seen = 0
    for part in sys.argv[1:]:
        if part == "build": h.api("command", {"text": "/robot raft"}); time.sleep(4)
        if part == "zoo": h.api("command", {"text": "/robot zoo"})
        if part in ("work", "door"): h.api("command", {"text": "/robot deck"})
        if part == "show": h.api("command", {"text": "/robot show"})
        h.api("command", {"text": ".hands " + part}); say("----", part); end = time.time() + 230; done = False
        while time.time() < end and not done:
            lines = [l for l in log.read_text("utf-8", "replace").splitlines() if "[hands]" in l]
            for l in lines[seen:]:
                t = l.split("[hands] ", 1)[1]
                if t.startswith("SHOT "): cb1.save_shot_fast(shots / (t[5:].strip() + ".png"))
                else: say(t[:300])
                done |= t.startswith("DONE")
            seen = len(lines); time.sleep(.1)
            if (run / "data/Logs/client-crash.log").exists(): say("FAIL the game crashed"); break
        if not done: say("TIMEOUT")
    say("failures", str(h.api("failures").get("last"))[:300])
finally:
    cb1.stop_and_close_editor(ed.pid); say("closed", h.repo_processes("VsLive.Editor", "VsLive.Engine"))
    for n in ("clientsettings.json", "clientsettings.json.bkp", "clientsettings.bkp"): (run / "data" / n).unlink(missing_ok=True)   # my copies hold sign-in data
    errs = {l[20:260] for f in ("client-main.log", "server-main.log") for l in (run / "data/Logs" / f).read_text("utf-8", "replace").splitlines() if re.search(r"\[(Error|Fatal)\]|horizonshulls.*(missing|not found|could not)", l, re.I)}
    print("\n".join(sorted(errs)[:12])); print(shots)
