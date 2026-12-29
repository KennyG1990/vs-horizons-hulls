"""How an airship finds its way to a place and stops there: a small copy of its motion, to find the numbers in Steersman.FlyTo.

  python tools/pilotage.py            to a quay and to an open place, in thirteen winds: how many seconds it takes
  python tools/pilotage.py 3 0        one voyage to an open place, every five seconds (wind in blocks/s, along x and z)

Drag, thrust and rudder were fitted to voyages of the robot's ship on a server. They explain about four fifths of its motion, so a number here is a hint and the check on the server (`python tests/server.py vw`) decides.
"""
import sys
from math import atan2, copysign, cos, hypot, pi, sin, sqrt

# the same names and numbers as in Pilotage.cs
BRAKES, LAST_PACE, FASTEST, SETTLES, WASH, SURE_OF_WAY, LEARNS, LEARNS_PUSH, PATIENCE, GIVES_UP, RESTS = .11, .2, 6, 5.5, .2, .15, .4, .08, 200, 180, 60
LEAN_NEAR, LEAN_FAR, WIND_NEAR, WIND_FAR = .5, .35, 2.4, 4
CALM_SETTLES, CALM_LEAN, CALM_SWING, CALM_PATIENCE = 8, 1.25, 1.05, 90


def clamp(v, a, b): return min(b, max(a, v))
def wrap(a): return (a + pi) % (2 * pi) - pi
def lerp(a, b, t): return a + (b - a) * t


class Ship:
    """x and z, bearing as in the game: ahead is (cos, -sin). Thrust is given as an acceleration, most is what the engines have."""
    vx = vz = turning = thrust = wheel = helm = flow = 0.0

    def __init__(s, x, z, bow=0.0, most=.18): s.x, s.z, s.bow, s.most = x, z, bow, most

    def step(s, wx, wz, push, to, dt):
        fx, fz, rx, rz = cos(s.bow), -sin(s.bow), sin(s.bow), cos(s.bow); ux, uz = s.vx - wx, s.vz - wz
        fore, right = ux * fx + uz * fz, ux * rx + uz * rz
        s.thrust += (push - s.thrust) / 2 * dt
        s.flow = .37 * fore + 57 * copysign(sqrt(abs(s.thrust)), s.thrust); power = 8.15e-6 * s.flow ** 2; way = 1 if s.flow > 0 else -1
        # the wheel, as in Steersman.Steer
        off = wrap(to - s.bow); can = clamp(power, 1e-4, .3); fast = copysign(min(.3, sqrt(1.1 * can * abs(off)), 2 * sqrt(can) * abs(off)), off)
        if abs(off) < .2: s.helm = clamp(s.helm + off * .1 * dt, -.6, .6)
        s.wheel += clamp(clamp((fast - s.turning) / (3 * can) + s.helm, -1, 1) * clamp(s.flow / .3, -1, 1) - s.wheel, -1.5 * dt, 1.5 * dt)
        ahead = .8 * s.thrust - .0008 * fore * abs(fore) - .0036 * fore; aside = -.0046 * right * abs(right) - .0065 * right + 12.9 * s.wheel * power * way
        s.vx += (ahead * fx + aside * rx) * dt; s.vz += (ahead * fz + aside * rz) * dt; s.x += s.vx * dt; s.z += s.vz * dt
        s.turning += (s.wheel * power * way - .0077 * s.turning - .0085 * s.turning * abs(fore)) * dt; s.bow = wrap(s.bow + s.turning * dt)


