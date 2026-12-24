"""Writes the shapes, block types and recipes of the ship parts. Run it after changing a part: python tools/make_parts.py"""
import json, math
from pathlib import Path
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
shape("flame", *[box(f"f{i}{a}", [8 - r, y0, 8 - r], [8 + r, y1, 8 + r], t, glow=255, rotationOrigin=[8, 0, 8], rotationY=a + 13 * i) for a in (0, 45) for i, (r, y0, y1, t) in enumerate([(1.5, 10.4, 15, "hot"), (2.3, 13, 20, "hot"), (1.9, 19, 26, "glow"), (1.2, 25, 31, "glow"), (.6, 30, 35, "glow")])])

# ---- rope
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
facing("helm", "helm", 60, b(.15, 0, .15, .85, 1.2, .85), .95, .6, **{"class": P})
facing("engine", "engine", 800, b(.08, 0, 0, .92, 1.55, 1), .62, 1.1, blockmaterial="Metal", sounds=METAL, resistance=5, **{"class": "HorizonsHulls.Engine"})
facing("propeller", "propeller", 150, b(.3, .3, 0, .7, .7, 1), .52, .5, b(.1, .1, .2, .9, .9, .8), **{"class": "HorizonsHulls.Propeller"})
facing("rudder", "rudder", 90, b(.42, 0, 0, .58, 1, 1), .5, .5, b(.35, 0, 0, .65, 1, 1), **{"class": "HorizonsHulls.Rudder"})
block("capstan", **{"class": P}, shape=dict(base="block/capstan"), textures=dict(black=dict(base=TEX["black"])), attributes=dict(atlasMass=150), creativeinventory=tabs("*"), collisionSelectionBox=b(.1, 0, .1, .9, .9, .9), guiTransform=dict(scale=1.1, origin=dict(x=.5, y=.5, z=.5)))
block("burner", **{"class": "HorizonsHulls.Burner"}, shape=dict(base="block/burner"), textures={t: dict(base=TEX[t]) for t in ("glow", "hot")}, attributes=dict(atlasMass=120), creativeinventory=tabs("*"), collisionSelectionBox=b(.1, 0, .1, .9, .85, .9), guiTransform=dict(scale=1.15, origin=dict(x=.5, y=.45, z=.5)), blockmaterial="Metal", sounds=METAL)
block("rigging", **{"class": "HorizonsHulls.Rigging"}, shape=dict(base="block/rigging"), attributes=dict(atlasMass=2), creativeinventory=tabs("*"), collisionbox=None, selectionbox=b(.38, 0, .38, .62, 1, .62), climbable=True, blockmaterial="Cloth", sounds=SOFT, resistance=.4, maxstacksize=64, guiTransform=dict(rotation=dict(x=0, y=0, z=35), scale=1.4))
sails = {f"*-{st}-{s}": dict(base=f"block/sail-{st}", rotateY=r) for st in ("furled", "half", "full") for s, r in TURN.items()}
block("sail", **{"class": "HorizonsHulls.Sail"}, behaviors=[dict(name="HorizontalOrientable", properties=dict(dropBlockFace="north"))], variantgroups=[dict(code="state", states=["furled", "half", "full"])] + SIDES, shapeByType=sails, attributes=dict(atlasMass=120), creativeinventory=tabs("sail-furled-north"),
      collisionSelectionBox=b(.3, 0, .3, .7, 1, .7), drops=[dict(type="block", code="sail-furled-north")], guiTransform=dict(rotation=dict(x=-22.6, y=-45.3, z=0), scale=.42, origin=dict(x=.5, y=.6, z=.3)))
COLOURS = dict(plain="normal1", red="red", blue="blue", green="green", yellow="yellow", white="white", black="black", brown="brown", orange="orange", purple="purple", gray="gray")
block("balloon", **{"class": "HorizonsHulls.BalloonCloth"}, variantgroups=[dict(code="colour", states=list(COLOURS))], shape=dict(base="game:block/basic/cube"), texturesByType={f"*-{c}": dict(all=dict(base=f"game:block/cloth/linen/{t}"), rope=dict(base=TEX["rope"])) for c, t in COLOURS.items()},
      attributes=dict(atlasMass=4, atlasCloth=True), creativeinventory=tabs("*"), sidesolid=dict(all=True), sideao=dict(all=True), rainPermeable=False, lightAbsorption=2, blockmaterial="Cloth", sounds=SOFT, resistance=.5, maxstacksize=64)
