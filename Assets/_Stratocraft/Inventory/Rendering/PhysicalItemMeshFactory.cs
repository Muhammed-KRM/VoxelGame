#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Contracts.Items;
using Stratocraft.Core.Constants;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Items;
using Stratocraft.Voxel.Jobs;
using SysVec3 = System.Numerics.Vector3;

#if UNITY_5_3_OR_NEWER
using System.IO;
using Stratocraft.Rendering;
using UnityEngine;
#endif

namespace Stratocraft.Inventory.Rendering
{
    /// <summary>
    /// Dogal ve fiziksel esyalarin 3B modellerini ureten tekil merkez fabrika (Single Source of Truth).
    /// Yerdeki esya, elde tutulan esya, [I] canta bezindeki esya ve dunyaya geri konan parca
    /// %100 ayni <see cref="GetOrCreateMesh"/> metodunu cagirarak tam gorsel esitlik saglar.
    /// </summary>
    public static class PhysicalItemMeshFactory
    {
        public const int VariantsPerArchetype = 12;
        private const byte DefaultAo = 0xE2;

        // Paket 4A (Faz 4A.6) — 5 Fiziksel Meteoroloji Aleti + Metal Paratoner 3B Arketip Kimlikleri
        public const PhysicalItemArchetype WeatherBarometer = (PhysicalItemArchetype)38;
        public const PhysicalItemArchetype WeatherThermometer = (PhysicalItemArchetype)39;
        public const PhysicalItemArchetype WeatherHygrometer = (PhysicalItemArchetype)40;
        public const PhysicalItemArchetype WeatherWindVaneAnemometer = (PhysicalItemArchetype)41;
        public const PhysicalItemArchetype WeatherRainGauge = (PhysicalItemArchetype)42;
        public const PhysicalItemArchetype MetalLightningRod = (PhysicalItemArchetype)43;

        // Paket 4B (Faz 4B.5..4B.7) — Yel Degirmeni Yelken Kanadi, Tahil/Un/Aki Tozu ve Kis Giysileri
        public const PhysicalItemArchetype WindmillSailPanel = PhysicalItemArchetype.WindmillSailPanel;
        public const PhysicalItemArchetype WildGrainBundle = PhysicalItemArchetype.WildGrainBundle;
        public const PhysicalItemArchetype MilledFlour = PhysicalItemArchetype.MilledFlour;
        public const PhysicalItemArchetype CrushedOrePowder = PhysicalItemArchetype.CrushedOrePowder;
        public const PhysicalItemArchetype CrushedFluxPowder = PhysicalItemArchetype.CrushedFluxPowder;
        public const PhysicalItemArchetype WovenClothTunic = PhysicalItemArchetype.WovenClothTunic;
        public const PhysicalItemArchetype OiledLeatherWindbreaker = PhysicalItemArchetype.OiledLeatherWindbreaker;
        public const PhysicalItemArchetype HeavyFurWinterParka = PhysicalItemArchetype.HeavyFurWinterParka;
        public const PhysicalItemArchetype FurLinedWinterBoots = PhysicalItemArchetype.FurLinedWinterBoots;

        // Faz 3.3 (Tas & Tugla, Aletler, Harc Kovasi, Kemer Kalibi & Demir Gergi) — 0 yeni doku, +0.0 MB VRAM
        public const PhysicalItemArchetype AshlarBlockItem = PhysicalItemArchetype.AshlarBlockItem;
        public const PhysicalItemArchetype FiredBrickItem = PhysicalItemArchetype.FiredBrickItem;
        public const PhysicalItemArchetype RoofTileItem = PhysicalItemArchetype.RoofTileItem;
        public const PhysicalItemArchetype ToolMasonChiselItem = PhysicalItemArchetype.ToolMasonChiselItem;
        public const PhysicalItemArchetype ToolChalkLineItem = PhysicalItemArchetype.ToolChalkLineItem;
        public const PhysicalItemArchetype ToolPlumbAndLevelItem = PhysicalItemArchetype.ToolPlumbAndLevelItem;
        public const PhysicalItemArchetype MortarBucketItem = PhysicalItemArchetype.MortarBucketItem;
        public const PhysicalItemArchetype RammedEarthMixBucketItem = PhysicalItemArchetype.RammedEarthMixBucketItem;
        public const PhysicalItemArchetype WoodenArchCenteringItem = PhysicalItemArchetype.WoodenArchCenteringItem;
        public const PhysicalItemArchetype FloorJoistIronStrapItem = PhysicalItemArchetype.FloorJoistIronStrapItem;

        // Faz 3.4 & R1 (Betonarme, Cimento, Kalip, Celik Karkas & Yeni Santiye Arketipleri 76..95) — 0 yeni doku, +0.0 MB VRAM
        public const PhysicalItemArchetype PortlandCementBagItem = PhysicalItemArchetype.PortlandCementBagItem;
        public const PhysicalItemArchetype FreshConcreteBucketItem = PhysicalItemArchetype.FreshConcreteBucketItem;
        public const PhysicalItemArchetype SteelRebarBundleItem = PhysicalItemArchetype.SteelRebarBundleItem;
        public const PhysicalItemArchetype TimberWedgeShoringPropItem = PhysicalItemArchetype.TimberWedgeShoringPropItem;
        public const PhysicalItemArchetype SteelAnchorBoltSetItem = PhysicalItemArchetype.SteelAnchorBoltSetItem;
        public const PhysicalItemArchetype SteelHBeamColumnItem = PhysicalItemArchetype.SteelHBeamColumnItem;
        public const PhysicalItemArchetype SteelGuyWireBraceItem = PhysicalItemArchetype.SteelGuyWireBraceItem;
        public const PhysicalItemArchetype SteelXBraceAndDeckItem = PhysicalItemArchetype.SteelXBraceAndDeckItem;
        public const PhysicalItemArchetype IronTampingRodItem = PhysicalItemArchetype.IronTampingRodItem;
        public const PhysicalItemArchetype BlacksmithBoxSpannerAndDriftPinItem = PhysicalItemArchetype.BlacksmithBoxSpannerAndDriftPinItem;
        public const PhysicalItemArchetype TimberFormworkBoardItem = PhysicalItemArchetype.TimberFormworkBoardItem;
        public const PhysicalItemArchetype SlidingEarthFormworkItem = PhysicalItemArchetype.SlidingEarthFormworkItem;
        public const PhysicalItemArchetype CementClinkerItem = PhysicalItemArchetype.CementClinkerItem;
        public const PhysicalItemArchetype StructuralLogBeamItem = PhysicalItemArchetype.StructuralLogBeamItem;
        public const PhysicalItemArchetype HeavySiteRigKitItem = PhysicalItemArchetype.HeavySiteRigKitItem;
        public const PhysicalItemArchetype WoodenFormworkMalletItem = PhysicalItemArchetype.WoodenFormworkMalletItem;
        public const PhysicalItemArchetype ResonanceCompactionStaffItem = PhysicalItemArchetype.ResonanceCompactionStaffItem;
        public const PhysicalItemArchetype QuarryFeatherAndWedgesItem = PhysicalItemArchetype.QuarryFeatherAndWedgesItem;
        public const PhysicalItemArchetype BrickHodCarrierItem = PhysicalItemArchetype.BrickHodCarrierItem;
        public const PhysicalItemArchetype HaulerCarryHook = PhysicalItemArchetype.HaulerCarryHook;
        public const PhysicalItemArchetype IronTongsItem = PhysicalItemArchetype.IronTongsItem;
        public const PhysicalItemArchetype WoodAshItem = PhysicalItemArchetype.WoodAshItem;
        public const PhysicalItemArchetype BrickRubbleItem = PhysicalItemArchetype.BrickRubbleItem;
        public const PhysicalItemArchetype ToolSledgehammerItem = PhysicalItemArchetype.ToolSledgehammerItem;
        public const PhysicalItemArchetype DemolitionChargeTntItem = PhysicalItemArchetype.DemolitionChargeTntItem;

        // DEC-02 (#20): Kerpic / Yas Tugla, Cam Panel ve 4 Beton Karisim Kovasi Ozel 3B Arketipleri (0.46m Stone kup fallback'i sifirlandi!)
        public const PhysicalItemArchetype AdobeBrickItem = (PhysicalItemArchetype)96;
        public const PhysicalItemArchetype GreenBrickItem = (PhysicalItemArchetype)97;
        public const PhysicalItemArchetype GlassPaneItem = (PhysicalItemArchetype)98;
        public const PhysicalItemArchetype GrobetonLevelingBucketItem = (PhysicalItemArchetype)99;
        public const PhysicalItemArchetype RomanPozzolanaConcreteBucketItem = (PhysicalItemArchetype)100;
        public const PhysicalItemArchetype HydraulicResonanceConcreteBucketItem = (PhysicalItemArchetype)101;

        private static readonly List<FacetedVoxelTriangle> SharedBuildTris = new(256);

#if UNITY_5_3_OR_NEWER
        private static readonly Dictionary<ulong, Mesh> StandardMeshCache = new(192);
        private static readonly Dictionary<ulong, Mesh> CustomKnapMeshCache = new(64);
        private static readonly Dictionary<string, Mesh?> RawGlbTemplateCache = new(32, StringComparer.OrdinalIgnoreCase);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticItemMeshCaches()
        {
            StandardMeshCache.Clear();
            CustomKnapMeshCache.Clear();
            RawGlbTemplateCache.Clear();
        }

        /// <summary>
        /// PT-07 — Headless Blender 4.2 ile uretilen Assets/Art/Generated/Items/*.glb esya katalog dosyalarini
        /// goreli disk yolundan yukler ve onbellege alir (0 B/kare kararli durum).
        /// </summary>
        public static Mesh? TryLoadRawItemCatalogGlb(string glbFileName)
        {
            if (string.IsNullOrEmpty(glbFileName)) return null;
            if (RawGlbTemplateCache.TryGetValue(glbFileName, out Mesh? cachedRaw))
            {
                return cachedRaw;
            }

            string? resolvedPath = ResolveItemCatalogGlbDiskPath(glbFileName);
            Mesh? loaded = null;
            if (!string.IsNullOrEmpty(resolvedPath) && File.Exists(resolvedPath))
            {
                GlbHierarchyLoader.LoadedGlbData? data =
                    GlbHierarchyLoader.LoadGlbFromDisk(resolvedPath, $"GlbItem_{Path.GetFileNameWithoutExtension(glbFileName)}");
                if (data != null && data.CombinedMesh != null && data.CombinedMesh.vertexCount > 0)
                {
                    loaded = data.CombinedMesh;
                }
            }

            RawGlbTemplateCache[glbFileName] = loaded;
            return loaded;
        }

        private static string? ResolveItemCatalogGlbDiskPath(string glbFileName)
        {
            string normalized = glbFileName.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)
                ? glbFileName
                : $"{glbFileName}.glb";
            string cleanName = Path.GetFileName(normalized);

            string dataPath = Application.dataPath;
            if (!string.IsNullOrEmpty(dataPath))
            {
                string viaItems = Path.Combine(dataPath, "Art", "Generated", "Items", cleanName);
                if (File.Exists(viaItems)) return viaItems;

                string viaWeapons = Path.Combine(dataPath, "Art", "Generated", "Weapons", cleanName);
                if (File.Exists(viaWeapons)) return viaWeapons;

                string viaWeaponsMod = Path.Combine(dataPath, "Art", "Generated", "Weapons_Modular", cleanName);
                if (File.Exists(viaWeaponsMod)) return viaWeaponsMod;

                string viaArmors = Path.Combine(dataPath, "Art", "Generated", "Armors_15Piece", cleanName);
                if (File.Exists(viaArmors)) return viaArmors;

                string viaStructuresMod = Path.Combine(dataPath, "Art", "Generated", "Structures_Modular", cleanName);
                if (File.Exists(viaStructuresMod)) return viaStructuresMod;

                string viaWorkshops = Path.Combine(dataPath, "Art", "Generated", "Workshops_29Devices", cleanName);
                if (File.Exists(viaWorkshops)) return viaWorkshops;

                string viaVehicles = Path.Combine(dataPath, "Art", "Generated", "Siege_And_Vehicles", cleanName);
                if (File.Exists(viaVehicles)) return viaVehicles;

                string viaMachinery = Path.Combine(dataPath, "Art", "Generated", "Machinery_E", cleanName);
                if (File.Exists(viaMachinery)) return viaMachinery;
            }

            string relItems = Path.Combine("Assets", "Art", "Generated", "Items", cleanName);
            if (File.Exists(relItems)) return relItems;

            string relWeapons = Path.Combine("Assets", "Art", "Generated", "Weapons", cleanName);
            if (File.Exists(relWeapons)) return relWeapons;

            string relWeaponsMod = Path.Combine("Assets", "Art", "Generated", "Weapons_Modular", cleanName);
            if (File.Exists(relWeaponsMod)) return relWeaponsMod;

            string relArmors = Path.Combine("Assets", "Art", "Generated", "Armors_15Piece", cleanName);
            if (File.Exists(relArmors)) return relArmors;

            string relStructuresMod = Path.Combine("Assets", "Art", "Generated", "Structures_Modular", cleanName);
            if (File.Exists(relStructuresMod)) return relStructuresMod;

            string relWorkshops = Path.Combine("Assets", "Art", "Generated", "Workshops_29Devices", cleanName);
            if (File.Exists(relWorkshops)) return relWorkshops;

            string relVehicles = Path.Combine("Assets", "Art", "Generated", "Siege_And_Vehicles", cleanName);
            if (File.Exists(relVehicles)) return relVehicles;

            string relMachinery = Path.Combine("Assets", "Art", "Generated", "Machinery_E", cleanName);
            if (File.Exists(relMachinery)) return relMachinery;

            return null;
        }

        /// <summary>
        /// Yuklenen bir katalog GLB sablonunu (Color32: R=MaterialID, G=Temp, B=Sharpness, A=AO) hedef alt-malzeme
        /// (orn. Bakir/Demir/Altin/Mithril cevheri, Su/Lav matarasi/kovasi, Cig/Pismis/Yanmis et) ve sicaklikla klonlar.
        /// </summary>
        public static Mesh? CreateRemappedItemGlbMesh(
            string glbFileName,
            byte templatePrimaryMatId,
            byte targetPrimaryMatId,
            byte thermalTempByte,
            string instanceMeshName)
        {
            Mesh? raw = TryLoadRawItemCatalogGlb(glbFileName);
            if (raw == null) return null;
            bool shouldRemapColor = templatePrimaryMatId != 0 &&
                                    targetPrimaryMatId != 0 &&
                                    templatePrimaryMatId != targetPrimaryMatId;
            if (!shouldRemapColor && thermalTempByte == 0)
            {
                return raw;
            }

            Mesh clone = UnityEngine.Object.Instantiate(raw);
            clone.name = instanceMeshName;
            Color32[] cols = clone.colors32;
            if (cols != null && cols.Length > 0)
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    Color32 c = cols[i];
                    if (shouldRemapColor && c.r == templatePrimaryMatId)
                    {
                        c.r = targetPrimaryMatId;
                    }
                    if (thermalTempByte > c.g)
                    {
                        c.g = thermalTempByte;
                    }
                    cols[i] = c;
                }
                clone.colors32 = cols;
            }
            return clone;
        }

        /// <summary>
        /// Faz 1 — Tek kaynak <see cref="MasterItemRegistry"/> uzerinden InventoryItemKind + SubId
        /// icin dogrudan diskteki .glb modelini yukler (onbellekli, 0 B/kare kararli durum).
        /// </summary>
        public static Mesh? TryGetOrCreateItemKindGlbMesh(
            int itemKindId,
            byte subId,
            in PhysicalItemShapeDna dna,
            out Vector3 naturalScale)
        {
            naturalScale = Vector3.one;
            if ((dna.Flags & PhysicalItemShapeDna.FlagBrokenStick) != 0)
            {
                return null;
            }

            if (!MasterItemRegistry.TryResolveItemGlb(
                    itemKindId,
                    subId,
                    out string glbFile,
                    out _,
                    out byte templatePrimaryMat,
                    out byte targetPrimaryMat,
                    out byte catalogTemp))
            {
                return null;
            }

            byte effTemp = dna.ThermalTempByte > catalogTemp ? dna.ThermalTempByte : catalogTemp;
            ulong cacheKey = 0xB01FA00000000000UL
                           | ((ulong)(uint)itemKindId << 24)
                           | ((ulong)targetPrimaryMat << 16)
                           | ((ulong)effTemp << 8)
                           | subId;
            if (StandardMeshCache.TryGetValue(cacheKey, out Mesh? cached) && cached != null)
            {
                return cached;
            }

            Mesh? glbMesh = CreateRemappedItemGlbMesh(
                glbFile,
                templatePrimaryMat,
                targetPrimaryMat,
                effTemp,
                $"Mesh_GlbCatalogItem_{itemKindId}_{subId}_t{effTemp}");
            if (glbMesh != null)
            {
                StandardMeshCache[cacheKey] = glbMesh;
            }
            return glbMesh;
        }
#endif

        /// <summary>
        /// Faz 1 — InventoryItemKind + SubId icin tek kaynak <see cref="MasterItemRegistry"/> GLB bilgisini dondurur (.NET 10 test uyumlu).
        /// </summary>
        public static bool TryResolveItemKindGlbInfo(
            int itemKindId,
            byte subId,
            out string glbFileName,
            out byte templatePrimaryMatId,
            out byte targetPrimaryMatId,
            out byte thermalTempByte)
        {
            return MasterItemRegistry.TryResolveItemGlb(
                itemKindId,
                subId,
                out glbFileName,
                out _,
                out templatePrimaryMatId,
                out targetPrimaryMatId,
                out thermalTempByte);
        }

        /// <summary>
        /// PT-07: Fiziksel esya arketipine karsilik gelen Blender 4.2 katalog .glb dosya adini ve
        /// sablondaki birincil MaterialID degerini dondurur (.NET 10 testlerinden dogrudan cagrilabilir).
        /// </summary>
        public static bool TryResolveCatalogItemGlbInfo(
            PhysicalItemArchetype archetype,
            out string glbFileName,
            out byte templatePrimaryMatId)
        {
            switch (archetype)
            {
                case PhysicalItemArchetype.NaturalStick:
                    glbFileName = "item_natural_stick.glb";
                    templatePrimaryMatId = MaterialIdCatalog.OakWood;
                    return true;
                case PhysicalItemArchetype.SplitFirewood:
                    glbFileName = "item_split_firewood.glb";
                    templatePrimaryMatId = MaterialIdCatalog.OakWood;
                    return true;
                case PhysicalItemArchetype.RoughStone:
                    glbFileName = "item_rough_stone.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Stone;
                    return true;
                case PhysicalItemArchetype.FlintStone:
                case PhysicalItemArchetype.SlagGlassShard:
                    glbFileName = "item_flint_stone.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Basalt;
                    return true;
                case PhysicalItemArchetype.QuartzCrystalCluster:
                    glbFileName = "item_quartz_cluster.glb";
                    templatePrimaryMatId = MaterialIdCatalog.QuartzGem;
                    return true;
                case PhysicalItemArchetype.OreBearingRock:
                case PhysicalItemArchetype.RoastedCrackedOre:
                case PhysicalItemArchetype.IronBloomSponge:
                    glbFileName = "item_ore_chunk.glb";
                    templatePrimaryMatId = MaterialIdCatalog.CopperOre;
                    return true;
                case PhysicalItemArchetype.RawMeatCut:
                case PhysicalItemArchetype.CookedMeatCut:
                case PhysicalItemArchetype.BurntCharredMeat:
                    glbFileName = "item_meat_cut.glb";
                    templatePrimaryMatId = MaterialIdCatalog.RubyGem;
                    return true;
                case PhysicalItemArchetype.WildBerryCluster:
                    glbFileName = "item_wild_berries.glb";
                    templatePrimaryMatId = MaterialIdCatalog.RedDiamondGem;
                    return true;
                case PhysicalItemArchetype.ClayCruciblePot:
                    glbFileName = "item_clay_crucible.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Clay;
                    return true;
                case PhysicalItemArchetype.LeatherBellows:
                    glbFileName = "item_leather_bellows.glb";
                    templatePrimaryMatId = MaterialIdCatalog.LeatherPadding;
                    return true;
                case PhysicalItemArchetype.WroughtIronBar:
                case PhysicalItemArchetype.MetalIngotBar:
                    glbFileName = "item_metal_ingot.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Steel;
                    return true;
                case PhysicalItemArchetype.ToolPrimitiveAxe:
                    glbFileName = "item_tool_primitive_axe.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Basalt;
                    return true;
                case PhysicalItemArchetype.ToolPrimitiveKnife:
                    glbFileName = "item_tool_primitive_knife.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Basalt;
                    return true;
                case PhysicalItemArchetype.ToolPrimitiveHammer:
                    glbFileName = "item_tool_stone_hammer.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Cobblestone;
                    return true;

                // Faz R6: Gercekci Tasima, Sivi Beton & Santiye Aletleri (Assets/Art/Generated/Items & Structures_Modular)
                case PhysicalItemArchetype.IronTampingRodItem:
                    glbFileName = "IronTampingRod.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Steel;
                    return true;
                case PhysicalItemArchetype.WoodenFormworkMalletItem:
                    glbFileName = "WoodenFormworkMallet.glb";
                    templatePrimaryMatId = MaterialIdCatalog.OakWood;
                    return true;
                case PhysicalItemArchetype.ResonanceCompactionStaffItem:
                    glbFileName = "ResonanceCompactionStaff.glb";
                    templatePrimaryMatId = MaterialIdCatalog.QuartzGem;
                    return true;
                case PhysicalItemArchetype.BlacksmithBoxSpannerAndDriftPinItem:
                    glbFileName = "BlacksmithBoxSpannerAndDriftPin.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Steel;
                    return true;
                case PhysicalItemArchetype.QuarryFeatherAndWedgesItem:
                    glbFileName = "QuarryFeatherAndWedges.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Steel;
                    return true;
                case PhysicalItemArchetype.BrickHodCarrierItem:
                    glbFileName = "BrickHod.glb";
                    templatePrimaryMatId = MaterialIdCatalog.WoodPlank;
                    return true;
                case PhysicalItemArchetype.FreshConcreteBucketItem:
                case GrobetonLevelingBucketItem:
                case RomanPozzolanaConcreteBucketItem:
                case HydraulicResonanceConcreteBucketItem:
                    glbFileName = "PouringConcreteBucket.glb";
                    templatePrimaryMatId = MaterialIdCatalog.WetPortlandConcrete;
                    return true;
                case PhysicalItemArchetype.HaulerCarryHook:
                    glbFileName = "HaulerCarryHook.glb";
                    templatePrimaryMatId = MaterialIdCatalog.Steel;
                    return true;
                case PhysicalItemArchetype.TimberFormworkBoardItem:
                    glbFileName = "TimberFormworkBoard.glb";
                    templatePrimaryMatId = MaterialIdCatalog.FormworkTimberBoard;
                    return true;
                case PhysicalItemArchetype.TimberWedgeShoringPropItem:
                    glbFileName = "TimberWedgeShoringProp.glb";
                    templatePrimaryMatId = MaterialIdCatalog.OakWood;
                    return true;
                case PhysicalItemArchetype.WoodenArchCenteringItem:
                    glbFileName = "mod_wooden_arch_centering_2m.glb";
                    templatePrimaryMatId = 0;
                    return true;
                case PhysicalItemArchetype.SlidingEarthFormworkItem:
                    glbFileName = "mod_sliding_earth_formwork_2m.glb";
                    templatePrimaryMatId = 0;
                    return true;

                default:
                    glbFileName = string.Empty;
                    templatePrimaryMatId = 0;
                    return false;
            }
        }

