using System.Collections.Generic;
using AtlasCore.Api;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>Helm, sail and capstan. In the world and on a moving ship they all answer to a plain right-click.</summary>
    public class BlockShipPart : Block, IGridParts
    {
        public string Part => FirstCodePart();

        // The wheel of the helm and the drum of the capstan turn.
        public virtual bool ReplacesBlock => Part is "helm" or "capstan" or "steersman";
        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            if (!ReplacesBlock) yield break;
            float ry = Part == "capstan" ? 0 : Moving.Facing(this); var side = Moving.Side(this);
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own(Part), ry, "base")?.Translate(x, y, z) };
            if (Part == "steersman")
            {
                // Its wheels go round as long as it holds something.
                foreach (var (cog, sx, sy, ratio) in new[] { ("turn", 7f, 11.4f, 1.0), ("small", 10.1f, 13.4f, -2.0) })
                {
                    float dx = (sx - 8) / 16, a = ry * GameMath.DEG2RAD;
                    yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own(Part), ry, cog), x, y, z, new Vec3f(.5f + dx * (float)System.Math.Cos(a), sy / 16, .5f - dx * (float)System.Math.Sin(a)), Moving.Dir(side.Opposite), b => ratio * b.GetSignal("clock"));
                }
                yield break;
            }
            var turn = Moving.Shape(capi, this, Moving.Own(Part), ry, "turn");
            // Seen by whoever stands behind it, the wheel turns left for port: two turns from amidships to hard over.
            yield return Part == "helm"
                ? Moving.Turning(turn, x, y, z, new Vec3f(.5f, 13 / 16f, .5f), Moving.Dir(side.Opposite), b => b.GetSignal("rudder") / Ship.RudderMost * GameMath.TWOPI * 1.25)
                : Moving.Turning(turn, x, y, z, Moving.Centre, Moving.Up, b => b.GetSignal("capstan"));
            if (Part == "capstan") foreach (var p in Look.Anchor.Parts(capi, this, x, y, z)) yield return p;
        }

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (ShipYard.Rests(world.Api)) return false;
            if (byPlayer is IServerPlayer sp) world.Api.ModLoader.GetModSystem<ShipYard>().Use(sp, blockSel.Position, this);
            else world.Api.ModLoader.GetModSystem<HelmClient>()?.UseAshore(blockSel.Position);
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
        {
            if (ShipYard.Rests(world.Api)) return System.Array.Empty<WorldInteraction>();
            var use = new WorldInteraction { ActionLangCode = "horizonshulls:use-" + Part, MouseButton = EnumMouseButton.Right };
            return Part == "capstan" ? new[] { use, new WorldInteraction { ActionLangCode = "horizonshulls:use-look", MouseButton = EnumMouseButton.Right, HotKeyCode = "shift", RequireFreeHand = true } } : new[] { use };
        }
    }

    [ProtoContract] public sealed class UsePart { [ProtoMember(1)] public string Ship; [ProtoMember(2)] public int X; [ProtoMember(3)] public int Y; [ProtoMember(4)] public int Z; [ProtoMember(5)] public bool Sneak; }
    [ProtoContract]
    public sealed class HelmInput
    {
        /// <summary>Where the wheel should stand, 1 hard to port. Only when the helmsman moved it.</summary>
        [ProtoMember(1)] public bool SetRudder;
        [ProtoMember(2)] public float Rudder;
        [ProtoMember(3)] public bool SetSteam;
        [ProtoMember(4)] public float Steam;
        /// <summary>One step more or less sail, on a ship without an engine.</summary>
        [ProtoMember(5)] public int Sail;
        /// <summary>Keys that work as long as they are held: 1 up or port, -1 down or starboard.</summary>
        [ProtoMember(6)] public int Climb;
        [ProtoMember(7)] public int Row;
        [ProtoMember(8)] public bool Back;
        [ProtoMember(9)] public bool LetGo;
        /// <summary>Switches one of the holds on or off.</summary>
        [ProtoMember(10)] public Holds Toggle;
        /// <summary>Climb or sink steadily, this much faster or slower, in quarter blocks a second. 100 stops it.</summary>
        [ProtoMember(11)] public int Trim;
        /// <summary>Somebody who only read the instrument board looks away.</summary>
        [ProtoMember(12)] public bool LookAway;
        /// <summary>Step trailing-edge flaps up/down (+1 cycles 0 -> 50% -> 100% -> 0).</summary>
        [ProtoMember(13)] public int FlapsStep;
        /// <summary>Helicopter pitch cyclic in [-1, 1] (+1 forward / W, -1 aft / S).</summary>
        [ProtoMember(14)] public float CyclicPitch;
        /// <summary>Helicopter roll cyclic in [-1, 1] (+1 starboard / E, -1 port / Q).</summary>
        [ProtoMember(15)] public float CyclicRoll;
        /// <summary>Helicopter anti-torque yaw pedal in [-1, 1] (+1 port / A, -1 starboard / D).</summary>
        [ProtoMember(16)] public float Pedal;
        /// <summary>Toggle Stabilized Assist vs Full Manual helicopter flight mode.</summary>
        [ProtoMember(17)] public bool ToggleHeliManual;
        /// <summary>Toggle belly cargo sling hook attach/release.</summary>
        [ProtoMember(18)] public bool ToggleSling;
        /// <summary>Capture current cyclic position as hands-off cruise trim in Full Manual mode.</summary>
        [ProtoMember(19)] public bool CaptureTrim;
    }

    /// <summary>What the dials at the helm show.</summary>
    [ProtoContract]
    public sealed class HelmStatus
    {
        [ProtoMember(1)] public bool Steering;
        [ProtoMember(2)] public string Ship;
        [ProtoMember(3)] public float Speed;
        [ProtoMember(4)] public float Throttle;
        [ProtoMember(5)] public float Sails;
        [ProtoMember(6)] public bool HasEngine;
        [ProtoMember(7)] public bool HasSails;
        [ProtoMember(8)] public bool HasRudder;
        [ProtoMember(9)] public bool CanFly;
        [ProtoMember(10)] public bool Flying;
        [ProtoMember(11)] public bool Anchored;
        [ProtoMember(12)] public float Height;
        [ProtoMember(13)] public float Weight;
        [ProtoMember(14)] public float Lift;
        [ProtoMember(15)] public float MostLift;
        [ProtoMember(16)] public float Celsius;
        [ProtoMember(17)] public float Thrust;
        [ProtoMember(18)] public float Drag;
        [ProtoMember(19)] public float Wind;
        [ProtoMember(20)] public float WindAlong;
        [ProtoMember(21)] public float Turns;
        [ProtoMember(22)] public float Climb;
        [ProtoMember(23)] public float Flame;
        /// <summary>Where the wheel stands, 1 hard to port. The rudder itself follows, and is a signal of the ship.</summary>
        [ProtoMember(24)] public float Rudder;
        [ProtoMember(25)] public Holds On;
        [ProtoMember(26)] public Holds Failing;
        /// <summary>Held height above the bottom of the world, heading in degrees from north towards east, and speed.</summary>
        [ProtoMember(27)] public float HeldHeight;
        [ProtoMember(28)] public float HeldHeading;
        [ProtoMember(29)] public float HeldSpeed;
        [ProtoMember(30)] public float Trim;
        [ProtoMember(31)] public bool HasSteersman;
        [ProtoMember(32)] public bool HasBoard;
        /// <summary>Reads the instrument board without holding the helm.</summary>
        [ProtoMember(33)] public bool Watching;
        [ProtoMember(34)] public float NeedsCelsius;
        [ProtoMember(35)] public float WindX;
        [ProtoMember(36)] public float WindZ;
        /// <summary>The bow in the ship's own directions.</summary>
        [ProtoMember(37)] public string Bow;
        /// <summary>Where its keel is, in the ship's own blocks. The middle of the ship would not do: the server counts the air in the balloon in, and the player's game does not.</summary>
        [ProtoMember(38)] public float Keel;
        /// <summary>How high the keel is in the world, as this player's game sees the ship.</summary>
        public double KeelAt(AtlasCore.Api.ISubGridBody b) { var c = b.LocalCenterOfMass; return b.LocalToWorld(new Vintagestory.API.MathTools.Vec3d(c.X, Keel, c.Z)).Y; }
        [ProtoMember(39)] public float Outside;
        /// <summary>How much warmer than the air around the burners can keep the balloon.</summary>
        [ProtoMember(40)] public float Warmer;
        /// <summary>What the lifting rotors carry, and could carry at most, in tonnes. Lift and MostLift count them in.</summary>
        [ProtoMember(41)] public float Rotors;
        [ProtoMember(42)] public float MostRotors;
        /// <summary>How hard the worst hub shakes, against what its bolts hold.</summary>
        [ProtoMember(43)] public float Shakes;
        [ProtoMember(44)] public bool HasBalloon;
        [ProtoMember(45)] public bool Berthed;
        [ProtoMember(46)] public int AlarmLevel;
        [ProtoMember(47)] public string AlarmText;
        [ProtoMember(48)] public bool AlarmSilenced;
        [ProtoMember(49)] public bool HasReceiver;
        [ProtoMember(50)] public int NavState;
        [ProtoMember(51)] public string NavName;
        [ProtoMember(52)] public float NavBearing;
        [ProtoMember(53)] public float NavDistance;
        [ProtoMember(54)] public bool NavVorMode;
        [ProtoMember(55)] public float NavCourse;
        [ProtoMember(56)] public float NavCdi;
        [ProtoMember(57)] public int NavToFrom;
        [ProtoMember(58)] public bool HasWings;
        [ProtoMember(59)] public bool HasFlaps;
        [ProtoMember(60)] public float Flaps;
        [ProtoMember(61)] public bool CanDive;
        [ProtoMember(62)] public bool Submerged;
        [ProtoMember(63)] public float Depth;
        [ProtoMember(64)] public float BallastShare;
        [ProtoMember(65)] public float CabinAir;
        [ProtoMember(66)] public float HullStrain;
        [ProtoMember(67)] public float CrushDepth;
        [ProtoMember(68)] public bool IsHelicopter;
        [ProtoMember(69)] public int HeliLayout;
        [ProtoMember(70)] public float RotorRpmPct;
        [ProtoMember(71)] public float TorquePct;
        [ProtoMember(72)] public bool HeliManual;
        [ProtoMember(73)] public bool HasSling;
        [ProtoMember(74)] public bool SlingAttached;
        [ProtoMember(75)] public bool VrsWarning;
        /// <summary>She is on her way by herself, where to, and how far it still is.</summary>
        [ProtoMember(76)] public bool Voyaging;
        [ProtoMember(77)] public string VoyageTo;
        [ProtoMember(78)] public float VoyageLeft;
        /// <summary>Kilograms in a cubic metre of the air around her. Only the server knows pressure and damp.</summary>
        [ProtoMember(85)] public float AirDensity;
        /// <summary>What the engines get of the steam. Less than the lever says while they would push her above her altitude.</summary>
        [ProtoMember(86)] public float Steam;
    }
}
