"""How a ship stays over one spot in light air: a small copy of its sideways motion, to find the numbers in Steersman.InLightAir.

  python tools/hover.py            every wind from every side: how far off, how long until it is back
  python tools/hover.py 0.4 90     one flight, second by second (wind in blocks/s, where it blows to in degrees)

The ship's own numbers come from `python tests/server.py fit`. Against the real server the results differ by about a fifth.
"""
import sys
from math import asin, atan2, copysign, cos, degrees, hypot, pi, radians, sin, sqrt
from multiprocessing import Pool

MASS, INERTIA, AIR, PROPELLER, ARM, STEP = 13107, 251389, 288, 3, 9.3, .05


def clamp(v, a, b): return min(b, max(a, v))
def wrap(a): return (a + pi) % (2 * pi) - pi


class Ship:
    x = z = vx = vz = bow = turning = shaft = steam = rudder = wheel = valve = pushes = flow = drag = 0.0

    def step(s, wx, wz, dt=STEP):
        c, n = cos(s.bow), sin(s.bow); ux, uz = s.vx - wx, s.vz - wz
        fore, port = ux * c - uz * n, -ux * n - uz * c; u = hypot(fore, port); side = abs(port) / u if u > 1e-6 else 0
        s.drag = (.16 + .05 * side) * fore * (u + .5); ap = -(.24 + .6 * max(0, side - .6)) * port * (u + .5)
        # engine and propeller, as in Ship.Engines
        s.steam += clamp(s.valve - s.steam, -.6 * dt, .6 * dt); D = PROPELLER; t = s.shaft / (2 * pi) * D
        thrust = .13 * AIR * D * D * abs(t) * (t - fore / 1.25)
        load = .085 * AIR * D ** 3 / (2 * pi) * (t * abs(t) - fore * abs(fore) / 1.35 ** 2 * (1 if t >= 0 else -1))
        s.shaft += (s.steam * min(30e3, 800e3 / max(1, abs(s.shaft))) - load) / 2300 * dt; slow = (3450 if s.steam == 0 else 700) / 2300 * dt
        s.shaft = 0 if abs(s.shaft) <= slow else s.shaft - copysign(slow, s.shaft)
        push = fore * abs(fore) + 2 * thrust / (AIR * pi * D * D / 4); s.pushes = thrust / MASS
        # rudder, as in Ship.Rudders
        s.rudder += clamp(s.wheel * .611 - s.rudder, -1.1 * dt, 1.1 * dt)
        s.flow = fore + .85 * (copysign(sqrt(abs(push)), push) - fore) if abs(thrust) > 5 else fore
        across = s.turning * ARM - port; v = hypot(s.flow, across); f = 0
        if v > .02: q = (across * cos(s.rudder) - s.flow * sin(s.rudder)) / v; f = copysign(.5 * AIR * 3.6 * v * v * min(1.2, 3 * abs(q)), q)
        af = s.pushes - s.drag + f * sin(s.rudder) / MASS; ap += f * cos(s.rudder) / MASS
        s.turning += (-ARM * f * cos(s.rudder) / INERTIA - (.2 + abs(s.turning)) * s.turning + .008 * fore * port) * dt; s.bow = wrap(s.bow + s.turning * dt)
        s.vx += (af * c - ap * n) * dt; s.vz += (-af * n - ap * c) * dt; s.x += s.vx * dt; s.z += s.vz * dt


class Clockwork:
    """The same as Steersman.InLightAir, line by line."""
    upx = upz = helm = valve = 0.0; fetching = spinning = astern = False

    def work(k, s, wx, wz, dt=STEP):
        dx, dz, blows, c, n = -s.x, -s.z, hypot(wx, wz), cos(s.bow), sin(s.bow); far = hypot(dx, dz)
        if blows > .08: k.upx, k.upz = -wx / blows, -wz / blows
        else:
            k.fetching = far > (.3 if k.fetching else 1); end = 1 if dx * c - dz * n >= 0 else -1
            if not k.fetching: k.upx, k.upz = c, -n
            elif far > .6 or not (k.upx or k.upz): k.upx, k.upz = end * dx / far, end * dz / far
        aside, slides = dx * k.upz - dz * k.upx, s.vx * k.upz - s.vz * k.upx
        lean = asin(clamp(.078 * (aside - 9 * slides) / max(blows, .4), -.75, .75)) if blows > .08 else 0
        off = wrap(atan2(-k.upz, k.upx) + lean - s.bow); ahead = clamp(.15 * (dx * c - dz * n), -.88, .88) - (s.vx * c - s.vz * n)
        k.spinning = abs(off) > (.46 if k.spinning else 1.03)
        if k.spinning:
            k.astern = s.pushes - ahead > (-1 if k.astern else 1); want = -.73 if k.astern else .73
            wheel = (clamp(.39 * off, -.25, .25) - s.turning) / .04
        else:
            k.astern = False; want = s.drag + .54 * ahead
            k.helm = clamp(k.helm + off * .1 * dt, -.4, .4); wheel = 3.2 * off - 3 * s.turning + k.helm
        s.wheel += clamp(clamp(wheel, -1, 1) * clamp(s.flow / .3, -1, 1) - s.wheel, -1.5 * dt, 1.5 * dt)
        lacks = (want - s.pushes) * MASS / 30e3; steam = k.valve + 2.2 * lacks
        if -.5 < steam < 1: k.valve = clamp(k.valve + .07 * lacks * dt, -.5, 1)
        s.valve = clamp(steam, -.5, 1)


def fly(wind, to, gust=0, adrift=0, tell=False):
    s, k, swung, back, worst = Ship(), Clockwork(), 0, 0, 0
    for i in range(int(210 / STEP)):
        t = i * STEP; v, a = wind + gust * sin(t * .35), radians(to + gust * 12 * sin(t * .1)); w = v * cos(a), v * sin(a)
        if i == 0: s.vx, s.vz = (adrift * .6, adrift * .8) if adrift else w
        k.work(s, *w); s.step(*w); off = hypot(s.x, s.z)
        if t < 90: swung = max(swung, off); back = t if off > 2 else back
        else: worst = max(worst, off)
        if tell and i % 60 == 0: print(f"{t:4.0f} s ({s.x:5.1f},{s.z:5.1f}) heading {degrees(s.bow):5.0f} pushes {s.pushes:5.2f} steam {s.valve * 100:4.0f} rudder {degrees(s.rudder):4.0f}")
    return swung, back, worst


def one(a): return a, fly(*a)


if __name__ == "__main__":
    if len(sys.argv) > 2: print("swung out %.1f, back after %.0f s, then at most %.2f off" % fly(*map(float, sys.argv[1:]), tell=True)); sys.exit()
    with Pool(8) as p: all_ = p.map(one, [(w, to, g * w, d) for w in (0, .1, .2, .4, .7, 1, 1.2, 1.6) for to in (0, 50, 120, 180, 250) for g, d in ((0, 0), (.25, 0), (0, .5), (.3, .8))])
    for w in sorted({a[0] for a, _ in all_}):
        r = [x for a, x in all_ if a[0] == w]; print(f"wind {w}: swings out {max(x[0] for x in r):4.1f}, back after {sum(x[1] for x in r) / len(r):3.0f} s, then at most {max(x[2] for x in r):.1f} off, usually {sum(x[2] for x in r) / len(r):.1f}")
