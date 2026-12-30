# Beacon: find your way home

A block at the base, a block on the ship, like a VOR. Both are in the mod since 0.1.0-rc.9. This is the plan they were built from, so its numbers are first guesses.

**Goal:** fly far, in fog or at night, and still find home without opening the map.

## Parts

| Block | Where | What it does |
|---|---|---|
| **Beacon** | At your base, best on a tower | Sends as long as an axle turns it, by windmill or water wheel. Has a name. |
| **Receiver** | On the ship, near the helm | Right-click to choose among the beacons it hears. The needle appears with the [gauges](gauges.md). |

## The dial

- **Simple, and on by default:** a marker on the heading dial points to the beacon. Turn until it is at the top. A number shows how far.
- **By course, like a real VOR:** choose the line you want to arrive on, say from the east along the valley. The needle shows which side of the line you are on, and a flag says *to* or *from*.

Text in the game: "A beacon calls in every direction. Turn the ship until the marker is at the top and you are heading home. Wind pushes you aside, so keep correcting."

## Rules

- **Range:** 2,000 blocks from the ground, more from a tower or a hill. The ship hears further the higher it flies.
- **Works far away:** the server keeps a list of beacons, so the base need not be loaded. A beacon keeps the state it had when its surroundings were last loaded.
- **Private at first:** a beacon tells others where you live. Only you and your group hear it, until you open it to all, for a trading post or a harbour.
- **Moving beacons:** one on another ship works too, for finding your friends.

The game already has [Seamarks](https://mods.vintagestory.at/seamarks) for lights you can see from afar. This one is for when you can't see.

## Done when

- A ship 1,500 blocks out, with the base unloaded, finds home by the needle alone, and the robot lands within 30 blocks.
- The marker is within 2 degrees of the true direction.
- A second player outside the group does not hear a private beacon.
- Stop the windmill and the needle drops, with a word saying why.
- 100 beacons cost less than 0.05 ms a tick.
