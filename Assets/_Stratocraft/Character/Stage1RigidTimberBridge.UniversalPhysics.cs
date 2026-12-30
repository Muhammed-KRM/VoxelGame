#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using UnityEngine;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    public enum FreePlaceGhostState : byte
    {
        GreenValid = 0,
        YellowWarn = 1,
        RedInvalid = 2
    }

    public sealed partial class Stage1RigidTimberBridge
    {
        private struct PendingFasteningSession
        {
            public bool Active;
            public int PieceIdx;
            public int PinCount;
            public int LockedPinCount;
            public float ElapsedSec;
            public bool TouchesAnchored;
            public bool TouchesVoxel;
            public Vector3 LeftHandAnchorWorld;
            public int BondIdx0, BondIdx1, BondIdx2, BondIdx3;
            public Transform? PinTr0, PinTr1, PinTr2, PinTr3;
            public Vector3 PinHead0, PinHead1, PinHead2, PinHead3;
            public Vector3 PinNormal0, PinNormal1, PinNormal2, PinNormal3;

            public int GetBondIdx(int i) => i switch { 0 => BondIdx0, 1 => BondIdx1, 2 => BondIdx2, _ => BondIdx3 };
            public void SetBondIdx(int i, int v)
            {
                switch (i) { case 0: BondIdx0 = v; break; case 1: BondIdx1 = v; break; case 2: BondIdx2 = v; break; default: BondIdx3 = v; break; }
            }
            public Transform? GetPinTr(int i) => i switch { 0 => PinTr0, 1 => PinTr1, 2 => PinTr2, _ => PinTr3 };
            public void SetPinTr(int i, Transform? v)
            {
                switch (i) { case 0: PinTr0 = v; break; case 1: PinTr1 = v; break; case 2: PinTr2 = v; break; default: PinTr3 = v; break; }
            }
            public Vector3 GetPinHead(int i) => i switch { 0 => PinHead0, 1 => PinHead1, 2 => PinHead2, _ => PinHead3 };
            public void SetPinHead(int i, Vector3 v)
            {
                switch (i) { case 0: PinHead0 = v; break; case 1: PinHead1 = v; break; case 2: PinHead2 = v; break; default: PinHead3 = v; break; }
            }
            public Vector3 GetPinNormal(int i) => i switch { 0 => PinNormal0, 1 => PinNormal1, 2 => PinNormal2, _ => PinNormal3 };
            public void SetPinNormal(int i, Vector3 v)
            {
                switch (i) { case 0: PinNormal0 = v; break; case 1: PinNormal1 = v; break; case 2: PinNormal2 = v; break; default: PinNormal3 = v; break; }
            }
        }

        private PendingFasteningSession _pendingFastening;
        private readonly DualHandFasteningTarget[] _lastFasteningTargets = new DualHandFasteningTarget[WorldTargetDualHandIkSequencer.MaxQueuedContacts];
        private ContactManifold4 _lastPreviewValidPins;
        public Stage1TimberInteriorController? InteriorControllerRef { get; set; }
        public WorldTargetDualHandIkSequencer? ActiveIkSequencerRef { get; set; }
        public Transform? PlayerTransformRef { get; set; }

        public bool HasPendingFastening => _pendingFastening.Active;
        public int PendingFasteningPieceIdx => _pendingFastening.Active ? _pendingFastening.PieceIdx : -1;
        public int PendingFasteningLockedPins => _pendingFastening.LockedPinCount;

        public int StructureDirtyGeneration { get; private set; }
        public RigidStructurePiece[] RawPiecesBuffer => _pieces;
        public byte[] RawPieceRemovedFlags => _pieceRemoved;
        public CornerBond4Interface[] RawBondsBuffer => _bonds;
        public int ActiveBondCount => _bondCount;

        private void MarkStructureDirty()
        {
            unchecked { StructureDirtyGeneration++; }
        }

        public bool IsPieceStaticSupportAlive(int pieceIdx)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return false;
            RigidTimberState st = _pieces[pieceIdx].State;
            return st == RigidTimberState.StaticAnchored || st == RigidTimberState.PendingFastening;
        }

        public StructuralBondLoadRole ClassifyStructuralBondLoadRole(
            int idxA,
            int idxB,
            SysVec3 contactWorldPos,
            SysVec3 contactNormalWorld)
        {
            if ((uint)idxA >= (uint)_pieceCount || (uint)idxB >= (uint)_pieceCount)
                return StructuralBondLoadRole.LoadBearingVerticalOrSeat;

            ref readonly RigidStructurePiece pA = ref _pieces[idxA];
            ref readonly RigidStructurePiece pB = ref _pieces[idxB];
            bool aIsPlank = pA.Kind == RigidTimberPieceKind.Plank || pA.Kind == RigidTimberPieceKind.RoofSheathing;
            bool bIsPlank = pB.Kind == RigidTimberPieceKind.Plank || pB.Kind == RigidTimberPieceKind.RoofSheathing;

            // Direk/Kiris/Mertek/Mahya/Duvar kutugu eklemleri varsayilan yuk tasiyicidir
            if (!aIsPlank && !bIsPlank)
                return StructuralBondLoadRole.LoadBearingVerticalOrSeat;

            // Kalas <-> Kalas: sadece ayni duzlemde kenar-kenara yanal dikis ise destek sayilmaz;
            // alttaki/arkadaki parca StaticAnchored ise ve civi genis yuze dik saplaniyorsa tasiyicidir!
            if (aIsPlank && bIsPlank)
            {
                int suppPIdx = pA.State == RigidTimberState.StaticAnchored ? idxA : (pB.State == RigidTimberState.StaticAnchored ? idxB : -1);
                int childPIdx = suppPIdx == idxA ? idxB : idxA;
                if (suppPIdx >= 0)
                {
                    Vector3 childUp = ToUnityQuat(_pieces[childPIdx].Rotation) * Vector3.up;
                    Vector3 cNrm = ToUnityVec3(contactNormalWorld);
                    if (cNrm.sqrMagnitude <= 1e-4f || Mathf.Abs(Vector3.Dot(cNrm.normalized, childUp)) >= 0.45f)
                        return StructuralBondLoadRole.LoadBearingVerticalOrSeat;
                }
                return StructuralBondLoadRole.LateralStitchOnly;
            }

            int plankIdx = aIsPlank ? idxA : idxB;
            int supportIdx = aIsPlank ? idxB : idxA;
            ref readonly RigidStructurePiece plank = ref _pieces[plankIdx];
            ref readonly RigidStructurePiece support = ref _pieces[supportIdx];

            Quaternion plankRot = ToUnityQuat(plank.Rotation);
            Vector3 plankPos = ToUnityVec3(plank.Position);
            Vector3 plankBroadUp = plankRot * Vector3.up;
            Vector3 cw = ToUnityVec3(contactWorldPos);
            Vector3 cn = ToUnityVec3(contactNormalWorld);

            // Yatay veya egimli doseme/cati kaplama kalasi (|plankBroadUp.y| >= 0.45f)
            if (Mathf.Abs(plankBroadUp.y) >= 0.45f)
            {
                bool normalIsVerticalOrSlopeSeat = cn.sqrMagnitude > 1e-4f
                    ? Mathf.Abs(cn.y) >= 0.45f
                    : true;
                if (!normalIsVerticalOrSlopeSeat)
                    return StructuralBondLoadRole.LateralStitchOnly;

                // Yandaki duvar kutugu (ayni kotta kalas kenarina degen Log) alt oturma destegi degildir!
                if (support.Kind == RigidTimberPieceKind.Log && support.Position.Y > plank.Position.Y - 0.08f)
                    return StructuralBondLoadRole.LateralStitchOnly;

                bool isStructuralFrameSupport =
                    support.Kind == RigidTimberPieceKind.Beam ||
                    support.Kind == RigidTimberPieceKind.TieBeam ||
                    support.Kind == RigidTimberPieceKind.RidgeBeam ||
                    support.Kind == RigidTimberPieceKind.Rafter ||
                    support.Kind == RigidTimberPieceKind.Post ||
                    (support.Kind == RigidTimberPieceKind.Log && support.Position.Y <= plank.Position.Y - 0.08f);

                if (!isStructuralFrameSupport)
                    return StructuralBondLoadRole.LateralStitchOnly;

                Vector3 loc = Quaternion.Inverse(plankRot) * (cw - plankPos);
                Vector3 he = _pieceHalfExtents[plankIdx];
                // Yan kenar disina (> halfExtent + 0.05m) atilan yanal dikis degil, genis alt oturma yuzeyi olmali
                if (Mathf.Abs(loc.x) <= he.x + 0.08f && Mathf.Abs(loc.z) <= he.z + 0.08f)
                    return StructuralBondLoadRole.LoadBearingVerticalOrSeat;

                return StructuralBondLoadRole.LateralStitchOnly;
            }

            // Dik (duvar bolmesi / alin tahtasi) kalas: genis yuzeyiyle Post/Beam/Rafter/RidgeBeam/Log dikmesine oturuyorsa tasiyici
            bool frameTarget =
                support.Kind == RigidTimberPieceKind.Post ||
                support.Kind == RigidTimberPieceKind.Log ||
                support.Kind == RigidTimberPieceKind.Beam ||
                support.Kind == RigidTimberPieceKind.Rafter ||
                support.Kind == RigidTimberPieceKind.RidgeBeam ||
                support.Kind == RigidTimberPieceKind.TieBeam;
            if (frameTarget)
            {
                if (cn.sqrMagnitude <= 1e-4f || Mathf.Abs(Vector3.Dot(cn.normalized, plankBroadUp)) >= 0.45f)
                    return StructuralBondLoadRole.LoadBearingVerticalOrSeat;
            }
            return StructuralBondLoadRole.LateralStitchOnly;
        }

        public int LastFasteningContactCount { get; private set; }
        public FastenerKind LastFasteningUsedKind { get; private set; }
        public HandToolAvailabilityFlags LastFasteningRequiredTool { get; private set; }
        public Vector3 LastFasteningLeftHandPos { get; private set; }
        public Vector3 LastFasteningLeftHandNormal { get; private set; } = Vector3.up;
        public bool LastPlacementSlidOrTipped { get; private set; }
        public bool LastPlacementGhostBlockedBySat { get; private set; }

        public int LastDismantleIntactNails { get; private set; }
        public int LastDismantleBentNails { get; private set; }
        public int LastDismantleShatteredPegs { get; private set; }

        public int GetLastFasteningTargets(Span<DualHandFasteningTarget> dst)
        {
            int c = Math.Min(LastFasteningContactCount, dst.Length);
            for (int i = 0; i < c; i++)
            {
                dst[i] = _lastFasteningTargets[i];
            }
            return c;
        }

        public int GetLastPreviewValidPins(Span<SupportContactPoint> dst)
        {
            int c = Math.Min(_lastPreviewValidPins.Count, dst.Length);
            for (int i = 0; i < c; i++)
            {
                dst[i] = _lastPreviewValidPins.Get(i);
            }
            return c;
        }

        /// <summary>
        /// Evrensel 3B SAT carpisma kontrolu (0 B GC):
        /// OBB-OBB (15 eksen) + OBB-Silindir testini tum aktif yapi parcalarina uygular.
        /// Ic ice gecme varsa en kucuk ayirma vektoru (pushOutMtv) ve carpan parca bilgisini doner.
        /// </summary>
        public bool TryCheckUniversal3DSatCollision(
            Vector3 center,
            Quaternion rot,
            Vector3 halfExtents,
            int ignorePieceIdx,
            bool ignoreFlatDecksAndRoof,
            out Vector3 pushOutMtv,
            out int hitPieceIdx,
            out string hitPartLabel,
            int secondaryIgnoreIdx = -1,
            bool ignoreDynamicPieces = true)
        {
            pushOutMtv = Vector3.zero;
            hitPieceIdx = -1;
            hitPartLabel = string.Empty;

            // 2 mm yuzey oturma toleransi icinde kalan kismi cok hafif daraltarak temas ile cakismayi ayirt et
            Vector3 innerHalf = new Vector3(
                Mathf.Max(0.008f, halfExtents.x - 0.004f),
                Mathf.Max(0.008f, halfExtents.y - 0.004f),
                Mathf.Max(0.008f, halfExtents.z - 0.004f));
            var testObb = OrientedBox3D.FromPositionRotationHalfExtents(ToSysVec3(center), ToSysQuat(rot), ToSysVec3(innerHalf));

            float maxPen = 0f;
            float queryRadius = innerHalf.magnitude + 0.15f;

            int satCandCount = -1;
            if (SpatialIndex.IndexedPieceCount > 0)
            {
                Vector3 tAx = rot * Vector3.right;
                Vector3 tAy = rot * Vector3.up;
                Vector3 tAz = rot * Vector3.forward;
                float qEx = Mathf.Abs(tAx.x) * innerHalf.x + Mathf.Abs(tAy.x) * innerHalf.y + Mathf.Abs(tAz.x) * innerHalf.z + 0.25f;
                float qEz = Mathf.Abs(tAx.z) * innerHalf.x + Mathf.Abs(tAy.z) * innerHalf.y + Mathf.Abs(tAz.z) * innerHalf.z + 0.25f;
                satCandCount = SpatialIndex.QueryAabbXZ(
                    center.x - qEx,
                    center.z - qEz,
                    center.x + qEx,
                    center.z + qEz,
                    _spatialQueryIndicesScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter);
            }

            int satLimit = satCandCount >= 0 ? satCandCount : _pieceCount;
            for (int q = 0; q < satLimit; q++)
            {
                int i = satCandCount >= 0 ? _spatialQueryIndicesScratch[q] : q;
                if ((uint)i >= (uint)_pieceCount || i == ignorePieceIdx || i == secondaryIgnoreIdx || _pieceRemoved[i] != 0) continue;
                ref readonly RigidStructurePiece other = ref _pieces[i];
                if (ignoreDynamicPieces && other.State == RigidTimberState.DynamicActive) continue;
                if (ignoreFlatDecksAndRoof &&
                    (other.Kind == RigidTimberPieceKind.Plank || other.Kind == RigidTimberPieceKind.RoofSheathing) &&
                    _pieceHalfExtents[i].y <= 0.12f)
                {
                    continue;
                }

                float boundR = Mathf.Max(_pieces[i].LengthM * 0.5f, _pieceHalfExtents[i].magnitude) + queryRadius;
                Vector3 otherPos = ToUnityVec3(other.Position);
                if ((otherPos - center).sqrMagnitude > boundR * boundR) continue;

                bool hit;
                float pen;
                SysVec3 nBtoA;

                if (UniversalCollisionAndSupportSolver.IsBoxShape(in other))
                {
                    Vector3 he = _pieceHalfExtents[i];
                    if (he.sqrMagnitude < 1e-6f) he = new Vector3(0.12f, 0.04f, 0.5f);
                    var otherObb = OrientedBox3D.FromPositionRotationHalfExtents(other.Position, other.Rotation, ToSysVec3(he));
                    hit = UniversalCollisionAndSupportSolver.TryTestObbVsObb(in testObb, in otherObb, out pen, out nBtoA, out _);
                }
                else
                {
                    var cyl = FiniteCylinder3D.FromPiece(in other);
                    hit = UniversalCollisionAndSupportSolver.TryTestObbVsCylinder(in testObb, in cyl, out pen, out nBtoA, out _);
                }

                if (hit && pen > 0.005f && pen > maxPen)
                {
                    maxPen = pen;
                    hitPieceIdx = i;
                    pushOutMtv = ToUnityVec3(nBtoA) * pen;
                    hitPartLabel = GetPieceDisplayLabelTr(i, other.Kind);
                }
            }

            if (hitPieceIdx >= 0) return true;

            // Mobilya / istasyon / kapi / somine ile 3B SAT kontrolu
            if (InteriorControllerRef != null &&
                InteriorControllerRef.TryCheckAnyFixtureSatCollision(center, rot, halfExtents, out string fxLabel))
            {
                hitPieceIdx = 9999;
                hitPartLabel = fxLabel;
                pushOutMtv = Vector3.up * 0.05f;
                return true;
            }

            // Kati Voxel (kaya/tas/toprak duvar) govde ici cakisma kontrolu
            if (_soilSampler.WorldChunks != null)
            {
                Vector3 checkHalf = new Vector3(
                    Mathf.Max(0.01f, halfExtents.x - 0.015f),
                    Mathf.Max(0.01f, halfExtents.y - 0.015f),
                    Mathf.Max(0.01f, halfExtents.z - 0.015f));
                Vector3 ax = rot * Vector3.right;
                Vector3 ay = rot * Vector3.up;
                Vector3 az = rot * Vector3.forward;
                for (int s = -1; s <= 1; s++)
                {
                    Vector3 samplePt = center + az * (s * checkHalf.z * 0.78f);
                    if (_soilSampler.TrySampleSolidMaterialAt(samplePt.x, samplePt.y, samplePt.z, out _))
                    {
                        hitPieceIdx = 9998;
                        hitPartLabel = "Kaya/Toprak Voksel Duvar";
                        pushOutMtv = ay * 0.05f;
                        return true;
                    }
                    Vector3 sideL = samplePt - ax * (checkHalf.x * 0.72f);
                    Vector3 sideR = samplePt + ax * (checkHalf.x * 0.72f);
                    if (_soilSampler.TrySampleSolidMaterialAt(sideL.x, sideL.y, sideL.z, out _) ||
                        _soilSampler.TrySampleSolidMaterialAt(sideR.x, sideR.y, sideR.z, out _))
                    {
                        hitPieceIdx = 9998;
                        hitPartLabel = "Kaya/Toprak Voksel Duvar";
                        pushOutMtv = ay * 0.05f;
                        return true;
                    }
                }
            }

            return false;
        }

        private string GetPieceDisplayLabelTr(int pieceIdx, RigidTimberPieceKind kind)
        {
            switch (kind)
            {
                case RigidTimberPieceKind.Post:
                    return "Ahşap Direk";
                case RigidTimberPieceKind.Beam:
                    return "Taşıyıcı Kiriş";
                case RigidTimberPieceKind.TieBeam:
                    return "Gergi Kirişi";
                case RigidTimberPieceKind.RidgeBeam:
                    return "Mahya Kirişi";
                case RigidTimberPieceKind.Brace:
                    return "Payanda/Çapraz";
                case RigidTimberPieceKind.Rafter:
                    return "Çatı Merteği";
                case RigidTimberPieceKind.RoofSheathing:
                    return "Çatı Kaplaması";
                case RigidTimberPieceKind.Plank:
                    return "Ahşap Kalas/Döşeme";
                case RigidTimberPieceKind.MasonryBlock:
                    if ((uint)pieceIdx < (uint)_pieceMaterialIds.Length &&
                        _pieceMaterialIds[pieceIdx] == MaterialIdCatalog.FiredClayBrick)
                    {
                        return "Tuğla";
                    }
                    return "Kesme Taş";
                case RigidTimberPieceKind.ArchVoussoir:
                    return "Kemer Taşı";
                case RigidTimberPieceKind.ArchKeystone:
                    return "Kemer Kilit Taşı";
                case RigidTimberPieceKind.FormworkPanel:
                    return "Kalıp Tahtası";
                case RigidTimberPieceKind.ShoringProp:
                    return "Teleskopik Dikme";
                case RigidTimberPieceKind.RebarCage:
                    return "Demir Donatı";
                case RigidTimberPieceKind.ConcreteElement:
                    if ((uint)pieceIdx < (uint)_pieceRole.Length &&
                        (StructuralElementRole)_pieceRole[pieceIdx] == StructuralElementRole.RebarColumnCage)
                    {
                        return "Demir Donatı";
                    }
                    return "Beton Eleman";
                case RigidTimberPieceKind.SteelHBeam:
                    return "Çelik Profil";
                case RigidTimberPieceKind.SteelDeck:
                    return "Çelik Döşeme";
                case RigidTimberPieceKind.LadderRungFrame:
                    return "Dik Merdiven";
                default:
                    return "Duvar Kütüğü";
            }
        }

        private bool TryResolveSatOverlapWithPushOut(
            ref Vector3 center,
            Quaternion rot,
            Vector3 halfExtents,
            Vector3 preferredNormal,
            out string blockedReason)
        {
            blockedReason = string.Empty;
            Vector3 nrm = preferredNormal.sqrMagnitude > 1e-4f ? preferredNormal.normalized : Vector3.up;

            // Baktigimiz yuzeyin normali yonunde <= 6 cm ince yuzey oturtmasi yap; govde icine giren veya farkli eksenden
            // carpan (> 2.5 cm yan/derin) cakismalarda ASLA itip gizleme!
            for (int iter = 0; iter < 2; iter++)
            {
                if (!TryCheckUniversal3DSatCollision(center, rot, halfExtents, -1, false, out Vector3 mtv, out int hitIdx, out string label))
                {
                    return true;
                }

                float mtvMag = mtv.magnitude;
                bool isSurfaceFlushPush = mtvMag > 1e-5f && Vector3.Dot(mtv / mtvMag, nrm) > 0.45f;
                if (hitIdx < 9000 && ((isSurfaceFlushPush && mtvMag <= 0.065f) || mtvMag <= 0.025f))
                {
                    Vector3 pushDir = Vector3.Dot(mtv, nrm) > 0f ? mtv : nrm * mtvMag;
                    center += pushDir + mtv.normalized * 0.002f;
                }
                else
                {
                    blockedReason = hitIdx >= 9000
                        ? $"⛔ İç içe geçemez ({label})!"
                        : $"⛔ İç içe geçemez ({label} #{hitIdx} — {mtvMag * 100f:0.0} cm çakışma)!";
                    return false;
                }
            }

            if (TryCheckUniversal3DSatCollision(center, rot, halfExtents, -1, false, out Vector3 finalMtv, out int fIdx, out string fLabel) &&
                finalMtv.magnitude > 0.008f)
            {
                blockedReason = fIdx >= 9000
                    ? $"⛔ İç içe geçemez ({fLabel})!"
                    : $"⛔ İç içe geçemez ({fLabel} #{fIdx} — {finalMtv.magnitude * 100f:0.0} cm çakışma)!";
                return false;
            }
            return true;
        }

        public static SubstrateMaterialClass ClassifyVoxelOrPieceMaterial(byte materialId, RigidTimberPieceKind pieceKind = RigidTimberPieceKind.Plank)
        {
            if (materialId == MaterialIdCatalog.ThatchTile ||
                materialId == MaterialIdCatalog.StrawChinkingBundle ||
                materialId == MaterialIdCatalog.WattleDaubPanelBlock)
            {
                return SubstrateMaterialClass.ThatchOrWattle;
            }

            if (materialId == MaterialIdCatalog.Stone ||
                materialId == MaterialIdCatalog.Cobblestone ||
                materialId == MaterialIdCatalog.Basalt ||
                materialId == MaterialIdCatalog.Marble ||
                materialId == MaterialIdCatalog.QuartzGem ||
                materialId == MaterialIdCatalog.IronOre ||
                materialId == MaterialIdCatalog.CopperOre ||
                materialId == MaterialIdCatalog.StoneBrick ||
                materialId == MaterialIdCatalog.ObsidianBrick ||
                materialId == MaterialIdCatalog.CutAshlarStone ||
                materialId == MaterialIdCatalog.DressedMarbleBlock ||
                materialId == MaterialIdCatalog.FiredClayBrick ||
                materialId == MaterialIdCatalog.EnglishBondBrickMasonry ||
                materialId == MaterialIdCatalog.LimeMortarStoneWall ||
                materialId == MaterialIdCatalog.RoofClayTile)
            {
                return SubstrateMaterialClass.StoneOrBrick;
            }

            if (materialId == MaterialIdCatalog.Dirt ||
                materialId == MaterialIdCatalog.Grass ||
                materialId == MaterialIdCatalog.Clay ||
                materialId == MaterialIdCatalog.Sand ||
                materialId == MaterialIdCatalog.AdobeBrickBlock ||
                materialId == MaterialIdCatalog.CobMudBrick ||
                materialId == MaterialIdCatalog.LimeWashPlaster)
            {
                return SubstrateMaterialClass.EarthOrClay;
            }

            if (materialId == MaterialIdCatalog.Steel ||
                materialId == MaterialIdCatalog.Bronze)
            {
                return SubstrateMaterialClass.Metal;
            }

            if (pieceKind == RigidTimberPieceKind.Post ||
                pieceKind == RigidTimberPieceKind.Log ||
                pieceKind == RigidTimberPieceKind.Beam ||
                pieceKind == RigidTimberPieceKind.Rafter ||
                pieceKind == RigidTimberPieceKind.Plank ||
                pieceKind == RigidTimberPieceKind.RoofSheathing)
            {
                return SubstrateMaterialClass.Wood;
            }

            return SubstrateMaterialClass.Wood;
        }

        private bool TrySolveFreeSurfaceTangentPlank(
            Vector3 rayOrigin,
            Vector3 rayDir,
            Vector3 fallbackTargetPos,
            Vector3 boardSize,
            float manualYawDeg,
            float manualTiltDeg,
            bool isThatchRoof,
            out Vector3 outPos,
            out Quaternion outRot,
            out Vector3 outSurfaceNormal,
            out RigidTimberPieceKind outKind,
            out int directHitIdx,
            out string statusHint)
        {
            outSurfaceNormal = Vector3.up;
            directHitIdx = -1;
            outKind = isThatchRoof ? RigidTimberPieceKind.RoofSheathing : RigidTimberPieceKind.Plank;

            Vector3 hitPt = fallbackTargetPos;
            bool hitAnySurface = false;
            float bestRayHitDist = float.MaxValue;

            if (TryRaycastAnyPiece(rayOrigin, rayDir, 8.2f, out int pieceIdx, out Vector3 pHit, out Vector3 pNormal, out float pDist))
            {
                hitPt = pHit;
                outSurfaceNormal = pNormal.sqrMagnitude > 1e-4f ? pNormal.normalized : Vector3.up;
                directHitIdx = pieceIdx;
                bestRayHitDist = pDist;
                hitAnySurface = true;
            }

            bool hitBoardSurfaceDirectly = directHitIdx >= 0 && directHitIdx < _pieceCount &&
                (_pieces[directHitIdx].Kind == RigidTimberPieceKind.Plank ||
                 _pieces[directHitIdx].Kind == RigidTimberPieceKind.RoofSheathing);

            // 1B) Iki mertek arasindaki bosluga bakarken (ev icine dusmesini engelle!):
            // Mevcut bir tahtanin ustune bakmiyorsak ve isin egik cati mertek duzlemini daha yakinda kesiyorsa cati duzlemine otur!
            if (!hitBoardSurfaceDirectly &&
                TryIntersectNearestRafterRoofPlaneFree(rayOrigin, rayDir, bestRayHitDist, boardSize.z, out int rIdxPlane, out Vector3 rPlaneHit, out Vector3 rPlaneNormal, out float rPlaneDist))
            {
                hitPt = rPlaneHit;
                outSurfaceNormal = rPlaneNormal;
                directHitIdx = rIdxPlane;
                bestRayHitDist = rPlaneDist;
                hitAnySurface = true;
            }
            // 1C) Iki doseme kirisi arasindaki bosluga bakarken:
            else if (!hitBoardSurfaceDirectly &&
                TryIntersectNearestBeamDeckPlaneFree(rayOrigin, rayDir, bestRayHitDist, boardSize.z, out int bIdxPlane, out Vector3 bPlaneHit, out float bPlaneDist))
            {
                hitPt = bPlaneHit;
                outSurfaceNormal = Vector3.up;
                directHitIdx = bIdxPlane;
                bestRayHitDist = bPlaneDist;
                hitAnySurface = true;
            }

            // 1D) Crosshair duvar kenarindan hafif disari (gokyuzune) tasmissa yakindaki duvar/direk yuzeyini yokla:
            if (!hitAnySurface)
            {
                if (TryFindNearestSupportSurfaceNear(fallbackTargetPos, rayOrigin, out int nearIdx, out Vector3 nearPt, out Vector3 nearNrm))
                {
                    hitPt = nearPt;
                    outSurfaceNormal = nearNrm;
                    directHitIdx = nearIdx;
                    hitAnySurface = true;
                }
                else if (TryResolveSupportingSurfaceY(fallbackTargetPos.x, fallbackTargetPos.z, fallbackTargetPos.y + 0.85f, out float surfY))
                {
                    hitPt = new Vector3(fallbackTargetPos.x, surfY, fallbackTargetPos.z);
                    float yL = SampleTerrainOrSoilY(hitPt.x - 0.35f, hitPt.z, surfY);
                    float yR = SampleTerrainOrSoilY(hitPt.x + 0.35f, hitPt.z, surfY);
                    float yB = SampleTerrainOrSoilY(hitPt.x, hitPt.z - 0.35f, surfY);
                    float yF = SampleTerrainOrSoilY(hitPt.x, hitPt.z + 0.35f, surfY);
                    outSurfaceNormal = Vector3.Cross(
                        new Vector3(0f, yF - yB, 0.70f),
                        new Vector3(0.70f, yR - yL, 0f)).normalized;
                    if (outSurfaceNormal.y < 0f) outSurfaceNormal = -outSurfaceNormal;
                    hitAnySurface = true;
                }
            }

            if (!hitAnySurface)
            {
                float yawRadAir = manualYawDeg * Mathf.Deg2Rad;
                outRot = Quaternion.Euler(manualTiltDeg, manualYawDeg, 0f);
                outPos = fallbackTargetPos + Vector3.up * (boardSize.y * 0.5f);
                statusHint = "❌ Havada sabit nokta yok — yüzeye, merteğe veya zemine tutun ([Ctrl] Hizala).";
                return false;
            }

            if (directHitIdx >= 0 && directHitIdx < _pieceCount)
            {
                if (UniversalCollisionAndSupportSolver.IsBoxShape(in _pieces[directHitIdx]))
                {
                    Vector3 bPos = ToUnityVec3(_pieces[directHitIdx].Position);
                    Quaternion bRot = ToUnityQuat(_pieces[directHitIdx].Rotation);
                    Vector3 bHe = _pieceHalfExtents[directHitIdx];
                    Vector3 locHit = Quaternion.Inverse(bRot) * (hitPt - bPos);
                    Vector3 locNrm = Quaternion.Inverse(bRot) * outSurfaceNormal;
                    if (Mathf.Abs(locNrm.y) >= Mathf.Abs(locNrm.x) && Mathf.Abs(locNrm.y) >= Mathf.Abs(locNrm.z))
                    {
                        locHit.y = (locNrm.y >= 0f ? 1f : -1f) * bHe.y;
                        outSurfaceNormal = bRot * (locNrm.y >= 0f ? Vector3.up : Vector3.down);
                    }
                    else if (Mathf.Abs(locNrm.x) >= Mathf.Abs(locNrm.z))
                    {
                        locHit.x = (locNrm.x >= 0f ? 1f : -1f) * bHe.x;
                        outSurfaceNormal = bRot * (locNrm.x >= 0f ? Vector3.right : Vector3.left);
                    }
                    else
                    {
                        locHit.z = (locNrm.z >= 0f ? 1f : -1f) * bHe.z;
                        outSurfaceNormal = bRot * (locNrm.z >= 0f ? Vector3.forward : Vector3.back);
                    }
                    locHit = new Vector3(
                        Mathf.Clamp(locHit.x, -bHe.x, bHe.x),
                        Mathf.Clamp(locHit.y, -bHe.y, bHe.y),
                        Mathf.Clamp(locHit.z, -bHe.z, bHe.z));
                    hitPt = bPos + bRot * locHit;
                }
                else
                {
                    Vector3 cPos = ToUnityVec3(_pieces[directHitIdx].Position);
                    Vector3 cAxis = (ToUnityQuat(_pieces[directHitIdx].Rotation) * Vector3.up).normalized;
                    float halfL = _pieces[directHitIdx].LengthM * 0.5f;
                    Vector3 closest = cPos + cAxis * Mathf.Clamp(Vector3.Dot(hitPt - cPos, cAxis), -halfL, halfL);
                    Vector3 radial = outSurfaceNormal - cAxis * Vector3.Dot(outSurfaceNormal, cAxis);
                    if (radial.sqrMagnitude < 1e-4f) radial = (hitPt - closest) - cAxis * Vector3.Dot(hitPt - closest, cAxis);
                    if (radial.sqrMagnitude >= 1e-4f)
                    {
                        outSurfaceNormal = radial.normalized;
                        if (outSurfaceNormal.y < 0f && Mathf.Abs(cAxis.y) < 0.85f) outSurfaceNormal = -outSurfaceNormal;
                        hitPt = closest + outSurfaceNormal * Mathf.Max(0.04f, _pieces[directHitIdx].DiameterM * 0.5f);
                    }
                }
            }

            // Serbest Mod: Yüzey normaline (teğet) hizala ama ZORLAMA YAPMADAN oyuncunun [R] 15°/5° ve [Shift+R] eğim açısını serbest bırak!
            float yr = manualYawDeg * Mathf.Deg2Rad;
            Vector3 desiredFwd = new Vector3(Mathf.Sin(yr), 0f, Mathf.Cos(yr));
            Vector3 projFwd = desiredFwd - outSurfaceNormal * Vector3.Dot(desiredFwd, outSurfaceNormal);
            if (projFwd.sqrMagnitude < 1e-4f)
            {
                Vector3 upRef = Mathf.Abs(outSurfaceNormal.y) < 0.90f ? Vector3.up : Vector3.right;
                projFwd = Vector3.Cross(outSurfaceNormal, upRef);
                projFwd = Quaternion.AngleAxis(manualYawDeg, outSurfaceNormal) * projFwd;
            }
            projFwd.Normalize();

            Quaternion baseTangentRot = Quaternion.LookRotation(projFwd, outSurfaceNormal);
            outRot = Mathf.Abs(manualTiltDeg) > 0.25f
                ? baseTangentRot * Quaternion.Euler(manualTiltDeg, 0f, 0f)
                : baseTangentRot;

            Vector3 rAxis = outRot * Vector3.right;
            Vector3 uAxis = outRot * Vector3.up;
            Vector3 fAxis = outRot * Vector3.forward;
            float halfExtentAlongNormal =
                Mathf.Abs(Vector3.Dot(rAxis, outSurfaceNormal)) * (boardSize.x * 0.5f) +
                Mathf.Abs(Vector3.Dot(uAxis, outSurfaceNormal)) * (boardSize.y * 0.5f) +
                Mathf.Abs(Vector3.Dot(fAxis, outSurfaceNormal)) * (boardSize.z * 0.5f);

            outPos = hitPt + outSurfaceNormal * (halfExtentAlongNormal + 0.002f);

            // Egik cati mertegine veya egik zemine degiyorsa RoofSheathing rolunu siniflandir
            if (!isThatchRoof && outSurfaceNormal.y < 0.94f && outSurfaceNormal.y >= 0.30f)
            {
                outKind = RigidTimberPieceKind.RoofSheathing;
            }

            statusHint = isThatchRoof
                ? $"🌿 Serbest Saz ([R] 15°: {manualYawDeg:0}° | [Ctrl] Hizala)"
                : $"🪵 Serbest Kalas ([R] 15°: {manualYawDeg:0}° | [Shift+R] Eğim: {manualTiltDeg:0}° | [Ctrl] Hizala)";
            return true;
        }

        private float SampleTerrainOrSoilY(float wx, float wz, float refY)
        {
            return TryResolveSupportingSurfaceY(wx, wz, refY + 0.65f, out float y) ? y : refY;
        }

        private bool TryIntersectNearestRafterRoofPlaneFree(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            float boardLenM,
            out int outRafterIdx,
            out Vector3 outPlaneHit,
            out Vector3 outRoofNormal,
            out float outDist)
        {
            outRafterIdx = -1;
            outPlaneHit = Vector3.zero;
            outRoofNormal = Vector3.up;
            outDist = maxDist;

            float bestDist = MathF.Min(maxDist, 8.2f);
            float halfSupportReach = boardLenM * 0.5f + 0.25f;

            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            int loopCount = _pieceCount;
            if (useSpatial)
            {
                Vector3 rayEnd = rayOrigin + rayDir * bestDist;
                float minX = Mathf.Min(rayOrigin.x, rayEnd.x) - 4.0f;
                float maxX = Mathf.Max(rayOrigin.x, rayEnd.x) + 4.0f;
                float minZ = Mathf.Min(rayOrigin.z, rayEnd.z) - 4.0f;
                float maxZ = Mathf.Max(rayOrigin.z, rayEnd.z) + 4.0f;
                loopCount = SpatialIndex.QueryAabbXZ(minX, minZ, maxX, maxZ, _plankAuxSpatialScratch, _spatialVisitStampScratch, ref _spatialVisitStampCounter);
            }

            for (int q = 0; q < loopCount; q++)
            {
                int i = useSpatial ? _plankAuxSpatialScratch[q] : q;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[i].Kind != RigidTimberPieceKind.Rafter || _pieceHalfExtents[i].x > 0.35f) continue;

                Vector3 rAxis = (ToUnityQuat(_pieces[i].Rotation) * Vector3.up).normalized;
                if (rAxis.y < 0f) rAxis = -rAxis;
                Vector3 upHoriz = new Vector3(rAxis.x, 0f, rAxis.z);
                if (upHoriz.sqrMagnitude < 1e-4f || rAxis.y < 0.08f) continue;
                upHoriz.Normalize();

                Vector3 ridgeAxis = Vector3.Cross(Vector3.up, upHoriz).normalized;
                Vector3 roofNormal = Vector3.Cross(rAxis, ridgeAxis).normalized;
                if (roofNormal.y < 0f) roofNormal = -roofNormal;

                float denom = Vector3.Dot(rayDir, roofNormal);
                if (Mathf.Abs(denom) < 0.06f) continue;

                Vector3 rCenter = ToUnityVec3(_pieces[i].Position);
                float rRad = Mathf.Max(0.05f, _pieces[i].DiameterM * 0.5f);
                Vector3 planePt = rCenter + roofNormal * rRad;

                float tHit = Vector3.Dot(planePt - rayOrigin, roofNormal) / denom;
                if (tHit < 0.25f || tHit >= bestDist - 0.02f) continue;

                Vector3 hit = rayOrigin + rayDir * tHit;
                float slopeOff = Vector3.Dot(hit - rCenter, rAxis);
                if (Mathf.Abs(slopeOff) > _pieces[i].LengthM * 0.5f + 0.25f) continue;

                float latOff = Mathf.Abs(Vector3.Dot(hit - rCenter, ridgeAxis));
                if (latOff > halfSupportReach) continue;

                bestDist = tHit;
                outRafterIdx = i;
                outPlaneHit = hit;
                outRoofNormal = roofNormal;
                outDist = tHit;
            }

            return outRafterIdx >= 0;
        }

        private bool TryIntersectNearestBeamDeckPlaneFree(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            float boardLenM,
            out int outBeamIdx,
            out Vector3 outPlaneHit,
            out float outDist)
        {
            outBeamIdx = -1;
            outPlaneHit = Vector3.zero;
            outDist = maxDist;
            if (Mathf.Abs(rayDir.y) < 0.08f) return false;

            float bestDist = MathF.Min(maxDist, 8.2f);
            float halfReach = boardLenM * 0.5f + 0.20f;

            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            int loopCount = _pieceCount;
            if (useSpatial)
            {
                Vector3 rayEnd = rayOrigin + rayDir * bestDist;
                float minX = Mathf.Min(rayOrigin.x, rayEnd.x) - 4.0f;
                float maxX = Mathf.Max(rayOrigin.x, rayEnd.x) + 4.0f;
                float minZ = Mathf.Min(rayOrigin.z, rayEnd.z) - 4.0f;
                float maxZ = Mathf.Max(rayOrigin.z, rayEnd.z) + 4.0f;
                loopCount = SpatialIndex.QueryAabbXZ(minX, minZ, maxX, maxZ, _plankAuxSpatialScratch, _spatialVisitStampScratch, ref _spatialVisitStampCounter);
            }

            for (int q = 0; q < loopCount; q++)
            {
                int i = useSpatial ? _plankAuxSpatialScratch[q] : q;
                if ((uint)i >= (uint)_pieceCount || !IsValidBeamOrTopWallLogSupport(i, acceptRidgeBeam: false)) continue;
                Vector3 bAxis = (ToUnityQuat(_pieces[i].Rotation) * Vector3.up).normalized;
                if (Mathf.Abs(bAxis.y) >= 0.25f) continue;
                bAxis.y = 0f;
                if (bAxis.sqrMagnitude < 1e-4f) bAxis = Vector3.right;
                bAxis.Normalize();

                Vector3 bCenter = ToUnityVec3(_pieces[i].Position);
                float topY = bCenter.y + _pieces[i].DiameterM * 0.5f;
                float tHit = (topY - rayOrigin.y) / rayDir.y;
                if (tHit < 0.25f || tHit >= bestDist - 0.02f) continue;

                Vector3 hit = rayOrigin + rayDir * tHit;
                if (Mathf.Abs(Vector3.Dot(hit - bCenter, bAxis)) > _pieces[i].LengthM * 0.5f + 0.25f) continue;
                Vector3 bPerp = new Vector3(-bAxis.z, 0f, bAxis.x);
                if (Mathf.Abs(Vector3.Dot(hit - bCenter, bPerp)) > halfReach) continue;

                bestDist = tHit;
                outBeamIdx = i;
                outPlaneHit = hit;
                outDist = tHit;
            }
            return outBeamIdx >= 0;
        }

        private bool TryFindNearestSupportSurfaceNear(
            Vector3 probePos,
            Vector3 rayOrigin,
            out int outPieceIdx,
            out Vector3 outHitPt,
            out Vector3 outNormal)
        {
            outPieceIdx = -1;
            outHitPt = probePos;
            outNormal = Vector3.up;
            float bestDistSq = 1.05f * 1.05f;

            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            int loopCount = _pieceCount;
            if (useSpatial)
            {
                loopCount = SpatialIndex.QueryAabbXZ(
                    probePos.x - 4.0f, probePos.z - 4.0f,
                    probePos.x + 4.0f, probePos.z + 4.0f,
                    _plankAuxSpatialScratch, _spatialVisitStampScratch, ref _spatialVisitStampCounter);
            }

            for (int q = 0; q < loopCount; q++)
            {
                int i = useSpatial ? _plankAuxSpatialScratch[q] : q;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                Vector3 p = ToUnityVec3(_pieces[i].Position);
                float maxR = Mathf.Max(_pieces[i].LengthM * 0.5f, _pieceHalfExtents[i].magnitude) + 1.15f;
                if ((p - probePos).sqrMagnitude > maxR * maxR) continue;

                if (UniversalCollisionAndSupportSolver.IsBoxShape(in _pieces[i]))
                {
                    Quaternion rot = ToUnityQuat(_pieces[i].Rotation);
                    Vector3 he = _pieceHalfExtents[i];
                    Vector3 loc = Quaternion.Inverse(rot) * (probePos - p);
                    Vector3 cl = new Vector3(Mathf.Clamp(loc.x, -he.x, he.x), Mathf.Clamp(loc.y, -he.y, he.y), Mathf.Clamp(loc.z, -he.z, he.z));
                    Vector3 surf = p + rot * cl;
                    float dSq = (surf - probePos).sqrMagnitude;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        outPieceIdx = i;
                        outHitPt = surf;
                        Vector3 toCam = (rayOrigin - surf);
                        Vector3 n = rot * Vector3.up;
                        if (Vector3.Dot(n, toCam) < 0f) n = -n;
                        outNormal = n;
                    }
                }
                else
                {
                    Vector3 cAx = (ToUnityQuat(_pieces[i].Rotation) * Vector3.up).normalized;
                    float halfL = _pieces[i].LengthM * 0.5f;
                    Vector3 closest = p + cAx * Mathf.Clamp(Vector3.Dot(probePos - p, cAx), -halfL, halfL);
                    Vector3 toCam = rayOrigin - closest;
                    Vector3 radial = toCam - cAx * Vector3.Dot(toCam, cAx);
                    if (radial.sqrMagnitude < 1e-4f) radial = Vector3.up;
                    radial.Normalize();
                    Vector3 surf = closest + radial * Mathf.Max(0.05f, _pieces[i].DiameterM * 0.5f);
                    float dSq = (surf - probePos).sqrMagnitude;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        outPieceIdx = i;
                        outHitPt = surf;
                        outNormal = radial;
                    }
                }
            }
            return outPieceIdx >= 0;
        }

        /// <summary>
        /// Verilen dunya koordinatinin gercekten kalas yuzeyi icinde oldugunu ve hemen arkasinda
        /// katı bir destek (kutuk/kalas/direk/voksel) bulundugunu dogrular (0 B GC).
        /// Havaya veya kenar disina tasan noktaları reddeder.
        /// </summary>
        public bool TryValidateAndProjectNailPointOnPlank(
            Vector3 candidateWorld,
            Vector3 plankPos,
            Quaternion plankRot,
            Vector3 halfExtents,
            Vector3 viewerWorldPos,
            bool clampToPlankBounds,
            out SupportContactPoint outPin,
            out SubstrateMaterialClass outSubMat,
            ReadOnlySpan<int> candidateIndices = default,
            bool useCandidateIndices = false)
        {
            outPin = default;
            outSubMat = SubstrateMaterialClass.Wood;

            Vector3 plankUp = plankRot * Vector3.up;
            Vector3 loc = Quaternion.Inverse(plankRot) * (candidateWorld - plankPos);
            float viewerSign = Vector3.Dot(viewerWorldPos - plankPos, plankUp) >= -0.05f ? 1f : -1f;

            if (!clampToPlankBounds &&
                (Mathf.Abs(loc.x) > halfExtents.x + 0.006f || Mathf.Abs(loc.z) > halfExtents.z + 0.006f))
            {
                outPin = new SupportContactPoint
                {
                    WorldPos = ToSysVec3(plankPos + plankRot * new Vector3(loc.x, viewerSign * halfExtents.y, loc.z)),
                    Normal = ToSysVec3(viewerSign * plankUp),
                    SupportIndex = -1,
                    PenetrationDepth = 0f
                };
                return false;
            }

            float maxLocX = Mathf.Max(0.012f, halfExtents.x - 0.018f);
            float maxLocZ = Mathf.Max(0.020f, halfExtents.z - 0.022f);
            float cx = Mathf.Clamp(loc.x, -maxLocX, maxLocX);
            float cz = Mathf.Clamp(loc.z, -maxLocZ, maxLocZ);

            // Once oyuncuya donuk yuzun arkasini, orada yoksa diger yuzun arkasini (or. tavan/mertek altindan) kontrol et
            for (int sidePass = 0; sidePass < 2; sidePass++)
            {
                float faceSign = sidePass == 0 ? viewerSign : -viewerSign;
                Vector3 outwardNormal = faceSign * plankUp;
                Vector3 headWorld = plankPos + plankRot * new Vector3(cx, faceSign * halfExtents.y, cz);
                Vector3 shankProbe = plankPos + plankRot * new Vector3(cx, -faceSign * (halfExtents.y + 0.024f), cz);

                int bestPieceIdx = -1;
                bool bestAnchored = false;
                SubstrateMaterialClass bestSub = SubstrateMaterialClass.Wood;

                ReadOnlySpan<int> iterSpan = candidateIndices;
                bool iterSpatial = useCandidateIndices;
                if (!iterSpatial && SpatialIndex.IndexedPieceCount > 0)
                {
                    int auxCnt = SpatialIndex.QueryAabbXZ(
                        shankProbe.x - 4.0f, shankProbe.z - 4.0f,
                        shankProbe.x + 4.0f, shankProbe.z + 4.0f,
                        _plankAuxSpatialScratch, _spatialVisitStampScratch, ref _spatialVisitStampCounter);
                    iterSpan = _plankAuxSpatialScratch.AsSpan(0, auxCnt);
                    iterSpatial = true;
                }

                int loopLimit = iterSpatial ? iterSpan.Length : _pieceCount;
                for (int q = 0; q < loopLimit; q++)
                {
                    int i = iterSpatial ? iterSpan[q] : q;
                    if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;
                    ref readonly RigidStructurePiece other = ref _pieces[i];
                    if (other.State == RigidTimberState.DynamicActive) continue;

                    float maxR = Mathf.Max(other.LengthM * 0.5f, _pieceHalfExtents[i].magnitude) + 0.12f;
                    if ((ToUnityVec3(other.Position) - shankProbe).sqrMagnitude > maxR * maxR) continue;

                    if (UniversalCollisionAndSupportSolver.IsBoxShape(in other))
                    {
                        Vector3 oPos = ToUnityVec3(other.Position);
                        Quaternion oRot = ToUnityQuat(other.Rotation);
                        Vector3 oUp = oRot * Vector3.up;
                        Vector3 oHe = _pieceHalfExtents[i];
                        if (Mathf.Abs(Vector3.Dot(plankUp, oUp)) > 0.85f &&
                            Mathf.Abs(Vector3.Dot(plankPos - oPos, plankUp)) < (halfExtents.y + oHe.y) * 0.50f)
                        {
                            continue;
                        }
                    }

                    if (!IsWorldPointTouchingPiece(shankProbe, in other, i, toleranceM: 0.026f)) continue;

                    bool isAnch = other.State == RigidTimberState.StaticAnchored;
                    if (bestPieceIdx < 0 || (!bestAnchored && isAnch))
                    {
                        bestPieceIdx = i;
                        bestAnchored = isAnch;
                        bestSub = ClassifyVoxelOrPieceMaterial(_pieceMaterialIds[i], other.Kind);
                    }
                }

                if (bestPieceIdx >= 0)
                {
                    outPin = new SupportContactPoint
                    {
                        WorldPos = ToSysVec3(headWorld),
                        Normal = ToSysVec3(outwardNormal),
                        SupportIndex = bestPieceIdx,
                        PenetrationDepth = 0.010f
                    };
                    outSubMat = bestSub;
                    return true;
                }

                if (_soilSampler.WorldChunks != null)
                {
                    Vector3 faceExit = plankPos + plankRot * new Vector3(cx, -faceSign * halfExtents.y, cz);
                    if (_soilSampler.TrySampleSolidMaterialAt(shankProbe.x, shankProbe.y - 0.01f, shankProbe.z, out byte vMat) ||
                        (_soilSampler.TrySampleGroundSurfaceY(faceExit.x, faceExit.z, faceExit.y + 0.15f, out float gy, out vMat) &&
                         Mathf.Abs(faceExit.y - gy) <= 0.055f))
                    {
                        outPin = new SupportContactPoint
                        {
                            WorldPos = ToSysVec3(headWorld),
                            Normal = ToSysVec3(outwardNormal),
                            SupportIndex = -1,
                            PenetrationDepth = 0.008f
                        };
                        outSubMat = ClassifyVoxelOrPieceMaterial(vMat);
                        return true;
                    }
                }
            }

            outPin = new SupportContactPoint
            {
                WorldPos = ToSysVec3(plankPos + plankRot * new Vector3(cx, viewerSign * halfExtents.y, cz)),
                Normal = ToSysVec3(viewerSign * plankUp),
                SupportIndex = -1,
                PenetrationDepth = 0f
            };
            return false;
        }

        private int CollectPlankAllContactsAndSubstrates(
            Vector3 plankPos,
            Quaternion plankRot,
            Vector3 halfExtents,
            Vector3 viewerWorldPos,
            out ContactManifold4 outTopSupports,
            out ContactManifold4 outAllTouchContacts,
            out SubstrateMaterialClass dominantSubstrateMat)
        {
            outTopSupports = default;
            outAllTouchContacts = default;
            dominantSubstrateMat = SubstrateMaterialClass.Wood;

            // 1) Destekleyici ust temaslar (yercekimi CoM / Coulomb egim hesabi)
            float searchR = halfExtents.magnitude + 0.25f;
            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            ReadOnlySpan<int> candSpan = default;
            if (useSpatial)
            {
                float qR = searchR + 4.5f;
                int candCnt = SpatialIndex.QueryAabbXZ(
                    plankPos.x - qR, plankPos.z - qR,
                    plankPos.x + qR, plankPos.z + qR,
                    _plankContactsSpatialScratch, _spatialVisitStampScratch, ref _spatialVisitStampCounter);
                candSpan = _plankContactsSpatialScratch.AsSpan(0, candCnt);
            }

            var pieceObb = OrientedBox3D.FromPositionRotationHalfExtents(
                ToSysVec3(plankPos), ToSysQuat(plankRot), ToSysVec3(halfExtents));
            if (useSpatial)
            {
                UniversalCollisionAndSupportSolver.CollectObbSupportContacts(
                    in pieceObb, _pieces.AsSpan(0, _pieceCount), candSpan, -1, _soilSampler, out outTopSupports, contactSkinMeters: 0.055f);
            }
            else
            {
                UniversalCollisionAndSupportSolver.CollectObbSupportContacts(
                    in pieceObb, _pieces.AsSpan(0, _pieceCount), -1, _soilSampler, out outTopSupports, contactSkinMeters: 0.055f);
            }

            // 2) Yuzey temas siniflandirmasi + aday civi noktalarini topla (her biri katı arka-yuzey testinden gecer -> 0 havada civi!)
            var expandedObb = new OrientedBox3D(
                pieceObb.Center, pieceObb.AxisX, pieceObb.AxisY, pieceObb.AxisZ,
                pieceObb.HalfExtents + new SysVec3(0.055f, 0.055f, 0.055f));

            bool sawStone = false;
            bool sawMetal = false;
            bool sawThatch = false;
            bool sawEarth = false;

            Span<SupportContactPoint> candPins = stackalloc SupportContactPoint[16];
            int candCount = 0;

            static void TryPushCandidatePin(Span<SupportContactPoint> dst, ref int cnt, in SupportContactPoint pin)
            {
                if (cnt >= dst.Length) return;
                for (int k = 0; k < cnt; k++)
                {
                    if (SysVec3.DistanceSquared(dst[k].WorldPos, pin.WorldPos) < 0.052f * 0.052f)
                        return;
                }
                dst[cnt++] = pin;
            }

            int contactLoopCount = useSpatial ? candSpan.Length : _pieceCount;
            for (int q = 0; q < contactLoopCount; q++)
            {
                int i = useSpatial ? candSpan[q] : q;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;
                ref readonly RigidStructurePiece other = ref _pieces[i];
                if (other.State == RigidTimberState.DynamicActive) continue;

                float rOther = Mathf.Max(other.LengthM * 0.5f, _pieceHalfExtents[i].magnitude) + searchR;
                if ((ToUnityVec3(other.Position) - plankPos).sqrMagnitude > rOther * rOther) continue;

                bool hit;
                float pen;
                SysVec3 nBtoA;
                SysVec3 cpt;
                if (UniversalCollisionAndSupportSolver.IsBoxShape(in other))
                {
                    Vector3 he = _pieceHalfExtents[i];
                    var otherObb = OrientedBox3D.FromPositionRotationHalfExtents(other.Position, other.Rotation, ToSysVec3(he));
                    hit = UniversalCollisionAndSupportSolver.TryTestObbVsObb(in expandedObb, in otherObb, out pen, out nBtoA, out cpt);
                }
                else
                {
                    var cyl = FiniteCylinder3D.FromPiece(in other);
                    hit = UniversalCollisionAndSupportSolver.TryTestObbVsCylinder(in expandedObb, in cyl, out pen, out nBtoA, out cpt);
                }

                if (!hit) continue;

                SubstrateMaterialClass sMat = ClassifyVoxelOrPieceMaterial(_pieceMaterialIds[i], other.Kind);
                if (sMat == SubstrateMaterialClass.StoneOrBrick) sawStone = true;
                else if (sMat == SubstrateMaterialClass.Metal) sawMetal = true;
                else if (sMat == SubstrateMaterialClass.ThatchOrWattle) sawThatch = true;
                else if (sMat == SubstrateMaterialClass.EarthOrClay) sawEarth = true;

                if (TryValidateAndProjectNailPointOnPlank(
                        ToUnityVec3(cpt), plankPos, plankRot, halfExtents, viewerWorldPos,
                        clampToPlankBounds: true, out SupportContactPoint validCpt, out SubstrateMaterialClass cptMat,
                        candSpan, useSpatial))
                {
                    TryPushCandidatePin(candPins, ref candCount, in validCpt);
                    if (cptMat == SubstrateMaterialClass.StoneOrBrick) sawStone = true;
                }
            }

            // 9x3 deterministik yerel izgaradan tum gercek arka destek noktalarini tara (uc bindirmeleri dahil!)
            ReadOnlySpan<float> zFracs = stackalloc float[] { -0.91f, -0.78f, -0.55f, -0.28f, 0f, 0.28f, 0.55f, 0.78f, 0.91f };
            ReadOnlySpan<float> xFracs = stackalloc float[] { -0.60f, 0f, 0.60f };
            for (int zi = 0; zi < zFracs.Length && candCount < candPins.Length; zi++)
            {
                for (int xi = 0; xi < xFracs.Length && candCount < candPins.Length; xi++)
                {
                    Vector3 probeWorld = plankPos + plankRot * new Vector3(
                        xFracs[xi] * halfExtents.x,
                        0f,
                        zFracs[zi] * halfExtents.z);
                    if (TryValidateAndProjectNailPointOnPlank(
                            probeWorld, plankPos, plankRot, halfExtents, viewerWorldPos,
                            clampToPlankBounds: true, out SupportContactPoint gridPin, out SubstrateMaterialClass gMat,
                            candSpan, useSpatial))
                    {
                        TryPushCandidatePin(candPins, ref candCount, in gridPin);
                        if (gMat == SubstrateMaterialClass.StoneOrBrick) sawStone = true;
                        else if (gMat == SubstrateMaterialClass.Metal) sawMetal = true;
                        else if (gMat == SubstrateMaterialClass.ThatchOrWattle) sawThatch = true;
                        else if (gMat == SubstrateMaterialClass.EarthOrClay) sawEarth = true;
                    }
                }
            }

            // En fazla 4 gecerli noktayi en yuksek yayilim (spread) verecek sekilde sec -> maksimum moment kararliligi + 0 havada civi!
            if (candCount <= 4)
            {
                for (int c = 0; c < candCount; c++)
                {
                    outAllTouchContacts.AddOrReplace(candPins[c]);
                }
            }
            else
            {
                Span<bool> picked = stackalloc bool[16];
                Span<int> chosenIndices = stackalloc int[4];
                int chosenCnt = 0;

                // 1. nokta: en dusuk Z (en uctan basla)
                int firstIdx = 0;
                Vector3 invPos0 = Quaternion.Inverse(plankRot) * (ToUnityVec3(candPins[0].WorldPos) - plankPos);
                float bestZ = invPos0.z;
                for (int c = 1; c < candCount; c++)
                {
                    Vector3 inv = Quaternion.Inverse(plankRot) * (ToUnityVec3(candPins[c].WorldPos) - plankPos);
                    if (inv.z < bestZ) { bestZ = inv.z; firstIdx = c; }
                }
                picked[firstIdx] = true;
                chosenIndices[chosenCnt++] = firstIdx;

                // 2..4. noktalar: secili kume ile minimum mesafesi en buyuk olani sec (greedy farthest-point)
                while (chosenCnt < 4)
                {
                    int nextBest = -1;
                    float bestMinDistSq = -1f;
                    for (int c = 0; c < candCount; c++)
                    {
                        if (picked[c]) continue;
                        float minDistSq = float.MaxValue;
                        for (int k = 0; k < chosenCnt; k++)
                        {
                            float d2 = SysVec3.DistanceSquared(candPins[c].WorldPos, candPins[chosenIndices[k]].WorldPos);
                            if (d2 < minDistSq) minDistSq = d2;
                        }
                        if (minDistSq > bestMinDistSq)
                        {
                            bestMinDistSq = minDistSq;
                            nextBest = c;
                        }
                    }
                    if (nextBest < 0) break;
                    picked[nextBest] = true;
                    chosenIndices[chosenCnt++] = nextBest;
                }

                for (int k = 0; k < chosenCnt; k++)
                {
                    outAllTouchContacts.AddOrReplace(candPins[chosenIndices[k]]);
                }
            }

            // En sert temas yuzeyi tasiyici kurali belirler (tas ustune ahşap civi cakamazsin!)
            if (sawStone) dominantSubstrateMat = SubstrateMaterialClass.StoneOrBrick;
            else if (sawMetal) dominantSubstrateMat = SubstrateMaterialClass.Metal;
            else if (sawEarth && outAllTouchContacts.Count <= outTopSupports.Count) dominantSubstrateMat = SubstrateMaterialClass.EarthOrClay;
            else if (sawThatch) dominantSubstrateMat = SubstrateMaterialClass.ThatchOrWattle;
            else dominantSubstrateMat = SubstrateMaterialClass.Wood;

            return outAllTouchContacts.Count;
        }

        private bool IsWorldPointTouchingPiece(Vector3 worldPt, in RigidStructurePiece other, int otherIdx, float toleranceM)
        {
            if (UniversalCollisionAndSupportSolver.IsBoxShape(in other))
            {
                Vector3 oPos = ToUnityVec3(other.Position);
                Quaternion oRot = ToUnityQuat(other.Rotation);
                Vector3 oHe = _pieceHalfExtents[otherIdx];
                Vector3 loc = Quaternion.Inverse(oRot) * (worldPt - oPos);
                return Mathf.Abs(loc.x) <= oHe.x + toleranceM &&
                       Mathf.Abs(loc.y) <= oHe.y + toleranceM &&
                       Mathf.Abs(loc.z) <= oHe.z + toleranceM;
            }
            else
            {
                Vector3 cPos = ToUnityVec3(other.Position);
                Vector3 cAx = (ToUnityQuat(other.Rotation) * Vector3.up).normalized;
                float halfL = other.LengthM * 0.5f;
                float proj = Vector3.Dot(worldPt - cPos, cAx);
                if (Mathf.Abs(proj) > halfL + toleranceM) return false;
                Vector3 closest = cPos + cAx * Mathf.Clamp(proj, -halfL, halfL);
                float rad = Mathf.Max(0.04f, other.DiameterM * 0.5f) + toleranceM;
                return (worldPt - closest).sqrMagnitude <= rad * rad;
            }
        }

        private static byte ResolveFastenerPrimaryMaterialId(FastenerKind fastener) => fastener switch
        {
            FastenerKind.WroughtIronNail => MaterialIdCatalog.Steel,
            FastenerKind.PlantFiberLashing => MaterialIdCatalog.StrawChinkingBundle,
            FastenerKind.WetMortar => MaterialIdCatalog.LimeWashPlaster,
            _ => MaterialIdCatalog.OakWood
        };

        private void RecordFastenerPinOnPiece(
            int pieceIdx,
            Vector3 worldHeadPos,
            Vector3 worldNormal,
            FastenerKind fastener,
            bool sunk)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return;
            Vector3 pPos = ToUnityVec3(_pieces[pieceIdx].Position);
            Quaternion invRot = Quaternion.Inverse(ToUnityQuat(_pieces[pieceIdx].Rotation));
            Vector3 nrm = worldNormal.sqrMagnitude > 1e-4f ? worldNormal.normalized : Vector3.up;
            _pieceFastenerPins[pieceIdx].Add(new PieceFastenerPinRecord
            {
                LocalHeadPos = invRot * (worldHeadPos - pPos),
                LocalNormal = invRot * nrm,
                FastenerKindByte = (byte)fastener,
                MaterialId = ResolveFastenerPrimaryMaterialId(fastener),
                SunkFlag = (byte)(sunk ? 1 : 0)
            });
        }

        private GameObject SpawnSingleFastenerPinVisual(
            GameObject parentGo,
            Vector3 worldPos,
            Vector3 worldNormal,
            FastenerKind fastener,
            Material? sharedVoxelMat)
        {
            GameObject pinGo = new GameObject($"FastenerPin_{fastener}");
            pinGo.transform.position = worldPos + worldNormal * WorldTargetDualHandIkSequencer.DefaultInitialProtrusionMeters;
            pinGo.transform.rotation = Quaternion.FromToRotation(Vector3.up, worldNormal);
            pinGo.transform.SetParent(parentGo.transform, worldPositionStays: true);

            _joineryHardwareScratch.Clear();
            EmitFastenerPinPinLocalTriangles(fastener, ResolveFastenerPrimaryMaterialId(fastener), _joineryHardwareScratch);

            Mesh mesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_joineryHardwareScratch, $"FastenerPin_{fastener}");
            pinGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = pinGo.AddComponent<MeshRenderer>();
            if (sharedVoxelMat != null) mr.sharedMaterial = sharedVoxelMat;
            return pinGo;
        }

        private bool ValidateUniversalFasteningGeometry(
            Vector3 plankPos,
            Quaternion plankRot,
            Vector3 halfExtents,
            in ContactManifold4 touchContacts,
            FastenerKind chosenFastener,
            out int validNailCount,
            out bool isCantileverMomentJoint,
            out string failReason)
        {
            validNailCount = 0;
            isCantileverMomentJoint = false;
            failReason = string.Empty;
            if (touchContacts.Count <= 0)
            {
                failReason = "❌ Sabitlemek için en az 1 gerçek destek teması gerekir!";
                return false;
            }

            Quaternion invRot = Quaternion.Inverse(plankRot);
            Vector3 plankUp = plankRot * Vector3.up;
            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            int endGrainRejected = 0;

            for (int i = 0; i < touchContacts.Count; i++)
            {
                SupportContactPoint pt = touchContacts.Get(i);
                Vector3 wp = ToUnityVec3(pt.WorldPos);
                Vector3 loc = invRot * (wp - plankPos);

                if (pt.SupportIndex >= 0 && pt.SupportIndex < _pieceCount)
                {
                    ref readonly RigidStructurePiece other = ref _pieces[pt.SupportIndex];
                    if (UniversalCollisionAndSupportSolver.IsBoxShape(in other))
                    {
                        Vector3 oPos = ToUnityVec3(other.Position);
                        Quaternion oRot = ToUnityQuat(other.Rotation);
                        Vector3 oUp = oRot * Vector3.up;
                        Vector3 oHe = _pieceHalfExtents[pt.SupportIndex];
                        // Yalnızca ayni duzlemdeki kalaslarin alin-alina (uc uca, sifir ust-bindirme) temasini reddet;
                        // L / T dik birlesimlere ve ust uste bindirmeye izin ver!
                        if (Mathf.Abs(Vector3.Dot(plankUp, oUp)) > 0.85f)
                        {
                            float verticalCenterDiff = Mathf.Abs(Vector3.Dot(plankPos - oPos, plankUp));
                            if (verticalCenterDiff < (halfExtents.y + oHe.y) * 0.50f)
                            {
                                endGrainRejected++;
                                continue;
                            }
                        }
                    }
                }

                validNailCount++;
                if (loc.z < minZ) minZ = loc.z;
                if (loc.z > maxZ) maxZ = loc.z;
                if (loc.x < minX) minX = loc.x;
                if (loc.x > maxX) maxX = loc.x;
            }

            if (validNailCount == 0)
            {
                failReason = endGrainRejected > 0
                    ? "⛔ Havada alın-alına (uç uca) çivilenemez — altta kiriş/direk veya üstte ekleme tahtası gerekir!"
                    : "❌ Geçerli çivi yüzeyi bulunamadı!";
                return false;
            }

            // Gercek fiziksel moment & kapasite hesabi (yapay mesafe yasagi YOK!):
            float halfL = halfExtents.z;
            float leftCantilever = Mathf.Max(0f, halfL + minZ);
            float rightCantilever = Mathf.Max(0f, halfL - maxZ);
            float maxCantilever = Mathf.Max(leftCantilever, rightCantilever);
            float supportSpanZ = maxZ - minZ;
            float supportSpanX = maxX - minX;
            float spreadTotal = Mathf.Sqrt(supportSpanZ * supportSpanZ + supportSpanX * supportSpanX);

            // Tek bir ucundan > 0.70m disari sarkan konsol ise:
            // - Ahsap kavela (pürüzsüz silindir) cekmeye dayanmaz -> en az 2x Demir Civi gerekir!
            // - Tek bir noktaya cakilan tek civi donme eksenidir (menteşe) -> en az 2 aralikli nokta (spread >= 0.055m) gerekir!
            if (maxCantilever > 0.70f && supportSpanZ < 0.40f)
            {
                isCantileverMomentJoint = true;
                if (validNailCount < 2 || spreadTotal < 0.055f)
                {
                    failReason = "⚠️ Tek noktadan konsol durmaz (menteşe gibi döner) — temas alanını genişletip 2+ aralıkli çivi çak!";
                    return false;
                }
                if (chosenFastener == FastenerKind.WoodenPeg)
                {
                    failReason = "⚠️ Tek uçtan konsolu Meşe Kavela tutmaz (çekmeden sıyrılır) — Dövme Demir Çivi gerekir!";
                    return false;
                }
            }

            return true;
        }

        private bool EvaluateAndExecuteUniversalPlankCarpentry(
            int mode,
            Vector3 targetPos,
            float manualYawDeg,
            bool executePlace,
            Material? sharedVoxelMat,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out Vector3 previewPos,
            out Quaternion previewRot,
            out Vector3 previewSize,
            out string statusHint,
            bool isThatchRoof,
            float manualTiltDeg,
            float availablePlankLengthM,
            Vector3 rayOrigin,
            Vector3 rayDir,
            int directHitPieceIdx,
            bool ctrlSnapHeld,
            bool unfastenedOnly,
            FastenerAvailabilityFlags availFasteners,
            HandToolAvailabilityFlags availTools,
            bool isCreativeMode,
            bool freezePhysics,
            FastenerKind preferredFastener,
            float axialOffsetFraction = 0f,
            float lateralOffsetFraction = 0f,
            SupportContactPoint[]? manualPins = null,
            int manualPinCount = 0)
        {
            LastPlacementSlidOrTipped = false;
            LastPlacementGhostBlockedBySat = false;
            _lastPreviewValidPins = default;
            _soilSampler.WorldChunks = worldChunks;
            if (executePlace)
            {
                LastFasteningContactCount = 0;
                LastFasteningUsedKind = FastenerKind.None;
                LastFasteningRequiredTool = HandToolAvailabilityFlags.None;
            }

            float boardWidth = isThatchRoof ? 0.65f : 0.24f;
            float boardThick = isThatchRoof ? 0.09f : 0.045f;
            float boardLen = isThatchRoof
                ? 1.75f
                : Mathf.Clamp(availablePlankLengthM > 0.10f ? availablePlankLengthM : 2.20f, 0.90f, 3.60f);

            previewPos = targetPos;
            previewRot = Quaternion.Euler(0f, manualYawDeg, 0f);
            previewSize = new Vector3(boardWidth, boardThick, boardLen);
            statusHint = string.Empty;

            Vector3 effRayOrigin = rayDir.sqrMagnitude > 1e-6f ? rayOrigin : targetPos + Vector3.up * 2.5f;
            Vector3 effRayDir = rayDir.sqrMagnitude > 1e-6f ? rayDir.normalized : Vector3.down;

            int primarySupportIdx = -1;
            RigidTimberPieceKind targetKind = isThatchRoof ? RigidTimberPieceKind.RoofSheathing : RigidTimberPieceKind.Plank;
            Vector3 surfaceNormal = Vector3.up;
            bool solved = false;

            if (ctrlSnapHeld)
            {
                // [Ctrl] BASILI: Istege bagli akilli kenar/uc/mertek/kiris hizalama yardimi!
                if (directHitPieceIdx >= 0 && directHitPieceIdx < _pieceCount &&
                    _pieceRemoved[directHitPieceIdx] == 0 &&
                    _pieces[directHitPieceIdx].State == RigidTimberState.StaticAnchored &&
                    (_pieces[directHitPieceIdx].Kind == RigidTimberPieceKind.Plank ||
                     _pieces[directHitPieceIdx].Kind == RigidTimberPieceKind.RoofSheathing) &&
                    !(mode == 3 && Mathf.Abs(manualTiltDeg) >= 5f))
                {
                    if (TrySnapOntoDirectPlank(
                            directHitPieceIdx, effRayOrigin, effRayDir, targetPos, previewSize,
                            mode, manualYawDeg, isThatchRoof,
                            out previewPos, out previewRot, out targetKind, out statusHint))
                    {
                        primarySupportIdx = directHitPieceIdx;
                        surfaceNormal = previewRot * Vector3.up;
                        solved = true;
                    }
                    else if (!string.IsNullOrEmpty(statusHint))
                    {
                        LastPlacementGhostBlockedBySat = true;
                        return false;
                    }
                }

                if (!solved && !(mode == 3 && Mathf.Abs(manualTiltDeg) >= 5f))
                {
                    if (TrySnapOntoInclinedRafterRoofPlane(
                            effRayOrigin, effRayDir, previewSize, mode, manualYawDeg, isThatchRoof,
                            out int rafterIdx, out previewPos, out previewRot, out statusHint))
                    {
                        primarySupportIdx = rafterIdx;
                        targetKind = RigidTimberPieceKind.RoofSheathing;
                        surfaceNormal = previewRot * Vector3.up;
                        solved = true;
                    }
                }

                if (!solved && !(mode == 3 && Mathf.Abs(manualTiltDeg) >= 5f))
                {
                    if (TrySnapOntoHorizontalBeamDeck(
                            effRayOrigin, effRayDir, targetPos, previewSize, mode, manualYawDeg, isThatchRoof,
                            out int beamIdx, out previewPos, out previewRot, out statusHint))
                    {
                        primarySupportIdx = beamIdx;
                        targetKind = RigidTimberPieceKind.Plank;
                        surfaceNormal = previewRot * Vector3.up;
                        solved = true;
                    }
                }

                if (!solved && directHitPieceIdx >= 0 && directHitPieceIdx < _pieceCount &&
                    _pieceRemoved[directHitPieceIdx] == 0 &&
                    _pieces[directHitPieceIdx].State == RigidTimberState.StaticAnchored &&
                    (_pieces[directHitPieceIdx].Kind == RigidTimberPieceKind.Post ||
                     _pieces[directHitPieceIdx].Kind == RigidTimberPieceKind.Log) &&
                    Mathf.Abs(effRayDir.y) < 0.72f)
                {
                    if (TrySnapOntoWallFace(
                            directHitPieceIdx, effRayOrigin, targetPos, previewSize, mode, manualYawDeg, isThatchRoof,
                            out previewPos, out previewRot, out statusHint))
                    {
                        primarySupportIdx = directHitPieceIdx;
                        targetKind = RigidTimberPieceKind.Plank;
                        surfaceNormal = previewRot * Vector3.up;
                        solved = true;
                    }
                }
            }

            // VARSAYILAN SERBEST MOD (veya [Ctrl] eslesmesi bulamadiysa): Yuzeye teget, ozgur [R] acili yerlestirme
            if (!solved)
            {
                if (!TrySolveFreeSurfaceTangentPlank(
                        effRayOrigin, effRayDir, targetPos, previewSize, manualYawDeg, manualTiltDeg, isThatchRoof,
                        out previewPos, out previewRot, out surfaceNormal, out targetKind, out int hitSurfIdx, out statusHint))
                {
                    LastPlacementGhostBlockedBySat = true;
                    return false;
                }
                primarySupportIdx = hitSurfIdx;
            }

            // Uctan tutus / tekerlek kaydirma ofseti (-0.94..+0.94 yarim-boy):
            // Oyuncu tahtayi tam 10-15 cm ucundan tutarak baska kalasin/diregin uzerine uzatabilir!
            if (Mathf.Abs(axialOffsetFraction) > 1e-4f || Mathf.Abs(lateralOffsetFraction) > 1e-4f)
            {
                float maxAxialShift = Mathf.Max(0f, boardLen * 0.5f - 0.065f);
                float maxLatShift = Mathf.Max(0f, boardWidth * 0.5f - 0.035f);
                Vector3 plankFwd = previewRot * Vector3.forward;
                Vector3 plankRight = previewRot * Vector3.right;
                previewPos += plankFwd * (Mathf.Clamp(axialOffsetFraction, -0.94f, 0.94f) * maxAxialShift) +
                              plankRight * (Mathf.Clamp(lateralOffsetFraction, -0.85f, 0.85f) * maxLatShift);
            }

            // Evrensel 3B SAT Zero-Clipping itme + red kontrolu (0°..360° her acida gecerli!)
            if (!TryResolveSatOverlapWithPushOut(ref previewPos, previewRot, previewSize * 0.5f, surfaceNormal, out string satFail))
            {
                statusHint = satFail;
                LastPlacementGhostBlockedBySat = true;
                return false;
            }

            // Gerekli temas noktalarini + alt destek cokgenini topla
            int touchCount = CollectPlankAllContactsAndSubstrates(
                previewPos, previewRot, previewSize * 0.5f, effRayOrigin,
                out ContactManifold4 topSupports,
                out ContactManifold4 touchContacts,
                out SubstrateMaterialClass dominantSubMat);

            // Oyuncu manuel civi noktalari sectiyse (fare imleci ile), otomatik noktalarin yerine gecer!
            if (manualPins != null && manualPinCount > 0)
            {
                ContactManifold4 customContacts = default;
                SubstrateMaterialClass manualSub = SubstrateMaterialClass.Wood;
                bool mStone = false, mMetal = false, mThatch = false, mEarth = false;
                int limit = Math.Min(manualPinCount, Math.Min(manualPins.Length, 4));
                for (int m = 0; m < limit; m++)
                {
                    if (TryValidateAndProjectNailPointOnPlank(
                            ToUnityVec3(manualPins[m].WorldPos),
                            previewPos,
                            previewRot,
                            previewSize * 0.5f,
                            effRayOrigin,
                            clampToPlankBounds: true,
                            out SupportContactPoint validManualPin,
                            out SubstrateMaterialClass subCls))
                    {
                        customContacts.AddOrReplace(validManualPin);
                        if (subCls == SubstrateMaterialClass.StoneOrBrick) mStone = true;
                        else if (subCls == SubstrateMaterialClass.Metal) mMetal = true;
                        else if (subCls == SubstrateMaterialClass.ThatchOrWattle) mThatch = true;
                        else if (subCls == SubstrateMaterialClass.EarthOrClay) mEarth = true;
                    }
                }
                if (customContacts.Count > 0)
                {
                    if (mStone) manualSub = SubstrateMaterialClass.StoneOrBrick;
                    else if (mMetal) manualSub = SubstrateMaterialClass.Metal;
                    else if (mEarth) manualSub = SubstrateMaterialClass.EarthOrClay;
                    else if (mThatch) manualSub = SubstrateMaterialClass.ThatchOrWattle;
                    dominantSubMat = manualSub;
                    touchContacts = customContacts;
                    touchCount = customContacts.Count;
                }
                else
                {
                    touchContacts = default;
                    touchCount = 0;
                }
            }

            if (touchCount == 0 && topSupports.Count == 0)
            {
                statusHint = "❌ Havada duramaz / çakılamaz — önce bir yüzeye veya merteğe yasla!";
                LastPlacementGhostBlockedBySat = true;
                return false;
            }

            float pieceMassKg = isThatchRoof ? 9.5f : Mathf.Max(6.0f, previewSize.z * 7.2f);
            UnfastenedStabilityResult stab = UniversalCollisionAndSupportSolver.EvaluateUnfastenedStability(
                ToSysVec3(previewPos), pieceMassKg, in topSupports, 0.42f);

            SubstrateMaterialClass pieceMat = isThatchRoof ? SubstrateMaterialClass.ThatchOrWattle : SubstrateMaterialClass.Wood;

            // Sabitleme uygunlugu on-kontrolu (hem [F] hem HUD icin net bilgi verir!)
            FastenerAvailabilityFlags queryFasteners = preferredFastener != FastenerKind.None
                ? preferredFastener switch
                {
                    FastenerKind.WroughtIronNail => FastenerAvailabilityFlags.WroughtIronNail,
                    FastenerKind.WoodenPeg => FastenerAvailabilityFlags.WoodenPeg,
                    FastenerKind.PlantFiberLashing => FastenerAvailabilityFlags.PlantFiberLashing,
                    FastenerKind.WetMortar => FastenerAvailabilityFlags.WetMortar,
                    _ => availFasteners
                }
                : availFasteners;

            FasteningEvalResult fastEval = FastenerCompatibilityMatrix.EvaluateFastening(
                pieceMat, dominantSubMat, queryFasteners, availTools, hasPreCutJoinery: false, isCreativeMode);

            if (!fastEval.IsAllowed && preferredFastener != FastenerKind.None && dominantSubMat != SubstrateMaterialClass.StoneOrBrick)
            {
                // Eger secili tercih uyumsuz ama canta baska uygun baglayici iceriyorsa (or. ahşaba halat), tam listeyi dene
                FasteningEvalResult fallbackEval = FastenerCompatibilityMatrix.EvaluateFastening(
                    pieceMat, dominantSubMat, availFasteners, availTools, hasPreCutJoinery: false, isCreativeMode);
                if (fallbackEval.IsAllowed) fastEval = fallbackEval;
            }

            bool geomFastenValid = ValidateUniversalFasteningGeometry(
                previewPos, previewRot, previewSize * 0.5f, in touchContacts, fastEval.ChosenFastener, out int validPinCount, out bool isCantilever, out string geomFastenFail);

            if (geomFastenValid && fastEval.IsAllowed)
            {
                _lastPreviewValidPins = touchContacts;
            }

            if (!executePlace)
            {
                string ctrlTag = ctrlSnapHeld ? "[CTRL Hizalı]" : "[Serbest | CTRL: Hizala]";
                string physNote = (topSupports.Count == 0 || stab.Outcome != UnfastenedOutcome.RestingStable)
                    ? "⚠️ Sabitlenmezse DÜŞER/KAYAR"
                    : "⚖️ Dengede durur";
                string fastNote = !geomFastenValid
                    ? geomFastenFail
                    : (fastEval.IsAllowed
                        ? (isCantilever
                            ? $"[Basılı+F] {validPinCount}× {GetFastenerDisplayNameTr(fastEval.ChosenFastener)} (Konsol Ankastre)"
                            : $"[Basılı+F] {validPinCount}× {GetFastenerDisplayNameTr(fastEval.ChosenFastener)}")
                        : fastEval.FeedbackReason);
                statusHint = $"{ctrlTag} {physNote} | {fastNote}";
                return true;
            }

            // GERCEK YERLESTIRME ([Sol Tik] Tekil veya [Sol Tik Basili + F] Sabitli):
            byte matId = isThatchRoof ? MaterialIdCatalog.ThatchTile : MaterialIdCatalog.WoodPlank;
            int islandId = _nextIslandId++;
            bool touchesAnchoredPiece = false;
            for (int c = 0; c < touchContacts.Count; c++)
            {
                int sIdx = touchContacts.Get(c).SupportIndex;
                if (sIdx >= 0 && sIdx < _pieceCount && _pieceRemoved[sIdx] == 0)
                {
                    if (_pieces[sIdx].IslandId > 0) islandId = _pieces[sIdx].IslandId;
                    if (_pieces[sIdx].State == RigidTimberState.StaticAnchored) touchesAnchoredPiece = true;
                }
            }

            if (unfastenedOnly)
            {
                // TEK SOL TIK -> SIFIR CIVI / SIFIR YAPISMA!
                int pIdx = AddBoxPieceInternal(targetKind, TimberWoodSpecies.Pine, previewSize, ToSysVec3(previewPos), ToSysQuat(previewRot), islandId, matId, sharedVoxelMat);
                _pieces[pIdx].MassKg = pieceMassKg;
                LastConsumedPlankSpanLengthM = boardLen;

                bool willBeDynamic = !freezePhysics && (topSupports.Count == 0 || stab.Outcome != UnfastenedOutcome.RestingStable);
                if (willBeDynamic)
                {
                    _pieces[pIdx].State = RigidTimberState.DynamicActive;
                    _pieces[pIdx].InvMass = 1.0f / Mathf.Max(1.0f, pieceMassKg);
                    _pieces[pIdx].LinearVelocity = ToSysVec3(Vector3.down * 0.45f + ToUnityVec3(stab.DownhillDirectionWorld) * 0.65f);
                    _pieces[pIdx].AngularVelocity = ToSysVec3(ToUnityVec3(stab.TorqueDirectionWorld) * 1.15f);
                    RegisterActiveDynamicPiece(pIdx);
                    SyncPieceVisualLifecycle(pIdx, sharedVoxelMat);
                    LastPlacementSlidOrTipped = true;
                    statusHint = "⚠️ Sabitlemeden bırakıldı -> Fizik gereği kayıp/devrilip düştü! (Sabitlemek için [Sol Tık Basılı + F])";
                }
                else
                {
                    _pieces[pIdx].State = RigidTimberState.RestingUnfastened;
                    _pieces[pIdx].InvMass = 0f;
                    SyncPieceVisualLifecycle(pIdx, sharedVoxelMat);
                    statusHint = freezePhysics
                        ? "❄️ [Shift+F4] Fizik Donduruldu — Sabitsiz yerleştirildi (çivisiz)."
                        : "🪵 Çivisiz yerleştirildi (Dengedeki serbest parça — altı boşalırsa düşer | [Sol Tık Basılı + F] Sabitle).";
                }
                return true;
            }

            // [SOL TIK BASILI + F] -> 5 KURALLI GEOMETRI + 3 KOSUL DOGRULAMA + GERCEK BAG + 3B CIVI + CIFT-EL IK!
            if (touchContacts.Count <= 0)
            {
                statusHint = "❌ Sabitlemek için en az 1 destek teması gerekir — havaya çivi çakılamaz!";
                return false;
            }
            if (!geomFastenValid)
            {
                statusHint = geomFastenFail;
                return false;
            }
            if (!fastEval.IsAllowed)
            {
                statusHint = fastEval.FeedbackReason;
                return false;
            }

            // Onceki tamamlanmamis olmayan (sirali devam eden) PendingFastening varsa temizce kilitle
            if (_pendingFastening.Active)
            {
                CompleteActivePendingFasteningImmediate(worldChunks);
            }

            int reqPins = Mathf.Clamp(validPinCount, 1, WorldTargetDualHandIkSequencer.MaxQueuedContacts);
            int placedIdx = AddBoxPieceInternal(targetKind, TimberWoodSpecies.Pine, previewSize, ToSysVec3(previewPos), ToSysQuat(previewRot), islandId, matId, sharedVoxelMat);
            _pieces[placedIdx].MassKg = pieceMassKg;
            LastConsumedPlankSpanLengthM = boardLen;

            bool touchesVoxel = false;
            for (int c = 0; c < reqPins; c++)
            {
                if (touchContacts.Get(c).SupportIndex < 0) touchesVoxel = true;
            }

            // Wave 3B / SPEC 2.3: [F] sirali IK cakim basladiginda parca gecici olarak sol el destegiyle
            // PendingFastening (InvMass = 0, gecici yercekimi muafiyeti) durumunda tutulur; her cekic darbesinde
            // civi pini gomulup ilgili bond kilitlenir. Erken iptalde eksik civili parca duser!
            _pieces[placedIdx].State = RigidTimberState.PendingFastening;
            _pieces[placedIdx].InvMass = 0f;
            SyncPieceVisualLifecycle(placedIdx, sharedVoxelMat);

            GameObject? plankVisual = _pieceVisuals[placedIdx];
            LastFasteningContactCount = reqPins;
            LastFasteningUsedKind = fastEval.ChosenFastener;
            LastFasteningRequiredTool = fastEval.RequiredTool;
            LastFasteningLeftHandPos = previewPos + (previewRot * Vector3.right) * 0.02f;
            LastFasteningLeftHandNormal = surfaceNormal;

            _pendingFastening = new PendingFasteningSession
            {
                Active = true,
                PieceIdx = placedIdx,
                PinCount = reqPins,
                LockedPinCount = 0,
                ElapsedSec = 0f,
                TouchesAnchored = touchesAnchoredPiece,
                TouchesVoxel = touchesVoxel,
                LeftHandAnchorWorld = LastFasteningLeftHandPos,
                BondIdx0 = -1,
                BondIdx1 = -1,
                BondIdx2 = -1,
                BondIdx3 = -1
            };

            for (int c = 0; c < reqPins; c++)
            {
                SupportContactPoint pt = touchContacts.Get(c);
                int createdBondIdx = -1;
                if (pt.SupportIndex >= 0 && pt.SupportIndex < _pieceCount && _pieceRemoved[pt.SupportIndex] == 0)
                {
                    StructuralBondLoadRole role = ClassifyStructuralBondLoadRole(pt.SupportIndex, placedIdx, pt.WorldPos, pt.Normal);
                    createdBondIdx = AddBondInternalWithRole(pt.SupportIndex, placedIdx, fastEval.ResultJoineryKind, 0.20f, pt.WorldPos, pt.Normal, role);
                    // Cekic darbesi inene kadar bond kilitlenmemistir!
                    _bonds[createdBondIdx].IsActive = 0;
                    _bonds[createdBondIdx].CornerBrokenMask = 0x0F;
                }

                Vector3 wPos = ToUnityVec3(pt.WorldPos);
                Vector3 wNrm = ToUnityVec3(pt.Normal);
                if (wNrm.sqrMagnitude < 1e-4f) wNrm = Vector3.up;
                wNrm.Normalize();

                if (fastEval.NeedsVisibleHardware)
                {
                    RecordFastenerPinOnPiece(placedIdx, wPos, wNrm, fastEval.ChosenFastener, sunk: false);
                }
                GameObject? pinGo = plankVisual != null && fastEval.NeedsVisibleHardware
                    ? SpawnSingleFastenerPinVisual(plankVisual, wPos, wNrm, fastEval.ChosenFastener, sharedVoxelMat)
                    : null;

                _pendingFastening.SetBondIdx(c, createdBondIdx);
                _pendingFastening.SetPinTr(c, pinGo != null ? pinGo.transform : null);
                _pendingFastening.SetPinHead(c, wPos);
                _pendingFastening.SetPinNormal(c, wNrm);

                _lastFasteningTargets[c] = new DualHandFasteningTarget
                {
                    NailHeadWorldPos = wPos,
                    SurfaceNormal = wNrm,
                    Fastener = fastEval.ChosenFastener,
                    NailVisualTransform = pinGo != null ? pinGo.transform : null,
                    InitialProtrusionMeters = WorldTargetDualHandIkSequencer.DefaultInitialProtrusionMeters
                };
            }

            MarkStructureDirty();
            statusHint = $"🔨 Sıralı Çakım Başladı ({reqPins}× {GetFastenerDisplayNameTr(fastEval.ChosenFastener)}) — Sol el tutuyor ([ESC]/[Q] Erken İptal)!";
            return true;
        }

        public void StepPendingFastening(float dt, Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (!_pendingFastening.Active) return;

            int pIdx = _pendingFastening.PieceIdx;
            if ((uint)pIdx >= (uint)_pieceCount || _pieceRemoved[pIdx] != 0 || _pieces[pIdx].State != RigidTimberState.PendingFastening)
            {
                _pendingFastening.Active = false;
                return;
            }

            bool cancelByKey = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Q);
            bool cancelByDistance = PlayerTransformRef != null &&
                (PlayerTransformRef.position + Vector3.up * 1.25f - _pendingFastening.LeftHandAnchorWorld).sqrMagnitude > (8.80f * 8.80f);

            if (cancelByKey || cancelByDistance)
            {
                if (ActiveIkSequencerRef != null && ActiveIkSequencerRef.IsActive)
                {
                    ActiveIkSequencerRef.Cancel();
                }
                CancelActivePendingFastening(worldChunks);
                return;
            }

            _pendingFastening.ElapsedSec += Mathf.Clamp(dt, 0f, 0.10f);
            const float drawLeadSec = 0.08f;
            const float perPinCycleSec = 0.18f;
            bool externalIkActive = ActiveIkSequencerRef != null && ActiveIkSequencerRef.IsActive;

            for (int c = _pendingFastening.LockedPinCount; c < _pendingFastening.PinCount; c++)
            {
                Transform? pinTr = _pendingFastening.GetPinTr(c);
                Vector3 headPos = _pendingFastening.GetPinHead(c);
                Vector3 nrm = _pendingFastening.GetPinNormal(c);
                int bIdx = _pendingFastening.GetBondIdx(c);

                float pinStartT = drawLeadSec + c * perPinCycleSec;
                float pinProgress01 = Mathf.Clamp01((_pendingFastening.ElapsedSec - pinStartT) / perPinCycleSec);

                if (!externalIkActive && pinTr != null)
                {
                    float remain = (1f - pinProgress01) * WorldTargetDualHandIkSequencer.DefaultInitialProtrusionMeters;
                    pinTr.position = headPos + nrm * Mathf.Max(0f, remain);
                }

                bool sunkByIk = externalIkActive && pinTr != null &&
                    (pinTr.position - headPos).sqrMagnitude <= (0.0035f * 0.0035f);
                bool finishedByTimer = !externalIkActive && pinProgress01 >= 1.0f;
                bool ikMovedPastTarget = externalIkActive && ActiveIkSequencerRef!.CurrentTargetIndex > c;

                if (bIdx >= 0 && bIdx < _bondCount && pinProgress01 >= 0.34f && !(sunkByIk || finishedByTimer || ikMovedPastTarget))
                {
                    // Kismi darbe: ilk 1-2 kose pimi tutunmaya baslar
                    _bonds[bIdx].IsActive = 1;
                    _bonds[bIdx].CornerBrokenMask = pinProgress01 >= 0.67f ? (byte)0x0C : (byte)0x0E;
                }

                if (sunkByIk || finishedByTimer || ikMovedPastTarget)
                {
                    if (pinTr != null) pinTr.position = headPos;
                    _pieceFastenerPins[pIdx].SetSunk(c, 1);
                    if (bIdx >= 0 && bIdx < _bondCount)
                    {
                        _bonds[bIdx].IsActive = 1;
                        _bonds[bIdx].CornerBrokenMask = 0;
                    }
                    _pendingFastening.LockedPinCount = c + 1;
                    MarkStructureDirty();
                }
                else
                {
                    break;
                }
            }

            if (_pendingFastening.LockedPinCount >= _pendingFastening.PinCount)
            {
                FinalizeCompletedPendingFastening(worldChunks);
            }
        }

        public void CancelActivePendingFastening(Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (!_pendingFastening.Active) return;
            int pIdx = _pendingFastening.PieceIdx;
            int locked = _pendingFastening.LockedPinCount;
            int total = _pendingFastening.PinCount;
            _pendingFastening.Active = false;

            // Henuz cakilmamis civilerin gorsellerini kaldir ve bond'larini kapali birak
            for (int c = locked; c < total; c++)
            {
                Transform? pinTr = _pendingFastening.GetPinTr(c);
                if (pinTr != null)
                {
                    pinTr.gameObject.SetActive(false);
                    DestroyUnityObjectSafe(pinTr.gameObject);
                }
                int bIdx = _pendingFastening.GetBondIdx(c);
                if (bIdx >= 0 && bIdx < _bondCount)
                {
                    _bonds[bIdx].IsActive = 0;
                    _bonds[bIdx].CornerBrokenMask = 0x0F;
                }
            }

            if ((uint)pIdx < (uint)_pieceCount && _pieceRemoved[pIdx] == 0)
            {
                _pieceFastenerPins[pIdx].Truncate(locked);
                if (locked <= 0)
                {
                    TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), _pieces[pIdx].PieceId);
                    _pieces[pIdx].State = RigidTimberState.DynamicActive;
                    _pieces[pIdx].InvMass = 1.0f / Mathf.Max(1.0f, _pieces[pIdx].MassKg);
                    RegisterActiveDynamicPiece(pIdx);
                }
                else
                {
                    // Kismi civi cakildiysa StaticAnchored adayina cevirip derhal denge testine sok:
                    // Tek uca cakilmis veya konsol acikligi < 0.35m olan eksik civili kalas aninda DynamicActive duser!
                    _pieces[pIdx].State = RigidTimberState.StaticAnchored;
                    _pieces[pIdx].InvMass = 0f;
                }
                MarkIslandDirty(_pieces[pIdx].IslandId);
            }
            else
            {
                _needsStaticReeval = true;
            }

            MarkStructureDirty();
            ReevaluateStaticEquilibrium(worldChunks);
            if ((uint)pIdx < (uint)_pieceCount && _pieceRemoved[pIdx] == 0)
            {
                SyncPieceVisualLifecycle(pIdx);
            }
        }

        public void CompleteActivePendingFasteningImmediate(Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (!_pendingFastening.Active) return;
            int pIdx = _pendingFastening.PieceIdx;
            for (int c = 0; c < _pendingFastening.PinCount; c++)
            {
                Transform? pinTr = _pendingFastening.GetPinTr(c);
                if (pinTr != null) pinTr.position = _pendingFastening.GetPinHead(c);
                if ((uint)pIdx < (uint)_pieceCount && _pieceRemoved[pIdx] == 0)
                {
                    _pieceFastenerPins[pIdx].SetSunk(c, 1);
                }
                int bIdx = _pendingFastening.GetBondIdx(c);
                if (bIdx >= 0 && bIdx < _bondCount)
                {
                    _bonds[bIdx].IsActive = 1;
                    _bonds[bIdx].CornerBrokenMask = 0;
                }
            }
            _pendingFastening.LockedPinCount = _pendingFastening.PinCount;
            FinalizeCompletedPendingFastening(worldChunks);
        }

        private void FinalizeCompletedPendingFastening(Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            int pIdx = _pendingFastening.PieceIdx;
            bool anchored = _pendingFastening.TouchesAnchored || _pendingFastening.TouchesVoxel;
            _pendingFastening.Active = false;

            if ((uint)pIdx < (uint)_pieceCount && _pieceRemoved[pIdx] == 0)
            {
                if (anchored)
                {
                    _pieces[pIdx].State = RigidTimberState.StaticAnchored;
                    _pieces[pIdx].InvMass = 0f;
                }
                else
                {
                    _pieces[pIdx].State = RigidTimberState.DynamicActive;
                    _pieces[pIdx].InvMass = 1.0f / Mathf.Max(1.0f, _pieces[pIdx].MassKg);
                    RegisterActiveDynamicPiece(pIdx);
                }
                MarkIslandDirty(_pieces[pIdx].IslandId);
            }
            else
            {
                _needsStaticReeval = true;
            }

            MarkStructureDirty();
            ReevaluateStaticEquilibrium(worldChunks);
            if ((uint)pIdx < (uint)_pieceCount && _pieceRemoved[pIdx] == 0)
            {
                SyncPieceVisualLifecycle(pIdx);
            }
        }

        private void AttachFlushIronNailVisualOnPiece(int pieceIdx, Vector3 nailHeadWorld, Vector3 surfaceNormalWorld, Material? sharedVoxelMat)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return;
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            Vector3 nrm = surfaceNormalWorld.sqrMagnitude > 1e-4f ? surfaceNormalWorld.normalized : Vector3.up;
            RecordFastenerPinOnPiece(pieceIdx, nailHeadWorld, nrm, FastenerKind.WroughtIronNail, sunk: true);
            GameObject? parentGo = _pieceVisuals[pieceIdx];
            if (parentGo == null)
            {
                MarkBakedPieceMutatedInPlace(pieceIdx);
                return;
            }
            GameObject pinGo = SpawnSingleFastenerPinVisual(parentGo, nailHeadWorld, nrm, FastenerKind.WroughtIronNail, sharedVoxelMat);
            pinGo.transform.position = nailHeadWorld;
        }

        // === PUBLIC BUILDER & OPTIONAL PLANK PREVIEW CONFIRM HELPERS (Wave 3B / 4A / 4B) ===

        public int AllocateStructureIslandId() => _nextIslandId++;

        public int SpawnAnchoredCylinderPiece(
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            float lengthM,
            float diameterM,
            Vector3 worldPos,
            Quaternion worldRot,
            int islandId,
            byte materialId,
            Material? sharedVoxelMat,
            float postEmbedDepthM = 0f,
            bool hasStoneCollar = false)
        {
            int isl = islandId > 0 ? islandId : _nextIslandId++;
            int idx = AddCylinderPieceInternal(kind, species, lengthM, diameterM, ToSysVec3(worldPos), ToSysQuat(worldRot), isl, materialId, sharedVoxelMat);
            _pieceSettlementFlags[idx] |= 1;
            _dirtyIslandIds.Remove(isl);
            if (kind == RigidTimberPieceKind.Post && postEmbedDepthM > 0.05f)
            {
                SoilEmbedProfile prof = SoilEmbedmentEvaluator.SampleAndBuildProfile(
                    in _pieces[idx], _soilSampler, compactionFactor: 0.92f, hasStoneCollar: hasStoneCollar);
                if (prof.EmbedDepthM < postEmbedDepthM)
                {
                    prof = SoilEmbedmentEvaluator.BuildUniformEmbeddedProfile(
                        in _pieces[idx],
                        postEmbedDepthM,
                        MaterialIdCatalog.Cobblestone,
                        compactionFactor: 0.92f,
                        hasStoneCollar: hasStoneCollar);
                }
                _soilProfiles[idx] = prof;
            }
            return idx;
        }

        public int SpawnAnchoredBoxPiece(
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            Vector3 fullSize,
            Vector3 worldPos,
            Quaternion worldRot,
            int islandId,
            byte materialId,
            Material? sharedVoxelMat,
            int visibleNailPairs = 0)
        {
            int isl = islandId > 0 ? islandId : _nextIslandId++;
            int idx = AddBoxPieceInternal(kind, species, fullSize, ToSysVec3(worldPos), ToSysQuat(worldRot), isl, materialId, sharedVoxelMat);
            _pieceSettlementFlags[idx] |= 1;
            _dirtyIslandIds.Remove(isl);
            if (visibleNailPairs > 0)
            {
                Vector3 upN = worldRot * Vector3.up;
                Vector3 rAx = worldRot * Vector3.right;
                Vector3 fAx = worldRot * Vector3.forward;
                bool xIsLongAxis = fullSize.x >= fullSize.z;
                Vector3 longAx = xIsLongAxis ? rAx : fAx;
                Vector3 shortAx = xIsLongAxis ? fAx : rAx;
                float halfLong = (xIsLongAxis ? fullSize.x : fullSize.z) * 0.5f;
                float halfShort = (xIsLongAxis ? fullSize.z : fullSize.x) * 0.5f;
                // Ust yuzeye sifir (+2mm) -> local y = he.y + 0.002f >= he.y - 0.002f
                float hy = fullSize.y * 0.5f + 0.002f;
                // Uzun eksen boyunca destek uclarina yakin, yari-uzantilar icinde (strictly inside half-extents)
                float longOffset = Mathf.Clamp(halfLong - 0.08f, 0f, Mathf.Max(0f, halfLong - 0.03f));
                float shortOffset = Mathf.Clamp(halfShort * 0.55f, 0f, Mathf.Max(0f, halfShort - 0.035f));

                int pairs = System.Math.Clamp(visibleNailPairs, 1, 2);
                for (int p = 0; p < pairs; p++)
                {
                    float endSign = pairs == 1 ? 0f : (p == 0 ? -1f : 1f);
                    Vector3 baseHead = worldPos + upN * hy + longAx * (endSign * longOffset);
                    if (shortOffset > 0.015f)
                    {
                        AttachFlushIronNailVisualOnPiece(idx, baseHead - shortAx * shortOffset, upN, sharedVoxelMat);
                        AttachFlushIronNailVisualOnPiece(idx, baseHead + shortAx * shortOffset, upN, sharedVoxelMat);
                    }
                    else
                    {
                        AttachFlushIronNailVisualOnPiece(idx, baseHead, upN, sharedVoxelMat);
                    }
                }
            }
            return idx;
        }

        public void SpawnStructuralBond(
            int pieceIdxA,
            int pieceIdxB,
            TimberJoineryKind joinery,
            float contactDiameterM,
            Vector3 worldContactPos,
            StructuralBondLoadRole loadRole = StructuralBondLoadRole.LoadBearingVerticalOrSeat)
        {
            if ((uint)pieceIdxA >= (uint)_pieceCount || (uint)pieceIdxB >= (uint)_pieceCount) return;
            if (_pieceRemoved[pieceIdxA] != 0 || _pieceRemoved[pieceIdxB] != 0) return;
            AddBondInternalWithRole(pieceIdxA, pieceIdxB, joinery, contactDiameterM, ToSysVec3(worldContactPos), SysVec3.UnitY, loadRole);
        }

        public void RebuildIslandEquilibrium(Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (_dirtyIslandIds.Count == 0)
            {
                _reevalAllIslands = true;
            }
            _needsStaticReeval = true;
            ReevaluateStaticEquilibrium(worldChunks);
            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 1);
        }

        /// <summary>
        /// OptionalPlankGridPreviewSession [Enter] onayi sonrasi tekil 0.24x0.045x2.20m kalas/cati/saz yuvalarini
        /// gercek LoadBearingVerticalOrSeat + LateralStitchOnly baglari ve 3B civi gorselleriyle kurar (0 B GC).
        /// </summary>
        public int ApplyConfirmedPlankGridSlots(
            OptionalPlankPreviewKind kind,
            ReadOnlySpan<OptionalPlankGhostSlot> slots,
            Material? sharedVoxelMat,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (slots.Length == 0) return 0;
            _soilSampler.WorldChunks = worldChunks;

            RigidTimberPieceKind pieceKind = kind == OptionalPlankPreviewKind.RoofSheathing
                ? RigidTimberPieceKind.RoofSheathing
                : RigidTimberPieceKind.Plank;
            byte matId = kind switch
            {
                OptionalPlankPreviewKind.RoofSheathing => MaterialIdCatalog.TimberShingleRoof,
                OptionalPlankPreviewKind.ThatchBundle => MaterialIdCatalog.ThatchTile,
                _ => MaterialIdCatalog.WoodPlank
            };
            TimberJoineryKind joinery = kind == OptionalPlankPreviewKind.ThatchBundle
                ? TimberJoineryKind.RopeLashed
                : TimberJoineryKind.IronNailed;
            FastenerKind pinFastener = kind == OptionalPlankPreviewKind.ThatchBundle
                ? FastenerKind.PlantFiberLashing
                : FastenerKind.WroughtIronNail;

            int spawned = 0;
            int defaultIsland = _nextIslandId++;

            for (int s = 0; s < slots.Length; s++)
            {
                ref readonly OptionalPlankGhostSlot slot = ref slots[s];
                Vector3 pos = ToUnityVec3(slot.CenterWorld);
                Quaternion rot = ToUnityQuat(slot.RotationWorld);
                Vector3 size = ToUnityVec3(slot.SizeMeters);

                int contactsCount = CollectPlankAllContactsAndSubstrates(
                    pos, rot, size * 0.5f, pos + (rot * Vector3.up) * 0.5f,
                    out _, out ContactManifold4 contacts, out _);

                int isl = defaultIsland;
                for (int c = 0; c < contactsCount; c++)
                {
                    int sup = contacts.Get(c).SupportIndex;
                    if (sup >= 0 && sup < _pieceCount && _pieceRemoved[sup] == 0 && _pieces[sup].IslandId > 0)
                    {
                        isl = _pieces[sup].IslandId;
                        break;
                    }
                }

                int pIdx = AddBoxPieceInternal(pieceKind, TimberWoodSpecies.Pine, size, slot.CenterWorld, slot.RotationWorld, isl, matId, sharedVoxelMat);
                if (kind == OptionalPlankPreviewKind.ThatchBundle) _interiorRoleFlags[pIdx] |= 1;

                int bondedSupports = 0;
                GameObject? vis = _pieceVisuals[pIdx];
                for (int c = 0; c < contactsCount; c++)
                {
                    SupportContactPoint pt = contacts.Get(c);
                    if (pt.SupportIndex >= 0 && pt.SupportIndex < _pieceCount && _pieceRemoved[pt.SupportIndex] == 0)
                    {
                        StructuralBondLoadRole role = ClassifyStructuralBondLoadRole(pt.SupportIndex, pIdx, pt.WorldPos, pt.Normal);
                        AddBondInternalWithRole(pt.SupportIndex, pIdx, joinery, 0.20f, pt.WorldPos, pt.Normal, role);
                        if (role == StructuralBondLoadRole.LoadBearingVerticalOrSeat) bondedSupports++;
                    }

                    Vector3 wPos = ToUnityVec3(pt.WorldPos);
                    Vector3 wNrm = ToUnityVec3(pt.Normal);
                    if (wNrm.sqrMagnitude < 1e-4f) wNrm = rot * Vector3.up;
                    else wNrm.Normalize();
                    RecordFastenerPinOnPiece(pIdx, wPos, wNrm, pinFastener, sunk: true);
                    if (vis != null)
                    {
                        GameObject pinGo = SpawnSingleFastenerPinVisual(vis, wPos, wNrm, pinFastener, sharedVoxelMat);
                        pinGo.transform.position = wPos;
                    }
                    else
                    {
                        MarkBakedPieceMutatedInPlace(pIdx);
                    }
                }

                if (bondedSupports == 0 && contactsCount == 0)
                {
                    _pieces[pIdx].State = RigidTimberState.RestingUnfastened;
                    SyncPieceVisualLifecycle(pIdx, sharedVoxelMat);
                }

                MarkIslandDirty(isl);
                spawned++;
            }

            MarkStructureDirty();
            ReevaluateStaticEquilibrium(worldChunks);
            FlushDirtyStaticTimberChunks(sharedVoxelMat);
            return spawned;
        }

        /// <summary>
        /// R2.2B: Serbest dunya insaat yerlesiminde (tugla, tas, beton, kalip, donati, dikme, H-kolon, cadir/kasa)
        /// alt destek temas oranini (SupportContactRatio >= 0.55) ve temel cukuru / radye / ankraj destegini
        /// 0-GC ile degerlendirir. Asla capraz merdiven ofseti uygulamaz.
        /// </summary>
        public FreePlaceGhostState EvaluateFreeSchoolPiecePlacement(
            int itemKindId,
            Vector3 worldPos,
            Quaternion worldRot,
            Vector3 halfExtents,
            bool hitTerrain,
            bool hitPiece,
            int hitPieceIdx,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out float supportContactRatio,
            out bool hasFoundationOrAnchor,
            out string reason)
        {
            supportContactRatio = 0f;
            hasFoundationOrAnchor = false;
            reason = string.Empty;

            if (!hitTerrain && !hitPiece)
            {
                reason = "⛔ Havada geçerli destek yüzeyi yok!";
                return FreePlaceGhostState.RedInvalid;
            }

            _soilSampler.WorldChunks = worldChunks;

            Vector3 safeHe = new Vector3(
                Mathf.Max(0.025f, halfExtents.x),
                Mathf.Max(0.025f, halfExtents.y),
                Mathf.Max(0.025f, halfExtents.z));
            Vector3 right = worldRot * Vector3.right;
            Vector3 up = worldRot * Vector3.up;
            Vector3 fwd = worldRot * Vector3.forward;

            float worldHalfY =
                Mathf.Abs(right.y) * safeHe.x +
                Mathf.Abs(up.y) * safeHe.y +
                Mathf.Abs(fwd.y) * safeHe.z;
            float bottomY = worldPos.y - worldHalfY;

            // 1) Alt taban 3x3 izdusumunde mevcut statik parca veya duz arazi temas orani (0-GC)
            float footprintRadiusXZ = Mathf.Max(safeHe.x, safeHe.z) + 1.25f;
            int candCount = -1;
            if (SpatialIndex.IndexedPieceCount > 0)
            {
                candCount = SpatialIndex.QueryAabbXZ(
                    worldPos.x - footprintRadiusXZ,
                    worldPos.z - footprintRadiusXZ,
                    worldPos.x + footprintRadiusXZ,
                    worldPos.z + footprintRadiusXZ,
                    _spatialQueryIndicesScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter);
            }
            int scanLimit = candCount >= 0 ? candCount : _pieceCount;

            int supportedSamples = 0;
            int pieceSupportedSamples = 0;
            bool hasStructuralPieceUnder = false;
            bool hasNearbyFormworkOrSlab = false;

            // Kalip veya mevcut beton/kagir yan destegi (dokum/kalip icin <= 1.05m XZ)
            for (int q = 0; q < scanLimit; q++)
            {
                int idx = candCount >= 0 ? _spatialQueryIndicesScratch[q] : q;
                if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) continue;
                RigidTimberState st = _pieces[idx].State;
                if (st != RigidTimberState.StaticAnchored && st != RigidTimberState.PendingFastening) continue;

                RigidTimberPieceKind pKind = _pieces[idx].Kind;
                if (pKind == RigidTimberPieceKind.FormworkPanel ||
                    pKind == RigidTimberPieceKind.ConcreteElement ||
                    pKind == RigidTimberPieceKind.MasonryBlock ||
                    pKind == RigidTimberPieceKind.SteelHBeam ||
                    pKind == RigidTimberPieceKind.SteelDeck)
                {
                    Vector3 op = ToUnityVec3(_pieces[idx].Position);
                    float dx = op.x - worldPos.x;
                    float dz = op.z - worldPos.z;
                    float dy = Mathf.Abs(op.y - worldPos.y);
                    float nearR = Mathf.Max(safeHe.x, safeHe.z) + Mathf.Max(_pieceHalfExtents[idx].x, _pieceHalfExtents[idx].z) + 0.65f;
                    if (dx * dx + dz * dz <= nearR * nearR && dy <= safeHe.y + _pieceHalfExtents[idx].y + 0.85f)
                    {
                        hasNearbyFormworkOrSlab = true;
                        break;
                    }
                }
            }

            const float sampleEdge = 0.82f;
            for (int su = -1; su <= 1; su++)
            {
                for (int sv = -1; sv <= 1; sv++)
                {
                    Vector3 samplePt = worldPos + right * (su * safeHe.x * sampleEdge) + fwd * (sv * safeHe.z * sampleEdge);
                    samplePt.y = bottomY;

                    bool pointSupported = false;

                    // 1a) Hedef parca veya komsu statik parca ust yuzeyi kontrolu
                    for (int q = -1; q < scanLimit; q++)
                    {
                        int idx;
                        if (q < 0)
                        {
                            if (!hitPiece || (uint)hitPieceIdx >= (uint)_pieceCount) continue;
                            idx = hitPieceIdx;
                        }
                        else
                        {
                            idx = candCount >= 0 ? _spatialQueryIndicesScratch[q] : q;
                            if (hitPiece && idx == hitPieceIdx) continue;
                        }

                        if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) continue;
                        RigidTimberState st = _pieces[idx].State;
                        if (st != RigidTimberState.StaticAnchored && st != RigidTimberState.PendingFastening) continue;

                        Vector3 oPos = ToUnityVec3(_pieces[idx].Position);
                        if (oPos.y > worldPos.y + 0.04f) continue;

                        Quaternion oRot = ToUnityQuat(_pieces[idx].Rotation);
                        Vector3 oHe = _pieceHalfExtents[idx];
                        if (oHe.sqrMagnitude < 1e-6f)
                        {
                            float r = Mathf.Max(0.06f, _pieces[idx].DiameterM * 0.5f);
                            oHe = new Vector3(r, Mathf.Max(0.08f, _pieces[idx].LengthM * 0.5f), r);
                        }

                        Vector3 oRight = oRot * Vector3.right;
                        Vector3 oUp = oRot * Vector3.up;
                        Vector3 oFwd = oRot * Vector3.forward;
                        float oWorldHalfY =
                            Mathf.Abs(oRight.y) * oHe.x +
                            Mathf.Abs(oUp.y) * oHe.y +
                            Mathf.Abs(oFwd.y) * oHe.z;
                        float oTopY = oPos.y + oWorldHalfY;

                        if (bottomY < oTopY - 0.16f || bottomY > oTopY + 0.11f) continue;

                        Vector3 loc = Quaternion.Inverse(oRot) * (new Vector3(samplePt.x, oPos.y, samplePt.z) - oPos);
                        if (Mathf.Abs(loc.x) <= oHe.x + 0.03f &&
                            Mathf.Abs(loc.z) <= oHe.z + 0.03f &&
                            Mathf.Abs(loc.y) <= oHe.y + 0.25f)
                        {
                            pointSupported = true;
                            pieceSupportedSamples++;
                            RigidTimberPieceKind supKind = _pieces[idx].Kind;
                            if (supKind == RigidTimberPieceKind.ConcreteElement ||
                                supKind == RigidTimberPieceKind.MasonryBlock ||
                                supKind == RigidTimberPieceKind.SteelHBeam ||
                                supKind == RigidTimberPieceKind.SteelDeck ||
                                supKind == RigidTimberPieceKind.FormworkPanel ||
                                supKind == RigidTimberPieceKind.Plank ||
                                supKind == RigidTimberPieceKind.Beam ||
                                supKind == RigidTimberPieceKind.Post ||
                                supKind == RigidTimberPieceKind.ArchVoussoir ||
                                supKind == RigidTimberPieceKind.ArchKeystone)
                            {
                                hasStructuralPieceUnder = true;
                            }
                            break;
                        }
                    }

                    // 1b) Voksel/arazi zemini temas kontrolu
                    // (Ust siradaki bir tuglanin kenardan tasmasi, 0.16m alttaki cimenden yanlis destek almamali!)
                    if (!pointSupported)
                    {
                        float groundSnapTol = hitPiece ? 0.08f : 0.14f;
                        if (worldChunks != null)
                        {
                            if (TryResolveSupportingSurfaceY(samplePt.x, samplePt.z, bottomY + 0.35f, out float surfY) &&
                                Mathf.Abs(surfY - bottomY) <= groundSnapTol)
                            {
                                pointSupported = true;
                            }
                        }
                        else if (hitTerrain)
                        {
                            pointSupported = true;
                        }
                    }

                    if (pointSupported)
                    {
                        supportedSamples++;
                    }
                }
            }

            supportContactRatio = supportedSamples / 9.0f;

            // 2) Temel cukuru / kaya-beton taban / mevcut yapisal tabla destegi kontrolu
            bool hasExcavatedPit = false;
            bool hasHardRockOrConcreteVoxel = false;
            if (worldChunks != null)
            {
                float rimY = SampleSurroundingRimSurfaceY(worldPos.x, worldPos.z, bottomY + 1.8f);
                if (TryFindVoxelPitFloorY(
                        worldPos.x,
                        worldPos.z,
                        rimY,
                        bottomY - 2.0f,
                        worldChunks,
                        lockExactXZ: true,
                        out _,
                        out _,
                        out float pitFloorY))
                {
                    float holeDepthM = rimY - pitFloorY;
                    if (holeDepthM >= 0.35f && Mathf.Abs(bottomY - pitFloorY) <= 0.48f)
                    {
                        hasExcavatedPit = true;
                    }
                }

                if (_soilSampler.TrySampleSolidMaterialAt(worldPos.x, bottomY - 0.16f, worldPos.z, out byte subMat))
                {
                    hasHardRockOrConcreteVoxel =
                        subMat == MaterialIdCatalog.Stone ||
                        subMat == MaterialIdCatalog.Cobblestone ||
                        subMat == MaterialIdCatalog.Basalt ||
                        subMat == MaterialIdCatalog.Marble ||
                        subMat == MaterialIdCatalog.StoneBrick ||
                        subMat == MaterialIdCatalog.CutAshlarStone ||
                        subMat == MaterialIdCatalog.FiredClayBrick ||
                        subMat == MaterialIdCatalog.ObsidianBrick ||
                        subMat == MaterialIdCatalog.CuredReinforcedConcrete ||
                        subMat == MaterialIdCatalog.WetPortlandConcrete;
                }
            }

            hasFoundationOrAnchor =
                (hasStructuralPieceUnder && pieceSupportedSamples >= 5) ||
                hasExcavatedPit ||
                hasHardRockOrConcreteVoxel;

            bool requiresFoundationOrAnchor =
                itemKindId == CanonicalInventoryItemIds.SteelHBeamColumn ||
                itemKindId == CanonicalInventoryItemIds.SteelRebarBundle ||
                itemKindId == CanonicalInventoryItemIds.TimberFormworkBoard ||
                itemKindId == CanonicalInventoryItemIds.TimberWedgeShoringProp ||
                itemKindId == CanonicalInventoryItemIds.IronScrewJackProp ||
                itemKindId == CanonicalInventoryItemIds.SteelXBraceAndDeck;

            bool isMasonry =
                itemKindId == CanonicalInventoryItemIds.FiredBrick ||
                itemKindId == CanonicalInventoryItemIds.AshlarBlock ||
                itemKindId == CanonicalInventoryItemIds.AdobeBrick ||
                itemKindId == CanonicalInventoryItemIds.MortarBucket;

            bool isConcretePour =
                itemKindId == CanonicalInventoryItemIds.FreshConcreteBucket ||
                itemKindId == CanonicalInventoryItemIds.GrobetonLevelingBucket ||
                itemKindId == CanonicalInventoryItemIds.RomanPozzolanaConcreteBucket ||
                itemKindId == CanonicalInventoryItemIds.HydraulicResonanceConcreteBucket;

            // 3) Alt destek orani < %55 -> Havada tasan parca KESIN RED
            if (supportContactRatio < 0.55f)
            {
                reason = $"⛔ Alt destek yetersiz (%{supportContactRatio * 100f:0} < %55) — havada taşan parça duramaz!";
                return FreePlaceGhostState.RedInvalid;
            }

            // 4) Mevcut yapi parcasiyla derin ic ice gecme (SAT) kontrolu
            int ignoreIdx = hitPiece ? hitPieceIdx : -1;
            if (TryCheckUniversal3DSatCollision(worldPos, worldRot, safeHe, ignoreIdx, ignoreFlatDecksAndRoof: false, out Vector3 mtv, out int satHitIdx, out string satLabel) &&
                satHitIdx < 9000 &&
                mtv.magnitude > 0.035f)
            {
                reason = $"⛔ Mevcut yapı parçasıyla çakışıyor ({satLabel})!";
                return FreePlaceGhostState.RedInvalid;
            }

            // 5) Dikey kolon / donati / kalip / dikme / celik iskelet -> ciplak cimen uzerinde KESIN RED
            if (requiresFoundationOrAnchor)
            {
                bool formworkNearConcrete = itemKindId == CanonicalInventoryItemIds.TimberFormworkBoard && hasNearbyFormworkOrSlab;
                if (!hasFoundationOrAnchor && !formworkNearConcrete)
                {
                    reason = itemKindId switch
                    {
                        CanonicalInventoryItemIds.SteelHBeamColumn or CanonicalInventoryItemIds.SteelXBraceAndDeck =>
                            "⛔ Çıplak çimende çelik kolon dikilemez — önce temel çukuru kazın veya beton ankraj pabucu dökün!",
                        CanonicalInventoryItemIds.SteelRebarBundle =>
                            "⛔ Çıplak çimende demir donatı dikilemez — önce radye temel çukuru veya beton taban hazırlayın!",
                        CanonicalInventoryItemIds.TimberFormworkBoard =>
                            "⛔ Çıplak çimende kalıp tahtası tutunamaz — temel hendeği, beton tabla veya mevcut kalıp desteği gerekir!",
                        _ =>
                            "⛔ Çıplak çimende dikme/payanda kurulamaz — sert temel tabanı, radye veya döşeme gerekir!"
                    };
                    return FreePlaceGhostState.RedInvalid;
                }

                reason = "✅ Temel / ankraj desteği geçerli — [Sağ Tık] Yerleştir";
                return FreePlaceGhostState.GreenValid;
            }

            // 6) Sivi beton dokumu
            if (isConcretePour)
            {
                bool isGrobeton = itemKindId == CanonicalInventoryItemIds.GrobetonLevelingBucket;
                if (hasFoundationOrAnchor || hasNearbyFormworkOrSlab || isGrobeton)
                {
                    reason = isGrobeton
                        ? "✅ Grobeton tesviye dökümü için zemin uygun — [Sağ Tık] Dök"
                        : "✅ Kalıp / temel hendeği hazır — [Sağ Tık] Beton Dök";
                    return FreePlaceGhostState.GreenValid;
                }

                reason = "⚠ Kalıp veya temel çukuru yok — serbest beton yayılır (önce kalıp/hendek önerilir).";
                return FreePlaceGhostState.YellowWarn;
            }

            // 7) Kagir (Tugla / Kesme Tas / Kerpic / Harc)
            if (isMasonry)
            {
                if (itemKindId != CanonicalInventoryItemIds.MortarBucket &&
                    hitPiece &&
                    (uint)hitPieceIdx < (uint)_pieceCount &&
                    _pieceRemoved[hitPieceIdx] == 0 &&
                    _pieces[hitPieceIdx].Kind == RigidTimberPieceKind.MasonryBlock)
                {
                    reason = "⚠ Kuru tuğla/taş üst üste örülüyor — harç kovası (MortarBucket) olmadan kilitlenmez!";
                    return FreePlaceGhostState.YellowWarn;
                }

                reason = "✅ Düz zemin / tam destek geçerli — [Sağ Tık] Yerleştir";
                return FreePlaceGhostState.GreenValid;
            }

            reason = "✅ Yerleşim zemini geçerli — [Sağ Tık] Yerleştir";
            return FreePlaceGhostState.GreenValid;
        }

        /// <summary>
        /// R2.2B: Alt desteksiz (SupportContactRatio < 0.55) veya harcsiz ust uste tutunamayan tugla/tas/elemani
        /// XpbdRigidTimberSolver altinda gercek dinamik dusen parca (DynamicActive) olarak dogurur ve [R2-GRAVITY] loglar.
        /// </summary>
        public bool TrySpawnDynamicFallingSchoolPiece(
            Vector3 worldPos,
            Quaternion worldRot,
            Vector3 halfExtents,
            RigidTimberPieceKind kind,
            byte materialId,
            StructuralElementRole role,
            bool isCylinder,
            Vector3 initialLinearVel,
            Vector3 initialAngularVel,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Material? sharedVoxelMat,
            string reason,
            out int pieceIdx)
        {
            pieceIdx = -1;
            if (_livePieceCount >= MaxSchoolTotalLivePieces) return false;

            _soilSampler.WorldChunks = worldChunks;
            Vector3 safeHe = new Vector3(
                Mathf.Max(0.025f, halfExtents.x),
                Mathf.Max(0.025f, halfExtents.y),
                Mathf.Max(0.025f, halfExtents.z));
            float lenM = Mathf.Max(0.10f, Mathf.Max(safeHe.x, Mathf.Max(safeHe.y, safeHe.z)) * 2f);
            float diamM = Mathf.Max(0.08f, Mathf.Min(safeHe.x, safeHe.z) * 2f);
            int islandId = _nextIslandId++;

            if (isCylinder)
            {
                pieceIdx = AddCylinderPieceInternal(
                    kind,
                    TimberWoodSpecies.Oak,
                    lenM,
                    diamM,
                    ToSysVec3(worldPos),
                    ToSysQuat(worldRot),
                    islandId,
                    materialId,
                    sharedVoxelMat);
            }
            else
            {
                pieceIdx = AddBoxPieceInternal(
                    kind,
                    TimberWoodSpecies.Oak,
                    safeHe * 2f,
                    ToSysVec3(worldPos),
                    ToSysQuat(worldRot),
                    islandId,
                    materialId,
                    sharedVoxelMat);
            }

            _pieces[pieceIdx].HalfExtents = ToSysVec3(safeHe);
            _pieceHalfExtents[pieceIdx] = safeHe;
            _pieces[pieceIdx].Flags &= unchecked((byte)~2);
            SetPieceStructuralMetadata(pieceIdx, (byte)role, (byte)MortarType.None, 0f, (byte)TemporarySupportFlags.None);

            _pieces[pieceIdx].State = RigidTimberState.DynamicActive;
            _pieces[pieceIdx].LinearVelocity = ToSysVec3(initialLinearVel);
            _pieces[pieceIdx].AngularVelocity = ToSysVec3(initialAngularVel);
            RegisterActiveDynamicPiece(pieceIdx);
            SyncPieceVisualLifecycle(pieceIdx, sharedVoxelMat);
            MarkStructureDirty();

            RevisionDiagnosticLogger.LogEvent(
                "[R2-GRAVITY]",
                nameof(TrySpawnDynamicFallingSchoolPiece),
                $"pieceIdx={pieceIdx} kind={kind} mat={materialId} pos=({worldPos.x:F2},{worldPos.y:F2},{worldPos.z:F2}) state=DynamicActive reason={reason}");
            return true;
        }

        /// <summary>
        /// Cok-ekollu plan (Tas/Tugla, Kemer, Betonarme, Celik Iskelet) hazir DAG dugumunu fiziksel dunyaya yerlestirir (0 B GC).
        /// </summary>
        private const int MaxSchoolTotalLivePieces = 24576;

        public bool TryPlaceArchitecturalSchoolPiece(
            Vector3 worldPos,
            Quaternion worldRot,
            Vector3 halfExtents,
            RigidTimberPieceKind kind,
            byte materialId,
            StructuralElementRole role,
            MortarType mortar,
            float cureRatio01,
            TemporarySupportFlags tempFlags,
            bool isGrounded,
            bool isCylinder,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Material? sharedVoxelMat,
            out int pieceIdx,
            bool deferStaticReeval = false)
        {
            pieceIdx = -1;
            if (_livePieceCount >= MaxSchoolTotalLivePieces) return false;

            _soilSampler.WorldChunks = worldChunks;
            Vector3 safeHe = new Vector3(
                Mathf.Max(0.025f, halfExtents.x),
                Mathf.Max(0.025f, halfExtents.y),
                Mathf.Max(0.025f, halfExtents.z));
            float lenM = Mathf.Max(0.10f, Mathf.Max(safeHe.x, Mathf.Max(safeHe.y, safeHe.z)) * 2f);
            float diamM = Mathf.Max(0.08f, Mathf.Min(safeHe.x, safeHe.z) * 2f);

            int islandId = _nextIslandId++;
            int maxDimIdx = -1;
            float bestNeighborDistSq = 1.6f * 1.6f;
            float reach = Mathf.Max(safeHe.x, Mathf.Max(safeHe.y, safeHe.z)) + 0.42f;
            float reachSq = reach * reach;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                RigidTimberState st = _pieces[i].State;
                if (st != RigidTimberState.StaticAnchored && st != RigidTimberState.PendingFastening) continue;
                Vector3 d = ToUnityVec3(_pieces[i].Position) - worldPos;
                float dSq = d.sqrMagnitude;
                if (dSq <= reachSq && dSq < bestNeighborDistSq && _pieces[i].IslandId > 0)
                {
                    bestNeighborDistSq = dSq;
                    maxDimIdx = i;
                }
            }
            if (maxDimIdx >= 0)
            {
                islandId = _pieces[maxDimIdx].IslandId;
            }

            if (isCylinder)
            {
                pieceIdx = AddCylinderPieceInternal(
                    kind, TimberWoodSpecies.Oak, lenM, diamM,
                    ToSysVec3(worldPos), ToSysQuat(worldRot), islandId, materialId, sharedVoxelMat);
            }
            else
            {
                pieceIdx = AddBoxPieceInternal(
                    kind, TimberWoodSpecies.Oak, safeHe * 2f,
                    ToSysVec3(worldPos), ToSysQuat(worldRot), islandId, materialId, sharedVoxelMat);
            }

            _pieces[pieceIdx].HalfExtents = ToSysVec3(safeHe);
            _pieceHalfExtents[pieceIdx] = safeHe;
            bool allowGroundAnchor = isGrounded &&
                                     kind != RigidTimberPieceKind.Plank &&
                                     kind != RigidTimberPieceKind.RoofSheathing &&
                                     kind != RigidTimberPieceKind.SteelDeck &&
                                     kind != RigidTimberPieceKind.Rafter &&
                                     kind != RigidTimberPieceKind.FormworkPanel &&
                                     kind != RigidTimberPieceKind.ShoringProp &&
                                     kind != RigidTimberPieceKind.RebarCage &&
                                     role != StructuralElementRole.RebarColumnCage;
            if (allowGroundAnchor)
            {
                _pieces[pieceIdx].Flags |= 2;
                if (kind == RigidTimberPieceKind.Post)
                {
                    _soilProfiles[pieceIdx] = SoilEmbedmentEvaluator.BuildUniformEmbeddedProfile(
                        in _pieces[pieceIdx], 0.65f, materialId, compactionFactor: 0.92f, hasStoneCollar: true);
                }
            }

            SetPieceStructuralMetadata(pieceIdx, (byte)role, (byte)mortar, cureRatio01, (byte)tempFlags);

            TimberJoineryKind joinery = mortar == MortarType.PortlandConcrete
                ? TimberJoineryKind.ConcreteMonolithicPour
                : (kind is RigidTimberPieceKind.SteelHBeam or RigidTimberPieceKind.SteelDeck or RigidTimberPieceKind.ShoringProp
                    ? TimberJoineryKind.SteelTorqueBolt
                    : (mortar == MortarType.Lime || mortar == MortarType.Horasan
                        ? TimberJoineryKind.MortarBonded
                        : TimberJoineryKind.IronNailed));

            int addedBonds = 0;
            for (int i = 0; i < _pieceCount && addedBonds < 16; i++)
            {
                if (i == pieceIdx || _pieceRemoved[i] != 0) continue;
                RigidTimberState st = _pieces[i].State;
                if (st != RigidTimberState.StaticAnchored && st != RigidTimberState.PendingFastening) continue;
                Vector3 otherPos = ToUnityVec3(_pieces[i].Position);
                if ((otherPos - worldPos).sqrMagnitude > reachSq) continue;
                Vector3 contact = (otherPos + worldPos) * 0.5f;
                StructuralBondLoadRole bondRole = ClassifyStructuralBondLoadRole(i, pieceIdx, ToSysVec3(contact), SysVec3.UnitY);
                AddBondInternalWithRole(i, pieceIdx, joinery, Mathf.Max(0.14f, diamM), ToSysVec3(contact), SysVec3.UnitY, bondRole);
                addedBonds++;
            }

            MarkIslandDirty(islandId);
            MarkStructureDirty();
            if (!deferStaticReeval)
            {
                ReevaluateStaticEquilibrium(worldChunks);
                FlushDirtyStaticTimberChunks(sharedVoxelMat, maxChunksBudget: 1);
            }
            return true;
        }

        /// <summary>
        /// Faz R7.5 (BUG-1B): Kirli statik ada sayisi (0 B GC).
        /// </summary>
        public int DirtyIslandCount => _dirtyIslandIds.Count;

        /// <summary>
        /// Faz R7.5 (BUG-1B): Toplu (batch) yerlestirme sonrasi kirli adalari tek seferde statik dengeye sokar (0 B GC).
        /// </summary>
        public int ReevaluateDirtyStaticEquilibrium(Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            return ReevaluateStaticEquilibrium(worldChunks);
        }

        /// <summary>
        /// Faz R7.5 (BUG-3): Oyuncunun nisangahi altindaki parcanin evrensel siva/badanaya uygun bir duvar olup olmadigini kontrol eder (0 B GC).
        /// </summary>
        public bool IsAimingAtPlasterableWallPiece(Ray camRay, float maxDist = 5.5f)
        {
            if (!TryRaycastAimedPiece(camRay, maxDist, out int pieceIdx, out _)) return false;
            return IsUniversalPlasterWallPiece(pieceIdx, allowHorizontalConcreteSlab: true);
        }

        /// <summary>
        /// [F2] Coklu ekol plan ciktilari (_emittedElements) uzerinden secili 1..10 asamadaki tum elemanlari
        /// tek adada topluca (0 per-piece Reeval/Flush takilmasi olmadan) fiziksel dunyaya yerlestirir (0 B GC).
        /// </summary>
        public int SpawnStagedSchoolHouseFromEmits(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            int stage,
            IReadOnlyList<PlanElementEmit>? elements,
            float buildingBaseY,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Material? sharedVoxelMat)
        {
            if (stage < 3 || elements == null || elements.Count == 0) return 0;

            static Vector3 ComputeWorldAabbHalf(Quaternion rot, Vector3 he)
            {
                Vector3 ax = rot * Vector3.right;
                Vector3 ay = rot * Vector3.up;
                Vector3 az = rot * Vector3.forward;
                return new Vector3(
                    Mathf.Abs(ax.x) * he.x + Mathf.Abs(ay.x) * he.y + Mathf.Abs(az.x) * he.z,
                    Mathf.Abs(ax.y) * he.x + Mathf.Abs(ay.y) * he.y + Mathf.Abs(az.y) * he.z,
                    Mathf.Abs(ax.z) * he.x + Mathf.Abs(ay.z) * he.y + Mathf.Abs(az.z) * he.z);
            }

            _soilSampler.WorldChunks = worldChunks;

            // 5N1K Hata #7: Betonarme bina spawninda radye taban alaninin (+0.35m pay) zemin vokselleri -1.60m'ye kadar otomatik kazilir!
            if (school == BuildingSchoolPlanKind.ReinforcedConcrete && !isSteelFrameVariant && worldChunks != null)
            {
                bool hasSlabBounds = false;
                float minX = 0f, maxX = 0f, minZ = 0f, maxZ = 0f;
                for (int i = 0; i < elements.Count; i++)
                {
                    if (elements[i].Kind != PlanElementKind.ConcreteFoundationSlab) continue;
                    Vector3 p = new Vector3(elements[i].Position.X, elements[i].Position.Y, elements[i].Position.Z);
                    Vector3 he = new Vector3(elements[i].HalfExtents.X, elements[i].HalfExtents.Y, elements[i].HalfExtents.Z);
                    if (!hasSlabBounds)
                    {
                        minX = p.x - he.x; maxX = p.x + he.x;
                        minZ = p.z - he.z; maxZ = p.z + he.z;
                        hasSlabBounds = true;
                    }
                    else
                    {
                        if (p.x - he.x < minX) minX = p.x - he.x;
                        if (p.x + he.x > maxX) maxX = p.x + he.x;
                        if (p.z - he.z < minZ) minZ = p.z - he.z;
                        if (p.z + he.z > maxZ) maxZ = p.z + he.z;
                    }
                }
                if (hasSlabBounds)
                {
                    int x0 = Mathf.FloorToInt(minX - 0.35f);
                    int x1 = Mathf.CeilToInt(maxX + 0.35f);
                    int z0 = Mathf.FloorToInt(minZ - 0.35f);
                    int z1 = Mathf.CeilToInt(maxZ + 0.35f);
                    int yBot = Mathf.Clamp(Mathf.FloorToInt(buildingBaseY - ReinforcedConcretePlanEmitter.FoundationPitDepthM), 1, 250);
                    int yTop = Mathf.Clamp(Mathf.CeilToInt(buildingBaseY - 0.05f), yBot, 250);
                    for (int gx = x0; gx <= x1; gx++)
                    {
                        int cx = gx >> 4;
                        int lx = gx - (cx << 4);
                        for (int gz = z0; gz <= z1; gz++)
                        {
                            int cz = gz >> 4;
                            if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;
                            int lz = gz - (cz << 4);
                            for (int gy = yBot; gy <= yTop; gy++)
                            {
                                vox[(gy << 8) | (lz << 4) | lx] = 0u;
                            }
                        }
                    }
                }
            }

            int islandId = _nextIslandId++;
            int[] batchIndices = new int[elements.Count];
            Vector3[] batchPos = new Vector3[elements.Count];
            Vector3[] batchHalf = new Vector3[elements.Count];
            int[] bondCounts = new int[elements.Count];
            int batchCount = 0;

            int totalEmits = elements.Count;
            int acceptedCount = 0;
            int rejectedUpperStoryCount = 0;
            int rebarCount = 0;
            int columnCount = 0;

            for (int i = 0; i < elements.Count; i++)
            {
                if (_livePieceCount >= MaxSchoolTotalLivePieces) break;

                PlanElementEmit el = elements[i];
                bool allowed = SchoolStagingStageFilter.ShouldSpawnElementAtStage(school, isSteelFrameVariant, stage, in el, buildingBaseY);
                // R2.2B derinlik korumasi: Asama 3'te hicbir ust kat (StoryIndex > 0) donati/kolon/kalip/ayak havada dogamaz!
                if (allowed && stage == 3 && el.StoryIndex > 0 &&
                    (el.Kind == PlanElementKind.RebarCage ||
                     el.Kind == PlanElementKind.ConcreteColumn ||
                     el.Kind == PlanElementKind.SteelHColumn ||
                     el.Kind == PlanElementKind.FormworkPanel ||
                     el.Kind == PlanElementKind.MasonryPier))
                {
                    allowed = false;
                }

                if (!allowed)
                {
                    if (el.StoryIndex > 0) rejectedUpperStoryCount++;
                    continue;
                }

                acceptedCount++;
                if (el.Kind == PlanElementKind.RebarCage)
                {
                    rebarCount++;
                }
                else if (el.Kind == PlanElementKind.ConcreteColumn ||
                         el.Kind == PlanElementKind.SteelHColumn ||
                         el.Kind == PlanElementKind.Post ||
                         el.Kind == PlanElementKind.MasonryPier)
                {
                    columnCount++;
                }

                ResolveSchoolEmitPieceSpec(
                    school,
                    isSteelFrameVariant,
                    in el,
                    out RigidTimberPieceKind kind,
                    out byte matId,
                    out StructuralElementRole role,
                    out MortarType mortar,
                    out float cureRatio01,
                    out TemporarySupportFlags tempFlags,
                    out bool isCylinder);

                Vector3 safeHe = new Vector3(
                    Mathf.Max(0.025f, el.HalfExtents.X),
                    Mathf.Max(0.025f, el.HalfExtents.Y),
                    Mathf.Max(0.025f, el.HalfExtents.Z));
                if (el.HalfExtents.LengthSquared() < 1e-6f)
                {
                    float rad = Mathf.Max(0.06f, el.DiameterM * 0.5f);
                    safeHe = new Vector3(rad, Mathf.Max(0.10f, el.LengthM * 0.5f), rad);
                }

                float lenM = Mathf.Max(0.10f, el.LengthM > 0.05f ? el.LengthM : Mathf.Max(safeHe.x, Mathf.Max(safeHe.y, safeHe.z)) * 2f);
                float diamM = Mathf.Max(0.08f, el.DiameterM > 0.04f ? el.DiameterM : Mathf.Min(safeHe.x, safeHe.z) * 2f);
                if (isCylinder)
                {
                    // AddCylinderPieceInternal yerel-Y ekseninde silindir uretir: yari boyut (diam/2, len/2, diam/2) olmali
                    safeHe = new Vector3(diamM * 0.5f, lenM * 0.5f, diamM * 0.5f);
                }

                Vector3 worldPos = new Vector3(el.Position.X, el.Position.Y, el.Position.Z);
                Quaternion worldRot = new Quaternion(el.Rotation.X, el.Rotation.Y, el.Rotation.Z, el.Rotation.W);

                int pIdx;
                if (isCylinder)
                {
                    pIdx = AddCylinderPieceInternal(
                        kind,
                        TimberWoodSpecies.Oak,
                        lenM,
                        diamM,
                        ToSysVec3(worldPos),
                        ToSysQuat(worldRot),
                        islandId,
                        matId,
                        sharedVoxelMat);
                }
                else
                {
                    pIdx = AddBoxPieceInternal(
                        kind,
                        TimberWoodSpecies.Oak,
                        safeHe * 2f,
                        ToSysVec3(worldPos),
                        ToSysQuat(worldRot),
                        islandId,
                        matId,
                        sharedVoxelMat);
                }

                _pieces[pIdx].HalfExtents = ToSysVec3(safeHe);
                _pieceHalfExtents[pIdx] = safeHe;

                Vector3 wHalf = ComputeWorldAabbHalf(worldRot, safeHe);
                float bottomY = worldPos.y - wHalf.y;
                bool isAtGroundBase = el.StoryIndex == 0 && bottomY <= buildingBaseY + 0.25f;
                bool grounded = el.Kind switch
                {
                    PlanElementKind.Post => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                    PlanElementKind.ConcreteColumn => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                    PlanElementKind.SteelHColumn => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                    PlanElementKind.ConcreteFoundationSlab => isAtGroundBase || (el.StoryIndex == 0 && el.IsGrounded),
                    PlanElementKind.MasonryPier => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                    PlanElementKind.MasonryWallBlock => isAtGroundBase && el.IsGrounded && school == BuildingSchoolPlanKind.StoneMasonry,
                    PlanElementKind.WallLog => isAtGroundBase && el.IsGrounded && school == BuildingSchoolPlanKind.LogCabinNotched,
                    _ => false
                };
                if (grounded)
                {
                    _pieces[pIdx].Flags |= 2;
                    if (kind == RigidTimberPieceKind.Post)
                    {
                        _soilProfiles[pIdx] = SoilEmbedmentEvaluator.BuildUniformEmbeddedProfile(
                            in _pieces[pIdx],
                            0.65f,
                            matId,
                            compactionFactor: 0.92f,
                            hasStoneCollar: true);
                    }
                }

                SetPieceStructuralMetadata(pIdx, (byte)role, (byte)mortar, cureRatio01, (byte)tempFlags);
                batchIndices[batchCount] = pIdx;
                batchPos[batchCount] = worldPos;
                batchHalf[batchCount] = wHalf;
                batchCount++;
            }

            if (batchCount == 0)
            {
                RevisionDiagnosticLogger.LogEvent(
                    "[R2-F2]",
                    nameof(SpawnStagedSchoolHouseFromEmits),
                    $"school={school} isSteel={isSteelFrameVariant} stage={stage} totalEmits={totalEmits} acceptedCount={acceptedCount} rejectedUpperStoryCount={rejectedUpperStoryCount} rebarCount={rebarCount} columnCount={columnCount}");
                return 0;
            }

            TimberJoineryKind defaultJoinery = school switch
            {
                BuildingSchoolPlanKind.ReinforcedConcrete when isSteelFrameVariant => TimberJoineryKind.SteelTorqueBolt,
                BuildingSchoolPlanKind.ReinforcedConcrete => TimberJoineryKind.ConcreteMonolithicPour,
                BuildingSchoolPlanKind.StoneMasonry => TimberJoineryKind.MortarBonded,
                BuildingSchoolPlanKind.LogCabinNotched => TimberJoineryKind.SaddleNotch,
                _ => TimberJoineryKind.IronNailed
            };

            const float touchPadM = 0.18f;
            const int maxBondsPerPiece = 64;

            // Gecis A (Dusey oturma oncelikli) + Gecis B (Yatay/kemer yan temaslar): benzersiz ciftler (j < k)
            for (int pass = 0; pass < 2; pass++)
            {
                bool verticalOnly = pass == 0;
                for (int k = 0; k < batchCount; k++)
                {
                    int pIdx = batchIndices[k];
                    if (_pieceRemoved[pIdx] != 0 || bondCounts[k] >= maxBondsPerPiece) continue;

                    Vector3 posA = batchPos[k];
                    Quaternion rotA = ToUnityQuat(_pieces[pIdx].Rotation);
                    Vector3 wHalfA = batchHalf[k];
                    Vector3 heA = _pieceHalfExtents[pIdx];
                    float contactDiam = Mathf.Max(0.14f, Mathf.Min(heA.x, heA.z) * 2f);

                    TimberJoineryKind joinery = _pieces[pIdx].Kind switch
                    {
                        RigidTimberPieceKind.SteelHBeam or RigidTimberPieceKind.SteelDeck or RigidTimberPieceKind.ShoringProp => TimberJoineryKind.SteelTorqueBolt,
                        RigidTimberPieceKind.ConcreteElement => TimberJoineryKind.ConcreteMonolithicPour,
                        RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone => TimberJoineryKind.MortarBonded,
                        _ => defaultJoinery
                    };

                    for (int j = 0; j < k && bondCounts[k] < maxBondsPerPiece; j++)
                    {
                        if (bondCounts[j] >= maxBondsPerPiece) continue;
                        int otherIdx = batchIndices[j];
                        if (_pieceRemoved[otherIdx] != 0) continue;

                        Vector3 posB = batchPos[j];
                        Vector3 wHalfB = batchHalf[j];

                        float dx = Mathf.Abs(posA.x - posB.x);
                        if (dx > wHalfA.x + wHalfB.x + touchPadM) continue;
                        float dy = Mathf.Abs(posA.y - posB.y);
                        if (dy > wHalfA.y + wHalfB.y + touchPadM) continue;
                        float dz = Mathf.Abs(posA.z - posB.z);
                        if (dz > wHalfA.z + wHalfB.z + touchPadM) continue;

                        bool isVerticalContact = dy > 0.06f;
                        if (verticalOnly != isVerticalContact) continue;

                        if (!TryComputeObbTouchContact(
                                posA, rotA, heA,
                                posB, ToUnityQuat(_pieces[otherIdx].Rotation), _pieceHalfExtents[otherIdx],
                                touchPadM,
                                out Vector3 contact))
                        {
                            continue;
                        }
                        bool pIsRoofCover = _pieces[pIdx].Kind == RigidTimberPieceKind.RoofSheathing || _pieces[pIdx].Kind == RigidTimberPieceKind.SteelDeck;
                        bool oIsRoofCover = _pieces[otherIdx].Kind == RigidTimberPieceKind.RoofSheathing || _pieces[otherIdx].Kind == RigidTimberPieceKind.SteelDeck;
                        bool pIsThin = _pieces[pIdx].Kind == RigidTimberPieceKind.Plank || pIsRoofCover;
                        bool oIsThin = _pieces[otherIdx].Kind == RigidTimberPieceKind.Plank || oIsRoofCover;

                        // Yapisal tasiyiciya (Mertek/Mahya/Kiris/Direk/Kutuk/Tas/Beton/Celik) oturan doseme/cati kaplamasi daima yuk tasir;
                        // cati kaplama panelleri kendi aralarinda yalnizca yanal dikis (LateralStitchOnly) bagina sahiptir.
                        StructuralBondLoadRole bondRole = ((pIsThin && oIsThin && !isVerticalContact) || (pIsRoofCover && oIsRoofCover))
                            ? StructuralBondLoadRole.LateralStitchOnly
                            : StructuralBondLoadRole.LoadBearingVerticalOrSeat;

                        AddBondInternalWithRole(otherIdx, pIdx, joinery, contactDiam, ToSysVec3(contact), SysVec3.UnitY, bondRole);
                        bondCounts[k]++;
                        bondCounts[j]++;
                    }
                }
            }

            MarkIslandDirty(islandId);
            MarkStructureDirty();
            ReevaluateStaticEquilibrium(worldChunks);
            if (stage >= 9 && batchCount > 0)
            {
                Vector3 minP = batchPos[0];
                Vector3 maxP = batchPos[0];
                for (int b = 1; b < batchCount; b++)
                {
                    Vector3 bp = batchPos[b];
                    if (bp.x < minP.x) minP.x = bp.x;
                    if (bp.y < minP.y) minP.y = bp.y;
                    if (bp.z < minP.z) minP.z = bp.z;
                    if (bp.x > maxP.x) maxP.x = bp.x;
                    if (bp.y > maxP.y) maxP.y = bp.y;
                    if (bp.z > maxP.z) maxP.z = bp.z;
                }
                Vector3 finishCenter = (minP + maxP) * 0.5f;
                float finishRadius = Mathf.Max(6.0f, new Vector2(maxP.x - minP.x, maxP.z - minP.z).magnitude * 0.65f + 2.5f);
                if (stage == 9)
                {
                    ApplyStagedPlasterAndPaintFinish(
                        finishCenter,
                        finishRadius,
                        (byte)WallPlasterStage.ClayStrawPlasterCured,
                        0);
                }
                else
                {
                    byte defaultPaint = school switch
                    {
                        BuildingSchoolPlanKind.ReinforcedConcrete => (byte)7, // PlasterPaintCream
                        BuildingSchoolPlanKind.StoneMasonry => (byte)7,       // PlasterPaintCream
                        _ => (byte)1                                          // PlasterPaintWhite
                    };
                    ApplyStagedPlasterAndPaintFinish(
                        finishCenter,
                        finishRadius,
                        (byte)WallPlasterStage.LimeWashedPlaster,
                        defaultPaint);
                }
            }
            FlushDirtyStaticTimberChunks(sharedVoxelMat, maxChunksBudget: 64);
            SyncBuiltArchitectLaddersToSiteRigCtrl(SiteRigControllerRef);
            RevisionDiagnosticLogger.LogEvent(
                "[R2-F2]",
                nameof(SpawnStagedSchoolHouseFromEmits),
                $"school={school} isSteel={isSteelFrameVariant} stage={stage} totalEmits={totalEmits} acceptedCount={acceptedCount} rejectedUpperStoryCount={rejectedUpperStoryCount} rebarCount={rebarCount} columnCount={columnCount}");
            return batchCount;
        }

        /// <summary>
        /// Devir #126: [F2] Gercek parca parca canli insa (0->10) icin yeni bir yapi adasi acar (hicbir parcayi silmez!).
        /// </summary>
        public int AllocateLiveBuildIslandId() => _nextIslandId++;

        /// <summary>
        /// Devir #126: Tek bir PlanElementEmit elemanini sahneyi silmeden aktif adaya ekler ve mevcut parcalara baglar.
        /// </summary>
        public bool SpawnIncrementalSchoolEmitPiece(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            in PlanElementEmit el,
            float buildingBaseY,
            int islandId,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Material? sharedVoxelMat,
            out int spawnedPieceIdx,
            out Vector3 pieceWorldPos)
        {
            spawnedPieceIdx = -1;
            pieceWorldPos = Vector3.zero;
            if (_livePieceCount >= MaxSchoolTotalLivePieces) return false;

            static Vector3 ComputeWorldAabbHalf(Quaternion rot, Vector3 he)
            {
                Vector3 ax = rot * Vector3.right;
                Vector3 ay = rot * Vector3.up;
                Vector3 az = rot * Vector3.forward;
                return new Vector3(
                    Mathf.Abs(ax.x) * he.x + Mathf.Abs(ay.x) * he.y + Mathf.Abs(az.x) * he.z,
                    Mathf.Abs(ax.y) * he.x + Mathf.Abs(ay.y) * he.y + Mathf.Abs(az.y) * he.z,
                    Mathf.Abs(ax.z) * he.x + Mathf.Abs(ay.z) * he.y + Mathf.Abs(az.z) * he.z);
            }

            _soilSampler.WorldChunks = worldChunks;
            ResolveSchoolEmitPieceSpec(
                school,
                isSteelFrameVariant,
                in el,
                out RigidTimberPieceKind kind,
                out byte matId,
                out StructuralElementRole role,
                out MortarType mortar,
                out float cureRatio01,
                out TemporarySupportFlags tempFlags,
                out bool isCylinder);

            Vector3 safeHe = new Vector3(
                Mathf.Max(0.025f, el.HalfExtents.X),
                Mathf.Max(0.025f, el.HalfExtents.Y),
                Mathf.Max(0.025f, el.HalfExtents.Z));
            if (el.HalfExtents.LengthSquared() < 1e-6f)
            {
                float rad = Mathf.Max(0.06f, el.DiameterM * 0.5f);
                safeHe = new Vector3(rad, Mathf.Max(0.10f, el.LengthM * 0.5f), rad);
            }

            float lenM = Mathf.Max(0.10f, el.LengthM > 0.05f ? el.LengthM : Mathf.Max(safeHe.x, Mathf.Max(safeHe.y, safeHe.z)) * 2f);
            float diamM = Mathf.Max(0.08f, el.DiameterM > 0.04f ? el.DiameterM : Mathf.Min(safeHe.x, safeHe.z) * 2f);
            if (isCylinder)
            {
                safeHe = new Vector3(diamM * 0.5f, lenM * 0.5f, diamM * 0.5f);
            }

            Vector3 worldPos = new Vector3(el.Position.X, el.Position.Y, el.Position.Z);
            Quaternion worldRot = new Quaternion(el.Rotation.X, el.Rotation.Y, el.Rotation.Z, el.Rotation.W);
            pieceWorldPos = worldPos;

            int pIdx = isCylinder
                ? AddCylinderPieceInternal(kind, TimberWoodSpecies.Oak, lenM, diamM, ToSysVec3(worldPos), ToSysQuat(worldRot), islandId, matId, sharedVoxelMat)
                : AddBoxPieceInternal(kind, TimberWoodSpecies.Oak, safeHe * 2f, ToSysVec3(worldPos), ToSysQuat(worldRot), islandId, matId, sharedVoxelMat);

            _pieces[pIdx].HalfExtents = ToSysVec3(safeHe);
            _pieceHalfExtents[pIdx] = safeHe;

            Vector3 wHalf = ComputeWorldAabbHalf(worldRot, safeHe);
            float bottomY = worldPos.y - wHalf.y;
            bool isAtGroundBase = el.StoryIndex == 0 && bottomY <= buildingBaseY + 0.25f;
            bool grounded = el.Kind switch
            {
                PlanElementKind.Post => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                PlanElementKind.ConcreteColumn => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                PlanElementKind.RebarCage => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                PlanElementKind.SteelHColumn => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                PlanElementKind.ConcreteFoundationSlab => isAtGroundBase || (el.StoryIndex == 0 && el.IsGrounded),
                PlanElementKind.MasonryPier => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                PlanElementKind.MasonryWallBlock => isAtGroundBase && el.IsGrounded && school == BuildingSchoolPlanKind.StoneMasonry,
                PlanElementKind.WallLog => isAtGroundBase && el.IsGrounded && school == BuildingSchoolPlanKind.LogCabinNotched,
                _ => false
            };
            if (grounded)
            {
                _pieces[pIdx].Flags |= 2;
                if (kind == RigidTimberPieceKind.Post)
                {
                    _soilProfiles[pIdx] = SoilEmbedmentEvaluator.BuildUniformEmbeddedProfile(
                        in _pieces[pIdx], 0.65f, matId, compactionFactor: 0.92f, hasStoneCollar: true);
                }
            }

            SetPieceStructuralMetadata(pIdx, (byte)role, (byte)mortar, cureRatio01, (byte)tempFlags);

            // Ayni adadaki en yakin komsu parcalarla gercek yapisal bag olustur
            TimberJoineryKind defaultJoinery = school switch
            {
                BuildingSchoolPlanKind.ReinforcedConcrete when isSteelFrameVariant => TimberJoineryKind.SteelTorqueBolt,
                BuildingSchoolPlanKind.ReinforcedConcrete => TimberJoineryKind.ConcreteMonolithicPour,
                BuildingSchoolPlanKind.StoneMasonry => TimberJoineryKind.MortarBonded,
                BuildingSchoolPlanKind.LogCabinNotched => TimberJoineryKind.SaddleNotch,
                _ => TimberJoineryKind.IronNailed
            };
            TimberJoineryKind joinery = _pieces[pIdx].Kind switch
            {
                RigidTimberPieceKind.SteelHBeam or RigidTimberPieceKind.SteelDeck or RigidTimberPieceKind.ShoringProp => TimberJoineryKind.SteelTorqueBolt,
                RigidTimberPieceKind.ConcreteElement => TimberJoineryKind.ConcreteMonolithicPour,
                RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone => TimberJoineryKind.MortarBonded,
                _ => defaultJoinery
            };

            const float touchPadM = 0.30f;
            bool selfIsTemp = kind == RigidTimberPieceKind.FormworkPanel || kind == RigidTimberPieceKind.ShoringProp;
            int addedBonds = 0;
            for (int otherIdx = 0; otherIdx < _pieceCount && addedBonds < 24; otherIdx++)
            {
                if (otherIdx == pIdx || _pieceRemoved[otherIdx] != 0 || _pieces[otherIdx].IslandId != islandId) continue;
                if (!selfIsTemp && (_pieces[otherIdx].Kind == RigidTimberPieceKind.FormworkPanel || _pieces[otherIdx].Kind == RigidTimberPieceKind.ShoringProp)) continue;
                Vector3 posB = ToUnityVec3(_pieces[otherIdx].Position);
                Quaternion rotB = ToUnityQuat(_pieces[otherIdx].Rotation);
                Vector3 wHalfB = ComputeWorldAabbHalf(rotB, _pieceHalfExtents[otherIdx]);
                if (Mathf.Abs(worldPos.x - posB.x) > wHalf.x + wHalfB.x + touchPadM) continue;
                if (Mathf.Abs(worldPos.y - posB.y) > wHalf.y + wHalfB.y + touchPadM) continue;
                if (Mathf.Abs(worldPos.z - posB.z) > wHalf.z + wHalfB.z + touchPadM) continue;

                float contactDiam = Mathf.Max(0.14f, Mathf.Min(safeHe.x, safeHe.z) * 2f);
                Vector3 contact = (worldPos + posB) * 0.5f;
                AddBondInternalWithRole(otherIdx, pIdx, joinery, contactDiam, ToSysVec3(contact), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                addedBonds++;
            }

            // Canli insa sirasinda yarim kalmis yapinin etrafa sacilmamasi icin yeni yerlestirilen parca statik sabit tutulur;
            // tum kat/bina baglandiktan sonra ReevaluateStaticEquilibrium gercek dengeyi degerlendirir!
            _pieces[pIdx].State = RigidTimberState.StaticAnchored;
            MarkIslandDirty(islandId);
            MarkStructureDirty();
            spawnedPieceIdx = pIdx;
            return true;
        }

        /// <summary>
        /// Devir #126: Canli insa adim/asama sonunda mesh ve merdiven senkronunu tazeler (yapiyi silmeden).
        /// </summary>
        public void FlushIncrementalLiveBuild(int islandId, Material? sharedVoxelMat, Dictionary<(int cx, int cz), uint[]>? worldChunks, bool reevaluateEquilibrium)
        {
            if (reevaluateEquilibrium)
            {
                MarkIslandDirty(islandId);
                ReevaluateStaticEquilibrium(worldChunks);
            }
            FlushDirtyStaticTimberChunks(sharedVoxelMat, maxChunksBudget: 32);
            SyncBuiltArchitectLaddersToSiteRigCtrl(SiteRigControllerRef);
        }

        private static bool TryComputeObbTouchContact(
            Vector3 posA, Quaternion rotA, Vector3 heA,
            Vector3 posB, Quaternion rotB, Vector3 heB,
            float padM,
            out Vector3 contactWorld)
        {
            Quaternion invA = Quaternion.Inverse(rotA);
            Quaternion invB = Quaternion.Inverse(rotB);
            Vector3 ptA = posA;
            Vector3 ptB = posB;

            for (int iter = 0; iter < 4; iter++)
            {
                Vector3 locA = invA * (ptB - posA);
                locA.x = Mathf.Clamp(locA.x, -heA.x, heA.x);
                locA.y = Mathf.Clamp(locA.y, -heA.y, heA.y);
                locA.z = Mathf.Clamp(locA.z, -heA.z, heA.z);
                ptA = posA + (rotA * locA);

                Vector3 locB = invB * (ptA - posB);
                locB.x = Mathf.Clamp(locB.x, -heB.x, heB.x);
                locB.y = Mathf.Clamp(locB.y, -heB.y, heB.y);
                locB.z = Mathf.Clamp(locB.z, -heB.z, heB.z);
                ptB = posB + (rotB * locB);
            }

            if ((ptA - ptB).sqrMagnitude > padM * padM)
            {
                contactWorld = default;
                return false;
            }

            contactWorld = (ptA + ptB) * 0.5f;
            return true;
        }

        private static void ResolveSchoolEmitPieceSpec(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            in PlanElementEmit el,
            out RigidTimberPieceKind rKind,
            out byte matId,
            out StructuralElementRole role,
            out MortarType mortar,
            out float cure01,
            out TemporarySupportFlags tempFlags,
            out bool isCyl)
        {
            switch (el.Kind)
            {
                case PlanElementKind.MasonryWallBlock:
                    rKind = RigidTimberPieceKind.MasonryBlock;
                    matId = school == BuildingSchoolPlanKind.ReinforcedConcrete
                        ? MaterialIdCatalog.FiredClayBrick
                        : MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.AshlarMasonryWall;
                    mortar = MortarType.Lime;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    return;
                case PlanElementKind.MasonryPier:
                    rKind = RigidTimberPieceKind.MasonryBlock;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.AshlarMasonryWall;
                    mortar = MortarType.Lime;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    return;
                case PlanElementKind.ArchCenteringFrame:
                    rKind = RigidTimberPieceKind.FormworkPanel;
                    matId = MaterialIdCatalog.FormworkTimberBoard;
                    role = StructuralElementRole.WoodenArchCentering;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.TemporarySupport;
                    isCyl = false;
                    return;
                case PlanElementKind.ArchVoussoirStone:
                    rKind = RigidTimberPieceKind.ArchVoussoir;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.ArchVoussoir;
                    mortar = MortarType.Lime;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    return;
                case PlanElementKind.ArchKeystone:
                    rKind = RigidTimberPieceKind.ArchKeystone;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.ArchKeystone;
                    mortar = MortarType.Lime;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    return;
                case PlanElementKind.ConcreteFoundationSlab:
                case PlanElementKind.ConcreteSlabDeck:
                case PlanElementKind.ConcreteColumn:
                    rKind = RigidTimberPieceKind.ConcreteElement;
                    matId = MaterialIdCatalog.CuredReinforcedConcrete;
                    role = StructuralElementRole.TimberRingBeam;
                    mortar = MortarType.PortlandConcrete;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.IsVibratedConcrete;
                    isCyl = false;
                    return;
                case PlanElementKind.FormworkPanel:
                    rKind = RigidTimberPieceKind.FormworkPanel;
                    matId = MaterialIdCatalog.FormworkTimberBoard;
                    role = StructuralElementRole.ConcreteColumnFormwork;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.TemporarySupport;
                    isCyl = false;
                    return;
                case PlanElementKind.RebarCage:
                    rKind = RigidTimberPieceKind.ConcreteElement;
                    matId = MaterialIdCatalog.SteelRebarMesh;
                    role = StructuralElementRole.RebarColumnCage;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = true;
                    return;
                case PlanElementKind.ShoringProp:
                    rKind = RigidTimberPieceKind.ShoringProp;
                    matId = MaterialIdCatalog.Steel;
                    role = StructuralElementRole.TelescopicShoringProp;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.TemporarySupport;
                    isCyl = true;
                    return;
                case PlanElementKind.SteelHColumn:
                    rKind = RigidTimberPieceKind.SteelHBeam;
                    matId = MaterialIdCatalog.Steel;
                    role = StructuralElementRole.SteelHBeamColumn;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    return;
                case PlanElementKind.SteelXBrace:
                    rKind = RigidTimberPieceKind.SteelHBeam;
                    matId = MaterialIdCatalog.Steel;
                    role = StructuralElementRole.SteelXBrace;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = true;
                    return;
                case PlanElementKind.Post:
                    rKind = RigidTimberPieceKind.Post;
                    matId = MaterialIdCatalog.OakWood;
                    role = StructuralElementRole.TimberPost;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = true;
                    return;
                case PlanElementKind.WallLog:
                    rKind = RigidTimberPieceKind.Log;
                    matId = MaterialIdCatalog.OakWood;
                    role = StructuralElementRole.NotchedWallLog;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = true;
                    return;
                case PlanElementKind.FloorBeam:
                case PlanElementKind.RidgeOrTieBeam:
                    if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
                    {
                        rKind = isSteelFrameVariant ? RigidTimberPieceKind.SteelHBeam : RigidTimberPieceKind.ConcreteElement;
                        matId = isSteelFrameVariant ? MaterialIdCatalog.Steel : MaterialIdCatalog.CuredReinforcedConcrete;
                        role = isSteelFrameVariant ? StructuralElementRole.SteelHBeamColumn : StructuralElementRole.TimberRingBeam;
                        mortar = isSteelFrameVariant ? MortarType.None : MortarType.PortlandConcrete;
                        cure01 = 1f;
                        tempFlags = isSteelFrameVariant ? TemporarySupportFlags.None : TemporarySupportFlags.IsVibratedConcrete;
                        isCyl = false;
                    }
                    else
                    {
                        rKind = el.Kind == PlanElementKind.RidgeOrTieBeam ? RigidTimberPieceKind.RidgeBeam : RigidTimberPieceKind.Beam;
                        matId = MaterialIdCatalog.OakWood;
                        role = StructuralElementRole.TimberRingBeam;
                        mortar = MortarType.None;
                        cure01 = 1f;
                        tempFlags = TemporarySupportFlags.None;
                        isCyl = true;
                    }
                    return;
                case PlanElementKind.Rafter:
                    rKind = RigidTimberPieceKind.Rafter;
                    matId = MaterialIdCatalog.OakWood;
                    role = StructuralElementRole.InclinedRoofRafter;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = true;
                    return;
                case PlanElementKind.RoofSheathing:
                    if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
                    {
                        SysVec3 roofUp = SysVec3.Transform(SysVec3.UnitY, el.Rotation);
                        bool isSlopedRoof = el.Stage == PlanBuildStage.Stage4_RaftersAndRoof || MathF.Abs(roofUp.Y) < 0.985f;
                        if (isSlopedRoof)
                        {
                            rKind = isSteelFrameVariant ? RigidTimberPieceKind.SteelDeck : RigidTimberPieceKind.RoofSheathing;
                            matId = isSteelFrameVariant ? MaterialIdCatalog.CorrugatedSteelDeck : MaterialIdCatalog.RoofClayTile;
                            role = isSteelFrameVariant ? StructuralElementRole.CorrugatedMetalDeck : StructuralElementRole.RoofCoveringCourse;
                            mortar = MortarType.None;
                        }
                        else
                        {
                            rKind = RigidTimberPieceKind.ConcreteElement;
                            matId = isSteelFrameVariant ? MaterialIdCatalog.Steel : MaterialIdCatalog.CuredReinforcedConcrete;
                            role = StructuralElementRole.RoofCoveringCourse;
                            mortar = MortarType.PortlandConcrete;
                        }
                    }
                    else
                    {
                        rKind = RigidTimberPieceKind.RoofSheathing;
                        matId = school == BuildingSchoolPlanKind.StoneMasonry
                            ? MaterialIdCatalog.RoofClayTile
                            : MaterialIdCatalog.TimberShingleRoof;
                        role = StructuralElementRole.RoofCoveringCourse;
                        mortar = MortarType.None;
                    }
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    return;
                case PlanElementKind.FloorPlank:
                case PlanElementKind.VerticalLadderHatch:
                default:
                    rKind = RigidTimberPieceKind.Plank;
                    matId = MaterialIdCatalog.WoodPlank;
                    role = StructuralElementRole.TimberRingBeam;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    return;
            }
        }

        private static string GetFastenerDisplayNameTr(FastenerKind k) => k switch
        {
            FastenerKind.WroughtIronNail => "Dövme Demir Çivi",
            FastenerKind.WoodenPeg => "Meşe Kavela",
            FastenerKind.PlantFiberLashing => "Bitki Lifi Bağ",
            FastenerKind.WetMortar => "Islak Harç",
            FastenerKind.ChiselStoneDowel => "Taş Dübeli",
            FastenerKind.AxeGrooveNotch => "Balta Geçme Kertik",
            _ => "Bağlantı"
        };

        /// <summary>
        /// [K] Sokum oncesi hedefteki parcanin aktif baglarindan saglam/egik civi ve kirilan kavela sayisini hesaplar (0 B GC).
        /// </summary>
        public void PrepareAimedPieceDismantleSalvage(Vector3 rayOrigin, Vector3 rayDir, float maxDistMeters)
        {
            LastDismantleIntactNails = 0;
            LastDismantleBentNails = 0;
            LastDismantleShatteredPegs = 0;

            if (!TryRaycastAnyPiece(rayOrigin, rayDir, maxDistMeters, out int hitIdx, out _, out _, out _)) return;
            if (hitIdx < 0 || hitIdx >= _pieceCount || _pieceRemoved[hitIdx] != 0) return;

            uint pid = _pieces[hitIdx].PieceId;
            for (int b = 0; b < _bondCount; b++)
            {
                ref readonly CornerBond4Interface bond = ref _bonds[b];
                if (bond.IsActive == 0) continue;
                if (bond.PieceA != pid && bond.PieceB != pid) continue;

                uint seed = pid * 19349663u ^ (uint)(b * 73856093);
                FastenerCompatibilityMatrix.EvaluateDismantleSalvage(bond.Joinery, seed, out DismantleSalvageResult sal);
                if (sal.Shattered)
                {
                    LastDismantleShatteredPegs++;
                }
                else if (sal.SalvagedCount > 0)
                {
                    if (sal.IsIntactNail) LastDismantleIntactNails += sal.SalvagedCount;
                    else if (sal.IsBentNail) LastDismantleBentNails += sal.SalvagedCount;
                }
            }
        }

        public int WakeUnsupportedRestingPieces(Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _soilSampler.WorldChunks = worldChunks;
            if (_pieceCount <= 0) return 0;
            int woken = XpbdRigidTimberSolver.WakeUnsupportedRestingPieces(
                _pieces.AsSpan(0, _pieceCount),
                _soilSampler);
            if (woken > 0)
            {
                RebuildActiveDynamicPieceList();
                SyncAllPieceVisualLifecycles();
                MarkStructureDirty();
            }
            return woken;
        }

        public static bool HasActiveHandTool(HandToolAvailabilityFlags flags, HandToolAvailabilityFlags required)
            => (flags & required) == required;
    }
}
#endif
