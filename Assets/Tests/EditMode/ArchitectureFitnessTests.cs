#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Inventory;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Systems;
using Stratocraft.Items;

namespace Stratocraft.Tests.EditMode
{
    /// <summary>
    /// Faz 0 (DOK1 §3 Ayak 6 &amp; DOK4 §3.1 #4): Otomatik Mimari Bekciler ve Sozlesme Testleri.
    /// Hem Unity 6 EditMode hem de .NET 10 StandaloneCoreTests altinda kosar:
    /// 1) ActionTraceRingBuffer 0-GC (0 B/frame) + FIFO wrap-around + SQLite WAL action_traces koprusu,
    /// 2) Enum.GetValues bazli ActionTrace ve InventoryItemKind (1..173) tamlik &amp; baz-hat (Ratchet) kilidi,
    /// 3) Input.GetKeyDown / PlayerPrefs / harici Physics.Raycast / InventoryItemKind switch sayaci kilidi,
    /// 4) Monolitik dosya satir tavani (Tools/DevGuards/ratchet-baseline.json),
    /// 5) .asmdef DAG dongusuzluk + Stratocraft.Contracts (noEngineReferences: true) saflik kontrolu,
    /// 6) DEC-05 6 dondurulmus akiskan dosyasinda 0 diff kilidi.
    /// </summary>
    [TestFixture]
    public sealed class ArchitectureFitnessTests
    {
        private static readonly string[] FrozenFluidRelativePaths =
        {
            "Assets/_Stratocraft/Physics/Data/FluidCell16.cs",
            "Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs",
            "Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs",
            "Assets/_Stratocraft/Physics/Data/ChunkFluidActivityMask.cs",
            "Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs",
            "Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader"
        };

        private static string ResolveRepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 10; i++)
            {
                if (File.Exists(Path.Combine(dir, "DECISIONS.md")) &&
                    Directory.Exists(Path.Combine(dir, "Assets", "_Stratocraft")))
                {
                    return dir;
                }

                DirectoryInfo? parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
            }

            string cwd = Directory.GetCurrentDirectory();
            if (File.Exists(Path.Combine(cwd, "DECISIONS.md")))
            {
                return cwd;
            }

