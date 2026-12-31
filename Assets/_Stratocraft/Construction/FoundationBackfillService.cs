#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Stratocraft.Contracts.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Voxel.Data;

namespace Stratocraft.Construction
{
    /// <summary>
    /// Faz S0: Temel cukuru kazisi ve temel perdesi / radye yerlesimi tamamlandiktan sonra
    /// cevredeki acik hendek ve subasman alti bosluklarini dogal toprakla geri doldurma istegi.
    /// </summary>
    public readonly struct FoundationBackfillRequest
    {
        public readonly FoundationPitPlan PitPlan;
        public readonly byte SurfaceSoilMaterialId;
        public readonly byte SubSoilMaterialId;
        public readonly bool FillUnderSubfloorVoid;
        public readonly bool IncludeOuterTrenchMargin;
        public readonly float BackfillTopOffsetM;

        public FoundationBackfillRequest(
            in FoundationPitPlan pitPlan,
            byte surfaceSoilMaterialId = MaterialIdCatalog.Grass,
            byte subSoilMaterialId = MaterialIdCatalog.Dirt,
            bool fillUnderSubfloorVoid = true,
            bool includeOuterTrenchMargin = true,
            float backfillTopOffsetM = 0.05f)
        {
            PitPlan = pitPlan;
            SurfaceSoilMaterialId = surfaceSoilMaterialId == 0 ? MaterialIdCatalog.Grass : surfaceSoilMaterialId;
            SubSoilMaterialId = subSoilMaterialId == 0 ? MaterialIdCatalog.Dirt : subSoilMaterialId;
            FillUnderSubfloorVoid = fillUnderSubfloorVoid;
            IncludeOuterTrenchMargin = includeOuterTrenchMargin;
            BackfillTopOffsetM = MathF.Max(0f, backfillTopOffsetM);
        }
    }

    /// <summary>Eksen hizali beton/yapi elemani koruma kutusu (min/max dunya koordinati).</summary>
    public readonly struct WorldAabbBounds
    {
        public readonly Vector3 Min;
        public readonly Vector3 Max;

        public WorldAabbBounds(Vector3 min, Vector3 max)
        {
            Min = min;
            Max = max;
        }

        public bool ContainsPoint(float x, float y, float z, float paddingM = 0.02f)
        {
            return x >= Min.X - paddingM && x <= Max.X + paddingM &&
                   y >= Min.Y - paddingM && y <= Max.Y + paddingM &&
                   z >= Min.Z - paddingM && z <= Max.Z + paddingM;
        }
    }

    /// <summary>Donmus beton/yapi elemani koruma kutusu (OBB — acili evlerde eksen sismanligini onler).</summary>
    public readonly struct WorldObbBounds
    {
        public readonly Vector3 Center;
        public readonly Quaternion InvRotation;
        public readonly Vector3 HalfExtents;

        public WorldObbBounds(Vector3 center, Quaternion rotation, Vector3 halfExtents)
        {
            Center = center;
            float lenSq = rotation.LengthSquared();
            InvRotation = lenSq > 1e-6f ? Quaternion.Inverse(Quaternion.Normalize(rotation)) : Quaternion.Identity;
            HalfExtents = halfExtents;
        }

        public bool ContainsPointStrict(float x, float y, float z, float insetM = 0.05f)
        {
            Vector3 local = Vector3.Transform(new Vector3(x, y, z) - Center, InvRotation);
            return MathF.Abs(local.X) <= MathF.Max(0f, HalfExtents.X - insetM) &&
                   MathF.Abs(local.Y) <= MathF.Max(0f, HalfExtents.Y - insetM) &&
                   MathF.Abs(local.Z) <= MathF.Max(0f, HalfExtents.Z - insetM);
        }
    }

