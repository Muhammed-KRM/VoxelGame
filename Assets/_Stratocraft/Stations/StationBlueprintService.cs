#nullable enable
using System;
using System.Numerics;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Stations;
using Stratocraft.Contracts.Telemetry;

namespace Stratocraft.Stations
{
    /// <summary>
    /// StationBlueprintSiteInteractable icin 0-GC komut kodlari.
    /// </summary>
    public enum StationBlueprintCommandCode : byte
    {
        None = 0,
        DeliverHeldComponent = 1,
        BeginAssembly = 2,
        DismantleSite = 3,
        BlockedWrongMaterial = 4,
        BlockedEmptyHand = 5,
        BlockedAssembling = 6
    }

    /// <summary>
    /// [B] tum istasyonlar icin tekil seffaf yerlesim plani, ayri ayri hayalet parca yuvalari,
    /// yesil tik takibi ve kisa montaj animasyonu servisi (saf C#, 0-GC, .NET 10 + Unity 6 ortak).
    /// </summary>
    public sealed class StationBlueprintService : IStationBlueprintService
    {
        public const int MaxActiveSites = 32;
        public const int MaxSlotsPerSite = 8;
        public const float DefaultAssemblyDurationSec = 1.50f;
        public const byte TargetKindStationBlueprint = 42;

        private struct SiteRecord
        {
            public bool IsActive;
            public uint SiteId;
            public StationBlueprintKind Kind;
            public StationBlueprintStage Stage;
            public Vector3 WorldPosition;
            public float YawDegrees;
            public byte TotalSlotCount;
            public byte FilledSlotCount;
            public ushort FilledSlotMask;
            public float AssemblyElapsedSec;
            public float AssemblyDurationSec;
            public uint SpawnedStationEntityId;
            public ushort D0, D1, D2, D3, D4, D5, D6, D7;
            public byte I0, I1, I2, I3, I4, I5, I6, I7;

            public readonly ushort GetDelivered(int idx) => idx switch
            {
                0 => D0, 1 => D1, 2 => D2, 3 => D3,
                4 => D4, 5 => D5, 6 => D6, 7 => D7,
                _ => 0
            };

            public readonly InventoryItemKind GetDeliveredItem(int idx) => idx switch
            {
                0 => (InventoryItemKind)I0, 1 => (InventoryItemKind)I1,
                2 => (InventoryItemKind)I2, 3 => (InventoryItemKind)I3,
                4 => (InventoryItemKind)I4, 5 => (InventoryItemKind)I5,
                6 => (InventoryItemKind)I6, 7 => (InventoryItemKind)I7,
                _ => InventoryItemKind.Empty
            };

            public void SetDelivered(int idx, ushort count, InventoryItemKind item)
            {
                switch (idx)
                {
                    case 0: D0 = count; I0 = (byte)item; break;
                    case 1: D1 = count; I1 = (byte)item; break;
                    case 2: D2 = count; I2 = (byte)item; break;
                    case 3: D3 = count; I3 = (byte)item; break;
                    case 4: D4 = count; I4 = (byte)item; break;
                    case 5: D5 = count; I5 = (byte)item; break;
                    case 6: D6 = count; I6 = (byte)item; break;
                    case 7: D7 = count; I7 = (byte)item; break;
                }
            }
        }

        private readonly SiteRecord[] _sites = new SiteRecord[MaxActiveSites];
        private IActionTraceSink? _traceSink;
        private uint _nextSiteId = 1u;
        private StationBlueprintKind _previewKind = StationBlueprintKind.None;
        private float _previewYawDeg;
        private float _assemblyDurationSec;

        public bool HasActivePreview => _previewKind != StationBlueprintKind.None;
        public StationBlueprintKind ActivePreviewKind => _previewKind;
        public float ActivePreviewYawDegrees => _previewYawDeg;
        public float AssemblyDurationSec
        {
            get => _assemblyDurationSec;
            set => _assemblyDurationSec = value < 0.05f ? 0.05f : value;
        }

