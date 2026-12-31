#nullable enable
#if UNITY_5_3_OR_NEWER
using System;
using Stratocraft.Contracts.Stations;
using UnityEngine;
using UnityEngine.Rendering;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Stations
{
    /// <summary>
    /// StationBlueprintService icin 3B seffaf mavi/sari yerlesim plani (preview ghost),
    /// yerlestirilmis planda ayri ayri hayalet bilesen yuvalari, dolan yuvada 3B yesil tik (✓)
    /// ve montaj animasyonu (yukselme/titreme) gorsel yoneticisi.
    /// Saf matematiksel Ray-OBB kesisimi kullanir (0 harici fizik raycast cagrisi, DEC-01 tam uyumlu).
    /// </summary>
    public sealed class StationBlueprintVisualRuntime : IDisposable
    {
        private const int MaxSites = StationBlueprintService.MaxActiveSites;
        private const int MaxSlots = StationBlueprintService.MaxSlotsPerSite;

        private sealed class SiteVisualEntry
        {
            public uint SiteId;
            public StationBlueprintKind Kind;
            public GameObject? RootGo;
            public GameObject? BaseFrameGo;
            public readonly GameObject?[] SlotGhostGos = new GameObject?[MaxSlots];
            public readonly MeshRenderer?[] SlotRenderers = new MeshRenderer?[MaxSlots];
            public readonly GameObject?[] SlotCheckmarkGos = new GameObject?[MaxSlots];
            public readonly Vector3[] SlotLocalOffsets = new Vector3[MaxSlots];
            public int SlotCount;
            public ushort LastRenderedFilledMask;
        }

        private readonly SiteVisualEntry[] _entries = new SiteVisualEntry[MaxSites];
        private GameObject? _previewRootGo;
        private StationBlueprintKind _previewBuiltKind = StationBlueprintKind.None;

        private Material? _ghostBlueMat;
        private Material? _ghostSlotYellowMat;
        private Material? _slotFilledGreenMat;
        private Material? _checkmarkBrightGreenMat;

        private static readonly StationBlueprintSnapshot[] s_SnapshotScratch = new StationBlueprintSnapshot[MaxSites];
        private static readonly StationBlueprintSlotSpec[] s_SlotScratch = new StationBlueprintSlotSpec[MaxSlots];

        private void EnsureMaterials()
        {
            if (_ghostBlueMat != null) return;
            _ghostBlueMat = CreateTranslucentMaterial(new Color(0.18f, 0.72f, 1.00f, 0.34f), 3240);
            _ghostSlotYellowMat = CreateTranslucentMaterial(new Color(1.00f, 0.84f, 0.16f, 0.44f), 3250);
            _slotFilledGreenMat = CreateTranslucentMaterial(new Color(0.16f, 0.86f, 0.38f, 0.76f), 3255);
            _checkmarkBrightGreenMat = CreateTranslucentMaterial(new Color(0.10f, 1.00f, 0.34f, 0.96f), 3270);
        }

        private static Material CreateTranslucentMaterial(Color col, int renderQueue)
        {
            Shader? sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = new Material(sh);
            mat.color = col;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = renderQueue;
            return mat;
        }

        public void SyncPreview(StationBlueprintService service, Vector3 previewWorldPos)
        {
            if (!service.HasActivePreview)
            {
                if (_previewRootGo != null && _previewRootGo.activeSelf)
                {
                    _previewRootGo.SetActive(false);
                }
                return;
            }

            EnsureMaterials();
            StationBlueprintKind kind = service.ActivePreviewKind;
            if (_previewRootGo == null || _previewBuiltKind != kind)
            {
                if (_previewRootGo != null) UnityEngine.Object.Destroy(_previewRootGo);
                _previewRootGo = BuildPreviewObject(kind);
                _previewBuiltKind = kind;
            }

            if (!_previewRootGo.activeSelf) _previewRootGo.SetActive(true);
            _previewRootGo.transform.SetPositionAndRotation(
                previewWorldPos,
                Quaternion.Euler(0f, service.ActivePreviewYawDegrees, 0f));
        }

        public void SyncActiveSites(StationBlueprintService service)
        {
            EnsureMaterials();
            int snapCount = service.CopyActiveSiteSnapshots(s_SnapshotScratch);

            // 1) Artik aktif olmayan sahne gorsellerini temizle
            for (int e = 0; e < _entries.Length; e++)
            {
                SiteVisualEntry? entry = _entries[e];
                if (entry == null) continue;

                bool stillActive = false;
                for (int s = 0; s < snapCount; s++)
                {
                    if (s_SnapshotScratch[s].SiteId == entry.SiteId)
                    {
                        stillActive = true;
                        break;
                    }
                }

                if (!stillActive)
                {
                    if (entry.RootGo != null) UnityEngine.Object.Destroy(entry.RootGo);
                    _entries[e] = null!;
                }
            }

            // 2) Aktif planlari olustur / yesil tikleri ve montaj animasyonunu guncelle
            for (int s = 0; s < snapCount; s++)
            {
                ref readonly StationBlueprintSnapshot snap = ref s_SnapshotScratch[s];
                SiteVisualEntry? entry = FindOrCreateEntry(in snap);
                if (entry == null || entry.RootGo == null) continue;

                Vector3 pos = new Vector3(snap.WorldPosition.X, snap.WorldPosition.Y, snap.WorldPosition.Z);
                Quaternion rot = Quaternion.Euler(0f, snap.YawDegrees, 0f);
                entry.RootGo.transform.SetPositionAndRotation(pos, rot);

                if (entry.LastRenderedFilledMask != snap.FilledSlotMask)
                {
                    UpdateSlotMaterialsAndCheckmarks(entry, snap.FilledSlotMask);
                    entry.LastRenderedFilledMask = snap.FilledSlotMask;
                }

                if (snap.Stage == StationBlueprintStage.Assembling)
                {
                    float p01 = Mathf.Clamp01(snap.AssemblyProgress01);
                    float pulse = 1.0f + 0.045f * Mathf.Sin(p01 * Mathf.PI * 12f);
                    float riseY = Mathf.Lerp(0.45f, 1.06f, p01);
                    entry.RootGo.transform.localScale = new Vector3(pulse, riseY, pulse);
                    for (int k = 0; k < entry.SlotCount; k++)
                    {
                        GameObject? slotGo = entry.SlotGhostGos[k];
                        if (slotGo != null)
                        {
                            slotGo.transform.localPosition = Vector3.Lerp(
                                entry.SlotLocalOffsets[k],
                                new Vector3(0f, entry.SlotLocalOffsets[k].y * 0.85f + 0.12f, 0f),
                                p01 * 0.35f);
                        }
                    }
                }
                else
                {
                    entry.RootGo.transform.localScale = Vector3.one;
                }
            }
        }

        /// <summary>
        /// DEC-01: Merkezi nisangah isiniyla (Ray) aktif istasyon plani veya icindeki belirli
        /// bilesen yuvasinin 3B OBB'sine dogrudan isabet kontrolu (0 harici fizik raycast).
        /// </summary>
        public bool TryFindAimedSite(
            StationBlueprintService service,
            Ray crosshairRay,
            float maxDistanceM,
            out uint aimedSiteId,
            out int aimedSlotIndex,
            out float hitDistanceM)
        {
            aimedSiteId = 0u;
            aimedSlotIndex = -1;
            hitDistanceM = maxDistanceM;

            int snapCount = service.CopyActiveSiteSnapshots(s_SnapshotScratch);
            if (snapCount <= 0) return false;

            Vector3 rayOrig = crosshairRay.origin;
            Vector3 rayDir = crosshairRay.direction.normalized;

            for (int i = 0; i < snapCount; i++)
            {
                ref readonly StationBlueprintSnapshot snap = ref s_SnapshotScratch[i];
                Vector3 sitePos = new Vector3(snap.WorldPosition.X, snap.WorldPosition.Y, snap.WorldPosition.Z);
                Quaternion invRot = Quaternion.Inverse(Quaternion.Euler(0f, snap.YawDegrees, 0f));

                Vector3 localOrig = invRot * (rayOrig - sitePos);
                Vector3 localDir = invRot * rayDir;

                SysVec3 fp = StationBlueprintService.GetStationFootprintHalfExtents(snap.Kind);
                Vector3 boxCenter = new Vector3(0f, fp.Y, 0f);
                Vector3 boxHalf = new Vector3(fp.X + 0.12f, fp.Y + 0.18f, fp.Z + 0.12f);

                if (!TryIntersectRayAabb(localOrig, localDir, boxCenter - boxHalf, boxCenter + boxHalf, hitDistanceM, out float siteT))
                {
                    continue;
                }

                // Icerideki bilesen yuvalarindan hangisine dogrudan nisan aliniyor?
                int bestSlot = -1;
                float bestSlotT = hitDistanceM;
                int specCount = service.CopySlotSpecs(snap.Kind, s_SlotScratch);
                for (int s = 0; s < specCount; s++)
                {
                    ref readonly StationBlueprintSlotSpec sp = ref s_SlotScratch[s];
                    Vector3 sc = new Vector3(sp.LocalOffset.X, sp.LocalOffset.Y, sp.LocalOffset.Z);
                    Vector3 sh = new Vector3(sp.HalfExtents.X + 0.08f, sp.HalfExtents.Y + 0.08f, sp.HalfExtents.Z + 0.08f);
                    if (TryIntersectRayAabb(localOrig, localDir, sc - sh, sc + sh, bestSlotT, out float slotT))
                    {
                        bestSlotT = slotT;
                        bestSlot = s;
                    }
                }

                float effDist = bestSlot >= 0 ? bestSlotT : siteT;
                if (effDist <= hitDistanceM)
                {
                    hitDistanceM = effDist;
                    aimedSiteId = snap.SiteId;
                    aimedSlotIndex = bestSlot;
                }
            }

            return aimedSiteId != 0u;
        }

        private SiteVisualEntry? FindOrCreateEntry(in StationBlueprintSnapshot snap)
        {
            int freeIdx = -1;
            for (int i = 0; i < _entries.Length; i++)
            {
                if (_entries[i] != null && _entries[i].SiteId == snap.SiteId)
                {
                    return _entries[i];
                }
                if (_entries[i] == null && freeIdx < 0)
                {
                    freeIdx = i;
                }
            }

            if (freeIdx < 0) return null;

            GameObject root = new GameObject($"StationBlueprintSite_{snap.Kind}_{snap.SiteId}");
            var entry = new SiteVisualEntry
            {
                SiteId = snap.SiteId,
                Kind = snap.Kind,
                RootGo = root,
                LastRenderedFilledMask = ushort.MaxValue
            };

            SysVec3 fp = StationBlueprintService.GetStationFootprintHalfExtents(snap.Kind);
            GameObject basePad = CreatePrimitiveBoxNoCollider("BlueprintBasePad", root.transform, new Vector3(0f, 0.03f, 0f), new Vector3(fp.X * 2f, 0.05f, fp.Z * 2f), _ghostBlueMat!);
            entry.BaseFrameGo = basePad;

            int specCount = Math.Min(MaxSlots, StationBlueprintService.GetSlotSpecsSpan(snap.Kind).Length);
            ReadOnlySpan<StationBlueprintSlotSpec> specs = StationBlueprintService.GetSlotSpecsSpan(snap.Kind);
            entry.SlotCount = specCount;

            for (int s = 0; s < specCount; s++)
            {
                ref readonly StationBlueprintSlotSpec sp = ref specs[s];
                Vector3 localPos = new Vector3(sp.LocalOffset.X, sp.LocalOffset.Y, sp.LocalOffset.Z);
                Vector3 size = new Vector3(sp.HalfExtents.X * 2f, sp.HalfExtents.Y * 2f, sp.HalfExtents.Z * 2f);
                entry.SlotLocalOffsets[s] = localPos;

                GameObject slotGo = CreatePrimitiveBoxNoCollider($"SlotGhost_{s}", root.transform, localPos, size, _ghostSlotYellowMat!);
                entry.SlotGhostGos[s] = slotGo;
                entry.SlotRenderers[s] = slotGo.GetComponent<MeshRenderer>();

                GameObject checkRoot = CreateGreenCheckmarkVisual(
                    $"SlotGreenTick_{s}",
                    root.transform,
                    localPos + new Vector3(0f, sp.HalfExtents.Y + 0.18f, 0f));
                checkRoot.SetActive(false);
                entry.SlotCheckmarkGos[s] = checkRoot;
            }

            UpdateSlotMaterialsAndCheckmarks(entry, snap.FilledSlotMask);
            entry.LastRenderedFilledMask = snap.FilledSlotMask;
            _entries[freeIdx] = entry;
            return entry;
        }

        private GameObject BuildPreviewObject(StationBlueprintKind kind)
        {
            GameObject root = new GameObject($"StationBlueprintPreview_{kind}");
            SysVec3 fp = StationBlueprintService.GetStationFootprintHalfExtents(kind);
            CreatePrimitiveBoxNoCollider("PreviewFootprint", root.transform, new Vector3(0f, 0.03f, 0f), new Vector3(fp.X * 2f, 0.05f, fp.Z * 2f), _ghostBlueMat!);

            ReadOnlySpan<StationBlueprintSlotSpec> specs = StationBlueprintService.GetSlotSpecsSpan(kind);
            for (int s = 0; s < specs.Length; s++)
            {
                ref readonly StationBlueprintSlotSpec sp = ref specs[s];
                Vector3 localPos = new Vector3(sp.LocalOffset.X, sp.LocalOffset.Y, sp.LocalOffset.Z);
                Vector3 size = new Vector3(sp.HalfExtents.X * 2f, sp.HalfExtents.Y * 2f, sp.HalfExtents.Z * 2f);
                CreatePrimitiveBoxNoCollider($"PreviewSlot_{s}", root.transform, localPos, size, _ghostSlotYellowMat!);
            }

            return root;
        }

        private void UpdateSlotMaterialsAndCheckmarks(SiteVisualEntry entry, ushort filledMask)
        {
            for (int s = 0; s < entry.SlotCount; s++)
            {
                bool filled = (filledMask & (1 << s)) != 0;
                MeshRenderer? mr = entry.SlotRenderers[s];
                if (mr != null)
                {
                    mr.sharedMaterial = filled ? _slotFilledGreenMat! : _ghostSlotYellowMat!;
                }
                GameObject? tick = entry.SlotCheckmarkGos[s];
                if (tick != null && tick.activeSelf != filled)
                {
                    tick.SetActive(filled);
                }
            }
        }

        private GameObject CreateGreenCheckmarkVisual(string name, Transform parent, Vector3 localPos)
        {
            GameObject tickRoot = new GameObject(name);
            tickRoot.transform.SetParent(parent, false);
            tickRoot.transform.localPosition = localPos;

            // Kisa sol kol (\) + uzun sag kol (/) = belirgin 3B yesil tik isareti
            GameObject shortArm = CreatePrimitiveBoxNoCollider(
                "TickShort", tickRoot.transform,
                new Vector3(-0.06f, -0.02f, 0f),
                new Vector3(0.11f, 0.036f, 0.036f),
                _checkmarkBrightGreenMat!);
            shortArm.transform.localRotation = Quaternion.Euler(0f, 0f, -45f);

            GameObject longArm = CreatePrimitiveBoxNoCollider(
                "TickLong", tickRoot.transform,
                new Vector3(0.05f, 0.03f, 0f),
                new Vector3(0.20f, 0.036f, 0.036f),
                _checkmarkBrightGreenMat!);
            longArm.transform.localRotation = Quaternion.Euler(0f, 0f, 48f);

            return tickRoot;
        }

        private static GameObject CreatePrimitiveBoxNoCollider(
            string name,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Collider? col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static bool TryIntersectRayAabb(
            Vector3 origin,
            Vector3 dir,
            Vector3 min,
            Vector3 max,
            float maxDist,
            out float hitT)
        {
            float tMin = 0f;
            float tMax = maxDist;

            for (int axis = 0; axis < 3; axis++)
            {
                float o = axis == 0 ? origin.x : (axis == 1 ? origin.y : origin.z);
                float d = axis == 0 ? dir.x : (axis == 1 ? dir.y : dir.z);
                float mn = axis == 0 ? min.x : (axis == 1 ? min.y : min.z);
                float mx = axis == 0 ? max.x : (axis == 1 ? max.y : max.z);

                if (Mathf.Abs(d) < 1e-6f)
                {
                    if (o < mn || o > mx)
                    {
                        hitT = 0f;
                        return false;
                    }
                    continue;
                }

                float invD = 1f / d;
                float t0 = (mn - o) * invD;
                float t1 = (mx - o) * invD;
                if (t0 > t1)
                {
                    float tmp = t0;
                    t0 = t1;
                    t1 = tmp;
                }

                if (t0 > tMin) tMin = t0;
                if (t1 < tMax) tMax = t1;
                if (tMax < tMin)
                {
                    hitT = 0f;
                    return false;
                }
            }

            hitT = tMin;
            return tMin >= 0f && tMin <= maxDist;
        }

        public void Dispose()
        {
            if (_previewRootGo != null)
            {
                UnityEngine.Object.Destroy(_previewRootGo);
                _previewRootGo = null;
            }
            for (int i = 0; i < _entries.Length; i++)
            {
                if (_entries[i]?.RootGo != null) UnityEngine.Object.Destroy(_entries[i].RootGo);
                _entries[i] = null!;
            }
            if (_ghostBlueMat != null) UnityEngine.Object.Destroy(_ghostBlueMat);
            if (_ghostSlotYellowMat != null) UnityEngine.Object.Destroy(_ghostSlotYellowMat);
            if (_slotFilledGreenMat != null) UnityEngine.Object.Destroy(_slotFilledGreenMat);
            if (_checkmarkBrightGreenMat != null) UnityEngine.Object.Destroy(_checkmarkBrightGreenMat);
            _ghostBlueMat = null;
            _ghostSlotYellowMat = null;
            _slotFilledGreenMat = null;
            _checkmarkBrightGreenMat = null;
        }
    }
}
#endif
