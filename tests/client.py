"""Let the player robot play in the real client (headless dev editor) with the same zips the test world uses. Needs the vs-live repo beside this one. Usage: client.py sail show build"""
import importlib.util, json, os, re, subprocess, sys, time, uuid, shutil
from pathlib import Path
REPO = Path(__file__).resolve().parents[1]; T = REPO / "run/test"; MODS = REPO.parent; ROOT = MODS / "vs-live"
os.environ["VSLIVE_API_PORT"] = os.environ.get("CLIENT_PORT", "47810"); sys.dont_write_bytecode = True
# The editor listens one port above the game. With an odd one it asks with the wrong key and waits until its time is up.
if int(os.environ["VSLIVE_API_PORT"]) % 2: sys.exit("CLIENT_PORT has to be even, the editor takes the one above it")
sys.path.insert(0, str(ROOT / "scripts/harness/hotload8"))
import test as h
spec = importlib.util.spec_from_file_location("cb1", ROOT / "scripts/harness/crossbow1/test.py"); cb1 = importlib.util.module_from_spec(spec); spec.loader.exec_module(cb1)
assert not h.repo_processes("VsLive.Editor", "VsLive.Engine"), "dev editor already running"
def shot(to):
    """A busy computer may not draw a picture in time. That is no reason to end the run."""
    for i in range(4):
        try: return cb1.save_shot_fast(to)
        except Exception as e: why = e; time.sleep(2)
    print(f"NO PICTURE {to.name}: {why}", flush=True)


def end_all(editor, name):
    """Ends the editor started here and the game under it: an ended editor leaves its game behind, and that blocks the next run."""
    if editor and editor.poll() is None: subprocess.run(["taskkill", "/T", "/F", "/PID", str(editor.pid)], capture_output=True)
    mine = f"$_.CommandLine -like '*{name}*'" + (f" -or $_.ParentProcessId -eq {editor.pid}" if editor else "")
    ask = "Get-CimInstance Win32_Process | Where-Object { $_.Name -like 'VsLive.E*' -and (" + mine + ") } | ForEach-Object { taskkill /T /F /PID $_.ProcessId }"
    print(subprocess.run(["powershell", "-NoProfile", "-Command", ask], capture_output=True, text=True).stdout, flush=True)
def forget_signin(data):
    """The copies in a run's folder hold sign-in data."""
    for n in ("clientsettings.json", "clientsettings.json.bkp", "clientsettings.bkp"):
        for i in range(10):
            try: (data / n).unlink(missing_ok=True); break
            except PermissionError: time.sleep(.5)          # a game that was just ended may hold it for a moment
        else: print("FAIL sign-in data left in", data / n, flush=True)


part = sys.argv[1]; tag = uuid.uuid4().hex[:6]; run = T / f"client-{part}-{tag}"; (run / "data").mkdir(parents=True); shots = run / "shots"; shots.mkdir()
shutil.copytree(T / "mods-robot", run / "data/Mods")
blank = run / "blank"; (blank / "assets/hullsblank/lang").mkdir(parents=True); (blank / "assets/hullsblank/lang/en.json").write_text("{}")
(blank / "modinfo.json").write_text(json.dumps(dict(type="content", modid="hullsblank", name="Blank", version="0.0.1", dependencies={"game": "1.22.0"})))
env = os.environ.copy()
env.update(VSLIVE_DATA_PATH=str(run / "data"), VSLIVE_PREFS_PATH=str(run / "prefs.json"), VSLIVE_MCP_AGENTS_PATH=str(run / "agents.json"), VSLIVE_LAYOUT_PROFILE="hulls-" + tag, VSLIVE_MUTE="1", VSLIVE_HEADLESS="1", VSLIVE_SCRUB_SIGNIN="1")
for k in ("VSLIVE_TEST_WORLD", "VSLIVE_MCP_TOKEN"): env.pop(k, None)
for k in ("VSLIVE_DATA_PATH", "VSLIVE_PREFS_PATH", "VSLIVE_MCP_AGENTS_PATH"): os.environ[k] = env[k]
world = os.environ.get("WORLD", "atlas-ship-test") + "-" + tag; log = run / "data/Logs/client-main.log"; t0 = time.time()
good = bad = 0
def say(*a):
    """What counts as a failure is counted here, wherever it is said."""
    global good, bad
    text = " ".join(str(x) for x in a); good += text.startswith("PASS"); bad += text.startswith(("FAIL", "TIMEOUT")); print(f"[{time.time() - t0:4.0f}s]", text, flush=True)
