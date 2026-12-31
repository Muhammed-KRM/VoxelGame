#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Contracts.Construction;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.Constants;
using Stratocraft.Voxel.Data;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// ActionTraceCategory.Collapse olaylari icin sabit 0-GC neden kodlari (DOK4 §7.1 &amp; Faz 4).
    /// </summary>
    public static class CollapseTraceReason
    {
        public const ushort AnchorLostVoxelUndermined = 1;
        public const ushort ZeroSupportUnconditionalCollapse = 2;
        public const ushort ConvexHullOverturnCollapse = 3;
        public const ushort DisconnectedFromGroundBfs = 4;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ushort PackChunkCoord16(int cx, int cz)
            => (ushort)(((cx & 0xFF) << 8) | (cz & 0xFF));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void RecordCollapseEvent(
            IActionTraceSink? sink,
            int frameIndex,
            int chunkCx,
            int chunkCz,
            int clusterIslandId,
            int groundedCount,
            int supportCount,
            int dynamicCount,
            ushort reasonCode,
            StructuralPieceKind targetKind = StructuralPieceKind.None,
            long utcTicks = 0L)
        {
            if (sink == null) return;
            ActionTraceEvent evt = ActionTraceEvent.Create(
                category: ActionTraceCategory.Collapse,
                frameIndex: frameIndex,
                targetId: clusterIslandId > 0 ? (uint)clusterIslandId : 0u,
                oldState: (byte)Math.Clamp(groundedCount, 0, 255),
                newState: (byte)Math.Clamp(supportCount, 0, 255),
                reasonCode: reasonCode,
                numericPayload: dynamicCount,
                outcome: ActionTraceOutcome.Executed,
                targetKindCode: (byte)targetKind,
                heldItemKindId: PackChunkCoord16(chunkCx, chunkCz),
                heldCount: (ushort)Math.Clamp(dynamicCount, 0, 65535),
                utcTicks: utcTicks);
            sink.Record(in evt);
        }
    }

    /// <summary>
    /// Dictionary&lt;(int cx, int cz), uint[]&gt; voksel yiginindan dogrudan (0 PhysX / 0 bayat MeshCollider)
    /// kati zemin dolulugu okuyan motor-bagimsiz IWorldVoxelReader gerceklestirimi.
    /// </summary>
    public sealed class ChunkMapWorldVoxelReader : IWorldVoxelReader
    {
        public Dictionary<(int cx, int cz), uint[]>? WorldChunks;

        public ChunkMapWorldVoxelReader(Dictionary<(int cx, int cz), uint[]>? worldChunks = null)
        {
            WorldChunks = worldChunks;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsSupportingTerrainVoxelRaw(uint raw, out byte materialId)
        {
            materialId = 0;
            if (raw == 0u || !VoxelBitUtility.IsPhysicallySolid(raw))
            {
                return false;
            }

            byte mat = VoxelBitUtility.GetMaterialId(raw);
            if (mat == MaterialIdCatalog.Air ||
                mat == MaterialIdCatalog.FiniteWaterSurface ||
                mat == MaterialIdCatalog.FiniteLavaSurface ||
                mat == MaterialIdCatalog.FiniteAcidSurface ||
                MaterialIdCatalog.IsNaturalTreeWoodMaterial(mat))
            {
                return false;
            }

            materialId = mat;
            return true;
        }

        public bool HasChunkLoadedAtWorldXZ(float worldX, float worldZ)
        {
            if (WorldChunks == null) return false;
            int cx = ((int)MathF.Floor(worldX)) >> 4;
            int cz = ((int)MathF.Floor(worldZ)) >> 4;
            return WorldChunks.TryGetValue((cx, cz), out uint[]? vox) && vox != null;
        }

        public bool TrySampleSolidMaterialAt(Vector3 worldPos, out byte materialId)
        {
            materialId = 0;
            if (WorldChunks == null) return false;

            int wx = (int)MathF.Floor(worldPos.X);
            int wy = (int)MathF.Floor(worldPos.Y);
            int wz = (int)MathF.Floor(worldPos.Z);
            if (wy < 1) return false;

            int cx = wx >> 4;
            int cz = wz >> 4;
            if (!WorldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return false;

            int maxY = vox.Length >> 8;
            if (wy >= maxY) return false;

            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            int col = (lz << 4) | lx;
            if (!IsSupportingTerrainVoxelRaw(vox[(wy << 8) | col], out byte mat))
            {
                return false;
            }

            // Surface Nets (Iso=64, Full=127) en ust kati vokselin yuzeyini wy + ~0.50m'de cizer.
            if (wy + 1 < maxY && VoxelBitUtility.GetShapeId(vox[(wy << 8) | col]) == 0)
            {
                if (!IsSupportingTerrainVoxelRaw(vox[((wy + 1) << 8) | col], out _) && (worldPos.Y - wy) > 0.55f)
                {
                    return false;
                }
            }

            materialId = mat;
            return true;
        }

        public bool TryTraceDownwardSolidVoxel(
            Vector3 startWorldPos,
            float maxDepthM,
            out float solidSurfaceY,
            out byte materialId)
        {
            solidSurfaceY = float.NegativeInfinity;
            materialId = 0;
            if (WorldChunks == null || maxDepthM < 0f) return false;

            int wx = (int)MathF.Floor(startWorldPos.X);
            int wz = (int)MathF.Floor(startWorldPos.Z);
            int cx = wx >> 4;
            int cz = wz >> 4;
            if (!WorldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return false;

            int maxY = vox.Length >> 8;
            int yStart = Math.Clamp((int)MathF.Floor(startWorldPos.Y), 1, maxY - 1);
            int yEnd = Math.Clamp((int)MathF.Floor(startWorldPos.Y - maxDepthM) - 1, 1, yStart);
            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            int col = (lz << 4) | lx;

            for (int gy = yStart; gy >= yEnd; gy--)
            {
                uint raw = vox[(gy << 8) | col];
                if (!IsSupportingTerrainVoxelRaw(raw, out byte mat)) continue;

                float topY;
                if (VoxelBitUtility.GetShapeId(raw) != 0)
                {
                    topY = gy + 1.0f;
                }
                else
                {
                    uint above = (gy + 1 < maxY) ? vox[((gy + 1) << 8) | col] : 0u;
                    int d = VoxelBitUtility.GetDensityOrLiquid(raw);
                    int dAbove = (above != 0u && VoxelBitUtility.GetShapeId(above) == 0 && IsSupportingTerrainVoxelRaw(above, out _))
                        ? VoxelBitUtility.GetDensityOrLiquid(above)
                        : 0;
                    float denom = MathF.Max(1f, d - dAbove);
                    float t = Math.Clamp((d - VoxelBitUtility.IsoDensity) / denom, 0.08f, 0.92f);
                    // Pit kazisi (MinVoxelY = Floor(botY)) durumunda gy + 1.0f tam blok tabanini, SurfaceNets'te gy + t yuzeyi temsil eder:
                    topY = dAbove == 0 && d >= VoxelBitUtility.FullDensity - 2 ? gy + 1.0f : gy + t;
                }

                solidSurfaceY = topY;
                materialId = mat;
                return true;
            }

            return false;
        }

        public int CarveAxisAlignedBoxAir(Vector3 minWorld, Vector3 maxWorld)
        {
            if (WorldChunks == null) return 0;

            int x0 = (int)MathF.Floor(MathF.Min(minWorld.X, maxWorld.X));
            int x1 = (int)MathF.Ceiling(MathF.Max(minWorld.X, maxWorld.X));
            int z0 = (int)MathF.Floor(MathF.Min(minWorld.Z, maxWorld.Z));
            int z1 = (int)MathF.Ceiling(MathF.Max(minWorld.Z, maxWorld.Z));
            int y0 = Math.Max(1, (int)MathF.Floor(MathF.Min(minWorld.Y, maxWorld.Y)));
            int y1 = Math.Max(y0, (int)MathF.Ceiling(MathF.Max(minWorld.Y, maxWorld.Y)));

            int carved = 0;
            for (int gx = x0; gx <= x1; gx++)
            {
                int cx = gx >> 4;
                int lx = gx - (cx << 4);
                for (int gz = z0; gz <= z1; gz++)
                {
                    int cz = gz >> 4;
                    if (!WorldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;
                    int lz = gz - (cz << 4);
                    int maxY = Math.Min(y1, (vox.Length >> 8) - 1);
                    for (int gy = y0; gy <= maxY; gy++)
                    {
                        int idx = (gy << 8) | (lz << 4) | lx;
                        if (vox[idx] != 0u)
                        {
                            vox[idx] = 0u;
                            carved++;
                        }
                    }
                }
            }
            return carved;
        }
    }

    /// <summary>
    /// Faz 4 (Bug #6): Bayat PhysX MeshCollider raycast yerine dogrudan IWorldVoxelReader uzerinden
    /// radye temel (ConcreteFoundationSlab), 1.10m cevre temel perdesi (ConcreteStemWall), kolon ve kagir duvar
    /// altindaki voksel dolulugunu okuyan 0-GC dogruluk motoru.
    /// </summary>
    public static class VoxelDirectGroundSupportEvaluator
    {
        public const float GroundLossTolM = 0.35f;
        public const float PitFloorMaxGapM = 0.96f;
        public const float TunnelStepM = 0.40f;
        public const int TunnelConsecVoidSteps = 4;
        public const float TunnelVoidRatioLimit = 0.60f;
        public const float SlabMinSupportRatio01 = 0.45f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsPointDirectlySupportedByVoxel(
            IWorldVoxelReader voxelReader,
            float worldX,
            float bottomY,
            float worldZ,
            bool allowPitExcavationSubVoxelBand)
        {
            float maxGap = allowPitExcavationSubVoxelBand ? PitFloorMaxGapM : GroundLossTolM;
            if (voxelReader.TrySampleSolidMaterialAt(new Vector3(worldX, bottomY - 0.12f, worldZ), out _) ||
                voxelReader.TrySampleSolidMaterialAt(new Vector3(worldX, bottomY - 0.34f, worldZ), out _))
            {
                return true;
            }

            if (voxelReader.TryTraceDownwardSolidVoxel(
                    new Vector3(worldX, bottomY + 0.05f, worldZ),
                    maxGap + 0.55f,
                    out float solidTopY,
                    out _))
            {
                return solidTopY >= bottomY - maxGap;
            }

            return false;
        }

        /// <summary>
        /// Yassi radye plak (ConcreteFoundationSlab) taban duzleminde 3x3 (9 nokta) dogrudan voksel taramasi (0-GC).
        /// </summary>
        public static GroundSupportProbeResult ProbeSlabGroundSupport3x3(
            IWorldVoxelReader voxelReader,
            in RigidStructurePiece slabPiece)
        {
            StructuralPieceSaveMigration.ComputePieceWorldHalfExtents(in slabPiece, out Vector3 worldHe);
            float botY = slabPiece.Position.Y - worldHe.Y;
            Quaternion q = slabPiece.Rotation.LengthSquared() > 1e-8f
                ? Quaternion.Normalize(slabPiece.Rotation)
                : Quaternion.Identity;
            Vector3 rightW = Vector3.Transform(Vector3.UnitX, q);
            Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, q);
            float offX = MathF.Max(0.05f, MathF.Abs(slabPiece.HalfExtents.X) * 0.85f);
            float offZ = MathF.Max(0.05f, MathF.Abs(slabPiece.HalfExtents.Z) * 0.85f);

            int solidPts = 0;
            for (int ix = -1; ix <= 1; ix++)
            {
                for (int iz = -1; iz <= 1; iz++)
                {
                    Vector3 pt = slabPiece.Position + rightW * (ix * offX) + fwdW * (iz * offZ);
                    if (IsPointDirectlySupportedByVoxel(voxelReader, pt.X, botY, pt.Z, allowPitExcavationSubVoxelBand: true))
                    {
                        solidPts++;
                    }
                }
            }

            return new GroundSupportProbeResult(sampledPoints: 9, supportedSolidPoints: solidPts, minSolidRatio: SlabMinSupportRatio01);
        }

        /// <summary>
        /// Verilen (x, y, z) taban noktasinin altinda HEM StaticAnchored (Flags &amp; 2) HEM DE
        /// altindaki vokseller gercekten dolu (!IsUndermined) olan bir betonarme radye plak olup olmadigini doner.
        /// Dizi sira bagimliligini %100 ortadan kaldirir!
        /// </summary>
        public static bool HasVoxelBackedAnchoredConcreteSlabUnder(
            IWorldVoxelReader voxelReader,
            ReadOnlySpan<RigidStructurePiece> pieces,
            ReadOnlySpan<byte> pieceRemoved,
            float x,
            float y,
            float z,
            int excludeIdx)
        {
            int count = pieces.Length;
            for (int i = 0; i < count; i++)
            {
                if (i == excludeIdx) continue;
                if ((uint)i < (uint)pieceRemoved.Length && pieceRemoved[i] != 0) continue;

                ref readonly RigidStructurePiece sp = ref pieces[i];
                if (sp.State != RigidTimberState.StaticAnchored || (sp.Flags & RigidStructurePiece.FlagGroundedAnchor) == 0)
                    continue;

                StructuralPieceKind sk = StructuralPieceSaveMigration.ResolvePieceStructuralKind(in sp);
                if (sk != StructuralPieceKind.ConcreteFoundationSlab)
                    continue;

                StructuralPieceSaveMigration.ComputePieceWorldHalfExtents(in sp, out Vector3 worldShe);
                float topY = sp.Position.Y + worldShe.Y;
                float botY = sp.Position.Y - worldShe.Y;
                if (y < botY - 0.10f || y > topY + 0.42f) continue;

                Quaternion invQ = Quaternion.Inverse(sp.Rotation.LengthSquared() > 1e-8f ? Quaternion.Normalize(sp.Rotation) : Quaternion.Identity);
                Vector3 local = Vector3.Transform(new Vector3(x - sp.Position.X, 0f, z - sp.Position.Z), invQ);
                if (MathF.Abs(local.X) <= MathF.Abs(sp.HalfExtents.X) + 0.08f &&
                    MathF.Abs(local.Z) <= MathF.Abs(sp.HalfExtents.Z) + 0.08f)
                {
                    if (!ProbeSlabGroundSupport3x3(voxelReader, in sp).IsUndermined)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Post-disi tum Flags &amp; 2 parcalar (ConcreteFoundationSlab, ConcreteStemWall, ConcreteColumn, SteelHColumn, MasonryWallBlock)
        /// icin dogrudan voksel tabanli alt-bosalma kontrolu (0-GC).
        /// </summary>
        public static bool IsGroundedNonPostPieceUnderminedByVoxels(
            IWorldVoxelReader voxelReader,
            ReadOnlySpan<RigidStructurePiece> pieces,
            ReadOnlySpan<byte> pieceRemoved,
            int pieceIndex,
            ReadOnlySpan<byte> pieceMaterialIds = default,
            ReadOnlySpan<byte> pieceRoles = default)
        {
            if ((uint)pieceIndex >= (uint)pieces.Length) return false;
            ref readonly RigidStructurePiece p = ref pieces[pieceIndex];
            byte matId = (uint)pieceIndex < (uint)pieceMaterialIds.Length ? pieceMaterialIds[pieceIndex] : (byte)0;
            byte roleByte = (uint)pieceIndex < (uint)pieceRoles.Length ? pieceRoles[pieceIndex] : (byte)0;
            StructuralPieceKind sKind = StructuralPieceSaveMigration.ResolvePieceStructuralKind(in p, matId, roleByte);

            StructuralPieceSaveMigration.ComputePieceWorldHalfExtents(in p, out Vector3 worldHe);
            float px = p.Position.X;
            float botY = p.Position.Y - worldHe.Y;
            float pz = p.Position.Z;
            bool isConcreteOrSteel = StructuralPieceKindCodec.IsConcreteKind(sKind) ||
                                     sKind is StructuralPieceKind.SteelHColumn or StructuralPieceKind.SteelDeck;

            // 1) Yassi radye plak / zemin dosemesi (ConcreteFoundationSlab / SteelDeck): 3x3 dogrudan voksel taramasi!
            if (sKind is StructuralPieceKind.ConcreteFoundationSlab or StructuralPieceKind.ConcreteSlabDeck or StructuralPieceKind.SteelDeck)
            {
                GroundSupportProbeResult probe = ProbeSlabGroundSupport3x3(voxelReader, in p);
                if (!probe.IsUndermined) return false;
                return !HasVoxelBackedAnchoredConcreteSlabUnder(voxelReader, pieces, pieceRemoved, px, botY, pz, pieceIndex);
            }

            // 2) Dusey kolon / pabuç (ConcreteColumn / SteelHColumn): 5 nokta taban + voksel-destekli radye kontrolu
            if (sKind is StructuralPieceKind.ConcreteColumn or StructuralPieceKind.SteelHColumn &&
                worldHe.Y >= MathF.Max(worldHe.X, worldHe.Z) * 1.40f)
            {
                if (HasVoxelBackedAnchoredConcreteSlabUnder(voxelReader, pieces, pieceRemoved, px, botY, pz, pieceIndex))
                {
                    return false;
                }

                float offX = worldHe.X * 0.85f;
                float offZ = worldHe.Z * 0.85f;
                int solidCount = 0;
                if (IsPointDirectlySupportedByVoxel(voxelReader, px, botY, pz, isConcreteOrSteel)) solidCount++;
                if (IsPointDirectlySupportedByVoxel(voxelReader, px - offX, botY, pz - offZ, isConcreteOrSteel)) solidCount++;
                if (IsPointDirectlySupportedByVoxel(voxelReader, px + offX, botY, pz - offZ, isConcreteOrSteel)) solidCount++;
                if (IsPointDirectlySupportedByVoxel(voxelReader, px - offX, botY, pz + offZ, isConcreteOrSteel)) solidCount++;
                if (IsPointDirectlySupportedByVoxel(voxelReader, px + offX, botY, pz + offZ, isConcreteOrSteel)) solidCount++;
                return solidCount < 3;
            }

            // 3) 1.10m cevre temel perdesi (ConcreteStemWall), kagir duvar ve yatay temel elemanlari:
            //    Uzun eksen boyunca 0.40m adimli tunel taramasi (4 ardisik bos = 1.60m veya >= %60 bosluk)
            Quaternion q = p.Rotation.LengthSquared() > 1e-8f ? Quaternion.Normalize(p.Rotation) : Quaternion.Identity;
            Vector3 heLocal = p.HalfExtents;
            Vector3 localLong = MathF.Abs(heLocal.X) >= MathF.Abs(heLocal.Z) ? Vector3.UnitX : Vector3.UnitZ;
            Vector3 axisW = Vector3.Transform(localLong, q);
            float longHalf = MathF.Max(MathF.Abs(heLocal.X), MathF.Abs(heLocal.Z));

            int consec = 0, maxConsec = 0, voidCount = 0, total = 0;
            for (float t = -longHalf; t <= longHalf + 0.001f; t += TunnelStepM)
            {
                Vector3 sp = new Vector3(px, botY, pz) + axisW * t;
                total++;
                bool supported = IsPointDirectlySupportedByVoxel(voxelReader, sp.X, botY, sp.Z, isConcreteOrSteel) ||
                                 HasVoxelBackedAnchoredConcreteSlabUnder(voxelReader, pieces, pieceRemoved, sp.X, botY, sp.Z, pieceIndex);
                if (!supported)
                {
                    consec++;
                    voidCount++;
                    if (consec > maxConsec) maxConsec = consec;
                }
                else
                {
                    consec = 0;
                }
            }

            return maxConsec >= TunnelConsecVoidSteps || (total > 0 && (float)voidCount / total >= TunnelVoidRatioLimit);
        }

        /// <summary>
        /// Verilen parca dilimindeki tum Flags &amp; 2 ankrajlarini dogrudan IWorldVoxelReader ile denetler;
        /// alti bosalanlarin Flags &amp;= ~2 ankrajini kaldirir ve ActionTraceCategory.Collapse olayi kaydeder.
        /// </summary>
        public static int StripUnderminedGroundAnchors(
            IWorldVoxelReader voxelReader,
            Span<RigidStructurePiece> pieces,
            ReadOnlySpan<byte> pieceRemoved = default,
            ReadOnlySpan<byte> pieceMaterialIds = default,
            ReadOnlySpan<byte> pieceRoles = default,
            IActionTraceSink? actionTraceSink = null,
            int frameIndex = 0)
        {
            int strippedCount = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                if ((uint)i < (uint)pieceRemoved.Length && pieceRemoved[i] != 0) continue;
                if (pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if ((pieces[i].Flags & RigidStructurePiece.FlagGroundedAnchor) == 0) continue;
                if (pieces[i].Kind == RigidTimberPieceKind.Post) continue;

                if (IsGroundedNonPostPieceUnderminedByVoxels(voxelReader, pieces, pieceRemoved, i, pieceMaterialIds, pieceRoles))
                {
                    byte matId = (uint)i < (uint)pieceMaterialIds.Length ? pieceMaterialIds[i] : (byte)0;
                    byte roleByte = (uint)i < (uint)pieceRoles.Length ? pieceRoles[i] : (byte)0;
                    StructuralPieceKind sKind = StructuralPieceSaveMigration.ResolvePieceStructuralKind(in pieces[i], matId, roleByte);
                    pieces[i].Flags &= unchecked((byte)~RigidStructurePiece.FlagGroundedAnchor);
                    strippedCount++;

                    int cx = ((int)MathF.Floor(pieces[i].Position.X)) >> 4;
                    int cz = ((int)MathF.Floor(pieces[i].Position.Z)) >> 4;
                    CollapseTraceReason.RecordCollapseEvent(
                        actionTraceSink,
                        frameIndex: frameIndex,
                        chunkCx: cx,
                        chunkCz: cz,
                        clusterIslandId: pieces[i].IslandId,
                        groundedCount: 1,
                        supportCount: 0,
                        dynamicCount: 0,
                        reasonCode: CollapseTraceReason.AnchorLostVoxelUndermined,
                        targetKind: sKind);
                }
            }
            return strippedCount;
        }
    }
}