#if UNITY_5_3_OR_NEWER
        public static Mesh GetOrCreateMesh(
            PhysicalItemArchetype archetype,
            byte subMaterialId,
            in PhysicalItemShapeDna dna,
            out Vector3 naturalScale)
        {
            SysVec3 sv = ComputeNaturalVariantScale(archetype, in dna);
            naturalScale = new Vector3(sv.X, sv.Y, sv.Z);

            byte resolvedMat = ResolvePrimaryMaterialId(archetype, subMaterialId);
            if (dna.HasCustomKnapMask && (IsKnappedHeadArchetype(archetype) || IsCustomKnappedToolArchetype(archetype)))
            {
                ulong knapKey = dna.KnapMask64
                              ^ ((ulong)archetype * 0xBF58476D1CE4E5B9UL)
                              ^ ((ulong)resolvedMat * 0x9E3779B97F4A7C15UL)
                              ^ ((ulong)dna.ThermalTempByte << 48);
                if (CustomKnapMeshCache.TryGetValue(knapKey, out Mesh? cachedKnap) && cachedKnap != null)
                {
                    return cachedKnap;
                }

                SharedBuildTris.Clear();
                if (IsKnappedHeadArchetype(archetype))
                {
                    EmitKnappedMaskSlab(dna.KnapMask64, resolvedMat, dna.ThermalTempByte, SharedBuildTris);
                }
                else
                {
                    EmitArchetypeTriangles(archetype, resolvedMat, in dna, SharedBuildTris);
                }
                Mesh builtKnap = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                    SharedBuildTris, $"Mesh_CustomKnap_{archetype}_{resolvedMat}_{dna.KnapMask64:X16}");
                if (CustomKnapMeshCache.Count >= 160)
                {
                    CustomKnapMeshCache.Clear();
                }
                CustomKnapMeshCache[knapKey] = builtKnap;
                return builtKnap;
            }

            int variantIdx = (int)(dna.EffectiveSeed % VariantsPerArchetype);
            ulong key = ((ulong)archetype << 32)
                      | ((ulong)resolvedMat << 24)
                      | ((ulong)dna.ThermalTempByte << 16)
                      | ((ulong)(dna.Flags & 0x0Fu) << 8)
                      | (uint)variantIdx;

            if (StandardMeshCache.TryGetValue(key, out Mesh? cached) && cached != null)
            {
                return cached;
            }

            // PT-07: Once Headless Blender 4.2 ile uretilen yuksek detayli GLB katalog modelini dene
            if ((dna.Flags & PhysicalItemShapeDna.FlagBrokenStick) == 0 &&
                TryResolveCatalogItemGlbInfo(archetype, out string glbFile, out byte templatePrimaryMat))
            {
                byte effTemp = (archetype == PhysicalItemArchetype.IronBloomSponge && dna.ThermalTempByte == 0)
                    ? (byte)205
                    : ((archetype == PhysicalItemArchetype.RoastedCrackedOre && dna.ThermalTempByte < 35)
                        ? (byte)35
                        : dna.ThermalTempByte);
                Mesh? glbMesh = CreateRemappedItemGlbMesh(
                    glbFile,
                    templatePrimaryMat,
                    resolvedMat,
                    effTemp,
                    $"Mesh_GlbPhysItem_{archetype}_{resolvedMat}_t{effTemp}");
                if (glbMesh != null)
                {
                    StandardMeshCache[key] = glbMesh;
                    return glbMesh;
                }
            }

            SharedBuildTris.Clear();
            EmitArchetypeTriangles(archetype, resolvedMat, in dna, SharedBuildTris);
            Mesh built = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                SharedBuildTris, $"Mesh_PhysItem_{archetype}_{resolvedMat}_v{variantIdx}");
            StandardMeshCache[key] = built;
            return built;
        }

        /// <summary>
        /// Dunyada yerde duran (dogal olusan, kazidan dusen veya [Q] ile atilan) tum fiziksel esyalarin
        /// uzaktan ve cimenlerin arasinda net gorunmesi icin dunya zemin olcegini dondurur.
        /// ([I] Canta bezi ise kendi dar yigin olcegini korur, boylece bez uzerinde ust uste tasma olmaz.)
        /// </summary>
        public static Vector3 GetWorldGroundScale(PhysicalItemArchetype archetype, Vector3 naturalScale)
        {
            return archetype switch
            {
                PhysicalItemArchetype.ArchitecturalBlock => naturalScale * 1.15f,
                PhysicalItemArchetype.DirtClod or
                PhysicalItemArchetype.SandMound or
                PhysicalItemArchetype.ClayLump or
                PhysicalItemArchetype.RoughStone or
                PhysicalItemArchetype.FlintStone or
                PhysicalItemArchetype.LeafPile or
                PhysicalItemArchetype.PlantFiber or
                PhysicalItemArchetype.WildBerryCluster or
                PhysicalItemArchetype.CharcoalChunk or
                PhysicalItemArchetype.CrushedOreGravel or
                PhysicalItemArchetype.SlagGlassShard => naturalScale * 1.82f,

                PhysicalItemArchetype.OreBearingRock or
                PhysicalItemArchetype.QuartzCrystalCluster or
                PhysicalItemArchetype.RoastedCrackedOre or
                PhysicalItemArchetype.KnappedAxeHead or
                PhysicalItemArchetype.KnappedPickaxeHead or
                PhysicalItemArchetype.KnappedKnifeBlade or
                PhysicalItemArchetype.KnappedHammerHead or
                PhysicalItemArchetype.RawMeatCut or
                PhysicalItemArchetype.CookedMeatCut or
                PhysicalItemArchetype.BurntCharredMeat or
                PhysicalItemArchetype.RawHideRoll or
                PhysicalItemArchetype.ClayTuyerePipe or
                PhysicalItemArchetype.ClayCruciblePot or
                PhysicalItemArchetype.IronBloomSponge or
                PhysicalItemArchetype.WroughtIronBar or
                PhysicalItemArchetype.MetalIngotBar => naturalScale * 1.68f,

                PhysicalItemArchetype.NaturalStick or
                PhysicalItemArchetype.SplitFirewood or
                PhysicalItemArchetype.LeatherBellows or
                PhysicalItemArchetype.WoodenWheel => naturalScale * 1.50f,

                PhysicalItemArchetype.ToolPrimitiveAxe or
                PhysicalItemArchetype.ToolPrimitivePickaxe or
                PhysicalItemArchetype.ToolPrimitiveKnife or
                PhysicalItemArchetype.ToolPrimitiveHammer => naturalScale * 1.38f,

                PhysicalItemArchetype.WildBushFoliage or
                PhysicalItemArchetype.WildBushBareRoots => naturalScale * 1.15f,

                // 5N1K Hata #4: 1:1 kanonik tugla (0.225x0.075x0.110m) ve kiremit (0.210x0.065x0.340m) yer olcegi
                FiredBrickItem or
                AdobeBrickItem or
                GreenBrickItem => naturalScale * 1.00f,

                RoofTileItem => naturalScale * 1.00f,
                AshlarBlockItem => naturalScale * 1.15f,
                GlassPaneItem => naturalScale * 1.25f,

                FreshConcreteBucketItem or
                GrobetonLevelingBucketItem or
                RomanPozzolanaConcreteBucketItem or
                HydraulicResonanceConcreteBucketItem => naturalScale * 1.08f,

                MortarBucketItem or
                RammedEarthMixBucketItem or
                WoodenArchCenteringItem or
                FloorJoistIronStrapItem or
                PortlandCementBagItem or
                SteelRebarBundleItem or
                TimberWedgeShoringPropItem or
                SteelAnchorBoltSetItem or
                SteelHBeamColumnItem or
                SteelGuyWireBraceItem or
                SteelXBraceAndDeckItem or
                TimberFormworkBoardItem or
                SlidingEarthFormworkItem or
                CementClinkerItem or
                StructuralLogBeamItem or
                HeavySiteRigKitItem or
                BrickHodCarrierItem => naturalScale * 1.48f,

                ToolMasonChiselItem or
                ToolChalkLineItem or
                ToolPlumbAndLevelItem or
                IronTampingRodItem or
                BlacksmithBoxSpannerAndDriftPinItem or
                WoodenFormworkMalletItem or
                ResonanceCompactionStaffItem or
                QuarryFeatherAndWedgesItem or
                HaulerCarryHook or
                IronTongsItem or
                ToolSledgehammerItem => naturalScale * 1.38f,

                DemolitionChargeTntItem => naturalScale * 1.30f,

                _ => naturalScale * 1.65f
            };
        }
