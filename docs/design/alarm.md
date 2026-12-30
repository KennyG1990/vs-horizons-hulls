# Alarm: the ship warns its crew

When another ship comes close, it goes beep, beep, beep. The bell is in the mod since 0.1.0-rc.8. This is the plan it was built from, so its numbers are first guesses.

In real aircraft a crew alerting system (CAS) collects every warning, and a separate one watches for other aircraft (TCAS). Here one *alarm bell* block does both.

## Three levels

| Level | Sound | On the gauges |
|---|---|---|
| **Notice** | One stroke | A line of text |
| **Caution** | A stroke every 2 seconds | Yellow, with the reason |
| **Danger** | Beeps, faster and faster the closer it gets | Red, with the reason and what to do |

## What sets it off

| Cause | Caution | Danger |
|---|---|---|
| **Another ship** | You will pass within 30 blocks of each other in the next 20 seconds | Within 10 blocks in the next 8 seconds |
| **Ground, cliff or tree ahead** | Hit in 15 seconds | Hit in 6 seconds |
| **Sinking fast near the ground** | Ground in 10 seconds | Ground in 4 seconds |
| **Too heavy, or lift running out** | Yes | Sinking with the burner fully open |
| **Hold given up**, shaft broken, wind too strong to stay in place | Yes | No |

What counts is where both ships will be, not how close they are now. So two ships side by side on the same course stay quiet, and one racing towards you from afar does not.

The text says what and where: "Ship ahead, left, 40 blocks. Turn right or climb."

## Rules

- It hears every ship, also one without an alarm.
- Quiet at anchor, when landed, and for ships tied to yours.
- Right-click the bell to silence what is ringing for 30 seconds. A new danger rings anyway.
- Everybody aboard hears it, from where the bell hangs.
- It only warns. It never takes the helm.
- Bell sounds that come with the game will do for the start: `creature/bell/alarm`, `effect/receptionbell` and `effect/deepbell`.

## Done when

- Two robot ships on a collision course: caution at least 15 seconds before, danger at least 6 seconds before. Both crews hear it.
- Two ships flying side by side at 15 blocks for 2 minutes: no sound.
- Flying at a cliff rings in time to turn away at full speed.
- An hour of ordinary flying and landing gives fewer than 3 false alarms.
- 20 ships in one place cost less than 0.1 ms a tick.
