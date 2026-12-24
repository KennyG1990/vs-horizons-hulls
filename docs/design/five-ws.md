# Horizons & Hulls: The Five W's

*Moved from [Notion](https://app.notion.com/p/4404618ed15b817f8183dd64f40c1afc) on 2026-12-24 with the wording unchanged. Claims about the base game had not been checked against 1.22.7 when this was written.*

### Who

- **Long-Distance Explorers & Cartographers:** Players seeking tin, sulfur, bauxite, halite, or southern tropical crops (`10,000+` blocks from spawn) who currently bounce between teleporters or abandon scenic overland routes because hauling back 40 chests of ore takes five miserable trips.
- **Co-op Crews & Expedition Parties:** Friends who want shared physical agency while traveling—one steers at the wheel and trims yards, one mans a crow's-nest spyglass or mounted ballista, and another cooks porridge and repairs hull breaches below deck during an ocean squall.
- **Builder-Engineers:** Crafters who want carpentry, joinery, sails, and iron fittings to become kinetic architecture rather than static shoreline dioramas.
- **Town Logisticians (`vs-villagers`):** Players supplying multi-settlement trade corridors where NPC captains, carters, and dockhands move physical crates rather than abstract inventory integers.
- **Cost & Leverage Allocation:** Crafters pay steep, honest upfront costs—cured lumber, resin caulking, woven linen bolts, wrought iron pintles, and shipyard cradles—and ongoing maintenance (storm hull wear, fouled copper sheathing, wagon axle grease, airship rotor coal/temporal fuel) in exchange for moving tens of metric tons of bulk goods across continents at once.

### What

**Horizons & Hulls** introduces an assembled **Mobile Sub-Grid Vessel Engine** native to Vintage Story 1.22, spanning three grounded logistics tiers:

- **Assembly Infrastructure:** `Shipwright Drydock Cradle` (`cradle-anchor` + slipway guide beams), `Wainwright Axle Jack`, `Dock Mooring Bollard`, `Cargo Gangplank` (auto-bridging dock-to-deck), and `Drydock Survey Hammer` (highlights connected hull envelope, center of mass, displacement volume, and flooded voids in 3D).
- **Vessel Core Sub-Assemblies (Functional Interactive Blocks):**
  - *Land Wagons (Copper/Bronze):* `Timber Wagon Bed`, `Spoked Draught Wheel` (single/double axle), `Draft Yoke Hitch` (couples to domesticated elk/horses or player-hauled handcart shafts), `Wagon Brake Lever`, `Canvas Tilt Hoops` (mobile rain shelter).
  - *Sailing Ships (Copper → Iron):* `Oak Keel & Rib Frames`, `Helm Pedestal` (steering wheel + rudder linkage), `Capstan Winch` (raises weighted iron anchors & hoists cargo nets), `Rotating Mast & Boom` + `Trimmed Linen Sails` (responds to VS wind direction & tacking angle), `Bilge Hand-Pump`, `Sounding Lead Line`, `Brass Ship Lantern` (warm dynamic light & foghorn bell).
  - *Clockwork Airships (Late Steel / Jonas):* `Riveted Gasbag Frame` (sealed pitch-treated linen envelope filled via hydrogen/hot-air burner manifold), `Brass Gimballed LiftBurner` (consumes charcoal/coke/brown coal or enriched temporal capacitors), `Pitch Propeller Pod` (links to internal shaft torque or hand-wound spring tension), `Ballast Sandbag Rack` (jettisonable altitude control).
- **Shipboard Living & Safety Blocks:** Existing VS containers (`Storage Vessel`, `Chest`, `Crate`, `Barrel`, `Forge`, `Quern`, `Firepit`, `Hammock/Bed`, `Lantern`, `Starfall/Crossbow Turret Mount`) operate natively inside the moving vessel's sub-grid world accessor.
- **Explicit Out-of-Scope Guardrails:**
  - **No unrestricted mobile voxel mining drills or flying fortress griefing:** Vessels cannot embed automated block-breakers or chunk-eaters, and ships larger than config limits (`maxBlocks` \~1,200) require structural ribs/bracing (`keel-to-beam ratio`) so floating cobblestone cubes cannot sail.
  - **No instant pocket capsules or magic Recall Bells:** You cannot fold a 400-block schooner into your hotbar or teleport a laden cargo ship across dry mountains.
  - **No arcade "WASD ignores wind" hovercraft sailing:** Square-rigged and fore-and-aft sails stall in irons (facing dead into the wind), heel with crosswinds, and demand tacking or auxiliary sweeps/oars in calm weather.

### When

- **Early Copper Age (`Hours 4–10`):** Handcarts and light two-wheeled donkey/elk drays turn local clay, peat, and copper surface-nugget runs from 12-trip tedium into single deliberate hauls along dirt paths players actually tamp down.
- **Bronze & Iron Age (`Hours 15–50`):** Full drydock shipbuilding opens coastal sea lanes (`shipyard slipway` built near deep water). Spring and autumn trade winds accelerate northward/southward voyages; winter sea ice forces players to winter-harbor ships before freeze-up or haul overland sledges (`iron runners` variant for frozen lakes).
- **Steel & Late Clockwork Age (`Hours 60+`):** Jonas-assisted airships solve the hardest terrain barrier in VS—sheer limestone crags, deep tectonic rifts, and high-altitude iron/cassiterite plateaus—at high fuel and maintenance cost.
- **Temporal Storms & Weather Cadence:** Squalls kick up wave heave, salt spray, and crosswind drift; temporal storms destabilize magnetic compasses and airship Jonas gyroscopes unless shielded by brass stabilizers, making navigation tense without hard-locking players in a box.
- **Per-Session Loop:** `Scout wind/weather → Provision hold & repair caulking → Cast off / hitch team → Steer & trim while standing on deck → Make landfall, drop anchor, extend gangplank → Offload bulk ore/grain`.

### Where

- **World Biomes & Geography:** Shallow river channels, coastal fjords, vast ocean expanses (`trans-oceanic worldgen`), graded highland passes, winter-frozen lakes, and alpine peaks reachable via airships.
- **Player Diegetic UI & Controls:** Zero sci-fi HUD clutter. Ship diagnostics appear via a small brass-compass/inclinometer diegetic gauge at the helm (`wind angle`, `heel`, `draft/freeboard`, `integrity`), world-space block overlays from the `Survey Hammer`, and tactile spatial audio (creaking oak ribs, snapping canvas sails, axle wheel clatter on cobblestone vs mud, anchor chain rattle).
- **Engine Subsystems (VS 1.22):** Authoritative server simulation inside custom `EntitySubGridVessel` + `SubGridBlockAccessor` (`IWorldAccessor` proxy for shipboard BlockEntities) synchronized to clients via compressed rigid-body transform snapshots (`X, Y, Z, Yaw, Pitch, Roll` + angular velocity) and dynamic local physics collider (`Harmony` patches on `EntityBehaviorControlledPhysics` / `PlayerPhysics` / `WorldCollision`).

### Why

- **The Vanilla Bottleneck:** Vintage Story already generates `1,000,000 × 1,000,000` worlds with meaningful regional geology—halite domes, bauxite deserts, slate valleys, warm tropics—yet vanilla traversal relies on tiny 4-slot Elk saddlebags, cramped vanilla rowboats/rafts where you are glued to a seat, and static `Translocators` that bypass the landscape rather than making travel meaningful. Players end up abandoning remote expeditions or leaning on minimap teleport cheats because hauling back 800 blocks of lime and tin on foot is pure monotony.
- **Why Vintage Story Editor (`vs-live`) Unlocks This:** Multi-block vehicle physics live or die on dozens of razor-thin spatial and animation edge cases: player feet jittering on moving decks, chests losing sync when rotated, sails clipping masts, camera horizon sickness, and chunk handoff stalls. In normal VS modding, testing one fix in `EntityPlayerPhysics` takes a 60-second compile-restart-load loop. With `vs-live`, engineers can edit `SubGridCollision` or `HelmController` C# live, orbit the ship using `vs_viewport(mode="eject")` from alongside the hull while moving at 8 knots, inspect real-time force vectors, and capture third-person motion GIFs across every turn and wave state.
