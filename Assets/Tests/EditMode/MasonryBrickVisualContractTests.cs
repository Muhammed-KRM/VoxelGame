#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Stratocraft.Contracts.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.Tests.EditMode
{
    /// <summary>
    /// Faz 4 (Bug #5a — DOK2 §8 Bug #5a &amp; DOK4 §7.1 / §7.3):
    /// 1) 0.45 x 0.225 x 0.28 m ayrik tugla pah (0.008..0.012 m) + gomulu harc derzi cekirdegi sinir ve disa-donuk birim normal dogrulugu,
    /// 2) Her bina yaw acisinda (0, 30, 45, -45, 90 derece) ve hem Emitter hem dik eksen duzeninde gercek fiziksel derz V-olugu + 0-GC garantisi,
    /// 3) StratocraftUberShader.hlsl icinde dunya-uzayi capraz serit/moire ureten (p.x + p.z) formulunun tamamen kaldirildiginin ve
    ///    FiredClayBrick (128u) malzemenin sahte izgara derz ciziminden muaf tutuldugunun sozlesme testi.
    /// </summary>
    [TestFixture]
    public sealed class MasonryBrickVisualContractTests
    {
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
        public void BeveledBrick_045x0225x028_ExactBounds_OutwardUnitNormals_AndMortarRecess()
        {
            // 0.45m boy x 0.225m yukseklik x 0.28m duvar kalinligi -> halfExtents = (0.225, 0.1125, 0.14)
            Vector3 nominalHe = new Vector3(0.225f, 0.1125f, 0.14f);

            MasonryBrickMeshBuilder.ResolveBrickAxesAndDimensions(
                nominalHe,
                Quaternion.Identity,
                (byte)MortarType.Lime,
                out int facadeAxis,
                out int headAxis,
                out int bedAxis,
                out Vector3 brickOuterHalf,
                out float bevelM,
                out Vector3 mortarCoreHalf);

            Assert.That(facadeAxis, Is.EqualTo(2), "0.45x0.225x0.28m dik tuglada Z ekseni cephe kalinligi olmalidir.");
            Assert.That(headAxis, Is.EqualTo(0), "X ekseni dusey alin derzi (boy = 0.45m) olmalidir.");
            Assert.That(bedAxis, Is.EqualTo(1), "Y ekseni yatay harc yatagi (yukseklik = 0.225m) olmalidir.");
            Assert.That(bevelM, Is.InRange(0.008f, 0.012f), "Fiziksel pah genisligi 8-12 mm araliginda olmalidir.");

            float totalHeadJointGapM = (nominalHe.X - brickOuterHalf.X) * 2f;
            float totalBedJointGapM = (nominalHe.Y - brickOuterHalf.Y) * 2f;
            float facadeRecessM = nominalHe.Z - mortarCoreHalf.Z;
            Assert.That(totalHeadJointGapM, Is.InRange(0.008f, 0.012f), "Komsu iki tugla arasindaki dusey derz boslugu 8-12 mm olmalidir.");
            Assert.That(totalBedJointGapM, Is.InRange(0.008f, 0.012f), "Ust uste iki tugla arasindaki harc yatagi boslugu 8-12 mm olmalidir.");
            Assert.That(facadeRecessM, Is.InRange(0.008f, 0.012f), "Harc cekirdegi cepheden 8-12 mm iceri cekilmis olmalidir.");
            Assert.That(brickOuterHalf.Z, Is.EqualTo(0.14f).Within(1e-5f), "Tugla on/arka cephesi tam 0.28m duvar kalinligini korumalidir.");

            var dryTris = new List<FacetedVoxelTriangle>(64);
            MasonryBrickMeshBuilder.EmitBeveledMasonryBlock(
                nominalHe,
                Quaternion.Identity,
                MaterialIdCatalog.FiredClayBrick,
                (byte)MortarType.None,
                pieceSeed: 101u,
                dryTris);
            Assert.That(dryTris.Count, Is.EqualTo(MasonryBrickMeshBuilder.ChamferedBrickBodyTriangleCount));

            var mortaredTris = new List<FacetedVoxelTriangle>(64);
            MasonryBrickMeshBuilder.EmitBeveledMasonryBlock(
                nominalHe,
                Quaternion.Identity,
                MaterialIdCatalog.FiredClayBrick,
                (byte)MortarType.Lime,
                pieceSeed: 101u,
                mortaredTris);
            Assert.That(
                mortaredTris.Count,
                Is.EqualTo(MasonryBrickMeshBuilder.ChamferedBrickBodyTriangleCount + MasonryBrickMeshBuilder.MortarCoreTriangleCount));

            Vector3 minV = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxV = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            int brickTriCount = 0;
            int mortarTriCount = 0;
            int edgeBevelNormalCount = 0;
            int cornerBevelNormalCount = 0;

            for (int i = 0; i < mortaredTris.Count; i++)
            {
                FacetedVoxelTriangle t = mortaredTris[i];
                minV = Vector3.Min(minV, Vector3.Min(t.V0, Vector3.Min(t.V1, t.V2)));
                maxV = Vector3.Max(maxV, Vector3.Max(t.V0, Vector3.Max(t.V1, t.V2)));

                float nLen = t.Normal.Length();
                Assert.That(nLen, Is.EqualTo(1.0f).Within(1e-4f), $"Ucgen #{i} normali birim uzunlukta olmali.");

                Vector3 geoCross = Vector3.Cross(t.V1 - t.V0, t.V2 - t.V0);
                Assert.That(geoCross.Length(), Is.GreaterThan(1e-6f), $"Ucgen #{i} dejenere (sifir alanli) olmamali.");
                Assert.That(Vector3.Dot(geoCross, t.Normal), Is.GreaterThan(0f), $"Ucgen #{i} sarim yonu (winding) normal ile uyumlu olmali.");

                Vector3 centroid = (t.V0 + t.V1 + t.V2) / 3f;
                Assert.That(Vector3.Dot(centroid, t.Normal), Is.GreaterThan(0f), $"Ucgen #{i} disariya donuk (konveks merkezden disa) olmali.");

                if (t.MaterialId == MaterialIdCatalog.FiredClayBrick)
                {
                    brickTriCount++;
                    int nonZeroAxes = (MathF.Abs(t.Normal.X) > 0.1f ? 1 : 0)
                                    + (MathF.Abs(t.Normal.Y) > 0.1f ? 1 : 0)
                                    + (MathF.Abs(t.Normal.Z) > 0.1f ? 1 : 0);
                    if (nonZeroAxes == 2) edgeBevelNormalCount++;
                    else if (nonZeroAxes == 3) cornerBevelNormalCount++;
                }
                else if (t.MaterialId == MaterialIdCatalog.LimeWashPlaster)
                {
                    mortarTriCount++;
                    Assert.That(t.AmbientOcclusion, Is.LessThan(200), "Gomulu harc derzi cavity AO golgesine sahip olmalidir.");
                }
                else
                {
                    Assert.Fail($"Beklenmeyen MaterialId: {t.MaterialId}");
                }
            }

            Assert.That(brickTriCount, Is.EqualTo(44));
            Assert.That(mortarTriCount, Is.EqualTo(12));
            Assert.That(edgeBevelNormalCount, Is.EqualTo(24), "12 kenar pah yuzeyinin tamami (24 ucgen, 45 derece normal) uretilmelidir.");
            Assert.That(cornerBevelNormalCount, Is.EqualTo(8), "8 kose pah ucgeninin tamami (oktant normali) uretilmelidir.");

            // Hicbir kose nominal 0.45 x 0.225 x 0.28 m zarfini asmamali, cephe tam 0.28 m kalinliga ulasmali
            Assert.That(minV.X, Is.GreaterThanOrEqualTo(-nominalHe.X - 1e-5f));
            Assert.That(maxV.X, Is.LessThanOrEqualTo(nominalHe.X + 1e-5f));
            Assert.That(minV.Y, Is.GreaterThanOrEqualTo(-nominalHe.Y - 1e-5f));
            Assert.That(maxV.Y, Is.LessThanOrEqualTo(nominalHe.Y + 1e-5f));
            Assert.That(minV.Z, Is.EqualTo(-nominalHe.Z).Within(1e-5f));
            Assert.That(maxV.Z, Is.EqualTo(nominalHe.Z).Within(1e-5f));
        }

        [Test]
        public void RunningBondBricks_AllYawAngles_EmitterBasis_PhysicalJointSeparation_AndZeroGc()
        {
            // ReinforcedConcretePlanEmitter eksen duzeni: local X = wallNormal (0.14), Y = dirAlongWall (0.225), Z = WorldUp (0.1125)
            Vector3 emitterHe = new Vector3(0.14f, 0.225f, 0.1125f);
            float[] yawDegrees = { 0f, 30f, 45f, -45f, 90f };
            var scratchA = new List<FacetedVoxelTriangle>(64);
            var scratchB = new List<FacetedVoxelTriangle>(64);

            foreach (float yawDeg in yawDegrees)
            {
                float rad = yawDeg * (MathF.PI / 180f);
                Vector3 dirW = new Vector3(MathF.Cos(rad), 0f, MathF.Sin(rad));
                Vector3 wallNormal = Vector3.Normalize(Vector3.Cross(dirW, Vector3.UnitY));
                Quaternion emitterRot = CreateBasisRotation(wallNormal, dirW, Vector3.UnitY);

                MasonryBrickMeshBuilder.ResolveBrickAxesAndDimensions(
                    emitterHe,
                    emitterRot,
                    (byte)MortarType.Lime,
                    out int facadeAxis,
                    out int headAxis,
                    out int bedAxis,
                    out Vector3 brickOuterHalf,
                    out _,
                    out Vector3 mortarHalf);

                Assert.That(facadeAxis, Is.EqualTo(0), $"Yaw={yawDeg}: Emitter tuglasinda local X cephe kalinligi olmalidir.");
                Assert.That(headAxis, Is.EqualTo(1), $"Yaw={yawDeg}: Emitter tuglasinda local Y duvar boyu olmalidir.");
                Assert.That(bedAxis, Is.EqualTo(2), $"Yaw={yawDeg}: Emitter tuglasinda local Z dusey harc yatagi olmalidir.");

                scratchA.Clear();
                scratchB.Clear();
                MasonryBrickMeshBuilder.EmitBeveledMasonryBlock(
                    emitterHe, emitterRot, MaterialIdCatalog.FiredClayBrick, (byte)MortarType.Lime, 1u, scratchA);
                MasonryBrickMeshBuilder.EmitBeveledMasonryBlock(
                    emitterHe, emitterRot, MaterialIdCatalog.FiredClayBrick, (byte)MortarType.Lime, 2u, scratchB);

                // Iki komsu tugla dunya uzayinda 0.45m adimla yan yana dizildiginde tugla govdeleri 0.000m temas ETMEZ (arada 9mm derz boslugu vardir)
                Vector3 centerA = Vector3.Zero;
                Vector3 centerB = dirW * 0.45f;
                float maxAlongA = float.MinValue;
                float minAlongB = float.MaxValue;

                for (int i = 0; i < scratchA.Count; i++)
                {
                    FacetedVoxelTriangle triA = scratchA[i];
                    if (triA.MaterialId != MaterialIdCatalog.FiredClayBrick) continue;
                    maxAlongA = MathF.Max(maxAlongA, ProjectMaxAlong(in triA, centerA, emitterRot, dirW));
                }
                for (int i = 0; i < scratchB.Count; i++)
                {
                    FacetedVoxelTriangle triB = scratchB[i];
                    if (triB.MaterialId != MaterialIdCatalog.FiredClayBrick) continue;
                    minAlongB = MathF.Min(minAlongB, ProjectMinAlong(in triB, centerB, emitterRot, dirW));
                }

                float physicalGapM = minAlongB - maxAlongA;
                Assert.That(physicalGapM, Is.InRange(0.008f, 0.012f),
                    $"Yaw={yawDeg}: Komsu iki tugla govdesi arasinda 8-12 mm gercek fiziksel derz boslugu olmalidir.");
                Assert.That(brickOuterHalf.X - mortarHalf.X, Is.InRange(0.008f, 0.012f),
                    $"Yaw={yawDeg}: Harc cekirdegi tugla cephesinden 8-12 mm iceride durmalidir.");
            }

            // Makro duvar paneli muafiyeti ve shapeKind sozlesmesi
            Assert.That(MasonryBrickMeshBuilder.ResolveBoxGeometryShapeKind(RigidTimberPieceKind.MasonryBlock), Is.EqualTo((byte)2));
            Assert.That(MasonryBrickMeshBuilder.ResolveBoxGeometryShapeKind(StructuralPieceKind.MasonryWallBlock), Is.EqualTo((byte)2));
            Assert.That(MasonryBrickMeshBuilder.ResolveBoxGeometryShapeKind(StructuralPieceKind.ConcreteColumn), Is.EqualTo((byte)1));
            Assert.That(
                MasonryBrickMeshBuilder.ShouldEmitDiscreteBeveledBrick(
                    RigidTimberPieceKind.MasonryBlock,
                    (byte)PieceStructuralMetaFlags.IsMacroWallPanel),
                Is.False);

            // Sifir GC (0 B/frame) sicak yol tahsis dogrulamasi
            for (int w = 0; w < 2; w++)
            {
                scratchA.Clear();
                MasonryBrickMeshBuilder.EmitBeveledMasonryBlock(
                    emitterHe, Quaternion.Identity, MaterialIdCatalog.FiredClayBrick, (byte)MortarType.Lime, 7u, scratchA);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int iter = 0; iter < 64; iter++)
            {
                scratchA.Clear();
                MasonryBrickMeshBuilder.EmitBeveledMasonryBlock(
                    emitterHe, Quaternion.Identity, MaterialIdCatalog.FiredClayBrick, (byte)MortarType.Lime, (uint)(iter + 1), scratchA);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(afterBytes - beforeBytes, Is.LessThanOrEqualTo(64L), "MasonryBrickMeshBuilder sicak yolda 0 B/iterasyon heap tahsisi yapmalidir.");
        }

        [Test]
        public void UberShader_EliminatesWorldSpacePxPlusPzDiagonalStripes_AndKeepsDiscreteBrickHomogeneous()
        {
            string repoRoot = ResolveRepoRoot();
            string shaderPath = Path.Combine(repoRoot, "Assets", "_Stratocraft", "Rendering", "Shaders", "StratocraftUberShader.hlsl");
            Assert.That(File.Exists(shaderPath), Is.True, "StratocraftUberShader.hlsl bulunamadi.");

            string src = File.ReadAllText(shaderPath);

            // 1) Hicbir yerde (p.x + p.z) dunya-uzayi 45 derece capraz serit / moire formulu kalmamalidir
            MatchCollection diagonalStripeMatches = Regex.Matches(src, @"p\.x\s*\+\s*p\.z");
            Assert.That(
                diagonalStripeMatches.Count,
                Is.EqualTo(0),
                "StratocraftUberShader.hlsl icinde 45 derece capraz serit ve donuk duvarlarda moire ureten (p.x + p.z) formulu bulunmamalidir!");

            // 2) FiredClayBrick (128u) ayrik geometri dali icinde yer almali; sahte dunya-uzayi izgara derz dalina (isMacroMortarVoxelWall) GECMEMELIDIR
            Assert.That(src, Does.Contain("SelectTriplanarWallTangentCoord"));
            Assert.That(src, Does.Contain("isDiscreteMasonryUnit"));

            Match macroWallDecl = Regex.Match(src, @"bool\s+isMacroMortarVoxelWall\s*=\s*\(([^;]+)\);");
            Assert.That(macroWallDecl.Success, Is.True, "isMacroMortarVoxelWall tanimi bulunmalidir.");
            Assert.That(macroWallDecl.Groups[1].Value, Does.Not.Contain("128u"),
                "FiredClayBrick (128u) sahte dunya-uzayi harc seridi cizen isMacroMortarVoxelWall grubunda YER ALAMAZ!");

            // 3) Makro 1m voksel tugla duvari (137u) fiziksel 0.225m kurs yuksekligiyle (1 / 0.225 = 4.444444) uyumlu olmali ve +0.0 MB VRAM korunmali
            Assert.That(src, Does.Contain("4.444444"));
            Assert.That(src, Does.Not.Match(@"(?m)^\s*TEXTURE2D\("), "+0.0 MB VRAM butcesi: yeni doku tanimlanamaz.");
        }

        private static float ProjectMaxAlong(in FacetedVoxelTriangle tri, Vector3 centerW, Quaternion rot, Vector3 axisW)
        {
            float p0 = Vector3.Dot(centerW + Vector3.Transform(tri.V0, rot), axisW);
            float p1 = Vector3.Dot(centerW + Vector3.Transform(tri.V1, rot), axisW);
            float p2 = Vector3.Dot(centerW + Vector3.Transform(tri.V2, rot), axisW);
            return MathF.Max(p0, MathF.Max(p1, p2));
        }

        private static float ProjectMinAlong(in FacetedVoxelTriangle tri, Vector3 centerW, Quaternion rot, Vector3 axisW)
        {
            float p0 = Vector3.Dot(centerW + Vector3.Transform(tri.V0, rot), axisW);
            float p1 = Vector3.Dot(centerW + Vector3.Transform(tri.V1, rot), axisW);
            float p2 = Vector3.Dot(centerW + Vector3.Transform(tri.V2, rot), axisW);
            return MathF.Min(p0, MathF.Min(p1, p2));
        }

        private static Quaternion CreateBasisRotation(Vector3 rightX, Vector3 upY, Vector3 forwardZ)
        {
            Vector3 x = Vector3.Normalize(rightX);
            Vector3 y = Vector3.Normalize(upY);
            Vector3 z = Vector3.Normalize(forwardZ);
            float m00 = x.X, m01 = y.X, m02 = z.X;
            float m10 = x.Y, m11 = y.Y, m12 = z.Y;
            float m20 = x.Z, m21 = y.Z, m22 = z.Z;
            float trace = m00 + m11 + m22;
            Quaternion q;
            if (trace > 0f)
            {
                float s = MathF.Sqrt(trace + 1f) * 2f;
                q = new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s);
            }
            else if (m00 > m11 && m00 > m22)
            {
                float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f;
                q = new Quaternion(0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s);
            }
            else if (m11 > m22)
            {
                float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f;
                q = new Quaternion((m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s);
            }
            else
            {
                float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f;
                q = new Quaternion((m02 + m20) / s, (m12 + m21) / s, 0.25f * s, (m10 - m01) / s);
            }
            return Quaternion.Normalize(q);
        }
    }
}
