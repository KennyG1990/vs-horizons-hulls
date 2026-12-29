# Ship overview: weight and balance

What [the window](ship-overview.md) says, and how it is worked out. All places are in the ship's own space.

## Weight

| Name | What it is |
|---|---|
| **Empty weight** | Every block, with the cloth of balloons on ropes (empty shells) |
| **Cargo in chests** | Bounded weight of items and liquids stored inside containers aboard |
| **Load** | What pulls down on ropes, riders aboard, and water in the hull |
| **Weight now** | Empty weight, cargo, and load together |
| **Maximum takeoff weight** | What the balloons lift at 120 °C in today's air at this height, less one percent. The burner's governor refuses to take off with less to spare |
| **Left for cargo** | Maximum takeoff weight less weight now |

On the water, *left for cargo* is what the lowest deck still carries, stowed so that the ship stays level: until the water stands a quarter of a block below the lowest rim, or until the ship is top-heavy and would fall over, whichever comes first.

A load that hangs free counts with its full weight, however it swings at that moment. One that rests on something counts with what it really pulls. A rope to the shore pulls too, but it is no weight: the window says that it is there and leaves it out.

## In the air

A ship hangs from its lift like a lamp. It comes to rest when the centre of gravity is straight below the centre of lift. So the line between the two, drawn in the ship's own space, is the plumb line, and the angle between it and the mast is the lean. That is exact, for small and large angles.

- With the centre of lift not above the centre of gravity there is no such place. The window says so.
- Several balloons: the lift of each, at its own centre.
- **A balloon on ropes** is not nailed on. Ropes that run side by side hold the hull like the seat of a swing: it leans to the side about half as much again as with the balloon sewn on. So the hull, the balloons and whatever hangs below are put to rest on paper, each held by its ropes, and that gives the lean. Where the balloon happens to sway at the moment does not matter.
- From that comes the spot she hangs from: with a balloon in one piece the centre of lift, with one on ropes a lower spot. One more weight anywhere is then a single line of sums, so the window answers while the mouse moves.

## The hook point

A load right below the spot she hangs from changes nothing when the ship hangs level. When it leans, that load makes it lean less. So the hook point is the block nearest to that spot, seen from above, with nothing of the ship below it and something solid to tie a rope to. Cloth and rigging don't count.

Four hooks: the largest rectangle of such blocks whose middle is within half a block of the spot, at most two thirds of the hull long. Any load that pulls on all four alike then pulls at the hook point.

## On the water

Found the way the simulation would find it, on paper: how deep, which way over, and whether it stays there. It uses the same cells and the same water as the physics, so it also holds for large angles.

- **Draught**: from the lowest plank to the water. **Freeboard**: from the water to the lowest rim that it would run in over.
- **Stays upright**: a small push to any side is answered by a push back.
- A weight on the middle of what cuts the surface sinks the ship without tipping it.

## Ballast

Every free place that can be reached on foot from the helm, with something to stand on, is tried. The one that leaves the least lean is taken, then the next, until less than 0.7 degrees are left, 16 pieces are placed, or nothing more can be carried. A last round moves single pieces if that helps.

## Not counted

- Wind, engine, rudder and anchor. They lean a ship as well, and stop when they stop.
- Swinging. A ship swings like a lamp, once in about 30 seconds, and hardly anything stops it. The window says where it would come to rest, and beside it how it lies right now.
- Riders aboard count in `Gather.Of` via `atlas.RidersOn`. Container cargo counts directly in `AtlasCore`'s `Weights.Of(BlockEntity)` and `Paper.Cargo`.
