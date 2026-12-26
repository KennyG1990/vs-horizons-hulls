# Controls that stay put, and holds

Asked for by Ken on 2026-12-24, after flying the airship. Built on 2026-12-25, except nose and heel trim. The feel is still to be tuned in flight.

**Goal:** set the ship up, take your hands off, walk about on deck, and it keeps doing what you set.

## Controls

| Control | Before | Now |
|---|---|---|
| **Rudder** (A, D) | Goes fully over in half a second, and back to the middle when you let go | A tap moves it 5 degrees. Holding the key moves it slowly, 2 seconds from the middle to full. **It stays where you leave it.** It stops for a moment in the middle, and A and D together bring it back there. |
| **Steam** (W, S) | Four steps forward, two back. Stays. | A tap is 5 percent, holding moves on. Stays. Stops at zero before reverse. |
| **Altitude** (Space, Shift) | Climbs or sinks while held, then should hold its altitude | The same, and the held altitude shows as a marker on the altimeter |
| **Climb trim** | None | A steady climb or sink, set in the window behind F in steps of a quarter block a second. Touching down ends it and puts the burner out. |
| **Nose and heel trim** | None. You move weight about. | Not built. Heat the front, back, left or right balloon more. Needs [several balloons](balloons-and-fans.md). |

Letting go of the helm changes nothing either.

**Why it felt like falling.** After a climb the burner had let out too much air: the ship ran on 3.5 blocks and then dropped back almost one. And Space let go before the ship was off the water never lifted it at all. Now it levels off without dropping back, and a tap of Space is enough to rise to three blocks. A third cause sat in Atlas Core: every block set down aboard made the ship hop 1.6 blocks.

## Holds

| Hold | Works with | Cannot when |
|---|---|---|
| **Altitude**, above the sea (MSL) | Burner and vent | The ship is too heavy or the air too thin |
| **Heading** | Rudder | No air flows past the rudder, or the wind is stronger |
| **Speed** | Steam valve | The engine has no more to give |
| **Place** | Turns the bow into the wind and runs the propeller against it. With [tilting fans](balloons-and-fans.md) the ship can face any way. | The wind is faster than the ship |

- A hold only moves the valves and the rudder that you could move yourself. It never moves the ship. When the forces are not there it keeps trying, and its lamp turns orange. The [alarm](alarm.md) will say so aloud.
- Touching a control takes it back and ends only that hold, with a bell.
- Holds stay on when you leave the helm, and after saving and loading.
- To stay over a spot in wind the ship first has to turn into it. While it does, it drifts off (5 to 20 blocks in a breeze, 20 to 40 in half a gale) and is back within about a minute.
- In light air it turns on the spot, ahead and astern by turns, as captains do in a harbour, and then holds on with 2 to 6 percent of steam. The numbers for that come from [tools/hover.py](../../tools/hover.py), a small copy of the ship's sideways motion.
- For staying over a spot there is also the anchor, on up to 32 blocks of rope.

**Switching them:** at the helm, F opens a small window of icons, the way it does for the game's own rope and chisel. No typed commands.

**The part:** a *steersman*, a brass clockwork box beside the helm. Without it the controls still stay put, but only the altitude is held.

## Done when

- A rudder set to 10 degrees is still there after a minute with nobody at the helm.
- Altitude stays within half a block for 5 minutes while people walk about and place crates.
- Heading stays within 2 degrees in a side wind of 5 blocks a second.
- Place stays within 2 blocks for 2 minutes, in wind up to half the ship's top speed.
- Two players 100 ms away see the same rudder and the same holds.
- All of it is still set after a restart in mid-flight.
