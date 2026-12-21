#nullable enable
using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Constants;
using Stratocraft.Core.NativeBridge;
using Stratocraft.Networking.Wire;

namespace Stratocraft.Networking.Replication
{
    public readonly struct VoxelEditNetEntry
    {
        public readonly ushort LocalVoxelIndex12; // 0..4095 within 16x16x16 Sub-Chunk
        public readonly uint VoxelValue32;

        public VoxelEditNetEntry(ushort localVoxelIndex12, uint voxelValue32)
        {
            LocalVoxelIndex12 = (ushort)(localVoxelIndex12 & 0x0FFF);
            VoxelValue32 = voxelValue32;
        }
    }

    /// <summary>
    /// Authoritative voxel chunk delta streamer &amp; rate-limited token-bucket scheduler combining:
    /// 1. 12-Byte <c>ChunkPristineBitmask64</c> fast-path (0 voxel bytes transmitted for untouched procedural chunks),
    /// 2. <c>Seed-Delta XOR</c> + Sparse Run-Length Encoding (RLE) + LZ4 compression (Native C++20 SIMD
    ///    <see cref="StratocraftNativeBindings.CompressChunkLz4"/> when loaded, or standard zero-GC Pure-C# LZ4 block codec)
    ///    sealed with 64-bit XXH64 integrity verification,
    /// 3. Live 66-Byte (for 10 edits) <c>VoxelEditBatchNetPacket</c> incremental excavation/placement sync,
    /// 4. Per-client 128 KB/s token-bucket bandwidth governor with 0 B steady-state GC.
    /// </summary>
    public sealed class VoxelChunkDeltaStreamer
    {
        public const int SubChunkVoxelCount = StratocraftConstants.VoxelsPerSubChunk; // 4096
        public const int RawSubChunkBytes = SubChunkVoxelCount * sizeof(uint);        // 16384 B
        public const int ChunkDeltaHeaderBytes = 18; // [ChunkX:2B][ChunkZ:2B][SubY:1B][CodecFlags:1B][RleByteLen:4B][Xxh64:8B]

        private const byte CodecFlagNativeLz4 = 0x01;
        private const byte CodecFlagPureRle = 0x02;
        private const byte CodecFlagManagedLz4 = 0x03;

        private static readonly bool IsNativeLz4Available = ProbeNativeLibrary();

        // Pre-allocated zero-GC scratch buffers per streamer instance
        private readonly byte[] _rleScratch = new byte[RawSubChunkBytes + 2048];
        private readonly byte[] _lz4Scratch = new byte[RawSubChunkBytes + 2048];
        private readonly int[] _lz4HashTable = new int[4096];
        private readonly int[] _clientTokenBucketsBytes;
        private readonly int _maxBytesPerSecondPerClient;

        public static bool UsingNativeSimdLz4 => IsNativeLz4Available;

        public VoxelChunkDeltaStreamer(int maxClients = 1024, int maxBytesPerSecondPerClient = 128 * 1024)
        {
            int cap = Math.Max(8, maxClients + 1);
            _clientTokenBucketsBytes = new int[cap];
            _maxBytesPerSecondPerClient = Math.Max(16 * 1024, maxBytesPerSecondPerClient);
            for (int i = 0; i < cap; i++)
            {
                _clientTokenBucketsBytes[i] = _maxBytesPerSecondPerClient;
            }
        }

        public void RefillClientTokenBuckets(float deltaSeconds)
        {
            int addBytes = Math.Max(1, (int)(_maxBytesPerSecondPerClient * Math.Clamp(deltaSeconds, 0.0f, 1.0f)));
            for (int i = 0; i < _clientTokenBucketsBytes.Length; i++)
            {
                int next = _clientTokenBucketsBytes[i] + addBytes;
                _clientTokenBucketsBytes[i] = next > _maxBytesPerSecondPerClient ? _maxBytesPerSecondPerClient : next;
            }
        }

        public bool TryConsumeClientStreamBudget(ushort clientNetId, int payloadBytes)
        {
            if (clientNetId >= _clientTokenBucketsBytes.Length)
            {
                return false;
            }

            if (_clientTokenBucketsBytes[clientNetId] < payloadBytes)
            {
                return false;
            }

            _clientTokenBucketsBytes[clientNetId] -= payloadBytes;
            return true;
        }

