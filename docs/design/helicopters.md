# Real helicopters: single-rotor and tandem Chinook

Specified on 2026-12-27: both a **true single-main-rotor helicopter** (with a counter-thrust tail rotor) and a **twin-rotor counter-rotating tandem helicopter** (Chinook-style), with real blade flapping, gyroscopic precession, full collective/cyclic/pedal flight controls, modular mechanical drivetrain parts (drive shafts, directional/reversing gearboxes, freewheel clutches), and heavy-lift helicopter gameplay — with **server performance as top priority** and **strict role balance against hot-air airships**.

Builds directly on [Blades and wings you shape yourself](blades-you-shape.md) and [Controls that stay put, and holds](flight-controls.md). Existing airships, balloons, boats, coaxial rigs, and quad-rotors stay 100% compatible.

---

## 0. Role balance: Helicopter vs Hot-Air Airship (hard design pillar)

**A helicopter must NEVER make a hot-air airship obsolete.** Neither aircraft is "strictly stronger" — each dominates its own real-world mission through physical laws (not arbitrary caps):

| Dimension | Hot-Air Airship *(Buoyant Freighter & Sky-Base)* | Helicopter *(Agile VTOL & Precision Utility)* |
|---|---|---|
| **Lift physics** | Static buoyancy from heated envelope — holding weight aloft takes only trickle burner heat (`~1/4` the fuel/tonne-hour of rotors). | Momentum-theory rotor lift (`P_hover = T^(3/2) / √(2ρA)`) — every second hovering burns continuous engine torque & steam/fuel. |
| **Useful payload & size** | **Heavy bulk hauler:** multi-deck cargo holds, mobile workshops, 10× payload per engine, huge deck space. | **Tight weight budget:** thrust scales sub-linearly (`T ∝ (P·D)^(2/3)`). Even a twin-rotor Chinook is a short-haul tactical/sling lifter, never a bulk freighter. |
| **Endurance, range & ceiling** | **Long-haul & high-altitude:** crosses continents on one fuel load, hovers near-silently with engines off, reaches high peaks easily. | **Short/medium range & density-limited ceiling:** thin air at altitude (`ρ(y)`) reduces rotor lift & climbs fuel burn; demands fuel planning and pit stops. |
| **Wind & tight terrain** | Giant envelope catches crosswinds; needs wide skyport berths or open clearings. | **Compact & wind-cutting:** punches cleanly into `12+ m/s` headwinds; drops into forest clearings, canyon mines, and tiny ledges. |
| **Speed, agility & utility** | Steady stately cruise, wide turn radius. | **Fast short-range hops**, instant side-slip/hover precision, and **belly sling-lifting** fallen timber, ore carts, or small boats out of rough terrain. |
| **Piloting & maintenance** | Forgiving, relaxed; buoyant safety cushion if an engine stalls. | Active pilot engagement: RPM/torque governor limits, VRS awareness, tail-rotor clearance, and autorotation if an engine fails. |

**Resulting synergy:** Players haul bulk freight, explore distant regions, and run mobile sky-bases (even with a rooftop helipad!) on **hot-air airships**, while launching **single-rotor scouts** and **tandem Chinooks** for fast local errands, stormy weather, tight mountain/forest pickups, and heavy-lift sling transport.

---

## 1. Server performance contract (top priority)

Everything in this system is engineered so a busy multiplayer server can fly dozens of helicopters without tick spikes:

