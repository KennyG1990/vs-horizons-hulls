# The trailer, shot again whenever the mods change

Everything in it is the running game. `tests/Robot/src/Film.cs` puts up the sets on a new survival world and flies the camera; the seed decides the landscape.

1. **Film:** `film.sh SEED "scene@hour#weather ..."`. Needs the `game` lock of vs-live. Seed 1010 is a coast with forest, 2020 has cliffs and mountains. `FILM_AT="x,z,up"` moves the flights away from the harbour. Clips land in `run/test/client-film-*/film`.
2. **Look:** `sheet.py FOLDER OUT.png` lays three stills of every clip on one sheet.
3. **Cut:** `cut.py` makes the shots, on a grid of half seconds. The list of shots is in it.
4. **Words and sound:** `titles.py`, `music.py OUT.wav`, `effects.py OUT.wav`. The effects are the game's own sounds.
5. **Assemble:** `assemble.py` hands it all to Director through its own connector (`director.py`), film "Build the Sky - Vintage Story". `final.mp4` is in that film's folder.

A ship in the air sinks when it is set up cold: warm it first, `Hot` in Film.cs. Above height 200 of a normal world no balloon lifts.