        /// <summary>
        /// Encodes 64 untouched procedural chunk statuses into a single 12-Byte packet (100% voxel payload savings).
        /// </summary>
        public static int EncodePristineChunkBitmask64(short originChunkX, short originChunkZ, ulong pristineBitmask64, Span<byte> dst12)
        {
            if (dst12.Length < 12)
            {
                return -1;
            }

            BinaryPrimitives.WriteInt16LittleEndian(dst12.Slice(0, 2), originChunkX);
            BinaryPrimitives.WriteInt16LittleEndian(dst12.Slice(2, 2), originChunkZ);
            BinaryPrimitives.WriteUInt64LittleEndian(dst12.Slice(4, 8), pristineBitmask64);
            return 12;
        }

        public static bool TryDecodePristineChunkBitmask64(
            ReadOnlySpan<byte> src,
            out short originChunkX,
            out short originChunkZ,
            out ulong pristineBitmask64)
        {
            if (src.Length < 12)
            {
                originChunkX = 0;
                originChunkZ = 0;
                pristineBitmask64 = 0UL;
                return false;
            }

            originChunkX = BinaryPrimitives.ReadInt16LittleEndian(src.Slice(0, 2));
            originChunkZ = BinaryPrimitives.ReadInt16LittleEndian(src.Slice(2, 2));
            pristineBitmask64 = BinaryPrimitives.ReadUInt64LittleEndian(src.Slice(4, 8));
            return true;
        }

        /// <summary>
        /// Compresses a modified 16x16x16 (4,096 uint32 = 16 KB) Sub-Chunk via Seed-Delta XOR + Sparse RLE + LZ4
        /// and seals it with a 64-bit XXH64 checksum (0 B steady-state GC).
        /// </summary>
        public unsafe int EncodeSubChunkSeedDeltaLz4(
            short chunkX,
            short chunkZ,
            byte subChunkY,
            ReadOnlySpan<uint> currentVoxels4096,
            ReadOnlySpan<uint> seedBaselineVoxels4096,
            Span<byte> dstPacket)
        {
            if (currentVoxels4096.Length < SubChunkVoxelCount ||
                seedBaselineVoxels4096.Length < SubChunkVoxelCount ||
                dstPacket.Length < ChunkDeltaHeaderBytes + 16)
            {
                return -1;
            }

            int rleBytes = EncodeXorSparseRle(currentVoxels4096, seedBaselineVoxels4096, _rleScratch);
            if (rleBytes <= 0)
            {
                return -1;
            }

            byte codecFlag = CodecFlagPureRle;
            ulong xxh64;
            int compressedBodyLen;

            if (IsNativeLz4Available)
            {
                fixed (byte* pRle = _rleScratch)
                fixed (byte* pLz4 = _lz4Scratch)
                {
                    ulong nativeHash = 0UL;
                    int lz4Len = StratocraftNativeBindings.CompressChunkLz4(
                        pRle,
                        rleBytes,
                        pLz4,
                        _lz4Scratch.Length,
                        &nativeHash);

                    if (lz4Len > 0 && ChunkDeltaHeaderBytes + lz4Len <= dstPacket.Length)
                    {
                        codecFlag = CodecFlagNativeLz4;
                        xxh64 = nativeHash;
                        compressedBodyLen = lz4Len;
                        _lz4Scratch.AsSpan(0, lz4Len).CopyTo(dstPacket.Slice(ChunkDeltaHeaderBytes, lz4Len));
                    }
                    else
                    {
                        xxh64 = StratocraftNativeBindings.ComputeXxh64(pRle, rleBytes, 0x53431453UL);
                        compressedBodyLen = rleBytes;
                        if (ChunkDeltaHeaderBytes + compressedBodyLen > dstPacket.Length)
                        {
                            return -1;
                        }
                        _rleScratch.AsSpan(0, rleBytes).CopyTo(dstPacket.Slice(ChunkDeltaHeaderBytes, rleBytes));
                    }
                }
            }
            else
            {
                xxh64 = ComputePureXxh64Fallback(_rleScratch.AsSpan(0, rleBytes));
                int managedLz4Len = CompressLz4BlockManaged(_rleScratch.AsSpan(0, rleBytes), _lz4Scratch, _lz4HashTable);
                if (managedLz4Len > 0 && managedLz4Len < rleBytes && ChunkDeltaHeaderBytes + managedLz4Len <= dstPacket.Length)
                {
                    codecFlag = CodecFlagManagedLz4;
                    compressedBodyLen = managedLz4Len;
                    _lz4Scratch.AsSpan(0, managedLz4Len).CopyTo(dstPacket.Slice(ChunkDeltaHeaderBytes, managedLz4Len));
                }
                else
                {
                    compressedBodyLen = rleBytes;
                    if (ChunkDeltaHeaderBytes + compressedBodyLen > dstPacket.Length)
                    {
                        return -1;
                    }
                    _rleScratch.AsSpan(0, rleBytes).CopyTo(dstPacket.Slice(ChunkDeltaHeaderBytes, rleBytes));
                }
            }

            BinaryPrimitives.WriteInt16LittleEndian(dstPacket.Slice(0, 2), chunkX);
            BinaryPrimitives.WriteInt16LittleEndian(dstPacket.Slice(2, 2), chunkZ);
            dstPacket[4] = subChunkY;
            dstPacket[5] = codecFlag;
            BinaryPrimitives.WriteInt32LittleEndian(dstPacket.Slice(6, 4), rleBytes);
            BinaryPrimitives.WriteUInt64LittleEndian(dstPacket.Slice(10, 8), xxh64);

            return ChunkDeltaHeaderBytes + compressedBodyLen;
        }