| Budget / Invariant | Target | How it is enforced |
|---|---|---|
| Per-rotor physics step | **≤ 0.02 ms / rotor / tick** | Zero per-blade or per-voxel loops during flight. Thrust and torque come from the sections of the carved blades (`RotorShape`), the same as on a plain hub, turned in their roots by the collective. They are worked out when a state is first met, about a quarter of a millisecond each, and looked up from then on. Lock number, inertia and coning slope are worked out once when the blades change. Per tick each hub looks up its thrust and torque and evaluates closed-form Tip-Path-Plane (TPP) flapping and gyroscopic equations. |
| 20 helicopters flying simultaneously | **< 0.50 ms / tick total** | Verified by dedicated automated benchmark (`hlp`) on a stock dedicated server. |
| Drivetrain graph solve (`Shafts.Find`) | **0.000 ms / tick in flight** | Solved strictly when `Body.BlocksVersion` changes; cached per ship. |
| Ground-effect & obstacle clearance | **Throttled (2–4 Hz)** | Fast rainmap probe + coarse bounding-sphere prefilter; zero per-tick voxel scans. |
| Unconditional 40 Hz stability | **0 NaN, 0 Clang** | Implicit first-order flapping integration (`a1_next = (a1 + (dt/τ_f)·a1_eq) / (1 + dt/τ_f)`) and sub-clamped gyroscopic torque (`|τ_gyro| ≤ 0.4·I_hull·|Ω|/dt`) prevent numerical blow-up even on lightweight 500 kg rotorcraft. |
| Visuals & audio (coning, disc tilt, downwash, blade slap) | **0 extra network packets** | Driven 100% client-side from existing `Body.SetSignal(...)` floats (`heli_a0`, `heli_a1`, `heli_b1`, `heli_rpm`, `heli_col`, `heli_wash`). |

---

## 2. Aerodynamic & rigid-body physics

### 2.1 Tip-path-plane (TPP) flapping & 90° gyroscopic phase lag
Each swashplate-equipped lifting hub tracks three compact scalar states:
- **Coning angle `a_0`** (radians upward): rises with thrust/weight ratio (`a_0 = γ·C_T / (8·σ·...)`), visibly bending the spinning rotor disc upward when carrying heavy loads.
- **Longitudinal disc tilt `a_1` (pitch)** and **lateral disc tilt `b_1` (roll)**, clamped to the physical mast-stop limit (`±18°`).
- **True 90° gyroscopic phase lag:** Cyclic pitch applied at azimuth `ψ - 90°` tilts the rotor disc at `ψ`. The swashplate linkage applies the mechanical 90° phase advance so pilot forward cyclic tilts the disc forward, while external aerodynamic disturbances (gusts, forward-flight dissymmetry of lift) exhibit authentic 90° precessed response!

### 2.2 Real gyroscopic precession on the hull
A spinning rotor carries angular momentum `L = I_rotor · ω · ahead`. When the fuselage rotates at angular velocity `Ω_hull`, the rotor exerts the real gyroscopic reaction torque on the airframe:

$$\tau_{\text{gyro}} = -( \Omega_{\text{hull}} \times (\kappa_{\text{hinge}} \cdot L) )$$

- Articulated flapping-hinge mast transmission factor `κ_hinge = 0.18` (`Ship.GyroCoupling`): real articulated rotors transmit ~18% of rigid-wheel angular momentum directly through the mast while the remainder manifests in TPP flapping. Pitching nose-down induces coupled roll; rolling induces coupled pitch (diminished automatically to `0.0 N·m` on counter-rotating twin-rotor Chinooks where `L_fore + L_aft ≈ 0`, accurately reflecting why real tandem/coaxial helicopters have dramatically less gyroscopic cross-coupling than single-rotor helicopters!).
- Clamped smoothly against hull inertia so extreme maneuvers remain stable at 40 Hz (`dt = 0.025 s`).

