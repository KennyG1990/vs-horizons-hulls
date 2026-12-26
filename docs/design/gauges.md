# Gauges: the six-pack, in the game's own look

Asked for by Ken on 2026-12-24. Built on 2026-12-25.

**Goal:** you know at a glance how the ship flies, even if you have never seen an aircraft's gauges. In real aircraft these six are called the six-pack.

## The six

The last column is the text a player sees on pointing at the dial.

| Dial | Shows | Text in the game |
|---|---|---|
| **Airspeed** | Speed through the air. Small number: speed over the ground. | "How fast air flows past your ship. The rudder needs this flow to steer. With the wind behind you, you cover more ground than this shows." |
| **Horizon** | Nose up or down, and heel | "The line is the real horizon, the small ship is yours. Ship above the line: your nose points up. Line tilted: you lean to one side. Move weight to level out." |
| **Altitude** | MSL, above the sea, or AGL, above the ground or water below. The needle shows one, the small number the other. Marker: held altitude. | "MSL is your altitude above the sea. AGL is how much air is left between your keel and the ground or water below, and that is the one to watch when landing. Click the dial to put the other one on the needle. The blue mark is the altitude the ship holds. It holds it above the sea, so watch AGL when hills come up." |
| **Turn** | How fast the ship turns, and a ball for sliding sideways | "The needle leans the way you turn. The ball shows whether you slide sideways through the air. Keep it in the middle." |
| **Heading** | Where the bow points. Marker: held heading, later the [beacon](beacon.md). | "The letter at the top is where your bow points. When the wind pushes you, you may drift somewhere else." |
| **Climb** | Climbing or sinking, in blocks a second | "Up means climbing, down means sinking. A balloon answers late, so start early and stop early." |

**MSL or AGL** (asked for by Ken on 2026-12-25): a click on the altitude dial or an icon in the F window switches between them. Every player chooses for themselves, and the choice is kept. Holding an altitude always means MSL, so the ship does not follow hills.

Below them: a **rudder scale** with a pointer, the **steam** setting, **heat** and **lift against weight**, and the **wind** as an arrow. They replace the lines of text. A lamp lights for each [hold](flight-controls.md) that is on.

## Look

- Built from the game's own window parts: its background, font, colours and pop-up text. It should look as if it came with the game. No glass, no neon, no aircraft dashboard.
- Two rows of three in the lower right, clear of hotbar, chat and map. Where the screen is too narrow for that, they sit above the hotbar. It follows the game's interface size, and can be dragged elsewhere or shrunk to speed and altitude.
- Every dial has its name, a number and a unit, so it can be read without knowing the needle.
- On screen only while you hold the helm. Crew see the same by right-clicking the instrument board.
- Never shows coordinates, since some servers hide them on purpose.

## Explained three times

1. **On the dial:** the texts above. F at the helm frees the mouse, so you can point at one.
2. **In the handbook** (H): a page *Reading the gauges*, beside the game's own page on mechanical power. One picture per dial, then a landing step by step.
3. **At the first helm:** one line that says where to find both. It never comes back.

## The part

An *instrument board* of wood and brass beside the helm. Without it you see the figures as text.

## How

The player's own game already knows the ship's place and tilt for every picture it draws, so speed, altitude, heading, heel and climb come from there and stay smooth on a slow line. Only steam, heat, wind, holds and where the ground is come from the server. Needles are pictures that turn, not redrawn windows.

## Done when

- Every dial agrees with the ship's real motion in a robot flight: speed within 0.2, altitude within 0.2 blocks, heading within 1 degree.
- Needles move smoothly at 100 ms and on a stalling line.
- Pictures at small, normal and large interface size, beside the game's own windows, look like one family.
- It costs less than 0.5 ms a frame. Measured: 0.35 on a busy PC, and at most 24 ms once, when the dials are painted. (0.2 was the first guess.)
- Somebody who has never seen a six-pack lands the ship using only the handbook page.
