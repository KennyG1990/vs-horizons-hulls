"""Writes the shapes, block types and recipes of the ship parts. Run it after changing a part: python tools/make_parts.py"""
import json, math, random
from pathlib import Path
from PIL import Image
A = Path(__file__).resolve().parents[1] / "HorizonsHulls/assets/horizonshulls"
TEX = dict(wood="game:block/wood/planks/generic", dark="game:block/wood/planks/aged1", rope="game:block/cloth/reedrope", cloth="game:block/cloth/linen/normal1",
           iron="game:block/metal/sheet/iron1", rivet="game:block/metal/riveted/iron1", copper="game:block/metal/sheet/copper1", plain="game:block/metal/sheet-plain/copper1",
           brass="game:block/metal/sheet/brass1", black="game:block/metal/sheet-plain/iron3", glow="game:block/cloth/linen/orange", hot="game:block/cloth/linen/yellow")

def box(name, a, b, tex, glow=0, faces="news ud", **rot):
    """One cuboid. Texture pixels stay the size of the game's; anything longer than a block repeats nothing, so keep boxes to 16."""
    sx, sy, sz = (abs(b[i] - a[i]) for i in range(3)); f = {}
    for n, w, h in (("north", sx, sy), ("east", sz, sy), ("south", sx, sy), ("west", sz, sy), ("up", sx, sz), ("down", sx, sz)):
        if n[0] in faces:
            f[n] = dict(texture="#" + tex, uv=[0, 0, round(min(16, w), 3), round(min(16, h), 3)])
            if glow: f[n]["glow"] = glow
    e = {"name": name, "from": [round(x, 3) for x in a], "to": [round(x, 3) for x in b], "faces": f}
    if rot: e.update({k: (v if isinstance(v, list) else round(v, 3)) for k, v in rot.items()})
    return e
def group(name, kids): return {"name": name, "from": [0, 0, 0], "to": [0, 0, 0], "faces": {}, "children": kids}
def used(e): return {f["texture"][1:] for f in e.get("faces", {}).values()} | {t for c in e.get("children", []) for t in used(c)}
def shape(name, *els):
    tex = set().union(*(used(e) for e in els))
    (A / "shapes/block").mkdir(parents=True, exist_ok=True)
    (A / f"shapes/block/{name}.json").write_text(json.dumps(dict(textureWidth=16, textureHeight=16, textures={t: TEX[t] for t in sorted(tex)}, elements=list(els)), indent=1), "utf-8")
def ring(name, c, r, wide, thick, z0, z1, tex, n=8, axis="z"):
    """A wheel rim or barrel of n flat staves."""
    s = 2 * r * math.tan(math.pi / n); out = []
    for i in range(n):
        if axis == "z": out.append(box(f"{name}{i}", [c[0] - s / 2, c[1] + r - thick, z0], [c[0] + s / 2, c[1] + r, z1], tex, rotationOrigin=[c[0], c[1], 0], rotationZ=360 / n * i))
        else: out.append(box(f"{name}{i}", [c[0] - s / 2, z0, c[1] + r - thick], [c[0] + s / 2, z1, c[1] + r], tex, rotationOrigin=[c[0], 0, c[1]], rotationY=360 / n * i))
    return out

# ---- laid rope: once around it and one block along it, so that a straight block of rope is one piece
def laid(name, light, dark, around=16, along=64, strands=3, turns=4, seed=7):
    r = random.Random(seed); im = Image.new("RGB", (around, along))
    for y in range(along):
        for x in range(around):
            f = (x / around * strands + y / along * strands * turns / 3 * 2) % 1; edge = abs(f - .5) * 2; k = min(1, max(0, edge ** 3 * 1.05 + .22 * math.sin((x / around * 2 - y / along * turns * 3) * math.tau) * (1 - edge) + r.uniform(-.09, .09)))
            im.putpixel((x, y), tuple(int(a + (b - a) * k) for a, b in zip(light, dark)))
    p = A / f"textures/block/{name}.png"; p.parent.mkdir(parents=True, exist_ok=True); im.save(p)
laid("rope", (208, 192, 150), (104, 86, 56))

# ---- timber: only for the hand and the shelf, a placed one grows arms to what it touches (Look/Timber.cs)
(A / "shapes/block").mkdir(parents=True, exist_ok=True); (A / "shapes/block/timber.json").write_text(json.dumps(dict(textureWidth=16, textureHeight=16, textures={}, elements=[box("beam", [5, 0, 5], [11, 16, 11], "all")]), indent=1), "utf-8")

# ---- helm: the wheel is on the aft side of the post, its axle at 8, 13
wheel = [box("hub", [6.8, 11.8, 9.5], [9.2, 14.2, 12.2], "dark"), box("boss", [7.3, 12.3, 12.2], [8.7, 13.7, 12.8], "brass")] + ring("rim", (8, 13), 6.4, 0, 1.1, 10.4, 11.6, "wood")
for i in range(8):
    wheel.append(box(f"spoke{i}", [7.55, 13, 10.6], [8.45, 21.6, 11.4], "wood", rotationOrigin=[8, 13, 11], rotationZ=45 * i))
    wheel.append(box(f"grip{i}", [7.35, 20.2, 10.4], [8.65, 22.4, 11.6], "brass" if i == 0 else "dark", rotationOrigin=[8, 13, 11], rotationZ=45 * i))
shape("helm", group("base", [box("foot", [3, 0, 2.5], [13, 1.6, 13], "dark"), box("post", [5.8, 1.6, 5], [10.2, 14.6, 9.5], "wood"), box("cap", [5, 14.6, 4.2], [11, 16, 10.2], "dark"),
      box("bowl", [6.2, 16, 5.2], [9.8, 17.2, 8.8], "brass"), box("glass", [6.8, 17.2, 5.8], [9.2, 17.5, 8.2], "cloth"), box("shoeA", [4.6, 1.6, 6], [5.8, 4, 8.5], "iron"), box("shoeB", [10.2, 1.6, 6], [11.4, 4, 8.5], "iron")]), group("turn", wheel))

# ---- capstan
drum = ring("drum", (8, 8), 3.4, 0, 1.4, 2, 11, "wood", axis="y") + [box("core", [6, 2, 6], [10, 11, 10], "dark")] + ring("rope", (8, 8), 4, 0, .8, 3.4, 7.6, "rope", axis="y") + ring("head", (8, 8), 4.6, 0, 3, 11, 13.6, "dark", axis="y") + ring("band", (8, 8), 4.75, 0, .4, 11.9, 12.6, "iron", axis="y")
for i in range(4): drum.append(box(f"bar{i}", [7.4, 11.7, 8], [8.6, 12.9, 18.5], "wood", rotationOrigin=[8, 0, 8], rotationY=90 * i + 22.5))
shape("capstan", group("base", [box("foot", [1.5, 0, 1.5], [14.5, 1.2, 14.5], "dark"), box("plate", [3, 1.2, 3], [13, 2, 13], "iron")]), group("turn", drum + [box("knob", [7, 13.6, 7], [9, 14.4, 9], "brass")]))
# ---- mooring berth / skyport post: dark oak bollard with iron collars, outward brass clamp arm (pointing north) and a warm lantern cap
shape("berth", box("foot", [2, 0, 2], [14, 1.6, 14], "dark"), box("post", [4.8, 1.6, 4.8], [11.2, 13.4, 11.2], "dark"),
      box("bandA", [4.4, 3.2, 4.4], [11.6, 4.6, 11.6], "iron"), box("bandB", [4.4, 10.6, 4.4], [11.6, 12, 11.6], "iron"),
      box("arm", [6.2, 8.6, 0.2], [9.8, 10.6, 5.2], "brass"), box("jawA", [4.6, 8.2, 0], [6.2, 11, 2.2], "iron"), box("jawB", [9.8, 8.2, 0], [11.4, 11, 2.2], "iron"),
      box("cap", [5.6, 13.4, 5.6], [10.4, 15.2, 10.4], "brass"), box("lamp", [6.4, 15.2, 6.4], [9.6, 17, 9.6], "glow", glow=140), box("lid", [5.8, 17, 5.8], [10.2, 17.8, 10.2], "iron"))
# ---- boarding rope ladder cleat: oak rail mount with iron brackets and a rolled reed-rope ladder bundle on the outward (north) side
shape("boardingladder", box("base", [2, 0, 1], [14, 2, 10], "dark"), box("cleatL", [3, 2, 2], [5, 7, 5], "dark"), box("cleatR", [11, 2, 2], [13, 7, 5], "dark"),
      box("strapL", [2.6, 4, 1.6], [5.4, 5.4, 5.4], "iron"), box("strapR", [10.6, 4, 1.6], [13.4, 5.4, 5.4], "iron"),
      box("bar", [2.5, 5.2, 2.6], [13.5, 6.6, 4.2], "wood"),
      box("roll", [3.2, 1.6, 0.2], [12.8, 5.6, 3.8], "rope"), box("rung1", [4, 2.4, 0], [12, 3.3, 0.6], "wood"), box("rung2", [4, 4.1, 0], [12, 5.0, 0.6], "wood"))
