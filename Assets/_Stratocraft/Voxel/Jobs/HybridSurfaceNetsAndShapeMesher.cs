#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Math;
using Stratocraft.Voxel.Data;

#if UNITY_5_3_OR_NEWER
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Rendering;
#endif

namespace Stratocraft.Voxel.Jobs
{
    /// <summary>
    /// Ufak fasetli poligonlardan (Deep Rock Galactic / Astroneer / 7 Days to Die tarzi Flat-Shaded Low-Poly)
    /// olusan tekil ucgen (Triangle) verisi.
    /// Color32 kanallari dogrudan StratocraftUberShader sozlesmesine paketlenir:
    /// R = MaterialId (0..255), G = Temperature (T^4 Blackbody), B = FacetShade/Sharpness, A = (ao4 &lt;&lt; 4) | wear4.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct FacetedVoxelTriangle
    {
        public Vector3 V0;
        public Vector3 V1;
        public Vector3 V2;
        public Vector3 Normal;
        public byte MaterialId;
        public byte Temperature;
        public byte FacetShade;
        public byte AmbientOcclusion;
    }

    /// <summary>
    /// GAME LOGIC BIBLE v7.0 Bolum 2.7.B "Cift Kanalli Hibrit Yuzey Orme (Two-Channel Hybrid Meshing)" motoru:
    /// - Kanal 1 (ShapeID == 0 Dogal Arazi): 18 x (maxY + 2) x 18 komsu-apronlu 7-bit SDF Density (IsoLevel=64)
    ///   + Face-Solidarity Ic SDF Sabitleme (max(d, 96) -> Mimari duvar-toprak birlesiminde 0.000m yariksiz gecis!)
    ///   + 1/256m IEEE-754 Kuantalama + Tek-Sahipli Kenar Kurali + Y-Dilimi (0x00 / 0xFF) Hizli Atlama + Sifir-GC ThreadStatic tamponlar.
    /// - Kanal 2A (ShapeID == 63): Gercek MicroVoxelPool4096 64-bit ulong maskesinden 2B Greedy 0.25m alt-meshleyici.
    /// - Kanal 2B (ShapeID == 1..62): 62 Kanonik Mimari Sekil x 32 Yonelim (SO(3) + 22.5/45 derece) + FullFaceMask yuzey eleme.
    /// </summary>
#if UNITY_5_3_OR_NEWER && !STRATOCRAFT_STANDALONE_CORE
    [BurstCompile]
#endif
    public static class HybridSurfaceNetsAndShapeMesher
    {
        public const byte IsoLevel = StratocraftConstants.SdfIsoLevel;
        public const byte SnowTempByteMin = 126;
        public const byte SnowTempByteMax = 166;
        private const int MaxPadX = 18;
        private const int MaxPadY = 258;
        private const int MaxPadZ = 18;
        private const int MaxPaddedLength = MaxPadX * MaxPadY * MaxPadZ;
        private const int MaxDualLength = 17 * 257 * 17;

        private static readonly int[] CubeEdgeCorners = new int[24]
        {
            0, 1,  1, 3,  3, 2,  2, 0, // alt yuzey (dy=0)
            4, 5,  5, 7,  7, 6,  6, 4, // ust yuzey (dy=1)
            0, 4,  1, 5,  2, 6,  3, 7  // dikey kenarlar
        };

        [ThreadStatic] private static uint[]? _tsPaddedRaw;
        [ThreadStatic] private static uint[]? _tsPaddedChannel1Sdf;
        [ThreadStatic] private static Vector3[]? _tsDualVertices;
        [ThreadStatic] private static byte[]? _tsDualMaterials;
        [ThreadStatic] private static byte[]? _tsDualTemps;
        [ThreadStatic] private static byte[]? _tsDualAo;
        [ThreadStatic] private static bool[]? _tsDualValid;
        [ThreadStatic] private static bool[]? _tsSliceHasSolid;
        [ThreadStatic] private static bool[]? _tsSliceAllSolid;
        [ThreadStatic] private static bool[]? _tsSliceHasShape;
        [ThreadStatic] private static byte[]? _tsPaddedMoisture;
        [ThreadStatic] private static byte[]? _tsPaddedSnowSwe;
        [ThreadStatic] private static byte[]? _tsPaddedTopOccluderY;
        [ThreadStatic] private static bool[]? _tsPaddedHasSkyMap;

        /// <summary>
        /// Kar SWE (0..255) degerini Blackbody (>=170) ile cakismayan [126..166] TempByte bandina kodlar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte EncodeSnowSweToSafeTempByte(byte sweUnits)
        {
            if (sweUnits == 0) return 0;
            float cover01 = Math.Clamp(sweUnits / 60.0f, 0.025f, 1.0f);
            int encoded = SnowTempByteMin + (int)MathF.Round(cover01 * (SnowTempByteMax - SnowTempByteMin));
            return (byte)Math.Clamp(encoded, SnowTempByteMin, SnowTempByteMax);
        }