    /// <summary>Geri dolgu (backfill) sonucu.</summary>
    public readonly struct FoundationBackfillResult
    {
        public readonly int VoxelsFilled;
        public readonly int DirtyChunkCount;
        public readonly bool SubfloorFullyBacked;

        public FoundationBackfillResult(int voxelsFilled, int dirtyChunkCount, bool subfloorFullyBacked)
        {
            VoxelsFilled = voxelsFilled;
            DirtyChunkCount = dirtyChunkCount;
            SubfloorFullyBacked = subfloorFullyBacked;
        }
    }

    /// <summary>
    /// Faz S0 (HATA-2 Kesin Cozumu): Temel kazisi sonrasi cevre hendeklerini ve subasman alti
    /// bosluklarini dogal toprakla otomatik olarak geri doldurur (0-GC, DEC-05 akiskanlara dokunmaz).
    /// Yalnizca bos (vox == 0u) ve beton/perde/bodrum AABB'leri disindaki hucreleri doldurur.
    /// </summary>
    public static class FoundationBackfillService
    {
        /// <summary>
        /// _worldChunks uzerinde dis hendek marji ve subasman alti bosluklarini guvenle geri doldurur.
        /// </summary>
        public static FoundationBackfillResult ExecuteBackfill(
            in FoundationBackfillRequest request,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            ReadOnlySpan<WorldAabbBounds> occupiedConcreteAabbs,
            Action<int, int>? onChunkTouched = null)
        {
            FoundationPitPlan plan = request.PitPlan;
            if (!plan.IsRequired || worldChunks == null)
            {
                return new FoundationBackfillResult(0, 0, true);
            }

            float fpMinX = plan.FootprintMinWorld.X;
            float fpMaxX = plan.FootprintMaxWorld.X;
            float fpMinZ = plan.FootprintMinWorld.Z;
            float fpMaxZ = plan.FootprintMaxWorld.Z;

            // Geri dolgu ust seviyesi zemin kotuna hizalanir; radye ustu ile zemin arasi subasman altidir.
            int x0 = (int)MathF.Floor(fpMinX - (request.IncludeOuterTrenchMargin ? plan.MarginM : 0f));
            int x1 = (int)MathF.Ceiling(fpMaxX + (request.IncludeOuterTrenchMargin ? plan.MarginM : 0f));
            int z0 = (int)MathF.Floor(fpMinZ - (request.IncludeOuterTrenchMargin ? plan.MarginM : 0f));
            int z1 = (int)MathF.Ceiling(fpMaxZ + (request.IncludeOuterTrenchMargin ? plan.MarginM : 0f));
            int yBot = Math.Clamp(plan.MinVoxelY, 1, 250);
            int yTop = Math.Clamp((int)MathF.Ceiling(plan.BaseGroundY - request.BackfillTopOffsetM), yBot, 250);

            int filled = 0;
            int touchedChunks = 0;
            bool subfloorClean = true;
            HashSet<(int cx, int cz)> dirtySet = new HashSet<(int cx, int cz)>();

            for (int gx = x0; gx <= x1; gx++)
            {
                int cx = gx >> 4;
                int lx = gx - (cx << 4);
                float cellCenterX = gx + 0.5f;
                bool insideFootprintX = cellCenterX >= fpMinX && cellCenterX <= fpMaxX;

                for (int gz = z0; gz <= z1; gz++)
                {
                    int cz = gz >> 4;
                    if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null)
                    {
                        continue;
                    }

                    int lz = gz - (cz << 4);
                    float cellCenterZ = gz + 0.5f;
                    bool insideFootprintZ = cellCenterZ >= fpMinZ && cellCenterZ <= fpMaxZ;
                    bool isInsideFootprint = insideFootprintX && insideFootprintZ;

                    if (isInsideFootprint && !request.FillUnderSubfloorVoid) continue;
                    if (!isInsideFootprint && !request.IncludeOuterTrenchMargin) continue;

                    int chunkMaxY = Math.Min(yTop, (vox.Length >> 8) - 1);
                    bool columnModified = false;

                    for (int gy = yBot; gy <= chunkMaxY; gy++)
                    {
                        int idx = (gy << 8) | (lz << 4) | lx;
                        if (vox[idx] != 0u) continue;

                        float cellCenterY = gy + 0.5f;
                        // Beton radye/perde/bodrum/kapi esigi icine toprak doldurma!
                        if (OverlapsAnyAabb(occupiedConcreteAabbs, cellCenterX, cellCenterY, cellCenterZ))
                        {
                            continue;
                        }

                        byte matId = gy >= chunkMaxY
                            ? (isInsideFootprint ? request.SubSoilMaterialId : request.SurfaceSoilMaterialId)
                            : request.SubSoilMaterialId;
                        // Tam dolu, dayanikli geri dolgu vokseli (yapi alti bos kalmasin)
                        uint packed = VoxelBitUtility.PackStandard(matId, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                        vox[idx] = packed;
                        filled++;
                        columnModified = true;
                    }

                    if (columnModified)
                    {
                        if (dirtySet.Add((cx, cz))) { onChunkTouched?.Invoke(cx, cz); touchedChunks++; }
                        if (lx == 0 && dirtySet.Add((cx - 1, cz))) { onChunkTouched?.Invoke(cx - 1, cz); touchedChunks++; }
                        if (lx == 15 && dirtySet.Add((cx + 1, cz))) { onChunkTouched?.Invoke(cx + 1, cz); touchedChunks++; }
                        if (lz == 0 && dirtySet.Add((cx, cz - 1))) { onChunkTouched?.Invoke(cx, cz - 1); touchedChunks++; }
                        if (lz == 15 && dirtySet.Add((cx, cz + 1))) { onChunkTouched?.Invoke(cx, cz + 1); touchedChunks++; }
                    }
                }
            }

            return new FoundationBackfillResult(filled, touchedChunks, subfloorClean);
        }

