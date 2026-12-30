"""How an airship comes to a place in still air and stays there: the plan in HorizonsHulls/src/Foresight.cs, on a copy of the ship that is a little unlike the one the steersman has in his head.

  python tools/foresight.py             flights from close by and from far off: when she was within 8 blocks for good, how far off she was in the last minute of six, how far she leaned
  python tools/foresight.py 60 -40 .3   one flight, every twenty seconds: where (heading, steam, rudder, how far she leans)   [start x and z in blocks, wind]

Everything that makes this hard is in here: propellers that need ten seconds to turn round, a ship that swings under her balloon once in 22 seconds, hardly any drag at walking pace.
The numbers were measured on a server (HULLSROBOT_TRACE=1 python tests/server.py z5). On the server itself the parts z0, z5, z6, z7 and z9 decide.
"""
import sys
from math import copysign, cos, degrees, hypot, pi, sin, sqrt
from multiprocessing import Pool
from random import Random

KNOTS, TRIES, APART, CLOSE, AT_THE_END, MOVING, COSTS, ROCKS, FOLLOWS, SWINGS, SETTLES = 8, 40, 8, 6, 2, 40, 2, .11, .25, .0824, .007
LOOK = (KNOTS - 1) * APART


def clamp(v, a, b): return a if v < a else b if v > b else v
def far(x, z): return sqrt(x * x + z * z + CLOSE * CLOSE) - CLOSE
def at(plan, t):
    k = t / APART; i = int(k)
    if i >= KNOTS: return plan[KNOTS]
    k -= i; return plan[i] * (1 - k) + plan[i + 1] * k


class Ship:
    """What the steersman believes: most is what her engines give, bite what the rudder does with a stream of one block a second."""
    vx = vz = turning = valve = spin = pitch = swing = 0.0; aside, stream, sleek, leans = 12.9, 58, .0008, 50; follows = FOLLOWS

    def __init__(s, x, z, bow=0.0, most=.178, bite=6.3e-6): s.x, s.z, s.bow, s.most, s.bite = x, z, bow, most, bite

    def step(s, wx, wz, want, turn, dt=1.0):
        fx, fz = cos(s.bow), -sin(s.bow); ux, uz = s.vx - wx, s.vz - wz; fore, right = ux * fx + uz * fz, uz * fx - ux * fz
        s.valve += clamp(want - s.valve, -.5 * dt, .5 * dt); s.spin += s.follows * (s.valve - s.spin * abs(s.spin)) * dt
        push = s.spin * abs(s.spin) * s.most; flow = .2 * fore + s.stream * copysign(sqrt(abs(push)), push); bites = min(.3, s.bite * flow * flow) * turn
        ahead = .78 * push - s.sleek * fore * (abs(fore) + 4.5); aside = s.aside * bites - s.sleek * right * (5.75 * abs(right) + 8.1)
        s.vx += (ahead * fx - aside * fz) * dt; s.vz += (ahead * fz + aside * fx) * dt; s.x += s.vx * dt; s.z += s.vz * dt
        s.turning += (bites - s.turning * (.0077 + .0085 * abs(fore))) * dt; s.bow += s.turning * dt
        s.swing -= (SWINGS * (s.pitch - s.leans * push) + SETTLES * s.swing) * dt; s.pitch += s.swing * dt


class Foresight:
    def __init__(k): k.steam, k.rudder, k.into, k.chance = [0.0] * (KNOTS + 1), [0.0] * (KNOTS + 1), 0.0, Random(5)

    def worth(k, real, wx, wz, steam, rudder):
        c = Ship(real.x, real.z, real.bow, real.most, real.bite); c.vx, c.vz, c.turning, c.valve, c.spin, c.pitch, c.swing = real.vx, real.vz, real.turning, real.valve, real.spin, real.pitch, real.swing; sum = 0
        for i in range(LOOK):
            want = at(steam, i + k.into); c.step(wx, wz, want, at(rudder, i + k.into)); sum += far(c.x, c.z) + COSTS * want * want + ROCKS * c.pitch * c.pitch
        return sum / LOOK + AT_THE_END * far(c.x, c.z) + MOVING * (c.vx ** 2 + c.vz ** 2)

    def second(k, real, wx, wz):
        best = k.worth(real, wx, wz, k.steam, k.rudder); r = k.chance
        for n in range(TRIES):
            much = (.6, .25, .1)[n % 3]; a, b = ([0.0] * (KNOTS + 1), [0.0] * (KNOTS + 1)) if n == TRIES - 1 else (k.steam[:], k.rudder[:])
            first = r.randrange(KNOTS); last = min(KNOTS, first + r.randrange(3)); what = r.randrange(3); s, t = r.uniform(-1, 1) * much, r.uniform(-1, 1) * much * 1.5
            for i in range(first, last + 1):
                if what != 1: a[i] = clamp(a[i] + s, -.5, .9)
                if what != 0: b[i] = clamp(b[i] + t, -1, 1)
            v = k.worth(real, wx, wz, a, b)
            if v < best: best, k.steam, k.rudder = v, a, b
        return at(k.steam, k.into), at(k.rudder, k.into)

    def passes(k, dt):
        k.into += dt
        if k.into >= APART: k.into -= APART; k.steam = k.steam[1:] + [0.0]; k.rudder = k.rudder[1:] + [0.0]


def fly(job, tell=False):
    x, z, vx, vz, bow, wind, most, follows, limit = job; s = Ship(x, z, bow, most); s.vx, s.vz, s.follows = vx, vz, follows; k = Foresight(); back = end = lean = 0
    for t in range(limit):
        steam, turn = k.second(s, wind, 0)
        for _ in range(4): s.step(wind, 0, steam, turn, .25)
        k.passes(1); off = hypot(s.x, s.z); lean = max(lean, abs(s.pitch))
        if off > 8: back = t + 1
        if t >= limit - 60: end = max(end, off)
        if tell and t % 20 == 0: print(f"{t:4} s  {off:5.1f}  ({s.x:.0f} {s.z:.0f})  heading {degrees(s.bow) % 360:3.0f}, steam {steam * 100:.0f}, rudder {turn * 35:.0f}, leans {s.pitch:.0f}")
    return back, end, lean


if __name__ == "__main__":
    if len(sys.argv) > 2: fly((float(sys.argv[1]), float(sys.argv[2]), 0, 0, 0, float(sys.argv[3]) if len(sys.argv) > 3 else 0, .178, .25, 360), True); sys.exit()
    r = Random(1); jobs = []
    for i in range(16):
        a, q, h = (r.uniform(0, 2 * pi) for _ in range(3)); d, v = (r.uniform(0, 15), r.uniform(0, .8)) if i % 2 else (r.uniform(30, 100), r.uniform(0, 2))
        jobs.append((d * cos(a), d * sin(a), v * cos(q), v * sin(q), h, (0, .3, .6, .85)[i // 2 % 4], (.12, .18, .28)[i % 3], (.18, .25, .35)[i // 3 % 3], 360))
    with Pool(4) as p:
        for j, (back, end, lean) in zip(jobs, p.imap(fly, jobs)): print(f"from {hypot(j[0], j[1]):3.0f} blocks, wind {j[5]:4}, engines {j[6]:.2f}: there after {back:3} s, then at most {end:4.1f} off, leaned {lean:.0f} degrees")
