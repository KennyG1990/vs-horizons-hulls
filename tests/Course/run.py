"""The course on fluids and flight without the game: lays out every page with the game's own code and paints every picture, into run/test/course.
    python tests/Course/run.py            everything: all pages, all pictures at several settings, times
    python tests/Course/run.py pictures   only the pictures      (or: pages 5-3 6-2    these pages as pictures)
The game's libraries are used as they are. Only the graphics card is a stand-in, which puts the textures together with Cairo."""
import os, subprocess, sys
from pathlib import Path
T = Path(__file__).resolve().parent; REPO = T.parents[1]; W = REPO / "run/test"; G = Path(os.environ["APPDATA"]) / "Vintagestory"; D = W / "obj/CoursePaper"; OUT = W / "course"
subprocess.run([sys.executable, str(REPO / "tools/make_course.py")], check=True)
D.mkdir(parents=True, exist_ok=True); OUT.mkdir(parents=True, exist_ok=True)
refs = [G / "VintagestoryAPI.dll", G / "VintagestoryLib.dll", G / "Mods/VSSurvivalMod.dll", G / "Mods/VSEssentials.dll", *[G / f"Lib/{n}.dll" for n in ("cairo-sharp", "Newtonsoft.Json", "protobuf-net", "OpenTK.Mathematics", "OpenTK.Graphics", "OpenTK.Windowing.GraphicsLibraryFramework", "0Harmony")]]
(D / "CoursePaper.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>disable</Nullable><ImplicitUsings>disable</ImplicitUsings><AssemblyName>CoursePaper</AssemblyName><EnableDefaultCompileItems>false</EnableDefaultCompileItems><NoWarn>CS0436;MSB3277</NoWarn><TieredPGO>false</TieredPGO></PropertyGroup><ItemGroup><Compile Include="{T}\\src\\*.cs" /><Compile Include="{REPO}\\HorizonsHulls\\src\\Course\\*.cs" />{"".join(f'<Reference Include="{r}" />' for r in refs if r.exists())}</ItemGroup></Project>''', "utf-8")
r = subprocess.run(["dotnet", "build", str(D), "-c", "Release", "-o", str(W / "out/CoursePaper"), "--nologo", "-v", "q", "-p:UseSharedCompilation=false", "-nodeReuse:false"], capture_output=True, text=True)
if r.returncode: sys.exit("\n".join(sorted({l.strip()[:330] for l in r.stdout.splitlines() if "error" in l})))
import shutil; shutil.copy(T / "pictures.txt", W / "out/CoursePaper/pictures.txt")
env = dict(os.environ, PATH=str(G / "Lib") + os.pathsep + str(G) + os.pathsep + os.environ["PATH"], VINTAGE_STORY=str(G))
sys.exit(subprocess.run([str(W / "out/CoursePaper/CoursePaper.exe"), str(G), str(REPO / "HorizonsHulls/assets"), str(OUT), *sys.argv[1:]], env=env).returncode)
