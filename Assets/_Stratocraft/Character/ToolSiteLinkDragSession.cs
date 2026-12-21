#nullable enable
using System;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Logging;
using SysQuat = System.Numerics.Quaternion;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    /// <summary>
    /// Faz R4: Alet bazli santiye bagi (Site-Link) ve basili tut-surukle-birak (Hold-Drag-Release) insa modlari.
    /// </summary>
    public enum DragBuildToolMode : byte
    {
        None = 0,
        MasonryTrowel = 1,
        HammerPlankOrFormwork = 2,
        ConcretePour = 3,
        PlasterOrPaint = 4
    }

    /// <summary>
    /// Faz R4: Surukleme sirasinda her bir hayalet yuvanin (DragGhostSlot) stok ve destek gecerlilik rengi.
    /// </summary>
    public enum DragSlotStatus : byte
    {
        GreenValid = 0,
        YellowWarn = 1,
        RedInvalid = 2,
        RedNoStock = RedInvalid
    }

    /// <summary>
    /// Faz R4.5: Kagir Hold-Drag sirasinda eksik baglanti veya tukenen stok nedeni (0-GC HUD & red geri bildirimi).
    /// </summary>
    public enum DragBlockReason : byte
    {
        None = 0,
        MissingPrimaryLink = 1,
        MissingSecondaryLink = 2,
        PrimaryStockExhausted = 3,
        SecondaryStockExhausted = 4
    }

    /// <summary>
    /// Faz R4: Aktif santiye malzeme yigini / harc teknesi / iskele mini-paleti bag (tether) durumu (0-GC).
    /// </summary>
    public struct ToolSiteLinkState
    {
        public bool IsLinked;
        public DragBuildToolMode ToolMode;
        public uint PrimaryPileId;
        public uint SecondaryTroughId;
        public uint ScaffoldMiniPalletRigId;
        public SysVec3 AnchorWorldPos;
        public float TetherDistanceM;
        public float FloorDeltaM;
        public bool HasUpperFloorReach;
    }

    /// <summary>
    /// Faz R4: Cirpi ipi (ToolChalkLine - 81) iki kazik arasi dogrultu ve eksen yakalama (snap) durumu (0-GC).
    /// Surukleme acisi 12 derece icindeyse veya baslangic/bitis kazik eksenine yakinsa hizalar.
    /// </summary>
    public struct ChalkLineSnapState
    {
        public const float MaxSnapAngleDeg = 12.0f;
        public const float DefaultAxisSnapDistanceM = 0.65f;
        private const float DegToRad = MathF.PI / 180.0f;

        public SysVec3 StakeA;
        public SysVec3 StakeB;
        public bool IsActive;
        public bool HasPendingFirstStake;

        public readonly float LineLengthM => IsActive ? SysVec3.Distance(StakeA, StakeB) : 0f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly SysVec3 GetAxisNormalized()
        {
            if (!IsActive)
            {
                return SysVec3.UnitX;
            }

            return CourseAssistPreviewSession.NormalizeDirectionOrDefault(StakeB - StakeA, SysVec3.UnitX);
        }

        /// <summary>
        /// Iki kazik noktasini dogrudan ayarlar; aralarinda anlamli mesafe varsa cirpi hattini aktiflestirir.
        /// </summary>
        public void SetLine(SysVec3 stakeA, SysVec3 stakeB)
        {
            StakeA = stakeA;
            StakeB = stakeB;
            HasPendingFirstStake = false;
            IsActive = SysVec3.DistanceSquared(stakeB, stakeA) > 1e-4f;
        }

        /// <summary>
        /// <see cref="SetLine"/> icin esanlamli yardimci.
        /// </summary>
        public void SetStakes(SysVec3 stakeA, SysVec3 stakeB) => SetLine(stakeA, stakeB);

        /// <summary>
        /// Etkilesimli 2-tik kazik cakma akisi: 1. cagrim StakeA'yi koyar (false doner),
        /// 2. cagrim StakeB'yi koyup cirpi ipini aktiflestirir (true doner).
        /// </summary>
        public bool PlaceNextStake(SysVec3 worldPos)
        {
            if (!HasPendingFirstStake)
            {
                StakeA = worldPos;
                StakeB = worldPos;
                HasPendingFirstStake = true;
                IsActive = false;
                return false;
            }

            if (SysVec3.DistanceSquared(worldPos, StakeA) <= 1e-4f)
            {
                return false;
            }

            StakeB = worldPos;
            HasPendingFirstStake = false;
            IsActive = true;
            return true;
        }

        public void Clear()
        {
            StakeA = default;
            StakeB = default;
            IsActive = false;
            HasPendingFirstStake = false;
        }

        /// <summary>
        /// Verilen surukleme yonu cirpi ipi ekseniyle (+/-) <paramref name="snapAngleThresholdDeg"/> (varsayilan 12°)
        /// icindeyse cirpi eksenine kilitler.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool TrySnapDirection(
            SysVec3 rawDirection,
            out SysVec3 snappedDirection,
            float snapAngleThresholdDeg = MaxSnapAngleDeg)
        {
            float rawLenSq = rawDirection.LengthSquared();
            if (!IsActive || rawLenSq <= 1e-8f)
            {
                snappedDirection = rawLenSq > 1e-8f ? rawDirection / MathF.Sqrt(rawLenSq) : SysVec3.UnitX;
                return false;
            }

            SysVec3 normRaw = rawDirection / MathF.Sqrt(rawLenSq);
            SysVec3 axis = GetAxisNormalized();
            float cosLimit = MathF.Cos(Math.Clamp(snapAngleThresholdDeg, 0.1f, 89.0f) * DegToRad);
            float dot = SysVec3.Dot(normRaw, axis);

            if (MathF.Abs(dot) >= cosLimit)
            {
                snappedDirection = dot >= 0f ? axis : -axis;
                return true;
            }

            snappedDirection = normRaw;
            return false;
        }

        /// <summary>
        /// Nokta cirpi eksenine <paramref name="maxLateralDistanceM"/> kadar yakinsa eksen izdusu noktasina yakalar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool TryProjectPointToAxis(
            SysVec3 worldPoint,
            out SysVec3 projectedPoint,
            float maxLateralDistanceM = DefaultAxisSnapDistanceM)
        {
            if (!IsActive)
            {
                projectedPoint = worldPoint;
                return false;
            }

            SysVec3 axis = GetAxisNormalized();
            float t = SysVec3.Dot(worldPoint - StakeA, axis);
            SysVec3 candidate = StakeA + axis * t;
            if (SysVec3.DistanceSquared(worldPoint, candidate) <= maxLateralDistanceM * maxLateralDistanceM)
            {
                projectedPoint = candidate;
                return true;
            }

            projectedPoint = worldPoint;
            return false;
        }

        /// <summary>
        /// Baslangic/bitis surukleme dogrusunu cirpi ipi eksenine veya 12° aci yakalamasina uygular (0-GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool ApplySnap(
            SysVec3 rawStart,
            SysVec3 rawEnd,
            out SysVec3 effectiveStart,
            out SysVec3 effectiveEnd,
            float snapAngleThresholdDeg = MaxSnapAngleDeg,
            float maxLateralDistanceM = DefaultAxisSnapDistanceM)
        {
            if (!IsActive)
            {
                effectiveStart = rawStart;
                effectiveEnd = rawEnd;
                return false;
            }

            bool startNearAxis = TryProjectPointToAxis(rawStart, out SysVec3 projectedStart, maxLateralDistanceM);
            bool endNearAxis = TryProjectPointToAxis(rawEnd, out _, maxLateralDistanceM);

            SysVec3 rawDelta = rawEnd - rawStart;
            float rawDistSq = rawDelta.LengthSquared();
            if (rawDistSq <= 1e-8f)
            {
                if (startNearAxis)
                {
                    effectiveStart = projectedStart;
                    effectiveEnd = projectedStart;
                    return true;
                }

                effectiveStart = rawStart;
                effectiveEnd = rawEnd;
                return false;
            }

            bool angleMatched = TrySnapDirection(rawDelta, out SysVec3 snappedDir, snapAngleThresholdDeg);
            if (!angleMatched && !(startNearAxis && endNearAxis))
            {
                effectiveStart = rawStart;
                effectiveEnd = rawEnd;
                return false;
            }

            if (!angleMatched)
            {
                SysVec3 axis = GetAxisNormalized();
                snappedDir = SysVec3.Dot(rawDelta, axis) >= 0f ? axis : -axis;
            }

            effectiveStart = startNearAxis ? projectedStart : rawStart;
            float projectedLength = MathF.Max(0f, SysVec3.Dot(rawEnd - effectiveStart, snappedDir));
            effectiveEnd = effectiveStart + snappedDir * projectedLength;
            return true;
        }
    }

    /// <summary>
    /// Faz R4: Instanced hayalet sira onizleyicisi (<c>Graphics.RenderMeshInstanced</c>) ve
    /// birakma anindaki gercek yerlesim komutu icin tekil yuva verisi (0-GC deger tipi).
    /// </summary>
    public struct DragGhostSlot
    {
        public SysVec3 Center;
        public SysQuat Rotation;
        public SysVec3 SizeMeters;
        public DragSlotStatus Status;
        public int TargetPieceOrDagId;
        public byte PrimaryCost;
        public byte SecondaryCost;

        public DragGhostSlot(
            SysVec3 center,
            SysQuat rotation,
            SysVec3 sizeMeters,
            DragSlotStatus status,
            int targetPieceOrDagId,
            byte primaryCost,
            byte secondaryCost)
        {
            Center = center;
            Rotation = rotation;
            SizeMeters = sizeMeters;
            Status = status;
            TargetPieceOrDagId = targetPieceOrDagId;
            PrimaryCost = primaryCost;
            SecondaryCost = secondaryCost;
        }
    }

    /// <summary>
    /// Faz R4.1: Santiye bagi (Site-Link &lt;= 5.5m, |ΔY| &lt;= 1.6m veya iskele mini-paleti/vinc istisnasi)
    /// ve Hold-Drag-Release running-bond / ardisik insa oturumu.
    /// <see cref="UpdateTetherValidation"/> ve <see cref="UpdateHoldDrag"/> steady-state 0 B/kare GC Alloc garantilidir.
    /// Running-bond geometri sabitlerini <see cref="CourseAssistPreviewSession"/> ile tek kaynaktan paylasir.
    /// </summary>
    public sealed class ToolSiteLinkDragSession
    {
        public const string LogTagSiteLink = "[R4-SITELINK]";
        public const string LogTagLink = "[R4-LINK]";
        public const string LogTagDrag = "[R4-DRAG]";
        public const string LogTagDrag2D = "[R4-DRAG-2D]";

        public const float MaxTetherRadiusM = 5.5f;
        public const float MaxFloorDeltaM = 1.6f;
        public const float MaxCraneVerticalReachM = 14.0f;
        public const int MaxDragSlots = 128;
        public const int MaxMasonryDragCols = 32;
        public const int MaxMasonryDragRows = 12;
        public const int FastenersPerPlankSlot = 2;
        private const float HorizontalAxisLockThresholdM = 0.12f;
        private const float HorizontalSnapStepDeg = 45.0f;

        private const string BlockReasonMissingPrimaryLinkText = "Tuğla Paleti bağlı değil!";
        private const string BlockReasonMissingSecondaryLinkText = "Harç Teknesi bağlı değil!";
        private const string BlockReasonPrimaryStockExhaustedText = "Tuğla/Taş tükendi!";
        private const string BlockReasonSecondaryStockExhaustedText = "Harç tükendi!";

        private const string BreakReasonDistanceExceeded =
            "Şantiye bağı koptu: Malzeme yığınından 5.5 m menzil dışına çıkıldı.";
        private const string BreakReasonFloorDeltaExceeded =
            "Şantiye bağı koptu: Kat yüksekliği farkı (> 1.6 m) için İskele Mini-Paleti veya Vinç gerekli.";
        private const string BreakReasonCraneVerticalExceeded =
            "Şantiye bağı koptu: Maksimum vinç dikey erişim yüksekliği (> 14.0 m) aşıldı.";

        private readonly DragGhostSlot[] _slots = new DragGhostSlot[MaxDragSlots];
        private readonly DragGhostSlot[] _committedSlots = new DragGhostSlot[MaxDragSlots];
        private readonly byte[] _slotSupportedScratch = new byte[MaxDragSlots];

        private ToolSiteLinkState _linkState;
        private ChalkLineSnapState _chalkLine;

        private bool _isDragging;
        private DragBuildToolMode _activeDragMode;
        private SysVec3 _dragStartWorld;
        private SysVec3 _effectiveStartWorld;
        private SysVec3 _effectiveEndWorld;
        private SysVec3 _surfaceNormalWorld = SysVec3.UnitY;
        private SysVec3 _fallbackDirectionWorld = SysVec3.UnitX;
        private SysVec3 _activeCourseDir = SysVec3.UnitX;
        private SysVec3 _lockedHorizontalAxis = SysVec3.UnitX;
        private bool _hasLockedHorizontalAxis;
        private bool _isAshlar;
        private bool _staggerHalfBlock;
        private bool _isFormworkPanel;
        private bool _isCurrentDragChalkSnapped;
        private int _courseRowCount = 1;
        private int _currentDragCols = 1;
        private int _currentDragRows = 1;
        private DragBlockReason _lastBlockReason;
        private int _targetPieceOrDagIdBase = -1;

        private int _slotCount;
        private int _greenCount;
        private int _yellowCount;
        private int _redCount;
        private int _pendingPrimaryCost;
        private int _pendingSecondaryCost;

        private int _lastCommittedCount;
        private int _lastCommittedPrimaryCost;
        private int _lastCommittedSecondaryCost;

        // 0-GC HUD ozet onbellegi
        private int _cachedTetherMode = -1;
        private int _cachedTetherDecimeters = -1;
        private int _cachedTetherUpper = -1;
        private int _cachedTetherPrimaryFlag = -1;
        private int _cachedTetherSecondaryFlag = -1;
        private string _cachedTetherHud = string.Empty;

        private int _cachedDragMode = -1;
        private int _cachedDragTotal = -1;
        private int _cachedDragGreen = -1;
        private int _cachedDragYellow = -1;
        private int _cachedDragRed = -1;
        private int _cachedDragPrimary = -1;
        private int _cachedDragSecondary = -1;
        private int _cachedDragSnap = -1;
        private int _cachedDragCols = -1;
        private int _cachedDragRows = -1;
        private int _cachedDragBlockReason = -1;
        private string _cachedDragHud = string.Empty;

        // 0-GC [R4-DRAG-2D] degisim dedektoru
        private int _lastLogged2DRows = -1;
        private int _lastLogged2DCols = -1;
        private int _lastLogged2DHasPrimary = -1;
        private int _lastLogged2DHasMortar = -1;
        private int _lastLogged2DValidSlots = -1;

        public ToolSiteLinkState LinkState => _linkState;
        public bool IsLinked => _linkState.IsLinked;
        public DragBuildToolMode LinkedToolMode => _linkState.ToolMode;
        public bool HasMasonryPrimaryLink =>
            _linkState.IsLinked && (_linkState.ScaffoldMiniPalletRigId != 0u || _linkState.PrimaryPileId != 0u);
        public bool HasMasonrySecondaryLink =>
            _linkState.IsLinked && (_linkState.ScaffoldMiniPalletRigId != 0u || _linkState.SecondaryTroughId != 0u);

        public ChalkLineSnapState ChalkLine => _chalkLine;
        public ref ChalkLineSnapState ChalkLineRef => ref _chalkLine;

        public bool IsDragging => _isDragging;
        public DragBuildToolMode ActiveDragMode => _activeDragMode;
        public bool IsAshlarCourse => _isAshlar;
        public bool IsStaggeredHalfBlock => _staggerHalfBlock;
        public bool IsFormworkPanelDrag => _isFormworkPanel;
        public bool IsChalkSnapped => _isCurrentDragChalkSnapped;
        public int CourseRowCount => _courseRowCount;
        public int CurrentDragCols => _currentDragCols;
        public int CurrentDragRows => _currentDragRows;
        public bool HasLockedHorizontalAxis => _hasLockedHorizontalAxis;
        public SysVec3 LockedHorizontalAxis => _lockedHorizontalAxis;
        public DragBlockReason LastBlockReason => _lastBlockReason;
        public string LastBlockReasonHudText => GetBlockReasonHudText(_lastBlockReason);

        public SysVec3 DragStartWorld => _dragStartWorld;
        public SysVec3 EffectiveStartWorld => _effectiveStartWorld;
        public SysVec3 EffectiveEndWorld => _effectiveEndWorld;
        public SysVec3 ActiveCourseDirection => _activeCourseDir;

        public int SlotCount => _slotCount;
        public int GreenValidCount => _greenCount;
        public int YellowWarnCount => _yellowCount;
        public int RedInvalidCount => _redCount;
        public int ValidCommittableCount => _greenCount + _yellowCount;
        public int PendingPrimaryCost => _pendingPrimaryCost;
        public int PendingSecondaryCost => _pendingSecondaryCost;

        public ReadOnlySpan<DragGhostSlot> GhostSlots => new ReadOnlySpan<DragGhostSlot>(_slots, 0, _slotCount);
        public ReadOnlySpan<DragGhostSlot> LastCommittedSlots => new ReadOnlySpan<DragGhostSlot>(_committedSlots, 0, _lastCommittedCount);
        public int LastCommittedCount => _lastCommittedCount;
        public int LastCommittedPrimaryCost => _lastCommittedPrimaryCost;
        public int LastCommittedSecondaryCost => _lastCommittedSecondaryCost;

        /// <summary>
        /// El aletini (Mala, Cekic, Beton Kovasi, Siva Malasi) santiye paleti / teknesi / iskele mini-paletine baglar
        /// ve ayrik <c>[R4-SITELINK]</c> Attach logu uretir.
        /// </summary>
        public bool AttachSiteLink(
            DragBuildToolMode toolMode,
            SysVec3 anchorWorldPos,
            uint primaryPileId = 0,
            uint secondaryTroughId = 0,
            uint scaffoldMiniPalletRigId = 0,
            bool hasUpperFloorReach = false)
        {
            if (toolMode == DragBuildToolMode.None)
            {
                return false;
            }

            Cancel();

            bool effectiveUpperReach = hasUpperFloorReach || scaffoldMiniPalletRigId != 0;
            _linkState = new ToolSiteLinkState
            {
                IsLinked = true,
                ToolMode = toolMode,
                PrimaryPileId = primaryPileId,
                SecondaryTroughId = secondaryTroughId,
                ScaffoldMiniPalletRigId = scaffoldMiniPalletRigId,
                AnchorWorldPos = anchorWorldPos,
                TetherDistanceM = 0f,
                FloorDeltaM = 0f,
                HasUpperFloorReach = effectiveUpperReach
            };

            InvalidateTetherHudCache();

            RevisionDiagnosticLogger.LogEvent(
                LogTagSiteLink,
                nameof(AttachSiteLink),
                $"action=Attach mode={toolMode} primaryPile={primaryPileId} trough={secondaryTroughId} miniPalletRig={scaffoldMiniPalletRigId} upperReach={effectiveUpperReach} anchor=({anchorWorldPos.X:F2},{anchorWorldPos.Y:F2},{anchorWorldPos.Z:F2})");

            return true;
        }

        /// <summary>
        /// Oyuncu konumu menzil kontrolunu (&lt;= 5.5m ve |ΔY| &lt;= 1.6m veya mini-palet/vinc istisnasi) dogrulayarak Site-Link kurar.
        /// </summary>
        public bool TryAttachSiteLinkInRange(
            DragBuildToolMode toolMode,
            SysVec3 anchorWorldPos,
            SysVec3 playerPos,
            uint primaryPileId,
            uint secondaryTroughId,
            uint scaffoldMiniPalletRigId,
            bool hasActiveCraneOrScaffoldMiniPallet,
            out string failReason)
        {
            if (toolMode == DragBuildToolMode.None)
            {
                failReason = "Şantiye bağı için geçerli bir inşa aleti seçilmeli.";
                return false;
            }

            bool upperReach = hasActiveCraneOrScaffoldMiniPallet || scaffoldMiniPalletRigId != 0;
            ComputeTetherMetrics(playerPos, anchorWorldPos, upperReach, out float effectiveDist, out float floorDelta);

            if (effectiveDist > MaxTetherRadiusM)
            {
                failReason = $"Şantiye yığını çok uzakta ({effectiveDist:F1} m > {MaxTetherRadiusM:F1} m).";
                return false;
            }

            if (!upperReach && floorDelta > MaxFloorDeltaM)
            {
                failReason = $"Kat farkı çok yüksek ({floorDelta:F1} m > {MaxFloorDeltaM:F1} m) — İskele Mini-Paleti veya Vinç kurun.";
                return false;
            }

            if (upperReach && floorDelta > MaxCraneVerticalReachM)
            {
                failReason = $"Dikey vinç menzili aşıldı ({floorDelta:F1} m > {MaxCraneVerticalReachM:F1} m).";
                return false;
            }

            bool attached = AttachSiteLink(
                toolMode,
                anchorWorldPos,
                primaryPileId,
                secondaryTroughId,
                scaffoldMiniPalletRigId,
                upperReach);

            if (attached)
            {
                _linkState.TetherDistanceM = effectiveDist;
                _linkState.FloorDeltaM = floorDelta;
                failReason = string.Empty;
                return true;
            }

            failReason = "Şantiye bağı başlatılamadı.";
            return false;
        }

        /// <summary>
        /// Aktif santiye bagini manuel olarak cozer ve <c>[R4-SITELINK]</c> Detach logu uretir.
        /// </summary>
        public void DetachSiteLink(string reason = "ManualDetach")
        {
            if (!_linkState.IsLinked)
            {
                return;
            }

            DragBuildToolMode prevMode = _linkState.ToolMode;
            uint prevPile = _linkState.PrimaryPileId;
            uint prevTrough = _linkState.SecondaryTroughId;

            Cancel();
            _linkState = default;
            InvalidateTetherHudCache();

            RevisionDiagnosticLogger.LogEvent(
                LogTagSiteLink,
                nameof(DetachSiteLink),
                $"action=Detach reason={reason} mode={prevMode} primaryPile={prevPile} trough={prevTrough}");
        }

        /// <summary>
        /// Her karede 0 B steady-state GC Alloc ile santiye bagi menzilini (&lt;= 5.5m) ve kat yuksekligi farkini
        /// (|ΔY| &lt;= 1.6m; iskele mini-paleti veya aktif vinc yoksa) dogrular.
        /// Limit asildiginda bagi otomatik koparir, aktif suruklemeyi iptal eder ve ayrik <c>[R4-SITELINK]</c> Break loglar.
        /// </summary>
        public bool UpdateTetherValidation(
            SysVec3 playerPos,
            bool hasActiveCraneOrScaffoldMiniPallet,
            out bool justBroke,
            out string breakReason)
        {
            if (!_linkState.IsLinked)
            {
                justBroke = false;
                breakReason = string.Empty;
                return false;
            }

            bool upperReach = hasActiveCraneOrScaffoldMiniPallet || _linkState.ScaffoldMiniPalletRigId != 0;
            ComputeTetherMetrics(playerPos, _linkState.AnchorWorldPos, upperReach, out float effectiveDist, out float floorDelta);

            _linkState.TetherDistanceM = effectiveDist;
            _linkState.FloorDeltaM = floorDelta;
            _linkState.HasUpperFloorReach = upperReach;

            bool overRadius = effectiveDist > MaxTetherRadiusM;
            bool overFloorDelta = !upperReach && floorDelta > MaxFloorDeltaM;
            bool overCraneVertical = upperReach && floorDelta > MaxCraneVerticalReachM;

            if (!overRadius && !overFloorDelta && !overCraneVertical)
            {
                justBroke = false;
                breakReason = string.Empty;
                return true;
            }

            // Ayrik kopma gecisi (yalnizca IsLinked true -> false aninda 1 kez calisir)
            Cancel();
            DragBuildToolMode brokenMode = _linkState.ToolMode;
            uint brokenPile = _linkState.PrimaryPileId;
            uint brokenTrough = _linkState.SecondaryTroughId;
            uint brokenMiniPallet = _linkState.ScaffoldMiniPalletRigId;
            _linkState.IsLinked = false;
            InvalidateTetherHudCache();

            string reasonCode;
            if (overRadius)
            {
                breakReason = BreakReasonDistanceExceeded;
                reasonCode = "OverRadius5_5m";
            }
            else if (overFloorDelta)
            {
                breakReason = BreakReasonFloorDeltaExceeded;
                reasonCode = "OverFloorDelta1_6m";
            }
            else
            {
                breakReason = BreakReasonCraneVerticalExceeded;
                reasonCode = "OverCraneVertical14m";
            }

            justBroke = true;

            RevisionDiagnosticLogger.LogEvent(
                LogTagSiteLink,
                nameof(UpdateTetherValidation),
                $"action=Break reason={reasonCode} mode={brokenMode} distM={effectiveDist:F2} maxDistM={MaxTetherRadiusM:F1} floorDeltaM={floorDelta:F2} maxFloorDeltaM={MaxFloorDeltaM:F1} upperReach={upperReach} primaryPile={brokenPile} trough={brokenTrough} miniPalletRig={brokenMiniPallet}");

            return false;
        }

        public void SetChalkLine(SysVec3 stakeA, SysVec3 stakeB)
        {
            _chalkLine.SetLine(stakeA, stakeB);
            InvalidateDragHudCache();
        }

        public bool PlaceChalkStake(SysVec3 worldPos)
        {
            bool activated = _chalkLine.PlaceNextStake(worldPos);
            InvalidateDragHudCache();
            return activated;
        }

        public void ClearChalkLine()
        {
            _chalkLine.Clear();
            _isCurrentDragChalkSnapped = false;
            InvalidateDragHudCache();
        }

        /// <summary>
        /// Basili tut-surukle (Hold-Drag) insa onizleme oturumunu baslatir.
        /// <paramref name="mode"/> <see cref="DragBuildToolMode.None"/> verilirse aktif Site-Link alet modunu kullanir.
        /// </summary>
        public bool BeginHoldDrag(
            SysVec3 startWorld,
            DragBuildToolMode mode = DragBuildToolMode.None,
            SysVec3 surfaceNormalWorld = default,
            bool isAshlar = false,
            bool staggerHalfBlock = false,
            bool isFormworkPanel = false,
            SysVec3 fallbackDirectionWorld = default,
            int courseRowCount = 1,
            int targetPieceOrDagIdBase = -1,
            bool lockFallbackHorizontalAxis = false)
        {
            DragBuildToolMode resolvedMode = mode != DragBuildToolMode.None
                ? mode
                : (_linkState.IsLinked ? _linkState.ToolMode : DragBuildToolMode.None);

            if (resolvedMode == DragBuildToolMode.None)
            {
                return false;
            }

            _activeDragMode = resolvedMode;
            _dragStartWorld = startWorld;
            _effectiveStartWorld = startWorld;
            _effectiveEndWorld = startWorld;
            _surfaceNormalWorld = resolvedMode == DragBuildToolMode.MasonryTrowel
                ? SysVec3.UnitY
                : CourseAssistPreviewSession.NormalizeDirectionOrDefault(surfaceNormalWorld, SysVec3.UnitY);

            SysVec3 defaultDir = _chalkLine.IsActive ? _chalkLine.GetAxisNormalized() : SysVec3.UnitX;
            _fallbackDirectionWorld = CourseAssistPreviewSession.NormalizeDirectionOrDefault(fallbackDirectionWorld, defaultDir);

            if (resolvedMode == DragBuildToolMode.MasonryTrowel)
            {
                SysVec3 defaultHoriz = NormalizeHorizontalOrDefault(defaultDir, SysVec3.UnitX);
                SysVec3 fallbackHoriz = NormalizeHorizontalOrDefault(fallbackDirectionWorld, defaultHoriz);
                if (lockFallbackHorizontalAxis)
                {
                    _lockedHorizontalAxis = fallbackHoriz;
                    _hasLockedHorizontalAxis = true;
                }
                else
                {
                    _lockedHorizontalAxis = SnapHorizontalDirection(fallbackHoriz, HorizontalSnapStepDeg);
                    _hasLockedHorizontalAxis = false;
                }
                _activeCourseDir = _lockedHorizontalAxis;
            }
            else
            {
                _lockedHorizontalAxis = NormalizeHorizontalOrDefault(_fallbackDirectionWorld, SysVec3.UnitX);
                _hasLockedHorizontalAxis = false;
                _activeCourseDir = _fallbackDirectionWorld;
            }

            _isAshlar = isAshlar;
            _staggerHalfBlock = staggerHalfBlock;
            _isFormworkPanel = isFormworkPanel;
            _isCurrentDragChalkSnapped = false;
            _courseRowCount = Math.Clamp(courseRowCount, 1, MaxMasonryDragRows);
            _currentDragCols = 1;
            _currentDragRows = _courseRowCount;
            _lastBlockReason = DragBlockReason.None;
            _targetPieceOrDagIdBase = targetPieceOrDagIdBase;

            _isDragging = true;
            _slotCount = 0;
            _lastCommittedCount = 0;
            _lastCommittedPrimaryCost = 0;
            _lastCommittedSecondaryCost = 0;
            ResetPreviewCounts();
            InvalidateDragHudCache();
            ResetDrag2DTelemetryCache();
            return true;
        }

        public void SetCourseRowCount(int rows)
        {
            _courseRowCount = Math.Clamp(rows, 1, 16);
        }

        public void SetStaggerHalfBlock(bool staggerHalfBlock)
        {
            _staggerHalfBlock = staggerHalfBlock;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetSlotTargetPieceOrDagId(int slotIndex, int targetPieceOrDagId)
        {
            if ((uint)slotIndex < (uint)_slotCount)
            {
                _slots[slotIndex].TargetPieceOrDagId = targetPieceOrDagId;
            }
        }

        /// <summary>
        /// Surukleme bitis noktasina gore 1..128 yuvalik running-bond / ardisik hayalet sirayi 0 B GC Alloc ile gunceller.
        /// Destekli ve stok yeterliyse <see cref="DragSlotStatus.GreenValid"/>, stok azaliyorsa veya harc/civi eksik uyarisi
        /// varsa <see cref="DragSlotStatus.YellowWarn"/>, stok tukendiyse veya desteksizse <see cref="DragSlotStatus.RedInvalid"/> uretir.
        /// </summary>
        public int UpdateHoldDrag(
            SysVec3 aimEndWorld,
            int primaryStockAvailable,
            int secondaryStockAvailable,
            bool isCreativeMode,
            Func<SysVec3, bool>? supportCheck = null)
        {
            if (!_isDragging || _activeDragMode == DragBuildToolMode.None)
            {
                _slotCount = 0;
                _lastBlockReason = DragBlockReason.None;
                ResetPreviewCounts();
                return 0;
            }

            bool isMasonry = _activeDragMode == DragBuildToolMode.MasonryTrowel;

            SysVec3 effectiveStart;
            SysVec3 effectiveEnd;
            SysVec3 up;
            SysVec3 rawCourseDir;
            float horizontalSpanM;

            if (isMasonry)
            {
                // Faz R4.5: Cirpi ipi snap'ini yatay XZ duzleminde uygula, aimEndWorld.Y yuksekligini koru!
                SysVec3 aimPlanar = new(aimEndWorld.X, _dragStartWorld.Y, aimEndWorld.Z);
                _isCurrentDragChalkSnapped = _chalkLine.ApplySnap(
                    _dragStartWorld,
                    aimPlanar,
                    out effectiveStart,
                    out SysVec3 effectiveEndPlanar);
                effectiveEnd = new SysVec3(effectiveEndPlanar.X, aimEndWorld.Y, effectiveEndPlanar.Z);

                _effectiveStartWorld = effectiveStart;
                _effectiveEndWorld = effectiveEnd;

                up = SysVec3.UnitY;
                SysVec3 horizDelta = new(effectiveEnd.X - effectiveStart.X, 0f, effectiveEnd.Z - effectiveStart.Z);
                float horizDist = horizDelta.Length();

                if (_isCurrentDragChalkSnapped)
                {
                    _lockedHorizontalAxis = NormalizeHorizontalOrDefault(_chalkLine.GetAxisNormalized(), _lockedHorizontalAxis);
                    _hasLockedHorizontalAxis = true;
                }
                else if (!_hasLockedHorizontalAxis && horizDist >= HorizontalAxisLockThresholdM)
                {
                    SysVec3 rawHorizDir = horizDelta / horizDist;
                    _lockedHorizontalAxis = SnapHorizontalDirection(rawHorizDir, HorizontalSnapStepDeg);
                    _hasLockedHorizontalAxis = true;
                }

                float signedHorizLen = SysVec3.Dot(horizDelta, _lockedHorizontalAxis);
                horizontalSpanM = MathF.Abs(signedHorizLen);
                rawCourseDir = signedHorizLen < -1e-4f ? -_lockedHorizontalAxis : _lockedHorizontalAxis;
            }
            else
            {
                _isCurrentDragChalkSnapped = _chalkLine.ApplySnap(
                    _dragStartWorld,
                    aimEndWorld,
                    out effectiveStart,
                    out effectiveEnd);

                _effectiveStartWorld = effectiveStart;
                _effectiveEndWorld = effectiveEnd;

                up = CourseAssistPreviewSession.NormalizeDirectionOrDefault(_surfaceNormalWorld, SysVec3.UnitY);
                SysVec3 rawDelta = effectiveEnd - effectiveStart;
                SysVec3 planarDelta = rawDelta - up * SysVec3.Dot(rawDelta, up);
                horizontalSpanM = planarDelta.Length();

                if (horizontalSpanM > 1e-4f)
                {
                    rawCourseDir = planarDelta / horizontalSpanM;
                }
                else if (_chalkLine.IsActive)
                {
                    rawCourseDir = _chalkLine.GetAxisNormalized();
                }
                else
                {
                    rawCourseDir = _fallbackDirectionWorld;
                }
            }

            ResolveModeCourseGeometry(
                _activeDragMode,
                rawCourseDir,
                up,
                _isAshlar,
                _staggerHalfBlock,
                _isFormworkPanel,
                out SysVec3 dir,
                out SysVec3 resolvedUp,
                out SysQuat rot,
                out SysVec3 slotSize,
                out float pitch,
                out float baseStaggerOffset);

            _activeCourseDir = dir;

            int cols;
            int rows;
            if (isMasonry)
            {
                cols = Math.Clamp((int)MathF.Floor((horizontalSpanM + pitch * 0.5f) / pitch), 1, MaxMasonryDragCols);
                float vertHeight = MathF.Max(0f, aimEndWorld.Y - effectiveStart.Y);
                int dragRows = Math.Clamp((int)MathF.Floor(vertHeight / slotSize.Y) + 1, 1, MaxMasonryDragRows);
                rows = Math.Clamp(Math.Max(_courseRowCount, dragRows), 1, MaxMasonryDragRows);
            }
            else
            {
                cols = Math.Clamp((int)MathF.Floor((horizontalSpanM + pitch * 0.5f) / pitch), 1, MaxDragSlots);
                rows = 1;
            }

            _currentDragCols = cols;
            _currentDragRows = rows;

            // Adim 1: Geometri yerlesimi ve sakullu destek kontrolu (her (row,col) ayni dikey duzlemde, 0 B GC)
            int totalSlots = 0;
            int totalSupportedSlots = 0;

            for (int r = 0; r < rows && totalSlots < MaxDragSlots; r++)
            {
                bool rowStaggered = (((_staggerHalfBlock ? 1 : 0) + r) & 1) != 0;
                float rowStaggerOffset = isMasonry
                    ? (rowStaggered ? pitch * 0.5f : 0f)
                    : baseStaggerOffset;

                for (int c = 0; c < cols && totalSlots < MaxDragSlots; c++)
                {
                    SysVec3 center = CourseAssistPreviewSession.EvaluateCourseSlotCenter(
                        effectiveStart,
                        dir,
                        resolvedUp,
                        slotSize.Y,
                        pitch,
                        rowStaggerOffset,
                        c,
                        r);

                    bool isSupported;
                    if (!isMasonry || r == 0)
                    {
                        isSupported = supportCheck == null || supportCheck(center);
                    }
                    else
                    {
                        int belowIdx = (r - 1) * cols + c;
                        isSupported = _slotSupportedScratch[belowIdx] != 0;
                    }

                    _slotSupportedScratch[totalSlots] = isSupported ? (byte)1 : (byte)0;
                    int targetId = _targetPieceOrDagIdBase >= 0 ? (_targetPieceOrDagIdBase + totalSlots) : -1;

                    _slots[totalSlots] = new DragGhostSlot(
                        center,
                        rot,
                        slotSize,
                        isSupported ? DragSlotStatus.GreenValid : DragSlotStatus.RedInvalid,
                        targetId,
                        0,
                        0);

                    if (isSupported)
                    {
                        totalSupportedSlots++;
                    }

                    totalSlots++;
                }
            }

            // Adim 2: Zorunlu kagir baglanti + harc denetimi ve stok muhasebesi (0 B GC)
            int remPrimary = Math.Max(0, primaryStockAvailable);
            int remSecondary = Math.Max(0, secondaryStockAvailable);
            DragBlockReason blockReason = DragBlockReason.None;

            bool forceAllRedNoStock = false;
            if (isMasonry && !isCreativeMode)
            {
                if (!HasMasonryPrimaryLink)
                {
                    blockReason = DragBlockReason.MissingPrimaryLink;
                    forceAllRedNoStock = true;
                }
                else if (!HasMasonrySecondaryLink)
                {
                    blockReason = DragBlockReason.MissingSecondaryLink;
                    forceAllRedNoStock = true;
                }
                else if (remPrimary <= 0)
                {
                    blockReason = DragBlockReason.PrimaryStockExhausted;
                    forceAllRedNoStock = true;
                }
                else if (remSecondary <= 0)
                {
                    blockReason = DragBlockReason.SecondaryStockExhausted;
                    forceAllRedNoStock = true;
                }
            }

            bool primaryWillRunShort = !isCreativeMode && totalSupportedSlots > remPrimary;

            int mortarChargesRemaining = remSecondary * CourseAssistPreviewSession.BricksPerMortarBucket;
            int mortaredBrickCounter = 0;

            int green = 0;
            int yellow = 0;
            int red = 0;
            int sumPrimaryCost = 0;
            int sumSecondaryCost = 0;

            for (int i = 0; i < totalSlots; i++)
            {
                ref DragGhostSlot slot = ref _slots[i];
                if (slot.Status == DragSlotStatus.RedInvalid)
                {
                    red++;
                    continue;
                }

                if (isCreativeMode)
                {
                    byte creativeSec = ComputeCreativeSecondaryCost(_activeDragMode, _isFormworkPanel, mortaredBrickCounter);
                    if (isMasonry)
                    {
                        mortaredBrickCounter++;
                    }

                    slot.Status = DragSlotStatus.GreenValid;
                    slot.PrimaryCost = 1;
                    slot.SecondaryCost = creativeSec;
                    sumPrimaryCost += 1;
                    sumSecondaryCost += creativeSec;
                    green++;
                    continue;
                }

                if (forceAllRedNoStock || remPrimary <= 0)
                {
                    if (!forceAllRedNoStock && remPrimary <= 0 && blockReason == DragBlockReason.None)
                    {
                        blockReason = DragBlockReason.PrimaryStockExhausted;
                    }
                    slot.Status = DragSlotStatus.RedNoStock;
                    slot.PrimaryCost = 0;
                    slot.SecondaryCost = 0;
                    red++;
                    continue;
                }

                if (isMasonry && mortarChargesRemaining <= 0)
                {
                    if (blockReason == DragBlockReason.None)
                    {
                        blockReason = DragBlockReason.SecondaryStockExhausted;
                    }
                    slot.Status = DragSlotStatus.RedNoStock;
                    slot.PrimaryCost = 0;
                    slot.SecondaryCost = 0;
                    red++;
                    continue;
                }

                remPrimary--;
                slot.PrimaryCost = 1;
                sumPrimaryCost += 1;

                bool lowPrimaryBoundary = primaryWillRunShort && remPrimary == 0;
                bool missingSecondaryWarn = false;
                byte secCost = 0;

                if (isMasonry)
                {
                    secCost = (mortaredBrickCounter % CourseAssistPreviewSession.BricksPerMortarBucket == 0)
                        ? (byte)1
                        : (byte)0;
                    mortarChargesRemaining--;
                    mortaredBrickCounter++;
                }
                else if (_activeDragMode == DragBuildToolMode.HammerPlankOrFormwork && !_isFormworkPanel)
                {
                    if (remSecondary >= FastenersPerPlankSlot)
                    {
                        secCost = FastenersPerPlankSlot;
                        remSecondary -= FastenersPerPlankSlot;
                    }
                    else
                    {
                        secCost = (byte)remSecondary;
                        remSecondary = 0;
                        missingSecondaryWarn = true;
                    }
                }

                slot.SecondaryCost = secCost;
                sumSecondaryCost += secCost;

                if (missingSecondaryWarn || lowPrimaryBoundary)
                {
                    slot.Status = DragSlotStatus.YellowWarn;
                    yellow++;
                }
                else
                {
                    slot.Status = DragSlotStatus.GreenValid;
                    green++;
                }
            }

            _lastBlockReason = blockReason;
            _slotCount = totalSlots;
            _greenCount = green;
            _yellowCount = yellow;
            _redCount = red;
            _pendingPrimaryCost = sumPrimaryCost;
            _pendingSecondaryCost = sumSecondaryCost;
            return _slotCount;
        }

        /// <summary>
        /// 2B yatay+dikey surukleme degerleri (rows, cols, hasPrimary, hasMortar, validSlots) yalnizca degistiginde
        /// <c>[R4-DRAG-2D]</c> logu uretir; degismediginde steady-state 0 B GC Alloc ile false doner.
        /// </summary>
        public bool TryEmitDrag2DLogIfChanged(string caller = nameof(UpdateHoldDrag))
        {
            if (!_isDragging || _activeDragMode != DragBuildToolMode.MasonryTrowel)
            {
                return false;
            }

            int rows = _currentDragRows;
            int cols = _currentDragCols;
            int hasPrimary = HasMasonryPrimaryLink ? 1 : 0;
            int hasMortar = HasMasonrySecondaryLink ? 1 : 0;
            int validSlots = ValidCommittableCount;

            if (_lastLogged2DRows == rows &&
                _lastLogged2DCols == cols &&
                _lastLogged2DHasPrimary == hasPrimary &&
                _lastLogged2DHasMortar == hasMortar &&
                _lastLogged2DValidSlots == validSlots)
            {
                return false;
            }

            _lastLogged2DRows = rows;
            _lastLogged2DCols = cols;
            _lastLogged2DHasPrimary = hasPrimary;
            _lastLogged2DHasMortar = hasMortar;
            _lastLogged2DValidSlots = validSlots;

            RevisionDiagnosticLogger.LogEvent(
                LogTagDrag2D,
                caller,
                $"rows={rows} cols={cols} hasPrimary={hasPrimary != 0} hasMortar={hasMortar != 0} validSlots={validSlots}");
            return true;
        }

        /// <summary>
        /// Fare sag tusu birakildiginda gecerli yuvalari (<see cref="DragSlotStatus.GreenValid"/> ve
        /// stok karsiligi mevcut <see cref="DragSlotStatus.YellowWarn"/>) onaylar, <see cref="LastCommittedSlots"/>
        /// tamponuna yazar ve <c>[R4-DRAG]</c> ozet logu uretir.
        /// </summary>
        public bool CommitRelease(out int validCount)
        {
            if (!_isDragging || _slotCount <= 0)
            {
                validCount = 0;
                _lastCommittedCount = 0;
                _lastCommittedPrimaryCost = 0;
                _lastCommittedSecondaryCost = 0;
                _isDragging = false;
                _slotCount = 0;
                ResetPreviewCounts();
                InvalidateDragHudCache();
                return false;
            }

            int committed = 0;
            int committedPrimary = 0;
            int committedSecondary = 0;

            for (int i = 0; i < _slotCount; i++)
            {
                ref readonly DragGhostSlot slot = ref _slots[i];
                if (slot.Status == DragSlotStatus.RedInvalid)
                {
                    continue;
                }

                _committedSlots[committed++] = slot;
                committedPrimary += slot.PrimaryCost;
                committedSecondary += slot.SecondaryCost;
            }

            int previewTotal = _slotCount;
            int previewGreen = _greenCount;
            int previewYellow = _yellowCount;
            int previewRed = _redCount;
            int committedRows = _currentDragRows;
            int committedCols = _currentDragCols;
            DragBuildToolMode committedMode = _activeDragMode;
            bool snapped = _isCurrentDragChalkSnapped;

            _lastCommittedCount = committed;
            _lastCommittedPrimaryCost = committedPrimary;
            _lastCommittedSecondaryCost = committedSecondary;
            validCount = committed;

            _isDragging = false;
            _slotCount = 0;
            _hasLockedHorizontalAxis = false;
            ResetPreviewCounts();
            InvalidateDragHudCache();
            ResetDrag2DTelemetryCache();

            RevisionDiagnosticLogger.LogEvent(
                LogTagDrag,
                nameof(CommitRelease),
                $"action=CommitRelease mode={committedMode} rows={committedRows} cols={committedCols} validCount={committed} totalPreview={previewTotal} green={previewGreen} yellow={previewYellow} red={previewRed} primaryCost={committedPrimary} secondaryCost={committedSecondary} chalkSnapped={snapped} primaryPile={_linkState.PrimaryPileId} trough={_linkState.SecondaryTroughId} miniPalletRig={_linkState.ScaffoldMiniPalletRigId}");

            return committed > 0;
        }

        /// <summary>
        /// Son <see cref="CommitRelease"/> cagrisinda onaylanan gecerli yuvalari hedef Span'a 0-GC kopyalar.
        /// </summary>
        public int CopyLastCommittedSlots(Span<DragGhostSlot> destination)
        {
            int copyCount = Math.Min(_lastCommittedCount, destination.Length);
            for (int i = 0; i < copyCount; i++)
            {
                destination[i] = _committedSlots[i];
            }

            return copyCount;
        }

        /// <summary>
        /// Aktif surukleme onizlemesini malzeme tuketmeden iptal eder (aktif Site-Link bagini korur).
        /// </summary>
        public void Cancel()
        {
            _isDragging = false;
            _slotCount = 0;
            _isCurrentDragChalkSnapped = false;
            _hasLockedHorizontalAxis = false;
            _currentDragCols = 1;
            _currentDragRows = 1;
            _lastBlockReason = DragBlockReason.None;
            ResetPreviewCounts();
            InvalidateDragHudCache();
            ResetDrag2DTelemetryCache();
        }

        /// <summary>
        /// Aktif Site-Link HUD bandi metnini steady-state 0 B GC onbellegiyle dondurur.
        /// </summary>
        public string BuildTetherHudSummary()
        {
            if (!_linkState.IsLinked)
            {
                return string.Empty;
            }

            int modeInt = (int)_linkState.ToolMode;
            int distDecimeters = (int)MathF.Round(_linkState.TetherDistanceM * 10f);
            int upperFlag = _linkState.HasUpperFloorReach ? 1 : 0;
            int primaryFlag = HasMasonryPrimaryLink ? 1 : 0;
            int secondaryFlag = HasMasonrySecondaryLink ? 1 : 0;

            if (_cachedTetherMode == modeInt &&
                _cachedTetherDecimeters == distDecimeters &&
                _cachedTetherUpper == upperFlag &&
                _cachedTetherPrimaryFlag == primaryFlag &&
                _cachedTetherSecondaryFlag == secondaryFlag &&
                _cachedTetherHud.Length > 0)
            {
                return _cachedTetherHud;
            }

            _cachedTetherMode = modeInt;
            _cachedTetherDecimeters = distDecimeters;
            _cachedTetherUpper = upperFlag;
            _cachedTetherPrimaryFlag = primaryFlag;
            _cachedTetherSecondaryFlag = secondaryFlag;

            string reachSuffix = _linkState.HasUpperFloorReach ? " | İskele/Vinç Aktif" : string.Empty;
            if (_linkState.ToolMode == DragBuildToolMode.MasonryTrowel)
            {
                if (primaryFlag != 0 && secondaryFlag == 0)
                {
                    _cachedTetherHud =
                        $"🧱 Tuğla Paleti bağlandı ({_linkState.TetherDistanceM:F1}m/{MaxTetherRadiusM:F1}m) — şimdi Harç Teknesine sağ tıkla!";
                    return _cachedTetherHud;
                }
                if (primaryFlag == 0 && secondaryFlag != 0)
                {
                    _cachedTetherHud =
                        $"🪣 Harç Teknesi bağlandı ({_linkState.TetherDistanceM:F1}m/{MaxTetherRadiusM:F1}m) — şimdi Tuğla Paletine sağ tıkla!";
                    return _cachedTetherHud;
                }
                if (primaryFlag != 0 && secondaryFlag != 0)
                {
                    _cachedTetherHud =
                        $"✅ Tuğla + Harç bağlandı ({_linkState.TetherDistanceM:F1}m/{MaxTetherRadiusM:F1}m{reachSuffix}) — [Sağ Tık Basılı Tut + Sürükle] Duvar Ör | [Kısa Sağ Tık] Sıva/Badana";
                    return _cachedTetherHud;
                }
            }

            string modeLabel = GetToolModeDisplayName(_linkState.ToolMode);
            _cachedTetherHud =
                $"🔗 ŞANTİYE BAĞI [{modeLabel}] {(_linkState.TetherDistanceM):F1}m / {MaxTetherRadiusM:F1}m{reachSuffix} — [Sağ Tık Basılı Tut + Sürükle] Sıra İnşa";
            return _cachedTetherHud;
        }

        /// <summary>
        /// Aktif Hold-Drag onizleme HUD ozetini steady-state 0 B GC onbellegiyle dondurur.
        /// </summary>
        public string BuildDragHudSummary()
        {
            if (!_isDragging || _slotCount <= 0)
            {
                return string.Empty;
            }

            int modeInt = (int)_activeDragMode;
            int snapFlag = _isCurrentDragChalkSnapped ? 1 : 0;
            int blockInt = (int)_lastBlockReason;

            if (_cachedDragMode == modeInt &&
                _cachedDragTotal == _slotCount &&
                _cachedDragGreen == _greenCount &&
                _cachedDragYellow == _yellowCount &&
                _cachedDragRed == _redCount &&
                _cachedDragPrimary == _pendingPrimaryCost &&
                _cachedDragSecondary == _pendingSecondaryCost &&
                _cachedDragSnap == snapFlag &&
                _cachedDragCols == _currentDragCols &&
                _cachedDragRows == _currentDragRows &&
                _cachedDragBlockReason == blockInt &&
                _cachedDragHud.Length > 0)
            {
                return _cachedDragHud;
            }

            _cachedDragMode = modeInt;
            _cachedDragTotal = _slotCount;
            _cachedDragGreen = _greenCount;
            _cachedDragYellow = _yellowCount;
            _cachedDragRed = _redCount;
            _cachedDragPrimary = _pendingPrimaryCost;
            _cachedDragSecondary = _pendingSecondaryCost;
            _cachedDragSnap = snapFlag;
            _cachedDragCols = _currentDragCols;
            _cachedDragRows = _currentDragRows;
            _cachedDragBlockReason = blockInt;

            string modeLabel = GetToolModeDisplayName(_activeDragMode);
            string chalkTag = _isCurrentDragChalkSnapped ? " [Çırpı İpi Hizalı]" : string.Empty;

            if (_activeDragMode == DragBuildToolMode.MasonryTrowel)
            {
                string blockMsg = GetBlockReasonHudText(_lastBlockReason);
                if (ValidCommittableCount == 0 && !string.IsNullOrEmpty(blockMsg))
                {
                    _cachedDragHud =
                        $"🚫 [{modeLabel}] {blockMsg} ({_currentDragCols}×{_currentDragRows} = {_slotCount} kırmızı) — [ESC] İptal";
                    return _cachedDragHud;
                }
                string warnTag = !string.IsNullOrEmpty(blockMsg) ? $" | ⚠️ {blockMsg}" : string.Empty;
                _cachedDragHud =
                    $"🧱 [{modeLabel}{chalkTag}] {_currentDragCols}×{_currentDragRows} | Geçerli: {ValidCommittableCount}/{_slotCount} (Yeşil:{_greenCount} Sarı:{_yellowCount} Kırmızı:{_redCount}){warnTag} | Maliyet: {_pendingPrimaryCost} Tuğla + {_pendingSecondaryCost} Harç — [Bırak] İnşa Et | [ESC] İptal";
                return _cachedDragHud;
            }

            _cachedDragHud =
                $"🧱 [{modeLabel}{chalkTag}] Geçerli: {ValidCommittableCount}/{_slotCount} (Yeşil:{_greenCount} Sarı:{_yellowCount} Kırmızı:{_redCount}) | Maliyet: {_pendingPrimaryCost} Ana + {_pendingSecondaryCost} Ek — [Sağ Tık Bırak] İnşa Et | [ESC] İptal";
            return _cachedDragHud;
        }

        public static string GetBlockReasonHudText(DragBlockReason reason)
        {
            return reason switch
            {
                DragBlockReason.MissingPrimaryLink => BlockReasonMissingPrimaryLinkText,
                DragBlockReason.MissingSecondaryLink => BlockReasonMissingSecondaryLinkText,
                DragBlockReason.PrimaryStockExhausted => BlockReasonPrimaryStockExhaustedText,
                DragBlockReason.SecondaryStockExhausted => BlockReasonSecondaryStockExhaustedText,
                _ => string.Empty
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static SysVec3 NormalizeHorizontalOrDefault(SysVec3 v, SysVec3 fallback)
        {
            float lenSq = v.X * v.X + v.Z * v.Z;
            if (lenSq > 1e-8f)
            {
                float inv = 1f / MathF.Sqrt(lenSq);
                return new SysVec3(v.X * inv, 0f, v.Z * inv);
            }
            float fLenSq = fallback.X * fallback.X + fallback.Z * fallback.Z;
            if (fLenSq > 1e-8f)
            {
                float invF = 1f / MathF.Sqrt(fLenSq);
                return new SysVec3(fallback.X * invF, 0f, fallback.Z * invF);
            }
            return SysVec3.UnitX;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static SysVec3 SnapHorizontalDirection(SysVec3 horizUnitDir, float stepDeg)
        {
            float angleDeg = MathF.Atan2(horizUnitDir.Z, horizUnitDir.X) * (180.0f / MathF.PI);
            float snappedRad = MathF.Round(angleDeg / stepDeg) * stepDeg * (MathF.PI / 180.0f);
            return new SysVec3(MathF.Cos(snappedRad), 0f, MathF.Sin(snappedRad));
        }

        public static string GetToolModeDisplayName(DragBuildToolMode mode)
        {
            return mode switch
            {
                DragBuildToolMode.MasonryTrowel => "Kâgir Mala Örgüsü",
                DragBuildToolMode.HammerPlankOrFormwork => "Kalas / Kalıp Dizimi",
                DragBuildToolMode.ConcretePour => "Sürekli Beton Dökümü",
                DragBuildToolMode.PlasterOrPaint => "Sıva / Mineral Boya",
                _ => "Yok"
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ComputeTetherMetrics(
            SysVec3 playerPos,
            SysVec3 anchorPos,
            bool upperReachEnabled,
            out float effectiveDistanceM,
            out float floorDeltaM)
        {
            float dx = playerPos.X - anchorPos.X;
            float dy = playerPos.Y - anchorPos.Y;
            float dz = playerPos.Z - anchorPos.Z;
            floorDeltaM = MathF.Abs(dy);

            float horizSq = dx * dx + dz * dz;
            effectiveDistanceM = upperReachEnabled
                ? MathF.Sqrt(horizSq)
                : MathF.Sqrt(horizSq + dy * dy);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ResolveModeCourseGeometry(
            DragBuildToolMode mode,
            SysVec3 rawCourseDir,
            SysVec3 surfaceNormal,
            bool isAshlar,
            bool staggerHalfBlock,
            bool isFormworkPanel,
            out SysVec3 dir,
            out SysVec3 up,
            out SysQuat rotation,
            out SysVec3 slotSizeMeters,
            out float pitchMeters,
            out float staggerOffsetMeters)
        {
            if (mode == DragBuildToolMode.MasonryTrowel)
            {
                // Faz R4.5: Tugla/kesme tas uzun ekseni (+X / HalfExtents.X) dogrudan yatay duvar ekseni `dir` ile
                // birebir hizalanir (Cross(up, dir) det=-1 yansima matrisi yerine kesin +Y eksen acisi;
                // Transform(UnitX, rot) == dir ve UnityQuat * Vector3.right == dir, dot > 0.9999f, 0 B GC).
                up = SysVec3.UnitY;
                dir = NormalizeHorizontalOrDefault(rawCourseDir, SysVec3.UnitX);
                float yawRad = MathF.Atan2(-dir.Z, dir.X);
                rotation = SysQuat.Normalize(SysQuat.CreateFromAxisAngle(SysVec3.UnitY, yawRad));
                CourseAssistPreviewSession.GetMasonryBlockDimensions(isAshlar, out slotSizeMeters, out pitchMeters);
                staggerOffsetMeters = staggerHalfBlock ? (pitchMeters * 0.5f) : 0f;
                return;
            }

            up = CourseAssistPreviewSession.NormalizeDirectionOrDefault(surfaceNormal, SysVec3.UnitY);
            dir = CourseAssistPreviewSession.NormalizeDirectionOrDefault(
                rawCourseDir - up * SysVec3.Dot(rawCourseDir, up),
                SysVec3.UnitX);
            // Sag-el ortonormal taban (det = +1): forward = Cross(right, up) = Cross(dir, up)
            SysVec3 depthAxis = CourseAssistPreviewSession.NormalizeDirectionOrDefault(
                SysVec3.Cross(dir, up),
                SysVec3.UnitZ);
            rotation = CourseAssistPreviewSession.CreateCourseBasisRotation(dir, up, depthAxis);
            staggerOffsetMeters = 0f;

            switch (mode)
            {
                case DragBuildToolMode.HammerPlankOrFormwork:
                    if (isFormworkPanel)
                    {
                        slotSizeMeters = new SysVec3(
                            CourseAssistPreviewSession.DefaultFormworkPanelLengthM,
                            CourseAssistPreviewSession.DefaultFormworkPanelHeightM,
                            CourseAssistPreviewSession.DefaultFormworkPanelThicknessM);
                        pitchMeters = CourseAssistPreviewSession.DefaultFormworkPanelLengthM + OptionalPlankGridPreviewSession.DefaultPlankGapM;
                    }
                    else
                    {
                        slotSizeMeters = new SysVec3(
                            OptionalPlankGridPreviewSession.DefaultPlankWidthM,
                            OptionalPlankGridPreviewSession.DefaultPlankThicknessM,
                            OptionalPlankGridPreviewSession.DefaultPlankLengthM);
                        pitchMeters = OptionalPlankGridPreviewSession.DefaultPlankWidthM + OptionalPlankGridPreviewSession.DefaultPlankGapM;
                    }
                    break;

                case DragBuildToolMode.ConcretePour:
                    slotSizeMeters = new SysVec3(
                        CourseAssistPreviewSession.DefaultConcretePourSegmentLengthM,
                        CourseAssistPreviewSession.DefaultConcretePourSegmentHeightM,
                        CourseAssistPreviewSession.DefaultConcretePourSegmentDepthM);
                    pitchMeters = CourseAssistPreviewSession.DefaultConcretePourSegmentLengthM;
                    break;

                case DragBuildToolMode.PlasterOrPaint:
                default:
                    slotSizeMeters = new SysVec3(
                        CourseAssistPreviewSession.DefaultPlasterSwatchLengthM,
                        CourseAssistPreviewSession.DefaultPlasterSwatchHeightM,
                        CourseAssistPreviewSession.DefaultPlasterSwatchThicknessM);
                    pitchMeters = CourseAssistPreviewSession.DefaultPlasterSwatchLengthM;
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte ComputeCreativeSecondaryCost(
            DragBuildToolMode mode,
            bool isFormworkPanel,
            int mortaredBrickCounter)
        {
            if (mode == DragBuildToolMode.MasonryTrowel)
            {
                return (mortaredBrickCounter % CourseAssistPreviewSession.BricksPerMortarBucket == 0)
                    ? (byte)1
                    : (byte)0;
            }

            if (mode == DragBuildToolMode.HammerPlankOrFormwork && !isFormworkPanel)
            {
                return FastenersPerPlankSlot;
            }

            return 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ResetPreviewCounts()
        {
            _greenCount = 0;
            _yellowCount = 0;
            _redCount = 0;
            _pendingPrimaryCost = 0;
            _pendingSecondaryCost = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void InvalidateTetherHudCache()
        {
            _cachedTetherMode = -1;
            _cachedTetherDecimeters = -1;
            _cachedTetherUpper = -1;
            _cachedTetherPrimaryFlag = -1;
            _cachedTetherSecondaryFlag = -1;
            _cachedTetherHud = string.Empty;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void InvalidateDragHudCache()
        {
            _cachedDragMode = -1;
            _cachedDragTotal = -1;
            _cachedDragGreen = -1;
            _cachedDragYellow = -1;
            _cachedDragRed = -1;
            _cachedDragPrimary = -1;
            _cachedDragSecondary = -1;
            _cachedDragSnap = -1;
            _cachedDragCols = -1;
            _cachedDragRows = -1;
            _cachedDragBlockReason = -1;
            _cachedDragHud = string.Empty;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ResetDrag2DTelemetryCache()
        {
            _lastLogged2DRows = -1;
            _lastLogged2DCols = -1;
            _lastLogged2DHasPrimary = -1;
            _lastLogged2DHasMortar = -1;
            _lastLogged2DValidSlots = -1;
        }
    }
}
