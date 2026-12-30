using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Overview
{
    /// <summary>Somebody wants to look a ship over, look again, or know where ballast goes.</summary>
    [ProtoContract]
    public sealed class OverviewAsk
    {
        /// <summary>The ship, or for one that is still blocks the place of its cell 0 0 0.</summary>
        [ProtoMember(1)] public string Ship;
        [ProtoMember(2)] public int[] At;
        /// <summary>Kilograms of one piece of ballast. 0: the whole report instead.</summary>
        [ProtoMember(3)] public float Piece;
        [ProtoMember(4)] public bool Air;
        /// <summary>The window was opened just now.</summary>
        [ProtoMember(5)] public bool Open;
        /// <summary>It was closed: nothing has to be remembered any longer.</summary>
        [ProtoMember(6)] public bool Closed;
        /// <summary>The switch that opens her to everybody, or closes her again. Nothing: it was not touched.</summary>
        [ProtoMember(7)] public bool? Everybody;
    }

    [ProtoContract]
    public sealed class Spot
    {
        [ProtoMember(1)] public float X; [ProtoMember(2)] public float Y; [ProtoMember(3)] public float Z;
        public static implicit operator Spot(Vec3d v) => v == null ? null : new() { X = (float)v.X, Y = (float)v.Y, Z = (float)v.Z };
        public static implicit operator Vec3d(Spot s) => s == null ? null : new(s.X, s.Y, s.Z);
    }

    /// <summary>All the window shows besides the picture. Places are in the ship's own space, weights in kilograms. Under a kilobyte.</summary>
    [ProtoContract]
    public sealed class OverviewReport
    {
        [ProtoMember(1)] public bool Open;
        /// <summary>The ship is gone or too far away: close the window.</summary>
        [ProtoMember(2)] public bool Gone;
        [ProtoMember(3)] public string Ship;
        [ProtoMember(4)] public int[] At;
        [ProtoMember(5)] public string Bow;
        /// <summary>Why it cannot be launched as it stands, in the reader's language. Null: it can, or it is.</summary>
        [ProtoMember(6)] public string Refused;
        [ProtoMember(7)] public string[] Balloons;

        [ProtoMember(10)] public int Blocks;
        [ProtoMember(11)] public float Empty;
        [ProtoMember(8)] public float Cargo;
        [ProtoMember(12)] public float Load;
        [ProtoMember(13)] public float LiftNow;
        [ProtoMember(14)] public float MostLift;
        [ProtoMember(9)] public float MostRotors;
        [ProtoMember(15)] public float Outside;
        /// <summary>Of its keel, above the sea.</summary>
        [ProtoMember(16)] public float Height;
        [ProtoMember(17)] public bool CanFly;
        [ProtoMember(18)] public bool Flying;
        [ProtoMember(19)] public bool Afloat;
        [ProtoMember(20)] public bool Moored;
        [ProtoMember(21)] public Spot Weight;

        [ProtoMember(25)] public Spot Lift;
        /// <summary>What she hangs from: see Balance.Held.</summary>
        [ProtoMember(32)] public Spot Held;
        [ProtoMember(33)] public float HeldZ;
        [ProtoMember(26)] public Spot Aloft;
        [ProtoMember(27)] public bool Hangs;
        [ProtoMember(28)] public int[] Hook;
        [ProtoMember(29)] public Spot HookAt;
        [ProtoMember(30)] public float HookOff;
        /// <summary>Four cells, one after the other.</summary>
        [ProtoMember(31)] public int[] Hooks;

        [ProtoMember(35)] public bool Floats;
        [ProtoMember(36)] public bool Stands;
        [ProtoMember(37)] public bool Fills;
        [ProtoMember(38)] public Spot Up;
        [ProtoMember(39)] public float Line;
        [ProtoMember(40)] public Spot Buoyancy;
        [ProtoMember(41)] public Spot Flotation;
        [ProtoMember(42)] public float Draught;
        [ProtoMember(43)] public float Freeboard;
        [ProtoMember(44)] public float Room;
        [ProtoMember(45)] public float[] Gives;

        /// <summary>The box around the hull, and around everything: near corner, far corner.</summary>
        [ProtoMember(50)] public float[] Hull;
        [ProtoMember(51)] public float[] All;
        [ProtoMember(52)] public string[] KindCodes;
        [ProtoMember(53)] public int[] KindCounts;
        [ProtoMember(54)] public float[] KindKg;
        /// <summary>Hull-local coordinates [x,y,z,...] and cargo weights for up to 16 heaviest loaded containers (null when empty).</summary>
        [ProtoMember(55)] public int[] CargoAt;
        [ProtoMember(56)] public float[] CargoKg;
        /// <summary>Detected helicopter archetype (0 = None, 1 = SingleRotor, 2 = TandemChinook, 3 = Coaxial, 4 = MultiRotor) and net yaw torque imbalance [0..1].</summary>
        [ProtoMember(57)] public int HeliLayout;
        [ProtoMember(58)] public float HeliTorqueImbalance;
        /// <summary>Whose ship she is. Null: nobody's, or still blocks. Then whether she is open to everybody, and whether the reader may change that.</summary>
        [ProtoMember(59)] public string Owner;
        [ProtoMember(60)] public bool Everybody;
        [ProtoMember(61)] public bool Switches;

        public float Weighs => Empty + Cargo + Load;
        public double CargoAtCell(int x, int y, int z)
        {
            if (CargoAt == null || CargoKg == null) return 0;
            int n = Math.Min(CargoAt.Length / 3, CargoKg.Length);
            for (int i = 0; i < n; i++)
                if (CargoAt[i * 3] == x && CargoAt[i * 3 + 1] == y && CargoAt[i * 3 + 2] == z) return CargoKg[i];
            return 0;
        }
        public float MostTakeoff => (float)(MostLift / Balance.Margin);
        /// <summary>What she may weigh at most, and what is left of it, in the air or on the water.</summary>
        public float Most(bool air) => air ? MostTakeoff : Weighs + Room;
        public float Left(bool air) => air ? MostTakeoff - Weighs : Room;
        public Vec3d Leans(bool air) => air ? Aloft : Up;

        /// <summary>How she would lie with one more weight there. The player's game works this out by itself while the mouse moves.</summary>
        public Vec3d With(bool air, double kg, Vec3d at) => air ? Balance.Hanging(Weighs, Weight, Held, HeldZ, kg, at).Up : Balance.Afloat(Up, Flotation, Gives is { Length: 3 } g ? new double[] { g[0], g[1], g[2] } : new double[3], kg, at);

        public static OverviewReport Of(Balance b, IEnumerable<(Frame Frame, Vec3d[] Corners)> balloons = null)
        {
            var f = b.Frame; var w = b.Water; float[] Box(Vec3d lo, Vec3d hi) => new[] { lo.X, lo.Y, lo.Z, hi.X, hi.Y, hi.Z }.Select(v => (float)v).ToArray(); static Vec3d V(Vec3i v) => new(v.X, v.Y, v.Z);
            var all = f.Kinds.ToList(); int blocks = f.Blocks; Vec3d low = V(f.Low), high = V(f.High);
            if (balloons != null) foreach (var (frame, corners) in balloons) { all.AddRange(frame.Kinds); blocks += frame.Blocks; foreach (var c in corners) { low = new(Math.Min(low.X, c.X), Math.Min(low.Y, c.Y), Math.Min(low.Z, c.Z)); high = new(Math.Max(high.X, c.X), Math.Max(high.Y, c.Y), Math.Max(high.Z, c.Z)); } }
            var kinds = all.GroupBy(k => k.Code).Select(g => (Code: g.Key, Count: g.Sum(k => k.Count), Kg: g.Sum(k => k.Kg))).OrderByDescending(k => k.Kg).Take(6).ToList(); var hook = b.CanFly ? b.Hook() : null; var four = b.CanFly ? b.Hooks() : null;
            var loaded = AtlasCore.Physics.Paper.Containers(b.Hull).OrderByDescending(c => c.CargoKg).Take(16).ToList();
            int[] cargoAt = loaded.Count > 0 ? loaded.SelectMany(c => new[] { c.X, c.Y, c.Z }).ToArray() : null;
            float[] cargoKg = loaded.Count > 0 ? loaded.Select(c => (float)c.CargoKg).ToArray() : null;
            return new OverviewReport
            {
                Bow = b.Bow.Code, Blocks = blocks, Empty = (float)b.Empty, Cargo = (float)b.Cargo, Load = (float)b.Load, LiftNow = (float)b.LiftNow, MostLift = (float)b.MostLift, MostRotors = (float)b.MostRotors, CanFly = b.CanFly, Moored = b.Moored, Weight = b.Weight,
                Lift = b.Lift, Held = b.Held, HeldZ = (float)b.HeldZ, Aloft = b.Aloft, Hangs = b.Hangs, Hook = hook is { } h ? new[] { h.Cell.X, h.Cell.Y, h.Cell.Z } : null, HookAt = hook?.Knot, HookOff = (float)(hook?.Beside ?? 0), Hooks = four?.SelectMany(q => new[] { q.Cell.X, q.Cell.Y, q.Cell.Z }).ToArray(),
                Floats = w.Floats, Stands = w.Stands, Fills = w.Fills, Up = w.Up, Line = (float)w.Line, Buoyancy = w.Buoyancy, Flotation = w.Flotation, Draught = (float)w.Draught, Freeboard = (float)w.Freeboard, Room = (float)b.WaterRoom, Gives = w.Gives.Select(g => (float)g).ToArray(),
                Hull = Box(V(f.HullLow), V(f.HullHigh)), All = Box(low, high), KindCodes = kinds.Select(k => k.Code).ToArray(), KindCounts = kinds.Select(k => k.Count).ToArray(), KindKg = kinds.Select(k => (float)k.Kg).ToArray(),
                CargoAt = cargoAt, CargoKg = cargoKg
            };
        }
    }

    /// <summary>Where ballast goes.</summary>
    [ProtoContract]
    public sealed class OverviewPlaces
    {
        [ProtoMember(1)] public Balance.Outcome Outcome;
        [ProtoMember(2)] public float Piece;
        [ProtoMember(3)] public bool Air;
        /// <summary>Cells, three numbers each.</summary>
        [ProtoMember(4)] public int[] Cells;
        [ProtoMember(5)] public Spot Up;
        /// <summary>Optional single loaded container move that trims the ship without adding weight.</summary>
        [ProtoMember(6)] public int[] MoveFrom;
        [ProtoMember(7)] public int[] MoveTo;
        [ProtoMember(8)] public string MoveCode;
        [ProtoMember(9)] public float MoveKg;
        [ProtoMember(10)] public Spot MoveUp;
    }
}
