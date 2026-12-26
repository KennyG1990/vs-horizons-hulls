# Horizons & Hulls

Airships you build from blocks, walk around on and fly yourself.

**Status: release candidate 0.1.0-rc.2**, for Vintage Story 1.22.7 and Atlas Core 0.3.0-rc.3. [How an airship works](docs/design/ship-parts.md), [how to build and test it](tests/README.md), and the [north star](docs/NORTH-STAR.md).

- **Real forces only.** Lift, weight, thrust and drag decide what flies. Hot air lifts what hot air lifts, so a balloon is big and a ship is light.
- **Built from blocks,** launched with the capstan, and turned back into blocks when it has landed. Chests, fires, forges and doors work aboard in flight.
- **Hulls of real wood:** an adze works logs and planks down to boards, slopes and troughs. What is left weighs, floats and leaks as what it is. A platform of whole blocks floats as well.
- **Flown by hand:** helm, six gauges, a clockwork steersman that holds height, heading, speed or a place.
- **Ship overview:** the ship in 3D with its centre of gravity, lift, buoyancy, takeoff weight, hook points and where ballast goes.
- **Air and flight:** a course of 130 pages with moving pictures, in the handbook.
- **Works alone.** With [RopeWerks](https://github.com/KennyG1990/vs-ropewerks) it can also be moored, hoist loads and hang from its balloon on real ropes.

| | |
|---|---|
| Mod ID | `horizonshulls` |
| Pillar | Exploration & Logistics |
| Risk | Very High |
| Gap it claims to fill | Exploration stops at backpacks & static boats; huge 1M-block worlds lack multi-block mobile expedition craft |
| Depends on | [Atlas Core](https://github.com/KennyG1990/vs-atlas-core) |
| Used by | nothing |
| Living Villages link | Coastal ports, NPC river barges, overland merchant wagon routes & harbor shipwright towns (host owns hull/path physics; Sim owns route tariffs & crew roles) |
| What it would prove in the editor | Live moving sub-grid visualizer, center-of-mass/hull overlay, Harmony physics hot-reload, side-by-side Eject motion capture |

## Design

- [Five Ws](docs/design/five-ws.md): who it is for, what it adds, when, where and why
- [Gameplay](docs/design/gameplay.md): what playing it feels like
- [Outcomes](docs/design/outcomes.md): targets, benchmarks and when to stop
- [Technical](docs/design/technical.md): engine work and unproven assumptions
- [Impact](docs/design/impact.md): effects on the rest of the game, balance limits and links to other mods

One of seven mods in the [gameplay mod portfolio](https://github.com/KennyG1990/vs-atlas-core/blob/main/docs/mod-portfolio.md).

## Licence

Copyright (c) 2026 Moshine. All rights reserved. Free to use, to run on servers and to build on. Not to be uploaded again or copied from without my agreement. The whole text: [LICENSE](LICENSE).