#endif

        public static bool IsKnappedHeadArchetype(PhysicalItemArchetype archetype)
        {
            return archetype == PhysicalItemArchetype.KnappedAxeHead ||
                   archetype == PhysicalItemArchetype.KnappedPickaxeHead ||
                   archetype == PhysicalItemArchetype.KnappedKnifeBlade ||
                   archetype == PhysicalItemArchetype.KnappedHammerHead;
        }

        public static bool IsCustomKnappedToolArchetype(PhysicalItemArchetype archetype)
        {
            return archetype == PhysicalItemArchetype.ToolPrimitiveAxe ||
                   archetype == PhysicalItemArchetype.ToolPrimitivePickaxe ||
                   archetype == PhysicalItemArchetype.ToolPrimitiveKnife ||
                   archetype == PhysicalItemArchetype.ToolPrimitiveHammer;
        }

        public static byte ResolvePrimaryMaterialId(PhysicalItemArchetype archetype, byte subMaterialId)
        {
            return archetype switch
            {
                PhysicalItemArchetype.NaturalStick => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.OakWood,
                PhysicalItemArchetype.SplitFirewood => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.OakWood,
                PhysicalItemArchetype.LeafPile => MaterialIdCatalog.Grass,
                PhysicalItemArchetype.PlantFiber => MaterialIdCatalog.GlowingMoss,
                PhysicalItemArchetype.RoughStone => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.Stone,
                PhysicalItemArchetype.FlintStone => MaterialIdCatalog.Basalt,
                PhysicalItemArchetype.QuartzCrystalCluster => MaterialIdCatalog.QuartzGem,
                PhysicalItemArchetype.OreBearingRock => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.CopperOre,
                PhysicalItemArchetype.DirtClod => MaterialIdCatalog.Dirt,
                PhysicalItemArchetype.SandMound => MaterialIdCatalog.Sand,
                PhysicalItemArchetype.ClayLump => MaterialIdCatalog.Clay,
                PhysicalItemArchetype.KnappedAxeHead or PhysicalItemArchetype.KnappedKnifeBlade => MaterialIdCatalog.Basalt,
                PhysicalItemArchetype.KnappedPickaxeHead or PhysicalItemArchetype.KnappedHammerHead => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.Cobblestone,
                PhysicalItemArchetype.RawMeatCut => MaterialIdCatalog.RubyGem,
                PhysicalItemArchetype.CookedMeatCut => MaterialIdCatalog.LeatherPadding,
                PhysicalItemArchetype.BurntCharredMeat or PhysicalItemArchetype.CharcoalChunk => MaterialIdCatalog.Coal,
                PhysicalItemArchetype.WildBerryCluster => MaterialIdCatalog.RedDiamondGem,
                PhysicalItemArchetype.RawHideRoll => MaterialIdCatalog.CreatureFurAsh,
                PhysicalItemArchetype.RoastedCrackedOre or PhysicalItemArchetype.CrushedOreGravel => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.IronOre,
                PhysicalItemArchetype.ClayTuyerePipe or PhysicalItemArchetype.ClayCruciblePot => MaterialIdCatalog.Clay,
                PhysicalItemArchetype.LeatherBellows => MaterialIdCatalog.LeatherPadding,
                PhysicalItemArchetype.IronBloomSponge => MaterialIdCatalog.IronOre,
                PhysicalItemArchetype.WroughtIronBar => MaterialIdCatalog.Steel,
                PhysicalItemArchetype.SlagGlassShard => MaterialIdCatalog.NaturalObsidian,
                PhysicalItemArchetype.WoodenWheel => MaterialIdCatalog.OakWood,
                PhysicalItemArchetype.MetalIngotBar => subMaterialId switch
                {
                    1 => MaterialIdCatalog.Bronze,
                    2 => MaterialIdCatalog.Steel,
                    3 => MaterialIdCatalog.MithrilOre,
                    _ => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.Steel
                },
                PhysicalItemArchetype.WildBushFoliage => MaterialIdCatalog.Grass,
                PhysicalItemArchetype.WildBushBareRoots => MaterialIdCatalog.OakWood,
                WeatherBarometer => MaterialIdCatalog.Bronze,
                WeatherThermometer => MaterialIdCatalog.QuartzGem,
                WeatherHygrometer => MaterialIdCatalog.OakWood,
                WeatherWindVaneAnemometer => MaterialIdCatalog.Steel,
                WeatherRainGauge => MaterialIdCatalog.QuartzGem,
                MetalLightningRod => MaterialIdCatalog.CopperOre,
                PhysicalItemArchetype.WindmillSailPanel => MaterialIdCatalog.TacticalCloth,
                PhysicalItemArchetype.WildGrainBundle => MaterialIdCatalog.ThatchTile,
                PhysicalItemArchetype.MilledFlour => MaterialIdCatalog.Marble,
                PhysicalItemArchetype.CrushedOrePowder => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.IronOre,
                PhysicalItemArchetype.CrushedFluxPowder => MaterialIdCatalog.Marble,
                PhysicalItemArchetype.WovenClothTunic => MaterialIdCatalog.TacticalCloth,
                PhysicalItemArchetype.OiledLeatherWindbreaker => MaterialIdCatalog.LeatherPadding,
                PhysicalItemArchetype.HeavyFurWinterParka => MaterialIdCatalog.CreatureFurAsh,
                PhysicalItemArchetype.FurLinedWinterBoots => MaterialIdCatalog.CreatureFurAsh,
                PhysicalItemArchetype.ToolHandSaw => MaterialIdCatalog.Steel,
                PhysicalItemArchetype.ToolAdze => subMaterialId == 1 ? MaterialIdCatalog.Basalt : MaterialIdCatalog.Bronze,
                PhysicalItemArchetype.ToolTrowel => subMaterialId == 1 ? MaterialIdCatalog.WoodPlank : MaterialIdCatalog.Steel,
                PhysicalItemArchetype.WoodenWedgeStake => MaterialIdCatalog.OakWood,
                PhysicalItemArchetype.CobPlasterBall => MaterialIdCatalog.Clay,
                PhysicalItemArchetype.LimePasteBucket => MaterialIdCatalog.LimeWashPlaster,
                PhysicalItemArchetype.TimberPlankBoard => MaterialIdCatalog.WoodPlank,
                PhysicalItemArchetype.WattleWeavePanel => MaterialIdCatalog.OakWood,
                PhysicalItemArchetype.ThatchRoofBundle => MaterialIdCatalog.ThatchTile,
                PhysicalItemArchetype.CarpentryKitCrate => MaterialIdCatalog.TreatedTimberBeam,
                PhysicalItemArchetype.WoodenDowelPegPin => MaterialIdCatalog.OakWood,
                PhysicalItemArchetype.WroughtIronNailPin or PhysicalItemArchetype.BentIronNailPin => MaterialIdCatalog.Steel,
                AshlarBlockItem => subMaterialId != 0 && subMaterialId != 1 ? subMaterialId : MaterialIdCatalog.CutAshlarStone,
                FiredBrickItem => subMaterialId != 0 && subMaterialId != 1 ? subMaterialId : MaterialIdCatalog.FiredClayBrick,
                AdobeBrickItem => (subMaterialId == 1 || subMaterialId == MaterialIdCatalog.Clay || subMaterialId == MaterialIdCatalog.CobMudBrick)
                    ? MaterialIdCatalog.Clay
                    : (subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.AdobeBrickBlock),
                GreenBrickItem => subMaterialId != 0 && subMaterialId != 1 ? subMaterialId : MaterialIdCatalog.Clay,
                RoofTileItem => subMaterialId != 0 && subMaterialId != 1 ? subMaterialId : MaterialIdCatalog.RoofClayTile,
                GlassPaneItem => subMaterialId != 0 && subMaterialId != 1 ? subMaterialId : MaterialIdCatalog.LeadedGlassPane,
                ToolMasonChiselItem => MaterialIdCatalog.Steel,
                ToolChalkLineItem => MaterialIdCatalog.OakWood,
                ToolPlumbAndLevelItem => MaterialIdCatalog.TreatedTimberBeam,
                MortarBucketItem => subMaterialId == 1 ? MaterialIdCatalog.FiredClayBrick : MaterialIdCatalog.LimeWashPlaster,
                RammedEarthMixBucketItem => MaterialIdCatalog.RammedEarthCompacted,
                WoodenArchCenteringItem => MaterialIdCatalog.FormworkTimberBoard,
                FloorJoistIronStrapItem => MaterialIdCatalog.IronTieBeamBlock,
                PortlandCementBagItem => subMaterialId == 1 ? MaterialIdCatalog.Basalt : MaterialIdCatalog.TacticalCloth,
                FreshConcreteBucketItem => subMaterialId != 0 && subMaterialId != 1 ? subMaterialId : MaterialIdCatalog.WetPortlandConcrete,
                GrobetonLevelingBucketItem => subMaterialId != 0 && subMaterialId != 1 ? subMaterialId : MaterialIdCatalog.CrushedLimeAggregate,
                RomanPozzolanaConcreteBucketItem => subMaterialId != 0 && subMaterialId != 1 ? subMaterialId : MaterialIdCatalog.LimeMortarStoneWall,
                HydraulicResonanceConcreteBucketItem => subMaterialId != 0 && subMaterialId != 1 ? subMaterialId : MaterialIdCatalog.CuredReinforcedConcrete,
                SteelRebarBundleItem => MaterialIdCatalog.SteelRebarMesh,
                TimberWedgeShoringPropItem => MaterialIdCatalog.OakWood,
                SteelAnchorBoltSetItem => MaterialIdCatalog.Steel,
                SteelHBeamColumnItem => MaterialIdCatalog.StructuralSteelHBeam,
                SteelGuyWireBraceItem => MaterialIdCatalog.Steel,
                SteelXBraceAndDeckItem => MaterialIdCatalog.CorrugatedSteelDeck,
                IronTampingRodItem => MaterialIdCatalog.Steel,
                BlacksmithBoxSpannerAndDriftPinItem => MaterialIdCatalog.Steel,
                TimberFormworkBoardItem => MaterialIdCatalog.FormworkTimberBoard,
                SlidingEarthFormworkItem => MaterialIdCatalog.FormworkTimberBoard,
                CementClinkerItem => MaterialIdCatalog.Basalt,
                StructuralLogBeamItem => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.OakWood,
                HeavySiteRigKitItem => MaterialIdCatalog.TreatedTimberBeam,
                WoodenFormworkMalletItem => MaterialIdCatalog.OakWood,
                ResonanceCompactionStaffItem => MaterialIdCatalog.QuartzGem,
                QuarryFeatherAndWedgesItem => MaterialIdCatalog.Steel,
                BrickHodCarrierItem => MaterialIdCatalog.WoodPlank,
                HaulerCarryHook => MaterialIdCatalog.Steel,
                IronTongsItem => MaterialIdCatalog.Steel,
                WoodAshItem => MaterialIdCatalog.Stone,
                BrickRubbleItem => MaterialIdCatalog.FiredClayBrick,
                ToolSledgehammerItem => MaterialIdCatalog.Steel,
                DemolitionChargeTntItem => MaterialIdCatalog.RedDiamondGem,
                PhysicalItemArchetype.ArchitecturalBlock => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.CutAshlarStone,
                _ => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.Cobblestone
            };
        }

        public static PhysicalItemArchetype MapCraftOutputToArchetype(PrimitiveCraftOutputId outputId) => outputId switch
        {
            PrimitiveCraftOutputId.PrimitiveFlintAxe => PhysicalItemArchetype.ToolPrimitiveAxe,
            PrimitiveCraftOutputId.PrimitiveStonePickaxe => PhysicalItemArchetype.ToolPrimitivePickaxe,
            PrimitiveCraftOutputId.PrimitiveFlintKnife => PhysicalItemArchetype.ToolPrimitiveKnife,
            PrimitiveCraftOutputId.WeatherBarometer => WeatherBarometer,
            PrimitiveCraftOutputId.WeatherThermometer => WeatherThermometer,
            PrimitiveCraftOutputId.WeatherHygrometer => WeatherHygrometer,
            PrimitiveCraftOutputId.WeatherWindVaneAnemometer => WeatherWindVaneAnemometer,
            PrimitiveCraftOutputId.WeatherRainGauge => WeatherRainGauge,
            PrimitiveCraftOutputId.MetalLightningRod => MetalLightningRod,
            PrimitiveCraftOutputId.WindmillSailPanel => PhysicalItemArchetype.WindmillSailPanel,
            PrimitiveCraftOutputId.WovenClothTunic => PhysicalItemArchetype.WovenClothTunic,
            PrimitiveCraftOutputId.OiledLeatherWindbreaker => PhysicalItemArchetype.OiledLeatherWindbreaker,
            PrimitiveCraftOutputId.HeavyFurWinterParka => PhysicalItemArchetype.HeavyFurWinterParka,
            PrimitiveCraftOutputId.FurLinedWinterBoots => PhysicalItemArchetype.FurLinedWinterBoots,
            _ => PhysicalItemArchetype.RoughStone
        };

        public static void EmitWeatherInstrumentTriangles(
            PrimitiveCraftOutputId instrumentId,
            float primaryReading01,
            float secondaryAngleRad,
            List<FacetedVoxelTriangle> outTris)
        {
            byte dialStep = (byte)Math.Clamp((int)MathF.Round(Math.Clamp(primaryReading01, 0f, 1f) * 255f), 0, 255);
            float wrappedAngle = secondaryAngleRad % (MathF.PI * 2f);
            if (wrappedAngle < 0f) wrappedAngle += MathF.PI * 2f;
            byte yawByte = (byte)Math.Clamp((int)MathF.Round((wrappedAngle / (MathF.PI * 2f)) * 255f), 0, 255);

            PhysicalItemShapeDna dna = PhysicalItemShapeDna.CreateNatural(0x4A600001u + (uint)instrumentId)
                .WithStage(dialStep)
                .WithTemperature(yawByte);

            PhysicalItemArchetype arch = MapCraftOutputToArchetype(instrumentId);
            EmitArchetypeTriangles(arch, ResolvePrimaryMaterialId(arch, 0), in dna, outTris);
        }

        public static SysVec3 ComputeNaturalVariantScale(PhysicalItemArchetype archetype, in PhysicalItemShapeDna dna)
        {
            if (archetype == PhysicalItemArchetype.ArchitecturalBlock)
            {
                return new SysVec3(0.28f, 0.28f, 0.28f);
            }
            if (((byte)archetype >= (byte)PhysicalItemArchetype.ToolHandSaw &&
                 (byte)archetype <= (byte)PhysicalItemArchetype.BentIronNailPin) ||
                ((byte)archetype >= (byte)AshlarBlockItem &&
                 (byte)archetype <= (byte)DemolitionChargeTntItem))
            {
                return new SysVec3(1.0f, 1.0f, 1.0f);
            }

            uint h = PhysicalItemShapeDna.MixHash(dna.EffectiveSeed ^ 0x517CC1B7u);
            float sx = 0.90f + ((h & 0xFFu) / 255f) * 0.22f;
            float sy = 0.90f + (((h >> 8) & 0xFFu) / 255f) * 0.20f;
            float sz = 0.90f + (((h >> 16) & 0xFFu) / 255f) * 0.22f;

            if (archetype == PhysicalItemArchetype.CookedMeatCut)
            {
                return new SysVec3(sx * 0.90f, sy * 0.86f, sz * 0.90f);
            }
            if (archetype == PhysicalItemArchetype.BurntCharredMeat)
            {
                return new SysVec3(sx * 0.78f, sy * 0.72f, sz * 0.78f);
            }

            return new SysVec3(sx, sy, sz);
        }

        public static void EmitArchetypeTriangles(
            PhysicalItemArchetype archetype,
            byte primaryMatId,
            in PhysicalItemShapeDna dna,
            List<FacetedVoxelTriangle> outTris)
        {
            uint vSeed = PhysicalItemShapeDna.MixHash((uint)(dna.EffectiveSeed % VariantsPerArchetype) * 0x9E3779B9u + 0x13579BDFu);
            byte temp = dna.ThermalTempByte;

            switch (archetype)
            {
                case PhysicalItemArchetype.NaturalStick:
                    EmitBentNaturalBranch(vSeed, primaryMatId, temp, (dna.Flags & PhysicalItemShapeDna.FlagBrokenStick) != 0, outTris);
                    break;

                case PhysicalItemArchetype.SplitFirewood:
                    EmitSplitFirewoodWedge(vSeed, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.LeafPile:
                    EmitOverlappingLeafPile(vSeed, temp, outTris);
                    break;

                case PhysicalItemArchetype.PlantFiber:
                    EmitBraidedFiberCoil(vSeed, temp, outTris);
                    break;

                case PhysicalItemArchetype.RoughStone:
                    EmitIrregularRiverCobble(vSeed, primaryMatId, temp, 0.148f, 0.088f, 0.128f, outTris);
                    break;

                case PhysicalItemArchetype.FlintStone:
                    EmitSharpFlintCore(vSeed, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.QuartzCrystalCluster:
                    EmitQuartzPrismCluster(vSeed, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.OreBearingRock:
                case PhysicalItemArchetype.RoastedCrackedOre:
                {
                    byte rockHostMat = archetype == PhysicalItemArchetype.RoastedCrackedOre
                        ? MaterialIdCatalog.Cobblestone
                        : MaterialIdCatalog.Stone;
                    byte effectiveTemp = archetype == PhysicalItemArchetype.RoastedCrackedOre && temp < 35 ? (byte)35 : temp;
                    EmitIrregularRiverCobble(vSeed, rockHostMat, effectiveTemp, 0.150f, 0.105f, 0.134f, outTris);
                    EmitOreVeinNuggetsOnRock(vSeed, primaryMatId, effectiveTemp, outTris);
                    break;
                }

                case PhysicalItemArchetype.CrushedOreGravel:
                    EmitCrushedGravelCluster(vSeed, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.DirtClod:
                case PhysicalItemArchetype.SandMound:
                case PhysicalItemArchetype.ClayLump:
                    EmitSoftEarthMound(vSeed, primaryMatId, temp, archetype == PhysicalItemArchetype.SandMound ? 0.082f : 0.104f, outTris);
                    break;

                case PhysicalItemArchetype.KnappedAxeHead:
                    EmitKnappedMaskSlab(0x3C7E7E7E3C180000UL, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.KnappedPickaxeHead:
                    EmitKnappedMaskSlab(0x003C7EE7C3181800UL, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.KnappedKnifeBlade:
                    EmitKnappedMaskSlab(0x081C1C3C38181000UL, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.KnappedHammerHead:
                    EmitKnappedMaskSlab(0x003C7E7E7E3C0000UL, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.RawMeatCut:
                case PhysicalItemArchetype.CookedMeatCut:
                case PhysicalItemArchetype.BurntCharredMeat:
                    EmitOrganicMeatCut(vSeed, primaryMatId, archetype == PhysicalItemArchetype.RawMeatCut, temp, outTris);
                    break;

                case PhysicalItemArchetype.WildBerryCluster:
                    EmitWildBerryCluster(vSeed, outTris);
                    break;

                case PhysicalItemArchetype.RawHideRoll:
                    EmitRolledAnimalHide(vSeed, primaryMatId, outTris);
                    break;

                case PhysicalItemArchetype.CharcoalChunk:
                    EmitCharcoalLumpCluster(vSeed, temp, outTris);
                    break;

                case PhysicalItemArchetype.ClayTuyerePipe:
                    EmitHollowTubeSegment(new SysVec3(0f, 0f, -0.14f), new SysVec3(0f, 0f, 0.14f), 0.052f, 0.042f, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.ClayCruciblePot:
                    EmitHollowTubeSegment(new SysVec3(0f, -0.09f, 0f), new SysVec3(0f, -0.04f, 0f), 0.062f, 0.088f, primaryMatId, temp, outTris, sides: 8);
                    EmitHollowTubeSegment(new SysVec3(0f, -0.04f, 0f), new SysVec3(0f, 0.06f, 0f), 0.088f, 0.098f, primaryMatId, temp, outTris, sides: 8);
                    EmitHollowTubeSegment(new SysVec3(0f, 0.06f, 0f), new SysVec3(0f, 0.095f, 0f), 0.098f, 0.088f, primaryMatId, temp, outTris, sides: 8);
                    EmitOrientedBox(new SysVec3(0f, 0.082f, 0.092f), new SysVec3(0.022f, 0.015f, 0.024f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.LeatherBellows:
                    EmitLeatherBellowsModel(temp, outTris);
                    break;

                case PhysicalItemArchetype.IronBloomSponge:
                {
                    byte bloomTemp = temp == 0 ? (byte)205 : temp;
                    EmitIrregularRiverCobble(vSeed, MaterialIdCatalog.IronOre, bloomTemp, 0.12f, 0.095f, 0.11f, outTris);
                    EmitOreVeinNuggetsOnRock(vSeed ^ 0xA5A5u, MaterialIdCatalog.MagmaBlock, bloomTemp, outTris);
                    break;
                }

                case PhysicalItemArchetype.WroughtIronBar:
                case PhysicalItemArchetype.MetalIngotBar:
                    EmitOrientedBox(new SysVec3(0f, -0.008f, 0f), new SysVec3(0.052f, 0.016f, 0.155f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, primaryMatId, temp, outTris);
                    EmitOrientedBox(new SysVec3(0f, 0.014f, 0f), new SysVec3(0.038f, 0.012f, 0.138f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, primaryMatId, temp, outTris);
                    EmitOrientedBox(new SysVec3(0f, 0.026f, 0f), new SysVec3(0.024f, 0.004f, 0.115f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.SlagGlassShard:
                    EmitSharpFlintCore(vSeed ^ 0x7711u, MaterialIdCatalog.NaturalObsidian, temp, outTris);
                    break;

                case PhysicalItemArchetype.WoodenWheel:
                    EmitWoodenWheelModel(primaryMatId, outTris);
                    break;

                case PhysicalItemArchetype.WildBushFoliage:
                    EmitWildBushModel(vSeed, bareRootsOnly: false, hasBerries: (dna.Flags & PhysicalItemShapeDna.FlagHasBerries) != 0, outTris);
                    break;

                case PhysicalItemArchetype.WildBushBareRoots:
                    EmitWildBushModel(vSeed, bareRootsOnly: true, hasBerries: false, outTris);
                    break;

                case PhysicalItemArchetype.ToolPrimitiveAxe:
                case PhysicalItemArchetype.ToolPrimitivePickaxe:
                case PhysicalItemArchetype.ToolPrimitiveKnife:
                case PhysicalItemArchetype.ToolPrimitiveHammer:
                {
                    float shaftHalf = archetype == PhysicalItemArchetype.ToolPrimitiveKnife ? 0.14f : 0.30f;
                    EmitHollowTubeSegment(new SysVec3(0f, -shaftHalf, 0f), new SysVec3(0f, shaftHalf, 0f), 0.024f, 0.021f, MaterialIdCatalog.OakWood, temp, outTris, sides: 6);
                    // Capraz bitki lifi dugumu
                    EmitHollowTubeSegment(new SysVec3(0f, shaftHalf - 0.055f, 0f), new SysVec3(0f, shaftHalf + 0.015f, 0f), 0.031f, 0.031f, MaterialIdCatalog.GlowingMoss, temp, outTris, sides: 6);
                    EmitOrientedBox(new SysVec3(0f, shaftHalf - 0.020f, 0f), new SysVec3(0.035f, 0.022f, 0.035f),
                        SysVec3.Normalize(new SysVec3(1f, 0.35f, 0f)), SysVec3.Normalize(new SysVec3(-0.35f, 1f, 0f)), SysVec3.UnitZ,
                        MaterialIdCatalog.GlowingMoss, temp, outTris);

                    byte stoneMat = (primaryMatId != 0 && primaryMatId != 1) ? primaryMatId : MaterialIdCatalog.Cobblestone;
                    if (dna.HasCustomKnapMask)
                    {
                        // Oyuncunun bizzat yonttugu 8x8 KnapMask64 tas basligini aletin ucuna dikey duzlemde monte et!
                        SysVec3 mountPos = archetype == PhysicalItemArchetype.ToolPrimitiveKnife
                            ? new SysVec3(0f, shaftHalf + 0.10f, 0f)
                            : new SysVec3(archetype == PhysicalItemArchetype.ToolPrimitiveAxe ? 0.035f : 0f, shaftHalf - 0.015f, 0f);
                        float scaleMult = archetype == PhysicalItemArchetype.ToolPrimitivePickaxe ? 1.18f : 0.96f;
                        // Slab normali Z eksenine baksin, X genisligi yatay/dikey alet agzi olsun
                        EmitKnappedMaskSlabTransformed(
                            dna.KnapMask64, stoneMat, temp, mountPos,
                            axisRight: SysVec3.UnitX * scaleMult,
                            axisThickness: SysVec3.UnitZ * (archetype == PhysicalItemArchetype.ToolPrimitiveHammer ? 1.65f : 0.85f),
                            axisForward: SysVec3.UnitY * scaleMult,
                            outTris);
                    }
                    else
                    {
                        SysVec3 headExt = archetype switch
                        {
                            PhysicalItemArchetype.ToolPrimitivePickaxe => new SysVec3(0.16f, 0.028f, 0.028f),
                            PhysicalItemArchetype.ToolPrimitiveHammer => new SysVec3(0.095f, 0.052f, 0.055f),
                            PhysicalItemArchetype.ToolPrimitiveKnife => new SysVec3(0.024f, 0.12f, 0.012f),
                            _ => new SysVec3(0.095f, 0.055f, 0.022f)
                        };
                        SysVec3 headPos = archetype == PhysicalItemArchetype.ToolPrimitiveKnife
                            ? new SysVec3(0f, shaftHalf + 0.10f, 0f)
                            : new SysVec3(archetype == PhysicalItemArchetype.ToolPrimitiveAxe ? 0.045f : 0f, shaftHalf - 0.015f, 0f);
                        EmitOrientedBox(headPos, headExt, SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, stoneMat, temp, outTris);
                    }
                    break;
                }

                case WeatherBarometer:
                    EmitWeatherBarometerModel(in dna, outTris);
                    break;

                case WeatherThermometer:
                    EmitWeatherThermometerModel(in dna, outTris);
                    break;

                case WeatherHygrometer:
                    EmitWeatherHygrometerModel(in dna, outTris);
                    break;

                case WeatherWindVaneAnemometer:
                    EmitWeatherWindVaneAnemometerModel(in dna, outTris);
                    break;

                case WeatherRainGauge:
                    EmitWeatherRainGaugeModel(in dna, outTris);
                    break;

                case MetalLightningRod:
                    EmitMetalLightningRodModel(in dna, outTris);
                    break;

                case PhysicalItemArchetype.WindmillSailPanel:
                    EmitWindmillSailPanelItemModel(outTris);
                    break;

                case PhysicalItemArchetype.WildGrainBundle:
                    EmitWildGrainBundleModel(vSeed, outTris);
                    break;

                case PhysicalItemArchetype.MilledFlour:
                case PhysicalItemArchetype.CrushedFluxPowder:
                    EmitPowderSackOrMoundModel(vSeed, MaterialIdCatalog.Marble, temp, outTris);
                    break;

                case PhysicalItemArchetype.CrushedOrePowder:
                    EmitCrushedGravelCluster(vSeed, primaryMatId != 0 ? primaryMatId : MaterialIdCatalog.IronOre, temp, outTris);
                    break;

                case PhysicalItemArchetype.WovenClothTunic:
                case PhysicalItemArchetype.OiledLeatherWindbreaker:
                case PhysicalItemArchetype.HeavyFurWinterParka:
                    EmitWinterGarmentTorsoModel(archetype, primaryMatId, outTris);
                    break;

                case PhysicalItemArchetype.FurLinedWinterBoots:
                    EmitWinterBootsPairModel(primaryMatId, outTris);
                    break;

                case PhysicalItemArchetype.ToolHandSaw:
                    EmitHandSawModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.ToolAdze:
                    EmitAdzeModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.ToolTrowel:
                    EmitTrowelModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.WoodenWedgeStake:
                    EmitWoodenWedgeStakeModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.CobPlasterBall:
                    EmitCobPlasterBallModel(vSeed, primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.LimePasteBucket:
                    EmitLimePasteBucketModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.TimberPlankBoard:
                    EmitTimberPlankBoardModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.WattleWeavePanel:
                    EmitWattleWeavePanelModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.ThatchRoofBundle:
                    EmitThatchRoofBundleModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.CarpentryKitCrate:
                    EmitCarpentryKitCrateModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.WoodenDowelPegPin:
                    EmitWoodenDowelPegPinModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.WroughtIronNailPin:
                    EmitWroughtIronNailPinModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.BentIronNailPin:
                    EmitBentIronNailPinModel(primaryMatId, temp, outTris);
                    break;

                case AshlarBlockItem:
                    EmitAshlarBlockModel(primaryMatId, temp, outTris);
                    break;

                case FiredBrickItem:
                    EmitFiredBrickModel(primaryMatId, temp, outTris);
                    break;

                case AdobeBrickItem:
                    EmitAdobeOrGreenBrickModel(primaryMatId, in dna, forceWetGreen: false, outTris);
                    break;

                case GreenBrickItem:
                    EmitAdobeOrGreenBrickModel(primaryMatId, in dna, forceWetGreen: true, outTris);
                    break;

                case RoofTileItem:
                    EmitRoofTileModel(primaryMatId, temp, outTris);
                    break;

                case GlassPaneItem:
                    EmitGlassPaneModel(primaryMatId, temp, outTris);
                    break;

                case ToolMasonChiselItem:
                    EmitMasonChiselModel(primaryMatId, temp, outTris);
                    break;

                case ToolChalkLineItem:
                    EmitChalkLineModel(primaryMatId, temp, outTris);
                    break;

                case ToolPlumbAndLevelItem:
                    EmitPlumbAndLevelModel(primaryMatId, temp, outTris);
                    break;

                case MortarBucketItem:
                    EmitMortarBucketModel(primaryMatId, temp, outTris);
                    break;

                case RammedEarthMixBucketItem:
                    EmitRammedEarthBucketModel(primaryMatId, temp, outTris);
                    break;

                case WoodenArchCenteringItem:
                    EmitWoodenArchCenteringModel(primaryMatId, temp, outTris);
                    break;

                case FloorJoistIronStrapItem:
                    EmitFloorJoistIronStrapModel(primaryMatId, temp, outTris);
                    break;

                case PortlandCementBagItem:
                    EmitPortlandCementBagModel(primaryMatId, temp, outTris);
                    break;

                case FreshConcreteBucketItem:
                case GrobetonLevelingBucketItem:
                case RomanPozzolanaConcreteBucketItem:
                case HydraulicResonanceConcreteBucketItem:
                    EmitFreshConcreteBucketModel(primaryMatId, temp, outTris, isHydraulicResonance: archetype == HydraulicResonanceConcreteBucketItem);
                    break;

                case SteelRebarBundleItem:
                    EmitSteelRebarBundleModel(primaryMatId, temp, outTris);
                    break;

                case TimberWedgeShoringPropItem:
                    EmitTelescopicShoringPropModel(primaryMatId, temp, outTris);
                    break;

                case SteelAnchorBoltSetItem:
                    EmitSteelAnchorBoltSetModel(primaryMatId, temp, outTris);
                    break;

                case SteelHBeamColumnItem:
                    EmitSteelHBeamColumnModel(primaryMatId, temp, outTris);
                    break;

                case SteelGuyWireBraceItem:
                    EmitSteelGuyWireBraceModel(primaryMatId, temp, outTris);
                    break;

                case SteelXBraceAndDeckItem:
                    EmitSteelXBraceAndDeckModel(primaryMatId, temp, outTris);
                    break;

                case IronTampingRodItem:
                    EmitIronTampingRodModel(primaryMatId, temp, outTris);
                    break;

                case BlacksmithBoxSpannerAndDriftPinItem:
                    EmitTorqueWrenchModel(primaryMatId, temp, outTris);
                    break;

                case TimberFormworkBoardItem:
                    EmitPlywoodSheathingPanelModel(primaryMatId, temp, outTris);
                    break;

                case SlidingEarthFormworkItem:
                    EmitSlidingEarthFormworkModel(primaryMatId, temp, outTris);
                    break;

                case CementClinkerItem:
                    EmitCementClinkerModel(vSeed, primaryMatId, temp, outTris);
                    break;

                case StructuralLogBeamItem:
                    EmitTimberPlankBoardModel(primaryMatId, temp, outTris);
                    break;

                case HeavySiteRigKitItem:
                    EmitCarpentryKitCrateModel(primaryMatId, temp, outTris);
                    break;

                case WoodenFormworkMalletItem:
                    EmitAdzeModel(primaryMatId, temp, outTris);
                    break;

                case ResonanceCompactionStaffItem:
                    EmitResonanceCompactionStaffModel(primaryMatId, temp, outTris);
                    break;

                case QuarryFeatherAndWedgesItem:
                    EmitMasonChiselModel(primaryMatId, temp, outTris);
                    break;

                case BrickHodCarrierItem:
                    EmitCarpentryKitCrateModel(primaryMatId, temp, outTris);
                    break;

                case HaulerCarryHook:
                    EmitFloorJoistIronStrapModel(primaryMatId, temp, outTris);
                    break;

                case IronTongsItem:
                    EmitIronTongsModel(primaryMatId, temp, outTris);
                    break;

                case WoodAshItem:
                    EmitSoftEarthMound(vSeed, primaryMatId, temp, 0.055f, outTris);
                    break;

                case BrickRubbleItem:
                    EmitCrushedGravelCluster(vSeed, primaryMatId, temp, outTris);
                    break;

                case ToolSledgehammerItem:
                    EmitToolSledgehammerModel(primaryMatId, temp, outTris);
                    break;

                case DemolitionChargeTntItem:
                    EmitDemolitionChargeTntModel(primaryMatId, temp, outTris);
                    break;

                case PhysicalItemArchetype.ArchitecturalBlock:
                default:
                    EmitBeveledArchitecturalBlockModel(primaryMatId, temp, outTris);
                    break;
            }
        }

        public static void EmitKnappedMaskSlab(ulong mask64, byte matId, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            EmitKnappedMaskSlabTransformed(mask64, matId, temp, SysVec3.Zero, SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, outTris);
        }

        public static void EmitKnappedMaskSlabTransformed(
            ulong mask64,
            byte matId,
            byte temp,
            SysVec3 originOffset,
            SysVec3 axisRight,
            SysVec3 axisThickness,
            SysVec3 axisForward,
            List<FacetedVoxelTriangle> outTris)
        {
            const float cellSize = 0.032f;
            const float halfSpan = cellSize * 4f;
            const float halfThick = 0.024f;

            float rightLen = axisRight.Length();
            float thickLen = axisThickness.Length();
            float fwdLen = axisForward.Length();
            SysVec3 uR = rightLen > 0.0001f ? (axisRight / rightLen) : SysVec3.UnitX;
            SysVec3 uT = thickLen > 0.0001f ? (axisThickness / thickLen) : SysVec3.UnitY;
            SysVec3 uF = fwdLen > 0.0001f ? (axisForward / fwdLen) : SysVec3.UnitZ;

            for (int cz = 0; cz < 8; cz++)
            {
                for (int cx = 0; cx < 8; cx++)
                {
                    int bit = cz * 8 + cx;
                    if ((mask64 & (1UL << bit)) == 0UL) continue;

                    bool edgeCell = cx == 0 || cx == 7 || cz == 0 || cz == 7 ||
                                    (mask64 & (1UL << (cz * 8 + (cx - 1)))) == 0UL ||
                                    (mask64 & (1UL << (cz * 8 + (cx + 1)))) == 0UL ||
                                    (mask64 & (1UL << ((cz - 1) * 8 + cx))) == 0UL ||
                                    (mask64 & (1UL << ((cz + 1) * 8 + cx))) == 0UL;

                    float microRelief = (((cx * 17 + cz * 31) % 5) - 2) * 0.0018f;
                    float bevelH = (edgeCell ? halfThick * 0.64f : halfThick) + microRelief;
                    float localX = -halfSpan + (cx + 0.5f) * cellSize;
                    float localZ = -halfSpan + (cz + 0.5f) * cellSize;
                    SysVec3 c = originOffset + axisRight * localX + axisForward * localZ;
                    EmitOrientedBox(
                        c,
                        new SysVec3(cellSize * 0.495f * rightLen, bevelH * thickLen, cellSize * 0.495f * fwdLen),
                        uR, uT, uF, matId, temp, outTris);
                }
            }
        }

#if UNITY_5_3_OR_NEWER
        public const float KnappingSlabCellSizeMeters = 0.052f;
        public const float KnappingSlabHalfSpanMeters = KnappingSlabCellSizeMeters * 4f; // 0.208m -> 0.416m x 0.416m dolgun yer tasi

        /// <summary>
        /// Faz 2.2 (Asama 2.2): Yerdeki aktif yontulan tasin 3B modelini, ustundeki tebesir/cizik hayalet kalip cizgisini
        /// (outlineDrawProgress01: 0..1) ve farenin ustunde durdugu hucre vurgusunu sifir doku VRAM ile uretir.
        /// </summary>
        public static Mesh BuildInteractiveKnappingSlabMesh(
            ulong currentMask64,
            ulong templateMask64,
            byte stoneMatId,
            int hoveredCellX,
            int hoveredCellZ,
            float outlineDrawProgress01)
        {
            SharedBuildTris.Clear();
            byte baseMat = stoneMatId != 0 ? stoneMatId : MaterialIdCatalog.Stone;
            const float cellSize = KnappingSlabCellSizeMeters;
            const float halfSpan = KnappingSlabHalfSpanMeters;
            const float halfThick = 0.038f;

            // 1) Mevcut 8x8 tas kutlesi + hedef hucre vurgusu
            for (int cz = 0; cz < 8; cz++)
            {
                for (int cx = 0; cx < 8; cx++)
                {
                    int bit = cz * 8 + cx;
                    ulong bitFlag = 1UL << bit;
                    if ((currentMask64 & bitFlag) == 0UL) continue;

                    bool edgeCell = cx == 0 || cx == 7 || cz == 0 || cz == 7 ||
                                    (currentMask64 & (1UL << (cz * 8 + (cx - 1)))) == 0UL ||
                                    (currentMask64 & (1UL << (cz * 8 + (cx + 1)))) == 0UL ||
                                    (currentMask64 & (1UL << ((cz - 1) * 8 + cx))) == 0UL ||
                                    (currentMask64 & (1UL << ((cz + 1) * 8 + cx))) == 0UL;

                    bool isHovered = cx == hoveredCellX && cz == hoveredCellZ;
                    bool isCore = (templateMask64 & bitFlag) != 0UL;
                    byte cellMat = baseMat;
                    if (isHovered)
                    {
                        // Cizgi disi fazlaliksa yesilimsi-acik vurgu, cizgi ici cekirdekse turuncu uyari vurgusu!
                        cellMat = isCore ? MaterialIdCatalog.CopperOre : MaterialIdCatalog.GlowingMoss;
                    }
                    else if (!isCore && outlineDrawProgress01 >= 0.99f)
                    {
                        // Dis fazlalik bolgesini cok hafif koyu tas tonuyla ayirt et ki kalip daha rahat okunsun
                        cellMat = baseMat == MaterialIdCatalog.Stone ? MaterialIdCatalog.Cobblestone : baseMat;
                    }

                    float microH = (((cx * 23 + cz * 13) % 5) - 2) * 0.002f;
                    float h = (edgeCell ? halfThick * 0.72f : halfThick) + microH + (isHovered ? 0.004f : 0f);
                    SysVec3 c = new SysVec3(-halfSpan + (cx + 0.5f) * cellSize, 0f, -halfSpan + (cz + 0.5f) * cellSize);
                    EmitOrientedBox(c, new SysVec3(cellSize * 0.495f, h, cellSize * 0.495f),
                        SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, cellMat, 0, SharedBuildTris);
                }
            }

            // 2) Cakmaktasi ile tasin ust yuzeyine cizilen hayalet kalip sinir cizgisi (0..1 ilerlemeli!)
            if (outlineDrawProgress01 > 0.01f && templateMask64 != 0UL)
            {
                int totalEdges = CountTemplateBoundaryEdges(templateMask64);
                int edgesToDraw = Math.Max(1, (int)MathF.Round(totalEdges * Math.Clamp(outlineDrawProgress01, 0f, 1f)));
                int drawn = 0;
                const float lineY = halfThick + 0.0055f;
                const float lineHalfW = 0.0032f;

                for (int cz = 0; cz < 8 && drawn < edgesToDraw; cz++)
                {
                    for (int cx = 0; cx < 8 && drawn < edgesToDraw; cx++)
                    {
                        if ((templateMask64 & (1UL << (cz * 8 + cx))) == 0UL) continue;
                        // Sadece altinda hala tas varsa tebesir cizgisini goster
                        bool cellIntact = (currentMask64 & (1UL << (cz * 8 + cx))) != 0UL;
                        float x0 = -halfSpan + cx * cellSize;
                        float x1 = x0 + cellSize;
                        float z0 = -halfSpan + cz * cellSize;
                        float z1 = z0 + cellSize;
                        float xm = (x0 + x1) * 0.5f;
                        float zm = (z0 + z1) * 0.5f;

                        // Sol sinir
                        if (cx == 0 || (templateMask64 & (1UL << (cz * 8 + (cx - 1)))) == 0UL)
                        {
                            drawn++;
                            if (cellIntact)
                                EmitOrientedBox(new SysVec3(x0, lineY, zm), new SysVec3(lineHalfW, 0.0028f, cellSize * 0.51f),
                                    SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.QuartzGem, 25, SharedBuildTris);
                        }
                        // Sag sinir
                        if (drawn < edgesToDraw && (cx == 7 || (templateMask64 & (1UL << (cz * 8 + (cx + 1)))) == 0UL))
                        {
                            drawn++;
                            if (cellIntact)
                                EmitOrientedBox(new SysVec3(x1, lineY, zm), new SysVec3(lineHalfW, 0.0028f, cellSize * 0.51f),
                                    SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.QuartzGem, 25, SharedBuildTris);
                        }
                        // Alt sinir
                        if (drawn < edgesToDraw && (cz == 0 || (templateMask64 & (1UL << ((cz - 1) * 8 + cx))) == 0UL))
                        {
                            drawn++;
                            if (cellIntact)
                                EmitOrientedBox(new SysVec3(xm, lineY, z0), new SysVec3(cellSize * 0.51f, 0.0028f, lineHalfW),
                                    SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.QuartzGem, 25, SharedBuildTris);
                        }
                        // Ust sinir
                        if (drawn < edgesToDraw && (cz == 7 || (templateMask64 & (1UL << ((cz + 1) * 8 + cx))) == 0UL))
                        {
                            drawn++;
                            if (cellIntact)
                                EmitOrientedBox(new SysVec3(xm, lineY, z1), new SysVec3(cellSize * 0.51f, 0.0028f, lineHalfW),
                                    SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.QuartzGem, 25, SharedBuildTris);
                        }
                    }
                }
            }

            return HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(SharedBuildTris, "Mesh_InteractiveStoneKnappingSlab");
        }

        private static int CountTemplateBoundaryEdges(ulong templateMask64)
        {
            int count = 0;
            for (int cz = 0; cz < 8; cz++)
            {
                for (int cx = 0; cx < 8; cx++)
                {
                    if ((templateMask64 & (1UL << (cz * 8 + cx))) == 0UL) continue;
                    if (cx == 0 || (templateMask64 & (1UL << (cz * 8 + (cx - 1)))) == 0UL) count++;
                    if (cx == 7 || (templateMask64 & (1UL << (cz * 8 + (cx + 1)))) == 0UL) count++;
                    if (cz == 0 || (templateMask64 & (1UL << ((cz - 1) * 8 + cx))) == 0UL) count++;
                    if (cz == 7 || (templateMask64 & (1UL << ((cz + 1) * 8 + cx))) == 0UL) count++;
                }
            }
            return Math.Max(1, count);
        }
#endif

        private static void EmitBentNaturalBranch(uint seed, byte woodMat, byte temp, bool isBrokenShort, List<FacetedVoxelTriangle> outTris)
        {
            float len = isBrokenShort ? 0.30f : (0.46f + Rand01(ref seed) * 0.16f);
            float r0 = 0.024f + Rand01(ref seed) * 0.009f;
            float bendX = (Rand01(ref seed) - 0.5f) * 0.075f;
            float bendY = (Rand01(ref seed) - 0.35f) * 0.045f;

            SysVec3 p0 = new SysVec3(-bendX * 0.4f, 0f, -len * 0.5f);
            SysVec3 p1 = new SysVec3(bendX * 0.65f, bendY, -len * 0.08f);
            SysVec3 p2 = new SysVec3(-bendX * 0.35f, bendY * 0.5f, len * 0.24f);
            SysVec3 p3 = new SysVec3(bendX * 0.25f, 0.01f, len * 0.5f);

            EmitHollowTubeSegment(p0, p1, r0, r0 * 0.88f, woodMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(p1, p2, r0 * 0.88f, r0 * 0.74f, woodMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(p2, p3, r0 * 0.74f, r0 * 0.56f, woodMat, temp, outTris, sides: 6);

            if (!isBrokenShort && Rand01(ref seed) > 0.32f)
            {
                float sideSign = Rand01(ref seed) > 0.5f ? 1f : -1f;
                SysVec3 forkEnd = p1 + new SysVec3(sideSign * 0.11f, 0.035f, 0.13f);
                EmitHollowTubeSegment(p1, forkEnd, r0 * 0.55f, r0 * 0.28f, woodMat, temp, outTris, sides: 5);
            }
        }

        private static void EmitSplitFirewoodWedge(uint seed, byte barkMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            float halfLen = 0.22f + Rand01(ref seed) * 0.04f;
            float radius = 0.075f + Rand01(ref seed) * 0.018f;
            SysVec3 a0 = new SysVec3(0f, -0.03f, -halfLen);
            SysVec3 b0 = new SysVec3(-radius, -0.02f, -halfLen);
            SysVec3 c0 = new SysVec3(radius, -0.02f, -halfLen);
            SysVec3 d0 = new SysVec3(0f, radius * 0.85f, -halfLen);

            SysVec3 a1 = new SysVec3(0f, -0.03f, halfLen);
            SysVec3 b1 = new SysVec3(-radius * 0.92f, -0.02f, halfLen);
            SysVec3 c1 = new SysVec3(radius * 0.92f, -0.02f, halfLen);
            SysVec3 d1 = new SysVec3(0f, radius * 0.80f, halfLen);

            byte innerWood = MaterialIdCatalog.WoodPlank;
            AddQuad(b0, b1, d1, d0, innerWood, temp, 210, outTris);
            AddQuad(d0, d1, c1, c0, innerWood, temp, 200, outTris);
            AddQuad(b0, a0, a1, b1, barkMat, temp, 165, outTris);
            AddQuad(a0, c0, c1, a1, barkMat, temp, 165, outTris);
            AddQuad(b0, d0, c0, a0, innerWood, temp, 185, outTris);
            AddQuad(a1, c1, d1, b1, innerWood, temp, 185, outTris);
        }

        private static void EmitOverlappingLeafPile(uint seed, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            int leafCount = 4 + (int)(seed % 3u);
            for (int i = 0; i < leafCount; i++)
            {
                float angle = i * 1.35f + Rand01(ref seed) * 0.55f;
                float dist = 0.025f + i * 0.012f;
                float y = -0.015f + i * 0.009f;
                SysVec3 center = new SysVec3(MathF.Cos(angle) * dist, y, MathF.Sin(angle) * dist);
                SysVec3 fwd = new SysVec3(MathF.Cos(angle), 0.14f - i * 0.02f, MathF.Sin(angle));
                fwd = SysVec3.Normalize(fwd);
                SysVec3 right = SysVec3.Normalize(SysVec3.Cross(SysVec3.UnitY, fwd));
                SysVec3 up = SysVec3.Normalize(SysVec3.Cross(fwd, right));

                byte leafMat = (i & 1) == 0 ? MaterialIdCatalog.Grass : MaterialIdCatalog.GlowingMoss;
                EmitSingleDiamondLeaf(center, right, up, fwd, 0.084f, 0.138f, leafMat, temp, outTris);
            }
        }

        private static void EmitSingleDiamondLeaf(
            SysVec3 center, SysVec3 right, SysVec3 up, SysVec3 fwd,
            float halfW, float halfL, byte mat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            SysVec3 stem = center - fwd * halfL;
            SysVec3 tip = center + fwd * halfL - up * 0.008f;
            SysVec3 midTop = center + up * 0.007f;
            SysVec3 midBot = center - up * 0.005f;
            SysVec3 sideL = center - right * halfW;
            SysVec3 sideR = center + right * halfW;

            AddTri(stem, sideL, midTop, mat, temp, 215, outTris);
            AddTri(sideL, tip, midTop, mat, temp, 210, outTris);
            AddTri(stem, midTop, sideR, mat, temp, 200, outTris);
            AddTri(midTop, tip, sideR, mat, temp, 195, outTris);

            AddTri(stem, midBot, sideL, mat, temp, 155, outTris);
            AddTri(sideL, midBot, tip, mat, temp, 150, outTris);
            AddTri(stem, sideR, midBot, mat, temp, 155, outTris);
            AddTri(midBot, sideR, tip, mat, temp, 150, outTris);
        }

        private static void EmitBraidedFiberCoil(uint seed, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            const int segments = 8;
            float ringR = 0.092f + Rand01(ref seed) * 0.014f;
            float strandR = 0.024f;
            for (int s = 0; s < segments; s++)
            {
                float a0 = (s / (float)segments) * MathF.PI * 2f;
                float a1 = ((s + 1) / (float)segments) * MathF.PI * 2f;
                float wave0 = MathF.Sin(a0 * 3f) * 0.008f;
                float wave1 = MathF.Sin(a1 * 3f) * 0.008f;
                SysVec3 p0 = new SysVec3(MathF.Cos(a0) * ringR, wave0, MathF.Sin(a0) * ringR);
                SysVec3 p1 = new SysVec3(MathF.Cos(a1) * ringR, wave1, MathF.Sin(a1) * ringR);
                byte mat = (s & 1) == 0 ? MaterialIdCatalog.GlowingMoss : MaterialIdCatalog.ThatchTile;
                EmitHollowTubeSegment(p0, p1, strandR, strandR, mat, temp, outTris, sides: 5);
            }
        }

        private static void EmitIrregularRiverCobble(
            uint seed, byte matId, byte temp, float rx, float ry, float rz, List<FacetedVoxelTriangle> outTris)
        {
            EmitDeformedOctaSphere(seed, SysVec3.Zero, rx, ry, rz, flattenBottom: 0.55f, sharpnessJitter: 0.24f, matId, temp, outTris);
        }

        private static void EmitSharpFlintCore(uint seed, byte matId, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            float len = 0.128f + Rand01(ref seed) * 0.026f;
            float wid = 0.088f + Rand01(ref seed) * 0.020f;
            float hgt = 0.056f + Rand01(ref seed) * 0.014f;

            SysVec3 tipF = new SysVec3((Rand01(ref seed) - 0.5f) * 0.02f, -0.005f, len);
            SysVec3 buttB = new SysVec3(0f, 0f, -len * 0.85f);
            SysVec3 ridgeBack = new SysVec3((Rand01(ref seed) - 0.5f) * 0.014f, hgt * 0.82f, -len * 0.32f);
            SysVec3 ridgeFront = new SysVec3((Rand01(ref seed) - 0.5f) * 0.016f, hgt, len * 0.22f);
            SysVec3 keelBack = new SysVec3(0f, -hgt * 0.58f, -len * 0.30f);
            SysVec3 keelFront = new SysVec3(0f, -hgt * 0.65f, len * 0.20f);
            SysVec3 edgeBL = new SysVec3(-wid * 0.84f, -0.003f, -len * 0.28f);
            SysVec3 edgeFL = new SysVec3(-wid, -0.004f, len * 0.24f);
            SysVec3 edgeBR = new SysVec3(wid * 0.84f, -0.003f, -len * 0.28f);
            SysVec3 edgeFR = new SysVec3(wid, -0.004f, len * 0.24f);

            // Ust konkoidal fasetler
            AddTri(buttB, edgeBL, ridgeBack, matId, temp, 222, outTris);
            AddQuad(edgeBL, edgeFL, ridgeFront, ridgeBack, matId, temp, 232, outTris);
            AddTri(edgeFL, tipF, ridgeFront, matId, temp, 240, outTris);
            AddTri(buttB, ridgeBack, edgeBR, matId, temp, 194, outTris);
            AddQuad(ridgeBack, ridgeFront, edgeFR, edgeBR, matId, temp, 204, outTris);
            AddTri(ridgeFront, tipF, edgeFR, matId, temp, 212, outTris);

            // Alt konkoidal fasetler
            AddTri(buttB, keelBack, edgeBL, matId, temp, 144, outTris);
            AddQuad(keelBack, keelFront, edgeFL, edgeBL, matId, temp, 150, outTris);
            AddTri(edgeFL, keelFront, tipF, matId, temp, 156, outTris);
            AddTri(buttB, edgeBR, keelBack, matId, temp, 142, outTris);
            AddQuad(edgeBR, edgeFR, keelFront, keelBack, matId, temp, 148, outTris);
            AddTri(keelFront, edgeFR, tipF, matId, temp, 154, outTris);
        }

        private static void EmitQuartzPrismCluster(uint seed, byte matId, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            EmitDeformedOctaSphere(seed, new SysVec3(0f, -0.055f, 0f), 0.075f, 0.032f, 0.070f, 0.7f, 0.18f, MaterialIdCatalog.Stone, temp, outTris);
            int spires = 3 + (int)(seed & 1u);
            for (int i = 0; i < spires; i++)
            {
                float ang = i * 2.1f + Rand01(ref seed) * 0.5f;
                float tilt = i == 0 ? 0.12f : 0.42f + Rand01(ref seed) * 0.22f;
                float h = i == 0 ? 0.165f : (0.105f + Rand01(ref seed) * 0.045f);
                float rad = i == 0 ? 0.036f : 0.025f;
                SysVec3 baseP = new SysVec3(MathF.Cos(ang) * 0.025f, -0.045f, MathF.Sin(ang) * 0.025f);
                SysVec3 dir = SysVec3.Normalize(new SysVec3(MathF.Cos(ang) * tilt, 1f, MathF.Sin(ang) * tilt));
                SysVec3 midP = baseP + dir * (h * 0.72f);
                SysVec3 tipP = baseP + dir * h;
                EmitHollowTubeSegment(baseP, midP, rad, rad * 0.92f, matId, temp, outTris, sides: 6);
                EmitHollowTubeSegment(midP, tipP, rad * 0.92f, 0.003f, matId, temp, outTris, sides: 6);
            }
        }

        private static void EmitOreVeinNuggetsOnRock(uint seed, byte oreMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            for (int i = 0; i < 4; i++)
            {
                float ang = i * 1.57f + Rand01(ref seed) * 0.6f;
                SysVec3 offset = new SysVec3(MathF.Cos(ang) * 0.068f, 0.022f + (i & 1) * 0.028f, MathF.Sin(ang) * 0.062f);
                EmitDeformedOctaSphere(seed + (uint)(i * 97), offset, 0.038f, 0.032f, 0.036f, 0f, 0.28f, oreMat, temp, outTris);
            }
        }

        private static void EmitCrushedGravelCluster(uint seed, byte oreMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            for (int i = 0; i < 6; i++)
            {
                float ang = i * 1.05f + Rand01(ref seed) * 0.35f;
                float r = i == 0 ? 0f : 0.052f + (i & 1) * 0.018f;
                SysVec3 c = new SysVec3(MathF.Cos(ang) * r, -0.018f + (i == 0 ? 0.022f : 0f), MathF.Sin(ang) * r);
                EmitDeformedOctaSphere(seed + (uint)(i * 53), c, 0.034f, 0.026f, 0.032f, 0.5f, 0.30f, oreMat, temp, outTris);
            }
        }

        private static void EmitSoftEarthMound(uint seed, byte matId, byte temp, float height, List<FacetedVoxelTriangle> outTris)
        {
            EmitDeformedOctaSphere(seed, new SysVec3(0f, -0.008f, 0f), 0.142f, height, 0.138f, flattenBottom: 0.85f, sharpnessJitter: 0.18f, matId, temp, outTris);
        }

        private static void EmitOrganicMeatCut(uint seed, byte meatMat, bool showRawBone, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            EmitDeformedOctaSphere(seed, SysVec3.Zero, 0.095f, 0.042f, 0.072f, flattenBottom: 0.45f, sharpnessJitter: 0.14f, meatMat, temp, outTris);
            if (showRawBone)
            {
                EmitHollowTubeSegment(new SysVec3(-0.02f, 0.005f, 0f), new SysVec3(0.115f, 0.012f, 0.01f),
                    0.016f, 0.019f, MaterialIdCatalog.BoneIvory, temp, outTris, sides: 5);
            }
        }

        private static void EmitWildBerryCluster(uint seed, List<FacetedVoxelTriangle> outTris)
        {
            EmitSingleDiamondLeaf(new SysVec3(0f, -0.015f, 0f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, 0.055f, 0.075f, MaterialIdCatalog.Grass, 0, outTris);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.57f + Rand01(ref seed) * 0.4f;
                SysVec3 p = new SysVec3(MathF.Cos(a) * 0.026f, 0.012f + (i == 0 ? 0.015f : 0f), MathF.Sin(a) * 0.026f);
                EmitDeformedOctaSphere(seed + (uint)i, p, 0.021f, 0.020f, 0.021f, 0f, 0.08f, MaterialIdCatalog.RedDiamondGem, 0, outTris);
            }
        }

        private static void EmitRolledAnimalHide(uint seed, byte hideMat, List<FacetedVoxelTriangle> outTris)
        {
            float halfL = 0.15f + Rand01(ref seed) * 0.02f;
            EmitHollowTubeSegment(new SysVec3(0f, 0f, -halfL), new SysVec3(0f, 0f, halfL), 0.055f, 0.050f, hideMat, 0, outTris, sides: 7);
            EmitHollowTubeSegment(new SysVec3(0f, 0f, -0.02f), new SysVec3(0f, 0f, 0.02f), 0.060f, 0.060f, MaterialIdCatalog.GlowingMoss, 0, outTris, sides: 7);
        }

        private static void EmitCharcoalLumpCluster(uint seed, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            for (int i = 0; i < 3; i++)
            {
                float a = i * 2.09f + Rand01(ref seed) * 0.4f;
                SysVec3 p = new SysVec3(MathF.Cos(a) * 0.038f, (i - 1) * 0.012f, MathF.Sin(a) * 0.038f);
                SysVec3 dir = SysVec3.Normalize(new SysVec3(MathF.Cos(a + 1.1f), 0.25f, MathF.Sin(a + 1.1f)));
                EmitHollowTubeSegment(p - dir * 0.065f, p + dir * 0.065f, 0.030f, 0.026f, MaterialIdCatalog.Coal, temp, outTris, sides: 5);
            }
        }

        private static void EmitLeatherBellowsModel(byte temp, List<FacetedVoxelTriangle> outTris)
        {
            EmitOrientedBox(new SysVec3(0f, -0.025f, -0.03f), new SysVec3(0.085f, 0.012f, 0.13f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.030f, -0.03f), new SysVec3(0.085f, 0.012f, 0.13f), SysVec3.UnitX, SysVec3.Normalize(new SysVec3(0f, 1f, -0.15f)), SysVec3.Normalize(new SysVec3(0f, 0.15f, 1f)), MaterialIdCatalog.OakWood, temp, outTris);
            EmitHollowTubeSegment(new SysVec3(0f, -0.015f, -0.11f), new SysVec3(0f, 0.022f, 0.06f), 0.068f, 0.045f, MaterialIdCatalog.LeatherPadding, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, 0f, 0.08f), new SysVec3(0f, 0f, 0.19f), 0.024f, 0.014f, MaterialIdCatalog.Bronze, temp, outTris, sides: 6);
        }

        private static void EmitWoodenWheelModel(byte woodMat, List<FacetedVoxelTriangle> outTris)
        {
            const int segs = 8;
            const float r = 0.18f;
            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * MathF.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * MathF.PI * 2f;
                SysVec3 p0 = new SysVec3(0f, MathF.Sin(a0) * r, MathF.Cos(a0) * r);
                SysVec3 p1 = new SysVec3(0f, MathF.Sin(a1) * r, MathF.Cos(a1) * r);
                EmitHollowTubeSegment(p0, p1, 0.024f, 0.024f, woodMat, 0, outTris, sides: 5);
            }
            EmitHollowTubeSegment(new SysVec3(0f, -r, 0f), new SysVec3(0f, r, 0f), 0.016f, 0.016f, woodMat, 0, outTris, sides: 4);
            EmitHollowTubeSegment(new SysVec3(0f, 0f, -r), new SysVec3(0f, 0f, r), 0.016f, 0.016f, woodMat, 0, outTris, sides: 4);
        }

        private static void EmitWildBushModel(uint seed, bool bareRootsOnly, bool hasBerries, List<FacetedVoxelTriangle> outTris)
        {
            int stems = 5 + (int)(seed % 3u);
            for (int i = 0; i < stems; i++)
            {
                float ang = (i / (float)stems) * MathF.PI * 2f + Rand01(ref seed) * 0.45f;
                float reach = bareRootsOnly ? 0.24f : (0.38f + Rand01(ref seed) * 0.16f);
                float topY = bareRootsOnly ? 0.22f : (0.52f + Rand01(ref seed) * 0.24f);
                SysVec3 baseP = new SysVec3(MathF.Cos(ang) * 0.05f, 0f, MathF.Sin(ang) * 0.05f);
                SysVec3 tipP = new SysVec3(MathF.Cos(ang) * reach, topY, MathF.Sin(ang) * reach);
                EmitHollowTubeSegment(baseP, tipP, 0.026f, 0.012f, MaterialIdCatalog.OakWood, 0, outTris, sides: 5);

                if (!bareRootsOnly)
                {
                    byte foliageMat = (i & 1) == 0 ? MaterialIdCatalog.Grass : MaterialIdCatalog.GlowingMoss;
                    EmitDeformedOctaSphere(seed + (uint)(i * 31), tipP, 0.22f, 0.16f, 0.22f, 0.15f, 0.22f, foliageMat, 0, outTris);
                    if (hasBerries && (i & 1) == 0)
                    {
                        SysVec3 berryPos = tipP + new SysVec3(MathF.Cos(ang) * 0.14f, 0.04f, MathF.Sin(ang) * 0.14f);
                        EmitDeformedOctaSphere(seed + (uint)(i * 71), berryPos, 0.045f, 0.042f, 0.045f, 0f, 0.10f, MaterialIdCatalog.RedDiamondGem, 0, outTris);
                    }
                }
            }

            if (!bareRootsOnly)
            {
                EmitDeformedOctaSphere(seed ^ 0xCC11u, new SysVec3(0f, 0.42f, 0f), 0.30f, 0.22f, 0.30f, 0.20f, 0.20f, MaterialIdCatalog.Grass, 0, outTris);
            }
        }

        private static void EmitWeatherBarometerModel(in PhysicalItemShapeDna dna, List<FacetedVoxelTriangle> outTris)
        {
            // Sekizgen mese govde + pirinc cerceve + kuvars/mermer kadran + hareketli basinc ibresi ve sabit referans ibresi
            EmitHollowTubeSegment(new SysVec3(0f, 0f, -0.045f), new SysVec3(0f, 0f, 0.015f), 0.165f, 0.155f, MaterialIdCatalog.OakWood, 0, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0f, 0.015f), new SysVec3(0f, 0f, 0.040f), 0.140f, 0.132f, MaterialIdCatalog.Bronze, 0, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0f, 0.036f), new SysVec3(0f, 0f, 0.044f), 0.118f, 0.116f, MaterialIdCatalog.Marble, 0, outTris, sides: 8);

            // Ust pirinc asma halkasi
            EmitHollowTubeSegment(new SysVec3(0f, 0.160f, -0.01f), new SysVec3(0f, 0.205f, -0.01f), 0.018f, 0.022f, MaterialIdCatalog.GoldOre, 0, outTris, sides: 6);

            // Basinc ibresi acisi (StageByte: 0..255 -> -125 deg .. +125 deg)
            float norm01 = dna.StageByte == 0 ? 0.52f : (dna.StageByte / 255f);
            float needleAngle = (norm01 - 0.5f) * 2.18f;
            SysVec3 needleDir = new SysVec3(MathF.Sin(needleAngle), MathF.Cos(needleAngle), 0f);
            EmitHollowTubeSegment(new SysVec3(0f, 0f, 0.046f), new SysVec3(0f, 0f, 0.046f) + needleDir * 0.098f, 0.009f, 0.003f, MaterialIdCatalog.Steel, 0, outTris, sides: 4);

            // Sabit referans ibresi (pirinc)
            SysVec3 refDir = SysVec3.Normalize(new SysVec3(0.32f, 0.94f, 0f));
            EmitHollowTubeSegment(new SysVec3(0f, 0f, 0.049f), new SysVec3(0f, 0f, 0.049f) + refDir * 0.088f, 0.007f, 0.003f, MaterialIdCatalog.GoldOre, 0, outTris, sides: 4);
        }

        private static void EmitWeatherThermometerModel(in PhysicalItemShapeDna dna, List<FacetedVoxelTriangle> outTris)
        {
            // Dikey ahsap plaka + kuvars kapiler tup + alt hazne + sicaklikla yukselen kirmizi sivi sutunu
            EmitOrientedBox(new SysVec3(0f, 0f, -0.018f), new SysVec3(0.062f, 0.215f, 0.016f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, 0, outTris);
            EmitHollowTubeSegment(new SysVec3(0f, -0.145f, 0.008f), new SysVec3(0f, 0.175f, 0.008f), 0.016f, 0.016f, MaterialIdCatalog.QuartzGem, 0, outTris, sides: 6);
            EmitDeformedOctaSphere(0x71E201u, new SysVec3(0f, -0.158f, 0.012f), 0.028f, 0.028f, 0.026f, 0f, 0.04f, MaterialIdCatalog.RubyGem, 45, outTris);

            float fill01 = dna.StageByte == 0 ? 0.55f : Math.Clamp(dna.StageByte / 255f, 0.08f, 1.0f);
            float colTopY = -0.135f + fill01 * 0.285f;
            EmitHollowTubeSegment(new SysVec3(0f, -0.145f, 0.014f), new SysVec3(0f, colTopY, 0.014f), 0.010f, 0.010f, MaterialIdCatalog.RedDiamondGem, 60, outTris, sides: 5);

            // Pirinc olcek cizgileri (Min / Donma 0C / Maks)
            EmitOrientedBox(new SysVec3(0.032f, -0.06f, 0.004f), new SysVec3(0.018f, 0.004f, 0.005f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Bronze, 0, outTris);
            EmitOrientedBox(new SysVec3(0.032f, 0.02f, 0.004f), new SysVec3(0.022f, 0.004f, 0.005f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.GoldOre, 0, outTris);
            EmitOrientedBox(new SysVec3(0.032f, 0.11f, 0.004f), new SysVec3(0.018f, 0.004f, 0.005f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Bronze, 0, outTris);
        }

        private static void EmitWeatherHygrometerModel(in PhysicalItemShapeDna dna, List<FacetedVoxelTriangle> outTris)
        {
            // Kuru ve Islak Hazneli Cift Tup Psikrometre + Alt Su Haznesi + Ust LCL Kadrani
            EmitOrientedBox(new SysVec3(0f, 0f, -0.020f), new SysVec3(0.095f, 0.210f, 0.018f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, 0, outTris);

            // Sol tup: Kuru hazne (Dry Bulb)
            EmitHollowTubeSegment(new SysVec3(-0.042f, -0.120f, 0.008f), new SysVec3(-0.042f, 0.145f, 0.008f), 0.014f, 0.014f, MaterialIdCatalog.QuartzGem, 0, outTris, sides: 6);
            EmitDeformedOctaSphere(0x8811u, new SysVec3(-0.042f, -0.135f, 0.010f), 0.022f, 0.022f, 0.022f, 0f, 0.04f, MaterialIdCatalog.RubyGem, 30, outTris);

            // Sag tup: Islak hazne (Wet Bulb) + islak pamuk fitil + su canagi
            EmitHollowTubeSegment(new SysVec3(0.042f, -0.120f, 0.008f), new SysVec3(0.042f, 0.145f, 0.008f), 0.014f, 0.014f, MaterialIdCatalog.SapphireGem, 0, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.042f, -0.165f, 0.010f), new SysVec3(0.042f, -0.115f, 0.010f), 0.018f, 0.016f, MaterialIdCatalog.GlowingMoss, 0, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.042f, -0.195f, 0.012f), new SysVec3(0.042f, -0.155f, 0.012f), 0.032f, 0.036f, MaterialIdCatalog.Clay, 0, outTris, sides: 6);

            // Ortada LCL / %RH pirinc ibre skalasi
            float rh01 = dna.StageByte == 0 ? 0.60f : (dna.StageByte / 255f);
            float indY = -0.08f + rh01 * 0.18f;
            EmitOrientedBox(new SysVec3(0f, indY, 0.014f), new SysVec3(0.026f, 0.008f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Bronze, 0, outTris);
        }

        private static void EmitWeatherWindVaneAnemometerModel(in PhysicalItemShapeDna dna, List<FacetedVoxelTriangle> outTris)
        {
            // Dikey demir direk + sabit K-D-G-B yon kollari + donen ruzgar gulu oku + 3 kepceli anemometre carki
            EmitHollowTubeSegment(new SysVec3(0f, -0.26f, 0f), new SysVec3(0f, 0.26f, 0f), 0.020f, 0.016f, MaterialIdCatalog.Steel, 0, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(-0.14f, -0.06f, 0f), new SysVec3(0.14f, -0.06f, 0f), 0.008f, 0.008f, MaterialIdCatalog.Bronze, 0, outTris, sides: 4);
            EmitHollowTubeSegment(new SysVec3(0f, -0.06f, -0.14f), new SysVec3(0f, -0.06f, 0.14f), 0.008f, 0.008f, MaterialIdCatalog.Bronze, 0, outTris, sides: 4);

            // Ruzgar gulu oku (ThermalTempByte veya StageByte ile yaw acisi)
            float vaneYaw = (dna.ThermalTempByte / 255f) * MathF.PI * 2f;
            SysVec3 vaneFwd = new SysVec3(MathF.Sin(vaneYaw), 0f, MathF.Cos(vaneYaw));
            SysVec3 vaneRight = new SysVec3(vaneFwd.Z, 0f, -vaneFwd.X);
            EmitHollowTubeSegment(new SysVec3(0f, 0.08f, 0f) - vaneFwd * 0.16f, new SysVec3(0f, 0.08f, 0f) + vaneFwd * 0.16f, 0.010f, 0.008f, MaterialIdCatalog.CopperOre, 0, outTris, sides: 5);
            // Ok ucu ve kuyruk kanadi
            EmitHollowTubeSegment(new SysVec3(0f, 0.08f, 0f) + vaneFwd * 0.16f, new SysVec3(0f, 0.08f, 0f) + vaneFwd * 0.22f, 0.028f, 0.002f, MaterialIdCatalog.GoldOre, 0, outTris, sides: 4);
            EmitOrientedBox(new SysVec3(0f, 0.09f, 0f) - vaneFwd * 0.15f, new SysVec3(0.006f, 0.042f, 0.045f), vaneRight, SysVec3.UnitY, vaneFwd, MaterialIdCatalog.CopperOre, 0, outTris);

            // Ustte 3 kollu kepceli anemometre rotor carki
            float rotorPhase = (dna.StageByte / 255f) * MathF.PI * 2f;
            for (int c = 0; c < 3; c++)
            {
                float ang = rotorPhase + c * (MathF.PI * 2f / 3f);
                SysVec3 armDir = new SysVec3(MathF.Cos(ang), 0f, MathF.Sin(ang));
                SysVec3 cupCenter = new SysVec3(0f, 0.22f, 0f) + armDir * 0.13f;
                EmitHollowTubeSegment(new SysVec3(0f, 0.22f, 0f), cupCenter, 0.007f, 0.007f, MaterialIdCatalog.Steel, 0, outTris, sides: 4);
                EmitDeformedOctaSphere(0xA4E0u + (uint)c, cupCenter, 0.028f, 0.026f, 0.028f, 0.35f, 0.05f, MaterialIdCatalog.Bronze, 0, outTris);
            }
        }

        private static void EmitWeatherRainGaugeModel(in PhysicalItemShapeDna dna, List<FacetedVoxelTriangle> outTris)
        {
            // Tas/kil kaide + seffaf kuvars olcek silindiri + ust pirinc toplama hunisi + yukselen tatli su sutunu
            EmitHollowTubeSegment(new SysVec3(0f, -0.20f, 0f), new SysVec3(0f, -0.14f, 0f), 0.115f, 0.095f, MaterialIdCatalog.Stone, 0, outTris, sides: 7);
            EmitHollowTubeSegment(new SysVec3(0f, -0.14f, 0f), new SysVec3(0f, 0.14f, 0f), 0.068f, 0.068f, MaterialIdCatalog.QuartzGem, 0, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.14f, 0f), new SysVec3(0f, 0.21f, 0f), 0.068f, 0.112f, MaterialIdCatalog.Bronze, 0, outTris, sides: 8);

            // Iceride biriken yagmur suyu sutunu
            float waterLevel01 = dna.StageByte == 0 ? 0.35f : Math.Clamp(dna.StageByte / 255f, 0.05f, 1.0f);
            float waterTopY = -0.13f + waterLevel01 * 0.25f;
            EmitHollowTubeSegment(new SysVec3(0f, -0.135f, 0f), new SysVec3(0f, waterTopY, 0f), 0.052f, 0.052f, MaterialIdCatalog.SapphireGem, 0, outTris, sides: 7);
        }

        private static void EmitMetalLightningRodModel(in PhysicalItemShapeDna dna, List<FacetedVoxelTriangle> outTris)
        {
            // Yalitkan tas kaide + dovme demir bilezik + iletken bakir direk + 3 catalli altin/bakir korona yakalayici ucu
            EmitHollowTubeSegment(new SysVec3(0f, -0.34f, 0f), new SysVec3(0f, -0.24f, 0f), 0.110f, 0.088f, MaterialIdCatalog.StoneBrick, 0, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, -0.24f, 0f), new SysVec3(0f, -0.16f, 0f), 0.048f, 0.040f, MaterialIdCatalog.Steel, 0, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, -0.16f, 0f), new SysVec3(0f, 0.26f, 0f), 0.028f, 0.018f, MaterialIdCatalog.CopperOre, dna.ThermalTempByte, outTris, sides: 6);

            // Orta rezonans bobin halkasi
            EmitHollowTubeSegment(new SysVec3(0f, 0.04f, 0f), new SysVec3(0f, 0.09f, 0f), 0.046f, 0.046f, MaterialIdCatalog.Bronze, dna.ThermalTempByte, outTris, sides: 6);

            // Ust 3 catalli paratoner yakalayici tac (Franklin finial)
            EmitHollowTubeSegment(new SysVec3(0f, 0.26f, 0f), new SysVec3(0f, 0.38f, 0f), 0.018f, 0.002f, MaterialIdCatalog.GoldOre, dna.ThermalTempByte, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0f, 0.25f, 0f), new SysVec3(-0.065f, 0.34f, 0f), 0.012f, 0.002f, MaterialIdCatalog.GoldOre, dna.ThermalTempByte, outTris, sides: 4);
            EmitHollowTubeSegment(new SysVec3(0f, 0.25f, 0f), new SysVec3(0.065f, 0.34f, 0f), 0.012f, 0.002f, MaterialIdCatalog.GoldOre, dna.ThermalTempByte, outTris, sides: 4);
        }

        /// <summary>
        /// Paket 4B Faz 4B.5 (IP-5): Fiziksel Yel Degirmeni kagir sekizgen tas kaidesi, 4 ahsap kule dikmesi,
        /// capraz payandalar, cift degirmen tasi (yatak tasi + doner ust tas), tahil hunisi ve [Shift+E] fren kolu
        /// geometrisini sifir doku (0.0 MB VRAM, %100 Color32) ile uretir.
        /// </summary>
        public static void EmitWindmillTowerTriangles(
            bool isBrakeEngaged,
            float millstoneFillRatio01,
            List<FacetedVoxelTriangle> outputTriangles)
        {
            if (outputTriangles == null) return;

            // 1) Sekizgen kagir tas kaide (y = 0.0m .. 0.72m)
            EmitHollowTubeSegment(
                new SysVec3(0f, 0.0f, 0f),
                new SysVec3(0f, 0.42f, 0f),
                1.08f, 0.96f,
                MaterialIdCatalog.Cobblestone, 0, outputTriangles, sides: 8);
            EmitHollowTubeSegment(
                new SysVec3(0f, 0.42f, 0f),
                new SysVec3(0f, 0.72f, 0f),
                0.98f, 0.88f,
                MaterialIdCatalog.StoneBrick, 0, outputTriangles, sides: 8);

            for (int i = 0; i < 8; i++)
            {
                float ang = (i / 8.0f) * MathF.PI * 2.0f;
                SysVec3 radial = new SysVec3(MathF.Cos(ang), 0f, MathF.Sin(ang));
                SysVec3 tangent = new SysVec3(-radial.Z, 0f, radial.X);
                EmitOrientedBox(
                    radial * 0.96f + new SysVec3(0f, 0.24f, 0f),
                    new SysVec3(0.14f, 0.24f, 0.18f),
                    tangent, SysVec3.UnitY, radial,
                    MaterialIdCatalog.Cobblestone, 0, outputTriangles);
            }

            // 2) Alt haznede cift silindirik ogutme tasi (Bedstone = Stone, Runner Stone = Marble)
            EmitHollowTubeSegment(
                new SysVec3(0f, 0.72f, 0f),
                new SysVec3(0f, 0.96f, 0f),
                0.56f, 0.56f,
                MaterialIdCatalog.Stone, 0, outputTriangles, sides: 8);
            EmitHollowTubeSegment(
                new SysVec3(0f, 0.97f, 0f),
                new SysVec3(0f, 1.20f, 0f),
                0.52f, 0.52f,
                MaterialIdCatalog.Marble, 0, outputTriangles, sides: 8);

            // Ahsap besleme hunisi ve hammadde doluluk gostergesi
            EmitHollowTubeSegment(
                new SysVec3(0f, 1.22f, 0f),
                new SysVec3(0f, 1.54f, 0f),
                0.18f, 0.36f,
                MaterialIdCatalog.WoodPlank, 0, outputTriangles, sides: 6);
            float clampedFill = Math.Clamp(float.IsFinite(millstoneFillRatio01) ? millstoneFillRatio01 : 0f, 0f, 1f);
            if (clampedFill > 0.02f)
            {
                float fillTopY = 1.25f + (0.26f * clampedFill);
                EmitHollowTubeSegment(
                    new SysVec3(0f, 1.24f, 0f),
                    new SysVec3(0f, fillTopY, 0f),
                    0.15f, 0.15f + (0.16f * clampedFill),
                    MaterialIdCatalog.ThatchTile, 0, outputTriangles, sides: 6);
            }

            // 3) 4 kose mese kule dikmesi + 2 kademe yatay kusak + X capraz payandalar (y = 0.68m .. 3.10m)
            ReadOnlySpan<float> signsX = stackalloc float[4] { -1f, 1f, 1f, -1f };
            ReadOnlySpan<float> signsZ = stackalloc float[4] { -1f, -1f, 1f, 1f };

            for (int c = 0; c < 4; c++)
            {
                SysVec3 botCorner = new SysVec3(signsX[c] * 0.64f, 0.68f, signsZ[c] * 0.64f);
                SysVec3 topCorner = new SysVec3(signsX[c] * 0.38f, 3.08f, signsZ[c] * 0.38f);
                EmitHollowTubeSegment(botCorner, topCorner, 0.075f, 0.062f, MaterialIdCatalog.OakWood, 0, outputTriangles, sides: 6);

                int next = (c + 1) & 3;
                SysVec3 nextBot = new SysVec3(signsX[next] * 0.64f, 0.68f, signsZ[next] * 0.64f);
                SysVec3 nextTop = new SysVec3(signsX[next] * 0.38f, 3.08f, signsZ[next] * 0.38f);

                SysVec3 midA = SysVec3.Lerp(botCorner, topCorner, 0.48f);
                SysVec3 midB = SysVec3.Lerp(nextBot, nextTop, 0.48f);

                // Yatay kirisler
                EmitHollowTubeSegment(midA, midB, 0.048f, 0.048f, MaterialIdCatalog.WoodPlank, 0, outputTriangles, sides: 5);
                EmitHollowTubeSegment(topCorner, nextTop, 0.052f, 0.052f, MaterialIdCatalog.OakWood, 0, outputTriangles, sides: 5);

                // Alt ve ust X capraz payandalar
                EmitHollowTubeSegment(botCorner, midB, 0.038f, 0.038f, MaterialIdCatalog.WoodPlank, 0, outputTriangles, sides: 4);
                EmitHollowTubeSegment(nextBot, midA, 0.038f, 0.038f, MaterialIdCatalog.WoodPlank, 0, outputTriangles, sides: 4);
                EmitHollowTubeSegment(midA, nextTop, 0.034f, 0.034f, MaterialIdCatalog.WoodPlank, 0, outputTriangles, sides: 4);
                EmitHollowTubeSegment(midB, topCorner, 0.034f, 0.034f, MaterialIdCatalog.WoodPlank, 0, outputTriangles, sides: 4);
            }

            // 4) Merkez dikey ana tahrik mili + ust doner yatak bilezigi
            EmitHollowTubeSegment(
                new SysVec3(0f, 1.18f, 0f),
                new SysVec3(0f, 3.20f, 0f),
                0.068f, 0.068f,
                MaterialIdCatalog.Steel, 0, outputTriangles, sides: 6);
            EmitHollowTubeSegment(
                new SysVec3(0f, 3.04f, 0f),
                new SysVec3(0f, 3.20f, 0f),
                0.50f, 0.48f,
                MaterialIdCatalog.Bronze, 0, outputTriangles, sides: 8);

            // 5) [Shift+E] Mekanik firtina serit freni kolu (kilitliyken asagi cekili ve bronz pabuclu)
            SysVec3 brakePivot = new SysVec3(0.58f, 1.42f, 0.0f);
            SysVec3 brakeHandleTip = isBrakeEngaged
                ? new SysVec3(0.98f, 1.04f, 0.24f)
                : new SysVec3(0.96f, 1.78f, -0.18f);
            byte brakeTipMat = isBrakeEngaged ? MaterialIdCatalog.CopperOre : MaterialIdCatalog.Bronze;
            EmitHollowTubeSegment(brakePivot, brakeHandleTip, 0.036f, 0.028f, MaterialIdCatalog.OakWood, 0, outputTriangles, sides: 5);
            EmitOrientedBox(
                brakeHandleTip,
                new SysVec3(0.055f, 0.055f, 0.055f),
                SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ,
                brakeTipMat, 0, outputTriangles);
        }

        /// <summary>
        /// Paket 4B Faz 4B.5 (IP-5): Doner ust sapka, yatay ruzgar mili, kuyruk yelpazesi ve
        /// 90 derece aralikli 4 ahsap kafes kol + keten kumas yelken kanatlarini sifir doku (0.0 MB VRAM, %100 Color32) ile uretir.
        /// sailIntegrity01 &lt; 0.5f dustugunde firtina yirtiklari geometrik olarak gorunur.
        /// </summary>
        public static void EmitWindmillRotorTriangles(
            float sailIntegrity01,
            List<FacetedVoxelTriangle> outputTriangles)
        {
            if (outputTriangles == null) return;

            float integrity = Math.Clamp(float.IsFinite(sailIntegrity01) ? sailIntegrity01 : 1.0f, 0.0f, 1.0f);

            // 1) Ust doner ahsap sapka govdesi + yatay ana mil + bronz rotor gobegi (yerel Z ekseni boyunca)
            EmitOrientedBox(
                new SysVec3(0f, 0.06f, -0.22f),
                new SysVec3(0.42f, 0.28f, 0.52f),
                SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ,
                MaterialIdCatalog.OakWood, 0, outputTriangles);
            EmitHollowTubeSegment(
                new SysVec3(0f, 0f, -0.78f),
                new SysVec3(0f, 0f, 0.62f),
                0.088f, 0.078f,
                MaterialIdCatalog.OakWood, 0, outputTriangles, sides: 6);
            EmitHollowTubeSegment(
                new SysVec3(0f, 0f, 0.38f),
                new SysVec3(0f, 0f, 0.66f),
                0.18f, 0.15f,
                MaterialIdCatalog.Bronze, 0, outputTriangles, sides: 8);

            // Arka kuyruk yelpazesi (fantail) destek kolu ve yön çarkı
            EmitHollowTubeSegment(
                new SysVec3(0f, 0.04f, -0.72f),
                new SysVec3(0f, 0.14f, -1.42f),
                0.045f, 0.032f,
                MaterialIdCatalog.OakWood, 0, outputTriangles, sides: 5);
            EmitOrientedBox(
                new SysVec3(0f, 0.18f, -1.48f),
                new SysVec3(0.025f, 0.32f, 0.24f),
                SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ,
                MaterialIdCatalog.WoodPlank, 0, outputTriangles);

            // 2) 4 adet 90 derece aralikli kanat kolu (R = 2.25m) + ahsap kafes cubuklari + keten yelken panelleri
            const float hubZ = 0.52f;
            const float bladeRadius = 2.25f;
            const float cantCos = 0.9510565f; // cos(18 deg) Betz kalkis egim acisi
            const float cantSin = 0.3090170f; // sin(18 deg)

            for (int b = 0; b < 4; b++)
            {
                float angle = b * (MathF.PI * 0.5f);
                SysVec3 radial = new SysVec3(MathF.Cos(angle), MathF.Sin(angle), 0f);
                SysVec3 tangentInPlane = new SysVec3(-radial.Y, radial.X, 0f);
                SysVec3 sailWidthAxis = SysVec3.Normalize((tangentInPlane * cantCos) + (SysVec3.UnitZ * cantSin));
                SysVec3 sailNormalAxis = SysVec3.Normalize(SysVec3.Cross(radial, sailWidthAxis));

                SysVec3 armStart = new SysVec3(0f, 0f, hubZ) + (radial * 0.14f);
                SysVec3 armTip = new SysVec3(0f, 0f, hubZ) + (radial * bladeRadius);

                // Ana ahsap kanat diregi (whip stock)
                EmitHollowTubeSegment(armStart, armTip, 0.046f, 0.028f, MaterialIdCatalog.OakWood, 0, outputTriangles, sides: 5);

                // Yan boyuna kafes citasi
                SysVec3 outerRailStart = new SysVec3(0f, 0f, hubZ) + (radial * 0.48f) + (sailWidthAxis * 0.42f);
                SysVec3 outerRailTip = new SysVec3(0f, 0f, hubZ) + (radial * (bladeRadius - 0.06f)) + (sailWidthAxis * 0.42f);
                EmitHollowTubeSegment(outerRailStart, outerRailTip, 0.020f, 0.018f, MaterialIdCatalog.WoodPlank, 0, outputTriangles, sides: 4);

                // 5 enine kafes basamagi ve 4 kumas yelken bolmesi
                for (int r = 0; r < 5; r++)
                {
                    float frac = 0.22f + (r * 0.185f);
                    SysVec3 rungRoot = new SysVec3(0f, 0f, hubZ) + (radial * (bladeRadius * frac));
                    SysVec3 rungEnd = rungRoot + (sailWidthAxis * 0.44f);
                    EmitHollowTubeSegment(rungRoot - (sailWidthAxis * 0.06f), rungEnd, 0.018f, 0.015f, MaterialIdCatalog.WoodPlank, 0, outputTriangles, sides: 4);

                    if (r < 4 && integrity > 0.05f)
                    {
                        // Firtina hasari varsa (integrity < 0.5) dis yelken dilimlerinde yirtik gedikler birak
                        if (integrity < 0.50f && ((b + r) & 1) == 1)
                        {
                            continue;
                        }

                        float segMidFrac = frac + 0.0925f;
                        float widthScale = integrity < 0.50f ? 0.62f : 1.0f;
                        SysVec3 panelCenter = new SysVec3(0f, 0f, hubZ)
                            + (radial * (bladeRadius * segMidFrac))
                            + (sailWidthAxis * (0.22f * widthScale));
                        EmitOrientedBox(
                            panelCenter,
                            new SysVec3(bladeRadius * 0.088f, 0.012f, 0.20f * widthScale),
                            radial, sailNormalAxis, sailWidthAxis,
                            MaterialIdCatalog.TacticalCloth, 0, outputTriangles);
                    }
                }
            }
        }

        private static void EmitWindmillSailPanelItemModel(List<FacetedVoxelTriangle> outTris)
        {
            // Ahsap cerceveli gergin keten yelken kanadi (elde, yerde ve [I] canta bezinde)
            EmitHollowTubeSegment(new SysVec3(-0.14f, 0f, -0.24f), new SysVec3(-0.14f, 0f, 0.24f), 0.020f, 0.018f, MaterialIdCatalog.OakWood, 0, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0.14f, 0f, -0.24f), new SysVec3(0.14f, 0f, 0.24f), 0.016f, 0.016f, MaterialIdCatalog.WoodPlank, 0, outTris, sides: 4);
            EmitHollowTubeSegment(new SysVec3(-0.14f, 0f, -0.20f), new SysVec3(0.14f, 0f, -0.20f), 0.015f, 0.015f, MaterialIdCatalog.WoodPlank, 0, outTris, sides: 4);
            EmitHollowTubeSegment(new SysVec3(-0.14f, 0f, 0.0f), new SysVec3(0.14f, 0f, 0.0f), 0.015f, 0.015f, MaterialIdCatalog.WoodPlank, 0, outTris, sides: 4);
            EmitHollowTubeSegment(new SysVec3(-0.14f, 0f, 0.20f), new SysVec3(0.14f, 0f, 0.20f), 0.015f, 0.015f, MaterialIdCatalog.WoodPlank, 0, outTris, sides: 4);
            EmitOrientedBox(
                new SysVec3(0f, 0.008f, 0f),
                new SysVec3(0.125f, 0.010f, 0.21f),
                SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ,
                MaterialIdCatalog.TacticalCloth, 0, outTris);
        }

        private static void EmitWildGrainBundleModel(uint seed, List<FacetedVoxelTriangle> outTris)
        {
            for (int i = 0; i < 5; i++)
            {
                float ang = (i / 5f) * MathF.PI * 2f;
                SysVec3 offset = new SysVec3(MathF.Cos(ang) * 0.032f, 0f, MathF.Sin(ang) * 0.032f);
                EmitHollowTubeSegment(offset + new SysVec3(0f, -0.16f, 0f), offset + new SysVec3(0f, 0.16f, 0f), 0.022f, 0.028f, MaterialIdCatalog.ThatchTile, 0, outTris, sides: 5);
            }
            EmitHollowTubeSegment(new SysVec3(0f, -0.02f, 0f), new SysVec3(0f, 0.02f, 0f), 0.062f, 0.062f, MaterialIdCatalog.GlowingMoss, 0, outTris, sides: 6);
            _ = seed;
        }

        private static void EmitPowderSackOrMoundModel(uint seed, byte powderMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            EmitDeformedOctaSphere(seed, new SysVec3(0f, -0.02f, 0f), 0.12f, 0.085f, 0.12f, 0.65f, 0.10f, MaterialIdCatalog.TacticalCloth, temp, outTris);
            EmitDeformedOctaSphere(seed ^ 0x55AAu, new SysVec3(0f, 0.035f, 0f), 0.095f, 0.045f, 0.095f, 0.30f, 0.12f, powderMat, temp, outTris);
        }

        private static void EmitWinterGarmentTorsoModel(PhysicalItemArchetype archetype, byte primaryMat, List<FacetedVoxelTriangle> outTris)
        {
            byte trimMat = archetype == PhysicalItemArchetype.HeavyFurWinterParka
                ? MaterialIdCatalog.LeatherPadding
                : MaterialIdCatalog.TacticalCloth;
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.14f, 0.18f, 0.075f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, primaryMat, 0, outTris);
            EmitHollowTubeSegment(new SysVec3(-0.14f, 0.10f, 0f), new SysVec3(-0.24f, -0.06f, 0f), 0.048f, 0.040f, primaryMat, 0, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0.14f, 0.10f, 0f), new SysVec3(0.24f, -0.06f, 0f), 0.048f, 0.040f, primaryMat, 0, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0f, 0.16f, 0f), new SysVec3(0f, 0.23f, 0f), 0.085f, 0.095f, trimMat, 0, outTris, sides: 6);
        }

        private static void EmitWinterBootsPairModel(byte primaryMat, List<FacetedVoxelTriangle> outTris)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 0.075f;
                EmitHollowTubeSegment(new SysVec3(x, -0.08f, -0.02f), new SysVec3(x, 0.10f, -0.02f), 0.048f, 0.052f, primaryMat, 0, outTris, sides: 6);
                EmitOrientedBox(new SysVec3(x, -0.09f, 0.03f), new SysVec3(0.046f, 0.032f, 0.085f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.LeatherPadding, 0, outTris);
            }
        }

        private static void EmitHandSawModel(byte bladeMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Ahşap çerçeveli germe testere: D-sap + üst gergi barı + çelik dişli lama + gergi ipi
            EmitOrientedBox(new SysVec3(0f, 0f, -0.15f), new SysVec3(0.018f, 0.058f, 0.024f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.095f, 0.02f), new SysVec3(0.014f, 0.014f, 0.19f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.WoodPlank, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, 0.19f), new SysVec3(0.014f, 0.056f, 0.016f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.135f, 0.02f), new SysVec3(0.006f, 0.006f, 0.185f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.GlowingMoss, temp, outTris);
            // Çelik testere laması + 5 belirgin diş
            EmitOrientedBox(new SysVec3(0f, -0.025f, 0.02f), new SysVec3(0.005f, 0.024f, 0.175f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, bladeMat, temp, outTris);
            for (int t = 0; t < 5; t++)
            {
                float z = -0.11f + t * 0.065f;
                EmitOrientedBox(new SysVec3(0f, -0.055f, z), new SysVec3(0.005f, 0.010f, 0.013f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, bladeMat, temp, outTris);
            }
        }

        private static void EmitAdzeModel(byte bladeMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Ahşap sap + bitki lifi sargısı + sap eksenine dik T-ağızlı keser başı (kalas yontma)
            EmitHollowTubeSegment(new SysVec3(0f, -0.20f, 0f), new SysVec3(0f, 0.15f, 0.02f), 0.018f, 0.022f, MaterialIdCatalog.OakWood, temp, outTris, sides: 6);
            EmitOrientedBox(new SysVec3(0f, 0.13f, 0.02f), new SysVec3(0.028f, 0.026f, 0.032f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.TacticalCloth, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.145f, 0.055f), new SysVec3(0.052f, 0.014f, 0.058f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, bladeMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.125f, 0.105f), new SysVec3(0.054f, 0.007f, 0.022f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, bladeMat, temp, outTris);
        }

        private static void EmitTrowelModel(byte bladeMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Kısa ahşap sap + deveboynu sap + üçgen mala ağzı
            EmitHollowTubeSegment(new SysVec3(0f, 0.01f, -0.14f), new SysVec3(0f, 0.02f, -0.04f), 0.018f, 0.020f, MaterialIdCatalog.OakWood, temp, outTris, sides: 6);
            EmitOrientedBox(new SysVec3(0f, -0.005f, -0.02f), new SysVec3(0.008f, 0.022f, 0.016f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, bladeMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.024f, 0.03f), new SysVec3(0.058f, 0.006f, 0.038f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, bladeMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.024f, 0.085f), new SysVec3(0.036f, 0.005f, 0.026f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, bladeMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.024f, 0.122f), new SysVec3(0.016f, 0.004f, 0.018f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, bladeMat, temp, outTris);
        }

        private static void EmitWoodenWedgeStakeModel(byte woodMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Üstten vuruş başı kalın, aşağı doğru kama ucu keskinleşen meşe yarma kaması
            EmitOrientedBox(new SysVec3(0f, 0.08f, 0f), new SysVec3(0.034f, 0.038f, 0.044f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, woodMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.01f, 0f), new SysVec3(0.026f, 0.038f, 0.040f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.WoodPlank, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.06f, 0f), new SysVec3(0.014f, 0.038f, 0.036f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.WoodPlank, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.115f, 0f), new SysVec3(0.006f, 0.022f, 0.032f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, woodMat, temp, outTris);
        }

        private static void EmitCobPlasterBallModel(uint seed, byte clayMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Saman kırpıklı ıslak kil sıva topağı
            EmitSoftEarthMound(seed, clayMat, temp, 0.098f, outTris);
            EmitOrientedBox(new SysVec3(0.02f, 0.06f, 0.01f), new SysVec3(0.055f, 0.008f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.StrawChinkingBundle, temp, outTris);
            EmitOrientedBox(new SysVec3(-0.025f, 0.045f, -0.02f), new SysVec3(0.008f, 0.008f, 0.058f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.ThatchTile, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.08f, 0.02f), new SysVec3(0.042f, 0.007f, 0.009f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.ThatchTile, temp, outTris);
        }

        private static void EmitLimePasteBucketModel(byte limeMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Çemberli ahşap badana kovası + içi beyaz sönmüş kireç macunu + taşıma sapı
            EmitHollowTubeSegment(new SysVec3(0f, -0.09f, 0f), new SysVec3(0f, 0.08f, 0f), 0.078f, 0.096f, MaterialIdCatalog.OakWood, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.02f, 0f), new SysVec3(0f, 0.072f, 0f), 0.074f, 0.086f, limeMat, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(-0.088f, 0.08f, 0f), new SysVec3(0f, 0.165f, 0f), 0.008f, 0.008f, MaterialIdCatalog.TacticalCloth, temp, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0.088f, 0.08f, 0f), new SysVec3(0f, 0.165f, 0f), 0.008f, 0.008f, MaterialIdCatalog.TacticalCloth, temp, outTris, sides: 5);
        }

        private static void EmitTimberPlankBoardModel(byte plankMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Ince, uzun, duz bicilmis marangoz kalasi (0.13m genislik x 0.024m kalinlik x 0.96m boy)
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.065f, 0.012f, 0.48f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, plankMat, temp, outTris);
        }

        private static void EmitWattleWeavePanelModel(byte woodMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // 3 dikey kazık + 4 yatay örgü çıtası (dal örgü duvar paneli)
            for (int x = -1; x <= 1; x++)
            {
                EmitOrientedBox(new SysVec3(x * 0.072f, 0f, 0f), new SysVec3(0.013f, 0.135f, 0.013f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, woodMat, temp, outTris);
            }
            for (int y = 0; y < 4; y++)
            {
                byte rowMat = (y & 1) == 0 ? MaterialIdCatalog.WoodPlank : woodMat;
                EmitOrientedBox(new SysVec3(0f, -0.085f + y * 0.056f, 0.014f), new SysVec3(0.115f, 0.012f, 0.010f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, rowMat, temp, outTris);
            }
        }

        private static void EmitThatchRoofBundleModel(byte thatchMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Ortadan iplerle bağlı sarı saz/saman çatı demeti
            EmitHollowTubeSegment(new SysVec3(0f, -0.14f, -0.025f), new SysVec3(0f, 0.14f, -0.025f), 0.048f, 0.036f, thatchMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(-0.03f, -0.14f, 0.025f), new SysVec3(-0.02f, 0.14f, 0.025f), 0.044f, 0.032f, MaterialIdCatalog.StrawChinkingBundle, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.03f, -0.14f, 0.025f), new SysVec3(0.02f, 0.14f, 0.025f), 0.044f, 0.032f, thatchMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, -0.015f, 0f), new SysVec3(0f, 0.015f, 0f), 0.088f, 0.088f, MaterialIdCatalog.GlowingMoss, temp, outTris, sides: 8);
        }

        private static void EmitCarpentryKitCrateModel(byte beamMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Çerçeveli marangozluk/mobilya kiti sandığı (köşe direkleri + üst çıtalar + çapraz kuşak)
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.095f, 0.072f, 0.115f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.WoodPlank, temp, outTris);
            EmitOrientedBox(new SysVec3(-0.085f, 0f, -0.105f), new SysVec3(0.018f, 0.084f, 0.018f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, beamMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0.085f, 0f, -0.105f), new SysVec3(0.018f, 0.084f, 0.018f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, beamMat, temp, outTris);
            EmitOrientedBox(new SysVec3(-0.085f, 0f, 0.105f), new SysVec3(0.018f, 0.084f, 0.018f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, beamMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0.085f, 0f, 0.105f), new SysVec3(0.018f, 0.084f, 0.018f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, beamMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.080f, 0f), new SysVec3(0.102f, 0.012f, 0.122f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.092f, 0f), new SysVec3(0.024f, 0.012f, 0.095f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Bronze, temp, outTris);
        }

        private static void EmitWoodenDowelPegPinModel(byte oakMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Sivriltilmis ahsap kavela pimi (duz pahli silindirik govde + konik uc)
            EmitHollowTubeSegment(new SysVec3(0f, -0.055f, 0f), new SysVec3(0f, 0.045f, 0f), 0.014f, 0.016f, oakMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, -0.085f, 0f), new SysVec3(0f, -0.055f, 0f), 0.005f, 0.014f, MaterialIdCatalog.WoodPlank, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, 0.045f, 0f), new SysVec3(0f, 0.060f, 0f), 0.018f, 0.015f, MaterialIdCatalog.TreatedTimberBeam, temp, outTris, sides: 6);
        }

        private static void EmitWroughtIronNailPinModel(byte steelMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Kare kesitli dovme demir civi + genis sapka bas
            EmitOrientedBox(new SysVec3(0f, -0.010f, 0f), new SysVec3(0.008f, 0.055f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, steelMat, temp, outTris);
            EmitHollowTubeSegment(new SysVec3(0f, -0.082f, 0f), new SysVec3(0f, -0.062f, 0f), 0.002f, 0.008f, MaterialIdCatalog.IronOre, temp, outTris, sides: 4);
            EmitHollowTubeSegment(new SysVec3(0f, 0.045f, 0f), new SysVec3(0f, 0.057f, 0f), 0.022f, 0.024f, MaterialIdCatalog.IronOre, temp, outTris, sides: 6);
        }

        private static void EmitBentIronNailPinModel(byte steelMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Sokulurken ~40 derece egilmis demir civi
            SysVec3 bAxisX = SysVec3.Normalize(new SysVec3(0.76f, 0.65f, 0f));
            SysVec3 bAxisY = SysVec3.Normalize(new SysVec3(-0.65f, 0.76f, 0f));
            EmitOrientedBox(new SysVec3(0f, 0.020f, 0f), new SysVec3(0.008f, 0.032f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, steelMat, temp, outTris);
            EmitHollowTubeSegment(new SysVec3(0f, 0.052f, 0f), new SysVec3(0f, 0.062f, 0f), 0.021f, 0.023f, MaterialIdCatalog.IronOre, temp, outTris, sides: 6);
            EmitOrientedBox(new SysVec3(0.018f, -0.032f, 0f), new SysVec3(0.008f, 0.034f, 0.008f), bAxisX, bAxisY, SysVec3.UnitZ, MaterialIdCatalog.IronOre, temp, outTris);
        }

        private static void EmitBeveledArchitecturalBlockModel(byte blockMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Pahli yontma yapi/voksel tasi (duz 1x1x1 keskin beyaz kup yerine pahli 3B tas blogu)
            byte safeMat = blockMat != 0 ? blockMat : MaterialIdCatalog.CutAshlarStone;
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.45f, 0.41f, 0.45f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, safeMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.43f, 0f), new SysVec3(0.41f, 0.03f, 0.41f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, safeMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.43f, 0f), new SysVec3(0.41f, 0.03f, 0.41f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, safeMat, temp, outTris);
        }

        private static void EmitAshlarBlockModel(byte stoneMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Gönyeli kesme taş (Ashlar) bloğu (0.360 x 0.200 x 0.220 m): pahlı üst/alt kenar + dış çerçeve şerit izi
            byte trimMat = stoneMat == MaterialIdCatalog.DressedMarbleBlock
                ? MaterialIdCatalog.Marble
                : MaterialIdCatalog.Limestone;
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.180f, 0.092f, 0.110f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, stoneMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.096f, 0f), new SysVec3(0.168f, 0.004f, 0.098f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, trimMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.096f, 0f), new SysVec3(0.170f, 0.004f, 0.100f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, trimMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, 0.112f), new SysVec3(0.146f, 0.064f, 0.004f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, trimMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, -0.112f), new SysVec3(0.146f, 0.064f, 0.004f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, trimMat, temp, outTris);
        }

        private static void EmitFiredBrickModel(byte brickMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Fırınlanmış kırmızı kil tuğla: kanonik 0.225 x 0.075 x 0.110 m (hx=0.1125, hy=0.0375, hz=0.0550)
            // Tek parça kapalı (watertight) pahlı prizma — z-fighting yapan eşdüzlemli alt kutular ve EnglishBondBrickMasonry harç çizgisi karışımı sıfırlandı.
            byte safeMat = (brickMat != 0 && brickMat != MaterialIdCatalog.EnglishBondBrickMasonry)
                ? brickMat
                : MaterialIdCatalog.FiredClayBrick;
            EmitChamferedBrickPrism(0.1125f, 0.0375f, 0.0550f, 0.0040f, safeMat, temp, outTris);
        }

        private static void EmitAdobeOrGreenBrickModel(
            byte primaryMat,
            in PhysicalItemShapeDna dna,
            bool forceWetGreen,
            List<FacetedVoxelTriangle> outTris)
        {
            // Kanonik 0.225 x 0.075 x 0.110 m kerpiç / yaş tuğla prizması (hx=0.1125, hy=0.0375, hz=0.0550)
            // Tek parça kapalı (watertight) pahlı prizma — eşdüzlemli 0.8-1.5 mm ince alt kutu z-fighting kalıntıları temizlendi.
            byte temp = dna.ThermalTempByte;
            bool isWet = forceWetGreen ||
                         primaryMat == MaterialIdCatalog.Clay ||
                         primaryMat == MaterialIdCatalog.CobMudBrick ||
                         (dna.Flags & PhysicalItemShapeDna.FlagUnfiredClay) != 0 ||
                         dna.StageByte >= 128;

            byte bodyMat = isWet
                ? MaterialIdCatalog.Clay
                : (primaryMat != 0 ? primaryMat : MaterialIdCatalog.AdobeBrickBlock);

            EmitChamferedBrickPrism(0.1125f, 0.0375f, 0.0550f, isWet ? 0.0050f : 0.0040f, bodyMat, temp, outTris);
        }

        private static void EmitChamferedBrickPrism(
            float hx,
            float hy,
            float hz,
            float bevel,
            byte matId,
            byte temp,
            List<FacetedVoxelTriangle> outTris)
        {
            float ihx = MathF.Max(0.005f, hx - bevel);
            float ihy = MathF.Max(0.005f, hy - bevel);
            float ihz = MathF.Max(0.005f, hz - bevel);

            SysVec3 d0 = new SysVec3(-ihx, -hy, -ihz);
            SysVec3 d1 = new SysVec3(ihx, -hy, -ihz);
            SysVec3 d2 = new SysVec3(ihx, -hy, ihz);
            SysVec3 d3 = new SysVec3(-ihx, -hy, ihz);

            SysVec3 b0 = new SysVec3(-hx, -ihy, -hz);
            SysVec3 b1 = new SysVec3(hx, -ihy, -hz);
            SysVec3 b2 = new SysVec3(hx, -ihy, hz);
            SysVec3 b3 = new SysVec3(-hx, -ihy, hz);

            SysVec3 t0 = new SysVec3(-hx, ihy, -hz);
            SysVec3 t1 = new SysVec3(hx, ihy, -hz);
            SysVec3 t2 = new SysVec3(hx, ihy, hz);
            SysVec3 t3 = new SysVec3(-hx, ihy, hz);

            SysVec3 u0 = new SysVec3(-ihx, hy, -ihz);
            SysVec3 u1 = new SysVec3(ihx, hy, -ihz);
            SysVec3 u2 = new SysVec3(ihx, hy, ihz);
            SysVec3 u3 = new SysVec3(-ihx, hy, ihz);

            // Üst ve alt kapaklar
            AddQuad(u0, u3, u2, u1, matId, temp, 226, outTris);
            AddQuad(d0, d1, d2, d3, matId, temp, 135, outTris);

            // Üst pah halkası
            AddQuad(t0, u0, u1, t1, matId, temp, 208, outTris);
            AddQuad(t1, u1, u2, t2, matId, temp, 202, outTris);
            AddQuad(t2, u2, u3, t3, matId, temp, 198, outTris);
            AddQuad(t3, u3, u0, t0, matId, temp, 205, outTris);

            // Dikey yan yüzeyler
            AddQuad(b0, t0, t1, b1, matId, temp, 188, outTris);
            AddQuad(b1, t1, t2, b2, matId, temp, 180, outTris);
            AddQuad(b2, t2, t3, b3, matId, temp, 175, outTris);
            AddQuad(b3, t3, t0, b0, matId, temp, 185, outTris);

            // Alt pah halkası
            AddQuad(d0, b0, b1, d1, matId, temp, 156, outTris);
            AddQuad(d1, b1, b2, d2, matId, temp, 150, outTris);
            AddQuad(d2, b2, b3, d3, matId, temp, 146, outTris);
            AddQuad(d3, b3, b0, d0, matId, temp, 153, outTris);
        }

        private static void EmitRoofTileModel(byte tileMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Terracotta kavisli çatı kiremiti (0.210 x 0.065 x 0.340 m): 5 segmanlı oluklu kemer profili + yan su kanalı dudağı + alt asma tırnağı
            const int archSegs = 5;
            const float halfLenZ = 0.170f;
            const float archRadius = 0.098f;
            for (int s = 0; s < archSegs; s++)
            {
                float t = (s + 0.5f) / archSegs;
                float ang = MathF.PI * (0.18f + 0.64f * t);
                float cx = -MathF.Cos(ang) * archRadius * 0.96f;
                float cy = -0.038f + MathF.Sin(ang) * 0.058f;
                SysVec3 tangent = SysVec3.Normalize(new SysVec3(MathF.Sin(ang), MathF.Cos(ang) * 0.60f, 0f));
                SysVec3 normal = SysVec3.Normalize(new SysVec3(-tangent.Y, tangent.X, 0f));
                byte segMat = (s == 0 || s == archSegs - 1) ? MaterialIdCatalog.FiredClayBrick : tileMat;
                EmitOrientedBox(new SysVec3(cx, cy, 0f), new SysVec3(0.024f, 0.0075f, halfLenZ), tangent, normal, SysVec3.UnitZ, segMat, temp, outTris);
            }
            // Yan kenar su bindirme oluğu ve alt çıta asma tırnağı (nib)
            EmitOrientedBox(new SysVec3(0.094f, -0.008f, 0f), new SysVec3(0.012f, 0.015f, halfLenZ), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.FiredClayBrick, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.018f, 0.148f), new SysVec3(0.036f, 0.009f, 0.014f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.FiredClayBrick, temp, outTris);
        }

        private static void EmitGlassPaneModel(byte glassMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Meşe çerçeveli kurşun kayıtlı mimari pencere camı paneli
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.135f, 0.165f, 0.006f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, glassMat, temp, outTris);
            EmitOrientedBox(new SysVec3(-0.140f, 0f, 0f), new SysVec3(0.012f, 0.178f, 0.014f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, temp, outTris);
            EmitOrientedBox(new SysVec3(0.140f, 0f, 0f), new SysVec3(0.012f, 0.178f, 0.014f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.170f, 0f), new SysVec3(0.152f, 0.012f, 0.014f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.170f, 0f), new SysVec3(0.152f, 0.012f, 0.014f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.132f, 0.005f, 0.009f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronTieBeamBlock, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.005f, 0.162f, 0.009f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronTieBeamBlock, temp, outTris);
        }

        private static void EmitMasonChiselModel(byte steelMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Ahşap sap + pirinç/demir bilezik + sekizgen çelik gövde + geniş taşçı keski ağzı
            EmitHollowTubeSegment(new SysVec3(0f, -0.17f, 0f), new SysVec3(0f, -0.03f, 0f), 0.021f, 0.025f, MaterialIdCatalog.OakWood, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.035f, 0f), new SysVec3(0f, -0.005f, 0f), 0.027f, 0.027f, MaterialIdCatalog.Bronze, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.005f, 0f), new SysVec3(0f, 0.105f, 0f), 0.014f, 0.013f, steelMat, temp, outTris, sides: 6);
            EmitOrientedBox(new SysVec3(0f, 0.132f, 0f), new SysVec3(0.036f, 0.032f, 0.009f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, steelMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.168f, 0f), new SysVec3(0.038f, 0.009f, 0.004f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronOre, temp, outTris);
        }

        private static void EmitChalkLineModel(byte woodMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // İki meşe köşe kazığı + kireç tozu makarası + gergin beyaz kireç ipi
            EmitHollowTubeSegment(new SysVec3(-0.085f, -0.12f, 0f), new SysVec3(-0.085f, 0.08f, 0f), 0.015f, 0.017f, woodMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(-0.085f, -0.15f, 0f), new SysVec3(-0.085f, -0.12f, 0f), 0.004f, 0.015f, MaterialIdCatalog.WoodPlank, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.085f, -0.12f, 0f), new SysVec3(0.085f, 0.08f, 0f), 0.015f, 0.017f, woodMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.085f, -0.15f, 0f), new SysVec3(0.085f, -0.12f, 0f), 0.004f, 0.015f, MaterialIdCatalog.WoodPlank, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(-0.085f, 0.045f, 0f), new SysVec3(0.085f, 0.045f, 0f), 0.0045f, 0.0045f, MaterialIdCatalog.LimeWashPlaster, temp, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0f, -0.02f, 0.04f), new SysVec3(0f, 0.05f, 0.04f), 0.032f, 0.032f, MaterialIdCatalog.Marble, temp, outTris, sides: 8);
        }

        private static void EmitPlumbAndLevelModel(byte timberMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // A-çerçeve marangoz/duvarcı şakul terazisi + sarkıt ip + kurşun/taş şakul ağırlığı
            SysVec3 lAxisX = SysVec3.Normalize(new SysVec3(0.894f, -0.447f, 0f));
            SysVec3 lAxisY = SysVec3.Normalize(new SysVec3(0.447f, 0.894f, 0f));
            SysVec3 rAxisX = SysVec3.Normalize(new SysVec3(0.894f, 0.447f, 0f));
            SysVec3 rAxisY = SysVec3.Normalize(new SysVec3(-0.447f, 0.894f, 0f));
            EmitOrientedBox(new SysVec3(-0.068f, 0.015f, 0f), new SysVec3(0.015f, 0.145f, 0.015f), lAxisX, lAxisY, SysVec3.UnitZ, timberMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0.068f, 0.015f, 0f), new SysVec3(0.015f, 0.145f, 0.015f), rAxisX, rAxisY, SysVec3.UnitZ, timberMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.045f, 0f), new SysVec3(0.115f, 0.014f, 0.014f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.WoodPlank, temp, outTris);
            EmitHollowTubeSegment(new SysVec3(0f, 0.135f, 0.016f), new SysVec3(0f, -0.095f, 0.016f), 0.003f, 0.003f, MaterialIdCatalog.GlowingMoss, temp, outTris, sides: 4);
            EmitHollowTubeSegment(new SysVec3(0f, -0.095f, 0.016f), new SysVec3(0f, -0.140f, 0.016f), 0.022f, 0.004f, MaterialIdCatalog.CutAshlarStone, temp, outTris, sides: 6);
        }

        private static void EmitMortarBucketModel(byte mortarMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Demir çemberli meşe kova + ıslak Kireç Harcı veya terracotta Horasan Harcı dolgusu + taşıma sapı
            EmitHollowTubeSegment(new SysVec3(0f, -0.095f, 0f), new SysVec3(0f, 0.085f, 0f), 0.082f, 0.102f, MaterialIdCatalog.OakWood, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.055f, 0f), new SysVec3(0f, -0.038f, 0f), 0.089f, 0.091f, MaterialIdCatalog.IronTieBeamBlock, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.045f, 0f), new SysVec3(0f, 0.062f, 0f), 0.099f, 0.101f, MaterialIdCatalog.IronTieBeamBlock, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.025f, 0f), new SysVec3(0f, 0.078f, 0f), 0.080f, 0.092f, mortarMat, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(-0.096f, 0.085f, 0f), new SysVec3(0f, 0.170f, 0f), 0.007f, 0.007f, MaterialIdCatalog.Steel, temp, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0.096f, 0.085f, 0f), new SysVec3(0f, 0.170f, 0f), 0.007f, 0.007f, MaterialIdCatalog.Steel, temp, outTris, sides: 5);
        }

        private static void EmitRammedEarthBucketModel(byte earthMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Çemberli meşe kova + sıkıştırılmış toprak & kireç agregası karışımı
            EmitHollowTubeSegment(new SysVec3(0f, -0.095f, 0f), new SysVec3(0f, 0.085f, 0f), 0.082f, 0.102f, MaterialIdCatalog.OakWood, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.020f, 0f), new SysVec3(0f, 0.074f, 0f), 0.080f, 0.090f, earthMat, temp, outTris, sides: 8);
            EmitDeformedOctaSphere(0x4A33ED01u, new SysVec3(0.022f, 0.082f, -0.015f), 0.028f, 0.018f, 0.026f, 0.3f, 0.2f, MaterialIdCatalog.Limestone, temp, outTris);
            EmitHollowTubeSegment(new SysVec3(-0.096f, 0.085f, 0f), new SysVec3(0f, 0.168f, 0f), 0.007f, 0.007f, MaterialIdCatalog.TacticalCloth, temp, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0.096f, 0.085f, 0f), new SysVec3(0f, 0.168f, 0f), 0.007f, 0.007f, MaterialIdCatalog.TacticalCloth, temp, outTris, sides: 5);
        }

        private static void EmitWoodenArchCenteringModel(byte plankMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Yarım daire kemer kalıbı makası: alt gergi kirişi + 3 radyal dikme + 5 segmanlı kemer yayı
            EmitOrientedBox(new SysVec3(0f, -0.055f, 0f), new SysVec3(0.165f, 0.016f, 0.052f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.OakWood, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.018f, 0f), new SysVec3(0.014f, 0.068f, 0.018f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.TreatedTimberBeam, temp, outTris);
            for (int seg = 0; seg < 5; seg++)
            {
                float t = (seg + 0.5f) / 5f;
                float ang = MathF.PI * (1f - t);
                float cx = MathF.Cos(ang) * 0.135f;
                float cy = -0.045f + MathF.Sin(ang) * 0.135f;
                SysVec3 tangent = SysVec3.Normalize(new SysVec3(MathF.Sin(ang), -MathF.Cos(ang), 0f));
                SysVec3 radial = SysVec3.Normalize(new SysVec3(MathF.Cos(ang), MathF.Sin(ang), 0f));
                EmitOrientedBox(new SysVec3(cx, cy, 0f), new SysVec3(0.044f, 0.013f, 0.056f), tangent, radial, SysVec3.UnitZ, plankMat, temp, outTris);
            }
        }

        private static void EmitFloorJoistIronStrapModel(byte ironMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Dövme demir döşeme kirişi gergi şeridi & dış duvar ankraj çubuğu (T-kenet)
            EmitOrientedBox(new SysVec3(0f, 0f, -0.02f), new SysVec3(0.024f, 0.008f, 0.165f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, ironMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, 0.145f), new SysVec3(0.018f, 0.115f, 0.014f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Steel, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.011f, -0.12f), new SysVec3(0.010f, 0.006f, 0.010f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronOre, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.011f, -0.02f), new SysVec3(0.010f, 0.006f, 0.010f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronOre, temp, outTris);
        }

        private static void EmitPortlandCementBagModel(byte bagMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Dikili kraft çimento torbası + kırmızı marka şeridi + gri çimento etiketi + 4 katlı köşe kulağı
            byte kraftMat = bagMat == MaterialIdCatalog.Basalt ? MaterialIdCatalog.Basalt : MaterialIdCatalog.AdobeBrickBlock;
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.105f, 0.048f, 0.145f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, kraftMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.004f, 0f), new SysVec3(0.108f, 0.044f, 0.046f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.FiredClayBrick, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.049f, 0f), new SysVec3(0.072f, 0.004f, 0.036f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.LimeWashPlaster, temp, outTris);
            EmitOrientedBox(new SysVec3(-0.088f, -0.005f, -0.135f), new SysVec3(0.024f, 0.022f, 0.024f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, kraftMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0.088f, -0.005f, -0.135f), new SysVec3(0.024f, 0.022f, 0.024f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, kraftMat, temp, outTris);
            EmitOrientedBox(new SysVec3(-0.088f, -0.005f, 0.135f), new SysVec3(0.024f, 0.022f, 0.024f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, kraftMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0.088f, -0.005f, 0.135f), new SysVec3(0.024f, 0.022f, 0.024f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, kraftMat, temp, outTris);
        }

        private static void EmitCementClinkerModel(uint vSeed, byte rockMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // 1450°C fırından çıkmış sinterlenmiş koyu gri çimento klinker nodülleri
            EmitDeformedOctaSphere(vSeed ^ 0xC11401u, new SysVec3(-0.042f, 0.004f, -0.024f), 0.052f, 0.042f, 0.048f, 0.35f, 0.32f, rockMat, temp, outTris);
            EmitDeformedOctaSphere(vSeed ^ 0xC11402u, new SysVec3(0.044f, -0.002f, 0.026f), 0.048f, 0.038f, 0.045f, 0.30f, 0.35f, MaterialIdCatalog.Cobblestone, temp, outTris);
            EmitDeformedOctaSphere(vSeed ^ 0xC11403u, new SysVec3(0.012f, 0.034f, -0.012f), 0.036f, 0.030f, 0.034f, 0.25f, 0.30f, MaterialIdCatalog.Steel, temp, outTris);
            EmitDeformedOctaSphere(vSeed ^ 0xC11404u, new SysVec3(-0.024f, -0.012f, 0.048f), 0.034f, 0.028f, 0.032f, 0.40f, 0.28f, rockMat, temp, outTris);
        }

        private static void EmitFreshConcreteBucketModel(
            byte concreteMat,
            byte temp,
            List<FacetedVoxelTriangle> outTris,
            bool isHydraulicResonance = false)
        {
            // Meşe ahşap fıçı-kova gövdesi (Ø0.28m x 0.28m) + 2 dövme demir çember + çelik kemer sap + gri ıslak beton yüzeyi
            EmitHollowTubeSegment(new SysVec3(0f, -0.135f, 0f), new SysVec3(0f, 0.135f, 0f), 0.115f, 0.142f, MaterialIdCatalog.OakWood, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.075f, 0f), new SysVec3(0f, -0.052f, 0f), 0.124f, 0.127f, MaterialIdCatalog.IronTieBeamBlock, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.082f, 0f), new SysVec3(0f, 0.105f, 0f), 0.139f, 0.142f, MaterialIdCatalog.IronTieBeamBlock, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.055f, 0f), new SysVec3(0f, 0.124f, 0f), 0.114f, 0.130f, concreteMat, temp, outTris, sides: 8);
            byte aggMatB = isHydraulicResonance ? MaterialIdCatalog.QuartzGem : MaterialIdCatalog.Cobblestone;
            EmitDeformedOctaSphere(0xC04C8E01u, new SysVec3(-0.036f, 0.126f, 0.024f), 0.024f, 0.013f, 0.022f, 0.3f, 0.2f, MaterialIdCatalog.CrushedLimeAggregate, temp, outTris);
            EmitDeformedOctaSphere(0xC04C8E02u, new SysVec3(0.038f, 0.126f, -0.022f), 0.022f, 0.012f, 0.024f, 0.3f, 0.2f, aggMatB, temp, outTris);
            EmitHollowTubeSegment(new SysVec3(-0.136f, 0.132f, 0f), new SysVec3(-0.068f, 0.215f, 0f), 0.008f, 0.008f, MaterialIdCatalog.Steel, temp, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(-0.068f, 0.215f, 0f), new SysVec3(0.068f, 0.215f, 0f), 0.009f, 0.009f, MaterialIdCatalog.Steel, temp, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0.136f, 0.132f, 0f), new SysVec3(0.068f, 0.215f, 0f), 0.008f, 0.008f, MaterialIdCatalog.Steel, temp, outTris, sides: 5);
        }

        private static void EmitSteelRebarBundleModel(byte rebarMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // 5 paralel nervürlü inşaat demiri çubuğu + 2 bakır/pirinç bağlama teli bileziği
            EmitHollowTubeSegment(new SysVec3(-0.024f, -0.014f, -0.175f), new SysVec3(-0.024f, -0.014f, 0.175f), 0.012f, 0.012f, rebarMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.024f, -0.014f, -0.175f), new SysVec3(0.024f, -0.014f, 0.175f), 0.012f, 0.012f, rebarMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, 0.016f, -0.175f), new SysVec3(0f, 0.016f, 0.175f), 0.012f, 0.012f, MaterialIdCatalog.Steel, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(-0.018f, 0.010f, -0.175f), new SysVec3(-0.018f, 0.010f, 0.175f), 0.011f, 0.011f, rebarMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.018f, 0.010f, -0.175f), new SysVec3(0.018f, 0.010f, 0.175f), 0.011f, 0.011f, rebarMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, 0f, -0.085f), new SysVec3(0f, 0f, -0.068f), 0.038f, 0.038f, MaterialIdCatalog.Bronze, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0f, 0.068f), new SysVec3(0f, 0f, 0.085f), 0.038f, 0.038f, MaterialIdCatalog.Bronze, temp, outTris, sides: 8);
        }

        private static void EmitTelescopicShoringPropModel(byte steelMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Teleskopik çelik döşeme dikmesi: alt/üst taban plakası + dış kovan + iç dişli boru + ayar somunu & pimi + kalıp başlığı
            EmitOrientedBox(new SysVec3(0f, -0.170f, 0f), new SysVec3(0.062f, 0.008f, 0.062f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronTieBeamBlock, temp, outTris);
            EmitHollowTubeSegment(new SysVec3(0f, -0.162f, 0f), new SysVec3(0f, 0.010f, 0f), 0.026f, 0.026f, steelMat, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.005f, 0f), new SysVec3(0f, 0.022f, 0f), 0.036f, 0.036f, MaterialIdCatalog.Bronze, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(-0.048f, 0.008f, 0f), new SysVec3(0.048f, 0.008f, 0f), 0.006f, 0.006f, MaterialIdCatalog.Bronze, temp, outTris, sides: 5);
            EmitHollowTubeSegment(new SysVec3(0f, 0.022f, 0f), new SysVec3(0f, 0.162f, 0f), 0.018f, 0.018f, MaterialIdCatalog.StructuralSteelHBeam, temp, outTris, sides: 8);
            EmitOrientedBox(new SysVec3(0f, 0.168f, 0f), new SysVec3(0.072f, 0.008f, 0.048f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.FormworkTimberBoard, temp, outTris);
        }

        private static void EmitSteelAnchorBoltSetModel(byte steelMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Çelik kolon ankraj taban plakası + 4 köşe J-bulonu + altıgen somunlar
            EmitOrientedBox(new SysVec3(0f, -0.010f, 0f), new SysVec3(0.120f, 0.012f, 0.120f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.StructuralSteelHBeam, temp, outTris);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float bx = sx * 0.078f;
                    float bz = sz * 0.078f;
                    EmitHollowTubeSegment(new SysVec3(bx, -0.075f, bz), new SysVec3(bx, 0.068f, bz), 0.011f, 0.011f, steelMat, temp, outTris, sides: 6);
                    EmitHollowTubeSegment(new SysVec3(bx, 0.005f, bz), new SysVec3(bx, 0.024f, bz), 0.019f, 0.019f, MaterialIdCatalog.IronTieBeamBlock, temp, outTris, sides: 6);
                }
            }
        }

        private static void EmitSteelHBeamColumnModel(byte hBeamMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // H/I Profil yapısal çelik kolon/kiriş kesiti (üst başlık + alt başlık + orta gövde + uç bağlantı plakaları)
            EmitOrientedBox(new SysVec3(0f, 0.064f, 0f), new SysVec3(0.072f, 0.012f, 0.165f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Steel, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.064f, 0f), new SysVec3(0.072f, 0.012f, 0.165f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, hBeamMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.012f, 0.056f, 0.165f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, hBeamMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, -0.162f), new SysVec3(0.076f, 0.076f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronTieBeamBlock, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, 0.162f), new SysVec3(0.076f, 0.076f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronTieBeamBlock, temp, outTris);
        }

        private static void EmitSteelGuyWireBraceModel(byte wireMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Geçici çelik rüzgâr gergi halatı + orta gerdirme (turnbuckle) kovanı + iki uç mapa halkası
            EmitHollowTubeSegment(new SysVec3(-0.145f, -0.125f, 0f), new SysVec3(-0.036f, -0.030f, 0f), 0.009f, 0.009f, wireMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.036f, 0.030f, 0f), new SysVec3(0.145f, 0.125f, 0f), 0.009f, 0.009f, wireMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(-0.042f, -0.036f, 0f), new SysVec3(0.042f, 0.036f, 0f), 0.021f, 0.021f, MaterialIdCatalog.Bronze, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(-0.155f, -0.135f, -0.016f), new SysVec3(-0.155f, -0.135f, 0.016f), 0.022f, 0.022f, MaterialIdCatalog.IronTieBeamBlock, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.155f, 0.135f, -0.016f), new SysVec3(0.155f, 0.135f, 0.016f), 0.022f, 0.022f, MaterialIdCatalog.IronTieBeamBlock, temp, outTris, sides: 6);
        }

        private static void EmitSteelXBraceAndDeckModel(byte deckMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Oluklu trapez çelik döşeme sacı (4 nervür) + alttan çapraz X-gergi şeritleri & merkez bulon
            for (int r = -1; r <= 2; r++)
            {
                float rx = -0.055f + r * 0.037f;
                EmitOrientedBox(new SysVec3(rx, 0.016f, 0f), new SysVec3(0.012f, 0.012f, 0.148f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, deckMat, temp, outTris);
            }
            EmitOrientedBox(new SysVec3(0f, 0.004f, 0f), new SysVec3(0.135f, 0.006f, 0.148f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.StructuralSteelHBeam, temp, outTris);
            SysVec3 d1X = SysVec3.Normalize(new SysVec3(0.707f, 0f, 0.707f));
            SysVec3 d1Z = SysVec3.Normalize(new SysVec3(-0.707f, 0f, 0.707f));
            EmitOrientedBox(new SysVec3(0f, -0.012f, 0f), new SysVec3(0.175f, 0.006f, 0.013f), d1X, SysVec3.UnitY, d1Z, MaterialIdCatalog.Bronze, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.012f, 0f), new SysVec3(0.013f, 0.006f, 0.175f), d1X, SysVec3.UnitY, d1Z, MaterialIdCatalog.Bronze, temp, outTris);
        }

        private static void EmitIronTampingRodModel(byte steelMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Tarihi dövme demir beton şişleme çubuğu: T-sap + altıgen mil + mermi uç
            EmitHollowTubeSegment(new SysVec3(-0.075f, 0.165f, 0f), new SysVec3(0.075f, 0.165f, 0f), 0.011f, 0.011f, MaterialIdCatalog.OakWood, temp, outTris, sides: 6);
            EmitOrientedBox(new SysVec3(0f, 0.165f, 0f), new SysVec3(0.020f, 0.018f, 0.020f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronTieBeamBlock, temp, outTris);
            EmitHollowTubeSegment(new SysVec3(0f, -0.165f, 0f), new SysVec3(0f, 0.155f, 0f), 0.012f, 0.012f, steelMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, -0.195f, 0f), new SysVec3(0f, -0.165f, 0f), 0.005f, 0.012f, steelMat, temp, outTris, sides: 6);
        }

        private static void EmitResonanceCompactionStaffModel(byte crystalMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Arkanik rezonans sıkıştırma asası: sert ahşap gövde + bronz soket bilezikleri + kuvars rezonans ucu
            EmitHollowTubeSegment(new SysVec3(0f, -0.160f, 0f), new SysVec3(0f, 0.095f, 0f), 0.015f, 0.014f, MaterialIdCatalog.TreatedTimberBeam, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.090f, 0f), new SysVec3(0f, 0.125f, 0f), 0.022f, 0.026f, MaterialIdCatalog.Bronze, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.185f, 0f), new SysVec3(0f, -0.158f, 0f), 0.009f, 0.017f, MaterialIdCatalog.Bronze, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.125f, 0f), new SysVec3(0f, 0.195f, 0f), 0.020f, 0.006f, crystalMat, temp, outTris, sides: 6);
        }

        private static void EmitIronTongsModel(byte steelMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Demirci maşası: iki çapraz kol + perçin pimi + kavisli kavrama çeneleri
            EmitHollowTubeSegment(new SysVec3(-0.048f, -0.175f, 0f), new SysVec3(0.010f, 0.075f, 0.005f), 0.008f, 0.009f, steelMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.048f, -0.175f, 0f), new SysVec3(-0.010f, 0.075f, -0.005f), 0.008f, 0.009f, steelMat, temp, outTris, sides: 6);
            EmitOrientedBox(new SysVec3(0f, 0.068f, 0f), new SysVec3(0.022f, 0.016f, 0.018f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronTieBeamBlock, temp, outTris);
            EmitOrientedBox(new SysVec3(-0.022f, 0.128f, 0f), new SysVec3(0.012f, 0.056f, 0.016f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, steelMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0.022f, 0.128f, 0f), new SysVec3(0.012f, 0.056f, 0.016f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, steelMat, temp, outTris);
        }

        private static void EmitToolSledgehammerModel(byte steelMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Ağır yıkım balyozu: uzun meşe sap + çelik boğaz bileziği + çift yüzlü ağır çelik kafa ve pahlı vuruş uçları
            EmitHollowTubeSegment(new SysVec3(0f, -0.285f, 0f), new SysVec3(0f, 0.215f, 0f), 0.019f, 0.022f, MaterialIdCatalog.OakWood, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.292f, 0f), new SysVec3(0f, -0.262f, 0f), 0.021f, 0.022f, MaterialIdCatalog.Basalt, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, 0.115f, 0f), new SysVec3(0f, 0.155f, 0f), 0.026f, 0.028f, MaterialIdCatalog.IronTieBeamBlock, temp, outTris, sides: 8);
            // Ana çelik blok kafa
            EmitOrientedBox(new SysVec3(0f, 0.175f, 0f), new SysVec3(0.112f, 0.052f, 0.052f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, steelMat, temp, outTris);
            // Çift taraflı kalın vuruş yüzleri
            EmitOrientedBox(new SysVec3(-0.118f, 0.175f, 0f), new SysVec3(0.016f, 0.044f, 0.044f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.StructuralSteelHBeam, temp, outTris);
            EmitOrientedBox(new SysVec3(0.118f, 0.175f, 0f), new SysVec3(0.016f, 0.044f, 0.044f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.StructuralSteelHBeam, temp, outTris);
        }

        private static void EmitDemolitionChargeTntModel(byte redMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Yıkım TNT paketi: 3'lü kırmızı silindir dinamit demeti + 2 koyu bağlama kayışı + fitil ve kıvılcım ucu
            EmitHollowTubeSegment(new SysVec3(-0.042f, -0.105f, -0.022f), new SysVec3(-0.042f, 0.105f, -0.022f), 0.036f, 0.036f, redMat, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0.042f, -0.105f, -0.022f), new SysVec3(0.042f, 0.105f, -0.022f), 0.036f, 0.036f, redMat, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.105f, 0.042f), new SysVec3(0f, 0.105f, 0.042f), 0.036f, 0.036f, redMat, temp, outTris, sides: 8);
            // Koyu çelik/bazalt bağlama kayışları
            EmitOrientedBox(new SysVec3(0f, -0.055f, 0.008f), new SysVec3(0.088f, 0.018f, 0.076f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Basalt, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.055f, 0.008f), new SysVec3(0.088f, 0.018f, 0.076f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Basalt, temp, outTris);
            // Kısa fitil kordonu ve sıcak kıvılcım ucu
            EmitHollowTubeSegment(new SysVec3(0f, 0.102f, 0.008f), new SysVec3(0.028f, 0.172f, 0.018f), 0.008f, 0.007f, MaterialIdCatalog.ThatchTile, temp, outTris, sides: 6);
            byte sparkTemp = temp > 190 ? temp : (byte)190;
            EmitOrientedBox(new SysVec3(0.032f, 0.180f, 0.020f), new SysVec3(0.018f, 0.018f, 0.018f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.QuartzGem, sparkTemp, outTris);
        }

        private static void EmitTorqueWrenchModel(byte steelMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Tırtıklı koyu kabza + mikrometre tork ayar bileziği + uzun krom çelik kol + cırcırlı kare sürücü başlığı
            EmitHollowTubeSegment(new SysVec3(0f, -0.185f, 0f), new SysVec3(0f, -0.075f, 0f), 0.019f, 0.018f, MaterialIdCatalog.Basalt, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.075f, 0f), new SysVec3(0f, -0.042f, 0f), 0.022f, 0.022f, MaterialIdCatalog.Bronze, temp, outTris, sides: 8);
            EmitHollowTubeSegment(new SysVec3(0f, -0.042f, 0f), new SysVec3(0f, 0.135f, 0f), 0.013f, 0.012f, steelMat, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0f, 0.155f, -0.016f), new SysVec3(0f, 0.155f, 0.016f), 0.032f, 0.032f, MaterialIdCatalog.StructuralSteelHBeam, temp, outTris, sides: 8);
            EmitOrientedBox(new SysVec3(0f, 0.155f, 0.022f), new SysVec3(0.010f, 0.010f, 0.012f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.IronTieBeamBlock, temp, outTris);
        }

        private static void EmitPlywoodSheathingPanelModel(byte plyMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // Çok katmanlı kontrplak / OSB perde ve kalıp levhası + arka kuşak çıtaları
            EmitOrientedBox(new SysVec3(0f, 0f, 0f), new SysVec3(0.145f, 0.145f, 0.010f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, plyMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0.090f, -0.014f), new SysVec3(0.140f, 0.014f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.TreatedTimberBeam, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, -0.090f, -0.014f), new SysVec3(0.140f, 0.014f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.TreatedTimberBeam, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, 0.012f), new SysVec3(0.060f, 0.045f, 0.002f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.WoodPlank, temp, outTris);
        }

        private static void EmitSlidingEarthFormworkModel(byte boardMat, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            // İki paralel kayar toprak/beton kalıp kanadı + 2 dikey kuşak + 2 çelik gergi saplama & kelebek somun
            EmitOrientedBox(new SysVec3(0f, 0f, -0.068f), new SysVec3(0.155f, 0.095f, 0.011f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, boardMat, temp, outTris);
            EmitOrientedBox(new SysVec3(0f, 0f, 0.068f), new SysVec3(0.155f, 0.095f, 0.011f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, boardMat, temp, outTris);
            EmitOrientedBox(new SysVec3(-0.105f, 0f, -0.084f), new SysVec3(0.015f, 0.112f, 0.010f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.TreatedTimberBeam, temp, outTris);
            EmitOrientedBox(new SysVec3(0.105f, 0f, -0.084f), new SysVec3(0.015f, 0.112f, 0.010f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.TreatedTimberBeam, temp, outTris);
            EmitHollowTubeSegment(new SysVec3(-0.105f, 0.045f, -0.098f), new SysVec3(-0.105f, 0.045f, 0.095f), 0.008f, 0.008f, MaterialIdCatalog.Steel, temp, outTris, sides: 6);
            EmitHollowTubeSegment(new SysVec3(0.105f, 0.045f, -0.098f), new SysVec3(0.105f, 0.045f, 0.095f), 0.008f, 0.008f, MaterialIdCatalog.Steel, temp, outTris, sides: 6);
            EmitOrientedBox(new SysVec3(-0.105f, 0.045f, 0.092f), new SysVec3(0.020f, 0.010f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Bronze, temp, outTris);
            EmitOrientedBox(new SysVec3(0.105f, 0.045f, 0.092f), new SysVec3(0.020f, 0.010f, 0.008f), SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ, MaterialIdCatalog.Bronze, temp, outTris);
        }

        private static void EmitDeformedOctaSphere(
            uint seed, SysVec3 center, float rx, float ry, float rz,
            float flattenBottom, float sharpnessJitter, byte matId, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            const int rings = 3;
            const int sectors = 6;
            Span<SysVec3> pts = stackalloc SysVec3[(rings + 1) * sectors];

            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float phi = (v - 0.5f) * MathF.PI;
                float cosPhi = MathF.Cos(phi);
                float sinPhi = MathF.Sin(phi);

                for (int s = 0; s < sectors; s++)
                {
                    float theta = (s / (float)sectors) * MathF.PI * 2f;
                    uint h = PhysicalItemShapeDna.MixHash(seed + (uint)(r * 37 + s * 101));
                    float radialJit = (r == 0 || r == rings) ? 1f : (1f + (((h & 0xFFu) / 255f) - 0.5f) * 2f * sharpnessJitter);

                    float x = MathF.Cos(theta) * cosPhi * rx * radialJit;
                    float y = sinPhi * ry * radialJit;
                    float z = MathF.Sin(theta) * cosPhi * rz * radialJit;
                    if (y < 0f && flattenBottom > 0f)
                    {
                        y *= (1f - flattenBottom * 0.65f);
                    }
                    pts[r * sectors + s] = center + new SysVec3(x, y, z);
                }
            }

            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < sectors; s++)
                {
                    int nextS = (s + 1) % sectors;
                    SysVec3 p00 = pts[r * sectors + s];
                    SysVec3 p10 = pts[r * sectors + nextS];
                    SysVec3 p01 = pts[(r + 1) * sectors + s];
                    SysVec3 p11 = pts[(r + 1) * sectors + nextS];

                    byte shade = (byte)Math.Clamp(150 + r * 28, 120, 235);
                    if (r == 0)
                    {
                        AddTri(p00, p01, p11, matId, temp, shade, outTris);
                    }
                    else if (r == rings - 1)
                    {
                        AddTri(p00, p01, p10, matId, temp, shade, outTris);
                    }
                    else
                    {
                        AddQuad(p00, p01, p11, p10, matId, temp, shade, outTris);
                    }
                }
            }
        }

        private static void EmitHollowTubeSegment(
            SysVec3 p0, SysVec3 p1, float r0, float r1,
            byte matId, byte temp, List<FacetedVoxelTriangle> outTris, int sides = 6)
        {
            SysVec3 axis = p1 - p0;
            float len = axis.Length();
            if (len < 0.0005f) return;
            SysVec3 fwd = axis / len;
            SysVec3 refUp = MathF.Abs(fwd.Y) > 0.92f ? SysVec3.UnitX : SysVec3.UnitY;
            SysVec3 right = SysVec3.Normalize(SysVec3.Cross(refUp, fwd));
            SysVec3 up = SysVec3.Normalize(SysVec3.Cross(fwd, right));

            for (int i = 0; i < sides; i++)
            {
                float a0 = (i / (float)sides) * MathF.PI * 2f;
                float a1 = ((i + 1) / (float)sides) * MathF.PI * 2f;
                SysVec3 dir0 = right * MathF.Cos(a0) + up * MathF.Sin(a0);
                SysVec3 dir1 = right * MathF.Cos(a1) + up * MathF.Sin(a1);

                SysVec3 v00 = p0 + dir0 * r0;
                SysVec3 v10 = p0 + dir1 * r0;
                SysVec3 v01 = p1 + dir0 * r1;
                SysVec3 v11 = p1 + dir1 * r1;

                AddQuad(v00, v01, v11, v10, matId, temp, 195, outTris);
                AddTri(p0, v00, v10, matId, temp, 155, outTris);
                AddTri(p1, v11, v01, matId, temp, 210, outTris);
            }
        }

        private static void EmitOrientedBox(
            SysVec3 center, SysVec3 halfExtents, SysVec3 axisX, SysVec3 axisY, SysVec3 axisZ,
            byte matId, byte temp, List<FacetedVoxelTriangle> outTris)
        {
            SysVec3 ex = axisX * halfExtents.X;
            SysVec3 ey = axisY * halfExtents.Y;
            SysVec3 ez = axisZ * halfExtents.Z;

            SysVec3 b0 = center - ex - ey - ez;
            SysVec3 b1 = center + ex - ey - ez;
            SysVec3 b2 = center + ex - ey + ez;
            SysVec3 b3 = center - ex - ey + ez;
            SysVec3 t0 = center - ex + ey - ez;
            SysVec3 t1 = center + ex + ey - ez;
            SysVec3 t2 = center + ex + ey + ez;
            SysVec3 t3 = center - ex + ey + ez;

            AddQuad(t0, t3, t2, t1, matId, temp, 225, outTris);
            AddQuad(b0, b1, b2, b3, matId, temp, 135, outTris);
            AddQuad(b0, t0, t1, b1, matId, temp, 188, outTris);
            AddQuad(b1, t1, t2, b2, matId, temp, 180, outTris);
            AddQuad(b2, t2, t3, b3, matId, temp, 175, outTris);
            AddQuad(b3, t3, t0, b0, matId, temp, 185, outTris);
        }

        private static void AddQuad(SysVec3 v0, SysVec3 v1, SysVec3 v2, SysVec3 v3, byte matId, byte temp, byte shade, List<FacetedVoxelTriangle> outTris)
        {
            AddTri(v0, v1, v2, matId, temp, shade, outTris);
            AddTri(v0, v2, v3, matId, temp, (byte)Math.Max(100, shade - 10), outTris);
        }

        private static void AddTri(SysVec3 v0, SysVec3 v1, SysVec3 v2, byte matId, byte temp, byte shade, List<FacetedVoxelTriangle> outTris)
        {
            SysVec3 cross = SysVec3.Cross(v1 - v0, v2 - v0);
            float lenSq = cross.LengthSquared();
            if (lenSq < 1e-12f) return;
            SysVec3 n = cross / MathF.Sqrt(lenSq);
            outTris.Add(new FacetedVoxelTriangle
            {
                V0 = v0,
                V1 = v1,
                V2 = v2,
                Normal = n,
                MaterialId = matId,
                Temperature = temp,
                FacetShade = shade,
                AmbientOcclusion = DefaultAo
            });
        }

        private static float Rand01(ref uint state)
        {
            state = PhysicalItemShapeDna.MixHash(state + 0x9E3779B9u);
            return (state & 0xFFFFu) / 65535f;
        }
    }
}
