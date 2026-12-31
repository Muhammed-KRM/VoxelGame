#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Contracts.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Faz 4 (Bug #5a — DOK4 §7.1): Ayrik betonarme/kagir tugla ve kesme tas bloklari icin
    /// 0-GC, 0-VRAM su-gecirmez 26-yuzeyli (44 ucgen) 45-derece pahli (chamfered) prizma +
    /// gomulu harc yatagi/dusey derz cekirdegi (12 ucgen) ureticisi.
    /// </summary>
    public static class MasonryBrickMeshBuilder
    {
        public const float DefaultBevelMeters = 0.010f;
        public const float MinBevelMeters = 0.008f;
        public const float MaxBevelMeters = 0.012f;
        public const float DefaultJointHalfGapMeters = 0.0045f;
        public const float DryJointHalfGapMeters = 0.0025f;
        public const float DefaultMortarFacadeRecessMeters = 0.009f;
        public const int ChamferedBrickBodyTriangleCount = 44;
        public const int MortarCoreTriangleCount = 12;

        private const float InvSqrt2 = 0.70710678f;
        private const float InvSqrt3 = 0.57735027f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte ResolveBoxGeometryShapeKind(RigidTimberPieceKind kind)
            => kind == RigidTimberPieceKind.MasonryBlock ? (byte)2 : (byte)1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte ResolveBoxGeometryShapeKind(StructuralPieceKind kind)
            => kind is StructuralPieceKind.MasonryWallBlock or StructuralPieceKind.MasonryPier ? (byte)2 : (byte)1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldEmitDiscreteBeveledBrick(RigidTimberPieceKind kind, byte structuralMetaFlags, int plankStripCount = 1)
            => kind == RigidTimberPieceKind.MasonryBlock
               && plankStripCount <= 1
               && (structuralMetaFlags & (byte)PieceStructuralMetaFlags.IsMacroWallPanel) == 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldEmitDiscreteBeveledBrick(StructuralPieceKind kind, byte structuralMetaFlags, int plankStripCount = 1)
            => kind is StructuralPieceKind.MasonryWallBlock or StructuralPieceKind.MasonryPier
               && plankStripCount <= 1
               && (structuralMetaFlags & (byte)PieceStructuralMetaFlags.IsMacroWallPanel) == 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte ResolveMortarVisualMaterialId(byte mortarType)
            => (MortarType)mortarType is MortarType.Clay or MortarType.CobMud or MortarType.RammedEarthCompact
                ? MaterialIdCatalog.AdobeBrickBlock
                : MaterialIdCatalog.LimeWashPlaster;

        public static void ResolveBrickAxesAndDimensions(
            Vector3 nominalHalfExtents,
            Quaternion localToWorldRot,
            byte mortarType,
            out int facadeAxis,
            out int headAxis,
            out int bedAxis,
            out Vector3 brickOuterHalf,
            out float bevelMeters,
            out Vector3 mortarCoreHalf)
        {
            float hx = MathF.Max(0.025f, MathF.Abs(nominalHalfExtents.X));
            float hy = MathF.Max(0.025f, MathF.Abs(nominalHalfExtents.Y));
            float hz = MathF.Max(0.025f, MathF.Abs(nominalHalfExtents.Z));
            Quaternion q = localToWorldRot.LengthSquared() > 1e-6f ? Quaternion.Normalize(localToWorldRot) : Quaternion.Identity;

            float upX = MathF.Abs(Vector3.Transform(Vector3.UnitX, q).Y);
            float upY = MathF.Abs(Vector3.Transform(Vector3.UnitY, q).Y);
            float upZ = MathF.Abs(Vector3.Transform(Vector3.UnitZ, q).Y);

            if (upZ > upY && upZ >= upX)
            {
                bedAxis = 2;
                facadeAxis = 0;
                headAxis = 1;
            }
            else if (upX > upY && upX > upZ)
            {
                bedAxis = 0;
                facadeAxis = hy <= hz ? 1 : 2;
                headAxis = facadeAxis == 1 ? 2 : 1;
            }
            else
            {
                bedAxis = 1;
                facadeAxis = hx < hz * 0.85f ? 0 : 2;
                headAxis = facadeAxis == 0 ? 2 : 0;
            }

            float minHe = MathF.Min(hx, MathF.Min(hy, hz));
            bevelMeters = MathF.Min(MaxBevelMeters, MathF.Max(0.002f, MathF.Min(DefaultBevelMeters, minHe * 0.20f)));
            float jointHalfGap = MathF.Min(mortarType != 0 ? DefaultJointHalfGapMeters : DryJointHalfGapMeters, minHe * 0.12f);

            Span<float> nom = stackalloc float[3] { hx, hy, hz };
            Span<float> outer = stackalloc float[3] { hx, hy, hz };
            outer[headAxis] = MathF.Max(bevelMeters + 0.004f, nom[headAxis] - jointHalfGap);
            outer[bedAxis] = MathF.Max(bevelMeters + 0.004f, nom[bedAxis] - jointHalfGap);
            outer[facadeAxis] = nom[facadeAxis];
            brickOuterHalf = new Vector3(outer[0], outer[1], outer[2]);

            float recess = MathF.Min(DefaultMortarFacadeRecessMeters, nom[facadeAxis] * 0.25f);
            Span<float> core = stackalloc float[3];
            core[headAxis] = MathF.Max(0.010f, nom[headAxis] - 0.0002f);
            core[bedAxis] = MathF.Max(0.010f, nom[bedAxis] - 0.0002f);
            core[facadeAxis] = MathF.Max(0.010f, nom[facadeAxis] - recess);
            mortarCoreHalf = new Vector3(core[0], core[1], core[2]);
        }

        public static void EmitBeveledMasonryBlock(
            Vector3 nominalHalfExtents,
            Quaternion localToWorldRot,
            byte brickMaterialId,
            byte mortarType,
            uint pieceSeed,
            List<FacetedVoxelTriangle> dst)
        {
            byte matId = brickMaterialId != 0 ? brickMaterialId : MaterialIdCatalog.FiredClayBrick;
            ResolveBrickAxesAndDimensions(
                nominalHalfExtents, localToWorldRot, mortarType,
                out _, out _, out int bedAxis, out Vector3 outer, out float bevel, out Vector3 mortarHalf);

            int toneDelta = ComputeDeterministicBrickToneDelta(pieceSeed);
            byte shadeTop = ClampByte(222 + toneDelta);
            byte shadeBot = ClampByte(158 + toneDelta);
            byte shadeSideA = ClampByte(210 + toneDelta);
            byte shadeSideB = ClampByte(202 + toneDelta);
            byte shadeBevelHi = ClampByte(228 + toneDelta);
            byte shadeBevelMid = ClampByte(198 + toneDelta);
            byte shadeBevelLo = ClampByte(176 + toneDelta);

            float ox = outer.X, oy = outer.Y, oz = outer.Z;
            float ix = MathF.Max(0.002f, ox - bevel);
            float iy = MathF.Max(0.002f, oy - bevel);
            float iz = MathF.Max(0.002f, oz - bevel);

            EmitQuadOutward(dst, new Vector3(ox, -iy, -iz), new Vector3(ox, iy, -iz), new Vector3(ox, iy, iz), new Vector3(ox, -iy, iz), Vector3.UnitX, matId, bedAxis == 0 ? shadeTop : shadeSideA, 255);
            EmitQuadOutward(dst, new Vector3(-ox, -iy, iz), new Vector3(-ox, iy, iz), new Vector3(-ox, iy, -iz), new Vector3(-ox, -iy, -iz), -Vector3.UnitX, matId, bedAxis == 0 ? shadeBot : shadeSideB, 255);
            EmitQuadOutward(dst, new Vector3(-ix, oy, -iz), new Vector3(-ix, oy, iz), new Vector3(ix, oy, iz), new Vector3(ix, oy, -iz), Vector3.UnitY, matId, bedAxis == 1 ? shadeTop : shadeSideA, 255);
            EmitQuadOutward(dst, new Vector3(-ix, -oy, iz), new Vector3(-ix, -oy, -iz), new Vector3(ix, -oy, -iz), new Vector3(ix, -oy, iz), -Vector3.UnitY, matId, bedAxis == 1 ? shadeBot : shadeSideB, 255);
            EmitQuadOutward(dst, new Vector3(-ix, -iy, oz), new Vector3(ix, -iy, oz), new Vector3(ix, iy, oz), new Vector3(-ix, iy, oz), Vector3.UnitZ, matId, bedAxis == 2 ? shadeTop : shadeSideA, 255);
            EmitQuadOutward(dst, new Vector3(ix, -iy, -oz), new Vector3(-ix, -iy, -oz), new Vector3(-ix, iy, -oz), new Vector3(ix, iy, -oz), -Vector3.UnitZ, matId, bedAxis == 2 ? shadeBot : shadeSideB, 255);

            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    byte sh = ResolveBevelShade(bedAxis, sx, sy, 0, shadeBevelHi, shadeBevelMid, shadeBevelLo);
                    EmitQuadOutward(dst, new Vector3(sx * ox, sy * iy, -iz), new Vector3(sx * ox, sy * iy, iz), new Vector3(sx * ix, sy * oy, iz), new Vector3(sx * ix, sy * oy, -iz), new Vector3(sx * InvSqrt2, sy * InvSqrt2, 0f), matId, sh, 232);
                }
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    byte sh = ResolveBevelShade(bedAxis, sx, 0, sz, shadeBevelHi, shadeBevelMid, shadeBevelLo);
                    EmitQuadOutward(dst, new Vector3(sx * ox, -iy, sz * iz), new Vector3(sx * ox, iy, sz * iz), new Vector3(sx * ix, iy, sz * oz), new Vector3(sx * ix, -iy, sz * oz), new Vector3(sx * InvSqrt2, 0f, sz * InvSqrt2), matId, sh, 232);
                }
            }

            for (int sy = -1; sy <= 1; sy += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    byte sh = ResolveBevelShade(bedAxis, 0, sy, sz, shadeBevelHi, shadeBevelMid, shadeBevelLo);
                    EmitQuadOutward(dst, new Vector3(-ix, sy * oy, sz * iz), new Vector3(ix, sy * oy, sz * iz), new Vector3(ix, sy * iy, sz * oz), new Vector3(-ix, sy * iy, sz * oz), new Vector3(0f, sy * InvSqrt2, sz * InvSqrt2), matId, sh, 232);
                }
            }

            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        byte sh = ResolveBevelShade(bedAxis, sx, sy, sz, shadeBevelHi, shadeBevelMid, shadeBevelLo);
                        EmitTriOutward(dst,
                            new Vector3(sx * ox, sy * iy, sz * iz),
                            new Vector3(sx * ix, sy * oy, sz * iz),
                            new Vector3(sx * ix, sy * iy, sz * oz),
                            new Vector3(sx * InvSqrt3, sy * InvSqrt3, sz * InvSqrt3),
                            matId, sh, 224);
                    }
                }
            }

            if (mortarType != 0)
            {
                EmitAxisBox(dst, -mortarHalf, mortarHalf, ResolveMortarVisualMaterialId(mortarType), 196, 168);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ComputeDeterministicBrickToneDelta(uint seed)
        {
            if (seed == 0u) return 0;
            uint h = seed * 2654435761u;
            h ^= h >> 16;
            h *= 0x7feb352du;
            h ^= h >> 15;
            return (int)(h % 33u) - 16;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte ResolveBevelShade(int bedAxis, int sx, int sy, int sz, byte hi, byte mid, byte lo)
        {
            int bedSign = bedAxis == 0 ? sx : (bedAxis == 2 ? sz : sy);
            return bedSign > 0 ? hi : (bedSign < 0 ? lo : mid);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte ClampByte(int val) => (byte)(val < 0 ? 0 : (val > 255 ? 255 : val));

        private static void EmitAxisBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max, byte matId, byte shade, byte ao)
        {
            EmitQuadOutward(dst, new Vector3(min.X, min.Y, min.Z), new Vector3(min.X, max.Y, min.Z), new Vector3(max.X, max.Y, min.Z), new Vector3(max.X, min.Y, min.Z), -Vector3.UnitZ, matId, shade, ao);
            EmitQuadOutward(dst, new Vector3(max.X, min.Y, max.Z), new Vector3(max.X, max.Y, max.Z), new Vector3(min.X, max.Y, max.Z), new Vector3(min.X, min.Y, max.Z), Vector3.UnitZ, matId, shade, ao);
            EmitQuadOutward(dst, new Vector3(min.X, min.Y, max.Z), new Vector3(min.X, max.Y, max.Z), new Vector3(min.X, max.Y, min.Z), new Vector3(min.X, min.Y, min.Z), -Vector3.UnitX, matId, shade, ao);
            EmitQuadOutward(dst, new Vector3(max.X, min.Y, min.Z), new Vector3(max.X, max.Y, min.Z), new Vector3(max.X, max.Y, max.Z), new Vector3(max.X, min.Y, max.Z), Vector3.UnitX, matId, shade, ao);
            EmitQuadOutward(dst, new Vector3(min.X, max.Y, min.Z), new Vector3(min.X, max.Y, max.Z), new Vector3(max.X, max.Y, max.Z), new Vector3(max.X, max.Y, min.Z), Vector3.UnitY, matId, shade, ao);
            EmitQuadOutward(dst, new Vector3(min.X, min.Y, max.Z), new Vector3(min.X, min.Y, min.Z), new Vector3(max.X, min.Y, min.Z), new Vector3(max.X, min.Y, max.Z), -Vector3.UnitY, matId, shade, ao);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void EmitQuadOutward(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outwardNormal, byte matId, byte shade, byte ao)
        {
            EmitTriOutward(dst, a, b, c, outwardNormal, matId, shade, ao);
            EmitTriOutward(dst, a, c, d, outwardNormal, matId, shade, ao);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void EmitTriOutward(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 outwardNormal, byte matId, byte shade, byte ao)
        {
            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (cross.LengthSquared() <= 1e-12f) return;
            bool flip = Vector3.Dot(cross, outwardNormal) < 0f;
            dst.Add(new FacetedVoxelTriangle
            {
                V0 = a,
                V1 = flip ? c : b,
                V2 = flip ? b : c,
                Normal = outwardNormal,
                MaterialId = matId,
                Temperature = 0,
                FacetShade = shade,
                AmbientOcclusion = ao
            });
        }
    }
}
