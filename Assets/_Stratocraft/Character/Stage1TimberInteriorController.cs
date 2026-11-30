#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using UnityEngine;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    public enum InteriorFixtureKind : byte
    {
        HingedDoor = 0,
        WindowShutter = 1,
        StoneFireplaceWithChimney = 2,
        SawhorseBench = 3,
        WoodBed = 4,
        StorageChest = 5,
        TableAndBench = 6,
        WallTorchSconce = 7
    }

    /// <summary>
    /// Asama 2: Gercek Yasanabilir Ev Ici Kontrolcusu (0 yeni doku VRAM):
    /// - [E] ile 90° acilip kapanan, [Shift+E] ile icerden surgulenen menteseli ahsap kapi & pencere kepengi
    /// - Yanmaz tas altlik + tas somine + catidan 0.6m tasan baca (isinma + duman/O2)
    /// - Chinking (kil/yosun) derz yalitimi -> EnclosedRoom sicak oda aktiflesmesi
    /// - Bicki / Marangoz Sehpasi (Sawhorse): kutukten balta/keserle kalas, kapi, kepenk, yatak, sandik, masa uretimi
    /// </summary>
    public sealed class Stage1TimberInteriorController
    {
        public sealed class InteriorFixture
        {
            public uint Id;
            public InteriorFixtureKind Kind;
            public Vector3 Position;
            public float BaseYawDeg;
            public float DoorWidthM = 1.90f;
            public bool IsOpenOrLit;
            public bool IsBoltedLocked;
            public bool HasChimney;
            public GameObject? RootGo;
            public Transform? PivotTr;
            public Light? PointLight;
            public int SelectedRecipeIdx;
            public byte SourceSubId;
        }

        private readonly List<InteriorFixture> _fixtures = new(32);
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(256);
        private uint _nextId = 1;
        private CabinInteriorThermalState _lastThermalState;
        private int _chinkedWallsCount;

        public int FixtureCount => _fixtures.Count;
        public CabinInteriorThermalState LastThermalState => _lastThermalState;

        public bool HasNearbySawhorse(Vector3 playerPos, float maxDist = 4.2f)
        {
            return FindNearestSawhorse(playerPos, maxDist) >= 0;
        }

        public int GetSawhorseSelectedRecipeNear(Vector3 playerPos, float maxDist = 4.2f)
        {
            int idx = FindNearestSawhorse(playerPos, maxDist);
            return idx >= 0 ? _fixtures[idx].SelectedRecipeIdx : 0;
        }

        public bool SetSawhorseRecipeNear(Vector3 playerPos, int recipeIdx, out string feedback, float maxDist = 4.2f)
        {
            int idx = FindNearestSawhorse(playerPos, maxDist);
            if (idx < 0)
            {
                feedback = "🪚 Yakında kurulmuş bir Bıçkı Sehpası yok! ([I] Bez Örtü: 2 Yarma Odun + 2 Dal + 2 Lif ile kur)";
                return false;
            }
            int safe = ((recipeIdx % TimberCabinInteriorSystem.SawhorseRecipes.Length) + TimberCabinInteriorSystem.SawhorseRecipes.Length) % TimberCabinInteriorSystem.SawhorseRecipes.Length;
            _fixtures[idx].SelectedRecipeIdx = safe;
            var rec = TimberCabinInteriorSystem.SawhorseRecipes[safe];
            feedback = $"🪚 Bıçkı Sehpası Tarifi: {rec.DisplayName} (Gerekli: {rec.RequiredOakLogs} Odun, {rec.RequiredPlanks} Kalas, {rec.RequiredSticks} Dal, {rec.RequiredFiber} Lif) — [E] Üret!";
            return true;
        }

        private int FindNearestSawhorse(Vector3 playerPos, float maxDist)
        {
            int bestIdx = -1;
            float bestDistSq = maxDist * maxDist;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].Kind != InteriorFixtureKind.SawhorseBench) continue;
                float dSq = (_fixtures[i].Position - playerPos).sqrMagnitude;
                if (dSq < bestDistSq) { bestDistSq = dSq; bestIdx = i; }
            }
            return bestIdx;
        }

        /// <summary>
        /// Kapali Menteseli Ahsap Kapinin icinden gecilmesini onler; [E] ile acildiginda gecit serbest kalir (0 B GC).
        /// </summary>
        public void ResolvePlayerDoorCollision(ref Vector3 playerPos, float playerRadius, float playerHeight)
        {
            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Kind != InteriorFixtureKind.HingedDoor || fx.IsOpenOrLit) continue;
                if (playerPos.y > fx.Position.y + 2.25f || playerPos.y + playerHeight < fx.Position.y) continue;

                Quaternion invRot = Quaternion.Inverse(Quaternion.Euler(0f, fx.BaseYawDeg, 0f));
                Vector3 local = invRot * (playerPos - fx.Position);
                float doorW = fx.DoorWidthM > 0.5f ? fx.DoorWidthM : 1.90f;
                if (local.x >= -playerRadius && local.x <= doorW + playerRadius)
                {
                    float minZ = 0.08f + playerRadius;
                    if (Mathf.Abs(local.z) < minZ)
                    {
                        local.z = local.z >= 0f ? minZ : -minZ;
                        Vector3 pushed = fx.Position + Quaternion.Euler(0f, fx.BaseYawDeg, 0f) * local;
                        playerPos.x = pushed.x;
                        playerPos.z = pushed.z;
                    }
                }
            }
        }

        public void DisposeAll()
        {
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].RootGo != null) UnityEngine.Object.Destroy(_fixtures[i].RootGo);
            }
            _fixtures.Clear();
            _chinkedWallsCount = 0;
        }

        public bool TryDismantleNearestFixtureKeyK(
            Vector3 playerPos,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1RigidTimberBridge? rigidTimberBridge,
            out string feedback)
        {
            feedback = string.Empty;
            int idx = FindNearestFixture(playerPos, 3.0f);
            if (idx < 0) return false;

            InteriorFixture fx = _fixtures[idx];
            if (!isCreativeMode)
            {
                if (fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.FireplaceChimneyKit, 0, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.WallTorchSconce)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.Stick, 0, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.HingedDoor)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.DoorKit, fx.SourceSubId, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.WindowShutter)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.WindowKit, fx.SourceSubId, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.SawhorseBench)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 1, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.WoodBed)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, fx.SourceSubId != 0 ? fx.SourceSubId : (byte)5, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.StorageChest)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 3, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.TableAndBench)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 4, 1, miningCtrl);
                else
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, fx.SourceSubId, 1, miningCtrl);
            }

            if (fx.RootGo != null) UnityEngine.Object.Destroy(fx.RootGo);
            _fixtures.RemoveAt(idx);
            RecomputeThermalState(rigidTimberBridge, playerPos);
            feedback = $"♻️ {fx.Kind} [K] ile güvenle söküldü ve malzemesi çantaya iade edildi!";
            return true;
        }

        /// <summary>
        /// 3 Katli pilot ev kuruldugunda icini yasanabilir kilan temel donanimlari (calisan kapi, tas somine+baca, yatak, bicki sehpasi) monte eder.
        /// </summary>
        public void FurnishPilotCabin(Vector3 cabinOrigin, float groundY, float yawDeg, Material? sharedMat)
        {
            Quaternion rotY = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 ToW(Vector3 local) => new Vector3(cabinOrigin.x, groundY, cabinOrigin.z) + (rotY * local);

            // 1) On giris menteseli ahsap kapi (2.0m aciklik, [E] ac/kapa, [Shift+E] surgu!)
            SpawnFixtureInternal(InteriorFixtureKind.HingedDoor, ToW(new Vector3(-0.95f, 0.35f, -3.20f)), yawDeg, sharedMat, hasChimney: false);
            // 2) Yan pencere ahsap kepengi
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3(-3.80f, 1.35f, -0.85f)), yawDeg + 90f, sharedMat, hasChimney: false);
            // 3) Tas somine + catidan 0.6m tasan baca (sol arka kose)
            SpawnFixtureInternal(InteriorFixtureKind.StoneFireplaceWithChimney, ToW(new Vector3(-2.65f, 0.42f, 2.25f)), yawDeg, sharedMat, hasChimney: true);
            // 4) Ahsap yatak (1. kat sol taraf - [E] SpawnPoint)
            SpawnFixtureInternal(InteriorFixtureKind.WoodBed, ToW(new Vector3(-2.30f, 0.42f, -0.85f)), yawDeg, sharedMat, hasChimney: false);
            // 5) Bicki / Marangoz Sehpasi (1. kat orta-sag - kalas/mobilya uretimi)
            SpawnFixtureInternal(InteriorFixtureKind.SawhorseBench, ToW(new Vector3(0.25f, 0.42f, 1.45f)), yawDeg, sharedMat, hasChimney: false);
            // 6) Duvar mesale askisi
            SpawnFixtureInternal(InteriorFixtureKind.WallTorchSconce, ToW(new Vector3(-3.42f, 2.15f, 0.25f)), yawDeg, sharedMat, hasChimney: false);

            RecomputeThermalState();
        }

        /// <summary>
        /// Survival'da oyuncu tarafindan Bicki Sehpasi, Tas Somine, Yatak, Sandik, Masa veya Kapi yerlestirir.
        /// </summary>
        public bool TryPlaceInteriorFixture(
            InteriorFixtureKind kind,
            Vector3 worldPos,
            float yawDeg,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Material? sharedMat,
            out string feedback,
            Stage1RigidTimberBridge? rigidTimberBridge = null)
        {
            float doorWidth = kind == InteriorFixtureKind.WindowShutter ? 1.70f : 1.90f;
            float doorHeight = kind == InteriorFixtureKind.WindowShutter ? 1.05f : 2.20f;
            float chimneyTopLocalY = 4.20f;
            if (rigidTimberBridge != null)
            {
                if (kind == InteriorFixtureKind.HingedDoor)
                {
                    if (rigidTimberBridge.TryMeasureDoorwayClearSpanAndHeight(worldPos, out float measuredSpan, out float measuredH, out Vector3 hingePos, out float alignedYaw))
                    {
                        doorWidth = measuredSpan;
                        doorHeight = measuredH;
                        worldPos = hingePos;
                        yawDeg = alignedYaw;
                    }
                    else
                    {
                        feedback = "⚠️ Burada açık bir kapı boşluğu yok (önce iki kapı direği arasını en az 1.85m yüksekliğe kadar açık bırakın)!";
                        return false;
                    }
                }
                else if (kind == InteriorFixtureKind.WindowShutter)
                {
                    if (rigidTimberBridge.TryMeasureWindowClearSpanAndHeight(worldPos, out float winSpan, out float winH, out Vector3 winHingePos, out float winYaw))
                    {
                        doorWidth = winSpan;
                        doorHeight = winH;
                        worldPos = winHingePos;
                        yawDeg = winYaw;
                    }
                }
                else if (kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    float roofTopWorldY = rigidTimberBridge.SampleHighestRoofTopYNear(worldPos.x, worldPos.z, worldPos.y);
                    chimneyTopLocalY = Mathf.Clamp((roofTopWorldY - worldPos.y) + 0.65f, 3.80f, 15.50f);
                }
            }

            byte placedSubId = 0;
            if (!isCreativeMode && !TryConsumeFixtureMaterials(kind, holster, out string miss, out placedSubId))
            {
                feedback = miss;
                return false;
            }

            InteriorFixture spawned = SpawnFixtureInternal(
                kind,
                worldPos,
                yawDeg,
                sharedMat,
                hasChimney: kind == InteriorFixtureKind.StoneFireplaceWithChimney,
                doorWidthM: doorWidth,
                chimneyTopLocalY: chimneyTopLocalY,
                doorHeightM: doorHeight);
            spawned.SourceSubId = placedSubId;
            RecomputeThermalState(rigidTimberBridge, worldPos);
            feedback = kind == InteriorFixtureKind.HingedDoor
                ? $"🚪 {(placedSubId == 3 ? "İlkel Örgü Kapı" : "Menteşeli Ahşap Kapı")} ({doorWidth:F2}×{doorHeight:F2}m açıklığa sıfıra sıfır) monte edildi! [E] 90° Aç/Kapa | [Shift+E] İç Sürgü."
                : $"🏠 {kind} yerleştirildi! Yaklaşıp [E] ile kullanabilirsiniz.";
            return true;
        }

        /// <summary>
        /// [E] / [Shift+E] ile kapi ac-kapa/surgule, kepenk ac-kapa, somine yak/sondur, yatakta SpawnPoint kaydet,
        /// Bicki Sehpasinda [Shift+E]/[E] ile kalas & kiriş uret veya elde kil/lif varken 3B Chinking derz yalitimi uygula!
        /// </summary>
        public bool TryInteract(
            Vector3 playerPos,
            bool shiftHeld,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string feedback,
            Stage1RigidTimberBridge? rigidTimberBridge = null)
        {
            feedback = string.Empty;

            // 1) Elde Kil veya Lif varken GERCEK 3B Chinking (derz yalitimi seridi) uygulama — yalnizca yakinda sivanmamis duvar kutugu varsa (veya 2.2m dibimizde etkilesimli somine/kapi yoksa) devreye girer!
            VisualInventorySlot held = holster.InventoryUi.GetActiveHotbarSlot();
            int nearInteractiveFixture = FindNearestFixture(playerPos, 2.25f);
            if (!shiftHeld && !held.IsEmpty &&
                (held.Kind == InventoryItemKind.ClayLump || held.Kind == InventoryItemKind.PlantFiber))
            {
                int newlyChinked = rigidTimberBridge != null
                    ? rigidTimberBridge.ApplyVisualChinkingNear(playerPos, 5.5f, out int totalNear, out int chinkedNear)
                    : 0;
                if (newlyChinked > 0 || (nearInteractiveFixture < 0 && _fixtures.Count > 0 && FindNearestFixture(playerPos, 6.5f) >= 0 && _chinkedWallsCount < 20))
                {
                    if (!isCreativeMode) holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                    _chinkedWallsCount = Mathf.Min(20, _chinkedWallsCount + Mathf.Max(4, newlyChinked));
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = $"🧱 3B Kütük Derz Yalıtımı (Chinking) sıvandı! Sızdırmazlık: %{_lastThermalState.SealFactor01 * 100f:0} | İç Isı Farkı: +{_lastThermalState.IndoorTempDeltaC:F1}°C" +
                               (_lastThermalState.IsEnclosedWarmRoom ? " (✅ SICAK KAPALI ODA AKTİF!)" : "");
                    return true;
                }
            }

            int idx = FindNearestFixture(playerPos, 3.0f);
            if (idx < 0) return false;
            InteriorFixture fx = _fixtures[idx];

            switch (fx.Kind)
            {
                case InteriorFixtureKind.HingedDoor:
                case InteriorFixtureKind.WindowShutter:
                    if (shiftHeld)
                    {
                        fx.IsBoltedLocked = !fx.IsBoltedLocked;
                        feedback = fx.IsBoltedLocked ? "🔒 İç sürgü kilitlendi! (Sökmek için [K])" : "🔓 İç sürgü açıldı. (Sökmek için [K])";
                        return true;
                    }
                    if (fx.IsBoltedLocked)
                    {
                        feedback = "🔒 Kapı/kepenk sürgülü! Açmak için önce [Shift+E] ile sürgüyü çekin (Sök: [K]).";
                        return true;
                    }
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PivotTr != null)
                    {
                        fx.PivotTr.localRotation = Quaternion.Euler(0f, fx.IsOpenOrLit ? -90f : 0f, 0f);
                    }
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = fx.IsOpenOrLit
                        ? $"🚪 {(fx.Kind == InteriorFixtureKind.HingedDoor ? "Kapı" : "Kepenk")} içe doğru açıldı (Oda yalıtımı: %{_lastThermalState.SealFactor01 * 100f:0} | Sök: [K])."
                        : $"🚪 {(fx.Kind == InteriorFixtureKind.HingedDoor ? "Kapı" : "Kepenk")} kapatıldı (Oda yalıtımı: %{_lastThermalState.SealFactor01 * 100f:0} | Sök: [K]).";
                    return true;

                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PointLight != null) fx.PointLight.enabled = fx.IsOpenOrLit;
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = fx.IsOpenOrLit
                        ? $"🔥 Taş şömine yakıldı! Baca çekişi aktif | İç Isı: +{_lastThermalState.IndoorTempDeltaC:F1}°C | Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0}" +
                          (_lastThermalState.IsEnclosedWarmRoom ? " (✅ SICAK KAPALI ODA!)" : "")
                        : "💨 Taş şömine söndürüldü. (Sökmek için [K])";
                    return true;

                case InteriorFixtureKind.WoodBed:
                    feedback = "🛏️ Yatak dinlenme & Yeniden Doğma Noktası (SpawnPoint) bu eve kaydedildi! (Sökmek için [K])";
                    return true;

                case InteriorFixtureKind.SawhorseBench:
                    if (shiftHeld)
                    {
                        fx.SelectedRecipeIdx = (fx.SelectedRecipeIdx + 1) % TimberCabinInteriorSystem.SawhorseRecipes.Length;
                        var nextRec = TimberCabinInteriorSystem.SawhorseRecipes[fx.SelectedRecipeIdx];
                        feedback = $"🪚 Bıçkı Sehpası Tarifi [Shift+E]: {nextRec.DisplayName} (Gerekli: {nextRec.RequiredOakLogs} Odun, {nextRec.RequiredPlanks} Kalas, {nextRec.RequiredSticks} Dal, {nextRec.RequiredFiber} Lif) | Üret: [E] | Sök: [K]";
                        return true;
                    }
                    var rec = TimberCabinInteriorSystem.SawhorseRecipes[fx.SelectedRecipeIdx];
                    if (!isCreativeMode)
                    {
                        var ui = holster.InventoryUi;
                        int haveWood = ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true)
                                     + ui.CountItemInInventory(InventoryItemKind.LogDebarked, 0, ignoreSubId: true)
                                     + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.OakWood);
                        int havePlanks = ui.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true)
                                       + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.WoodPlank);
                        int haveSticks = ui.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true);
                        int haveFiber = ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);

                        if (haveWood < rec.RequiredOakLogs || havePlanks < rec.RequiredPlanks ||
                            haveSticks < rec.RequiredSticks || haveFiber < rec.RequiredFiber)
                        {
                            feedback = $"🪚 {rec.DisplayName} için eksik malzeme! Gerekli: " +
                                       $"{rec.RequiredOakLogs} Odun ({haveWood}), {rec.RequiredPlanks} Kalas ({havePlanks}), " +
                                       $"{rec.RequiredSticks} Dal ({haveSticks}), {rec.RequiredFiber} Lif ({haveFiber}) | Tarif: [Shift+E]";
                            return true;
                        }

                        ConsumeSawhorseWood(ui, rec.RequiredOakLogs, miningCtrl);
                        ConsumeSawhorsePlanks(ui, rec.RequiredPlanks, miningCtrl);
                        if (rec.RequiredSticks > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, rec.RequiredSticks, miningCtrl, ignoreSubId: true);
                        if (rec.RequiredFiber > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, rec.RequiredFiber, miningCtrl, ignoreSubId: true);
                    }
                    switch (rec.Kind)
                    {
                        case TimberInteriorCraftKind.WoodPlanks4:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.TimberPlank, 0, 4, miningCtrl);
                            feedback = "🪚 Bıçkı Sehpasında biçildi: +4x Ahşap Kalas! (Döşeme / Çatı / Kit üretimi | Sök: [K])";
                            break;
                        case TimberInteriorCraftKind.HingedWoodDoor:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.DoorKit, 0, 1, miningCtrl);
                            feedback = "🚪 Bıçkı Sehpasında üretildi: +1x Menteşeli Ev Kapısı Kiti! (Kapı açıklığına [B]/[T] veya elden tak)";
                            break;
                        case TimberInteriorCraftKind.WindowShutter:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.WindowKit, 0, 1, miningCtrl);
                            feedback = "🪟 Bıçkı Sehpasında üretildi: +1x Ahşap Kepenkli Pencere Kiti!";
                            break;
                        case TimberInteriorCraftKind.StairFlightKit:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.StairKit, 0, 1, miningCtrl);
                            feedback = "🪜 Bıçkı Sehpasında üretildi: +1x Kat Merdiveni Kiti (13 Basamak)!";
                            break;
                        case TimberInteriorCraftKind.BedFrame:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 5, 1, miningCtrl);
                            feedback = "🛏️ Bıçkı Sehpasında üretildi: +1x Ahşap Yatak Kiti (SpawnPoint)!";
                            break;
                        case TimberInteriorCraftKind.StorageChest:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 3, 1, miningCtrl);
                            feedback = "📦 Bıçkı Sehpasında üretildi: +1x Ahşap Eşya Sandığı Kiti!";
                            break;
                        case TimberInteriorCraftKind.TableAndBench:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 4, 1, miningCtrl);
                            feedback = "🪑 Bıçkı Sehpasında üretildi: +1x Masa & Bank Kiti!";
                            break;
                        case TimberInteriorCraftKind.WoodenPulleyWheel:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.RopeAndPulley, 0, 1, miningCtrl);
                            feedback = "⚙️ Bıçkı Sehpasında üretildi: +1x Halat & Ahşap Makara Çarkı!";
                            break;
                        default:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 0, 1, miningCtrl);
                            feedback = $"🪚 Bıçkı Sehpasında üretildi: +1x {rec.DisplayName} Kiti!";
                            break;
                    }
                    return true;

                case InteriorFixtureKind.StorageChest:
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    feedback = fx.IsOpenOrLit
                        ? "📦 Ahşap Eşya Sandığı açıldı! ([I] ile çantanızı düzenleyebilir, [K] ile sandığı sökebilirsiniz)"
                        : "📦 Ahşap Eşya Sandığı kapatıldı. (Sökmek için [K])";
                    return true;

                case InteriorFixtureKind.WallTorchSconce:
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PointLight != null) fx.PointLight.enabled = fx.IsOpenOrLit;
                    feedback = fx.IsOpenOrLit ? "🔥 Duvar meşalesi yakıldı!" : "💨 Duvar meşalesi söndürüldü.";
                    return true;

                default:
                    return false;
            }
        }

        public CabinInteriorThermalState EvaluatePlayerThermalShelter(Vector3 playerPos, Stage1RigidTimberBridge? rigidTimberBridge, out bool blocksWind)
        {
            RecomputeThermalState(rigidTimberBridge, playerPos);
            blocksWind = _lastThermalState.HasRoofOverhead != 0 && _lastThermalState.SealFactor01 >= 0.45f;
            return _lastThermalState;
        }

        private void RecomputeThermalState(Stage1RigidTimberBridge? rigidTimberBridge = null, Vector3 refPos = default)
        {
            int openings = 0, closed = 0;
            bool litFire = false, hasChimney = false;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                var f = _fixtures[i];
                if (f.Kind == InteriorFixtureKind.HingedDoor || f.Kind == InteriorFixtureKind.WindowShutter)
                {
                    openings++;
                    if (!f.IsOpenOrLit) closed++;
                }
                else if (f.Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    if (f.IsOpenOrLit) litFire = true;
                    if (f.HasChimney) hasChimney = true;
                }
            }

            int totalLogs = 20;
            int chinkedLogs = _chinkedWallsCount;
            bool hasRoof = true;

            if (rigidTimberBridge != null && rigidTimberBridge.ActivePieceCount > 0)
            {
                Vector3 samplePos = refPos.sqrMagnitude > 0.01f ? refPos : (_fixtures.Count > 0 ? _fixtures[0].Position + Vector3.up * 1.0f : Vector3.zero);
                rigidTimberBridge.EvaluateRealCabinEnclosure(samplePos, out int realWalls, out int realChinked, out bool realRoof, out int enclosedDirs);
                if (realWalls > 0)
                {
                    totalLogs = Mathf.Max(12, realWalls);
                    chinkedLogs = enclosedDirs >= 4 ? Mathf.Max(realChinked, _chinkedWallsCount) : realChinked;
                    hasRoof = realRoof && enclosedDirs >= 4;
                }
            }

            _lastThermalState = new CabinInteriorThermalState
            {
                TotalWallLogs = totalLogs,
                ChinkedWallLogs = Mathf.Min(totalLogs, chinkedLogs),
                TotalOpenings = openings,
                ClosedDoorsOrShutters = closed,
                HasRoofOverhead = hasRoof ? (byte)1 : (byte)0,
                HasLitFireplace = litFire ? (byte)1 : (byte)0,
                HasRoofChimneyFlue = hasChimney ? (byte)1 : (byte)0
            };
            TimberCabinInteriorSystem.EvaluateCabinThermalAndSmoke(ref _lastThermalState);
        }

        private int FindNearestFixture(Vector3 pos, float maxDist)
        {
            int best = -1;
            float bestSq = maxDist * maxDist;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                float dSq = (_fixtures[i].Position - pos).sqrMagnitude;
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    best = i;
                }
            }
            return best;
        }

        private InteriorFixture SpawnFixtureInternal(
            InteriorFixtureKind kind,
            Vector3 pos,
            float yawDeg,
            Material? sharedMat,
            bool hasChimney,
            float doorWidthM = 1.90f,
            float chimneyTopLocalY = 12.20f,
            float doorHeightM = 2.20f)
        {
            uint id = _nextId++;
            float clampedDoorW = Mathf.Clamp(doorWidthM, 0.85f, 3.00f);
            float clampedDoorH = kind == InteriorFixtureKind.WindowShutter
                ? Mathf.Clamp(doorHeightM, 0.65f, 1.85f)
                : Mathf.Clamp(doorHeightM, 1.80f, 2.65f);
            float clampedChimneyTop = Mathf.Clamp(chimneyTopLocalY, 3.80f, 16.5f);
            var fx = new InteriorFixture
            {
                Id = id,
                Kind = kind,
                Position = pos,
                BaseYawDeg = yawDeg,
                DoorWidthM = clampedDoorW,
                HasChimney = hasChimney
            };

            GameObject root = new GameObject($"Interior_{kind}_{id}");
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            fx.RootGo = root;

            GameObject visualTarget = root;
            if (kind == InteriorFixtureKind.HingedDoor || kind == InteriorFixtureKind.WindowShutter)
            {
                GameObject pivot = new GameObject("HingePivot");
                pivot.transform.SetParent(root.transform, false);
                fx.PivotTr = pivot.transform;
                visualTarget = pivot;
            }

            _meshScratch.Clear();
            switch (kind)
            {
                case InteriorFixtureKind.HingedDoor:
                    EmitBox(_meshScratch, new Vector3(0f, 0f, -0.07f), new Vector3(clampedDoorW, clampedDoorH, 0.07f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(0.08f, 0.30f, -0.09f), new Vector3(clampedDoorW - 0.08f, 0.45f, 0.09f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(0.08f, clampedDoorH - 0.45f, -0.09f), new Vector3(clampedDoorW - 0.08f, clampedDoorH - 0.30f, 0.09f), MaterialIdCatalog.TreatedTimberBeam);
                    break;
                case InteriorFixtureKind.WindowShutter:
                    EmitBox(_meshScratch, new Vector3(0f, 0f, -0.05f), new Vector3(clampedDoorW, clampedDoorH, 0.05f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(0.06f, 0.14f, -0.07f), new Vector3(clampedDoorW - 0.06f, 0.24f, 0.07f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(0.06f, clampedDoorH - 0.24f, -0.07f), new Vector3(clampedDoorW - 0.06f, clampedDoorH - 0.14f, 0.07f), MaterialIdCatalog.TreatedTimberBeam);
                    break;
                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    // Yanmaz tas altlik + gercek oyuk ocak agzi (-Z odaya bakar) + icerde komur/kutuk kozleri + catidan 0.65m tasan baca!
                    EmitBox(_meshScratch, new Vector3(-0.92f, -0.04f, -0.68f), new Vector3(0.92f, 0.14f, 0.56f), MaterialIdCatalog.CutAshlarStone);
                    EmitBox(_meshScratch, new Vector3(-0.82f, 0.14f, -0.52f), new Vector3(-0.46f, 1.42f, 0.50f), MaterialIdCatalog.StoneBrick); // Sol yan duvar
                    EmitBox(_meshScratch, new Vector3( 0.46f, 0.14f, -0.52f), new Vector3( 0.82f, 1.42f, 0.50f), MaterialIdCatalog.StoneBrick); // Sag yan duvar
                    EmitBox(_meshScratch, new Vector3(-0.46f, 0.14f,  0.18f), new Vector3( 0.46f, 1.42f, 0.50f), MaterialIdCatalog.Basalt);     // Koyu isli arka ocak duvari
                    EmitBox(_meshScratch, new Vector3(-0.84f, 1.42f, -0.56f), new Vector3( 0.84f, 1.88f, 0.52f), MaterialIdCatalog.StoneBrick); // Ocak kemeri / ust davlumbaz
                    EmitBox(_meshScratch, new Vector3(-0.34f, 0.15f, -0.28f), new Vector3( 0.34f, 0.30f, 0.12f), MaterialIdCatalog.OakWood);    // Ocak ici yakit kutukleri
                    EmitBox(_meshScratch, new Vector3(-0.42f, 1.88f, -0.38f), new Vector3( 0.42f, clampedChimneyTop, 0.44f), MaterialIdCatalog.StoneBrick);
                    EmitBox(_meshScratch, new Vector3(-0.56f, clampedChimneyTop, -0.52f), new Vector3(0.56f, clampedChimneyTop + 0.22f, 0.58f), MaterialIdCatalog.CutAshlarStone);
                    GameObject fireLightGo = new GameObject("FireplaceLight");
                    fireLightGo.transform.SetParent(root.transform, false);
                    fireLightGo.transform.localPosition = new Vector3(0f, 0.65f, -0.55f);
                    Light fl = fireLightGo.AddComponent<Light>();
                    fl.type = LightType.Point;
                    fl.color = new Color(1.0f, 0.62f, 0.25f);
                    fl.intensity = 3.5f;
                    fl.range = 11.5f;
                    fl.enabled = false;
                    fx.PointLight = fl;
                    break;
                case InteriorFixtureKind.SawhorseBench:
                    EmitBox(_meshScratch, new Vector3(-1.05f, 0.78f, -0.26f), new Vector3(1.05f, 0.94f, 0.26f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.88f, 0f, -0.24f), new Vector3(-0.72f, 0.80f, 0.24f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.72f, 0f, -0.24f), new Vector3( 0.88f, 0.80f, 0.24f), MaterialIdCatalog.OakWood);
                    break;
                case InteriorFixtureKind.WoodBed:
                    EmitBox(_meshScratch, new Vector3(-0.55f, 0f, -1.05f), new Vector3(0.55f, 0.42f, 1.05f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.48f, 0.42f, -0.96f), new Vector3(0.48f, 0.62f, 0.96f), MaterialIdCatalog.TacticalCloth);
                    break;
                case InteriorFixtureKind.StorageChest:
                    EmitBox(_meshScratch, new Vector3(-0.52f, 0f, -0.32f), new Vector3(0.52f, 0.62f, 0.32f), MaterialIdCatalog.WoodPlank);
                    break;
                case InteriorFixtureKind.TableAndBench:
                    EmitBox(_meshScratch, new Vector3(-0.88f, 0.74f, -0.46f), new Vector3(0.88f, 0.85f, 0.46f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.76f, 0f, -0.38f), new Vector3(-0.62f, 0.74f, 0.38f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.62f, 0f, -0.38f), new Vector3( 0.76f, 0.74f, 0.38f), MaterialIdCatalog.OakWood);
                    // On ve Arka Oturma Banklari
                    EmitBox(_meshScratch, new Vector3(-0.80f, 0.40f, -0.86f), new Vector3(0.80f, 0.48f, -0.56f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.68f, 0f, -0.82f), new Vector3(-0.56f, 0.40f, -0.60f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.56f, 0f, -0.82f), new Vector3( 0.68f, 0.40f, -0.60f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.80f, 0.40f,  0.56f), new Vector3(0.80f, 0.48f,  0.86f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.68f, 0f,  0.60f), new Vector3(-0.56f, 0.40f,  0.82f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.56f, 0f,  0.60f), new Vector3( 0.68f, 0.40f,  0.82f), MaterialIdCatalog.OakWood);
                    break;
                case InteriorFixtureKind.WallTorchSconce:
                    EmitBox(_meshScratch, new Vector3(-0.06f, -0.25f, -0.06f), new Vector3(0.06f, 0.30f, 0.06f), MaterialIdCatalog.OakWood);
                    GameObject tLightGo = new GameObject("TorchLight");
                    tLightGo.transform.SetParent(root.transform, false);
                    tLightGo.transform.localPosition = new Vector3(0f, 0.38f, 0f);
                    Light tl = tLightGo.AddComponent<Light>();
                    tl.type = LightType.Point;
                    tl.color = new Color(1.0f, 0.72f, 0.35f);
                    tl.intensity = 2.0f;
                    tl.range = 7.5f;
                    tl.enabled = true;
                    fx.PointLight = tl;
                    fx.IsOpenOrLit = true;
                    break;
            }

            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Int_{kind}_{id}");
            visualTarget.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = visualTarget.AddComponent<MeshRenderer>();
            if (sharedMat != null) mr.sharedMaterial = sharedMat;

            _fixtures.Add(fx);
            return fx;
        }

        private static void ConsumeSawhorseWood(Stage1VisualHotbarAndInventoryUi ui, int count, Stage1MatterCrystalAndMiningController miningCtrl)
        {
            int rem = count;
            if (rem <= 0) return;
            int c1 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true));
            if (c1 > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.SplitFirewood, 0, c1, miningCtrl, ignoreSubId: true)) rem -= c1;
            int c2 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.LogDebarked, 0, ignoreSubId: true));
            if (c2 > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.LogDebarked, 0, c2, miningCtrl, ignoreSubId: true)) rem -= c2;
            int c3 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.OakWood));
            if (c3 > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.OakWood, c3, miningCtrl);
        }

        private static void ConsumeSawhorsePlanks(Stage1VisualHotbarAndInventoryUi ui, int count, Stage1MatterCrystalAndMiningController miningCtrl)
        {
            int rem = count;
            if (rem <= 0) return;
            int c1 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true));
            if (c1 > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, c1, miningCtrl, ignoreSubId: true)) rem -= c1;
            int c2 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.WoodPlank));
            if (c2 > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.WoodPlank, c2, miningCtrl);
        }

        private static bool TryConsumeSpecificKit(Stage1VisualHotbarAndInventoryUi ui, InventoryItemKind kind, byte preferredSubId, out byte consumedSubId)
        {
            consumedSubId = preferredSubId;
            VisualInventorySlot active = ui.GetActiveHotbarSlot();
            if (!active.IsEmpty && active.Kind == kind && (preferredSubId == 255 || active.SubId == preferredSubId))
            {
                if (ui.TryConsumeActiveHotbarSlot(1))
                {
                    consumedSubId = active.SubId;
                    return true;
                }
            }
            if (preferredSubId != 255 && ui.TryConsumeItemFromInventory(kind, preferredSubId, 1, ignoreSubId: false))
            {
                consumedSubId = preferredSubId;
                return true;
            }
            if (preferredSubId == 255 && ui.TryConsumeItemFromInventory(kind, 0, 1, ignoreSubId: true))
            {
                consumedSubId = 0;
                return true;
            }
            return false;
        }

        private static bool TryConsumeFixtureMaterials(InteriorFixtureKind kind, Stage1HolsterAndBackpackController holster, out string missing, out byte placedSubId)
        {
            missing = string.Empty;
            placedSubId = 0;
            var ui = holster.InventoryUi;

            switch (kind)
            {
                case InteriorFixtureKind.HingedDoor:
                    // Gercek uretilmis kapi kiti zorunlu (held DoorKit dahil SubId 0..3!)
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.DoorKit, 255, out placedSubId))
                        return true;
                    missing = "🚪 Kapı kurmak için önce Bıçkı Sehpasında (veya İlkel Bez Örtüde) Kapı Kiti üretmelisin!";
                    return false;

                case InteriorFixtureKind.WindowShutter:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.WindowKit, 255, out placedSubId))
                        return true;
                    missing = "🪟 Pencere kepengi için önce Bıçkı Sehpasında (veya Bez Örtüde) Pencere Kiti üretmelisin!";
                    return false;

                case InteriorFixtureKind.SawhorseBench:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 1, out placedSubId))
                        return true;
                    missing = "🪚 Bıçkı Sehpası için önce [I] Bez Örtüde Sehpa Kiti üret (2 Yarma Odun + 2 Dal + 2 Bitki Lifi)!";
                    return false;

                case InteriorFixtureKind.WoodBed:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 2, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 5, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    missing = "🛏️ Yatak için Bıçkı Sehpasında Yatak Kiti veya [I] Bez Örtüde İlkel Yaprak Döşek (6 Yaprak + 2 Dal + 2 Lif) üret!";
                    return false;

                case InteriorFixtureKind.StorageChest:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 3, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    missing = "📦 Eşya Sandığı için önce Bıçkı Sehpasında Sandık Kiti (6 Kalas + 2 Lif) üretmelisin!";
                    return false;

                case InteriorFixtureKind.TableAndBench:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 4, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    missing = "🪑 Masa & Bank için önce Bıçkı Sehpasında Masa Kiti üretmelisin!";
                    return false;

                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    if (ui.TryConsumeItemFromInventory(InventoryItemKind.FireplaceChimneyKit, 0, 1, ignoreSubId: true))
                        return true;
                    int stones = ui.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true)
                               + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Stone);
                    int binders = ui.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true)
                                + ui.CountItemInInventory(InventoryItemKind.LooseDirtClod, 0, ignoreSubId: true);
                    if (stones >= 8 && binders >= 4)
                    {
                        int stoneRem = 8;
                        int takeRough = Mathf.Min(stoneRem, ui.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true));
                        if (takeRough > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, takeRough, ignoreSubId: true)) stoneRem -= takeRough;
                        if (stoneRem > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Stone, stoneRem);

                        int bindRem = 4;
                        int takeClay = Mathf.Min(bindRem, ui.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true));
                        if (takeClay > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.ClayLump, 0, takeClay, ignoreSubId: true)) bindRem -= takeClay;
                        if (bindRem > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.LooseDirtClod, 0, bindRem, ignoreSubId: true);
                        return true;
                    }
                    missing = $"🔥 Taş Şömine & Baca için 1x Şömine Kiti VEYA (8x Kaba Taş [{stones}/8] + 4x Kil/Toprak [{binders}/4]) gerekir!";
                    return false;

                case InteriorFixtureKind.WallTorchSconce:
                default:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    int sticks = ui.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true)
                               + ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true);
                    int fibers = ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);
                    if (sticks >= 1 && fibers >= 1)
                    {
                        if (!ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 1, ignoreSubId: true))
                            ui.TryConsumeItemFromInventory(InventoryItemKind.SplitFirewood, 0, 1, ignoreSubId: true);
                        ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 1, ignoreSubId: true);
                        return true;
                    }
                    missing = $"🕯️ Duvar Meşalesi için en az 1x Dal ({sticks}/1) + 1x Bitki Lifi ({fibers}/1) gerekir!";
                    return false;
            }
        }

        private static void EmitBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max, byte matId)
        {
            EmitQuad(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right, matId);
            EmitQuad(dst, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), Vector3.down, matId);
        }

        private static void EmitQuad(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, byte matId)
        {
            var va = new SysVec3(a.x, a.y, a.z);
            var vb = new SysVec3(b.x, b.y, b.z);
            var vc = new SysVec3(c.x, c.y, c.z);
            var vd = new SysVec3(d.x, d.y, d.z);
            var vn = new SysVec3(n.x, n.y, n.z);
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vb, V2 = vc, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vc, V2 = vd, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
        }
    }
}
#endif
