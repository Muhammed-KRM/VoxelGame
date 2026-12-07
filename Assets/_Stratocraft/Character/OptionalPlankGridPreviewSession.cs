#nullable enable
using System;
using System.Numerics;
using Stratocraft.Core.Modding;

namespace Stratocraft.Character
{
    public enum OptionalPlankPreviewKind : byte
    {
        FloorPlank = 0,
        RoofSheathing = 1,
        ThatchBundle = 2
    }

    /// <summary>
    /// Tekil hayalet kalas veya saz demeti yerlesim yuvasi (0 B GC).
    /// </summary>
    public readonly struct OptionalPlankGhostSlot
    {
        public readonly Vector3 CenterWorld;
        public readonly Quaternion RotationWorld;
        public readonly Vector3 SizeMeters;
        public readonly uint SlotRoleHash32;
        public readonly int FastenerCount;

        public OptionalPlankGhostSlot(
            Vector3 centerWorld,
            Quaternion rotationWorld,
            Vector3 sizeMeters,
            uint slotRoleHash32,
            int fastenerCount)
        {
            CenterWorld = centerWorld;
            RotationWorld = rotationWorld;
            SizeMeters = sizeMeters;
            SlotRoleHash32 = slotRoleHash32;
            FastenerCount = fastenerCount;
        }
    }

    /// <summary>
    /// Ilke 6 (Gercekci Surec &amp; Opsiyonel Onizleme + Onay Kolayligi):
    /// Iki kiris/mertek arasi acikliga bakarken istege bagli olarak coklu 0.24x0.045x2.20m kalas
    /// (veya saz demeti) sirasini hayalet olarak onizler, kalas + civi maliyetini ve kesim boyunu gosterir.
    /// Yalnizca acik kullanici onayinda ([Enter] / onay tiki) gercek tekil kalaslari ve civileri tuketip uretir;
    /// oyuncuyu asla manuel tekli yerlesimden mahrum birakmaz.
    /// </summary>
    public sealed class OptionalPlankGridPreviewSession
    {
        public const float DefaultPlankWidthM = 0.24f;
        public const float DefaultPlankThicknessM = 0.045f;
        public const float DefaultPlankLengthM = 2.20f;
        public const float DefaultPlankGapM = 0.002f;
        public const int MaxGhostSlots = 128;

        private static readonly ModContentId s_WoodPlankId = ModContentId.Create("stratocraft", "wood_plank");
        private static readonly ModContentId s_RoofSheathingId = ModContentId.Create("stratocraft", "roof_sheathing");
        private static readonly ModContentId s_ThatchBundleId = ModContentId.Create("stratocraft", "thatch_bundle");

        private readonly OptionalPlankGhostSlot[] _slots = new OptionalPlankGhostSlot[MaxGhostSlots];
        private int _slotCount;

        public bool IsActive { get; private set; }
        public OptionalPlankPreviewKind PreviewKind { get; private set; }
        public int PlankCount => _slotCount;
        public int RequiredPlankCount => _slotCount;
        public int RequiredFastenerCount { get; private set; }
        public float CutLengthM { get; private set; }
        public float PitchM { get; private set; }
        public ReadOnlySpan<OptionalPlankGhostSlot> GhostSlots => new ReadOnlySpan<OptionalPlankGhostSlot>(_slots, 0, _slotCount);

        public void BeginSession(OptionalPlankPreviewKind kind)
        {
            PreviewKind = kind;
            IsActive = true;
            _slotCount = 0;
            RequiredFastenerCount = 0;
            CutLengthM = DefaultPlankLengthM;
            PitchM = DefaultPlankWidthM + DefaultPlankGapM;
        }

        public void Cancel()
        {
            IsActive = false;
            _slotCount = 0;
            RequiredFastenerCount = 0;
        }

        /// <summary>
        /// Iki kiris/mertek arasi aciklik boyunca hayalet kalas sirasini 0 B GC ile gunceller.
        /// </summary>
        public int UpdateSpan(
            Vector3 spanStartWorld,
            Vector3 rowAdvanceAxisWorld,
            Vector3 plankLengthAxisWorld,
            Vector3 surfaceNormalWorld,
            float rowSpanWidthM,
            float plankSpanLengthM,
            ModRegistry? registry = null)
        {
            if (!IsActive)
            {
                _slotCount = 0;
                RequiredFastenerCount = 0;
                return 0;
            }

            Vector3 nrm = NormalizeOrDefault(surfaceNormalWorld, Vector3.UnitY);
            Vector3 lenAxis = NormalizeOrDefault(plankLengthAxisWorld - nrm * Vector3.Dot(plankLengthAxisWorld, nrm), Vector3.UnitZ);
            Vector3 rowAxis = NormalizeOrDefault(rowAdvanceAxisWorld - nrm * Vector3.Dot(rowAdvanceAxisWorld, nrm), Vector3.Cross(nrm, lenAxis));

            ResolveProductDimensions(PreviewKind, registry ?? ModRegistry.Shared, out Vector3 baseSize, out uint slotRole);

            float clampedSpanLen = System.Math.Clamp(plankSpanLengthM, 0.35f, baseSize.Z);
            float clampedRowWidth = System.Math.Max(0f, rowSpanWidthM);
            float pitch = baseSize.X + DefaultPlankGapM;

            CutLengthM = clampedSpanLen;
            PitchM = pitch;

            int rows = clampedRowWidth >= baseSize.X * 0.5f
                ? System.Math.Clamp((int)MathF.Floor((clampedRowWidth + DefaultPlankGapM) / pitch), 1, MaxGhostSlots)
                : 0;

            if (rows <= 0)
            {
                _slotCount = 0;
                RequiredFastenerCount = 0;
                return 0;
            }

            Quaternion rot = CreateBasisRotation(rowAxis, nrm, lenAxis);
            Vector3 slotSize = new Vector3(baseSize.X, baseSize.Y, clampedSpanLen);
            int fastenersPerPlank = PreviewKind == OptionalPlankPreviewKind.ThatchBundle
                ? 2
                : (clampedSpanLen >= 1.50f ? 4 : 2);

            int totalFasteners = 0;
            for (int i = 0; i < rows; i++)
            {
                float rowOff = (i + 0.5f) * pitch;
                Vector3 center = spanStartWorld
                    + rowAxis * rowOff
                    + lenAxis * (clampedSpanLen * 0.5f)
                    + nrm * (baseSize.Y * 0.5f);

                _slots[i] = new OptionalPlankGhostSlot(center, rot, slotSize, slotRole, fastenersPerPlank);
                totalFasteners += fastenersPerPlank;
            }

            _slotCount = rows;
            RequiredFastenerCount = totalFasteners;
            return _slotCount;
        }

