#nullable enable
using System;
using System.Runtime.InteropServices;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.Concrete;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
using UnityEngine.Rendering;
#endif

namespace Stratocraft.Character
{
#if UNITY_5_3_OR_NEWER
    /// <summary>
    /// Faz R3.2 (DOK1 §3.3, DOK4 §4): ViscousConcreteSlurrySystem (16 ada x 16x16 = 4096 0.20 m sutun)
    /// icin havuzlanmis prosedurel Mesh olusturucusu ve on-isitilmis (pre-warmed) parabolik dokum /
    /// kirec sondurme buhari ParticleSystem denetleyicisi.
    /// - StratocraftUberShader.hlsl TEXCOORD1.y -> TEXCOORD6.x (mortarWetness01) kanalini kullanir (+0.0 MB yeni doku VRAM).
    /// - Sabit on-ayrilmis vertex/index tamponlariyla Mesh.SetVertexBufferData uzerinden 0 B/kare steady-state GC calisir.
    /// - Kalipsiz zeminde yuvarlak Bingham Slump Puddle (ASLA keskin kati kup degil), kalip icinde duz yukselen sivi yuzey uretir.
    /// </summary>
    public sealed class ViscousConcreteSlurryVisualController
    {
        public const int MaxPooledPuddles = ViscousConcreteSlurrySystem.MaxActivePuddles; // 16
        private const int GridDim = ViscousConcreteSlurrySystem.GridDim;                  // 16
        private const int CornerDim = GridDim + 1;                                        // 17
        private const int MaxCornerVertices = CornerDim * CornerDim;                      // 289
        private const int MaxCenterVertices = GridDim * GridDim;                          // 256
        private const int MaxVerticesPerPuddle = 4096;
        private const int MaxIndicesPerPuddle = 16384;
        private const float GroundAntiZFightBiasM = 0.012f;
        private const float UnconfinedRimLipM = 0.008f;

        [StructLayout(LayoutKind.Sequential)]
        private struct SlurryMeshVertex
        {
            public Vector3 Position;
            public Vector3 Normal;
            public Color32 Color; // r=MatId, g=Temp, b=FacetTone, a=CavityAO
            public Vector4 Uv1;   // x=MatId/255, y=mortarWetness01 (-> TEXCOORD6.x), z=stressCrack01, w=0
        }

