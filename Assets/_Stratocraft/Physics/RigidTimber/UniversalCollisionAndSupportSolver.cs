#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Stratocraft.Physics.RigidTimber
{
    public delegate bool VoxelSolidPredicate(int wx, int wy, int wz);

    public enum UnfastenedOutcome : byte
    {
        RestingStable = 0,
        TipOverEdge = 1,
        SlideDownSlope = 2,
        FreeFallAir = 3
    }

    public readonly struct OrientedBox3D
    {
        public readonly Vector3 Center;
        public readonly Vector3 AxisX;
        public readonly Vector3 AxisY;
        public readonly Vector3 AxisZ;
        public readonly Vector3 HalfExtents;

        public OrientedBox3D(Vector3 center, Vector3 axisX, Vector3 axisY, Vector3 axisZ, Vector3 halfExtents)
        {
            Center = center;
            AxisX = axisX;
            AxisY = axisY;
            AxisZ = axisZ;
            HalfExtents = halfExtents;
        }

        public static OrientedBox3D FromPositionRotationSize(Vector3 pos, Quaternion rot, Vector3 fullSize)
        {
            Quaternion q = rot.LengthSquared() > 1e-8f ? Quaternion.Normalize(rot) : Quaternion.Identity;
            return new OrientedBox3D(
                pos,
                Vector3.Transform(Vector3.UnitX, q),
                Vector3.Transform(Vector3.UnitY, q),
                Vector3.Transform(Vector3.UnitZ, q),
                new Vector3(
                    MathF.Max(1e-4f, fullSize.X * 0.5f),
                    MathF.Max(1e-4f, fullSize.Y * 0.5f),
                    MathF.Max(1e-4f, fullSize.Z * 0.5f)));
        }

        public static OrientedBox3D FromPositionRotationHalfExtents(Vector3 pos, Quaternion rot, Vector3 halfExtents)
        {
            Quaternion q = rot.LengthSquared() > 1e-8f ? Quaternion.Normalize(rot) : Quaternion.Identity;
            return new OrientedBox3D(
                pos,
                Vector3.Transform(Vector3.UnitX, q),
                Vector3.Transform(Vector3.UnitY, q),
                Vector3.Transform(Vector3.UnitZ, q),
                new Vector3(
                    MathF.Max(1e-4f, halfExtents.X),
                    MathF.Max(1e-4f, halfExtents.Y),
                    MathF.Max(1e-4f, halfExtents.Z)));
        }

        public static OrientedBox3D FromPiece(in RigidStructurePiece p)
        {
            Vector3 half = p.HalfExtents;
            if (half.X <= 1e-4f || half.Y <= 1e-4f || half.Z <= 1e-4f)
            {
                float r = MathF.Max(0.04f, p.DiameterM * 0.5f);
                float hl = MathF.Max(0.04f, p.LengthM * 0.5f);
                half = new Vector3(
                    half.X > 1e-4f ? half.X : r,
                    half.Y > 1e-4f ? half.Y : hl,
                    half.Z > 1e-4f ? half.Z : r);
            }
            return FromPositionRotationHalfExtents(p.Position, p.Rotation, half);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 GetAxis(int index) => index switch
        {
            0 => AxisX,
            1 => AxisY,
            _ => AxisZ
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetHalfExtent(int index) => index switch
        {
            0 => HalfExtents.X,
            1 => HalfExtents.Y,
            _ => HalfExtents.Z
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 WorldToLocal(Vector3 worldPt)
        {
            Vector3 d = worldPt - Center;
            return new Vector3(
                Vector3.Dot(d, AxisX),
                Vector3.Dot(d, AxisY),
                Vector3.Dot(d, AxisZ));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 LocalToWorld(Vector3 localPt)
        {
            return Center + AxisX * localPt.X + AxisY * localPt.Y + AxisZ * localPt.Z;
        }
    }

    public readonly struct FiniteCylinder3D
    {
        public readonly Vector3 Center;
        public readonly Vector3 UnitAxis;
        public readonly float HalfLength;
        public readonly float Radius;

        public FiniteCylinder3D(Vector3 center, Vector3 unitAxis, float halfLength, float radius)
        {
            Center = center;
            UnitAxis = unitAxis.LengthSquared() > 1e-8f ? Vector3.Normalize(unitAxis) : Vector3.UnitY;
            HalfLength = MathF.Max(1e-4f, halfLength);
            Radius = MathF.Max(1e-4f, radius);
        }

        public static FiniteCylinder3D FromPiece(in RigidStructurePiece p)
        {
            Quaternion q = p.Rotation.LengthSquared() > 1e-8f ? Quaternion.Normalize(p.Rotation) : Quaternion.Identity;
            Vector3 axis = Vector3.Transform(Vector3.UnitY, q);
            return new FiniteCylinder3D(
                p.Position,
                axis,
                MathF.Max(0.05f, p.LengthM * 0.5f),
                MathF.Max(0.03f, p.DiameterM * 0.5f));
        }
    }

    public struct SupportContactPoint
    {
        public Vector3 WorldPos;
        public Vector3 Normal;
        public int SupportIndex; // -1 = zemin/voksel, >= 0 = parca indeksi
        public float PenetrationDepth;
    }

    public struct ContactManifold4
    {
        public int Count;
        public SupportContactPoint P0;
        public SupportContactPoint P1;
        public SupportContactPoint P2;
        public SupportContactPoint P3;

        public readonly SupportContactPoint Get(int index) => index switch
        {
            0 => P0,
            1 => P1,
            2 => P2,
            _ => P3
        };

        public void Set(int index, in SupportContactPoint pt)
        {
            switch (index)
            {
                case 0: P0 = pt; break;
                case 1: P1 = pt; break;
                case 2: P2 = pt; break;
                default: P3 = pt; break;
            }
        }

        public void AddOrReplace(in SupportContactPoint pt)
        {
            // Ayni noktaya cok yakin bir destek varsa daha derin olani tut
            for (int i = 0; i < Count; i++)
            {
                SupportContactPoint existing = Get(i);
                if (Vector3.DistanceSquared(existing.WorldPos, pt.WorldPos) < 0.0025f)
                {
                    if (pt.PenetrationDepth > existing.PenetrationDepth)
                    {
                        Set(i, in pt);
                    }
                    return;
                }
            }

            if (Count < 4)
            {
                Set(Count++, in pt);
                return;
            }

            // 4 slot doluysa en genis 2B XZ destek cokgeni alanini koruyacak sekilde degistir (0 B GC)
            Span<SupportContactPoint> cands = stackalloc SupportContactPoint[5];
            cands[0] = P0;
            cands[1] = P1;
            cands[2] = P2;
            cands[3] = P3;
            cands[4] = pt;

            // En derin temas noktasini koruma yanlisi olmayan genel XZ alan + aciklik skorunu hesapla
            int bestDropIdx = 4; // varsayilan: mevcut 4'u koru
            float bestScore = ScoreManifoldSubsetXZ(cands, skipIdx: 4);
            for (int drop = 0; drop < 4; drop++)
            {
                float score = ScoreManifoldSubsetXZ(cands, skipIdx: drop);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestDropIdx = drop;
                }
            }

            if (bestDropIdx < 4)
            {
                Set(bestDropIdx, in pt);
            }
        }

        private static float ScoreManifoldSubsetXZ(ReadOnlySpan<SupportContactPoint> cands, int skipIdx)
        {
            Span<Vector2> q = stackalloc Vector2[4];
            int k = 0;
            float sumPen = 0f;
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < 5; i++)
            {
                if (i == skipIdx) continue;
                Vector3 wp = cands[i].WorldPos;
                q[k++] = new Vector2(wp.X, wp.Z);
                sumPen += cands[i].PenetrationDepth;
                if (wp.X < minX) minX = wp.X;
                if (wp.X > maxX) maxX = wp.X;
                if (wp.Z < minZ) minZ = wp.Z;
                if (wp.Z > maxZ) maxZ = wp.Z;
            }

            // Dort noktanin XZ duzlemindeki 3 olasi dortgen ucgenleme alani (0.5 * |cross|)
            float a0123 = 0.5f * (MathF.Abs((q[1].X - q[0].X) * (q[2].Y - q[0].Y) - (q[1].Y - q[0].Y) * (q[2].X - q[0].X))
                                + MathF.Abs((q[2].X - q[0].X) * (q[3].Y - q[0].Y) - (q[2].Y - q[0].Y) * (q[3].X - q[0].X)));
            float a0213 = 0.5f * (MathF.Abs((q[2].X - q[0].X) * (q[1].Y - q[0].Y) - (q[2].Y - q[0].Y) * (q[1].X - q[0].X))
                                + MathF.Abs((q[1].X - q[0].X) * (q[3].Y - q[0].Y) - (q[1].Y - q[0].Y) * (q[3].X - q[0].X)));
            float a0132 = 0.5f * (MathF.Abs((q[1].X - q[0].X) * (q[3].Y - q[0].Y) - (q[1].Y - q[0].Y) * (q[3].X - q[0].X))
                                + MathF.Abs((q[3].X - q[0].X) * (q[2].Y - q[0].Y) - (q[3].Y - q[0].Y) * (q[2].X - q[0].X)));
            float xzQuadArea = MathF.Max(a0123, MathF.Max(a0213, a0132));
            float xzBoundingSpan = (maxX - minX) + (maxZ - minZ);
            return xzQuadArea + 0.15f * xzBoundingSpan + 0.05f * sumPen;
        }
    }

    public struct UnfastenedStabilityResult
    {
        public UnfastenedOutcome Outcome;
        public float SignedStabilityMarginMeters;
        public float SlopeAngleRad;
        public float SlopeTan;
        public Vector3 AverageSupportNormal;
        public Vector3 PivotPointWorld;
        public Vector3 TorqueDirectionWorld;
        public Vector3 DownhillDirectionWorld;
    }

    /// <summary>
    /// Faz F1: 0 B GC Evrensel OBB-OBB (15-eksen SAT), OBB-Silindir, OBB-Voxel temas
    /// ve 2B Andrew's Monotone Chain destek cokgeni stabilite cozucusu.
    /// </summary>
    public static class UniversalCollisionAndSupportSolver
    {
        private const float DegeneracyEpsSq = 1e-6f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsBoxShape(in RigidStructurePiece p)
        {
            return p.Kind == RigidTimberPieceKind.Plank
                || p.Kind == RigidTimberPieceKind.RoofSheathing
                || p.Kind == RigidTimberPieceKind.MasonryBlock
                || p.Kind == RigidTimberPieceKind.ConcreteElement
                || p.Kind == RigidTimberPieceKind.SteelHBeam
                || p.Kind == RigidTimberPieceKind.SteelDeck
                || p.Kind == RigidTimberPieceKind.FormworkPanel
                || p.Kind == RigidTimberPieceKind.ArchVoussoir
                || p.Kind == RigidTimberPieceKind.ArchKeystone
                || p.HalfExtents.X > p.DiameterM * 0.65f
                || p.HalfExtents.Z > p.DiameterM * 0.65f;
        }

        public static bool TryTestObbVsObb(
            in OrientedBox3D a,
            in OrientedBox3D b,
            out float penetrationDepth,
            out Vector3 mtvNormal)
        {
            return TryTestObbVsObb(in a, in b, out penetrationDepth, out mtvNormal, out _);
        }

        /// <summary>
        /// Tam 15-eksenli SAT (3 A ekseni + 3 B ekseni + 9 kenar capraz carpimi Ax x By).
        /// mtvNormal daima B -> A yonune bakar (A'yi B'den ayirir).
        /// </summary>
        public static bool TryTestObbVsObb(
            in OrientedBox3D a,
            in OrientedBox3D b,
            out float penetrationDepth,
            out Vector3 mtvNormal,
            out Vector3 contactPointWorld)
        {
            Vector3 d = a.Center - b.Center;
            float minOverlap = float.MaxValue;
            Vector3 bestAxis = Vector3.UnitY;
            int bestAxisCode = 0; // 0..2 = A faces, 3..5 = B faces, 6..14 = cross

            // 1) A'nin 3 yuzey ekseni
            for (int i = 0; i < 3; i++)
            {
                Vector3 axis = a.GetAxis(i);
                float rA = a.GetHalfExtent(i);
                float rB = b.HalfExtents.X * MathF.Abs(Vector3.Dot(b.AxisX, axis))
                         + b.HalfExtents.Y * MathF.Abs(Vector3.Dot(b.AxisY, axis))
                         + b.HalfExtents.Z * MathF.Abs(Vector3.Dot(b.AxisZ, axis));
                float dist = MathF.Abs(Vector3.Dot(d, axis));
                float overlap = (rA + rB) - dist;
                if (overlap <= 0f)
                {
                    penetrationDepth = 0f;
                    mtvNormal = Vector3.Zero;
                    contactPointWorld = Vector3.Zero;
                    return false;
                }
                if (overlap < minOverlap)
                {
                    minOverlap = overlap;
                    bestAxis = axis;
                    bestAxisCode = i;
                }
            }

            // 2) B'nin 3 yuzey ekseni
            for (int j = 0; j < 3; j++)
            {
                Vector3 axis = b.GetAxis(j);
                float rA = a.HalfExtents.X * MathF.Abs(Vector3.Dot(a.AxisX, axis))
                         + a.HalfExtents.Y * MathF.Abs(Vector3.Dot(a.AxisY, axis))
                         + a.HalfExtents.Z * MathF.Abs(Vector3.Dot(a.AxisZ, axis));
                float rB = b.GetHalfExtent(j);
                float dist = MathF.Abs(Vector3.Dot(d, axis));
                float overlap = (rA + rB) - dist;
                if (overlap <= 0f)
                {
                    penetrationDepth = 0f;
                    mtvNormal = Vector3.Zero;
                    contactPointWorld = Vector3.Zero;
                    return false;
                }
                if (overlap < minOverlap)
                {
                    minOverlap = overlap;
                    bestAxis = axis;
                    bestAxisCode = 3 + j;
                }
            }

            // 3) 9 kenar-kenar capraz ekseni (1e-6f dejenerelik korumali)
            for (int i = 0; i < 3; i++)
            {
                Vector3 ai = a.GetAxis(i);
                for (int j = 0; j < 3; j++)
                {
                    Vector3 bj = b.GetAxis(j);
                    Vector3 cross = Vector3.Cross(ai, bj);
                    float lenSq = cross.LengthSquared();
                    if (lenSq <= DegeneracyEpsSq) continue;

                    Vector3 axis = cross / MathF.Sqrt(lenSq);
                    float rA = a.HalfExtents.X * MathF.Abs(Vector3.Dot(a.AxisX, axis))
                             + a.HalfExtents.Y * MathF.Abs(Vector3.Dot(a.AxisY, axis))
                             + a.HalfExtents.Z * MathF.Abs(Vector3.Dot(a.AxisZ, axis));
                    float rB = b.HalfExtents.X * MathF.Abs(Vector3.Dot(b.AxisX, axis))
                             + b.HalfExtents.Y * MathF.Abs(Vector3.Dot(b.AxisY, axis))
                             + b.HalfExtents.Z * MathF.Abs(Vector3.Dot(b.AxisZ, axis));
                    float dist = MathF.Abs(Vector3.Dot(d, axis));
                    float overlap = (rA + rB) - dist;
                    if (overlap <= 0f)
                    {
                        penetrationDepth = 0f;
                        mtvNormal = Vector3.Zero;
                        contactPointWorld = Vector3.Zero;
                        return false;
                    }
                    // Esitlik durumunda yuzey eksenlerini kenar eksenlerine tercih et
                    if (overlap < minOverlap - 1e-5f)
                    {
                        minOverlap = overlap;
                        bestAxis = axis;
                        bestAxisCode = 6 + i * 3 + j;
                    }
                }
            }

            // mtvNormal daima B -> A yonunde
            if (Vector3.Dot(d, bestAxis) < 0f)
            {
                bestAxis = -bestAxis;
            }

            penetrationDepth = minOverlap;
            mtvNormal = bestAxis;

            // Temas noktasi tahmini (B -> A yonune gore en derin noktalar)
            if (bestAxisCode < 3)
            {
                // B'nin -mtvNormal yonundeki en uc kosesi A'ya girer
                Vector3 ptB = SupportPointOnObb(in b, mtvNormal);
                Vector3 clampedOnA = a.LocalToWorld(ClampLocalToObb(a.WorldToLocal(ptB), a.HalfExtents));
                contactPointWorld = 0.5f * (ptB + clampedOnA);
            }
            else if (bestAxisCode < 6)
            {
                // A'nin -mtvNormal yonundeki en uc kosesi B'ye girer
                Vector3 ptA = SupportPointOnObb(in a, -mtvNormal);
                Vector3 clampedOnB = b.LocalToWorld(ClampLocalToObb(b.WorldToLocal(ptA), b.HalfExtents));
                contactPointWorld = 0.5f * (ptA + clampedOnB);
            }
            else
            {
                Vector3 ptA = SupportPointOnObb(in a, -mtvNormal);
                Vector3 ptB = SupportPointOnObb(in b, mtvNormal);
                contactPointWorld = 0.5f * (ptA + ptB);
            }

            return true;
        }

        public static bool TryTestObbVsCylinder(
            in OrientedBox3D obb,
            in FiniteCylinder3D cyl,
            out float penetrationDepth,
            out Vector3 normalCylToObb)
        {
            return TryTestObbVsCylinder(in obb, in cyl, out penetrationDepth, out normalCylToObb, out _);
        }

        /// <summary>
        /// Sonlu silindir eksen segmenti [Center - Axis*HalfLength, Center + Axis*HalfLength] ile OBB arasindaki
        /// kesin temas testi. normalCylToObb daima silindirden OBB'ye bakar.
        /// </summary>
        public static bool TryTestObbVsCylinder(
            in OrientedBox3D obb,
            in FiniteCylinder3D cyl,
            out float penetrationDepth,
            out Vector3 normalCylToObb,
            out Vector3 contactPointWorld)
        {
            Vector3 p0World = cyl.Center - cyl.UnitAxis * cyl.HalfLength;
            Vector3 p1World = cyl.Center + cyl.UnitAxis * cyl.HalfLength;
            Vector3 p0Local = obb.WorldToLocal(p0World);
            Vector3 p1Local = obb.WorldToLocal(p1World);
            Vector3 segLocal = p1Local - p0Local;
            Vector3 h = obb.HalfExtents;

            // Segment uzerinde OBB'ye en yakin noktayi parcali kuadratik minimizasyonla kesin bul (0 B GC)
            Span<float> breaks = stackalloc float[8];
            int bCount = 0;
            breaks[bCount++] = 0f;
            breaks[bCount++] = 1f;

            for (int axis = 0; axis < 3; axis++)
            {
                float dir = GetVec3Comp(segLocal, axis);
                if (MathF.Abs(dir) <= 1e-7f) continue;
                float start = GetVec3Comp(p0Local, axis);
                float ext = GetVec3Comp(h, axis);
                float tNeg = (-ext - start) / dir;
                float tPos = (ext - start) / dir;
                if (tNeg > 1e-6f && tNeg < 1f - 1e-6f) breaks[bCount++] = tNeg;
                if (tPos > 1e-6f && tPos < 1f - 1e-6f) breaks[bCount++] = tPos;
            }

            // Kucuk insertion sort (<= 8 eleman)
            for (int i = 1; i < bCount; i++)
            {
                float key = breaks[i];
                int j = i - 1;
                while (j >= 0 && breaks[j] > key)
                {
                    breaks[j + 1] = breaks[j];
                    j--;
                }
                breaks[j + 1] = key;
            }

            float bestT = 0f;
            float bestDistSq = float.MaxValue;
            Vector3 bestQLocal = p0Local;
            Vector3 bestClampedLocal = ClampLocalToObb(p0Local, h);

            for (int i = 0; i < bCount - 1; i++)
            {
                float ta = breaks[i];
                float tb = breaks[i + 1];
                if (tb - ta <= 1e-7f) continue;

                float tm = 0.5f * (ta + tb);
                Vector3 qMid = p0Local + segLocal * tm;
                float aQuad = 0f;
                float bQuad = 0f;

                if (qMid.X < -h.X || qMid.X > h.X)
                {
                    float bound = qMid.X < -h.X ? -h.X : h.X;
                    aQuad += segLocal.X * segLocal.X;
                    bQuad += segLocal.X * (p0Local.X - bound);
                }
                if (qMid.Y < -h.Y || qMid.Y > h.Y)
                {
                    float bound = qMid.Y < -h.Y ? -h.Y : h.Y;
                    aQuad += segLocal.Y * segLocal.Y;
                    bQuad += segLocal.Y * (p0Local.Y - bound);
                }
                if (qMid.Z < -h.Z || qMid.Z > h.Z)
                {
                    float bound = qMid.Z < -h.Z ? -h.Z : h.Z;
                    aQuad += segLocal.Z * segLocal.Z;
                    bQuad += segLocal.Z * (p0Local.Z - bound);
                }

                float tOpt = aQuad > 1e-9f ? Math.Clamp(-bQuad / aQuad, ta, tb) : tm;
                Vector3 q = p0Local + segLocal * tOpt;
                Vector3 clamped = ClampLocalToObb(q, h);
                float dSq = Vector3.DistanceSquared(q, clamped);

                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestT = tOpt;
                    bestQLocal = q;
                    bestClampedLocal = clamped;
                }
            }

            // Ek uc nokta kontrolu (dejenere sifir uzunluklu segment dahil)
            for (int endIdx = 0; endIdx < 2; endIdx++)
            {
                float tEnd = endIdx == 0 ? 0f : 1f;
                Vector3 qEnd = endIdx == 0 ? p0Local : p1Local;
                Vector3 cEnd = ClampLocalToObb(qEnd, h);
                float dSqEnd = Vector3.DistanceSquared(qEnd, cEnd);
                if (dSqEnd < bestDistSq)
                {
                    bestDistSq = dSqEnd;
                    bestT = tEnd;
                    bestQLocal = qEnd;
                    bestClampedLocal = cEnd;
                }
            }

            Vector3 qBestWorld = obb.LocalToWorld(bestQLocal);
            Vector3 clampedWorld = obb.LocalToWorld(bestClampedLocal);

            if (bestDistSq > 1e-10f)
            {
                float dist = MathF.Sqrt(bestDistSq);
                if (dist >= cyl.Radius)
                {
                    penetrationDepth = 0f;
                    normalCylToObb = Vector3.Zero;
                    contactPointWorld = Vector3.Zero;
                    return false;
                }

                Vector3 deltaW = clampedWorld - qBestWorld;
                // Sonlu duz kapak kontrolu: uclardan eksen disina tasan noktalar silindire ait degildir
                if (bestT <= 1e-5f)
                {
                    float outwardAxial = Vector3.Dot(deltaW, -cyl.UnitAxis);
                    if (outwardAxial > 1e-4f)
                    {
                        penetrationDepth = 0f;
                        normalCylToObb = Vector3.Zero;
                        contactPointWorld = Vector3.Zero;
                        return false;
                    }
                }
                else if (bestT >= 1f - 1e-5f)
                {
                    float outwardAxial = Vector3.Dot(deltaW, cyl.UnitAxis);
                    if (outwardAxial > 1e-4f)
                    {
                        penetrationDepth = 0f;
                        normalCylToObb = Vector3.Zero;
                        contactPointWorld = Vector3.Zero;
                        return false;
                    }
                }

                penetrationDepth = cyl.Radius - dist;
                normalCylToObb = deltaW / dist; // Silindirden OBB'ye
                contactPointWorld = clampedWorld;
                return true;
            }

            // Silindir ekseni OBB'nin icine girmis: kesin OBB-Silindir SAT eksenleri ile minimum cikis derinligini ve yonunu bul
            Vector3 dCenters = obb.Center - cyl.Center;
            float minOverlap = float.MaxValue;
            Vector3 bestAxis = obb.AxisY;

            for (int i = 0; i < 4; i++)
            {
                Vector3 axis = i < 3 ? obb.GetAxis(i) : cyl.UnitAxis;
                float rObb = obb.HalfExtents.X * MathF.Abs(Vector3.Dot(obb.AxisX, axis))
                           + obb.HalfExtents.Y * MathF.Abs(Vector3.Dot(obb.AxisY, axis))
                           + obb.HalfExtents.Z * MathF.Abs(Vector3.Dot(obb.AxisZ, axis));
                float cosA = MathF.Abs(Vector3.Dot(axis, cyl.UnitAxis));
                float sinA = MathF.Sqrt(MathF.Max(0f, 1f - cosA * cosA));
                float rCyl = cyl.HalfLength * cosA + cyl.Radius * sinA;
                float overlap = (rObb + rCyl) - MathF.Abs(Vector3.Dot(dCenters, axis));
                if (overlap <= 0f)
                {
                    penetrationDepth = 0f;
                    normalCylToObb = Vector3.Zero;
                    contactPointWorld = Vector3.Zero;
                    return false;
                }
                if (overlap < minOverlap)
                {
                    minOverlap = overlap;
                    bestAxis = axis;
                }
            }

            for (int i = 0; i < 3; i++)
            {
                Vector3 cross = Vector3.Cross(obb.GetAxis(i), cyl.UnitAxis);
                float lenSq = cross.LengthSquared();
                if (lenSq <= DegeneracyEpsSq) continue;
                Vector3 axis = cross / MathF.Sqrt(lenSq);
                float rObb = obb.HalfExtents.X * MathF.Abs(Vector3.Dot(obb.AxisX, axis))
                           + obb.HalfExtents.Y * MathF.Abs(Vector3.Dot(obb.AxisY, axis))
                           + obb.HalfExtents.Z * MathF.Abs(Vector3.Dot(obb.AxisZ, axis));
                float rCyl = cyl.Radius; // axis is perpendicular to cyl.UnitAxis
                float overlap = (rObb + rCyl) - MathF.Abs(Vector3.Dot(dCenters, axis));
                if (overlap <= 0f)
                {
                    penetrationDepth = 0f;
                    normalCylToObb = Vector3.Zero;
                    contactPointWorld = Vector3.Zero;
                    return false;
                }
                if (overlap < minOverlap - 1e-5f)
                {
                    minOverlap = overlap;
                    bestAxis = axis;
                }
            }

            if (Vector3.Dot(dCenters, bestAxis) < 0f)
            {
                bestAxis = -bestAxis;
            }

            penetrationDepth = minOverlap;
            normalCylToObb = bestAxis;
            contactPointWorld = qBestWorld;
            return true;
        }

        public static bool TryTestObbVsVoxelChecker(
            in OrientedBox3D obb,
            VoxelSolidPredicate isSolid,
            out float penetrationDepth,
            out Vector3 pushOutNormal,
            float skinMeters = 0.001f)
        {
            return TryTestObbVsVoxelChecker(in obb, isSolid, out penetrationDepth, out pushOutNormal, out _, skinMeters);
        }

        /// <summary>
        /// OBB'yi 2mm'ye kadar toleransla voksel izgarasiyla test eder ve en derin itme normalini (voksel -> OBB) doner.
        /// </summary>
        public static bool TryTestObbVsVoxelChecker(
            in OrientedBox3D obb,
            VoxelSolidPredicate isSolid,
            out float penetrationDepth,
            out Vector3 pushOutNormal,
            out Vector3 deepestContactPoint,
            float skinMeters = 0.001f)
        {
            float skin = Math.Clamp(skinMeters, 0f, 0.002f);
            Vector3 worldExt = new Vector3(
                obb.HalfExtents.X * MathF.Abs(obb.AxisX.X) + obb.HalfExtents.Y * MathF.Abs(obb.AxisY.X) + obb.HalfExtents.Z * MathF.Abs(obb.AxisZ.X),
                obb.HalfExtents.X * MathF.Abs(obb.AxisX.Y) + obb.HalfExtents.Y * MathF.Abs(obb.AxisY.Y) + obb.HalfExtents.Z * MathF.Abs(obb.AxisZ.Y),
                obb.HalfExtents.X * MathF.Abs(obb.AxisX.Z) + obb.HalfExtents.Y * MathF.Abs(obb.AxisY.Z) + obb.HalfExtents.Z * MathF.Abs(obb.AxisZ.Z));

            int minX = (int)MathF.Floor(obb.Center.X - worldExt.X - skin);
            int maxX = (int)MathF.Floor(obb.Center.X + worldExt.X + skin);
            int minY = (int)MathF.Floor(obb.Center.Y - worldExt.Y - skin);
            int maxY = (int)MathF.Floor(obb.Center.Y + worldExt.Y + skin);
            int minZ = (int)MathF.Floor(obb.Center.Z - worldExt.Z - skin);
            int maxZ = (int)MathF.Floor(obb.Center.Z + worldExt.Z + skin);

            int countX = maxX - minX + 1;
            int countY = maxY - minY + 1;
            int countZ = maxZ - minZ + 1;
            long totalCells = (long)countX * countY * countZ;

            float bestPen = 0f;
            Vector3 bestNormal = Vector3.Zero;
            Vector3 bestContact = Vector3.Zero;
            Vector3 voxelHalf = new Vector3(0.5f + skin, 0.5f + skin, 0.5f + skin);

            if (totalCells > 0 && totalCells <= 192)
            {
                for (int wx = minX; wx <= maxX; wx++)
                for (int wy = minY; wy <= maxY; wy++)
                for (int wz = minZ; wz <= maxZ; wz++)
                {
                    if (!isSolid(wx, wy, wz)) continue;
                    var voxBox = new OrientedBox3D(
                        new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f),
                        Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ,
                        voxelHalf);

                    if (TryTestObbVsObb(in obb, in voxBox, out float pen, out Vector3 n, out Vector3 cpt) && pen > bestPen)
                    {
                        bestPen = pen;
                        bestNormal = n;
                        bestContact = cpt;
                    }
                }
            }
            else
            {
                // Genis OBB icin kose + kafes orneklemesi (0 B GC)
                int nx = Math.Clamp((int)MathF.Ceiling(obb.HalfExtents.X * 2f / 0.45f) + 1, 3, 7);
                int ny = Math.Clamp((int)MathF.Ceiling(obb.HalfExtents.Y * 2f / 0.45f) + 1, 3, 7);
                int nz = Math.Clamp((int)MathF.Ceiling(obb.HalfExtents.Z * 2f / 0.45f) + 1, 3, 7);

                for (int ix = 0; ix < nx; ix++)
                {
                    float fx = -1f + 2f * ix / (nx - 1);
                    for (int iy = 0; iy < ny; iy++)
                    {
                        float fy = -1f + 2f * iy / (ny - 1);
                        for (int iz = 0; iz < nz; iz++)
                        {
                            float fz = -1f + 2f * iz / (nz - 1);
                            Vector3 wp = obb.LocalToWorld(new Vector3(
                                fx * (obb.HalfExtents.X + skin),
                                fy * (obb.HalfExtents.Y + skin),
                                fz * (obb.HalfExtents.Z + skin)));
                            int wx = (int)MathF.Floor(wp.X);
                            int wy = (int)MathF.Floor(wp.Y);
                            int wz = (int)MathF.Floor(wp.Z);
                            if (!isSolid(wx, wy, wz)) continue;

                            var voxBox = new OrientedBox3D(
                                new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f),
                                Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ,
                                voxelHalf);
                            if (TryTestObbVsObb(in obb, in voxBox, out float pen, out Vector3 n, out Vector3 cpt) && pen > bestPen)
                            {
                                bestPen = pen;
                                bestNormal = n;
                                bestContact = cpt;
                            }
                        }
                    }
                }
            }

            penetrationDepth = bestPen;
            pushOutNormal = bestNormal;
            deepestContactPoint = bestContact;
            return bestPen > 0f;
        }

        public static int CollectObbSupportContacts(
            in RigidStructurePiece targetPiece,
            ReadOnlySpan<RigidStructurePiece> existingPieces,
            int ignorePieceIndex,
            IVoxelSoilSampler? soilSampler,
            out ContactManifold4 manifold,
            float contactSkinMeters = 0.035f)
        {
            OrientedBox3D targetObb = OrientedBox3D.FromPiece(in targetPiece);
            return CollectObbSupportContacts(
                in targetObb,
                targetPiece.PieceId,
                existingPieces,
                ignorePieceIndex,
                soilSampler,
                out manifold,
                contactSkinMeters);
        }

        public static int CollectObbSupportContacts(
            in OrientedBox3D targetObb,
            ReadOnlySpan<RigidStructurePiece> existingPieces,
            int ignorePieceIndex,
            IVoxelSoilSampler? soilSampler,
            out ContactManifold4 manifold,
            float contactSkinMeters = 0.035f)
        {
            return CollectObbSupportContacts(
                in targetObb,
                targetPieceId: 0u,
                existingPieces,
                ReadOnlySpan<int>.Empty,
                useCandidateIndices: false,
                ignorePieceIndex,
                soilSampler,
                out manifold,
                contactSkinMeters);
        }

        public static int CollectObbSupportContacts(
            in OrientedBox3D targetObb,
            ReadOnlySpan<RigidStructurePiece> existingPieces,
            ReadOnlySpan<int> candidateIndices,
            int ignorePieceIndex,
            IVoxelSoilSampler? soilSampler,
            out ContactManifold4 manifold,
            float contactSkinMeters = 0.035f)
        {
            return CollectObbSupportContacts(
                in targetObb,
                targetPieceId: 0u,
                existingPieces,
                candidateIndices,
                useCandidateIndices: true,
                ignorePieceIndex,
                soilSampler,
                out manifold,
                contactSkinMeters);
        }

        private static int CollectObbSupportContacts(
            in OrientedBox3D targetObb,
            uint targetPieceId,
            ReadOnlySpan<RigidStructurePiece> existingPieces,
            int ignorePieceIndex,
            IVoxelSoilSampler? soilSampler,
            out ContactManifold4 manifold,
            float contactSkinMeters)
        {
            return CollectObbSupportContacts(
                in targetObb,
                targetPieceId,
                existingPieces,
                ReadOnlySpan<int>.Empty,
                useCandidateIndices: false,
                ignorePieceIndex,
                soilSampler,
                out manifold,
                contactSkinMeters);
        }

        private static int CollectObbSupportContacts(
            in OrientedBox3D targetObb,
            uint targetPieceId,
            ReadOnlySpan<RigidStructurePiece> existingPieces,
            ReadOnlySpan<int> candidateIndices,
            bool useCandidateIndices,
            int ignorePieceIndex,
            IVoxelSoilSampler? soilSampler,
            out ContactManifold4 manifold,
            float contactSkinMeters)
        {
            manifold = default;
            float skin = MathF.Max(0.002f, contactSkinMeters);

            // Hedef OBB'yi destek algilama icin skin kadar genislet
            var expandedTarget = new OrientedBox3D(
                targetObb.Center,
                targetObb.AxisX,
                targetObb.AxisY,
                targetObb.AxisZ,
                targetObb.HalfExtents + new Vector3(skin, skin, skin));

            // 1) Mevcut yapi parcalari uzerindeki destekler (StaticAnchored / RestingUnfastened / StaticLooseEntity)
            float targetLooseR = expandedTarget.HalfExtents.X + expandedTarget.HalfExtents.Y + expandedTarget.HalfExtents.Z;
            int loopCount = useCandidateIndices ? candidateIndices.Length : existingPieces.Length;
            for (int q = 0; q < loopCount; q++)
            {
                int j = useCandidateIndices ? candidateIndices[q] : q;
                if ((uint)j >= (uint)existingPieces.Length || j == ignorePieceIndex) continue;
                ref readonly RigidStructurePiece other = ref existingPieces[j];
                if (targetPieceId != 0u && other.PieceId == targetPieceId) continue;
                if (other.State == RigidTimberState.DynamicActive) continue;

                float otherLooseR = MathF.Max(
                    other.LengthM * 0.5f + other.DiameterM * 0.5f,
                    other.HalfExtents.X + other.HalfExtents.Y + other.HalfExtents.Z);
                float maxDist = targetLooseR + otherLooseR;
                if ((other.Position - expandedTarget.Center).LengthSquared() > maxDist * maxDist) continue;

                if (IsBoxShape(in other))
                {
                    OrientedBox3D suppObb = OrientedBox3D.FromPiece(in other);
                    if (TryTestObbVsObb(in expandedTarget, in suppObb, out float pen, out Vector3 nBtoA, out Vector3 cpt))
                    {
                        if (nBtoA.Y > 0.20f)
                        {
                            CollectBoxOnBoxPatchPoints(in targetObb, in suppObb, j, nBtoA, pen, cpt, skin, ref manifold);
                        }
                    }
                }
                else
                {
                    FiniteCylinder3D suppCyl = FiniteCylinder3D.FromPiece(in other);
                    if (TryTestObbVsCylinder(in expandedTarget, in suppCyl, out float pen, out Vector3 nCylToObb, out Vector3 cpt))
                    {
                        if (nCylToObb.Y > 0.20f)
                        {
                            CollectObbOnCylinderPatchPoints(in targetObb, in suppCyl, j, nCylToObb, pen, cpt, ref manifold);
                        }
                    }
                }
            }

            // 2) Zemin yuzeyi destek kontrolu (alt yuzeyin 4 kosesi)
            if (soilSampler != null)
            {
                Span<Vector3> bottomCorners = stackalloc Vector3[4];
                GetLowestFaceCorners(in targetObb, bottomCorners);
                for (int c = 0; c < 4; c++)
                {
                    Vector3 corner = bottomCorners[c];
                    if (soilSampler.TrySampleGroundSurfaceY(corner.X, corner.Z, corner.Y + 0.45f, out float gy, out _))
                    {
                        float gap = corner.Y - gy;
                        if (gap <= skin && gap >= -0.45f)
                        {
                            manifold.AddOrReplace(new SupportContactPoint
                            {
                                WorldPos = new Vector3(corner.X, gy, corner.Z),
                                Normal = Vector3.UnitY,
                                SupportIndex = -1,
                                PenetrationDepth = MathF.Max(0.001f, skin - gap)
                            });
                        }
                    }
                }
            }

            return manifold.Count;
        }

        /// <summary>
        /// 2B Andrew's Monotone Chain destek cokgeni (stackalloc Vector2[16], 0 B GC):
        /// CoM cokgenin disindaysa TipOverEdge (pivot &amp; r x mg torku),
        /// egim tan(theta) > mu ise SlideDownSlope, aksi halde RestingStable doner.
        /// </summary>
        public static UnfastenedStabilityResult EvaluateUnfastenedStability(
            Vector3 comWorld,
            float massKg,
            in ContactManifold4 manifold,
            float staticFrictionMu = 0.42f)
        {
            var res = new UnfastenedStabilityResult
            {
                Outcome = UnfastenedOutcome.FreeFallAir,
                SignedStabilityMarginMeters = -1f,
                AverageSupportNormal = Vector3.UnitY
            };

            if (manifold.Count <= 0)
            {
                return res;
            }

            Vector3 nSum = Vector3.Zero;
            for (int i = 0; i < manifold.Count; i++)
            {
                nSum += manifold.Get(i).Normal;
            }
            Vector3 avgN = nSum.LengthSquared() > 1e-6f ? Vector3.Normalize(nSum) : Vector3.UnitY;
            res.AverageSupportNormal = avgN;

            float cosTheta = Math.Clamp(avgN.Y, -1f, 1f);
            float slopeRad = cosTheta > 0f ? MathF.Acos(Math.Clamp(cosTheta, 0f, 1f)) : MathF.PI * 0.5f;
            float slopeTan = cosTheta > 1e-4f
                ? MathF.Sqrt(MathF.Max(0f, 1f - cosTheta * cosTheta)) / cosTheta
                : 100f;
            res.SlopeAngleRad = slopeRad;
            res.SlopeTan = slopeTan;

            Vector3 downhill = -Vector3.UnitY - avgN * Vector3.Dot(-Vector3.UnitY, avgN);
            if (downhill.LengthSquared() > 1e-6f)
            {
                downhill = Vector3.Normalize(downhill);
            }
            res.DownhillDirectionWorld = downhill;

            // Yatay (X, Z) destek noktalarini topla (yercekimi cekul hatti testi)
            Span<Vector2> pts = stackalloc Vector2[16];
            int count = Math.Min(manifold.Count, 16);
            for (int i = 0; i < count; i++)
            {
                Vector3 wp = manifold.Get(i).WorldPos;
                pts[i] = new Vector2(wp.X, wp.Z);
            }

            Vector2 comXZ = new Vector2(comWorld.X, comWorld.Z);
            float avgY = 0f;
            for (int i = 0; i < count; i++) avgY += manifold.Get(i).WorldPos.Y;
            avgY /= count;

            float signedMargin;
            Vector3 pivotWorld;

            if (count == 1)
            {
                Vector3 p0 = manifold.P0.WorldPos;
                float dist = Vector2.Distance(comXZ, new Vector2(p0.X, p0.Z));
                signedMargin = dist <= 0.015f ? 0f : -dist;
                pivotWorld = p0;
            }
            else if (count == 2)
            {
                Vector2 a = pts[0], b = pts[1];
                Vector2 closest = ClosestPointOnSegment2D(comXZ, a, b, out float tSeg);
                float dist = Vector2.Distance(comXZ, closest);
                signedMargin = dist <= 0.015f ? 0f : -dist;
                pivotWorld = Vector3.Lerp(manifold.P0.WorldPos, manifold.P1.WorldPos, tSeg);
            }
            else
            {
                // Andrew's Monotone Chain: pts[0..count] sirala (lexicographic X, sonra Y)
                for (int i = 1; i < count; i++)
                {
                    Vector2 key = pts[i];
                    int j = i - 1;
                    while (j >= 0 && (pts[j].X > key.X || (pts[j].X == key.X && pts[j].Y > key.Y)))
                    {
                        pts[j + 1] = pts[j];
                        j--;
                    }
                    pts[j + 1] = key;
                }

                // Tekrarlayan noktalari temizle
                int uCount = 0;
                for (int i = 0; i < count; i++)
                {
                    if (uCount == 0 || Vector2.DistanceSquared(pts[uCount - 1], pts[i]) > 1e-6f)
                    {
                        pts[uCount++] = pts[i];
                    }
                }

                Span<Vector2> hull = stackalloc Vector2[16];
                int k = 0;

                // Alt kabuk
                for (int i = 0; i < uCount; i++)
                {
                    while (k >= 2 && Cross2D(hull[k - 2], hull[k - 1], pts[i]) <= 1e-6f)
                    {
                        k--;
                    }
                    hull[k++] = pts[i];
                }

                // Ust kabuk
                int lowerLimit = k + 1;
                for (int i = uCount - 2; i >= 0; i--)
                {
                    while (k >= lowerLimit && Cross2D(hull[k - 2], hull[k - 1], pts[i]) <= 1e-6f)
                    {
                        k--;
                    }
                    hull[k++] = pts[i];
                }

                int hullLen = k > 1 ? k - 1 : k;
                if (hullLen < 3)
                {
                    // Esgdogrusal noktalar -> en uzun segmente dus
                    Vector2 a = pts[0];
                    Vector2 b = pts[Math.Max(0, uCount - 1)];
                    Vector2 closest = ClosestPointOnSegment2D(comXZ, a, b, out _);
                    float dist = Vector2.Distance(comXZ, closest);
                    signedMargin = dist <= 0.015f ? 0f : -dist;
                    pivotWorld = new Vector3(closest.X, avgY, closest.Y);
                }
                else
                {
                    bool inside = true;
                    float minEdgeDist = float.MaxValue;
                    float minOutDistSq = float.MaxValue;
                    Vector2 bestPivot2D = hull[0];

                    for (int i = 0; i < hullLen; i++)
                    {
                        Vector2 va = hull[i];
                        Vector2 vb = hull[(i + 1) % hullLen];
                        Vector2 edge = vb - va;
                        float edgeLen = edge.Length();
                        if (edgeLen <= 1e-6f) continue;

                        // CCW kabukta sol taraf iceridir: cross(edge, com - va) >= 0
                        float signedEdgeDist = (edge.X * (comXZ.Y - va.Y) - edge.Y * (comXZ.X - va.X)) / edgeLen;
                        if (signedEdgeDist < -1e-4f)
                        {
                            inside = false;
                        }
                        if (signedEdgeDist < minEdgeDist)
                        {
                            minEdgeDist = signedEdgeDist;
                        }

                        Vector2 cl = ClosestPointOnSegment2D(comXZ, va, vb, out _);
                        float dSq = Vector2.DistanceSquared(comXZ, cl);
                        if (dSq < minOutDistSq)
                        {
                            minOutDistSq = dSq;
                            bestPivot2D = cl;
                        }
                    }

                    signedMargin = inside ? MathF.Max(0f, minEdgeDist) : -MathF.Sqrt(minOutDistSq);
                    pivotWorld = new Vector3(bestPivot2D.X, avgY, bestPivot2D.Y);
                }
            }

            res.SignedStabilityMarginMeters = signedMargin;
            res.PivotPointWorld = pivotWorld;

            if (signedMargin < -1e-4f)
            {
                res.Outcome = UnfastenedOutcome.TipOverEdge;
                Vector3 r = comWorld - pivotWorld;
                Vector3 mg = new Vector3(0f, -MathF.Max(0.1f, massKg) * WoodSpeciesPhysicsLut.GravityMps2, 0f);
                res.TorqueDirectionWorld = Vector3.Cross(r, mg);
                return res;
            }

            float mu = MathF.Max(0.01f, staticFrictionMu);
            if (cosTheta <= 0.05f || slopeTan > mu)
            {
                res.Outcome = UnfastenedOutcome.SlideDownSlope;
                return res;
            }

            res.Outcome = UnfastenedOutcome.RestingStable;
            return res;
        }

        private static void CollectObbOnCylinderPatchPoints(
            in OrientedBox3D targetObb,
            in FiniteCylinder3D cyl,
            int supportIdx,
            Vector3 normalCylToObb,
            float pen,
            Vector3 fallbackCenter,
            ref ContactManifold4 manifold)
        {
            Vector3 p0World = cyl.Center - cyl.UnitAxis * cyl.HalfLength;
            Vector3 p1World = cyl.Center + cyl.UnitAxis * cyl.HalfLength;
            Vector3 p0Local = targetObb.WorldToLocal(p0World);
            Vector3 p1Local = targetObb.WorldToLocal(p1World);
            Vector3 segLocal = p1Local - p0Local;

            // OBB yerel eksenleri icinde silindir ekseninin temas araligini [tMin, tMax] kirparak bul
            Vector3 nLocal = new Vector3(
                MathF.Abs(Vector3.Dot(targetObb.AxisX, normalCylToObb)),
                MathF.Abs(Vector3.Dot(targetObb.AxisY, normalCylToObb)),
                MathF.Abs(Vector3.Dot(targetObb.AxisZ, normalCylToObb)));

            float tMin = 0f;
            float tMax = 1f;
            for (int axis = 0; axis < 3; axis++)
            {
                // Temas normaline dik olan eksenlerde OBB siniriyla kirp, normal ekseninde ise silindir yaricapi + tolerans ver
                float ext = targetObb.GetHalfExtent(axis) + (GetVec3Comp(nLocal, axis) > 0.5f ? cyl.Radius + 0.08f : 0.02f);
                float d = GetVec3Comp(segLocal, axis);
                float s = GetVec3Comp(p0Local, axis);
                if (MathF.Abs(d) <= 1e-6f)
                {
                    if (s < -ext || s > ext)
                    {
                        tMin = 1f;
                        tMax = 0f;
                        break;
                    }
                    continue;
                }
                float t0 = (-ext - s) / d;
                float t1 = (ext - s) / d;
                if (t0 > t1) (t0, t1) = (t1, t0);
                tMin = MathF.Max(tMin, t0);
                tMax = MathF.Min(tMax, t1);
                if (tMin > tMax) break;
            }

            if (tMax - tMin > 0.04f)
            {
                Vector3 wA = Vector3.Lerp(p0World, p1World, tMin) + normalCylToObb * cyl.Radius;
                Vector3 wB = Vector3.Lerp(p0World, p1World, tMax) + normalCylToObb * cyl.Radius;
                manifold.AddOrReplace(new SupportContactPoint
                {
                    WorldPos = wA,
                    Normal = normalCylToObb,
                    SupportIndex = supportIdx,
                    PenetrationDepth = pen
                });
                manifold.AddOrReplace(new SupportContactPoint
                {
                    WorldPos = wB,
                    Normal = normalCylToObb,
                    SupportIndex = supportIdx,
                    PenetrationDepth = pen
                });
                return;
            }

            manifold.AddOrReplace(new SupportContactPoint
            {
                WorldPos = fallbackCenter,
                Normal = normalCylToObb,
                SupportIndex = supportIdx,
                PenetrationDepth = pen
            });
        }

        private static void CollectBoxOnBoxPatchPoints(
            in OrientedBox3D targetObb,
            in OrientedBox3D suppObb,
            int supportIdx,
            Vector3 normalBtoA,
            float pen,
            Vector3 fallbackCenter,
            float skin,
            ref ContactManifold4 manifold)
        {
            // Destek kutusunun normalBtoA yonune bakan en yakin eksenini bul; diger 2 ekseni 2B kirpma duzlemi yap
            int normAxis = 1;
            float maxAbs = MathF.Abs(Vector3.Dot(suppObb.AxisY, normalBtoA));
            float absX = MathF.Abs(Vector3.Dot(suppObb.AxisX, normalBtoA));
            float absZ = MathF.Abs(Vector3.Dot(suppObb.AxisZ, normalBtoA));
            if (absX > maxAbs) { maxAbs = absX; normAxis = 0; }
            if (absZ > maxAbs) { normAxis = 2; }

            int uAxis = (normAxis + 1) % 3;
            int vAxis = (normAxis + 2) % 3;
            Vector3 uDir = suppObb.GetAxis(uAxis);
            Vector3 vDir = suppObb.GetAxis(vAxis);
            Vector3 nDir = suppObb.GetAxis(normAxis);
            float hu = suppObb.GetHalfExtent(uAxis) + skin;
            float hv = suppObb.GetHalfExtent(vAxis) + skin;
            float hn = suppObb.GetHalfExtent(normAxis);
            float nSign = Vector3.Dot(nDir, normalBtoA) >= 0f ? 1f : -1f;
            float planeOffset = nSign * hn;

            Span<Vector3> targetCorners = stackalloc Vector3[4];
            GetFaceCornersAlongDir(in targetObb, -normalBtoA, targetCorners);

            Span<Vector2> poly = stackalloc Vector2[12];
            Span<Vector2> scratch = stackalloc Vector2[12];
            int polyLen = 4;
            for (int i = 0; i < 4; i++)
            {
                Vector3 d = targetCorners[i] - suppObb.Center;
                poly[i] = new Vector2(Vector3.Dot(d, uDir), Vector3.Dot(d, vDir));
            }

            // Sutherland-Hodgman 2D dikdortgen kirpma [-hu..hu] x [-hv..hv]
            polyLen = ClipPolygonHalfSpace(poly, polyLen, scratch, axis: 0, sign: 1f, minVal: -hu);
            polyLen = ClipPolygonHalfSpace(poly, polyLen, scratch, axis: 0, sign: -1f, minVal: -hu);
            polyLen = ClipPolygonHalfSpace(poly, polyLen, scratch, axis: 1, sign: 1f, minVal: -hv);
            polyLen = ClipPolygonHalfSpace(poly, polyLen, scratch, axis: 1, sign: -1f, minVal: -hv);

            if (polyLen <= 0)
            {
                manifold.AddOrReplace(new SupportContactPoint
                {
                    WorldPos = fallbackCenter,
                    Normal = normalBtoA,
                    SupportIndex = supportIdx,
                    PenetrationDepth = pen
                });
                return;
            }

            // En fazla 4 kose sec (alan maksimize etmek icin esit adimla veya tum <= 4 noktalar)
            int step = polyLen <= 4 ? 1 : Math.Max(1, polyLen / 4);
            int added = 0;
            for (int i = 0; i < polyLen && added < 4; i += step)
            {
                Vector2 uv = poly[i];
                Vector3 wp = suppObb.Center + uDir * uv.X + vDir * uv.Y + nDir * planeOffset;
                manifold.AddOrReplace(new SupportContactPoint
                {
                    WorldPos = wp,
                    Normal = normalBtoA,
                    SupportIndex = supportIdx,
                    PenetrationDepth = pen
                });
                added++;
            }
        }

        private static int ClipPolygonHalfSpace(
            Span<Vector2> poly,
            int len,
            Span<Vector2> temp,
            int axis,
            float sign,
            float minVal)
        {
            if (len <= 0) return 0;
            int outCount = 0;
            Vector2 prev = poly[len - 1];
            float prevVal = sign * (axis == 0 ? prev.X : prev.Y) - minVal;

            for (int i = 0; i < len; i++)
            {
                Vector2 cur = poly[i];
                float curVal = sign * (axis == 0 ? cur.X : cur.Y) - minVal;

                if (curVal >= 0f)
                {
                    if (prevVal < 0f && outCount < temp.Length)
                    {
                        float t = prevVal / (prevVal - curVal);
                        temp[outCount++] = Vector2.Lerp(prev, cur, t);
                    }
                    if (outCount < temp.Length)
                    {
                        temp[outCount++] = cur;
                    }
                }
                else if (prevVal >= 0f && outCount < temp.Length)
                {
                    float t = prevVal / (prevVal - curVal);
                    temp[outCount++] = Vector2.Lerp(prev, cur, t);
                }

                prev = cur;
                prevVal = curVal;
            }

            for (int i = 0; i < outCount; i++)
            {
                poly[i] = temp[i];
            }
            return outCount;
        }

        private static void GetLowestFaceCorners(in OrientedBox3D obb, Span<Vector3> outCorners)
        {
            GetFaceCornersAlongDir(in obb, -Vector3.UnitY, outCorners);
        }

        private static void GetFaceCornersAlongDir(in OrientedBox3D obb, Vector3 dirWorld, Span<Vector3> outCorners)
        {
            int faceAxis = 1;
            float bestDot = MathF.Abs(Vector3.Dot(obb.AxisY, dirWorld));
            float dotX = MathF.Abs(Vector3.Dot(obb.AxisX, dirWorld));
            float dotZ = MathF.Abs(Vector3.Dot(obb.AxisZ, dirWorld));
            if (dotX > bestDot) { bestDot = dotX; faceAxis = 0; }
            if (dotZ > bestDot) { faceAxis = 2; }

            int uAxis = (faceAxis + 1) % 3;
            int vAxis = (faceAxis + 2) % 3;
            Vector3 fDir = obb.GetAxis(faceAxis);
            float fSign = Vector3.Dot(fDir, dirWorld) >= 0f ? 1f : -1f;
            Vector3 faceCenter = obb.Center + fDir * (fSign * obb.GetHalfExtent(faceAxis));
            Vector3 uOff = obb.GetAxis(uAxis) * obb.GetHalfExtent(uAxis);
            Vector3 vOff = obb.GetAxis(vAxis) * obb.GetHalfExtent(vAxis);

            outCorners[0] = faceCenter - uOff - vOff;
            outCorners[1] = faceCenter + uOff - vOff;
            outCorners[2] = faceCenter + uOff + vOff;
            outCorners[3] = faceCenter - uOff + vOff;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector3 SupportPointOnObb(in OrientedBox3D box, Vector3 dir)
        {
            float sx = Vector3.Dot(box.AxisX, dir) >= 0f ? box.HalfExtents.X : -box.HalfExtents.X;
            float sy = Vector3.Dot(box.AxisY, dir) >= 0f ? box.HalfExtents.Y : -box.HalfExtents.Y;
            float sz = Vector3.Dot(box.AxisZ, dir) >= 0f ? box.HalfExtents.Z : -box.HalfExtents.Z;
            return box.Center + box.AxisX * sx + box.AxisY * sy + box.AxisZ * sz;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector3 ClampLocalToObb(Vector3 localPt, Vector3 halfExtents)
        {
            return new Vector3(
                Math.Clamp(localPt.X, -halfExtents.X, halfExtents.X),
                Math.Clamp(localPt.Y, -halfExtents.Y, halfExtents.Y),
                Math.Clamp(localPt.Z, -halfExtents.Z, halfExtents.Z));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float GetVec3Comp(Vector3 v, int axis) => axis switch
        {
            0 => v.X,
            1 => v.Y,
            _ => v.Z
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Cross2D(Vector2 o, Vector2 a, Vector2 b)
        {
            return (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector2 ClosestPointOnSegment2D(Vector2 p, Vector2 a, Vector2 b, out float tOut)
        {
            Vector2 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq <= 1e-8f)
            {
                tOut = 0f;
                return a;
            }
            tOut = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
            return a + ab * tOut;
        }
    }
}