        /// <summary>
        /// _worldChunks uzerinde dis hendek marji ve subasman alti bosluklarini donmus OBB koruma ile geri doldurur.
        /// </summary>
        public static FoundationBackfillResult ExecuteBackfillObb(
            in FoundationBackfillRequest request,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            ReadOnlySpan<WorldObbBounds> occupiedConcreteObbs,
            Action<int, int>? onChunkTouched = null)
        {
            FoundationPitPlan plan = request.PitPlan;
            if (!plan.IsRequired || worldChunks == null)
            {
                return new FoundationBackfillResult(0, 0, true);
            }

            float fpMinX = plan.FootprintMinWorld.X;
            float fpMaxX = plan.FootprintMaxWorld.X;
            float fpMinZ = plan.FootprintMinWorld.Z;
            float fpMaxZ = plan.FootprintMaxWorld.Z;
            // Acili / egimli temel kenarlarini tam kapatmak icin dis dolgu marjini +1.5 m genislet!
            float outerMargin = plan.MarginM + 1.5f;

            int x0 = (int)MathF.Floor(fpMinX - (request.IncludeOuterTrenchMargin ? outerMargin : 0f));
            int x1 = (int)MathF.Ceiling(fpMaxX + (request.IncludeOuterTrenchMargin ? outerMargin : 0f));
            int z0 = (int)MathF.Floor(fpMinZ - (request.IncludeOuterTrenchMargin ? outerMargin : 0f));
            int z1 = (int)MathF.Ceiling(fpMaxZ + (request.IncludeOuterTrenchMargin ? outerMargin : 0f));
            int yBot = Math.Clamp(plan.MinVoxelY, 1, 250);
            // Cevre zeminin gercek ust voksel kotunu ornekle (or. FAR=97 iken cukur kenari tam 97'de kapanir!)
            int fallbackTopY = Math.Clamp((int)MathF.Floor(plan.BaseGroundY), yBot, 250);
            int yTopOuter = SampleSurroundingSurfaceY(worldChunks, x0 - 2, x1 + 2, z0 - 2, z1 + 2, yBot, Math.Min(250, fallbackTopY + 4), fallbackTopY);
            int yTopInner = Math.Max(yBot, yTopOuter - 1);

            int filled = 0;
            int touchedChunks = 0;
            HashSet<(int cx, int cz)> dirtySet = new HashSet<(int cx, int cz)>();

            for (int gx = x0; gx <= x1; gx++)
            {
                int cx = gx >> 4;
                int lx = gx - (cx << 4);
                float cellCenterX = gx + 0.5f;
                bool insideFootprintX = cellCenterX >= fpMinX && cellCenterX <= fpMaxX;

                for (int gz = z0; gz <= z1; gz++)
                {
                    int cz = gz >> 4;
                    if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null)
                    {
                        continue;
                    }

                    int lz = gz - (cz << 4);
                    float cellCenterZ = gz + 0.5f;
                    bool insideFootprintZ = cellCenterZ >= fpMinZ && cellCenterZ <= fpMaxZ;
                    bool isInsideFootprint = insideFootprintX && insideFootprintZ;

                    if (isInsideFootprint && !request.FillUnderSubfloorVoid) continue;
                    if (!isInsideFootprint && !request.IncludeOuterTrenchMargin) continue;

                    int colTopY = isInsideFootprint ? yTopInner : yTopOuter;
                    int chunkMaxY = Math.Min(colTopY, (vox.Length >> 8) - 1);
                    bool columnModified = false;

                    for (int gy = yBot; gy <= chunkMaxY; gy++)
                    {
                        int idx = (gy << 8) | (lz << 4) | lx;
                        if (vox[idx] != 0u) continue;

                        float cellCenterY = gy + 0.5f;
                        if (OverlapsAnyObb(occupiedConcreteObbs, cellCenterX, cellCenterY, cellCenterZ))
                        {
                            continue;
                        }

                        byte matId = gy >= chunkMaxY
                            ? (isInsideFootprint ? request.SubSoilMaterialId : request.SurfaceSoilMaterialId)
                            : request.SubSoilMaterialId;
                        vox[idx] = VoxelBitUtility.PackStandard(matId, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                        filled++;
                        columnModified = true;
                    }

                    if (columnModified)
                    {
                        if (dirtySet.Add((cx, cz))) { onChunkTouched?.Invoke(cx, cz); touchedChunks++; }
                        if (lx == 0 && dirtySet.Add((cx - 1, cz))) { onChunkTouched?.Invoke(cx - 1, cz); touchedChunks++; }
                        if (lx == 15 && dirtySet.Add((cx + 1, cz))) { onChunkTouched?.Invoke(cx + 1, cz); touchedChunks++; }
                        if (lz == 0 && dirtySet.Add((cx, cz - 1))) { onChunkTouched?.Invoke(cx, cz - 1); touchedChunks++; }
                        if (lz == 15 && dirtySet.Add((cx, cz + 1))) { onChunkTouched?.Invoke(cx, cz + 1); touchedChunks++; }
                    }
                }
            }

            return new FoundationBackfillResult(filled, touchedChunks, true);
        }

