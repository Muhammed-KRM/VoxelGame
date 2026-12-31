#nullable enable
using System;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Stations;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Inventory.Systems;
using Stratocraft.Stations;
using SysVec3 = System.Numerics.Vector3;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// Stage1InteractivePlayController ile Stratocraft.Stations.StationBlueprintService arasindaki
    /// ince 0-GC Unity koprusu: seffaf yerlesim plani ([RMB]/[R]), parca dizme ([E]/[RMB]) +
    /// yesil tik, [K] iptal/iade, [E]/[B] montaj animasyonu -> gercek istasyon spawn ve
    /// 0-Tofu WorldInteractionPromptBuilder rozetleri (sifir ham girdi / sifir harici raycast).
    /// </summary>
    public sealed class Stage1StationBlueprintBridge
    {
        public readonly StationBlueprintService Service = new();
#if UNITY_5_3_OR_NEWER
        private readonly StationBlueprintVisualRuntime _visuals = new();
        private readonly StationBlueprintSnapshot[] _completedScratch = new StationBlueprintSnapshot[4];
        private readonly (InventoryItemKind Item, ushort Count)[] _refundScratch = new (InventoryItemKind, ushort)[StationBlueprintService.MaxSlotsPerSite];
        private InteractionEvaluation _evalScratch;
#endif

        public bool HasActivePreview => Service.HasActivePreview;
        public int ActiveSiteCount => Service.ActiveSiteCount;
        public bool IsConsumingKeyR => Service.HasActivePreview;

        public void AttachTraceSink(IActionTraceSink? sink) => Service.SetTraceSink(sink);

#if UNITY_5_3_OR_NEWER
        /// <summary>
        /// [B] menusunden veya hotbar'dan istasyon secildiginde [F4] Yaratici Mod dahil
        /// ANINDA SIHIRLI SPAWN YAPMAZ: seffaf mavi/sari yerlesim plani acar.
        /// Eger oyuncu halihazirda tum yuvalari dolu (ReadyToAssemble) ayni istasyon planina
        /// bakiyorsa dogrudan "Montaji Tamamla" animasyonunu baslatir!
        /// </summary>
        public bool QueueBlueprintOrStartAimedAssembly(
            StationBlueprintKind kind,
            UnityEngine.Camera? cam,
            Transform playerTr,
            out string feedback)
        {
            if (cam != null && Service.ActiveSiteCount > 0 &&
                _visuals.TryFindAimedSite(
                    Service,
                    SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam),
                    4.5f,
                    out uint aimedSiteId,
                    out _,
                    out _) &&
                Service.TryGetSiteSnapshot(aimedSiteId, out StationBlueprintSnapshot snap) &&
                snap.Kind == kind &&
                snap.Stage == StationBlueprintStage.ReadyToAssemble)
            {
                return Service.TryBeginAssembly(aimedSiteId, out feedback, Time.frameCount);
            }

            float yawDeg = (cam != null ? cam.transform.eulerAngles.y : playerTr.eulerAngles.y) + 180f;
            yawDeg = Mathf.Round(yawDeg / 45f) * 45f;
            if (!Service.BeginPlacementPreview(kind, yawDeg, Time.frameCount))
            {
                feedback = "Gecersiz istasyon sablonu.";
                return false;
            }

            string name = StationBlueprintService.GetStationDisplayNameTr(kind);
            int slotCount = StationBlueprintService.GetSlotSpecsSpan(kind).Length;
            feedback = $"📐 {name} seffaf plani aktif ({slotCount} bilesen yuvasi): [RMB] Plani Yerlestir | [R] 45° Dondur | [ESC] Iptal";
            return true;
        }

        public bool TryCancelPreviewOnEscape(out string feedback)
        {
            if (!Service.HasActivePreview)
            {
                feedback = string.Empty;
                return false;
            }

            string name = StationBlueprintService.GetStationDisplayNameTr(Service.ActivePreviewKind);
            Service.CancelPreview(Time.frameCount);
            feedback = $"❌ {name} yerlesim plani iptal edildi.";
            return true;
        }

        public void StepUpdate(
            float dt,
            bool uiBlocked,
            UnityEngine.Camera? cam,
            Transform playerTr,
            Vector3 previewGroundPos,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1TimberSiteRigController siteRigCtrl,
            Material? sharedVoxelMat,
            out bool consumedRightClick,
            out bool consumedKeyE,
            out bool consumedKeyR,
            out bool consumedKeyK,
            out string feedback)
        {
            consumedRightClick = false;
            consumedKeyE = false;
            consumedKeyR = false;
            consumedKeyK = false;
            feedback = string.Empty;

            // 1) Montaj animasyonlarini ilerlet ve tamamlanan planlari gercek istasyona donustur
            int completedCount = Service.StepAssembly(dt, _completedScratch, Time.frameCount);
            for (int i = 0; i < completedCount; i++)
            {
                ref readonly StationBlueprintSnapshot done = ref _completedScratch[i];
                if (StationBlueprintKindExtensions.TryToArchitecturalStationType(done.Kind, out Stratocraft.Contracts.Interaction.ArchitecturalStationType stType))
                {
                    Vector3 spawnPos = new Vector3(done.WorldPosition.X, done.WorldPosition.Y, done.WorldPosition.Z);
                    if (siteRigCtrl.TrySpawnCompletedStationFromBlueprint(
                            (ArchitecturalStationType)(byte)stType,
                            spawnPos,
                            done.YawDegrees,
                            sharedVoxelMat,
                            out uint spawnedId,
                            out string spawnMsg))
                    {
                        Service.TryMarkCompletedSpawned(done.SiteId, spawnedId, Time.frameCount);
                        feedback = string.IsNullOrEmpty(spawnMsg)
                            ? $"✅ {StationBlueprintService.GetStationDisplayNameTr(done.Kind)} montaji tamamlandi ve calismaya hazir!"
                            : spawnMsg;
                    }
                    else
                    {
                        Service.TryMarkCompletedSpawned(done.SiteId, 0u, Time.frameCount);
                        feedback = spawnMsg;
                    }
                }
            }

            // 2) Seffaf onizleme modundaki girdiler ([R] dondur, [RMB] yere plan birak)
            if (Service.HasActivePreview && !uiBlocked)
            {
                if (Stage1InteractionRouterBridge.IsKeyDown(KeyCode.R))
                {
                    Service.RotatePreview(45f, Time.frameCount);
                    consumedKeyR = true;
                    feedback = $"↻ {StationBlueprintService.GetStationDisplayNameTr(Service.ActivePreviewKind)} plani donduruldu ({Service.ActivePreviewYawDegrees:0}°).";
                }
                else if (DualPlayerInputSource.Shared.GetMouseButtonDown(1))
                {
                    SysVec3 commitPos = new SysVec3(previewGroundPos.x, previewGroundPos.y, previewGroundPos.z);
                    Service.TryCommitPreviewAt(commitPos, out _, out feedback, Time.frameCount);
                    consumedRightClick = true;
                }
            }
            // 3) Yerlestirilmis planla etkilesim ([E]/[RMB] parca koy veya Montaji Tamamla, [K] kaldir)
            else if (!uiBlocked && Service.ActiveSiteCount > 0 && cam != null)
            {
                Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
                if (_visuals.TryFindAimedSite(Service, ray, 4.4f, out uint aimedSiteId, out int aimedSlotIdx, out _))
                {
                    if (Stage1InteractionRouterBridge.IsKeyDown(KeyCode.K))
                    {
                        if (!holsterCtrl.IsCreativeMode)
                        {
                            int refundCnt = Service.CopyDeliveredItemsForRefund(aimedSiteId, _refundScratch);
                            for (int r = 0; r < refundCnt; r++)
                            {
                                holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(
                                    _refundScratch[r].Item, 0, _refundScratch[r].Count, miningCtrl);
                            }
                        }
                        Service.TryCancelOrDismantleSite(aimedSiteId, out feedback, Time.frameCount);
                        consumedKeyK = true;
                    }
                    else
                    {
                        bool pressedE = Stage1InteractionRouterBridge.IsInteractKeyDown();
                        bool pressedRmb = DualPlayerInputSource.Shared.GetMouseButtonDown(1);
                        if (pressedE || pressedRmb)
                        {
                            if (Service.TryGetSiteSnapshot(aimedSiteId, out StationBlueprintSnapshot snap) &&
                                snap.Stage == StationBlueprintStage.ReadyToAssemble)
                            {
                                Service.TryBeginAssembly(aimedSiteId, out feedback, Time.frameCount);
                                consumedKeyE = pressedE;
                                consumedRightClick = pressedRmb;
                            }
                            else
                            {
                                bool delivered = TryDeliverHeldItemToAimedSite(
                                    aimedSiteId, aimedSlotIdx, holsterCtrl, out feedback);
                                if (delivered || pressedE)
                                {
                                    consumedKeyE = pressedE;
                                    consumedRightClick = pressedRmb;
                                }
                            }
                        }
                    }
                }
            }

            // 4) 3B hayalet onizleme, yuva kutulari, yesil tikler ve montaj animasyonunu senkronize et
            _visuals.SyncPreview(Service, previewGroundPos);
            _visuals.SyncActiveSites(Service);
        }

        private bool TryDeliverHeldItemToAimedSite(
            uint siteId,
            int preferredSlotIdx,
            Stage1HolsterAndBackpackController holsterCtrl,
            out string feedback)
        {
            InventoryItemKind offered = InventoryItemKind.Empty;
            ushort offeredCount = 0;
            bool fromPhysicalCarry = false;

            ref PhysicalCarryState carryRef = ref holsterCtrl.CarryCore.PhysicalCarryRef;
            if (carryRef.IsCarrying && carryRef.SubEntryCount > 0 &&
                carryRef.TryGetSubEntry(carryRef.SubEntryCount - 1, out PhysicalCarrySubEntry se) &&
                se.ItemKindId > 0 && se.ItemKindId <= byte.MaxValue)
            {
                offered = (InventoryItemKind)se.ItemKindId;
                offeredCount = (ushort)Mathf.Clamp(se.Count, 1, ushort.MaxValue);
                fromPhysicalCarry = true;
            }
            else
            {
                VisualInventorySlot active = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                if (!active.IsEmpty)
                {
                    offered = active.Kind;
                    offeredCount = (ushort)Mathf.Clamp(active.Count, 1, ushort.MaxValue);
                }
            }

            bool ok = Service.TryDeliverMaterial(
                siteId,
                offered,
                offeredCount,
                out StationBlueprintDeliveryResult res,
                Time.frameCount,
                preferredSlotIdx);
            feedback = res.FeedbackMessage;
            if (!ok) return false;

            if (!holsterCtrl.IsCreativeMode && res.ConsumedCount > 0)
            {
                if (fromPhysicalCarry)
                {
                    carryRef.TryWithdrawLastUnitsWithDetails(res.ConsumedCount, out _, keepEmptyBrickHod: true, emitLog: false);
                }
                else
                {
                    holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(res.ConsumedCount);
                }
            }

            return true;
        }

        public bool TryPopulateAimedPromptBadges(
            UnityEngine.Camera? cam,
            Transform playerTr,
            Stage1HolsterAndBackpackController holsterCtrl,
            WorldInteractionPromptBuilder builder)
        {
            if (builder == null) return false;

            if (Service.HasActivePreview)
            {
                string title = StationBlueprintService.GetStationDisplayNameTr(Service.ActivePreviewKind);
                builder.SetHeaderTitle($"{title} Plani");
                builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PlaceDown, "[RMB]", "Plani Birak", 2);
                builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.CycleMode, "[R]", "Dondur 45", 3);
                builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.DismantleRecycle, "[ESC]", "Iptal", 4);
                return true;
            }

            if (cam == null || Service.ActiveSiteCount <= 0) return false;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            if (!_visuals.TryFindAimedSite(Service, ray, 4.4f, out uint aimedSiteId, out int aimedSlotIdx, out float hitDist))
            {
                return false;
            }

            Vector3 hitPt = ray.origin + ray.direction * hitDist;
            InteractionContext ctx = Stage1InteractionRouterBridge.CreateContext(
                cam, playerTr.position, hitPt, Vector3.up, hitDist, true, holsterCtrl);

            Service.EvaluateSiteInteraction(aimedSiteId, in ctx, ref _evalScratch, aimedSlotIdx);
            if (!string.IsNullOrEmpty(_evalScratch.HeaderTitle))
            {
                if (Service.TryGetSiteSnapshot(aimedSiteId, out StationBlueprintSnapshot snap))
                {
                    builder.SetHeaderTitle($"{_evalScratch.HeaderTitle} ({snap.FilledSlotCount}/{snap.TotalSlotCount})");
                }
                else
                {
                    builder.SetHeaderTitle(_evalScratch.HeaderTitle);
                }
            }

            if (_evalScratch.ActiveHoldProgress01 > 0.01f)
            {
                builder.SetActiveHold(
                    _evalScratch.ActiveHoldProgress01,
                    _evalScratch.ActiveHoldLabel,
                    InteractionActionGlyph.MoldBrick);
                return true;
            }

            for (int i = 0; i < _evalScratch.BadgeCount; i++)
            {
                InteractionBadgeSpec spec = _evalScratch[i];
                var cat = (InteractionPromptCategory)Math.Min((int)spec.PromptCategoryCode, (int)InteractionPromptCategory.BlockedReason);
                var glyph = (InteractionActionGlyph)Math.Min((int)spec.ActionGlyphCode, (int)InteractionActionGlyph.KeyCap);
                builder.SubmitSimple(cat, glyph, spec.KeyBadge, spec.ShortLabel, spec.PriorityRank, spec.IsBlocked, spec.RequiresHold);
            }
            return _evalScratch.BadgeCount > 0;
        }

        public void DisposeAll()
        {
            Service.CancelPreview(Time.frameCount);
            Span<StationBlueprintSnapshot> active = stackalloc StationBlueprintSnapshot[StationBlueprintService.MaxActiveSites];
            int cnt = Service.CopyActiveSiteSnapshots(active);
            for (int i = 0; i < cnt; i++)
            {
                Service.TryCancelOrDismantleSite(active[i].SiteId, out _, Time.frameCount);
            }
            _visuals.Dispose();
        }
#endif
    }
}
