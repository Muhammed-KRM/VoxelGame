#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Math;

namespace Stratocraft.Networking.Replication
{
    public enum MeleeResolveOutcome : byte
    {
        MissOutOfReach = 0,
        ParriedByDefenderPriority = 1,
        HitFoibleTip = 2,
        HitForteGuard = 3
    }

    public readonly struct MeleeStrikeEvaluationResult
    {
        public readonly MeleeResolveOutcome Outcome;
        public readonly uint EvaluatedHistoricalTick;
        public readonly float AppliedRewindMs;
        public readonly float DamageMomentumMultiplier;
        public readonly Vector3 ImpactPointWorld;

        public MeleeStrikeEvaluationResult(
            MeleeResolveOutcome outcome,
            uint evaluatedHistoricalTick,
            float appliedRewindMs,
            float damageMomentumMultiplier,
            Vector3 impactPointWorld)
        {
            Outcome = outcome;
            EvaluatedHistoricalTick = evaluatedHistoricalTick;
            AppliedRewindMs = appliedRewindMs;
            DamageMomentumMultiplier = damageMomentumMultiplier;
            ImpactPointWorld = impactPointWorld;
        }
    }

    /// <summary>
    /// 240 Hz directional melee (Forte/Foible) server-side OBB/Capsule lag-compensation ring buffer (32 ticks = ~533 ms)
    /// enforcing:
    /// 1. Strict &lt;= 150 ms rewind clamp (9 ticks @ 60 Hz) so high-ping players cannot hit targets far in the past.
    /// 2. Defender Parry Priority: if the defender opened a valid directional parry window in current server time
    ///    (or at the rewound tick), high-ping rewind attacks are authoritatively parried!
    /// 3. 4 x 240 Hz (4.16 ms) continuous blade sweep substeps per 60 Hz tick with 0 B steady-state GC.
    /// </summary>
    public sealed class MeleeLagCompensationHistory
    {
        public const int RingHistoryTicks = 32; // 32 * 16.666 ms = 533 ms ring buffer
        public const float TickDurationMs = 1000.0f / 60.0f;
        public const float MaxAllowedRewindMs = 150.0f;
        public const int MaxAllowedRewindTicks = 9; // 9 * 16.666 ms = 150.0 ms
        public const int Substeps240HzPerTick = 4;  // 60 Hz * 4 = 240 Hz

        public struct HistoricalPoseSample
        {
            public bool Valid;
            public uint ServerTick;
            public FixedQ20_12 BasePosX;
            public FixedQ20_12 BasePosY;
            public FixedQ20_12 BasePosZ;
            public float CapsuleRadiusM;
            public float CapsuleHeightM;
            public float FacingYawRadians;
            public bool IsParryActive;
            public byte ParryDirectionOctant; // 0..7 directional parry sector
        }

        private readonly int _maxCombatants;
        private readonly HistoricalPoseSample[] _historyRing; // [_maxCombatants * RingHistoryTicks]

        public MeleeLagCompensationHistory(int maxCombatants = 1024)
        {
            _maxCombatants = Math.Max(16, maxCombatants);
            _historyRing = new HistoricalPoseSample[_maxCombatants * RingHistoryTicks];
        }

        /// <summary>
        /// Records a combatant's authoritative 60 Hz pose &amp; directional parry window into the 32-tick ring (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void RecordPoseAtTick(
            ushort combatantNetId,
            uint serverTick,
            Vector3 basePositionWorld,
            float facingYawRadians,
            bool isParryActive,
            byte parryDirectionOctant,
            float capsuleRadiusM = StratocraftConstants.StandingCapsuleRadiusMeters,
            float capsuleHeightM = StratocraftConstants.StandingHeightMeters)
        {
            if (combatantNetId >= _maxCombatants)
            {
                return;
            }

            int ringSlot = (combatantNetId * RingHistoryTicks) + (int)(serverTick % RingHistoryTicks);
            _historyRing[ringSlot] = new HistoricalPoseSample
            {
                Valid = true,
                ServerTick = serverTick,
                BasePosX = FixedQ20_12.FromFloat(basePositionWorld.X),
                BasePosY = FixedQ20_12.FromFloat(basePositionWorld.Y),
                BasePosZ = FixedQ20_12.FromFloat(basePositionWorld.Z),
                CapsuleRadiusM = capsuleRadiusM,
                CapsuleHeightM = capsuleHeightM,
                FacingYawRadians = facingYawRadians,
                IsParryActive = isParryActive,
                ParryDirectionOctant = (byte)(parryDirectionOctant & 0x07)
            };
        }

