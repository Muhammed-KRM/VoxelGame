# DOK 4 — Adım Adım Geliştirme Planı (Modlanabilir Çekirdek Mimari)

> **Belge Zinciri:**
> [DOK 1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) |
> [DOK 2: Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) |
> [DOK 3: Endüstri ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) |
> **[DOK 4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)**
>
> **Bağlı Alt Paket:** [Alt Paket 1 — Evrensel Fizik ve Sabitleme (`DOK 1`)](../evrensel-fizik-ve-sabitleme/DOK1_HEDEF_VE_GEREKSINIMLER.md)

---

## 1. Mimari Köprü: DOK 1, DOK 2 ve DOK 3 Sentezi

Bu geliştirme planı, üç temel dayanak üzerine kuruludur:
1. **[DOK 1](DOK1_HEDEF_VE_GEREKSINIMLER.md)** hedefleri doğrultusunda Stratocraft çekirdeğini sert kodlanmış (`hardcoded` switch/enum) varlıklardan arındırıp **"Vanilla is the First Mod"** ve **"E-Ticaret Ürün Kartı (`PhysicalProductCard`)"** esasına geçirir; oyun içi `[F8]` Stüdyo, `.glb` Color32 LUT pişirici, topolojik çok-bloklu yapılar ve korumalı (sandboxed) fizik/efekt kancaları ile tüm yeni içeriklerin tek bir veri boru hattından geçmesini sağlar.
2. **[DOK 2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** bulgularında tespit edilen katı enum sınırları (`PhysicalItemArchetype : byte`, [`PhysicalItemMeshFactory.cs`](../../Assets/_Stratocraft/Inventory/Rendering/PhysicalItemMeshFactory.cs), [`MaterialIdCatalog.cs`](../../Assets/_Stratocraft/Core/Constants/MaterialIdCatalog.cs), [`UnifiedStructureTypes.cs`](../../Assets/_Stratocraft/Core/Structures/UnifiedStructureTypes.cs) ve [`StackableItemSlot.cs`](../../Assets/_Stratocraft/Inventory/Data/StackableItemSlot.cs) içindeki sabit `ushort ItemId` / `CustomMetadataBits` alanları) geriye dönük uyumluluk korunarak dinamik kayıt defterine (`ModRegistry`) köprülenir.
3. **[DOK 3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** endüstri araştırması uyarınca; yazarlık/yükleme katmanı (RimWorld `ThingDef` + Vintage Story JSON + Minecraft `namespace:path`) ile çalışma zamanı katmanı (Factorio düzleştirilmiş unmanaged `struct` dizileri + Burst/XPBD `0 B/frame`) arasında **sert bir derleme bariyeri (`ModCardCompiler`)** kurulur.

---

## 2. Faz Bağımlılık ve Alt Paket Yol Haritası (`Faz M1..M6`)

Aşağıdaki diyagram `Faz M1..M6` arasındaki çekirdek bağımlılıkları ve **Alt Paket 1..4** ile kesişim noktalarını gösterir:

```mermaid
flowchart TD
    AP1["Alt Paket 1: Evrensel Fizik ve Sabitleme\n(../evrensel-fizik-ve-sabitleme/)"]
    M1["Faz M1: Core Registry & Card Schema\n(ModContentId, PhysicalProductCard,\nCompiledProductRecord, Vanilla=FirstMod)"]
    M2["Faz M2: Evrensel Fizik Kapısı Entegrasyonu\n(CompoundColliderShape, VoxelMaterialSpec8,\nXPBD/Burst & Sabitleme Köprüsü)"]
    M3["Faz M3: [F8] Oyun İçi Stüdyo & Asset Boru Hattı\n(StudioPrimitivePart, StudioBoneSocket,\n.glb Color32 LUT Baker, Canlı Fizik Test Sahnesi)"]
    M4["Faz M4: Topolojik Çok-Bloklu Doğrulayıcı\n(TopologicalMultiblockRule, BFS/Kavite/Port,\nUnifiedStructureGraphSolver Köprüsü)"]
    AP2["Alt Paket 2: Topolojik Yapılar\n(Fırın, İzabe, Portal, Ritüel Sunağı)"]
    M5["Faz M5: Canlı/Binek & Korumalı Efekt Kartları\n(IPhysicsOverrideHook, SandboxedScriptQuota,\nIskelet/Soket Animasyon & Alan Etkileri)"]
    AP3["Alt Paket 3: Canlı / Binek / NPC"]
    AP4["Alt Paket 4: Efekt & Alan Sistemleri"]
    M6["Faz M6: Mod Paketleme, Listen-Server Sync\n& Tombstone Kalıcılığı (RegionFileStore)"]
    QG["Quality Gate & Faz Kapanışı\n(quality-gate.ps1 + .NET 10 + Unity 6)"]

    M1 --> M2
    AP1 --> M2
    M2 --> M3
    M2 --> M4
    M3 --> M5
    M4 --> AP2
    M4 --> M5
    M5 --> AP3
    M5 --> AP4
    M3 --> M6
    M4 --> M6
    M5 --> M6
    M6 --> QG
```

**Kritik Sıralama Kuralı:**
- `Faz M2`, **Alt Paket 1** (`CompoundCollider`, kütle/eylemsizlik, sabitleme kısıtları, `GravityScale`) hazır olmadan veya paralel kontratı kilitlenmeden kapatılmaz.
- **Alt Paket 2 (Topolojik Yapılar)** `Faz M4`'ten beslenir; **Alt Paket 3 (Canlı/Binek/NPC)** ve **Alt Paket 4 (Efekt & Alan)** `Faz M5` kancalarını ve `StudioBoneSocket` çıktısını kullanır.

---

## 3. Kanonik C# Veri Yapıları ve Arayüzler (`Stratocraft.Core.Modding`)

Tüm çekirdek tipler [`Stratocraft.Core.asmdef`](../../Assets/_Stratocraft/Core/Stratocraft.Core.asmdef) içinde (`Unity.Burst`, `Unity.Collections`, `Unity.Mathematics` destekli, `allowUnsafeCode: true`, `.NET 10` test edilebilir saf C# çekirdek) `Stratocraft.Core.Modding` ad alanında tanımlanır.

### 3.1. Kalıcı Kimlik: `ModContentId` (`namespace:path` → Deterministik `uint RuntimeId`)

```csharp
#nullable enable
using System;
using System.Runtime.InteropServices;

namespace Stratocraft.Core.Modding
{
    public enum ModContentKind : byte
    {
        Unknown = 0,
        Material = 1,
        ItemOrBlock = 2,
        StructureElement = 3,
        MultiblockRule = 4,
        CreatureOrMount = 5,
        EffectOrField = 6,
        Recipe = 7,
        BlueprintOrPlan = 8
    }

    /// <summary>
    /// Minecraft/Factorio hibriti kalici icerik kimligi ("stratocraft:oak_plank" vb.).
    /// Diskte ve agda string kanonik anahtar + SHA/FNV-1a tabanli deterministik RuntimeId tasir.
    /// </summary>
    public readonly struct ModContentId : IEquatable<ModContentId>
    {
        public readonly string Namespace; // ornek: "stratocraft", "ornekmod"
        public readonly string Path;      // ornek: "iron_anvil", "obsidian_portal"
        public readonly ModContentKind Kind;

        /// <summary>FNV-1a 32-bit deterministik karmasi (0 rezerve/gecersizdir; 0 cikarsa 1'e cekilir).</summary>
        public readonly uint ContentHash32;

        /// <summary>
        /// Factorio tarzi duz dizi (CompiledProductRecord[]) indeksi.
        /// Yalnizca mevcut oturum + ayni ModPackageManifest sirasinda gecerlidir.
        /// </summary>
        public readonly uint RuntimeId;

        public ModContentId(string ns, string path, ModContentKind kind, uint runtimeId = 0u)
        {
            Namespace = NormalizeToken(ns, "stratocraft");
            Path = NormalizeToken(path, "invalid");
            Kind = kind;
            ContentHash32 = ComputeFnv1a32(Namespace, Path, (byte)kind);
            RuntimeId = runtimeId;
        }

        public string FullKey => string.Concat(Namespace, ":", Path);
        public bool IsValid => ContentHash32 != 0u && !string.IsNullOrEmpty(Path);

        public static uint ComputeFnv1a32(string ns, string path, byte kind)
        {
            uint h = 2166136261u;
            h = HashSpan(h, ns);
            h = (h ^ ':') * 16777619u;
            h = HashSpan(h, path);
            h = (h ^ kind) * 16777619u;
            return h == 0u ? 1u : h;
        }

        private static uint HashSpan(uint h, string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                h ^= s[i];
                h *= 16777619u;
            }
            return h;
        }

        private static string NormalizeToken(string raw, string fallback)
            => string.IsNullOrWhiteSpace(raw) ? fallback : raw.Trim().ToLowerInvariant();

        public bool Equals(ModContentId other)
            => ContentHash32 == other.ContentHash32
               && Kind == other.Kind
               && string.Equals(Namespace, other.Namespace, StringComparison.Ordinal)
               && string.Equals(Path, other.Path, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ModContentId other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(ContentHash32, Kind);
        public override string ToString() => FullKey;
    }
}
```

> **Not (`StackableItemSlot` & `RegionFileStore` Köprüsü):** [`StackableItemSlot`](../../Assets/_Stratocraft/Inventory/Data/StackableItemSlot.cs) (`sizeof == 16 Byte`) içindeki `ushort ItemId` alanı oturum içi yoğun `RuntimeId` (`1..65535`) tutar; dünya kayıtlarında (`RegionFileStore`) chunk başlığına gömülü yerel bir `Palette (ushort LocalId <-> ModContentId.FullKey)` tablosu yazılarak mod ekleme/çıkarma sırasında ID kayması sıfırlanır.

---

### 3.2. Ürün Kartı (`PhysicalProductCard`) ve Derlenmiş Unmanaged Kayıt (`CompiledProductRecord`)

RimWorld `ThingDef + CompProperties` ergonomisi yazarlık katmanında (`PhysicalProductCard`, managed/JSON), Factorio `0-GC` bellek modeli ise simülasyon katmanında (`CompiledProductRecord`, blittable `struct`) yaşar:

```csharp
#nullable enable
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;

namespace Stratocraft.Core.Modding
{
    [Flags]
    public enum ProductCapabilityFlags : ulong
    {
        None                = 0,
        IsPlaceableBlock    = 1UL << 0,
        IsHandheldTool      = 1UL << 1,
        IsWeaponMelee       = 1UL << 2,
        IsEquippableArmor   = 1UL << 3,
        IsConsumable        = 1UL << 4,
        IsStackable         = 1UL << 5,
        IsPinOrWeldCapable  = 1UL << 6,  // Alt Paket 1: civi / kaynak / ip sabitleme
        HasCompoundCollider = 1UL << 7,
        HasCustomScriptHook = 1UL << 8,
        IsMultiblockPort    = 1UL << 9,
        IsCreatureOrMount   = 1UL << 10,
        IsCrystalVacuumable = 1UL << 11,
        EmitsLightOrHeat    = 1UL << 12
    }

    /// <summary>
    /// Yazarlik (Authoring) fazinda JSON / [F8] Studyo tarafindan doldurulan E-Ticaret Urun Karti.
    /// Runtime simulasyon dongusune dogrudan girmez; ModCardCompiler tarafindan CompiledProductRecord'a derlenir.
    /// </summary>
    public sealed class PhysicalProductCard
    {
        public string Namespace { get; set; } = "stratocraft";
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public ModContentKind Kind { get; set; } = ModContentKind.ItemOrBlock;
        public ProductCapabilityFlags Capabilities { get; set; }

        // --- Fizik & Alt Paket 1 Ozellikleri ---
        public float MassKg { get; set; } = 1.0f;
        public float Friction { get; set; } = 0.65f;
        public float Restitution { get; set; } = 0.10f;
        public float BuoyancyRatio { get; set; } = 0.50f;
        public float GravityScale { get; set; } = 1.0f;
        public float DragMultiplier { get; set; } = 1.0f;
        public float MaxIntegrityHp { get; set; } = 100f;

        // --- Gorsel & Envanter Koprusu (UberShader Color32 + ShapeDna) ---
        public byte PrimaryMaterialId { get; set; } = 1; // MaterialIdCatalog
        public PhysicalItemArchetype FallbackArchetype { get; set; } = PhysicalItemArchetype.ArchitecturalBlock;
        public ushort MaxStackSize { get; set; } = 64;
        public string? StudioModelAssetId { get; set; }

        // --- Yapi & Yapisal Rol Koprusu ---
        public ArchitecturalSchool School { get; set; } = ArchitecturalSchool.RawNaturalCrystal;
        public StructuralElementRole StructuralRole { get; set; } = StructuralElementRole.RawCrystalMassSegment;

        // --- Bilesik Carpisma & Studyo Primitifleri ---
        public CompoundColliderShape[] ColliderPrimitives { get; set; } = Array.Empty<CompoundColliderShape>();
        public StudioPrimitivePart[] VisualPrimitives { get; set; } = Array.Empty<StudioPrimitivePart>();
        public StudioBoneSocket[] Sockets { get; set; } = Array.Empty<StudioBoneSocket>();

        // --- Opsiyonel Betik & Topoloji Baglantilari ---
        public string? ScriptEntryKey { get; set; }
        public string? MultiblockRuleKey { get; set; }
    }

    /// <summary>
    /// Factorio tarzi derlenmis, Burst/XPBD ve NativeArray uyumlu 0-GC calisma zamani kaydi.
    /// Tum degisken uzunluklu diziler (ColliderPrimitives, Sockets) dis duz havuzlarda [Offset, Count] ile tutulur.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CompiledProductRecord
    {
        public uint RuntimeId;
        public uint ContentHash32;
        public ModContentKind Kind;
        public byte PrimaryMaterialId;
        public PhysicalItemArchetype FallbackArchetype;
        public ArchitecturalSchool School;
        public StructuralElementRole StructuralRole;
        public byte FlagsReserved;
        public ushort MaxStackSize;

        public ulong CapabilityMask;

        // Fizik sabitleri (Burst job'lari dogrudan okur, 0 script cagrisi)
        public float MassKg;
        public float InvMass;
        public float Friction;
        public float Restitution;
        public float BuoyancyRatio;
        public float GravityScale;
        public float DragMultiplier;
        public float MaxIntegrityHp;

        // Otomatik hesaplanmis kutle merkezi ve kosegen eylemsizlik
        public Vector3 CenterOfMassLocal;
        public Vector3 InertiaDiagonalLocal;

        // Duz havuz dilimleri (0-GC NativeArray slice)
        public int ColliderSliceOffset;
        public int ColliderSliceCount;
        public int SocketSliceOffset;
        public int SocketSliceCount;

        // Varsa bagli betik / topoloji kurali indeksi (-1 = yok)
        public int ScriptHookIndex;
        public int MultiblockRuleIndex;
        public int StudioMeshHandle;
    }
}
```

---

### 3.3. Bileşik Çarpıştırıcı (`CompoundColliderShape`) ve Stüdyo Primitif/Soketleri

Oyun içi `[F8]` Stüdyo hem görseli (`Color32` LUT vertex'leri) hem de Alt Paket 1 XPBD/Burst fiziğini besleyen `CompoundColliderShape` havuzunu tek adımda üretir:

```csharp
#nullable enable
using System.Numerics;
using System.Runtime.InteropServices;

namespace Stratocraft.Core.Modding
{
    public enum ColliderPrimitiveKind : byte
    {
        OrientedBox = 0, // OBB: HalfExtents = (hx, hy, hz)
        Capsule     = 1, // Capsule: HalfExtents = (radius, halfHeight, 0)
        Sphere      = 2  // Sphere: HalfExtents = (radius, 0, 0)
    }

    /// <summary>
    /// Burst/XPBD uyumlu sabit boyutlu bilesik carpistirici ilkel parcasi.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CompoundColliderShape
    {
        public ColliderPrimitiveKind ShapeKind;
        public byte PhysicsMaterialTag; // MaterialIdCatalog eslemesi
        public byte LayerMaskFlags;
        public byte Reserved;

        public Vector3 LocalCenter;
        public Quaternion LocalRotation;
        public Vector3 HalfExtents;
        public float MassContributionKg;
    }

    public enum StudioPrimitiveKind : byte
    {
        Box = 0,
        Cylinder = 1,
        Wedge = 2,
        Capsule = 3,
        Sphere = 4,
        Cone = 5,
        GlbBakedSubmesh = 6
    }

    /// <summary>
    /// [F8] Oyun Ici Studyo'da Blockbench/Besiege tarzinda birlestirilen UV-Free gorsel parca.
    /// StratocraftUberShader Color32 sozlesmesiyle birebir uyumludur.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct StudioPrimitivePart
    {
        public StudioPrimitiveKind PrimitiveKind;
        public byte MaterialId;       // Color32.r -> 256x16 LUT indeksi
        public byte TemperatureByte;  // Color32.g -> T^4 isi kanali
        public byte SharpnessByte;    // Color32.b -> ddx/ddy facet kontrast
        public byte CavityAoByte;     // Color32.a -> Cukur AO
        public byte BoneIndex;        // Bagli iskelet/soket indeksi (0 = kok)
        public ushort SubdivideSlices;// Silindir/kure segment sayisi

        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
        public Vector3 ScaleMeters;
        public Vector3 PivotOffset;
    }

    public enum SocketRoleKind : byte
    {
        HandGripRight = 0,
        HandGripLeft  = 1,
        HolsterMount  = 2,
        NailOrPinAnchor = 3,
        HingeJointAxis  = 4,
        RopeAttachPoint = 5,
        MountSeatRider  = 6,
        FluidOrHeatPort = 7,
        VfxEmitterPoint = 8
    }

    /// <summary>
    /// El tutamaci, civi/mentese/ip baglantisi, binek eyer koltugu veya akiskan portu soketi.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct StudioBoneSocket
    {
        public uint SocketNameHash32;
        public SocketRoleKind Role;
        public byte ParentBoneIndex;
        public byte ConstraintFlags;
        public byte Reserved;

        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
        public Vector3 AxisDirection;
        public float MinAngleDeg;
        public float MaxAngleDeg;
    }
}
```

---

### 3.4. Topolojik Çok-Bloklu Kural Şeması (`TopologicalMultiblockRule`)

Minecraft Portal/Beacon genellemesi ve Stratocraft [`UnifiedStructureGraphSolver.cs`](../../Assets/_Stratocraft/Core/Structures/UnifiedStructureGraphSolver.cs) ile bütünleşen serbest ölçekli yapı doğrulayıcı kontratı:

```csharp
#nullable enable
using System;
using System.Numerics;
using Stratocraft.Core.Structures;

namespace Stratocraft.Core.Modding
{
    public enum CavityShapeMode : byte
    {
        AnyEnclosed3DBfs = 0,     // Serbest ic hacim BFS (izabe, oda, mahzen)
        PlanarFrameLoop2D = 1,    // Portal tarzi kapali cerceve halkasi
        SolidSteppedPyramid = 2   // Piramit/sunak tarzi katmanli kademe
    }

    public readonly struct FloorPredicate
    {
        public readonly uint RequiredTagMask;     // Ornek: StoneMasonry | Fireproof
        public readonly byte MinThicknessBlocks;
        public readonly float MaxSlopeDegrees;
        public readonly bool AllowNaturalBedrockOrStone;

        public FloorPredicate(uint requiredTagMask, byte minThicknessBlocks, float maxSlopeDegrees, bool allowNatural)
        {
            RequiredTagMask = requiredTagMask;
            MinThicknessBlocks = minThicknessBlocks;
            MaxSlopeDegrees = maxSlopeDegrees;
            AllowNaturalBedrockOrStone = allowNatural;
        }
    }

    public readonly struct ShellClosureRule
    {
        public readonly uint AllowedWallTagMask;
        public readonly uint AllowedRoofTagMask;
        public readonly byte MinShellThickness;
        public readonly byte MaxAllowedOpenings; // Ornek: baca + ocak agzi icin <= 2 aciklik
        public readonly bool RequireStructuralStability; // UnifiedStructureGraphSolver ile entegre

        public ShellClosureRule(uint wallMask, uint roofMask, byte minThickness, byte maxOpenings, bool requireStability)
        {
            AllowedWallTagMask = wallMask;
            AllowedRoofTagMask = roofMask;
            MinShellThickness = minThickness;
            MaxAllowedOpenings = maxOpenings;
            RequireStructuralStability = requireStability;
        }
    }

    public readonly struct CavityBounds
    {
        public readonly CavityShapeMode Mode;
        public readonly Vector3 MinInnerMeters;
        public readonly Vector3 MaxInnerMeters;
        public readonly int MinInnerVoxelVolume;
        public readonly int MaxInnerVoxelVolume;
        public readonly int MaxBfsVisitBudget; // Kilitlenmeye karsi sert BFS ust siniri

        public CavityBounds(
            CavityShapeMode mode,
            Vector3 minInner,
            Vector3 maxInner,
            int minVol,
            int maxVol,
            int maxBfsVisitBudget = 4096)
        {
            Mode = mode;
            MinInnerMeters = minInner;
            MaxInnerMeters = maxInner;
            MinInnerVoxelVolume = minVol;
            MaxInnerVoxelVolume = maxVol;
            MaxBfsVisitBudget = maxBfsVisitBudget;
        }
    }

    public readonly struct RequiredPortRule
    {
        public readonly ModContentId PortContentId; // Ornek: "stratocraft:bellows_port"
        public readonly byte MinCount;
        public readonly byte MaxCount;
        public readonly bool MustFaceInteriorCavity;

        public RequiredPortRule(ModContentId portContentId, byte minCount, byte maxCount, bool mustFaceInterior)
        {
            PortContentId = portContentId;
            MinCount = minCount;
            MaxCount = maxCount;
            MustFaceInteriorCavity = mustFaceInterior;
        }
    }

    public readonly struct VolumeScalingCurve
    {
        public readonly float BaseCapacity;
        public readonly float VolumeExponent;      // Ornek: V^0.75
        public readonly float ThermalInsulationPerWallLayer;
        public readonly float MaxScaleMultiplier;

        public VolumeScalingCurve(float baseCap, float exponent, float insulationPerLayer, float maxMult)
        {
            BaseCapacity = baseCap;
            VolumeExponent = exponent;
            ThermalInsulationPerWallLayer = insulationPerLayer;
            MaxScaleMultiplier = maxMult;
        }

        public float Evaluate(int innerVolumeVoxels, int avgShellThickness)
        {
            float vTerm = MathF.Pow(MathF.Max(1f, innerVolumeVoxels), VolumeExponent);
            float shellBonus = 1f + avgShellThickness * ThermalInsulationPerWallLayer;
            return MathF.Min(BaseCapacity * vTerm * shellBonus, BaseCapacity * MaxScaleMultiplier);
        }
    }

    /// <summary>
    /// Sabit 3x3 prefab yerine oyuncunun insa ettigi gercek fiziksel mekani dogrulayan kural karti.
    /// </summary>
    public sealed class TopologicalMultiblockRule
    {
        public ModContentId RuleId { get; init; }
        public FloorPredicate FloorPredicate { get; init; }
        public ShellClosureRule ShellClosureRule { get; init; }
        public CavityBounds CavityBounds { get; init; }
        public RequiredPortRule[] RequiredPorts { get; init; } = Array.Empty<RequiredPortRule>();
        public VolumeScalingCurve VolumeScalingCurve { get; init; }
    }
}
```

---

### 3.5. Korumalı Betik ve Sıfır Tahsisli Fizik Kancaları (`IPhysicsOverrideHook` & `SandboxedScriptQuota`)

```csharp
#nullable enable
using System.Numerics;
using System.Runtime.InteropServices;

namespace Stratocraft.Core.Modding
{
    /// <summary>
    /// Sonsuz dongu ve kare suresi asimina karsi mod betiklerinin sert calisma kotasi.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct SandboxedScriptQuota
    {
        public readonly int MaxInstructionsPerCall; // MoonSharp AutoYield esigi (orn. 2048)
        public readonly double MaxMicrosecondsPerCall; // Zaman asimi butcesi (orn. 150.0 us)
        public readonly int MaxMemoryBytes;         // Sandbox heap tavani (orn. 512 KB)
        public readonly byte MaxConsecutiveFaults;  // Ardisik ihlal sonrasi otomatik karantina (orn. 3)

        public SandboxedScriptQuota(int maxInstr, double maxUs, int maxMemBytes, byte maxFaults)
        {
            MaxInstructionsPerCall = maxInstr;
            MaxMicrosecondsPerCall = maxUs;
            MaxMemoryBytes = maxMemBytes;
            MaxConsecutiveFaults = maxFaults;
        }

        public static SandboxedScriptQuota Default => new(2048, 150.0, 512 * 1024, 3);
    }

    /// <summary>
    /// 0-GC olay baglami: havuzlanmis/deger-tipi struct ile betige gecirilir, GC Alloc uretmez.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct PhysicsHookContext
    {
        public uint EntityHandle;
        public uint ProductRuntimeId;
        public float DeltaTime;
        public Vector3 WorldPosition;
        public Vector3 Velocity;
        public float Submergence01;
        public float TemperatureKelvin;

        // Cikis alanlari: Kanca yalnizca bu struct alanlarini degistirir (0 allocation)
        public float OutGravityScale;
        public float OutDragMultiplier;
        public Vector3 OutImpulse;
        public byte OutOverrideFlags;
    }

    /// <summary>
    /// Surekli fizik parametrelerini olay aninda guncelleyen veya seyrek olaylara (OnHit/OnUse) yanit veren arayuz.
    /// </summary>
    public interface IPhysicsOverrideHook
    {
        ModContentId HookId { get; }
        SandboxedScriptQuota Quota { get; }

        /// <summary>
        /// Kart yuklendiginde veya durum degistiginde (ornegin iksir/ruya/alan etkisi basladiginda)
        /// hedef entity'nin unmanaged fizik katsayilarini (GravityScale vb.) gunceller.
        /// </summary>
        void ApplyStaticOrStateOverrides(ref PhysicsHookContext ctx);

        /// <summary>
        /// Yalnizca olay aninda (OnUse, OnImpact, OnSubmerge, OnInterval) calisir; 240 Hz dongude cagrilmaz.
        /// </summary>
        bool TryExecuteEvent(uint eventMask, ref PhysicsHookContext ctx);
    }
}
```

---

### 3.6. Üretim Yolu (`CompiledRecipeRecord`) ve `[B]`/`[N]` Sanal Plan & Eşya Tamamlama Sistemi (`ArchitecturalBlueprintCard`)

Modcuların yeni eşyalarına **Crafting yolu** tanımlayabilmesi, yapı eşyalarının **`[B]` / `[N]` sanal planlara** katılması ve `Oto Ev Planı` gibi yeni plan şablonlarının eklenebilmesi için aşağıdaki `0-GC` kontratlar tanımlanır:

```csharp
#nullable enable
using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Stratocraft.Core.Modding
{
    public enum BlueprintDrawMode : byte
    {
        SinglePoint = 0,
        ChainLine = 1,
        RectArea = 2,
        ParametricShell = 3,  // En x Boy x Kat suruklemeli planlar (AutoHouseShell vb.)
        CapturedStamp = 4     // Oyuncunun [N] planindan veya kurulu yapisindan yakaladigi sablon
    }

    public enum BlueprintTabTarget : byte
    {
        None = 0,
        PlanTab1 = 1,      // [B] -> 1: Ev Plani [N]
        SiteTab2 = 2,      // [B] -> 2: Ilkel & Santiye [T]
        InteriorTab3 = 3   // [B] -> 3: Kapi / Mobilya / Ocaklar
    }

    /// <summary>
    /// Bir plan yuvasinin (SlotRoleId) hangi fiziksel esya/tag ile "Yapilmis (IsFulfilled)"
    /// sayilacagini belirleyen 0-GC eslestirme kurali.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct BlueprintFulfillmentRule
    {
        public uint SlotRoleHash32;          // orn. FNV1a("wall_segment"), FNV1a("roof_sheathing")
        public ulong AcceptedTagMask;        // Bu etiketi tasiyan herhangi bir resmi/mod esya plani tamamlar!
        public uint SpecificItemRuntimeId;   // 0 degilse yalnizca tam bu urun kabul edilir
        public float PositionToleranceM;     // orn. 0.65m
        public float AngleToleranceDeg;      // orn. 18.0 deg
        public byte RequiresFastenedBond;    // 1 ise sadece Sol Tik+F ile sabitlenmis parca plani tamamlar
    }

    /// <summary>
    /// Veri odakli uretim tarifi (Kart 06): [I] bez, Bicki, Ors, Firin, Tekne ve [B] Sekme 4 Tarif Kitabina akar.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CompiledRecipeRecord
    {
        public uint RecipeRuntimeId;
        public uint StationTagHash32;        // "cloth_mat", "sawhorse", "anvil", "kiln", "mortar_trough", "world_knapping"
        public byte ProcessMode;             // InstantBind / ToolStrikes / ThermalCurve / TimeDry
        public ushort InputStartIndex;       // Duz RecipeIngredient[] havuzundaki baslangic
        public byte InputCount;
        public uint OutputItemRuntimeId;
        public ushort OutputCount;
        public ushort RequiredToolTagMask;
        public float OptimalTempC;
        public float DurationSec;
    }

    public static class BlueprintFulfillmentMatcher
    {
        /// <summary>
        /// Hardcoded HasStaticPieceMatchingBlueprint switch'lerinin yerini alir (0 B GC).
        /// Yerlestirilen resmi veya modlu bir parca planin SlotRoleHash32 kuralini ve
        /// RequiresFastenedBond sartini sagliyorsa aninda true dondurur.
        /// </summary>
        public static bool MatchesRule(
            in BlueprintFulfillmentRule rule,
            Vector3 slotWorldPos,
            Quaternion slotWorldRot,
            Vector3 placedWorldPos,
            Quaternion placedWorldRot,
            uint placedProductRuntimeId,
            ulong placedProductTagMask,
            bool placedIsFastened)
        {
            if (rule.RequiresFastenedBond != 0 && !placedIsFastened) return false;
            if (rule.SpecificItemRuntimeId != 0 && rule.SpecificItemRuntimeId != placedProductRuntimeId) return false;
            if (rule.AcceptedTagMask != 0 && (placedProductTagMask & rule.AcceptedTagMask) == 0) return false;

            float distSq = Vector3.DistanceSquared(slotWorldPos, placedWorldPos);
            if (distSq > rule.PositionToleranceM * rule.PositionToleranceM) return false;

            float dot = MathF.Abs(Quaternion.Dot(slotWorldRot, placedWorldRot));
            float minCosHalf = MathF.Cos((rule.AngleToleranceDeg * 0.5f) * (MathF.PI / 180f));
            return dot >= minCosHalf;
        }
    }
}
```

---

## 4. Adım Adım Geliştirme Fazları (`Faz M1..M6`)

### Faz M1 — Çekirdek Kayıt Defteri (`ModRegistry`) ve Ürün Kartı Şeması

- **Referanslar:** `DOK 1` (Vanilla = İlk Mod), `DOK 2` (enum sıkışması analizi), `DOK 3` §2.1 & §2.2 (RimWorld + Factorio iki aşamalı derleme).
- **Hedef:** Tüm mevcut eşya, blok, yapı elemanı ve materyalleri `PhysicalProductCard` şemasına dönüştürmek ve oturum başlangıcında `CompiledProductRecord[]` düz dizisine derlemek.
- **Somut Dosyalar ve Değişiklikler:**
  1. `Assets/_Stratocraft/Core/Modding/ModContentId.cs`, `PhysicalProductCard.cs`, `CompiledProductRecord.cs`: Bölüm 3.1 ve 3.2'deki kontratların eklenmesi.
  2. `Assets/_Stratocraft/Core/Modding/ModRegistry.cs` & `ModCardCompiler.cs`: JSON/kod tabanlı kartları okuyan, `Namespace:Path` çakışmalarını çözen (`SortOrder` + `ContentHash32` deterministik sıralama), `MaterialIdCatalog` (`0..255`) ve `VoxelMaterialSpec8` ile çapraz doğrulayan derleyici.
  3. `Assets/_Stratocraft/Core/Modding/VanillaCoreCardsBootstrap.cs`: Mevcut `PhysicalItemArchetype` (`0..62`) ve [`UnifiedStructureTypes.cs`](../../Assets/_Stratocraft/Core/Structures/UnifiedStructureTypes.cs) rollerini `"stratocraft:<id>"` çekirdek kartları olarak kaydeden köprü.
  4. [`StackableItemSlot.cs`](../../Assets/_Stratocraft/Inventory/Data/StackableItemSlot.cs) uyumluluk köprüsü: `ushort ItemId` değerinin `CompiledProductRecord.RuntimeId` (`1..65535`) ile 1:1 eşlenmesi (`16 Byte` struct boyutu kesinlikle değişmez).
- **Faz Kapısı:** `ModCardCompiler` deterministik derleme testi; aynı kart seti farklı sıra ile yüklendiğinde bit-özdeş `ContentHash32` ve `0 B/frame` düz dizi erişimi doğrulanır.

---

### Faz M2 — Alt Paket 1 Evrensel Fizik Kapısı Entegrasyonu

- **Referanslar:** [Alt Paket 1 — Evrensel Fizik ve Sabitleme](../evrensel-fizik-ve-sabitleme/DOK1_HEDEF_VE_GEREKSINIMLER.md), `DOK 3` §2.5 & §2.6.
- **Hedef:** Her `PhysicalProductCard` ürününün dünyaya düştüğünde veya elde/yapıda kullanıldığında Alt Paket 1'in evrensel kütle, bileşik çarpıştırıcı, kaldırma kuvveti, yerçekimi ölçeği ve çivi/ip/kaynak sabitleme kurallarıyla doğrudan çalışması.
- **Somut Dosyalar ve Değişiklikler:**
  1. `Assets/_Stratocraft/Core/Modding/CompoundColliderShape.cs` & `MassInertiaCalculator.cs`: `CompoundColliderShape[]` primitiflerinden (`OBB`, `Capsule`, `Sphere`) otomatik kütle merkezi (`CenterOfMassLocal`) ve asal eylemsizlik momenti (`InertiaDiagonalLocal`) hesaplayan Burst-uyumlu yardımcı.
  2. `Assets/_Stratocraft/Physics/Modding/CompiledPhysicsCatalogBridge.cs`: `ModCardCompiler` çıktısındaki `NativeArray<CompiledProductRecord>` ve `NativeArray<CompoundColliderShape>` havuzlarını XPBD / çarpışma / kaldırma kuvveti job'larına bağlayan köprü (`0 B/frame` GC Alloc).
  3. `NailOrPinAnchor` / `RopeAttachPoint` / `HingeJointAxis` (`StudioBoneSocket`) soketlerinin Alt Paket 1 sabitleme kısıt çözücüsüne bağlanması (örneğin modlanmış bir kalkan veya fener duvara çivilenebilir).
- **Faz Kapısı:** En az 3 farklı mod kartının (ağır demir örs, hafif yüzen ahşap fıçı, düşük yerçekimli kristal küre) Alt Paket 1 simülasyonunda `0 B/frame` ve `240 Hz` kararlılıkla çalışması.

---

### Faz M3 — `[F8]` Oyun İçi Stüdyo UI, Primitif İnşaatçı, `.glb` Color32 Baker & Canlı Fizik Test Tezgâhı

- **Referanslar:** `DOK 1` (sıfır harici araç zorunluluğu + `.glb` içe aktarım), `DOK 3` §2.3, §2.4, §2.5 (Vintage Story + Blockbench + Besiege Test Bench).
- **Hedef:** Hem geliştiricinin hem oyuncuların oyun içinde `[F8]` tuşuyla stüdyoyu açıp primitiflerle veya `.glb` yükleyerek yeni nesne kartı üretmesi, canlı fizikte test etmesi ve tek tıkla kataloğa/dünyaya eklemesi.
- **Somut Dosyalar ve Değişiklikler:**
  1. `Assets/_Stratocraft/Rendering/Modding/GlbColor32LutBaker.cs`: İçe aktarılan `.glb` mesh'ini `StratocraftUberShader.hlsl` sözleşmesine çeviren boru hattı:
     - UV/PBR dokusu varsa her vertex/yüzey örneğini `256×16` LUT üzerindeki en yakın `MaterialID`'ye kuantize eder (`Color32.r = MaterialID`, `Color32.g = 0`, `Color32.b = Sharpness`, `Color32.a = CavityAO`).
     - Yeni **hiçbir `Texture2D` oluşturmaz** → [`StratocraftConstants.MaxTextureVramBudgetMb`](../../Assets/_Stratocraft/Core/Constants/StratocraftConstants.cs) (`< 16.0 MB`) sınırı %100 korunur.
  2. `Assets/_Stratocraft/Inventory/Rendering/PhysicalItemMeshFactory.cs` uzantısı: `StudioPrimitivePart[]` listesinden ve/veya pişmiş `.glb` önbelleğinden `GetOrCreateStudioMesh(int studioMeshHandle, PhysicalItemShapeDna dna)` üretir; yerde = elde = çantada = rafta tam görsel eşitlik sağlanır.
  3. `Assets/_Stratocraft/UI/Studio/InGameModStudioController.cs`: `[F8]` UI Toolkit / uGUI paneli:
     - *Sol Panel:* `Box / Cylinder / Wedge / Capsule / Sphere / Cone` ekleme, `MaterialID` palet seçimi (`256` materyal), gizmo ile taşı/döndür/ölçekle + `.glb` içe aktarma.
     - *Sağ Panel:* `PhysicalProductCard` alanları (`MassKg`, `BuoyancyRatio`, `GravityScale`, `Capabilities`), otomatik/manuel `CompoundColliderShape` önizlemesi ve `StudioBoneSocket` yerleşimi.
     - *Alt Sahne (Canlı Fizik Test Tezgâhı):* Nesneyi izole test zemininde bırakma (`Drop Test`), eğik düzlemde kayma/yuvarlanma, su havuzunda yüzme/batma, duvara çivileme ve elde tutma önizlemesi.
     - *Üretim Yolu & `[B]`/`[N]` Plan Sekmeleri:* Eşyanın üretim girdilerini, istasyonunu (`ClothMat / Sawhorse / Anvil / Custom`) ve `[B]` Sekme 4 Tarif Kitabı kaydını görsel olarak bağlayan **`RecipeAuthoringPanel`**; yapı parçaları için `[B]`/`[N]` sanal çizim aracı ve oyun içi mevcut `[N]` planını / inşa edilen yapıyı seçip `CapturedStamp` (`ArchitecturalBlueprintCard`) olarak kaydeden **`BlueprintTemplateExporter`**.
  4. `Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs` & `Stage1SurvivalRecipeBookUi.cs` Veri Köprüleri:
     - Sabit `BlueprintDrawTool` ve `SurvivalRecipeBookCatalog` dizilerine ek olarak `ModRegistry`'deki tüm `Recipe` ve `BlueprintOrPlan` kartlarını runtime'da sıfır GC ile listeleyen köprü; hardcoded `HasStaticPieceMatchingBlueprint` çağrısının `BlueprintFulfillmentMatcher` ile değiştirilmesi.
- **Faz Kapısı:** `[F8]` Stüdyoda sıfırdan primitiflerden bir eşya + harici bir `.glb` modeli üretilip `Color32` LUT ile `< 16.0 MB` VRAM bütçesi içinde kaydedilmesi, crafting tarifi + `[B]`/`[N]` plan eklenmesi ve Test Tezgâhından geçmesi.

---

### Faz M4 — Topolojik Çok-Bloklu Doğrulayıcı (`TopologicalMultiblockRule`)

- **Referanslar:** `DOK 1`, `DOK 3` §2.4 (Minecraft Portal/Beacon & Vintage Story), [`UnifiedStructureGraphSolver.cs`](../../Assets/_Stratocraft/Core/Structures/UnifiedStructureGraphSolver.cs).
- **Hedef:** Sabit prefab olmayan; oyuncunun istediği boyut ve mimariyle inşa ettiği ocak, izabe fırını, portal çerçevesi ve piramit/sunak yapılarını gerçek 3B voksel + yapı grafı topolojisiyle doğrulamak.
- **Somut Dosyalar ve Değişiklikler:**
  1. `Assets/_Stratocraft/Core/Modding/TopologicalMultiblockRule.cs` & `TopologicalMultiblockSolver.cs`:
     - **Aşama 1 (`FloorPredicate`):** Başlatıcı çekirdek/port bloğu altında yeterli kalınlık ve malzeme sınıfını kontrol eder.
     - **Aşama 2 (`CavityBounds` Sınırlı BFS):** İç boşluktan başlayarak `MaxBfsVisitBudget` (örn. `4096` hücre) kotasıyla 3B taşma araması yapar; açık sızıntı veya boyut aşımı varsa anında başarısızlık koordinatını (`LeakPointWorld`) döndürür (oyuncuya görsel hata işareti).
     - **Aşama 3 (`ShellClosureRule` & `RequiredPorts`):** Çevrelenen kabuğun duvar/tavan kalınlığını, izin verilen baca/kapı açıklıklarını (`MaxAllowedOpenings`), zorunlu portların (`RequiredPortRule`) iç boşluğa baktığını ve `UnifiedStructureGraphSolver` statik kararlılığını (`StructureCollapseState.Stable`) doğrular.
     - **Aşama 4 (`VolumeScalingCurve`):** Hesaplanan iç hacim ve duvar kalınlığından çalışma kapasitesi/verimlilik çarpanını döndürür.
- **Faz Kapısı:** Aynı `TopologicalMultiblockRule` ile farklı boyutlarda (`3×3×3` ve `5×6×4`) inşa edilen iki izabe ocağının ikisinin de aktive olup `VolumeScalingCurve` uyarınca farklı kapasite üretmesi; duvardan 1 blok kırıldığında yapının anında deaktive olması.

---

### Faz M5 — Canlı/Binek (`Alt Paket 3`) ve Korumalı Efekt/Betik (`Alt Paket 4`) Kartları

- **Referanslar:** `DOK 3` §2.5 & §2.7 (Spore soketleri + MoonSharp/Roslyn Sandbox).
- **Hedef:** Modların yeni canlı/binek arketipleri (`StudioBoneSocket` → `MountSeatRider`, bacak/kanat kemik soketleri) ve korumalı fizik/alan/etki kancaları (`IPhysicsOverrideHook`) tanımlayabilmesi.
- **Somut Dosyalar ve Değişiklikler:**
  1. `Assets/_Stratocraft/CreaturesAI/Modding/ModularCreatureBlueprint.cs`: `PhysicalProductCard` + `StudioPrimitivePart` + `StudioBoneSocket` verisinden prosedürel iskelet yürüyüş/binicilik (`MountSeatRider`) bağlayıcısı (`Alt Paket 3` temeli).
  2. `Assets/_Stratocraft/Core/Modding/SandboxedScriptHost.cs`: MoonSharp Lua (ve/veya beyaz listeli ifade motoru) yürütücüsü:
     - `SandboxedScriptQuota` (`2048` komut, `150 us` tavanı, `3` ardışık hatada mod karantinası).
     - `System.IO`, `System.Net`, `Reflection`, `Thread` erişimi %100 kapalı.
     - `PhysicsHookContext` struct tamponu ile sıfır yönetilen tahsis (`0 B/frame`).
  3. `Assets/_Stratocraft/Physics/Modding/EffectPhysicsOverrideBridge.cs`: `Alt Paket 4` alan ve durum etkilerinin (`GravityScale`, `DragMultiplier`, termal/elektrik/patlama darbeleri) simülasyona uygulanması.
- **Faz Kapısı:** Sonsuz döngü içeren bozuk bir mod betiğinin (`while true do end`) `150 us` / `2048` komut kotasında güvenli kesilmesi, ana oyunu dondurmaması ve karantinaya alınması.

---

### Faz M6 — Mod Paketleme, Listen-Server Manifest Senkronizasyonu ve Tombstone Kalıcılığı

- **Referanslar:** `DOK 1`, `DOK 3` §2.6 (Luanti/Garry's Mod + Tombstone).
- **Hedef:** Tek oyunculu/çok oyunculu dünyalarda modların güvenli paketlenmesi, ağda hash ile doğrulanması ve mod kaldırıldığında dünyaların bozulmaması.
- **Somut Dosyalar ve Değişiklikler:**
  1. `Assets/_Stratocraft/Core/Modding/ModPackageManifest.cs`: `.scmod` paket yapısı (`manifest.json`, `cards/*.json`, `models/*.scmesh`, `scripts/*.lua`), SHA-256 içerik özeti ve bağımlılık grafı.
  2. `Assets/_Stratocraft/Networking/Modding/ModHandshakeSyncHandler.cs`: Listen-Server bağlantısında sunucu→istemci `ModPackageManifest[]` el sıkışması, eksik/uyumsuz modlar için sunucu paket aktarımı veya net red kodu (`ErrorCodes`).
  3. `Assets/_Stratocraft/Core/Persistence/ModTombstoneRecord.cs` & `RegionFileStore` entegrasyonu: Eksik `ModContentId` taşıyan blok/eşya/yapı kayıtlarını silmek yerine `ModTombstoneRecord` (son bilinen fiziksel kutu boyutu, kütle ve yer tutucu materyal) olarak muhafaza edip mod geri geldiğinde %100 geri yüklemek.
- **Faz Kapısı:** Bir mod eklenip dünyaya nesne konduktan sonra mod kaldırılıp dünya yeniden açıldığında çökme olmaması (`Tombstone` aktif), mod geri yüklendiğinde nesnenin özgün `PhysicalProductCard` kimliği ve şekliyle dirilmesi.

---

## 5. Kabul ve Doğrulama Test Matrisi (`T-M01..T-M18`)

Her faz, aşağıdaki deterministik birim/entegrasyon testleri ve canlı PlayMode doğrulaması geçilmeden kapatılamaz:

| Test ID | Faz | Senaryo / Doğrulanan Kural | Beklenen Sonuç & Metrik |
| :--- | :--- | :--- | :--- |
| **T-M01** | `M1` | `ModContentId` deterministik FNV-1a karması ve normalizasyonu | Büyük/küçük harf duyarsız, `ContentHash32 != 0`, çakışmasız kimlik |
| **T-M02** | `M1` | "Vanilla is the First Mod" — tüm çekirdek `PhysicalItemArchetype` kayıtlarının yüklenmesi | `0` eksik çekirdek kart, `StackableItemSlot` (`16 B`) ile 1:1 eşleşme |
| **T-M03** | `M1` | İki modun ters sırada yüklenmesi durumunda `CompiledProductRecord` determinizmi | Sıralı derleme sonrası bit-özdeş `ContentHash32` ve sabit alan değerleri |
| **T-M04** | `M1` | `CompiledProductRecord` bellek düzeni ve runtime okuma tahsis kontrolü | `0 B/frame` GC Alloc (10.000 ardışık sorguda `GC.GetAllocatedBytesForCurrentThread() == 0`) |
| **T-M05** | `M2` | `CompoundColliderShape` primitiflerinden CoM & Eylemsizlik hesabı | Analitik kutu/kapsül/küre sonuçlarıyla `< %0.1` sapma |
| **T-M06** | `M2` | Alt Paket 1 sabitleme: `NailOrPinAnchor` soketli mod nesnesinin duvara çivilenmesi | Nesne `9.81 m/s²` altında düşmez, yük taşır, çivi sökülünce düşer |
| **T-M07** | `M2` | `GravityScale = 0.25f` ve `BuoyancyRatio = 1.6f` kartlı nesne testi | Suda yüzer, havada `0.25g` ivmeyle düşer, `0` betik çağrısı |
| **T-M08** | `M3` | `[F8]` Stüdyo primitif birleştirme (`Box+Cylinder+Socket`) → Mesh & Collider üretimi | Yerde == Elde == Çantada özdeş mesh, `Color32` vertex formatı geçerli |
| **T-M09** | `M3` | Harici `.glb` içe aktarım + `GlbColor32LutBaker` VRAM denetimi | `0` yeni `Texture2D`, toplam doku VRAM `< 16.0 MB` kalır |
| **T-M10** | `M3` | Stüdyo Canlı Fizik Test Tezgâhı (`Drop / Slope / Water / Grip`) | `15.0 ms` kare bütçesi içinde kesintisiz simülasyon |
| **T-M11** | `M4` | `TopologicalMultiblockRule`: farklı boyutlarda iki izabe ocağı doğrulaması | Her iki boyut geçerli, `VolumeScalingCurve` büyük ocakta orantılı yüksek kapasite verir |
| **T-M12** | `M4` | Topolojik yapıdan 1 kabuk bloğu kırılması (`Leak` testi) | `<= 1` tik içinde deaktive olur ve `LeakPointWorld` koordinatını bildirir |
| **T-M13** | `M4` | `MaxBfsVisitBudget` taşma koruması (açık dünyaya sızan dev sahte oda) | Bütçe (`4096`) dolunca `0` donma ile temiz ret döner |
| **T-M14** | `M5` | `ModularCreatureBlueprint`: `MountSeatRider` soketli özel binek | Oyuncu sokete oturur, binek `CompoundCollider` ile araziyi aşar |
| **T-M15** | `M5` | `SandboxedScriptQuota` sonsuz döngü testi (`while true`) | `<= 150 us` / `2048` komutta kesilir, `3` hatada mod karantinaya alınır |
| **T-M16** | `M5` | Sandbox güvenlik sınırı (`System.IO.File` / Reflection çağrısı) | Derleme/yükleme anında reddedilir (`SecurityViolation`) |
| **T-M17** | `M6` | Listen-Server mod manifest el sıkışması (uyumlu ve uyumsuz istemci) | Uyumlu istemci geçer; uyumsuz istemci eksik/farklı SHA-256 mod listesiyle reddedilir/senkronlanır |
| **T-M18** | `M6` | Mod kaldırma → `ModTombstoneRecord` → mod geri yükleme kalıcılık döngüsü | Çökme `0`, kayıt kaybı `0`, mod geri gelince varlık eksiksiz dirilir |
| **T-M19** | `M3` | `CompiledRecipeRecord` ile mod eşyasına `[I]` Bez / Tezgâh Crafting yolu eklenmesi | İstasyon eşyayı üretir ve tarif `[B]` Tarif Kitabı Sekme 4'te otomatik görünür |
| **T-M20** | `M3` | Mod plan şablonu (`ArchitecturalBlueprintCard`) + yeni mod yapı taşı ile planı tamamlama | `[B]`/`[N]`'de yeni plan seçilip serilir; mod bloğu sabitlenince plan düğümü `IsFulfilled = true` döner |

---

## 6. Faz Kapanış ve Kalite Kapısı Protokolü

Her fazın (`M1..M6`) kapanışında proje çalışma kuralları gereği şu doğrulamalar sırasıyla çalıştırılır ve sonuçlar `docs/test-raporlari/` altına kaydedilir:

1. **`.NET 10` Çekirdek ve Modlama Test Paketi:**
   ```powershell
   dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj -c Release
   ```
   Beklenti: Mevcut tüm çekirdek testler + ilgili fazın `T-M*` testleri `%100 PASS`, `0 Warning / 0 Error`.
2. **Merkezi Kalite Kapısı (`scripts/quality-gate.ps1`):**
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/quality-gate.ps1 -Phase <N>
   ```
   - `Unity 6` `recompile --strict` (`0 Error / 0 Warning`),
   - EditMode & PlayMode doğrulaması,
   - Kaplama VRAM `< 16.0 MB`, Oyun RAM `< 2.500 MB`, GC Alloc `0 B/kare` bütçe kontrolü,
   - `DURUM_VE_DEVIR.md` ve ilgili `docs/test-raporlari/` raporunun güncellenmesi.
