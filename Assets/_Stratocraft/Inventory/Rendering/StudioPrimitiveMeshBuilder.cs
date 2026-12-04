#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Stratocraft.Core.Modding;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.Inventory.Rendering
{
    /// <summary>
    /// Faz M3 (TM08): [F8] Studyo primitiflerinden (Box, Cylinder, Wedge, Sphere, Capsule)
    /// doğrudan StratocraftUberShader Color32 ucgenleri (0 yeni Texture2D, 0 ek VRAM) ve tekil
    /// onbellekli Unity Mesh (Yerde == Elde == Canta Bezi == Dunya) ureten fabrika.
    /// </summary>
    public static class StudioPrimitiveMeshBuilder
    {
        private static readonly List<FacetedVoxelTriangle> SharedBuildTris = new(256);

#if UNITY_5_3_OR_NEWER
        private static readonly Dictionary<uint, UnityEngine.Mesh> CachedStudioMeshes = new(64);

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCaches()
        {
            CachedStudioMeshes.Clear();
        }

        /// <summary>
        /// Yerdeki, elde tutulan ve [I] canta bezindeki mod nesneleri icin tekil onbellekli
        /// Color32 Mesh ornegini dondurur (kararli durumda 0 B GC).
        /// </summary>
        public static UnityEngine.Mesh? GetOrCreateStudioMesh(ModRegistry registry, ushort runtimeId)
        {
            if (registry == null || runtimeId == 0) return null;
            if (!registry.TryGetByRuntimeId(runtimeId, out CompiledProductRecord rec)) return null;

            if (CachedStudioMeshes.TryGetValue(rec.ContentHash32, out UnityEngine.Mesh? cached) && cached != null)
                return cached;

            SharedBuildTris.Clear();
            BuildProductTriangles(registry, runtimeId, SharedBuildTris);
            if (SharedBuildTris.Count == 0) return null;

            UnityEngine.Mesh mesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                SharedBuildTris,
                $"StudioProduct_{rec.ContentHash32:X8}");
            CachedStudioMeshes[rec.ContentHash32] = mesh;
            return mesh;
        }
#endif

        /// <summary>
        /// Verilen ModRegistry urunu icin Color32 FacetedVoxelTriangle listesi olusturur.
        /// Primitif yoksa urunun BoundsMeters boyutundan tekil bir kutu uretir.
        /// </summary>
        public static void BuildProductTriangles(
            ModRegistry registry,
            ushort runtimeId,
            List<FacetedVoxelTriangle> dstTris)
        {
            if (registry == null || dstTris == null || runtimeId == 0) return;
            if (!registry.TryGetByRuntimeId(runtimeId, out CompiledProductRecord rec)) return;

            if (registry.TryGetPrimitives(runtimeId, out ReadOnlySpan<StudioPrimitivePart> prims) && prims.Length > 0)
            {
                for (int i = 0; i < prims.Length; i++)
                {
                    EmitPrimitivePart(in prims[i], dstTris);
                }
                return;
            }

            EmitPrimitivePart(new StudioPrimitivePart
            {
                Kind = StudioPrimitiveKind.Box,
                MaterialId = rec.DefaultMaterialId,
                TemperatureByte = 0,
                SharpnessByte = 128,
                CavityAoByte = 0xE2,
                LocalCenter = Vector3.Zero,
                LocalRotation = Quaternion.Identity,
                SizeMeters = rec.BoundsMeters
            }, dstTris);
        }

        public static void EmitPrimitivePart(in StudioPrimitivePart part, List<FacetedVoxelTriangle> dstTris)
        {
            byte ao = part.CavityAoByte == 0 ? (byte)0xE2 : part.CavityAoByte;
            byte shade = part.SharpnessByte == 0 ? (byte)128 : part.SharpnessByte;
            byte mat = part.MaterialId;
            byte temp = part.TemperatureByte;
            Vector3 sz = new Vector3(
                MathF.Max(0.01f, part.SizeMeters.X),
                MathF.Max(0.01f, part.SizeMeters.Y),
                MathF.Max(0.01f, part.SizeMeters.Z));
            Quaternion rot = part.LocalRotation.LengthSquared() > 1e-8f
                ? Quaternion.Normalize(part.LocalRotation)
                : Quaternion.Identity;
            Vector3 c = part.LocalCenter;

            switch (part.Kind)
            {
                case StudioPrimitiveKind.Cylinder:
                case StudioPrimitiveKind.Capsule:
                    EmitCylinder(c, rot, sz, Math.Clamp((int)part.SubdivideSlices, 8, 20), mat, temp, shade, ao, dstTris);
                    break;
                case StudioPrimitiveKind.Wedge:
                    EmitWedge(c, rot, sz, mat, temp, shade, ao, dstTris);
                    break;
                case StudioPrimitiveKind.Sphere:
                    EmitOctaSphere(c, rot, sz * 0.5f, mat, temp, shade, ao, dstTris);
                    break;
                default:
                    EmitBox(c, rot, sz * 0.5f, mat, temp, shade, ao, dstTris);
                    break;
            }
        }

        private static void EmitBox(
            Vector3 c, Quaternion rot, Vector3 h,
            byte mat, byte temp, byte shade, byte ao,
            List<FacetedVoxelTriangle> dst)
        {
            Vector3 p000 = c + Vector3.Transform(new Vector3(-h.X, -h.Y, -h.Z), rot);
            Vector3 p100 = c + Vector3.Transform(new Vector3( h.X, -h.Y, -h.Z), rot);
            Vector3 p110 = c + Vector3.Transform(new Vector3( h.X,  h.Y, -h.Z), rot);
            Vector3 p010 = c + Vector3.Transform(new Vector3(-h.X,  h.Y, -h.Z), rot);
            Vector3 p001 = c + Vector3.Transform(new Vector3(-h.X, -h.Y,  h.Z), rot);
            Vector3 p101 = c + Vector3.Transform(new Vector3( h.X, -h.Y,  h.Z), rot);
            Vector3 p111 = c + Vector3.Transform(new Vector3( h.X,  h.Y,  h.Z), rot);
            Vector3 p011 = c + Vector3.Transform(new Vector3(-h.X,  h.Y,  h.Z), rot);

            EmitQuad(p010, p110, p111, p011, mat, temp, shade, ao, dst); // +Y
            EmitQuad(p001, p101, p100, p000, mat, temp, shade, ao, dst); // -Y
            EmitQuad(p100, p101, p111, p110, mat, temp, shade, ao, dst); // +X
            EmitQuad(p001, p000, p010, p011, mat, temp, shade, ao, dst); // -X
            EmitQuad(p001, p101, p111, p011, mat, temp, shade, ao, dst); // +Z (outer)
            EmitQuad(p100, p000, p010, p110, mat, temp, shade, ao, dst); // -Z
        }

        private static void EmitWedge(
            Vector3 c, Quaternion rot, Vector3 sz,
            byte mat, byte temp, byte shade, byte ao,
            List<FacetedVoxelTriangle> dst)
        {
            Vector3 h = sz * 0.5f;
            Vector3 b0 = c + Vector3.Transform(new Vector3(-h.X, -h.Y, -h.Z), rot);
            Vector3 b1 = c + Vector3.Transform(new Vector3( h.X, -h.Y, -h.Z), rot);
            Vector3 b2 = c + Vector3.Transform(new Vector3( h.X, -h.Y,  h.Z), rot);
            Vector3 b3 = c + Vector3.Transform(new Vector3(-h.X, -h.Y,  h.Z), rot);
            Vector3 t0 = c + Vector3.Transform(new Vector3(-h.X,  h.Y,  h.Z), rot);
            Vector3 t1 = c + Vector3.Transform(new Vector3( h.X,  h.Y,  h.Z), rot);

            EmitQuad(b3, b2, b1, b0, mat, temp, shade, ao, dst);
            EmitQuad(b0, b1, t1, t0, mat, temp, shade, ao, dst);
            EmitQuad(b3, t0, t1, b2, mat, temp, shade, ao, dst);
            EmitTri(b0, t0, b3, mat, temp, shade, ao, dst);
            EmitTri(b1, b2, t1, mat, temp, shade, ao, dst);
        }

        private static void EmitCylinder(
            Vector3 c, Quaternion rot, Vector3 sz, int segs,
            byte mat, byte temp, byte shade, byte ao,
            List<FacetedVoxelTriangle> dst)
        {
            float rx = sz.X * 0.5f;
            float rz = sz.Z * 0.5f;
            float hy = sz.Y * 0.5f;
            Vector3 topC = c + Vector3.Transform(new Vector3(0f, hy, 0f), rot);
            Vector3 botC = c + Vector3.Transform(new Vector3(0f, -hy, 0f), rot);

            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * MathF.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * MathF.PI * 2f;

                Vector3 p0T = c + Vector3.Transform(new Vector3(MathF.Cos(a0) * rx, hy, MathF.Sin(a0) * rz), rot);
                Vector3 p1T = c + Vector3.Transform(new Vector3(MathF.Cos(a1) * rx, hy, MathF.Sin(a1) * rz), rot);
                Vector3 p0B = c + Vector3.Transform(new Vector3(MathF.Cos(a0) * rx, -hy, MathF.Sin(a0) * rz), rot);
                Vector3 p1B = c + Vector3.Transform(new Vector3(MathF.Cos(a1) * rx, -hy, MathF.Sin(a1) * rz), rot);

                EmitTri(topC, p1T, p0T, mat, temp, shade, ao, dst);
                EmitTri(botC, p0B, p1B, mat, temp, shade, ao, dst);
                EmitQuad(p0B, p0T, p1T, p1B, mat, temp, shade, ao, dst);
            }
        }

        private static void EmitOctaSphere(
            Vector3 c, Quaternion rot, Vector3 r,
            byte mat, byte temp, byte shade, byte ao,
            List<FacetedVoxelTriangle> dst)
        {
            Vector3 px = c + Vector3.Transform(new Vector3(r.X, 0f, 0f), rot);
            Vector3 nx = c + Vector3.Transform(new Vector3(-r.X, 0f, 0f), rot);
            Vector3 py = c + Vector3.Transform(new Vector3(0f, r.Y, 0f), rot);
            Vector3 ny = c + Vector3.Transform(new Vector3(0f, -r.Y, 0f), rot);
            Vector3 pz = c + Vector3.Transform(new Vector3(0f, 0f, r.Z), rot);
            Vector3 nz = c + Vector3.Transform(new Vector3(0f, 0f, -r.Z), rot);

            EmitTri(py, pz, px, mat, temp, shade, ao, dst);
            EmitTri(py, px, nz, mat, temp, shade, ao, dst);
            EmitTri(py, nz, nx, mat, temp, shade, ao, dst);
            EmitTri(py, nx, pz, mat, temp, shade, ao, dst);
            EmitTri(ny, px, pz, mat, temp, shade, ao, dst);
            EmitTri(ny, nz, px, mat, temp, shade, ao, dst);
            EmitTri(ny, nx, nz, mat, temp, shade, ao, dst);
            EmitTri(ny, pz, nx, mat, temp, shade, ao, dst);
        }

        private static void EmitQuad(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            byte mat, byte temp, byte shade, byte ao,
            List<FacetedVoxelTriangle> dst)
        {
            EmitTri(a, b, c, mat, temp, shade, ao, dst);
            EmitTri(a, c, d, mat, temp, shade, ao, dst);
        }

        private static void EmitTri(
            Vector3 a, Vector3 b, Vector3 c,
            byte mat, byte temp, byte shade, byte ao,
            List<FacetedVoxelTriangle> dst)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            float lenSq = n.LengthSquared();
            n = lenSq > 1e-10f ? n / MathF.Sqrt(lenSq) : Vector3.UnitY;
            dst.Add(new FacetedVoxelTriangle
            {
                V0 = a,
                V1 = b,
                V2 = c,
                Normal = n,
                MaterialId = mat,
                Temperature = temp,
                FacetShade = shade,
                AmbientOcclusion = ao
            });
        }
    }
}