shape("anchor", box("shank", [7.3, 1, 7.3], [8.7, 13, 8.7], "black"), box("stock", [3, 11, 7.2], [13, 12.4, 8.8], "dark"), box("eye", [6.8, 13, 7.6], [9.2, 15, 8.4], "black"),
      box("armA", [7.4, 0, 7.3], [15, 1.6, 8.7], "black", rotationOrigin=[8, 1, 8], rotationZ=28), box("armB", [1, 0, 7.3], [8.6, 1.6, 8.7], "black", rotationOrigin=[8, 1, 8], rotationZ=-28))

# ---- propeller: three carved blades 3 blocks across, copper on the tips. "left" turns the other way.
def blades(hand):
    out = [box("shaft", [6.6, 6.6, 0], [9.4, 9.4, 16], "wood"), box("hubA", [5, 5, 5.5], [11, 11, 11.5], "dark"), box("hubB", [5, 5, 5.6], [11, 11, 11.4], "dark", rotationOrigin=[8, 8, 8], rotationZ=45),
           box("bandA", [4.8, 4.8, 7.6], [11.2, 11.2, 9], "iron"), box("coneA", [6, 6, 11.5], [10, 10, 13], "copper"), box("coneB", [6.8, 6.8, 13], [9.2, 9.2, 14.2], "copper")]
    for i in range(3):
        k = [box("root", [6.9, 10, 7.3], [9.1, 14, 9.3], "wood", rotationOrigin=[8, 0, 8.3], rotationY=hand * 52)]
        for j, (y0, y1, w, t, p, tex) in enumerate([(13.4, 18.4, 2.2, .8, 44, "wood"), (18, 23.4, 2.9, .7, 34, "wood"), (23, 28.2, 2.9, .6, 27, "wood"), (27.8, 31, 2.3, .62, 24, "copper"), (30.8, 32, 1.5, .5, 23, "copper")]):
            k.append(box(f"b{j}", [8 - w, y0, 8.3 - t], [8 + w, y1, 8.3 + t], tex, rotationOrigin=[8, 0, 8.3], rotationY=hand * p))
        out.append({"name": f"blade{i}", "from": [0, 0, 0], "to": [0, 0, 0], "faces": {}, "rotationOrigin": [8, 8, 8], "rotationZ": 120 * i, "children": k})
    return out
shape("propeller", group("turn", blades(1))); shape("propeller-left", group("turn", blades(-1)))

# ---- rudder: hinge at the front, a cloth-covered wooden frame three blocks high behind it
vane = []
for z0, z1 in ((2.6, 15), (15, 27)):
    for y in (-15, 7.2, 29.4): vane.append(box(f"rib{y}{z0}", [7.1, y, z0], [8.9, y + 1.6, z1], "wood"))
    for y0, y1 in ((-13.4, 0.5), (0.5, 7.2), (8.8, 22), (22, 29.4)): vane.append(box(f"skin{y0}{z0}", [7.65, y0, z0], [8.35, y1, z1], "cloth"))
for z in (2.6, 14.2, 25.8):
    for y0 in (-15, 0, 15): vane.append(box(f"post{y0}{z}", [7, y0, z], [9, y0 + (16 if y0 == 15 else 15), z + 1.4], "wood"))
for y in (-9, 7, 23): vane.append(box(f"hinge{y}", [6.6, y, 0.6], [9.4, y + 2.4, 6], "iron"))
shape("rudder", group("base", [box("stockA", [6.9, -16, 0], [9.1, 0, 1.8], "dark"), box("stockB", [6.9, 0, 0], [9.1, 16, 1.8], "dark"), box("stockC", [6.9, 16, 0], [9.1, 32, 1.8], "dark")]), group("turn", vane))

# ---- steam engine: shaft leaves aft at 8, 8; an upright cylinder drives the flywheel through a rod
S = [box("bedA", [1.5, 0, 0], [4.5, 2, 16], "dark"), box("bedB", [11.5, 0, 0], [14.5, 2, 16], "dark"), box("fire", [2.5, 1.2, 0.4], [13.5, 12, 7.6], "rivet"), box("ashpan", [4.5, 1.6, -0.4], [11.5, 3, 0.4], "black"),
     box("door", [4.6, 3.6, -0.5], [11.4, 9.4, 0.4], "iron"), box("latch", [9.6, 6, -0.9], [10.6, 7, -0.5], "brass"), box("grate", [5.6, 4.6, -0.62], [9, 8.2, -0.5], "glow", glow=140), box("barA", [6.5, 4.4, -0.8], [7, 8.4, -0.6], "black"), box("barB", [7.7, 4.4, -0.8], [8.2, 8.4, -0.6], "black"),
     box("bearing", [5.4, 2, 9.2], [10.6, 5.8, 11], "iron"), box("cushion", [5.8, 5.8, 9], [10.2, 10.2, 10.4], "brass")]
S += ring("boiler", (8, 17), 5.4, 0, 1.5, 0.6, 10, "copper") + ring("strapA", (8, 17), 5.65, 0, .5, 1.6, 2.6, "brass") + ring("strapB", (8, 17), 5.65, 0, .5, 8, 9, "brass") + [box("plateA", [4, 13, 0.7], [12, 21, 1.2], "copper"), box("plateB", [4, 13, 9.2], [12, 21, 9.9], "copper"), box("gauge", [7, 17.4, 0.2], [9, 19.4, 0.7], "brass"), box("dial", [7.4, 17.8, 0.05], [8.6, 19, 0.2], "cloth"),
      box("stackA", [6, 22, 2.6], [10, 31, 6.6], "rivet"), box("stackB", [6.2, 31, 2.8], [9.8, 39, 6.4], "iron"), box("stackC", [5.4, 39, 2], [10.6, 40.6, 7.2], "black"), box("dome", [6.6, 22, 7.2], [9.4, 24.6, 9.6], "brass"), box("pipeA", [7.4, 24.6, 8], [8.6, 27.4, 9], "plain"), box("pipeB", [7.4, 26.4, 9], [8.6, 27.4, 11.4], "plain"),
      box("legA", [2.6, 2, 11], [4, 17, 12.6], "iron"), box("legB", [2.6, 17, 11], [4, 24, 12.6], "iron"), box("legC", [12, 2, 11], [13.4, 17, 12.6], "iron"), box("legD", [12, 17, 11], [13.4, 24, 12.6], "iron"), box("beam", [2.6, 24, 10.6], [13.4, 25.2, 13], "iron")]
S += ring("cyl", (8, 11.8), 2.4, 0, 1, 25.2, 32, "plain", axis="y") + [box("cylhead", [5.8, 32, 9.6], [10.2, 33, 14], "brass"), box("cylfoot", [5.8, 24.6, 9.6], [10.2, 25.4, 14], "brass")]
fly = ring("rim", (8, 8), 7.6, 0, 1.7, 13.2, 15.2, "iron", n=12) + [box("hub", [6, 6, 11.6], [10, 10, 15.6], "black"), box("axle", [6.8, 6.8, 9], [9.2, 9.2, 16], "iron"), box("web", [6.6, 7, 12.2], [9.4, 13, 13], "black"), box("pin", [7.3, 11.3, 10.9], [8.7, 12.7, 12.4], "brass")]
fly += [box(f"spoke{i}", [7.3, 8, 13.8], [8.7, 14.5, 14.8], "iron", rotationOrigin=[8, 8, 0], rotationZ=60 * i) for i in range(6)]
shape("engine", group("base", S), group("turn", fly), group("rod", [box("rodA", [7.4, 12, 11.1], [8.6, 21, 11.9], "iron"), box("eyeA", [7, 11, 11], [9, 13, 12], "iron"), box("eyeB", [7, 20.2, 11], [9, 21.8, 12], "iron")]), group("piston", [box("cross", [5, 20.2, 10.8], [11, 21.8, 12.4], "brass"), box("stem", [7.5, 21.8, 11.4], [8.5, 30, 12.2], "iron")]))