        private static readonly VertexAttributeDescriptor[] SlurryVertexLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4)
        };

        private sealed class PuddleVisualSlot
        {
            public GameObject? Go;
            public MeshFilter? Filter;
            public MeshRenderer? Renderer;
            public Mesh? Mesh;
            public bool IsVisible;
            public int BuiltVertexCount;
            public int BuiltIndexCount;
        }

        private readonly PuddleVisualSlot[] _slots = new PuddleVisualSlot[MaxPooledPuddles];

        // On-ayrilmis 0-GC mesh insa tamponlari
        private readonly SlurryMeshVertex[] _vertexScratch = new SlurryMeshVertex[MaxVerticesPerPuddle];
        private readonly ushort[] _indexScratch = new ushort[MaxIndicesPerPuddle];
        private readonly int[] _cornerVertexMap = new int[MaxCornerVertices];
        private readonly float[] _cornerYScratch = new float[MaxCornerVertices];
        private readonly float[] _cornerWetScratch = new float[MaxCornerVertices];
        private readonly float[] _cornerCrackScratch = new float[MaxCornerVertices];
        private readonly byte[] _cornerMatScratch = new byte[MaxCornerVertices];
        private readonly byte[] _cornerToneScratch = new byte[MaxCornerVertices];
        private readonly Vector3[] _normalAccumScratch = new Vector3[MaxVerticesPerPuddle];

        private Transform? _rootTransform;
        private Material? _cachedVoxelMat;
        private Material? _sharedParticleMat;
        private ParticleSystem? _pourStreamPs;
        private ParticleSystem? _steamBurstPs;
        private ParticleSystem? _splashBurstPs;

        // Aktif parabolik dokum akisi durumu (0-GC)
        private float _activePourRemainingSec;
        private float _pourEmitAccum;
        private Vector3 _activePourOrigin;
        private Vector3 _activePourVelocity;
        private Color _activePourColor = new Color(0.46f, 0.48f, 0.50f, 0.95f);
        private ParticleSystem.EmitParams _emitParamsScratch;
        private bool _isInitialized;

        public ViscousConcreteSlurryVisualController()
        {
            for (int i = 0; i < MaxPooledPuddles; i++)
            {
                _slots[i] = new PuddleVisualSlot();
            }
        }

        public int ActiveVisiblePuddleCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxPooledPuddles; i++)
                {
                    if (_slots[i].IsVisible) count++;
                }
                return count;
            }
        }

        public bool IsPourStreamActive => _activePourRemainingSec > 0f;

        public void EnsureInitialized(Material? sharedVoxelMat)
        {
            if (sharedVoxelMat != null)
            {
                _cachedVoxelMat = sharedVoxelMat;
            }

            if (_isInitialized && _rootTransform != null)
            {
                if (_cachedVoxelMat != null)
                {
                    for (int i = 0; i < MaxPooledPuddles; i++)
                    {
                        MeshRenderer? mr = _slots[i].Renderer;
                        if (mr != null && mr.sharedMaterial != _cachedVoxelMat)
                        {
                            mr.sharedMaterial = _cachedVoxelMat;
                        }
                    }
                }
                return;
            }

            GameObject rootGo = new GameObject("07_R3_ViscousConcreteSlurryVisuals");
            _rootTransform = rootGo.transform;

            for (int i = 0; i < MaxPooledPuddles; i++)
            {
                GameObject go = new GameObject($"ConcreteSlurryPuddle_{i:D2}");
                go.transform.SetParent(_rootTransform, false);
                go.SetActive(false);

                Mesh mesh = new Mesh { name = $"Mesh_ConcreteSlurryPuddle_{i:D2}" };
                mesh.MarkDynamic();

                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;

                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                if (_cachedVoxelMat != null)
                {
                    mr.sharedMaterial = _cachedVoxelMat;
                }

                _slots[i].Go = go;
                _slots[i].Filter = mf;
                _slots[i].Renderer = mr;
                _slots[i].Mesh = mesh;
                _slots[i].IsVisible = false;
                _slots[i].BuiltVertexCount = 0;
                _slots[i].BuiltIndexCount = 0;
            }

            CreatePreWarmedParticleSystems(_rootTransform);
            _isInitialized = true;
        }

        /// <summary>
        /// ViscousConcreteSlurrySystem'den yalnizca kirli (dirtyMask) adalarin meshlerini 0-GC ile gunceller.
        /// dirtyMask == 0 iken O(1) doner (0 B/kare steady-state GC).
        /// </summary>
        public void SyncFromSystem(
            ViscousConcreteSlurrySystem slurrySystem,
            int dirtyMask,
            Material? sharedVoxelMat)
        {
            if (slurrySystem == null) return;

            if (dirtyMask == 0)
            {
                if (slurrySystem.ActivePuddleCount == 0 && _isInitialized)
                {
                    HideAllPuddles();
                }
                return;
            }

            EnsureInitialized(sharedVoxelMat);

            ReadOnlySpan<SlurryPuddleHeader> headers = slurrySystem.PuddleHeadersSpan;
            for (int p = 0; p < MaxPooledPuddles; p++)
            {
                if ((dirtyMask & (1 << p)) == 0) continue;

                ref readonly SlurryPuddleHeader header = ref headers[p];
                PuddleVisualSlot slot = _slots[p];
                if (slot.Go == null || slot.Mesh == null) continue;

                if (header.IsActive == 0 || header.WetCellCount == 0)
                {
                    if (slot.IsVisible)
                    {
                        slot.Go.SetActive(false);
                        slot.IsVisible = false;
                    }
                    continue;
                }

                ReadOnlySpan<SlurryColumnCell> cells = slurrySystem.GetPuddleCellsSpan(p);
                RebuildPuddleMeshZeroGc(in header, cells, slot);
            }
        }

        /// <summary>
        /// Kova agzindan hedefe parabolik viskoz beton dokum akisini tetikler (0 B/kare GC).
        /// </summary>
        public void TriggerPourStream(
            Vector3 spoutWorldPos,
            Vector3 targetWorldPos,
            ConcreteMixKind mixKind,
            float durationSec = 0.55f,
            Material? sharedVoxelMat = null)
        {
            EnsureInitialized(sharedVoxelMat);
            if (_pourStreamPs == null) return;

            Vector3 delta = targetWorldPos - spoutWorldPos;
            float dist = Mathf.Clamp(delta.magnitude, 0.35f, 6.0f);
            float flightT = Mathf.Clamp(dist / 3.8f, 0.22f, 0.72f);
            float g = Mathf.Abs(UnityEngine.Physics.gravity.y) * 0.85f;
            Vector3 vel = new Vector3(
                delta.x / flightT,
                (delta.y + 0.5f * g * flightT * flightT) / flightT,
                delta.z / flightT);

            _activePourOrigin = spoutWorldPos;
            _activePourVelocity = vel;
            _activePourColor = ResolveMixParticleColor(mixKind);
            _activePourRemainingSec = Mathf.Clamp(durationSec, 0.20f, 1.50f);
            _pourEmitAccum = 0f;

            _pourStreamPs.transform.position = spoutWorldPos;
            EmitPourParticles(10);
        }

        /// <summary>
        /// Kirec sondurme (QuicklimePowder + Water -> SlakedLimePaste) egzotermik buhar patlamasi uretir.
        /// </summary>
        public void TriggerLimeSlakingSteam(Vector3 worldPos, int burstCount = 26, Material? sharedVoxelMat = null)
        {
            EnsureInitialized(sharedVoxelMat);
            if (_steamBurstPs == null) return;

            _steamBurstPs.transform.position = worldPos + Vector3.up * 0.35f;
            int count = Mathf.Clamp(burstCount, 8, 64);
            for (int i = 0; i < count; i++)
            {
                float angle = (i * 2.39996f);
                float r = 0.08f + (i % 5) * 0.06f;
                _emitParamsScratch = default;
                _emitParamsScratch.position = worldPos + new Vector3(Mathf.Cos(angle) * r, 0.32f, Mathf.Sin(angle) * r);
                _emitParamsScratch.velocity = new Vector3(
                    Mathf.Cos(angle) * 0.28f,
                    0.95f + (i % 4) * 0.25f,
                    Mathf.Sin(angle) * 0.28f);
                _emitParamsScratch.startSize = 0.18f + (i % 3) * 0.09f;
                _emitParamsScratch.startLifetime = 1.15f + (i % 4) * 0.28f;
                _emitParamsScratch.startColor = new Color32(242, 246, 250, 175);
                _steamBurstPs.Emit(_emitParamsScratch, 1);
            }
        }

        /// <summary>
        /// Hidrostatik kalip patlamasi veya erken kalip sokumunde islak beton sicramasi uretir.
        /// </summary>
        public void TriggerBlowoutSplash(Vector3 worldPos, ConcreteMixKind mixKind, int burstCount = 34, Material? sharedVoxelMat = null)
        {
            EnsureInitialized(sharedVoxelMat);
            if (_splashBurstPs == null) return;

            Color c = ResolveMixParticleColor(mixKind);
            Color32 c32 = c;
            int count = Mathf.Clamp(burstCount, 10, 64);
            for (int i = 0; i < count; i++)
            {
                float angle = i * (Mathf.PI * 2f / count);
                float speed = 1.25f + (i % 5) * 0.42f;
                _emitParamsScratch = default;
                _emitParamsScratch.position = worldPos + new Vector3(Mathf.Cos(angle) * 0.18f, 0.18f + (i % 3) * 0.12f, Mathf.Sin(angle) * 0.18f);
                _emitParamsScratch.velocity = new Vector3(
                    Mathf.Cos(angle) * speed,
                    1.15f + (i % 4) * 0.45f,
                    Mathf.Sin(angle) * speed);
                _emitParamsScratch.startSize = 0.09f + (i % 3) * 0.045f;
                _emitParamsScratch.startLifetime = 0.65f + (i % 4) * 0.15f;
                _emitParamsScratch.startColor = c32;
                _splashBurstPs.Emit(_emitParamsScratch, 1);
            }
        }

        /// <summary>
        /// Demir sis / tokmak / rezonans asasi sikistirmasinda taze bulamac yuzey dalgalanmasi uretir.
        /// </summary>
        public void TriggerCompactionRipple(Vector3 worldPos, CompactionToolKind tool, Material? sharedVoxelMat = null)
        {
            EnsureInitialized(sharedVoxelMat);
            if (_splashBurstPs == null) return;

            int count = tool == CompactionToolKind.ResonanceCompactionStaff ? 18 : 10;
            Color32 col = tool == CompactionToolKind.ResonanceCompactionStaff
                ? new Color32(150, 210, 228, 220)
                : new Color32(138, 144, 150, 210);
            for (int i = 0; i < count; i++)
            {
                float angle = i * (Mathf.PI * 2f / count);
                float spd = 0.45f + (i % 3) * 0.25f;
                _emitParamsScratch = default;
                _emitParamsScratch.position = worldPos + new Vector3(Mathf.Cos(angle) * 0.10f, 0.08f, Mathf.Sin(angle) * 0.10f);
                _emitParamsScratch.velocity = new Vector3(Mathf.Cos(angle) * spd, 0.65f + (i % 3) * 0.20f, Mathf.Sin(angle) * spd);
                _emitParamsScratch.startSize = 0.055f + (i % 2) * 0.025f;
                _emitParamsScratch.startLifetime = 0.35f + (i % 3) * 0.08f;
                _emitParamsScratch.startColor = col;
                _splashBurstPs.Emit(_emitParamsScratch, 1);
            }
        }

        public void Tick(float dt)
        {
            if (_activePourRemainingSec <= 0f || _pourStreamPs == null) return;

            float step = Mathf.Clamp(dt, 0f, 0.10f);
            _activePourRemainingSec -= step;
            _pourEmitAccum += step * 52.0f;
            int toEmit = Mathf.FloorToInt(_pourEmitAccum);
            if (toEmit > 0)
            {
                _pourEmitAccum -= toEmit;
                EmitPourParticles(Mathf.Min(toEmit, 8));
            }
        }

        public void ClearAll()
        {
            _activePourRemainingSec = 0f;
            _pourEmitAccum = 0f;
            HideAllPuddles();
            if (_pourStreamPs != null) _pourStreamPs.Clear();
            if (_steamBurstPs != null) _steamBurstPs.Clear();
            if (_splashBurstPs != null) _splashBurstPs.Clear();
        }

        public void DisposeAll()
        {
            ClearAll();
            for (int i = 0; i < MaxPooledPuddles; i++)
            {
                if (_slots[i].Mesh != null)
                {
                    UnityEngine.Object.Destroy(_slots[i].Mesh);
                    _slots[i].Mesh = null;
                }
                _slots[i].Go = null;
                _slots[i].Filter = null;
                _slots[i].Renderer = null;
                _slots[i].IsVisible = false;
            }
            if (_sharedParticleMat != null)
            {
                UnityEngine.Object.Destroy(_sharedParticleMat);
                _sharedParticleMat = null;
            }
            if (_rootTransform != null)
            {
                UnityEngine.Object.Destroy(_rootTransform.gameObject);
                _rootTransform = null;
            }
            _pourStreamPs = null;
            _steamBurstPs = null;
            _splashBurstPs = null;
            _isInitialized = false;
        }

        private void HideAllPuddles()
        {
            for (int i = 0; i < MaxPooledPuddles; i++)
            {
                if (_slots[i].IsVisible && _slots[i].Go != null)
                {
                    _slots[i].Go!.SetActive(false);
                    _slots[i].IsVisible = false;
                }
            }
        }

        private void EmitPourParticles(int count)
        {
            if (_pourStreamPs == null) return;
            Color32 col32 = _activePourColor;
            for (int i = 0; i < count; i++)
            {
                float jitterX = ((i * 37 % 11) - 5) * 0.008f;
                float jitterZ = ((i * 53 % 11) - 5) * 0.008f;
                _emitParamsScratch = default;
                _emitParamsScratch.position = _activePourOrigin + new Vector3(jitterX, 0f, jitterZ);
                _emitParamsScratch.velocity = _activePourVelocity + new Vector3(jitterX * 8f, -0.05f * (i % 3), jitterZ * 8f);
                _emitParamsScratch.startSize = 0.075f + (i % 3) * 0.028f;
                _emitParamsScratch.startLifetime = 0.52f + (i % 3) * 0.08f;
                _emitParamsScratch.startColor = col32;
                _pourStreamPs.Emit(_emitParamsScratch, 1);
            }
        }

        private void RebuildPuddleMeshZeroGc(
            in SlurryPuddleHeader header,
            ReadOnlySpan<SlurryColumnCell> cells,
            PuddleVisualSlot slot)
        {
            float cellSize = ViscousConcreteSlurrySystem.CellSizeM;
            float originX = header.OriginWorldX;
            float originZ = header.OriginWorldZ;
            bool isConfinedPuddle = header.IsConfinedFormwork != 0;

            Array.Fill(_cornerVertexMap, -1);

            int vCount = 0;
            int iCount = 0;
            Vector3 bMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 bMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            // 1) 17x17 kose yuksekliklerini komsu sutunlardan yumusak harmanla (kalipsizda yumusak meniskus, kalipta duz tavan)
            for (int vz = 0; vz < CornerDim; vz++)
            {
                for (int vx = 0; vx < CornerDim; vx++)
                {
                    int wetNeighbors = 0;
                    int totalNeighbors = 0;
                    float sumWetSurfY = 0f;
                    float sumBaseY = 0f;
                    float sumWetness = 0f;
                    float sumCrack = 0f;
                    byte chosenMat = MaterialIdCatalog.WetPortlandConcrete;
                    byte chosenTone = 212;
                    bool anyConfined = false;

                    for (int dz = -1; dz <= 0; dz++)
                    {
                        int gz = vz + dz;
                        if ((uint)gz >= GridDim) continue;
                        for (int dx = -1; dx <= 0; dx++)
                        {
                            int gx = vx + dx;
                            if ((uint)gx >= GridDim) continue;

                            ref readonly SlurryColumnCell c = ref cells[(gz * GridDim) + gx];
                            totalNeighbors++;
                            sumBaseY += c.BaseElevationM;
                            if (c.HasFluid)
                            {
                                wetNeighbors++;
                                sumWetSurfY += c.SurfaceElevationM;
                                sumWetness += c.MortarWetness01;
                                if (c.HasFrostDamage != 0) sumCrack += 0.65f;
                                if (c.IsConfined != 0) anyConfined = true;
                                chosenMat = ResolveCellMaterialId(in c);
                                chosenTone = ResolveMixFacetTone(c.MixKind, c.Cure01);
                            }
                        }
                    }

                    if (wetNeighbors == 0 || totalNeighbors == 0)
                    {
                        continue;
                    }

                    float cornerY;
                    float avgBase = sumBaseY / totalNeighbors;
                    float avgWetSurf = sumWetSurfY / wetNeighbors;

                    if (isConfinedPuddle || anyConfined)
                    {
                        // Kalip icindeki beton duz yukselen sivi yuzey olusturur
                        cornerY = avgWetSurf + GroundAntiZFightBiasM;
                    }
                    else if (wetNeighbors < 4)
                    {
                        // Kalipsiz Slump Puddle kenari: keskin kutu duvar yerine zemine yumusak inen viskoz kenar (meniskus)!
                        float edgeBlend = wetNeighbors == 3 ? 0.42f : (wetNeighbors == 2 ? 0.22f : 0.08f);
                        float taperedSurf = Mathf.Lerp(avgBase + UnconfinedRimLipM, avgWetSurf, edgeBlend);
                        cornerY = taperedSurf + GroundAntiZFightBiasM;
                    }
                    else
                    {
                        // Ic kubbe kosesi: yumusak Bingham kubbesi
                        cornerY = avgWetSurf + GroundAntiZFightBiasM;
                    }

                    int cIdx = (vz * CornerDim) + vx;
                    if (vCount >= MaxVerticesPerPuddle) break;

                    float wx = originX + (vx * cellSize);
                    float wz = originZ + (vz * cellSize);
                    Vector3 pos = new Vector3(wx, cornerY, wz);

                    float wet01 = Mathf.Clamp01(sumWetness / wetNeighbors);
                    float crack01 = Mathf.Clamp01(sumCrack / wetNeighbors);
                    byte ao = (byte)(wetNeighbors < 4 ? 210 : 244);

                    _cornerVertexMap[cIdx] = vCount;
                    _cornerYScratch[cIdx] = cornerY;
                    _cornerWetScratch[cIdx] = wet01;
                    _cornerCrackScratch[cIdx] = crack01;
                    _cornerMatScratch[cIdx] = chosenMat;
                    _cornerToneScratch[cIdx] = chosenTone;

                    _vertexScratch[vCount] = new SlurryMeshVertex
                    {
                        Position = pos,
                        Normal = Vector3.up,
                        Color = new Color32(chosenMat, 0, chosenTone, ao),
                        Uv1 = new Vector4(chosenMat / 255.0f, wet01, crack01, 0f)
                    };
                    _normalAccumScratch[vCount] = Vector3.zero;
                    ExpandBounds(ref bMin, ref bMax, pos);
                    vCount++;
                }
            }

            // 2) Her islak hucre icin 4-ucgenli kubbe yelpazesi (merkez tepe + 4 kose -> tek hucrede bile yuvarlak kubbe!)
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    ref readonly SlurryColumnCell cell = ref cells[(gz * GridDim) + gx];
                    if (!cell.HasFluid) continue;
                    if (vCount + 1 >= MaxVerticesPerPuddle || iCount + 12 >= MaxIndicesPerPuddle) break;

                    int v00 = _cornerVertexMap[(gz * CornerDim) + gx];
                    int v10 = _cornerVertexMap[(gz * CornerDim) + (gx + 1)];
                    int v01 = _cornerVertexMap[((gz + 1) * CornerDim) + gx];
                    int v11 = _cornerVertexMap[((gz + 1) * CornerDim) + (gx + 1)];
                    if (v00 < 0 || v10 < 0 || v01 < 0 || v11 < 0) continue;

                    float cx = originX + ((gx + 0.5f) * cellSize);
                    float cz = originZ + ((gz + 0.5f) * cellSize);
                    float cy = cell.SurfaceElevationM + GroundAntiZFightBiasM;
                    Vector3 centerPos = new Vector3(cx, cy, cz);

                    byte matId = ResolveCellMaterialId(in cell);
                    byte tone = ResolveMixFacetTone(cell.MixKind, cell.Cure01);
                    float wet01 = cell.MortarWetness01;
                    float crack01 = cell.HasFrostDamage != 0 ? 0.65f : 0f;

                    int vCenter = vCount++;
                    _vertexScratch[vCenter] = new SlurryMeshVertex
                    {
                        Position = centerPos,
                        Normal = Vector3.up,
                        Color = new Color32(matId, 0, tone, 250),
                        Uv1 = new Vector4(matId / 255.0f, wet01, crack01, 0f)
                    };
                    _normalAccumScratch[vCenter] = Vector3.zero;
                    ExpandBounds(ref bMin, ref bMax, centerPos);

                    // 4 CCW ust ucgen (yukari bakan normal)
                    AddSmoothTriangle(vCenter, v00, v01, ref iCount);
                    AddSmoothTriangle(vCenter, v01, v11, ref iCount);
                    AddSmoothTriangle(vCenter, v11, v10, ref iCount);
                    AddSmoothTriangle(vCenter, v10, v00, ref iCount);
                }
            }

            // 3) Yumusak kose normallerini normalize et (Slump Puddle kubbesi organik gorunur!)
            for (int v = 0; v < vCount; v++)
            {
                Vector3 n = _normalAccumScratch[v];
                _vertexScratch[v].Normal = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.up;
            }

            // 4) Kalip ici (confined) veya kenar etegi: sadece kalip duvarinda duz yan etek ekle
            if (isConfinedPuddle)
            {
                EmitConfinedBoundarySkirts(in header, cells, ref vCount, ref iCount, ref bMin, ref bMax);
            }

            if (vCount == 0 || iCount == 0)
            {
                if (slot.IsVisible)
                {
                    slot.Go!.SetActive(false);
                    slot.IsVisible = false;
                }
                return;
            }

            Mesh mesh = slot.Mesh!;
            const MeshUpdateFlags updateFlags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

            mesh.SetVertexBufferParams(vCount, SlurryVertexLayout);
            mesh.SetVertexBufferData(_vertexScratch, 0, 0, vCount, 0, updateFlags);
            mesh.SetIndexBufferParams(iCount, IndexFormat.UInt16);
            mesh.SetIndexBufferData(_indexScratch, 0, 0, iCount, updateFlags);

            Bounds bounds = new Bounds((bMin + bMax) * 0.5f, (bMax - bMin) + new Vector3(0.10f, 0.10f, 0.10f));
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, iCount, MeshTopology.Triangles)
            {
                bounds = bounds,
                vertexCount = vCount
            }, updateFlags);
            mesh.bounds = bounds;

            slot.BuiltVertexCount = vCount;
            slot.BuiltIndexCount = iCount;
            if (!slot.IsVisible)
            {
                slot.Go!.SetActive(true);
                slot.IsVisible = true;
            }
        }

        private void EmitConfinedBoundarySkirts(
            in SlurryPuddleHeader header,
            ReadOnlySpan<SlurryColumnCell> cells,
            ref int vCount,
            ref int iCount,
            ref Vector3 bMin,
            ref Vector3 bMax)
        {
            float cellSize = ViscousConcreteSlurrySystem.CellSizeM;
            float ox = header.OriginWorldX;
            float oz = header.OriginWorldZ;

            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    ref readonly SlurryColumnCell cell = ref cells[(gz * GridDim) + gx];
                    if (!cell.HasFluid) continue;

                    float x0 = ox + (gx * cellSize);
                    float x1 = x0 + cellSize;
                    float z0 = oz + (gz * cellSize);
                    float z1 = z0 + cellSize;
                    float yBot = cell.BaseElevationM;
                    float yTop = cell.SurfaceElevationM + GroundAntiZFightBiasM;
                    if (yTop - yBot < 0.005f) continue;

                    byte matId = ResolveCellMaterialId(in cell);
                    byte tone = ResolveMixFacetTone(cell.MixKind, cell.Cure01);
                    float wet01 = cell.MortarWetness01;
                    float crack01 = cell.HasFrostDamage != 0 ? 0.65f : 0f;

                    if (gx == 0 || !cells[(gz * GridDim) + (gx - 1)].HasFluid)
                    {
                        EmitFlatSkirtQuad(
                            new Vector3(x0, yBot, z1), new Vector3(x0, yTop, z1),
                            new Vector3(x0, yTop, z0), new Vector3(x0, yBot, z0),
                            Vector3.left, matId, tone, wet01, crack01, ref vCount, ref iCount, ref bMin, ref bMax);
                    }
                    if (gx == GridDim - 1 || !cells[(gz * GridDim) + (gx + 1)].HasFluid)
                    {
                        EmitFlatSkirtQuad(
                            new Vector3(x1, yBot, z0), new Vector3(x1, yTop, z0),
                            new Vector3(x1, yTop, z1), new Vector3(x1, yBot, z1),
                            Vector3.right, matId, tone, wet01, crack01, ref vCount, ref iCount, ref bMin, ref bMax);
                    }
                    if (gz == 0 || !cells[((gz - 1) * GridDim) + gx].HasFluid)
                    {
                        EmitFlatSkirtQuad(
                            new Vector3(x0, yBot, z0), new Vector3(x0, yTop, z0),
                            new Vector3(x1, yTop, z0), new Vector3(x1, yBot, z0),
                            Vector3.back, matId, tone, wet01, crack01, ref vCount, ref iCount, ref bMin, ref bMax);
                    }
                    if (gz == GridDim - 1 || !cells[((gz + 1) * GridDim) + gx].HasFluid)
                    {
                        EmitFlatSkirtQuad(
                            new Vector3(x1, yBot, z1), new Vector3(x1, yTop, z1),
                            new Vector3(x0, yTop, z1), new Vector3(x0, yBot, z1),
                            Vector3.forward, matId, tone, wet01, crack01, ref vCount, ref iCount, ref bMin, ref bMax);
                    }
                }
            }
        }

        private void EmitFlatSkirtQuad(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 normal,
            byte matId, byte tone, float wet01, float crack01,
            ref int vCount, ref int iCount,
            ref Vector3 bMin, ref Vector3 bMax)
        {
            if (vCount + 4 > MaxVerticesPerPuddle || iCount + 6 > MaxIndicesPerPuddle) return;

            Color32 col = new Color32(matId, 0, tone, 215);
            Vector4 uv1 = new Vector4(matId / 255.0f, wet01, crack01, 0f);
            int baseV = vCount;

            _vertexScratch[vCount++] = new SlurryMeshVertex { Position = a, Normal = normal, Color = col, Uv1 = uv1 };
            _vertexScratch[vCount++] = new SlurryMeshVertex { Position = b, Normal = normal, Color = col, Uv1 = uv1 };
            _vertexScratch[vCount++] = new SlurryMeshVertex { Position = c, Normal = normal, Color = col, Uv1 = uv1 };
            _vertexScratch[vCount++] = new SlurryMeshVertex { Position = d, Normal = normal, Color = col, Uv1 = uv1 };

            ExpandBounds(ref bMin, ref bMax, a);
            ExpandBounds(ref bMin, ref bMax, b);
            ExpandBounds(ref bMin, ref bMax, c);
            ExpandBounds(ref bMin, ref bMax, d);

            _indexScratch[iCount++] = (ushort)baseV;
            _indexScratch[iCount++] = (ushort)(baseV + 1);
            _indexScratch[iCount++] = (ushort)(baseV + 2);
            _indexScratch[iCount++] = (ushort)baseV;
            _indexScratch[iCount++] = (ushort)(baseV + 2);
            _indexScratch[iCount++] = (ushort)(baseV + 3);
        }

        private void AddSmoothTriangle(int a, int b, int c, ref int iCount)
        {
            _indexScratch[iCount++] = (ushort)a;
            _indexScratch[iCount++] = (ushort)b;
            _indexScratch[iCount++] = (ushort)c;

            Vector3 pA = _vertexScratch[a].Position;
            Vector3 pB = _vertexScratch[b].Position;
            Vector3 pC = _vertexScratch[c].Position;
            Vector3 faceN = Vector3.Cross(pB - pA, pC - pA);
            _normalAccumScratch[a] += faceN;
            _normalAccumScratch[b] += faceN;
            _normalAccumScratch[c] += faceN;
        }

        private void CreatePreWarmedParticleSystems(Transform parent)
        {
            Shader? psShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (psShader == null) psShader = Shader.Find("Particles/Standard Unlit");
            if (psShader == null) psShader = Shader.Find("Sprites/Default");

            if (psShader != null)
            {
                _sharedParticleMat = new Material(psShader) { name = "Mat_R3_ConcreteSlurryParticles_0VRAM" };
                if (_sharedParticleMat.HasProperty("_BaseColor"))
                {
                    _sharedParticleMat.SetColor("_BaseColor", Color.white);
                }
                else if (_sharedParticleMat.HasProperty("_Color"))
                {
                    _sharedParticleMat.SetColor("_Color", Color.white);
                }
            }

            _pourStreamPs = BuildPooledParticleSystem(
                parent, "PS_ConcretePourStream", maxParticles: 160, gravityMod: 0.85f, startSize: 0.09f, _sharedParticleMat ?? _cachedVoxelMat);
            _steamBurstPs = BuildPooledParticleSystem(
                parent, "PS_LimeSlakingSteam", maxParticles: 96, gravityMod: -0.14f, startSize: 0.22f, _sharedParticleMat ?? _cachedVoxelMat);
            _splashBurstPs = BuildPooledParticleSystem(
                parent, "PS_ConcreteBlowoutSplash", maxParticles: 128, gravityMod: 1.05f, startSize: 0.10f, _sharedParticleMat ?? _cachedVoxelMat);
        }

        private static ParticleSystem BuildPooledParticleSystem(
            Transform parent,
            string name,
            int maxParticles,
            float gravityMod,
            float startSize,
            Material? mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.gravityModifier = gravityMod;
            main.startSize = startSize;
            main.startLifetime = 0.65f;
            main.startSpeed = 0f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve curve = new AnimationCurve(
                new Keyframe(0.0f, 0.85f),
                new Keyframe(0.55f, 1.05f),
                new Keyframe(1.0f, 0.20f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1.0f, curve);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = ParticleSystemRenderMode.Billboard;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
                if (mat != null)
                {
                    psr.sharedMaterial = mat;
                }
            }

            // Pre-warm buffer allocation once at init so Emit() has 0 steady-state GC
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private static byte ResolveCellMaterialId(in SlurryColumnCell cell)
        {
            if (cell.Cure01 >= 0.78f)
            {
                return MaterialIdCatalog.CuredReinforcedConcrete;
            }
            return MaterialIdCatalog.WetPortlandConcrete;
        }

        private static byte ResolveMixFacetTone(ConcreteMixKind mixKind, float cure01)
        {
            byte baseTone = mixKind switch
            {
                ConcreteMixKind.Grobeton => 228,
                ConcreteMixKind.RomanPozzolana => 204,
                ConcreteMixKind.HydraulicResonanceC40 => 194,
                _ => 214
            };
            int curedLift = Mathf.RoundToInt(Mathf.Clamp01(cure01) * 18f);
            return (byte)Mathf.Clamp(baseTone + curedLift, 160, 250);
        }

        private static Color ResolveMixParticleColor(ConcreteMixKind mixKind) => mixKind switch
        {
            ConcreteMixKind.Grobeton => new Color(0.54f, 0.53f, 0.49f, 0.94f),
            ConcreteMixKind.RomanPozzolana => new Color(0.56f, 0.47f, 0.43f, 0.95f),
            ConcreteMixKind.HydraulicResonanceC40 => new Color(0.36f, 0.46f, 0.50f, 0.96f),
            _ => new Color(0.45f, 0.47f, 0.49f, 0.95f)
        };

        private static void ExpandBounds(ref Vector3 bMin, ref Vector3 bMax, Vector3 p)
        {
            if (p.x < bMin.x) bMin.x = p.x;
            if (p.y < bMin.y) bMin.y = p.y;
            if (p.z < bMin.z) bMin.z = p.z;
            if (p.x > bMax.x) bMax.x = p.x;
            if (p.y > bMax.y) bMax.y = p.y;
            if (p.z > bMax.z) bMax.z = p.z;
        }
    }
#endif
}
