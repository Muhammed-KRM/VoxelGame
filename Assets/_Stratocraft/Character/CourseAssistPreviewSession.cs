#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Stratocraft.Character
{
    public enum CourseAssistKind : byte
    {
        MasonryBrickCourse = 0,
        MasonryAshlarCourse = 1,
        ConcreteBatchPour = 2
    }

    /// <summary>
    /// Tekil sira veya toplu beton dokum hayalet yerlesim yuvasi (0 B GC).
    /// </summary>
    public readonly struct CourseAssistGhostSlot
    {
        public readonly Vector3 CenterWorld;
        public readonly Quaternion RotationWorld;
        public readonly Vector3 SizeMeters;
        public readonly int TargetPieceOrDagId;
        public readonly int RequiredPrimaryUnits;
        public readonly int RequiredSecondaryUnits;

        public CourseAssistGhostSlot(
            Vector3 centerWorld,
            Quaternion rotationWorld,
            Vector3 sizeMeters,
            int targetPieceOrDagId,
            int requiredPrimaryUnits,
            int requiredSecondaryUnits)
        {
            CenterWorld = centerWorld;
            RotationWorld = rotationWorld;
            SizeMeters = sizeMeters;
            TargetPieceOrDagId = targetPieceOrDagId;
            RequiredPrimaryUnits = requiredPrimaryUnits;
            RequiredSecondaryUnits = requiredSecondaryUnits;
        }
    }

    /// <summary>
    /// DU-02 Cift Hatli Hizli Yardim Oturumu (0 B/kare GC Alloc, OptionalPlankGridPreviewSession kalibinda):
    /// - Elde FiredBrick / AshlarBlock varken [Tab]/[V] ile tek duvar sirasini (running bond) onizler.
    /// - Elde FreshConcreteBucket varken [Tab]/[V] ile hazir kalip/beton elemanlarini toplu dokum olarak onizler.
    /// - Yalnizca [Enter] onayinda envanter + yakin santiye yiginindan gercek tugla/tas/harc/beton kovasi tuketir.
    /// </summary>
    public sealed class CourseAssistPreviewSession
    {
        public const int MaxGhostSlots = 64;
        public const int BricksPerMortarBucket = 4;
        public const float DefaultBrickLengthM = 0.38f;
        public const float DefaultBrickHeightM = 0.16f;
        public const float DefaultBrickDepthM = 0.20f;
        public const float DefaultAshlarLengthM = 0.44f;
        public const float DefaultAshlarHeightM = 0.30f;
        public const float DefaultAshlarDepthM = 0.36f;
        public const float DefaultMortarJointGapM = 0.012f;
        public const float DefaultFormworkPanelLengthM = 0.80f;
        public const float DefaultFormworkPanelHeightM = 1.20f;
        public const float DefaultFormworkPanelThicknessM = 0.05f;
        public const float DefaultConcretePourSegmentLengthM = 0.60f;
        public const float DefaultConcretePourSegmentHeightM = 0.25f;
        public const float DefaultConcretePourSegmentDepthM = 0.60f;
        public const float DefaultPlasterSwatchLengthM = 0.50f;
        public const float DefaultPlasterSwatchHeightM = 0.50f;
        public const float DefaultPlasterSwatchThicknessM = 0.025f;

        private readonly CourseAssistGhostSlot[] _slots = new CourseAssistGhostSlot[MaxGhostSlots];
        private int _slotCount;
        private int _cachedSummaryKind = -1;
        private int _cachedSummaryCount = -1;
        private int _cachedSummaryPrimary = -1;
        private int _cachedSummarySecondary = -1;
        private string _cachedSummaryText = string.Empty;

        public bool IsActive { get; private set; }
        public CourseAssistKind Kind { get; private set; }
        public int SlotCount => _slotCount;
        public int RequiredPrimaryCount { get; private set; }
        public int RequiredSecondaryCount { get; private set; }
        public ReadOnlySpan<CourseAssistGhostSlot> GhostSlots => new ReadOnlySpan<CourseAssistGhostSlot>(_slots, 0, _slotCount);

        public void BeginSession(CourseAssistKind kind)
        {
            Kind = kind;
            IsActive = true;
            _slotCount = 0;
            RequiredPrimaryCount = 0;
            RequiredSecondaryCount = 0;
            InvalidateSummaryCache();
        }

        public void Cancel()
        {
            IsActive = false;
            _slotCount = 0;
            RequiredPrimaryCount = 0;
            RequiredSecondaryCount = 0;
            InvalidateSummaryCache();
        }

        public void ClearSlotsForRebuild()
        {
            _slotCount = 0;
            RequiredPrimaryCount = 0;
            RequiredSecondaryCount = 0;
        }

        public bool TryAppendTargetSlot(in CourseAssistGhostSlot slot)
        {
            if (!IsActive || _slotCount >= MaxGhostSlots)
            {
                return false;
            }

            _slots[_slotCount++] = slot;
            RequiredPrimaryCount += Math.Max(0, slot.RequiredPrimaryUnits);
            RequiredSecondaryCount += Math.Max(0, slot.RequiredSecondaryUnits);
            return true;
        }

        /// <summary>
        /// Serbest dunyada running-bond (sasirtmali) tugla/kesme tas duvar sirasini 0 B GC ile gunceller.
        /// </summary>
        public int UpdateFreeMasonryCourse(
            Vector3 startWorld,
            Vector3 courseDirWorld,
            Vector3 surfaceNormalWorld,
            int blockCount,
            bool isAshlar,
            bool staggerHalfBlock)
        {
            if (!IsActive)
            {
                _slotCount = 0;
                RequiredPrimaryCount = 0;
                RequiredSecondaryCount = 0;
                return 0;
            }

            Kind = isAshlar ? CourseAssistKind.MasonryAshlarCourse : CourseAssistKind.MasonryBrickCourse;
            int count = Math.Clamp(blockCount, 1, MaxGhostSlots);

            ComputeMasonryCourseBasis(
                courseDirWorld,
                surfaceNormalWorld,
                isAshlar,
                staggerHalfBlock,
                out Vector3 dir,
                out Vector3 up,
                out _,
                out Quaternion rot,
                out Vector3 slotSize,
                out float pitch,
                out float staggerOffset);

            for (int i = 0; i < count; i++)
            {
                Vector3 center = EvaluateCourseSlotCenter(startWorld, dir, up, slotSize.Y, pitch, staggerOffset, i);
                int mortarNeed = (i % BricksPerMortarBucket == 0) ? 1 : 0;
                _slots[i] = new CourseAssistGhostSlot(center, rot, slotSize, -1, 1, mortarNeed);
            }

            _slotCount = count;
            RequiredPrimaryCount = count;
            RequiredSecondaryCount = Math.Max(1, (count + BricksPerMortarBucket - 1) / BricksPerMortarBucket);
            return _slotCount;
        }

        /// <summary>
        /// Yalnizca acik kullanici onayinda ([Enter]) stok kontrolu yapar ve gercek malzeme maliyetini tuketmek uzere slotlari verir.
        /// Stok yetersizse reddeder (hiçbir parcayi havadan yaratmaz).
        /// </summary>
        public bool TryConfirmAndEmit(
            int availablePrimary,
            int availableSecondary,
            Span<CourseAssistGhostSlot> confirmedOut,
            out int emittedCount,
            out int consumedPrimary,
            out int consumedSecondary,
            out string feedback)
        {
            emittedCount = 0;
            consumedPrimary = 0;
            consumedSecondary = 0;

            if (!IsActive || _slotCount <= 0)
            {
                feedback = "Onaylanacak aktif sıra/döküm önizlemesi yok.";
                return false;
            }

            string primaryLabel = Kind switch
            {
                CourseAssistKind.ConcreteBatchPour => "Taze Beton Kovası",
                CourseAssistKind.MasonryAshlarCourse => "Kesme Taş Blok",
                _ => "Pişmiş Tuğla"
            };

            if (availablePrimary < RequiredPrimaryCount)
            {
                feedback = $"Yetersiz malzeme: {RequiredPrimaryCount}× {primaryLabel} gerekli (mevcut: {availablePrimary}).";
                return false;
            }

            if (Kind != CourseAssistKind.ConcreteBatchPour && availableSecondary < RequiredSecondaryCount)
            {
                feedback = $"Yetersiz harç: {RequiredSecondaryCount}× Harç Kovası gerekli (mevcut: {availableSecondary}).";
                return false;
            }

            int copyCount = Math.Min(_slotCount, confirmedOut.Length);
            for (int i = 0; i < copyCount; i++)
            {
                confirmedOut[i] = _slots[i];
                consumedPrimary += Math.Max(0, _slots[i].RequiredPrimaryUnits);
                consumedSecondary += Math.Max(0, _slots[i].RequiredSecondaryUnits);
            }

            if (Kind != CourseAssistKind.ConcreteBatchPour && copyCount > 0 && consumedSecondary <= 0)
            {
                consumedSecondary = 1;
            }

            emittedCount = copyCount;
            IsActive = false;
            _slotCount = 0;
            RequiredPrimaryCount = 0;
            RequiredSecondaryCount = 0;
            InvalidateSummaryCache();

            feedback = Kind == CourseAssistKind.ConcreteBatchPour
                ? $"Onaylandı: {emittedCount} beton elemanına {consumedPrimary}× Taze Beton Kovası döküldü."
                : $"Onaylandı: {emittedCount}× {primaryLabel} ve {consumedSecondary}× Harç Kovası ile sıra örüldü.";
            return true;
        }

        public string BuildHudSummary()
        {
            if (!IsActive) return string.Empty;

            int k = (int)Kind;
            if (_cachedSummaryKind == k &&
                _cachedSummaryCount == _slotCount &&
                _cachedSummaryPrimary == RequiredPrimaryCount &&
                _cachedSummarySecondary == RequiredSecondaryCount &&
                !string.IsNullOrEmpty(_cachedSummaryText))
            {
                return _cachedSummaryText;
            }

            _cachedSummaryKind = k;
            _cachedSummaryCount = _slotCount;
            _cachedSummaryPrimary = RequiredPrimaryCount;
            _cachedSummarySecondary = RequiredSecondaryCount;

            if (Kind == CourseAssistKind.ConcreteBatchPour)
            {
                _cachedSummaryText =
                    $"[TOPLU DÖKÜM ÖNİZLEME] {_slotCount}× Beton Elemanı (Maliyet: {RequiredPrimaryCount}× Taze Beton Kovası) — [Enter] Onayla | [ESC] İptal";
            }
            else
            {
                string blockName = Kind == CourseAssistKind.MasonryAshlarCourse ? "Kesme Taş" : "Pişmiş Tuğla";
                _cachedSummaryText =
                    $"[KÂGİR SIRA ÖNİZLEME] {_slotCount}× {blockName} (Maliyet: {RequiredPrimaryCount}× {blockName} + {RequiredSecondaryCount}× Harç Kovası) — [Enter] Onayla | [R] 90° | [H/J] Adet | [ESC] İptal";
            }

            return _cachedSummaryText;
        }

        private void InvalidateSummaryCache()
        {
            _cachedSummaryKind = -1;
            _cachedSummaryCount = -1;
            _cachedSummaryPrimary = -1;
            _cachedSummarySecondary = -1;
            _cachedSummaryText = string.Empty;
        }

        /// <summary>
        /// Tugla veya kesme tas blok boyutlarini ve harc derzli adim (pitch) mesafesini 0-GC dondurur.
        /// <see cref="ToolSiteLinkDragSession"/> ile ortaklasilan tekil geometri kaynagidir.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void GetMasonryBlockDimensions(bool isAshlar, out Vector3 sizeMeters, out float pitchMeters)
        {
            float lenM = isAshlar ? DefaultAshlarLengthM : DefaultBrickLengthM;
            float heightM = isAshlar ? DefaultAshlarHeightM : DefaultBrickHeightM;
            float depthM = isAshlar ? DefaultAshlarDepthM : DefaultBrickDepthM;
            sizeMeters = new Vector3(lenM, heightM, depthM);
            pitchMeters = lenM + DefaultMortarJointGapM;
        }

        /// <summary>
        /// Running-bond kagir duvar sirasi eksen tabanini, donusunu ve yarim blok sasirtma (stagger) ofsetini 0-GC hesaplar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ComputeMasonryCourseBasis(
            Vector3 courseDirWorld,
            Vector3 surfaceNormalWorld,
            bool isAshlar,
            bool staggerHalfBlock,
            out Vector3 dir,
            out Vector3 up,
            out Vector3 depthAxis,
            out Quaternion rotation,
            out Vector3 slotSizeMeters,
            out float pitchMeters,
            out float staggerOffsetMeters)
        {
            up = NormalizeDirectionOrDefault(surfaceNormalWorld, Vector3.UnitY);
            dir = NormalizeDirectionOrDefault(courseDirWorld - up * Vector3.Dot(courseDirWorld, up), Vector3.UnitX);
            depthAxis = NormalizeDirectionOrDefault(Vector3.Cross(up, dir), Vector3.UnitZ);

            GetMasonryBlockDimensions(isAshlar, out slotSizeMeters, out pitchMeters);
            staggerOffsetMeters = staggerHalfBlock ? (pitchMeters * 0.5f) : 0f;
            rotation = CreateCourseBasisRotation(dir, up, depthAxis);
        }

        /// <summary>
        /// Running-bond veya ardisik sira icindeki tekil yuvanin dunya merkezini 0-GC hesaplar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 EvaluateCourseSlotCenter(
            Vector3 startWorld,
            Vector3 dir,
            Vector3 up,
            float slotHeightM,
            float pitchMeters,
            float staggerOffsetMeters,
            int slotIndex,
            int rowIndex = 0)
        {
            float along = staggerOffsetMeters + (slotIndex + 0.5f) * pitchMeters;
            float verticalOffset = (rowIndex + 0.5f) * slotHeightM;
            return startWorld + dir * along + up * verticalOffset;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 NormalizeDirectionOrDefault(Vector3 v, Vector3 fallback)
        {
            float lenSq = v.LengthSquared();
            return lenSq > 1e-8f ? v / MathF.Sqrt(lenSq) : fallback;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Quaternion CreateCourseBasisRotation(Vector3 right, Vector3 up, Vector3 forward)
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
