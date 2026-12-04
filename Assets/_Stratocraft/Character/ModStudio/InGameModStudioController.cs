#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Physics.Modding;
using SysVec3 = System.Numerics.Vector3;
using SysQuat = System.Numerics.Quaternion;

#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// Faz M3 (TM10): [F8] Studyo icindeki Canli Fizik Test Tezgahi sonucu (Drop / Slope / Water / WallNail).
    /// 0 B/kare kararlı-durum tahsis ve &lt; 15 ms kare butcesi icinde calisir.
    /// </summary>
    public struct StudioBenchTestReport
    {
        public bool PassedAll;
        public bool DropSettledOnGround;
        public float SlopeSlidDistanceMeters;
        public float WaterEquilibriumY;
        public bool FloatedInWater;
        public bool NailHeldUnderGravity;
        public bool HasRightHandGrip;
        public double ElapsedMilliseconds;
    }

    public static class StudioLivePhysicsTestBench
    {
        public static StudioBenchTestReport RunAllBenchTests(ModRegistry registry, ushort runtimeId)
        {
            long t0 = Stopwatch.GetTimestamp();
            var report = new StudioBenchTestReport();

            if (registry == null || !registry.TryGetByRuntimeId(runtimeId, out CompiledProductRecord rec))
                return report;

            // 1) Drop Test: 2.5m yukseklikten groundY=0 zeminine dusup dinlenme kontrolu
            var dropBody = ModProductPhysicsSimulator.CreateBody(in rec, new SysVec3(0f, 2.5f, 0f), SysQuat.Identity);
            const float dt = 1.0f / 120.0f;
            for (int step = 0; step < 180; step++)
            {
                ModProductPhysicsSimulator.StepBody(ref dropBody, dt, groundY: 0f);
            }
            float expectedRestY = MathF.Max(0.01f, dropBody.BoundsMeters.Y * 0.5f);
            report.DropSettledOnGround = rec.GravityScale <= 0f ||
                                         MathF.Abs(dropBody.Position.Y - expectedRestY) <= 0.15f;

            // 2) Slope Test: Yanal ruzgar/egim bileseni altinda kayma tepkisi
            var slopeBody = ModProductPhysicsSimulator.CreateBody(in rec, new SysVec3(0f, expectedRestY, 0f), SysQuat.Identity);
            SysVec3 slopeDriveN = new SysVec3(slopeBody.BaseMassKg * 9.81f * 0.57f, 0f, 0f); // ~30 deg egim bileseni
            for (int step = 0; step < 60; step++)
            {
                ModProductPhysicsSimulator.StepBody(ref slopeBody, dt, groundY: 0f, externalForceNewtons: slopeDriveN);
            }
            report.SlopeSlidDistanceMeters = slopeBody.Position.X;

            // 3) Water Pool Test: waterSurfaceY = 2.0m havuzunda batma/yuzme kontrolu
            var waterBody = ModProductPhysicsSimulator.CreateBody(in rec, new SysVec3(0f, 1.5f, 0f), SysQuat.Identity);
            for (int step = 0; step < 180; step++)
            {
                ModProductPhysicsSimulator.StepBody(ref waterBody, dt, groundY: 0f, waterSurfaceY: 2.0f);
            }
            report.WaterEquilibriumY = waterBody.Position.Y;
            report.FloatedInWater = rec.BuoyancyRatio > 1.0f
                ? waterBody.Position.Y >= 1.50f
                : waterBody.Position.Y <= 1.25f;

            // 4) Wall Nail Anchor Test: NailOrPinAnchor soketi veya AllowsFastening ile duvarda tutma
            var nailBody = ModProductPhysicsSimulator.CreateBody(in rec, new SysVec3(0f, 3.0f, 0f), SysQuat.Identity);
            if (ModProductPhysicsSimulator.TryFastenUsingNailSocket(registry, ref nailBody, SysVec3.UnitZ, maxHoldForceNewtons: 2500f))
            {
                float startY = nailBody.Position.Y;
                for (int step = 0; step < 60; step++)
                {
                    ModProductPhysicsSimulator.StepBody(ref nailBody, dt, groundY: 0f);
                }
                report.NailHeldUnderGravity = MathF.Abs(nailBody.Position.Y - startY) < 1e-4f;
            }
            else
            {
                report.NailHeldUnderGravity = !rec.Capabilities.HasFlag(ProductCapabilityFlags.AllowsFastening);
            }

            if (registry.TryGetSockets(runtimeId, out ReadOnlySpan<StudioBoneSocket> socks))
            {
                for (int s = 0; s < socks.Length; s++)
                {
                    if (socks[s].Kind == StudioSocketKind.RightHandGrip)
                    {
                        report.HasRightHandGrip = true;
                        break;
                    }
                }
            }

            long t1 = Stopwatch.GetTimestamp();
            report.ElapsedMilliseconds = (t1 - t0) * 1000.0 / Stopwatch.Frequency;
            report.PassedAll = report.DropSettledOnGround && report.FloatedInWater && report.NailHeldUnderGravity;
            return report;
        }
    }

    /// <summary>
    /// Faz M3: [Shift+F8] (veya kilic yokken [F8]) Oyun Ici Mod Studyosu + Primitif Birlestirici + .glb Color32 Baker +
    /// Canli Fizik Test Tezgahi + Tarif &amp; Plan Kayit Paneli.
    /// </summary>
    public sealed class InGameModStudioController
    {
        public bool IsOpen { get; private set; }
        public ModRegistry ActiveModRegistry { get; }
        public StudioBenchTestReport LastBenchReport => _lastBenchReport;

        private string _draftNs = "custommod";
        private string _draftPath = "iron_shield_plank";
        private float _draftMassKg = 6.5f;
        private float _draftGravityScale = 1.0f;
        private float _draftBuoyancyRatio = 1.15f;
        private byte _selectedMatId = MaterialIdCatalog.WoodPlank;
        private readonly List<StudioPrimitivePart> _draftPrimitives = new(8);
        private ushort _lastCompiledRuntimeId;
        private string _statusMessage = "Hazır: Primitif ekle veya GLB bake et -> Test Tezgahında dene!";
        private StudioBenchTestReport _lastBenchReport;

        public InGameModStudioController()
        {
            ActiveModRegistry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(ActiveModRegistry);
            ActiveModRegistry.Compile();

            _draftPrimitives.Add(new StudioPrimitivePart
            {
                Kind = StudioPrimitiveKind.Box,
                MaterialId = MaterialIdCatalog.WoodPlank,
                SharpnessByte = 128,
                CavityAoByte = 0xE2,
                LocalCenter = SysVec3.Zero,
                LocalRotation = SysQuat.Identity,
                SizeMeters = new SysVec3(0.42f, 0.06f, 0.72f)
            });
        }

        public ushort CompileDraftCardAndAddToCatalog()
        {
            ModContentId id = ModContentId.Create(_draftNs, _draftPath);
            StudioPrimitivePart[] prims = _draftPrimitives.Count > 0
                ? _draftPrimitives.ToArray()
                : Array.Empty<StudioPrimitivePart>();

            var colliders = new CompoundColliderShape[prims.Length > 0 ? prims.Length : 1];
            if (prims.Length > 0)
            {
                for (int i = 0; i < prims.Length; i++)
                {
                    colliders[i] = new CompoundColliderShape
                    {
                        Kind = prims[i].Kind == StudioPrimitiveKind.Sphere ? CompoundColliderKind.Sphere : CompoundColliderKind.OrientedBox,
                        PhysicsMaterialId = prims[i].MaterialId,
                        LayerMaskFlags = 1,
                        LocalCenter = prims[i].LocalCenter,
                        LocalRotation = prims[i].LocalRotation,
                        HalfExtentsOrRadius = prims[i].SizeMeters * 0.5f
                    };
                }
            }
            else
            {
                colliders[0] = new CompoundColliderShape
                {
                    Kind = CompoundColliderKind.OrientedBox,
                    PhysicsMaterialId = _selectedMatId,
                    LayerMaskFlags = 1,
                    LocalCenter = SysVec3.Zero,
                    LocalRotation = SysQuat.Identity,
                    HalfExtentsOrRadius = new SysVec3(0.2f, 0.2f, 0.2f)
                };
            }

            var card = new PhysicalProductCard
            {
                ModContentId = id,
                Kind = ModContentKind.ItemOrBlock,
                DisplayNameKey = $"item.{id.Namespace}.{id.Path}",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.PlaceableInWorld |
                               ProductCapabilityFlags.Pickupable |
                               ProductCapabilityFlags.ObeysCoMTipping |
                               ProductCapabilityFlags.ObeysSlopeSliding |
                               ProductCapabilityFlags.BuildableInBlueprint |
                               ProductCapabilityFlags.AllowsFastening,
                TagMask = ModTagBits.StructuralWood | ModTagBits.WallElement,
                BoundsMeters = prims.Length > 0 ? prims[0].SizeMeters : new SysVec3(0.4f, 0.4f, 0.4f),
                MassKg = MathF.Max(0.05f, _draftMassKg),
                GravityScale = Math.Clamp(_draftGravityScale, -4.0f, 4.0f),
                BuoyancyRatio = Math.Clamp(_draftBuoyancyRatio, 0f, 5.0f),
                MaterialId = _selectedMatId,
                MaxStackSize = 32,
                SortOrder = 200,
                Primitives = prims,
                Colliders = colliders,
                Sockets = new[]
                {
                    new StudioBoneSocket
                    {
                        Kind = StudioSocketKind.RightHandGrip,
                        SocketNameHash32 = ModContentId.ComputeFnv1a32("grip_right"),
                        LocalPosition = SysVec3.Zero,
                        LocalRotation = SysQuat.Identity,
                        AxisDirection = SysVec3.UnitZ
                    },
                    new StudioBoneSocket
                    {
                        Kind = StudioSocketKind.NailOrPinAnchor,
                        SocketNameHash32 = ModContentId.ComputeFnv1a32("pin_center"),
                        LocalPosition = new SysVec3(0f, 0f, 0.03f),
                        LocalRotation = SysQuat.Identity,
                        AxisDirection = SysVec3.UnitZ
                    }
                }
            };

            ActiveModRegistry.RegisterProduct(card);
            ActiveModRegistry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create(id.Namespace, $"recipe_{id.Path}"),
                StationTag = "sawhorse",
                ProcessMode = RecipeProcessMode.ToolStrikes,
                Ingredients = new[]
                {
                    new RecipeIngredientAuthoring(ModContentId.Create("stratocraft", "wood_plank"), 1, ModTagBits.TimberPlank)
                },
                OutputItemId = id,
                OutputCount = 1,
                RequiredToolTagMask = 1,
                SortOrder = 200
            });
            ActiveModRegistry.Compile();

            if (ActiveModRegistry.TryGetByContentId(id, out CompiledProductRecord rec))
            {
                _lastCompiledRuntimeId = rec.RuntimeId;
                _statusMessage = $"✅ '{id}' (RuntimeId={rec.RuntimeId}) + tarif derlendi ve eklendi!";
                return rec.RuntimeId;
            }
            return 0;
        }

        public StudioBenchTestReport RunBenchOnLastDraft(out ushort compiledRuntimeId)
        {
            compiledRuntimeId = CompileDraftCardAndAddToCatalog();
            if (compiledRuntimeId > 0)
            {
                _lastBenchReport = StudioLivePhysicsTestBench.RunAllBenchTests(ActiveModRegistry, compiledRuntimeId);
            }
            return _lastBenchReport;
        }

