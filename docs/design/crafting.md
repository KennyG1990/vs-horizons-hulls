# Crafting: how a player gets every part

Requested on 2026-12-25. Work and evidence: [issue 23](https://github.com/KennyG1990/vs-horizons-hulls/issues/23).

**Goal:** every block and item of a ship, and every rope, can be made in survival from things found in survival, with the game's own materials and tools. The handbook page "Ships: Building one" gives the order.

## Rules

- Made like the game's own machines: boards, axles, nails, plates and rods, with a hammer, chisel or saw that wears a little.
- A small sailing boat needs only copper tools. An airship needs iron for its engine.
- Rusty gears are the money of the game, so only the two clockwork parts take any: three in all.
- The balloon must be affordable for someone alone.
- No recipe may clash with one of the game's.

## Ship parts

Each letter group is one kind of ingredient for one crafting. Tools stay.

| Part | Makes | From | Tools | Needs |
|---|---|---|---|---|
| **Planking**, 12 woods | 8 | 24 boards, and 1 resin or 2 fat | hammer, saw | copper |
| **Timber**, 12 woods | 4 | 2 support beams | hammer, chisel | copper |
| **Helm** | 1 | 6 sticks, 8 boards, 1 wooden axle, 2 nails and strips | hammer, chisel | copper |
| **Capstan** | 1 | 4 sticks, 8 boards, 1 wooden axle, 6 rope, 1 stone anchor | hammer, chisel | copper |
| **Rudder** | 1 | 12 boards, 3 linen, 4 nails and strips | hammer | copper |
| **Sail** | 1 | 6 linen, 2 support beams, 2 rope | none | copper, for the beams |
| **Rigging** | 8 | 2 rope | none | stone |
| **Balloon cloth**, 11 colours | 12 | 4 cloth of that colour, 1 flax twine, 1 fat | none | stone for plain, dyes for the rest |
| **Burner** | 1 | 4 copper plates, 2 copper rods, 4 solder bars | hammer, soldering iron | copper and solder |
| **Propeller** | 1 | 16 boards, 1 wooden axle, 4 nails and strips | hammer, chisel | copper |
| **Instrument board** | 1 | 1 brass plate, 8 boards, 2 brass nails and strips, 1 rusty gear | hammer, chisel | brass |
| **Clockwork steersman** | 1 | 2 brass plates, 2 copper rods, 8 boards, 2 brass nails and strips, 2 rusty gears | hammer, chisel | brass |
| **Steam engine** | 1 | 1 boiler, 4 iron plates, 4 iron rods, 1 brass plate, 1 wooden axle | hammer, chisel | iron and brass |
| **Ballast & bilge pump** | 1 | 2 boards, 2 metal plates, 1 wooden axle, 2 nails and strips, 1 metal rod | hammer, saw | copper (up to steel) |
| **Hull sheathing** (`sheet-copper`, `sheet-iron`, `sheet-steel`) | 6 | 1 metal plate, 2 matching nails and strips, 2 sticks | hammer, chisel | copper, iron, or steel |
| **Hull pitch patch** | 2 | 3 boards, 2 flax twine, and 1 resin or 2 rendered fat | none | stone / copper |

Axles, angled gears, the boiler and the stone anchor are the game's own.

## Ropes

| Part | Length | From | Tools | Needs |
|---|---|---|---|---|
| **Reed rope** | 10 | 3 rope | none | stone |
| **Flax rope** | 10 | 9 flax twine | none | stone |
| **Leather rope** | 10 | 2 leather | knife | stone |
| **Iron chain** | 10 | 4 smithed iron chains | hammer | iron |
| **Steel chain** | 10 | 4 smithed steel chains | hammer | steel |
| **Rope ladder**, reed, flax or leather | both coils together | 2 coils, 7 sticks | none | stone |

Two of a kind join into a longer one, up to 60 blocks. A knife cuts one in half, a chisel does it for chains.

## Why it is so

- **Balloon:** the test airship has 227 blocks of cloth. At one cloth a block that took about 900 flax plants. Now it is about 320, and a small first airship less than half of that.
- **Resin or fat:** resin comes back slowly, one lump a week from each leaking log. Fat lets a hull go on without waiting.
- **Sail:** breaking a set sail gives a furled one back, so sails always stack.
- **Coil length:** the recipe makes a coil without a length on it, which counts as 10. With one, the handbook would not show the recipe.

## Checking it

`python tests/Crafting/run.py` starts a stock game server in an empty world. It lays every recipe in the game's crafting grid with every material it accepts, leaves things out, wears the tools, follows each ingredient back to something in the wild, places and breaks every part, and checks the handbook. It needs a build in `run/test/mods-robot`. Two folders as arguments try the assets of another copy of the mods.
