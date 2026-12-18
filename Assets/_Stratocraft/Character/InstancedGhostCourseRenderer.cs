#nullable enable
using System;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
using UnityEngine.Rendering;
using UnityMatrix4x4 = UnityEngine.Matrix4x4;
using UnityQuat = UnityEngine.Quaternion;
using UnityVec3 = UnityEngine.Vector3;
using UnityVec4 = UnityEngine.Vector4;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// Faz R4.2B: <see cref="ToolSiteLinkDragSession"/> hayalet siralari icin saf C# (.NET 10 + Unity 6 ortak)
    /// durum renk paleti ve maksimum ornek kapasitesi sabitleri.
    /// </summary>
    public static class GhostCourseColorPalette
    {
        public const int MaxInstances = ToolSiteLinkDragSession.MaxDragSlots;

        public static readonly System.Numerics.Vector4 GreenValidRgba = new(0.10f, 0.90f, 0.45f, 0.48f);
        public static readonly System.Numerics.Vector4 YellowWarnRgba = new(0.98f, 0.74f, 0.12f, 0.50f);
        public static readonly System.Numerics.Vector4 RedInvalidRgba = new(0.95f, 0.18f, 0.20f, 0.52f);

        public static System.Numerics.Vector4 GetStatusRgba(DragSlotStatus status) => status switch
        {
            DragSlotStatus.GreenValid => GreenValidRgba,
            DragSlotStatus.YellowWarn => YellowWarnRgba,
            _ => RedInvalidRgba
        };
    }

