"""Two players in their own games fly one airship on a server elsewhere, over a slow line. Needs the vs-live repo beside this one, built, and its `game` lock.
Usage: two.py [good|rough|near] ... good: 100 ms there and back. rough: 100 to 160 ms, with lost pieces. near: no delay.
It waits while somebody plays on this PC and stops when somebody starts to: two more games would make theirs stutter."""
import ctypes, json, os, re, secrets, shutil, subprocess, sys, time, uuid
from pathlib import Path
from urllib.request import ProxyHandler, Request, build_opener
sys.path.insert(0, str(Path(__file__).resolve().parent)); sys.dont_write_bytecode = True
import server as sv
from relay import Relay
T = sv.T; LIVE = T.parents[2] / "vs-live/bin"; GAME = Path(os.environ["APPDATA"]) / "Vintagestory"; web = build_opener(ProxyHandler({}))
WHOSE = "whose" in sys.argv          # not the flight, but what belongs to one of them: a team, a boat, a real group, and a large balloon that comes to rest: two.py whose good
CLOTH = "cloth" in sys.argv          # not the flight, but a balloon that one sews and both see: two.py cloth good
LINES = dict(near=dict(delay=0, wobble=0), good=dict(delay=.045, wobble=.01), rough=dict(delay=.05, wobble=.03, stall_every=6, loss=.01))
class Mem(ctypes.Structure): _fields_ = [("l", ctypes.c_ulong), ("p", ctypes.c_ulong)] + [(n, ctypes.c_ulonglong) for n in "abcdefg"]
def free():
    m = Mem(); m.l = ctypes.sizeof(m); ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m)); return m.b / 2**30
def playing(): return "vintagestory.exe" in subprocess.run(["tasklist", "/fi", "imagename eq Vintagestory.exe", "/nh"], capture_output=True, text=True).stdout.lower()
class Busy(Exception): pass
STOP = T / "two-stop"          # make this file to end a run early
def look():
    if playing(): raise Busy()
    if STOP.exists(): STOP.unlink(); raise RuntimeError("stopped by hand")
class Player:
    def __init__(self, run, n, port, engine):
        self.name = ("robot-one", "robot-two")[n]; self.data = run / self.name; self.api_port = 47830 + 10 * n; self.secret = secrets.token_hex(16); self.seen = 0; self.done = False; self.part = (("owner", "stranger") if WHOSE else ("sewer", "onlooker") if CLOTH else ("captain", "mate"))[n]; self.shots = run / "shots"
        self.data.mkdir(parents=True); shutil.copytree(T / "mods-robot", self.data / "Mods")
        (self.data / "clientsettings.json").write_text(json.dumps(dict(stringSettings={}, intSettings=dict(viewDistance=128, maxFps=60, vsyncMode=0, screenWidth=960, screenHeight=600), boolSettings={}, floatSettings={}, stringListSettings={})))
        env = {k: v for k, v in os.environ.items() if not k.upper().startswith("VSLIVE_")}
        env.update(VSLIVE_HEADLESS="1", VSLIVE_MUTE="1", VSLIVE_SCRUB_SIGNIN="1", VSLIVE_API_PORT=str(self.api_port), VSLIVE_GAME_SECRET=self.secret, VSLIVE_LOG=str(self.data / "live.log"), VSLIVE_RUN_DIR=str(self.data / "live"), VSLIVE_DATA_PATH=str(self.data), VSLIVE_GAME_DIR=str(GAME), HULLSROBOT_PLAYER=self.name)
        st = subprocess.STARTUPINFO(); st.dwFlags |= subprocess.STARTF_USESHOWWINDOW; st.wShowWindow = 4
        self.p = subprocess.Popen([str(engine / "VsLive.Engine.exe"), "--game", str(GAME), "--dataPath", str(self.data), "--connect", f"127.0.0.1:{port}"], cwd=GAME, env=env, startupinfo=st, stdout=open(self.data / "console.txt", "wb"), stderr=subprocess.STDOUT)
    def api(self, path, body=None, raw=False):
        r = web.open(Request(f"http://127.0.0.1:{self.api_port}/{path}", None if body is None else json.dumps(body).encode(), {"Content-Type": "application/json", "X-VsLive-Secret": self.secret}), timeout=60).read(); return r if raw else json.loads(r)
    def log(self):
        f = self.data / "Logs/client-main.log"; return f.read_text("utf-8", "replace").splitlines() if f.is_file() else []
    def inworld(self):
        try: return self.api("status").get("phase") == "in world"
        except OSError: return False
    def close(self):
        try: self.api("quit", {}); self.p.wait(20)
        except Exception: pass
        if self.p.poll() is None: self.p.kill(); self.p.wait(20)
        for f in self.data.glob("clientsettings*"): f.unlink(missing_ok=True)          # the engine put a copy of the sign-in here
