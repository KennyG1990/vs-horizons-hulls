# Ship plans: ships that somebody else can build

For [villagers who build ships](https://github.com/KennyG1990/vs-villagers/issues/424). Work and evidence: [issue 24](https://github.com/KennyG1990/vs-horizons-hulls/issues/24).

A plan is one file in `config/shipplans` in the assets of any mod. The first is [the small sailing boat](../../HorizonsHulls/assets/horizonshulls/config/shipplans/small-sailing-boat.json): 11 blocks long and a rudder behind, one mast, 80 blocks.

| In the file | Meaning |
|---|---|
| `levels` | One map for each level, from the keel up. Rows go from north to south, and in a row from west to east. A dot is nothing of the ship. |
| `signs` | Which block a sign stands for. `{wood}` is filled in, `wood` says with what if nobody chooses. |
| `bow` | Where she looks as drawn. A side at the end of a code, such as `helm-east`, turns with her. |
| `water` | The level that lies in the top layer of the water. |

`ShipPlan` in the mod reads the files, turns them and counts the parts. Another mod can as well read the file itself.

## Is she ready?

On the server, `api.ObjectCache["horizonshulls.ready"]` is a `System.Func<BlockPos, string, string[]>`: the place of a capstan and a language. It answers null when she would cast off, or a word and a sentence when not. It changes nothing.

| Word | When |
|---|---|
| `no-capstan` | There is none at that place |
| `scan` | Too large, or grown onto the land. The sentence says what |
| `no-helm` | No helm |
| `not-in-water` | Under less than a third of her keel is water, and she has no balloon with a burner |

Turning the capstan asks the same question, so the two can never disagree. It also asks whether the player may build there.

## For whoever builds from it

- The keel lies in the top layer of the water, so the water must be two deep under at least a third of it.
- Nobody but a player casts off.
- Ropes to a balloon are no blocks, so no plan has them yet.