        /// <summary>
        /// Yalnizca acik kullanici onayi verildiginde stok kontrolu yapar, gercek kalas + civi tuketir
        /// ve onaylanan tekil kalas yuvalarini caller'in sagladigi hedef tampona kopyalar.
        /// </summary>
        public bool TryConfirmAndEmit(
            int availablePlanks,
            int availableFasteners,
            Span<OptionalPlankGhostSlot> confirmedOut,
            out int emittedCount,
            out int consumedPlanks,
            out int consumedFasteners,
            out string feedback)
        {
            emittedCount = 0;
            consumedPlanks = 0;
            consumedFasteners = 0;

            if (!IsActive || _slotCount <= 0)
            {
                feedback = "Onaylanacak aktif kalas sıra önizlemesi yok.";
                return false;
            }

            if (availablePlanks < RequiredPlankCount)
            {
                feedback = $"Yetersiz malzeme: {RequiredPlankCount}x kalas gerekli (mevcut: {availablePlanks}).";
                return false;
            }

            if (availableFasteners < RequiredFastenerCount)
            {
                feedback = $"Yetersiz sabitleyici: {RequiredFastenerCount}x çivi/kavela gerekli (mevcut: {availableFasteners}).";
                return false;
            }

            int copyCount = System.Math.Min(_slotCount, confirmedOut.Length);
            for (int i = 0; i < copyCount; i++)
            {
                confirmedOut[i] = _slots[i];
            }

            emittedCount = copyCount;
            consumedPlanks = copyCount;
            consumedFasteners = 0;
            for (int i = 0; i < copyCount; i++)
                consumedFasteners += _slots[i].FastenerCount;

            IsActive = false;
            _slotCount = 0;
            RequiredFastenerCount = 0;
            feedback = $"Onaylandı: {emittedCount}x tekil kalas ({CutLengthM:F2}m) ve {consumedFasteners}x çivi/kavela kuruldu.";
            return true;
        }

        public string BuildHudSummary()
        {
            if (!IsActive) return string.Empty;
            string itemLbl = PreviewKind == OptionalPlankPreviewKind.ThatchBundle ? "Saz Demeti" : "Kalas";
            return $"[SIRA ÖNİZLEME] {PlankCount}x {itemLbl} (Kesim: {CutLengthM:F2}m | Maliyet: {RequiredPlankCount} {itemLbl} + {RequiredFastenerCount} Çivi/Kavela) — [Enter] Onayla | [ESC] İptal (Manuel Serbest)";
        }

        private static void ResolveProductDimensions(
            OptionalPlankPreviewKind kind,
            ModRegistry registry,
            out Vector3 sizeMeters,
            out uint slotRoleHash32)
        {
            ModContentId contentId = kind switch
            {
                OptionalPlankPreviewKind.RoofSheathing => s_RoofSheathingId,
                OptionalPlankPreviewKind.ThatchBundle => s_ThatchBundleId,
                _ => s_WoodPlankId
            };

            slotRoleHash32 = kind == OptionalPlankPreviewKind.FloorPlank
                ? ModPlanSlotRoles.FloorPlank
                : ModPlanSlotRoles.RoofSheathing;

            if (registry.TryGetByContentId(contentId, out CompiledProductRecord rec) &&
                rec.BoundsMeters.X > 0.01f && rec.BoundsMeters.Y > 0.005f && rec.BoundsMeters.Z > 0.05f)
            {
                sizeMeters = rec.BoundsMeters;
                return;
            }

            sizeMeters = kind == OptionalPlankPreviewKind.ThatchBundle
                ? new Vector3(0.55f, 0.18f, 0.85f)
                : new Vector3(DefaultPlankWidthM, DefaultPlankThicknessM, DefaultPlankLengthM);
        }

        private static Vector3 NormalizeOrDefault(Vector3 v, Vector3 fallback)
        {
            float lenSq = v.LengthSquared();
            return lenSq > 1e-8f ? v / MathF.Sqrt(lenSq) : fallback;
        }

        private static Quaternion CreateBasisRotation(Vector3 right, Vector3 up, Vector3 forward)
        {
            Matrix4x4 m = new Matrix4x4(
                right.X, right.Y, right.Z, 0f,
                up.X, up.Y, up.Z, 0f,
                forward.X, forward.Y, forward.Z, 0f,
                0f, 0f, 0f, 1f);
            Quaternion q = Quaternion.CreateFromRotationMatrix(m);
            return q.LengthSquared() > 1e-8f ? Quaternion.Normalize(q) : Quaternion.Identity;
        }
    }
}
