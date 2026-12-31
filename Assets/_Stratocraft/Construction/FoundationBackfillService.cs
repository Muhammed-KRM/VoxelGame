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
        /// Faz S0+S2: Temel ve cevre perdesi yerlesimi tamamlandiginda acik hendek + subasman altini
        /// dogal toprakla geri doldurur ve cevresi acilan kucuk yuzen voksel adalarini supurur.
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

            var concAabbs = new WorldAabbBounds[Math.Min(elements.Count, 128)];
            int concCount = 0;
            for (int eIdx = 0; eIdx < elements.Count && concCount < concAabbs.Length; eIdx++)
            {
                var el = elements[eIdx];
                if (el.Kind == Stratocraft.Core.Construction.PlanElementKind.ConcreteFoundationSlab ||
                    el.Kind == Stratocraft.Core.Construction.PlanElementKind.ConcreteColumn ||
                    el.Kind == Stratocraft.Core.Construction.PlanElementKind.MasonryPier)
                {
                    Stratocraft.Physics.RigidTimber.StructuralPieceSaveMigration.ComputeRotatedHalfExtents(el.Rotation, el.HalfExtents, out Vector3 whe);
                    concAabbs[concCount++] = new WorldAabbBounds(el.Position - whe, el.Position + whe);
                }
            }

            FoundationBackfillResult res = ExecuteBackfill(
                new FoundationBackfillRequest(in bfPlan),
                worldChunks,
                concCount > 0 ? concAabbs.AsSpan(0, concCount) : default,
                onChunkTouched);

            Stratocraft.Physics.Voxel.FloatingVoxelIslandSweeper.SweepRegion(
                worldChunks,
                bfPlan.MinVoxelX, bfPlan.MinVoxelY, bfPlan.MinVoxelZ,
                bfPlan.MaxVoxelX, bfPlan.MaxVoxelY + 2, bfPlan.MaxVoxelZ,
                haloVoxels: 3,
                onChunkTouched: onChunkTouched);

            return res;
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
