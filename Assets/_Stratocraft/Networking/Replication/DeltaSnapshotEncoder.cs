#nullable enable
using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Math;

namespace Stratocraft.Networking.Replication
{
    [Flags]
    public enum SnapshotChangedMask : byte
    {
        None = 0,
        PosDeltaSmall5B = 1 << 0,     // 3 x 12-bit signed (0.5 cm steps, +-10.23 m) -> 5 B
        PosFullQ20_12_12B = 1 << 1,   // 3 x 4B FixedQ20_12 -> 12 B
        LookAngles2B = 1 << 2,        // Yaw10 + Pitch6 -> 2 B
        MotionAndCombat2B = 1 << 3,   // Motion4 + CombatDir4 + Phase8 -> 2 B
        Vitals2B = 1 << 4,            // HpPct(1B) + StaminaPct(1B) -> 2 B
        EquipmentMask8B = 1 << 5      // PackVisualEquipmentMask64 -> 8 B
    }

    /// <summary>
    /// Canonical authoritative player/character state backed by deterministic <see cref="FixedQ20_12"/>
    /// world coordinates (0.244 mm precision across the entire 18,000 m continent).
    /// </summary>
    public struct NetEntityStateSnapshot
    {
        public ushort EntityNetId;
        public FixedQ20_12 PosX;
        public FixedQ20_12 PosY;
        public FixedQ20_12 PosZ;
        public ushort Yaw10;          // 0..1023 (~0.35 deg)
        public byte Pitch6;           // 0..63 (~2.8 deg)
        public byte MotionMode4;      // 0..15 (Idle, Walk, Sprint, Crouch, Prone, Jump, Sleeping...)
        public byte CombatDir4;       // 0..15 (8-way directional melee + Parry flag)
        public byte CombatPhase8;     // 0..255
        public byte HpPercent;        // 0..100
        public byte StaminaPercent;   // 0..100
        public ulong EquipmentMask64; // SpatialAoiAndSwarmNetSystem.PackVisualEquipmentMask64

        public static NetEntityStateSnapshot FromWorldFloats(
            ushort entityNetId,
            float worldX,
            float worldY,
            float worldZ,
            float yawDegrees,
            float pitchDegrees,
            byte motionMode4 = 0,
            byte combatDir4 = 0,
            byte combatPhase8 = 0,
            byte hpPercent = 100,
            byte staminaPercent = 100,
            ulong equipmentMask64 = 0UL)
        {
            float wrappedYaw = yawDegrees % 360.0f;
            if (wrappedYaw < 0.0f)
            {
                wrappedYaw += 360.0f;
            }

            float clampedPitch = Math.Clamp(pitchDegrees, -90.0f, 90.0f);
            ushort qYaw = (ushort)(Math.Clamp((int)MathF.Round((wrappedYaw / 360.0f) * 1023.0f), 0, 1023));
            byte qPitch = (byte)(Math.Clamp((int)MathF.Round(((clampedPitch + 90.0f) / 180.0f) * 63.0f), 0, 63));

            return new NetEntityStateSnapshot
            {
                EntityNetId = entityNetId,
                PosX = FixedQ20_12.FromFloat(worldX),
                PosY = FixedQ20_12.FromFloat(worldY),
                PosZ = FixedQ20_12.FromFloat(worldZ),
                Yaw10 = qYaw,
                Pitch6 = qPitch,
                MotionMode4 = (byte)(motionMode4 & 0x0F),
                CombatDir4 = (byte)(combatDir4 & 0x0F),
                CombatPhase8 = combatPhase8,
                HpPercent = Math.Min((byte)100, hpPercent),
                StaminaPercent = Math.Min((byte)100, staminaPercent),
                EquipmentMask64 = equipmentMask64
            };
        }

        public float WorldX => PosX.ToFloat();
        public float WorldY => PosY.ToFloat();
        public float WorldZ => PosZ.ToFloat();
        public float YawDegrees => (Yaw10 / 1023.0f) * 360.0f;
        public float PitchDegrees => ((Pitch6 / 63.0f) * 180.0f) - 90.0f;
    }

    /// <summary>
    /// Zero-GC bit-packed delta-snapshot encoder &amp; decoder over <see cref="FixedQ20_12"/> coordinates.
    /// Emits 0 Bytes for stationary unchanged entities and ~10-12 Bytes for moving entities.
    /// </summary>
    public static class DeltaSnapshotEncoder
    {
        public const int MaxEncodedEntityDeltaBytes = 2 + 1 + 12 + 2 + 2 + 2 + 8; // 29 B worst-case spawn

