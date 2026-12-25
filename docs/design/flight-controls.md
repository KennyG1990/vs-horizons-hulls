# Controls that stay put, and holds

Asked for by Ken on 2026-12-24, after flying the airship. A plan, nothing here is built yet. All numbers are first guesses, to be tuned in flight.

**Goal:** set the ship up, take your hands off, walk about on deck, and it keeps doing what you set.

## Today and tomorrow

| Control | Today | Planned |
|---|---|---|
| **Rudder** (A, D) | Goes fully over in half a second, and back to the middle when you let go | A tap moves it 5 degrees. Holding the key moves it slowly, 2 seconds from the middle to full. **It stays where you leave it.** It stops for a moment in the middle, and A and D together bring it back there. |
| **Steam** (W, S) | Four steps forward, two back. Stays. | A tap is 5 percent, holding moves on. Stays. Stops at zero before reverse. |
| **Height** (Space, Shift) | Climbs or sinks while held, then should hold its height | The same, and the held height shows as a marker on the altimeter |
| **Climb trim** | None | A steady climb or sink that you set, with no key held |
| **Nose and heel trim** | None. You move weight about. | Heat the front, back, left or right balloon more. Needs [several balloons](balloons-and-fans.md). |

Letting go of the helm centres the rudder today. That goes too: walking away changes nothing.

**Check first:** Ken felt the ship fall whenever Space was not held. It is meant to hold its height. Find out why on his ship before building on top of it.

## Holds

| Hold | Works with | Gives up when |
|---|---|---|
| **Height** | Burner and vent | The ship is too heavy or the air too thin |
| **Heading** | Rudder | No air flows past the rudder, or the wind is stronger |
| **Speed** | Steam valve | The engine has no more to give |
| **Place** | Turns the bow into the wind and runs the propeller against it. With [tilting fans](balloons-and-fans.md) the ship can face any way. | The wind is faster than the ship |

- A hold only moves the valves and the rudder that you could move yourself. It never moves the ship. When the forces are not there, it fails, and the [alarm](alarm.md) says so.
- Touching a control takes it back and ends only that hold, with a bell.
- Holds stay on when you leave the helm, and after saving and loading.
- For staying over a spot there is also the anchor, on up to 32 blocks of rope.

**Switching them:** at the helm, F opens a small window of icons, the way it does for the game's own rope and chisel. No typed commands.

**The part:** a *steersman*, a brass clockwork box beside the helm. Without it the controls still stay put, but only height is held.

## Done when

- A rudder set to 10 degrees is still there after a minute with nobody at the helm.
- Height stays within half a block for 5 minutes while people walk about and place crates.
- Heading stays within 2 degrees in a side wind of 5 blocks a second.
- Place stays within 2 blocks for 2 minutes, in wind up to half the ship's top speed.
- Two players 100 ms away see the same rudder and the same holds.
- All of it is still set after a restart in mid-flight.