# ---- burner: an iron cradle, a copper coil and a flame
C = [box(f"leg{i}", [2.2, 0, 2.2], [3.8, 9, 3.8], "iron", rotationOrigin=[8, 0, 8], rotationY=90 * i) for i in range(4)] + [box(f"foot{i}", [1.4, 0, 1.4], [4.6, .8, 4.6], "black", rotationOrigin=[8, 0, 8], rotationY=90 * i) for i in range(4)]
C += ring("hoop", (8, 8), 6.6, 0, 1, 8, 9.4, "iron", axis="y") + ring("coil1", (8, 8), 5, 0, .9, 9.6, 10.7, "plain", axis="y") + ring("coil2", (8, 8), 4.6, 0, .9, 11, 12.1, "plain", axis="y") + ring("coil3", (8, 8), 4.2, 0, .9, 12.4, 13.5, "plain", axis="y")
C += ring("tank", (8, 8), 4, 0, 1.6, .8, 6.6, "copper", axis="y") + [box("tanktop", [5, 6.4, 5], [11, 7.2, 11], "brass"), box("jet", [6.8, 7.2, 6.8], [9.2, 10.6, 9.2], "brass"), box("valve", [3.6, 6.8, 7.6], [6.8, 7.6, 8.4], "brass"), box("tap", [2.6, 6.2, 7.2], [3.6, 8.2, 8.8], "iron")]
shape("burner", *C)
# Base mouth collar ring (used in inventory & on solid non-burner blocks; on burners, MouthEntity/BlockMouth renders the full flush multi-burner gallery & angled throat cables).
shape("mouth",
      *[box(f"gusset{i}", [2.0, 0, 2.0], [4.2, 1.8, 4.2], "iron", rotationOrigin=[8, 0, 8], rotationY=90 * i) for i in range(4)],
      *[box(f"shackle{i}", [2.5, 1.8, 2.5], [3.7, 3.2, 3.7], "brass", rotationOrigin=[8, 0, 8], rotationY=90 * i) for i in range(4)],
      *[box(f"tie{i}", [3.4, .2, 3.4], [5.4, 1.4, 5.4], "iron", rotationOrigin=[8, 0, 8], rotationY=90 * i) for i in range(4)],
      *ring("hoop", (8, 8), 6.9, 0, 1.2, 0, 1.5, "iron", axis="y"),
      *ring("baffle", (8, 8), 5.6, 0, 1.0, 0, 1.0, "dark", axis="y"))
shape("flame", *[box(f"f{i}{a}", [8 - r, y0, 8 - r], [8 + r, y1, 8 + r], t, glow=255, rotationOrigin=[8, 0, 8], rotationY=a + 13 * i) for a in (0, 45) for i, (r, y0, y1, t) in enumerate([(1.5, 10.4, 15, "hot"), (2.3, 13, 20, "hot"), (1.9, 19, 26, "glow"), (1.2, 25, 31, "glow"), (.6, 30, 35, "glow")])])

# ---- steersman: a brass clock case on a cabinet, open at the back so that the helmsman sees the wheels go round
def cog(name, x, y, r, z0, z1, tex, teeth): return ring(name, (x, y), r, 0, r * .45, z0, z1, tex) + [box(name + "hub", [x - .8, y - .8, z0 - .3], [x + .8, y + .8, z1 + .4], "black")] + [box(f"{name}arm{i}", [x - .35, y - r * .7, z0 + .1], [x + .35, y + r * .7, z1 - .1], tex, rotationOrigin=[x, y, 0], rotationZ=90 * i) for i in range(2)] + [
    box(f"{name}t{i}", [x - .45, y + r - .1, z0], [x + .45, y + r + .7, z1], tex, rotationOrigin=[x, y, 0], rotationZ=360 / teeth * i) for i in range(teeth)]
shape("steersman", group("base", [box("foot", [2.5, 0, 3], [13.5, 1.2, 13.6], "dark"), box("cabinet", [3.4, 1.2, 4], [12.6, 6.6, 12.6], "wood"), box("door", [4.6, 2, 12.6], [11.4, 5.8, 13], "dark"), box("knob", [10.2, 3.5, 13], [11, 4.3, 13.5], "brass"),
      box("sill", [2.8, 6.6, 3.4], [13.2, 7.6, 13.2], "brass"), box("back", [3.2, 7.6, 3.8], [12.8, 16, 5], "brass"), box("sideA", [3.2, 7.6, 5], [4.2, 16, 12.6], "brass"), box("sideB", [11.8, 7.6, 5], [12.8, 16, 12.6], "brass"), box("lid", [2.8, 16, 3.4], [13.2, 17, 13.2], "brass"),
      box("dark", [4.2, 7.6, 5], [11.8, 16, 5.4], "black"), box("dome", [6, 17, 6.2], [10, 18, 10.2], "dark"), box("bowl", [6.6, 18, 6.8], [9.4, 19.6, 9.6], "brass"), box("spring", [5, 7.6, 6.4], [6.4, 9, 8.4], "iron")]),
      group("turn", cog("big", 7, 11.4, 2.7, 9.4, 10.4, "brass", 12)), group("small", cog("little", 10.1, 13.4, 1.3, 9.5, 10.3, "copper", 6)))

# ---- instrument board: six round faces on a tilted panel, looking back at the helmsman
dials = []
for i, (cx, cy) in enumerate([(3.4, 12.8), (8, 12.8), (12.6, 12.8), (3.4, 8.2), (8, 8.2), (12.6, 8.2)]):
    dials += ring(f"rim{i}", (cx, cy), 2.05, 0, .5, 9.6, 10.4, "brass") + [box(f"face{i}", [cx - 1.6, cy - 1.6, 9.5], [cx + 1.6, cy + 1.6, 9.8], "black"), box(f"hand{i}", [cx - .16, cy - .3, 9.8], [cx + .16, cy + 1.4, 10], "cloth", rotationOrigin=[cx, cy, 0], rotationZ=[-60, 85, 40, 12, -35, 90][i])]
shape("instruments", group("base", [box("foot", [3, 0, 4], [13, 1.4, 12.5], "dark"), box("legA", [3.6, 1.4, 6.6], [5.4, 6, 9], "wood"), box("legB", [10.6, 1.4, 6.6], [12.4, 6, 9], "wood"), box("brace", [5.4, 3, 7.2], [10.6, 4.4, 8.4], "dark"), box("board", [.6, 5.6, 8], [15.4, 15.4, 9.6], "wood"),
      box("frameA", [.2, 5, 7.6], [15.8, 5.9, 10.2], "dark"), box("frameB", [.2, 15.1, 7.6], [15.8, 16, 10.2], "dark"), box("frameC", [.2, 5.9, 7.6], [1, 15.1, 10.2], "dark"), box("frameD", [15, 5.9, 7.6], [15.8, 15.1, 10.2], "dark"), box("bell", [6.6, 16, 7.4], [9.4, 17.8, 9.8], "brass"), box("bellknob", [7.6, 17.8, 8.2], [8.4, 18.4, 9], "black")] + dials))

# ---- mill head: a cap on an upright axle, swung round by the vane behind it. Shaft and sails stick out to +x, the vane to -x. The sails themselves are the game's own.
HEADBASE = [box("bed", [3, 0, 3], [13, 1.2, 13], "dark")] + ring("curb", (8, 8), 5.4, 0, 1.2, 1.2, 2.2, "iron", axis="y")
CAP = [box("sole", [3, 2.2, 4.4], [12.6, 3.6, 11.6], "dark"), box("cheekA", [4, 3.6, 4.6], [11.6, 11.4, 5.8], "wood"), box("cheekB", [4, 3.6, 10.2], [11.6, 11.4, 11.4], "wood"), box("breast", [10.6, 3.6, 5.8], [11.6, 11.4, 10.2], "wood"), box("back", [4, 3.6, 5.8], [5, 11.4, 10.2], "wood"),
       box("roofA", [3, 13.2, 7.6], [12.6, 14.2, 13.2], "dark", rotationOrigin=[8, 14, 8], rotationX=36), box("roofB", [3, 13.2, 2.8], [12.6, 14.2, 8.4], "dark", rotationOrigin=[8, 14, 8], rotationX=-36), box("gableA", [4.2, 11.4, 6.2], [11.4, 13, 9.8], "wood"),
       box("shaft", [10, 6.8, 6.8], [13.4, 9.2, 9.2], "dark"), box("collar", [11.6, 6.2, 6.2], [12.2, 9.8, 9.8], "iron"), box("boomA", [-10, 7.2, 7.3], [4, 8.8, 8.7], "wood"), box("boomB", [-24, 7.2, 7.3], [-10, 8.8, 8.7], "wood"),
       box("vane", [-25, 3, 7.75], [-13, 13, 8.25], "cloth"), box("frameA", [-25.4, 13, 7.4], [-12.6, 14, 8.6], "dark"), box("frameB", [-25.4, 2, 7.4], [-12.6, 3, 8.6], "dark"), box("frameC", [-26.4, 2, 7.4], [-25, 14, 8.6], "dark"), box("frameD", [-13, 2, 7.4], [-12, 14, 8.6], "dark"),
       box("stay", [-13, 9, 7.6], [4.6, 9.9, 8.4], "rope", rotationOrigin=[4.6, 9, 8], rotationZ=-9)]
shape("millhead-base", *HEADBASE); shape("millhead-cap", *CAP)
shape("millhead", *HEADBASE, *CAP, box("hub", [12.2, 6, 6], [15.2, 10, 10], "iron"), *[box(f"arm{i}", [13, 8, 7.2], [14.4, 22, 8.8], "wood", rotationOrigin=[8, 8, 8], rotationX=90 * i) for i in range(4)], *[box(f"cloth{i}", [13.5, 11, 8.8], [13.9, 21.4, 12.4], "cloth", rotationOrigin=[8, 8, 8], rotationX=90 * i) for i in range(4)])

