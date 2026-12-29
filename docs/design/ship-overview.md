# Ship overview: know your ship without guessing

Requested on 2026-12-25. Built and checked on the server the same day, not looked at in the real game yet. Wanted: a 3D view of the ship to turn and move, with its weight and balance, its size, its takeoff weight, where to hook up a load, and where to put a certain amount of weight.

**Goal:** you see what your ship weighs, what carries it, how it will hang, and where the next crate goes. Before launching as well as in the air.

The sums behind it: [weight and balance](ship-overview-sums.md). What it costs and who works it out: [how it works](ship-overview-how.md).

## Opening it

| Where | How | Why there |
|---|---|---|
| Not launched yet | Right-click the **helm** or the **instrument board**. Or sneak and right-click the **capstan**. | Until now the helm ashore only said "launch first". The capstan is where you stand before casting off. |
| Aboard, anybody | Sneak and right-click the helm or the instrument board, also while somebody else steers | A plain click takes the helm or reads the gauges. |
| At the helm | **F**, then *Ship overview* | The helmsman's window is already there. |

Sneak and right-click on the capstan of a launched ship keeps turning it back into blocks.

## The window

1. **The ship in 3D.** Left mouse button turns it, right button moves it, the wheel zooms. Buttons: Side, Front, Top. The balloon can be hidden, and Top hides it, because it covers the whole deck.
2. **Marks**, each with a plain label and a line to it:

| Mark | Shows |
|---|---|
| Centre of gravity | The middle of all the weight, with what hangs on ropes |
| Centre of lift | Where the balloons pull up |
| Centre of buoyancy | Where the water pushes up |
| Line between them | Upright when the ship hangs or floats level. How it leans stands below the picture, in degrees |
| Hook for one rope | The block below the ship where a load does not tip it, and how far beside the right spot it is |
| Hooks for four ropes | The largest rectangle of blocks around that spot, for a load on four ropes |
| Load here | On the water: cargo on this spot sinks the ship without tipping it |
| Blue frame | The surface of the water |

3. **In the air or on the water.** A ship with a balloon and a burner has both. A button switches.
4. **Numbers** at the right: size of the hull and with its balloon, draught and freeboard, empty weight, load, weight now, lift now and at most, maximum takeoff weight with the outside temperature and height it holds for, what is left for cargo, number of blocks, and the heaviest kinds of blocks.
5. **Ballast.** Type what one piece weighs. The window marks where to put how many so that the ship lies level, and says how it leans then.
6. **Any block.** Point at a block: its name, its weight, and how the ship leans with one more piece of that weight there.

Facts only. Why hot air lifts is a matter for the encyclopedia.

## Decided on the way

- The ship is drawn level, as on a drawing board, and the line between the centres shows the lean. A tilted picture would tilt the other way in half of the views.
- No perspective. Side, front and top are then true to scale, and a block is as long at the bow as at the stern.
- Empty weight is every block, crates included, without the cargo inside them. Container cargo (chests, crates, trunks, barrels, vessels) is counted separately and shown as *Cargo in chests* whenever containers hold cargo, using Atlas Core's bounded stowage scale (~540 kg for a full 16-slot chest of granite/ore, 50 kg for a full 50 L barrel). When a loaded container causes lean, *Show where to put it* suggests moving that container first alongside ballast placements.
- Riders aboard count in physics and external load.
- No new block. The parts that open it are on every ship anyway.

## Done when

Measured on 2026-12-25 with a ship of 3,609 blocks, its balloon once in one piece with it and once on ropes, and a boat of 108. Robot parts `ov`, `ovr`, `ovw`, `ovb`, `ovc`, and the [stage](../../tests/Stage/run.py).

- Weight, centre of gravity, lift and its centre agree with a count block by block. **Yes**, to the kilogram and a hundredth of a block, a tenth on ropes.
- A crate off centre: the ship really hangs within 1 degree of what the window says. In the air, with the balloon on ropes, and on the water. **Yes**: 0.01 degrees apart in one piece, 0.04 on ropes, at most 0.5 on the water.
- 600 kg on a rope at the hook, on a ship that was level before: less than 1 degree. Three blocks beside it: what the window says, within 1 degree. **Yes**: 0.3 degrees, and beside it within 0.02 of what the window says. The same load on four ropes from the four hooks: 0.3 degrees, and all four pull the same within 2 percent.
- Ballast where the window puts it: less than 1 degree left. **Yes**, 0.3 to 0.7.
- Draught within a tenth of a block of the hull in the water. **Yes**, 0.02.
- The same numbers before and after casting off. **Yes**, lift within 1 percent: the air is measured at another moment.
- One request for a ship of 9,000 blocks costs the server less than 10 ms, and nothing while no window is open. **Yes**: 7 ms after a block has changed, otherwise 1.5, and 5 with the balloon on ropes. Of 3,300 blocks: 4.5 and 1.
- In the game: every mark sits on the block it should, at three interface sizes, beside the game's own windows. **Open.** Shown so far on a stand-in with the game's own window elements and shader: marks and blocks agree within 0.4 pixels. `runclient.sh look` opens it in the real game.