TREES = ["oak", "birch", "maple", "pine", "acacia", "kapok", "baldcypress", "larch", "redwood", "ebony", "walnut", "purpleheart"]
block("planking", **{"class": "HorizonsHulls.Planking"}, variantgroups=[dict(code="wood", states=TREES)], shape=dict(base="game:block/basic/cube"), textures=dict(all=dict(base="game:block/wood/planks/{wood}1")), attributes=dict(atlasMass=100, atlasSewn=True), creativeinventory=tabs("*"), sidesolid=dict(all=True), sideao=dict(all=True), rainPermeable=False, lightAbsorption=99, maxstacksize=64)
block("timber", **{"class": "HorizonsHulls.Timber"}, variantgroups=[dict(code="wood", states=TREES)], shape=dict(base="block/timber"), textures=dict(all=dict(base="game:block/wood/debarked/{wood}")), attributes=dict(atlasMass=30), creativeinventory=tabs("*"), collisionSelectionBox=b(.3, 0, .3, .7, 1, .7), maxstacksize=64, guiTransform=dict(rotation=dict(x=-22, y=-45, z=30), scale=1.5))

# ================================================================ recipes
PL, ST, RO, LI = dict(type="block", code="game:planks-*-ud"), dict(type="item", code="game:stick"), dict(type="item", code="game:rope"), dict(type="block", code="game:linen-*-down")
def plate(m): return dict(type="item", code=f"game:metalplate-{m}")
def rec(pat, out, n=1, **ing):
    rows = pat.split(","); r = dict(ingredientPattern=pat, width=len(rows[0]), height=len(rows), ingredients=ing, output=dict(type="block", code=out)); 
    if n > 1: r["output"]["quantity"] = n
    return r
AX, GE = dict(type="block", code="game:woodenaxle-ud"), dict(type="block", code="game:angledgears-s")
R = [rec("SPS,PSP,SPS", "helm-north", P=PL, S=ST), rec("SRS,PRP,PPP", "capstan", P=PL, S=ST, R=RO), rec("RPR,LLL,LLL", "sail-furled-north", P=PL, R=RO, L=LI),
     rec("P_P,PPP,_P_", "burner", P=plate("copper")), rec("CCC,IGA,III", "engine-north", C=plate("copper"), I=plate("iron"), G=GE, A=AX), rec("_P_,PAP,_P_", "propeller-north", P=PL, A=AX), rec("PLL,PLL,PLL", "rudder-north", P=PL, L=LI),
     rec("R,R", "rigging", 8, R=RO), rec("PPP,PBP,PPP", "planking-{wood}", 8, P=dict(type="block", code="game:planks-*-ud", name="wood", allowedVariants=TREES), B=dict(type="item", code="game:resin")),
     rec("P,B,P", "timber-{wood}", 6, P=dict(type="block", code="game:planks-*-ud", name="wood", allowedVariants=TREES), B=dict(type="item", code="game:resin"))]
R += [rec("CC,CC", f"balloon-{c}", 4, C=dict(type="item", code=f"game:cloth-{c}")) for c in COLOURS]
(A / "recipes/grid").mkdir(parents=True, exist_ok=True); (A / "recipes/grid/parts.json").write_text(json.dumps(R, indent=1), "utf-8")
# what the game's own wooden shafts and gears weigh aboard
(A / "patches").mkdir(exist_ok=True); (A / "patches/weights.json").write_text(json.dumps([dict(op="addmerge", path="/attributes", value=dict(atlasMass=m), file=f"game:blocktypes/mechanics/{f}.json") for f, m in (("axle", 60), ("angledgears", 120))], indent=1), "utf-8")
print("parts written")
