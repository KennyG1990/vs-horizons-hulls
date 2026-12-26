# Blades and wings you shape yourself

Requested on 2026-12-26: "I want people to be able to build their own airfoil, like your own wing, and then slap that thing onto whatever the fuck you want. [...] They can make a rotor or a propeller or a wing as long and wide as they want, but it should mean something." Steps 1 to 5 below are built. Pitch from the helm comes next.

**Goal:** a player works a blade out of wood, puts it on a hub, a nacelle or the hull, and it does what a blade of that shape does. No list of finished propellers. One kind of part, many uses.

## What the player does

1. **Shape it.** With the adze and the chisel, out of boards or blocks, as a hull is shaped today. As long and as wide as they like.
2. **Fit it.** On a **hub**, two blades or more: standing up it is a rotor, lying forward it is a propeller. On the hull or on the stub wing of a nacelle it is a wing.
3. **Set the angle.** The hub turns all its blades to a pitch, by hand at first, from the helm later.
4. **Drive it** with the shaft from the engine, as today.
5. **A ring around it,** if they want one. Open rotors all over the ship are just as good, only easier to break.

## What the shape means

The mod cuts a blade into slices along its length and measures each one, once, when it is built or changed:

| Measured | What it does |
|---|---|
| Chord line, from the front edge to the back edge | The angle everything else counts from, and with the length the area |
| Curve of the middle line | Lifts already at no angle: zero lift at minus twice the curve, in radians |
| Thickness | Strong and slow to stall up to about an eighth of the chord. Thicker drags |
| Round or sharp front edge | A sharp one stalls early |
| Twist from the hub to the tip | Lets every part of a turning blade meet the air at a good angle |
| Length against width | Long and narrow loses less at the tip |

The formulas are those of the flight course (chapters 6 to 8 and 12 to 13), so what a player reads there helps them here. A flat plank works as well. It lifts less and drags more.

A block is cut in sixteen steps. A blade one block wide shows its shape in sixteen, one two blocks wide in thirty-two. That is enough to tell a curve from a plank.

## What rotors save in balloon

Worked out for one steam engine (112 kilowatts, 250 kg), sea level, 15 degrees, blades of good shape:

| Rotors | Lift for one engine | With a ring |
|---|---|---|
| 1, 6 blocks wide | 770 kg | 970 kg |
| 4, 6 blocks wide | 1,220 kg | 1,540 kg |
| 4, 10 blocks wide | 1,710 kg | 2,150 kg |

Blades weigh something too. One of kapok, six blocks long, half a block wide and a sixteenth thick, weighs 60 kg, one of pine 100. Two rotors of thirteen blocks with their gears and shafts come to about half a tonne. So an engine with its rotors carries itself and some 700 kg on top. The practice ship weighs 1.9 tonnes: one such set takes a third of her off the balloon. **With two sets and a light hull a ship flies without any balloon.** Large and slow beats small and fast.

Until 2026-12-26 the engine was worked out here with 75 kilowatts and 500 kg. That was a mistake, pounds read as kilograms, see [How an airship works](ship-parts.md).

## Balance

- **Weight.** The blades of a hub pull outwards. If one is heavier, the hub is pulled round with the turns. Five kilograms too much, two and a half blocks out, at 200 turns a minute: 5,500 newtons, more than half a tonne, three times a second. The ship shakes, the instruments dance, the bolts work loose, and then a blade leaves.
- **Shape.** Two blades of the same weight but different lift tip the hub instead. The same end.
- **The hub tells.** It shows by how much the blades differ, and at how many turns it will be too much. A peg of wood or iron at the light one's tip brings it into balance, as in a real workshop.
- **A blade that is long and thin bends and breaks.** What it bears follows from its wood and its thickness at the root.
- **A blade that strikes something splinters,** from the tip inwards, as the sails of a windmill do today. Then the balance is gone as well.

## What it may cost

Nothing is worked out blade by blade in every step. The slices are measured once and give a table: lift, drag and twist for each speed and pitch. A turning hub then costs as much as a propeller today, about 0.01 milliseconds. Shaking is one force that goes round.

