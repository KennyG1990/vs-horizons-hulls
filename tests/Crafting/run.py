"""Tries every recipe of the ship and rope mods on a stock game server, in a fresh world. Usage: python tests/Crafting/run.py [ship mod folder] [rope mod folder]
Takes the built mods from run/test/mods-robot and puts the assets of this checkout, or of the two folders named, into copies of them. Everything lands in run/craft."""
import json, os, re, shutil, subprocess, sys, time, zipfile
from pathlib import Path
T = Path(__file__).resolve().parent; REPO = T.parents[1]; W = REPO / "run/craft"; BUILT = REPO / "run/test/mods-robot"; G = Path(os.environ["APPDATA"]) / "Vintagestory"; PORT = int(os.environ.get("PORT", 47990))
SHIP = Path(sys.argv[1]) if len(sys.argv) > 1 else REPO / "HorizonsHulls"; ROPES = Path(sys.argv[2]) if len(sys.argv) > 2 else Path(os.environ.get("ROPEWERKS", REPO.parent / "vs-ropewerks")) / "RopeWerks"; MODS = W / "mods"
def build(ref):
    d = W / "obj"; d.mkdir(parents=True, exist_ok=True); refs = [G / f"{n}.dll" for n in ("VintagestoryAPI", "VintagestoryLib")] + [G / "Mods/VSSurvivalMod.dll", G / "Mods/VSEssentials.dll", G / "Lib/0Harmony.dll", G / "Lib/Newtonsoft.Json.dll", G / "Lib/protobuf-net.dll", ref, ref.with_name("AtlasCore.dll")]
    (d / "HullsCrafting.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><AssemblyName>HullsCrafting</AssemblyName><EnableDefaultCompileItems>false</EnableDefaultCompileItems><AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath><GenerateDependencyFile>false</GenerateDependencyFile></PropertyGroup><ItemGroup><Compile Include="{T / "src"}\\**\\*.cs" />{"".join(f'<Reference Include="{r}" Private="false" />' for r in refs)}</ItemGroup></Project>''', "utf-8")
    r = subprocess.run(["dotnet", "build", str(d), "-c", "Release", "-o", str(W / "out"), "--nologo", "-v", "q", "-p:UseSharedCompilation=false", "-nodeReuse:false"], capture_output=True, text=True)
    if r.returncode: sys.exit("\n".join(sorted({l.strip()[:300] for l in r.stdout.splitlines() if "error" in l})))
def pack(name, root):
    """The built mod with the assets from here."""
    if not (root / "assets").is_dir(): sys.exit(f"no assets in {root}")
    with zipfile.ZipFile(BUILT / name) as old, zipfile.ZipFile(MODS / name, "w", zipfile.ZIP_DEFLATED) as new:
        for i in old.namelist():
            if not i.startswith("assets/"): new.writestr(i, old.read(i))
        for f in (root / "assets").rglob("*"):
            if f.is_file(): new.write(f, f.relative_to(root).as_posix())
def server():
    data = W / "server"; shutil.rmtree(data, ignore_errors=True); data.mkdir(parents=True); exe = str(G / "VintagestoryServer.exe")
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(("VSLIVE_", "DOTNET_STARTUP", "DOTNET_MODIF"))}; env["APPDATA"] = env["LOCALAPPDATA"] = str(data)
    subprocess.run([exe, "--dataPath", str(data), "--genconfig"], cwd=data, env=env, capture_output=True, timeout=90, creationflags=subprocess.CREATE_NO_WINDOW, check=True)
    p = data / "serverconfig.json"; c = json.loads(p.read_text("utf-8-sig")); c.update(VerifyPlayerAuth=False, AdvertiseServer=False, Port=PORT, Ip="127.0.0.1"); c["WorldConfig"].update(WorldName="crafting-check", PlayStyle="surviveandbuild", WorldType="superflat"); p.write_text(json.dumps(c, indent=2), "utf-8")
    log = data / "Logs/server-main.log"; read = lambda: log.read_text("utf-8-sig", "replace") if log.is_file() else ""
    s = subprocess.Popen([exe, "--dataPath", str(data), "--addModPath", str(MODS), "--ip", "127.0.0.1", "--port", str(PORT)], cwd=data, env=env, stdin=subprocess.PIPE, stdout=open(data / "console.txt", "wb"), stderr=subprocess.STDOUT, creationflags=subprocess.CREATE_NO_WINDOW)
    print("server process", s.pid, flush=True); end = time.time() + 420; ok = False
    try:
        while time.time() < end and s.poll() is None and not ok: time.sleep(.5); ok = "[crafting] DONE" in read()
    finally:
        if s.poll() is None:
            s.stdin.write(b"/stop\r\n"); s.stdin.flush()
            try: s.wait(60)
            except subprocess.TimeoutExpired: s.kill()
    return ok, read(), s.returncode
MODS.mkdir(parents=True, exist_ok=True)
for f in MODS.glob("*"): f.unlink()
shutil.copy(BUILT / "atlasphysics.zip", MODS); pack("horizonshulls.zip", SHIP); pack("ropewerks.zip", ROPES)
with zipfile.ZipFile(BUILT / "ropewerks.zip") as z: (W / "ref").mkdir(exist_ok=True); z.extract("RopeWerks.dll", W / "ref")
with zipfile.ZipFile(BUILT / "atlasphysics.zip") as z: z.extract("AtlasCore.dll", W / "ref")
build(W / "ref/RopeWerks.dll")
with zipfile.ZipFile(MODS / "hullscrafting.zip", "w") as z: z.write(W / "out/HullsCrafting.dll", "HullsCrafting.dll"); z.write(T / "modinfo.json", "modinfo.json")
ok, log, code = server(); lines = log.splitlines(); said = [l.split("[crafting] ", 1)[1] for l in lines if "[crafting] " in l]
trouble = [l[:400] for l in lines if re.search(r"\[(Error|Fatal|Warning)\]", l)]; mine = [l for l in trouble if re.search("horizonshulls|ropewerks|hullscrafting|atlasphysics", l, re.I)]
(W / ("result.txt" if len(sys.argv) == 1 else "result-other.txt")).write_text("\n".join(said + ["", f"server ended with {code}", f"warnings and errors in the log: {len(trouble)}, about our mods: {len(mine)}"] + trouble), "utf-8")
print("\n".join(l for l in said if not l.startswith("PASS"))); print(f"finished {ok}, server ended with {code}. Warnings and errors: {len(trouble)}, about our mods: {len(mine)}"); print("\n".join(mine[:20]))
sys.exit(0 if ok and not mine and not any(l.startswith("FAIL") for l in said) else 1)
