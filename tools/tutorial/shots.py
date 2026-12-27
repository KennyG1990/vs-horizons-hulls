"""Writes shots.json: the tutorial's shots in order, with what stands on the picture. Marks of the errand and of the six dials come from the film run's log, so a new take needs no new numbers here.
shots.py TAKE1 TAKE2 LOG   (folders below run/film)"""
import json, re, sys; from pathlib import Path
R = Path(__file__).resolve().parents[2]; one, two = sys.argv[1:3]; log = Path(sys.argv[3]).read_text("utf-8", "ignore"); marks = {}; now = []
for line in log.splitlines():
    if m := re.search(r"MARK (\S+) ([\d.]+)", line): now.append((m[1], float(m[2])))
    elif m := re.search(r"FILMED (\S+):", line): marks[m[1]] = dict(now); now = []
E, D = marks["l-errand"], marks["l-six"]; a, b = lambda n: f"{one}/{n}", lambda n: f"{two}/{n}"; S = []
def shot(id, clip, at, sec, *words, **more): S.append(dict(id=id, clip=clip, **{"from": round(at, 2)}, sec=sec, words=[list(w) for w in words], **more))
# 0. before the title
shot("a1", a("l-hang"), 0, 6.5, (1.2, 4.6, "This is my ship. I built it."), look="lift")
shot("a2", b("l-errand"), E["up"] + 2.5, 5, (.4, 4.2, "This morning I had a stick."))
shot("a3", a("l-away"), 5, 5.5, (.6, 4.4, "#Vintage Story|Nothing to airship"), look="lift")
# 1. nothing
shot("b1", a("l-flax"), .3, 12, (.4, 3.4, "#1|Flax"), (4, 3.6, "Step one: plant flax. Then plant more flax."), (7.9, 3.9, "A balloon is mostly cloth, and cloth is mostly waiting."))
shot("b2", b("l-chop"), 1.5, 10.5, (.3, 3.6, ">Hold left mouse|fell a tree"), (4.6, 5, "While it grows, build the boat. That takes boards. A lot of boards."))
parts = [("Ship planking", "Oak: 45 kilos a block. 24 boards and 1 resin make 8."), ("Plywood", "Kapok: 5 kilos a block. 6 boards and 2 resin make 8."), ("Helm", "8 boards, 6 sticks, 2 nails and strips, 1 wooden axle"), ("Capstan", "8 boards, 6 rope, 4 sticks, 1 wooden axle, 1 stone anchor"), ("Rudder", "12 boards, 4 nails and strips, 3 linen"), ("Balloon burner", "4 copper plates, 4 solder bars, 2 copper rods"), ("Balloon mouth", "3 rope, 2 rods, 2 nails and strips, 1 linen"), ("Steam engine", "1 boiler, 4 plates, 4 rods, 1 brass plate, 1 wooden axle"), ("Propeller", "16 boards, 4 nails and strips, 1 wooden axle"), ("Instrument board", "8 boards, 1 brass plate, 2 brass nails and strips, 1 rusty gear")]
shot("b3", b("l-parts"), 0, 46, *((i * 4.6 + (.2 if i else .5), 3.5, f"={n}|{t}") for i, (n, t) in enumerate(parts)))
# 2. the hull
shot("c1", a("l-hull"), .5, 36, (.4, 3.4, "#2|The hull"), (8.5, 5.2, "Everything weighs what it really weighs. Oak planking: 45 kilos a block."), (13.9, 6, "Kapok plywood: 5. You are building something that has to be lighter than air. Use the plywood."), (4, 4.3, "Floor first, then a rim, so nobody walks off."), (20.2, 5.4, "Anchor capstan at the bow, helm behind it, engine and propeller at the stern."), (26, 5.4, "Burners in the middle, under where the balloon will be."), speed=1.15, crf=18)   # grass from edge to edge: Director takes no more than 200 MB for one clip
shot("c2", "g/overview", .3, 13, (.3, 4, ">Right-click the helm|the ship overview"), (4.6, 7.8, "What she weighs, where she balances, how much she can carry. And whether you should be worried."), crop=[158, 60, 686])
# 3. the balloon
shot("d1", b("l-ring"), 1.4, 3.4, (.1, 3.2, "#3|The balloon"))
shot("d2", b("l-ring"), 4.6, 10, (.2, 4.2, ">Right-click|the ring on the burner, then the cloth on the ring"), (4.5, 5.4, "33 stacks for this ship. The ring tells you how big it gets."))
shot("d3", b("l-ring"), 15.4, 7.2, (.3, 5.6, ">Right-click, empty hand|let it fill"))
shot("d4", a("l-fill"), 2, 34, (1, 4.2, "Now the only magic in this video. It isn't magic."), (5.6, 4, "A block of cold air weighs 1.23 kilos."), (10, 4, "Heat it to a hundred degrees: 0.95."), (14.4, 5, "The difference lifts you. 0.28 kilos a block. That is all you get."), (19.8, 5, "So take ten thousand blocks of it. That carries 2.8 tonnes."), (25.2, 5, "That is why the balloon is that big."), speed=2.12)
# 4. something to push with
shot("e1", "c/propeller", 3.7, 10.5, (.3, 3, "#4|The engine"), (3.6, 6.4, "A balloon goes where the wind goes. If you have other plans, you need an engine."), look="deck", speed=.87)
# 5. up
shot("f1", b("l-launch"), 3, 4.6, (.2, 4.2, ">Right-click the capstan|anchor up"), look="deck")
shot("f2", b("l-launch"), 44, 9, (.3, 4, ">Right-click the helm|take the wheel"), (4.5, 4.2, ">Space|more heat, and up"), look="deck")
shot("f3", a("l-liftoff"), 3, 14, (.4, 3.6, "#5|Up"), (4.6, 4.2, "No spell. No magic block."), (9.2, 4.4, "She floats for the same reason a cork does."))
arrows = {"LIFT": "974,250,974,102", "WEIGHT": "1052,716,1052,864", "THRUST": "1230,694,1378,694", "DRAG": "490,360,342,360"}
shot("f4", a("l-forces"), 1, 27.5, (.4, 3.4, "Four forces fly this ship.", "top"), (4, 23, "!WEIGHT|" + arrows["WEIGHT"]), (6.6, 20.4, "!LIFT|" + arrows["LIFT"]), (4, 5.6, "Weight pulls down. Lift pulls up. A plane has wings for that. You have warm air."), (9.7, 17.3, "!THRUST|" + arrows["THRUST"]), (11.2, 15.8, "!DRAG|" + arrows["DRAG"]), (9.7, 4, "Thrust pushes ahead. Drag holds back."), (13.9, 4, "Lift equals weight: you neither climb nor sink."), (18, 4, "Thrust equals drag: you stop getting faster."), (22.1, 5.3, "Twice the speed, four times the drag. So no, not just another engine."))
# 6. the six-pack
dials = [("speed", "Speed", "How fast the air goes past you. Not the ground.", "The rudder works on air. At zero, the wheel is decoration."), ("horizon", "Horizon", "Nose up, nose down, leaning over.", "The propeller pushes low, the balloon drags high. So she lifts her nose."), ("altitude", "Altitude", "MSL is above the sea. AGL is above whatever you are about to hit.", "Next to a mountain, believe the second one."), ("turn", "Turn", "The needle: how fast you turn.", "The ball: whether you slide sideways. Keep it in the middle."), ("heading", "Heading", "Where the nose points.", "Not always where you are going. Ask the wind."), ("climb", "Climb", "Up or down, and how fast.", "She drags seventeen tonnes of air along. Start early, stop early.")]
PLACE = dict(speed=[1480, 459, 76], horizon=[1644, 459, 76], altitude=[1809, 459, 76], turn=[1480, 645, 76], heading=[1644, 645, 76], climb=[1809, 645, 76]); names = [d[0] for d in dials] + ["end"]
for i, (k, n, x, y) in enumerate(dials): have = D[names[i + 1]] - D[k]; sec = min(have - .3, 13); shot(f"g{i + 1}", b("l-six"), D[k] + .15, round(sec, 1), (.2, sec - .5, f"#{i + 1} of 6|{n}", "dial"), (.5, sec / 2 - .6, x), (sec / 2 + .1, sec / 2 - .4, y), dial=PLACE[k], look="deck")
# 7. the errand
shot("h1", b("l-errand"), 0, 7.6, (.2, 2.8, "#7|The errand"), (3.1, 4.4, "Let her sink. Watch AGL. Drop the anchor, and she stays."), look="deck")
shot("h2", b("l-errand"), E["ladder"], round(E["down"] - E["ladder"], 1), (.2, 5.9, ">Right-click the rail|roll the ladder over the side"), (.9, 4.6, "Two ways down. A rope, if you are in a hurry."), look="deck")
shot("h3", b("l-errand"), E["down"], round(E["turnip"] - E["down"], 1), (.4, 4.6, "A ladder, if you are planning to come back."))
shot("h4", b("l-errand"), E["turnip"], round(min(9, E["up"] - E["turnip"]), 1), (1, 5.6, "This is what we came for."))
up = E["aboard"] - E["up"]; shot("h5", b("l-errand"), E["up"], round(up, 1), (.4, 4, ">Right-click the ladder|take hold. W is up, S is down"), *([(5, min(6, up - 5.4), "Two tonnes of ship. Ten thousand blocks of hot air. One turnip.")] if up > 9 else []))
shot("h6", b("l-errand"), E["aboard"] + .6, 7, (.3, 4.6, ">Ctrl + right-click|roll the ladder in"), look="deck")
# 8. away
shot("i1", a("l-away"), 1, 24, (3, 6, "Horizons & Hulls. RopeWerks. Atlas Core."), (9.6, 5, "All free. Links below."), (15.4, 5.4, "Go and plant some flax."), look="lift")
for s in S:
    for w in s["words"]:
        t = w[2]; w[0], w[1] = round(w[0], 2), round(w[1], 2); assert w[0] + w[1] <= s["sec"] + .01, (s["id"], w, s["sec"])
        if t[0] not in "#!=" and len(re.findall(r"[\w'.,]+", t.split("|")[-1])) / 3.4 + .7 > w[1]: print("too short to read:", s["id"], w)
Path(__file__).with_name("shots.json").write_text(json.dumps(S, ensure_ascii=False, indent=1) + "\n", "utf-8"); print(len(S), "shots,", round(sum(s["sec"] for s in S)), "seconds")
