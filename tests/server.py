"""Run robot parts on stock 1.22.7 dedicated servers, in parallel. Build first. Usage: server.py a b c d, or no letters for all.
A part with @ and a number runs with that many degrees outside, for example w@-20; without it is 20. Parts q and ovc measure cost, so run them alone. N sets how many servers run at once (4), PORT the first port, for a second run beside it."""
import json, os, re, shutil, socket, subprocess, sys, time
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from loaded import missing
T = Path(__file__).resolve().parents[1] / "run/test"; EXE = Path(os.environ["APPDATA"]) / "Vintagestory/VintagestoryServer.exe"
LOST = []          # a mod that did not load: from then on no part begins any more, because it would check a world without it
def once(data, port, env, cmds, done, sec, out):
    if LOST: return
    log = data / "Logs/server-main.log"; read = lambda: log.read_text("utf-8-sig", "replace") if log.is_file() else ""
    if log.exists(): log.replace(log.with_name("server-main-before.log"))
    s = subprocess.Popen([str(EXE), "--dataPath", str(data), "--addModPath", str(T / "mods-robot"), "--ip", "127.0.0.1", "--port", str(port)], cwd=data, env=env, stdin=subprocess.PIPE, stdout=open(data / "console.txt", "wb"), stderr=subprocess.STDOUT, creationflags=subprocess.CREATE_NO_WINDOW)
    def wait(t, n):
        end = time.time() + n
        while time.time() < end:
            if t in read(): return True
            if s.poll() is not None: out.append(f"FAIL server exited {s.returncode}"); return False
            time.sleep(.25)
        out.append("FAIL timeout waiting for " + t); return False
    def cmd(t): s.stdin.write((t + "\r\n").encode()); s.stdin.flush()
    try:
        if wait("Dedicated Server now running", 180):
            if gone := missing(read(), T / "mods-robot"): LOST[:] = gone; out.append("FAIL a mod did not load, nothing was checked: " + "; ".join(gone))
            else:
                for c in cmds: cmd(c)
                wait(done, sec)
    finally:
        if s.poll() is None:
            cmd("/stop")
            try: s.wait(30)
            except subprocess.TimeoutExpired: s.kill()
    out += [l[20:700] for l in read().splitlines() if re.search(r"\[robot\] |SELFTEST|selftest|VERIFY_FAIL|\[(Error|Fatal|Warning)\]|Exception", l) and "DONE" not in l]
def fresh(data, port):
    """An untouched new world, before any harbour is built. Made once, then copied."""
    env = envof(data); data.mkdir()
    subprocess.run([str(EXE), "--dataPath", str(data), "--genconfig"], cwd=data, env=env, capture_output=True, timeout=60, creationflags=subprocess.CREATE_NO_WINDOW, check=True)
    p = data / "serverconfig.json"; c = json.loads(p.read_text("utf-8-sig")); c.update(VerifyPlayerAuth=False, AdvertiseServer=False, Port=port, Ip="127.0.0.1"); c["WorldConfig"].update(WorldName="atlas-ship-test", PlayStyle="creativebuilding", WorldType="superflat"); p.write_text(json.dumps(c, indent=2), "utf-8")
def envof(data):
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(("VSLIVE_", "DOTNET_STARTUP", "DOTNET_MODIF"))}; env["APPDATA"] = env["LOCALAPPDATA"] = str(data); return env
def free(port):
    """Whether nobody listens there. A server that finds its port taken ends at once and says nothing about why."""
    with socket.socket() as s:
        try: s.bind(("127.0.0.1", port)); return True
        except OSError: return False
def ports(first):
    while True:
        if free(first): yield first
        first += 1