        public bool TryGetPoseAtTick(ushort combatantNetId, uint targetTick, out HistoricalPoseSample sample)
        {
            if (combatantNetId >= _maxCombatants)
            {
                sample = default;
                return false;
            }

            int ringSlot = (combatantNetId * RingHistoryTicks) + (int)(targetTick % RingHistoryTicks);
            sample = _historyRing[ringSlot];
            return sample.Valid && sample.ServerTick == targetTick;
        }

        /// <summary>
        /// Authoritatively resolves a 240 Hz 4-substep directional sword swing from <paramref name="attackerOriginAtSwing"/>
        /// against <paramref name="defenderNetId"/> with &lt;= 150 ms rewind clamp and Defender Parry Priority (0 B GC).
        /// </summary>
        public MeleeStrikeEvaluationResult EvaluateAuthoritativeMeleeStrike(
            ushort defenderNetId,
            uint currentServerTick,
            uint attackerObservedRenderTick,
            Vector3 attackerOriginAtSwing,
            Vector3 bladeHiltStartDirNormalized,
            Vector3 bladeHiltEndDirNormalized,
            float bladeLengthMeters,
            byte attackSwingDirectionOctant,
            float swingAngularVelocity01)
        {
            int requestedRewindTicks = currentServerTick > attackerObservedRenderTick
                ? (int)(currentServerTick - attackerObservedRenderTick)
                : 0;
            int clampedRewindTicks = Math.Clamp(requestedRewindTicks, 0, MaxAllowedRewindTicks);
            float appliedRewindMs = Math.Min(MaxAllowedRewindMs, clampedRewindTicks * TickDurationMs);
            uint evalTick = currentServerTick >= (uint)clampedRewindTicks
                ? currentServerTick - (uint)clampedRewindTicks
                : 0u;

            // 1. Defender Parry Priority: if defender is parrying the matching octant NOW in authoritative server time,
            //    a high-ping attacker's rewound strike is ALWAYS parried!
            if (TryGetPoseAtTick(defenderNetId, currentServerTick, out HistoricalPoseSample currentPose) &&
                currentPose.IsParryActive &&
                DoesParryCoverAttackOctant(currentPose.ParryDirectionOctant, attackSwingDirectionOctant))
            {
                Vector3 defNowCenter = new Vector3(
                    currentPose.BasePosX.ToFloat(),
                    currentPose.BasePosY.ToFloat() + (currentPose.CapsuleHeightM * 0.55f),
                    currentPose.BasePosZ.ToFloat());
                return new MeleeStrikeEvaluationResult(
                    MeleeResolveOutcome.ParriedByDefenderPriority,
                    currentServerTick,
                    appliedRewindMs,
                    0.0f,
                    defNowCenter);
            }

            if (!TryGetPoseAtTick(defenderNetId, evalTick, out HistoricalPoseSample historicalPose))
            {
                if (!TryGetPoseAtTick(defenderNetId, currentServerTick, out historicalPose))
                {
                    return new MeleeStrikeEvaluationResult(
                        MeleeResolveOutcome.MissOutOfReach,
                        evalTick,
                        appliedRewindMs,
                        0.0f,
                        Vector3.Zero);
                }
                evalTick = currentServerTick;
            }

            if (historicalPose.IsParryActive &&
                DoesParryCoverAttackOctant(historicalPose.ParryDirectionOctant, attackSwingDirectionOctant))
            {
                Vector3 defHistCenter = new Vector3(
                    historicalPose.BasePosX.ToFloat(),
                    historicalPose.BasePosY.ToFloat() + (historicalPose.CapsuleHeightM * 0.55f),
                    historicalPose.BasePosZ.ToFloat());
                return new MeleeStrikeEvaluationResult(
                    MeleeResolveOutcome.ParriedByDefenderPriority,
                    evalTick,
                    appliedRewindMs,
                    0.0f,
                    defHistCenter);
            }

            Vector3 defBase = new Vector3(
                historicalPose.BasePosX.ToFloat(),
                historicalPose.BasePosY.ToFloat(),
                historicalPose.BasePosZ.ToFloat());
            Vector3 defTop = defBase + new Vector3(0.0f, historicalPose.CapsuleHeightM, 0.0f);
            float hitRadius = historicalPose.CapsuleRadiusM + 0.06f; // Blade half-width allowance

            // 2. 240 Hz (4 substeps per 60 Hz tick) continuous blade segment sweep + Forte/Foible classification
            float clampedVel = Math.Clamp(swingAngularVelocity01, 0.2f, 1.5f);
            for (int sub = 1; sub <= Substeps240HzPerTick; sub++)
            {
                float t = sub * (1.0f / Substeps240HzPerTick);
                Vector3 dir = Vector3.Lerp(bladeHiltStartDirNormalized, bladeHiltEndDirNormalized, t);
                float dirLenSq = dir.LengthSquared();
                dir = dirLenSq > 1e-6f ? (dir / MathF.Sqrt(dirLenSq)) : Vector3.UnitZ;

                Vector3 hiltPos = attackerOriginAtSwing + new Vector3(0.0f, 1.35f, 0.0f);
                Vector3 tipPos = hiltPos + (dir * bladeLengthMeters);

                float distSq = SegmentToSegmentDistanceSq(
                    hiltPos,
                    tipPos,
                    defBase,
                    defTop,
                    out float bladeFraction01,
                    out Vector3 closestOnDefender);

                if (distSq <= hitRadius * hitRadius)
                {
                    // Anayasa Forte (0.0..0.5 near guard) vs Foible (0.5..1.0 sweet-spot tip velocity)
                    bool isFoible = bladeFraction01 >= 0.50f;
                    float zoneMult = isFoible ? 1.25f : 0.75f;
                    return new MeleeStrikeEvaluationResult(
                        isFoible ? MeleeResolveOutcome.HitFoibleTip : MeleeResolveOutcome.HitForteGuard,
                        evalTick,
                        appliedRewindMs,
                        zoneMult * clampedVel,
                        closestOnDefender);
                }
            }

            return new MeleeStrikeEvaluationResult(
                MeleeResolveOutcome.MissOutOfReach,
                evalTick,
                appliedRewindMs,
                0.0f,
                Vector3.Zero);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool DoesParryCoverAttackOctant(byte parryOctant, byte attackOctant)
        {
            int p = parryOctant & 0x07;
            int a = attackOctant & 0x07;
            int diff = Math.Abs(p - a);
            return diff <= 1 || diff == 7; // Matching octant +-45 deg directional parry cone
        }

        private static float SegmentToSegmentDistanceSq(
            Vector3 p1,
            Vector3 q1,
            Vector3 p2,
            Vector3 q2,
            out float sFraction01,
            out Vector3 closestPointOnSeg2)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);

