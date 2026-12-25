# How an airship works

Design constraint, 2026-12-24, after flying the first version. Where this differs from the moved Notion pages, this page wins.

- **Real forces only.** Nothing sets a ship's speed or height. Every part pushes, and [Atlas Core](https://github.com/KennyG1990/vs-atlas-core) works out what follows from weight, lift, drag, thrust and floating.
- **Vintage Story, not Minecraft.** Steam, shafts, gears, cloth and rope. Every part moves because of what it does.
- **No typed commands.** Building, launching, flying and turning back into blocks are done with blocks and normal keys.
- **Ships fly first.** The same ship floats when it lands on water.

## The four forces

| Force | Where it comes from |
|---|---|
| **Lift** | Hot air in the balloon is lighter than the air around it. Twice the bag, twice the lift. Hotter air, more lift. |
| **Weight** | Every block, by its material. What lies inside a chest weighs nothing yet. |
| **Thrust** | The propeller throws air backwards. It pushes less the faster you already fly. |
| **Drag** | Air on every outer face, by its angle. A long rounded bag slips through, a flat wall doesn't. |

On water, the hull is carried by the water it pushes aside. A hull with a hole in it fills up and sinks.

## Parts

| Block | What it does |
|---|---|
| **Balloon cloth** | Close it into a bag, any shape, 11 colours, open at the bottom above the burner. As soon as it can hold hot air, the blocks turn into one round balloon, so you see when it is finished. A bag with a hole in its top holds nothing. |
| **Burner** | Heats the bag above it. |
| **Steam engine** | Turns the shaft it is joined to. |
| **Axles and angled gears** | The game's own. They carry the turning to where you want it. |
| **Propeller** | Goes on the end of a shaft. Two on one shaft may turn opposite ways, which cancels the twist on the ship. |
| **Rudder** | Steers with the air that flows past it. It works best behind the propeller. |
| **Sail** | Catches the wind there is. No use straight into it. |
| **Planking** | Tight hull planks in 12 woods. Outer corners are cut to a hull shape. |
| **Timber** | A light beam that joins itself to what it touches: masts, struts, a frame for the shaft. |
| **Rigging** | Rope between hull and balloon. |
| **Helm** | The bow is the way you face when you place it. |
| **Capstan** | Launches the ship, works the anchor, turns the ship back into blocks. |

## Flying

1. Right-click the **capstan**. The ship launches and lies at anchor.
2. Right-click the capstan again to raise the anchor.
3. Right-click the **helm** to take it, and again to let go.
4. **Space** burns, **Shift** lets hot air out. Let go and the ship holds its height.
5. **W** and **S** open and close the steam valve a quarter at a time. S below zero is reverse.
6. **A** and **D** turn the rudder.
7. Land, on water, on the ground or on anything that holds the ship. Then **sneak and right-click** the capstan for blocks.

The dials at the bottom show height, speed, steam, heat, lift against weight, and wind.

## Living and working aboard

Chests, fires, forges and doors work aboard while the ship flies, with the same clicks as ashore. They are the game's own blocks running the game's own code, so most others should too. Ladders probably can't be climbed in flight yet. Place and break blocks in flight, and the ship's weight and balance change at once. How that works: [Atlas Core, live blocks](https://github.com/KennyG1990/vs-atlas-core/blob/main/docs/design/live-blocks.md).

## What follows from the physics

- Too heavy: it stays down, and the dial shows by how much.
- A big bag is a big sail. Wind carries a free ship along, on the water too, so anchor it.
- Climbing and sinking are slow to start and slow to stop, as in a real balloon. Begin early.
- Weight on one side heels the ship. Put the engine low and in the middle.
- Full throttle lifts the nose, because the propeller sits above the hull's middle.
- Air thins and warms near the top of the world, which ends every climb.
- Only the bow touches the cliff: the ship swings round.

## Where we bend reality, and why

| Bend | Reason |
|---|---|
| Air is 250 times as heavy as real air | Real hot air lifts about 0.3 kg per block. A ship would need a bag bigger than a village. The same thick air also pushes, drags and blows, so all forces still fit together. |
| Engine and burner are as strong as that air asks for (0.8 and 3 megawatts) | Otherwise take-off would take minutes. |
| Fuel is free | Left for later, see below. |

## Left for later

Planned next, each with its own page: [controls that stay put, and holds](flight-controls.md), [gauges](gauges.md), [beacon](beacon.md), [alarm](alarm.md), [several balloons and tilting fans](balloons-and-fans.md), and [ropes](https://github.com/KennyG1990/vs-atlas-core/blob/hull-physics/docs/design/ropes.md).

- Fuel for the burner and the engine.
- Damage: a ship that is cut in two stays one body.
- Cargo that weighs something.
- The base game's own axles and mills turning aboard.
- Ships of more than 3,000 blocks, balloon included.
- Boiler and water for the engine.
- Collisions that follow the rounded balloon and the cut planks. They still count as whole blocks.
- A flight with real people on a server across the internet. Two robot players on a separate server, 100 ms away, already fly together.
