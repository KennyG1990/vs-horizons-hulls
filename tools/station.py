"""How an airship stays over a place in the wind: the law in HorizonsHulls/src/Station.cs, line by line, on the small copy of the ship's motion in tools/pilotage.py.

  python tools/station.py             from six headings in seven winds: how far she swings out, and how far off she is in the last minute of five
  python tools/station.py 2.24 60     one flight, every twenty seconds: how far off (bow off the wind, steam, rudder)

The numbers in Station.cs were searched on this model with 240 ships of weak and strong engines and rudders, half of them in gusts. The model turns a little faster than the real ship,
so `python tests/server.py hvh` decides, which flies the same headings on a server.
"""
import sys
from math import atan2, cos, degrees, hypot, pi, radians, sin, sqrt
from pilotage import Ship, clamp, wrap

PULL, BRAKE, ACROSS, FASTEST, SIDE_PUSH, INTO_WIND, WASH_MOST, WASH_FROM, WASH_FULL = .00086, .055, .77, 5.95, .57, 2.7, .74, .8, .44


class Station:
    astern = False; left_x = left_z = 0.0

    def work(k, s, wx, wz, dt):
        blows = hypot(wx, wz); ux, uz, fx, fz = wx / blows, wz / blows, cos(s.bow), -sin(s.bow); dx, dz, far, most = s.x, s.z, hypot(s.x, s.z), s.most
        rel = clamp(blows, .8, 6) / 2.5; pull, brake = PULL * rel ** .58, BRAKE * rel ** .06
        down, side, falls, slides = dx * ux + dz * uz, dz * ux - dx * uz, s.vx * ux + s.vz * uz, s.vz * ux - s.vx * uz
        home = min(pull * far, brake * FASTEST) / max(far, .01); along, across = -home * down - brake * falls, -(home * side + brake * slides) * ACROSS
        asks, can = hypot(along, across), .8 * most
        if asks > can: along, across = along * can / asks, across * can / asks
        if far < 25:
            learns = 5e-6 * rel * clamp(1 - hypot(s.vx, s.vz) / .3, 0, 1) * dt; k.left_x = clamp(k.left_x - learns * dx, -.02, .02); k.left_z = clamp(k.left_z - learns * dz, -.02, .02)
        ax, az = along * ux - across * uz + k.left_x, along * uz + across * ux + k.left_z
        # what the air does: here from the model, in the game it is measured
        fore, right = (s.vx - wx) * fx + (s.vz - wz) * fz, -(s.vx - wx) * fz + (s.vz - wz) * fx
        slows, shoves = -.0008 * fore * abs(fore) - .0036 * fore, (-.0046 * right * abs(right) - .0065 * right) * SIDE_PUSH * rel ** -.58
        hold = .0008 * blows * (blows + 4.5) * INTO_WIND * rel ** -.45
        tx, tz = ax - slows * fx + shoves * fz, az - slows * fz - shoves * fx
        want = atan2(-(tz - uz * hold), tx - ux * hold); off = wrap(want - s.bow); facing = cos(off)
        if facing < .1 - .18 * (rel - 1): k.astern = True
        elif facing > .52 * rel ** -.32: k.astern = False
        wash = min(1, WASH_MOST * rel ** .12) * clamp((abs(off) - WASH_FROM) / WASH_FULL, 0, 1) * most; push = (ax * fx + az * fz - slows) / .8          # on the model every push loses a fifth
        push = min(push, -min(.5 * most, wash)) if k.astern else max(push, wash)
        return want, clamp(push, -.5 * most, .9 * most)


def fly(blow, bow, sec=300, dt=.1, tell=False):
    s, k, far, end, wx, wz = Ship(0, 0, radians(bow)), Station(), 0, 0, blow * .894, blow * .447
    for n in range(int(sec / dt)):
        to, push = k.work(s, wx, wz, dt); s.step(wx, wz, push, to, dt); off = hypot(s.x, s.z); far = max(far, off)
        if n * dt >= sec - 60: end = max(end, off)
        if tell and n % 200 == 0: print(f"{n * dt:4.0f} s  {off:5.1f} off ({degrees(wrap(atan2(wz, -wx) - s.bow)):4.0f} {s.thrust / s.most * 100:4.0f}% {s.wheel * 35:4.0f})")
    return far, end


if __name__ == "__main__":
    if len(sys.argv) > 2: print("swung out %.0f, in the last minute %.1f off" % fly(float(sys.argv[1]), float(sys.argv[2]), tell=True)); sys.exit()
    bows = 0, 60, 120, 180, 240, 300; print("bow       " + "".join(f"{b:12}" for b in bows))
    for blow in (1.1, 1.6, 2.24, 3, 4, 5, 6): print(f"wind {blow:4}" + "".join("%7.0f %4.1f" % fly(blow, b) for b in bows))
