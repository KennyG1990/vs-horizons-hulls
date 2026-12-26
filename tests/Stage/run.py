"""Draws the ship overview without the game: the mod's own window, the game's own window elements and its own shader, on a stand-in for everything else, in a window nobody sees.
Checks where things land, and leaves pictures in run/stage. Build first (tests/build.py), and let the robot write the ships down: HULLS_STAGE=<folder> python tests/server.py ovd. Usage: run.py [folder with the ships]"""
import os, subprocess, sys
from pathlib import Path
T = Path(__file__).resolve().parents[1]; REPO = T.parent; W = REPO / "run/test"; G = Path(os.environ["APPDATA"]) / "Vintagestory"; ships = Path(sys.argv[1] if len(sys.argv) > 1 else REPO / "run/stage"); ships.mkdir(parents=True, exist_ok=True)
refs = [G / "VintagestoryAPI.dll", W / "out/AtlasCore/AtlasCore.dll", W / "out/HorizonsHulls/HorizonsHulls.dll"] + [G / f"Lib/{n}.dll" for n in ("cairo-sharp", "SkiaSharp", "protobuf-net", "Newtonsoft.Json", "OpenTK.Mathematics", "OpenTK.Graphics", "OpenTK.Core", "OpenTK.Windowing.Common", "OpenTK.Windowing.Desktop", "OpenTK.Windowing.GraphicsLibraryFramework")]
d = W / "obj/Stage"; d.mkdir(parents=True, exist_ok=True)
(d / "Stage.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AllowUnsafeBlocks>true</AllowUnsafeBlocks><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems><AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath><NoWarn>CS0618;NU1701</NoWarn></PropertyGroup><ItemGroup><Compile Include="{T / 'Stage/src'}\\**\\*.cs" />{"".join(f'<Reference Include="{r}" Private="false" />' for r in refs)}</ItemGroup></Project>''', "utf-8")
r = subprocess.run(["dotnet", "build", str(d), "-c", "Release", "-o", str(W / "out/Stage"), "--nologo", "-v", "q", "-p:UseSharedCompilation=false", "-nodeReuse:false"], capture_output=True, text=True)
if r.returncode: sys.exit("\n".join(sorted({l.strip()[:300] for l in r.stdout.splitlines() if "error" in l})))
env = dict(os.environ, PATH=str(G / "Lib") + os.pathsep + os.environ["PATH"], STAGE_GAME=str(G), STAGE_MODS=str(W / "out"), STAGE_ASSETS=str(REPO / "HorizonsHulls/assets"))
sys.exit(subprocess.run([str(W / "out/Stage/Stage.exe"), str(ships)], env=env).returncode)
