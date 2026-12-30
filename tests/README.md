# Build and test

You need Windows, Vintage Story 1.22.8 in `%APPDATA%\Vintagestory`, the .NET 10 SDK and Python 3. [Atlas Core](https://github.com/KennyG1990/vs-atlas-core) must lie beside this folder, or set `ATLAS_CORE` to its folder. Results land in `run/test`, which Git ignores. The check world is 20 degrees warm at sea level, whatever the season. `HULLSROBOT_CELSIUS=-20` sets another temperature.

| Command | What it does |
|---|---|
| `python tests/build.py` | Builds both mods, the test harbour and the robot |
| `tests\Fly the airship.cmd` | Opens the normal game in a test world with a finished airship at the jetty |
| `python tests/server.py` | Runs the checks on stock game servers, four at a time |
| `python tests/server.py q` | Measures what airships cost. Run it alone |
| `python tests/Stage/run.py` | Draws the ship overview without the game: the mod's own window, the game's own window elements and shader, a stand-in for the rest. Checks where every mark lands and leaves pictures in `run/stage`. The ships come from the robot: set `HULLS_STAGE` to the full path of `run/stage` and run `python tests/server.py ovd` first |
| `python tests/Balloon/run.py` | Checks the balloon's cloth and ropes by sums on five shapes and paints them into `run/test/balloon` |
| `python tests/Crafting/run.py` | Makes every part in the game's own crafting grid, traces every ingredient back to the wild, and checks the handbook. About three minutes |
| `python tests/two.py good` | Two robot players in their own games fly one airship on a separate server, 100 ms away. `rough` adds stalls and lost pieces. Needs vs-live and its `game` lock |
| `bash tools/trailer/film.sh 1010 "dusk@19:05#cumulus"` | Films scenes in the running game, for the trailer. How to cut it is in `tools/trailer/README.md` |
| `bash tests/runclient.sh sail show build` | Flies and builds in the real game with a robot player. `work` keeps house aboard in flight: chest, fire, forge, building. `door` goes through a door there. `gauges` compares every dial with the ship and tries every hold, `sizes` shows them at three interface sizes; give `gauges`, `sizes` and `sail` a start of their own. `zoo` flies one of every working block. `ropes` ties, throws, hauls and climbs, `rappel` moors a ship and goes down to the land and back, `crew` watches a villager and a wolf aboard, `craft` opens the handbook and makes a helm, `look` opens the ship overview in every way there is; give these a start of their own too. Needs the [vs-live](https://github.com/KennyG1990/vs-live) repo beside this one, and its `game` lock |

- [Harbour](Harbour/src/Harbour.cs) builds the pool, jetty and airship, only in worlds whose name starts with `atlas-ship-test`.
- [Robot](Robot/src/Robot.cs) holds the server checks, one letter each: `w` controls that stay put, `w1` five minutes at one height, `y0` to `y2` holding a course, `z0` to `z9` staying over a spot in different winds, `ra` to `re` ropes, `na` and `nb` a crew finding its way aboard, `ov` to `ovw` the ship overview against the simulation. `lb` a long balloon over a row of burners, `big1` to `big3` ships as large as a base: 30,000 blocks take about two minutes and are not on the list of all. `hvh` holds a place from six headings in two winds. [tools/station.py](../tools/station.py) works that out without the game, in seconds. [Hands](Robot/src/Hands.cs) plays through the keys and mouse, and [Work](Robot/src/Work.cs) works aboard with them. [Pair](Robot/src/Pair.cs) is the script for two, and [relay](relay.py) is the slow line between them and the server.