# ---- rope
# ---- hub: a drum with four sockets on a shaft, looking north. Its blades are whatever somebody builds onto it.
hub = [box("shaft", [6.4, 6.4, 0], [9.6, 9.6, 16], "wood"), box("drumA", [3.6, 3.6, 4.4], [12.4, 12.4, 11.6], "dark"), box("drumB", [3.6, 3.6, 4.5], [12.4, 12.4, 11.5], "dark", rotationOrigin=[8, 8, 8], rotationZ=45), box("bandA", [3.3, 3.3, 5.4], [12.7, 12.7, 6.6], "iron"), box("bandB", [3.3, 3.3, 9.4], [12.7, 12.7, 10.6], "iron"), box("cap", [5.4, 5.4, 2.6], [10.6, 10.6, 4.4], "brass"), box("nut", [6.6, 6.6, 1.6], [9.4, 9.4, 2.6], "brass")]
for i in range(4): hub.append({"name": f"socket{i}", "from": [0, 0, 0], "to": [0, 0, 0], "faces": {}, "rotationOrigin": [8, 8, 8], "rotationZ": 90 * i, "children": [box("cheekA", [4.6, 12.4, 5.2], [5.8, 16.6, 10.8], "iron"), box("cheekB", [10.2, 12.4, 5.2], [11.4, 16.6, 10.8], "iron"), box("boltA", [4.2, 13.2, 7.4], [11.8, 14.4, 8.6], "brass"), box("boltB", [4.2, 15, 7.4], [11.8, 16.2, 8.6], "brass")]})
shape("hub", group("turn", hub))
# ---- gear box: the slow shaft comes out to the north, thick and banded with copper, the fast one to the south
case = [box("caseA", [1.5, 1.5, 3], [14.5, 14.5, 13], "dark"), box("rimA", [1, 1, 3.6], [15, 15, 5], "iron"), box("rimB", [1, 1, 11], [15, 15, 12.4], "iron"), box("collar", [4.6, 4.6, 1.8], [11.4, 11.4, 3], "copper"), box("plate", [5.6, 5.6, 13], [10.4, 10.4, 14], "brass"), box("foot", [3, 0, 5], [13, 1.5, 11], "wood")]
frame = [box(f"post{x}{z}", [x, 1.2, z], [x + 1.8, 14.8, z + 1.8], "dark") for x in (1.2, 13) for z in (1.2, 13)] + [box(f"plate{y}", [1, y, 1], [15, y + 1.2, 15], "iron") for y in (0.4, 14.4)]
shape("crossgear", group("base", frame), group("alongz", [box("shaftz", [6.8, 6.8, 0], [9.2, 9.2, 16], "wood"), box("wheelz1", [4, 4, 3.4], [12, 12, 4.6], "brass"), box("wheelz2", [4, 4, 11.4], [12, 12, 12.6], "brass")]),
      group("alongx", [box("shaftx", [0, 6.8, 6.8], [16, 9.2, 9.2], "wood"), box("wheelx1", [3.4, 4, 4], [4.6, 12, 12], "brass"), box("wheelx2", [11.4, 4, 4], [12.6, 12, 12], "brass")]), group("alongy", [box("shafty", [6.8, 0, 6.8], [9.2, 16, 9.2], "wood"), box("wheely1", [4, 3.4, 4], [12, 4.6, 12], "brass"), box("wheely2", [4, 11.4, 4], [12, 12.6, 12], "brass")]))
shape("gearbox", group("base", case), group("slow", [box("slowshaft", [5.6, 5.6, 0], [10.4, 10.4, 3], "wood"), box("slowband", [5.3, 5.3, .5], [10.7, 10.7, 1.4], "copper")]), group("fast", [box("fastshaft", [6.8, 6.8, 13], [9.2, 9.2, 16], "wood"), box("fastband", [6.5, 6.5, 14.6], [9.5, 9.5, 15.4], "brass")]))
# ---- belt pulleys: a small grooved wheel (r=1) and a large grooved wheel (r=2) in a split-foot timber/iron yoke, shaft running north-south
def pulley_shape(name, r, n):
    yoke = [box("footN", [3.0, 0, 1.5], [13.0, 1.5, 4.1], "dark"), box("footS", [3.0, 0, 11.9], [13.0, 1.5, 14.5], "dark"),
            box("cheekN", [5.8, 1.5, 2.0], [10.2, 10.2, 3.6], "iron"), box("cheekS", [5.8, 1.5, 12.4], [10.2, 10.2, 14.0], "iron")]
    wheel = [box("shaft", [6.6, 6.6, 0], [9.4, 9.4, 16], "wood"), box("hub", [5.4, 5.4, 4.4], [10.6, 10.6, 11.6], "dark"), box("band", [5.1, 5.1, 7.2], [10.9, 10.9, 8.8], "brass")]
    wheel += ring("flangeN", (8, 8), r, 0, 1.2, 4.6, 5.8, "dark", n=n) + ring("flangeS", (8, 8), r, 0, 1.2, 10.2, 11.4, "dark", n=n)
    wheel += ring("groove", (8, 8), r - 0.8, 0, 1.1, 5.8, 10.2, "wood", n=n)
    spokes = 4 if r < 6 else 6
    wheel += [box(f"spoke{i}", [7.2, 8, 7.2], [8.8, 8 + r - 1.1, 8.8], "wood", rotationOrigin=[8, 8, 8], rotationZ=360 / spokes * i) for i in range(spokes)]
    shape(name, group("base", yoke), group("turn", wheel))
pulley_shape("pulley-small", 4.4, 8)
pulley_shape("pulley-large", 7.6, 12)
# ---- leather drive belt item: coiled brown strap with brass buckle
(A / "shapes/item").mkdir(parents=True, exist_ok=True)
(A / "shapes/item/belt.json").write_text(json.dumps(dict(textureWidth=16, textureHeight=16, textures=dict(rope=TEX["rope"], dark=TEX["dark"], brass=TEX["brass"]), elements=[
    *ring("loopA", (8, 8), 5.6, 0, 1.4, 6.4, 9.6, "rope", n=10, axis="y"),
    *ring("loopB", (8, 8), 3.8, 0, 1.1, 6.8, 9.2, "dark", n=8, axis="y"),
    box("clasp", [7.0, 6.2, 12.6], [9.0, 9.8, 14.4], "brass")]), indent=1), "utf-8")

# ---- ring round a rotor, for a hub that looks north: one stave a block wide with its inside at the middle of the block, drawn in bent ash and cloth, and one stay behind the blades. The hub sets as many as it needs side by side.
STAVE = [box("lip", [0, 8.2, 2.6], [16, 11.2, 4.8], "wood", faces="nsud"), box("lipfront", [0, 8.8, 2], [16, 10.6, 2.6], "wood", faces="nud"), box("inside", [0, 8, 4.8], [16, 8.5, 17.6], "cloth", faces="ud"), box("outside", [0, 10.4, 4.6], [16, 10.9, 17.8], "cloth", faces="ud", rotationOrigin=[8, 10.9, 4.6], rotationX=-7),
         box("hoop", [0, 7.8, 17], [16, 9.6, 18.6], "wood", faces="nsud"), box("rib", [7.4, 8.4, 4.8], [8.6, 10.7, 17], "dark", faces="ewud")]
shape("ring", group("stave", STAVE), group("stay", [box("beam", [7.2, 8, 17.2], [8.8, 24, 18.6], "dark")]))
shape("hoop", *[{"name": f"piece{i}", "from": [0, 0, 0], "to": [0, 0, 0], "faces": {}, "rotationOrigin": [8, -12, 8], "rotationZ": (i - 1) * 24, "children": [{**e, "from": [e["from"][0] * .52 + 3.8, e["from"][1] - 1, e["from"][2] - 2], "to": [e["to"][0] * .52 + 3.8, e["to"][1] - 1, e["to"][2] - 2], **({"rotationOrigin": [8, 9.9, 2.6]} if "rotationOrigin" in e else {})} for e in STAVE]} for i in range(3)])
# ---- nacelle: gears in a smooth shell on the end of a stub wing, looking north. The shaft comes in along the wing and goes on up, down and ahead.
def pod(name, r, z0, z1, tex): return [box(name + "a", [8 - r, 8 - r, z0], [8 + r, 8 + r, z1], tex), box(name + "b", [8 - r, 8 - r, z0 + .05], [8 + r, 8 + r, z1 - .05], tex, rotationOrigin=[8, 8, 8], rotationZ=45)]
shape("nacelle", group("base", pod("lip", 3.4, .3, 1.6, "brass") + pod("nose", 4.8, 1.4, 4, "plain") + pod("belly", 5.7, 3.8, 13, "wood") + pod("bandA", 5.95, 4.6, 5.6, "iron") + pod("bandB", 5.95, 11.2, 12.2, "iron") + pod("tailA", 5.1, 12.8, 18, "wood") + pod("tailB", 4, 17.8, 23, "wood") + pod("tailC", 2.7, 22.8, 27.5, "wood") + pod("tip", 1.4, 27.3, 30, "brass")
      + [box("flangeU", [4.4, 13.4, 4.4], [11.6, 14.8, 11.6], "copper"), box("flangeD", [4.4, 1.2, 4.4], [11.6, 2.6, 11.6], "copper"), box("flangeW", [.6, 4.6, 4.6], [2.4, 11.4, 11.4], "brass"), box("flangeE", [13.6, 4.6, 4.6], [15.4, 11.4, 11.4], "brass")]),
      group("along", [box("shaft", [0, 6.8, 6.8], [16, 9.2, 9.2], "wood")]), group("up", [box("shaftu", [5.6, 14.6, 5.6], [10.4, 16, 10.4], "wood")]), group("down", [box("shaftd", [5.6, 0, 5.6], [10.4, 1.4, 10.4], "wood")]), group("ahead", [box("shafta", [5.6, 5.6, 0], [10.4, 10.4, .5], "wood")]))