        public int ActiveSiteCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _sites.Length; i++)
                {
                    if (_sites[i].IsActive) count++;
                }
                return count;
            }
        }

        public StationBlueprintService(
            IActionTraceSink? traceSink = null,
            float assemblyDurationSec = DefaultAssemblyDurationSec)
        {
            _traceSink = traceSink;
            _assemblyDurationSec = assemblyDurationSec < 0.05f ? DefaultAssemblyDurationSec : assemblyDurationSec;
        }

        public void SetTraceSink(IActionTraceSink? traceSink) => _traceSink = traceSink;
        public static string GetStationDisplayNameTr(StationBlueprintKind kind) => StationBlueprintCatalog.GetDisplayNameTr(kind);
        public static Vector3 GetStationFootprintHalfExtents(StationBlueprintKind kind) => StationBlueprintCatalog.GetFootprintHalfExtents(kind);
        public static ReadOnlySpan<StationBlueprintSlotSpec> GetSlotSpecsSpan(StationBlueprintKind kind) => StationBlueprintCatalog.GetSlotSpecsSpan(kind);

        public bool BeginPlacementPreview(StationBlueprintKind kind, float initialYawDeg, int frameIndex = 0)
        {
            if (!StationBlueprintKindExtensions.IsSupportedArchitecturalStation(kind))
            {
                RecordStationTrace(
                    frameIndex,
                    0u,
                    StationBlueprintStage.Empty,
                    StationBlueprintStage.Empty,
                    StationBlueprintReasonCodes.InvalidKind,
                    (int)kind,
                    ActionTraceOutcome.FailedValidation);
                return false;
            }

            StationBlueprintStage prev = HasActivePreview ? StationBlueprintStage.PreviewGhost : StationBlueprintStage.Empty;
            _previewKind = kind;
            _previewYawDeg = NormalizeYaw(initialYawDeg);
            RecordStationTrace(
                frameIndex,
                0u,
                prev,
                StationBlueprintStage.PreviewGhost,
                StationBlueprintReasonCodes.None,
                (int)kind,
                ActionTraceOutcome.Executed);
            return true;
        }

        public bool RotatePreview(float deltaYawDeg = 45f, int frameIndex = 0)
        {
            if (!HasActivePreview) return false;
            _previewYawDeg = NormalizeYaw(_previewYawDeg + deltaYawDeg);
            RecordStationTrace(
                frameIndex,
                0u,
                StationBlueprintStage.PreviewGhost,
                StationBlueprintStage.PreviewGhost,
                StationBlueprintReasonCodes.None,
                (int)MathF.Round(_previewYawDeg),
                ActionTraceOutcome.Executed);
            return true;
        }

        public bool CancelPreview(int frameIndex = 0)
        {
            if (!HasActivePreview) return false;
            StationBlueprintKind cancelledKind = _previewKind;
            _previewKind = StationBlueprintKind.None;
            RecordStationTrace(
                frameIndex,
                0u,
                StationBlueprintStage.PreviewGhost,
                StationBlueprintStage.Cancelled,
                StationBlueprintReasonCodes.CancelledByPlayer,
                (int)cancelledKind,
                ActionTraceOutcome.Cancelled);
            return true;
        }

        public bool TryCommitPreviewAt(Vector3 worldPosition, out uint siteId, out string feedback, int frameIndex = 0)
        {
            siteId = 0u;
            if (!HasActivePreview)
            {
                feedback = "Aktif istasyon yerlesim plani yok.";
                RecordStationTrace(
                    frameIndex, 0u, StationBlueprintStage.Empty, StationBlueprintStage.Empty,
                    StationBlueprintReasonCodes.NoActivePreview, 0, ActionTraceOutcome.Blocked);
                return false;
            }

            StationBlueprintKind kind = _previewKind;
            ReadOnlySpan<StationBlueprintSlotSpec> specs = GetSlotSpecsSpan(kind);
            if (specs.Length <= 0 || specs.Length > MaxSlotsPerSite)
            {
                feedback = "Gecersiz istasyon sablonu.";
                RecordStationTrace(
                    frameIndex, 0u, StationBlueprintStage.PreviewGhost, StationBlueprintStage.PreviewGhost,
                    StationBlueprintReasonCodes.InvalidKind, (int)kind, ActionTraceOutcome.FailedValidation);
                return false;
            }

            int freeIdx = FindFreeSiteSlot();
            if (freeIdx < 0)
            {
                feedback = "Aktif istasyon sablonu kapasitesi dolu (32/32).";
                RecordStationTrace(
                    frameIndex, 0u, StationBlueprintStage.PreviewGhost, StationBlueprintStage.PreviewGhost,
                    StationBlueprintReasonCodes.SiteCapacityFull, MaxActiveSites, ActionTraceOutcome.Blocked);
                return false;
            }

            siteId = _nextSiteId++;
            _sites[freeIdx] = new SiteRecord
            {
                IsActive = true,
                SiteId = siteId,
                Kind = kind,
                Stage = StationBlueprintStage.PlacedGhost,
                WorldPosition = worldPosition,
                YawDegrees = _previewYawDeg,
                TotalSlotCount = (byte)specs.Length,
                FilledSlotCount = 0,
                FilledSlotMask = 0,
                AssemblyElapsedSec = 0f,
                AssemblyDurationSec = _assemblyDurationSec,
                SpawnedStationEntityId = 0u
            };
            _previewKind = StationBlueprintKind.None;

            RecordStationTrace(
                frameIndex,
                siteId,
                StationBlueprintStage.PreviewGhost,
                StationBlueprintStage.PlacedGhost,
                StationBlueprintReasonCodes.None,
                specs.Length,
                ActionTraceOutcome.Executed);

            feedback = $"{GetStationDisplayNameTr(kind)} seffaf plani yerlestirildi (0/{specs.Length} parca). Parcalari getirip [E]/[RMB] ile yuvalara dizin.";
            return true;
        }

        public bool TryDeliverMaterial(
            uint siteId,
            InventoryItemKind item,
            ushort count,
            out StationBlueprintDeliveryResult result,
            int frameIndex = 0,
            int preferredSlotIndex = -1)
        {
            int idx = FindSiteIndex(siteId);
            if (idx < 0)
            {
                result = new StationBlueprintDeliveryResult(
                    false, 0, 0, StationBlueprintStage.Empty, StationBlueprintStage.Empty,
                    StationBlueprintReasonCodes.SiteNotFound, "Istasyon plani bulunamadi.");
                RecordStationTrace(
                    frameIndex, siteId, StationBlueprintStage.Empty, StationBlueprintStage.Empty,
                    StationBlueprintReasonCodes.SiteNotFound, (int)item, ActionTraceOutcome.NoTarget, (ushort)item, count);
                return false;
            }

            ref SiteRecord site = ref _sites[idx];
            StationBlueprintStage before = site.Stage;

            if (count == 0 || item == InventoryItemKind.Empty)
            {
                result = new StationBlueprintDeliveryResult(
                    false, 0, 0, before, before,
                    StationBlueprintReasonCodes.ZeroQuantity, "Elinizde yerlestirilecek gecerli parca yok.");
                RecordStationTrace(
                    frameIndex, siteId, before, before,
                    StationBlueprintReasonCodes.ZeroQuantity, 0, ActionTraceOutcome.Blocked, (ushort)item, count);
                return false;
            }

            if (before == StationBlueprintStage.ReadyToAssemble)
            {
                result = new StationBlueprintDeliveryResult(
                    false, 0, 0, before, before,
                    StationBlueprintReasonCodes.AllSlotsAlreadyFilled, "Tum parca yuvalari dolu (yesil tik) — [E] Montaji Tamamla!");
                RecordStationTrace(
                    frameIndex, siteId, before, before,
                    StationBlueprintReasonCodes.AllSlotsAlreadyFilled, site.FilledSlotCount, ActionTraceOutcome.Blocked, (ushort)item, count);
                return false;
            }

            if (before != StationBlueprintStage.PlacedGhost && before != StationBlueprintStage.PartialSlots)
            {
                result = new StationBlueprintDeliveryResult(
                    false, 0, 0, before, before,
                    StationBlueprintReasonCodes.InvalidStage, "Bu plan su an parca kabul etmiyor.");
                RecordStationTrace(
                    frameIndex, siteId, before, before,
                    StationBlueprintReasonCodes.InvalidStage, (int)before, ActionTraceOutcome.Blocked, (ushort)item, count);
                return false;
            }

            ReadOnlySpan<StationBlueprintSlotSpec> specs = GetSlotSpecsSpan(site.Kind);
            int matchedSlot = -1;

            if (preferredSlotIndex >= 0 && preferredSlotIndex < specs.Length)
            {
                ushort deliveredPref = site.GetDelivered(preferredSlotIndex);
                if (deliveredPref < specs[preferredSlotIndex].RequiredCount && specs[preferredSlotIndex].AcceptsItem(item))
                {
                    matchedSlot = preferredSlotIndex;
                }
            }

            if (matchedSlot < 0)
            {
                for (int s = 0; s < specs.Length; s++)
                {
                    if (site.GetDelivered(s) < specs[s].RequiredCount && specs[s].AcceptsItem(item))
                    {
                        matchedSlot = s;
                        break;
                    }
                }
            }

            if (matchedSlot < 0)
            {
                string neededLabel = TryGetNextMissingSlotInternal(in site, specs, out StationBlueprintSlotSpec nextMissing)
                    ? nextMissing.LabelTr
                    : "Bilesen";
                result = new StationBlueprintDeliveryResult(
                    false, 0, 0, before, before,
                    StationBlueprintReasonCodes.WrongMaterial,
                    $"Yanlis malzeme! Bu yuva icin gereken: {neededLabel}.");
                RecordStationTrace(
                    frameIndex, siteId, before, before,
                    StationBlueprintReasonCodes.WrongMaterial, (int)item, ActionTraceOutcome.Blocked, (ushort)item, count);
                return false;
            }

            ref readonly StationBlueprintSlotSpec slotSpec = ref specs[matchedSlot];
            ushort curDelivered = site.GetDelivered(matchedSlot);
            ushort remainingNeed = (ushort)(slotSpec.RequiredCount - curDelivered);
            ushort toConsume = count < remainingNeed ? count : remainingNeed;
            ushort nextDelivered = (ushort)(curDelivered + toConsume);
            site.SetDelivered(matchedSlot, nextDelivered, item);

            if (nextDelivered >= slotSpec.RequiredCount)
            {
                ushort bit = (ushort)(1 << matchedSlot);
                if ((site.FilledSlotMask & bit) == 0)
                {
                    site.FilledSlotMask |= bit;
                    site.FilledSlotCount++;
                }
            }

            StationBlueprintStage after = site.FilledSlotCount >= site.TotalSlotCount
                ? StationBlueprintStage.ReadyToAssemble
                : StationBlueprintStage.PartialSlots;
            site.Stage = after;

            RecordStationTrace(
                frameIndex,
                siteId,
                before,
                after,
                StationBlueprintReasonCodes.None,
                (matchedSlot << 8) | site.FilledSlotCount,
                ActionTraceOutcome.Executed,
                (ushort)item,
                toConsume);

            string fb = after == StationBlueprintStage.ReadyToAssemble
                ? $"{slotSpec.LabelTr} yerlestirildi ({site.FilledSlotCount}/{site.TotalSlotCount} YESIL TIK)! [E] Montaji Tamamla!"
                : $"{slotSpec.LabelTr} yerlestirildi ({site.FilledSlotCount}/{site.TotalSlotCount} yesil tik).";

            result = new StationBlueprintDeliveryResult(
                true,
                (byte)matchedSlot,
                toConsume,
                before,
                after,
                StationBlueprintReasonCodes.None,
                fb);
            return true;
        }

        public bool TryBeginAssembly(uint siteId, out string feedback, int frameIndex = 0)
        {
            int idx = FindSiteIndex(siteId);
            if (idx < 0)
            {
                feedback = "Montaj yapilacak istasyon plani bulunamadi.";
                RecordStationTrace(
                    frameIndex, siteId, StationBlueprintStage.Empty, StationBlueprintStage.Empty,
                    StationBlueprintReasonCodes.SiteNotFound, 0, ActionTraceOutcome.NoTarget);
                return false;
            }

            ref SiteRecord site = ref _sites[idx];
            StationBlueprintStage before = site.Stage;

            if (before == StationBlueprintStage.Assembling)
            {
                feedback = "Montaj zaten devam ediyor...";
                RecordStationTrace(
                    frameIndex, siteId, before, before,
                    StationBlueprintReasonCodes.AlreadyAssembling, 0, ActionTraceOutcome.Blocked);
                return false;
            }

            if (before != StationBlueprintStage.ReadyToAssemble || site.FilledSlotCount < site.TotalSlotCount)
            {
                feedback = $"Tum parcalar tamamlanmadi ({site.FilledSlotCount}/{site.TotalSlotCount}) — once eksik yuvalari doldurun.";
                RecordStationTrace(
                    frameIndex, siteId, before, before,
                    StationBlueprintReasonCodes.MissingRequiredSlots, site.FilledSlotCount, ActionTraceOutcome.Blocked);
                return false;
            }

            site.Stage = StationBlueprintStage.Assembling;
            site.AssemblyElapsedSec = 0f;
            if (site.AssemblyDurationSec < 0.05f) site.AssemblyDurationSec = _assemblyDurationSec;

            RecordStationTrace(
                frameIndex,
                siteId,
                before,
                StationBlueprintStage.Assembling,
                StationBlueprintReasonCodes.None,
                site.TotalSlotCount,
                ActionTraceOutcome.Executed);

            feedback = $"{GetStationDisplayNameTr(site.Kind)} montaji basladi...";
            return true;
        }

        public int StepAssembly(float deltaTimeSec, Span<StationBlueprintSnapshot> completedOut, int frameIndex = 0)
        {
            if (deltaTimeSec <= 0f) return 0;
            int completedCount = 0;

            for (int i = 0; i < _sites.Length; i++)
            {
                if (!_sites[i].IsActive || _sites[i].Stage != StationBlueprintStage.Assembling) continue;

                ref SiteRecord site = ref _sites[i];
                site.AssemblyElapsedSec += deltaTimeSec;
                if (site.AssemblyElapsedSec < site.AssemblyDurationSec) continue;

                site.AssemblyElapsedSec = site.AssemblyDurationSec;
                site.Stage = StationBlueprintStage.Completed;

                RecordStationTrace(
                    frameIndex,
                    site.SiteId,
                    StationBlueprintStage.Assembling,
                    StationBlueprintStage.Completed,
                    StationBlueprintReasonCodes.None,
                    (int)site.Kind,
                    ActionTraceOutcome.Executed);

                if (completedCount < completedOut.Length)
                {
                    completedOut[completedCount] = BuildSnapshot(in site);
                }
                completedCount++;
            }

            return completedCount;
        }

        public bool TryMarkCompletedSpawned(uint siteId, uint spawnedStationEntityId, int frameIndex = 0)
        {
            int idx = FindSiteIndex(siteId);
            if (idx < 0) return false;

            ref SiteRecord site = ref _sites[idx];
            if (site.Stage != StationBlueprintStage.Completed) return false;

            site.SpawnedStationEntityId = spawnedStationEntityId;
            site.IsActive = false;

            RecordStationTrace(
                frameIndex,
                siteId,
                StationBlueprintStage.Completed,
                StationBlueprintStage.Completed,
                StationBlueprintReasonCodes.None,
                (int)spawnedStationEntityId,
                ActionTraceOutcome.Executed);
            return true;
        }

        public bool TryCancelOrDismantleSite(uint siteId, out string feedback, int frameIndex = 0)
        {
            int idx = FindSiteIndex(siteId);
            if (idx < 0)
            {
                feedback = string.Empty;
                return false;
            }

            ref SiteRecord site = ref _sites[idx];
            StationBlueprintStage before = site.Stage;
            string name = GetStationDisplayNameTr(site.Kind);
            site.Stage = StationBlueprintStage.Cancelled;
            site.IsActive = false;

            RecordStationTrace(
                frameIndex,
                siteId,
                before,
                StationBlueprintStage.Cancelled,
                StationBlueprintReasonCodes.CancelledByPlayer,
                site.FilledSlotCount,
                ActionTraceOutcome.Cancelled);

            feedback = $"{name} yerlesim plani kaldirildi.";
            return true;
        }

        public int CopyDeliveredItemsForRefund(uint siteId, Span<(InventoryItemKind Item, ushort Count)> destination)
        {
            int idx = FindSiteIndex(siteId);
            if (idx < 0) return 0;

            ref readonly SiteRecord site = ref _sites[idx];
            int copied = 0;
            for (int s = 0; s < site.TotalSlotCount && copied < destination.Length; s++)
            {
                ushort cnt = site.GetDelivered(s);
                InventoryItemKind item = site.GetDeliveredItem(s);
                if (cnt > 0 && item != InventoryItemKind.Empty)
                {
                    destination[copied++] = (item, cnt);
                }
            }
            return copied;
        }

        public bool TryGetSiteSnapshot(uint siteId, out StationBlueprintSnapshot snapshot)
        {
            int idx = FindSiteIndex(siteId);
            if (idx < 0)
            {
                snapshot = default;
                return false;
            }
            snapshot = BuildSnapshot(in _sites[idx]);
            return true;
        }

        public int CopyActiveSiteSnapshots(Span<StationBlueprintSnapshot> destination)
        {
            int written = 0;
            for (int i = 0; i < _sites.Length && written < destination.Length; i++)
            {
                if (_sites[i].IsActive)
                {
                    destination[written++] = BuildSnapshot(in _sites[i]);
                }
            }
            return written;
        }

        public int CopySlotSpecs(StationBlueprintKind kind, Span<StationBlueprintSlotSpec> destination)
        {
            ReadOnlySpan<StationBlueprintSlotSpec> specs = GetSlotSpecsSpan(kind);
            int count = specs.Length < destination.Length ? specs.Length : destination.Length;
            for (int i = 0; i < count; i++)
            {
                destination[i] = specs[i];
            }
            return count;
        }

        public bool TryGetSlotState(uint siteId, int slotIndex, out StationBlueprintSlotState slotState)
        {
            int idx = FindSiteIndex(siteId);
            if (idx < 0 || slotIndex < 0)
            {
                slotState = default;
                return false;
            }

            ref readonly SiteRecord site = ref _sites[idx];
            ReadOnlySpan<StationBlueprintSlotSpec> specs = GetSlotSpecsSpan(site.Kind);
            if (slotIndex >= specs.Length)
            {
                slotState = default;
                return false;
            }

            slotState = new StationBlueprintSlotState(
                (byte)slotIndex,
                site.GetDelivered(slotIndex),
                specs[slotIndex].RequiredCount,
                site.GetDeliveredItem(slotIndex));
            return true;
        }

        public bool TryGetNextMissingSlot(uint siteId, out StationBlueprintSlotSpec missingSpec)
        {
            int idx = FindSiteIndex(siteId);
            if (idx < 0)
            {
                missingSpec = default;
                return false;
            }
            ref readonly SiteRecord site = ref _sites[idx];
            return TryGetNextMissingSlotInternal(in site, GetSlotSpecsSpan(site.Kind), out missingSpec);
        }

        public bool TryFindSiteNearPoint(Vector3 point, float maxDistanceM, out uint siteId)
        {
            siteId = 0u;
            float bestDistSq = maxDistanceM * maxDistanceM;
            for (int i = 0; i < _sites.Length; i++)
            {
                if (!_sites[i].IsActive) continue;
                Vector3 delta = _sites[i].WorldPosition - point;
                float dSq = delta.X * delta.X + delta.Y * delta.Y + delta.Z * delta.Z;
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    siteId = _sites[i].SiteId;
                }
            }
            return siteId != 0u;
        }

        /// <summary>
        /// Prompt == Action degerlendiricisi: hedef istasyon planinin anlik durumuna gore 0-Tofu rozetlerini uretir.
        /// </summary>
        public void EvaluateSiteInteraction(
            uint siteId,
            in InteractionContext ctx,
            ref InteractionEvaluation eval,
            int preferredSlotIndex = -1)
        {
            if (!TryGetSiteSnapshot(siteId, out StationBlueprintSnapshot snap))
            {
                eval.Clear();
                return;
            }
            StationBlueprintInteractionEvaluator.Evaluate(in snap, in ctx, ref eval, preferredSlotIndex);
        }

        private static bool TryGetNextMissingSlotInternal(
            in SiteRecord site,
            ReadOnlySpan<StationBlueprintSlotSpec> specs,
            out StationBlueprintSlotSpec missingSpec)
        {
            for (int s = 0; s < specs.Length; s++)
            {
                if (site.GetDelivered(s) < specs[s].RequiredCount)
                {
                    missingSpec = specs[s];
                    return true;
                }
            }
            missingSpec = default;
            return false;
        }

        private int FindSiteIndex(uint siteId)
        {
            if (siteId == 0u) return -1;
            for (int i = 0; i < _sites.Length; i++)
            {
                if (_sites[i].IsActive && _sites[i].SiteId == siteId) return i;
            }
            return -1;
        }

        private int FindFreeSiteSlot()
        {
            for (int i = 0; i < _sites.Length; i++)
            {
                if (!_sites[i].IsActive) return i;
            }
            return -1;
        }

        private static StationBlueprintSnapshot BuildSnapshot(in SiteRecord site)
        {
            float progress = site.Stage == StationBlueprintStage.Completed
                ? 1f
                : (site.Stage == StationBlueprintStage.Assembling && site.AssemblyDurationSec > 0.01f
                    ? Math.Clamp(site.AssemblyElapsedSec / site.AssemblyDurationSec, 0f, 1f)
                    : 0f);
            return new StationBlueprintSnapshot(
                site.SiteId,
                site.Kind,
                site.Stage,
                site.WorldPosition,
                site.YawDegrees,
                site.TotalSlotCount,
                site.FilledSlotCount,
                site.FilledSlotMask,
                progress,
                site.AssemblyDurationSec,
                site.SpawnedStationEntityId);
        }

        private static float NormalizeYaw(float yawDeg)
        {
            float y = yawDeg % 360f;
            return y < 0f ? y + 360f : y;
        }

        private void RecordStationTrace(
            int frameIndex,
            uint siteId,
            StationBlueprintStage oldState,
            StationBlueprintStage newState,
            ushort reasonCode,
            int numericPayload,
            ActionTraceOutcome outcome,
            ushort heldItemKindId = 0,
            ushort heldCount = 0)
        {
            if (_traceSink == null) return;
            ActionTraceEvent evt = ActionTraceEvent.Create(
                category: ActionTraceCategory.Station,
                frameIndex: frameIndex,
                targetId: siteId,
                oldState: (byte)oldState,
                newState: (byte)newState,
                reasonCode: reasonCode,
                numericPayload: numericPayload,
                outcome: outcome,
                targetKindCode: TargetKindStationBlueprint,
                heldItemKindId: heldItemKindId,
                heldCount: heldCount);
            _traceSink.Record(in evt);
        }
    }
}