            float s;
            float t;

            if (a <= 1e-6f && e <= 1e-6f)
            {
                sFraction01 = 0.0f;
                closestPointOnSeg2 = p2;
                return Vector3.Dot(r, r);
            }

            if (a <= 1e-6f)
            {
                s = 0.0f;
                t = Math.Clamp(f / e, 0.0f, 1.0f);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f)
                {
                    t = 0.0f;
                    s = Math.Clamp(-c / a, 0.0f, 1.0f);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = (a * e) - (b * b);
                    s = denom != 0.0f ? Math.Clamp(((b * f) - (c * e)) / denom, 0.0f, 1.0f) : 0.0f;
                    t = ((b * s) + f) / e;

                    if (t < 0.0f)
                    {
                        t = 0.0f;
                        s = Math.Clamp(-c / a, 0.0f, 1.0f);
                    }
                    else if (t > 1.0f)
                    {
                        t = 1.0f;
                        s = Math.Clamp((b - c) / a, 0.0f, 1.0f);
                    }
                }
            }

            sFraction01 = s;
            Vector3 c1 = p1 + (d1 * s);
            closestPointOnSeg2 = p2 + (d2 * t);
            Vector3 diff = c1 - closestPointOnSeg2;
            return Vector3.Dot(diff, diff);
        }
    }
}