        // 1 step = 0.005 m (5 mm) ~= 20.48 Q20.12 raw units -> use exact 20 Q20.12 raw units (20 / 4096 = 4.8828 mm)!
        // Because 20 is an exact integer in Q20.12 Raw space, baseline += qStep * 20 accumulates ZERO drift!
        public const int SmallDeltaStepRawQ20_12 = 20;
        public const int MaxSmallDeltaSteps = 2047; // +-2047 * 20 / 4096 = +-9.995 meters per delta!

        /// <summary>
        /// Compares <paramref name="current"/> against <paramref name="baseline"/>, writes the compact bit-packed record
        /// into <paramref name="dst"/>, and advances <paramref name="baseline"/> to match the exact quantized wire state
        /// (preventing quantization drift). Returns 0 if nothing changed!
        /// </summary>
        public static int EncodeDelta(
            in NetEntityStateSnapshot current,
            ref NetEntityStateSnapshot baseline,
            ref bool hasBaseline,
            Span<byte> dst)
        {
            if (dst.Length < MaxEncodedEntityDeltaBytes)
            {
                return -1;
            }

            SnapshotChangedMask mask = SnapshotChangedMask.None;
            int dxSteps = 0;
            int dySteps = 0;
            int dzSteps = 0;

            if (!hasBaseline)
            {
                mask = SnapshotChangedMask.PosFullQ20_12_12B |
                       SnapshotChangedMask.LookAngles2B |
                       SnapshotChangedMask.MotionAndCombat2B |
                       SnapshotChangedMask.Vitals2B;
                if (current.EquipmentMask64 != 0UL)
                {
                    mask |= SnapshotChangedMask.EquipmentMask8B;
                }
            }
            else
            {
                int rawDx = current.PosX.Raw - baseline.PosX.Raw;
                int rawDy = current.PosY.Raw - baseline.PosY.Raw;
                int rawDz = current.PosZ.Raw - baseline.PosZ.Raw;

                // Deadband: < 10 raw units (~2.4 mm) ignored
                if (Math.Abs(rawDx) >= 10 || Math.Abs(rawDy) >= 10 || Math.Abs(rawDz) >= 10)
                {
                    dxSteps = DivideRoundToNearest(rawDx, SmallDeltaStepRawQ20_12);
                    dySteps = DivideRoundToNearest(rawDy, SmallDeltaStepRawQ20_12);
                    dzSteps = DivideRoundToNearest(rawDz, SmallDeltaStepRawQ20_12);

                    if (dxSteps >= -MaxSmallDeltaSteps && dxSteps <= MaxSmallDeltaSteps &&
                        dySteps >= -MaxSmallDeltaSteps && dySteps <= MaxSmallDeltaSteps &&
                        dzSteps >= -MaxSmallDeltaSteps && dzSteps <= MaxSmallDeltaSteps)
                    {
                        if (dxSteps != 0 || dySteps != 0 || dzSteps != 0)
                        {
                            mask |= SnapshotChangedMask.PosDeltaSmall5B;
                        }
                    }
                    else
                    {
                        mask |= SnapshotChangedMask.PosFullQ20_12_12B;
                    }
                }

                if (current.Yaw10 != baseline.Yaw10 || current.Pitch6 != baseline.Pitch6)
                {
                    mask |= SnapshotChangedMask.LookAngles2B;
                }

                if (current.MotionMode4 != baseline.MotionMode4 ||
                    current.CombatDir4 != baseline.CombatDir4 ||
                    current.CombatPhase8 != baseline.CombatPhase8)
                {
                    mask |= SnapshotChangedMask.MotionAndCombat2B;
                }

                if (current.HpPercent != baseline.HpPercent ||
                    current.StaminaPercent != baseline.StaminaPercent)
                {
                    mask |= SnapshotChangedMask.Vitals2B;
                }

                if (current.EquipmentMask64 != baseline.EquipmentMask64)
                {
                    mask |= SnapshotChangedMask.EquipmentMask8B;
                }
            }

            if (mask == SnapshotChangedMask.None)
            {
                return 0; // Stationary & unchanged -> 0 Bytes!
            }

            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(0, 2), current.EntityNetId);
            dst[2] = (byte)mask;
            int offset = 3;

            baseline.EntityNetId = current.EntityNetId;

