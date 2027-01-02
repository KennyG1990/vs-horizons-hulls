"""Compile Atlas Core, Horizons & Hulls, the harbour world and the test robot, and zip them into run/test.
mods-play is the set for playing, mods-robot adds the robot. Atlas Core is taken from the vs-atlas-core folder beside this one, or from ATLAS_CORE."""
import json, os, shutil, subprocess, sys, zipfile
from pathlib import Path
T = Path(__file__).resolve().parent; REPO = T.parent; W = REPO / "run/test"; O = W / "out"; G = Path(os.environ["APPDATA"]) / "Vintagestory"
ATLAS = Path(os.environ.get("ATLAS_CORE", REPO.parent / "vs-atlas-core")) / "AtlasCore"
need = json.loads((REPO / "HorizonsHulls/modinfo.json").read_text("utf-8"))["dependencies"]["atlasphysics"]
have = json.loads((ATLAS / "modinfo.json").read_text("utf-8"))["version"]
def age(v): n, _, pre = v.partition("-"); return [int(x) for x in n.split(".")], not pre, [int(x) if x.isdigit() else 0 for x in pre.split(".")]          # a release is newer than its candidates
if age(have) < age(need): sys.exit(f"error: Horizons & Hulls needs Atlas Core {need} or newer, but {ATLAS} is {have}. Check out the right branch there or set ATLAS_CORE.")
GAME = [G / "VintagestoryAPI.dll", G / "Lib/protobuf-net.dll", G / "Lib/cairo-sharp.dll", G / "Mods/VSSurvivalMod.dll"]
HARMONY = G / "Lib/0Harmony.dll"
def ver(root):
    raw = json.loads((root / "modinfo.json").read_text("utf-8"))["version"]
    parts = (raw.partition("-")[0].split(".") + ["0", "0", "0", "0"])[:4]
    return ".".join(parts), raw
PUBLISHED = dict(AtlasCore="1.0.0.0", HeavyWorld="1.0.0.0")          # as their releases carry it. A mod built against the release asks for that number, and the game takes a higher one for a lower one, never the other way round
ONLY = {n for n in os.environ.get("ONLY", "").split(",") if n}          # with ONLY=HeavyWorld,Robot everything else stays as it was built last time
def proj(name, src, refs, root):
    if ONLY and name not in ONLY and (O / name / f"{name}.dll").exists(): return O / name / f"{name}.dll"
    d = W / "obj" / name; d.mkdir(parents=True, exist_ok=True)
    asm_v, info_v = ver(root); asm_v = PUBLISHED.get(name, asm_v)
    (d / f"{name}.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks><AssemblyName>{name}</AssemblyName><AssemblyVersion>{asm_v}</AssemblyVersion><FileVersion>{asm_v}</FileVersion><InformationalVersion>{info_v}</InformationalVersion><IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems><AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath><GenerateDependencyFile>false</GenerateDependencyFile><DebugType>none</DebugType></PropertyGroup><ItemGroup><Compile Include="{src}\\**\\*.cs" />{"".join(f'<Reference Include="{r}" Private="false" />' for r in refs)}</ItemGroup></Project>''', "utf-8")
    r = subprocess.run(["dotnet", "build", str(d), "-c", "Release", "-o", str(O / name), "--nologo", "-v", "q", "-p:UseSharedCompilation=false", "-nodeReuse:false"], capture_output=True, text=True)
    if r.returncode: sys.exit("\n".join(sorted({l.strip()[:300] for l in r.stdout.splitlines() if "error" in l})))
    return O / name / f"{name}.dll"
atlas = proj("AtlasCore", ATLAS / "src", GAME[:2] + [GAME[3], G / "VintagestoryLib.dll", G / "Mods/VSEssentials.dll", HARMONY] + [G / f"Lib/{n}.dll" for n in ("Newtonsoft.Json", "OpenTK.Mathematics", "OpenTK.Graphics")], ATLAS)
ROPES = Path(os.environ.get("ROPEWERKS", REPO.parent / "vs-ropewerks")) / "RopeWerks"          # goes along when it is there
ropes = proj("RopeWerks", ROPES / "src", GAME + [G / "Mods/VSEssentials.dll", atlas], ROPES) if ROPES.exists() else None
WORLD = next((p for p in (Path(os.environ["HEAVY_WORLD"]) if "HEAVY_WORLD" in os.environ else None, ATLAS.parent / "HeavyWorld", REPO.parent / "vs-heavy-world") if p and p.exists()), None)          # so does this one (in-tree or extracted repo)
world = proj("HeavyWorld", WORLD / "src", GAME + [atlas, HARMONY, G / "VintagestoryLib.dll", G / "Mods/VSEssentials.dll", G / "Lib/Newtonsoft.Json.dll"], WORLD) if WORLD else None
hulls = proj("HorizonsHulls", REPO / "HorizonsHulls/src", GAME + [atlas], REPO / "HorizonsHulls")
harbour = proj("Harbour", T / "Harbour/src", GAME + [atlas, hulls], T / "Harbour")
robot = proj("Robot", T / "Robot/src", GAME + [atlas, hulls, harbour, *([ropes] if ropes else []), *([world] if world else []), HARMONY, G / "VintagestoryLib.dll", G / "Mods/VSEssentials.dll", G / "Lib/OpenTK.Graphics.dll", G / "Lib/OpenTK.Mathematics.dll"], T / "Robot")
def pack(dest, name, root, dll):
    with zipfile.ZipFile(dest / name, "w", zipfile.ZIP_DEFLATED) as z:
        z.write(dll, dll.name); z.write(root / "modinfo.json", "modinfo.json")
        icon = root / "modicon.png" if (root / "modicon.png").exists() else REPO / "HorizonsHulls/modicon.png"; z.write(icon, "modicon.png")
        z.write(next(p for p in (root.parent / "LICENSE", REPO / "LICENSE") if p.exists()), "LICENSE.txt")
        for f in (root / "assets").rglob("*") if (root / "assets").exists() else []:
            if f.is_file(): z.write(f, f.relative_to(root).as_posix())
for kind in ("play", "robot"):
    d = W / ("mods-" + kind); shutil.rmtree(d, ignore_errors=True); d.mkdir()
    pack(d, "atlasphysics.zip", ATLAS, atlas); pack(d, "horizonshulls.zip", REPO / "HorizonsHulls", hulls); pack(d, "hullsharbour.zip", T / "Harbour", harbour)
    if ropes: pack(d, "ropewerks.zip", ROPES, ropes)
    if world: pack(d, "heavyworld.zip", WORLD, world)
    if kind == "robot": pack(d, "hullsrobot.zip", T / "Robot", robot)
print("built")
