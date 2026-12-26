# Balloons, nacelles, and propellers that lift

Requested on 2026-12-24, widened on 2026-12-25. A plan. What flies today: one airship in real air, 2.1 tonnes under a balloon of 9,200 blocks.

**Goal:** many ways to stay up, combined by the player like parts of a kit. Nothing is faked: [real air](https://github.com/KennyG1990/vs-atlas-core/issues/63) carries, holds back and pushes everything.

## What real air allows

Worked out for sea level and 15 degrees. In a hot place or high up it is less.

| Way to lift | Lifts |
|---|---|
| Hot air at 100 degrees | 0.28 kg for every block of the balloon |
| One steam engine (112 kilowatts, 250 kg) on a propeller 3 blocks wide | 360 kg |
| The same on one 6 blocks wide | 560 kg |

So a small steam propeller helps a balloon, and carries no ship alone. Large rotors do: [blades you shape](blades-you-shape.md). Big and slow beats small and fast. A balloon twice as wide, high and long lifts eight times as much.

The air in and around a balloon weighs nothing and still has to be moved along: 16 tonnes of it for that ship of 2.1.

## Several balloons

1. **Its own heat for each balloon.** Today all burners warm all bags together. A burner should warm the bag above it. Then the ship can level itself: more heat in front lifts the nose.
2. **On ropes of any length.** A big one 70 blocks up and small ones 25 up. One balloon on ropes flies already, as a body of its own that sways and lags behind in a turn. Missing: several at once at different heights, and ropes longer than 60 blocks.
3. **On arms.** Ten blocks out and fifteen up, each with its burner below.

## Nacelles

A nacelle is a pod on an arm out from the hull. It is shaped like a drop, because a blunt box costs much more. It carries a propeller, an engine, a burner or a balloon of its own.

- **Fixed or on a hinge.** On a hinge it swings between ahead, up and back while flying. What swings it is a shaft with gears, or a rope over a pulley, not a command.
- **The shaft runs in along the hinge,** as in real tiltrotors, so the propeller keeps turning while it tilts.
- **Belt and pulleys** carry the engine's power across a gap, to the end of an arm. A big pulley on a small one turns faster with less force.
- Two that turn opposite ways, or the ship spins. The twist is already in the physics.

## Wings and brakes

- **Wings** carry more the faster the ship goes, and stall when they are too steep.
- **Speed brakes:** boards that stand up in the wind, and propellers that push backwards. Running a propeller backwards works today: from full speed the ship stands after 160 blocks.

## Order

1. Heat for each balloon, and a test ship with two.
2. Propellers that face up, fixed.
3. The hinge, moved by gears or rope.
4. Nacelles: a drop-shaped housing, arms, belts.
5. Several balloons on ropes, up to 70 blocks long.
6. Wings, then brakes.

## Done when

- A ship with a small balloon at each corner flies level with a heavy crate on one side.
- With two lifting propellers a balloon ship takes off with more load than without them, by as much as the sum says.
- Propellers tilt from up to ahead in flight and the ship loses less than 5 blocks of height.
- A propeller stops when its belt or shaft is broken in flight, and the ship tips the way it should.
- A big balloon 70 blocks up and two small ones 25 up carry one hull, sway in a gust, and survive a restart.
- A wing lifts what its area, its angle and the speed say, within 5 percent, and stalls.