# ---- stub wing: a shaft inside a short wing two blocks deep
WING = [(-6.4, -5.4, 6.9, 9.3, "wood"), (-5.4, -3.6, 6, 10.2, "wood"), (-3.6, 0, 5.4, 10.7, "wood"), (0, 10, 5.1, 10.9, "cloth"), (10, 15, 5.7, 10.4, "cloth"), (15, 19.6, 6.4, 9.8, "cloth"), (19.6, 23.4, 7.1, 9.2, "cloth"), (23.4, 26, 7.6, 8.7, "wood")]
shape("stubwing", group("base", [box(f"s{i}", [0, y0, z0], [16, y1, z1], t) for i, (z0, z1, y0, y1, t) in enumerate(WING)] + [box(f"rib{x}{i}", [x, y0 - .25, z0], [x + 1, y1 + .25, z1], "dark") for x in (0, 15) for i, (z0, z1, y0, y1, t) in enumerate(WING) if t == "cloth"]), group("along", [box("shaft", [-.02, 6.8, 6.8], [16.02, 9.2, 9.2], "wood")]))

# ---- wing root: two spars out of a plate on the hull. Drawn for a ship that goes north, with the wing out to the east, up or down.
ROOT = [box("plate", [0, 3, 1], [1.6, 13, 15], "iron"), box("sole", [1.6, 4.6, 1.8], [3.6, 11.4, 14.2], "dark")]
for i, z in enumerate((2.6, 10.6)): ROOT += [box(f"spar{i}", [3.6, 6.4, z], [16, 9.6, z + 2.8], "wood"), box(f"band{i}", [5, 6.1, z - .3], [6.4, 9.9, z + 3.1], "copper"), box(f"bolt{i}", [12.6, 5.8, z + .8], [14, 10.2, z + 2], "brass")]
ROOT.append(box("rib", [9.4, 6.9, 5.4], [11, 9.1, 10.6], "dark"))
def stood(e, up):
    """x becomes y, for a fin that stands up, or hangs down."""
    (x0, y0, z0), (x1, y1, z1) = e["from"], e["to"]; q = ([y0, x0, z0], [y1, x1, z1]) if up else ([y0, 16 - x1, z0], [y1, 16 - x0, z1]); return box(e["name"], *q, next(iter(e["faces"].values()))["texture"][1:])
shape("wingroot", *ROOT); shape("wingroot-up", *[stood(e, True) for e in ROOT]); shape("wingroot-down", *[stood(e, False) for e in ROOT])

shape("rigging", *([box("r", [7.45, 0, 7.45], [8.55, 16, 8.55], "rope")] + [box(f"k{y}", [7.1, y, 7.1], [8.9, y + 1.3, 8.9], "rope", rotationOrigin=[8, 0, 8], rotationY=45) for y in (2, 10)]))

# ================================================================ block types
WOOD = dict(place="game:block/planks", hit="game:block/planks", walk="game:walk/wood"); WOOD["break"] = "game:block/planks"
METAL = dict(place="game:block/plate", hit="game:block/plate", walk="game:walk/stone"); METAL["break"] = "game:block/plate"
SOFT = dict(place="game:block/cloth", hit="game:block/cloth", walk="game:walk/grass"); SOFT["break"] = "game:block/cloth"
none = {"all": False}
def block(code, **k):
    d = dict(code=code, sidesolid=none, sideopaque=none, sideao=none, rainPermeable=True, lightAbsorption=0, replaceable=900, resistance=2.5, maxstacksize=8, blockmaterial="Wood", sounds=WOOD, heldTpIdleAnimation="holdbothhandslarge", heldTpUseAnimation="twohandplaceblock"); d.update(k)
    (A / "blocktypes").mkdir(parents=True, exist_ok=True); (A / f"blocktypes/{code}.json").write_text(json.dumps(d, indent=1), "utf-8")
def tabs(*c): return dict(general=list(c), mechanics=list(c))
def b(x1, y1, z1, x2, y2, z2): return dict(x1=x1, y1=y1, z1=z1, x2=x2, y2=y2, z2=z2)
SIDES = [dict(code="side", loadFromProperties="abstract/horizontalorientation")]; TURN = dict(north=0, east=270, south=180, west=90)
def facing(code, base, mass, box_, scale=1.0, y=.5, sel=None, **k):
    block(code, **{**dict(variantgroups=SIDES, behaviors=[dict(name="HorizontalOrientable")], shapeByType={f"*-{s}": dict(base="block/" + base, rotateY=r) for s, r in TURN.items()}, attributes=dict(atlasMass=mass), creativeinventory=tabs("*-north"),
        collisionboxByType={f"*-{s}": {**box_, "rotateY": r} for s, r in TURN.items()}, selectionboxByType={f"*-{s}": {**(sel or box_), "rotateY": r} for s, r in TURN.items()},
        guiTransform=dict(rotation=dict(x=-22.6, y=-45.3 - 90, z=0), scale=scale, origin=dict(x=.5, y=y, z=.5))), **k})
P = "HorizonsHulls.ShipPart"
for f in (A / "blocktypes").glob("*.json"): f.unlink()
# What everything weighs, in kilograms, as the real thing would: an airship is only as good as it is light.
def hb(*sections, **extra): return dict(handbook=dict(**extra, extraSections=[dict(title=f"horizonshulls:hb-{s}-title", text=f"horizonshulls:hb-{s}-text") for s in sections]))
facing("helm", "helm", 25, b(.15, 0, .15, .85, 1.2, .85), .95, .6, **{"class": P})
facing("steersman", "steersman", 25, b(.17, 0, .2, .83, 1.2, .85), .95, .55, **{"class": P})
facing("instruments", "instruments", 10, b(.02, 0, .25, .98, 1.1, .8), 1.0, .5, **{"class": P})
facing("engine", "engine", 250, b(.08, 0, 0, .92, 1.55, 1), .62, 1.1, blockmaterial="Metal", sounds=METAL, resistance=5, attributes=dict(atlasMass=250, **hb("engine-hookup")), **{"class": "HorizonsHulls.Engine"})
facing("propeller", "propeller", 35, b(.3, .3, 0, .7, .7, 1), .52, .5, b(.1, .1, .2, .9, .9, .8), attributes=dict(atlasMass=35, **hb("propeller-custom")), **{"class": "HorizonsHulls.Propeller"})
SIX = [dict(code="side", states=["north", "east", "south", "west", "up", "down"])]; LIE = dict(north={}, east=dict(rotateY=270), south=dict(rotateY=180), west=dict(rotateY=90), up=dict(rotateX=90), down=dict(rotateX=270))
def along(code, cls, box_, scale, **k): block(code, **{**dict(variantgroups=SIX, shapeByType={f"*-{s}": dict(base="block/" + code, **r) for s, r in LIE.items()}, creativeinventory=tabs("*-north"), collisionSelectionBoxByType={f"*-{s}": {**box_, **r} for s, r in LIE.items()}, guiTransform=dict(rotation=dict(x=-22.6, y=30, z=0), scale=scale, origin=dict(x=.5, y=.5, z=.5)), maxstacksize=4), "class": "HorizonsHulls." + cls, **k})
along("hub", "Hub", b(.2, .2, 0, .8, .8, 1), .95, textures={t: dict(base=TEX[t]) for t in ("wood", "dark", "iron", "brass", "cloth")}, entityClass="HorizonsHulls.Hub", attributes=dict(atlasMass=25, **hb("hub-hookup")), resistance=3.5)
block("crossgear", **{"class": "HorizonsHulls.CrossGear"}, shape=dict(base="block/crossgear"), attributes=dict(atlasMass=60, **hb("crossgear-hookup")), creativeinventory=tabs("*"), collisionSelectionBox=b(.06, .02, .06, .94, .98, .94), resistance=3.5, maxstacksize=4, guiTransform=dict(rotation=dict(x=-22.6, y=30, z=0), scale=.95, origin=dict(x=.5, y=.5, z=.5)))
along("gearbox", "Gearbox", b(.06, .06, 0, .94, .94, 1), .95, attributes=dict(atlasMass=60, **hb("gearbox-hookup")), resistance=3.5)
block("pulley", **{"class": "HorizonsHulls.Pulley"}, entityClass="HorizonsHulls.Pulley",
      variantgroups=[dict(code="size", states=["small", "large"])] + SIX,
      shapeByType={f"*-{sz}-{s}": dict(base=f"block/pulley-{sz}", **r) for sz in ("small", "large") for s, r in LIE.items()},
      textures=dict(belt=dict(base=TEX["rope"])),
      creativeinventory=tabs("*-small-north", "*-large-north"),
      collisionSelectionBoxByType={f"*-{sz}-{s}": {**(b(.15, .05, 0, .85, .92, 1) if sz == "small" else b(.02, 0, 0, .98, 1, 1)), **r} for sz in ("small", "large") for s, r in LIE.items()},
      attributesByType={"*-small-*": dict(atlasMass=18, **hb("pulley-hookup")), "*-large-*": dict(atlasMass=36, **hb("pulley-hookup"))},
      resistanceByType={"*-small-*": 3.0, "*-large-*": 3.5},
      guiTransformByType={"*-small-*": dict(rotation=dict(x=-22.6, y=30, z=0), scale=.95, origin=dict(x=.5, y=.5, z=.5)),
                          "*-large-*": dict(rotation=dict(x=-22.6, y=30, z=0), scale=.72, origin=dict(x=.5, y=.5, z=.5))},
      maxstacksize=4)
