# Harness: animals that pull

For later: carriages behind horses, sleds behind wolves or dogs. This is the part both need. The harness is in the mod since 0.1.0-rc.9. This is the plan it was built from, so most numbers are first guesses.

**Goal:** an animal in harness pulls with a real force through a real rope, and feels the load.

## Which animals

| Animal | In the base game | Here |
|---|---|---|
| Elk | Can be tamed, ridden and saddled. Weighs 450 kg. | Pulls carriages from the start |
| Wolf | Can be petted from the first bred generation and led on a rope from the second. Weighs 76 kg. | Pulls sleds from the second generation |
| Horse | None | **To be decided:** our own horse, or horses from another mod |
| Dog | None | **To be decided:** our own dog, or bred wolves are the dogs |

What an animal can pull is a few lines of data, so an animal from another mod can be added without code.

## How it works

- **Harness:** leather, made like the game's own tack, worn like a saddle.
- **Whose harness:** whoever put it on takes it off and hitches it, and so does their group. The owner of the animal always may, and nobody else puts one on it. Nobody puts one on an animal of a village. On an animal without an owner anybody may take a harness off when whoever put it on has not been on the server for 30 real days.
- **Traces** are ropes from [RopeWerks](https://github.com/KennyG1990/vs-atlas-core/issues/46), tied from the harness to the vehicle. They pull and never push, go slack, and break when overloaded.
- **A pole** between two animals pushes back, so that a carriage doesn't run into them downhill.
- **Strength:** an animal pulls about a tenth of its weight all day and about half of it for a few seconds. A tired one slows down.
- **The load is felt:** too heavy, and the animals lean in and stand still. On stone paths, where the game already lets you walk faster, a wheel rolls easier than in soil.
- **Driving:** from the seat, with the keys for riding. W and S change the pace, A and D turn the animals. The vehicle follows them.
- **Finding the way:** animals turn wide and don't enter gaps that are too narrow for what they pull.

## What we have

- Ropes with tension and strength. They can be tied to blocks, ships and hands, not yet to an animal.
- A first hitch in Atlas Core from before the airships. It draws a vehicle to an animal, but the animal feels nothing. Not tested since.

## Steps

1. A rope can be tied to an animal, and the animal feels the pull.
2. Harness as an item, worn and saved.
3. Two and more animals pull together and share the load.
4. Driving from a seat, also with two players on a slow line.

## Done when

- One elk moves a 400 kg block on a stone path and stands still before a 4 t one.
- Cut one of two traces: the other animal carries on, slower.
- Leave the world and come back: still in harness, nothing jumps.
- Ten teams at rest cost nothing. Each team at work costs less than 0.2 ms a tick.

## Beside SledWerks

[SledWerks](https://github.com/KennyG1990/vs-sledwerks) owns animals in harness. The system here stays for worlds without it and gets repairs only. Which of the two looks after an animal is one question that both ask, on the server: `atlas.whopulls` in the object cache, `Func<long, Guid, string>`, given the animal and the body. It answers with the id of a mod, or with nothing when the animal is to be left alone. With animal 0 it answers for the body.

1. An animal pulls on one body only, also when ropes lead to two: on the one that another mod has marked as its own, else on the first.
2. A body with `atlasTeamOwner` belongs to that mod, when it is there. A mark for a missing mod counts for nothing.
3. Otherwise a mod that has written its id into `atlas.teams` and `<id>.reins`, `Func<IServerPlayer, Guid, BlockPos, bool>`, looks after everything. One of the two alone changes nothing.
4. Otherwise the system here does.

Nothing of it is saved. When the other mod is taken out, the same cart goes on with the same rope and harness.
