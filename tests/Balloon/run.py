"""The balloon's cloth and ropes without the game: several shapes, checked by sums and painted from the side, the front and the quarter, into run/test/balloon.
    python tests/Balloon/run.py"""
import json, math, os, subprocess, sys
from pathlib import Path
T = Path(__file__).resolve().parent; REPO = T.parents[1]; W = REPO / "run/test"; G = Path(os.environ["APPDATA"]) / "Vintagestory"; D = W / "obj/BalloonPaper"; OUT = W / "balloon"
D.mkdir(parents=True, exist_ok=True); OUT.mkdir(parents=True, exist_ok=True)
(D / "BalloonPaper.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AssemblyName>BalloonPaper</AssemblyName><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="{T}\\src\\*.cs" /><Compile Include="{REPO}\\HorizonsHulls\\src\\Look\\Envelope.cs" /><Reference Include="{G / "VintagestoryAPI.dll"}" /></ItemGroup></Project>''', "utf-8")
r = subprocess.run(["dotnet", "build", str(D), "-c", "Release", "-o", str(W / "out/BalloonPaper"), "--nologo", "-v", "q", "-p:UseSharedCompilation=false", "-nodeReuse:false"], capture_output=True, text=True)
if r.returncode: sys.exit("\n".join(sorted({l.strip()[:330] for l in r.stdout.splitlines() if "error" in l})))
r = subprocess.run([str(W / "out/BalloonPaper/BalloonPaper.exe"), str(OUT)], env=dict(os.environ, PATH=str(G / "Lib") + os.pathsep + str(G) + os.pathsep + os.environ["PATH"]))
try: from PIL import Image, ImageDraw
except ImportError: sys.exit(r.returncode)
for f in sorted(OUT.glob("*.json")):
    d = json.loads(f.read_text()); views = [(0, 0), (90, 0), (35, 12), (35, -28)]; S = 620; im = Image.new("RGB", (S * 2, S * 2), (166, 178, 196)); dr = ImageDraw.Draw(im)
    pts = d["at"]; c = [sum(q[i] for q in pts) / len(pts) for i in range(3)]; c[1] -= 4; far = max(max(abs(q[i] - c[i]) for i in range(3)) for q in pts + [p for l in d["shrouds"] for p in l]) * 1.12
    for k, (yaw, pitch) in enumerate(views):
        ca, sa, cb, sb = math.cos(math.radians(yaw)), math.sin(math.radians(yaw)), math.cos(math.radians(pitch)), math.sin(math.radians(pitch)); ox, oy = (k % 2 + .5) * S, (k // 2 + .5) * S; z = S / 2 / far
        def eye(p):
            x, y, w = (p[i] - c[i] for i in range(3)); a, b = x * ca + w * sa, -x * sa + w * ca; return a, y * cb - b * sb, y * sb + b * cb
        def px(e): return ox + e[0] * z, oy - e[1] * z
        E = [eye(p) for p in pts]; polys = []
        for q in d["quads"]:
            a, b, e = (E[q[i]] for i in (0, 1, 2)); n = [(b[1] - a[1]) * (e[2] - a[2]) - (b[2] - a[2]) * (e[1] - a[1]), (b[2] - a[2]) * (e[0] - a[0]) - (b[0] - a[0]) * (e[2] - a[2]), (b[0] - a[0]) * (e[1] - a[1]) - (b[1] - a[1]) * (e[0] - a[0])]
            m = math.sqrt(sum(v * v for v in n)) or 1; polys.append((sum(E[i][2] for i in q) / 4, "q", [px(E[i]) for i in q], max(0, (n[0] * -.3 + n[1] * .6 + abs(n[2]) * .7) / m)))
        for kind, w in (("net", 1), ("shrouds", 2), ("slack", 1)):
            if kind == "slack" and k != 0: continue
            for l in d[kind]:
                e = [eye(p) for p in l]
                for a, b in zip(e, e[1:]): polys.append((max(a[2], b[2]) + .25, kind, [px(a), px(b)], w))
        for _, kind, p, v in sorted(polys, key=lambda q: q[0]):
            if kind == "q": g = int(95 + 135 * v); dr.polygon(p, fill=(g, g - 6, g - 18))
            else: dr.line(p, fill=(50, 42, 24) if kind != "slack" else (180, 60, 40), width=v)
    im.save(OUT / (f.stem + ".png"))
sys.exit(r.returncode)