        private static int SampleSurroundingSurfaceY(
            Dictionary<(int cx, int cz), uint[]> worldChunks,
            int rx0, int rx1, int rz0, int rz1,
            int yMin, int yMax,
            int fallbackY)
        {
            int bestSum = 0;
            int samples = 0;
            int stepX = Math.Max(1, (rx1 - rx0) / 8);
            int stepZ = Math.Max(1, (rz1 - rz0) / 8);
            for (int gx = rx0; gx <= rx1; gx += stepX)
            {
                for (int gz = rz0; gz <= rz1; gz += stepZ)
                {
                    bool onRing = gx == rx0 || gx + stepX > rx1 || gz == rz0 || gz + stepZ > rz1;
                    if (!onRing) continue;
                    int cx = gx >> 4;
                    int cz = gz >> 4;
                    if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;
                    int lx = gx - (cx << 4);
                    int lz = gz - (cz << 4);
                    int maxY = Math.Min(yMax, (vox.Length >> 8) - 1);
                    for (int gy = maxY; gy >= yMin; gy--)
                    {
                        byte mat = (byte)(vox[(gy << 8) | (lz << 4) | lx] & 0xFFu);
                        if (mat == MaterialIdCatalog.Grass || mat == MaterialIdCatalog.Dirt || mat == MaterialIdCatalog.Sand || mat == MaterialIdCatalog.Stone)
                        {
                            bestSum += gy;
                            samples++;
                            break;
                        }
                    }
                }
            }
            if (samples == 0) return fallbackY;
            int avg = (int)MathF.Round((float)bestSum / samples);
            return Math.Clamp(avg, yMin, yMax);
        }