#if UNITY_5_3_OR_NEWER
    /// <summary>
    /// Faz R4.2B: Hold-Drag-Release running-bond ve ardisik insa hayalet yuvalarini
    /// Unity 6 <c>Graphics.RenderMeshInstanced</c> ile steady-state 0 B/kare GC Alloc olarak cizer.
    /// <c>Matrix4x4[128]</c>, <c>Vector4[128]</c>, <c>MaterialPropertyBlock</c>, <c>RenderParams</c>
    /// ve yari-saydam birim tugla/kup <c>Mesh</c> yalnizca kurucuda/ilk hazirlikta tahsis edilir.
    /// </summary>
    public sealed class InstancedGhostCourseRenderer : IDisposable
    {
        public const int MaxInstances = ToolSiteLinkDragSession.MaxDragSlots;

        private static readonly Color EmeraldGreenColor = new(
            GhostCourseColorPalette.GreenValidRgba.X,
            GhostCourseColorPalette.GreenValidRgba.Y,
            GhostCourseColorPalette.GreenValidRgba.Z,
            GhostCourseColorPalette.GreenValidRgba.W);

        private static readonly Color AmberYellowColor = new(
            GhostCourseColorPalette.YellowWarnRgba.X,
            GhostCourseColorPalette.YellowWarnRgba.Y,
            GhostCourseColorPalette.YellowWarnRgba.Z,
            GhostCourseColorPalette.YellowWarnRgba.W);

        private static readonly Color CrimsonRedColor = new(
            GhostCourseColorPalette.RedInvalidRgba.X,
            GhostCourseColorPalette.RedInvalidRgba.Y,
            GhostCourseColorPalette.RedInvalidRgba.Z,
            GhostCourseColorPalette.RedInvalidRgba.W);

        private static readonly UnityVec4 EmeraldGreenVec4 = new(
            EmeraldGreenColor.r, EmeraldGreenColor.g, EmeraldGreenColor.b, EmeraldGreenColor.a);
        private static readonly UnityVec4 AmberYellowVec4 = new(
            AmberYellowColor.r, AmberYellowColor.g, AmberYellowColor.b, AmberYellowColor.a);
        private static readonly UnityVec4 CrimsonRedVec4 = new(
            CrimsonRedColor.r, CrimsonRedColor.g, CrimsonRedColor.b, CrimsonRedColor.a);

        // Pre-allocated 0-GC sabit diziler (managed, serialization-thread guvenli)
        private readonly UnityMatrix4x4[] _matrices = new UnityMatrix4x4[MaxInstances];
        private readonly UnityVec4[] _colors = new UnityVec4[MaxInstances];

        // Unity native nesneleri yalnizca ana is parcaciginda EnsureInitialized() icinde 1 kez tahsis edilir
        private MaterialPropertyBlock? _mpbGreen;
        private MaterialPropertyBlock? _mpbYellow;
        private MaterialPropertyBlock? _mpbRed;
        private Material? _ghostMaterial;
        private Mesh? _unitBrickMesh;
        private RenderParams _rpGreen;
        private RenderParams _rpYellow;
        private RenderParams _rpRed;
        private bool _initialized;

        public int LastRenderedCount { get; private set; }
        public int LastGreenCount { get; private set; }
        public int LastYellowCount { get; private set; }
        public int LastRedCount { get; private set; }
        public int LastDrawCalls { get; private set; }
        public bool IsInitialized => _initialized;

        public InstancedGhostCourseRenderer()
        {
            // Kurucu UnityEngine native API cagirmaz (MonoBehaviour serialization-thread guvenligi).
        }

        public void EnsureInitialized()
        {
            if (_initialized &&
                _ghostMaterial != null &&
                _unitBrickMesh != null &&
                _mpbGreen != null &&
                _mpbYellow != null &&
                _mpbRed != null)
            {
                return;
            }

            int shaderBaseColorId = Shader.PropertyToID("_BaseColor");
            int shaderColorId = Shader.PropertyToID("_Color");

            if (_mpbGreen == null)
            {
                _mpbGreen = new MaterialPropertyBlock();
                _mpbGreen.SetColor(shaderBaseColorId, EmeraldGreenColor);
                _mpbGreen.SetColor(shaderColorId, EmeraldGreenColor);
            }
            if (_mpbYellow == null)
            {
                _mpbYellow = new MaterialPropertyBlock();
                _mpbYellow.SetColor(shaderBaseColorId, AmberYellowColor);
                _mpbYellow.SetColor(shaderColorId, AmberYellowColor);
            }
            if (_mpbRed == null)
            {
                _mpbRed = new MaterialPropertyBlock();
                _mpbRed.SetColor(shaderBaseColorId, CrimsonRedColor);
                _mpbRed.SetColor(shaderColorId, CrimsonRedColor);
            }

            if (_ghostMaterial == null)
            {
                Shader? sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    _ghostMaterial = new Material(sh)
                    {
                        name = "InstancedGhostCourseMat",
                        enableInstancing = true,
                        renderQueue = 3005,
                        hideFlags = HideFlags.HideAndDontSave
                    };
                    if (_ghostMaterial.HasProperty("_Surface")) _ghostMaterial.SetFloat("_Surface", 1f);
                    if (_ghostMaterial.HasProperty("_Blend")) _ghostMaterial.SetFloat("_Blend", 0f);
                    if (_ghostMaterial.HasProperty("_SrcBlend")) _ghostMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    if (_ghostMaterial.HasProperty("_DstBlend")) _ghostMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    if (_ghostMaterial.HasProperty("_ZWrite")) _ghostMaterial.SetInt("_ZWrite", 0);
                    if (_ghostMaterial.HasProperty("_Cull")) _ghostMaterial.SetInt("_Cull", (int)CullMode.Back);
                    _ghostMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    _ghostMaterial.color = EmeraldGreenColor;
                    if (_ghostMaterial.HasProperty(shaderBaseColorId))
                    {
                        _ghostMaterial.SetColor(shaderBaseColorId, EmeraldGreenColor);
                    }
                }
            }

            if (_unitBrickMesh == null)
            {
                _unitBrickMesh = BuildUnitBrickMesh();
            }

            if (_ghostMaterial != null)
            {
                Bounds hugeBounds = new(UnityVec3.zero, new UnityVec3(20000f, 20000f, 20000f));
                _rpGreen = new RenderParams(_ghostMaterial)
                {
                    matProps = _mpbGreen,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                    worldBounds = hugeBounds
                };
                _rpYellow = new RenderParams(_ghostMaterial)
                {
                    matProps = _mpbYellow,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                    worldBounds = hugeBounds
                };
                _rpRed = new RenderParams(_ghostMaterial)
                {
                    matProps = _mpbRed,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                    worldBounds = hugeBounds
                };
                _initialized = true;
            }
        }

        /// <summary>
        /// <see cref="ToolSiteLinkDragSession.GhostSlots"/> span'ini durumlara gore (GreenValid / YellowWarn / RedInvalid)
        /// ardisik dilimlere paketleyip <c>Graphics.RenderMeshInstanced</c> ile 0 B GC Alloc olarak cizer.
        /// </summary>
        public int Render(ReadOnlySpan<DragGhostSlot> slots, UnityEngine.Camera? camera = null)
        {
            int count = Math.Min(slots.Length, MaxInstances);
            if (count <= 0)
            {
                LastRenderedCount = 0;
                LastGreenCount = 0;
                LastYellowCount = 0;
                LastRedCount = 0;
                LastDrawCalls = 0;
                return 0;
            }

            EnsureInitialized();
            if (!_initialized || _ghostMaterial == null || _unitBrickMesh == null)
            {
                LastRenderedCount = 0;
                LastDrawCalls = 0;
                return 0;
            }

            int writeIdx = 0;

            int greenStart = writeIdx;
            for (int i = 0; i < count; i++)
            {
                ref readonly DragGhostSlot s = ref slots[i];
                if (s.Status != DragSlotStatus.GreenValid) continue;
                WriteSlotMatrixAndColor(writeIdx++, in s, EmeraldGreenVec4);
            }
            int greenCount = writeIdx - greenStart;

            int yellowStart = writeIdx;
            for (int i = 0; i < count; i++)
            {
                ref readonly DragGhostSlot s = ref slots[i];
                if (s.Status != DragSlotStatus.YellowWarn) continue;
                WriteSlotMatrixAndColor(writeIdx++, in s, AmberYellowVec4);
            }
            int yellowCount = writeIdx - yellowStart;

            int redStart = writeIdx;
            for (int i = 0; i < count; i++)
            {
                ref readonly DragGhostSlot s = ref slots[i];
                if (s.Status != DragSlotStatus.RedInvalid) continue;
                WriteSlotMatrixAndColor(writeIdx++, in s, CrimsonRedVec4);
            }
            int redCount = writeIdx - redStart;

            int drawCalls = 0;
            if (greenCount > 0)
            {
                _rpGreen.camera = camera;
                Graphics.RenderMeshInstanced(_rpGreen, _unitBrickMesh, 0, _matrices, greenCount, greenStart);
                drawCalls++;
            }
            if (yellowCount > 0)
            {
                _rpYellow.camera = camera;
                Graphics.RenderMeshInstanced(_rpYellow, _unitBrickMesh, 0, _matrices, yellowCount, yellowStart);
                drawCalls++;
            }
            if (redCount > 0)
            {
                _rpRed.camera = camera;
                Graphics.RenderMeshInstanced(_rpRed, _unitBrickMesh, 0, _matrices, redCount, redStart);
                drawCalls++;
            }

            LastRenderedCount = writeIdx;
            LastGreenCount = greenCount;
            LastYellowCount = yellowCount;
            LastRedCount = redCount;
            LastDrawCalls = drawCalls;
            return writeIdx;
        }

        private void WriteSlotMatrixAndColor(int index, in DragGhostSlot slot, UnityVec4 rgba)
        {
            // Running-bond derz cizgisinin hayalet onizlemede net secilmesi icin X/Z ekseninde %2.5 zarif cekme
            UnityVec3 pos = new(slot.Center.X, slot.Center.Y, slot.Center.Z);
            UnityQuat rot = new(slot.Rotation.X, slot.Rotation.Y, slot.Rotation.Z, slot.Rotation.W);
            if ((rot.x * rot.x + rot.y * rot.y + rot.z * rot.z + rot.w * rot.w) < 1e-6f)
            {
                rot = UnityQuat.identity;
            }
            UnityVec3 scale = new(
                Mathf.Max(0.02f, slot.SizeMeters.X * 0.975f),
                Mathf.Max(0.02f, slot.SizeMeters.Y * 0.985f),
                Mathf.Max(0.02f, slot.SizeMeters.Z * 0.975f));

            _matrices[index] = UnityMatrix4x4.TRS(pos, rot, scale);
            _colors[index] = rgba;
        }

        private static Mesh BuildUnitBrickMesh()
        {
            Mesh mesh = new()
            {
                name = "InstancedGhostUnitBrickMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            // 24 kose, keskin yuzey normalli birim kup [-0.5 .. +0.5]^3
            UnityVec3[] verts =
            {
                // +Y top
                new(-0.5f,  0.5f, -0.5f), new(-0.5f,  0.5f,  0.5f), new( 0.5f,  0.5f,  0.5f), new( 0.5f,  0.5f, -0.5f),
                // -Y bottom
                new(-0.5f, -0.5f,  0.5f), new(-0.5f, -0.5f, -0.5f), new( 0.5f, -0.5f, -0.5f), new( 0.5f, -0.5f,  0.5f),
                // +Z front
                new(-0.5f, -0.5f,  0.5f), new( 0.5f, -0.5f,  0.5f), new( 0.5f,  0.5f,  0.5f), new(-0.5f,  0.5f,  0.5f),
                // -Z back
                new( 0.5f, -0.5f, -0.5f), new(-0.5f, -0.5f, -0.5f), new(-0.5f,  0.5f, -0.5f), new( 0.5f,  0.5f, -0.5f),
                // +X right
                new( 0.5f, -0.5f,  0.5f), new( 0.5f, -0.5f, -0.5f), new( 0.5f,  0.5f, -0.5f), new( 0.5f,  0.5f,  0.5f),
                // -X left
                new(-0.5f, -0.5f, -0.5f), new(-0.5f, -0.5f,  0.5f), new(-0.5f,  0.5f,  0.5f), new(-0.5f,  0.5f, -0.5f)
            };

            UnityVec3[] normals =
            {
                UnityVec3.up, UnityVec3.up, UnityVec3.up, UnityVec3.up,
                UnityVec3.down, UnityVec3.down, UnityVec3.down, UnityVec3.down,
                UnityVec3.forward, UnityVec3.forward, UnityVec3.forward, UnityVec3.forward,
                UnityVec3.back, UnityVec3.back, UnityVec3.back, UnityVec3.back,
                UnityVec3.right, UnityVec3.right, UnityVec3.right, UnityVec3.right,
                UnityVec3.left, UnityVec3.left, UnityVec3.left, UnityVec3.left
            };

            int[] tris =
            {
                 0,  1,  2,  0,  2,  3,
                 4,  5,  6,  4,  6,  7,
                 8,  9, 10,  8, 10, 11,
                12, 13, 14, 12, 14, 15,
                16, 17, 18, 16, 18, 19,
                20, 21, 22, 20, 22, 23
            };

            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(markNoLongerReadable: true);
            return mesh;
        }

        public void Dispose()
        {
            if (_ghostMaterial != null)
            {
                UnityEngine.Object.Destroy(_ghostMaterial);
                _ghostMaterial = null;
            }
            if (_unitBrickMesh != null)
            {
                UnityEngine.Object.Destroy(_unitBrickMesh);
                _unitBrickMesh = null;
            }
            _mpbGreen = null;
            _mpbYellow = null;
            _mpbRed = null;
            _initialized = false;
            LastRenderedCount = 0;
            LastGreenCount = 0;
            LastYellowCount = 0;
            LastRedCount = 0;
            LastDrawCalls = 0;
        }
    }
#endif
}