(A / "itemtypes").mkdir(parents=True, exist_ok=True); (A / "itemtypes/belt.json").write_text(json.dumps(dict(code="belt", **{"class": "HorizonsHulls.Belt"}, maxstacksize=16, shape=dict(base="item/belt"), attributes=dict(atlasMass=3, **hb("belt-use")), creativeinventory=tabs("*"), guiTransform=dict(rotation=dict(x=-22.6, y=30, z=0), scale=1.15, origin=dict(x=.5, y=.5, z=.5)), groundTransform=dict(scale=2.2, origin=dict(x=.5, y=.3, z=.5))), indent=1), "utf-8")
facing("nacelle", "nacelle", 80, b(.1, .1, .02, .9, .9, 1), .7, .5, behaviors=[], attributes=dict(atlasMass=80, **hb("nacelle-hookup")), resistance=3.5, maxstacksize=4, **{"class": "HorizonsHulls.Nacelle"})
facing("stubwing", "stubwing", 18, b(0, .32, 0, 1, .68, 1), .7, .5, behaviors=[], attributes=dict(atlasMass=18, **hb("stubwing-hookup")), **{"class": "HorizonsHulls.Nacelle"})
(A / "itemtypes").mkdir(parents=True, exist_ok=True); (A / "itemtypes/hoop.json").write_text(json.dumps(dict(code="hoop", maxstacksize=64, shape=dict(base="block/hoop"), attributes=dict(atlasMass=4, **hb("hoop-use")), creativeinventory=tabs("*"), guiTransform=dict(rotation=dict(x=-22.6, y=30, z=0), scale=1.05, origin=dict(x=.5, y=.5, z=.5)), groundTransform=dict(scale=2.2, origin=dict(x=.5, y=.3, z=.5)), tpHandTransform=dict(translation=dict(x=-.6, y=-.4, z=-.5), scale=.5)), indent=1), "utf-8")
ROOTS = {f"*-{s}-{w}": (dict(base="block/wingroot", rotateY=(r + (180 if w == "left" else 0)) % 360) if w in ("left", "right") else dict(base=f"block/wingroot-{w}", rotateY=r)) for s, r in TURN.items() for w in ("left", "right", "up", "down")}
BOXES = dict(right=b(0, .3, .1, 1, .7, .9), left=b(0, .3, .1, 1, .7, .9), up=b(.3, 0, .1, .7, 1, .9), down=b(.3, 0, .1, .7, 1, .9))
block("wingroot", **{"class": "HorizonsHulls.WingRoot"}, variantgroups=[dict(code="ahead", states=["north", "east", "south", "west"]), dict(code="way", states=["left", "right", "up", "down"])], shapeByType=ROOTS, attributes=dict(atlasMass=15, **hb("wingroot-use")), creativeinventory=tabs("*-north-right"),
      collisionSelectionBoxByType={f"*-{s}-{w}": {**BOXES[w], "rotateY": r} for s, r in TURN.items() for w in BOXES}, guiTransform=dict(rotation=dict(x=-22.6, y=30, z=0), scale=1.1, origin=dict(x=.5, y=.5, z=.5)))
facing("rudder", "rudder", 15, b(.42, 0, 0, .58, 1, 1), .5, .5, b(.35, 0, 0, .65, 1, 1), **{"class": "HorizonsHulls.Rudder"})
block("capstan", **{"class": P}, shape=dict(base="block/capstan"), textures=dict(black=dict(base=TEX["black"])), attributes=dict(atlasMass=60), creativeinventory=tabs("*"), collisionSelectionBox=b(.1, 0, .1, .9, .9, .9), guiTransform=dict(scale=1.1, origin=dict(x=.5, y=.5, z=.5)))
facing("berth", "berth", 45, b(.18, 0, .18, .82, 1.1, .82), .9, .55, entityClass="HorizonsHulls.Berth", attributes=dict(atlasMass=45, **hb("berth-use")), **{"class": "HorizonsHulls.Berth"})
facing("boardingladder", "boardingladder", 12, b(.12, 0, .02, .88, .5, .65), 1.05, .35, attributes=dict(atlasMass=12, **hb("boardingladder-use")), **{"class": "HorizonsHulls.BoardingLadder"})
block("millhead", **{"class": "HorizonsHulls.MillHead"}, entityClass="Generic", entityBehaviors=[dict(name="HorizonsHulls.MillHead")], shape=dict(base="block/millhead-base"), shapeInventory=dict(base="block/millhead"), textures={t: dict(base=TEX[t]) for t in ("wood", "dark", "iron", "rope", "cloth")},
      attributes=dict(atlasMass=150), creativeinventory=tabs("*"), collisionSelectionBox=b(.18, 0, .18, .82, .9, .82), resistance=3.5, maxstacksize=4, guiTransform=dict(rotation=dict(x=-22.6, y=30, z=0), scale=.62, origin=dict(x=.4, y=.55, z=.5)))
block("burner", **{"class": "HorizonsHulls.Burner"}, shape=dict(base="block/burner"), textures={t: dict(base=TEX[t]) for t in ("glow", "hot")}, attributes=dict(atlasMass=60), creativeinventory=tabs("*"), collisionSelectionBox=b(.1, 0, .1, .9, .85, .9), guiTransform=dict(scale=1.15, origin=dict(x=.5, y=.45, z=.5)), blockmaterial="Metal", sounds=METAL)
block("mouth", **{"class": "HorizonsHulls.Mouth"}, entityClass="HorizonsHulls.Mouth", shape=dict(base="block/mouth"), textures={t: dict(base=TEX[t]) for t in ("iron", "dark", "brass", "rope")}, attributes=dict(atlasMass=8), creativeinventory=tabs("*"), collisionSelectionBox=b(.06, 0, .06, .94, .22, .94), blockmaterial="Metal", sounds=METAL, guiTransform=dict(rotation=dict(x=-22.6, y=30, z=0), scale=1.15, origin=dict(x=.5, y=.1, z=.5)))
block("rigging", **{"class": "HorizonsHulls.Rigging"}, shape=dict(base="block/rigging"), attributes=dict(atlasMass=.5), creativeinventory=tabs("*"), collisionbox=None, selectionbox=b(.38, 0, .38, .62, 1, .62), climbable=True, blockmaterial="Cloth", sounds=SOFT, resistance=.4, maxstacksize=64, guiTransform=dict(rotation=dict(x=0, y=0, z=35), scale=1.4))
sails = {f"*-{st}-{s}": dict(base=f"block/sail-{st}", rotateY=r) for st in ("furled", "half", "full") for s, r in TURN.items()}
block("sail", **{"class": "HorizonsHulls.Sail"}, behaviors=[dict(name="HorizontalOrientable", properties=dict(drop=dict(type="block", code="sail-furled-north")))], variantgroups=[dict(code="state", states=["furled", "half", "full"])] + SIDES, shapeByType=sails, attributes=dict(atlasMass=25), creativeinventory=tabs("sail-furled-north"),
      collisionSelectionBox=b(.3, 0, .3, .7, 1, .7), drops=[dict(type="block", code="sail-furled-north")], guiTransform=dict(rotation=dict(x=-22.6, y=-45.3, z=0), scale=.42, origin=dict(x=.5, y=.6, z=.3)))
