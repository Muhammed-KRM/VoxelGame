#nullable enable
using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using Stratocraft.Core.Math;

namespace Stratocraft.Networking.Replication
{
    /// <summary>
    /// Exact 32-Byte fixed binary header for deterministic structural collapse replication.
    /// Combined with 16 severed support piece IDs (16 x 2 B = 32 B), a 500-piece tower collapse
    /// replicates in a single 64-Byte reliable packet (&gt; 99.98% bandwidth savings vs streaming 500 rigid bodies!).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct StructureCollapseNetHeader
    {
        public const int ByteSize = 32;

        public readonly uint StructureGroupId;
        public readonly uint CollapseServerTick;
        public readonly uint DeterministicImpulseSeed;
        public readonly FixedQ20_12 EpicenterX;
        public readonly FixedQ20_12 EpicenterY;
        public readonly FixedQ20_12 EpicenterZ;
        public readonly short ImpulseDirQuantizedX;
        public readonly short ImpulseDirQuantizedY;
        public readonly short ImpulseDirQuantizedZ;
        public readonly ushort SeveredPieceCount;

        public StructureCollapseNetHeader(
            uint structureGroupId,
            uint collapseServerTick,
            uint deterministicImpulseSeed,
            FixedQ20_12 epicenterX,
            FixedQ20_12 epicenterY,
            FixedQ20_12 epicenterZ,
            short impulseDirQuantizedX,
            short impulseDirQuantizedY,
            short impulseDirQuantizedZ,
            ushort severedPieceCount)
        {
            StructureGroupId = structureGroupId;
            CollapseServerTick = collapseServerTick;
            DeterministicImpulseSeed = deterministicImpulseSeed;
            EpicenterX = epicenterX;
            EpicenterY = epicenterY;
            EpicenterZ = epicenterZ;
            ImpulseDirQuantizedX = impulseDirQuantizedX;
            ImpulseDirQuantizedY = impulseDirQuantizedY;
            ImpulseDirQuantizedZ = impulseDirQuantizedZ;
            SeveredPieceCount = severedPieceCount;
        }

        public Vector3 EpicenterWorld => new Vector3(EpicenterX.ToFloat(), EpicenterY.ToFloat(), EpicenterZ.ToFloat());

        public Vector3 ImpulseDirectionNormalized
        {
            get
            {
                Vector3 v = new Vector3(
                    ImpulseDirQuantizedX / 32767.0f,
                    ImpulseDirQuantizedY / 32767.0f,
                    ImpulseDirQuantizedZ / 32767.0f);
                float lenSq = v.LengthSquared();
                return lenSq > 1e-6f ? (v / MathF.Sqrt(lenSq)) : new Vector3(0.0f, -1.0f, 0.0f);
            }
        }
    }

    /// <summary>
    /// Post-collapse settled debris resting pose record sent once after 3.0 s XPBD sleep stabilization.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct SettledDebrisAnchorRecord
    {
        public const int ByteSize = 16;

        public readonly ushort PieceId;
        public readonly ushort QuantizedYaw16;
        public readonly FixedQ20_12 SettledX;
        public readonly FixedQ20_12 SettledY;
        public readonly FixedQ20_12 SettledZ;

        public SettledDebrisAnchorRecord(ushort pieceId, ushort quantizedYaw16, FixedQ20_12 x, FixedQ20_12 y, FixedQ20_12 z)
        {
            PieceId = pieceId;
            QuantizedYaw16 = quantizedYaw16;
            SettledX = x;
            SettledY = y;
            SettledZ = z;
        }
    }

    /// <summary>
    /// Zero-GC wire codec and deterministic impulse replay evaluator for <see cref="StructureCollapseNetHeader"/>.
    /// </summary>
    public static class StructureCollapseNetEvent
    {
        public const int NaiveTransformBytesPerPiece = 28; // Vector3 (12B) + Quaternion (16B)