#if UNITY_5_3_OR_NEWER
        public void ToggleStudio()
        {
            SetOpen(!IsOpen);
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
            if (open)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        public void DrawOnGui(int screenW, int screenH)
        {
            if (!IsOpen) return;

            float winW = Mathf.Min(820f, screenW - 40f);
            float winH = Mathf.Min(540f, screenH - 40f);
            Rect box = new Rect((screenW - winW) * 0.5f, (screenH - winH) * 0.5f, winW, winH);

            GUI.Box(box, "🛠️ STRATOCRAFT MOD STÜDYOSU [Shift+F8] — Vanilla == İlk Mod (0 Yeni VRAM)");

            float colW = (winW - 40f) / 3f;
            float topY = box.y + 34f;

            // Sol Sutun: Primitifler & GLB Baker
            GUILayout.BeginArea(new Rect(box.x + 12f, topY, colW, winH - 48f));
            GUILayout.Label($"1. Primitifler ({_draftPrimitives.Count} parça) & LUT Baker:");
            if (GUILayout.Button("+ Kutu (Box) Ekle"))
            {
                _draftPrimitives.Add(new StudioPrimitivePart
                {
                    Kind = StudioPrimitiveKind.Box,
                    MaterialId = _selectedMatId,
                    SharpnessByte = 128,
                    CavityAoByte = 0xE2,
                    LocalCenter = new SysVec3(0f, 0.08f, 0f),
                    LocalRotation = SysQuat.Identity,
                    SizeMeters = new SysVec3(0.28f, 0.14f, 0.28f)
                });
            }
            if (GUILayout.Button("+ Silindir (Cylinder) Ekle"))
            {
                _draftPrimitives.Add(new StudioPrimitivePart
                {
                    Kind = StudioPrimitiveKind.Cylinder,
                    MaterialId = MaterialIdCatalog.Steel,
                    SharpnessByte = 160,
                    CavityAoByte = 0xE2,
                    SubdivideSlices = 12,
                    LocalCenter = new SysVec3(0f, 0.16f, 0f),
                    LocalRotation = SysQuat.Identity,
                    SizeMeters = new SysVec3(0.16f, 0.36f, 0.16f)
                });
            }
            if (GUILayout.Button("🎨 Örnek .glb Color32 LUT Bake Testi"))
            {
                SysVec3[] triPos = { new(0, 0, 0), new(0.2f, 0, 0), new(0, 0.2f, 0) };
                ushort[] triIdx = { 0, 1, 2 };
                byte[] sampleGlb = GlbColor32LutQuantizer.BuildMinimalValidGlbBinary(triPos, triIdx, 180, 130, 76, embedIgnoredTextureMetadata: true);
                if (GlbColor32LutQuantizer.BakeGlbBinaryToColor32Mesh(sampleGlb, out BakedStudioGlbMesh baked, out string glbErr))
                {
                    _statusMessage = $"✅ GLB Bake: {baked.Vertices.Length} vert, MatID={baked.DominantMaterialId}, Ek Tex={baked.CreatedTextureCount}, Ek VRAM={baked.AddedTextureVramBytes} B";
                }
                else
                {
                    _statusMessage = $"❌ GLB Hata: {glbErr}";
                }
            }
            if (GUILayout.Button("🔄 Malzeme Seç (Ahşap/Çelik/Taş/Buz)"))
            {
                _selectedMatId = _selectedMatId switch
                {
                    MaterialIdCatalog.WoodPlank => MaterialIdCatalog.Steel,
                    MaterialIdCatalog.Steel => MaterialIdCatalog.Stone,
                    MaterialIdCatalog.Stone => MaterialIdCatalog.PackedIce,
                    _ => MaterialIdCatalog.WoodPlank
                };
            }
            GUILayout.Label($"Aktif LUT MaterialID: {_selectedMatId}");
            GUILayout.EndArea();

            // Orta Sutun: Fizik Test Tezgahi
            GUILayout.BeginArea(new Rect(box.x + 20f + colW, topY, colW, winH - 48f));
            GUILayout.Label("2. Canlı Fizik Test Tezgâhı:");
            if (GUILayout.Button("⚡ Derle & Test Tezgâhını Çalıştır"))
            {
                RunBenchOnLastDraft(out ushort rid);
                if (rid > 0)
                {
                    Mesh? mesh = StudioPrimitiveMeshBuilder.GetOrCreateStudioMesh(ActiveModRegistry, rid);
                    _statusMessage = $"✅ Testler: {(_lastBenchReport.PassedAll ? "GEÇTİ" : "KALDI")} ({_lastBenchReport.ElapsedMilliseconds:F2} ms) | Mesh={(mesh != null ? mesh.vertexCount + "v" : "Yok")}";
                }
            }
            GUILayout.Label($"• Düşme Zemin Dengesi: {(_lastBenchReport.DropSettledOnGround ? "PASS" : "-")}");
            GUILayout.Label($"• 30° Eğim Kayma: {_lastBenchReport.SlopeSlidDistanceMeters:F2} m");
            GUILayout.Label($"• Su Havuzu Denge Y: {_lastBenchReport.WaterEquilibriumY:F2} m ({(_lastBenchReport.FloatedInWater ? "PASS" : "-")})");
            GUILayout.Label($"• Çivi Soketi Tutuş: {(_lastBenchReport.NailHeldUnderGravity ? "PASS" : "-")}");
            GUILayout.Label($"• Süre: {_lastBenchReport.ElapsedMilliseconds:F3} ms (< 15 ms)");
            GUILayout.EndArea();

            // Sag Sutun: Kimlik & Fizik Kart Parametreleri
            GUILayout.BeginArea(new Rect(box.x + 28f + colW * 2f, topY, colW, winH - 48f));
            GUILayout.Label("3. Ürün Kartı & Tarif:");
            GUILayout.Label($"Kimlik: {_draftNs}:{_draftPath}");
            _draftPath = GUILayout.TextField(_draftPath, 32);
            GUILayout.Label($"Kütle: {_draftMassKg:F1} kg");
            _draftMassKg = GUILayout.HorizontalSlider(_draftMassKg, 0.2f, 80f);
            GUILayout.Label($"GravityScale: {_draftGravityScale:F2}");
            _draftGravityScale = GUILayout.HorizontalSlider(_draftGravityScale, -2.0f, 2.5f);
            GUILayout.Label($"BuoyancyRatio (Suda Yüzme): {_draftBuoyancyRatio:F2}");
            _draftBuoyancyRatio = GUILayout.HorizontalSlider(_draftBuoyancyRatio, 0.0f, 2.5f);
            GUILayout.Space(8f);
            GUILayout.Label($"Kayıtlı Kart: {ActiveModRegistry.ProductCount} | Tarif: {ActiveModRegistry.RecipeCount}");
            GUILayout.Label($"Son RuntimeId: {_lastCompiledRuntimeId}");
            GUILayout.Label(_statusMessage);
            GUILayout.Space(8f);
            if (GUILayout.Button("Kapat [ESC]"))
            {
                SetOpen(false);
            }
            GUILayout.EndArea();
        }
#endif
    }
}
