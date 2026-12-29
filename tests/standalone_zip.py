"""Standalone stock VintagestoryServer.exe ZIP & clean uninstall remap verification (#10).
Boots ONLY release player ZIPs (atlasphysics.zip, horizonshulls.zip, ropewerks.zip — NO Harbour/Robot/HeavyWorld dev mods),
verifies 0 mod errors/warnings, runs /atlas selftest, places mod blocks, verifies SQLite .vcdbs integrity,
then removes all mod ZIPs and boots stock vanilla VintagestoryServer.exe on a copy of the saved .vcdbs to prove uninstall remap safety."""
import json, os, re, shutil, sqlite3, subprocess, sys, time
from pathlib import Path

T = Path(__file__).resolve().parents[1] / "run/test"
EXE = Path(os.environ["APPDATA"]) / "Vintagestory/VintagestoryServer.exe"
PORT_MOD = 47981
PORT_VANILLA = 47982


def envof(data: Path):
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(("VSLIVE_", "DOTNET_STARTUP", "DOTNET_MODIF"))}
    env["APPDATA"] = env["LOCALAPPDATA"] = str(data)
    return env


def run_server(data: Path, port: int, mod_path: Path | None, cmds: list[str], wait_for: str, timeout: int):
    log = data / "Logs/server-main.log"
    if log.exists():
        log.replace(log.with_name("server-main-prev.log"))
    args = [str(EXE), "--dataPath", str(data), "--ip", "127.0.0.1", "--port", str(port)]
    if mod_path is not None:
        args += ["--addModPath", str(mod_path)]
    proc = subprocess.Popen(
        args, cwd=data, env=envof(data),
        stdin=subprocess.PIPE, stdout=open(data / "console.txt", "wb"), stderr=subprocess.STDOUT,
        creationflags=subprocess.CREATE_NO_WINDOW,
    )
    read = lambda: log.read_text("utf-8-sig", "replace") if log.is_file() else ""

    def wait(needle: str, sec: int) -> bool:
        end = time.time() + sec
        while time.time() < end:
            if needle in read():
                return True
            if proc.poll() is not None:
                return False
            time.sleep(0.25)
        return False

    ok_boot = False
    ok_done = False
    try:
        ok_boot = wait("Dedicated Server now running", 90)
        if ok_boot:
            for c in cmds:
                proc.stdin.write((c + "\r\n").encode())
                proc.stdin.flush()
                time.sleep(0.35)
            ok_done = wait(wait_for, timeout)
    finally:
        if proc.poll() is None:
            try:
                proc.stdin.write(b"/stop\r\n")
                proc.stdin.flush()
            except Exception:
                pass
            try:
                proc.wait(45)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait(10)
    return ok_boot, ok_done, proc.returncode, read()


def check_sqlite(save_dir: Path) -> tuple[bool, str]:
    dbs = list(save_dir.glob("*.vcdbs"))
    if not dbs:
        return False, "no .vcdbs file found"
    db = dbs[0]
    con = sqlite3.connect(str(db))
    try:
        res = con.execute("PRAGMA integrity_check").fetchall()
        ok = len(res) == 1 and res[0][0] == "ok"
        return ok, f"{db.name} ({db.stat().st_size // 1024} KB): {res[0][0] if res else 'empty'}"
    finally:
        con.close()