## Built, and measured on a test server on 2026-12-26

| What | Result |
|---|---|
| Most lift of known wing sections, measured from blocks | NACA 2412: 1.57, published 1.65. NACA 4412: 1.63, published 1.67. Flat plate: .80, published .8 |
| A rotor of two kapok boards six blocks long | Lifts 386 kg, foretold 401 |
| A blade 60 kg too heavy at one block | Shook with 6,600 newtons and left after 15 seconds |
| A raft without a balloon, two engines on one shaft, two rotors | Took off with 1.7 of the 2.6 tonnes it could lift, stood within 6 centimetres for half a minute, took a gust and a crate on one corner, landed at .1 blocks a second |
| A balloon ship a quarter too heavy for her balloon | Flew, with 1.2 tonnes on two rotors |
| Rings round the tips | A fifth to a quarter more lift for the same steam. More for flat boards, because the stronger stream keeps them from stalling |

**Nacelle and stub wing.** The shaft runs along the wing. The nacelle holds a gear of one to three and passes it on up, down and ahead. The gear always sits on the side the shaft comes from, so the two sides of a ship turn against each other by themselves.

**The ring** is made of pieces of bent ash and cloth, 2 kg to the block. The hub sets it, the hub measures whether the tips still run close to it.

**Level.** A pendulum in the hub keeps the disc of a lifting rotor level, up to 12 degrees. With two or more lifting shafts each has its own valve, and the low side gets more.

## Wings, fins and keels

A **wing root** sits on the hull. Whatever is built out from it is a wing, up to 16 blocks out and 7 deep. It stays part of the ship: you can walk on it, chisel it, and hang things from it. It is cut into strips of a quarter of a block, measured like a blade, and flown on eight strips.

- Each strip feels the air where it is, so a rolling ship lifts more on the side that goes down. That steadies her by itself.
- The wake turns the air down ahead of the wing, by the lift it has and by how slender it is. That is the drag that lift costs.
- The hull leaves the wing's blocks out of its own drag, or they would count twice.
- Under water the same sums run with water, and a wing is a keel.
- It breaks at its weakest place under what everything further out pushes. The outer part leaves as a thing of its own.

**What a wing is good for.** At 8 blocks a second a good wing carries 3 kg to the square block, at 16 it carries 12, at 24 it carries 27. Solid wood weighs 20 to 50 kg to the square block. So a wing of planks never carries itself on a slow ship. That is how it is in the real air too, and nothing was bent to hide it. The answer is what real builders do: **ribwork**, ribs with cloth over them, 45 kg to the block and a tenth as strong as wood. A wing of it weighs 4 to 7 kg to the square block, as the wings of 1915 did.

Checked against the lifting-line formula: a wing of section 2412, two blocks deep and eight long, set at four degrees, lifts with .50, the formula says .53.

## Order

1. **Measure a blade** and show the figures. A bench test against published tables for a flat plate, a curved plate and two known wing sections.
2. **The hub,** with blades that push: one rotor lifts a crate. Balance and shaking belong to this step, not later.
3. **Nacelles:** the stub wing with a pod, the shaft inside. The governor of the burner counts what the rotors lift.
4. **The ring.**
5. **Wings on the hull,** together with [wings that carry](https://github.com/KennyG1990/vs-atlas-core/issues/52).
6. **Pitch from the helm,** and rotors that tilt.

## Done when

- A flat plate and two known sections lift and stall within a tenth of the published figures.
- A rotor lifts what its width, its blades and the engine give, within a tenth.
- A ship with rotors flies with less balloon than she needs without. Done.
- A glider built from blocks glides, and comes down when it is badly trimmed.
- A ship with rotors at the corners stays level with a crate on one side.
- Two blades that differ by five kilograms shake a ship, and tear the hub apart at the turns the hub foretold.
- The same two blades with a peg on the light one do not.
- Twenty hubs under way cost less than half a millisecond a step.

## Not in it

Flutter, the sound of the blades, ice. Metal blades come when wooden ones work.
