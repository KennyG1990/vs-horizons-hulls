# Floating Bases: Measured Server Cost & Vessel Limits

Horizons & Hulls supports player-built floating bases up to **12,000 blocks** (hull + balloon combined) extending up to **64 blocks** from the capstan in each direction (up to a 128-block span). These limits are derived directly from uncontended dedicated-server measurements against two hard operational budgets:

- **Server tick budget:** `<= 4.0 ms/tick` for all active vessels combined (out of a 33–50 ms server tick).
- **Launch stall budget:** `< 500 ms` server pause on `CastOff`.

## Measured Server Benchmarks (Solo Dedicated Server, `N=1`)

| Vessel Class | Dimensions | Hull + Cloth = Total Blocks | Mass | Bag Air (Max Lift) | Launch (`CastOff` / `Assemble`) | Steady Tick Cost | Breakdown (`forces / ground / mach / coll`) | Live Block / Cargo Edit | Snapshot Size (Pack / Open) | LayUp |
|---|---|---:|---:|---:|---:|---:|---|---:|---:|---:|
| Standard Airship (`q`) | 1 deck | 2,255 | ~2 t | ~21k | 30–59 ms (warm) | 0.49 ms/tick (1) / 2.21 ms/tick (3) | `0.037 / 0.005 / 0.009 / 0.005 ms` | — | — | — |
| Small Floating Base (`big1`) | 30 × 12, 1 floor | 1,338 + 6,587 = **7,925** | 9 t | 51,943 (12 t) | **140 ms** | **0.22 ms/tick** (airborne) | `0.03 / 0.01 / 0.00 / 0.01 ms` | 0.07 ms | 35 KB (`25 / 97 ms`) | — |
| 10k Floating Base (`base10k`) | 35 × 17, 2 decks | 1,916 + 8,334 = **10,250** | 12.6 t | 80,617 (26.4 t) | **265–289 ms** | **0.32–1.56 ms/tick** (airborne) | Live edit + 2 riders + twin engines | 11–33 ms block / 3.6–5.6 ms chest cargo (`MassVersion`, 0 hull rebuild) | — | **116–130 ms** |
| Oversized 2-Floor Base (`big2`) | 44 × 20, 2 floors | 4,861 + 12,514 = **17,375** | 28 t | 134,933 (31 t) | **429 ms** (+236 ms init + 224 ms step = ~890 ms) | **1.47 ms/tick** (afloat) | `0.49 / 0.05 / 0.00 / 0.02 ms` | 1.06 ms | 73 KB (`5 / 114 ms`) | **182 ms** |
| Oversized 3-Floor Base (`big3`) | 64 × 28, 3 floors | 12,241 + 17,925 = **30,165** | 64 t | 230,079 (52 t) | **347 ms** (+200 ms init + 200 ms step = ~750 ms) | **3.69 ms/tick** (afloat) | `1.22 / 0.16 / 0.00 / 0.11 ms` | **9.92 ms** | 123 KB (`7 / 261 ms`) | **299 ms** |

## Resulting Production Limits

1. **Block cap (`AtlasConfig.MaxBlocksPerGrid = 12,000`):**
   - Raised 4× from the initial 3,000-block limit.
   - Fits full 10,000-block multi-deck floating bases with headroom while keeping launch stalls under `< 500 ms` (`265–289 ms` at 10,250 blocks) and airborne tick costs around `0.3–1.3 ms/tick` (allowing multiple active bases within the `4 ms/tick` server-wide budget).
   - Above ~17,000 blocks, launch + first-step initialization exceeds the 500 ms stall budget, and at 30,000 blocks a single vessel consumes 92% of the entire server tick budget (`3.69 ms/tick`) with `~10 ms` single-block edit spikes.
2. **Scan reach (`ShipYard.Reach = 64`, `Gather.Reach = 64`):**
   - Raised from 40 blocks to 64 blocks from the capstan along each axis (up to a 128-block vessel span when the capstan is placed near midships).
3. **Clear refusal messages:**
   - Exceeding the block cap reports: `"This is made of more than 12000 blocks. Leave a gap between it and anything else that is built."`
   - Exceeding reach reports: `"This reaches more than 64 blocks from here. Leave a gap between it and anything else that is built."`
4. **Client & live-edit safeguards:**
   - Client sub-grid meshing (`GridMesher` in Atlas Core) is budgeted at `<= 14 ms/frame` across 8×8×8 sections so launching or approaching a 10,000-block base spreads upload cleanly across frames instead of freezing the client.
   - Chest and barrel cargo edits use Atlas Core's `MassVersion` fast path (recomputing mass/CoM/inertia without triggering a full `HullMap.Build` cavity flood-fill).
   - Heating large balloon volumes scales physically with burner count (`3 MW` per burner): a 10k floating base with 80,000 blocks of hot air lifts off promptly with 6–8 burners, whereas under-burnered 135,000+ block envelopes warm realistically slowly.