class Clockwork:
    """Steersman.FlyTo, line by line."""
    seen_x = seen_z = other_x = other_z = round = halting = 0.0; swinging = False; along = way = 1

    def fly(c, s, dx, dz, wx, wz, dt, quay=False):
        calm = clamp((1.2 - hypot(wx, wz)) / .4, 0, 1) if quay else 0
        fx, fz = cos(s.bow), -sin(s.bow); far = hypot(dx, dz); ux, uz = dx / max(far, .01), dz / max(far, .01); most = s.most
        ex, ez = s.vx - c.seen_x, s.vz - c.seen_z
        c.seen_x += (.8 * s.thrust * fx + c.other_x + LEARNS * ex) * dt; c.seen_z += (.8 * s.thrust * fz + c.other_z + LEARNS * ez) * dt
        c.other_x = clamp(c.other_x + LEARNS_PUSH * ex * dt, -.3, .3); c.other_z = clamp(c.other_z + LEARNS_PUSH * ez * dt, -.3, .3)
        c.round = c.round + dt if far < 130 else 0 if far > 200 else c.round
        if c.halting <= 0 and calm > 0 and c.round > GIVES_UP: c.halting = RESTS
        if c.halting > 0:
            c.halting -= dt
            if c.halting <= 0 or hypot(s.vx, s.vz) < .3: c.halting, c.round = 0, 60
        pace = 0 if c.halting > 0 else min(FASTEST, sqrt(2 * min(BRAKES, .3 * most) / (1 + max(0, c.round - 60) / lerp(PATIENCE, CALM_PATIENCE, calm)) * max(0, far - 3)) + LAST_PACE)
        settles = lerp(SETTLES, CALM_SETTLES, calm); cx, cz = (ux * pace - s.vx) / settles - c.other_x, (uz * pace - s.vz) / settles - c.other_z
        away = clamp((far - 50) / 60, 0, 1); against = WIND_NEAR + (WIND_FAR - WIND_NEAR) * away; lean = lerp(LEAN_NEAR + (LEAN_FAR - LEAN_NEAR) * away, CALM_LEAN, calm)
        ax, az = ux * pace - against * wx, uz * pace - against * wz; axis = atan2(-az, ax) if hypot(ax, az) > .3 else s.bow
        ahead, aside = cx * cos(axis) - cz * sin(axis), -(cx * sin(axis) + cz * cos(axis))
        c.along = 1 if ahead > .01 else -1 if ahead < -.03 else c.along
        off = wrap(axis + clamp(atan2(aside * c.along, max(abs(ahead), .06)), -lean, lean) - s.bow); push = (cx * fx + cz * fz) / .8
        c.swinging = abs(off) > (.1 - .05 * calm if c.swinging else lerp(.5, CALM_SWING, calm))
        if c.swinging:
            if abs(push) > SURE_OF_WAY: c.way = 1 if push > 0 else -1
            wash = min(WASH, .45 * most); room = wash + max(0, most - wash) * clamp((cos(off) - .6) / .4, 0, 1)
            push = c.way * max(min(c.way * push, room), wash * min(1, abs(off) / .6))
        s.step(wx, wz, clamp(push, -.5 * most, .9 * most), s.bow + off, dt)


def voyage(wx, wz, quay, start=(-190, -20), bow=0.0, most=.18, limit=480, tell=False):
    """To the middle of the world. A quay lies on the side of negative z, so there the ship has to come from positive z."""
    s, c, dt, about = Ship(*start, bow, most), Clockwork(), .1, 0
    for n in range(int(limit / dt)):
        near, speed = hypot(s.x, s.z), hypot(s.vx, s.vz); about = 0 if near >= 40 else about + dt if speed > .15 else about
        if quay and near < 22 and speed < 3.2 and (s.z > 1 or s.z > -4 and abs(s.x) > 10): return n * dt
        if not quay and near < 4.5 + clamp(about / 15 - 2, 0, 8) and speed < 2.2: return n * dt
        # in calm air the hovering takes over at an open place, see tools/hover.py
        if not quay and hypot(wx, wz) < .8 and speed < 2.2 and near < 65: return n * dt + 20 + near / 1.4
        if tell and n % 50 == 0: print(f"{n * dt:4.0f} s  x {s.x:7.1f}  z {s.z:6.1f}  speed {s.vx:5.1f} {s.vz:5.1f}  bearing {s.bow:5.2f}  thrust {s.thrust:5.2f}")
        c.fly(s, -s.x, (0 if not quay else 15 if near > 30 else 6) - s.z, wx, wz, dt, quay)
    return limit


WINDS = [(0, 0), (.5, 2), (0, -3), (3, 0), (-3, 0), (2.5, 2.5), (0, 5), (-2.5, 2.5), (2.5, -2.5), (-2.5, -2.5), (1, 0), (0, 1), (-5, 0)]

if __name__ == "__main__":
    if len(sys.argv) > 2: print(f"there after {voyage(float(sys.argv[1]), float(sys.argv[2]), False, (-150, 0), tell=True):.0f} s"); sys.exit()
    print("wind along x, z    to a quay    to an open place    a thousand blocks"); sums = [0, 0, 0]
    for w in WINDS:
        t = voyage(*w, True), voyage(*w, False, (-150, 0)), voyage(*w, False, (-1070, -10), limit=900); sums = [a + b for a, b in zip(sums, t)]
        print(f"{w[0]:6.1f} {w[1]:6.1f} {t[0]:14.0f} {t[1]:16.0f} {t[2]:20.0f}")
    print(f"{'on average':13} {sums[0] / len(WINDS):14.0f} {sums[1] / len(WINDS):16.0f} {sums[2] / len(WINDS):20.0f}")
