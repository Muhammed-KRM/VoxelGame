#nullable enable
using System;
using System.Numerics;
using Stratocraft.Core.Modding;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.Physics.Modding
{
    /// <summary>
    /// Bir PhysicalProductCard (CompiledProductRecord) nesnesinin dunyadaki 0-GC XPBD/rijit fizik durumu.
    /// Alt Paket 1 (3D SAT, GravityScale, Kaldirma Kuvveti, Gozeneklilik, NailOrPinAnchor sabitleme) ile dogrudan calisir.
    /// </summary>
    public struct ModProductPhysicsBody
    {
        public ushort RuntimeId;
        public byte Flags;
        public byte IsFastened;

        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 LinearVelocity;
        public Vector3 AngularVelocity;

        public float BaseMassKg;
        public float EffectiveMassKg;
        public float AbsorbedWater01;
        public float Porosity01;
        public float WaterAbsorptionRate;

        public float GravityScale;
        public float BuoyancyRatio;
        public float StaticFrictionMu;
        public float DynamicFrictionMu;
        public float Restitution;

        public Vector3 BoundsMeters;
        public Vector3 CenterOfMassLocal;
        public Vector3 InvInertiaLocal;

        public int FastenedSocketIndex;
        public Vector3 FastenedWorldAnchor;
        public Vector3 FastenedNormal;
        public float FastenedMaxHoldForceN;
    }

    /// <summary>
    /// Faz M2: Evrensel Fizik Kapisi (Alt Paket 1 <-> ModRegistry Koprusu).
    /// Bilesik carpistiricilar, GravityScale, Arsiment kaldirma kuvveti, islanma ve soketli civileyebilme
    /// islemlerini 0 B/kare GC Alloc ile yurutur.
    /// </summary>
    public static class ModProductPhysicsSimulator
    {
        public const float DefaultAmbientGravityMps2 = 9.81f;

        public static ModProductPhysicsBody CreateBody(
            in CompiledProductRecord record,
            Vector3 worldPos,
            Quaternion worldRot)
        {
            float baseMass = MathF.Max(0.01f, record.MassKg);
            Vector3 inertia = record.InertiaDiagonalLocal;
            if (inertia.X <= 1e-6f || inertia.Y <= 1e-6f || inertia.Z <= 1e-6f)
            {
                inertia = MassInertiaCalculator.ComputeAnalyticalBoxInertia(record.BoundsMeters, baseMass);
            }

            return new ModProductPhysicsBody
            {
                RuntimeId = record.RuntimeId,
                Flags = (byte)(record.Capabilities.HasFlag(ProductCapabilityFlags.Solid) ? 1 : 0),
                IsFastened = 0,
                Position = worldPos,
                Rotation = worldRot.LengthSquared() > 1e-8f ? Quaternion.Normalize(worldRot) : Quaternion.Identity,
                LinearVelocity = Vector3.Zero,
                AngularVelocity = Vector3.Zero,
                BaseMassKg = baseMass,
                EffectiveMassKg = baseMass,
                AbsorbedWater01 = 0f,
                Porosity01 = Math.Clamp(record.Porosity01, 0f, 1f),
                WaterAbsorptionRate = MathF.Max(0f, record.WaterAbsorptionRate),
                GravityScale = record.GravityScale,
                BuoyancyRatio = MathF.Max(0f, record.BuoyancyRatio),
                StaticFrictionMu = MathF.Max(0f, record.StaticFrictionMu),
                DynamicFrictionMu = MathF.Max(0f, record.DynamicFrictionMu),
                Restitution = Math.Clamp(record.Restitution, 0f, 0.98f),
                BoundsMeters = new Vector3(
                    MathF.Max(0.02f, record.BoundsMeters.X),
                    MathF.Max(0.02f, record.BoundsMeters.Y),
                    MathF.Max(0.02f, record.BoundsMeters.Z)),
                CenterOfMassLocal = record.CenterOfMassLocal,
                InvInertiaLocal = new Vector3(
                    1.0f / MathF.Max(1e-5f, inertia.X),
                    1.0f / MathF.Max(1e-5f, inertia.Y),
                    1.0f / MathF.Max(1e-5f, inertia.Z)),
                FastenedSocketIndex = -1,
                FastenedWorldAnchor = Vector3.Zero,
                FastenedNormal = Vector3.UnitY,
                FastenedMaxHoldForceN = 0f
            };
        }

        /// <summary>
        /// Urun kartindaki NailOrPinAnchor soketini kullanarak nesneyi duvara/kirişe civi veya pin ile sabitler.
        /// Soket yoksa ve kartta AllowsFastening bayragi aciksa merkez ankraji kullanir.
        /// </summary>
        public static bool TryFastenUsingNailSocket(
            ModRegistry registry,
            ref ModProductPhysicsBody body,
            Vector3 wallOutwardNormal,
            float maxHoldForceNewtons = 2800f)
        {
            if (registry == null || body.RuntimeId == 0) return false;
            if (!registry.TryGetByRuntimeId(body.RuntimeId, out CompiledProductRecord rec)) return false;

            int anchorIdx = -1;
            Vector3 localAnchor = Vector3.Zero;
            if (registry.TryGetSockets(body.RuntimeId, out ReadOnlySpan<StudioBoneSocket> sockets))
            {
                for (int i = 0; i < sockets.Length; i++)
                {
                    if (sockets[i].Kind == StudioSocketKind.NailOrPinAnchor)
                    {
                        anchorIdx = i;
                        localAnchor = sockets[i].LocalPosition;
                        break;
                    }
                }
            }

            if (anchorIdx < 0 && !rec.Capabilities.HasFlag(ProductCapabilityFlags.AllowsFastening))
                return false;

            Vector3 nrm = wallOutwardNormal.LengthSquared() > 1e-6f ? Vector3.Normalize(wallOutwardNormal) : Vector3.UnitZ;
            body.IsFastened = 1;
            body.FastenedSocketIndex = anchorIdx;
            body.FastenedWorldAnchor = body.Position + Vector3.Transform(localAnchor, body.Rotation);
            body.FastenedNormal = nrm;
            body.FastenedMaxHoldForceN = MathF.Max(50f, maxHoldForceNewtons);
            body.LinearVelocity = Vector3.Zero;
            body.AngularVelocity = Vector3.Zero;
            return true;
        }

        public static void UnfastenBody(ref ModProductPhysicsBody body)
        {
            body.IsFastened = 0;
            body.FastenedSocketIndex = -1;
            body.FastenedMaxHoldForceN = 0f;
        }

        /// <summary>
        /// Bir adet simulasyon adimi (0 B GC):
        /// - Civi ankraji varsa yercekimine karsi yerinde tutar (ancak yuk esigini asarsa kopar).
        /// - Havada GravityScale * 9.81 m/s^2 ivmeyle duser (veya antigravitede yukselir).
        /// - Suya girdiginde Arsiment kaldirma kuvveti (BuoyancyRatio) ve gozenek islanmasi uygular.
        /// </summary>
        public static void StepBody(
            ref ModProductPhysicsBody body,
            float dt,
            float groundY,
            float waterSurfaceY = -10000f,
            Vector3 externalForceNewtons = default,
            float ambientGravity = DefaultAmbientGravityMps2)
        {
            if (dt <= 0f) return;

            float halfH = body.BoundsMeters.Y * 0.5f;
            float bottomY = body.Position.Y - halfH;
            float submergedRatio = 0f;
            if (waterSurfaceY > bottomY)
            {
                submergedRatio = Math.Clamp((waterSurfaceY - bottomY) / MathF.Max(0.04f, body.BoundsMeters.Y), 0f, 1f);
            }

            // Su emme (gozeneklilik)
            if (submergedRatio > 0.05f && body.Porosity01 > 0.001f && body.WaterAbsorptionRate > 0f)
            {
                body.AbsorbedWater01 = MathF.Min(1f, body.AbsorbedWater01 + body.Porosity01 * body.WaterAbsorptionRate * dt);
            }
            body.EffectiveMassKg = body.BaseMassKg * (1.0f + body.AbsorbedWater01 * 0.45f);

            // Toplam kuvvet: yercekimi + dis kuvvet + su kaldirma kuvveti
            Vector3 gravityForce = new Vector3(0f, -ambientGravity * body.GravityScale * body.EffectiveMassKg, 0f);
            Vector3 buoyancyForce = submergedRatio > 0f && body.BuoyancyRatio > 0f
                ? new Vector3(0f, body.EffectiveMassKg * ambientGravity * body.BuoyancyRatio * submergedRatio, 0f)
                : Vector3.Zero;

            Vector3 netForce = gravityForce + buoyancyForce + externalForceNewtons;

            if (body.IsFastened != 0)
            {
                float loadMag = netForce.Length();
                if (loadMag <= body.FastenedMaxHoldForceN)
                {
                    body.LinearVelocity = Vector3.Zero;
                    body.AngularVelocity = Vector3.Zero;
                    return;
                }
                // Civi tasima kapasitesi asildi -> kopar!
                UnfastenBody(ref body);
            }

            float invMass = 1.0f / MathF.Max(0.01f, body.EffectiveMassKg);
            body.LinearVelocity += (netForce * invMass) * dt;

            if (submergedRatio > 0f)
            {
                float drag = MathF.Max(0f, 1.0f - (3.8f * submergedRatio * dt));
                body.LinearVelocity *= drag;
                body.AngularVelocity *= drag;
            }

            body.Position += body.LinearVelocity * dt;

            // Zemin temasi & Coulomb surtunme
            float newBottomY = body.Position.Y - halfH;
            if (newBottomY < groundY)
            {
                body.Position.Y = groundY + halfH;
                if (body.LinearVelocity.Y < 0f)
                {
                    float vn = -body.LinearVelocity.Y;
                    body.LinearVelocity.Y = vn > 0.35f ? vn * body.Restitution : 0f;

                    float horizSpeedSq = body.LinearVelocity.X * body.LinearVelocity.X + body.LinearVelocity.Z * body.LinearVelocity.Z;
                    if (horizSpeedSq > 1e-8f)
                    {
                        float horizSpeed = MathF.Sqrt(horizSpeedSq);
                        float frictionImpulse = body.DynamicFrictionMu * vn;
                        float drop = MathF.Min(horizSpeed, frictionImpulse + body.DynamicFrictionMu * ambientGravity * dt);
                        float scale = (horizSpeed - drop) / horizSpeed;
                        body.LinearVelocity.X *= scale;
                        body.LinearVelocity.Z *= scale;
                    }
                }
            }
        }

        /// <summary>
        /// Wave 3A: Evrensel yuzey sorgusu (IWorldSupportSurfaceQuery) uzerinden ozel/vanilya mod urunlerini
        /// 1./2. kat binalar, ic mekan mobilyalari ve voksel arazi uzerinde 0 B/kare GC ile simule eder.
        /// </summary>
        public static WorldSurfaceHit StepBodyWithSurfaceQuery(
            ref ModProductPhysicsBody body,
            float dt,
            IWorldSupportSurfaceQuery? surfaceQuery,
            float fallbackGroundY = 0f,
            float waterSurfaceY = -10000f,
            Vector3 externalForceNewtons = default,
            float ambientGravity = DefaultAmbientGravityMps2)
        {
            if (dt <= 0f) return default;

            float halfH = body.BoundsMeters.Y * 0.5f;
            float itemRadius = MathF.Max(0.04f, MathF.Min(body.BoundsMeters.X, body.BoundsMeters.Z) * 0.5f);
            Vector3 prevPos = body.Position;

            float bottomY = prevPos.Y - halfH;
            float submergedRatio = 0f;
            if (waterSurfaceY > bottomY)
            {
                submergedRatio = System.Math.Clamp((waterSurfaceY - bottomY) / MathF.Max(0.04f, body.BoundsMeters.Y), 0f, 1f);
            }

            if (submergedRatio > 0.05f && body.Porosity01 > 0.001f && body.WaterAbsorptionRate > 0f)
            {
                body.AbsorbedWater01 = MathF.Min(1f, body.AbsorbedWater01 + body.Porosity01 * body.WaterAbsorptionRate * dt);
            }
            body.EffectiveMassKg = body.BaseMassKg * (1.0f + body.AbsorbedWater01 * 0.45f);

            Vector3 gravityForce = new Vector3(0f, -ambientGravity * body.GravityScale * body.EffectiveMassKg, 0f);
            Vector3 buoyancyForce = submergedRatio > 0f && body.BuoyancyRatio > 0f
                ? new Vector3(0f, body.EffectiveMassKg * ambientGravity * body.BuoyancyRatio * submergedRatio, 0f)
                : Vector3.Zero;

            Vector3 netForce = gravityForce + buoyancyForce + externalForceNewtons;

            if (body.IsFastened != 0)
            {
                float loadMag = netForce.Length();
                if (loadMag <= body.FastenedMaxHoldForceN)
                {
                    body.LinearVelocity = Vector3.Zero;
                    body.AngularVelocity = Vector3.Zero;
                    return default;
                }
                UnfastenBody(ref body);
            }

            float invMass = 1.0f / MathF.Max(0.01f, body.EffectiveMassKg);
            body.LinearVelocity += (netForce * invMass) * dt;

            if (submergedRatio > 0f)
            {
                float drag = MathF.Max(0f, 1.0f - (3.8f * submergedRatio * dt));
                body.LinearVelocity *= drag;
                body.AngularVelocity *= drag;
            }

            Vector3 nextPos = prevPos + body.LinearVelocity * dt;

            if (surfaceQuery != null)
            {
                surfaceQuery.TryResolveHorizontalItemCollision(prevPos, ref nextPos, ref body.LinearVelocity, itemRadius);
            }

            WorldSurfaceHit hit = default;
            float resolvedGroundY = fallbackGroundY;
            if (surfaceQuery != null)
            {
                float searchCeilingY = prevPos.Y - halfH + MathF.Max(0.28f, halfH + 0.12f);
                if (surfaceQuery.TrySampleHighestSupportBelow(nextPos, searchCeilingY, itemRadius, out hit) && hit.HasHit)
                {
                    resolvedGroundY = hit.SurfaceY;
                }
            }

            float newBottomY = nextPos.Y - halfH;
            if (newBottomY < resolvedGroundY)
            {
                nextPos.Y = resolvedGroundY + halfH;
                if (body.LinearVelocity.Y < 0f)
                {
                    float vn = -body.LinearVelocity.Y;
                    body.LinearVelocity.Y = vn > 0.35f ? vn * body.Restitution : 0f;

                    float horizSpeedSq = body.LinearVelocity.X * body.LinearVelocity.X + body.LinearVelocity.Z * body.LinearVelocity.Z;
                    if (horizSpeedSq > 1e-8f)
                    {
                        float horizSpeed = MathF.Sqrt(horizSpeedSq);
                        float frictionImpulse = body.DynamicFrictionMu * vn;
                        float drop = MathF.Min(horizSpeed, frictionImpulse + body.DynamicFrictionMu * ambientGravity * dt);
                        float scale = (horizSpeed - drop) / horizSpeed;
                        body.LinearVelocity.X *= scale;
                        body.LinearVelocity.Z *= scale;
                    }
                }
            }

            body.Position = nextPos;
            return hit;
        }

        /// <summary>
        /// Bir ModProductPhysicsBody'nin altindaki yapi/mobilya/arazi desteginin hala saglam olup olmadigini 0 B GC ile denetler.
        /// </summary>
        public static bool IsBodySupported(
            in ModProductPhysicsBody body,
            IWorldSupportSurfaceQuery? surfaceQuery,
            float maxGapMeters,
            out WorldSurfaceHit supportHit)
        {
            supportHit = default;
            if (surfaceQuery == null) return true;
            float halfH = body.BoundsMeters.Y * 0.5f;
            float bottomY = body.Position.Y - halfH;
            float itemRadius = MathF.Max(0.04f, MathF.Min(body.BoundsMeters.X, body.BoundsMeters.Z) * 0.5f);
            if (!surfaceQuery.TrySampleHighestSupportBelow(body.Position, bottomY + 0.25f, itemRadius, out supportHit) || !supportHit.HasHit)
                return false;
            return (bottomY - supportHit.SurfaceY) <= MathF.Max(0.02f, maxGapMeters);
        }

        /// <summary>
        /// INV-01 garantisi: Urun kartindaki tum CompoundColliderShape bilesenlerini dunya yapi parcalariyla
        /// 3B SAT uzerinden test eder (0 B GC).
        /// </summary>
        public static bool TryCheckCompoundCollisionAgainstPieces(
            ModRegistry registry,
            in ModProductPhysicsBody body,
            ReadOnlySpan<RigidStructurePiece> worldPieces,
            out float maxPenetrationMeters,
            out int hitPieceIndex)
        {
            maxPenetrationMeters = 0f;
            hitPieceIndex = -1;
            if ((body.Flags & 1) == 0 || registry == null) return false;
            if (!registry.TryGetColliders(body.RuntimeId, out ReadOnlySpan<CompoundColliderShape> colliders) || colliders.Length == 0)
                return false;

            bool anyHit = false;
            for (int c = 0; c < colliders.Length; c++)
            {
                ref readonly CompoundColliderShape shape = ref colliders[c];
                Vector3 shapeWorldPos = body.Position + Vector3.Transform(shape.LocalCenter, body.Rotation);
                Quaternion shapeWorldRot = Quaternion.Normalize(body.Rotation * (shape.LocalRotation.LengthSquared() > 1e-8f ? shape.LocalRotation : Quaternion.Identity));
                Vector3 halfExtents = shape.Kind switch
                {
                    CompoundColliderKind.Sphere => new Vector3(shape.HalfExtentsOrRadius.X, shape.HalfExtentsOrRadius.X, shape.HalfExtentsOrRadius.X),
                    CompoundColliderKind.Capsule => new Vector3(shape.HalfExtentsOrRadius.X, MathF.Max(shape.HalfExtentsOrRadius.X, shape.HalfExtentsOrRadius.Y), shape.HalfExtentsOrRadius.X),
                    _ => shape.HalfExtentsOrRadius
                };

                OrientedBox3D obbA = OrientedBox3D.FromPositionRotationHalfExtents(shapeWorldPos, shapeWorldRot, halfExtents);

                for (int p = 0; p < worldPieces.Length; p++)
                {
                    ref readonly RigidStructurePiece piece = ref worldPieces[p];
                    bool hit;
                    float pen;
                    if (UniversalCollisionAndSupportSolver.IsBoxShape(in piece))
                    {
                        OrientedBox3D obbB = OrientedBox3D.FromPositionRotationSize(
                            piece.Position, piece.Rotation, new Vector3(piece.DiameterM, piece.DiameterM, piece.LengthM));
                        hit = UniversalCollisionAndSupportSolver.TryTestObbVsObb(in obbA, in obbB, out pen, out _, out _);
                    }
                    else
                    {
                        FiniteCylinder3D cylB = FiniteCylinder3D.FromPiece(in piece);
                        hit = UniversalCollisionAndSupportSolver.TryTestObbVsCylinder(in obbA, in cylB, out pen, out _, out _);
                    }

                    if (hit && pen > maxPenetrationMeters)
                    {
                        anyHit = true;
                        maxPenetrationMeters = pen;
                        hitPieceIndex = p;
                    }
                }
            }

            return anyHit;
        }
    }
}