def main():
    play = T / "mods-play"
    need_zips = ["atlasphysics.zip", "horizonshulls.zip", "ropewerks.zip"]
    for z in need_zips:
        if not (play / z).is_file():
            sys.exit(f"FAIL missing {play / z}; run tests/build.py first")

    rel_mods = T / "mods-standalone-release"
    shutil.rmtree(rel_mods, ignore_errors=True)
    rel_mods.mkdir(parents=True)
    for z in need_zips:
        shutil.copy2(play / z, rel_mods / z)

    mod_data = T / "standalone-modded"
    van_data = T / "standalone-vanilla-uninstall"
    shutil.rmtree(mod_data, ignore_errors=True)
    shutil.rmtree(van_data, ignore_errors=True)
    mod_data.mkdir(parents=True)

    # Generate clean stock server config
    subprocess.run(
        [str(EXE), "--dataPath", str(mod_data), "--genconfig"],
        cwd=mod_data, env=envof(mod_data), capture_output=True, timeout=60,
        creationflags=subprocess.CREATE_NO_WINDOW, check=True,
    )
    cfg_p = mod_data / "serverconfig.json"
    cfg = json.loads(cfg_p.read_text("utf-8-sig"))
    cfg.update(VerifyPlayerAuth=False, AdvertiseServer=False, Port=PORT_MOD, Ip="127.0.0.1")
    cfg["WorldConfig"].update(WorldName="standalone-zip-check", PlayStyle="creativebuilding", WorldType="superflat")
    cfg_p.write_text(json.dumps(cfg, indent=2), "utf-8")

    # 1. Boot stock server with ONLY release player ZIPs (no Harbour, no Robot, no HeavyWorld)
    cmds = [
        "/atlas selftest",
        "/setblock horizonshulls:capstan =512000 10 =512000",
        "/setblock horizonshulls:helm-east =512001 10 =512000",
        "/setblock horizonshulls:burner =512002 10 =512000",
        "/setblock horizonshulls:berth-south =512003 10 =512000",
        "/setblock horizonshulls:beacon =512004 10 =512000",
        "/time",
    ]
    boot1, done1, rc1, log1 = run_server(mod_data, PORT_MOD, rel_mods, cmds, "Handling Console Command /time", 45)
    selftest_ok = "ATLAS_SELFTEST_PASS" in log1
    placed_count = len(re.findall(r"horizonshulls:\S+\s+\+\s+placed\.", log1))
    loaded_ok = all(m in log1.lower() for m in ("atlasphysics", "horizonshulls", "ropewerks"))
    no_dev_mods = "hullsrobot" not in log1.lower() and "hullsharbour" not in log1.lower()
    mod_errors = [
        l.strip() for l in log1.splitlines()
        if re.search(r"\[(Error|Fatal)\]|Exception|VERIFY_FAIL", l)
        or (re.search(r"\[Warning\]", l) and re.search(r"atlas|horizonshulls|ropewerks", l, re.I))
    ]
    db1_ok, db1_info = check_sqlite(mod_data / "Saves")

    # 2. Reopen modded save once more with release ZIPs to verify modded save/reopen cleanly
    boot1b, done1b, rc1b, log1b = run_server(mod_data, PORT_MOD, rel_mods, ["/atlas status", "/time"], "Handling Console Command /time", 30)
    reopen_errors = [
        l.strip() for l in log1b.splitlines()
        if re.search(r"\[(Error|Fatal)\]|Exception", l)
        or (re.search(r"\[Warning\]", l) and re.search(r"atlas|horizonshulls|ropewerks", l, re.I))
    ]

    # 3. Clean uninstall remap safety: copy saved world to vanilla server with ZERO mods installed!
    shutil.copytree(mod_data, van_data, ignore=shutil.ignore_patterns("Logs", "console.txt"))
    vcfg_p = van_data / "serverconfig.json"
    vcfg_text = vcfg_p.read_text("utf-8-sig").replace(str(mod_data).replace("\\", "\\\\"), str(van_data).replace("\\", "\\\\"))
    vcfg = json.loads(vcfg_text)
    vcfg["Port"] = PORT_VANILLA
    vcfg_p.write_text(json.dumps(vcfg, indent=2), "utf-8")

    boot2, done2, rc2, log2 = run_server(van_data, PORT_VANILLA, None, ["/time"], "Handling Console Command /time", 45)
    van_fatal = [l.strip() for l in log2.splitlines() if re.search(r"\[(Fatal)\]|Unhandled|Crash|System\.\w*Exception", l)]
    db2_ok, db2_info = check_sqlite(van_data / "Saves")

    checks = [
        ("standalone release ZIPs boot cleanly without dev mods", boot1 and done1 and rc1 == 0 and loaded_ok and no_dev_mods and not mod_errors and placed_count == 5,
         f"boot={boot1}, rc={rc1}, loaded={loaded_ok}, noDev={no_dev_mods}, placed={placed_count}/5, modErrors={len(mod_errors)}"),
        ("stock server /atlas selftest passes with release ZIPs", selftest_ok,
         f"selftest={selftest_ok}"),
        ("modded .vcdbs passes SQLite integrity_check and clean reopen", db1_ok and boot1b and done1b and rc1b == 0 and not reopen_errors,
         f"{db1_info}, reopenBoot={boot1b}, rc={rc1b}, reopenErrors={len(reopen_errors)}"),
        ("vanilla uninstall remap boots save cleanly with zero crashes and intact .vcdbs", boot2 and done2 and rc2 == 0 and not van_fatal and db2_ok,
         f"boot={boot2}, rc={rc2}, fatal={len(van_fatal)}, {db2_info}"),
    ]

    all_ok = True
    for name, ok, detail in checks:
        print(f"{'PASS' if ok else 'FAIL'} {name}: {detail}")
        if not ok:
            all_ok = False
    if mod_errors:
        print("MOD ERRORS:", "\n  ".join(mod_errors[:10]))
    if reopen_errors:
        print("REOPEN ERRORS:", "\n  ".join(reopen_errors[:10]))
    if van_fatal:
        print("VANILLA FATAL:", "\n  ".join(van_fatal[:10]))
    sys.exit(0 if all_ok else 1)


if __name__ == "__main__":
    main()