        /// <summary>
        /// Verifies XXH64, decompresses LZ4 + Sparse RLE, and reconstructs exact 4,096 uint32 voxels
        /// from <paramref name="seedBaselineVoxels4096"/> (0 B steady-state GC).
        /// </summary>
        public unsafe bool TryDecodeSubChunkSeedDeltaLz4(
            ReadOnlySpan<byte> packet,
            ReadOnlySpan<uint> seedBaselineVoxels4096,
            Span<uint> outReconstructedVoxels4096,
            out short chunkX,
            out short chunkZ,
            out byte subChunkY)
        {
            chunkX = 0;
            chunkZ = 0;
            subChunkY = 0;

            if (packet.Length < ChunkDeltaHeaderBytes ||
                seedBaselineVoxels4096.Length < SubChunkVoxelCount ||
                outReconstructedVoxels4096.Length < SubChunkVoxelCount)
            {
                return false;
            }

            chunkX = BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(0, 2));
            chunkZ = BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(2, 2));
            subChunkY = packet[4];
            byte codecFlag = packet[5];
            int expectedRleBytes = BinaryPrimitives.ReadInt32LittleEndian(packet.Slice(6, 4));
            ulong expectedXxh64 = BinaryPrimitives.ReadUInt64LittleEndian(packet.Slice(10, 8));

            if (expectedRleBytes <= 0 || expectedRleBytes > _rleScratch.Length)
            {
                return false;
            }

            ReadOnlySpan<byte> body = packet.Slice(ChunkDeltaHeaderBytes);
            if (codecFlag == CodecFlagNativeLz4)
            {
                if (!IsNativeLz4Available || body.Length == 0)
                {
                    return false;
                }

                body.CopyTo(_lz4Scratch.AsSpan(0, body.Length));
                fixed (byte* pSrc = _lz4Scratch)
                fixed (byte* pDst = _rleScratch)
                {
                    int decomp = StratocraftNativeBindings.DecompressChunkLz4(
                        pSrc,
                        body.Length,
                        pDst,
                        _rleScratch.Length,
                        expectedXxh64);

                    if (decomp != expectedRleBytes)
                    {
                        return false;
                    }
                }
            }
            else if (codecFlag == CodecFlagManagedLz4)
            {
                int decomp = DecompressLz4BlockManaged(body, _rleScratch.AsSpan(0, expectedRleBytes));
                if (decomp != expectedRleBytes)
                {
                    return false;
                }

                ulong actualHash = ComputePureXxh64Fallback(_rleScratch.AsSpan(0, expectedRleBytes));
                if (actualHash != expectedXxh64)
                {
                    return false;
                }
            }
            else if (codecFlag == CodecFlagPureRle)
            {
                if (body.Length != expectedRleBytes)
                {
                    return false;
                }

                ulong actualHash;
                if (IsNativeLz4Available)
                {
                    body.CopyTo(_rleScratch.AsSpan(0, expectedRleBytes));
                    fixed (byte* pRle = _rleScratch)
                    {
                        actualHash = StratocraftNativeBindings.ComputeXxh64(pRle, expectedRleBytes, 0x53431453UL);
                    }
                }
                else
                {
                    actualHash = ComputePureXxh64Fallback(body);
                    body.CopyTo(_rleScratch.AsSpan(0, expectedRleBytes));
                }

                if (actualHash != expectedXxh64)
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            return TryDecodeXorSparseRle(
                _rleScratch.AsSpan(0, expectedRleBytes),
                seedBaselineVoxels4096,
                outReconstructedVoxels4096);
        }