def fly(kind):
    run = T / f"two-{kind}-{uuid.uuid4().hex[:6]}"; (run / "shots").mkdir(parents=True); t0 = time.time(); say = lambda *a: print(f"[{time.time() - t0:4.0f}s]", *a, flush=True); say(run.name, LINES[kind])
    engine = run / "engine"; engine.mkdir()
    for f in [*LIVE.glob("VsLive.Engine.*"), *LIVE.glob("LiveCore.*")]: shutil.copy2(f, engine)
    data = run / "server"; sv.template(); sv.copy(data); env = sv.envof(data); env["HULLSROBOT_PLAYER"] = "server"; port = 47990
    s = subprocess.Popen([str(sv.EXE), "--dataPath", str(data), "--addModPath", str(T / "mods-robot"), "--ip", "127.0.0.1", "--port", str(port)], cwd=data, env=env, stdin=subprocess.PIPE, stdout=open(data / "console.txt", "wb"), stderr=subprocess.STDOUT, creationflags=subprocess.CREATE_NO_WINDOW)
    slog = lambda: (data / "Logs/server-main.log").read_text("utf-8-sig", "replace") if (data / "Logs/server-main.log").is_file() else ""
    def cmd(t): s.stdin.write((t + "\r\n").encode()); s.stdin.flush()
    def until(f, sec, what):
        end = time.time() + sec; again = 0
        while not f():
            if time.time() > end: raise TimeoutError(what)
            if time.time() > again: again = time.time() + 2; look()
            for q in crew:
                if q.p.poll() is not None: raise RuntimeError(f"{q.name} closed by itself, {q.p.returncode}")
            time.sleep(.25)
    crew = []; lines = []
    try:
        until(lambda: "Dedicated Server now running" in slog(), 90, "server start"); say("server runs")
        if gone := sv.missing(slog(), T / "mods-robot"): raise RuntimeError("a mod did not load: " + "; ".join(gone))
        for c in ("/time set 11:00", "/weather setprecip -1", "/weather acp 0", "/weather setw lightbreeze"): cmd(c)          # a storm would throw the ship against the jetty
        for n in (0, 1):
            lines.append(Relay(port + 1 + n, port, seed=n + 1, **LINES[kind])); crew.append(q := Player(run, n, port + 1 + n, engine)); until(q.inworld, 240, q.name + " joins"); say(q.name, "in world"); time.sleep(3); q.api("dialogs/close", {})
        until(lambda: slog().count("player stands on the quay") >= 2, 60, "both on the quay")
        for q in crew: q.api("viewport", {"mode": "free", "cameraMode": "firstperson"})
        time.sleep(4)
        if CLOTH: cmd("/robot fill"); time.sleep(7)
        if WHOSE: cmd("/robot whose"); time.sleep(2)
        for q in crew: q.api("command", {"text": ".hands " + q.part})
        end = time.time() + (1200 if WHOSE else 480); again = 0
        while time.time() < end and not all(q.done for q in crew):
            for q in crew:
                mine = [l for l in q.log() if "[hands]" in l]
                for l in mine[q.seen:]:
                    t = l.split("[hands] ", 1)[1]
                    if t.startswith("SHOT "): (q.shots / (t[5:].strip() + ".png")).write_bytes(q.api("screenshot?max_width=1280", raw=True))
                    else: say(f"{q.part:8}", t[:420])
                    q.done |= t.startswith("DONE")
                q.seen = len(mine)
            if time.time() > again: again = time.time() + 2; look()
            time.sleep(.1)
        for q in crew:
            if not q.done: say("FAIL timeout", q.part)
        if WHOSE:
            for l in slog().splitlines():
                if "[robot] " in l and re.search(r"\] (PASS|FAIL|DONE)", l): say("server  ", l.split("[robot] ", 1)[1][:420])
        if CLOTH or WHOSE: say("line", [dict(stalls=l.stalls, to_server=l.bytes[0], to_player=l.bytes[1]) for l in lines]); return True
        counts = [l.split("COUNT ", 1)[1] for l in slog().splitlines() if "COUNT " in l]; cargo = counts[[i for i, c in enumerate(counts) if c.startswith("6 ")][0]:] if any(c.startswith("6 ") for c in counts) else []
        say("PASS" if cargo and all(c.startswith("6 ") for c in cargo) and any(" 3 aboard" in c for c in cargo) and any("3 in chests ashore" in c for c in cargo) else "FAIL", "the server counts the cargo all along:", " | ".join(cargo or counts))
        say("line", [dict(stalls=l.stalls, to_server=l.bytes[0], to_player=l.bytes[1]) for l in lines])
    except Busy: say("somebody plays on this PC now, stopping"); return False
    except Exception as e: say("FAIL", type(e).__name__, e)
    finally:
        for q in crew: q.close()
        if s.poll() is None:
            cmd("/stop")
            try: s.wait(30)
            except subprocess.TimeoutExpired: s.kill()
        for l in lines: l.close()
        bad = {}
        for who, text in [("server", slog().splitlines())] + [(q.name, q.log()) for q in crew]:
            for l in text:
                if re.search(r"\[(Error|Fatal)\]|Exception|Rejected|overloaded", l): bad.setdefault(who + ": " + l[20:260], 0); bad[who + ": " + l[20:260]] += 1
        print("\n".join(f"{n}x {l}" for l, n in list(bad.items())[:25])); say("closed", run / "shots")
    return True
for kind in [k for k in sys.argv[1:] if k in LINES] or ["good"]:
    while True:
        while playing() or free() < 6: time.sleep(10)
        if fly(kind): break
