# Horizons & Hulls: Expected Outcome & Success Criteria

*Moved from [Notion](https://app.notion.com/p/4404618ed15b817f8183dd64f40c1afc) on 2026-12-24 with the wording unchanged. Claims about the base game had not been checked against 1.22.7 when this was written.*

| Gameplay Dimension | Vanilla Vintage Story Today | Expected Experience With Horizons & Hulls |
| --- | --- | --- |
| **Continent-Scale Bulk Hauling** | Carry weight capped at inventory + elk saddlebags; remote ore veins require endless foot shuttles or translocator shortcuts | Single coastal schooner or 2-horse wagon hauls 10–40 chests/crates naturally along real rivers, roads, and coastlines |
| **Vehicle Agency & Immersion** | Boats/rafts lock player rigid to a seat with zero deck space or customization | Fully custom, player-built vessels where players walk, fight, cook, sort crates, and navigate on deck while in motion |
| **Terrain & Geography Value** | Oceans and cliffs are barriers to swim/nerd-pole past | Deep channels, straits, harbored coves, mountain passes, and graded dirt wagon roads become valuable infrastructure players sculpt |
| **Travel Risk & Weather Stakes** | Weather mostly slows walking or obscures fog without navigation consequence | Wind direction, reefs, ice floes, axle mud, and high-altitude storms create tactical sailing/route decisions with physical recovery |
| **Co-op Crew Play** | Traveling together means running single-file across grass | Multi-role crew play (helmsman, trimmer, lookout, repairman/ballista gunner) sharing one moving home base |

- **50-Hour Playthrough Benchmarks:** At least 65% of regional mining/trading trips past `2,000` blocks use assembled wagons, river barges, ships, or airships rather than single-trip inventory runs or console teleports; zero "lost vessel to silent chunk corruption" bugs across 200+ save/load transitions.
- **Automated & Live Verification Proof:** Automated headless verification driving a 300-block vessel across unloaded chunk boundaries (`x: 0 -> 1024`), opening/using shipboard `Chest` + `Firepit` while cruising at `6 m/s`, dropping anchor, saving/reopening mid-voyage, unpacking to clean ZIP for stock `VintagestoryServer.exe` + client, and asserting `< 1.5 ms/tick` server overhead per active vessel and zero coordinate drift after reload.
- **Vintage Story Editor Capabilities Proven:** Detached sub-grid `IWorldAccessor` inspector overlays, live moving rigid-body transform gizmos + center-of-mass visualizer, Harmony collision patch hot-reload safety, and multi-entity motion GIF capture from alongside moving craft.
- **Kill / Pivot Criteria:** If moving sub-grid local player physics exhibits unresolvable multiplayer position jitter (`> 0.15m` foot slip at `100ms` latency) or destabilizes VS's `ServerChunk` lifecycle after Phase 0 Spikes, pivot from fully arbitrary live sub-grid interiors to **Hybrid Deck Mode** (smooth kinematic hull + anchored storage/utility seats + dockable buildable editing mode when moored).