        /// <summary>
        /// Faz S0+S2: Temel ve cevre perdesi yerlesimi tamamlandiginda acik hendek + subasman altini
        /// donmus OBB koruma ile dogal toprakla geri doldurur ve yalnizca zemin ustundeki kopuk yuzen adalari supurur.
        /// </summary>
        public static FoundationBackfillResult BackfillAndSweepSchoolFoundation(
            Stratocraft.Core.Construction.BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            IReadOnlyList<Stratocraft.Core.Construction.PlanElementEmit>? elements,
            float buildingBaseY,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Action<int, int>? onChunkTouched = null)
        {
            if (elements == null || worldChunks == null ||
                !HouseConstructionPipeline.TryComputeFoundationPitPlan(school, isSteelFrameVariant, elements, buildingBaseY, out FoundationPitPlan bfPlan))
            {
                return new FoundationBackfillResult(0, 0, true);
            }

            var concObbs = new WorldObbBounds[Math.Min(elements.Count, 256)];
            int concCount = 0;
            for (int eIdx = 0; eIdx < elements.Count && concCount < concObbs.Length; eIdx++)
            {
                var el = elements[eIdx];
                if (el.Kind == Stratocraft.Core.Construction.PlanElementKind.ConcreteFoundationSlab ||
                    el.Kind == Stratocraft.Core.Construction.PlanElementKind.ConcreteColumn ||
                    el.Kind == Stratocraft.Core.Construction.PlanElementKind.MasonryPier)
                {
                    concObbs[concCount++] = new WorldObbBounds(el.Position, el.Rotation, el.HalfExtents);
                }
            }

            FoundationBackfillResult res = ExecuteBackfillObb(
                new FoundationBackfillRequest(in bfPlan),
                worldChunks,
                concCount > 0 ? concObbs.AsSpan(0, concCount) : default,
                onChunkTouched);

            int sweepMinY = Math.Max(1, (int)MathF.Ceiling(bfPlan.BaseGroundY) + 1);
            Stratocraft.Physics.Voxel.FloatingVoxelIslandSweeper.SweepRegion(
                worldChunks,
                bfPlan.MinVoxelX, sweepMinY, bfPlan.MinVoxelZ,
                bfPlan.MaxVoxelX, sweepMinY + 3, bfPlan.MaxVoxelZ,
                haloVoxels: 3,
                onChunkTouched: onChunkTouched);

            return res;
        }

        private static bool OverlapsAnyObb(
            ReadOnlySpan<WorldObbBounds> obbs,
            float x,
            float y,
            float z)
        {
            for (int i = 0; i < obbs.Length; i++)
            {
                if (obbs[i].ContainsPointStrict(x, y, z, insetM: 0.05f))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool OverlapsAnyAabb(
            ReadOnlySpan<WorldAabbBounds> aabbs,
            float x,
            float y,
            float z)
        {
            for (int i = 0; i < aabbs.Length; i++)
            {
                if (aabbs[i].ContainsPoint(x, y, z, paddingM: 0.02f))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
