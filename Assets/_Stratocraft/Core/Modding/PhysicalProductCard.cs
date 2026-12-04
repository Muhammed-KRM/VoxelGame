#nullable enable
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Stratocraft.Core.Constants;

namespace Stratocraft.Core.Modding
{
    [Flags]
    public enum ProductCapabilityFlags : uint
    {
        None = 0u,
        Solid = 1u << 0,
        PlaceableInWorld = 1u << 1,
        Pickupable = 1u << 2,
        Burnable = 1u << 3,
        Swingable = 1u << 4,
        ObeysCoMTipping = 1u << 5,
        ObeysSlopeSliding = 1u << 6,
        BuildableInBlueprint = 1u << 7,
        AllowsFastening = 1u << 8,
        PorousToWater = 1u << 9
    }

    public enum CompoundColliderKind : byte
    {
        OrientedBox = 0,
        Capsule = 1,
        Sphere = 2
    }

    /// <summary>
    /// Burst/XPBD uyumlu blittable bilesik carpistirici sekli.
    /// OrientedBox: HalfExtentsOrRadius = (hx, hy, hz)
    /// Capsule:     HalfExtentsOrRadius = (radius, halfHeight, 0)
    /// Sphere:      HalfExtentsOrRadius = (radius, 0, 0)
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CompoundColliderShape
    {
        public CompoundColliderKind Kind;
        public byte PhysicsMaterialId;
        public byte LayerMaskFlags;
        public byte Reserved;

        public Vector3 LocalCenter;
        public Quaternion LocalRotation;
        public Vector3 HalfExtentsOrRadius;
    }

    public enum StudioPrimitiveKind : byte
    {
        Box = 0,
        Cylinder = 1,
        Wedge = 2,
        Sphere = 3,
        Capsule = 4
    }

    /// <summary>
    /// Oyun ici Blockbench/Spore tarzi Studyo'da birlestirilen UV-Free Color32 gorsel primitif parcasi.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct StudioPrimitivePart
    {
        public StudioPrimitiveKind Kind;
        public byte MaterialId;
        public byte TemperatureByte;
        public byte SharpnessByte;

        public byte CavityAoByte;
        public byte BoneIndex;
        public ushort SubdivideSlices;

        public Vector3 LocalCenter;
        public Quaternion LocalRotation;
        public Vector3 SizeMeters;
    }

    public enum StudioSocketKind : byte
    {
        RightHandGrip = 0,
        LeftHandGrip = 1,
        HolsterWaist = 2,
        HolsterBack = 3,
        AttachPort = 4,
        NailOrPinAnchor = 5,
        MountSeatRider = 6
    }

    /// <summary>
    /// El tutamaci, kilif baglantisi, civi/pin ankraji veya binek eyer soketi.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct StudioBoneSocket
    {
        public StudioSocketKind Kind;
        public byte ParentBoneIndex;
        public byte ConstraintFlags;
        public byte Reserved;

        public uint SocketNameHash32;
        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
        public Vector3 AxisDirection;
    }

    /// <summary>
    /// Yazarlik (Authoring) fazinda JSON veya kod tarafindan doldurulan evrensel urun karti.
    /// ModRegistry tarafindan derlenip unmanaged CompiledProductRecord[] dizisine cevrilir.
    /// </summary>
    public sealed class PhysicalProductCard
    {
        public ModContentId ModContentId { get; set; }
        public ModContentKind Kind { get; set; } = ModContentKind.ItemOrBlock;
        public string DisplayNameKey { get; set; } = string.Empty;
        public ProductCapabilityFlags Capabilities { get; set; }
        public ulong TagMask { get; set; }

        public Vector3 BoundsMeters { get; set; } = Vector3.One;
        public float MassKg { get; set; } = 1.0f;
        public Vector3 CenterOfMassLocal { get; set; } = Vector3.Zero;
        public Vector3 InertiaDiagonalLocal { get; set; } = Vector3.Zero;
        public float GravityScale { get; set; } = 1.0f;
        public float BuoyancyRatio { get; set; }

        public float StaticFrictionMu { get; set; } = 0.65f;
        public float DynamicFrictionMu { get; set; } = 0.50f;
        public float Restitution { get; set; } = 0.10f;

        public float Porosity01 { get; set; }
        public float WaterAbsorptionRate { get; set; }
        public float Flammability { get; set; }
        public float MeltingPointC { get; set; } = 1500f;

        public byte MaterialId { get; set; } = MaterialIdCatalog.Stone;
        public byte VanillaArchetypeId { get; set; } = 255;
        public ushort MaxStackSize { get; set; } = 64;
        public int SortOrder { get; set; }

        public CompoundColliderShape[] Colliders { get; set; } = Array.Empty<CompoundColliderShape>();
        public StudioPrimitivePart[] Primitives { get; set; } = Array.Empty<StudioPrimitivePart>();
        public StudioBoneSocket[] Sockets { get; set; } = Array.Empty<StudioBoneSocket>();

        public bool IsBuildableInBlueprint { get; set; }
        public BlueprintTabTarget BlueprintTargetTab { get; set; } = BlueprintTabTarget.None;
        public BlueprintDrawMode BlueprintDrawMode { get; set; } = BlueprintDrawMode.SinglePoint;
        public uint[] FulfillsPlanSlotRoleHashes { get; set; } = Array.Empty<uint>();
    }

    /// <summary>
    /// %100 unmanaged/blittable 0-GC calisma zamani urun kaydi.
    /// Duz dizide RuntimeId - 1 indeksinde tutulur ve GC Alloc uretmeden okunur.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CompiledProductRecord
    {
        public ushort RuntimeId;
        public ModContentKind Kind;
        public byte DefaultMaterialId;

        public uint ContentHash32;
        public ProductCapabilityFlags Capabilities;
        public ulong TagMask;

        public Vector3 BoundsMeters;
        public float MassKg;
        public Vector3 CenterOfMassLocal;
        public Vector3 InertiaDiagonalLocal;
        public float GravityScale;
        public float BuoyancyRatio;

        public float StaticFrictionMu;
        public float DynamicFrictionMu;
        public float Restitution;
        public float Porosity01;
        public float WaterAbsorptionRate;
        public float Flammability;
        public float MeltingPointC;

        public int ColliderStartIndex;
        public ushort ColliderCount;
        public BlueprintTabTarget BlueprintTab;
        public BlueprintDrawMode BlueprintDrawMode;

        public ushort MaxStackSize;
        public byte IsBuildableInBlueprint;
        public byte VanillaArchetypeId;

        public int SocketStartIndex;
        public ushort SocketCount;
        public ushort FulfillRoleCount;
        public int FulfillRoleStartIndex;
        public int PrimitiveStartIndex;
        public ushort PrimitiveCount;
        public ushort ReservedTail;
    }
}
