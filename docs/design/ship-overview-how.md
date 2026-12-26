# Ship overview: how it works, and what it costs

For [the window](ship-overview.md).

| Who | Does what |
|---|---|
| **Server** | All the sums. Only it knows the heat in the bags, the weather around the ship and the pull on every rope. |
| **Player's game** | The picture, from the pieces it has already drawn for the world. Turning and zooming ask nobody. |

A ship that is not launched yet has no such pieces. The player's game then finds the build itself, with the same rule as the capstan, and draws it once. No list of blocks goes over the line.

## Messages

| Message | Size | When |
|---|---|---|
| Open or refresh | under 100 bytes | On opening, then every 2 seconds while the window of a launched ship is open |
| Report | 750 bytes at most so far | The answer |
| Ballast question and answer | under 300 bytes | On pressing the button |

- With the window closed nothing is asked, worked out or sent.
- The server answers one player at most every half second, and a click on a build that is not launched at most every 1.5 seconds. Whoever asks more often gets no answer.
- Anybody on or near the ship may ask. Ashore it needs the right to use the capstan, as casting off does.
- What depends on the blocks alone is kept until a block changes: weights, sizes, hook places. A refresh only looks at heat, weather and ropes.
- The heavy part of a build that is not launched is worked out beside the game, not in its turn. What is left in its turn is reading the blocks: 40 to 110 ms for 3,300 to 9,000 blocks, by how busy the PC is. Casting off reads them too.

## Files

| Where | What |
|---|---|
| Atlas Core `Physics/Hydrostatics.cs` | How a body comes to rest on water, on paper |
| Atlas Core `Physics/Rig.cs` | How a hull and everything on ropes come to rest in still air, on paper |
| Atlas Core `Physics/Paper.cs` | Blocks of the world as a body for sums only, and the weight of every cell |
| Atlas Core `Client/Picture.cs` | Bodies drawn into a picture for a window |
| Hulls `src/Overview/` | `Frame`: what follows from the blocks alone. `Gather`: finds all that pulls. `Balance`: the sums, hooks, ballast. `Packets`, `OverviewYard`: the server. `OverviewClient`, `View`, `Art`, `OverviewWindow`: the player's side |
| Hulls `tests/Stage/` | Draws the window without the game |

Drawing: off screen into a picture, once for every change of view, the way the game itself paints items into its atlas. The window then only shows that picture.
