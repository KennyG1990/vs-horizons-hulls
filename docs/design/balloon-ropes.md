# The ropes of the balloon hang like ropes

Asked for by Ken on 2026-12-26, looking at pictures from the game: the ropes go straight down, stiff, and then bend sharply in to the hull.

**Goal:** the ropes between balloon and hull look as if they carry the ship. They lie on the cloth, leave it where it curves away, and run straight to the hull.

## Why they looked wrong

It was only the drawing, in `Bag.cs`. Collision and physics have no part in it: these ropes are painted, the balloon and the hull are one body.

| What you see | Where it comes from |
|---|---|
| A rope drops straight down, then turns sharply inward | `Hang` draws two pieces: down to just above the lowest block of the balloon, then across to the rail. The corner hangs in open air. A shortcut from when balloons were small. |
| The outer ropes at bow and stern come in almost flat | All hoops beyond the hull's ends are tied to its first and last block. |
| The lines on the cloth run in zigzags | The net follows the edges of the blocks beneath, and smoothing the cloth does not remove those steps. |

## How it should be

1. **Lying on the cloth.** From the girdle a rope follows the balloon downward.
2. **Leaving it at the tangent.** It lets go where a straight line to the rail just touches the cloth. No corner there, because both directions are the same.
3. **Straight under load.** From there to the rail it is one straight line. A taut rope has no other shape.
4. **Slack when the balloon is limp.** With little hot air the free piece sags in a curve. The fuller, the straighter.
5. **Shared out along the hull.** Ropes from beyond bow and stern fan out over the last few blocks of the rail, not into one point.
6. **Smooth net.** Hoops and girdle are cut as a clean line through the finished cloth and no longer follow block edges.

## Rules

- Works for any balloon somebody builds: long, round, lopsided, several on one ship.
- Drawn once when the ship changes. Nothing is computed per frame except the sag, which comes from the fill signal that already exists.
- No cost for the server.
- These stay painted ropes. A balloon on real ropes from Real Ropes is a different thing and already behaves by its own physics.

## Done when

- In the real game, from the side, from the quarter and from the deck, no rope has a corner in open air.
- No rope passes through the cloth or the hull. Checked by sums on four balloons: the big one of 9,200 blocks, a small round one, a long thin one, a lopsided one.
- Where a rope leaves the cloth, its direction changes by less than 10 degrees.
- Hoop lines never zigzag: they never turn back and forth by more than 3 degrees.
- A limp balloon has sagging ropes and a full one straight ones.
- Building the picture of the big ship takes no longer than 10 percent more than today, and the frame rate stays the same.

## What was built, 2026-12-26

`Look/Envelope.cs` works out the shape and the ropes by sums alone; `Bag.cs` only draws them. Each rope gets its own cut through the finished cloth, from the girdle to the rail, and leaves where the straight line touches.

| Checked by `python tests/Balloon/run.py`, five balloons | Most |
|---|---|
| Turn where a rope leaves the cloth | 7.3 degrees |
| Zigzag in the net | 1.2 degrees back and forth |
| Free ropes that pass through the cloth, full or limp | none |
| Time for the picture of the big balloon | 0.12 seconds, once |

Seen in the running game over a natural landscape: no corner left.