if "keeps" in sys.argv[1:]:
    # Heavy World takes a ship that lies in the water for a house without ground as soon as somebody puts a block on her. That is its own finding; here the ship is played.
    (run / "data/ModConfig").mkdir(exist_ok=True); (run / "data/ModConfig/heavyworld.json").write_text(json.dumps(dict(Buildings=False))); say("Heavy World's rule for buildings is off in this world")
if os.environ.get("FILM_SEED"): env.update(FILM_TO=str(run / "film"), VSLIVE_PLAYSTYLE="surviveandbuild")          # a survival world; the robot mod sets its seed
ed = None
try:
    if os.environ.get("SIZE"):
        # a larger window, for pictures and film
        wide, high = os.environ["SIZE"].split("x"); start = subprocess.STARTUPINFO(); start.dwFlags |= subprocess.STARTF_USESHOWWINDOW; start.wShowWindow = 4
        ed = subprocess.Popen([str(ROOT / "bin/VsLive.Editor.exe"), "--headless", "--play", "--width", wide, "--height", high, "--api-port", str(h.G), "--world", world, "--mod", str(blank)], cwd=ROOT, env=env, startupinfo=start)
        h.wait(lambda: h.editor("state").get("pid") == ed.pid, 300)          # a busy computer needs its time
    else: ed = cb1.launch_editor(world, blank, env, play=True)
except BaseException:
    print("FAIL the editor did not answer, its exit code:", ed.poll() if ed else "not known", flush=True); end_all(ed, run.name); forget_signin(run / "data"); raise
try:
    h.ready(world); say("in world")
    for c in ("/gamemode creative", "/time set 11:00", "/weather setprecip -1", "/weather acp 0", "/weather setw lightbreeze"): h.api("command", {"text": c})
    h.api("viewport", {"mode": "free", "cameraMode": "firstperson"}); time.sleep(4)
    seen = 0
    for part in sys.argv[1:]:
        if part == "build": h.api("command", {"text": "/robot raft"}); time.sleep(4)
        if part in ("zoo", "whirl", "cloth", "fill", "hang"): h.api("command", {"text": "/robot " + part})
        if part in ("work", "door"): h.api("command", {"text": "/robot deck"})
        if part in ("ropes", "rappel", "crew"): h.api("command", {"text": "/robot " + dict(ropes="tower", rappel="park", crew="crew")[part]})
        if part == "show": h.api("command", {"text": "/robot show"})
        if part == "tour": h.api("command", {"text": "/robot tour"})
        h.api("command", {"text": ".hands " + part}); say("----", part); end = time.time() + (3000 if part == "film" else 1300 if part in ("gauges", "sizes", "smooth", "guide", "dest") else 900 if part == "keeps" else 420 if part in ("ropes", "rappel", "fill") else 230); done = False
        while time.time() < end and not done:
            lines = [l for l in log.read_text("utf-8", "replace").splitlines() if "[hands]" in l]
            for l in lines[seen:]:
                t = l.split("[hands] ", 1)[1]
                if t.startswith("SHOT "): shot(shots / (t[5:].strip() + ".png"))
                else: say(t[:300])
                if t.startswith("FAIL"): shot(shots / f"fail-{bad}.png")          # as it looks at that moment
                done |= t.startswith("DONE")
            seen = len(lines); time.sleep(.1)
            if (run / "data/Logs/client-crash.log").exists(): say("FAIL the game crashed"); break
        if not done: say("TIMEOUT")
    say("what the game itself calls failures:", str(h.api("failures").get("last"))[:300])
finally:
    try: cb1.stop_and_close_editor(ed.pid); say("closed", h.repo_processes("VsLive.Editor", "VsLive.Engine"))
    except Exception as e:
        # A game that hangs while it closes is a finding, and it must not stay behind and block the next run. Only the one started here is ended.
        say("FAIL the game did not close by itself:", e)
        end_all(ed, run.name)
    forget_signin(run / "data")
    errs = {l[20:260] for f in ("client-main.log", "server-main.log") for l in (run / "data/Logs" / f).read_text("utf-8", "replace").splitlines() if re.search(r"\[(Error|Fatal)\]|horizonshulls.*(missing|not found|could not)", l, re.I)}
    print("\n".join(sorted(errs)[:12])); print(shots); print(f"{good} PASS, {bad} FAIL", flush=True)
sys.exit(1 if bad else 0)