### 2.3 Authentic rotorcraft flight regimes
- **Dissymmetry of lift & blowback:** At forward advance ratio `μ = V_horiz / (ω·R)`, the advancing blade generates more lift than the retreating blade, causing nose-up flapback proportional to airspeed. Pushing past `μ > 0.35` triggers **retreating-blade stall** (buffet + roll toward the retreating side), establishing a real physical top speed (`V_NE`).
- **Effective Translational Lift (ETL):** Between `3` and `6 b/s` horizontal airspeed, clean airflow replaces recirculating hover downwash: induced drag falls and lift rises `+12–18%`, letting heavy-lift builds climb away smoothly with a running takeoff.
- **Ground Effect (IGE):** Existing Cheeseman–Bennett ground cushion (`AGL < 2·R`) remains active—an overloaded Chinook can hover 2 blocks off the ground, nose forward into ETL, and climb out cleanly.
- **Vortex Ring State (VRS / Settling with Power):** Descending nearly vertically (`V_horiz < 2.5 b/s`) at `vy ∈ [-4.5, -2.2] b/s` under high collective stalls the rotor in its own downwash (`-30%` lift + buffet). Pulling *more* collective deepens the sink; recovering via **forward/lateral cyclic** (Vuichard escape) flies out of the vortex into clean air.
- **Rotor RPM Droop & Governor:** Pulling excessive collective demands more torque than the steam engine(s) produce → rotor RPM droops → lift drops sharply! An automatic governor holds target `100%` RPM while engine power allows, and warns when approaching max torque.
- **The stop of the collective:** The lever never goes past the pitch at which these blades push hardest in the air that comes past them just then, neither by hand nor in assist mode. Beyond it they stall: less lift, much more torque.
- **What else sits on the shaft of a rotor:** The shaft turns as fast as the rotor needs, whatever the ship is to do. So a propeller there has blades that turn in their roots, and the pitch stick sets how hard it pushes, ahead or astern. When the engines cannot keep the rotor at its speed, the propeller gives way first. A plain hub keeps its fixed blades and turns with the rotor all the time. What it takes is missing from what the rotors can carry. Several tail rotors on one shaft share the work.
- **Autorotation (Engine-Out Glide & Flare):** When an engine stops or runs out of steam, a **Freewheel Clutch** decouples the shaft. Lowering collective (`Shift`) lets upward airflow drive the rotor back up into the green RPM band during a controlled glide, storing kinetic energy in `I_rotor` to **flare and cushion** (`Space`) at `~10` blocks AGL for a safe power-off landing!
- **The tail rotor's blades:** The pedals turn its blades in their roots, and what they push comes out of the same sums as for the main rotor: shape, turning speed, and the air that comes past from all sides. Turned back beyond nothing, the blades push the other way, and then they are worked out as they look from behind. Stick and lever are coupled to the pedals, so in calm air the nose stays when the lever moves. A side wind or fast flight needs another foot. With the assist on, the governor feels the air past the ship and sets that foot. The pedals stop where the blades would stall. When the governor needs more than 92 percent of that to hold the nose, it raises the lever no further.
  With the blades from the checks (four, 1.5 blocks out, half a block wide) and the tail gearbox the tail pushes 2,100 N at most, at 20 degrees. The rotor of the same helicopter needs 1,170 N of it at the lever that lifts 1,100 kg, and the tail then takes 16 of 100 kW. Without the tail gearbox it turns at half the speed, pushes 530 N, and holds for about 580 kg.
- **Mast Bumping & Tail-Rotor Loss:** Hard cyclic beyond `14°` or negative-G pushover clangs the mast stops and strains hub bolts (`Shakes`). Clipping a tail rotor splinters its blades and removes anti-torque—recoverable by entering autorotation or flying fast enough (`> 8 b/s`) for a vertical tail fin to weathervane the ship for a running landing.

---

## 3. Supported helicopter archetypes & automatic control mixing

All control mixing is inferred automatically from the physical block layout (zero hidden config menus required):

