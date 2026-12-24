# Horizons & Hulls: Impact on the Greater Game

*Moved from [Notion](https://app.notion.com/p/4404618ed15b817f8183dd64f40c1afc) on 2026-12-24 with the wording unchanged. Claims about the base game had not been checked against 1.22.7 when this was written.*

| Game Pillar | Systemic Effect |
| --- | --- |
| **Exploration & Logistics** | Transforms exploration from suicidal one-way sprints into planned round-trip maritime and overland expeditions; charts, lighthouses, and harbors acquire real navigational meaning. |
| **Resource Economy & Progression** | Solves VS's late-game spatial bottleneck without deleting effort—copper, tin, halite, and bauxite become tradeable bulk commodities tied to port infrastructure rather than luck next to spawn. |
| **Survival & Nutrition** | Shipboard kitchens, salted meat barrels, and grain crates create "expedition provisioning" gameplay where packing 14 days of rations and spare pitch becomes essential before crossing oceans. |
| **Base Building & Architecture** | Shifts architecture outward from single compounds to drydocks, coastal warehouses, lighthouses, canalside piers, and graded gravel roads engineered specifically for wagon turning radii. |
| **Combat & Danger** | Ocean crossings introduce storm survival, reef hazards, and deck-defense encounters (drifter boarding parties in coastal fog or mounted crossbow defense from wagon laagers). |
| **Seasons & Climate** | Sea ice and winter snowdrifts enforce real shipping seasons (`spring-to-late-autumn` sea trade vs `winter-sledge / drydock refit`), turning the calendar from a temperature meter into strategic logistics. |
| **Multiplayer & Co-op** | Creates natural multi-person crew roles on shared ships and merchant convoys—making server roads, ports, and naval hubs organic player gathering points. |
| **Living Villages (`vs-villagers` & Society Sim)** | **Preserves Sim Boundary:** Host (`vs-villagers`) handles physical wagon/barge loading, hull integrity, pathfinding across bridges/piers, and docking physics; **Society Sim** stays clean and integer-deterministic, reasoning only over route duration, cargo capacity, weather risk, port inventory tariffs, and crew assignment (`Captain`, `Teamster`, `Shipwright`). Villages naturally emerge as genuine river/coastal trade hubs. |

### Anti-Trivialization & Balance Guardrails

- **No Free Flight** (replaced on 2026-12-24 by [airships first](ship-parts.md); the point about fuel cost still stands)**:** Airships require Steel + Jonas components, high continuous coal/temporal capacitor burn, and degrade rapidly in storms/high wind shear—keeping ships and wagons relevant forever rather than obsoleting roads.
- **No Unsinkable Flying Bases:** Building a 50-furnace fortress inside a tiny hull capsizes displacement (`Insufficient freeboard / excessive heel`), forcing specialized expedition hulls (light scout sloop vs heavy slow ore barge).
- **Maintenance Pressure:** Uncaulked wood hulls take slow teredo/rot degradation if never docked/tarred, giving shipwrights and port settlements lasting economic utility.

### Cross-Mod Synergies

- **Layer-0 Dependency — [Atlas Core — Movable & Articulated Grid Physics Engine](https://github.com/KennyG1990/vs-atlas-core):** All walkable hulls, pivoting carriage front bogies, live elk/horse draft hitches, hinged gangplanks, airship gimbal frames, and carriage-on-ferry nested transfers consume Atlas Core's physics & joint API cleanly rather than duplicating custom Harmony collision code.
- **With `Watershed`:** Lock gates, dredged river channels, and seasonal floods directly govern which rivers barges can navigate year-round vs only during spring melt.
- **With `Iron & Axle`:** Dockside mechanical gantry cranes, minecart-to-barge tipplers, and steam paddle-wheel retrofits link factories cleanly to coastlines.
- **With `Edge & Sinew`:** Narrow companionways, swaying decks, and shipboard crossbows/harpoons create unforgettable close-quarters naval boarding defense.
