#nullable enable
using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Stratocraft.Core.Logging;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Faz U5 (DOK1 İP-6, DOK4 §6): 3 fiziksel montaj tezgâhı yolu.
    /// </summary>
    public enum AssemblyBenchKind : byte
    {
        CarpentryAssemblyBench = 0,
        BlacksmithWeldingBench = 1,
        OnSiteBlueprintAssembly = 2
    }

    /// <summary>
    /// Faz U5: Montaj tezgâhına dizilebilen fiziksel alt parça sınıfı.
    /// </summary>
    public enum AssemblyPartKind : byte
    {
        None = 0,
        WoodBoard = 1,
        RoundWoodSegment = 2,
        SteelPlateOrBar = 3,
        GlassPaneInsert = 4,
        HardwareHingeOrBolt = 5
    }

    /// <summary>
    /// Faz U5: Fiziksel bağlantı elemanı türü (0-metal ahşap kaveladan sıcak kaynağa).
    /// </summary>
    public enum AssemblyFastenerKind : byte
    {
        None = 0,
        WoodenDowelPeg = 1,
        WroughtIronNail = 2,
        IronRivet = 3,
        ForgeHotWeld = 4
    }

    /// <summary>
    /// Faz U5: Parçanın bileşik gövde içindeki yapısal rolü (Z-kuşak sarkma önleme vb. için).
    /// </summary>
    public enum AssemblyStructuralRole : byte
    {
        VerticalLeafPlank = 0,
        HorizontalLedgeBatten = 1,
        DiagonalZBrace = 2,
        FrameStileOrRail = 3,
        WindowOrGrilleInsert = 4,
        HardwareAttachment = 5
    }

    /// <summary>
    /// Faz U5 (U6-4): Tabla sınırlarından taşma uyarı durumu.
    /// </summary>
    public enum BenchPlacementWarning : byte
    {
        None = 0,
        TableOverflowNeedsExtensionOrOnSite = 1
    }

    /// <summary>
    /// Faz U5: Montaj tezgâhı üzerindeki tek bir fiziksel alt parça yuvası (0-GC blittable-uyumlu değer tipi).
    /// Karışık ağaç türlerini (ör. 2× Meşe + 2× Çam) ve karışık malzemeleri (çelik + cam + ahşap) birebir korur.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct AssemblyPartSlot
    {
        public bool IsOccupied;
        public AssemblyPartKind PartKind;
        public TimberWoodSpecies WoodSpecies;
        public byte MaterialId;
        public AssemblyStructuralRole Role;
        public AssemblyFastenerKind AppliedFastenerKind;
        public bool IsBrokenGlass;

        public Vector3 LocalCenterM;
        public Vector3 DimensionsM; // X=Width, Y=Height/Length, Z=Thickness
        public Quaternion LocalRotation;

        public float Moisture01;
        public float MassKg;
        public float MetalTempC;

        public int RequiredFasteners;
        public int CompletedFasteners;
        public float CurrentHoldProgressSec;

        public readonly bool IsFullyFastened => IsOccupied && CompletedFasteners >= Math.Max(1, RequiredFasteners);

        public static AssemblyPartSlot CreateWoodBoard(
            TimberWoodSpecies species,
            byte materialId,
            AssemblyStructuralRole role,
            Vector3 localCenterM,
            Vector3 dimensionsM,
            int requiredFasteners = 2,
            float moisture01 = 0.12f,
            Quaternion? localRotation = null)
        {
            float mass = CompositeAssemblyBenchCore.ComputePartMassKg(
                AssemblyPartKind.WoodBoard,
                species,
                dimensionsM,
                moisture01);

            return new AssemblyPartSlot
            {
                IsOccupied = true,
                PartKind = AssemblyPartKind.WoodBoard,
                WoodSpecies = species,
                MaterialId = materialId,
                Role = role,
                AppliedFastenerKind = AssemblyFastenerKind.None,
                IsBrokenGlass = false,
                LocalCenterM = localCenterM,
                DimensionsM = dimensionsM,
                LocalRotation = localRotation ?? Quaternion.Identity,
                Moisture01 = Math.Clamp(moisture01, 0f, 1f),
                MassKg = mass,
                MetalTempC = 20f,
                RequiredFasteners = Math.Clamp(requiredFasteners, 1, CompositeAssemblyBenchCore.MaxFastenersPerPart),
                CompletedFasteners = 0,
                CurrentHoldProgressSec = 0f
            };
        }

        public static AssemblyPartSlot CreateSteelPart(
            byte materialId,
            AssemblyStructuralRole role,
            Vector3 localCenterM,
            Vector3 dimensionsM,
            int requiredFasteners = 3,
            float metalTempC = 950f,
            float explicitMassKg = 0f,
            Quaternion? localRotation = null)
        {
            float mass = explicitMassKg > 0f
                ? explicitMassKg
                : CompositeAssemblyBenchCore.ComputePartMassKg(
                    AssemblyPartKind.SteelPlateOrBar,
                    TimberWoodSpecies.Oak,
                    dimensionsM,
                    0f);

            return new AssemblyPartSlot
            {
                IsOccupied = true,
                PartKind = AssemblyPartKind.SteelPlateOrBar,
                WoodSpecies = TimberWoodSpecies.Oak,
                MaterialId = materialId,
                Role = role,
                AppliedFastenerKind = AssemblyFastenerKind.None,
                IsBrokenGlass = false,
                LocalCenterM = localCenterM,
                DimensionsM = dimensionsM,
                LocalRotation = localRotation ?? Quaternion.Identity,
                Moisture01 = 0f,
                MassKg = mass,
                MetalTempC = metalTempC,
                RequiredFasteners = Math.Clamp(requiredFasteners, 1, CompositeAssemblyBenchCore.MaxFastenersPerPart),
                CompletedFasteners = 0,
                CurrentHoldProgressSec = 0f
            };
        }

        public static AssemblyPartSlot CreateGlassInsert(
            byte materialId,
            Vector3 localCenterM,
            Vector3 dimensionsM,
            int requiredFasteners = 2)
        {
            float mass = CompositeAssemblyBenchCore.ComputePartMassKg(
                AssemblyPartKind.GlassPaneInsert,
                TimberWoodSpecies.Oak,
                dimensionsM,
                0f);

            return new AssemblyPartSlot
            {
                IsOccupied = true,
                PartKind = AssemblyPartKind.GlassPaneInsert,
                WoodSpecies = TimberWoodSpecies.Oak,
                MaterialId = materialId,
                Role = AssemblyStructuralRole.WindowOrGrilleInsert,
                AppliedFastenerKind = AssemblyFastenerKind.None,
                IsBrokenGlass = false,
                LocalCenterM = localCenterM,
                DimensionsM = dimensionsM,
                LocalRotation = Quaternion.Identity,
                Moisture01 = 0f,
                MassKg = mass,
                MetalTempC = 20f,
                RequiredFasteners = Math.Clamp(requiredFasteners, 1, CompositeAssemblyBenchCore.MaxFastenersPerPart),
                CompletedFasteners = 0,
                CurrentHoldProgressSec = 0f
            };
        }
    }

    /// <summary>
    /// Parça yerleştirme sonucu ve tabla taşma uyarısı (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct AddPartOutcome
    {
        public readonly bool Succeeded;
        public readonly int SlotIndex;
        public readonly BenchPlacementWarning Warning;
        public readonly float CurrentSpanLengthM;
        public readonly float CurrentSpanWidthM;

        public bool HasOverflowWarning => Warning != BenchPlacementWarning.None;

        public AddPartOutcome(
            bool succeeded,
            int slotIndex,
            BenchPlacementWarning warning,
            float currentSpanLengthM,
            float currentSpanWidthM)
        {
            Succeeded = succeeded;
            SlotIndex = slotIndex;
            Warning = warning;
            CurrentSpanLengthM = currentSpanLengthM;
            CurrentSpanWidthM = currentSpanWidthM;
        }
    }

    /// <summary>
    /// `[K]` levyeli çekiç ile tekil parça söküm sonucu (U6-7: demir çiviler BentIronNail olarak çıkar).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct PryRemovalResult
    {
        public readonly bool Succeeded;
        public readonly int BentIronNailCount;
        public readonly int SplinteredWoodenPegCount;
        public readonly int ScrapRivetMetalCount;

        public PryRemovalResult(
            bool succeeded,
            int bentIronNailCount,
            int splinteredWoodenPegCount,
            int scrapRivetMetalCount)
        {
            Succeeded = succeeded;
            BentIronNailCount = bentIronNailCount;
            SplinteredWoodenPegCount = splinteredWoodenPegCount;
            ScrapRivetMetalCount = scrapRivetMetalCount;
        }
    }

    /// <summary>
    /// Save/Load v5 için yarım montaj tezgâhı üstbilgisi (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct BenchHeaderState
    {
        public uint BenchId;
        public AssemblyBenchKind BenchKind;
        public bool HasExtensionRail;
        public ushort TemplateId;
        public int OccupiedCount;
    }

    /// <summary>
    /// Faz U5 -&gt; Faz U6 çıktısı: Tamamlanmış bileşik fiziksel nesne / kapı kanadı (toplam kütle M, CoM ve menteşe ekseni I_y).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct FinalizedCompositeObject
    {
        public readonly uint AssemblyId;
        public readonly int PartCount;
        public readonly float TotalMassKg;
        public readonly Vector3 CenterOfMassLocalM;
        public readonly float HorizontalLeverArmM;
        public readonly float InertiaYKgM2;
        public readonly Vector3 BoundsMinLocalM;
        public readonly Vector3 BoundsMaxLocalM;
        public readonly bool HasZBrace;
        public readonly bool HasGlassSubPart;
        public readonly float GlassMassKg;
        public readonly Vector3 GlassCenterLocalM;
        public readonly bool HasSteelParts;
        public readonly uint MixedWoodSpeciesMask;
        public readonly float EffectiveShearStrengthMultiplier;

        public FinalizedCompositeObject(
            uint assemblyId,
            int partCount,
            float totalMassKg,
            Vector3 centerOfMassLocalM,
            float horizontalLeverArmM,
            float inertiaYKgM2,
            Vector3 boundsMinLocalM,
            Vector3 boundsMaxLocalM,
            bool hasZBrace,
            bool hasGlassSubPart,
            float glassMassKg,
            Vector3 glassCenterLocalM,
            bool hasSteelParts,
            uint mixedWoodSpeciesMask,
            float effectiveShearStrengthMultiplier)
        {
            AssemblyId = assemblyId;
            PartCount = partCount;
            TotalMassKg = totalMassKg;
            CenterOfMassLocalM = centerOfMassLocalM;
            HorizontalLeverArmM = horizontalLeverArmM;
            InertiaYKgM2 = inertiaYKgM2;
            BoundsMinLocalM = boundsMinLocalM;
            BoundsMaxLocalM = boundsMaxLocalM;
            HasZBrace = hasZBrace;
            HasGlassSubPart = hasGlassSubPart;
            GlassMassKg = glassMassKg;
            GlassCenterLocalM = glassCenterLocalM;
            HasSteelParts = hasSteelParts;
            MixedWoodSpeciesMask = mixedWoodSpeciesMask;
            EffectiveShearStrengthMultiplier = effectiveShearStrengthMultiplier;
        }
    }

    /// <summary>
    /// Faz U5: Saf C# fiziksel montaj hesapları ve malzeme yoğunluk sabitleri.
    /// </summary>
    public static class CompositeAssemblyBenchCore
    {
        public const string LogTag = "[U5-BENCH]";

        public const int MaxPartsPerBench = 32;
        public const int MaxFastenersPerPart = 8;

        public const float CarpentryTableLengthM = 2.20f;
        public const float CarpentryTableExtendedLengthM = 3.20f;
        public const float CarpentryTableWidthM = 1.10f;

        public const float BlacksmithTableLengthM = 2.40f;
        public const float BlacksmithTableExtendedLengthM = 3.40f;
        public const float BlacksmithTableWidthM = 1.20f;

        public const float OnSiteBlueprintMaxSpanM = 16.0f;

        public const float SecondsPerFastenerHold = 0.35f;
        public const float WoodenPegShearMultiplier = 0.75f;
        public const float IronNailShearMultiplier = 1.00f;
        public const float IronRivetShearMultiplier = 1.25f;
        public const float HotWeldShearMultiplier = 1.45f;

        public const float SteelDensityKgPerM3 = 7850.0f;
        public const float GlassDensityKgPerM3 = 2500.0f;
        public const float IronHardwareDensityKgPerM3 = 7200.0f;
        public const float MinHotWeldTempC = 900.0f;

        /// <summary>
        /// Parça hacmi ve gerçek ağaç türü / metal / cam yoğunluğundan kütleyi (kg) hesaplar (0-GC).
        /// </summary>
        public static float ComputePartMassKg(
            AssemblyPartKind kind,
            TimberWoodSpecies woodSpecies,
            Vector3 dimensionsM,
            float moisture01 = 0.12f)
        {
            float wx = MathF.Max(0.005f, dimensionsM.X);
            float hy = MathF.Max(0.005f, dimensionsM.Y);
            float tz = MathF.Max(0.002f, dimensionsM.Z);
            float volumeM3 = wx * hy * tz;

            switch (kind)
            {
                case AssemblyPartKind.WoodBoard:
                case AssemblyPartKind.RoundWoodSegment:
                {
                    if (kind == AssemblyPartKind.RoundWoodSegment)
                    {
                        float d = 0.5f * (wx + tz);
                        volumeM3 = MathF.PI * (0.5f * d) * (0.5f * d) * hy;
                    }
                    WoodSpeciesSpec spec = WoodSpeciesPhysicsLut.Get(woodSpecies);
                    float m01 = Math.Clamp(moisture01, 0f, 1f);
                    float density = spec.DryDensityKgPerM3 + (spec.GreenDensityKgPerM3 - spec.DryDensityKgPerM3) * m01;
                    return MathF.Max(0.05f, volumeM3 * density);
                }
                case AssemblyPartKind.SteelPlateOrBar:
                    return MathF.Max(0.10f, volumeM3 * SteelDensityKgPerM3);
                case AssemblyPartKind.GlassPaneInsert:
                    return MathF.Max(0.05f, volumeM3 * GlassDensityKgPerM3);
                case AssemblyPartKind.HardwareHingeOrBolt:
                    return MathF.Max(0.05f, volumeM3 * IronHardwareDensityKgPerM3);
                default:
                    return 0.10f;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetFastenerShearMultiplier(AssemblyFastenerKind fastenerKind) => fastenerKind switch
        {
            AssemblyFastenerKind.WoodenDowelPeg => WoodenPegShearMultiplier,
            AssemblyFastenerKind.WroughtIronNail => IronNailShearMultiplier,
            AssemblyFastenerKind.IronRivet => IronRivetShearMultiplier,
            AssemblyFastenerKind.ForgeHotWeld => HotWeldShearMultiplier,
            _ => 0f
        };

        /// <summary>
        /// Bağlantı elemanının parça ve tezgâh türüyle fiziksel uyumluluğunu denetler (U6-6).
        /// Ahşap kavela masif çelik levhayı delemez; sıcak kaynak yalnızca &gt; 900 °C metalde ve demirci/şantiye tezgâhında çalışır.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFastenerCompatibleWithPart(
            AssemblyBenchKind benchKind,
            in AssemblyPartSlot part,
            AssemblyFastenerKind fastenerKind)
        {
            if (!part.IsOccupied || fastenerKind == AssemblyFastenerKind.None)
                return false;

            if (part.PartKind == AssemblyPartKind.SteelPlateOrBar)
            {
                if (fastenerKind == AssemblyFastenerKind.WoodenDowelPeg || fastenerKind == AssemblyFastenerKind.WroughtIronNail)
                    return false;
                if (fastenerKind == AssemblyFastenerKind.ForgeHotWeld)
                    return benchKind != AssemblyBenchKind.CarpentryAssemblyBench && part.MetalTempC > MinHotWeldTempC;
                return fastenerKind == AssemblyFastenerKind.IronRivet;
            }

            if (fastenerKind == AssemblyFastenerKind.ForgeHotWeld)
                return false; // Ahşap/cam sıcak kaynaklanamaz

            return true;
        }
    }

    /// <summary>
    /// Faz U5 (DOK1 İP-6, DOK4 §6 &amp; §8.3): Sabit boyutlu 0-GC parça dizili fiziksel montaj tezgâhı.
    /// - Marangozluk (`2.20×1.10 m`, uzatma kızağıyla `3.20×1.10 m`), Demirci/Kaynak ve Yerinde Şablon montajı,
    /// - Karışık ağaç türleri ve malzemeler,
    /// - Basılı tut-çak (`~0.35 sn/bağ`), `[K]` tekil söküm (`BentIronNail`),
    /// - Çok oyunculu `Interlocked.CompareExchange` (CAS) atomik çivi/perçin kilidi (sıfır çifte tüketim!),
    /// - Save/Load v5 yarım montaj kalıcılığı ve `FinalizeIntoCompositeObject` ($M$, $\vec{r}_{\text{cm}}$, $I_y$).
    /// </summary>
    public sealed class CompositeAssemblyBench
    {
        private const int FastenerStateUnclaimed = 0;
        private const int FastenerStateCommitted = -1;

        private readonly AssemblyPartSlot[] _slots;
        private readonly int[] _fastenerPointStates;
        private uint _benchId;
        private uint _nextFinalizedId;
        private AssemblyBenchKind _benchKind;
        private bool _hasExtensionRail;
        private ushort _templateId;

        public uint BenchId => _benchId;
        public AssemblyBenchKind BenchKind => _benchKind;
        public bool HasExtensionRail => _hasExtensionRail;
        public ushort TemplateId => _templateId;
        public int Capacity => _slots.Length;

        public float EffectiveTableLengthM => _benchKind switch
        {
            AssemblyBenchKind.CarpentryAssemblyBench => _hasExtensionRail
                ? CompositeAssemblyBenchCore.CarpentryTableExtendedLengthM
                : CompositeAssemblyBenchCore.CarpentryTableLengthM,
            AssemblyBenchKind.BlacksmithWeldingBench => _hasExtensionRail
                ? CompositeAssemblyBenchCore.BlacksmithTableExtendedLengthM
                : CompositeAssemblyBenchCore.BlacksmithTableLengthM,
            _ => CompositeAssemblyBenchCore.OnSiteBlueprintMaxSpanM
        };

        public float EffectiveTableWidthM => _benchKind switch
        {
            AssemblyBenchKind.CarpentryAssemblyBench => CompositeAssemblyBenchCore.CarpentryTableWidthM,
            AssemblyBenchKind.BlacksmithWeldingBench => CompositeAssemblyBenchCore.BlacksmithTableWidthM,
            _ => CompositeAssemblyBenchCore.OnSiteBlueprintMaxSpanM
        };

        public CompositeAssemblyBench(
            uint benchId,
            AssemblyBenchKind benchKind,
            bool hasExtensionRail = false,
            int maxPartSlots = CompositeAssemblyBenchCore.MaxPartsPerBench)
        {
            int cap = Math.Clamp(maxPartSlots, 4, CompositeAssemblyBenchCore.MaxPartsPerBench);
            _benchId = benchId;
            _nextFinalizedId = benchId * 1000u + 1u;
            _benchKind = benchKind;
            _hasExtensionRail = hasExtensionRail;
            _slots = new AssemblyPartSlot[cap];
            _fastenerPointStates = new int[cap * CompositeAssemblyBenchCore.MaxFastenersPerPart];
        }

        public void SetExtensionRail(bool attached)
        {
            _hasExtensionRail = attached;
        }

        public void SetTemplateId(ushort templateId)
        {
            _templateId = templateId;
        }

        public int OccupiedPartCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (_slots[i].IsOccupied)
                        c++;
                }
                return c;
            }
        }

        public ref readonly AssemblyPartSlot GetSlotRef(int slotIndex)
        {
            return ref _slots[slotIndex];
        }

        /// <summary>
        /// Tezgâha yeni fiziksel parça ekler. Nesne boyutları tabla sınırlarını aşarsa taşma uyarısı üretir (U6-4).
        /// </summary>
        public AddPartOutcome TryAddPart(in AssemblyPartSlot part, bool emitLog = false)
        {
            if (!part.IsOccupied || part.PartKind == AssemblyPartKind.None)
                return new AddPartOutcome(false, -1, BenchPlacementWarning.None, 0f, 0f);

            int freeIdx = -1;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].IsOccupied)
                {
                    freeIdx = i;
                    break;
                }
            }

            if (freeIdx < 0)
                return new AddPartOutcome(false, -1, BenchPlacementWarning.None, 0f, 0f);

            AssemblyPartSlot sanitized = part;
            sanitized.RequiredFasteners = Math.Clamp(part.RequiredFasteners, 1, CompositeAssemblyBenchCore.MaxFastenersPerPart);
            sanitized.CompletedFasteners = Math.Clamp(part.CompletedFasteners, 0, sanitized.RequiredFasteners);
            if (sanitized.LocalRotation.LengthSquared() <= 1e-8f)
                sanitized.LocalRotation = Quaternion.Identity;
            if (sanitized.MassKg <= 0f)
            {
                sanitized.MassKg = CompositeAssemblyBenchCore.ComputePartMassKg(
                    sanitized.PartKind,
                    sanitized.WoodSpecies,
                    sanitized.DimensionsM,
                    sanitized.Moisture01);
            }

            _slots[freeIdx] = sanitized;
            ResetFastenerStatesForSlot(freeIdx, sanitized.CompletedFasteners);

            EvaluateBoundsOverflow(out float spanLengthM, out float spanWidthM, out bool hasOverflow);
            BenchPlacementWarning warn = hasOverflow
                ? BenchPlacementWarning.TableOverflowNeedsExtensionOrOnSite
                : BenchPlacementWarning.None;

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    CompositeAssemblyBenchCore.LogTag,
                    nameof(TryAddPart),
                    $"benchId={_benchId} op=AddPart slot={freeIdx} kind={sanitized.PartKind} species={sanitized.WoodSpecies} massKg={sanitized.MassKg:F2} overflow={hasOverflow}");
            }

            return new AddPartOutcome(true, freeIdx, warn, spanLengthM, spanWidthM);
        }

        /// <summary>
        /// Tezgâh üzerindeki parçaların toplam yayılımının tabla sınırlarını aşıp aşmadığını hesaplar (0-GC).
        /// Tabla yüzeyinde en uzun yatay/boy ekseni tabla boyuyla, diğer eksen tabla eniyle karşılaştırılır.
        /// </summary>
        public void EvaluateBoundsOverflow(out float spanLengthM, out float spanWidthM, out bool hasOverflow)
        {
            Vector3 minB = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxB = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            int count = 0;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].IsOccupied)
                    continue;

                ComputePartLocalAabb(in _slots[i], out Vector3 pMin, out Vector3 pMax);
                minB = Vector3.Min(minB, pMin);
                maxB = Vector3.Max(maxB, pMax);
                count++;
            }

            if (count == 0)
            {
                spanLengthM = 0f;
                spanWidthM = 0f;
                hasOverflow = false;
                return;
            }

            Vector3 size = maxB - minB;
            // Yatık tablada kapı boyu (Y) tabla boyuna, kapı genişliği (X) tabla enine yatırılır
            float majorPlanar = MathF.Max(size.X, size.Y);
            float minorPlanar = MathF.Min(size.X, size.Y);

            spanLengthM = majorPlanar;
            spanWidthM = minorPlanar;

            if (_benchKind == AssemblyBenchKind.OnSiteBlueprintAssembly)
            {
                hasOverflow = spanLengthM > EffectiveTableLengthM + 1e-3f || spanWidthM > EffectiveTableWidthM + 1e-3f;
                return;
            }

            hasOverflow = spanLengthM > EffectiveTableLengthM + 1e-3f || spanWidthM > EffectiveTableWidthM + 1e-3f;
        }

        /// <summary>
        /// Çok oyunculu sunucu-otoriter atomik bağlantı kilidi (Interlocked.CompareExchange CAS).
        /// İki oyuncu aynı anda aynı çivi/perçin noktasına vurduğunda YALNIZCA BİRİ başarılı olur; çifte tüketim = 0!
        /// </summary>
        public bool TryCommitFastenerPointCAS(
            int slotIndex,
            int fastenerPointIndex,
            int playerNetId,
            AssemblyFastenerKind fastenerKind)
        {
            if ((uint)slotIndex >= (uint)_slots.Length)
                return false;

            ref AssemblyPartSlot slot = ref _slots[slotIndex];
            if (!slot.IsOccupied)
                return false;

            int req = Math.Clamp(slot.RequiredFasteners, 1, CompositeAssemblyBenchCore.MaxFastenersPerPart);
            if ((uint)fastenerPointIndex >= (uint)req)
                return false;

            if (!CompositeAssemblyBenchCore.IsFastenerCompatibleWithPart(_benchKind, in slot, fastenerKind))
                return false;

            int flatIdx = slotIndex * CompositeAssemblyBenchCore.MaxFastenersPerPart + fastenerPointIndex;

            // Yalnızca Unclaimed (0) veya aynı oyuncunun ön-rezervasyonundan Committed (-1) durumuna atomik geçiş
            int prev = Interlocked.CompareExchange(
                ref _fastenerPointStates[flatIdx],
                FastenerStateCommitted,
                FastenerStateUnclaimed);

            if (prev != FastenerStateUnclaimed)
            {
                if (playerNetId <= 0)
                    return false;

                int prevOwned = Interlocked.CompareExchange(
                    ref _fastenerPointStates[flatIdx],
                    FastenerStateCommitted,
                    playerNetId);
                if (prevOwned != playerNetId)
                    return false;
            }

            if (slot.AppliedFastenerKind == AssemblyFastenerKind.None ||
                CompositeAssemblyBenchCore.GetFastenerShearMultiplier(fastenerKind) <
                CompositeAssemblyBenchCore.GetFastenerShearMultiplier(slot.AppliedFastenerKind))
            {
                slot.AppliedFastenerKind = fastenerKind;
            }

            Interlocked.Increment(ref slot.CompletedFasteners);
            return true;
        }

        /// <summary>
        /// Verilen parçadaki sıradaki boş bağlantı noktasını atomik CAS ile tek adımda sabitler.
        /// </summary>
        public bool TryCommitNextFastenerAtomic(
            int slotIndex,
            int playerNetId,
            AssemblyFastenerKind fastenerKind,
            out int committedFastenerPointIndex)
        {
            committedFastenerPointIndex = -1;
            if ((uint)slotIndex >= (uint)_slots.Length)
                return false;

            ref AssemblyPartSlot slot = ref _slots[slotIndex];
            if (!slot.IsOccupied)
                return false;

            int req = Math.Clamp(slot.RequiredFasteners, 1, CompositeAssemblyBenchCore.MaxFastenersPerPart);
            for (int f = 0; f < req; f++)
            {
                if (TryCommitFastenerPointCAS(slotIndex, f, playerNetId, fastenerKind))
                {
                    committedFastenerPointIndex = f;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Basılı tut-çak kolaylığı (~0.35 sn/bağlantı): Oyuncu `[LMB]` basılı tutarken sıradaki boş çivi/kavela/perçin
        /// noktalarını ritmik olarak otomatik sabitler (0-GC, CAS korumalı).
        /// </summary>
        public bool TryStepHoldToFasten(
            int slotIndex,
            int playerNetId,
            AssemblyFastenerKind fastenerKind,
            float holdDtSeconds,
            bool hasHammerOrWelderTool,
            out int newlyFastenedCount,
            out bool partFullyFastened,
            bool emitLog = false)
        {
            newlyFastenedCount = 0;
            partFullyFastened = false;

            if (!hasHammerOrWelderTool || holdDtSeconds <= 0f || (uint)slotIndex >= (uint)_slots.Length)
                return false;

            ref AssemblyPartSlot slot = ref _slots[slotIndex];
            if (!slot.IsOccupied || !CompositeAssemblyBenchCore.IsFastenerCompatibleWithPart(_benchKind, in slot, fastenerKind))
                return false;

            if (slot.IsFullyFastened)
            {
                partFullyFastened = true;
                return false;
            }

            slot.CurrentHoldProgressSec += holdDtSeconds;
            while (slot.CurrentHoldProgressSec + 1e-6f >= CompositeAssemblyBenchCore.SecondsPerFastenerHold && !slot.IsFullyFastened)
            {
                slot.CurrentHoldProgressSec -= CompositeAssemblyBenchCore.SecondsPerFastenerHold;
                if (TryCommitNextFastenerAtomic(slotIndex, playerNetId, fastenerKind, out _))
                {
                    newlyFastenedCount++;
                }
                else
                {
                    slot.CurrentHoldProgressSec = 0f;
                    break;
                }
            }

            if (slot.IsFullyFastened)
            {
                slot.CurrentHoldProgressSec = 0f;
                partFullyFastened = true;
            }

            if (emitLog && newlyFastenedCount > 0 && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    CompositeAssemblyBenchCore.LogTag,
                    nameof(TryStepHoldToFasten),
                    $"benchId={_benchId} op=Fasten slot={slotIndex} added={newlyFastenedCount} done={slot.CompletedFasteners}/{slot.RequiredFasteners}");
            }

            return newlyFastenedCount > 0 || slot.CurrentHoldProgressSec > 0f;
        }

        /// <summary>
        /// `[K]` (sökme / levyeli çekiç) ile yalnızca seçilen parçayı söker; diğer parçalar bozulmaz.
        /// Çakılmış demir çiviler `BentIronNail` olarak geri kazanılır (U6-7).
        /// </summary>
        public bool TryRemovePartWithPry(
            int slotIndex,
            out AssemblyPartSlot removedPart,
            out PryRemovalResult salvage,
            bool emitLog = false)
        {
            if ((uint)slotIndex >= (uint)_slots.Length || !_slots[slotIndex].IsOccupied)
            {
                removedPart = default;
                salvage = default;
                return false;
            }

            removedPart = _slots[slotIndex];
            int fastened = Math.Max(0, removedPart.CompletedFasteners);
            int bentNails = 0;
            int splinteredPegs = 0;
            int scrapRivets = 0;

            switch (removedPart.AppliedFastenerKind)
            {
                case AssemblyFastenerKind.WroughtIronNail:
                    bentNails = fastened;
                    break;
                case AssemblyFastenerKind.WoodenDowelPeg:
                    splinteredPegs = fastened;
                    break;
                case AssemblyFastenerKind.IronRivet:
                    scrapRivets = fastened;
                    break;
            }

            removedPart.CompletedFasteners = 0;
            removedPart.AppliedFastenerKind = AssemblyFastenerKind.None;
            removedPart.CurrentHoldProgressSec = 0f;

            _slots[slotIndex] = default;
            ResetFastenerStatesForSlot(slotIndex, 0);

            salvage = new PryRemovalResult(true, bentNails, splinteredPegs, scrapRivets);

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    CompositeAssemblyBenchCore.LogTag,
                    nameof(TryRemovePartWithPry),
                    $"benchId={_benchId} op=Remove slot={slotIndex} bentNails={bentNails}");
            }

            return true;
        }

        /// <summary>
        /// Yarım montajı olan tezgâh kırıldığında/söküldüğünde üstündeki hiçbir parça silinmez; tamamı kurtarılır (U6-2).
        /// </summary>
        public int DismantleBenchRecoverAllParts(
            Span<AssemblyPartSlot> outRecoveredParts,
            out int totalRecoveredBentIronNails)
        {
            int count = 0;
            totalRecoveredBentIronNails = 0;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].IsOccupied)
                    continue;

                if (count < outRecoveredParts.Length)
                {
                    AssemblyPartSlot copy = _slots[i];
                    if (copy.AppliedFastenerKind == AssemblyFastenerKind.WroughtIronNail)
                    {
                        totalRecoveredBentIronNails += Math.Max(0, copy.CompletedFasteners);
                    }
                    copy.CompletedFasteners = 0;
                    copy.AppliedFastenerKind = AssemblyFastenerKind.None;
                    copy.CurrentHoldProgressSec = 0f;
                    outRecoveredParts[count] = copy;
                }
                count++;
                _slots[i] = default;
                ResetFastenerStatesForSlot(i, 0);
            }

            return count;
        }

        public bool IsReadyToFinalize()
        {
            int occupied = 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].IsOccupied)
                    continue;
                if (!_slots[i].IsFullyFastened)
                    return false;
                occupied++;
            }
            return occupied > 0;
        }

        /// <summary>
        /// Tüm parçaları sabitlenmiş montajı tek bir rijit bileşik fiziksel nesneye dönüştürür (0-GC).
        /// Toplam kütle M, ağırlık merkezi CoM ve menteşe Y-eksenine göre paralel eksen (Steiner) atalet momenti I_y'yi tam hesaplar.
        /// </summary>
        public bool TryFinalizeIntoCompositeObject(
            out FinalizedCompositeObject finalized,
            bool clearBenchOnSuccess = true,
            bool emitLog = false)
        {
            finalized = default;
            if (!IsReadyToFinalize())
                return false;

            int partCount = 0;
            float totalMass = 0f;
            Vector3 weightedPosSum = Vector3.Zero;
            float totalInertiaY = 0f;
            Vector3 minBounds = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxBounds = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            bool hasZBrace = false;
            bool hasGlass = false;
            float glassMass = 0f;
            Vector3 glassWeightedPos = Vector3.Zero;
            bool hasSteel = false;
            bool allFastenersWereWoodenPegs = true;
            uint speciesMask = 0u;
            float minShearMult = float.MaxValue;

            for (int i = 0; i < _slots.Length; i++)
            {
                ref readonly AssemblyPartSlot s = ref _slots[i];
                if (!s.IsOccupied)
                    continue;

                if (s.PartKind == AssemblyPartKind.GlassPaneInsert && s.IsBrokenGlass)
                    continue;

                partCount++;
                float m = MathF.Max(0.01f, s.MassKg);
                totalMass += m;
                weightedPosSum += s.LocalCenterM * m;

                // Parça kendi asal eksenlerinde dikdörtgen prizma atalet tensörü + Y eksenine izdüşüm + Steiner m*(x^2 + z^2)
                float iyCentroid = ComputeRotatedBoxCentroidalInertiaY(m, s.DimensionsM, s.LocalRotation);
                float rSqToHingeY = s.LocalCenterM.X * s.LocalCenterM.X + s.LocalCenterM.Z * s.LocalCenterM.Z;
                totalInertiaY += iyCentroid + m * rSqToHingeY;

                ComputePartLocalAabb(in s, out Vector3 pMin, out Vector3 pMax);
                minBounds = Vector3.Min(minBounds, pMin);
                maxBounds = Vector3.Max(maxBounds, pMax);

                if (s.Role == AssemblyStructuralRole.DiagonalZBrace)
                    hasZBrace = true;

                if (s.PartKind == AssemblyPartKind.SteelPlateOrBar)
                {
                    hasSteel = true;
                    // Kaynaklı çelik kapı gövdesi doğal olarak rijittir (ahşap sarkması yapmaz)
                    if (s.AppliedFastenerKind == AssemblyFastenerKind.ForgeHotWeld)
                        hasZBrace = true;
                }

                if (s.PartKind == AssemblyPartKind.GlassPaneInsert)
                {
                    hasGlass = true;
                    glassMass += m;
                    glassWeightedPos += s.LocalCenterM * m;
                }

                if (s.PartKind == AssemblyPartKind.WoodBoard || s.PartKind == AssemblyPartKind.RoundWoodSegment)
                {
                    int spBit = (int)s.WoodSpecies;
                    if ((uint)spBit < 32u)
                        speciesMask |= (1u << spBit);
                }

                if (s.AppliedFastenerKind != AssemblyFastenerKind.WoodenDowelPeg)
                    allFastenersWereWoodenPegs = false;

                float fMult = CompositeAssemblyBenchCore.GetFastenerShearMultiplier(s.AppliedFastenerKind);
                if (fMult > 0f && fMult < minShearMult)
                    minShearMult = fMult;
            }

            if (partCount == 0 || totalMass <= 0f)
                return false;

            // Ağır çelik kapıda yalnızca ahşap kavela kullanılamaz (U6-6)
            if (hasSteel && allFastenersWereWoodenPegs)
                return false;

            Vector3 com = weightedPosSum / totalMass;
            float leverArm = MathF.Sqrt(com.X * com.X + com.Z * com.Z);
            Vector3 glassCenter = glassMass > 1e-5f ? (glassWeightedPos / glassMass) : Vector3.Zero;
            if (minShearMult == float.MaxValue)
                minShearMult = 1.0f;

            uint outId = _nextFinalizedId++;
            finalized = new FinalizedCompositeObject(
                assemblyId: outId,
                partCount: partCount,
                totalMassKg: totalMass,
                centerOfMassLocalM: com,
                horizontalLeverArmM: leverArm,
                inertiaYKgM2: MathF.Max(1e-3f, totalInertiaY),
                boundsMinLocalM: minBounds,
                boundsMaxLocalM: maxBounds,
                hasZBrace: hasZBrace,
                hasGlassSubPart: hasGlass,
                glassMassKg: glassMass,
                glassCenterLocalM: glassCenter,
                hasSteelParts: hasSteel,
                mixedWoodSpeciesMask: speciesMask,
                effectiveShearStrengthMultiplier: minShearMult);

            if (clearBenchOnSuccess)
            {
                ClearAllSlots();
            }

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    CompositeAssemblyBenchCore.LogTag,
                    nameof(TryFinalizeIntoCompositeObject),
                    $"benchId={_benchId} op=Finalize parts={partCount} massKg={totalMass:F2} iy={totalInertiaY:F3} zBrace={hasZBrace}");
            }

            return true;
        }

        public void ClearAllSlots()
        {
            Array.Clear(_slots, 0, _slots.Length);
            Array.Clear(_fastenerPointStates, 0, _fastenerPointStates.Length);
        }

        // =====================================================================
        // SAVE / LOAD v5 YARIM MONTAJ KALICILIĞI (0-GC SPAN SERIALIZATION)
        // =====================================================================

        public const int SerializedHeaderByteSize = 16;
        public const int SerializedSlotByteSize = 68;

        public int GetRequiredSerializationBytes() =>
            SerializedHeaderByteSize + _slots.Length * SerializedSlotByteSize;

        public void ExportState(Span<AssemblyPartSlot> dstSlots, out BenchHeaderState header)
        {
            int copyCount = Math.Min(_slots.Length, dstSlots.Length);
            for (int i = 0; i < copyCount; i++)
            {
                dstSlots[i] = _slots[i];
            }

            header = new BenchHeaderState
            {
                BenchId = _benchId,
                BenchKind = _benchKind,
                HasExtensionRail = _hasExtensionRail,
                TemplateId = _templateId,
                OccupiedCount = OccupiedPartCount
            };
        }

        public void ImportState(in BenchHeaderState header, ReadOnlySpan<AssemblyPartSlot> srcSlots)
        {
            _benchId = header.BenchId;
            _benchKind = header.BenchKind;
            _hasExtensionRail = header.HasExtensionRail;
            _templateId = header.TemplateId;

            ClearAllSlots();
            int copyCount = Math.Min(_slots.Length, srcSlots.Length);
            for (int i = 0; i < copyCount; i++)
            {
                _slots[i] = srcSlots[i];
                if (_slots[i].IsOccupied)
                {
                    ResetFastenerStatesForSlot(i, _slots[i].CompletedFasteners);
                }
            }
        }

        /// <summary>
        /// Save/Load v5 binary akışı için yarım montaj durumunu 0-GC byte Span'e yazar.
        /// </summary>
        public int WriteBinaryState(Span<byte> destination)
        {
            int needed = GetRequiredSerializationBytes();
            if (destination.Length < needed)
                return 0;

            BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(0, 4), 0x5535424Eu); // 'U5BN'
            BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(4, 4), _benchId);
            destination[8] = (byte)_benchKind;
            destination[9] = _hasExtensionRail ? (byte)1 : (byte)0;
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(10, 2), _templateId);
            BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(12, 4), _slots.Length);

            int offset = SerializedHeaderByteSize;
            for (int i = 0; i < _slots.Length; i++)
            {
                ref readonly AssemblyPartSlot s = ref _slots[i];
                Span<byte> b = destination.Slice(offset, SerializedSlotByteSize);
                b[0] = s.IsOccupied ? (byte)1 : (byte)0;
                b[1] = (byte)s.PartKind;
                b[2] = (byte)s.WoodSpecies;
                b[3] = s.MaterialId;
                b[4] = (byte)s.Role;
                b[5] = (byte)s.AppliedFastenerKind;
                b[6] = s.IsBrokenGlass ? (byte)1 : (byte)0;
                b[7] = 0;

                WriteVector3(b.Slice(8, 12), s.LocalCenterM);
                WriteVector3(b.Slice(20, 12), s.DimensionsM);
                WriteQuaternion(b.Slice(32, 16), s.LocalRotation);
                BinaryPrimitives.WriteSingleLittleEndian(b.Slice(48, 4), s.Moisture01);
                BinaryPrimitives.WriteSingleLittleEndian(b.Slice(52, 4), s.MassKg);
                BinaryPrimitives.WriteInt32LittleEndian(b.Slice(56, 4), s.RequiredFasteners);
                BinaryPrimitives.WriteInt32LittleEndian(b.Slice(60, 4), s.CompletedFasteners);
                BinaryPrimitives.WriteSingleLittleEndian(b.Slice(64, 4), s.CurrentHoldProgressSec);
                offset += SerializedSlotByteSize;
            }

            return offset;
        }

        public bool TryReadBinaryState(ReadOnlySpan<byte> source)
        {
            if (source.Length < SerializedHeaderByteSize)
                return false;

            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(0, 4));
            if (magic != 0x5535424Eu)
                return false;

            uint benchId = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(4, 4));
            AssemblyBenchKind kind = (AssemblyBenchKind)source[8];
            bool hasExt = source[9] != 0;
            ushort templateId = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(10, 2));
            int savedSlotCount = BinaryPrimitives.ReadInt32LittleEndian(source.Slice(12, 4));
            if (savedSlotCount < 0 || source.Length < SerializedHeaderByteSize + savedSlotCount * SerializedSlotByteSize)
                return false;

            _benchId = benchId;
            _benchKind = kind;
            _hasExtensionRail = hasExt;
            _templateId = templateId;
            ClearAllSlots();

            int readCount = Math.Min(_slots.Length, savedSlotCount);
            int offset = SerializedHeaderByteSize;
            for (int i = 0; i < readCount; i++)
            {
                ReadOnlySpan<byte> b = source.Slice(offset, SerializedSlotByteSize);
                AssemblyPartSlot s = new AssemblyPartSlot
                {
                    IsOccupied = b[0] != 0,
                    PartKind = (AssemblyPartKind)b[1],
                    WoodSpecies = (TimberWoodSpecies)b[2],
                    MaterialId = b[3],
                    Role = (AssemblyStructuralRole)b[4],
                    AppliedFastenerKind = (AssemblyFastenerKind)b[5],
                    IsBrokenGlass = b[6] != 0,
                    LocalCenterM = ReadVector3(b.Slice(8, 12)),
                    DimensionsM = ReadVector3(b.Slice(20, 12)),
                    LocalRotation = ReadQuaternion(b.Slice(32, 16)),
                    Moisture01 = BinaryPrimitives.ReadSingleLittleEndian(b.Slice(48, 4)),
                    MassKg = BinaryPrimitives.ReadSingleLittleEndian(b.Slice(52, 4)),
                    MetalTempC = 20f,
                    RequiredFasteners = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(56, 4)),
                    CompletedFasteners = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(60, 4)),
                    CurrentHoldProgressSec = BinaryPrimitives.ReadSingleLittleEndian(b.Slice(64, 4))
                };
                _slots[i] = s;
                if (s.IsOccupied)
                {
                    ResetFastenerStatesForSlot(i, s.CompletedFasteners);
                }
                offset += SerializedSlotByteSize;
            }

            return true;
        }

        private void ResetFastenerStatesForSlot(int slotIndex, int alreadyCommittedCount)
        {
            int baseIdx = slotIndex * CompositeAssemblyBenchCore.MaxFastenersPerPart;
            int committed = Math.Clamp(alreadyCommittedCount, 0, CompositeAssemblyBenchCore.MaxFastenersPerPart);
            for (int f = 0; f < CompositeAssemblyBenchCore.MaxFastenersPerPart; f++)
            {
                Volatile.Write(
                    ref _fastenerPointStates[baseIdx + f],
                    f < committed ? FastenerStateCommitted : FastenerStateUnclaimed);
            }
        }

        private static float ComputeRotatedBoxCentroidalInertiaY(float massKg, Vector3 dimsM, Quaternion rot)
        {
            float dx = MathF.Max(0.005f, dimsM.X);
            float dy = MathF.Max(0.005f, dimsM.Y);
            float dz = MathF.Max(0.002f, dimsM.Z);

            float ixx = (1.0f / 12.0f) * massKg * (dy * dy + dz * dz);
            float iyy = (1.0f / 12.0f) * massKg * (dx * dx + dz * dz);
            float izz = (1.0f / 12.0f) * massKg * (dx * dx + dy * dy);

            Quaternion q = rot.LengthSquared() > 1e-8f ? Quaternion.Normalize(rot) : Quaternion.Identity;
            Vector3 localYAxis = Vector3.Transform(Vector3.UnitY, Quaternion.Conjugate(q));

            return ixx * localYAxis.X * localYAxis.X
                 + iyy * localYAxis.Y * localYAxis.Y
                 + izz * localYAxis.Z * localYAxis.Z;
        }

        private static void ComputePartLocalAabb(in AssemblyPartSlot s, out Vector3 minPt, out Vector3 maxPt)
        {
            Quaternion q = s.LocalRotation.LengthSquared() > 1e-8f
                ? Quaternion.Normalize(s.LocalRotation)
                : Quaternion.Identity;

            Vector3 hx = Vector3.Transform(new Vector3(MathF.Max(0.0025f, s.DimensionsM.X * 0.5f), 0f, 0f), q);
            Vector3 hy = Vector3.Transform(new Vector3(0f, MathF.Max(0.0025f, s.DimensionsM.Y * 0.5f), 0f), q);
            Vector3 hz = Vector3.Transform(new Vector3(0f, 0f, MathF.Max(0.001f, s.DimensionsM.Z * 0.5f)), q);

            Vector3 ext = new Vector3(
                MathF.Abs(hx.X) + MathF.Abs(hy.X) + MathF.Abs(hz.X),
                MathF.Abs(hx.Y) + MathF.Abs(hy.Y) + MathF.Abs(hz.Y),
                MathF.Abs(hx.Z) + MathF.Abs(hy.Z) + MathF.Abs(hz.Z));

            minPt = s.LocalCenterM - ext;
            maxPt = s.LocalCenterM + ext;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void WriteVector3(Span<byte> dst, Vector3 v)
        {
            BinaryPrimitives.WriteSingleLittleEndian(dst.Slice(0, 4), v.X);
            BinaryPrimitives.WriteSingleLittleEndian(dst.Slice(4, 4), v.Y);
            BinaryPrimitives.WriteSingleLittleEndian(dst.Slice(8, 4), v.Z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector3 ReadVector3(ReadOnlySpan<byte> src) => new Vector3(
            BinaryPrimitives.ReadSingleLittleEndian(src.Slice(0, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(src.Slice(4, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(src.Slice(8, 4)));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void WriteQuaternion(Span<byte> dst, Quaternion q)
        {
            BinaryPrimitives.WriteSingleLittleEndian(dst.Slice(0, 4), q.X);
            BinaryPrimitives.WriteSingleLittleEndian(dst.Slice(4, 4), q.Y);
            BinaryPrimitives.WriteSingleLittleEndian(dst.Slice(8, 4), q.Z);
            BinaryPrimitives.WriteSingleLittleEndian(dst.Slice(12, 4), q.W);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Quaternion ReadQuaternion(ReadOnlySpan<byte> src) => new Quaternion(
            BinaryPrimitives.ReadSingleLittleEndian(src.Slice(0, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(src.Slice(4, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(src.Slice(8, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(src.Slice(12, 4)));
    }
}