COLOURS = dict(plain="normal1", red="red", blue="blue", green="green", yellow="yellow", white="white", black="black", brown="brown", orange="orange", purple="purple", gray="gray")
block("balloon", **{"class": "HorizonsHulls.BalloonCloth"}, variantgroups=[dict(code="colour", states=list(COLOURS))], shape=dict(base="game:block/basic/cube"), texturesByType={f"*-{c}": dict(all=dict(base=f"game:block/cloth/linen/{t}"), rope=dict(base="horizonshulls:block/rope")) for c, t in COLOURS.items()},
      attributes=dict(canChisel=False, atlasMass=.25, atlasCloth=True, handbook=dict(groupBy=["balloon-*"])), creativeinventory=tabs("*"), sidesolid=dict(all=True), sideao=dict(all=True), rainPermeable=False, lightAbsorption=2, blockmaterial="Cloth", sounds=SOFT, resistance=.5, maxstacksize=64)
TREES = ["oak", "birch", "maple", "pine", "acacia", "kapok", "baldcypress", "larch", "redwood", "ebony", "walnut", "purpleheart"]
def hull_block(code, variant, states, tex, attrs, **extra):
    """Emits the primary craftable hull planking (curved bottom) plus hidden V-hull and flat-barge variants (selected with F / Ctrl+right-click, dropping the base block)."""
    drop = [dict(type="block", code=f"{code}-{{{variant}}}")]
    base_attrs = {**attrs, "atlasHullShape": "curved", **hb("planking-shape", groupBy=[f"{code}-*"])}
    block(code, **{"class": "HorizonsHulls.Planking"}, variantgroups=[dict(code=variant, states=states)], shape=dict(base="game:block/basic/cube"), textures=dict(all=dict(base=tex)), attributes=base_attrs, creativeinventory=tabs("*"), drops=drop, sidesolid=dict(all=True), sideao=dict(all=True), rainPermeable=False, lightAbsorption=99, maxstacksize=64, **extra)
    for prof in ("vee", "flat"):
        hidden_attrs = {**attrs, "atlasHullShape": prof, "handbook": dict(exclude=True)}
        block(f"{code}-{prof}", **{"class": "HorizonsHulls.Planking"}, variantgroups=[dict(code=variant, states=states)], shape=dict(base="game:block/basic/cube"), textures=dict(all=dict(base=tex)), attributes=hidden_attrs, creativeinventory={}, drops=drop, sidesolid=dict(all=True), sideao=dict(all=True), rainPermeable=False, lightAbsorption=99, maxstacksize=64, **extra)
hull_block("planking", "wood", TREES, "game:block/wood/planks/{wood}1", dict(canChisel=False, atlasBoard=.06, atlasSewn=True))
# atlasBoard is how many cubic metres of its wood are in one block of the part: planking is five centimetres thick and has ribs behind it, plywood one centimetre on a few laths. Sheet iron is a millimetre on an iron frame.
# Ribs with oiled cloth over them, to be carved into wings and blades: light for its size, and it bears what a wing built that way bears.
block("ribwork", shape=dict(base="game:block/basic/cube"), drawtype="Cube", textures=dict(all=dict(base="game:block/cloth/linen/normal1")), attributes=dict(canChisel=True, atlasDensity=45, atlasStrength=5, **hb("ribwork-use")), creativeinventory=tabs("*"), sidesolid={"all": True}, sideopaque={"all": True}, sounds=SOFT, resistance=1.5, maxstacksize=64, heldTpIdleAnimation="holdbothhands")
hull_block("plywood", "wood", TREES, "game:block/wood/planks/{wood}2", dict(canChisel=False, atlasBoard=.012, atlasMass=1, atlasSewn=True), resistance=1.5)
hull_block("sheet", "metal", ["iron", "steel", "copper"], "game:block/metal/riveted/{metal}3", dict(canChisel=False, atlasMass=11, atlasSewn=True), blockmaterial="Metal", sounds=METAL, resistance=4)
block("timber", **{"class": "HorizonsHulls.Timber"}, variantgroups=[dict(code="wood", states=TREES)], shape=dict(base="block/timber"), textures=dict(all=dict(base="game:block/wood/debarked/{wood}")), attributes=dict(canChisel=False, atlasBoard=.014, handbook=dict(groupBy=["timber-*"])), creativeinventory=tabs("*"), collisionSelectionBox=b(.3, 0, .3, .7, 1, .7), maxstacksize=64, guiTransform=dict(rotation=dict(x=-22, y=-45, z=30), scale=1.5))

# ================================================================ the adze
# A blade that stands across the handle, like a hoe that wood has to fear. Heads are the game's hoe heads. Each stroke takes a chip, and good metal strikes faster.
STONES, METALS = ["chert", "granite", "andesite", "basalt", "obsidian", "peridotite", "flint"], ["copper", "tinbronze", "bismuthbronze", "blackbronze", "gold", "silver", "iron", "meteoriciron", "steel"]
H0 = [9.5, .5, 7.7]
def lying(name, a, b, tex, **k): return box(name, [H0[i] + a[i] for i in range(3)], [H0[i] + b[i] for i in range(3)], tex, **k)
(A / "shapes/item").mkdir(parents=True, exist_ok=True); (A / "shapes/item/adze.json").write_text(json.dumps(dict(textureWidth=16, textureHeight=16, textures=dict(material="game:block/metal/ingot/copper", handle="game:item/tool/handle", rope="game:item/resource/string"), elements=[
    lying("handleA", [-9.5, -.5, -.5], [6.5, 1, 1], "handle"), lying("handleB", [-17.5, -.5, -.5], [-9.5, 1, 1], "handle"), lying("lashA", [3.4, -.7, -.7], [4.2, 1.2, 1.2], "rope"), lying("lashB", [4.6, -.75, -.75], [5.2, 1.25, 1.25], "rope"),
    lying("poll", [5.2, -1.1, 1], [6.4, 1.6, 3], "material"), lying("eye", [5, -1, -.9], [6.6, 1.5, 1.1], "material"), lying("neck", [5.3, -1.3, -3.6], [6.2, 1.8, -.8], "material"),
    lying("bladeA", [5.35, -1.9, -6], [6, 2.4, -3.4], "material", rotationOrigin=[H0[0] + 5.8, H0[1], H0[2] - 3.4], rotationY=10), lying("bladeB", [5.45, -2.2, -7.6], [5.85, 2.7, -5.8], "material", rotationOrigin=[H0[0] + 5.8, H0[1], H0[2] - 3.4], rotationY=16)]), indent=1), "utf-8")
def by(values, stone=None): return {f"adze-{m}": v for m, v in values.items()} if stone is None else {**{f"adze-{m}": v for m, v in values.items()}, "*": stone}
(A / "itemtypes").mkdir(parents=True, exist_ok=True); (A / "itemtypes/adze.json").write_text(json.dumps({"code": "adze", "class": "HorizonsHulls.Adze", "tags": ["tool", "tool-adze"], "maxstacksize": 1, "heldTpUseAnimation": "hoe", "heldTpHitAnimation": "breaktool", "damagedby": ["blockbreaking", "attacking"],
    "behaviors": [dict(name="GroundStorable", properties=dict(layout="WallHalves", wallOffY=1, ctrlKey=True, selectionBox=b(0, 0, 0, 1, .1, 1), collisionBox=b(0, 0, 0, 0, 0, 0)))],
    "variantgroups": [dict(code="material", states=STONES + METALS)], "shape": dict(base="item/adze"), "texturesByType": {"*-flint": dict(material=dict(base="game:block/stone/flint")), **{f"*-{m}": dict(material=dict(base=f"game:block/metal/ingot/{m}")) for m in METALS}, "*": dict(material=dict(base="game:block/stone/rock/{material}1"))},
    "attributesByType": {k: dict(strokeSeconds=v, **hb("adze-blades", groupBy=["adze-*"]), groundStorageTransform=dict(translation=dict(x=0, y=.04, z=-.25), rotation=dict(x=23, y=87, z=-90), scale=.88), toolrackTransform=dict(rotation=dict(y=1, z=-1), translation=dict(x=-.25, y=.6), scale=1.25), rackable=True)
        for k, v in by(dict(copper=.34, gold=.34, silver=.34, tinbronze=.3, bismuthbronze=.3, blackbronze=.28, iron=.22, meteoriciron=.2, steel=.16), .5).items()},
    "durabilityByType": by(dict(flint=60, obsidian=60, copper=250, gold=100, silver=100, tinbronze=350, bismuthbronze=380, blackbronze=420, iron=700, meteoriciron=850, steel=1800), 45), "attackpower": 1.5, "creativeinventory": dict(general=["*"], items=["*"], tools=["*"], mechanics=["*"]),
    "guiTransform": dict(rotate=False, translation=dict(x=0, y=0, z=0), rotation=dict(x=-56, y=-127, z=-180), origin=dict(x=.35, y=0, z=.55), scale=1.3), "groundTransform": dict(translation=dict(x=0, y=0, z=0), rotation=dict(x=0, y=0, z=0), origin=dict(x=.5, y=0, z=.5), scale=3.4), "tpHandTransform": dict(translation=dict(x=-1, y=-.5, z=-.08), rotation=dict(x=90, y=0, z=-5), scale=1)}, indent=1), "utf-8")

