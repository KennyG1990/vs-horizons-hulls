# Carriages

Asked for by Ken on 2026-12-25, for later. Needs the [harness](draft-animals.md) first. A plan, nothing here is built yet. All numbers are first guesses.

**Goal:** build a carriage or a wagon from blocks, hitch animals to it and drive it along your road with people, chests and a workshop aboard.

## Parts

| Block | What it does |
|---|---|
| **Wheel**, in two sizes, wood or with an iron tyre | Rolls and carries. Bigger wheels take steps more easily. |
| **Axle with leaf springs** | Takes the jolts |
| **Turntable** | Lets the front axle turn |
| **Pole** | Between the animals, steers the front axle and holds back downhill |
| **Driver's seat** with brake lever | You drive from here |
| Everything else | Any block. A roof, doors, beds and chests work as they do on a ship. |

## Rules

- **Weight and road:** two elk pull about 1 t on soil and 3 t on a stone path. A good road is worth building.
- **Hills:** the game's hills go in steps of a whole block. Large wheels climb one with a run-up, small ones need a slope of slabs or stairs.
- **Tipping over:** a high load taken fast round a corner tips it. Animals can be cut loose.
- **Parked:** brake on, and it costs nothing.

## The hard part

Wheels over whole-block steps. The old wheel code in Atlas Core looks straight down below each wheel and has its own rules for the ground. It has to move to the contact rules that ships use, and roll over an edge instead of jumping up. That gets tried first, before any art.

## Steps

1. Four wheels and a plank bed roll down a slope of slabs and over a step.
2. Turntable and pole, pulled by one elk, then by two.
3. Seat, brake, driving.
4. Looks: turning wheels, moving springs, reins, sounds.
5. A road test: 500 blocks with a full chest and a passenger.

## Done when

- The road test passes without stopping, tipping or losing anything, for the driver and for a second player.
- With the brake on it stands still on a slope for a day.
- One carriage at work costs less than 0.5 ms a tick with its animals.
