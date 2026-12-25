# Build and test

You need Windows, Vintage Story 1.22.7 in `%APPDATA%\Vintagestory`, the .NET 10 SDK and Python 3. [Atlas Core](https://github.com/KennyG1990/vs-atlas-core) must lie beside this folder, or set `ATLAS_CORE` to its folder. Results land in `run/test`, which Git ignores.

| Command | What it does |
|---|---|
| `python tests/build.py` | Builds both mods, the test harbour and the robot |
| `tests\Fly the airship.cmd` | Opens the normal game in a test world with a finished airship at the jetty |
| `python tests/server.py` | Runs the checks on stock game servers, four at a time |
| `python tests/server.py q` | Measures what airships cost. Run it alone |
| `python tests/two.py good` | Two robot players in their own games fly one airship on a separate server, 100 ms away. `rough` adds stalls and lost pieces. Needs vs-live and its `game` lock |
| `bash tests/runclient.sh sail show build` | Flies and builds in the real game with a robot player. `work` keeps house aboard in flight: chest, fire, forge, building. `door` goes through a door there. `zoo` flies one of every working block. Needs the [vs-live](https://github.com/KennyG1990/vs-live) repo beside this one, and its `game` lock |

- [Harbour](Harbour/src/Harbour.cs) builds the pool, jetty and airship, only in worlds whose name starts with `atlas-ship-test`.
- [Robot](Robot/src/Robot.cs) holds the server checks, one letter each. [Hands](Robot/src/Hands.cs) plays through the keys and mouse, and [Work](Robot/src/Work.cs) works aboard with them. [Pair](Robot/src/Pair.cs) is the script for two, and [relay](relay.py) is the slow line between them and the server.