            if ((mask & SnapshotChangedMask.PosDeltaSmall5B) != 0)
            {
                Pack3x12BitSigned(dxSteps, dySteps, dzSteps, dst.Slice(offset, 5));
                offset += 5;

                baseline.PosX = new FixedQ20_12(baseline.PosX.Raw + (dxSteps * SmallDeltaStepRawQ20_12));
                baseline.PosY = new FixedQ20_12(baseline.PosY.Raw + (dySteps * SmallDeltaStepRawQ20_12));
                baseline.PosZ = new FixedQ20_12(baseline.PosZ.Raw + (dzSteps * SmallDeltaStepRawQ20_12));
            }
            else if ((mask & SnapshotChangedMask.PosFullQ20_12_12B) != 0)
            {
                BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(offset, 4), current.PosX.Raw);
                BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(offset + 4, 4), current.PosY.Raw);
                BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(offset + 8, 4), current.PosZ.Raw);
                offset += 12;

                baseline.PosX = current.PosX;
                baseline.PosY = current.PosY;
                baseline.PosZ = current.PosZ;
            }

            if ((mask & SnapshotChangedMask.LookAngles2B) != 0)
            {
                ushort packedAngles = (ushort)((current.Yaw10 & 0x03FF) | ((current.Pitch6 & 0x3F) << 10));
                BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(offset, 2), packedAngles);
                offset += 2;

                baseline.Yaw10 = (ushort)(current.Yaw10 & 0x03FF);
                baseline.Pitch6 = (byte)(current.Pitch6 & 0x3F);
            }

            if ((mask & SnapshotChangedMask.MotionAndCombat2B) != 0)
            {
                dst[offset] = (byte)((current.MotionMode4 & 0x0F) | ((current.CombatDir4 & 0x0F) << 4));
                dst[offset + 1] = current.CombatPhase8;
                offset += 2;

                baseline.MotionMode4 = (byte)(current.MotionMode4 & 0x0F);
                baseline.CombatDir4 = (byte)(current.CombatDir4 & 0x0F);
                baseline.CombatPhase8 = current.CombatPhase8;
            }

            if ((mask & SnapshotChangedMask.Vitals2B) != 0)
            {
                dst[offset] = current.HpPercent;
                dst[offset + 1] = current.StaminaPercent;
                offset += 2;

                baseline.HpPercent = current.HpPercent;
                baseline.StaminaPercent = current.StaminaPercent;
            }

            if ((mask & SnapshotChangedMask.EquipmentMask8B) != 0)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(offset, 8), current.EquipmentMask64);
                offset += 8;

                baseline.EquipmentMask64 = current.EquipmentMask64;
            }

            hasBaseline = true;
            return offset;
        }

        /// <summary>
        /// Decodes a bit-packed entity delta from <paramref name="src"/> starting at <paramref name="offset"/>
        /// and applies it directly onto <paramref name="targetState"/> (0 B GC).
        /// </summary>
        public static bool TryDecodeAndApplyDelta(
            ReadOnlySpan<byte> src,
            ref int offset,
            ref NetEntityStateSnapshot targetState,
            out ushort decodedEntityNetId,
            out SnapshotChangedMask appliedMask)
        {
            decodedEntityNetId = 0;
            appliedMask = SnapshotChangedMask.None;

            if (offset + 3 > src.Length)
            {
                return false;
            }

            decodedEntityNetId = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(offset, 2));
            appliedMask = (SnapshotChangedMask)src[offset + 2];
            int cursor = offset + 3;

            targetState.EntityNetId = decodedEntityNetId;

            if ((appliedMask & SnapshotChangedMask.PosDeltaSmall5B) != 0)
            {
                if (cursor + 5 > src.Length)
                {
                    return false;
                }

                Unpack3x12BitSigned(src.Slice(cursor, 5), out int dxSteps, out int dySteps, out int dzSteps);
                cursor += 5;

                targetState.PosX = new FixedQ20_12(targetState.PosX.Raw + (dxSteps * SmallDeltaStepRawQ20_12));
                targetState.PosY = new FixedQ20_12(targetState.PosY.Raw + (dySteps * SmallDeltaStepRawQ20_12));
                targetState.PosZ = new FixedQ20_12(targetState.PosZ.Raw + (dzSteps * SmallDeltaStepRawQ20_12));
            }
            else if ((appliedMask & SnapshotChangedMask.PosFullQ20_12_12B) != 0)
            {
                if (cursor + 12 > src.Length)
                {
                    return false;
                }

                targetState.PosX = new FixedQ20_12(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(cursor, 4)));
                targetState.PosY = new FixedQ20_12(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(cursor + 4, 4)));
                targetState.PosZ = new FixedQ20_12(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(cursor + 8, 4)));
                cursor += 12;
            }

            if ((appliedMask & SnapshotChangedMask.LookAngles2B) != 0)
            {
                if (cursor + 2 > src.Length)
                {
                    return false;
                }

                ushort packedAngles = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(cursor, 2));
                cursor += 2;

                targetState.Yaw10 = (ushort)(packedAngles & 0x03FF);
                targetState.Pitch6 = (byte)((packedAngles >> 10) & 0x3F);
            }

            if ((appliedMask & SnapshotChangedMask.MotionAndCombat2B) != 0)
            {
                if (cursor + 2 > src.Length)
                {
                    return false;
                }

                byte b0 = src[cursor];
                targetState.MotionMode4 = (byte)(b0 & 0x0F);
                targetState.CombatDir4 = (byte)((b0 >> 4) & 0x0F);
                targetState.CombatPhase8 = src[cursor + 1];
                cursor += 2;
            }

            if ((appliedMask & SnapshotChangedMask.Vitals2B) != 0)
            {
                if (cursor + 2 > src.Length)
                {
                    return false;
                }

                targetState.HpPercent = src[cursor];
                targetState.StaminaPercent = src[cursor + 1];
                cursor += 2;
            }

            if ((appliedMask & SnapshotChangedMask.EquipmentMask8B) != 0)
            {
                if (cursor + 8 > src.Length)
                {
                    return false;
                }

                targetState.EquipmentMask64 = BinaryPrimitives.ReadUInt64LittleEndian(src.Slice(cursor, 8));
                cursor += 8;
            }

            offset = cursor;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int DivideRoundToNearest(int numerator, int denominator)
        {
            if (numerator >= 0)
            {
                return (numerator + (denominator / 2)) / denominator;
            }
            return (numerator - (denominator / 2)) / denominator;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Pack3x12BitSigned(int x, int y, int z, Span<byte> dst5)
        {
            ulong ux = (ulong)(x & 0x0FFF);
            ulong uy = (ulong)(y & 0x0FFF);
            ulong uz = (ulong)(z & 0x0FFF);
            ulong packed36 = ux | (uy << 12) | (uz << 24);

            dst5[0] = (byte)(packed36 & 0xFFUL);
            dst5[1] = (byte)((packed36 >> 8) & 0xFFUL);
            dst5[2] = (byte)((packed36 >> 16) & 0xFFUL);
            dst5[3] = (byte)((packed36 >> 24) & 0xFFUL);
            dst5[4] = (byte)((packed36 >> 32) & 0x0FUL);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Unpack3x12BitSigned(ReadOnlySpan<byte> src5, out int x, out int y, out int z)
        {
            ulong packed36 = src5[0]
                           | ((ulong)src5[1] << 8)
                           | ((ulong)src5[2] << 16)
                           | ((ulong)src5[3] << 24)
                           | (((ulong)src5[4] & 0x0FUL) << 32);

            x = SignExtend12((int)(packed36 & 0x0FFFUL));
            y = SignExtend12((int)((packed36 >> 12) & 0x0FFFUL));
            z = SignExtend12((int)((packed36 >> 24) & 0x0FFFUL));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int SignExtend12(int val12)
        {
            return (val12 & 0x0800) != 0 ? (val12 | ~0x0FFF) : val12;
        }
    }

    /// <summary>
    /// Alias matching DOK4 naming convention (<c>PlayerSnapshotDeltaCodec</c>) alongside <see cref="DeltaSnapshotEncoder"/>.
    /// </summary>
    public static class PlayerSnapshotDeltaCodec
    {
        public static int EncodeDelta(
            in NetEntityStateSnapshot current,
            ref NetEntityStateSnapshot baseline,
            ref bool hasBaseline,
            Span<byte> dst)
            => DeltaSnapshotEncoder.EncodeDelta(in current, ref baseline, ref hasBaseline, dst);

        public static bool TryDecodeAndApplyDelta(
            ReadOnlySpan<byte> src,
            ref int offset,
            ref NetEntityStateSnapshot targetState,
            out ushort decodedEntityNetId,
            out SnapshotChangedMask appliedMask)
            => DeltaSnapshotEncoder.TryDecodeAndApplyDelta(src, ref offset, ref targetState, out decodedEntityNetId, out appliedMask);
    }
}