        /// <summary>
        /// Standard Yann Collet LZ4 raw block compressor operating strictly inside pre-allocated spans (0 B GC).
        /// </summary>
        public static int CompressLz4BlockManaged(ReadOnlySpan<byte> src, Span<byte> dst, int[] hashTable4096)
        {
            int srcLen = src.Length;
            if (srcLen == 0)
            {
                return 0;
            }

            Array.Fill(hashTable4096, -1);

            int srcIdx = 0;
            int anchor = 0;
            int dstIdx = 0;
            int matchLimit = srcLen - 5; // Last 5 bytes must remain literals per LZ4 spec
            int mflimit = srcLen - 12;

            while (srcIdx <= mflimit)
            {
                uint seq4 = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(srcIdx, 4));
                int h = (int)((seq4 * 2654435761U) >> 20); // 12-bit hash -> 0..4095
                int refIdx = hashTable4096[h];
                hashTable4096[h] = srcIdx;

                int offset = srcIdx - refIdx;
                if (refIdx < 0 || offset <= 0 || offset > 65535 ||
                    BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(refIdx, 4)) != seq4)
                {
                    srcIdx++;
                    continue;
                }

                // Found >= 4-byte match! Count full match length up to matchLimit
                int matchLen = 4;
                while (srcIdx + matchLen < matchLimit && src[refIdx + matchLen] == src[srcIdx + matchLen])
                {
                    matchLen++;
                }

                int litLen = srcIdx - anchor;
                int tokenPos = dstIdx++;
                if (dstIdx >= dst.Length)
                {
                    return -1;
                }

                int litNibble = litLen >= 15 ? 15 : litLen;
                int matchMinus4 = matchLen - 4;
                int matchNibble = matchMinus4 >= 15 ? 15 : matchMinus4;
                dst[tokenPos] = (byte)((litNibble << 4) | matchNibble);

                if (litLen >= 15)
                {
                    int rem = litLen - 15;
                    while (rem >= 255)
                    {
                        if (dstIdx >= dst.Length) return -1;
                        dst[dstIdx++] = 255;
                        rem -= 255;
                    }
                    if (dstIdx >= dst.Length) return -1;
                    dst[dstIdx++] = (byte)rem;
                }

                if (dstIdx + litLen + 2 > dst.Length)
                {
                    return -1;
                }
                src.Slice(anchor, litLen).CopyTo(dst.Slice(dstIdx, litLen));
                dstIdx += litLen;

                BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(dstIdx, 2), (ushort)offset);
                dstIdx += 2;

                if (matchMinus4 >= 15)
                {
                    int rem = matchMinus4 - 15;
                    while (rem >= 255)
                    {
                        if (dstIdx >= dst.Length) return -1;
                        dst[dstIdx++] = 255;
                        rem -= 255;
                    }
                    if (dstIdx >= dst.Length) return -1;
                    dst[dstIdx++] = (byte)rem;
                }

                srcIdx += matchLen;
                anchor = srcIdx;
            }

            // Final literal-only sequence
            int lastLitLen = srcLen - anchor;
            int lastTokenPos = dstIdx++;
            if (dstIdx >= dst.Length)
            {
                return -1;
            }

            int lastLitNibble = lastLitLen >= 15 ? 15 : lastLitLen;
            dst[lastTokenPos] = (byte)(lastLitNibble << 4);

            if (lastLitLen >= 15)
            {
                int rem = lastLitLen - 15;
                while (rem >= 255)
                {
                    if (dstIdx >= dst.Length) return -1;
                    dst[dstIdx++] = 255;
                    rem -= 255;
                }
                if (dstIdx >= dst.Length) return -1;
                dst[dstIdx++] = (byte)rem;
            }

            if (dstIdx + lastLitLen > dst.Length)
            {
                return -1;
            }
            src.Slice(anchor, lastLitLen).CopyTo(dst.Slice(dstIdx, lastLitLen));
            dstIdx += lastLitLen;
            return dstIdx;
        }

        /// <summary>
        /// Standard Yann Collet LZ4 raw block decompressor (0 B GC).
        /// </summary>
        public static int DecompressLz4BlockManaged(ReadOnlySpan<byte> src, Span<byte> dst)
        {
            int srcIdx = 0;
            int dstIdx = 0;

            while (srcIdx < src.Length)
            {
                byte token = src[srcIdx++];
                int litLen = token >> 4;
                if (litLen == 15)
                {
                    while (true)
                    {
                        if (srcIdx >= src.Length) return -1;
                        byte extra = src[srcIdx++];
                        litLen += extra;
                        if (extra != 255) break;
                    }
                }

                if (srcIdx + litLen > src.Length || dstIdx + litLen > dst.Length)
                {
                    return -1;
                }

                src.Slice(srcIdx, litLen).CopyTo(dst.Slice(dstIdx, litLen));
                srcIdx += litLen;
                dstIdx += litLen;

                if (srcIdx >= src.Length)
                {
                    break; // End of LZ4 block after final literals
                }

                if (srcIdx + 2 > src.Length)
                {
                    return -1;
                }

                int offset = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(srcIdx, 2));
                srcIdx += 2;
                if (offset <= 0 || offset > dstIdx)
                {
                    return -1;
                }

                int matchLen = (token & 0x0F) + 4;
                if (matchLen == 19)
                {
                    while (true)
                    {
                        if (srcIdx >= src.Length) return -1;
                        byte extra = src[srcIdx++];
                        matchLen += extra;
                        if (extra != 255) break;
                    }
                }

                if (dstIdx + matchLen > dst.Length)
                {
                    return -1;
                }

                for (int m = 0; m < matchLen; m++)
                {
                    dst[dstIdx] = dst[dstIdx - offset];
                    dstIdx++;
                }
            }

            return dstIdx;
        }

        /// <summary>
        /// Encodes a live batch of voxel edits [ChunkX:2B][ChunkZ:2B][SubChunkY:1B][Count:1B] + Count x [Index16:2B + Value32:4B].
        /// 10 voxel edits = exact 6 + 60 = 66 Bytes!
        /// </summary>
        public static int EncodeVoxelEditBatch(
            short chunkX,
            short chunkZ,
            byte subChunkY,
            ReadOnlySpan<VoxelEditNetEntry> edits,
            Span<byte> dst)
        {
            int count = Math.Min(190, edits.Length);
            int totalBytes = 6 + (count * 6);
            if (dst.Length < totalBytes)
            {
                return -1;
            }

            BinaryPrimitives.WriteInt16LittleEndian(dst.Slice(0, 2), chunkX);
            BinaryPrimitives.WriteInt16LittleEndian(dst.Slice(2, 2), chunkZ);
            dst[4] = subChunkY;
            dst[5] = (byte)count;

            int offset = 6;
            for (int i = 0; i < count; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(offset, 2), edits[i].LocalVoxelIndex12);
                BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(offset + 2, 4), edits[i].VoxelValue32);
                offset += 6;
            }

            return totalBytes;
        }

        public static bool TryDecodeVoxelEditBatch(
            ReadOnlySpan<byte> src,
            Span<VoxelEditNetEntry> outEdits,
            out short chunkX,
            out short chunkZ,
            out byte subChunkY,
            out int editCount)
        {
            chunkX = 0;
            chunkZ = 0;
            subChunkY = 0;
            editCount = 0;

            if (src.Length < 6)
            {
                return false;
            }

            chunkX = BinaryPrimitives.ReadInt16LittleEndian(src.Slice(0, 2));
            chunkZ = BinaryPrimitives.ReadInt16LittleEndian(src.Slice(2, 2));
            subChunkY = src[4];
            int count = src[5];

            if (src.Length < 6 + (count * 6) || outEdits.Length < count)
            {
                return false;
            }

            int offset = 6;
            for (int i = 0; i < count; i++)
            {
                ushort idx12 = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(offset, 2));
                uint val32 = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(offset + 2, 4));
                if (idx12 >= SubChunkVoxelCount)
                {
                    return false;
                }
                outEdits[i] = new VoxelEditNetEntry(idx12, val32);
                offset += 6;
            }

            editCount = count;
            return true;
        }

        private static int EncodeXorSparseRle(
            ReadOnlySpan<uint> current4096,
            ReadOnlySpan<uint> baseline4096,
            Span<byte> dstRle)
        {
            int cursor = 0;
            int i = 0;
            while (i < SubChunkVoxelCount)
            {
                uint xor0 = current4096[i] ^ baseline4096[i];
                if (xor0 == 0u)
                {
                    int runStart = i;
                    i++;
                    while (i < SubChunkVoxelCount && (current4096[i] ^ baseline4096[i]) == 0u)
                    {
                        i++;
                    }

                    int zeroRun = i - runStart;
                    if (cursor + 2 > dstRle.Length)
                    {
                        return -1;
                    }
                    BinaryPrimitives.WriteUInt16LittleEndian(dstRle.Slice(cursor, 2), (ushort)zeroRun);
                    cursor += 2;
                }
                else
                {
                    int runStart = i;
                    i++;
                    while (i < SubChunkVoxelCount && (current4096[i] ^ baseline4096[i]) == xor0)
                    {
                        i++;
                    }

                    int valRun = i - runStart;
                    if (cursor + 6 > dstRle.Length)
                    {
                        return -1;
                    }
                    BinaryPrimitives.WriteUInt16LittleEndian(dstRle.Slice(cursor, 2), (ushort)(0x8000 | valRun));
                    BinaryPrimitives.WriteUInt32LittleEndian(dstRle.Slice(cursor + 2, 4), xor0);
                    cursor += 6;
                }
            }

            return cursor;
        }

        private static bool TryDecodeXorSparseRle(
            ReadOnlySpan<byte> rleSrc,
            ReadOnlySpan<uint> baseline4096,
            Span<uint> outVoxels4096)
        {
            int srcCursor = 0;
            int voxCursor = 0;

            while (srcCursor < rleSrc.Length && voxCursor < SubChunkVoxelCount)
            {
                if (srcCursor + 2 > rleSrc.Length)
                {
                    return false;
                }

                ushort token = BinaryPrimitives.ReadUInt16LittleEndian(rleSrc.Slice(srcCursor, 2));
                srcCursor += 2;

                int runLen = token & 0x7FFF;
                if (runLen <= 0 || voxCursor + runLen > SubChunkVoxelCount)
                {
                    return false;
                }

                if ((token & 0x8000) == 0)
                {
                    baseline4096.Slice(voxCursor, runLen).CopyTo(outVoxels4096.Slice(voxCursor, runLen));
                    voxCursor += runLen;
                }
                else
                {
                    if (srcCursor + 4 > rleSrc.Length)
                    {
                        return false;
                    }

                    uint xorVal = BinaryPrimitives.ReadUInt32LittleEndian(rleSrc.Slice(srcCursor, 4));
                    srcCursor += 4;

                    for (int k = 0; k < runLen; k++)
                    {
                        outVoxels4096[voxCursor + k] = baseline4096[voxCursor + k] ^ xorVal;
                    }
                    voxCursor += runLen;
                }
            }

            return voxCursor == SubChunkVoxelCount && srcCursor == rleSrc.Length;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong ComputePureXxh64Fallback(ReadOnlySpan<byte> data)
        {
            uint lo = StratocraftWireProtocol.ComputeXxh32(data, 0x53431453u);
            uint hi = StratocraftWireProtocol.ComputeXxh32(data, 0x9E3779B9u);
            return ((ulong)hi << 32) | lo;
        }

        private static bool ProbeNativeLibrary()
        {
            try
            {
                int abi = StratocraftNativeBindings.GetAbiVersion();
                return abi >= 100;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Alias matching DOK4 naming convention (<c>VoxelChunkLz4StreamService</c>) alongside <see cref="VoxelChunkDeltaStreamer"/>.
    /// </summary>
    public sealed class VoxelChunkLz4StreamService
    {
        public readonly VoxelChunkDeltaStreamer Inner;

        public VoxelChunkLz4StreamService(int maxClients = 1024, int maxBytesPerSecondPerClient = 128 * 1024)
        {
            Inner = new VoxelChunkDeltaStreamer(maxClients, maxBytesPerSecondPerClient);
        }
    }
}