        /// <summary>
        /// Komsu chunk apronunu ve istege bagli MicroVoxelPool4096 sozlugunu okuyarak chunk sinirlarinda ve
        /// mimari duvar-arazi temaslarinda 0.000m dikis garantili fasetli hibrit mesh uretir.
        /// 160m+ tavan yuksekligi icin homojen bos (0x00) ve homojen dolu (0xFF) 16x16 Y-dilimlerini aninda atlar.
        /// </summary>
        public static void GenerateSeamlessHybridChunkMesh(
            int chunkX, int chunkZ, int maxY,
            IReadOnlyDictionary<(int cx, int cz), uint[]> worldChunks,
            List<FacetedVoxelTriangle> outTriangles,
            IReadOnlyDictionary<(int cx, int cz), MicroVoxelPool4096?[]>? worldMicroPools,
            int minY = 0,
            IReadOnlyDictionary<(int cx, int cz), byte[]>? soilMoistureChunks = null,
            IReadOnlyDictionary<(int cx, int cz), byte[]>? snowSweChunks256 = null,
            IReadOnlyDictionary<(int cx, int cz), ChunkSkyOcclusionMap256>? skyOcclusionMaps = null,
            bool distantExteriorOnly = false)
        {
            if (worldChunks == null) throw new ArgumentNullException(nameof(worldChunks));
            if (!worldChunks.TryGetValue((chunkX, chunkZ), out uint[]? centerChunk) || centerChunk == null) return;

            int chunkMaxCapacityY = Math.Max(2, centerChunk.Length >> 8);
            maxY = Math.Clamp(maxY, 2, Math.Min(256, chunkMaxCapacityY));
            minY = Math.Clamp(minY, 0, maxY - 2);
            int startPy = Math.Max(1, minY - 2);
            int endPy = Math.Min(chunkMaxCapacityY, maxY + (maxY < chunkMaxCapacityY ? 2 : 0));
            int chunkWorldOffsetX = chunkX * 16;
            int chunkWorldOffsetZ = chunkZ * 16;

            const int padX = 18, padZ = 18, padSliceStride = padX * padZ;
            int padY = endPy + 2;

            uint[] padded = _tsPaddedRaw ??= new uint[MaxPaddedLength];
            uint[] channel1Sdf = _tsPaddedChannel1Sdf ??= new uint[MaxPaddedLength];
            bool[] sliceHasSolid = _tsSliceHasSolid ??= new bool[MaxPadY];
            bool[] sliceAllSolid = _tsSliceAllSolid ??= new bool[MaxPadY];
            bool[] sliceHasShape = _tsSliceHasShape ??= new bool[MaxPadY];

            int lowerClearPy = startPy - 1;
            Array.Clear(padded, lowerClearPy * padSliceStride, padSliceStride);
            Array.Clear(channel1Sdf, lowerClearPy * padSliceStride, padSliceStride);
            sliceHasSolid[lowerClearPy] = sliceAllSolid[lowerClearPy] = sliceHasShape[lowerClearPy] = false;

            Array.Clear(padded, (padY - 1) * padSliceStride, padSliceStride);
            Array.Clear(channel1Sdf, (padY - 1) * padSliceStride, padSliceStride);
            sliceHasSolid[padY - 1] = sliceAllSolid[padY - 1] = sliceHasShape[padY - 1] = false;

            MicroVoxelPool4096?[]? centerMicroPools = null;
            worldMicroPools?.TryGetValue((chunkX, chunkZ), out centerMicroPools);

            worldChunks.TryGetValue((chunkX - 1, chunkZ), out uint[]? chunkW);
            worldChunks.TryGetValue((chunkX + 1, chunkZ), out uint[]? chunkE);
            worldChunks.TryGetValue((chunkX, chunkZ - 1), out uint[]? chunkS);
            worldChunks.TryGetValue((chunkX, chunkZ + 1), out uint[]? chunkN);
            worldChunks.TryGetValue((chunkX - 1, chunkZ - 1), out uint[]? chunkSW);
            worldChunks.TryGetValue((chunkX + 1, chunkZ - 1), out uint[]? chunkSE);
            worldChunks.TryGetValue((chunkX - 1, chunkZ + 1), out uint[]? chunkNW);
            worldChunks.TryGetValue((chunkX + 1, chunkZ + 1), out uint[]? chunkNE);

            byte[]? moistC = null, moistW = null, moistE = null, moistS = null, moistN = null;
            byte[]? moistSW = null, moistSE = null, moistNW = null, moistNE = null;
            bool hasAnyNeighborhoodMoisture = false;
            if (soilMoistureChunks != null && soilMoistureChunks.Count > 0)
            {
                hasAnyNeighborhoodMoisture |= soilMoistureChunks.TryGetValue((chunkX, chunkZ), out moistC) && moistC != null;
                hasAnyNeighborhoodMoisture |= soilMoistureChunks.TryGetValue((chunkX - 1, chunkZ), out moistW) && moistW != null;
                hasAnyNeighborhoodMoisture |= soilMoistureChunks.TryGetValue((chunkX + 1, chunkZ), out moistE) && moistE != null;
                hasAnyNeighborhoodMoisture |= soilMoistureChunks.TryGetValue((chunkX, chunkZ - 1), out moistS) && moistS != null;
                hasAnyNeighborhoodMoisture |= soilMoistureChunks.TryGetValue((chunkX, chunkZ + 1), out moistN) && moistN != null;
                hasAnyNeighborhoodMoisture |= soilMoistureChunks.TryGetValue((chunkX - 1, chunkZ - 1), out moistSW) && moistSW != null;
                hasAnyNeighborhoodMoisture |= soilMoistureChunks.TryGetValue((chunkX + 1, chunkZ - 1), out moistSE) && moistSE != null;
                hasAnyNeighborhoodMoisture |= soilMoistureChunks.TryGetValue((chunkX - 1, chunkZ + 1), out moistNW) && moistNW != null;
                hasAnyNeighborhoodMoisture |= soilMoistureChunks.TryGetValue((chunkX + 1, chunkZ + 1), out moistNE) && moistNE != null;
            }
            byte[]? paddedMoisture = null;
            if (hasAnyNeighborhoodMoisture)
            {
                paddedMoisture = _tsPaddedMoisture ??= new byte[MaxPaddedLength];
                Array.Clear(paddedMoisture, lowerClearPy * padSliceStride, padSliceStride);
                Array.Clear(paddedMoisture, (padY - 1) * padSliceStride, padSliceStride);
            }

            byte[]? snowC = null, snowW = null, snowE = null, snowS = null, snowN = null;
            byte[]? snowSW = null, snowSE = null, snowNW = null, snowNE = null;
            bool hasAnyNeighborhoodSnow = false;
            if (snowSweChunks256 != null && snowSweChunks256.Count > 0)
            {
                hasAnyNeighborhoodSnow |= snowSweChunks256.TryGetValue((chunkX, chunkZ), out snowC) && snowC != null;
                hasAnyNeighborhoodSnow |= snowSweChunks256.TryGetValue((chunkX - 1, chunkZ), out snowW) && snowW != null;
                hasAnyNeighborhoodSnow |= snowSweChunks256.TryGetValue((chunkX + 1, chunkZ), out snowE) && snowE != null;
                hasAnyNeighborhoodSnow |= snowSweChunks256.TryGetValue((chunkX, chunkZ - 1), out snowS) && snowS != null;
                hasAnyNeighborhoodSnow |= snowSweChunks256.TryGetValue((chunkX, chunkZ + 1), out snowN) && snowN != null;
                hasAnyNeighborhoodSnow |= snowSweChunks256.TryGetValue((chunkX - 1, chunkZ - 1), out snowSW) && snowSW != null;
                hasAnyNeighborhoodSnow |= snowSweChunks256.TryGetValue((chunkX + 1, chunkZ - 1), out snowSE) && snowSE != null;
                hasAnyNeighborhoodSnow |= snowSweChunks256.TryGetValue((chunkX - 1, chunkZ + 1), out snowNW) && snowNW != null;
                hasAnyNeighborhoodSnow |= snowSweChunks256.TryGetValue((chunkX + 1, chunkZ + 1), out snowNE) && snowNE != null;
            }

            byte[]? paddedSnowSwe = null;
            byte[]? paddedTopOccluderY = null;
            bool[]? paddedHasSkyMap = null;
            if (hasAnyNeighborhoodSnow)
            {
                paddedSnowSwe = _tsPaddedSnowSwe ??= new byte[padX * padZ];
                paddedTopOccluderY = _tsPaddedTopOccluderY ??= new byte[padX * padZ];
                paddedHasSkyMap = _tsPaddedHasSkyMap ??= new bool[padX * padZ];

                ChunkSkyOcclusionMap256? skyC = null, skyW = null, skyE = null, skyS = null, skyN = null;
                ChunkSkyOcclusionMap256? skySW = null, skySE = null, skyNW = null, skyNE = null;
                if (skyOcclusionMaps != null && skyOcclusionMaps.Count > 0)
                {
                    skyOcclusionMaps.TryGetValue((chunkX, chunkZ), out skyC);
                    skyOcclusionMaps.TryGetValue((chunkX - 1, chunkZ), out skyW);
                    skyOcclusionMaps.TryGetValue((chunkX + 1, chunkZ), out skyE);
                    skyOcclusionMaps.TryGetValue((chunkX, chunkZ - 1), out skyS);
                    skyOcclusionMaps.TryGetValue((chunkX, chunkZ + 1), out skyN);
                    skyOcclusionMaps.TryGetValue((chunkX - 1, chunkZ - 1), out skySW);
                    skyOcclusionMaps.TryGetValue((chunkX + 1, chunkZ - 1), out skySE);
                    skyOcclusionMaps.TryGetValue((chunkX - 1, chunkZ + 1), out skyNW);
                    skyOcclusionMaps.TryGetValue((chunkX + 1, chunkZ + 1), out skyNE);
                }

                for (int pz = 0; pz < padZ; pz++)
                {
                    int lz = pz - 1;
                    for (int px = 0; px < padX; px++)
                    {
                        int lx = px - 1;
                        int colPad = (pz * padX) + px;
                        int cLx = lx & 15;
                        int cLz = lz & 15;
                        int col256 = (cLz << 4) | cLx;

                        byte[]? srcSnow = ResolvePaddedMoistureChunk(
                            lx, lz, snowC, snowW, snowE, snowS, snowN, snowSW, snowSE, snowNW, snowNE);
                        paddedSnowSwe[colPad] = (srcSnow != null && col256 < srcSnow.Length) ? srcSnow[col256] : (byte)0;

                        ChunkSkyOcclusionMap256? srcSky = ResolvePaddedSkyMapChunk(
                            lx, lz, skyC, skyW, skyE, skyS, skyN, skySW, skySE, skyNW, skyNE);
                        if (srcSky != null)
                        {
                            paddedTopOccluderY[colPad] = srcSky.GetMaxOccluderY(cLx, cLz);
                            paddedHasSkyMap[colPad] = true;
                        }
                        else
                        {
                            paddedTopOccluderY[colPad] = 0;
                            paddedHasSkyMap[colPad] = false;
                        }
                    }
                }
            }

            // Kita dis sinirlarinda (chunkW/E/S/N == null) 92m derinligindeki 5 katmanli 3B yeralti kesit duvarini (Y=4m..96m) tam or!
            bool clampUnloadedContinentEdges = false;

            // 1. Komsu Apron Doldurma + Y-Dilimi (0x00 / 0xFF / Shape) Analizi
            for (int py = startPy; py <= endPy; py++)
            {
                int wy = py - 1, yShift = wy << 8, pyBase = py * padSliceStride;
                bool hasSolid = false, allSolid = true, hasShape = false;

                for (int pz = 0; pz < padZ; pz++)
                {
                    int lz = pz - 1, pRow = pyBase + pz * padX;
                    for (int px = 0; px < padX; px++)
                    {
                        int lx = px - 1;
                        uint[]? srcChunk = ResolvePaddedColumnChunk(
                            lx, lz, centerChunk, chunkW, chunkE, chunkS, chunkN, chunkSW, chunkSE, chunkNW, chunkNE,
                            clampUnloadedContinentEdges, out int cLx, out int cLz);
                        int cellIndex = yShift | (cLz << 4) | cLx;
                        uint raw = srcChunk != null ? srcChunk[cellIndex] : 0u;
                        padded[pRow + px] = raw;

                        if (paddedMoisture != null)
                        {
                            byte[]? srcMoist = ResolvePaddedMoistureChunk(
                                lx, lz, moistC, moistW, moistE, moistS, moistN, moistSW, moistSE, moistNW, moistNE);
                            paddedMoisture[pRow + px] = (srcMoist != null && cellIndex < srcMoist.Length) ? srcMoist[cellIndex] : (byte)0;
                        }

                        byte mat = VoxelBitUtility.GetMaterialId(raw);
                        if (mat == 0) { allSolid = false; }
                        else
                        {
                            byte shape = VoxelBitUtility.GetShapeId(raw);
                            if (shape != 0)
                            {
                                hasShape = true; hasSolid = true; allSolid = false;
                                if (paddedTopOccluderY != null && paddedHasSkyMap != null)
                                {
                                    int colPad = (pz * padX) + px;
                                    if (!paddedHasSkyMap[colPad] && wy > paddedTopOccluderY[colPad] && ChunkSkyOcclusionMap256.BlocksSkyOxygenColumn(raw))
                                    {
                                        paddedTopOccluderY[colPad] = (byte)wy;
                                    }
                                }
                            }
                            else if (VoxelBitUtility.GetDensityOrLiquid(raw) >= IsoLevel)
                            {
                                hasSolid = true;
                                if (paddedTopOccluderY != null && paddedHasSkyMap != null)
                                {
                                    int colPad = (pz * padX) + px;
                                    if (!paddedHasSkyMap[colPad] && wy > paddedTopOccluderY[colPad] && ChunkSkyOcclusionMap256.BlocksSkyOxygenColumn(raw))
                                    {
                                        paddedTopOccluderY[colPad] = (byte)wy;
                                    }
                                }
                            }
                            else { allSolid = false; }
                        }
                    }
                }

                sliceHasSolid[py] = hasSolid;
                sliceAllSolid[py] = allSolid;
                sliceHasShape[py] = hasShape;
            }

            // 1B. Face-Solidarity Ic SDF Sabitleme (Mimari Duvar <-> Dogal SDF Arazi V-Hendegi Kusursuz Kapatma)
            BuildEffectiveChannel1SdfGrid(
                padded, channel1Sdf, sliceHasSolid, sliceAllSolid, sliceHasShape,
                padX, padY, padZ, chunkX, chunkZ, chunkWorldOffsetX, chunkWorldOffsetZ, worldMicroPools,
                centerChunk, chunkW, chunkE, chunkS, chunkN, chunkSW, chunkSE, chunkNW, chunkNE, clampUnloadedContinentEdges, startPy);

            // 2. KANAL 1 DUAL HUCRE MERKEZLERI: 17 x (maxY + 1) x 17
            const int dualSizeX = 17, dualSizeZ = 17;
            int dualSizeY = maxY + 1;
            int startDy = Math.Max(0, minY);

            Vector3[] dualVertices = _tsDualVertices ??= new Vector3[MaxDualLength];
            byte[] dualMaterials = _tsDualMaterials ??= new byte[MaxDualLength];
            byte[] dualTemps = _tsDualTemps ??= new byte[MaxDualLength];
            byte[] dualAo = _tsDualAo ??= new byte[MaxDualLength];
            bool[] dualValid = _tsDualValid ??= new bool[MaxDualLength];
            int clearStartDual = Math.Max(0, startDy - 1) * dualSizeZ * dualSizeX;
            int clearEndDual = Math.Min(MaxDualLength, (dualSizeY + 1) * dualSizeZ * dualSizeX);
            if (clearEndDual > clearStartDual)
            {
                Array.Clear(dualValid, clearStartDual, clearEndDual - clearStartDual);
            }

            Span<float> cornerDensities = stackalloc float[8];

            for (int dy = startDy; dy < dualSizeY; dy++)
            {
                if ((!sliceHasSolid[dy] && !sliceHasSolid[dy + 1]) || (sliceAllSolid[dy] && sliceAllSolid[dy + 1])) continue;

                int wCellY = dy - 1;
                for (int dz = 0; dz < dualSizeZ; dz++)
                {
                    int wCellZ = chunkWorldOffsetZ + dz - 1;
                    for (int dx = 0; dx < dualSizeX; dx++)
                    {
                        int wCellX = chunkWorldOffsetX + dx - 1;
                        int insideMask = 0;
                        byte dominantMat = 0, highestPrio = 0, maxDamage = 0, maxMoisture = 0, maxSnowSwe = 0;
                        float densitySum = 0f;

                        for (int c = 0; c < 8; c++)
                        {
                            int ox = c & 1, oz = (c >> 1) & 1, oy = (c >> 2) & 1;
                            int pCornerIdx = ((dy + oy) * padZ + (dz + oz)) * padX + (dx + ox);
                            uint rawSdf = channel1Sdf[pCornerIdx];
                            byte mat = VoxelBitUtility.GetMaterialId(rawSdf);
                            byte dByte = mat == 0 ? (byte)0 : VoxelBitUtility.GetDensityOrLiquid(rawSdf);

                            cornerDensities[c] = dByte;
                            densitySum += dByte;

                            if (dByte >= IsoLevel && mat != 0)
                            {
                                insideMask |= (1 << c);
                                byte dmg = VoxelBitUtility.GetDamageState(rawSdf);
                                if (dmg > maxDamage) maxDamage = dmg;
                                if (paddedMoisture != null)
                                {
                                    byte mByte = paddedMoisture[pCornerIdx];
                                    if (mByte > maxMoisture) maxMoisture = mByte;
                                }
                                if (paddedSnowSwe != null && paddedTopOccluderY != null)
                                {
                                    int colPad = ((dz + oz) * padX) + (dx + ox);
                                    byte sweByte = paddedSnowSwe[colPad];
                                    if (sweByte > maxSnowSwe && (wCellY + oy) == paddedTopOccluderY[colPad])
                                    {
                                        maxSnowSwe = sweByte;
                                    }
                                }
                                byte prio = GetMaterialVisualPriority(mat);
                                if (prio >= highestPrio) { highestPrio = prio; dominantMat = mat; }
                            }
                        }

                        if (insideMask == 0 || insideMask == 0xFF) continue;

                        Vector3 edgeAccum = Vector3.Zero;
                        int edgeCrossings = 0;
                        for (int e = 0; e < 12; e++)
                        {
                            int cA = CubeEdgeCorners[e * 2], cB = CubeEdgeCorners[e * 2 + 1];
                            bool inA = (insideMask & (1 << cA)) != 0, inB = (insideMask & (1 << cB)) != 0;
                            if (inA != inB)
                            {
                                float dA = cornerDensities[cA], dB = cornerDensities[cB], denom = dB - dA;
                                float t = Math.Clamp(MathF.Abs(denom) > 0.001f ? (IsoLevel - dA) / denom : 0.5f, 0.08f, 0.92f);
                                edgeAccum += Vector3.Lerp(GetCornerOffset(cA), GetCornerOffset(cB), t);
                                edgeCrossings++;
                            }
                        }

                        Vector3 localPos = edgeCrossings > 0 ? (edgeAccum / edgeCrossings) : new Vector3(0.5f, 0.5f, 0.5f);
                        Vector3 jitter = ComputeDeterministicFacetJitter(wCellX, wCellY, wCellZ);
                        if (dominantMat == MaterialIdCatalog.FiniteWaterSurface ||
                            dominantMat == MaterialIdCatalog.FiniteLavaSurface ||
                            dominantMat == MaterialIdCatalog.FiniteAcidSurface)
                        {
                            localPos.X = Math.Clamp(localPos.X + jitter.X * 0.25f, 0.14f, 0.86f);
                            localPos.Z = Math.Clamp(localPos.Z + jitter.Z * 0.25f, 0.14f, 0.86f);
                            localPos.Y = Math.Clamp(localPos.Y + jitter.Y * 0.08f, 0.18f, 0.82f);
                        }
                        else
                        {
                            localPos.X = Math.Clamp(localPos.X + jitter.X, 0.08f, 0.92f);
                            localPos.Y = Math.Clamp(localPos.Y + jitter.Y, 0.08f, 0.92f);
                            localPos.Z = Math.Clamp(localPos.Z + jitter.Z, 0.08f, 0.92f);
                        }

                        int dualIdx = (dy * dualSizeZ + dz) * dualSizeX + dx;
                        byte resolvedMat = dominantMat != 0 ? dominantMat : MaterialIdCatalog.Stone;
                        dualVertices[dualIdx] = new Vector3((dx - 1) + Quantize256(localPos.X), (dy - 1) + Quantize256(localPos.Y), (dz - 1) + Quantize256(localPos.Z));
                        dualMaterials[dualIdx] = resolvedMat;
                        byte defaultTemp = ResolveMaterialDefaultTemperature(resolvedMat);
                        if (defaultTemp != 0)
                        {
                            dualTemps[dualIdx] = defaultTemp;
                        }
                        else if (maxSnowSwe > 0)
                        {
                            dualTemps[dualIdx] = EncodeSnowSweToSafeTempByte(maxSnowSwe);
                        }
                        else if (maxMoisture > 0)
                        {
                            dualTemps[dualIdx] = EncodeSoilMoistureTemp(resolvedMat, maxMoisture);
                        }
                        else
                        {
                            dualTemps[dualIdx] = 0;
                        }
                        byte cavityAo8 = (byte)Math.Clamp((int)(255f - Math.Clamp(densitySum / (8f * 127f), 0f, 1f) * 76f), 138, 255);
                        dualAo[dualIdx] = PackAoAndWear(cavityAo8, maxDamage);
                        dualValid[dualIdx] = true;
                    }
                }
            }

            // 3. KANAL 1 TEK-SAHIPLI KENAR UCGENLEMESI (Single-Owner Edge Quad Emission)
            int startPxForXEdges = (chunkW != null || !clampUnloadedContinentEdges) ? (chunkW != null ? 1 : 0) : 1;
            int endPxForXEdges = (chunkE != null || !clampUnloadedContinentEdges) ? 16 : 15;
            int startPzForZEdges = (chunkS != null || !clampUnloadedContinentEdges) ? (chunkS != null ? 1 : 0) : 1;
            int endPzForZEdges = (chunkN != null || !clampUnloadedContinentEdges) ? 16 : 15;

            for (int py = minY + 1; py <= maxY; py++)
            {
                if (!sliceHasSolid[py] || sliceAllSolid[py]) continue;
                int wy = py - 1;

                for (int pz = 1; pz <= 16; pz++)
                {
                    int wz = chunkWorldOffsetZ + pz - 1;
                    for (int px = startPxForXEdges; px <= endPxForXEdges; px++)
                    {
                        bool c0 = IsChannel1Solid(channel1Sdf, padX, padZ, px, py, pz), c1 = IsChannel1Solid(channel1Sdf, padX, padZ, px + 1, py, pz);
                        if (c0 != c1)
                        {
                            int d0 = ((py - 1) * dualSizeZ + (pz - 1)) * dualSizeX + px, d1 = (py * dualSizeZ + (pz - 1)) * dualSizeX + px;
                            int d2 = (py * dualSizeZ + pz) * dualSizeX + px, d3 = ((py - 1) * dualSizeZ + pz) * dualSizeX + px;
                            EmitDualQuadAsFacetedTriangles(dualVertices, dualMaterials, dualTemps, dualAo, dualValid, d0, d1, d2, d3, !c0, HashCoord(chunkWorldOffsetX + px - 1, wy, wz, 1u), outTriangles);
                        }
                    }
                }

                for (int pz = startPzForZEdges; pz <= endPzForZEdges; pz++)
                {
                    int wz = chunkWorldOffsetZ + pz - 1;
                    for (int px = 1; px <= 16; px++)
                    {
                        bool c0 = IsChannel1Solid(channel1Sdf, padX, padZ, px, py, pz), c1 = IsChannel1Solid(channel1Sdf, padX, padZ, px, py, pz + 1);
                        if (c0 != c1)
                        {
                            int d0 = ((py - 1) * dualSizeZ + pz) * dualSizeX + (px - 1), d1 = ((py - 1) * dualSizeZ + pz) * dualSizeX + px;
                            int d2 = (py * dualSizeZ + pz) * dualSizeX + px, d3 = (py * dualSizeZ + pz) * dualSizeX + (px - 1);
                            EmitDualQuadAsFacetedTriangles(dualVertices, dualMaterials, dualTemps, dualAo, dualValid, d0, d1, d2, d3, !c0, HashCoord(chunkWorldOffsetX + px - 1, wy, wz, 3u), outTriangles);
                        }
                    }
                }
            }

            int startYEdgePy = minY == 0 ? 0 : minY + 1;
            int endYEdgePy = maxY;
            for (int py = startYEdgePy; py <= endYEdgePy; py++)
            {
                if ((!sliceHasSolid[py] && !sliceHasSolid[py + 1]) || (sliceAllSolid[py] && sliceAllSolid[py + 1])) continue;
                int wy = py - 1;
                for (int pz = 1; pz <= 16; pz++)
                {
                    int wz = chunkWorldOffsetZ + pz - 1;
                    for (int px = 1; px <= 16; px++)
                    {
                        bool c0 = IsChannel1Solid(channel1Sdf, padX, padZ, px, py, pz), c1 = IsChannel1Solid(channel1Sdf, padX, padZ, px, py + 1, pz);
                        if (c0 != c1)
                        {
                            int d0 = (py * dualSizeZ + (pz - 1)) * dualSizeX + (px - 1), d1 = (py * dualSizeZ + pz) * dualSizeX + (px - 1);
                            int d2 = (py * dualSizeZ + pz) * dualSizeX + px, d3 = (py * dualSizeZ + (pz - 1)) * dualSizeX + px;
                            EmitDualQuadAsFacetedTriangles(dualVertices, dualMaterials, dualTemps, dualAo, dualValid, d0, d1, d2, d3, !c0, HashCoord(chunkWorldOffsetX + px - 1, wy, wz, 2u), outTriangles);
                        }
                    }
                }
            }

            // 4. KANAL 2A (ShapeID == 63 Mikro-Voksel) & KANAL 2B (ShapeID == 1..62 Mimari Sekiller)
            for (int ly = minY; ly < maxY; ly++)
            {
                int py = ly + 1;
                if (!sliceHasShape[py]) continue;
                int subY = ly >> 4;
                MicroVoxelPool4096? subPool = (centerMicroPools != null && subY < centerMicroPools.Length) ? centerMicroPools[subY] : null;

                for (int lz = 0; lz < 16; lz++)
                {
                    int pz = lz + 1;
                    for (int lx = 0; lx < 16; lx++)
                    {
                        int px = lx + 1;
                        uint raw = padded[(py * padZ + pz) * padX + px];
                        byte matId = VoxelBitUtility.GetMaterialId(raw), shapeId = VoxelBitUtility.GetShapeId(raw);
                        if (matId == 0 || shapeId == 0) continue;

                        uint belowRaw = padded[((py - 1) * padZ + pz) * padX + px];
                        bool restsOnNaturalSdf = VoxelBitUtility.GetMaterialId(belowRaw) != 0 &&
                                                 VoxelBitUtility.GetShapeId(belowRaw) == 0 &&
                                                 VoxelBitUtility.GetDensityOrLiquid(belowRaw) >= IsoLevel;

                        byte occludedMask = ComputeArchitecturalNeighborMask(padded, padX, padZ, px, py, pz, chunkWorldOffsetX, chunkWorldOffsetZ, worldMicroPools);
                        byte dmg = VoxelBitUtility.GetDamageState(raw);

                        if (shapeId == VoxelBitUtility.ChiseledMicroVoxelShapeId)
                        {
                            ushort slot12 = VoxelBitUtility.GetMicroPoolIndex(raw);
                            ulong mask64 = (subPool != null && subPool.IsAllocated)
                                ? subPool.GetMask(slot12)
                                : ((matId == MaterialIdCatalog.LooseRubble || slot12 >= 32)
                                    ? BuildProceduralFractureShardMask64((byte)(slot12 & 0xFFu))
                                    : BuildProceduralButtressMask64((byte)(slot12 & 0x1Fu)));
                            if (mask64 != 0UL)
                            {
                                byte packedAo = PackAoAndWear((byte)Math.Clamp(245 - dmg * 8, 145, 250), dmg);
                                EmitMicroVoxel4x4x4FromMask(new Vector3(lx, ly, lz), matId, mask64, packedAo, occludedMask, outTriangles);
                            }
                            continue;
                        }

                        int triStartIdx = outTriangles.Count;
                        byte rotState = VoxelBitUtility.GetRotationState(raw);
                        byte effectiveOccludedMask = ArchitecturalShapeCatalog.IsSculpted3DKitShape(shapeId)
                            ? (byte)(occludedMask | ComputeKitCourseAdjacencyMask(padded, padX, padZ, px, py, pz, shapeId, rotState))
                            : occludedMask;
                        EmitArchitecturalShape(
                            new Vector3(lx, ly, lz), matId, shapeId, rotState, dmg,
                            outTriangles,
                            extendFoundationSkirt: restsOnNaturalSdf,
                            occludedFaceMask: effectiveOccludedMask,
                            distantExteriorOnly: distantExteriorOnly);

                        if (paddedSnowSwe != null && paddedTopOccluderY != null && ResolveMaterialDefaultTemperature(matId) == 0)
                        {
                            int colPad = (pz * padX) + px;
                            byte swe = paddedSnowSwe[colPad];
                            if (swe > 0 && ly == paddedTopOccluderY[colPad])
                            {
                                byte snowTemp = EncodeSnowSweToSafeTempByte(swe);
                                for (int ti = triStartIdx; ti < outTriangles.Count; ti++)
                                {
                                    FacetedVoxelTriangle tri = outTriangles[ti];
                                    if (tri.Temperature == 0)
                                    {
                                        tri.Temperature = snowTemp;
                                        outTriangles[ti] = tri;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint[]? ResolvePaddedColumnChunk(
            int lx, int lz, uint[] centerChunk,
            uint[]? chunkW, uint[]? chunkE, uint[]? chunkS, uint[]? chunkN,
            uint[]? chunkSW, uint[]? chunkSE, uint[]? chunkNW, uint[]? chunkNE,
            bool clampUnloadedContinentEdges, out int outLx, out int outLz)
        {
            if ((uint)lx < 16u && (uint)lz < 16u)
            {
                outLx = lx; outLz = lz;
                return centerChunk;
            }
            uint[]? target = null;
            outLx = lx & 15;
            outLz = lz & 15;
            if (lx < 0)
            {
                target = lz < 0 ? chunkSW : (lz >= 16 ? chunkNW : chunkW);
            }
            else if (lx >= 16)
            {
                target = lz < 0 ? chunkSE : (lz >= 16 ? chunkNE : chunkE);
            }
            else
            {
                target = lz < 0 ? chunkS : chunkN;
            }
            if (target != null) return target;
            if (clampUnloadedContinentEdges)
            {
                outLx = Math.Clamp(lx, 0, 15);
                outLz = Math.Clamp(lz, 0, 15);
                return centerChunk;
            }
            return null;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte[]? ResolvePaddedMoistureChunk(
            int lx, int lz, byte[]? moistC,
            byte[]? moistW, byte[]? moistE, byte[]? moistS, byte[]? moistN,
            byte[]? moistSW, byte[]? moistSE, byte[]? moistNW, byte[]? moistNE)
        {
            if ((uint)lx < 16u && (uint)lz < 16u) return moistC;
            if (lx < 0) return lz < 0 ? moistSW : (lz >= 16 ? moistNW : moistW);
            if (lx >= 16) return lz < 0 ? moistSE : (lz >= 16 ? moistNE : moistE);
            return lz < 0 ? moistS : moistN;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ChunkSkyOcclusionMap256? ResolvePaddedSkyMapChunk(
            int lx, int lz, ChunkSkyOcclusionMap256? skyC,
            ChunkSkyOcclusionMap256? skyW, ChunkSkyOcclusionMap256? skyE, ChunkSkyOcclusionMap256? skyS, ChunkSkyOcclusionMap256? skyN,
            ChunkSkyOcclusionMap256? skySW, ChunkSkyOcclusionMap256? skySE, ChunkSkyOcclusionMap256? skyNW, ChunkSkyOcclusionMap256? skyNE)
        {
            if ((uint)lx < 16u && (uint)lz < 16u) return skyC;
            if (lx < 0) return lz < 0 ? skySW : (lz >= 16 ? skyNW : skyW);
            if (lx >= 16) return lz < 0 ? skySE : (lz >= 16 ? skyNE : skyE);
            return lz < 0 ? skyS : skyN;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte EncodeSoilMoistureTemp(byte matId, byte moisture)
        {
            if (moisture == 0) return 0;
            bool wettable = matId == MaterialIdCatalog.Dirt ||
                            matId == MaterialIdCatalog.Grass ||
                            matId == MaterialIdCatalog.Sand ||
                            matId == MaterialIdCatalog.Gravel ||
                            matId == MaterialIdCatalog.LooseRubble ||
                            matId == MaterialIdCatalog.Clay;
            if (!wettable) return 0;
            return (byte)Math.Clamp((moisture * 120 + 127) / 255, 1, 120);
        }

        public static void GenerateSeamlessHybridChunkMesh(
            int chunkX, int chunkZ, int maxY,
            IReadOnlyDictionary<(int cx, int cz), uint[]> worldChunks,
            List<FacetedVoxelTriangle> outTriangles,
            int minY = 0,
            IReadOnlyDictionary<(int cx, int cz), byte[]>? soilMoistureChunks = null,
            IReadOnlyDictionary<(int cx, int cz), byte[]>? snowSweChunks256 = null,
            IReadOnlyDictionary<(int cx, int cz), ChunkSkyOcclusionMap256>? skyOcclusionMaps = null)
            => GenerateSeamlessHybridChunkMesh(chunkX, chunkZ, maxY, worldChunks, outTriangles, worldMicroPools: null, minY: minY, soilMoistureChunks: soilMoistureChunks, snowSweChunks256: snowSweChunks256, skyOcclusionMaps: skyOcclusionMaps);

        public static void GenerateHybridChunkMesh(
            ReadOnlySpan<uint> chunkVoxels65536, int maxY, int chunkWorldOffsetX, int chunkWorldOffsetZ, List<FacetedVoxelTriangle> outTriangles)
        {
            uint[] copy = new uint[Math.Max(65536, chunkVoxels65536.Length)];
            chunkVoxels65536.CopyTo(copy);
            int cx = FloorDiv16(chunkWorldOffsetX), cz = FloorDiv16(chunkWorldOffsetZ);
            var singleDict = new Dictionary<(int cx, int cz), uint[]>(1) { [(cx, cz)] = copy };
            GenerateSeamlessHybridChunkMesh(cx, cz, maxY, singleDict, outTriangles, worldMicroPools: null);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte PackAoAndWear(byte ao8Bit, byte wear4Bit) => (byte)(((uint)(ao8Bit >> 4) << 4) | ((uint)wear4Bit & 0x0Fu));

        private static void BuildEffectiveChannel1SdfGrid(
            uint[] paddedRaw, uint[] outChannel1Sdf, bool[] sliceHasSolid, bool[] sliceAllSolid, bool[] sliceHasShape,
            int padX, int padY, int padZ, int centerCx, int centerCz, int chunkWorldOffsetX, int chunkWorldOffsetZ,
            IReadOnlyDictionary<(int cx, int cz), MicroVoxelPool4096?[]>? worldMicroPools,
            uint[] centerChunk,
            uint[]? chunkW, uint[]? chunkE, uint[]? chunkS, uint[]? chunkN,
            uint[]? chunkSW, uint[]? chunkSE, uint[]? chunkNW, uint[]? chunkNE,
            bool clampUnloadedContinentEdges,
            int startPy = 1)
        {
            ReadOnlySpan<int> ndx = stackalloc int[6] { 1, -1, 0, 0, 0, 0 };
            ReadOnlySpan<int> ndy = stackalloc int[6] { 0, 0, 1, -1, 0, 0 };
            ReadOnlySpan<int> ndz = stackalloc int[6] { 0, 0, 0, 0, 1, -1 };
            int sliceStride = padX * padZ;
            int chunkMaxCapacityY = Math.Max(2, centerChunk.Length >> 8);

            for (int py = startPy; py < padY - 1; py++)
            {
                int sliceOffset = py * sliceStride;
                if (!sliceHasShape[py]) { Array.Copy(paddedRaw, sliceOffset, outChannel1Sdf, sliceOffset, sliceStride); continue; }

                bool anySolidAfterPin = false, allSolidAfterPin = true;
                for (int pz = 0; pz < padZ; pz++)
                {
                    for (int px = 0; px < padX; px++)
                    {
                        int pIdx = sliceOffset + pz * padX + px;
                        uint raw = paddedRaw[pIdx];
                        byte mat = VoxelBitUtility.GetMaterialId(raw);
                        if (mat == 0) { outChannel1Sdf[pIdx] = 0u; allSolidAfterPin = false; continue; }

                        byte shape = VoxelBitUtility.GetShapeId(raw);
                        if (shape == 0)
                        {
                            outChannel1Sdf[pIdx] = raw;
                            if (VoxelBitUtility.GetDensityOrLiquid(raw) >= IsoLevel) anySolidAfterPin = true;
                            else allSolidAfterPin = false;
                            continue;
                        }

                        byte ownFaces = ResolvePaddedCellFaceCoverageMask(raw, px, py, pz, centerCx, centerCz, chunkWorldOffsetX, chunkWorldOffsetZ, worldMicroPools);
                        byte bestNeighborMat = 0, bestNeighborPrio = 0, maxNeighborDensity = 0;

                        for (int dir = 0; dir < 6; dir++)
                        {
                            int qx = px + ndx[dir], qy = py + ndy[dir], qz = pz + ndz[dir];
                            if ((uint)qy >= (uint)padY) continue;
                            if (((ownFaces & (1 << dir)) == 0) && dir != 3) continue;

                            uint nRaw;
                            if ((uint)qx < (uint)padX && (uint)qz < (uint)padZ)
                            {
                                nRaw = paddedRaw[(qy * padZ + qz) * padX + qx];
                            }
                            else
                            {
                                int wy = qy - 1;
                                if ((uint)wy >= (uint)chunkMaxCapacityY) continue;
                                uint[]? srcChunk = ResolvePaddedColumnChunk(
                                    qx - 1, qz - 1, centerChunk, chunkW, chunkE, chunkS, chunkN, chunkSW, chunkSE, chunkNW, chunkNE,
                                    clampUnloadedContinentEdges, out int cLx, out int cLz);
                                nRaw = srcChunk != null ? srcChunk[(wy << 8) | (cLz << 4) | cLx] : 0u;
                            }

                            byte nMat = VoxelBitUtility.GetMaterialId(nRaw);
                            if (nMat == 0 || VoxelBitUtility.GetShapeId(nRaw) != 0) continue;

                            byte nDens = VoxelBitUtility.GetDensityOrLiquid(nRaw);
                            if (nDens >= IsoLevel)
                            {
                                if (nDens > maxNeighborDensity) maxNeighborDensity = nDens;
                                byte prio = GetMaterialVisualPriority(nMat);
                                if (prio >= bestNeighborPrio) { bestNeighborPrio = prio; bestNeighborMat = nMat; }
                            }
                        }

                        if (bestNeighborMat != 0)
                        {
                            byte pinnedDensity = Math.Max(maxNeighborDensity, StratocraftConstants.SdfConfinedSolidLevel);
                            outChannel1Sdf[pIdx] = VoxelBitUtility.PackStandard(bestNeighborMat, pinnedDensity, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                            anySolidAfterPin = true;
                        }
                        else { outChannel1Sdf[pIdx] = 0u; allSolidAfterPin = false; }
                    }
                }
                sliceHasSolid[py] = anySolidAfterPin;
                sliceAllSolid[py] = allSolidAfterPin;
            }
        }

        private static byte ResolvePaddedCellFaceCoverageMask(
            uint raw, int px, int py, int pz, int centerCx, int centerCz, int chunkWorldOffsetX, int chunkWorldOffsetZ,
            IReadOnlyDictionary<(int cx, int cz), MicroVoxelPool4096?[]>? worldMicroPools)
        {
            byte mat = VoxelBitUtility.GetMaterialId(raw);
            if (mat == 0) return 0;
            byte shape = VoxelBitUtility.GetShapeId(raw);
            if (shape == 0) return 0;

            if (shape == VoxelBitUtility.ChiseledMicroVoxelShapeId)
            {
                if (worldMicroPools == null) return 0;
                int wy = py - 1;
                if ((uint)wy >= 256u) return 0;
                int wx = chunkWorldOffsetX + px - 1, wz = chunkWorldOffsetZ + pz - 1;
                int ncx = (px >= 1 && px <= 16) ? centerCx : FloorDiv16(wx), ncz = (pz >= 1 && pz <= 16) ? centerCz : FloorDiv16(wz);
                if (!worldMicroPools.TryGetValue((ncx, ncz), out MicroVoxelPool4096?[]? pools) || pools == null) return 0;
                MicroVoxelPool4096? subPool = pools[wy >> 4];
                if (subPool == null || !subPool.IsAllocated) return 0;
                return ArchitecturalShapeCatalog.GetMicroVoxelFullFaceMask(subPool.GetMask(VoxelBitUtility.GetMicroPoolIndex(raw)));
            }
            return ArchitecturalShapeCatalog.GetFullFaceMask(shape, VoxelBitUtility.GetRotationState(raw));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)] private static int FloorDiv16(int v) => v >= 0 ? (v >> 4) : -(((-v) + 15) >> 4);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] private static float Quantize256(float value) => MathF.Round(value * 256f) * (1f / 256f);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsChannel1Solid(uint[] channel1Sdf, int padX, int padZ, int px, int py, int pz)
        {
            uint raw = channel1Sdf[(py * padZ + pz) * padX + px];
            return VoxelBitUtility.GetMaterialId(raw) != 0 && VoxelBitUtility.GetDensityOrLiquid(raw) >= IsoLevel;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte ComputeArchitecturalNeighborMask(
            uint[] padded, int padX, int padZ, int px, int py, int pz, int chunkWorldOffsetX, int chunkWorldOffsetZ,
            IReadOnlyDictionary<(int cx, int cz), MicroVoxelPool4096?[]>? worldMicroPools)
        {
            int centerCx = FloorDiv16(chunkWorldOffsetX), centerCz = FloorDiv16(chunkWorldOffsetZ);
            byte mask = 0;
            if ((ResolvePaddedCellFaceCoverageMask(padded[(py * padZ + pz) * padX + (px + 1)], px + 1, py, pz, centerCx, centerCz, chunkWorldOffsetX, chunkWorldOffsetZ, worldMicroPools) & ArchitecturalShapeCatalog.FaceNegX) != 0) mask |= ArchitecturalShapeCatalog.FacePosX;
            if ((ResolvePaddedCellFaceCoverageMask(padded[(py * padZ + pz) * padX + (px - 1)], px - 1, py, pz, centerCx, centerCz, chunkWorldOffsetX, chunkWorldOffsetZ, worldMicroPools) & ArchitecturalShapeCatalog.FacePosX) != 0) mask |= ArchitecturalShapeCatalog.FaceNegX;
            if ((ResolvePaddedCellFaceCoverageMask(padded[((py + 1) * padZ + pz) * padX + px], px, py + 1, pz, centerCx, centerCz, chunkWorldOffsetX, chunkWorldOffsetZ, worldMicroPools) & ArchitecturalShapeCatalog.FaceNegY) != 0) mask |= ArchitecturalShapeCatalog.FacePosY;
            if ((ResolvePaddedCellFaceCoverageMask(padded[((py - 1) * padZ + pz) * padX + px], px, py - 1, pz, centerCx, centerCz, chunkWorldOffsetX, chunkWorldOffsetZ, worldMicroPools) & ArchitecturalShapeCatalog.FacePosY) != 0) mask |= ArchitecturalShapeCatalog.FaceNegY;
            if ((ResolvePaddedCellFaceCoverageMask(padded[(py * padZ + (pz + 1)) * padX + px], px, py, pz + 1, centerCx, centerCz, chunkWorldOffsetX, chunkWorldOffsetZ, worldMicroPools) & ArchitecturalShapeCatalog.FaceNegZ) != 0) mask |= ArchitecturalShapeCatalog.FacePosZ;
            if ((ResolvePaddedCellFaceCoverageMask(padded[(py * padZ + (pz - 1)) * padX + px], px, py, pz - 1, centerCx, centerCz, chunkWorldOffsetX, chunkWorldOffsetZ, worldMicroPools) & ArchitecturalShapeCatalog.FacePosZ) != 0) mask |= ArchitecturalShapeCatalog.FaceNegZ;
            return mask;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsKitVerticalCourseNeighbor(byte selfShape, byte nShape)
        {
            if (nShape == ArchitecturalShapeCatalog.FullMasonryCube) return true;
            if (selfShape == nShape && selfShape is ArchitecturalShapeCatalog.KitChimneyFlue or
                ArchitecturalShapeCatalog.KitClassicalColumnShaft or
                ArchitecturalShapeCatalog.KitTimberPostCorner or
                ArchitecturalShapeCatalog.KitAshlarQuoinBlock or
                ArchitecturalShapeCatalog.KitNotchedLogCorner or
                ArchitecturalShapeCatalog.KitDoorFrameJamb)
            {
                return true;
            }
            if ((selfShape is >= 21 and <= 30 or ArchitecturalShapeCatalog.KitDoorFrameJamb or ArchitecturalShapeCatalog.KitShutteredWindow or ArchitecturalShapeCatalog.KitArchedStoneWindow) &&
                (nShape is >= 21 and <= 30 or ArchitecturalShapeCatalog.KitDoorFrameJamb))
            {
                return true;
            }
            if ((selfShape is ArchitecturalShapeCatalog.KitClassicalColumnBase or ArchitecturalShapeCatalog.KitClassicalColumnShaft or ArchitecturalShapeCatalog.KitClassicalColumnCap) &&
                (nShape is ArchitecturalShapeCatalog.KitClassicalColumnBase or ArchitecturalShapeCatalog.KitClassicalColumnShaft or ArchitecturalShapeCatalog.KitClassicalColumnCap))
            {
                return true;
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsKitTangentHorizontalNeighbor(byte selfShape, byte nShape)
        {
            if (nShape == ArchitecturalShapeCatalog.FullMasonryCube) return true;
            if (selfShape is >= 21 and <= 30 or ArchitecturalShapeCatalog.KitDoorFrameJamb or ArchitecturalShapeCatalog.KitShutteredWindow or ArchitecturalShapeCatalog.KitArchedStoneWindow)
            {
                return nShape is >= 21 and <= 30 or ArchitecturalShapeCatalog.KitDoorFrameJamb;
            }
            if (selfShape is >= 34 and <= 37)
            {
                return nShape is >= 34 and <= 38;
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte ComputeKitCourseAdjacencyMask(
            uint[] padded, int padX, int padZ, int px, int py, int pz, byte shapeId, byte rotState)
        {
            byte mask = 0;
            uint upRaw = padded[((py + 1) * padZ + pz) * padX + px];
            if (VoxelBitUtility.GetMaterialId(upRaw) != 0 && IsKitVerticalCourseNeighbor(shapeId, VoxelBitUtility.GetShapeId(upRaw)))
            {
                mask |= ArchitecturalShapeCatalog.FacePosY;
            }

            uint dnRaw = padded[((py - 1) * padZ + pz) * padX + px];
            if (VoxelBitUtility.GetMaterialId(dnRaw) != 0 && IsKitVerticalCourseNeighbor(shapeId, VoxelBitUtility.GetShapeId(dnRaw)))
            {
                mask |= ArchitecturalShapeCatalog.FaceNegY;
            }

            // Yalnizca duvar/catinin uzandigi teget eksendeki (yaw 0/2 -> X, yaw 1/3 -> Z) yan komsulari birlestir!
            int yaw = rotState & 3;
            if ((yaw & 1) == 0)
            {
                uint eRaw = padded[(py * padZ + pz) * padX + (px + 1)];
                if (VoxelBitUtility.GetMaterialId(eRaw) != 0 && IsKitTangentHorizontalNeighbor(shapeId, VoxelBitUtility.GetShapeId(eRaw)))
                {
                    mask |= ArchitecturalShapeCatalog.FacePosX;
                }
                uint wRaw = padded[(py * padZ + pz) * padX + (px - 1)];
                if (VoxelBitUtility.GetMaterialId(wRaw) != 0 && IsKitTangentHorizontalNeighbor(shapeId, VoxelBitUtility.GetShapeId(wRaw)))
                {
                    mask |= ArchitecturalShapeCatalog.FaceNegX;
                }
            }
            else
            {
                uint nRaw = padded[(py * padZ + (pz + 1)) * padX + px];
                if (VoxelBitUtility.GetMaterialId(nRaw) != 0 && IsKitTangentHorizontalNeighbor(shapeId, VoxelBitUtility.GetShapeId(nRaw)))
                {
                    mask |= ArchitecturalShapeCatalog.FacePosZ;
                }
                uint sRaw = padded[(py * padZ + (pz - 1)) * padX + px];
                if (VoxelBitUtility.GetMaterialId(sRaw) != 0 && IsKitTangentHorizontalNeighbor(shapeId, VoxelBitUtility.GetShapeId(sRaw)))
                {
                    mask |= ArchitecturalShapeCatalog.FaceNegZ;
                }
            }

            return mask;
        }

        private static void EmitDualQuadAsFacetedTriangles(
            Vector3[] dualVertices, byte[] dualMaterials, byte[] dualTemps, byte[] dualAo, bool[] dualValid,
            int i0, int i1, int i2, int i3, bool flipWinding, uint seedHash, List<FacetedVoxelTriangle> outTriangles)
        {
            bool val0 = dualValid[i0], val1 = dualValid[i1], val2 = dualValid[i2], val3 = dualValid[i3];
            if (!val0 || !val1 || !val2 || !val3)
            {
                // Su Gecirmez (Watertight) Sinir Kuad Emniyeti:
                // Eger 4 dual koseden 3'u gecerliyse kuadi tamamen dusurup yerin altini gostermek yerine
                // eksik 4. koseyi diger 3 koseden paralelkenar/orta-nokta tamamlamasiyla kapat!
                int validCount = (val0 ? 1 : 0) + (val1 ? 1 : 0) + (val2 ? 1 : 0) + (val3 ? 1 : 0);
                if (validCount < 3) return;

                if (!val0)
                {
                    dualVertices[i0] = dualVertices[i1] + dualVertices[i3] - dualVertices[i2];
                    dualMaterials[i0] = SelectDominantMaterial(dualMaterials[i1], dualMaterials[i2], dualMaterials[i3]);
                    byte neighTemp = Math.Max(dualTemps[i1], Math.Max(dualTemps[i2], dualTemps[i3]));
                    dualTemps[i0] = ResolveQuadVertexTemperature(dualMaterials[i0], neighTemp);
                    dualAo[i0] = dualAo[i1];
                }
                else if (!val1)
                {
                    dualVertices[i1] = dualVertices[i0] + dualVertices[i2] - dualVertices[i3];
                    dualMaterials[i1] = SelectDominantMaterial(dualMaterials[i0], dualMaterials[i2], dualMaterials[i3]);
                    byte neighTemp = Math.Max(dualTemps[i0], Math.Max(dualTemps[i2], dualTemps[i3]));
                    dualTemps[i1] = ResolveQuadVertexTemperature(dualMaterials[i1], neighTemp);
                    dualAo[i1] = dualAo[i0];
                }
                else if (!val2)
                {
                    dualVertices[i2] = dualVertices[i1] + dualVertices[i3] - dualVertices[i0];
                    dualMaterials[i2] = SelectDominantMaterial(dualMaterials[i0], dualMaterials[i1], dualMaterials[i3]);
                    byte neighTemp = Math.Max(dualTemps[i0], Math.Max(dualTemps[i1], dualTemps[i3]));
                    dualTemps[i2] = ResolveQuadVertexTemperature(dualMaterials[i2], neighTemp);
                    dualAo[i2] = dualAo[i1];
                }
                else
                {
                    dualVertices[i3] = dualVertices[i0] + dualVertices[i2] - dualVertices[i1];
                    dualMaterials[i3] = SelectDominantMaterial(dualMaterials[i0], dualMaterials[i1], dualMaterials[i2]);
                    byte neighTemp = Math.Max(dualTemps[i0], Math.Max(dualTemps[i1], dualTemps[i2]));
                    dualTemps[i3] = ResolveQuadVertexTemperature(dualMaterials[i3], neighTemp);
                    dualAo[i3] = dualAo[i0];
                }
            }
            Vector3 v0 = dualVertices[i0], v1 = dualVertices[i1], v2 = dualVertices[i2], v3 = dualVertices[i3];
            byte matA = SelectDominantMaterial(dualMaterials[i0], dualMaterials[i1], dualMaterials[i2]);
            byte matB = SelectDominantMaterial(dualMaterials[i0], dualMaterials[i2], dualMaterials[i3]);
            byte quadMaxTemp = Math.Max(Math.Max(dualTemps[i0], dualTemps[i1]), Math.Max(dualTemps[i2], dualTemps[i3]));
            byte tempA = ResolveQuadVertexTemperature(matA, quadMaxTemp), tempB = ResolveQuadVertexTemperature(matB, quadMaxTemp);
            byte aoA = AveragePackedAoWear(dualAo[i0], dualAo[i1], dualAo[i2]), aoB = AveragePackedAoWear(dualAo[i0], dualAo[i2], dualAo[i3]);
            byte shadeA = (byte)Math.Clamp(120 + (int)(seedHash & 0x7Fu) - 36, 72, 245);
            byte shadeB = (byte)Math.Clamp(shadeA + ((int)((seedHash >> 7) & 0x0Fu) - 8), 72, 245);

            bool shorterDiag02 = Vector3.DistanceSquared(v0, v2) <= Vector3.DistanceSquared(v1, v3);
            if ((IsReliefOreOrCrystalMaterial(matA) || IsReliefOreOrCrystalMaterial(matB)) &&
                TryEmitOreNuggetReliefPyramid(
                    v0, v1, v2, v3, shorterDiag02, flipWinding, seedHash,
                    matA, matB, quadMaxTemp,
                    dualAo[i0], dualAo[i1], dualAo[i2], dualAo[i3],
                    outTriangles))
            {
                return;
            }

            if (shorterDiag02)
            {
                if (!flipWinding) { AddFacetedTriangleWithTemp(v0, v1, v2, matA, tempA, shadeA, aoA, outTriangles); AddFacetedTriangleWithTemp(v0, v2, v3, matB, tempB, shadeB, aoB, outTriangles); }
                else { AddFacetedTriangleWithTemp(v0, v2, v1, matA, tempA, shadeA, aoA, outTriangles); AddFacetedTriangleWithTemp(v0, v3, v2, matB, tempB, shadeB, aoB, outTriangles); }
            }
            else
            {
                if (!flipWinding) { AddFacetedTriangleWithTemp(v1, v2, v3, matA, tempA, shadeA, aoA, outTriangles); AddFacetedTriangleWithTemp(v1, v3, v0, matB, tempB, shadeB, aoB, outTriangles); }
                else { AddFacetedTriangleWithTemp(v1, v3, v2, matA, tempA, shadeA, aoA, outTriangles); AddFacetedTriangleWithTemp(v1, v0, v3, matB, tempB, shadeB, aoB, outTriangles); }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsReliefOreOrCrystalMaterial(byte matId) =>
            (matId >= MaterialIdCatalog.CopperOre && matId <= MaterialIdCatalog.GemVeinEnd) ||
            (matId >= MaterialIdCatalog.SulfurOre && matId <= MaterialIdCatalog.RedDiamondGem);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsCrystalOrGemReliefMaterial(byte matId) =>
            matId == MaterialIdCatalog.AstralOre ||
            (matId >= MaterialIdCatalog.StarCore && matId <= MaterialIdCatalog.GemVeinEnd) ||
            (matId >= MaterialIdCatalog.QuartzGem && matId <= MaterialIdCatalog.RedDiamondGem);

        private static bool TryEmitOreNuggetReliefPyramid(
            Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3,
            bool shorterDiag02, bool flipWinding, uint seedHash,
            byte matA, byte matB, byte quadMaxTemp,
            byte aoV0, byte aoV1, byte aoV2, byte aoV3,
            List<FacetedVoxelTriangle> outTriangles)
        {
            // Chunk sinir apronundaki kuadlarda (dx=0/16 veya dz=0/16) kose eslesme emniyeti icin duz 2-ucgen koru;
            // dis koseler v0..v3 hicbir kosulda degistirilmez (0.000m watertight manifold).
            float minX = MathF.Min(MathF.Min(v0.X, v1.X), MathF.Min(v2.X, v3.X));
            float maxX = MathF.Max(MathF.Max(v0.X, v1.X), MathF.Max(v2.X, v3.X));
            float minZ = MathF.Min(MathF.Min(v0.Z, v1.Z), MathF.Min(v2.Z, v3.Z));
            float maxZ = MathF.Max(MathF.Max(v0.Z, v1.Z), MathF.Max(v2.Z, v3.Z));
            if (minX < 0.0f || maxX > 15.0f || minZ < 0.0f || maxZ > 15.0f)
            {
                return false;
            }

            const float minEdgeSq = 4e-4f;
            if (Vector3.DistanceSquared(v0, v1) < minEdgeSq ||
                Vector3.DistanceSquared(v1, v2) < minEdgeSq ||
                Vector3.DistanceSquared(v2, v3) < minEdgeSq ||
                Vector3.DistanceSquared(v3, v0) < minEdgeSq)
            {
                return false;
            }

            Vector3 cA = Vector3.Cross(v1 - v0, v2 - v0);
            Vector3 cB = Vector3.Cross(v2 - v0, v3 - v0);
            float area = 0.5f * (MathF.Sqrt(cA.LengthSquared()) + MathF.Sqrt(cB.LengthSquared()));
            if (area <= 0.015f)
            {
                return false;
            }

            Vector3 rawN = flipWinding ? -(cA + cB) : (cA + cB);
            float rawNLenSq = rawN.LengthSquared();
            if (rawNLenSq < 1e-8f)
            {
                return false;
            }

            Vector3 n_q = rawN / MathF.Sqrt(rawNLenSq);
            bool isOreA = IsReliefOreOrCrystalMaterial(matA);
            bool isOreB = IsReliefOreOrCrystalMaterial(matB);
            byte reliefMat = (isOreA && isOreB)
                ? (IsCrystalOrGemReliefMaterial(matA) ? matA : matB)
                : (isOreA ? matA : matB);

            float baseProtrusion = IsCrystalOrGemReliefMaterial(reliefMat) ? 0.145f : 0.105f;
            float hash01 = (seedHash & 0xFFu) * (1.0f / 255.0f);
            float h0 = baseProtrusion * (1.0f + (hash01 * 2.0f - 1.0f) * 0.22f);

            Vector3 c_q = (v0 + v1 + v2 + v3) * 0.25f;
            Vector3 v_apex;
            if (n_q.Y > 0.72f)
            {
                // Yatay zemin yuruyus uyumu: VoxelSurfaceNetsGroundSampler diyagonal orta noktasini baz alip
                // cikintiyi <= 0.042m ile sinirla ki yuruyus yukseklik farki <= 0.05m kalsin.
                float h_eff = MathF.Min(0.042f, h0 * 0.28f);
                Vector3 diagMid = shorterDiag02 ? ((v0 + v2) * 0.5f) : ((v1 + v3) * 0.5f);
                v_apex = diagMid + n_q * h_eff;
            }
            else
            {
                float maxCornerLift = MathF.Max(
                    MathF.Max(Vector3.Dot(v0 - c_q, n_q), Vector3.Dot(v1 - c_q, n_q)),
                    MathF.Max(Vector3.Dot(v2 - c_q, n_q), Vector3.Dot(v3 - c_q, n_q)));
                float h_eff = n_q.Y < -0.55f ? MathF.Min(0.18f, h0 * 1.15f) : h0;
                h_eff = Math.Clamp(h_eff + MathF.Max(0f, maxCornerLift * 0.65f), 0.082f, 0.18f);
                float jitterU = (((seedHash >> 8) & 0xFFu) * (1.0f / 255.0f) - 0.5f) * 0.14f;
                float jitterV = (((seedHash >> 16) & 0xFFu) * (1.0f / 255.0f) - 0.5f) * 0.14f;
                Vector3 rawTangent = (v2 - v0) * jitterU + (v3 - v1) * jitterV;
                Vector3 tangentOffset = rawTangent - n_q * Vector3.Dot(rawTangent, n_q);
                v_apex = c_q + tangentOffset + n_q * h_eff;
            }

            v_apex.X = Math.Clamp(v_apex.X, 0.005f, 14.995f);
            v_apex.Z = Math.Clamp(v_apex.Z, 0.005f, 14.995f);

            // 4 faset ucgeninin hicbirinin dejenere olmadigini garanti et (yarim/3-ucgenli piramit imkansiz!)
            Vector3 t0A = !flipWinding ? v0 : v1, t0B = !flipWinding ? v1 : v0;
            Vector3 t1A = !flipWinding ? v1 : v2, t1B = !flipWinding ? v2 : v1;
            Vector3 t2A = !flipWinding ? v2 : v3, t2B = !flipWinding ? v3 : v2;
            Vector3 t3A = !flipWinding ? v3 : v0, t3B = !flipWinding ? v0 : v3;

            Vector3 cr0 = Vector3.Cross(t0B - t0A, v_apex - t0A);
            Vector3 cr1 = Vector3.Cross(t1B - t1A, v_apex - t1A);
            Vector3 cr2 = Vector3.Cross(t2B - t2A, v_apex - t2A);
            Vector3 cr3 = Vector3.Cross(t3B - t3A, v_apex - t3A);
            float l0 = cr0.LengthSquared(), l1 = cr1.LengthSquared(), l2 = cr2.LengthSquared(), l3 = cr3.LengthSquared();
            if (l0 < 1e-9f || l1 < 1e-9f || l2 < 1e-9f || l3 < 1e-9f)
            {
                return false;
            }

            byte reliefTemp = ResolveQuadVertexTemperature(reliefMat, quadMaxTemp);
            byte ao0 = AveragePackedAoWear(aoV0, aoV1, aoV2);
            byte ao1 = AveragePackedAoWear(aoV1, aoV2, aoV3);
            byte ao2 = AveragePackedAoWear(aoV2, aoV3, aoV0);
            byte ao3 = AveragePackedAoWear(aoV3, aoV0, aoV1);

            int shadeJitter = (int)((seedHash >> 24) & 0x0Fu) - 7;
            int rot = (int)(seedHash & 3u);
            byte s0 = (byte)Math.Clamp(236 + shadeJitter, 90, 250);
            byte s1 = (byte)Math.Clamp(192 + shadeJitter, 90, 250);
            byte s2 = (byte)Math.Clamp(146 + shadeJitter, 84, 245);
            byte s3 = (byte)Math.Clamp(108 + shadeJitter, 78, 240);
            byte f0 = rot switch { 0 => s0, 1 => s1, 2 => s2, _ => s3 };
            byte f1 = rot switch { 0 => s1, 1 => s2, 2 => s3, _ => s0 };
            byte f2 = rot switch { 0 => s2, 1 => s3, 2 => s0, _ => s1 };
            byte f3 = rot switch { 0 => s3, 1 => s0, 2 => s1, _ => s2 };

            outTriangles.Add(new FacetedVoxelTriangle { V0 = t0A, V1 = t0B, V2 = v_apex, Normal = cr0 / MathF.Sqrt(l0), MaterialId = reliefMat, Temperature = reliefTemp, FacetShade = f0, AmbientOcclusion = ao0 });
            outTriangles.Add(new FacetedVoxelTriangle { V0 = t1A, V1 = t1B, V2 = v_apex, Normal = cr1 / MathF.Sqrt(l1), MaterialId = reliefMat, Temperature = reliefTemp, FacetShade = f1, AmbientOcclusion = ao1 });
            outTriangles.Add(new FacetedVoxelTriangle { V0 = t2A, V1 = t2B, V2 = v_apex, Normal = cr2 / MathF.Sqrt(l2), MaterialId = reliefMat, Temperature = reliefTemp, FacetShade = f2, AmbientOcclusion = ao2 });
            outTriangles.Add(new FacetedVoxelTriangle { V0 = t3A, V1 = t3B, V2 = v_apex, Normal = cr3 / MathF.Sqrt(l3), MaterialId = reliefMat, Temperature = reliefTemp, FacetShade = f3, AmbientOcclusion = ao3 });
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte AveragePackedAoWear(byte p0, byte p1, byte p2) => (byte)(((((p0 >> 4) + (p1 >> 4) + (p2 >> 4)) / 3) << 4) | Math.Max(p0 & 0x0F, Math.Max(p1 & 0x0F, p2 & 0x0F)));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void AddFacetedTriangle(Vector3 a, Vector3 b, Vector3 c, byte matId, byte facetShade, byte ao, List<FacetedVoxelTriangle> outTriangles)
            => AddFacetedTriangleWithTemp(a, b, c, matId, ResolveMaterialDefaultTemperature(matId), facetShade, ao, outTriangles);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void AddFacetedTriangleWithTemp(Vector3 a, Vector3 b, Vector3 c, byte matId, byte temperature, byte facetShade, byte ao, List<FacetedVoxelTriangle> outTriangles)
        {
            Vector3 cross = Vector3.Cross(b - a, c - a);
            float lenSq = cross.LengthSquared();
            if (lenSq < 1e-9f) return;
            outTriangles.Add(new FacetedVoxelTriangle { V0 = a, V1 = b, V2 = c, Normal = cross / MathF.Sqrt(lenSq), MaterialId = matId, Temperature = temperature, FacetShade = facetShade, AmbientOcclusion = ao });
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AddFacetedQuad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, byte matId, byte shadeA, byte shadeB, byte ao, List<FacetedVoxelTriangle> outTriangles)
        { AddFacetedTriangle(v0, v1, v2, matId, shadeA, ao, outTriangles); AddFacetedTriangle(v0, v2, v3, matId, shadeB, ao, outTriangles); }

        public static void EmitArchitecturalShape(
            Vector3 cellOrigin, byte matId, byte shapeId, byte rotationState, byte damageState,
            List<FacetedVoxelTriangle> outTriangles,
            bool extendFoundationSkirt = false,
            byte occludedFaceMask = 0,
            bool distantExteriorOnly = false)
        {
            byte baseAo = PackAoAndWear((byte)Math.Clamp(245 - damageState * 8, 145, 250), damageState);
            Vector3 center = cellOrigin + new Vector3(0.5f, 0.5f, 0.5f);
            bool isKit = ArchitecturalShapeCatalog.IsSculpted3DKitShape(shapeId);
            float skirtDrop = (extendFoundationSkirt && (isKit || (rotationState & 0x1F) < 4)) ? 0.24f : 0.0f;

            if (isKit &&
                GlbVoxelKitTemplateBank.TryEmitSculptedKitShape(
                    center, matId, shapeId, rotationState, baseAo, skirtDrop, outTriangles, occludedFaceMask, distantExteriorOnly))
            {
                return;
            }

            switch (shapeId)
            {
                case ArchitecturalShapeCatalog.FullMasonryCube: EmitChamferedMasonryBlock(center, matId, baseAo, skirtDrop, occludedFaceMask, outTriangles); break;
                case ArchitecturalShapeCatalog.OctagonalColumn: EmitOctagonalPillar(center, rotationState, matId, baseAo, skirtDrop, outTriangles); break;
                case ArchitecturalShapeCatalog.Ramp45: EmitSlopedRamp(center, rotationState, -0.50f, 0.50f, matId, baseAo, skirtDrop, outTriangles); break;
                case ArchitecturalShapeCatalog.Ramp22Low: EmitSlopedRamp(center, rotationState, -0.50f, 0.0f, matId, baseAo, skirtDrop, outTriangles); break;
                case ArchitecturalShapeCatalog.Ramp22High: EmitSlopedRamp(center, rotationState, 0.0f, 0.50f, matId, baseAo, skirtDrop, outTriangles); break;
                case ArchitecturalShapeCatalog.ArchVoussoir or ArchitecturalShapeCatalog.GothicArchHalf: EmitArchVoussoir(center, rotationState, matId, baseAo, outTriangles); break;
                case ArchitecturalShapeCatalog.TrapezoidalKeystone: EmitTrapezoidalKeystone(center, rotationState, matId, baseAo, outTriangles); break;
                case ArchitecturalShapeCatalog.BattlementMerlon or ArchitecturalShapeCatalog.ArrowSlitWall or ArchitecturalShapeCatalog.ButtressSupport: EmitBeveledBattlementWall(center, rotationState, matId, baseAo, skirtDrop, outTriangles); break;
                case ArchitecturalShapeCatalog.FacetedCrystalSpire: EmitFacetedCrystalCluster(center, rotationState, matId, baseAo, skirtDrop, outTriangles); break;
                case ArchitecturalShapeCatalog.HalfSlab or ArchitecturalShapeCatalog.TrophyPlinth: EmitTaperedBoxRotated(center, rotationState, 0.50f, 0.50f, 0.50f, 0.50f, -0.50f - skirtDrop, 0.0f, matId, baseAo, 0, outTriangles); break;
                case ArchitecturalShapeCatalog.QuarterBeam or ArchitecturalShapeCatalog.CorniceMolding or ArchitecturalShapeCatalog.GratingFrame: EmitTaperedBoxRotated(center, rotationState, 0.22f, 0.50f, 0.22f, 0.50f, -0.22f, 0.22f, matId, baseAo, 0, outTriangles); break;
                case ArchitecturalShapeCatalog.InnerRoofCorner45: EmitRoofCorner(center, rotationState, true, matId, baseAo, skirtDrop, outTriangles); break;
                case ArchitecturalShapeCatalog.OuterRoofCorner45: EmitRoofCorner(center, rotationState, false, matId, baseAo, skirtDrop, outTriangles); break;
                case ArchitecturalShapeCatalog.StairStep: EmitStairSteps(center, rotationState, matId, baseAo, skirtDrop, outTriangles); break;
                case VoxelBitUtility.ChiseledMicroVoxelShapeId: EmitMicroVoxel4x4x4FromMask(cellOrigin, matId, BuildProceduralButtressMask64(rotationState), baseAo, occludedFaceMask, outTriangles); break;
                default: EmitChamferedMasonryBlock(center, matId, baseAo, skirtDrop, occludedFaceMask, outTriangles); break;
            }
        }

        [ThreadStatic] private static List<FacetedVoxelTriangle>? _tlsProbeShapeTris;

        public static string GetCanonicalCatalogShapeName(byte shapeId) => shapeId switch
        {
            0 => "NaturalSdf",
            ArchitecturalShapeCatalog.FullMasonryCube => "FullMasonryCube",
            ArchitecturalShapeCatalog.OctagonalColumn => "OctagonalColumn",
            ArchitecturalShapeCatalog.Ramp45 => "Ramp45",
            ArchitecturalShapeCatalog.ArchVoussoir => "ArchVoussoir",
            ArchitecturalShapeCatalog.TrapezoidalKeystone => "TrapezoidalKeystone",
            ArchitecturalShapeCatalog.BattlementMerlon => "BattlementMerlon",
            ArchitecturalShapeCatalog.FacetedCrystalSpire => "FacetedCrystalSpire",
            ArchitecturalShapeCatalog.HalfSlab => "HalfSlab",
            ArchitecturalShapeCatalog.QuarterBeam => "QuarterBeam",
            ArchitecturalShapeCatalog.Ramp22Low => "Ramp22Low",
            ArchitecturalShapeCatalog.Ramp22High => "Ramp22High",
            ArchitecturalShapeCatalog.InnerRoofCorner45 => "InnerRoofCorner45",
            ArchitecturalShapeCatalog.OuterRoofCorner45 => "OuterRoofCorner45",
            ArchitecturalShapeCatalog.StairStep => "StairStep",
            ArchitecturalShapeCatalog.ArrowSlitWall => "ArrowSlitWall",
            ArchitecturalShapeCatalog.ButtressSupport => "ButtressSupport",
            ArchitecturalShapeCatalog.CorniceMolding => "CorniceMolding",
            ArchitecturalShapeCatalog.GothicArchHalf => "GothicArchHalf",
            ArchitecturalShapeCatalog.GratingFrame => "GratingFrame",
            ArchitecturalShapeCatalog.TrophyPlinth => "TrophyPlinth",
            VoxelBitUtility.ChiseledMicroVoxelShapeId => "ChiseledMicroVoxel63",
            _ => $"Shape_{shapeId}"
        };

        /// <summary>
        /// Dalga A derin teshis yardimcisi (yalnizca WaveADeepDiagnosticProbe.Enabled iken cagrilir):
        /// Tek bir mimari seklin ters normallerini, acik sinir kenarlarini, FullFaceMask yariklarini ve etek tasmasi riskini olcer.
        /// </summary>
        public static void AuditArchitecturalShapeForProbe(
            byte matId,
            byte shapeId,
            byte rotState,
            bool extendFoundationSkirt,
            byte occludedFaceMask,
            out int emittedTriCount,
            out int invertedNormalCount,
            out int openBoundaryEdgeCount,
            out int degenerateTriCount,
            out byte claimedFullFaceGapMask,
            out bool skirtOutOfBoundsLeak)
        {
            emittedTriCount = 0;
            invertedNormalCount = 0;
            openBoundaryEdgeCount = 0;
            degenerateTriCount = 0;
            claimedFullFaceGapMask = 0;
            skirtOutOfBoundsLeak = false;
            if (shapeId == 0) return;

            var tris = _tlsProbeShapeTris ??= new List<FacetedVoxelTriangle>(128);
            tris.Clear();
            EmitArchitecturalShape(Vector3.Zero, matId, shapeId, rotState, 0, tris, extendFoundationSkirt, occludedFaceMask);
            emittedTriCount = tris.Count;
            if (emittedTriCount == 0) return;

            Vector3 shapeCentroid = Vector3.Zero;
            for (int i = 0; i < emittedTriCount; i++)
            {
                shapeCentroid += (tris[i].V0 + tris[i].V1 + tris[i].V2) * (1f / 3f);
            }
            shapeCentroid /= emittedTriCount;

            Span<float> faceArea = stackalloc float[6];
            var edgeCounts = new Dictionary<(long, long), int>(emittedTriCount * 3);
            var directedEdgeCounts = new Dictionary<(long, long), int>(emittedTriCount * 3);
            double signedVolume6 = 0.0;

            for (int i = 0; i < emittedTriCount; i++)
            {
                var t = tris[i];
                Vector3 e1 = t.V1 - t.V0;
                Vector3 e2 = t.V2 - t.V0;
                Vector3 cr = Vector3.Cross(e1, e2);
                float crLen = cr.Length();
                if (crLen < 1e-4f)
                {
                    degenerateTriCount++;
                    continue;
                }

                Vector3 n = cr / crLen;
                // Sol-elli (Unity LH) koordinat sisteminde Cross(v1-v0, v2-v0) dis normaldir ->
                // Dot(v0 - c, Cross(v1 - c, v2 - c)) > 0 pozitif kapali hacim demektir.
                Vector3 a0 = t.V0 - shapeCentroid;
                Vector3 a1 = t.V1 - shapeCentroid;
                Vector3 a2 = t.V2 - shapeCentroid;
                signedVolume6 += Vector3.Dot(a0, Vector3.Cross(a1, a2));

                if (extendFoundationSkirt && rotState >= 4 && rotState < 24)
                {
                    if (t.V0.Y > 1.005f || t.V1.Y > 1.005f || t.V2.Y > 1.005f ||
                        t.V0.X < -0.005f || t.V0.X > 1.005f || t.V0.Z < -0.005f || t.V0.Z > 1.005f)
                    {
                        skirtOutOfBoundsLeak = true;
                    }
                }

                float area = 0.5f * crLen;
                const float tol = 0.002f;
                if (MathF.Abs(t.V0.X - 1f) < tol && MathF.Abs(t.V1.X - 1f) < tol && MathF.Abs(t.V2.X - 1f) < tol && n.X > 0.9f) faceArea[0] += area;
                if (MathF.Abs(t.V0.X) < tol && MathF.Abs(t.V1.X) < tol && MathF.Abs(t.V2.X) < tol && n.X < -0.9f) faceArea[1] += area;
                if (MathF.Abs(t.V0.Y - 1f) < tol && MathF.Abs(t.V1.Y - 1f) < tol && MathF.Abs(t.V2.Y - 1f) < tol && n.Y > 0.9f) faceArea[2] += area;
                if (MathF.Abs(t.V0.Y) < tol && MathF.Abs(t.V1.Y) < tol && MathF.Abs(t.V2.Y) < tol && n.Y < -0.9f) faceArea[3] += area;
                if (MathF.Abs(t.V0.Z - 1f) < tol && MathF.Abs(t.V1.Z - 1f) < tol && MathF.Abs(t.V2.Z - 1f) < tol && n.Z > 0.9f) faceArea[4] += area;
                if (MathF.Abs(t.V0.Z) < tol && MathF.Abs(t.V1.Z) < tol && MathF.Abs(t.V2.Z) < tol && n.Z < -0.9f) faceArea[5] += area;

                long q0 = QuantV(t.V0), q1 = QuantV(t.V1), q2 = QuantV(t.V2);
                AddUndirectedEdge(edgeCounts, q0, q1);
                AddUndirectedEdge(edgeCounts, q1, q2);
                AddUndirectedEdge(edgeCounts, q2, q0);
                AddDirectedEdge(directedEdgeCounts, q0, q1);
                AddDirectedEdge(directedEdgeCounts, q1, q2);
                AddDirectedEdge(directedEdgeCounts, q2, q0);
            }

            foreach (var kv in edgeCounts)
            {
                if (kv.Value == 1) openBoundaryEdgeCount++;
            }

            // Tutarsiz yonlenmis komsu kenarlar (ayni yonde 2 kez gecen kenar = ters winding ucgeni!)
            int inconsistentHalfEdges = 0;
            foreach (var kv in directedEdgeCounts)
            {
                if (kv.Value > 1) inconsistentHalfEdges += (kv.Value - 1);
            }
            if (signedVolume6 <= 0.0)
            {
                invertedNormalCount = emittedTriCount;
            }
            else if (inconsistentHalfEdges > 0)
            {
                invertedNormalCount = inconsistentHalfEdges;
            }

            byte ownFullMask = ArchitecturalShapeCatalog.GetFullFaceMask(shapeId, rotState);
            for (int f = 0; f < 6; f++)
            {
                if (((ownFullMask >> f) & 1) != 0 && ((occludedFaceMask >> f) & 1) == 0 && faceArea[f] < 0.995f)
                {
                    claimedFullFaceGapMask |= (byte)(1 << f);
                }
            }

            static long QuantV(Vector3 v)
            {
                long qx = (long)MathF.Round(v.X * 1024f) + 4096L;
                long qy = (long)MathF.Round(v.Y * 1024f) + 4096L;
                long qz = (long)MathF.Round(v.Z * 1024f) + 4096L;
                return (qx << 32) | (qy << 16) | (qz & 0xFFFFL);
            }

            static void AddUndirectedEdge(Dictionary<(long, long), int> map, long a, long b)
            {
                var key = a < b ? (a, b) : (b, a);
                map[key] = map.TryGetValue(key, out int c) ? (c + 1) : 1;
            }

            static void AddDirectedEdge(Dictionary<(long, long), int> map, long a, long b)
            {
                var key = (a, b);
                map[key] = map.TryGetValue(key, out int c) ? (c + 1) : 1;
            }
        }

        public static void EmitMicroVoxel4x4x4FromMask(
            Vector3 cellOrigin, byte matId, ulong mask64, byte packedAoWear, byte outerOccludedFaceMask, List<FacetedVoxelTriangle> outTriangles)
        {
            if (mask64 == 0UL) return;
            const float step = 0.25f;
            Span<byte> rows = stackalloc byte[4];
            for (int sy = 0; sy < 4; sy++)
            {
                if (!(sy == 3 && (outerOccludedFaceMask & ArchitecturalShapeCatalog.FacePosY) != 0))
                {
                    rows.Clear();
                    for (int sz = 0; sz < 4; sz++) for (int sx = 0; sx < 4; sx++)
                        if (((mask64 >> ((sy << 4) | (sz << 2) | sx)) & 1UL) != 0UL && !(sy < 3 && (((mask64 >> (((sy + 1) << 4) | (sz << 2) | sx)) & 1UL) != 0UL))) rows[sz] |= (byte)(1 << sx);
                    EmitMicroGreedy4x4(cellOrigin, matId, packedAoWear, 2, (sy + 1) * step, rows, step, outTriangles);
                }
                if (!(sy == 0 && (outerOccludedFaceMask & ArchitecturalShapeCatalog.FaceNegY) != 0))
                {
                    rows.Clear();
                    for (int sz = 0; sz < 4; sz++) for (int sx = 0; sx < 4; sx++)
                        if (((mask64 >> ((sy << 4) | (sz << 2) | sx)) & 1UL) != 0UL && !(sy > 0 && (((mask64 >> (((sy - 1) << 4) | (sz << 2) | sx)) & 1UL) != 0UL))) rows[sz] |= (byte)(1 << sx);
                    EmitMicroGreedy4x4(cellOrigin, matId, packedAoWear, 3, sy * step, rows, step, outTriangles);
                }
            }
            for (int sx = 0; sx < 4; sx++)
            {
                if (!(sx == 3 && (outerOccludedFaceMask & ArchitecturalShapeCatalog.FacePosX) != 0))
                {
                    rows.Clear();
                    for (int sy = 0; sy < 4; sy++) for (int sz = 0; sz < 4; sz++)
                        if (((mask64 >> ((sy << 4) | (sz << 2) | sx)) & 1UL) != 0UL && !(sx < 3 && (((mask64 >> ((sy << 4) | (sz << 2) | (sx + 1))) & 1UL) != 0UL))) rows[sy] |= (byte)(1 << sz);
                    EmitMicroGreedy4x4(cellOrigin, matId, packedAoWear, 0, (sx + 1) * step, rows, step, outTriangles);
                }
                if (!(sx == 0 && (outerOccludedFaceMask & ArchitecturalShapeCatalog.FaceNegX) != 0))
                {
                    rows.Clear();
                    for (int sy = 0; sy < 4; sy++) for (int sz = 0; sz < 4; sz++)
                        if (((mask64 >> ((sy << 4) | (sz << 2) | sx)) & 1UL) != 0UL && !(sx > 0 && (((mask64 >> ((sy << 4) | (sz << 2) | (sx - 1))) & 1UL) != 0UL))) rows[sy] |= (byte)(1 << sz);
                    EmitMicroGreedy4x4(cellOrigin, matId, packedAoWear, 1, sx * step, rows, step, outTriangles);
                }
            }
            for (int sz = 0; sz < 4; sz++)
            {
                if (!(sz == 3 && (outerOccludedFaceMask & ArchitecturalShapeCatalog.FacePosZ) != 0))
                {
                    rows.Clear();
                    for (int sy = 0; sy < 4; sy++) for (int sx = 0; sx < 4; sx++)
                        if (((mask64 >> ((sy << 4) | (sz << 2) | sx)) & 1UL) != 0UL && !(sz < 3 && (((mask64 >> ((sy << 4) | ((sz + 1) << 2) | sx)) & 1UL) != 0UL))) rows[sy] |= (byte)(1 << sx);
                    EmitMicroGreedy4x4(cellOrigin, matId, packedAoWear, 4, (sz + 1) * step, rows, step, outTriangles);
                }
                if (!(sz == 0 && (outerOccludedFaceMask & ArchitecturalShapeCatalog.FaceNegZ) != 0))
                {
                    rows.Clear();
                    for (int sy = 0; sy < 4; sy++) for (int sx = 0; sx < 4; sx++)
                        if (((mask64 >> ((sy << 4) | (sz << 2) | sx)) & 1UL) != 0UL && !(sz > 0 && (((mask64 >> ((sy << 4) | ((sz - 1) << 2) | sx)) & 1UL) != 0UL))) rows[sy] |= (byte)(1 << sx);
                    EmitMicroGreedy4x4(cellOrigin, matId, packedAoWear, 5, sz * step, rows, step, outTriangles);
                }
            }
        }

        private static void EmitMicroGreedy4x4(
            Vector3 origin, byte matId, byte ao, int axisDir, float sliceCoord, Span<byte> rows4, float step, List<FacetedVoxelTriangle> outTriangles)
        {
            for (int r = 0; r < 4; r++)
            {
                byte row = rows4[r];
                while (row != 0)
                {
                    int start = BitOps.TrailingZeroCount(row), w = 1;
                    while (start + w < 4 && ((row >> (start + w)) & 1) != 0) w++;
                    byte spanMask = (byte)(((1 << w) - 1) << start);
                    row &= (byte)~spanMask;

                    int h = 1;
                    while (r + h < 4 && (rows4[r + h] & spanMask) == spanMask) { rows4[r + h] &= (byte)~spanMask; h++; }

                    float u0 = start * step, u1 = (start + w) * step, v0 = r * step, v1 = (r + h) * step;
                    byte shade = (byte)(172 + ((start * 7 + r * 11 + axisDir * 5) & 3) * 16);

                    switch (axisDir)
                    {
                        case 2: AddFacetedQuad(origin + new Vector3(u0, sliceCoord, v0), origin + new Vector3(u0, sliceCoord, v1), origin + new Vector3(u1, sliceCoord, v1), origin + new Vector3(u1, sliceCoord, v0), matId, shade, (byte)(shade - 10), ao, outTriangles); break;
                        case 3: AddFacetedQuad(origin + new Vector3(u0, sliceCoord, v0), origin + new Vector3(u1, sliceCoord, v0), origin + new Vector3(u1, sliceCoord, v1), origin + new Vector3(u0, sliceCoord, v1), matId, 130, 120, ao, outTriangles); break;
                        case 0: AddFacetedQuad(origin + new Vector3(sliceCoord, v0, u0), origin + new Vector3(sliceCoord, v1, u0), origin + new Vector3(sliceCoord, v1, u1), origin + new Vector3(sliceCoord, v0, u1), matId, shade, (byte)(shade - 12), ao, outTriangles); break;
                        case 1: AddFacetedQuad(origin + new Vector3(sliceCoord, v0, u1), origin + new Vector3(sliceCoord, v1, u1), origin + new Vector3(sliceCoord, v1, u0), origin + new Vector3(sliceCoord, v0, u0), matId, shade, (byte)(shade - 12), ao, outTriangles); break;
                        case 4: AddFacetedQuad(origin + new Vector3(u1, v0, sliceCoord), origin + new Vector3(u1, v1, sliceCoord), origin + new Vector3(u0, v1, sliceCoord), origin + new Vector3(u0, v0, sliceCoord), matId, shade, (byte)(shade - 14), ao, outTriangles); break;
                        case 5: AddFacetedQuad(origin + new Vector3(u0, v0, sliceCoord), origin + new Vector3(u0, v1, sliceCoord), origin + new Vector3(u1, v1, sliceCoord), origin + new Vector3(u1, v0, sliceCoord), matId, shade, (byte)(shade - 14), ao, outTriangles); break;
                    }
                }
            }
        }

        private static ulong BuildProceduralButtressMask64(byte patternSeed)
        {
            ulong mask = 0UL;
            for (int sy = 0; sy < 4; sy++)
                for (int sz = 0; sz < 4; sz++)
                    for (int sx = 0; sx < 4; sx++)
                    {
                        bool isCornerEdge = (sx == 0 || sx == 3) && (sz == 0 || sz == 3) && (sy == 1 || sy == 2);
                        bool topNotch = sy == 3 && ((sx + sz + patternSeed) & 1) == 1 && (sx == 0 || sx == 3 || sz == 0 || sz == 3);
                        if (!isCornerEdge && !topNotch) mask |= 1UL << ((sy << 4) | (sz << 2) | sx);
                    }
            return mask;
        }

        private static ulong BuildProceduralFractureShardMask64(byte shardPatternIdx)
        {
            int band = shardPatternIdx >> 5, variant = shardPatternIdx & 31;
            int maxHeight = Math.Clamp(4 - (band / 2), 1, 4), centerBiasX = (variant & 1) + 1, centerBiasZ = ((variant >> 1) & 1) + 1;
            ulong mask = 0UL;
            for (int sy = 0; sy < maxHeight; sy++)
                for (int sz = 0; sz < 4; sz++)
                    for (int sx = 0; sx < 4; sx++)
                    {
                        uint h = HashCoord(sx + variant * 3, sy + band * 7, sz + shardPatternIdx * 5, 0x9E3779B9u);
                        int threshold = Math.Clamp(220 - band * 18 - (Math.Abs(sx - centerBiasX) + Math.Abs(sz - centerBiasZ) + sy) * 24, 38, 236);
                        if ((sy == 0 && sx >= 1 && sx <= 2 && sz >= 1 && sz <= 2) || ((h & 0xFFu) < (uint)threshold))
                            mask |= 1UL << ((sy << 4) | (sz << 2) | sx);
                    }
            return mask == 0UL ? 0x0000_0000_0000_0660UL : mask;
        }

        private static void EmitOctagonalPillar(Vector3 center, byte rot, byte matId, byte ao, float skirtDrop, List<FacetedVoxelTriangle> outTriangles)
        {
            const int sides = 8;
            float y0 = -0.50f - skirtDrop;
            const float y3 = 0.50f, rShaft = 0.38f;
            Vector3 topCenter = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0f, y3, 0f), center, rot);
            Vector3 botCenter = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0f, y0, 0f), center, rot);
            Span<Vector3> bRing = stackalloc Vector3[sides];
            Span<Vector3> uRing = stackalloc Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i / (float)sides) * MathF.PI * 2f + (MathF.PI / 8f);
                float c = MathF.Cos(a) * rShaft, s = MathF.Sin(a) * rShaft;
                bRing[i] = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(c, y0, s), center, rot);
                uRing[i] = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(c, y3, s), center, rot);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                byte shade1 = (byte)(155 + (i % 3) * 14), shade2 = (byte)(148 + (i % 3) * 14);
                AddFacetedQuad(bRing[i], uRing[i], uRing[j], bRing[j], matId, shade1, shade2, ao, outTriangles);
                AddFacetedTriangle(topCenter, uRing[j], uRing[i], matId, 210, ao, outTriangles);
                AddFacetedTriangle(botCenter, bRing[i], bRing[j], matId, 130, ao, outTriangles);
            }
        }

        private static void EmitSlopedRamp(Vector3 center, byte rot, float slopeMinY, float slopeMaxY, byte matId, byte ao, float skirtDrop, List<FacetedVoxelTriangle> outTriangles)
        {
            float baseMinY = -0.50f - skirtDrop;
            Vector3 bFL = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-0.50f, baseMinY, -0.50f), center, rot);
            Vector3 bFR = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0.50f, baseMinY, -0.50f), center, rot);
            Vector3 bBL = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-0.50f, baseMinY, 0.50f), center, rot);
            Vector3 bBR = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0.50f, baseMinY, 0.50f), center, rot);
            Vector3 fLowL = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-0.50f, slopeMinY, -0.50f), center, rot);
            Vector3 fLowR = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0.50f, slopeMinY, -0.50f), center, rot);
            Vector3 tBackL = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-0.50f, slopeMaxY, 0.50f), center, rot);
            Vector3 tBackR = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0.50f, slopeMaxY, 0.50f), center, rot);
            AddFacetedQuad(fLowL, tBackL, tBackR, fLowR, matId, 212, 198, ao, outTriangles);
            AddFacetedQuad(bBR, tBackR, tBackL, bBL, matId, 150, 140, ao, outTriangles);
            AddFacetedQuad(bBL, bFL, bFR, bBR, matId, 120, 120, ao, outTriangles);
            if (slopeMinY > baseMinY + 0.01f)
            {
                AddFacetedQuad(bFL, fLowL, fLowR, bFR, matId, 180, 170, ao, outTriangles);
                AddFacetedQuad(bFL, bBL, tBackL, fLowL, matId, 175, 165, ao, outTriangles);
                AddFacetedQuad(bFR, fLowR, tBackR, bBR, matId, 175, 165, ao, outTriangles);
            }
            else
            {
                AddFacetedTriangle(bFL, bBL, tBackL, matId, 175, ao, outTriangles);
                AddFacetedTriangle(bFR, tBackR, bBR, matId, 175, ao, outTriangles);
            }
        }

        private static void EmitRoofCorner(Vector3 center, byte rot, bool isInnerCorner, byte matId, byte ao, float skirtDrop, List<FacetedVoxelTriangle> outTriangles)
        {
            float minY = -0.50f - skirtDrop;
            Vector3 b00 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-0.50f, minY, -0.50f), center, rot);
            Vector3 b10 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0.50f, minY, -0.50f), center, rot);
            Vector3 b11 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0.50f, minY, 0.50f), center, rot);
            Vector3 b01 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-0.50f, minY, 0.50f), center, rot);
            Vector3 apex11 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0.50f, 0.50f, 0.50f), center, rot);
            AddFacetedQuad(b01, b00, b10, b11, matId, 120, 120, ao, outTriangles);
            if (!isInnerCorner)
            {
                AddFacetedTriangle(b00, b01, apex11, matId, 205, ao, outTriangles);
                AddFacetedTriangle(b00, apex11, b10, matId, 195, ao, outTriangles);
                AddFacetedTriangle(b01, b11, apex11, matId, 165, ao, outTriangles);
                AddFacetedTriangle(b10, apex11, b11, matId, 160, ao, outTriangles);
            }
            else
            {
                Vector3 apex01 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-0.50f, 0.50f, 0.50f), center, rot);
                Vector3 apex10 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(0.50f, 0.50f, -0.50f), center, rot);
                AddFacetedTriangle(b00, apex01, apex11, matId, 210, ao, outTriangles);
                AddFacetedTriangle(b00, apex11, apex10, matId, 198, ao, outTriangles);
                AddFacetedQuad(b11, apex11, apex01, b01, matId, 155, 145, ao, outTriangles);
                AddFacetedQuad(b10, apex10, apex11, b11, matId, 160, 150, ao, outTriangles);
                AddFacetedTriangle(b00, b01, apex01, matId, 175, ao, outTriangles);
                AddFacetedTriangle(b00, apex10, b10, matId, 175, ao, outTriangles);
            }
        }

        private static void EmitStairSteps(Vector3 center, byte rot, byte matId, byte ao, float skirtDrop, List<FacetedVoxelTriangle> outTriangles)
        {
            // Tek parca su-gecirmez 6-koseli L-prizma (X in [-0.50, +0.50]):
            // Profil (Z, Y): P0(-0.50, minY), P1(-0.50, 0), P2(0, 0), P3(0, 0.50), P4(0.50, 0.50), P5(0.50, minY)
            float minY = -0.50f - skirtDrop;
            Span<Vector2> prof = stackalloc Vector2[6]
            {
                new Vector2(-0.50f, minY),
                new Vector2(-0.50f, 0.00f),
                new Vector2( 0.00f, 0.00f),
                new Vector2( 0.00f, 0.50f),
                new Vector2( 0.50f, 0.50f),
                new Vector2( 0.50f, minY)
            };

            Span<Vector3> lPts = stackalloc Vector3[6];
            Span<Vector3> rPts = stackalloc Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                lPts[i] = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-0.50f, prof[i].Y, prof[i].X), center, rot);
                rPts[i] = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3( 0.50f, prof[i].Y, prof[i].X), center, rot);
            }

            // Cevre yuzleri (disa donuk normal): (lPts[i], lPts[j], rPts[j], rPts[i])
            // Kontrol: i=0->1 (-Z on yuz): e1=l1-l0=(0,+0.5,0), e2=r1-l0=(+1,+0.5,0) -> Cross=(0,0,-0.5) => -Z DISA!
            for (int i = 0; i < 6; i++)
            {
                int j = (i + 1) % 6;
                byte s1 = i switch { 1 or 3 => 222, 5 => 125, _ => 175 };
                byte s2 = (byte)(s1 - 12);
                AddFacetedQuad(lPts[i], lPts[j], rPts[j], rPts[i], matId, s1, s2, ao, outTriangles);
            }

            // -X sol yan yuz (normal = -X)
            AddFacetedQuad(lPts[5], lPts[2], lPts[1], lPts[0], matId, 182, 172, ao, outTriangles);
            AddFacetedQuad(lPts[5], lPts[4], lPts[3], lPts[2], matId, 182, 172, ao, outTriangles);
            // +X sag yan yuz (normal = +X)
            AddFacetedQuad(rPts[0], rPts[1], rPts[2], rPts[5], matId, 178, 168, ao, outTriangles);
            AddFacetedQuad(rPts[2], rPts[3], rPts[4], rPts[5], matId, 178, 168, ao, outTriangles);
        }

        private static void EmitArchVoussoir(Vector3 center, byte rot, byte matId, byte ao, List<FacetedVoxelTriangle> outTriangles)
        {
            // Su-gecirmez 6-koseli kemer profili (Z in [-0.50, +0.50]), tum yuzler kesin disa donuk:
            // P0=(-0.50,-0.50), P1=(-0.50,+0.50), P2=(+0.50,+0.50), P3=(+0.50,+0.34), P4=(+0.02,+0.20), P5=(-0.30,-0.10)
            Span<Vector2> prof = stackalloc Vector2[6]
            {
                new Vector2(-0.50f, -0.50f),
                new Vector2(-0.50f,  0.50f),
                new Vector2( 0.50f,  0.50f),
                new Vector2( 0.50f,  0.34f),
                new Vector2( 0.02f,  0.20f),
                new Vector2(-0.30f, -0.10f)
            };

            Span<Vector3> nPts = stackalloc Vector3[6]; // z = -0.50
            Span<Vector3> pPts = stackalloc Vector3[6]; // z = +0.50
            for (int i = 0; i < 6; i++)
            {
                nPts[i] = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(prof[i].X, prof[i].Y, -0.50f), center, rot);
                pPts[i] = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(prof[i].X, prof[i].Y,  0.50f), center, rot);
            }

            // Cevre yuzleri (P1->P2 ust FacePosY = tam 1.0x1.0, P0->P1 dis -X = tam 1.0x1.0, P3->P4->P5->P0 ic kemer yayi)
            for (int i = 0; i < 6; i++)
            {
                int j = (i + 1) % 6;
                byte s1 = i == 1 ? (byte)222 : (i >= 3 ? (byte)158 : (byte)182);
                byte s2 = (byte)(s1 - 12);
                AddFacetedQuad(nPts[i], pPts[i], pPts[j], nPts[j], matId, s1, s2, ao, outTriangles);
            }

            // -Z on yuz (P1 kosesinden kesin konveks yelpaze, normal = -Z)
            AddFacetedTriangle(nPts[1], nPts[2], nPts[3], matId, 196, ao, outTriangles);
            AddFacetedTriangle(nPts[1], nPts[3], nPts[4], matId, 192, ao, outTriangles);
            AddFacetedTriangle(nPts[1], nPts[4], nPts[5], matId, 188, ao, outTriangles);
            AddFacetedTriangle(nPts[1], nPts[5], nPts[0], matId, 184, ao, outTriangles);

            // +Z arka yuz (normal = +Z)
            AddFacetedTriangle(pPts[1], pPts[3], pPts[2], matId, 190, ao, outTriangles);
            AddFacetedTriangle(pPts[1], pPts[4], pPts[3], matId, 186, ao, outTriangles);
            AddFacetedTriangle(pPts[1], pPts[5], pPts[4], matId, 182, ao, outTriangles);
            AddFacetedTriangle(pPts[1], pPts[0], pPts[5], matId, 178, ao, outTriangles);
        }

        private static void EmitTrapezoidalKeystone(Vector3 center, byte rot, byte matId, byte ao, List<FacetedVoxelTriangle> outTriangles)
            => EmitTaperedBoxRotated(center, rot, 0.34f, 0.50f, 0.50f, 0.50f, -0.34f, 0.50f, matId, ao, 0, outTriangles);

        private static void EmitBeveledBattlementWall(Vector3 center, byte rot, byte matId, byte ao, float skirtDrop, List<FacetedVoxelTriangle> outTriangles)
            => EmitTaperedBoxRotated(center, rot, 0.50f, 0.28f, 0.46f, 0.20f, -0.50f - skirtDrop, 0.50f, matId, ao, 0, outTriangles);

        private static void EmitFacetedCrystalCluster(Vector3 center, byte rot, byte matId, byte ao, float skirtDrop, List<FacetedVoxelTriangle> outTriangles)
        {
            float baseY = -0.45f - skirtDrop;
            EmitSingleCrystalSpire(center, rot, new Vector3(0f, baseY, 0f), new Vector3(0.05f, 0.90f + skirtDrop, -0.04f), 0.22f, matId, ao, outTriangles);
            EmitSingleCrystalSpire(center, rot, new Vector3(-0.18f, baseY, 0.12f), new Vector3(-0.20f, 0.66f + skirtDrop, 0.14f), 0.15f, matId, ao, outTriangles);
            EmitSingleCrystalSpire(center, rot, new Vector3(0.18f, baseY, -0.10f), new Vector3(0.20f, 0.60f + skirtDrop, -0.12f), 0.14f, matId, ao, outTriangles);
        }

        private static void EmitSingleCrystalSpire(Vector3 center, byte rot, Vector3 localBasePos, Vector3 localAxisVec, float radius, byte matId, byte ao, List<FacetedVoxelTriangle> outTriangles)
        {
            const int sides = 6;
            Vector3 localMidPos = localBasePos + localAxisVec * 0.72f;
            Vector3 localTipPos = localBasePos + localAxisVec * 1.05f;
            Vector3 wBaseCenter = ArchitecturalShapeCatalog.TransformLocalPoint(localBasePos, center, rot);
            Vector3 wTipPos = ArchitecturalShapeCatalog.TransformLocalPoint(localTipPos, center, rot);

            Span<Vector3> wb = stackalloc Vector3[sides];
            Span<Vector3> wm = stackalloc Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i / (float)sides) * MathF.PI * 2f;
                Vector3 r = new Vector3(MathF.Cos(a) * radius, 0f, MathF.Sin(a) * radius);
                wb[i] = ArchitecturalShapeCatalog.TransformLocalPoint(localBasePos + r, center, rot);
                wm[i] = ArchitecturalShapeCatalog.TransformLocalPoint(localMidPos + r * 0.82f, center, rot);
            }

            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                byte shade = (byte)(170 + (i % 3) * 30);
                AddFacetedQuad(wb[i], wm[i], wm[j], wb[j], matId, shade, (byte)(shade - 15), ao, outTriangles);
                AddFacetedTriangle(wm[i], wTipPos, wm[j], matId, (byte)Math.Min(255, shade + 25), ao, outTriangles);
                AddFacetedTriangle(wBaseCenter, wb[i], wb[j], matId, 130, ao, outTriangles);
            }
        }

        private static void EmitChamferedMasonryBlock(Vector3 center, byte matId, byte ao, float skirtDrop, byte occludedFaceMask, List<FacetedVoxelTriangle> outTriangles)
            => EmitTaperedBoxRotated(center, 0, 0.50f, 0.50f, 0.50f, 0.50f, -0.50f - skirtDrop, 0.50f, matId, ao, occludedFaceMask, outTriangles);

        private static void EmitTaperedBoxRotated(
            Vector3 center, byte rot, float bottomHalfX, float bottomHalfZ, float topHalfX, float topHalfZ, float minY, float maxY, byte matId, byte ao, byte occludedMask, List<FacetedVoxelTriangle> outTriangles)
        {
            Vector3 b0 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-bottomHalfX, minY, -bottomHalfZ), center, rot);
            Vector3 b1 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(bottomHalfX, minY, -bottomHalfZ), center, rot);
            Vector3 b2 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(bottomHalfX, minY, bottomHalfZ), center, rot);
            Vector3 b3 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-bottomHalfX, minY, bottomHalfZ), center, rot);
            Vector3 t0 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-topHalfX, maxY, -topHalfZ), center, rot);
            Vector3 t1 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(topHalfX, maxY, -topHalfZ), center, rot);
            Vector3 t2 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(topHalfX, maxY, topHalfZ), center, rot);
            Vector3 t3 = ArchitecturalShapeCatalog.TransformLocalPoint(new Vector3(-topHalfX, maxY, topHalfZ), center, rot);
            if ((occludedMask & ArchitecturalShapeCatalog.FacePosY) == 0) AddFacetedQuad(t0, t3, t2, t1, matId, 225, 210, ao, outTriangles);
            if ((occludedMask & ArchitecturalShapeCatalog.FaceNegY) == 0) AddFacetedQuad(b0, b1, b2, b3, matId, 130, 120, ao, outTriangles);
            if ((occludedMask & ArchitecturalShapeCatalog.FaceNegZ) == 0) AddFacetedQuad(b0, t0, t1, b1, matId, 190, 175, ao, outTriangles);
            if ((occludedMask & ArchitecturalShapeCatalog.FacePosX) == 0) AddFacetedQuad(b1, t1, t2, b2, matId, 180, 165, ao, outTriangles);
            if ((occludedMask & ArchitecturalShapeCatalog.FacePosZ) == 0) AddFacetedQuad(b2, t2, t3, b3, matId, 175, 160, ao, outTriangles);
            if ((occludedMask & ArchitecturalShapeCatalog.FaceNegX) == 0) AddFacetedQuad(b3, t3, t0, b0, matId, 185, 170, ao, outTriangles);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector3 GetCornerOffset(int cornerIndex) => new Vector3(cornerIndex & 1, (cornerIndex >> 2) & 1, (cornerIndex >> 1) & 1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector3 ComputeDeterministicFacetJitter(int wx, int wy, int wz)
        {
            uint hX = HashCoord(wx, wy, wz, 101u), hY = HashCoord(wx, wy, wz, 211u), hZ = HashCoord(wx, wy, wz, 307u);
            return new Vector3((((hX & 0xFFu) / 255f) - 0.5f) * 0.30f, (((hY & 0xFFu) / 255f) - 0.5f) * 0.24f, (((hZ & 0xFFu) / 255f) - 0.5f) * 0.30f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint HashCoord(int x, int y, int z, uint salt)
        {
            uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (salt * 2654435761u);
            h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15;
            return h;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte SelectDominantMaterial(byte m0, byte m1, byte m2)
        {
            if (m0 != 0 && (m0 == m1 || m0 == m2)) return m0;
            if (m1 != 0 && m1 == m2) return m1;
            byte best = m0 != 0 ? m0 : MaterialIdCatalog.Stone, bestPrio = GetMaterialVisualPriority(best);
            byte p1 = GetMaterialVisualPriority(m1); if (m1 != 0 && p1 > bestPrio) { best = m1; bestPrio = p1; }
            byte p2 = GetMaterialVisualPriority(m2); if (m2 != 0 && p2 > bestPrio) { best = m2; }
            return best;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte ResolveMaterialDefaultTemperature(byte matId) => matId switch
        {
            MaterialIdCatalog.FiniteLavaSurface => 242, MaterialIdCatalog.MagmaBlock => 220,
            MaterialIdCatalog.CampfireBlock => 210, MaterialIdCatalog.PrimitiveStoneKilnBlock => 192,
            MaterialIdCatalog.StarCore => 170, _ => 0
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte ResolveQuadVertexTemperature(byte matId, byte cornerTempMax)
        {
            byte defaultTemp = ResolveMaterialDefaultTemperature(matId);
            if (defaultTemp != 0) return defaultTemp;
            if (cornerTempMax >= SnowTempByteMin && cornerTempMax <= SnowTempByteMax)
            {
                return cornerTempMax;
            }
            bool isWettable = matId == MaterialIdCatalog.Dirt || matId == MaterialIdCatalog.Grass ||
                              matId == MaterialIdCatalog.Sand || matId == MaterialIdCatalog.Gravel ||
                              matId == MaterialIdCatalog.LooseRubble || matId == MaterialIdCatalog.Clay;
            return (isWettable && cornerTempMax > 0 && cornerTempMax <= 120) ? cornerTempMax : (byte)0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte GetMaterialVisualPriority(byte matId)
        {
            if ((matId >= MaterialIdCatalog.CopperOre && matId <= MaterialIdCatalog.GemVeinEnd) ||
                (matId >= MaterialIdCatalog.SulfurOre && matId <= MaterialIdCatalog.RedDiamondGem)) return 52;
            return matId switch
            {
                MaterialIdCatalog.Air => 0, MaterialIdCatalog.Stone => 12,
                MaterialIdCatalog.Stalagnate => 14, MaterialIdCatalog.Dirt => 16, MaterialIdCatalog.Clay => 17,
                MaterialIdCatalog.LooseRubble => 18, MaterialIdCatalog.Sand => 20, MaterialIdCatalog.MagmaBlock => 24,
                MaterialIdCatalog.Grass => 26, MaterialIdCatalog.Basalt => 28,
                MaterialIdCatalog.FiniteWaterSurface => 34, MaterialIdCatalog.PackedIce => 36,
                MaterialIdCatalog.NaturalObsidian => 56, MaterialIdCatalog.FiniteLavaSurface => 64, _ => 22
            };
        }

#if UNITY_5_3_OR_NEWER
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct UberMeshVertex { public float3 Position; public float3 Normal; public byte MatId, Temp, Sharp, Ao; }

        private static readonly VertexAttributeDescriptor[] UberVertexLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4)
        };

        public static UnityEngine.Mesh BuildUnityMeshZeroGc(List<FacetedVoxelTriangle> tris, string meshName, UnityEngine.Mesh? targetMesh = null)
        {
            if (targetMesh != null) targetMesh.Clear();
            UnityEngine.Mesh mesh = targetMesh != null ? targetMesh : new UnityEngine.Mesh();
            mesh.name = meshName;
            int triCount = tris.Count;
            if (triCount == 0)
            {
                mesh.bounds = new UnityEngine.Bounds(UnityEngine.Vector3.zero, UnityEngine.Vector3.one);
                return mesh;
            }

            // Quad kose paylasimi (Indexed Quad Sharing): Ardisik iki ucgen ayni duzlemdeyse (V0 ve V2 ortaksa)
            // 6 kose yerine 4 kose + 6 indeks yazarak GPU Vertex Shader yukunu %33 azaltir!
            int vertCount = 0;
            for (int i = 0; i < triCount; i++)
            {
                if (i + 1 < triCount && CanShareQuadVertices(in tris, i))
                {
                    vertCount += 4;
                    i++;
                }
                else
                {
                    vertCount += 3;
                }
            }

            int indexCount = triCount * 3;
            UnityEngine.Mesh.MeshDataArray dataArray = UnityEngine.Mesh.AllocateWritableMeshData(1);
            UnityEngine.Mesh.MeshData data = dataArray[0];
            data.SetVertexBufferParams(vertCount, UberVertexLayout);
            IndexFormat idxFormat = vertCount > 65532 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            data.SetIndexBufferParams(indexCount, idxFormat);
            NativeArray<UberMeshVertex> vBuf = data.GetVertexData<UberMeshVertex>(0);
            float3 bMin = new float3(float.MaxValue, float.MaxValue, float.MaxValue);
            float3 bMax = new float3(float.MinValue, float.MinValue, float.MinValue);

            int vCursor = 0;
            int iCursor = 0;
            if (idxFormat == IndexFormat.UInt32)
            {
                NativeArray<uint> iBuf = data.GetIndexData<uint>();
                WriteIndexedTriangleList(tris, ref vBuf, ref iBuf, ref vCursor, ref iCursor, ref bMin, ref bMax);
            }
            else
            {
                NativeArray<ushort> iBuf = data.GetIndexData<ushort>();
                WriteIndexedTriangleList16(tris, ref vBuf, ref iBuf, ref vCursor, ref iCursor, ref bMin, ref bMax);
            }

            UnityEngine.Bounds bounds = new UnityEngine.Bounds((bMin + bMax) * 0.5f, bMax - bMin);
            data.subMeshCount = 1;
            data.SetSubMesh(0, new SubMeshDescriptor(0, indexCount, UnityEngine.MeshTopology.Triangles) { bounds = bounds, vertexCount = vertCount }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            UnityEngine.Mesh.ApplyAndDisposeWritableMeshData(dataArray, mesh, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            mesh.bounds = bounds;
            return mesh;
        }

        /// <summary>
        /// 16x16x16 Kubik Alt-Chunk (Sub-Chunk) ucgen listelerinden YALNIZCA gorunur olanlari (<paramref name="visibleSubChunkMask"/>)
        /// indeksli kose paylasimiyla tek bir GPU Mesh tamponunda birlestirir.
        /// </summary>
        public static UnityEngine.Mesh BuildUnityMeshFromSubChunksZeroGc(
            List<FacetedVoxelTriangle>[] subChunkTris,
            ushort visibleSubChunkMask,
            string meshName,
            UnityEngine.Mesh? targetMesh,
            out int outTriangleCount,
            out int outVertexCount)
        {
            if (targetMesh != null) targetMesh.Clear();
            UnityEngine.Mesh mesh = targetMesh != null ? targetMesh : new UnityEngine.Mesh();
            mesh.name = meshName;

            int totalTriCount = 0;
            int totalVertCount = 0;
            int subCount = subChunkTris.Length;
            for (int s = 0; s < subCount; s++)
            {
                if ((visibleSubChunkMask & (1 << s)) == 0) continue;
                List<FacetedVoxelTriangle>? list = subChunkTris[s];
                if (list == null || list.Count == 0) continue;
                int c = list.Count;
                totalTriCount += c;
                for (int i = 0; i < c; i++)
                {
                    if (i + 1 < c && CanShareQuadVertices(in list, i))
                    {
                        totalVertCount += 4;
                        i++;
                    }
                    else
                    {
                        totalVertCount += 3;
                    }
                }
            }

            outTriangleCount = totalTriCount;
            outVertexCount = totalVertCount;
            if (totalTriCount == 0)
            {
                mesh.bounds = new UnityEngine.Bounds(UnityEngine.Vector3.zero, UnityEngine.Vector3.one);
                return mesh;
            }

            int indexCount = totalTriCount * 3;
            UnityEngine.Mesh.MeshDataArray dataArray = UnityEngine.Mesh.AllocateWritableMeshData(1);
            UnityEngine.Mesh.MeshData data = dataArray[0];
            data.SetVertexBufferParams(totalVertCount, UberVertexLayout);
            IndexFormat idxFormat = totalVertCount > 65532 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            data.SetIndexBufferParams(indexCount, idxFormat);
            NativeArray<UberMeshVertex> vBuf = data.GetVertexData<UberMeshVertex>(0);
            float3 bMin = new float3(float.MaxValue, float.MaxValue, float.MaxValue);
            float3 bMax = new float3(float.MinValue, float.MinValue, float.MinValue);

            int vCursor = 0;
            int iCursor = 0;
            if (idxFormat == IndexFormat.UInt32)
            {
                NativeArray<uint> iBuf = data.GetIndexData<uint>();
                for (int s = 0; s < subCount; s++)
                {
                    if ((visibleSubChunkMask & (1 << s)) == 0) continue;
                    List<FacetedVoxelTriangle>? list = subChunkTris[s];
                    if (list == null || list.Count == 0) continue;
                    WriteIndexedTriangleList(list, ref vBuf, ref iBuf, ref vCursor, ref iCursor, ref bMin, ref bMax);
                }
            }
            else
            {
                NativeArray<ushort> iBuf = data.GetIndexData<ushort>();
                for (int s = 0; s < subCount; s++)
                {
                    if ((visibleSubChunkMask & (1 << s)) == 0) continue;
                    List<FacetedVoxelTriangle>? list = subChunkTris[s];
                    if (list == null || list.Count == 0) continue;
                    WriteIndexedTriangleList16(list, ref vBuf, ref iBuf, ref vCursor, ref iCursor, ref bMin, ref bMax);
                }
            }

            UnityEngine.Bounds bounds = new UnityEngine.Bounds((bMin + bMax) * 0.5f, bMax - bMin);
            data.subMeshCount = 1;
            data.SetSubMesh(0, new SubMeshDescriptor(0, indexCount, UnityEngine.MeshTopology.Triangles) { bounds = bounds, vertexCount = totalVertCount }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            UnityEngine.Mesh.ApplyAndDisposeWritableMeshData(dataArray, mesh, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            mesh.bounds = bounds;
            return mesh;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool CanShareQuadVertices(in List<FacetedVoxelTriangle> tris, int idx)
        {
            FacetedVoxelTriangle a = tris[idx];
            FacetedVoxelTriangle b = tris[idx + 1];
            if (a.MaterialId != b.MaterialId || a.Temperature != b.Temperature || a.AmbientOcclusion != b.AmbientOcclusion)
            {
                return false;
            }
            if (Math.Abs(a.FacetShade - b.FacetShade) > 18) return false;
            if (Vector3.DistanceSquared(a.Normal, b.Normal) > 0.08f) return false;
            return Vector3.DistanceSquared(a.V0, b.V0) < 1e-6f && Vector3.DistanceSquared(a.V2, b.V1) < 1e-6f;
        }

        private static void WriteIndexedTriangleList(
            List<FacetedVoxelTriangle> tris,
            ref NativeArray<UberMeshVertex> vBuf,
            ref NativeArray<uint> iBuf,
            ref int vCursor,
            ref int iCursor,
            ref float3 bMin,
            ref float3 bMax)
        {
            int count = tris.Count;
            for (int i = 0; i < count; i++)
            {
                FacetedVoxelTriangle t0 = tris[i];
                float3 p0 = new float3(t0.V0.X, t0.V0.Y, t0.V0.Z);
                float3 p1 = new float3(t0.V1.X, t0.V1.Y, t0.V1.Z);
                float3 p2 = new float3(t0.V2.X, t0.V2.Y, t0.V2.Z);
                float3 n = new float3(t0.Normal.X, t0.Normal.Y, t0.Normal.Z);
                bMin = math.min(bMin, math.min(p0, math.min(p1, p2)));
                bMax = math.max(bMax, math.max(p0, math.max(p1, p2)));

                if (i + 1 < count && CanShareQuadVertices(in tris, i))
                {
                    FacetedVoxelTriangle t1 = tris[i + 1];
                    float3 p3 = new float3(t1.V2.X, t1.V2.Y, t1.V2.Z);
                    bMin = math.min(bMin, p3);
                    bMax = math.max(bMax, p3);
                    uint baseV = (uint)vCursor;
                    vBuf[vCursor++] = new UberMeshVertex { Position = p0, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p1, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p2, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p3, Normal = n, MatId = t1.MaterialId, Temp = t1.Temperature, Sharp = t1.FacetShade, Ao = t1.AmbientOcclusion };
                    iBuf[iCursor++] = baseV;
                    iBuf[iCursor++] = baseV + 1u;
                    iBuf[iCursor++] = baseV + 2u;
                    iBuf[iCursor++] = baseV;
                    iBuf[iCursor++] = baseV + 2u;
                    iBuf[iCursor++] = baseV + 3u;
                    i++;
                }
                else
                {
                    uint baseV = (uint)vCursor;
                    vBuf[vCursor++] = new UberMeshVertex { Position = p0, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p1, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p2, Normal = n, MatId = t0.MaterialId, Temp = t0.FacetShade == 0 ? t0.Temperature : t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    iBuf[iCursor++] = baseV;
                    iBuf[iCursor++] = baseV + 1u;
                    iBuf[iCursor++] = baseV + 2u;
                }
            }
        }

        private static void WriteIndexedTriangleList16(
            List<FacetedVoxelTriangle> tris,
            ref NativeArray<UberMeshVertex> vBuf,
            ref NativeArray<ushort> iBuf,
            ref int vCursor,
            ref int iCursor,
            ref float3 bMin,
            ref float3 bMax)
        {
            int count = tris.Count;
            for (int i = 0; i < count; i++)
            {
                FacetedVoxelTriangle t0 = tris[i];
                float3 p0 = new float3(t0.V0.X, t0.V0.Y, t0.V0.Z);
                float3 p1 = new float3(t0.V1.X, t0.V1.Y, t0.V1.Z);
                float3 p2 = new float3(t0.V2.X, t0.V2.Y, t0.V2.Z);
                float3 n = new float3(t0.Normal.X, t0.Normal.Y, t0.Normal.Z);
                bMin = math.min(bMin, math.min(p0, math.min(p1, p2)));
                bMax = math.max(bMax, math.max(p0, math.max(p1, p2)));

                if (i + 1 < count && CanShareQuadVertices(in tris, i))
                {
                    FacetedVoxelTriangle t1 = tris[i + 1];
                    float3 p3 = new float3(t1.V2.X, t1.V2.Y, t1.V2.Z);
                    bMin = math.min(bMin, p3);
                    bMax = math.max(bMax, p3);
                    ushort baseV = (ushort)vCursor;
                    vBuf[vCursor++] = new UberMeshVertex { Position = p0, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p1, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p2, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p3, Normal = n, MatId = t1.MaterialId, Temp = t1.Temperature, Sharp = t1.FacetShade, Ao = t1.AmbientOcclusion };
                    iBuf[iCursor++] = baseV;
                    iBuf[iCursor++] = (ushort)(baseV + 1);
                    iBuf[iCursor++] = (ushort)(baseV + 2);
                    iBuf[iCursor++] = baseV;
                    iBuf[iCursor++] = (ushort)(baseV + 2);
                    iBuf[iCursor++] = (ushort)(baseV + 3);
                    i++;
                }
                else
                {
                    ushort baseV = (ushort)vCursor;
                    vBuf[vCursor++] = new UberMeshVertex { Position = p0, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p1, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p2, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    iBuf[iCursor++] = baseV;
                    iBuf[iCursor++] = (ushort)(baseV + 1);
                    iBuf[iCursor++] = (ushort)(baseV + 2);
                }
            }
        }

        [BurstCompile]
        public struct PackChunkMeshDataJob : IJob
        {
            [ReadOnly] public NativeArray<FacetedVoxelTriangle> Triangles;
            public int TriangleCount;
            public int VertexCount;
            public bool UseUInt32Indices;
            public UnityEngine.Mesh.MeshData MeshData;
            public NativeArray<UnityEngine.Bounds> BoundsOut;

            public void Execute()
            {
                if (TriangleCount <= 0 || VertexCount <= 0)
                {
                    BoundsOut[0] = new UnityEngine.Bounds(UnityEngine.Vector3.zero, UnityEngine.Vector3.one);
                    return;
                }

                NativeArray<UberMeshVertex> vBuf = MeshData.GetVertexData<UberMeshVertex>(0);
                NativeArray<uint> iBuf32 = UseUInt32Indices ? MeshData.GetIndexData<uint>() : default;
                NativeArray<ushort> iBuf16 = UseUInt32Indices ? default : MeshData.GetIndexData<ushort>();

                float3 bMin = new float3(float.MaxValue, float.MaxValue, float.MaxValue);
                float3 bMax = new float3(float.MinValue, float.MinValue, float.MinValue);
                int vCursor = 0;
                int iCursor = 0;

                for (int i = 0; i < TriangleCount; i++)
                {
                    FacetedVoxelTriangle t0 = Triangles[i];
                    float3 p0 = new float3(t0.V0.X, t0.V0.Y, t0.V0.Z);
                    float3 p1 = new float3(t0.V1.X, t0.V1.Y, t0.V1.Z);
                    float3 p2 = new float3(t0.V2.X, t0.V2.Y, t0.V2.Z);
                    float3 n = new float3(t0.Normal.X, t0.Normal.Y, t0.Normal.Z);
                    bMin = math.min(bMin, math.min(p0, math.min(p1, p2)));
                    bMax = math.max(bMax, math.max(p0, math.max(p1, p2)));

                    int baseV = vCursor;
                    vBuf[vCursor++] = new UberMeshVertex { Position = p0, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p1, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };
                    vBuf[vCursor++] = new UberMeshVertex { Position = p2, Normal = n, MatId = t0.MaterialId, Temp = t0.Temperature, Sharp = t0.FacetShade, Ao = t0.AmbientOcclusion };

                    if (i + 1 < TriangleCount && CanShareQuadVerticesNative(in Triangles, i))
                    {
                        FacetedVoxelTriangle t1 = Triangles[i + 1];
                        float3 p3 = new float3(t1.V2.X, t1.V2.Y, t1.V2.Z);
                        bMin = math.min(bMin, p3);
                        bMax = math.max(bMax, p3);
                        vBuf[vCursor++] = new UberMeshVertex { Position = p3, Normal = n, MatId = t1.MaterialId, Temp = t1.Temperature, Sharp = t1.FacetShade, Ao = t1.AmbientOcclusion };

                        if (UseUInt32Indices)
                        {
                            uint uBase = (uint)baseV;
                            iBuf32[iCursor++] = uBase;
                            iBuf32[iCursor++] = uBase + 1u;
                            iBuf32[iCursor++] = uBase + 2u;
                            iBuf32[iCursor++] = uBase;
                            iBuf32[iCursor++] = uBase + 2u;
                            iBuf32[iCursor++] = uBase + 3u;
                        }
                        else
                        {
                            ushort sBase = (ushort)baseV;
                            iBuf16[iCursor++] = sBase;
                            iBuf16[iCursor++] = (ushort)(sBase + 1);
                            iBuf16[iCursor++] = (ushort)(sBase + 2);
                            iBuf16[iCursor++] = sBase;
                            iBuf16[iCursor++] = (ushort)(sBase + 2);
                            iBuf16[iCursor++] = (ushort)(sBase + 3);
                        }
                        i++;
                    }
                    else
                    {
                        if (UseUInt32Indices)
                        {
                            uint uBase = (uint)baseV;
                            iBuf32[iCursor++] = uBase;
                            iBuf32[iCursor++] = uBase + 1u;
                            iBuf32[iCursor++] = uBase + 2u;
                        }
                        else
                        {
                            ushort sBase = (ushort)baseV;
                            iBuf16[iCursor++] = sBase;
                            iBuf16[iCursor++] = (ushort)(sBase + 1);
                            iBuf16[iCursor++] = (ushort)(sBase + 2);
                        }
                    }
                }

                BoundsOut[0] = new UnityEngine.Bounds((bMin + bMax) * 0.5f, bMax - bMin);
            }
        }

        public struct PendingChunkMeshPack : IDisposable
        {
            public JobHandle Handle;
            public UnityEngine.Mesh.MeshDataArray MeshDataArray;
            public NativeArray<FacetedVoxelTriangle> Triangles;
            public NativeArray<UnityEngine.Bounds> BoundsOut;
            public int TriangleCount;
            public int VertexCount;
            public int IndexCount;
            public bool OwnsTriangles;
            public bool HasMeshDataArray;
            public bool IsCreated;

            public void Dispose()
            {
                if (!IsCreated) return;
                IsCreated = false;
                if (!Handle.IsCompleted)
                {
                    Handle.Complete();
                }
                if (HasMeshDataArray)
                {
                    HasMeshDataArray = false;
                    MeshDataArray.Dispose();
                    MeshDataArray = default;
                }
                if (OwnsTriangles && Triangles.IsCreated)
                {
                    Triangles.Dispose();
                    Triangles = default;
                }
                if (BoundsOut.IsCreated)
                {
                    BoundsOut.Dispose();
                    BoundsOut = default;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool CanShareQuadVerticesNative(in NativeArray<FacetedVoxelTriangle> tris, int idx)
        {
            FacetedVoxelTriangle a = tris[idx];
            FacetedVoxelTriangle b = tris[idx + 1];
            if (a.MaterialId != b.MaterialId || a.Temperature != b.Temperature || a.AmbientOcclusion != b.AmbientOcclusion)
            {
                return false;
            }
            if (math.abs(a.FacetShade - b.FacetShade) > 18) return false;
            float3 nA = new float3(a.Normal.X, a.Normal.Y, a.Normal.Z);
            float3 nB = new float3(b.Normal.X, b.Normal.Y, b.Normal.Z);
            if (math.lengthsq(nA - nB) > 0.08f) return false;
            float3 aV0 = new float3(a.V0.X, a.V0.Y, a.V0.Z);
            float3 bV0 = new float3(b.V0.X, b.V0.Y, b.V0.Z);
            if (math.lengthsq(aV0 - bV0) >= 1e-6f) return false;
            float3 aV2 = new float3(a.V2.X, a.V2.Y, a.V2.Z);
            float3 bV1 = new float3(b.V1.X, b.V1.Y, b.V1.Z);
            return math.lengthsq(aV2 - bV1) < 1e-6f;
        }

        /// <summary>
        /// Ucgen dizisini Mesh.AllocateWritableMeshData tamponuna isci is parcaciginda (Burst) paketlemek uzere zamanlar.
        /// </summary>
        public static PendingChunkMeshPack SchedulePackChunkMeshDataJob(
            NativeArray<FacetedVoxelTriangle> triangles,
            int triangleCount,
            bool ownsTriangles = false,
            JobHandle dependsOn = default)
        {
            if (triangleCount <= 0 || !triangles.IsCreated)
            {
                if (ownsTriangles && triangles.IsCreated) triangles.Dispose();
                return default;
            }

            int vertCount = 0;
            for (int i = 0; i < triangleCount; i++)
            {
                if (i + 1 < triangleCount && CanShareQuadVerticesNative(in triangles, i))
                {
                    vertCount += 4;
                    i++;
                }
                else
                {
                    vertCount += 3;
                }
            }

            int indexCount = triangleCount * 3;
            bool useUInt32 = vertCount > 65532;
            UnityEngine.Mesh.MeshDataArray dataArray = default;
            bool hasDataArray = false;
            NativeArray<UnityEngine.Bounds> boundsOut = default;

            try
            {
                dataArray = UnityEngine.Mesh.AllocateWritableMeshData(1);
                hasDataArray = true;
                UnityEngine.Mesh.MeshData data = dataArray[0];
                data.SetVertexBufferParams(vertCount, UberVertexLayout);
                data.SetIndexBufferParams(indexCount, useUInt32 ? IndexFormat.UInt32 : IndexFormat.UInt16);
                boundsOut = new NativeArray<UnityEngine.Bounds>(1, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);

                var job = new PackChunkMeshDataJob
                {
                    Triangles = triangles,
                    TriangleCount = triangleCount,
                    VertexCount = vertCount,
                    UseUInt32Indices = useUInt32,
                    MeshData = data,
                    BoundsOut = boundsOut
                };

                JobHandle handle = job.Schedule(dependsOn);
                return new PendingChunkMeshPack
                {
                    Handle = handle,
                    MeshDataArray = dataArray,
                    Triangles = triangles,
                    BoundsOut = boundsOut,
                    TriangleCount = triangleCount,
                    VertexCount = vertCount,
                    IndexCount = indexCount,
                    OwnsTriangles = ownsTriangles,
                    HasMeshDataArray = true,
                    IsCreated = true
                };
            }
            catch
            {
                if (hasDataArray) dataArray.Dispose();
                if (boundsOut.IsCreated) boundsOut.Dispose();
                if (ownsTriangles && triangles.IsCreated) triangles.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Yonetilen ucgen listesini gecici NativeArray'e kopyalayarak Burst worker-thread MeshData paketleme isini zamanlar.
        /// </summary>
        public static PendingChunkMeshPack SchedulePackChunkMeshDataJob(
            List<FacetedVoxelTriangle> tris,
            JobHandle dependsOn = default)
        {
            if (tris == null || tris.Count == 0) return default;
            int count = tris.Count;
            NativeArray<FacetedVoxelTriangle> nativeTris = new NativeArray<FacetedVoxelTriangle>(
                count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < count; i++)
            {
                nativeTris[i] = tris[i];
            }
            return SchedulePackChunkMeshDataJob(nativeTris, count, ownsTriangles: true, dependsOn: dependsOn);
        }

        /// <summary>
        /// Tamamlanan Burst paketleme isini ana thread'de Mesh.ApplyAndDisposeWritableMeshData ile GPU Mesh'ine uygular
        /// ve tum gecici NativeArray / MeshDataArray kaynaklarini deterministik olarak serbest birakir.
        /// </summary>
        public static UnityEngine.Mesh ApplyWritableMeshDataToMesh(
            ref PendingChunkMeshPack pending,
            string meshName,
            UnityEngine.Mesh? targetMesh = null)
        {
            if (targetMesh != null) targetMesh.Clear();
            UnityEngine.Mesh mesh = targetMesh != null ? targetMesh : new UnityEngine.Mesh();
            mesh.name = meshName;

            if (!pending.IsCreated || pending.TriangleCount <= 0)
            {
                pending.Dispose();
                mesh.bounds = new UnityEngine.Bounds(UnityEngine.Vector3.zero, UnityEngine.Vector3.one);
                return mesh;
            }

            try
            {
                pending.Handle.Complete();
                UnityEngine.Bounds bounds = pending.BoundsOut[0];
                UnityEngine.Mesh.MeshData data = pending.MeshDataArray[0];
                data.subMeshCount = 1;
                data.SetSubMesh(
                    0,
                    new SubMeshDescriptor(0, pending.IndexCount, UnityEngine.MeshTopology.Triangles)
                    {
                        bounds = bounds,
                        vertexCount = pending.VertexCount
                    },
                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);

                UnityEngine.Mesh.MeshDataArray dataArray = pending.MeshDataArray;
                pending.HasMeshDataArray = false;
                pending.MeshDataArray = default;
                UnityEngine.Mesh.ApplyAndDisposeWritableMeshData(
                    dataArray,
                    mesh,
                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                mesh.bounds = bounds;
                return mesh;
            }
            finally
            {
                pending.Dispose();
            }
        }

        [BurstCompile]
        public struct BakeMeshColliderBurstJob : IJob
        {
            public UnityEngine.EntityId MeshEntityId;

            public void Execute()
            {
                UnityEngine.Physics.BakeMesh(MeshEntityId, false);
            }
        }

        /// <summary>
        /// Unity 6 PhysX BakeMesh API kullanarak MeshCollider BVH agacini arka plan is parcaciginda onceden pisirir;
        /// boylece mc.sharedMesh atamasi Ana Thread'de takilma (spike) yaratmaz.
        /// </summary>
        public static JobHandle ScheduleAsyncColliderBake(UnityEngine.Mesh mesh)
        {
            if (mesh == null || mesh.vertexCount < 3) return default;
            var job = new BakeMeshColliderBurstJob { MeshEntityId = mesh.GetEntityId() };
            return job.Schedule();
        }
#endif
    }
}