| Archetype | Physical Layout | Automatic Mixing |
|---|---|---|
| **Single-Rotor + Tail Rotor** *(Huey / Bell / Sikorsky)* | 1 vertical `swashhub` + 1 lateral `tailhub` mounted ≥ 2.5 blocks aft/fore of CoM (can share **one shaft** via `revgear`/`tailbox`!) | **Collective:** main rotor pitch. **Cyclic (`W/S`, `Q/E`):** main swashplate tilt + automatic ~2° lateral trim against tail-rotor translating tendency. **Pedals (`A/D`):** tail rotor pitch = `Q_main / L_tail` anti-torque feed-forward + `±30°` yaw command. |
| **Twin Tandem Counter-Rotating** *(CH-47 Chinook)* | 2 vertical `swashhub`s separated ≥ 4 blocks fore/aft, counter-rotating via `revgear` on a synchronized shaft | **Collective:** both rotors together. **Pitch (`W/S`):** **differential collective** (aft +, fore −) + symmetric cyclic. **Roll / Strafe (`Q/E`):** both rotors lateral cyclic together. **Yaw (`A/D`):** **differential lateral cyclic** (fore left, aft right) — zero tail rotor needed, 100% power into lift! |
| **Coaxial Single-Mast** *(Kamov)* | 2 counter-rotating vertical `swashhub`s stacked on one mast | **Collective & Cyclic:** both discs together. **Yaw (`A/D`):** differential torque (upper +collective, lower −collective) for crisp hover turns with zero tail boom! |
| **Quad / Multi-Rotor** *(Skyfire / Heavy Lifter)* | 4+ vertical hubs on outriggers/nacelles (existing builds stay 100% compatible) | Differential thrust leveling + optional swashplate cyclic/yaw authority. |

**Key drivetrain fix (`Shafts.cs`):** A shaft is classified as a lifting helicopter drive (`Lifts == true`) when it drives ≥ 1 vertical rotor and any horizontal rotors on the same shaft are lateral anti-torque tail rotors (`tailhub` or sideways `hub` perpendicular to `Bow`), so a single engine can drive both main and tail rotors cleanly just like a real helicopter!

---

## 4. Mechanical drivetrain & airframe components

All parts follow Vintage Story's wood/iron/brass craftability rules (`tests/Crafting/run.py`, zero non-vanilla dependencies, Kin & Craft `Rests()` compliant):

