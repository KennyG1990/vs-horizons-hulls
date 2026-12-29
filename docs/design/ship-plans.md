# Ship plans: ships that somebody else can build

For [villagers who build ships](https://github.com/KennyG1990/vs-villagers/issues/424). Work and evidence: [issue 24](https://github.com/KennyG1990/vs-horizons-hulls/issues/24).

A plan is one file in `config/shipplans` in the assets of any mod. Two plans ship with Horizons & Hulls:

- [the small sailing boat](../../HorizonsHulls/assets/horizonshulls/config/shipplans/small-sailing-boat.json): 11 blocks long with rudder behind, one mast, 80 blocks, built afloat in water.
- [the small airship](../../HorizonsHulls/assets/horizonshulls/config/shipplans/small-airship.json): 9 × 5 light plywood & plank-keel gondola (57 placed blocks, room for 2–3 crew) with burner, engine, raised stern propeller tower, rudder, a 1,450-cloth sewn oblong airship envelope on one mouth collar, and 8 crisscrossed flax stay ropes, built on flat dry ground.

| In the file | Meaning |
|---|---|
| `levels` | One map for each level, from the keel up. Rows go from north to south, and in a row from west to east. A dot is nothing of the ship. |
| `signs` | Which block a sign stands for. `{wood}` is filled in, `wood` says with what if nobody chooses. |
| `bow` | Where she looks as drawn. A side at the end of a code, such as `helm-east`, turns with her. |
| `water` | The level that lies in the top layer of the water (for boats; ignored when `site.ground` is true). |
| `balloons` | Optional sewn balloons (`at` = mouth `[x, y, z]` in plan-grid coordinates, `cloth`, `colour`, `stretched`). Sew cloth onto the mouth and inflate before tying stays. |
| `ropes` | Optional ropes (`from`, `to` in plan-grid coordinates; `target` `"balloon"` or `"block"`; `length` where `0` = taut distance; `kind`; `strands`). For `"balloon"`, `to` names a cloth block on the inflated envelope skin (and builders may fall back to the nearest `BlockBalloonCloth` block if a custom cloth count shifts the shell slightly). |
| `site` | Optional site rules: `ground` (dry land vs water), `support` (what may and must not touch the hull before cast-off), and `clearance` (`[minX, maxX, minY, maxY, minZ, maxZ]` clear air box **relative to the capstan** as drawn, enclosing both hull and inflated balloon). |

`ShipPlan` in the mod reads the files, turns blocks/balloons/ropes/clearance cleanly for all four compass headings (`Blocks`, `BalloonsFor`, `RopesFor`, `ClearanceFor`), and counts parts (`Parts` for placed blocks, `Materials` for placed blocks + sewn cloth + rope length). Another mod can also read the JSON files directly.

## Is she ready?

On the server, `api.ObjectCache["horizonshulls.ready"]` is a `System.Func<BlockPos, string, string[]>`: the place of a capstan and a language. It answers null when she would cast off, or a word and a sentence when not. It changes nothing.

| Word | When |
|---|---|
| `no-capstan` | There is none at that place |
| `scan` | Too large, or grown onto the land / touching nearby structures. The sentence says what |
| `no-helm` | No helm |
| `balloon-untied` | An inflated sewn balloon sits overhead without stay ropes connecting it to the hull (`balloon-untied-rigging` without RopeWerks) |
| `not-in-water` | Under less than a third of her keel is water, and she has no attached balloon with a burner (or lifting rotors/wings) |

Turning the capstan asks the same question, so the two can never disagree. It also asks whether the player may build there.

## For whoever builds from a plan

- **Boats (`site.ground == false` or omitted):** The keel lies in the top layer of the water, so the water must be two deep under at least a third of it.
- **Airships (`site.ground == true`):** Build the keel flat on natural ground (grass, soil, sand, or stone). Keep all player-built cradles, scaffolds, and adjacent buildings at least 1 block clear of the hull, because casting off absorbs every touching non-landscape block. Leave the `site.clearance` air envelope clear above the hull so the sewn balloon can inflate unobstructed, then tie every entry in `ropes` before casting off.
- Nobody but a player casts off.
