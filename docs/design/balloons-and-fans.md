# Several balloons, and fans that tilt

Asked for by Ken on 2026-12-24. A plan, nothing here is built yet. All numbers are first guesses.

**Goal:** more ways to stay up than one big bag. Small balloons where you want them, and fans you can turn from pushing forward to pushing up, like a quadcopter.

## Several balloons

The physics already adds up every bag on a ship, each one lifting at its own place. No test has flown a ship with two.

1. **Its own heat for each balloon.** Today all burners warm all bags together. A burner should warm the bag above it. Then the ship can level itself: more heat in front lifts the nose, more on the left lifts the left side.
2. **Small balloons on arms**, like nacelles. A timber arm out from the hull, a burner at its end, a small bag above.
3. **Balloons on ropes of a length you set.** A *balloon winch* on deck, and you pay out or haul in rope, 2 to 20 blocks. Small ones can ride below the big one or beside it. Such a balloon is a body of its own, held only by its rope, so it sways, lags behind in a turn and can bump into things. It carries its own small burner, worked from the helm.

Atlas Core already has a rope joint that only pulls when it is tight. A body may have 12 joints.

## Fans that tilt

| Block | What it does |
|---|---|
| **Fan** | A propeller that can also point up or down. Today's only stands upright. |
| **Tilting mount** | Carries a fan on a hinge. The shaft runs in along the hinge, as in real tiltrotors, so the fan keeps turning while it tilts. |
| **Belt and pulleys** | Carry the engine's power across a gap, to the end of an arm. A big pulley on a small one turns faster with less force. |

- One turn of the mouse wheel at the helm tilts all fans together, from forward through up. The hotbar is not needed there. The [gauges](gauges.md) show the angle.
- With three or four fans around the middle, the governor gives each a little more or less bite and keeps the ship level. The blades change their angle, since all fans share one shaft.
- Fans turn in opposite pairs, or the ship spins. The twist is already in the physics.
- Two fans hold the ship up but don't stop it from tipping. A balloon above or weight below does.
- A fan close to the ground or under a deck works differently in real life. Left out at first.

## What one steam engine can lift

Worked out from the propeller in the mod today, 3 blocks wide, standing still at sea level, nothing lost in gears. Not tried in the game.

| Fans on one engine | Lift |
|---|---|
| 1 | 8.2 tonnes |
| 2 | 10.4 tonnes |
| 3 | 11.9 tonnes |
| 4 | 13.1 tonnes |

The airships in our tests weigh about 13 tonnes. So four fans on one engine only just carry one without a balloon, with nothing left for climbing or flying forward. A real quadcopter ship needs two engines or more, or a balloon that carries most of the weight. Several small fans beat one, as in real life.

## Order

1. Heat for each balloon, and a test ship with two.
2. Fans that point up, fixed.
3. The tilting mount and the governor for three and four fans.
4. Belts.
5. Balloons on ropes, with the [rope mod](https://github.com/KennyG1990/vs-atlas-core/blob/hull-physics/docs/design/ropes.md).

## Done when

- A ship with a small balloon at each corner flies level with a heavy crate on one side.
- A ship with four fans and no balloon takes off, stays level within 3 degrees and lands.
- Fans tilt from up to forward in flight and the ship loses less than 5 blocks of height.
- A fan stops when its belt or shaft is broken in flight, and the ship tips the way it should.
- A balloon on a rope is let out to 20 blocks, hauled in, and survives a restart in between.