| Component | Block Code | What It Does & How Players Use It |
|---|---|---|
| **Swashplate Rotor Hub** | `horizonshulls:swashhub-{up\|down}` | Replaces/upgrades a vertical `hub` with a collective + 2-axis cyclic swashplate & flapping hinge. Animated tilting ring + pitch links (`IGridParts`). Plain `hub` stays fixed-pitch for cheap fans/propellers. |
| **Directional / Reversing Gearbox** | `horizonshulls:revgear-{n\|e\|s\|w\|u\|d}` | **Right-click (wrench or bare hand)** to cycle **output direction** (`Straight`, **`Reverse` CW↔CCW**, `90° Left / Right / Up / Down` bevel turn with selectable spin sign) and **Shift+right-click** to cycle **gear ratio** (`1:3`, `1:2`, `1:1`, `2:1`, `3:1`). Lets players counter-rotate Chinook/coaxial rotors and step up tail-rotor RPM in 1 block! |
| **Freewheel Overrunning Clutch** | `horizonshulls:clutch-{ns\|we\|ud}` | Transmits positive torque from engine → shaft; automatically disengages when engine torque drops below zero or engine stalls. Enables **engine-out autorotation** AND **twin-engine redundancy** (one dead engine never drags the live engine!). |
| **Heavy Drive Shaft** | `horizonshulls:driveshaft-{ns\|we\|ud}` | Slim iron-banded shaft for long fuselage sync tunnels (Chinook overhead sync shaft) and slim tail booms; handles high helicopter torque cleanly and rotates visually. |
| **Tail Rotor Gearbox** | `horizonshulls:tailbox-{n\|e\|s\|w}` | Compact 90°/45° end-of-boom bevel housing that takes a longitudinal tail shaft and outputs sideways to a `tailhub` (with built-in optional 2:1 step-up). |
| **Variable-Pitch Tail Hub** | `horizonshulls:tailhub-{n\|e\|s\|w}` | Compact anti-torque rotor hub (radius `1–3` blocks, adze-carved blades) with automatic torque cancellation + `A`/`D` yaw pedal pitch linkage. |
| **Helicopter Skids** | `horizonshulls:skid-{ns\|we}` | Forgiving iron-shod landing gear with higher ground friction and impact absorption for firm running/autorotation touchdowns without splintering hull planks. |
| **Belly Sling Hook** *(fun heavy-lift!)* | `horizonshulls:slinghook` | Mounts under the fuselage to lower a sling cable and airlift heavy external loads (**Heavy World fallen oak trunks**, ore carts, timber crates, small boats) with real pendulum sway physics. Works standalone (via Atlas Core's own `IRope`) and with RopeWerks! |

---

## 5. Flight controls, instruments & fun gameplay

### 5.1 Controls (Helm or Cockpit)
When piloting a ship equipped with Swashplate Hub(s):
- **`Space` / `Shift` — Collective:** Smoothly raises/lowers blade pitch (`-2°` autorotation to `+16°` max climb); governor holds rotor RPM automatically.
- **`W` / `S` — Pitch Cyclic:** Nose down/accelerate forward, nose up/flare & brake (differential collective on Chinook).
- **`Q` / `E` — Roll Cyclic:** Bank into turns or side-slip left/right cleanly onto a skyport pad.
- **`A` / `D` — Anti-Torque Pedals:** Spin smoothly in hover (tail-rotor pitch on single-rotor; differential lateral cyclic on Chinook; differential torque on coaxial).
- **Control Mode (`F` window toggle):**
  - **Stabilized Assist (default):** Releasing `W/S/Q/E` gently re-centers cyclic toward level attitude with mechanical Bell/Hiller stabilizer-bar damping—accessible to fly in minutes while preserving real helicopter feel.
  - **Full Manual:** Pure raw cyclic + trim (`Ctrl + W/S/Q/E` sets hands-off cruise trim) for pilots who want to feel full flapback, translating tendency, and gyroscopic precession.
- **Steersman & Skyport Berth (`#35`, `#36`):** All holds (`Height`, `Heading`, `Speed`, `Place` auto-hover) and `#36` skyport berths work seamlessly with helicopters!

### 5.2 Cockpit gauges, Pre-Flight Overview & Immersion
- **Rotor RPM & Torque indicator** on the instrument board (`92–105%` green arc, `< 88%` low-RPM droop warning, `> 115%` overspeed strain warning).
- **Pre-Flight Overview (`Shift + right-click` capstan/helm):** Reports detected archetype (`Single-rotor + tail`, `Tandem Chinook`, `Coaxial`), **OGE vs IGE hover lift**, **net yaw torque balance** (explicitly flags unbalanced same-direction rotors!), **intermeshing rotor sync status**, and blade weight balance.
- **Client-side Rotor Downwash & Sound:** Dust/sand/snow/water spray particles under the disc when `AGL < 12` blocks, subtle blade-slap audio modulation under high collective/flare loads, and visible spinning disc coning + cyclic tilt!
- **Interactive Handbook Diagrams:** Extend `RotorGuide` (`build` pages) with step-by-step diagrams for **Single-Rotor + Tail Rotor** and **Twin-Rotor Chinook** drivetrains + `revgear` / `clutch` wiring.

---

## 6. Phased implementation order

1. **Phase 1 — Modular Drivetrain:** `BlockRevGear` (direction & ratio cycling), `BlockClutch` (overrunning freewheel + multi-engine isolation), `BlockDriveShaft`, `BlockTailBox`, `Shafts.Find` upgrade allowing main + lateral tail rotor on one `Lifts` shaft and detecting synced tandem/coaxial layouts.
2. **Phase 2 — Closed-Form Helicopter Physics (`O(1)`/rotor):** Precomputed `HubShape` flapping/Lock/inertia constants, thrust and torque from the carved blade sections, implicit TPP `(a0, a1, b1)` flapping + 90° phase lag, sub-clamped gyroscopic precession, ETL, VRS, RPM droop + governor, freewheel autorotation, and automatic single-rotor / Chinook / coaxial torque & control mixing.
3. **Phase 3 — Swashplate Hub, Tail Hub, Skids & Controls:** `BlockSwashHub`, `BlockTailHub`, `BlockSkid`, `HelmInput` cyclic/pedal/collective + Assist vs Manual mode, `GaugeBoard` RPM/torque readout, `Overview` helicopter diagnostics, and client-side animated swashplate + coning + downwash particles.
4. **Phase 4 — Heavy-Lift Sling Hook & Handbook Guides:** `BlockSlingHook` external cargo airlift (crates/carts/trunks with pendulum sway), `RotorGuide` single-rotor & Chinook interactive diagrams, and full visual verification under `vs-live#41`.

- **Swashplate Rotor Hub (`1:9` internal mast reduction)** & **Variable-Pitch Tail Hub (`1:4` internal bevel reduction):** Match the 150 HP steam engine's peak-power angular velocity (`~93 rad/s`) cleanly to realistic main-rotor and tail-rotor tip speeds without needing stacked gearboxes.

---

## 7. Done when (acceptance criteria)

- [x] **Single-rotor helicopter** (1 `swashhub-up` + 1 `tailhub` driven from one engine through `clutch` + `driveshaft` + `tailbox`) lifts off, hovers within `< 1°/s` yaw drift hands-off, turns `360°` cleanly on pedals, cruises `> 12 b/s` on cyclic alone, and lands smoothly.
- [x] **Twin-rotor Chinook** (2 counter-rotating synced `swashhub-up` rotors via `revgear`, zero tail rotor) lifts heavy cargo, pitches via differential collective, sidesteps via lateral cyclic, yaws `360°` via differential lateral cyclic, and stays controllable on 1 engine when the 2nd engine stops (via `clutch`).
- [x] **Flapping & gyroscopic precession verified:** 90° cyclic-to-disc phase lag, forward-flight blowback, `+10–30%` ETL lift gain at `6 b/s`, Cheeseman–Bennett IGE cushion, VRS lift loss + forward-cyclic Vuichard recovery, and gyroscopic pitch↔roll cross-coupling matching analytical `-(Ω × (κ_hinge · L))` within 15% (and cancelling to `0.0 N·m` on Chinook).
- [x] **Autorotation verified:** Engine cut at `80` blocks AGL with `clutch` maintains green rotor RPM on lowered collective and lands safely (`vy < 2.8 b/s`) on skids.
- [x] **Directional/reversing gearbox verified:** Right-click cycles straight/reverse/bevel output directions and `1:3..3:1` ratios; persists cleanly across save/restart and ship `CastOff`/`LayUp`, and respects `ShipYard.Rests()`.
- [x] **Heavy-lift sling hook verified:** Airlifts a heavy external cargo body (`~640 kg` on twin-engine Chinook, scaling up on multi-engine builds) cleanly from point A to point B with real pendulum damping via Atlas Core `IRope` (works standalone without RopeWerks).
- [x] **Airship vs helicopter balance gate:** Automated comparison (`hlb`) confirms that for equal engine tier, a hot-air freighter achieves **≥ 3× useful payload** and **≥ 3× hover fuel efficiency/tonne**, while the helicopter dominates `12 m/s` headwinds (`+14 b/s` vs `-1.1 b/s`) and tight landing footprint (`4.9×` smaller radius).
- [x] **Server performance gate:** **20 helicopters flying simultaneously cost `< 0.50 ms/tick`** (`~0.21 ms/tick`, `~0.010 ms/helicopter/tick`), `0` NaN, `0` instability, and survive server restart (`hlr`).
- [x] **Crafting & compatibility:** All 8 new parts + recipes + handbook pass `tests/Crafting/run.py` (`0` warnings/errors), respect `ShipYard.Rests()` / `patches/rest.json`, leave all existing airship/boat/rotor suites 100% green, and pass independent review (`APPROVE`).
