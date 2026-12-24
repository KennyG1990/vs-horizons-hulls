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
        public virtual bool ReplacesBlock => Part is "helm" or "capstan";
        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            if (!ReplacesBlock) yield break;
            float ry = Part == "helm" ? Moving.Facing(this) : 0; var side = Moving.Side(this);
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own(Part), ry, "base")?.Translate(x, y, z) };
            var turn = Moving.Shape(capi, this, Moving.Own(Part), ry, "turn");
            // Seen by whoever stands behind it, the wheel turns left for port: two turns from amidships to hard over.
            yield return Part == "helm"
                ? Moving.Turning(turn, x, y, z, new Vec3f(.5f, 13 / 16f, .5f), Moving.Dir(side.Opposite), b => b.GetSignal("rudder") / .6 * GameMath.TWOPI * 1.25)
                : Moving.Turning(turn, x, y, z, Moving.Centre, Moving.Up, b => b.GetSignal("capstan"));
            if (Part == "capstan") foreach (var p in Look.Anchor.Parts(capi, this, x, y, z)) yield return p;
        }

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (byPlayer is IServerPlayer sp) world.Api.ModLoader.GetModSystem<ShipYard>().UseInWorld(sp, blockSel.Position, this);
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer) => new[]
        {
            new WorldInteraction { ActionLangCode = "horizonshulls:use-" + Part, MouseButton = EnumMouseButton.Right }
        };
    }

    [ProtoContract] public sealed class UsePart { [ProtoMember(1)] public string Ship; [ProtoMember(2)] public int X; [ProtoMember(3)] public int Y; [ProtoMember(4)] public int Z; [ProtoMember(5)] public bool Sneak; }
    [ProtoContract]
    public sealed class HelmInput
    {
        [ProtoMember(1)] public int Rudder;
        /// <summary>One notch more or less engine, or sail on a ship without an engine.</summary>
        [ProtoMember(2)] public int Notch;
        [ProtoMember(3)] public bool LetGo;
        [ProtoMember(4)] public bool Back;
        [ProtoMember(5)] public int Climb;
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
    }
}