# ================================================================ recipes
# The why of each one is in docs/design/crafting.md. Tools go by tag, as in the game's own recipes, so any hammer will do. tests/Crafting tries every one.
def it(code, n=1, **k): return dict(type="item", code="game:" + code, **(dict(quantity=n) if n > 1 else {}), **k)
def bl(code, n=1, **k): return {**it(code, n, **k), "type": "block"}
def tool(what, wear): return dict(type="item", tags=["tool-" + what], isTool=True, toolDurabilityCost=wear)
def rec(pat, out, n=1, group=0, **ing):
    rows = pat.split(","); r = dict(ingredientPattern=pat, width=len(rows[0]), height=len(rows), ingredients={k: v for k, v in dict(H=HAMMER, C=CHISEL, X=SAW, **ing).items() if k in pat}, output=dict(type="block", code=out))
    if n > 1: r["output"]["quantity"] = n
    if group: r["recipeGroup"] = group
    return r
HAMMER, CHISEL, SAW = tool("hammer", 5), tool("chisel", 5), tool("saw", 5); IRON = ["iron", "meteoriciron", "steel"]
def boards(n): return it("plank-*", n)
def nails(n): return it("metalnailsandstrips-*", n, allowedVariants=["copper", "blackbronze", "tinbronze", "bismuthbronze", "iron", "silver", "gold", "meteoriciron", "steel", "electrum", "brass"])
def wood(code, n=1, kind=it): return kind(code, n, name="wood", allowedVariants=TREES)
AXLE, LINEN, ROPE, BRASS, FAT = bl("woodenaxle-ud"), bl("linen-*-down"), it("rope"), it("metalplate-brass"), it("fat-rendered")
R = [rec("HSC,SAS,PNP", "helm-north", S=it("stick", 2), A=AXLE, P=boards(4), N=nails(2)), rec("HSC,RAR,PKP", "capstan", S=it("stick", 4), R=it("rope", 3), A=AXLE, P=boards(4), K=it("anchor-stone")),
     rec("RBR,LLL,LLL", "sail-furled-north", R=ROPE, B=bl("supportbeam-*", 2, allowedVariants=TREES), L=LINEN), rec("HPL,NPL,NPL", "rudder-north", P=boards(4), N=nails(2), L=LINEN), rec("R,R", "rigging", 8, R=ROPE),
     rec("HRX,PPP,PPP", "planking-{wood}", 8, R=it("resin"), P=wood("plank-*", 4)), rec("HFX,PPP,PPP", "planking-{wood}", 8, 1, F=it("fat-rendered", 2), P=wood("plank-*", 4)), rec("GXG,PPP", "plywood-{wood}", 8, G=it("resin"), P=wood("plank-*", 2)), rec("GXG,PPP", "plywood-{wood}", 8, 1, G=it("fat-rendered", 2), P=wood("plank-*", 2)), *[rec("HMC,NSN", f"sheet-{m}", 6, M=it(f"metalplate-{m}"), N=it(f"metalnailsandstrips-{m}"), S=it("stick", 2)) for m in ("iron", "steel", "copper")],
     rec("HC,BB", "timber-{wood}", 4, B=wood("supportbeam-*", kind=bl)),
     rec("HPT,PDP,SPS", "burner", P=it("metalplate-copper"), T=it("solderingiron", isTool=True, toolDurabilityCost=3), D=it("rod-copper", 2), S=it("solderbar-*", 2, allowedVariants=["tin", "silver"])),
     rec("HRC,NMN,RLR", "mouth", R=ROPE, N=nails(1), M=it("rod-*", 2, allowedVariants=["copper", *IRON]), L=LINEN),
     rec("HBC,RMR,IAI", "engine-north", B=bl("verticalboiler-west"), R=it("rod-*", 2, allowedVariants=IRON), M=BRASS, I=it("metalplate-*", 2, allowedVariants=IRON), A=AXLE), rec("HPC,PAP,NPN", "propeller-north", P=boards(4), A=AXLE, N=nails(2)),
     rec("HBC,PGP,PNP", "instruments-north", B=BRASS, G=it("gear-rusty"), P=boards(2), N=it("metalnailsandstrips-brass", 2)), rec("HBC,GRG,PNP", "steersman-north", B=it("metalplate-brass", 2), G=it("gear-rusty"), R=it("rod-copper", 2), P=boards(4), N=it("metalnailsandstrips-brass", 2)),
     rec("HNC,NAN,PNP", "hub-north", N=nails(2), A=AXLE, P=boards(2)), rec("HGC,GAG,NGN", "crossgear", G=bl("angledgears-s"), A=AXLE, N=nails(2)), rec("HGC,PAP,NGN", "gearbox-north", G=bl("angledgears-s"), A=AXLE, P=boards(4), N=nails(2)),
     rec("H_C,PAP,NPN", "pulley-small-north", A=AXLE, P=boards(2), N=nails(2)), rec("HIC,PAP,PIP", "pulley-large-north", I=it("metalnailsandstrips-iron", 2), A=AXLE, P=boards(4)),
     rec("HIC,PRP,PNP", "berth-north", I=it("metalplate-*", 1, allowedVariants=IRON), P=boards(4), R=ROPE, N=nails(2)),
     rec("HRC,SRS,PNP", "boardingladder-north", R=it("rope", 3), S=it("stick", 4), P=boards(2), N=nails(2)),
     rec("HGC,LAL,PNP", "nacelle-north", G=bl("angledgears-s"), L=LINEN, A=AXLE, P=boards(4), N=nails(2)), rec("HLC,PAP,NLN", "stubwing-north", 2, L=LINEN, A=AXLE, P=boards(2), N=nails(1)),
     rec("SLS,FSF", "ribwork", 4, S=it("stick", 4), L=LINEN, F=FAT), rec("HNC,PPP,PNP", "wingroot-north-right", P=boards(2), N=nails(2)),
     rec("HGC,LWA,PNP", "millhead", G=bl("angledgears-s"), L=LINEN, W=bl("windmillrotor-wood-north"), A=AXLE, P=boards(4), N=nails(2))]
R += [rec("KTK,KFK", f"balloon-{c}", 64, K=it(f"cloth-{c}"), T=it("flaxtwine"), F=FAT) for c in COLOURS]
(A / "itemtypes/canvas.json").write_text(json.dumps({"code": "canvas", "class": "HorizonsHulls.Canvas", "maxstacksize": 64, "variantgroups": [dict(code="colour", states=list(COLOURS))], "shape": dict(base="game:item/resource/cloth"), "attributesByType": {f"*-{c}": dict(clothTexture=f"game:block/cloth/linen/{t}", atlasMass=.4, handbook=dict(groupBy=["canvas-*"])) for c, t in COLOURS.items()}, "texturesByType": {f"*-{c}": dict(cloth=dict(base=f"game:block/cloth/linen/{t}"), all=dict(base=f"game:block/cloth/linen/{t}")) for c, t in COLOURS.items()}, "creativeinventory": tabs("*")}, indent=1), "utf-8")
R += [dict(ingredientPattern="KTK", width=3, height=1, ingredients=dict(K=it(f"cloth-{c}"), T=it("flaxtwine")), output=dict(type="item", code=f"canvas-{c}", quantity=8)) for c in COLOURS]
R.append(dict(ingredientPattern="SLS,RLR", width=3, height=2, ingredients=dict(S=it("stick", 2), L=LINEN, R=ROPE), output=dict(type="item", code="hoop", quantity=4)))
R.append(dict(ingredientPattern="LFL,T_T,LFL", width=3, height=3, ingredients=dict(L=it("leather-normal-plain"), F=FAT, T=it("flaxtwine")), output=dict(type="item", code="belt", quantity=2)))
R.append(dict(ingredientPattern="TR,S_", width=2, height=2, ingredients=dict(T=it("hoehead-*", name="material"), R=ROPE, S=it("stick")), output=dict(type="item", code="adze-{material}")))
(A / "recipes/grid").mkdir(parents=True, exist_ok=True); (A / "recipes/grid/parts.json").write_text(json.dumps(R, indent=1), "utf-8")
# what the game's own wooden shafts and gears weigh aboard
(A / "patches").mkdir(exist_ok=True); (A / "patches/weights.json").write_text(json.dumps([dict(op="addmerge", path="/attributes", value=dict(atlasMass=m), file=f"game:blocktypes/mechanics/{f}.json") for f, m in (("axle", 10), ("angledgears", 25), ("windmillrotor", 120))], indent=1), "utf-8")
rest = [dict(op="add", path=f"/{i}/enabled", value=False, file="horizonshulls:recipes/grid/parts.json", condition=dict(when="villagersOff-horizonshulls", isValue="true")) for i in range(len(R))]
(A / "patches/rest.json").write_text(json.dumps(rest, indent=1), "utf-8")
print("parts written")
