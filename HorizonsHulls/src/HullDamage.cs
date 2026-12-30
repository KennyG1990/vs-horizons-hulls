using System;
using System.Collections.Generic;
using System.Globalization;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace HorizonsHulls
{
    /// <summary>
    /// Plank, caulking twine, and resin/pitch repair patch carried aboard ships to seal localized reef breaches
    /// and re-pitch hull planking worn by saltwater sailing (#8).
    /// </summary>
    public sealed class ItemPitchPatch : Item
    {
        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent by, BlockSelection sel, EntitySelection entity, bool first, ref EnumHandHandling handling)
        {
            if (ShipYard.Rests(api) || !first || sel?.Position == null) return;
            if ((by as EntityPlayer)?.Player is not { } player) return;
            var atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas != null && atlas.TryFindAboard(sel.Position, out var body, out var cell))
            {
                handling = EnumHandHandling.PreventDefault;
                if (api.Side == EnumAppSide.Server && player is IServerPlayer sp)
                    api.ModLoader.GetModSystem<ShipYard>()?.UsePitchPatchAboard(sp, body.Id, cell, slot);
                return;
            }
            handling = EnumHandHandling.PreventDefault;
            if (api.Side == EnumAppSide.Server && player is IServerPlayer spAshore)
                spAshore.SendIngameError("horizonshulls-pitchpatch-ashore", Lang.GetL(spAshore.LanguageCode ?? "en", "horizonshulls:pitchpatch-ashore"));
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot slot) =>
            ShipYard.Rests(api)
                ? base.GetHeldInteractionHelp(slot)
                : new[] { new WorldInteraction { ActionLangCode = "horizonshulls:pitchpatch-help", MouseButton = EnumMouseButton.Right } }.Append(base.GetHeldInteractionHelp(slot));
    }

    public sealed partial class Ship
    {
        public const string WearTag = "horizonshulls.wear";
        const double WearFullSec = 21600.0; // 6 hours of continuous unsheathed saltwater sailing to reach full wear
        const double BreachMergeCooldownSec = 0.35;

        long wearScanVer = -1;
        double savedWear = -1;
        double breachCooldown;

        /// <summary>Cumulative saltwater hull wear in [0..1] on unsheathed wood planking (0 on copper/iron/steel sheathed hulls).</summary>
        public double HullWear { get; private set; }
        /// <summary>Fraction [0..1] of lower underwater hull cells that are unsheathed wood rather than metal sheathing.</summary>
        public double UnsheathedShare { get; private set; }
        /// <summary>World position of the most recent hull breach (consumed by ShipYard.Blades for audio &amp; alarms).</summary>
        public Vec3d LastBreachWorld;

        /// <summary>Total active dynamic breach orifice area (m^2) across non-tank hull compartments.</summary>
        public double TotalLeakArea
        {
            get
            {
                double sum = 0;
                var cavs = Body.Cavities;
                for (int i = 0; i < cavs.Count; i++)
                    if (!cavs[i].IsTank) sum += cavs[i].LeakArea;
                return sum;
            }
        }

        /// <summary>Count of active dynamic breach leaks across non-tank hull compartments.</summary>
        public int ActiveLeakCount
        {
            get
            {
                int n = 0;
                var cavs = Body.Cavities;
                for (int i = 0; i < cavs.Count; i++)
                    if (!cavs[i].IsTank) n += cavs[i].Leaks.Count;
                return n;
            }
        }

        /// <summary>Total floodwater (m^3) currently inside non-tank hull compartments.</summary>
        public double BilgeWater
        {
            get
            {
                double sum = 0;
                var cavs = Body.Cavities;
                for (int i = 0; i < cavs.Count; i++)
                    if (!cavs[i].IsTank) sum += cavs[i].Water;
                return sum;
            }
        }

        /// <summary>Highest flooded volume share [0..1] across all non-tank hull compartments.</summary>
        public double WorstFloodShare
        {
            get
            {
                double worst = 0;
                var cavs = Body.Cavities;
                for (int i = 0; i < cavs.Count; i++)
                {
                    var c = cavs[i];
                    if (c.IsTank || c.Volume < 0.25) continue;
                    double s = c.Water / c.Volume;
                    if (s > worst) worst = s;
                }
                return Math.Clamp(worst, 0.0, 1.0);
            }
        }

        void RestoreWearTag(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double w) && double.IsFinite(w))
            {
                HullWear = Math.Clamp(w, 0.0, 1.0);
                savedWear = HullWear;
            }
        }

        void FlushWearTag(bool force = false)
        {
            if (!force && Math.Abs(HullWear - savedWear) < 0.01) return;
            savedWear = HullWear;
            if (HullWear <= 1e-4) Body.SetTag(WearTag, null);
            else Body.SetTag(WearTag, HullWear.ToString("0.###", CultureInfo.InvariantCulture));
        }

        static bool IsMetalSheathing(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            return code.StartsWith("horizonshulls:sheet-") || code.StartsWith("game:metalblock-");
        }

        static bool IsHardwood(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            return code.Contains("oak") || code.Contains("ebony") || code.Contains("walnut")
                || code.Contains("purpleheart") || code.Contains("larch") || code.Contains("acacia")
                || code.Contains("redwood") || code.Contains("baldcypress");
        }

        /// <summary>Base blocked closing speed (blocks/s) required for hard rock/reef to breach a hull block of this material.</summary>
        public static double MaterialBreachSpeed(string code)
        {
            if (string.IsNullOrEmpty(code)) return 2.6;
            if (IsMetalSheathing(code))
            {
                if (code.EndsWith("-steel") || code.Contains("-steel-")) return 6.5;
                if (code.EndsWith("-iron") || code.EndsWith("-meteoriciron") || code.Contains("-iron-")) return 5.2;
                return 4.2; // copper, bronze, brass sheathing/blocks
            }
            if (IsHardwood(code)) return 3.25;
            return 2.6;
        }

        static double TerrainReefFactor(EnumBlockMaterial mat) => mat switch
        {
            EnumBlockMaterial.Stone => 1.0,
            EnumBlockMaterial.Metal => 1.0,
            EnumBlockMaterial.Ice => 1.0,
            EnumBlockMaterial.Ceramic => 1.0,
            EnumBlockMaterial.Brick => 1.0,
            EnumBlockMaterial.Gravel => 1.35,
            _ => double.PositiveInfinity
        };

        void RefreshSheathing()
        {
            if (wearScanVer == Body.BlocksVersion) return;
            wearScanVer = Body.BlocksVersion;
            int wood = 0, metal = 0;
            int lowY = (int)Math.Floor(Low);
            int cutY = lowY + 2;
            var cavs = Body.Cavities;
            bool IsExteriorAir(int nx, int ny, int nz)
            {
                if (Body.GetBlockCode(nx, ny, nz) != null) return false;
                for (int ci = 0; ci < cavs.Count; ci++)
                    if (cavs[ci].Contains(nx, ny, nz)) return false;
                return true;
            }
            var cells = Body.GetBlockPositions();
            for (int i = 0; i < cells.Count; i++)
            {
                var p = cells[i];
                if (p.Y > cutY) continue;
                string code = Body.GetBlockCode(p.X, p.Y, p.Z);
                if (string.IsNullOrEmpty(code)) continue;
                bool isMetal = IsMetalSheathing(code);
                bool isWood = !isMetal && (code.StartsWith("horizonshulls:planking") || code.StartsWith("horizonshulls:plywood")
                    || code.StartsWith("horizonshulls:timber") || code.StartsWith("game:planks-") || code.StartsWith("game:log-"));
                if (!isMetal && !isWood) continue;
                // Count only outer wetted hull skin cells (keel underside or face open to exterior sea/air, never interior hold air) so interior metal ballast/bulkheads cannot spoof exterior sheathing.
                bool outerSkin = p.Y == lowY
                    || IsExteriorAir(p.X, p.Y - 1, p.Z)
                    || IsExteriorAir(p.X + 1, p.Y, p.Z) || IsExteriorAir(p.X - 1, p.Y, p.Z)
                    || IsExteriorAir(p.X, p.Y, p.Z + 1) || IsExteriorAir(p.X, p.Y, p.Z - 1);
                if (!outerSkin) continue;
                if (isMetal) metal++;
                else wood++;
            }
            int total = wood + metal;
            UnsheathedShare = total > 0 ? (double)wood / total : 0.0;
        }

        /// <summary>
        /// Evaluates localized reef/cliff terrain strikes, saltwater woodworm wear vs copper sheathing,
        /// and axle-powered bilge pumping on every physics step (#8).
        /// </summary>
        void StepHullDamage(double dt, IBlockAccessor ba)
        {
            if (breachCooldown > 0) breachCooldown = Math.Max(0, breachCooldown - dt);
            RefreshSheathing();

            var strikes = Body.PopTerrainStrikes();
            if (strikes.Count > 0 && !Flying && !Trip.ActiveBerth && Body.SubmergedBlocks > 0.25 && breachCooldown <= 0)
            {
                double surfY = Body.WaterSurfaceY;
                double massScale = Math.Clamp(Math.Pow(10000.0 / Math.Max(1500.0, Body.Mass), 0.15), 0.75, 1.15);
                double wearScale = 1.0 - 0.30 * HullWear;
                bool breachedAny = false;

                for (int i = 0; i < strikes.Count; i++)
                {
                    var st = strikes[i];
                    if (double.IsFinite(surfY) && st.WorldPos.Y > surfY + 1.0) continue;
                    double reefFactor = TerrainReefFactor(st.TerrainMaterial);
                    if (!double.IsFinite(reefFactor)) continue;
                    string code = Body.GetBlockCode(st.Cell.X, st.Cell.Y, st.Cell.Z);
                    double vThresh = MaterialBreachSpeed(code) * massScale * wearScale * reefFactor;
                    if (st.Speed < vThresh) continue;

                    var target = FindCompartmentForStrike(st.Cell);
                    if (target == null) continue;
                    double area = Math.Clamp(0.015 + 0.018 * (st.Speed - vThresh), 0.015, 0.09);
                    // Seat keel and bottom-strake breaches along the outer underwater chine seam so shallow-draught wooden hulls flood naturally.
                    // Where the side stands outside the bottom there is nothing below that plank, and the hole stays in the plank that was struck. Otherwise no new plank would ever mend it.
                    double ly = st.Cell.Y <= target.Floor && (st.Cell.Y < target.Floor || Body.GetBlockCode(st.Cell.X, st.Cell.Y - 1, st.Cell.Z) != null)
                        ? Math.Clamp(Math.Min(st.Cell.Y + 0.05, target.Floor - 0.95), Low + 0.05, target.Ceiling - 0.15)
                        : Math.Min(st.Cell.Y + (st.Cell.Y <= target.Floor ? .05 : .35), target.Ceiling - 0.15);
                    if (target.AddLeak(new Vec3d(st.Cell.X + 0.5, ly, st.Cell.Z + 0.5), area))
                    {
                        LastBreachWorld = st.WorldPos.Clone();
                        breachedAny = true;
                        Body.Wake();
                    }
                }
                if (breachedAny) breachCooldown = BreachMergeCooldownSec;
            }

            // Gentle saltwater woodworm/fouling accumulation on unsheathed wooden hulls while actively sailing in water.
            if (Body.SubmergedBlocks > 0.5 && !Flying && !Anchored && !Trip.ActiveBerth)
            {
                if (UnsheathedShare > 0.01 && Math.Abs(Speed) > 0.5)
                    AdvanceMarineWear(dt, flush: false);

                // Modest biofouling hydrodynamic drag (up to +18% water resistance on neglected unsheathed wood).
                if (HullWear > 0.05 && UnsheathedShare > 0.01 && !Body.IsSleeping)
                {
                    var v = Body.LinearVelocity;
                    double hSpd = Math.Sqrt(v.X * v.X + v.Z * v.Z);
                    if (hSpd > 0.15)
                    {
                        double foul = 0.18 * HullWear * UnsheathedShare;
                        double dragMag = Math.Min(Body.Moves * hSpd * 0.25 / Math.Max(dt, 0.02), foul * 0.5 * Air.Water * Math.Pow(Body.SubmergedBlocks, 2.0 / 3.0) * 0.06 * hSpd * hSpd);
                        if (dragMag > 1.0)
                            Body.AddForce(new Vec3d(-v.X / hSpd * dragMag, 0, -v.Z / hSpd * dragMag));
                    }
                }
            }

            // Axle-powered bilge pumping: automatically drains flooded non-tank compartments whenever a ship has a Ballast/Bilge Pump on a powered shaft.
            double bilge = BilgeWater;
            if (HasPump && !Flying && !Trip.ActiveBerth && bilge > 0.02)
            {
                pumpDemand = Math.Max(Math.Abs(pumpDemand), Math.Clamp(bilge / 2.0, 0.25, 1.0));
                double head = Math.Max(0, Body.WaterSurfaceY - Body.LocalToWorld(Body.LocalCenterOfMass).Y + 1); if (!double.IsFinite(head)) head = 1;          // from the bottom of the bilge over the side
                double rateKgS = PoweredPumpRate(false, head);
                if (rateKgS > 1.0)
                {
                    double pumped = PumpBilge((rateKgS / Air.Water) * dt); PumpsWork(pumped * Air.Water, rateKgS * dt, head);
                    if (pumped > 1e-4)
                    {
                        pumpWheelAngle = (pumpWheelAngle + 4.0 * dt) % (GameMath.TWOPI * 100);
                        Body.SetSignal("pump", pumpWheelAngle);
                    }
                }
            }

            FlushWearTag();
        }

        /// <summary>Advances saltwater woodworm/fouling wear for <paramref name="sailingSeconds"/> of active sailing proportional to <see cref="UnsheathedShare"/>.</summary>
        public void AdvanceMarineWear(double sailingSeconds, bool flush = true)
        {
            if (!double.IsFinite(sailingSeconds) || sailingSeconds <= 0) return;
            RefreshSheathing();
            if (UnsheathedShare <= 0.01) return;
            HullWear = Math.Clamp(HullWear + (sailingSeconds / WearFullSec) * UnsheathedShare, 0.0, 1.0);
            if (HullWear >= 0.98 && TotalLeakArea < 0.004)
            {
                var lowest = FindLowestNonTankCavity();
                if (lowest != null)
                {
                    // Seat extreme-neglect worm seep on the outer bottom hull skin so shallow-draught wooden hulls take on seepage naturally.
                    lowest.AddLeak(new Vec3d(lowest.LocalCentre.X, lowest.Floor - 0.95, lowest.LocalCentre.Z), 0.006);
                    Body.Wake();
                }
            }
            if (flush) FlushWearTag(force: true);
        }

        IHullCavity FindCompartmentForStrike(BlockPos cell)
        {
            var cavs = Body.Cavities;
            IHullCavity best = null;
            double bestD2 = double.MaxValue;
            var hit = new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5);
            // First pass: exact bordering non-tank compartment (honors watertight bulkheads strictly).
            for (int i = 0; i < cavs.Count; i++)
            {
                var c = cavs[i];
                if (c.IsTank || c.Volume < 0.25) continue;
                if (c.Borders(cell.X, cell.Y, cell.Z) || c.Contains(cell.X, cell.Y, cell.Z))
                {
                    double d2 = c.LocalCentre.SquareDistanceTo(hit);
                    if (d2 < bestD2) { bestD2 = d2; best = c; }
                }
            }
            if (best != null) return best;
            // Second pass: double-walled hull strike within 2.5 blocks of an interior compartment wall.
            for (int i = 0; i < cavs.Count; i++)
            {
                var c = cavs[i];
                if (c.IsTank || c.Volume < 0.25) continue;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!c.Borders(cell.X + dx, cell.Y + dy, cell.Z + dz)) continue;
                            double d2 = c.LocalCentre.SquareDistanceTo(hit);
                            if (d2 < bestD2) { bestD2 = d2; best = c; }
                        }
            }
            return best;
        }

        IHullCavity FindLowestNonTankCavity()
        {
            var cavs = Body.Cavities;
            IHullCavity best = null;
            for (int i = 0; i < cavs.Count; i++)
            {
                var c = cavs[i];
                if (c.IsTank || c.Volume < 0.25) continue;
                if (best == null || c.Floor < best.Floor) best = c;
            }
            return best;
        }

        /// <summary>Drains up to <paramref name="cubicMetres"/> of floodwater from non-tank hull compartments (prioritizing the most flooded).</summary>
        public double PumpBilge(double cubicMetres)
        {
            if (!double.IsFinite(cubicMetres) || cubicMetres <= 1e-6) return 0;
            var cavs = Body.Cavities;
            double remaining = cubicMetres;
            double pumped = 0;
            for (int pass = 0; pass < cavs.Count && remaining > 1e-6; pass++)
            {
                IHullCavity worst = null;
                double worstShare = 0;
                for (int i = 0; i < cavs.Count; i++)
                {
                    var c = cavs[i];
                    if (c.IsTank || c.Water <= 1e-5) continue;
                    double s = c.Water / Math.Max(0.25, c.Volume);
                    if (s > worstShare) { worstShare = s; worst = c; }
                }
                if (worst == null) break;
                double take = Math.Min(worst.Water, remaining);
                worst.Water = Math.Max(0, worst.Water - take);
                remaining -= take;
                pumped += take;
            }
            if (pumped > 1e-4) Body.Wake();
            return pumped;
        }

        /// <summary>
        /// Applies a hull pitch patch near <paramref name="localCell"/>: seals the nearest active breach orifice
        /// (or scrapes/re-pitches saltwater hull wear if no leak is open). Returns false if the hull is completely intact and clean.
        /// </summary>
        public bool TryPatchHull(BlockPos localCell, out int leaksRemaining, out bool wearOnly)
        {
            wearOnly = false;
            var cavs = Body.Cavities;
            var target = localCell != null ? new Vec3d(localCell.X + 0.5, localCell.Y + 0.5, localCell.Z + 0.5) : null;

            IHullCavity bestCav = null;
            Vec3d bestLeak = null;
            double bestD2 = double.MaxValue;
            for (int i = 0; i < cavs.Count; i++)
            {
                var c = cavs[i];
                if (c.IsTank) continue;
                var leaks = c.Leaks;
                for (int li = 0; li < leaks.Count; li++)
                {
                    double d2 = target != null ? leaks[li].LocalPos.SquareDistanceTo(target) : -leaks[li].Area;
                    if (d2 < bestD2) { bestD2 = d2; bestCav = c; bestLeak = leaks[li].LocalPos; }
                }
            }

            if (bestCav != null && bestCav.PatchLeak(bestLeak, 0.25))
            {
                HullWear = Math.Max(0.0, HullWear - 0.50);
                FlushWearTag(force: true);
                Body.Wake();
                leaksRemaining = ActiveLeakCount;
                return true;
            }

            if (HullWear >= 0.05)
            {
                HullWear = Math.Max(0.0, HullWear - 0.50);
                FlushWearTag(force: true);
                wearOnly = true;
                leaksRemaining = 0;
                return true;
            }

            leaksRemaining = 0;
            return false;
        }
    }
}