def go(part, port):
    if LOST: return f"=== {part} not run"
    data = T / ("server-" + part); out = []; t0 = time.time(); name = part
    env = envof(data); copy(data); part, _, degrees = part.partition("@")
    if degrees: env["HULLSROBOT_CELSIUS"] = degrees
    once(data, port, env, (["/atlas selftest"] if part == "a" else []) + ["/robot " + part], "[robot] DONE", 280, out)
    if part == "k": once(data, port, env, ["/robot aloft"], "[robot] DONE", 40, out)
    if part == "dr5": once(data, port, env, ["/robot dr5b"], "[robot] DONE", 40, out)
    if part == "dr11": once(data, port, env, ["/robot dr11b"], "[robot] DONE", 180, out)
    if part == "zp": once(data, port, env, ["/robot zpb"], "[robot] DONE", 120, out)
    if part == "bhr": once(data, port, env, ["/robot bhrb"], "[robot] DONE", 80, out)
    if part == "noroper": once(data, port, env, ["/robot noroperb"], "[robot] DONE", 80, out)
    if part == "wtr": once(data, port, env, ["/robot wtrb"], "[robot] DONE", 80, out)
    if part == "mbr": once(data, port, env, ["/robot mbrb"], "[robot] DONE", 100, out)
    if part == "ancr": once(data, port, env, ["/robot ancrb"], "[robot] DONE", 80, out)
    if part == "lftr": once(data, port, env, ["/robot lftrb"], "[robot] DONE", 80, out)
    if part == "spnr": once(data, port, env, ["/robot spnrb"], "[robot] DONE", 80, out)
    if part == "hzpr": once(data, port, env, ["/robot hzprb"], "[robot] DONE", 80, out)
    if part == "btkr": once(data, port, env, ["/robot btkrb"], "[robot] DONE", 80, out)
    if part == "wngr": once(data, port, env, ["/robot wngrb"], "[robot] DONE", 80, out)
    if part == "subr": once(data, port, env, ["/robot subrb"], "[robot] DONE", 80, out)
    if part == "ownr": once(data, port, env, ["/robot ownrb"], "[robot] DONE", 80, out)
    if part == "dftr": once(data, port, env, ["/robot dftrb"], "[robot] DONE", 80, out)
    if part == "cgor": once(data, port, env, ["/robot cgorb"], "[robot] DONE", 80, out)
    if part == "dstr": once(data, port, env, ["/robot dstrb"], "[robot] DONE", 200, out)
    if part == "voyr": once(data, port, env, ["/robot voyrb"], "[robot] DONE", 160, out)
    if part == "brchr": once(data, port, env, ["/robot brchrb"], "[robot] DONE", 80, out)
    if part == "hlr": once(data, port, env, ["/robot hlrb"], "[robot] DONE", 80, out)
    if part == "impr": once(data, port, env, ["/robot imprb"], "[robot] DONE", 60, out)
    if part == "rb": once(data, port, env, ["/robot rbb"], "[robot] DONE", 40, out)
    if part == "t": once(data, port, env, ["/robot aboard"], "[robot] DONE", 40, out)
    if part == "d": once(data, port, env, ["/robot restart"], "[robot] DONE", 40, out)
    return f"=== {name} {time.time() - t0:.0f}s\n" + "\n".join(dict.fromkeys(out))
TEMPLATE = T / "server-template"
def template():
    if (TEMPLATE / "ready").exists(): return
    if TEMPLATE.exists(): shutil.rmtree(TEMPLATE)
    fresh(TEMPLATE, 47940); once(TEMPLATE, 47940, envof(TEMPLATE), ["/time"], "Handling Console Command /time", 20, [])
    if LOST: sys.exit("FAIL a mod did not load, nothing was checked: " + "; ".join(LOST))
    (TEMPLATE / "ready").write_text("1")
def copy(data):
    if data.exists(): shutil.rmtree(data)
    shutil.copytree(TEMPLATE, data, ignore=shutil.ignore_patterns("Logs"))
    p = data / "serverconfig.json"; p.write_text(p.read_text("utf-8-sig").replace(str(TEMPLATE).replace("\\", "\\\\"), str(data).replace("\\", "\\\\")), "utf-8")
if __name__ == "__main__":
    template(); parts = sys.argv[1:] or [*"abcdefghijklmnoprstuvw", "w1", "y0", "y1", "y2", "z0", "z1", "z2", "z3", "z4", "z5", "z6", "z7", "z8", "z9", "z10", "hvh", "zp", "bh", "bhr", "norope", "noroper", "wt", "wtr", "mb", "mbr", "anc", "ancr", "lft", "lftr", "snk", "snc", "vsl", "frt", "own", "ownh", "ownv", "ownr", "spn", "spnr", "hzp", "hzpr", "btk", "btkr", "wv", "wng", "wngr", "sub", "subr", "dft", "dftr", "alm", "bcn", "sew", "ra", "rb", "rc", "rd", "re", "rg", "rh", "ri", "rk", "wn", "wr", "wa", "mh", "ml", "bl", "al", "kg", "co", "ov", "ovr", "ovw", "ovb", "ovc", "cgo", "cgor", "voy", "voyr", "base10k", "lb", "brch", "brchr", "hl", "hlb", "hlp", "hlr", "hls", "lin", "lif", "bhg", "dst", "dsn", "dstr", "vw", "wf", "impr", "dr1", "dr2", "dr3", "dr4", "dr5", "dr6", "dr10", "dr11", "na", "nb", "nc", "nd", "ne", "pl", "gr",
        "crewkg", "hullshape", "cl", "cvs", "chute", "ws", "rm", "pk", "rn", "cv", "ad", "dr7", "dr9", "hb", "hub", "hub2", "hub3", "hub4", "hub5", "wing1", "wing2", "agl", "rl", "nd2", "land", "big3"]
    # Left out: trees and buildings (tr, bld and the like), which Heavy World runs for itself, slides (sl), whose rules are all in Heavy World, who may coil up a rope and how a winch turns (rf, rj), which RopeWerks checks for itself, dr0 for the old hinge, big1 and big2, which big3 covers, light rafts (crk), which jump until vs-atlas-core#216 is mended, and parts that only measure or show.
    free_ports = ports(int(os.environ.get("PORT", 47941))); alone = [p for p in parts if p in ("q", "ovc")]          # they measure cost: beside three other servers they measure those as well
    with ThreadPoolExecutor(int(os.environ.get("N", 4))) as ex:
        for f in as_completed([ex.submit(go, p, at) for p, at in zip([p for p in parts if p not in alone], free_ports)]): print(f.result(), flush=True)
    for p in alone: print(go(p, next(free_ports)), flush=True)
    if LOST: sys.exit("FAIL a mod did not load, the run was ended: " + "; ".join(LOST))
