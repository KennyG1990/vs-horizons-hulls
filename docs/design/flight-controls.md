# Controls that stay put, and holds

Built on 2026-12-25, except nose and heel trim. The feel is still to be tuned in flight.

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

**Why she sinks slowly near the ground.** Burners add lift bit by bit, and it gets warmer further down, so sinking itself takes lift away. A ship with few burners for her size needs up to 90 blocks to stop from 2 blocks a second. The governor works out how far she still goes before she stands: the time the burners need, the lift she loses on the way down, and the drag that no longer holds her up when she is slow. It never lets her sink faster than fits into the air below any part of her. There is also a speed past which sinking takes away more lift than her burners add, and then nothing stops her. With one burner under 36,000 blocks of hot air that is 0.4 blocks a second. Three tenths of what the burners give stay in reserve for it, so she sinks at 0.3 there. The last four blocks she comes down at half a block a second at most. Let go of the key before that and she stops above the ground. While she holds an altitude the governor also learns a small correction. It forgets that when a key is pressed, for with slow burners it stays wrong for minutes after a climb. At the end of a voyage the same counts for the altitude she is bound for. More burners make her come down faster.

**Why she does not trust the push of her engine.** The engine hangs far below the balloon. While it pushes it tips her, ahead her bow goes up, astern it goes down, and both times a part of the push points up. The governor lets out hot air for that only as far as the burners put it back within three seconds. For all of it, the lift would be missing as soon as the engine stops, and a large balloon with few burners never made that good again.

**Why more engines than her burners can bear run slower.** What the governor does not make good carries her up. With one engine that is less than two blocks. Two engines on one burner would lift her for as long as they run, by 50 to 240 blocks in four minutes. So while she holds her altitude and is more than three blocks above it, they are eased by two hundredths a second until she comes back down to it, never below three tenths. She keeps her altitude then, and when the engines stop she sinks less than a block. The steam gauge shows what the engines get, and its mark where the lever stands. On a voyage the steersman has the valve and nothing is eased.

## Holds

| Hold | Works with | Cannot when |
|---|---|---|
| **Altitude**, above the sea (MSL) | Burner and vent | The ship is too heavy or the air too thin |
| **Heading** | Rudder | No air flows past the rudder, or the wind is stronger |
| **Speed** | Steam valve | The engine has no more to give |
| **Place** | Turns the bow into the wind and runs the propeller against it. The wind carries her off while she turns, by 30 to 50 blocks in a light wind and up to 110 in a fresh one, and she is back within a few blocks after three to four minutes. With [tilting fans](balloons-and-fans.md) the ship can face any way. | The wind is faster than the ship |

- A hold only moves the valves and the rudder that you could move yourself. It never moves the ship. When the forces are not there it keeps trying, and its lamp turns orange. The [alarm](alarm.md) will say so aloud.
- Touching a control takes it back and ends only that hold, with a bell.
- Holds stay on when you leave the helm, and after saving and loading.
- To stay over a spot in wind the ship first has to turn into it, and it drifts off meanwhile. A ship this heavy and this smooth keeps moving for minutes, so the clockwork does not steer for a speed. It adds up which way she has to be pushed: towards the place, against her drift and against what the air does to her. There it lays the bow, and leans far over the wind when she is far to the side. While she lies across the wind the propellers run hard, because the rudder works only in their stream. Over the place only the wind is left, and the bow points into it. The numbers come from [tools/station.py](../../tools/station.py), and what she pushes too little or too much on her own she learns within minutes.
- In still air there is no wind to lean on, and no rule of thumb works. A push takes ten seconds to come and as long to go, she turns for a minute, hardly anything slows a drift, and every push makes her swing under her balloon. So the clockwork thinks ahead. It keeps a plan of steam and rudder for the next minute and a small copy of the ship. In every tick it tries two changes of the plan on the copy, and keeps what brings her home sooner, quieter or with less steam. That costs about 20 microseconds a tick, and only while a ship holds a place in still air. She stays within about five blocks with 5 percent of steam and leans a few degrees at most. [tools/foresight.py](../../tools/foresight.py) flies the same plan without the game.
- For staying over a spot there is also the anchor, on up to 32 blocks of rope.

## Voyages

The steersman can also fly the ship to a berth or to an open place. The window at the helm has a button for the destination. It lists the berths the helmsman may use and the beacons the ship's receiver hears. Another mod can send her as well, also to any open place.

- **Berths have names.** Shift and right-click a berth to name it and to open it to others. It belongs to whoever placed it, like a navigation beacon. The server keeps a list of all berths, so a ship can set out for one whose land is not loaded.
- **At a beacon** she stops within 20 blocks of it, at least ten blocks above it when nothing is in the way, and stays there. Beacons aboard other ships are not offered.
- **Finding the way.** Hardly anything slows an airship down but its own engines, and the rudder works only in the stream of the propellers. So it is not steered at its target. The clockwork works out which way the ship has to be pushed to get there and to stop there, lays the bow near that line, and pushes ahead or astern along it. What pushes the ship besides its propellers it learns on the way. The numbers come from [tools/pilotage.py](../../tools/pilotage.py).
- **Land on the way.** The ship looks ahead for land, trees and buildings, at full speed up to 360 blocks, and climbs over them. It never goes faster than it can stop within what it sees, so it waits in front of a ridge until it is high enough. Land that is not loaded yet is loaded as it comes near. Under a roof it stays below the roof when it fits. To a berth under a roof it comes from the side, low enough to fit in.
- **At a quay** it comes to the open side, going round the quay or over it when it comes from behind. When it keeps going round in calm air without coming in, it stops after three minutes and tries again. The lines reach 22 blocks. They pull and turn the ship, with a force that holds a balloon in a storm but does not go through a wall. When something is in the way for 15 seconds, the lines are let go and the players nearby are told. When the ship has caught on the edge of the quay and stands still for eight seconds, she rises above it and comes in again.
- **At an open place** it stops within 4 or 5 blocks. When it keeps moving about close to it, up to 12 blocks are good enough after a while. In still air the plan described above brings her in.
- **Setting out from close by.** The wind carries her off while she turns. She gets two and a half minutes for that before the clockwork starts to ask whether she is stuck.
- **Giving her back.** Rudder, steam and climb end the voyage, and she stays at the altitude she has then. A ship that is let go while the lines draw her in stays where she is, and that berth does not take her again until she has been away. Without a steersman aboard the voyage ends.
- **Who learns what.** Those aboard are told how a voyage ended. Whoever may not see a private berth or beacon on the list reads "a private place" instead of its name.

**Switching them:** at the helm, F opens a small window of icons, the way it does for the game's own rope and chisel. No typed commands.

**The part:** a *steersman*, a brass clockwork box beside the helm. Without it the controls still stay put, but only the altitude is held.

## Done when

- A rudder set to 10 degrees is still there after a minute with nobody at the helm.
- Altitude stays within half a block for 5 minutes while people walk about and place crates.
- Heading stays within 2 degrees in a side wind of 5 blocks a second.
- Place stays within 2 blocks for 2 minutes, in wind up to half the ship's top speed.
- Two players 100 ms away see the same rudder and the same holds.
- All of it is still set after a restart in mid-flight.
