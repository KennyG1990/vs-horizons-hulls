# How a ship works

Design constraint, 2026-12-24. Where this differs from the moved Notion pages, this page wins.

- **Ships fly first.** This is an airship mod. The pitch put airships last, behind wagons and sailing ships, and ruled out free flight. That order is reversed. The same ship also floats when it lands on water. Wagons come later, if at all.
- **No typed commands.** Building, casting off, steering, landing and turning a ship back into blocks are all done with blocks and normal keys.
- **The ship obeys the physics mod.** [Atlas Core](https://github.com/KennyG1990/vs-atlas-core) decides weight, lift, floating, friction and collisions. This mod only heats gas, pushes and turns.

## Parts

| Block | What it does |
|---|---|
| **Helm** | The bow is the way you face when you place it. Right-click to take it, right-click to let go. |
| **Capstan** | Right-click casts off: everything built onto it becomes a ship. Aboard, right-click drops or raises the anchor (it reaches 24 blocks). Landed or afloat, sneak and right-click turns the ship back into blocks. |
| **Gasbag** | Lifts 1.2 tonnes at sea level when heated: about two blocks of planks. |
| **Burner** | Heats every gasbag aboard. One is enough. With a burner and gasbags a ship can cast off from dry land. |
| **Sail** | Goes on top of a mast. Pushes the ship along, more with the wind behind it. |

At the helm: Space up, Shift down, A and D steer, W and S raise and lower the sails.

## Rules that come from the physics

- Heavier than its gasbags can lift: it stays down, and the helm says by how much.
- Air thins with height, so the weight and the number of gasbags decide how high it can go.
- Let go of the keys and it holds its height. It also does with nobody at the helm.
- A ship on the ground does not slide under sail.
- Turning a ship back into blocks squares it to the grid. If there is no room, it shifts by up to two blocks, and otherwise it refuses and says why. Everyone aboard keeps their place on deck.
- You cannot look, dig or build through a ship.

## Left for later

- Fuel for the burner. It burns for free now, which makes flying too easy for survival.
- Propellers, so a ship can fly without wind.
- Tilting under uneven load. Ships always sit level now.
- Building on a ship while it moves, damage, and repairs.
- Hiding the water surface inside a hull. Afloat, the water can show through a low deck.
- A flight with several players on a real server. So far one player has flown it in single-player, and stock servers have run it without players.