        /// <summary>
        /// Encodes a deterministic collapse event [32 B Header + K x 2 B SeveredPieceIds] into <paramref name="dst"/> (0 B GC).
        /// For 16 severed load-bearing pieces, output is exact 64 Bytes!
        /// </summary>
        public static int Encode(
            uint structureGroupId,
            uint collapseServerTick,
            uint deterministicImpulseSeed,
            Vector3 epicenterWorld,
            Vector3 impulseDirection,
            ReadOnlySpan<ushort> severedPieceIds,
            Span<byte> dst)
        {
            int count = Math.Min(512, severedPieceIds.Length);
            int totalBytes = StructureCollapseNetHeader.ByteSize + (count * sizeof(ushort));
            if (dst.Length < totalBytes)
            {
                return -1;
            }

            float dirLenSq = impulseDirection.LengthSquared();
            Vector3 normDir = dirLenSq > 1e-6f ? (impulseDirection / MathF.Sqrt(dirLenSq)) : new Vector3(0.0f, -1.0f, 0.0f);

            short qx = (short)Math.Clamp((int)MathF.Round(normDir.X * 32767.0f), short.MinValue, short.MaxValue);
            short qy = (short)Math.Clamp((int)MathF.Round(normDir.Y * 32767.0f), short.MinValue, short.MaxValue);
            short qz = (short)Math.Clamp((int)MathF.Round(normDir.Z * 32767.0f), short.MinValue, short.MaxValue);

            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(0, 4), structureGroupId);
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(4, 4), collapseServerTick);
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(8, 4), deterministicImpulseSeed);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(12, 4), FixedQ20_12.FromFloat(epicenterWorld.X).Raw);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(16, 4), FixedQ20_12.FromFloat(epicenterWorld.Y).Raw);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(20, 4), FixedQ20_12.FromFloat(epicenterWorld.Z).Raw);
            BinaryPrimitives.WriteInt16LittleEndian(dst.Slice(24, 2), qx);
            BinaryPrimitives.WriteInt16LittleEndian(dst.Slice(26, 2), qy);
            BinaryPrimitives.WriteInt16LittleEndian(dst.Slice(28, 2), qz);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(30, 2), (ushort)count);

            int offset = StructureCollapseNetHeader.ByteSize;
            for (int i = 0; i < count; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(offset, 2), severedPieceIds[i]);
                offset += 2;
            }

            return totalBytes;
        }

        public static bool TryDecode(
            ReadOnlySpan<byte> src,
            Span<ushort> outSeveredPieceIds,
            out StructureCollapseNetHeader header,
            out int severedCount)
        {
            header = default;
            severedCount = 0;

            if (src.Length < StructureCollapseNetHeader.ByteSize)
            {
                return false;
            }

            uint groupId = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(0, 4));
            uint tick = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(4, 4));
            uint seed = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(8, 4));
            var ex = new FixedQ20_12(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(12, 4)));
            var ey = new FixedQ20_12(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(16, 4)));
            var ez = new FixedQ20_12(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(20, 4)));
            short qx = BinaryPrimitives.ReadInt16LittleEndian(src.Slice(24, 2));
            short qy = BinaryPrimitives.ReadInt16LittleEndian(src.Slice(26, 2));
            short qz = BinaryPrimitives.ReadInt16LittleEndian(src.Slice(28, 2));
            ushort count = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(30, 2));

            if (src.Length < StructureCollapseNetHeader.ByteSize + (count * 2) || outSeveredPieceIds.Length < count)
            {
                return false;
            }

            header = new StructureCollapseNetHeader(groupId, tick, seed, ex, ey, ez, qx, qy, qz, count);

            int offset = StructureCollapseNetHeader.ByteSize;
            for (int i = 0; i < count; i++)
            {
                outSeveredPieceIds[i] = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(offset, 2));
                offset += 2;
            }

            severedCount = count;
            return true;
        }

        /// <summary>
        /// Deterministically computes identical initial collapse impulse velocity for every piece in a structure
        /// across Server and all Clients from <see cref="StructureCollapseNetHeader"/> using fixed-point integer hashes (0 B GC).
        /// </summary>
        public static Vector3 EvaluateDeterministicPieceImpulse(
            in StructureCollapseNetHeader header,
            ushort pieceId,
            Vector3 piecePositionWorld)
        {
            uint mix = header.DeterministicImpulseSeed ^ ((uint)pieceId * 0x9E3779B9u) ^ header.CollapseServerTick;
            mix ^= mix >> 16;
            mix *= 0x85EBCA6Bu;
            mix ^= mix >> 13;
            mix *= 0xC2B2AE35u;
            mix ^= mix >> 16;

            float jitterX = (((int)(mix & 0xFFu) - 128) / 128.0f) * 0.65f;
            float jitterZ = (((int)((mix >> 8) & 0xFFu) - 128) / 128.0f) * 0.65f;
            float magScale = 2.5f + (((mix >> 16) & 0xFFu) / 255.0f) * 2.0f;

            Vector3 radial = piecePositionWorld - header.EpicenterWorld;
            float rLenSq = radial.LengthSquared();
            Vector3 radialDir = rLenSq > 1e-4f ? (radial / MathF.Sqrt(rLenSq)) : Vector3.UnitY;

            Vector3 dir = (header.ImpulseDirectionNormalized * 0.7f) + (radialDir * 0.3f) + new Vector3(jitterX, 0.25f, jitterZ);
            return dir * magScale;
        }

        /// <summary>
        /// Computes bandwidth savings percentage compared to 1 second of 30 Hz rigid-body transform streaming.
        /// </summary>
        public static float ComputeBandwidthSavingsPercent(int totalFallingPieces, int collapseEventBytes, int streamHz = 30)
        {
            long naiveBytesPerSec = (long)Math.Max(1, totalFallingPieces) * NaiveTransformBytesPerPiece * Math.Max(1, streamHz);
            double ratio = 1.0 - ((double)collapseEventBytes / naiveBytesPerSec);
            return (float)(Math.Clamp(ratio, 0.0, 1.0) * 100.0);
        }
    }
}
