using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// Live dedicated-server verification for Bridge Span Realism Fixes (Atlas Core Project #70):
        /// 1. Suspension overhead main-cable &amp; hanger tension snaps reed realistically (~500 kg/cable) while steel holds.
        /// 2. SetSpanSlatMass dynamically updates deck weight (stone vs oak planks) and rejects invalid values.
        /// 3. SpanYard wakes sleeping bridges automatically on gale wind (&gt;= 1.5 b/s) and lets them re-sleep in calm air.
        /// </summary>
        IEnumerable<double> SpanRealism()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            int GraniteId = h.Id("game:rock-granite");

            BlockPos[] MakePosts(int x0, int spanLen, int yOff, int width)
            {
                var pts = new[]
                {
                    new BlockPos(h.O.X + x0, h.Surface + yOff, h.O.Z, 0),
                    new BlockPos(h.O.X + x0, h.Surface + yOff, h.O.Z + width, 0),
                    new BlockPos(h.O.X + x0 + spanLen, h.Surface + yOff, h.O.Z, 0),
                    new BlockPos(h.O.X + x0 + spanLen, h.Surface + yOff, h.O.Z + width, 0),
                };
                foreach (var p in pts) ba.SetBlock(GraniteId, p);
                return pts;
            }
            void ClearPosts(BlockPos[] pts) { foreach (var p in pts) ba.SetBlock(0, p); }
            static Vec3d TopOf(BlockPos p) => new(p.X + 0.5, p.Y + 0.85, p.Z + 0.5);

            // Access Span.Sim.Asleep & Span.Sim.AddRiderLoad directly to verify real SpanYard sleeping & rider load behavior.
            static object GetSim(ISpan sp) => sp.GetType().GetProperty("Sim", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(sp);
            static bool IsAsleep(ISpan sp) => (bool)GetSim(sp).GetType().GetField("Asleep", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(GetSim(sp));
            static void AddRider(ISpan sp, double u, double v, double kg)
            {
                var sim = GetSim(sp);
                var m = sim.GetType().GetMethod("AddRiderLoad", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var v3Type = m.GetParameters()[3].ParameterType;
                m.Invoke(sim, new object[] { u, v, kg, Activator.CreateInstance(v3Type) });
            }

            // ------------------------------------------------------------ 1. Suspension reed overload snap vs steel stone hold
            {
                var posts = MakePosts(30, 16, 14, 2);
                var aL = TopOf(posts[0]); var aR = TopOf(posts[1]); var bL = TopOf(posts[2]); var bR = TopOf(posts[3]);
                // Tower tops 2.9 over the posts leave the main cable 1.6 blocks to hang, a tenth of the span. Tops of 5 leave it 3.7, and then the same rope bears the same load (vs-atlas-core#155).
                Vec3d[] Tops(double tall) => new[] { aL.AddCopy(0, tall, 0), aR.AddCopy(0, tall, 0), bL.AddCopy(0, tall, 0), bR.AddCopy(0, tall, 0) };
                var towers = Tops(2.9);
                var reedSpec = new SpanSpec
                {
                    Kind = "bridgewerks:suspension",
                    Style = SpanStyle.Suspension,
                    Width = 2.0,
                    SlatKgPerBlock = 18.0 * (2.0 / 1.4),
                    Cable = Coil("reed")
                };
                bool brokeFired = false;
                void OnBroke(ISpan s) { if (s != null) brokeFired = true; }
                atlas.SpanBroke += OnBroke;
                try
                {
                    var sp = atlas.AddSpan(reedSpec,
                        RopeEnd.ToWorld(aL, posts[0]), RopeEnd.ToWorld(aR, posts[1]),
                        RopeEnd.ToWorld(bL, posts[2]), RopeEnd.ToWorld(bR, posts[3]),
                        16.3, null, towers);
                    Run(3.0);
                    double emptyStrain = sp.Strain;
                    bool emptyOk = sp.State == SpanState.Intact && emptyStrain > 0.25 && emptyStrain < 0.80;

                    for (int i = 0; i < 80 && sp.State == SpanState.Intact; i++)
                    {
                        AddRider(sp, 0.5, 0.0, 420.0);
                        Run(0.05);
                    }
                    bool reedSnapped = brokeFired && sp.State != SpanState.Intact;
                    double peakT = sp.Tension / G;
                    atlas.RemoveSpan(sp.Id);

                    var tallOne = atlas.AddSpan(reedSpec, RopeEnd.ToWorld(aL, posts[0]), RopeEnd.ToWorld(aR, posts[1]), RopeEnd.ToWorld(bL, posts[2]), RopeEnd.ToWorld(bR, posts[3]), 16.3, null, Tops(5));
                    Run(3.0); double tallEmpty = tallOne.Strain; for (int i = 0; i < 80; i++) { AddRider(tallOne, 0.5, 0.0, 420.0); Run(0.05); }
                    Check("between taller towers the same reed rope bears the load that broke it", tallOne.State == SpanState.Intact && tallEmpty < emptyStrain * .7, $"empty {tallEmpty * 100:0}% between towers of 5, {emptyStrain * 100:0}% between towers of 2.9; under the load {tallOne.Strain * 100:0}% ({tallOne.State})");
                    atlas.RemoveSpan(tallOne.Id);

                    // Steel suspension with heavy stone roadway (40 kg/block scaled to 2 m width) holds cleanly under the same load!
                    var steelSpec = new SpanSpec
                    {
                        Kind = "bridgewerks:suspension",
                        Style = SpanStyle.Suspension,
                        Width = 2.0,
                        SlatKgPerBlock = 40.0 * (2.0 / 1.4),
                        Cable = Coil("steel")
                    };
                    var sp2 = atlas.AddSpan(steelSpec,
                        RopeEnd.ToWorld(aL, posts[0]), RopeEnd.ToWorld(aR, posts[1]),
                        RopeEnd.ToWorld(bL, posts[2]), RopeEnd.ToWorld(bR, posts[3]),
                        16.3, null, towers);
                    for (int i = 0; i < 80; i++)
                    {
                        AddRider(sp2, 0.5, 0.0, 420.0);
                        Run(0.05);
                    }
                    bool steelHeld = sp2.State == SpanState.Intact && sp2.Strain > 0.02 && sp2.Strain < 0.20;
                    Check("suspension reed rope holds empty then snaps under 420 kg overload while steel stone roadway holds",
                        emptyOk && reedSnapped && steelHeld,
                        $"reed empty={emptyStrain * 100:0}% snapped={reedSnapped}(state={sp.State}, T={peakT:0}kg), steelStone={sp2.Strain * 100:0}%(state={sp2.State})");
                    atlas.RemoveSpan(sp2.Id);
                }
                finally { atlas.SpanBroke -= OnBroke; ClearPosts(posts); }
                yield return .05;
            }

            // ------------------------------------------------------------ 2. SetSpanSlatMass: stone weighs >1.8x oak planks & rejects invalid values
            {
                var posts = MakePosts(30, 14, 14, 2);
                var aL = TopOf(posts[0]); var aR = TopOf(posts[1]); var bL = TopOf(posts[2]); var bR = TopOf(posts[3]);
                var flaxSpec = new SpanSpec
                {
                    Kind = "bridgewerks:catenary",
                    Style = SpanStyle.Deck,
                    Width = 2.0,
                    SlatKgPerBlock = 18.0,
                    Cable = Coil("flax")
                };
                var sp = atlas.AddSpan(flaxSpec,
                    RopeEnd.ToWorld(aL, posts[0]), RopeEnd.ToWorld(aR, posts[1]),
                    RopeEnd.ToWorld(bL, posts[2]), RopeEnd.ToWorld(bR, posts[3]), 14.9);
                Run(12.0);
                double oakT = sp.Tension;
                double oakMidY = 0.5 * (sp.LeftPoints[sp.Stations / 2].Y + sp.RightPoints[sp.Stations / 2].Y);

                // Invalid inputs must be cleanly rejected.
                atlas.SetSpanSlatMass(sp.Id, -25.0);
                atlas.SetSpanSlatMass(sp.Id, double.NaN);
                atlas.SetSpanSlatMass(sp.Id, double.PositiveInfinity);
                bool invalidRejected = Math.Abs(sp.Spec.SlatKgPerBlock - 18.0) < 1e-6;

                // Paving with granite stone bricks (40 kg/block) increases tension > 1.9x and deepens sag.
                atlas.SetSpanSlatMass(sp.Id, 40.0);
                Run(12.0);
                double stoneT = sp.Tension;
                double stoneMidY = 0.5 * (sp.LeftPoints[sp.Stations / 2].Y + sp.RightPoints[sp.Stations / 2].Y);

                Check("SetSpanSlatMass updates stone roadway mass (>1.9x oak tension, deeper sag) and rejects negative/NaN mass",
                    invalidRejected && Math.Abs(sp.Spec.SlatKgPerBlock - 40.0) < 1e-6 && stoneT > oakT * 1.9 && stoneMidY < oakMidY - 0.008,
                    $"oak={oakT / G:0}kg(midY={oakMidY:0.000}) -> stone={stoneT / G:0}kg(midY={stoneMidY:0.000}), invalidRejected={invalidRejected}");
                atlas.RemoveSpan(sp.Id);
                ClearPosts(posts);
                yield return .05;
            }

            // ------------------------------------------------------------ 3. Sleeping bridge wakes automatically on gale wind via SpanYard.Step
            {
                var posts = MakePosts(30, 16, 14, 2);
                var aL = TopOf(posts[0]); var aR = TopOf(posts[1]); var bL = TopOf(posts[2]); var bR = TopOf(posts[3]);
                var flaxSpec = new SpanSpec
                {
                    Kind = "bridgewerks:catenary",
                    Style = SpanStyle.Deck,
                    Width = 2.0,
                    SlatKgPerBlock = 18.0,
                    Cable = Coil("flax")
                };
                Blow(_ => new Vec3d());
                var sp = atlas.AddSpan(flaxSpec,
                    RopeEnd.ToWorld(aL, posts[0]), RopeEnd.ToWorld(aR, posts[1]),
                    RopeEnd.ToWorld(bL, posts[2]), RopeEnd.ToWorld(bR, posts[3]), 16.9);
                Run(18.0);
                bool sleptCalm = IsAsleep(sp);
                double restZ = 0.5 * (sp.LeftPoints[sp.Stations / 2].Z + sp.RightPoints[sp.Stations / 2].Z);

                // Ramp up storm crosswind WITHOUT stepping on the bridge or moving anchors -> SpanYard must wake it automatically!
                Blow(_ => new Vec3d(0, 0, 18.0));
                bool wokeInGale = false;
                double maxSway = 0;
                for (int i = 0; i < 160; i++)
                {
                    Run(0.05);
                    if (!IsAsleep(sp)) wokeInGale = true;
                    double curZ = 0.5 * (sp.LeftPoints[sp.Stations / 2].Z + sp.RightPoints[sp.Stations / 2].Z);
                    maxSway = Math.Max(maxSway, Math.Abs(curZ - restZ));
                }

                // Calm wind again -> bridge settles back to sleep at 0.00 ms/tick.
                Blow(_ => new Vec3d());
                Run(12.0);
                bool reSleptCalm = IsAsleep(sp);

                Check("sleeping bridge wakes automatically under gale wind (SpanYard) with visible sway and re-sleeps in calm air",
                    sleptCalm && wokeInGale && maxSway > 0.10 && reSleptCalm,
                    $"sleptCalm={sleptCalm}, wokeInGale={wokeInGale}, maxSway={maxSway:0.00}m, reSleptCalm={reSleptCalm}");
                atlas.RemoveSpan(sp.Id);
                ClearPosts(posts);
                yield return .05;
            }
        }

        // ------------------------------------------------------------ Save/Reload restart persistence for SetSpanSlatMass + Suspension towers (spnr / spnrb)
        IEnumerable<double> BeforeSpanRestart()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            int GraniteId = h.Id("game:rock-granite");
            var posts = new[]
            {
                new BlockPos(h.O.X + 30, h.Surface + 14, h.O.Z, 0),
                new BlockPos(h.O.X + 30, h.Surface + 14, h.O.Z + 2, 0),
                new BlockPos(h.O.X + 46, h.Surface + 14, h.O.Z, 0),
                new BlockPos(h.O.X + 46, h.Surface + 14, h.O.Z + 2, 0),
            };
            foreach (var p in posts) ba.SetBlock(GraniteId, p);
            static Vec3d TopOf(BlockPos p) => new(p.X + 0.5, p.Y + 0.85, p.Z + 0.5);
            var aL = TopOf(posts[0]); var aR = TopOf(posts[1]); var bL = TopOf(posts[2]); var bR = TopOf(posts[3]);
            var towers = new[] { aL.AddCopy(0, 5, 0), aR.AddCopy(0, 5, 0), bL.AddCopy(0, 5, 0), bR.AddCopy(0, 5, 0) };
            var spec = new SpanSpec
            {
                Kind = "bridgewerks:suspension",
                Style = SpanStyle.Suspension,
                Width = 2.0,
                SlatKgPerBlock = 18.0,
                Cable = Coil("iron")
            };
            var sp = atlas.AddSpan(spec,
                RopeEnd.ToWorld(aL, posts[0]), RopeEnd.ToWorld(aR, posts[1]),
                RopeEnd.ToWorld(bL, posts[2]), RopeEnd.ToWorld(bR, posts[3]), 16.3, null, towers);
            atlas.SetSpanSlatMass(sp.Id, 57.14); // 40 * (2.0 / 1.4) stone masonry
            Run(3.0);
            sapi.WorldManager.SaveGame.StoreData("spn.restart.t", BitConverter.GetBytes(sp.Tension));
            Check("before restart: stone-paved suspension span persists updated SlatKgPerBlock and overhead tension",
                atlas.Spans.Count == 1 && Math.Abs(sp.Spec.SlatKgPerBlock - 57.14) < 0.01 && sp.Tension > 3500,
                $"spans={atlas.Spans.Count}, slatKg={sp.Spec.SlatKgPerBlock:0.00}, T={sp.Tension / G:0}kg");
            yield return .2;

            // vs-atlas-core#121: a bridge that was cut at the far end hangs down on this side, and does so after a restart too
            var far = CutPosts(); foreach (var p in far) ba.SetBlock(GraniteId, p);
            var cut = atlas.AddSpan(new SpanSpec { Kind = "bridgewerks:cut", Width = 2.0, SlatKgPerBlock = 18.0, Cable = Coil("iron") }, RopeEnd.ToWorld(TopOf(far[0]), far[0]), RopeEnd.ToWorld(TopOf(far[1]), far[1]), RopeEnd.ToWorld(TopOf(far[2]), far[2]), RopeEnd.ToWorld(TopOf(far[3]), far[3]), 16.3);
            Run(2.0); atlas.CutSpanCable(cut.Id, false, 16.2); atlas.CutSpanCable(cut.Id, true, 16.2); for (int i = 0; i < 6; i++) { Run(5); yield return .02; }
            double fell = TopOf(far[2]).Y - cut.LeftPoints[^1].Y; Check("before restart: a bridge cut at the far end hangs down", cut.State != SpanState.Intact && fell > 5, $"{cut.State}, its end is {fell:0.0} below the far post");
            sapi.WorldManager.SaveGame.StoreData("spn.cut.id", cut.Id.ToByteArray()); yield return .2;
        }

        BlockPos[] CutPosts() => new[] { new BlockPos(h.O.X + 30, h.Surface + 24, h.O.Z + 10, 0), new BlockPos(h.O.X + 30, h.Surface + 24, h.O.Z + 12, 0), new BlockPos(h.O.X + 46, h.Surface + 24, h.O.Z + 10, 0), new BlockPos(h.O.X + 46, h.Surface + 24, h.O.Z + 12, 0) };

        IEnumerable<double> AfterSpanRestart()
        {
            Blow(_ => new Vec3d()); yield return 3.0;
            double wasT = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("spn.restart.t"), 0);
            var hung = atlas.GetSpan(new Guid(sapi.WorldManager.SaveGame.GetData("spn.cut.id")));
            double Below() => hung == null ? double.NaN : CutPosts()[2].Y + .85 - hung.LeftPoints[^1].Y;
            double first = Below(); if (hung != null) { var s = hung.GetType().GetProperty("Sim", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(hung); s.GetType().GetMethod("Wake").Invoke(s, null); for (int i = 0; i < 4; i++) { Run(5); yield return .02; } }
            Check("after restart: a bridge that was cut at the far end still hangs down", hung != null && hung.State != SpanState.Intact && first > 5 && Below() > 5, $"{hung?.State}, its end is {first:0.0} below the far post, and {Below():0.0} after twenty seconds");
            if (hung != null) atlas.RemoveSpan(hung.Id); foreach (var p in CutPosts()) sapi.World.BlockAccessor.SetBlock(0, p);
            var sp = atlas.Spans.FirstOrDefault();
            if (sp != null)
            {
                var sim = sp.GetType().GetProperty("Sim", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(sp);
                sim.GetType().GetMethod("Wake").Invoke(sim, null);
                Run(3.0);
            }
            Check("after restart: stone-paved suspension span restores SlatKgPerBlock and realistic overhead cable tension",
                sp != null && sp.State == SpanState.Intact && Math.Abs(sp.Spec.SlatKgPerBlock - 57.14) < 0.01 && Math.Abs(sp.Tension - wasT) < wasT * 0.20,
                $"found={sp != null}, slatKg={sp?.Spec.SlatKgPerBlock:0.00}, T={sp?.Tension / G:0}kg (was {wasT / G:0}kg)");
            if (sp != null) atlas.RemoveSpan(sp.Id);
            var ba = sapi.World.BlockAccessor;
            foreach (var p in new[] { new BlockPos(h.O.X + 30, h.Surface + 14, h.O.Z, 0), new BlockPos(h.O.X + 30, h.Surface + 14, h.O.Z + 2, 0), new BlockPos(h.O.X + 46, h.Surface + 14, h.O.Z, 0), new BlockPos(h.O.X + 46, h.Surface + 14, h.O.Z + 2, 0) })
                ba.SetBlock(0, p);
            Clear(); yield return .1;
        }
    }
}