            Assert.Fail("Depo koku (DECISIONS.md + Assets/_Stratocraft) bulunamadi.");
            return string.Empty;
        }

        [Test]
        public void ActionTraceRingBuffer_ZeroGcAllocation_OnIdleAndRecordAndCopyRecent()
        {
            var ring = new ActionTraceRingBuffer(ActionTraceRingBuffer.DefaultCapacity);
            Span<ActionTraceEvent> copyScratch = stackalloc ActionTraceEvent[32];
            Span<ActionTraceEvent> drainScratch = stackalloc ActionTraceEvent[64];

            // JIT isinma turu
            ring.RecordCategory(ActionTraceCategory.Interact, 1, 100u, 0, 1, 0, 10);
            ring.CopyRecent(copyScratch);
            ring.DrainUnflushed(drainScratch, out _);

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();

            // 1) Idle okuma (0 B/frame)
            int idlePending = ring.PendingFlushCount;
            int idleDrained = ring.DrainUnflushed(drainScratch, out _);

            // 2) Yogun olay kaydi + wrap-around + CopyRecent + DrainUnflushed
            const long fixedUtcTicks = 639027000000000000L;
            for (int i = 0; i < 2048; i++)
            {
                ActionTraceCategory cat = (ActionTraceCategory)(i % 5);
                ActionTraceEvent evt = ActionTraceEvent.Create(
                    category: cat,
                    frameIndex: i,
                    targetId: (uint)(1000 + i),
                    oldState: (byte)(i & 7),
                    newState: (byte)((i + 1) & 7),
                    reasonCode: (ushort)(i & 255),
                    numericPayload: i * 3,
                    outcome: ActionTraceOutcome.Executed,
                    utcTicks: fixedUtcTicks + i);
                ring.Record(in evt);
            }

            int copied = ring.CopyRecent(copyScratch);
            int drained = ring.DrainUnflushed(drainScratch, out _);

            long allocAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(idlePending, Is.EqualTo(0));
            Assert.That(idleDrained, Is.EqualTo(0));
            Assert.That(copied, Is.EqualTo(32));
            Assert.That(drained, Is.EqualTo(64));
            Assert.That(allocAfter - allocBefore, Is.EqualTo(0L),
                "ActionTraceRingBuffer sicak yolu (Idle + Record + CopyRecent + DrainUnflushed) kesinlikle 0 B GC uretmelidir!");
        }

        [Test]
        public void ActionTraceRingBuffer_FifoWrapAround_AndSqliteWalFlushBridge_WorkEndToEnd()
        {
            var ring = new ActionTraceRingBuffer(capacity: 8);

            // 13 olay yaz (kapasite=8 oldugu icin ilk 5 kayit uzerine yazilir; 6..13 kronolojik FIFO kalmali)
            for (int i = 1; i <= 13; i++)
            {
                ActionTraceCategory cat = (ActionTraceCategory)((i - 1) % 5);
                ring.RecordCategory(
                    category: cat,
                    frameIndex: i * 10,
                    targetId: (uint)(500 + i),
                    oldState: (byte)(i - 1),
                    newState: (byte)i,
                    reasonCode: (ushort)(100 + i),
                    numericPayload: i * 25,
                    outcome: (i & 1) == 1 ? ActionTraceOutcome.Executed : ActionTraceOutcome.Blocked);
            }

            Assert.That(ring.Capacity, Is.EqualTo(8));
            Assert.That(ring.Count, Is.EqualTo(8));
            Assert.That(ring.TotalRecorded, Is.EqualTo(13UL));
            Assert.That(ring.PendingFlushCount, Is.EqualTo(8));

            Span<ActionTraceEvent> recent = stackalloc ActionTraceEvent[8];
            int copied = ring.CopyRecent(recent);
            Assert.That(copied, Is.EqualTo(8));

            for (int idx = 0; idx < 8; idx++)
            {
                int expectedOrdinal = 6 + idx; // 6..13
                Assert.That(recent[idx].SequenceId, Is.EqualTo((ulong)expectedOrdinal));
                Assert.That(recent[idx].FrameIndex, Is.EqualTo(expectedOrdinal * 10));
                Assert.That(recent[idx].TargetId, Is.EqualTo((uint)(500 + expectedOrdinal)));
                Assert.That(recent[idx].OldState, Is.EqualTo((byte)(expectedOrdinal - 1)));
                Assert.That(recent[idx].NewState, Is.EqualTo((byte)expectedOrdinal));
                Assert.That(recent[idx].ReasonCode, Is.EqualTo((ushort)(100 + expectedOrdinal)));
                Assert.That(recent[idx].NumericPayload, Is.EqualTo(expectedOrdinal * 25));
            }

            // SQLite WAL + donen .log koprusu dogrulamasi
            string tempSaveDir = Path.Combine(Path.GetTempPath(), $"stratocraft_actiontrace_{Guid.NewGuid():N}");
            try
            {
                using (var logger = new SqliteTelemetryLogger(tempSaveDir))
                {
                    logger.AttachActionTraceBuffer(ring);
                    logger.FlushActionTraces();

                    Assert.That(ring.PendingFlushCount, Is.EqualTo(0));
                    Assert.That(ring.DroppedUnflushedCount, Is.EqualTo(5UL));
                    Assert.That(logger.GetLoggedRowCount("action_traces"), Is.EqualTo(8L));
                }

                string[] rollingLogs = Directory.GetFiles(Path.Combine(tempSaveDir, "logs"), "stratocraft-*.log");
                Assert.That(rollingLogs.Length, Is.EqualTo(1));
                string logText = File.ReadAllText(rollingLogs[0], Encoding.UTF8);
                Assert.That(logText, Does.Contain("[INTERACT]"));
                Assert.That(logText, Does.Contain("[CARRY]"));
                Assert.That(logText, Does.Contain("[STATION]"));
                Assert.That(logText, Does.Contain("[COLLAPSE]"));
                Assert.That(logText, Does.Contain("[SETTINGS]"));
            }
            finally
            {
                if (Directory.Exists(tempSaveDir))
                {
                    try { Directory.Delete(tempSaveDir, recursive: true); } catch { /* ignore */ }
                }
            }
        }

        [Test]
        public void ActionTraceEnums_EnumGetValues_EveryMemberHasContractLabel()
        {
            ActionTraceCategory[] categories = (ActionTraceCategory[])Enum.GetValues(typeof(ActionTraceCategory));
            Assert.That(categories.Length, Is.EqualTo(5));
            foreach (ActionTraceCategory cat in categories)
            {
                string tag = ActionTraceLabels.GetCategoryTag(cat);
                Assert.That(tag, Is.Not.Empty, $"ActionTraceCategory.{cat} icin koseli etiket eksik!");
                Assert.That(tag.StartsWith("[", StringComparison.Ordinal) && tag.EndsWith("]", StringComparison.Ordinal), Is.True);
            }

            ActionTraceOutcome[] outcomes = (ActionTraceOutcome[])Enum.GetValues(typeof(ActionTraceOutcome));
            Assert.That(outcomes.Length, Is.EqualTo(7));
            foreach (ActionTraceOutcome outcome in outcomes)
            {
                string label = ActionTraceLabels.GetOutcomeLabel(outcome);
                Assert.That(label, Is.Not.Empty, $"ActionTraceOutcome.{outcome} icin etiket eksik!");
            }
        }

        [Test]
        public void InventoryItemKind_EnumGetValues_CatalogAndUiSwitchCompletenessRatchet()
        {
            Assert.That(MasterItemRegistry.IsFrozen, Is.True, "MasterItemRegistry acilista Freeze() edilmis olmalidir!");
            Assert.That(typeof(InventoryItemKind).Namespace, Is.EqualTo("Stratocraft.Contracts.Items"),
                "InventoryItemKind kanonik olarak Stratocraft.Contracts.Items icinde yasamalidir!");

            InventoryItemKind[] allKinds = (InventoryItemKind[])Enum.GetValues(typeof(InventoryItemKind));
            Assert.That(allKinds.Length, Is.GreaterThanOrEqualTo(174),
                "InventoryItemKind en az Empty(0) + 1..173 esyayi icermelidir.");

            // 1) CanonicalInventoryItemIds sabiti tamlik eslesmesi
            var canonicalMap = new Dictionary<string, int>(StringComparer.Ordinal);
            FieldInfo[] fields = typeof(CanonicalInventoryItemIds).GetFields(BindingFlags.Public | BindingFlags.Static);
            foreach (FieldInfo f in fields)
            {
                if (f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(int))
                {
                    canonicalMap[f.Name] = (int)f.GetRawConstantValue()!;
                }
            }

            // 2) Stage1VisualHotbarAndInventoryUi artik kendi icinde InventoryItemKind tanimlamamali ve MasterItemRegistry okumali
            string repoRoot = ResolveRepoRoot();
            string uiPath = Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1VisualHotbarAndInventoryUi.cs");
            Assert.That(File.Exists(uiPath), Is.True);
            string uiSrc = File.ReadAllText(uiPath);
            Assert.That(uiSrc, Does.Not.Contain("public enum InventoryItemKind"),
                "Stage1VisualHotbarAndInventoryUi icindeki eski InventoryItemKind tanimi silinmis olmalidir!");

            foreach (string sig in new[]
            {
                "public static string GetSlotDisplayName(",
                "private static string GetShortSlotBadgeLabel(",
                "private static string GetBannerSlotTitle(",
                "private static string GetShortBannerUsageHint(",
                "public static string GetSlotUsageHint(",
                "private static Texture2D BuildProceduralItemIcon("
            })
            {
                string body = ExtractBraceMethodOrSwitchBody(uiSrc, sig);
                Assert.That(body, Does.Contain("MasterItemRegistry.Get("),
                    $"Stage1VisualHotbarAndInventoryUi metodu ({sig}) tek kaynak MasterItemRegistry.Get(...) okumalidir!");
            }

            var seenNumericIds = new HashSet<byte>();

            foreach (InventoryItemKind kind in allKinds)
            {
                byte rawId = (byte)kind;
                Assert.That(seenNumericIds.Add(rawId), Is.True, $"Mukerrer InventoryItemKind sayisal ID: {rawId}");

                string name = kind.ToString();
                if (canonicalMap.Count > 0)
                {
                    Assert.That(canonicalMap.TryGetValue(name, out int mappedId), Is.True,
                        $"CanonicalInventoryItemIds icinde {name} ({rawId}) eksik!");
                    Assert.That(mappedId, Is.EqualTo(rawId),
                        $"CanonicalInventoryItemIds.{name} degeri ({mappedId}) != InventoryItemKind.{name} ({rawId})!");
                }

                if (kind == InventoryItemKind.Empty)
                {
                    continue;
                }

                // 3) Faz 1 Sifir-Eksik (0 Allowlist!) MasterItemRegistry SSOT Sozlesmesi
                ref readonly MasterItemDefinition def = ref MasterItemRegistry.Get(kind);
                Assert.That(def.IsValid, Is.True, $"MasterItemRegistry.{name} ({rawId}) gecersiz veya eksik!");
                Assert.That(def.Kind, Is.EqualTo(kind));
                Assert.That(def.RawId, Is.EqualTo(rawId));
                Assert.That(def.CanonicalKey, Is.EqualTo(name), $"MasterItemRegistry.{name} CanonicalKey uyusmazligi!");
                Assert.That(def.DisplayNameTr, Is.Not.Empty, $"MasterItemRegistry.{name} DisplayNameTr bos olamaz!");
                Assert.That(def.DisplayNameEn, Is.Not.Empty, $"MasterItemRegistry.{name} DisplayNameEn bos olamaz!");
                Assert.That(def.ShortBadgeLabel, Is.Not.Empty, $"MasterItemRegistry.{name} ShortBadgeLabel bos olamaz!");
                Assert.That(def.BannerTitle, Is.Not.Empty, $"MasterItemRegistry.{name} BannerTitle bos olamaz (0 eksik)!");
                Assert.That(def.ShortBannerHint, Is.Not.Empty, $"MasterItemRegistry.{name} ShortBannerHint bos olamaz!");
                Assert.That(def.UsageHintTr, Is.Not.Empty, $"MasterItemRegistry.{name} UsageHintTr bos olamaz (0 eksik)!");
                Assert.That(def.SearchTags, Is.Not.Empty, $"MasterItemRegistry.{name} SearchTags bos olamaz!");
                Assert.That(def.HoldMaterialId, Is.Not.EqualTo((byte)0), $"MasterItemRegistry.{name} HoldMaterialId 0 olamaz!");
                Assert.That(def.HolsterSlot, Is.GreaterThan((byte)0), $"MasterItemRegistry.{name} HolsterSlot 0 olamaz!");
                Assert.That(def.CreativeTab, Is.Not.EqualTo(CreativeCatalogTab.None),
                    $"MasterItemRegistry.{name} gecerli bir CreativeCatalogTab atanmalidir!");
                Assert.That(MasterItemRegistry.IsRepresentedInCreativeCatalog(kind), Is.True,
                    $"Creative Katalog icinde {name} ({rawId}) eksik (0 eksik kurali)!");

                // 4) Ince yonlendiricilerle %100 parite
                bool hasVisual = ItemVisualCatalogRegistry.TryGetEntry(rawId, out ItemVisualCatalogEntry visEntry);
                Assert.That(hasVisual, Is.True);
                Assert.That(visEntry.CanonicalName, Is.EqualTo(def.CanonicalKey));
                Assert.That(visEntry.HolsterSlot, Is.EqualTo(def.HolsterSlot));

                bool hasWeight = InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(rawId, out ItemCarrySpec carrySpec);
                Assert.That(hasWeight, Is.True);
                Assert.That(carrySpec.UnitMassKg, Is.EqualTo(def.UnitMassKg).Within(1e-5f));
                if (def.IsRemovedKit)
                {
                    Assert.That(def.UnitMassKg, Is.EqualTo(0f),
                        $"Kaldirilmis legacy kit {name} ({rawId}) UnitMassKg == 0 olmalidir!");
                }
                else
                {
                    Assert.That(def.UnitMassKg, Is.GreaterThan(0f),
                        $"MasterItemRegistry.{name} ({rawId}) UnitMassKg > 0 olmalidir!");
                }
            }

            // 5) Bug #2 Kesin Sozlesmesi (QuicklimePowder = 70 -> Tek el beyaz kirec kovasi, 12.0 kg, LimePlaster, ASLA FiredClayBrick degil!)
            ref readonly MasterItemDefinition quicklime = ref MasterItemRegistry.Get(InventoryItemKind.QuicklimePowder);
            Assert.That(quicklime.IsBucket, Is.True);
            Assert.That(MasterItemRegistry.IsBucket(InventoryItemKind.QuicklimePowder), Is.True);
            Assert.That(MasterItemRegistry.IsBucket(InventoryItemKind.SlakedLimePaste), Is.True);
            Assert.That(quicklime.CarryMode, Is.EqualTo(ItemCarryMode.OneHandBucket));
            Assert.That(quicklime.DropRule, Is.EqualTo(ItemDropRule.UprightBucket));
            Assert.That(quicklime.DefaultCarryKindCode, Is.EqualTo(MasterItemRegistry.CarryKindDualBuckets));
            Assert.That(quicklime.PhysicalArchetypeId, Is.EqualTo(ItemVisualCatalogRegistry.ArchLimePasteBucket));
            Assert.That(quicklime.HoldMaterialId, Is.EqualTo(MaterialIdCatalog.LimePlaster));
            Assert.That(quicklime.HoldMaterialId, Is.Not.EqualTo(MaterialIdCatalog.FiredClayBrick));
            Assert.That(MasterItemRegistry.ResolveHoldMaterialId((ushort)InventoryItemKind.QuicklimePowder),
                Is.EqualTo(MaterialIdCatalog.LimePlaster));
            Assert.That(quicklime.UnitMassKg, Is.EqualTo(12.00f).Within(1e-4f));

            // 6) StrawShippingCrate (134) != MoldCrate ve BrickMold1/4/6 + CurvedTileMold (1001..1004) SSOT kayitlari
            ref readonly MasterItemDefinition strawCrate = ref MasterItemRegistry.Get(InventoryItemKind.StrawShippingCrate);
            Assert.That(strawCrate.DefaultCarryKindCode, Is.EqualTo(MasterItemRegistry.CarryKindShippingCrate));
            Assert.That(strawCrate.DefaultCarryKindCode, Is.Not.EqualTo(MasterItemRegistry.CarryKindMoldCrate));
            Assert.That(strawCrate.DropRule, Is.EqualTo(ItemDropRule.ContainerPreservePayload));

            foreach (WorldPhysicalObjectId objId in (WorldPhysicalObjectId[])Enum.GetValues(typeof(WorldPhysicalObjectId)))
            {
                if (objId == WorldPhysicalObjectId.None) continue;
                ref readonly MasterItemDefinition pDef = ref MasterItemRegistry.GetPhysicalObject(objId);
                Assert.That(pDef.IsValid, Is.True, $"WorldPhysicalObjectId.{objId} MasterItemRegistry'de eksik!");
                Assert.That(pDef.PhysicalWidthM, Is.GreaterThan(0f));
                Assert.That(pDef.UnitMassKg, Is.GreaterThan(0f));
            }
            Assert.That(MasterItemRegistry.GetPhysicalObject(WorldPhysicalObjectId.BrickMold4).DropRule,
                Is.EqualTo(ItemDropRule.PlaceStationOrMold));
            Assert.That(MasterItemRegistry.GetPhysicalObject(WorldPhysicalObjectId.BrickMold4).PhysicalWidthM,
                Is.EqualTo(0.530f).Within(1e-4f));
        }

        [Test]
        public void RatchetBaseline_MonolithLines_AndCouplingCounters_MustNotIncrease()
        {
            string repoRoot = ResolveRepoRoot();
            string ratchetJsonPath = Path.Combine(repoRoot, "Tools", "DevGuards", "ratchet-baseline.json");
            Assert.That(File.Exists(ratchetJsonPath), Is.True, "Tools/DevGuards/ratchet-baseline.json bulunamadi!");

            string json = File.ReadAllText(ratchetJsonPath);
            Dictionary<string, int> fileCeilings = ParseJsonSectionIntMap(json, "fileLineCeilings");
            Dictionary<string, int> metricCeilings = ParseJsonSectionIntMap(json, "metrics");

            Assert.That(fileCeilings.Count, Is.GreaterThanOrEqualTo(11),
                "ratchet-baseline.json en az 11 monolitik + partial dosyayi kilitlemelidir.");

            // 1) Monolitik + partial dosya satir tavanlari
            foreach (KeyValuePair<string, int> kv in fileCeilings)
            {
                string fullPath = Path.Combine(repoRoot, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(fullPath))
                {
                    // Faz 4/5'te silinen dosyalarin tavani 0'a indirildiginde gecerlidir.
                    if (kv.Value == 0) continue;
                    Assert.Fail($"Ratchet tarafindan izlenen dosya bulunamadi: {kv.Key}");
                }

                int actualLines = File.ReadAllLines(fullPath).Length;
                Assert.That(actualLines, Is.LessThanOrEqualTo(kv.Value),
                    $"Ratchet satir tavani asildi! {kv.Key}: {actualLines} satir > tavan {kv.Value}");
            }

            // 2) Kod tabani bagimlilik sayaclari (PlayerPrefs, Input.GetKeyDown, ExternalRaycast, InventoryItemKind switch)
            string runtimeRoot = Path.Combine(repoRoot, "Assets", "_Stratocraft");
            string[] allCsFiles = Directory.GetFiles(runtimeRoot, "*.cs", SearchOption.AllDirectories);

            int playerPrefsCalls = 0;
            int inputGetKeyDownLines = 0;
            int externalRaycastLines = 0;
            int iikSwitchBlocks = 0;

            var allowedLegacyPlayerPrefsFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Stage1EscapeMenuAndSettingsController.cs",
                "StratocraftMainMenuHost.cs",
                "SettingsLegacyMigrator.cs"
            };

            var rxPlayerPrefs = new Regex(@"\bPlayerPrefs\.", RegexOptions.Compiled);
            var rxGetKeyDown = new Regex(@"\bInput\.GetKeyDown\b", RegexOptions.Compiled);
            var rxPhysicsQuery = new Regex(@"\bPhysics\.(Raycast|SphereCast|CapsuleCast|BoxCast|Linecast|Overlap|Check)\w*", RegexOptions.Compiled);

            foreach (string file in allCsFiles)
            {
                string fileName = Path.GetFileName(file);
                string content = File.ReadAllText(file);
                string[] lines = File.ReadAllLines(file);

                int ppInFile = rxPlayerPrefs.Matches(content).Count;
                if (ppInFile > 0)
                {
                    Assert.That(allowedLegacyPlayerPrefsFiles.Contains(fileName), Is.True,
                        $"Yeni dosyada dogrudan PlayerPrefs kullanimi YASAK: {fileName} ({ppInFile} cagri)!");
                    playerPrefsCalls += ppInFile;
                }

                bool isRaycaster = string.Equals(fileName, "SingleCrosshairRaycaster.cs", StringComparison.OrdinalIgnoreCase);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (rxGetKeyDown.IsMatch(lines[i]))
                    {
                        inputGetKeyDownLines++;
                    }

                    if (!isRaycaster && rxPhysicsQuery.IsMatch(lines[i]))
                    {
                        externalRaycastLines++;
                    }
                }

                if (content.Contains("InventoryItemKind.", StringComparison.Ordinal))
                {
                    iikSwitchBlocks += CountInventoryItemKindSwitchBlocksInFile(lines);
                }
            }

            Assert.That(playerPrefsCalls, Is.LessThanOrEqualTo(metricCeilings["PlayerPrefsCallCount"]),
                $"PlayerPrefs cagri sayisi Ratchet tavanini asti: {playerPrefsCalls} > {metricCeilings["PlayerPrefsCallCount"]}");
            Assert.That(inputGetKeyDownLines, Is.LessThanOrEqualTo(metricCeilings["InputGetKeyDownCount"]),
                $"Input.GetKeyDown satir sayisi Ratchet tavanini asti: {inputGetKeyDownLines} > {metricCeilings["InputGetKeyDownCount"]}");
            Assert.That(externalRaycastLines, Is.LessThanOrEqualTo(metricCeilings["ExternalRaycastCount"]),
                $"Harici Physics sorgu sayisi Ratchet tavanini asti: {externalRaycastLines} > {metricCeilings["ExternalRaycastCount"]}");
            Assert.That(iikSwitchBlocks, Is.LessThanOrEqualTo(metricCeilings["InventoryItemKindSwitchCount"]),
                $"InventoryItemKind switch sayisi Ratchet tavanini asti: {iikSwitchBlocks} > {metricCeilings["InventoryItemKindSwitchCount"]}");
        }

        [Test]
        public void ContractsAsmdef_MustHaveNoEngineReferences_AndAsmdefDagMustBeAcyclic()
        {
            string repoRoot = ResolveRepoRoot();
            string contractsAsmdefPath = Path.Combine(
                repoRoot, "Assets", "_Stratocraft", "Contracts", "Stratocraft.Contracts.asmdef");
            Assert.That(File.Exists(contractsAsmdefPath), Is.True, "Stratocraft.Contracts.asmdef eksik!");

            string contractsJson = File.ReadAllText(contractsAsmdefPath);
            Assert.That(Regex.IsMatch(contractsJson, @"""noEngineReferences""\s*:\s*true"), Is.True,
                "Stratocraft.Contracts.asmdef icinde noEngineReferences: true zorunludur!");

            List<string> contractsRefs = ParseAsmdefReferences(contractsJson);
            Assert.That(contractsRefs, Is.Empty,
                "Stratocraft.Contracts.asmdef hicbir assembly referansi alamaz!");

            string contractsDir = Path.GetDirectoryName(contractsAsmdefPath)!;
            foreach (string csFile in Directory.GetFiles(contractsDir, "*.cs", SearchOption.AllDirectories))
            {
                string src = File.ReadAllText(csFile);
                Assert.That(Regex.IsMatch(src, @"\busing\s+Unity(Engine|Editor)\b"), Is.False,
                    $"Stratocraft.Contracts icinde Unity referansi YASAK: {Path.GetFileName(csFile)}");
            }

            // Tum .asmdef dosyalari uzerinde dongusuzluk (DAG) ve katman siniri kontrolu
            string[] asmdefFiles = Directory.GetFiles(Path.Combine(repoRoot, "Assets"), "*.asmdef", SearchOption.AllDirectories);
            var graph = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string asmFile in asmdefFiles)
            {
                string content = File.ReadAllText(asmFile);
                string asmName = ParseJsonStringField(content, "name");
                Assert.That(asmName, Is.Not.Empty, $"Asmdef name alani okunamadi: {asmFile}");
                graph[asmName] = ParseAsmdefReferences(content);
            }

            // Yasakli katman bagimliliklari (Faz 1..5 boyunca devreye giren modulleri simdiden kilitler)
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Items", "Stratocraft.Character");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Items", "Stratocraft.Inventory");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Items", "Stratocraft.UI");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Items", "Stratocraft.Interaction");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Items", "Stratocraft.Stations");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Items", "Stratocraft.Construction");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Items", "Stratocraft.Presentation");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Interaction", "Stratocraft.UI");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Interaction", "Stratocraft.Stations");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Interaction", "Stratocraft.Construction");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Stations", "Stratocraft.Interaction");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Stations", "Stratocraft.Construction");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Stations", "Stratocraft.UI");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Construction", "Stratocraft.Interaction");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Construction", "Stratocraft.Stations");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.Construction", "Stratocraft.UI");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.UI", "Stratocraft.Character");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.UI", "Stratocraft.Items");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.UI", "Stratocraft.Stations");
            AssertForbiddenEdgeAbsent(graph, "Stratocraft.UI", "Stratocraft.Construction");

            // 3-renkli DFS dongu taramasi (0=Unvisited, 1=Visiting, 2=Visited)
            var state = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string node in graph.Keys)
            {
                AssertNoCycleDfs(node, graph, state, new List<string>());
            }
        }

        [Test]
        public void FrozenFluidFiles_Dec05_MustExistAndRemainUntouched()
        {
            string repoRoot = ResolveRepoRoot();
            foreach (string relPath in FrozenFluidRelativePaths)
            {
                string fullPath = Path.Combine(repoRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
                Assert.That(File.Exists(fullPath), Is.True, $"DEC-05 dondurulmus akiskan dosyasi eksik: {relPath}");
                Assert.That(new FileInfo(fullPath).Length, Is.GreaterThan(100L));
            }

            string diffOut = RunGitDiffOnFrozenFiles(repoRoot, cached: false) +
                             RunGitDiffOnFrozenFiles(repoRoot, cached: true);
            Assert.That(diffOut.Trim(), Is.Empty,
                $"DEC-05 IHLALI! Dondurulmus akiskan dosyalarinda degisiklik tespit edildi:\n{diffOut}");
        }

        private static string RunGitDiffOnFrozenFiles(string repoRoot, bool cached)
        {
            try
            {
                string args = cached
                    ? "diff --cached --name-only -- " + string.Join(" ", FrozenFluidRelativePaths)
                    : "diff --name-only -- " + string.Join(" ", FrozenFluidRelativePaths);
                var psi = new ProcessStartInfo("git", args)
                {
                    WorkingDirectory = repoRoot,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using Process? proc = Process.Start(psi);
                if (proc == null) return string.Empty;
                string output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(5000);
                return proc.ExitCode == 0 ? output : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void AssertForbiddenEdgeAbsent(
            Dictionary<string, List<string>> graph,
            string fromAsm,
            string forbiddenTargetAsm)
        {
            if (graph.TryGetValue(fromAsm, out List<string>? refs))
            {
                Assert.That(refs, Does.Not.Contain(forbiddenTargetAsm),
                    $"Katman siniri ihlali: {fromAsm} -> {forbiddenTargetAsm} referansi YASAKTIR!");
            }
        }

        private static void AssertNoCycleDfs(
            string current,
            Dictionary<string, List<string>> graph,
            Dictionary<string, int> state,
            List<string> trail)
        {
            if (state.TryGetValue(current, out int st))
            {
                if (st == 1)
                {
                    trail.Add(current);
                    Assert.Fail("Asmdef bagimlilik dongusu tespit edildi: " + string.Join(" -> ", trail));
                }
                return;
            }

            state[current] = 1;
            trail.Add(current);
            if (graph.TryGetValue(current, out List<string>? neighbors))
            {
                foreach (string next in neighbors)
                {
                    if (graph.ContainsKey(next))
                    {
                        AssertNoCycleDfs(next, graph, state, trail);
                    }
                }
            }

            trail.RemoveAt(trail.Count - 1);
            state[current] = 2;
        }

        private static string ExtractBraceMethodOrSwitchBody(string src, string signaturePrefix)
        {
            int start = src.IndexOf(signaturePrefix, StringComparison.Ordinal);
            if (start < 0) return string.Empty;

            int depth = 0;
            bool started = false;
            for (int i = start; i < src.Length; i++)
            {
                char ch = src[i];
                if (ch == '{')
                {
                    depth++;
                    started = true;
                }
                else if (ch == '}')
                {
                    depth--;
                    if (started && depth <= 0)
                    {
                        return src.Substring(start, i - start + 1);
                    }
                }
            }

            return string.Empty;
        }

        private static int CountInventoryItemKindSwitchBlocksInFile(string[] lines)
        {
            int count = 0;
            var rxSwitch = new Regex(@"\bswitch\s*(\(|$|\{)", RegexOptions.Compiled);

            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) ||
                    trimmed.StartsWith("*", StringComparison.Ordinal))
                {
                    continue;
                }

                Match swMatch = rxSwitch.Match(lines[i]);
                if (!swMatch.Success)
                {
                    continue;
                }

                int depth = 0;
                bool started = false;
                bool hasIikInBody = false;
                int limit = Math.Min(lines.Length, i + 1500);

                for (int j = i; j < limit; j++)
                {
                    string rawLine = j == i ? lines[j].Substring(swMatch.Index) : lines[j];
                    string t2 = rawLine.Trim();
                    bool isComment = t2.StartsWith("//", StringComparison.Ordinal) ||
                                     t2.StartsWith("*", StringComparison.Ordinal);
                    if (!isComment)
                    {
                        foreach (char ch in rawLine)
                        {
                            if (ch == '{')
                            {
                                depth++;
                                started = true;
                            }
                            else if (ch == '}')
                            {
                                depth--;
                            }
                        }

                        if (rawLine.Contains("InventoryItemKind.", StringComparison.Ordinal))
                        {
                            hasIikInBody = true;
                        }
                    }

                    if (started && depth <= 0)
                    {
                        break;
                    }
                }

                if (hasIikInBody)
                {
                    count++;
                }
            }

            return count;
        }

        private static Dictionary<string, int> ParseJsonSectionIntMap(string json, string sectionName)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            int secIdx = json.IndexOf($"\"{sectionName}\"", StringComparison.Ordinal);
            Assert.That(secIdx, Is.GreaterThanOrEqualTo(0), $"JSON icinde '{sectionName}' bolumu yok!");

            int openBrace = json.IndexOf('{', secIdx);
            int closeBrace = json.IndexOf('}', openBrace + 1);
            Assert.That(openBrace, Is.GreaterThan(secIdx));
            Assert.That(closeBrace, Is.GreaterThan(openBrace));

            string body = json.Substring(openBrace + 1, closeBrace - openBrace - 1);
            MatchCollection matches = Regex.Matches(body, @"""([^""]+)""\s*:\s*(\d+)");
            foreach (Match m in matches)
            {
                result[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            }

            return result;
        }

        private static string ParseJsonStringField(string json, string fieldName)
        {
            Match m = Regex.Match(json, $@"""{Regex.Escape(fieldName)}""\s*:\s*""([^""]+)""");
            return m.Success ? m.Groups[1].Value : string.Empty;
        }

        private static List<string> ParseAsmdefReferences(string json)
        {
            var list = new List<string>();
            Match m = Regex.Match(json, @"""references""\s*:\s*\[([^\]]*)\]", RegexOptions.Singleline);
            if (!m.Success) return list;

            foreach (Match item in Regex.Matches(m.Groups[1].Value, @"""([^""]+)"""))
            {
                list.Add(item.Groups[1].Value);
            }

            return list;
        }
    }
}
