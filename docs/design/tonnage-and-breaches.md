# Tonnage Displacement, Reef Breaches, Bilge Pumping & Hull Upkeep

Requested & tracked in [issue #8](https://github.com/KennyG1990/vs-horizons-hulls/issues/8).

## 1. Tonnage Displacement & Freeboard Calibration

Vessel buoyancy obeys real Archimedes displacement (`1,000 kg = 1.0 m³` displaced seawater) combined with container cargo weight (`CargoWeight`, up to `2,500 kg` per container) and hydrostatic overtopping (`1.7 * over^1.5 m³/s` once a gunwale dips below the water surface).

The Ship Overview (`Overview.Balance.WaterRoom`) calculates each hull's exact remaining safe deck-cargo tonnage before the lowest rim submerges or the vessel becomes top-heavy:

| Vessel Class | Approximate Footprint | Gunwale Freeboard (Light) | Empty Mass | Safe Payload (`WaterRoom`) | Overloaded Behavior |
|---|---|---:|---:|---:|---|
| Open Skiff / Small Raft | `7 × 5`, 1-block freeboard | `~0.6–0.9 b` | `~1.0–1.5 t` | `~3–6 t` | Overloading with heavy metal chests sinks freeboard strictly per Archimedes until water spills over the gunwale |
| Coastal Sloop | `13 × 7`, 2-block freeboard | `~1.4–1.8 b` | `~3.5–5.5 t` | `~25–45 t` | Carries multi-tonne ore/ingot holds cleanly with dry freeboard |
| Ocean Cog / Freighter | `21 × 9+`, 3-block freeboard | `~2.2–2.8 b` | `~9–16 t` | `~80–160+ t` | Deep-water bulk hauler; compartmentalize with watertight bulkheads against reef breaches |

## 2. Localized Reef & Cliff Breaches (Never Permanent Deletion)

Hard solid-terrain impacts (`Stone`, `Metal`, `Ice`, `Ceramic`, `Brick`, or high-speed `Gravel`) below or at the waterline (`WorldPos.Y <= WaterSurfaceY + 1.0`, prioritizing contacts up to `WaterSurfaceY + 0.85`) report exact inward normal closing speed from Layer-0 `GroundContacts.Solve` and `BodyContacts.Resolve` (`ISubGridBody.PopTerrainStrikes()`). Soft sand/soil groundings and low-speed parallel quay scrapes never breach a hull.

When blocked closing speed exceeds the struck hull block's material threshold, Horizons & Hulls opens a **localized dynamic Torricelli orifice leak** (`0.015–0.09 m²`) strictly in the struck non-tank compartment (`IHullCavity.AddLeak`) rather than deleting the vessel:

| Hull Material | Base Breach Speed (`b/s`) | Marine Woodworm Wear | Progression Tier |
|---|---:|---|---|
| Softwood planking / plywood (`pine`, `birch`, `kapok`, `maple`) | `2.60 b/s` | Full (`1.0×`) | Copper tools (early river/coastal) |
| Hardwood planking / plywood (`oak`, `ebony`, `walnut`, `larch`, `redwood`, ...) | `3.25 b/s` | Full (`1.0×`) | Copper tools (sturdy coastal) |
| Copper sheathing (`horizonshulls:sheet-copper`) | `4.20 b/s` | **Immune (`0.0×`)** | Copper plates + nails (`6` sheets/craft) |
| Iron sheathing (`horizonshulls:sheet-iron`) | `5.20 b/s` | **Immune (`0.0×`)** | Iron plates + nails (`6` sheets/craft) |
| Steel sheathing (`horizonshulls:sheet-steel`) | `6.50 b/s` | **Immune (`0.0×`)** | Steel plates + nails (`6` sheets/craft) |

- **Mass & Wear Scaling:** Effective breach speed scales gently with displacement mass (`(10t / Mass)^0.15`, clamped `[0.75, 1.15]`) and worn unsheathed wood loses up to `30%` breach resistance until patched or laid up.
- **Watertight Bulkheads:** Compartments separated by watertight hull bulkheads stay isolated — breaching a bow hold leaves an undamaged stern compartment dry.
- **Persistence:** Dynamic breach orifices, floodwater, and hull wear persist across block edits (`HullMap.Inherit`) and server restarts (`.vcdbs` snapshots).

## 3. Recovery: Bilge Pumping, Hull Pitch Patch & Flood Alarms

1. **Dual-Role Ballast & Bilge Pump (`horizonshulls:ballastpump-*`):**
   - Works on **any** ship (no ballast tanks required): right-clicking pumps `600 L` (`0.60 m³`) of floodwater out per hand crank.
   - When coupled to a running steam engine shaft (including a dedicated `PumpsOnly` shaft), automatically pumps bilge out at `~3–5 m³/s` whenever non-tank floodwater exceeds `20 L`, easily outpacing reef breaches while crew patches the hole.
2. **Hull Pitch Patch (`horizonshulls:pitchpatch`):**
   - Survival-craftable from early Copper-age materials (`3` planks + `2` flax twine + `1` resin or `2` rendered fat -> `2` patches).
   - Right-clicking aboard seals the nearest active breach orifice, reduces hull wear by `50%`, and consumes 1 patch (never wasted on an intact, clean hull).
3. **Marine Woodworm / Fouling Upkeep:**
   - Only accumulates while actively sailing an unsheathed wooden hull in water (`~6` continuous sailing hours to full wear, adding up to `+18%` fouling drag and `-30%` breach resistance, with a tiny `0.006 m²` seep at `>= 98%` neglect).
   - Underwater sheathing with `sheet-copper`, `sheet-iron`, or `sheet-steel` prevents accumulation completely (`UnsheathedShare = 0`). Patching or drydocking (`LayUp`) restores the hull.
4. **Alarm Bell (`AlarmCause.Flood`):**
   - Sounds **Caution** on any active breach or `>= 15%` compartment flooding, and **Danger** at `>= 45%` flooding; clears once patched and pumped dry.

## 4. Copper -> Steel Cost Progression Balance

- **Early Copper Tier:** Rafts/sloops (`planking`, `timber`, `helm`, `capstan`, `rudder`, `sail`, `pitchpatch`, `sheet-copper`, `ballastpump`) require only copper tools/plates so coastal sailing, copper sheathing, and breach repair are immediately accessible.
- **Brass & Iron Tier:** Steam propulsion (`engine`, `boiler`, `sheet-iron`), `instruments`, `steersman`, and deep ballast diving require iron & brass investment commensurate with faster ocean voyages and heavy bulk hauling.
- **Steel Tier:** `sheet-steel` (`6.5 b/s` reef resistance) and steel chains anchor end-game deep-sea freighters and armored expedition hulls.
