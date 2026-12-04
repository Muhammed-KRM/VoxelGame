#nullable enable
using System;
using System.Numerics;
using Stratocraft.Core.Modding;

namespace Stratocraft.CreaturesAI.Modding
{
    public enum CreatureSkeletonArchetype : byte
    {
        Biped = 0,
        Quadruped = 1,
        Hexapod = 2,
        Winged = 3,
        Aquatic = 4,
        Burrower = 5
    }

    public struct ModularMountRuntimeState
    {
        public ushort ProductRuntimeId;
        public CreatureSkeletonArchetype Skeleton;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity;
        public float GaitPhaseRad;
        public float MoveSpeedMps;
        public float RideHeightMeters;
        public bool IsGrounded;
        public bool HasValidRiderSocket;
        public Vector3 RiderSeatWorldPos;
        public Quaternion RiderSeatWorldRot;
    }

    /// <summary>
    /// Faz M5 (TM14): PhysicalProductCard + CompoundColliderShape + StudioBoneSocket (MountSeatRider)
    /// verisinden engebeli arazide prosedurel yuruyus/binicilik ve eyer pozisyonu ureten saf C# binek surucusu.
    /// </summary>
    public static class ModularCreatureBlueprint
    {
        public static PhysicalProductCard CreateModularMountCard(
            string ns,
            string path,
            float massKg,
            Vector3 bodyHalfExtents,
            Vector3 riderSeatLocalOffset,
            byte materialId)
        {
            return new PhysicalProductCard
            {
                ModContentId = ModContentId.Create(ns, path),
                Kind = ModContentKind.CreatureOrMount,
                DisplayNameKey = $"creature.{ns}.{path}",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.ObeysCoMTipping |
                               ProductCapabilityFlags.ObeysSlopeSliding,
                TagMask = ModTagBits.None,
                BoundsMeters = bodyHalfExtents * 2f,
                MassKg = MathF.Max(15f, massKg),
                GravityScale = 1.0f,
                StaticFrictionMu = 0.85f,
                DynamicFrictionMu = 0.70f,
                MaterialId = materialId,
                MaxStackSize = 1,
                SortOrder = 300,
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.Capsule,
                        PhysicsMaterialId = materialId,
                        LayerMaskFlags = 1,
                        LocalCenter = new Vector3(0f, bodyHalfExtents.Y, 0f),
                        LocalRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f),
                        HalfExtentsOrRadius = new Vector3(bodyHalfExtents.X, bodyHalfExtents.Z, 0f)
                    }
                },
                Sockets = new[]
                {
                    new StudioBoneSocket
                    {
                        Kind = StudioSocketKind.MountSeatRider,
                        SocketNameHash32 = ModContentId.ComputeFnv1a32("mount_seat_rider"),
                        LocalPosition = riderSeatLocalOffset,
                        LocalRotation = Quaternion.Identity,
                        AxisDirection = Vector3.UnitY
                    }
                }
            };
        }

        public static ModularMountRuntimeState CreateMountState(
            ModRegistry registry,
            ushort creatureProductRuntimeId,
            CreatureSkeletonArchetype skeleton,
            Vector3 startPos,
            float moveSpeedMps = 6.5f)
        {
            var state = new ModularMountRuntimeState
            {
                ProductRuntimeId = creatureProductRuntimeId,
                Skeleton = skeleton,
                Position = startPos,
                Rotation = Quaternion.Identity,
                MoveSpeedMps = MathF.Max(0.5f, moveSpeedMps),
                RideHeightMeters = ComputeGroundClearance(registry, creatureProductRuntimeId),
                IsGrounded = true
            };
            RefreshRiderSeatTransform(registry, ref state, gaitBobY: 0f);
            return state;
        }

        public static void StepMountLocomotionAndRiderSocket(
            ModRegistry registry,
            ref ModularMountRuntimeState state,
            Vector2 moveInput,
            float yawRad,
            float dt,
            Func<float, float, float> sampleTerrainHeight)
        {
            if (dt <= 0f || sampleTerrainHeight == null) return;

            state.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawRad);
            Vector3 fwd = Vector3.Transform(Vector3.UnitZ, state.Rotation);
            Vector3 right = Vector3.Transform(Vector3.UnitX, state.Rotation);

            Vector3 wishDir = fwd * moveInput.Y + right * moveInput.X;
            float wishLen = wishDir.Length();
            if (wishLen > 1e-4f)
            {
                wishDir /= wishLen;
                float speed = state.MoveSpeedMps * MathF.Min(1f, wishLen);
                state.Velocity = new Vector3(wishDir.X * speed, state.Velocity.Y, wishDir.Z * speed);
                state.GaitPhaseRad = (state.GaitPhaseRad + dt * (6.0f + speed * 1.15f)) % (MathF.PI * 2f);
            }
            else
            {
                state.Velocity.X = 0f;
                state.Velocity.Z = 0f;
            }

            state.Position.X += state.Velocity.X * dt;
            state.Position.Z += state.Velocity.Z * dt;

            float groundY = sampleTerrainHeight(state.Position.X, state.Position.Z);
            float targetFloorY = groundY + state.RideHeightMeters;
            if (state.Position.Y > targetFloorY + 0.02f)
            {
                state.Velocity.Y -= 9.81f * dt;
                state.Position.Y += state.Velocity.Y * dt;
                if (state.Position.Y <= targetFloorY)
                {
                    state.Position.Y = targetFloorY;
                    state.Velocity.Y = 0f;
                    state.IsGrounded = true;
                }
                else
                {
                    state.IsGrounded = false;
                }
            }
            else
            {
                state.Position.Y = targetFloorY;
                state.Velocity.Y = 0f;
                state.IsGrounded = true;
            }

            float gaitBob = wishLen > 1e-4f && state.IsGrounded ? MathF.Sin(state.GaitPhaseRad * 2f) * 0.035f : 0f;
            RefreshRiderSeatTransform(registry, ref state, gaitBob);
        }

        private static float ComputeGroundClearance(ModRegistry registry, ushort runtimeId)
        {
            if (registry != null && registry.TryGetColliders(runtimeId, out ReadOnlySpan<CompoundColliderShape> cols) && cols.Length > 0)
            {
                float lowest = float.MaxValue;
                for (int i = 0; i < cols.Length; i++)
                {
                    float extY = cols[i].Kind switch
                    {
                        CompoundColliderKind.Sphere => cols[i].HalfExtentsOrRadius.X,
                        CompoundColliderKind.Capsule => cols[i].HalfExtentsOrRadius.X,
                        _ => cols[i].HalfExtentsOrRadius.Y
                    };
                    float minY = cols[i].LocalCenter.Y - extY;
                    if (minY < lowest) lowest = minY;
                }
                if (lowest < float.MaxValue) return MathF.Max(0f, -lowest);
            }
            return 0f;
        }

        private static void RefreshRiderSeatTransform(ModRegistry registry, ref ModularMountRuntimeState state, float gaitBobY)
        {
            state.HasValidRiderSocket = false;
            Vector3 localSeat = new Vector3(0f, 0.9f, 0f);
            Quaternion localRot = Quaternion.Identity;

            if (registry != null && registry.TryGetSockets(state.ProductRuntimeId, out ReadOnlySpan<StudioBoneSocket> socks))
            {
                for (int i = 0; i < socks.Length; i++)
                {
                    if (socks[i].Kind == StudioSocketKind.MountSeatRider)
                    {
                        state.HasValidRiderSocket = true;
                        localSeat = socks[i].LocalPosition;
                        localRot = socks[i].LocalRotation.LengthSquared() > 1e-8f
                            ? Quaternion.Normalize(socks[i].LocalRotation)
                            : Quaternion.Identity;
                        break;
                    }
                }
            }

            state.RiderSeatWorldPos = state.Position + Vector3.Transform(localSeat, state.Rotation) + new Vector3(0f, gaitBobY, 0f);
            state.RiderSeatWorldRot = Quaternion.Normalize(state.Rotation * localRot);
        }
    }
}
