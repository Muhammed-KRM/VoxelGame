#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Persistence;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Concrete;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Physics.Systems;
using Stratocraft.Voxel.Jobs;
using SysVec3 = System.Numerics.Vector3;
using SysQuat = System.Numerics.Quaternion;
#if UNITY_5_3_OR_NEWER
using Stratocraft.Core.Constants;
using Stratocraft.Physics.Diagnostics;
using Stratocraft.Voxel.Data;
using Stratocraft.WorldGen.Generators;
using Unity.Jobs;
using UnityEngine;
#endif

namespace Stratocraft.Character
{
    public sealed partial class Stage1RigidTimberBridge
    {
        /// <summary>
        /// Bir ahsap yapi parcasi yeni StaticAnchored durumuna yerlestirildiginde veya kilitlendiginde 0-GC tetiklenir.
        /// Parametreler: (worldX, worldY, worldZ, blueprintKind).
        /// </summary>
        public event Action<float, float, float, BlueprintPieceKind>? WorldPieceAnchored;

        /// <summary>
        /// StaticAnchored durumundaki bir parca sokuldugunde, kesildiginde veya dinamik dusmeye gectiginde 0-GC tetiklenir.
        /// Parametreler: (worldX, worldY, worldZ, blueprintKind).
        /// </summary>
        public event Action<float, float, float, BlueprintPieceKind>? WorldPieceDemolished;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static BlueprintPieceKind MapRigidKindToBlueprintKind(RigidTimberPieceKind kind) => kind switch
        {
            RigidTimberPieceKind.Post => BlueprintPieceKind.Post,
            RigidTimberPieceKind.Log => BlueprintPieceKind.WallLog,
            RigidTimberPieceKind.Beam => BlueprintPieceKind.FloorBeam,
            RigidTimberPieceKind.Plank => BlueprintPieceKind.FloorDeck,
            RigidTimberPieceKind.Rafter => BlueprintPieceKind.RoofSlope,
            RigidTimberPieceKind.RoofSheathing => BlueprintPieceKind.RoofSlope,
            RigidTimberPieceKind.TieBeam => BlueprintPieceKind.RidgeOrTieBeam,
            RigidTimberPieceKind.RidgeBeam => BlueprintPieceKind.RidgeOrTieBeam,
            RigidTimberPieceKind.Brace => BlueprintPieceKind.FloorBeam,
            _ => BlueprintPieceKind.WallLog
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void RaiseWorldPieceAnchored(float worldX, float worldY, float worldZ, RigidTimberPieceKind rigidKind)
        {
            WorldPieceAnchored?.Invoke(worldX, worldY, worldZ, MapRigidKindToBlueprintKind(rigidKind));
#if UNITY_5_3_OR_NEWER
            if (SiteRigControllerRef != null && IsArchitectLadderRelevantKind(rigidKind))
            {
                SyncBuiltArchitectLaddersToSiteRigCtrl(SiteRigControllerRef);
            }
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void RaiseWorldPieceDemolished(float worldX, float worldY, float worldZ, RigidTimberPieceKind rigidKind)
        {
            WorldPieceDemolished?.Invoke(worldX, worldY, worldZ, MapRigidKindToBlueprintKind(rigidKind));
#if UNITY_5_3_OR_NEWER
            if (SiteRigControllerRef != null && IsArchitectLadderRelevantKind(rigidKind))
            {
                SyncBuiltArchitectLaddersToSiteRigCtrl(SiteRigControllerRef);
            }
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool EvaluatePieceRainShelterPure(bool underRain, bool insideTarpaulinShed, bool hasOverheadRoofPiece)
            => !underRain || insideTarpaulinShed || hasOverheadRoofPiece;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsArchitectLadderRelevantKind(RigidTimberPieceKind rigidKind)
            => rigidKind is RigidTimberPieceKind.Beam
                or RigidTimberPieceKind.Plank
                or RigidTimberPieceKind.ConcreteElement
                or RigidTimberPieceKind.SteelHBeam;

        /// <summary>
        /// Katı bir ahşap yapı parçasının (OBB) düşey oyuncu silindiri ([playerFootY + bodyMinOffsetY .. playerFootY + bodyMaxOffsetY],
        /// yarıçap playerRadius) ile 3B kesişimini ve YALNIZCA yatay (XZ) minimum itme vektörünü hesaplar (0 B GC).
        /// Düşey eksenleri (|axis.Y| >= 0.72f — örn. yatay duvar kütüğünün rotAlongX'te X veya rotAlongZ'de Z ekseni)
        /// ASLA itme ekseni seçmez; böylece yatay itme düşürülüp duvarın içinden geçme %100 imkânsız olur.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryComputeHorizontalWallObbPushOut(
            System.Numerics.Vector3 pieceCenter,
            System.Numerics.Quaternion pieceRot,
            System.Numerics.Vector3 pieceHalfExtents,
            float playerFootX,
            float playerFootY,
            float playerFootZ,
            float playerRadius,
            float bodyMinOffsetY,
            float bodyMaxOffsetY,
            out float pushX,
            out float pushZ)
        {
            pushX = 0f;
            pushZ = 0f;

            float bodyMinY = playerFootY + bodyMinOffsetY;
            float bodyMaxY = playerFootY + bodyMaxOffsetY;
            if (bodyMaxY <= bodyMinY || playerRadius <= 1e-4f)
                return false;

            float qLenSq = pieceRot.LengthSquared();
            if (qLenSq > 1e-8f && MathF.Abs(qLenSq - 1f) > 1e-4f)
            {
                pieceRot = System.Numerics.Quaternion.Normalize(pieceRot);
            }

            var axX = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitX, pieceRot);
            var axY = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY, pieceRot);
            var axZ = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, pieceRot);

            // 1) Dünya uzayı dikey (Y) örtüşme kontrolü: zemin kirişleri (< bodyMinY) ve 2.0m kapı üstü lentoları (> bodyMaxY) serbest kalır!
            float worldHalfY = MathF.Abs(axX.Y) * pieceHalfExtents.X
                             + MathF.Abs(axY.Y) * pieceHalfExtents.Y
                             + MathF.Abs(axZ.Y) * pieceHalfExtents.Z;
            if (pieceCenter.Y + worldHalfY <= bodyMinY || pieceCenter.Y - worldHalfY >= bodyMaxY)
                return false;

            // 2) Hızlı & tam 2B daire-dikdörtgen çözümü: bir ekseni dikey olan tüm duvar kütükleri (rotAlongX/rotAlongZ), direkler ve kirişler!
            float absYx = MathF.Abs(axX.Y);
            float absYy = MathF.Abs(axY.Y);
            float absYz = MathF.Abs(axZ.Y);
            if (absYx >= 0.995f || absYy >= 0.995f || absYz >= 0.995f)
            {
                System.Numerics.Vector3 uAxis, vAxis;
                float hU, hV;
                if (absYx >= 0.995f)
                {
                    uAxis = axY; hU = pieceHalfExtents.Y;
                    vAxis = axZ; hV = pieceHalfExtents.Z;
                }
                else if (absYy >= 0.995f)
                {
                    uAxis = axX; hU = pieceHalfExtents.X;
                    vAxis = axZ; hV = pieceHalfExtents.Z;
                }
                else
                {
                    uAxis = axX; hU = pieceHalfExtents.X;
                    vAxis = axY; hV = pieceHalfExtents.Y;
                }

                float uLen = MathF.Sqrt(uAxis.X * uAxis.X + uAxis.Z * uAxis.Z);
                float vLen = MathF.Sqrt(vAxis.X * vAxis.X + vAxis.Z * vAxis.Z);
                if (uLen < 1e-4f || vLen < 1e-4f) return false;
                float ux = uAxis.X / uLen;
                float uz = uAxis.Z / uLen;
                float vx = vAxis.X / vLen;
                float vz = vAxis.Z / vLen;

                float rdx = playerFootX - pieceCenter.X;
                float rdz = playerFootZ - pieceCenter.Z;
                float locU = rdx * ux + rdz * uz;
                float locV = rdx * vx + rdz * vz;

                float clampedU = Math.Clamp(locU, -hU, hU);
                float clampedV = Math.Clamp(locV, -hV, hV);
                float offU = locU - clampedU;
                float offV = locV - clampedV;
                float distSq = offU * offU + offV * offV;
                if (distSq >= playerRadius * playerRadius)
                    return false;

                if (distSq > 1e-8f)
                {
                    float dist = MathF.Sqrt(distSq);
                    float pen = (playerRadius - dist) + 0.002f;
                    float dirU = offU / dist;
                    float dirV = offV / dist;
                    pushX = (ux * dirU + vx * dirV) * pen;
                    pushZ = (uz * dirU + vz * dirV) * pen;
                    return true;
                }

                // Kapsül merkezi doğrudan duvar/direk kesitinin içindeyse en kısa yatay eksenden dışarı at
                float penU = (hU + playerRadius) - MathF.Abs(locU);
                float penV = (hV + playerRadius) - MathF.Abs(locV);
                if (penU < penV)
                {
                    float sign = locU >= 0f ? 1f : -1f;
                    float d = penU + 0.002f;
                    pushX = ux * sign * d;
                    pushZ = uz * sign * d;
                }
                else
                {
                    float sign = locV >= 0f ? 1f : -1f;
                    float d = penV + 0.002f;
                    pushX = vx * sign * d;
                    pushZ = vz * sign * d;
                }
                return true;
            }

            // 3) Eğimli 3B parçalar (çapraz payanda / mertek vb.): düşey kapsül dilimi [bodyMinY..bodyMaxY] vs OBB kesin 3B testi
            float segH = bodyMaxY - bodyMinY;
            float dx = playerFootX - pieceCenter.X;
            float dy = bodyMinY - pieceCenter.Y;
            float dz = playerFootZ - pieceCenter.Z;

            float hLenSqX = axX.X * axX.X + axX.Z * axX.Z;
            float hLenSqY = axY.X * axY.X + axY.Z * axY.Z;
            float hLenSqZ = axZ.X * axZ.X + axZ.Z * axZ.Z;
            float hLenX = hLenSqX > 1e-8f ? MathF.Sqrt(hLenSqX) : 0f;
            float hLenY = hLenSqY > 1e-8f ? MathF.Sqrt(hLenSqY) : 0f;
            float hLenZ = hLenSqZ > 1e-8f ? MathF.Sqrt(hLenSqZ) : 0f;

            float extX = pieceHalfExtents.X + playerRadius * hLenX;
            float extY = pieceHalfExtents.Y + playerRadius * hLenY;
            float extZ = pieceHalfExtents.Z + playerRadius * hLenZ;

            float p0X = dx * axX.X + dy * axX.Y + dz * axX.Z;
            float dpX = axX.Y * segH;
            float p0Y = dx * axY.X + dy * axY.Y + dz * axY.Z;
            float dpY = axY.Y * segH;
            float p0Z = dx * axZ.X + dy * axZ.Y + dz * axZ.Z;
            float dpZ = axZ.Y * segH;

            float tMin = 0f;
            float tMax = 1f;

            if (MathF.Abs(dpX) < 1e-6f)
            {
                if (MathF.Abs(p0X) >= extX) return false;
            }
            else
            {
                float inv = 1f / dpX;
                float t0 = (-extX - p0X) * inv;
                float t1 = (extX - p0X) * inv;
                if (t0 > t1) { float tmp = t0; t0 = t1; t1 = tmp; }
                if (t0 > tMin) tMin = t0;
                if (t1 < tMax) tMax = t1;
                if (tMin >= tMax) return false;
            }

            if (MathF.Abs(dpY) < 1e-6f)
            {
                if (MathF.Abs(p0Y) >= extY) return false;
            }
            else
            {
                float inv = 1f / dpY;
                float t0 = (-extY - p0Y) * inv;
                float t1 = (extY - p0Y) * inv;
                if (t0 > t1) { float tmp = t0; t0 = t1; t1 = tmp; }
                if (t0 > tMin) tMin = t0;
                if (t1 < tMax) tMax = t1;
                if (tMin >= tMax) return false;
            }

            if (MathF.Abs(dpZ) < 1e-6f)
            {
                if (MathF.Abs(p0Z) >= extZ) return false;
            }
            else
            {
                float inv = 1f / dpZ;
                float t0 = (-extZ - p0Z) * inv;
                float t1 = (extZ - p0Z) * inv;
                if (t0 > t1) { float tmp = t0; t0 = t1; t1 = tmp; }
                if (t0 > tMin) tMin = t0;
                if (t1 < tMax) tMax = t1;
                if (tMin >= tMax) return false;
            }

            float tMid = 0.5f * (tMin + tMax);
            float locX = p0X + dpX * tMid;
            float locY = p0Y + dpY * tMid;
            float locZ = p0Z + dpZ * tMid;

            float bestHorizPush = float.MaxValue;
            float bestDirX = 0f;
            float bestDirZ = 0f;

            if (absYx < 0.72f && hLenX > 0.5f)
            {
                float hp = ((extX - MathF.Abs(locX)) / hLenX) + 0.002f;
                if (hp < bestHorizPush)
                {
                    float s = locX >= 0f ? 1f : -1f;
                    bestHorizPush = hp;
                    bestDirX = (axX.X / hLenX) * s;
                    bestDirZ = (axX.Z / hLenX) * s;
                }
            }
            if (absYy < 0.72f && hLenY > 0.5f)
            {
                float hp = ((extY - MathF.Abs(locY)) / hLenY) + 0.002f;
                if (hp < bestHorizPush)
                {
                    float s = locY >= 0f ? 1f : -1f;
                    bestHorizPush = hp;
                    bestDirX = (axY.X / hLenY) * s;
                    bestDirZ = (axY.Z / hLenY) * s;
                }
            }
            if (absYz < 0.72f && hLenZ > 0.5f)
            {
                float hp = ((extZ - MathF.Abs(locZ)) / hLenZ) + 0.002f;
                if (hp < bestHorizPush)
                {
                    float s = locZ >= 0f ? 1f : -1f;
                    bestHorizPush = hp;
                    bestDirX = (axZ.X / hLenZ) * s;
                    bestDirZ = (axZ.Z / hLenZ) * s;
                }
            }

            if (bestHorizPush >= float.MaxValue) return false;
            pushX = bestDirX * bestHorizPush;
            pushZ = bestDirZ * bestHorizPush;
            return true;
        }

        // =========================================================================
        // 5N1K Adim A.0b: Temiz BinaryFormatVersion = 7 Save/Load Codec (v1..v6 aktarimi YOK)
        // =========================================================================

        public const uint BinaryFormatMagic = 0x52544232u; // 'RTB2'
        public const int LegacyV2BinaryFormatVersion = 2;
        public const int LegacyV3BinaryFormatVersion = 3;
        public const int LegacyV4BinaryFormatVersion = 4;
        public const int LegacyV5BinaryFormatVersion = 5;
        public const int LegacyV6BinaryFormatVersion = 6;
        public const int MinSupportedBinaryFormatVersion = 7;
        public const int BinaryFormatVersion = 7;
        public const uint RevisionV4TailMagic = 0x52563453u; // 'RV4S'
        public const uint RevisionV5TailMagic = 0x52563553u; // 'RV5S'
        public const uint RevisionV6TailMagic = 0x52563653u; // 'RV6S'
        public const uint RevisionV7TailMagic = 0x52563753u; // 'RV7S'

        public static string FormatLegacyVersionWarning(int fileVersion)
            => $"⚠️ Eski sürüm kayıt (v{fileVersion}) yeni mekaniklerle uyumsuz — eski dünya verisi temizlenip temiz sürüm 7 dünya başlatıldı!";

        public const string CorruptV7SaveWarningMessage =
            "⚠️ Sürüm 7 kayıt dosyası bozuk — yükleme reddedildi, yedek veya temiz dünya başlatın!";

        public const string PieceCapPanelRubbleWarningMessage =
            "⚠️ Uyarı: Yapı Parça Tavanı (8192) — Panel bütün olarak moloz oldu!";

        public const int MaxActivePiecesCap = 8192;
        public const int ReserveHeadroomPieces = 256;
        public const int MaxSplitSafeActivePieces = MaxActivePiecesCap - ReserveHeadroomPieces;
        public const int MinFreePieceSlotsPoolCapacity = 512;
        public const float TwoPhaseWallSplitRadiusM = 4.5f;
        public const int TwoPhaseWallSplitMaxMergedRubblePiles = 12;
        public const int TwoPhaseWallSplitMinSubpieces = 4;
        public const int TwoPhaseWallSplitMaxSubpieces = 8;
        public const float TwoPhaseWallSplitBondFallbackRadiusM = 1.5f;

        /// <summary>
        /// 5N1K Adim A.0a: Parca tavanindaki 256 parcalik guvenlik boslugu korunarak bolunme yapilip yapilamayacagini kontrol eder.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CanSplitMacroWallPanelSafely(int currentActivePieceCount, out string warningMessage)
        {
            if (currentActivePieceCount < MaxSplitSafeActivePieces)
            {
                warningMessage = string.Empty;
                return true;
            }
            warningMessage = PieceCapPanelRubbleWarningMessage;
            return false;
        }

        /// <summary>
        /// 5N1K Adim A.0a: Iki fazli duvar bolunmesi sonrasi bag aktarim hedef alt parcasini secer:
        /// (1) dot(childNormal, bondNormal) &gt;= 0.5f en yakin alt parca,
        /// (2) yoksa mesafe &lt;= 1.5m en yakin alt parca,
        /// (3) yoksa -1 (bag koparilir ve ada yeniden hesaplanir).
        /// </summary>
        public static int SelectBondTransferChildIndex(
            ReadOnlySpan<SysVec3> childPositions,
            ReadOnlySpan<SysVec3> childNormals,
            SysVec3 bondAnchorPos,
            SysVec3 bondNormal)
        {
            int count = Math.Min(childPositions.Length, childNormals.Length);
            if (count <= 0) return -1;

            float normLenSq = bondNormal.LengthSquared();
            SysVec3 bn = normLenSq > 1e-8f ? SysVec3.Normalize(bondNormal) : SysVec3.UnitY;

            int bestAligned = -1;
            float bestAlignedDistSq = float.PositiveInfinity;
            int bestNearest = -1;
            float bestNearestDistSq = TwoPhaseWallSplitBondFallbackRadiusM * TwoPhaseWallSplitBondFallbackRadiusM;

            for (int i = 0; i < count; i++)
            {
                float distSq = SysVec3.DistanceSquared(childPositions[i], bondAnchorPos);
                if (distSq <= bestNearestDistSq)
                {
                    bestNearestDistSq = distSq;
                    bestNearest = i;
                }

                float cNormLenSq = childNormals[i].LengthSquared();
                if (cNormLenSq > 1e-8f)
                {
                    SysVec3 cn = SysVec3.Normalize(childNormals[i]);
                    if (SysVec3.Dot(cn, bn) >= 0.5f && distSq < bestAlignedDistSq)
                    {
                        bestAlignedDistSq = distSq;
                        bestAligned = i;
                    }
                }
            }

            return bestAligned >= 0 ? bestAligned : bestNearest;
        }

        /// <summary>
        /// 5N1K Alan 7: Load sonrasi chunk zemini tam oturmadan yanlis Ground Watchdog / OnTerrainVoxelChanged
        /// cokme kaskadini onlemek icin kilitlenen kare sayisi.
        /// </summary>
        public const int DefaultPostLoadWatchdogSuspendFrames = 3;

        /// <summary>
        /// Saf yardimci: Kalan yukleme-sonrasi kilit karesi varsa 1 dusurur ve true (kilitli) doner.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldSuspendWatchdogForLoad(ref int remainingFrames)
        {
            if (remainingFrames <= 0) return false;
            remainingFrames--;
            return true;
        }

        public const float MaxSerializedAirVoid01 = 0.35f;
        public const int MaxSerializedPiecesCap = 32768;
        public const int MaxSerializedBondsCap = 131072;
        public const int MaxSerializedCustomVerticesCap = 65535;
        public const int MaxSerializedCustomIndicesCap = 196605;
        public const int MaxSerializedRevisionListCap = 256;
        public const int StreamHeaderByteLength = 24;

        internal static bool HasRemainingStreamBytes(BinaryReader br, long requiredBytes)
        {
            if (requiredBytes <= 0) return true;
            Stream? s = br.BaseStream;
            if (s == null) return false;
            if (!s.CanSeek) return true;
            return (s.Length - s.Position) >= requiredBytes;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void WriteSysVec3(BinaryWriter w, SysVec3 v)
        {
            w.Write(v.X);
            w.Write(v.Y);
            w.Write(v.Z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void WriteSysQuat(BinaryWriter w, SysQuat q)
        {
            w.Write(q.X);
            w.Write(q.Y);
            w.Write(q.Z);
            w.Write(q.W);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static SysVec3 ReadSysVec3(BinaryReader r) => new SysVec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static SysQuat ReadSysQuat(BinaryReader r) => new SysQuat(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        public static void WriteStreamHeader(
            BinaryWriter bw,
            int formatVersion,
            uint nextPieceId,
            uint nextBondId,
            int nextIslandId,
            int activePieces)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));
            bw.Write(BinaryFormatMagic);
            bw.Write(formatVersion);
            bw.Write(nextPieceId);
            bw.Write(nextBondId);
            bw.Write(nextIslandId);
            bw.Write(activePieces);
        }

        public static bool TryReadAndValidateStreamHeader(
            BinaryReader? br,
            out int formatVersion,
            out uint nextPieceId,
            out uint nextBondId,
            out int nextIslandId,
            out int pieceCount,
            out BinarySaveReadStatus status)
        {
            formatVersion = 0;
            nextPieceId = 10000u;
            nextBondId = 1u;
            nextIslandId = 1;
            pieceCount = 0;

            if (br == null)
            {
                status = BinarySaveReadStatus.NullReader;
                return false;
            }

            if (!HasRemainingStreamBytes(br, StreamHeaderByteLength))
            {
                status = BinarySaveReadStatus.TruncatedHeader;
                return false;
            }

            try
            {
                uint magic = br.ReadUInt32();
                if (magic != BinaryFormatMagic)
                {
                    status = BinarySaveReadStatus.InvalidMagic;
                    return false;
                }

                int ver = br.ReadInt32();
                if (ver < 1 || ver > BinaryFormatVersion)
                {
                    status = BinarySaveReadStatus.UnsupportedVersion;
                    return false;
                }
                if (ver < MinSupportedBinaryFormatVersion)
                {
                    formatVersion = ver;
                    status = BinarySaveReadStatus.LegacyVersionResetRequired;
                    return false;
                }

                uint npId = br.ReadUInt32();
                uint nbId = br.ReadUInt32();
                int niId = br.ReadInt32();
                int rawCount = br.ReadInt32();
                if (rawCount < 0 || rawCount > MaxSerializedPiecesCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    return false;
                }

                long minBytesPerPiece = 336L; // v7: v6(335) + 1 byte StructuralMetaFlags
                if (!HasRemainingStreamBytes(br, ((long)rawCount * minBytesPerPiece) + 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    return false;
                }

                formatVersion = ver;
                nextPieceId = npId;
                nextBondId = nbId;
                nextIslandId = niId;
                pieceCount = rawCount;
                status = BinarySaveReadStatus.Success;
                return true;
            }
            catch (EndOfStreamException)
            {
                status = BinarySaveReadStatus.TruncatedHeader;
                return false;
            }
            catch (IOException)
            {
                status = BinarySaveReadStatus.TruncatedHeader;
                return false;
            }
        }

        public static void WritePieceBinaryRecord(
            BinaryWriter bw,
            in BridgePieceBinaryRecord rec,
            int formatVersion = BinaryFormatVersion)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));

            ref readonly RigidStructurePiece p = ref rec.Piece;
            bw.Write(p.PieceId);
            bw.Write(p.SplitParentId);
            bw.Write(p.IslandId);
            bw.Write((byte)p.State);
            bw.Write((byte)p.Kind);
            bw.Write((byte)p.Species);
            bw.Write((byte)p.NotchFlags);
            bw.Write(p.Flags);
            bw.Write(p.LengthM);
            bw.Write(p.DiameterM);
            bw.Write(p.MassKg);
            bw.Write(p.InvMass);
            WriteSysVec3(bw, p.Position);
            WriteSysQuat(bw, p.Rotation);
            WriteSysVec3(bw, p.LinearVelocity);
            WriteSysVec3(bw, p.AngularVelocity);
            WriteSysVec3(bw, p.InvInertiaLocal);
            WriteSysVec3(bw, p.HalfExtents);
            bw.Write(p.PlasticTiltRad);
            bw.Write(p.VisualSagMeters);
            bw.Write(p.Damage01);
            bw.Write(p.SleepTimerSec);

            ref readonly SoilEmbedProfile sp = ref rec.Soil;
            bw.Write(sp.PieceId);
            bw.Write(sp.EmbedDepthM);
            bw.Write(sp.DirDepthPosX);
            bw.Write(sp.DirDepthNegX);
            bw.Write(sp.DirDepthPosZ);
            bw.Write(sp.DirDepthNegZ);
            bw.Write(sp.DirSoilMatPosX);
            bw.Write(sp.DirSoilMatNegX);
            bw.Write(sp.DirSoilMatPosZ);
            bw.Write(sp.DirSoilMatNegZ);
            bw.Write(sp.CompactionFactor);
            bw.Write(sp.HasStoneCollar);
            bw.Write((byte)sp.LastDecision);
            bw.Write(sp.PivotDepthZr);
            bw.Write(sp.ResistMomentPosX);
            bw.Write(sp.ResistMomentNegX);
            bw.Write(sp.ResistMomentPosZ);
            bw.Write(sp.ResistMomentNegZ);
            bw.Write(sp.RotStiffnessPosX);
            bw.Write(sp.RotStiffnessNegX);
            bw.Write(sp.RotStiffnessPosZ);
            bw.Write(sp.RotStiffnessNegZ);
            bw.Write(sp.AsymmetricPushX);
            bw.Write(sp.AsymmetricPushZ);
            bw.Write(sp.LastDriveMomentNm);
            bw.Write(sp.LastEffectiveResistMomentNm);
            bw.Write(sp.LastWoodYieldMomentNm);
            bw.Write(sp.LastTiltAngleRad);
            bw.Write(sp.OverturnDirX);
            bw.Write(sp.OverturnDirZ);

            ref readonly PieceCarpentryProfile cp = ref rec.Carpentry;
            bw.Write(cp.GrooveSectorMask);
            bw.Write(cp.PendingSector);
            bw.Write(cp.PendingHits);
            bw.Write(cp.PendingActionKind);
            bw.Write(cp.EndSaddleNotchMask);
            bw.Write(cp.TenonEndMask);
            bw.Write(cp.ChinkedSeamMask);
            bw.Write(cp.TopSaddleAxisMask);
            bw.Write(cp.SideMortiseCount);
            for (int m = 0; m < 8; m++)
            {
                bw.Write(cp.GetMortiseLocalY(m));
                bw.Write(cp.GetMortiseSector(m));
            }

            bw.Write(rec.MaterialId);
            bw.Write(rec.GablePieceRole);
            bw.Write(rec.GableWattleState);
            bw.Write(rec.WallPlasterStage);
            bw.Write(rec.WallPlasterCure01);
            bw.Write(rec.InteriorRoleFlags);
            bw.Write(rec.PlankStripCount);

            if (formatVersion >= 3)
            {
                bw.Write(rec.StructuralRole);
                bw.Write(rec.MortarType);
                bw.Write(rec.CureRatio01);
                bw.Write(rec.MaturityDegSec);
                bw.Write(rec.TempFlags);
                bw.Write(rec.FillRatio01);
                bw.Write(rec.PaintColorId);
            }

            if (formatVersion >= 4)
            {
                bw.Write((byte)rec.ConcreteMix);
                bw.Write(rec.AirVoid01);
                short clampedPuddleIdx = (short)Math.Clamp((int)rec.LinkedSlurryPuddleIdx, -1, ViscousConcreteSlurrySystem.MaxActivePuddles - 1);
                bw.Write(clampedPuddleIdx);
            }

            if (formatVersion >= 5)
            {
                byte spId = rec.WoodSpeciesId != 0 || rec.Piece.Species == TimberWoodSpecies.Willow
                    ? rec.WoodSpeciesId
                    : (byte)rec.Piece.Species;
                bw.Write(spId);
                bw.Write(rec.RealWidthM);
                bw.Write(rec.RealThicknessM);
                bw.Write(Math.Clamp(rec.Moisture01, 0f, 1f));
                bw.Write(Math.Clamp(rec.Decay01, 0f, 1f));
                bw.Write(Math.Clamp(rec.SawCutProgress01, 0f, 1f));
            }

            if (formatVersion >= 6)
            {
                bw.Write(rec.EnvDamageFlags);
                bw.Write(float.IsFinite(rec.PlacedAtGameSec) && rec.PlacedAtGameSec >= 0f ? rec.PlacedAtGameSec : 0f);
            }

            if (formatVersion >= 7)
            {
                bw.Write(rec.StructuralMetaFlags);
            }

            FacetedVoxelTriangle[]? customTris = rec.CustomLocalTris;
            if (customTris != null && customTris.Length > 0)
            {
                int safeTriCount = Math.Min(customTris.Length, 21845); // 21845 * 3 = 65535 max verts
                int vLen = safeTriCount * 3;
                bw.Write((byte)1);
                bw.Write(vLen);
                for (int ti = 0; ti < safeTriCount; ti++)
                {
                    ref readonly FacetedVoxelTriangle ft = ref customTris[ti];
                    bw.Write(ft.V0.X); bw.Write(ft.V0.Y); bw.Write(ft.V0.Z);
                    bw.Write(ft.Normal.X); bw.Write(ft.Normal.Y); bw.Write(ft.Normal.Z);
                    bw.Write(ft.MaterialId); bw.Write(ft.Temperature); bw.Write(ft.FacetShade); bw.Write(ft.AmbientOcclusion);

                    bw.Write(ft.V1.X); bw.Write(ft.V1.Y); bw.Write(ft.V1.Z);
                    bw.Write(ft.Normal.X); bw.Write(ft.Normal.Y); bw.Write(ft.Normal.Z);
                    bw.Write(ft.MaterialId); bw.Write(ft.Temperature); bw.Write(ft.FacetShade); bw.Write(ft.AmbientOcclusion);

                    bw.Write(ft.V2.X); bw.Write(ft.V2.Y); bw.Write(ft.V2.Z);
                    bw.Write(ft.Normal.X); bw.Write(ft.Normal.Y); bw.Write(ft.Normal.Z);
                    bw.Write(ft.MaterialId); bw.Write(ft.Temperature); bw.Write(ft.FacetShade); bw.Write(ft.AmbientOcclusion);
                }
                bw.Write(vLen);
                for (int idxVal = 0; idxVal < vLen; idxVal++)
                {
                    bw.Write(idxVal);
                }
            }
            else
            {
                bw.Write((byte)0);
            }
        }

        public static bool TryReadPieceBinaryRecord(
            BinaryReader br,
            int formatVersion,
            List<FacetedVoxelTriangle>? triScratch,
            out BridgePieceBinaryRecord rec,
            out BinarySaveReadStatus status)
        {
            rec = default;
            if (br == null)
            {
                status = BinarySaveReadStatus.NullReader;
                return false;
            }

            if (formatVersion < MinSupportedBinaryFormatVersion)
            {
                status = BinarySaveReadStatus.LegacyVersionResetRequired;
                return false;
            }

            long minPieceBytes = 336L;
            if (!HasRemainingStreamBytes(br, minPieceBytes))
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }

            try
            {
                rec.Piece = new RigidStructurePiece
                {
                    PieceId = br.ReadUInt32(),
                    SplitParentId = br.ReadUInt32(),
                    IslandId = br.ReadInt32(),
                    State = (RigidTimberState)br.ReadByte(),
                    Kind = (RigidTimberPieceKind)br.ReadByte(),
                    Species = (TimberWoodSpecies)br.ReadByte(),
                    NotchFlags = (TimberJoineryKind)br.ReadByte(),
                    Flags = br.ReadByte(),
                    LengthM = br.ReadSingle(),
                    DiameterM = br.ReadSingle(),
                    MassKg = br.ReadSingle(),
                    InvMass = br.ReadSingle(),
                    Position = ReadSysVec3(br),
                    Rotation = ReadSysQuat(br),
                    LinearVelocity = ReadSysVec3(br),
                    AngularVelocity = ReadSysVec3(br),
                    InvInertiaLocal = ReadSysVec3(br),
                    HalfExtents = ReadSysVec3(br),
                    PlasticTiltRad = br.ReadSingle(),
                    VisualSagMeters = br.ReadSingle(),
                    Damage01 = br.ReadSingle(),
                    SleepTimerSec = br.ReadSingle()
                };

                rec.Soil = new SoilEmbedProfile
                {
                    PieceId = br.ReadUInt32(),
                    EmbedDepthM = br.ReadSingle(),
                    DirDepthPosX = br.ReadSingle(),
                    DirDepthNegX = br.ReadSingle(),
                    DirDepthPosZ = br.ReadSingle(),
                    DirDepthNegZ = br.ReadSingle(),
                    DirSoilMatPosX = br.ReadByte(),
                    DirSoilMatNegX = br.ReadByte(),
                    DirSoilMatPosZ = br.ReadByte(),
                    DirSoilMatNegZ = br.ReadByte(),
                    CompactionFactor = br.ReadSingle(),
                    HasStoneCollar = br.ReadByte(),
                    LastDecision = (SoilEmbedDecision)br.ReadByte(),
                    PivotDepthZr = br.ReadSingle(),
                    ResistMomentPosX = br.ReadSingle(),
                    ResistMomentNegX = br.ReadSingle(),
                    ResistMomentPosZ = br.ReadSingle(),
                    ResistMomentNegZ = br.ReadSingle(),
                    RotStiffnessPosX = br.ReadSingle(),
                    RotStiffnessNegX = br.ReadSingle(),
                    RotStiffnessPosZ = br.ReadSingle(),
                    RotStiffnessNegZ = br.ReadSingle(),
                    AsymmetricPushX = br.ReadSingle(),
                    AsymmetricPushZ = br.ReadSingle(),
                    LastDriveMomentNm = br.ReadSingle(),
                    LastEffectiveResistMomentNm = br.ReadSingle(),
                    LastWoodYieldMomentNm = br.ReadSingle(),
                    LastTiltAngleRad = br.ReadSingle(),
                    OverturnDirX = br.ReadSingle(),
                    OverturnDirZ = br.ReadSingle()
                };

                var cp = new PieceCarpentryProfile
                {
                    GrooveSectorMask = br.ReadByte(),
                    PendingSector = br.ReadByte(),
                    PendingHits = br.ReadByte(),
                    PendingActionKind = br.ReadByte(),
                    EndSaddleNotchMask = br.ReadByte(),
                    TenonEndMask = br.ReadByte(),
                    ChinkedSeamMask = br.ReadByte(),
                    TopSaddleAxisMask = br.ReadByte(),
                    SideMortiseCount = 0
                };
                byte savedMortiseCount = Math.Min(br.ReadByte(), (byte)8);
                for (int m = 0; m < 8; m++)
                {
                    float my = br.ReadSingle();
                    byte ms = br.ReadByte();
                    if (m < savedMortiseCount)
                    {
                        cp.AddOrUpdateMortise(ms, my);
                    }
                }
                rec.Carpentry = cp;

                rec.MaterialId = br.ReadByte();
                rec.GablePieceRole = br.ReadByte();
                rec.GableWattleState = br.ReadByte();
                rec.WallPlasterStage = br.ReadByte();
                rec.WallPlasterCure01 = br.ReadSingle();
                rec.InteriorRoleFlags = br.ReadByte();
                byte stripCount = br.ReadByte();
                rec.PlankStripCount = stripCount == 0 ? (byte)1 : stripCount;

                // Graceful defaults for legacy formats
                rec.StructuralRole = 0;
                rec.MortarType = 0;
                rec.CureRatio01 = 1f;
                rec.MaturityDegSec = 0f;
                rec.TempFlags = 0;
                rec.FillRatio01 = 1f;
                rec.PaintColorId = 0;
                rec.ConcreteMix = ConcreteMixKind.None;
                rec.AirVoid01 = 0f;
                rec.LinkedSlurryPuddleIdx = -1;
                rec.WoodSpeciesId = (byte)rec.Piece.Species;
                rec.RealWidthM = rec.Piece.HalfExtents.X * 2f;
                rec.RealThicknessM = rec.Piece.HalfExtents.Z * 2f;
                rec.Moisture01 = (rec.Piece.Flags & 1) != 0 ? 0.12f : 0.35f;
                rec.Decay01 = 0f;
                rec.SawCutProgress01 = 0f;
                // Temiz v7: v1..v6 migrasyon/shim yok.
                rec.EnvDamageFlags = 0;
                rec.PlacedAtGameSec = 0f;
                rec.StructuralMetaFlags = 0;

                {
                    rec.StructuralRole = br.ReadByte();
                    rec.MortarType = br.ReadByte();
                    float rawCure = br.ReadSingle();
                    rec.CureRatio01 = float.IsFinite(rawCure) ? Math.Clamp(rawCure, 0f, 1f) : 1f;
                    float rawMat = br.ReadSingle();
                    rec.MaturityDegSec = float.IsFinite(rawMat) ? MathF.Max(0f, rawMat) : 0f;
                    rec.TempFlags = br.ReadByte();
                    float rawFill = br.ReadSingle();
                    rec.FillRatio01 = float.IsFinite(rawFill) ? Math.Clamp(rawFill, 0.20f, 1.0f) : 1.0f;
                    byte savedPaint = br.ReadByte();
                    rec.PaintColorId = savedPaint <= 8 ? savedPaint : (byte)0;
                }

                {
                    byte rawMix = br.ReadByte();
                    rec.ConcreteMix = rawMix <= (byte)ConcreteMixKind.HydraulicResonanceC40
                        ? (ConcreteMixKind)rawMix
                        : ConcreteMixKind.None;
                    float rawVoid = br.ReadSingle();
                    rec.AirVoid01 = float.IsFinite(rawVoid) ? Math.Clamp(rawVoid, 0f, MaxSerializedAirVoid01) : 0f;
                    short rawPuddleIdx = br.ReadInt16();
                    rec.LinkedSlurryPuddleIdx = (rawPuddleIdx >= -1 && rawPuddleIdx < ViscousConcreteSlurrySystem.MaxActivePuddles)
                        ? rawPuddleIdx
                        : (short)-1;
                }

                {
                    byte rawSp = br.ReadByte();
                    rec.WoodSpeciesId = rawSp < WoodSpeciesPhysicsLut.CanonicalSpeciesCount ? rawSp : (byte)rec.Piece.Species;
                    rec.Piece.Species = (TimberWoodSpecies)rec.WoodSpeciesId;
                    float rw = br.ReadSingle();
                    float rt = br.ReadSingle();
                    float rm = br.ReadSingle();
                    float rd = br.ReadSingle();
                    float rs = br.ReadSingle();
                    rec.RealWidthM = float.IsFinite(rw) && rw >= 0f ? rw : rec.Piece.HalfExtents.X * 2f;
                    rec.RealThicknessM = float.IsFinite(rt) && rt >= 0f ? rt : rec.Piece.HalfExtents.Z * 2f;
                    rec.Moisture01 = float.IsFinite(rm) ? Math.Clamp(rm, 0f, 1f) : 0.25f;
                    rec.Decay01 = float.IsFinite(rd) ? Math.Clamp(rd, 0f, 1f) : 0f;
                    rec.SawCutProgress01 = float.IsFinite(rs) ? Math.Clamp(rs, 0f, 1f) : 0f;
                }

                {
                    rec.EnvDamageFlags = br.ReadByte();
                    float rp = br.ReadSingle();
                    rec.PlacedAtGameSec = float.IsFinite(rp) && rp >= 0f ? rp : 0f;
                }

                {
                    rec.StructuralMetaFlags = br.ReadByte();
                }

                byte hasCustomMesh = br.ReadByte();
                if (hasCustomMesh != 0)
                {
                    if (!HasRemainingStreamBytes(br, 4L))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        return false;
                    }
                    int vCount = br.ReadInt32();
                    if (vCount < 0 || vCount > MaxSerializedCustomVerticesCap)
                    {
                        status = BinarySaveReadStatus.InvalidSectionCount;
                        return false;
                    }
                    if (!HasRemainingStreamBytes(br, ((long)vCount * 28L) + 4L))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        return false;
                    }

                    var verts = new SysVec3[vCount];
                    var norms = new SysVec3[vCount];
                    var colR = new byte[vCount];
                    var colG = new byte[vCount];
                    var colB = new byte[vCount];
                    var colA = new byte[vCount];
                    for (int vi = 0; vi < vCount; vi++)
                    {
                        verts[vi] = ReadSysVec3(br);
                        norms[vi] = ReadSysVec3(br);
                        colR[vi] = br.ReadByte();
                        colG[vi] = br.ReadByte();
                        colB[vi] = br.ReadByte();
                        colA[vi] = br.ReadByte();
                    }

                    int tCount = br.ReadInt32();
                    if (tCount < 0 || tCount > MaxSerializedCustomIndicesCap)
                    {
                        status = BinarySaveReadStatus.InvalidSectionCount;
                        return false;
                    }
                    if (!HasRemainingStreamBytes(br, (long)tCount * 4L))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        return false;
                    }

                    var tris = new int[tCount];
                    for (int ti = 0; ti < tCount; ti++)
                    {
                        tris[ti] = br.ReadInt32();
                    }

                    List<FacetedVoxelTriangle> scratch = triScratch ?? new List<FacetedVoxelTriangle>(Math.Max(4, tCount / 3));
                    scratch.Clear();
                    for (int ti = 0; ti + 2 < tCount; ti += 3)
                    {
                        int i0 = tris[ti];
                        int i1 = tris[ti + 1];
                        int i2 = tris[ti + 2];
                        if ((uint)i0 >= (uint)vCount || (uint)i1 >= (uint)vCount || (uint)i2 >= (uint)vCount)
                        {
                            continue;
                        }
                        SysVec3 nSum = norms[i0] + norms[i1] + norms[i2];
                        SysVec3 nAvg = nSum.LengthSquared() > 1e-8f ? SysVec3.Normalize(nSum) : SysVec3.UnitY;
                        scratch.Add(new FacetedVoxelTriangle
                        {
                            V0 = verts[i0],
                            V1 = verts[i1],
                            V2 = verts[i2],
                            Normal = nAvg,
                            MaterialId = colR[i0],
                            Temperature = colG[i0],
                            FacetShade = colB[i0],
                            AmbientOcclusion = colA[i0]
                        });
                    }

                    if (scratch.Count > 0)
                    {
                        var built = new FacetedVoxelTriangle[scratch.Count];
                        for (int ci = 0; ci < built.Length; ci++)
                        {
                            built[ci] = scratch[ci];
                        }
                        rec.CustomLocalTris = built;
                    }
                }

                status = BinarySaveReadStatus.Success;
                return true;
            }
            catch (EndOfStreamException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }
            catch (IOException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }
        }

        public static void WriteBondBinaryRecord(
            BinaryWriter bw,
            in CornerBond4Interface cb,
            int formatVersion = BinaryFormatVersion)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));
            bw.Write(cb.BondId);
            bw.Write(cb.PieceA);
            bw.Write(cb.PieceB);
            bw.Write((byte)cb.Joinery);
            if (formatVersion >= 2)
            {
                bw.Write((byte)cb.LoadRole);
            }
            bw.Write(cb.CornerBrokenMask);
            bw.Write(cb.IsActive);
            bw.Write(cb.ContactAreaM2);
            bw.Write(cb.ComplianceMPerN);
            bw.Write(cb.LastStressRatio01);
            WriteSysVec3(bw, cb.LocalA0); WriteSysVec3(bw, cb.LocalA1); WriteSysVec3(bw, cb.LocalA2); WriteSysVec3(bw, cb.LocalA3);
            WriteSysVec3(bw, cb.LocalB0); WriteSysVec3(bw, cb.LocalB1); WriteSysVec3(bw, cb.LocalB2); WriteSysVec3(bw, cb.LocalB3);
            bw.Write(cb.LambdaN0); bw.Write(cb.LambdaN1); bw.Write(cb.LambdaN2); bw.Write(cb.LambdaN3);
            bw.Write(cb.LambdaT0); bw.Write(cb.LambdaT1); bw.Write(cb.LambdaT2); bw.Write(cb.LambdaT3);
        }

        public static bool TryReadBondBinaryRecord(
            BinaryReader br,
            int formatVersion,
            out CornerBond4Interface cb,
            out BinarySaveReadStatus status)
        {
            cb = default;
            if (br == null)
            {
                status = BinarySaveReadStatus.NullReader;
                return false;
            }

            long minBondBytes = formatVersion >= 2 ? 156L : 155L;
            if (!HasRemainingStreamBytes(br, minBondBytes))
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }

            try
            {
                cb = new CornerBond4Interface
                {
                    BondId = br.ReadUInt32(),
                    PieceA = br.ReadUInt32(),
                    PieceB = br.ReadUInt32(),
                    Joinery = (TimberJoineryKind)br.ReadByte(),
                    LoadRole = formatVersion >= 2
                        ? (StructuralBondLoadRole)br.ReadByte()
                        : StructuralBondLoadRole.LoadBearingVerticalOrSeat,
                    CornerBrokenMask = br.ReadByte(),
                    IsActive = br.ReadByte(),
                    ContactAreaM2 = br.ReadSingle(),
                    ComplianceMPerN = br.ReadSingle(),
                    LastStressRatio01 = br.ReadSingle(),
                    LocalA0 = ReadSysVec3(br), LocalA1 = ReadSysVec3(br), LocalA2 = ReadSysVec3(br), LocalA3 = ReadSysVec3(br),
                    LocalB0 = ReadSysVec3(br), LocalB1 = ReadSysVec3(br), LocalB2 = ReadSysVec3(br), LocalB3 = ReadSysVec3(br),
                    LambdaN0 = br.ReadSingle(), LambdaN1 = br.ReadSingle(), LambdaN2 = br.ReadSingle(), LambdaN3 = br.ReadSingle(),
                    LambdaT0 = br.ReadSingle(), LambdaT1 = br.ReadSingle(), LambdaT2 = br.ReadSingle(), LambdaT3 = br.ReadSingle()
                };
                status = BinarySaveReadStatus.Success;
                return true;
            }
            catch (EndOfStreamException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }
            catch (IOException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }
        }

        public static void WriteBinarySnapshot(
            BinaryWriter bw,
            in BridgeBinarySaveSnapshot snapshot,
            int formatVersion = BinaryFormatVersion)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));
            if (formatVersion < 1 || formatVersion > BinaryFormatVersion)
            {
                throw new ArgumentOutOfRangeException(nameof(formatVersion));
            }

            BridgePieceBinaryRecord[]? pieces = snapshot.Pieces;
            int pieceCount = pieces != null ? pieces.Length : 0;
            WriteStreamHeader(
                bw,
                formatVersion,
                snapshot.NextPieceId == 0u ? 10000u : snapshot.NextPieceId,
                snapshot.NextBondId == 0u ? 1u : snapshot.NextBondId,
                snapshot.NextIslandId <= 0 ? 1 : snapshot.NextIslandId,
                pieceCount);

            for (int i = 0; i < pieceCount; i++)
            {
                WritePieceBinaryRecord(bw, in pieces![i], formatVersion);
            }

            CornerBond4Interface[]? bonds = snapshot.Bonds;
            int bondCount = bonds != null ? bonds.Length : 0;
            bw.Write(bondCount);
            for (int b = 0; b < bondCount; b++)
            {
                WriteBondBinaryRecord(bw, in bonds![b], formatVersion);
            }

            if (formatVersion >= 4)
            {
                RevisionV4SavePayload revToWrite = snapshot.RevisionV4;
                if (revToWrite.PieceSettlementFlags == null && pieces != null && pieceCount > 0)
                {
                    bool anySettlementFlag = false;
                    for (int i = 0; i < pieceCount; i++)
                    {
                        if (pieces[i].SettlementFlags != 0)
                        {
                            anySettlementFlag = true;
                            break;
                        }
                    }
                    if (anySettlementFlag)
                    {
                        var flagsArr = new byte[pieceCount];
                        for (int i = 0; i < pieceCount; i++)
                        {
                            flagsArr[i] = pieces[i].SettlementFlags;
                        }
                        revToWrite.PieceSettlementFlags = flagsArr;
                    }
                }
                revToWrite.WriteTo(bw);
            }

            if (formatVersion >= 5)
            {
                snapshot.RevisionV5.WriteTo(bw);
            }

            if (formatVersion >= 6)
            {
                snapshot.RevisionV6.WriteTo(bw);
            }

            if (formatVersion >= 7)
            {
                RevisionV7SavePayload v7ToWrite = snapshot.RevisionV7;
                if (v7ToWrite.StructuralMetaFlags == null && pieces != null && pieceCount > 0)
                {
                    var metaArr = new byte[pieceCount];
                    for (int i = 0; i < pieceCount; i++)
                    {
                        metaArr[i] = pieces[i].StructuralMetaFlags;
                    }
                    v7ToWrite.StructuralMetaFlags = metaArr;
                }
                v7ToWrite.WriteTo(bw);
            }
        }

        public static bool TryReadBinarySnapshot(
            BinaryReader? br,
            out BridgeBinarySaveSnapshot snapshot,
            out BinarySaveReadStatus status)
        {
            snapshot = default;
            snapshot.RevisionV4 = RevisionV4SavePayload.CreateDefault();
            snapshot.RevisionV5 = RevisionV5SavePayload.CreateDefault();
            snapshot.RevisionV6 = RevisionV6SavePayload.CreateDefault();
            snapshot.RevisionV7 = RevisionV7SavePayload.CreateDefault();

            if (!TryReadAndValidateStreamHeader(
                    br,
                    out int formatVersion,
                    out uint nextPieceId,
                    out uint nextBondId,
                    out int nextIslandId,
                    out int pieceCount,
                    out status))
            {
                return false;
            }

            BinaryReader reader = br!;
            var triScratch = new List<FacetedVoxelTriangle>(32);
            BridgePieceBinaryRecord[] pieces = pieceCount > 0
                ? new BridgePieceBinaryRecord[pieceCount]
                : Array.Empty<BridgePieceBinaryRecord>();

            for (int i = 0; i < pieceCount; i++)
            {
                if (!TryReadPieceBinaryRecord(reader, formatVersion, triScratch, out pieces[i], out status))
                {
                    snapshot = default;
                    return false;
                }
            }

            if (!HasRemainingStreamBytes(reader, 4L))
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                snapshot = default;
                return false;
            }

            int bondCount;
            try
            {
                bondCount = reader.ReadInt32();
            }
            catch (EndOfStreamException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                snapshot = default;
                return false;
            }
            catch (IOException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                snapshot = default;
                return false;
            }

            if (bondCount < 0 || bondCount > MaxSerializedBondsCap)
            {
                status = BinarySaveReadStatus.InvalidSectionCount;
                snapshot = default;
                return false;
            }

            long minBondBytes = formatVersion >= 2 ? 156L : 155L;
            if (!HasRemainingStreamBytes(reader, (long)bondCount * minBondBytes))
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                snapshot = default;
                return false;
            }

            CornerBond4Interface[] bonds = bondCount > 0
                ? new CornerBond4Interface[bondCount]
                : Array.Empty<CornerBond4Interface>();
            for (int b = 0; b < bondCount; b++)
            {
                if (!TryReadBondBinaryRecord(reader, formatVersion, out bonds[b], out status))
                {
                    snapshot = default;
                    return false;
                }
            }

            RevisionV4SavePayload revPayload = RevisionV4SavePayload.CreateDefault();
            if (formatVersion >= 4)
            {
                if (!RevisionV4SavePayload.TryReadFrom(reader, out revPayload, out status))
                {
                    snapshot = default;
                    return false;
                }
                if (revPayload.PieceSettlementFlags != null)
                {
                    int copyLen = Math.Min(pieces.Length, revPayload.PieceSettlementFlags.Length);
                    for (int i = 0; i < copyLen; i++)
                    {
                        pieces[i].SettlementFlags = revPayload.PieceSettlementFlags[i];
                    }
                }
            }

            RevisionV5SavePayload rev5Payload = RevisionV5SavePayload.CreateDefault();
            if (formatVersion >= 5)
            {
                if (!RevisionV5SavePayload.TryReadFrom(reader, out rev5Payload, out status))
                {
                    snapshot = default;
                    return false;
                }
            }

            RevisionV6SavePayload rev6Payload = RevisionV6SavePayload.CreateDefault();
            if (!RevisionV6SavePayload.TryReadFrom(reader, out rev6Payload, out status))
            {
                snapshot = default;
                return false;
            }

            RevisionV7SavePayload rev7Payload = RevisionV7SavePayload.CreateDefault();
            if (!RevisionV7SavePayload.TryReadFrom(reader, out rev7Payload, out status))
            {
                snapshot = default;
                return false;
            }
            if (rev7Payload.StructuralMetaFlags != null)
            {
                int copyLen = Math.Min(pieces.Length, rev7Payload.StructuralMetaFlags.Length);
                for (int i = 0; i < copyLen; i++)
                {
                    pieces[i].StructuralMetaFlags = rev7Payload.StructuralMetaFlags[i];
                }
            }

            snapshot = new BridgeBinarySaveSnapshot
            {
                FormatVersion = formatVersion,
                NextPieceId = nextPieceId,
                NextBondId = nextBondId,
                NextIslandId = nextIslandId,
                Pieces = pieces,
                Bonds = bonds,
                RevisionV4 = revPayload,
                RevisionV5 = rev5Payload,
                RevisionV6 = rev6Payload,
                RevisionV7 = rev7Payload
            };
            status = BinarySaveReadStatus.Success;
            return true;
        }
    }

    public enum BinarySaveReadStatus : byte
    {
        Success = 0,
        NullReader = 1,
        TruncatedHeader = 2,
        InvalidMagic = 3,
        UnsupportedVersion = 4,
        InvalidSectionCount = 5,
        TruncatedPayload = 6,
        InvalidRevisionTailMagic = 7,
        LegacyVersionResetRequired = 8,
        ChecksumMismatch = 9
    }

    public enum RevisionV4CargoCarrierKind : byte
    {
        Wheelbarrow = 0,
        LogAndSteelCart = 1,
        BrickHod = 2,
        ScaffoldMiniPallet = 3
    }

    public struct RevisionV4SlurryPuddleSnapshot
    {
        public SlurryPuddleHeader Header;
        public SlurryColumnCell[]? Cells;
    }

    public struct RevisionV4PotLifeEntry
    {
        public int SlotOrStationId;
        public byte IsStationTrough;
        public byte IsContinuousMixerPowered;
        public ConcretePotLifeState PotLife;
    }

    public struct RevisionV4CargoCarrierSnapshot
    {
        public uint CarrierId;
        public RevisionV4CargoCarrierKind CarrierKind;
        public SysVec3 Position;
        public float YawDegrees;
        public float TareMassKg;
        public float CargoMassKg;
        public int PrimaryItemId;
        public int PrimaryCount;
        public int SecondaryItemId;
        public int SecondaryCount;
    }

    public struct BridgePieceBinaryRecord
    {
        public RigidStructurePiece Piece;
        public SoilEmbedProfile Soil;
        public PieceCarpentryProfile Carpentry;
        public byte MaterialId;
        public byte GablePieceRole;
        public byte GableWattleState;
        public byte WallPlasterStage;
        public float WallPlasterCure01;
        public byte InteriorRoleFlags;
        public byte PlankStripCount;
        // v3+
        public byte StructuralRole;
        public byte MortarType;
        public float CureRatio01;
        public float MaturityDegSec;
        public byte TempFlags;
        public float FillRatio01;
        public byte PaintColorId;
        // v4+
        public ConcreteMixKind ConcreteMix;
        public float AirVoid01;
        public short LinkedSlurryPuddleIdx;
        public byte SettlementFlags;
        // v5+ (Faz U1-U7: 1:1 wood species, real WxT, moisture, EN 350 decay, saw progress)
        public byte WoodSpeciesId;
        public float RealWidthM;
        public float RealThicknessM;
        public float Moisture01;
        public float Decay01;
        public float SawCutProgress01;
        // v6+ (5N1K Alan 1/3/7: EnvDamageFlags + PlacedAtGameSec kaliciligi)
        public byte EnvDamageFlags;
        public float PlacedAtGameSec;
        // v7+ (5N1K A.0a / B.0: ortak yapisal meta bayraklari)
        public byte StructuralMetaFlags;
        // Custom local mesh triangles
        public FacetedVoxelTriangle[]? CustomLocalTris;
    }

    public struct RevisionV5BenchSnapshot
    {
        public uint FixtureId;
        public SysVec3 Position;
        public float YawDeg;
        public byte[]? BenchBinaryState;
    }

    /// <summary>
    /// Faz U7: BinaryFormatVersion = 5 ek kayit yuku (yarim montaj tezgahlari, bilesik kapilar ve oyuncu fiziksel tasima durumu).
    /// </summary>
    public struct RevisionV5SavePayload
    {
        public RevisionV5BenchSnapshot[]? AssemblyBenches;
        public CompositeDoorRecord[]? CompositeDoors;
        public bool HasPlayerCarryState;
        public PhysicalCarryState PlayerCarryState;

        public static RevisionV5SavePayload CreateDefault() => default;

        public readonly void WriteTo(BinaryWriter bw)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));
            bw.Write(Stage1RigidTimberBridge.RevisionV5TailMagic);
            byte flags = HasPlayerCarryState ? (byte)1 : (byte)0;
            bw.Write(flags);

            int benchCount = AssemblyBenches != null
                ? Math.Min(AssemblyBenches.Length, Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                : 0;
            bw.Write(benchCount);
            for (int i = 0; i < benchCount; i++)
            {
                ref readonly RevisionV5BenchSnapshot bs = ref AssemblyBenches![i];
                bw.Write(bs.FixtureId);
                bw.Write(bs.Position.X);
                bw.Write(bs.Position.Y);
                bw.Write(bs.Position.Z);
                bw.Write(bs.YawDeg);
                int blobLen = bs.BenchBinaryState != null ? Math.Min(bs.BenchBinaryState.Length, 8192) : 0;
                bw.Write(blobLen);
                if (blobLen > 0)
                {
                    bw.Write(bs.BenchBinaryState!, 0, blobLen);
                }
            }

            int doorCount = CompositeDoors != null
                ? Math.Min(CompositeDoors.Length, Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                : 0;
            bw.Write(doorCount);
            for (int i = 0; i < doorCount; i++)
            {
                ref readonly CompositeDoorRecord d = ref CompositeDoors![i];
                bw.Write(d.DoorId);
                bw.Write(d.AssemblyRefId);
                bw.Write(d.PartCount);
                bw.Write(d.MassKg);
                bw.Write(d.ComOffsetM.X); bw.Write(d.ComOffsetM.Y); bw.Write(d.ComOffsetM.Z);
                bw.Write(d.InertiaY);
                bw.Write(d.CurrentAngleRad);
                bw.Write(d.AngularVelRadSec);
                bw.Write(d.MinAngleRad);
                bw.Write(d.MaxAngleRad);
                bw.Write((byte)d.HingeKind);
                bw.Write(d.HingeCount);
                bw.Write(d.SupportPieceIdx);
                bw.Write(d.SupportMaxTorqueNm);
                bw.Write(d.IsBolted);
                bw.Write(d.HasZBrace);
                bw.Write(d.SagAngleRad);
                bw.Write(d.IsBrokenFree);
                bw.Write(d.IsSleeping);
                bw.Write(d.HasGlassSubPart);
                bw.Write(d.IsGlassShattered);
                bw.Write(d.GlassSubPartMassKg);
                bw.Write(d.GlassSubPartLocalPosM.X); bw.Write(d.GlassSubPartLocalPosM.Y); bw.Write(d.GlassSubPartLocalPosM.Z);
                bw.Write(d.HingeOriginWorld.X); bw.Write(d.HingeOriginWorld.Y); bw.Write(d.HingeOriginWorld.Z);
                bw.Write(d.HingeBaseRotation.X); bw.Write(d.HingeBaseRotation.Y); bw.Write(d.HingeBaseRotation.Z); bw.Write(d.HingeBaseRotation.W);
                bw.Write(d.LeafBoundsMinLocalM.X); bw.Write(d.LeafBoundsMinLocalM.Y); bw.Write(d.LeafBoundsMinLocalM.Z);
                bw.Write(d.LeafBoundsMaxLocalM.X); bw.Write(d.LeafBoundsMaxLocalM.Y); bw.Write(d.LeafBoundsMaxLocalM.Z);
                bw.Write(d.OverloadCrackTimerSec);
                bw.Write(d.OverloadCrackDelaySec);
                bw.Write(d.HingeWear01);
            }

            if (HasPlayerCarryState)
            {
                Span<byte> carryBuf = stackalloc byte[PhysicalCarryState.BinarySerializedSizeBytes];
                int written = PlayerCarryState.WriteToSpan(carryBuf);
                bw.Write(written);
                for (int k = 0; k < written; k++)
                {
                    bw.Write(carryBuf[k]);
                }
            }
        }

        public static bool TryReadFrom(
            BinaryReader? br,
            out RevisionV5SavePayload payload,
            out BinarySaveReadStatus status)
        {
            payload = CreateDefault();
            if (br == null)
            {
                status = BinarySaveReadStatus.NullReader;
                return false;
            }
            if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 13L))
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }

            try
            {
                uint magic = br.ReadUInt32();
                if (magic != Stage1RigidTimberBridge.RevisionV5TailMagic)
                {
                    status = BinarySaveReadStatus.InvalidRevisionTailMagic;
                    return false;
                }

                byte flags = br.ReadByte();
                bool hasCarry = (flags & 1) != 0;

                int benchCount = br.ReadInt32();
                if (benchCount < 0 || benchCount > Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    return false;
                }
                if (benchCount > 0)
                {
                    var benches = new RevisionV5BenchSnapshot[benchCount];
                    for (int i = 0; i < benchCount; i++)
                    {
                        if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 24L))
                        {
                            status = BinarySaveReadStatus.TruncatedPayload;
                            return false;
                        }
                        uint fid = br.ReadUInt32();
                        SysVec3 pos = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                        float yaw = br.ReadSingle();
                        int blobLen = br.ReadInt32();
                        if (blobLen < 0 || blobLen > 8192 || !Stage1RigidTimberBridge.HasRemainingStreamBytes(br, blobLen))
                        {
                            status = BinarySaveReadStatus.TruncatedPayload;
                            return false;
                        }
                        byte[]? blob = blobLen > 0 ? br.ReadBytes(blobLen) : null;
                        benches[i] = new RevisionV5BenchSnapshot
                        {
                            FixtureId = fid,
                            Position = pos,
                            YawDeg = yaw,
                            BenchBinaryState = blob
                        };
                    }
                    payload.AssemblyBenches = benches;
                }

                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    return false;
                }
                int doorCount = br.ReadInt32();
                if (doorCount < 0 || doorCount > Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    return false;
                }
                if (doorCount > 0)
                {
                    var doors = new CompositeDoorRecord[doorCount];
                    for (int i = 0; i < doorCount; i++)
                    {
                        if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 140L))
                        {
                            status = BinarySaveReadStatus.TruncatedPayload;
                            return false;
                        }
                        doors[i] = new CompositeDoorRecord
                        {
                            DoorId = br.ReadUInt32(),
                            AssemblyRefId = br.ReadUInt32(),
                            PartCount = br.ReadInt32(),
                            MassKg = MathF.Max(0.25f, br.ReadSingle()),
                            ComOffsetM = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            InertiaY = MathF.Max(1e-3f, br.ReadSingle()),
                            CurrentAngleRad = br.ReadSingle(),
                            AngularVelRadSec = br.ReadSingle(),
                            MinAngleRad = br.ReadSingle(),
                            MaxAngleRad = br.ReadSingle(),
                            HingeKind = (HingeKind)br.ReadByte(),
                            HingeCount = Math.Max((byte)1, br.ReadByte()),
                            SupportPieceIdx = br.ReadInt32(),
                            SupportMaxTorqueNm = MathF.Max(1f, br.ReadSingle()),
                            IsBolted = br.ReadBoolean(),
                            HasZBrace = br.ReadBoolean(),
                            SagAngleRad = br.ReadSingle(),
                            IsBrokenFree = br.ReadBoolean(),
                            IsSleeping = br.ReadBoolean(),
                            HasGlassSubPart = br.ReadBoolean(),
                            IsGlassShattered = br.ReadBoolean(),
                            GlassSubPartMassKg = br.ReadSingle(),
                            GlassSubPartLocalPosM = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            HingeOriginWorld = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            HingeBaseRotation = new SysQuat(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            LeafBoundsMinLocalM = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            LeafBoundsMaxLocalM = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            OverloadCrackTimerSec = br.ReadSingle(),
                            OverloadCrackDelaySec = br.ReadSingle(),
                            HingeWear01 = Math.Clamp(br.ReadSingle(), 0f, 1f)
                        };
                    }
                    payload.CompositeDoors = doors;
                }

                if (hasCarry)
                {
                    if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 4L))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        return false;
                    }
                    int carryLen = br.ReadInt32();
                    if (carryLen < 0 || carryLen > 256 || !Stage1RigidTimberBridge.HasRemainingStreamBytes(br, carryLen))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        return false;
                    }
                    if (carryLen > 0)
                    {
                        Span<byte> carryBuf = stackalloc byte[carryLen];
                        for (int k = 0; k < carryLen; k++)
                        {
                            carryBuf[k] = br.ReadByte();
                        }
                        if (PhysicalCarryState.TryReadFromSpan(carryBuf, out PhysicalCarryState parsedCarry))
                        {
                            payload.HasPlayerCarryState = true;
                            payload.PlayerCarryState = parsedCarry;
                        }
                    }
                }

                status = BinarySaveReadStatus.Success;
                return true;
            }
            catch (EndOfStreamException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                payload = CreateDefault();
                return false;
            }
            catch (IOException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                payload = CreateDefault();
                return false;
            }
        }
    }

    /// <summary>
    /// Dalga 3 / 5N1K Alan 7: BinaryFormatVersion = 6 ek kayit yuku (BridgeElapsedTimeSec ve genisletilebilir bayraklar).
    /// </summary>
    public struct RevisionV6SavePayload
    {
        public const int SerializedByteLength = 12; // magic(4) + elapsedSec(4) + flags(4)

        public float BridgeElapsedTimeSec;
        public uint Flags;

        public static RevisionV6SavePayload CreateDefault() => default;

        public readonly void WriteTo(BinaryWriter bw)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));
            bw.Write(Stage1RigidTimberBridge.RevisionV6TailMagic);
            bw.Write(float.IsFinite(BridgeElapsedTimeSec) && BridgeElapsedTimeSec >= 0f ? BridgeElapsedTimeSec : 0f);
            bw.Write(Flags);
        }

        public static bool TryReadFrom(
            BinaryReader? br,
            out RevisionV6SavePayload payload,
            out BinarySaveReadStatus status)
        {
            payload = CreateDefault();
            if (br == null)
            {
                status = BinarySaveReadStatus.NullReader;
                return false;
            }
            if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, SerializedByteLength))
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }

            try
            {
                uint magic = br.ReadUInt32();
                if (magic != Stage1RigidTimberBridge.RevisionV6TailMagic)
                {
                    status = BinarySaveReadStatus.InvalidRevisionTailMagic;
                    return false;
                }

                float elapsed = br.ReadSingle();
                uint flags = br.ReadUInt32();
                payload.BridgeElapsedTimeSec = float.IsFinite(elapsed) && elapsed >= 0f ? elapsed : 0f;
                payload.Flags = flags;
                status = BinarySaveReadStatus.Success;
                return true;
            }
            catch (EndOfStreamException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                payload = CreateDefault();
                return false;
            }
            catch (IOException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                payload = CreateDefault();
                return false;
            }
        }
    }

    /// <summary>
    /// 5N1K Adim A.0b / A.3b: Temel hafriyat yigini kaydi (v7 temiz kayit kuyrugu).
    /// </summary>
    public struct SpoilPileRecord
    {
        public float X;
        public float Y;
        public float Z;
        public float VolumeM3;
        public byte MaterialId;
    }

    /// <summary>
    /// 5N1K Adim A.0b: Temiz surum 7 bina plani &amp; temel ilerleme kaydi.
    /// </summary>
    public struct PlanV7Record
    {
        public uint PlanId;
        public byte StructuralSystemKind;
        public byte FoundationTier;
        public byte BasementStoryCount;
        public byte OutriggerInterval;
        public byte PitMismatchPolicy;
        public float BaseGroundY;
        public float PitDepthM;
        public float RequiredM3;
        public float ExcavatedM3;
        public int BoredPilesDone;
        public int BoredPilesReq;
        public int RockSocketsDone;
        public int RockSocketsReq;
        public int[]? PaidSurvivalRebarByStory;
        public SpoilPileRecord[]? SpoilPiles;
    }

    /// <summary>
    /// 5N1K Adim A.0b / A.5: Yuksek yapi lojistik istasyon kaydi (TowerCrane / ConcretePump / SiteHoist).
    /// </summary>
    public struct HighRiseStationV7Record
    {
        public uint StationId;
        public byte Kind;
        public byte Flags;
        public float X;
        public float Y;
        public float Z;
        public float Yaw;
        public float HeightM;
        public uint LinkedIslandId;
        public int[]? TieInStories;
    }

    /// <summary>
    /// 5N1K Adim A.0b: Temiz BinaryFormatVersion = 7 ek kayit yuku ('RV7S' + ByteLen + IEEE CRC32 zarfli).
    /// </summary>
    public struct RevisionV7SavePayload
    {
        public const int EnvelopeHeaderByteLength = 12; // Magic(4) + ByteLen(4) + Crc32(4)
        public const int MaxPlansCap = 512;
        public const int MaxStationsCap = 512;
        public const int MaxSubListCap = 2048;

        public byte[]? StructuralMetaFlags;
        public PlanV7Record[]? Plans;
        public HighRiseStationV7Record[]? HighRiseStations;

        public static RevisionV7SavePayload CreateDefault() => default;

        public readonly void WriteTo(BinaryWriter bw)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));

            using var bodyStream = new MemoryStream(64);
            using (var bodyWriter = new BinaryWriter(bodyStream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                // [0] uint PieceCount -> byte[PieceCount] StructuralMetaFlags
                uint metaCount = StructuralMetaFlags != null ? (uint)StructuralMetaFlags.Length : 0u;
                bodyWriter.Write(metaCount);
                if (metaCount > 0u)
                {
                    bodyWriter.Write(StructuralMetaFlags!, 0, (int)metaCount);
                }

                // [1] int PlanCount -> PlanV7Record[]
                int planCount = Plans != null ? Plans.Length : 0;
                bodyWriter.Write(planCount);
                for (int i = 0; i < planCount; i++)
                {
                    ref readonly PlanV7Record pr = ref Plans![i];
                    bodyWriter.Write(pr.PlanId);
                    bodyWriter.Write(pr.StructuralSystemKind);
                    bodyWriter.Write(pr.FoundationTier);
                    bodyWriter.Write(pr.BasementStoryCount);
                    bodyWriter.Write(pr.OutriggerInterval);
                    bodyWriter.Write(pr.PitMismatchPolicy);
                    bodyWriter.Write(float.IsFinite(pr.BaseGroundY) ? pr.BaseGroundY : 0f);
                    bodyWriter.Write(float.IsFinite(pr.PitDepthM) ? pr.PitDepthM : 0f);
                    bodyWriter.Write(float.IsFinite(pr.RequiredM3) ? pr.RequiredM3 : 0f);
                    bodyWriter.Write(float.IsFinite(pr.ExcavatedM3) ? pr.ExcavatedM3 : 0f);
                    bodyWriter.Write(pr.BoredPilesDone);
                    bodyWriter.Write(pr.BoredPilesReq);
                    bodyWriter.Write(pr.RockSocketsDone);
                    bodyWriter.Write(pr.RockSocketsReq);

                    int rebarCount = pr.PaidSurvivalRebarByStory != null ? pr.PaidSurvivalRebarByStory.Length : 0;
                    bodyWriter.Write(rebarCount);
                    for (int r = 0; r < rebarCount; r++)
                    {
                        bodyWriter.Write(pr.PaidSurvivalRebarByStory![r]);
                    }

                    int spoilCount = pr.SpoilPiles != null ? pr.SpoilPiles.Length : 0;
                    bodyWriter.Write(spoilCount);
                    for (int s = 0; s < spoilCount; s++)
                    {
                        ref readonly SpoilPileRecord sp = ref pr.SpoilPiles![s];
                        bodyWriter.Write(float.IsFinite(sp.X) ? sp.X : 0f);
                        bodyWriter.Write(float.IsFinite(sp.Y) ? sp.Y : 0f);
                        bodyWriter.Write(float.IsFinite(sp.Z) ? sp.Z : 0f);
                        bodyWriter.Write(float.IsFinite(sp.VolumeM3) ? MathF.Max(0f, sp.VolumeM3) : 0f);
                        bodyWriter.Write(sp.MaterialId);
                    }
                }

                // [2] int LogisticsCount -> HighRiseStationV7Record[]
                int stCount = HighRiseStations != null ? HighRiseStations.Length : 0;
                bodyWriter.Write(stCount);
                for (int i = 0; i < stCount; i++)
                {
                    ref readonly HighRiseStationV7Record st = ref HighRiseStations![i];
                    bodyWriter.Write(st.StationId);
                    bodyWriter.Write(st.Kind);
                    bodyWriter.Write(st.Flags);
                    bodyWriter.Write(float.IsFinite(st.X) ? st.X : 0f);
                    bodyWriter.Write(float.IsFinite(st.Y) ? st.Y : 0f);
                    bodyWriter.Write(float.IsFinite(st.Z) ? st.Z : 0f);
                    bodyWriter.Write(float.IsFinite(st.Yaw) ? st.Yaw : 0f);
                    bodyWriter.Write(float.IsFinite(st.HeightM) ? MathF.Max(0f, st.HeightM) : 0f);
                    bodyWriter.Write(st.LinkedIslandId);

                    int tieCount = st.TieInStories != null ? st.TieInStories.Length : 0;
                    bodyWriter.Write(tieCount);
                    for (int t = 0; t < tieCount; t++)
                    {
                        bodyWriter.Write(st.TieInStories![t]);
                    }
                }
            }

            byte[] body = bodyStream.ToArray();
            uint crc = Crc32.Compute(body);
            bw.Write(Stage1RigidTimberBridge.RevisionV7TailMagic);
            bw.Write((uint)body.Length);
            bw.Write(crc);
            if (body.Length > 0)
            {
                bw.Write(body, 0, body.Length);
            }
        }

        public static bool TryReadFrom(
            BinaryReader? br,
            out RevisionV7SavePayload payload,
            out BinarySaveReadStatus status)
        {
            payload = CreateDefault();
            if (br == null)
            {
                status = BinarySaveReadStatus.NullReader;
                return false;
            }
            if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, EnvelopeHeaderByteLength))
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }

            try
            {
                uint magic = br.ReadUInt32();
                if (magic != Stage1RigidTimberBridge.RevisionV7TailMagic)
                {
                    status = BinarySaveReadStatus.InvalidRevisionTailMagic;
                    return false;
                }

                uint byteLen = br.ReadUInt32();
                uint expectedCrc = br.ReadUInt32();
                if (byteLen > 16u * 1024u * 1024u || !Stage1RigidTimberBridge.HasRemainingStreamBytes(br, byteLen))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    return false;
                }

                byte[] body = byteLen > 0u ? br.ReadBytes((int)byteLen) : Array.Empty<byte>();
                if (body.Length != (int)byteLen)
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    return false;
                }

                uint actualCrc = Crc32.Compute(body);
                if (actualCrc != expectedCrc)
                {
                    status = BinarySaveReadStatus.ChecksumMismatch;
                    return false;
                }

                using var ms = new MemoryStream(body, writable: false);
                using var bodyBr = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);

                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    return false;
                }
                uint metaCount = bodyBr.ReadUInt32();
                if (metaCount > Stage1RigidTimberBridge.MaxSerializedPiecesCap ||
                    !Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, metaCount))
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    return false;
                }
                byte[]? metaFlags = metaCount > 0u ? bodyBr.ReadBytes((int)metaCount) : Array.Empty<byte>();

                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    return false;
                }
                int planCount = bodyBr.ReadInt32();
                if (planCount < 0 || planCount > MaxPlansCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    return false;
                }
                PlanV7Record[] plans = planCount > 0 ? new PlanV7Record[planCount] : Array.Empty<PlanV7Record>();
                for (int i = 0; i < planCount; i++)
                {
                    if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, 45L))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        return false;
                    }
                    var pr = new PlanV7Record
                    {
                        PlanId = bodyBr.ReadUInt32(),
                        StructuralSystemKind = bodyBr.ReadByte(),
                        FoundationTier = bodyBr.ReadByte(),
                        BasementStoryCount = bodyBr.ReadByte(),
                        OutriggerInterval = bodyBr.ReadByte(),
                        PitMismatchPolicy = bodyBr.ReadByte(),
                        BaseGroundY = bodyBr.ReadSingle(),
                        PitDepthM = bodyBr.ReadSingle(),
                        RequiredM3 = bodyBr.ReadSingle(),
                        ExcavatedM3 = bodyBr.ReadSingle(),
                        BoredPilesDone = bodyBr.ReadInt32(),
                        BoredPilesReq = bodyBr.ReadInt32(),
                        RockSocketsDone = bodyBr.ReadInt32(),
                        RockSocketsReq = bodyBr.ReadInt32()
                    };

                    int rebarCount = bodyBr.ReadInt32();
                    if (rebarCount < 0 || rebarCount > MaxSubListCap ||
                        !Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, (long)rebarCount * 4L))
                    {
                        status = BinarySaveReadStatus.InvalidSectionCount;
                        return false;
                    }
                    if (rebarCount > 0)
                    {
                        var rebar = new int[rebarCount];
                        for (int r = 0; r < rebarCount; r++) rebar[r] = bodyBr.ReadInt32();
                        pr.PaidSurvivalRebarByStory = rebar;
                    }

                    if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, 4L))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        return false;
                    }
                    int spoilCount = bodyBr.ReadInt32();
                    if (spoilCount < 0 || spoilCount > MaxSubListCap ||
                        !Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, (long)spoilCount * 17L))
                    {
                        status = BinarySaveReadStatus.InvalidSectionCount;
                        return false;
                    }
                    if (spoilCount > 0)
                    {
                        var spoils = new SpoilPileRecord[spoilCount];
                        for (int s = 0; s < spoilCount; s++)
                        {
                            spoils[s] = new SpoilPileRecord
                            {
                                X = bodyBr.ReadSingle(),
                                Y = bodyBr.ReadSingle(),
                                Z = bodyBr.ReadSingle(),
                                VolumeM3 = bodyBr.ReadSingle(),
                                MaterialId = bodyBr.ReadByte()
                            };
                        }
                        pr.SpoilPiles = spoils;
                    }
                    plans[i] = pr;
                }

                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    return false;
                }
                int stCount = bodyBr.ReadInt32();
                if (stCount < 0 || stCount > MaxStationsCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    return false;
                }
                HighRiseStationV7Record[] stations = stCount > 0 ? new HighRiseStationV7Record[stCount] : Array.Empty<HighRiseStationV7Record>();
                for (int i = 0; i < stCount; i++)
                {
                    if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, 34L))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        return false;
                    }
                    var st = new HighRiseStationV7Record
                    {
                        StationId = bodyBr.ReadUInt32(),
                        Kind = bodyBr.ReadByte(),
                        Flags = bodyBr.ReadByte(),
                        X = bodyBr.ReadSingle(),
                        Y = bodyBr.ReadSingle(),
                        Z = bodyBr.ReadSingle(),
                        Yaw = bodyBr.ReadSingle(),
                        HeightM = bodyBr.ReadSingle(),
                        LinkedIslandId = bodyBr.ReadUInt32()
                    };
                    int tieCount = bodyBr.ReadInt32();
                    if (tieCount < 0 || tieCount > MaxSubListCap ||
                        !Stage1RigidTimberBridge.HasRemainingStreamBytes(bodyBr, (long)tieCount * 4L))
                    {
                        status = BinarySaveReadStatus.InvalidSectionCount;
                        return false;
                    }
                    if (tieCount > 0)
                    {
                        var ties = new int[tieCount];
                        for (int t = 0; t < tieCount; t++) ties[t] = bodyBr.ReadInt32();
                        st.TieInStories = ties;
                    }
                    stations[i] = st;
                }

                payload = new RevisionV7SavePayload
                {
                    StructuralMetaFlags = metaFlags,
                    Plans = plans,
                    HighRiseStations = stations
                };
                status = BinarySaveReadStatus.Success;
                return true;
            }
            catch (EndOfStreamException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                payload = CreateDefault();
                return false;
            }
            catch (IOException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                payload = CreateDefault();
                return false;
            }
        }
    }

    public struct BridgeBinarySaveSnapshot
    {
        public int FormatVersion;
        public uint NextPieceId;
        public uint NextBondId;
        public int NextIslandId;
        public BridgePieceBinaryRecord[]? Pieces;
        public CornerBond4Interface[]? Bonds;
        public RevisionV4SavePayload RevisionV4;
        public RevisionV5SavePayload RevisionV5;
        public RevisionV6SavePayload RevisionV6;
        public RevisionV7SavePayload RevisionV7;
    }

    /// <summary>
    /// Faz R7 (AK-37 / DOK4): BinaryFormatVersion = 4 opsiyonel revizyon kayit yuku.
    /// Steady-state oyunda 0 B/kare GC (yalnizca Save/Load aninda seri hale getirilir).
    /// Hem bos (empty) hem de tam dolu (SlurryPuddles, PotLife, SitePiles/SpoilPile, TarpaulinShed, SiteBrazier, CargoCarriers, SiteBom)
    /// kayitlari %100 kayipsiz round-trip eder.
    /// </summary>
    public struct RevisionV4SavePayload
    {
        public bool NearSiteBrazierHint;
        public float WeatherAmbientTempC;
        public bool WeatherUnderRain;
        public bool HasActiveSiteBomPlan;
        public uint SiteBomLowStockMask;
        public SiteBomCounts SiteBomRequired;
        public SiteBomCounts SiteBomAvailable;
        public RevisionV4SlurryPuddleSnapshot[]? SlurryPuddles;
        public RevisionV4PotLifeEntry[]? PotLifeEntries;
        public SiteMaterialPileRecord[]? SitePiles;
        public SiteTarpaulinShedRecord[]? TarpaulinSheds;
        public SiteBrazierRecord[]? SiteBraziers;
        public RevisionV4CargoCarrierSnapshot[]? CargoCarriers;
        public bool HasExplicitSlurryState;
        public byte[]? PieceSettlementFlags;

        public readonly bool HasAnySectionData =>
            HasActiveSiteBomPlan ||
            (SlurryPuddles != null && SlurryPuddles.Length > 0) ||
            (PotLifeEntries != null && PotLifeEntries.Length > 0) ||
            (SitePiles != null && SitePiles.Length > 0) ||
            (TarpaulinSheds != null && TarpaulinSheds.Length > 0) ||
            (SiteBrazierCount > 0) ||
            (CargoCarriers != null && CargoCarriers.Length > 0) ||
            (PieceSettlementFlags != null && PieceSettlementFlags.Length > 0);

        public readonly int SiteBrazierCount => SiteBraziers != null ? SiteBraziers.Length : 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static RevisionV4SavePayload CreateDefault() => new RevisionV4SavePayload
        {
            WeatherAmbientTempC = 20.0f
        };

        public static RevisionV4SlurryPuddleSnapshot[]? CaptureSlurryPuddles(ViscousConcreteSlurrySystem? slurry)
        {
            if (slurry == null || slurry.ActivePuddleCount <= 0)
            {
                return null;
            }

            ReadOnlySpan<SlurryPuddleHeader> headers = slurry.PuddleHeadersSpan;
            int activeCount = 0;
            for (int p = 0; p < headers.Length; p++)
            {
                if (headers[p].IsActive != 0) activeCount++;
            }
            if (activeCount == 0)
            {
                return null;
            }

            var snapshots = new RevisionV4SlurryPuddleSnapshot[activeCount];
            int dst = 0;
            for (int p = 0; p < headers.Length && dst < activeCount; p++)
            {
                if (headers[p].IsActive == 0) continue;
                ReadOnlySpan<SlurryColumnCell> srcCells = slurry.GetPuddleCellsSpan(p);
                var cellCopy = new SlurryColumnCell[srcCells.Length];
                srcCells.CopyTo(cellCopy);
                snapshots[dst++] = new RevisionV4SlurryPuddleSnapshot
                {
                    Header = headers[p],
                    Cells = cellCopy
                };
            }
            return snapshots;
        }

        public const string SaveRestoreLogTag = "[R7.5-SAVE-RESTORE]";

        internal static class LiveRestoreAccess
        {
            private const BindingFlags NonPublicInst = BindingFlags.Instance | BindingFlags.NonPublic;
            private const BindingFlags AllInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            public static readonly FieldInfo? SlurryPuddlesField =
                typeof(ViscousConcreteSlurrySystem).GetField("_puddles", NonPublicInst);
            public static readonly FieldInfo? SlurryCellsField =
                typeof(ViscousConcreteSlurrySystem).GetField("_cells", NonPublicInst);
            public static readonly FieldInfo? SlurryActiveCountField =
                typeof(ViscousConcreteSlurrySystem).GetField("_activePuddleCount", NonPublicInst);
            public static readonly FieldInfo? SlurryPendingDirtyMaskField =
                typeof(ViscousConcreteSlurrySystem).GetField("_pendingDirtyMask", NonPublicInst);
            public static readonly FieldInfo? SlurryTouchSequenceField =
                typeof(ViscousConcreteSlurrySystem).GetField("_touchSequence", NonPublicInst);

            public static readonly FieldInfo? RegistryPilesField =
                typeof(SiteStationAndPileRegistry).GetField("_sitePiles", NonPublicInst);
            public static readonly FieldInfo? RegistryStationsField =
                typeof(SiteStationAndPileRegistry).GetField("_stations", NonPublicInst);
            public static readonly FieldInfo? RegistryShedsField =
                typeof(SiteStationAndPileRegistry).GetField("_tarpaulinSheds", NonPublicInst);
            public static readonly FieldInfo? RegistryBraziersField =
                typeof(SiteStationAndPileRegistry).GetField("_siteBraziers", NonPublicInst);
            public static readonly FieldInfo? RegistryNextIdField =
                typeof(SiteStationAndPileRegistry).GetField("_nextId", NonPublicInst);

            public static readonly Action<SiteStationAndPileRegistry, int>? SetActivePileCount =
                CreatePropSetter<int>(nameof(SiteStationAndPileRegistry.ActiveSitePileCount));
            public static readonly Action<SiteStationAndPileRegistry, int>? SetActiveShedCount =
                CreatePropSetter<int>(nameof(SiteStationAndPileRegistry.ActiveTarpaulinShedCount));
            public static readonly Action<SiteStationAndPileRegistry, int>? SetActiveBrazierCount =
                CreatePropSetter<int>(nameof(SiteStationAndPileRegistry.ActiveSiteBrazierCount));
            public static readonly Action<SiteStationAndPileRegistry, uint>? SetLastModifiedPileId =
                CreatePropSetter<uint>(nameof(SiteStationAndPileRegistry.LastModifiedPileId));

            private static Action<SiteStationAndPileRegistry, TVal>? CreatePropSetter<TVal>(string propName)
            {
                MethodInfo? setter = typeof(SiteStationAndPileRegistry)
                    .GetProperty(propName, AllInst)?
                    .GetSetMethod(nonPublic: true);
                if (setter == null) return null;
                return (Action<SiteStationAndPileRegistry, TVal>)Delegate.CreateDelegate(
                    typeof(Action<SiteStationAndPileRegistry, TVal>),
                    setter);
            }

            public static uint ReadRegistryNextId(SiteStationAndPileRegistry registry)
            {
                if (RegistryNextIdField?.GetValue(registry) is uint cur && cur >= 1u)
                {
                    return cur;
                }
                return 1u;
            }

            public static void AdvanceRegistryNextId(SiteStationAndPileRegistry registry, uint minNextId)
            {
                uint cur = ReadRegistryNextId(registry);
                if (minNextId > cur)
                {
                    RegistryNextIdField?.SetValue(registry, minNextId);
                }
            }
        }

        /// <summary>
        /// Faz R7.5 (BUG-5): Kaydedilmis SlurryPuddleHeader + 256 SlurryColumnCell adalarini canli
        /// <see cref="ViscousConcreteSlurrySystem"/> havuzuna sifir bozulma ile geri yukler.
        /// Yalnizca yukleme aninda cagrilir (steady-state 0 B/kare GC).
        /// </summary>
        public static int RestoreSlurryPuddles(
            ViscousConcreteSlurrySystem? slurry,
            RevisionV4SlurryPuddleSnapshot[]? snapshots)
        {
            if (slurry == null || snapshots == null || snapshots.Length == 0)
            {
                return 0;
            }

            int prevActiveMask = 0;
            ReadOnlySpan<SlurryPuddleHeader> existingHeaders = slurry.PuddleHeadersSpan;
            for (int p = 0; p < existingHeaders.Length; p++)
            {
                if (existingHeaders[p].IsActive != 0)
                {
                    prevActiveMask |= (1 << p);
                }
            }

            slurry.ClearAll();

            if (LiveRestoreAccess.SlurryPuddlesField?.GetValue(slurry) is not SlurryPuddleHeader[] puddlesArr ||
                LiveRestoreAccess.SlurryCellsField?.GetValue(slurry) is not SlurryColumnCell[] cellsArr)
            {
                return 0;
            }

            int restoredCount = 0;
            int restoredDirtyMask = 0;
            long maxTouchOrder = 0;
            int limit = Math.Min(snapshots.Length, ViscousConcreteSlurrySystem.MaxActivePuddles);

            for (int i = 0; i < limit; i++)
            {
                ref readonly RevisionV4SlurryPuddleSnapshot snap = ref snapshots[i];
                bool hasFluidCell = false;
                if (snap.Cells != null)
                {
                    int scanLen = Math.Min(snap.Cells.Length, ViscousConcreteSlurrySystem.CellsPerPuddle);
                    for (int c = 0; c < scanLen; c++)
                    {
                        if (snap.Cells[c].HasFluid)
                        {
                            hasFluidCell = true;
                            break;
                        }
                    }
                }

                if (snap.Header.IsActive == 0 && !hasFluidCell)
                {
                    continue;
                }

                int targetSlot = snap.Header.PuddleIndex;
                if ((uint)targetSlot >= ViscousConcreteSlurrySystem.MaxActivePuddles || puddlesArr[targetSlot].IsActive != 0)
                {
                    targetSlot = -1;
                    for (int candidate = 0; candidate < ViscousConcreteSlurrySystem.MaxActivePuddles; candidate++)
                    {
                        if (puddlesArr[candidate].IsActive == 0)
                        {
                            targetSlot = candidate;
                            break;
                        }
                    }
                    if (targetSlot < 0)
                    {
                        break;
                    }
                }

                SlurryPuddleHeader hdr = snap.Header;
                hdr.PuddleIndex = targetSlot;
                hdr.IsActive = 1;
                if (hdr.CompactionYieldFactor <= 0f)
                {
                    hdr.CompactionYieldFactor = 1.0f;
                }

                int baseOffset = targetSlot * ViscousConcreteSlurrySystem.CellsPerPuddle;
                SlurryColumnCell[]? srcCells = snap.Cells;
                int copyCount = srcCells != null
                    ? Math.Min(srcCells.Length, ViscousConcreteSlurrySystem.CellsPerPuddle)
                    : 0;

                int wetCount = 0;
                int confinedCount = 0;
                float sumDepth = 0f;
                float maxDepth = 0f;
                for (int c = 0; c < copyCount; c++)
                {
                    SlurryColumnCell cell = srcCells![c];
                    if (!float.IsFinite(cell.BaseElevationM)) cell.BaseElevationM = hdr.ReferenceWorldY;
                    if (!float.IsFinite(cell.FluidDepthM) || cell.FluidDepthM < 0f) cell.FluidDepthM = 0f;
                    cell.AirVoid01 = float.IsFinite(cell.AirVoid01)
                        ? Math.Clamp(cell.AirVoid01, 0f, Stage1RigidTimberBridge.MaxSerializedAirVoid01)
                        : 0f;
                    cell.Cure01 = float.IsFinite(cell.Cure01) ? Math.Clamp(cell.Cure01, 0f, 1f) : 0f;
                    if ((byte)cell.MixKind > (byte)ConcreteMixKind.HydraulicResonanceC40)
                    {
                        cell.MixKind = ConcreteMixKind.None;
                    }

                    if (cell.IsConfined != 0) confinedCount++;
                    if (cell.HasFluid)
                    {
                        wetCount++;
                        sumDepth += cell.FluidDepthM;
                        if (cell.FluidDepthM > maxDepth) maxDepth = cell.FluidDepthM;
                    }
                    cellsArr[baseOffset + c] = cell;
                }

                for (int c = copyCount; c < ViscousConcreteSlurrySystem.CellsPerPuddle; c++)
                {
                    cellsArr[baseOffset + c] = new SlurryColumnCell
                    {
                        BaseElevationM = hdr.ReferenceWorldY,
                        FluidDepthM = 0f,
                        AirVoid01 = 0f,
                        Cure01 = 0f,
                        MixKind = ConcreteMixKind.None,
                        IsConfined = 0,
                        IsSettled = 1,
                        HasFrostDamage = 0
                    };
                }

                if (hdr.WetCellCount == 0 && wetCount > 0)
                {
                    hdr.WetCellCount = (ushort)wetCount;
                }
                if (hdr.ConfinedCellCount == 0 && confinedCount > 0)
                {
                    hdr.ConfinedCellCount = (ushort)confinedCount;
                }
                if (hdr.TotalVolumeLiters <= 0f && sumDepth > 0f)
                {
                    hdr.TotalVolumeLiters = (sumDepth * ViscousConcreteSlurrySystem.CellAreaM2) * 1000.0f;
                }
                if (hdr.MaxFluidDepthM <= 0f && maxDepth > 0f)
                {
                    hdr.MaxFluidDepthM = maxDepth;
                }
                if (hdr.LastTouchOrder <= 0)
                {
                    hdr.LastTouchOrder = restoredCount + 1;
                }
                if (hdr.LastTouchOrder > maxTouchOrder)
                {
                    maxTouchOrder = hdr.LastTouchOrder;
                }

                puddlesArr[targetSlot] = hdr;
                restoredCount++;
                restoredDirtyMask |= (1 << targetSlot);
            }

            LiveRestoreAccess.SlurryActiveCountField?.SetValue(slurry, restoredCount);
            LiveRestoreAccess.SlurryPendingDirtyMaskField?.SetValue(slurry, prevActiveMask | restoredDirtyMask);
            LiveRestoreAccess.SlurryTouchSequenceField?.SetValue(slurry, Math.Max(maxTouchOrder, (long)restoredCount));

            return restoredCount;
        }

        /// <summary>
        /// Faz R7.5 (BUG-5): Saf C# <see cref="SiteStationAndPileRegistry"/> uzerine BOM, SiteTarpaulinShed,
        /// SiteBrazier, SiteMaterialPile ve istasyon Pot-Life kayitlarini geri yukler.
        /// Bos/null bolumlerde mevcut canli kayitlari tahrip etmez.
        /// </summary>
        public readonly void RestoreSiteRegistryRecords(
            SiteStationAndPileRegistry? registry,
            out int restoredPiles,
            out int restoredSheds,
            out int restoredBraziers)
        {
            restoredPiles = 0;
            restoredSheds = 0;
            restoredBraziers = 0;
            if (registry == null)
            {
                return;
            }

            if (HasActiveSiteBomPlan)
            {
                registry.SiteBomTracker.RecomputeBom(in SiteBomRequired, in SiteBomAvailable);
            }

            uint nextAutoId = LiveRestoreAccess.ReadRegistryNextId(registry);
            uint maxSeenId = nextAutoId > 0u ? nextAutoId - 1u : 0u;

            if (TarpaulinSheds != null &&
                TarpaulinSheds.Length > 0 &&
                LiveRestoreAccess.RegistryShedsField?.GetValue(registry) is SiteTarpaulinShedRecord[] shedsArr)
            {
                Array.Clear(shedsArr, 0, shedsArr.Length);
                for (int i = 0; i < TarpaulinSheds.Length && restoredSheds < shedsArr.Length; i++)
                {
                    SiteTarpaulinShedRecord rec = TarpaulinSheds[i];
                    if (!rec.IsActive) continue;
                    if (rec.Id == 0u)
                    {
                        rec.Id = ++maxSeenId;
                    }
                    else if (rec.Id > maxSeenId)
                    {
                        maxSeenId = rec.Id;
                    }
                    rec.ShelterRadiusM = rec.ShelterRadiusM > 0f
                        ? Math.Clamp(rec.ShelterRadiusM, 1.0f, 6.0f)
                        : SiteStationAndPileRegistry.DefaultTarpaulinShedShelterRadiusM;
                    rec.CanopyHeightM = rec.CanopyHeightM > 0f
                        ? Math.Clamp(rec.CanopyHeightM, 1.4f, 4.5f)
                        : SiteStationAndPileRegistry.DefaultTarpaulinShedCanopyHeightM;
                    shedsArr[restoredSheds++] = rec;
                }
                LiveRestoreAccess.SetActiveShedCount?.Invoke(registry, restoredSheds);
            }

            if (SiteBraziers != null &&
                SiteBraziers.Length > 0 &&
                LiveRestoreAccess.RegistryBraziersField?.GetValue(registry) is SiteBrazierRecord[] braziersArr)
            {
                Array.Clear(braziersArr, 0, braziersArr.Length);
                for (int i = 0; i < SiteBraziers.Length && restoredBraziers < braziersArr.Length; i++)
                {
                    SiteBrazierRecord rec = SiteBraziers[i];
                    if (!rec.IsActive) continue;
                    if (rec.Id == 0u)
                    {
                        rec.Id = ++maxSeenId;
                    }
                    else if (rec.Id > maxSeenId)
                    {
                        maxSeenId = rec.Id;
                    }
                    rec.HeatRadiusM = rec.HeatRadiusM > 0f
                        ? Math.Clamp(rec.HeatRadiusM, 1.5f, 8.0f)
                        : SiteStationAndPileRegistry.DefaultSiteBrazierHeatRadiusM;
                    rec.BurnRemainingSec = float.IsFinite(rec.BurnRemainingSec)
                        ? MathF.Max(0f, rec.BurnRemainingSec)
                        : 0f;
                    braziersArr[restoredBraziers++] = rec;
                }
                LiveRestoreAccess.SetActiveBrazierCount?.Invoke(registry, restoredBraziers);
            }

            if (SitePiles != null &&
                SitePiles.Length > 0 &&
                LiveRestoreAccess.RegistryPilesField?.GetValue(registry) is SiteMaterialPileRecord[] pilesArr)
            {
                Array.Clear(pilesArr, 0, pilesArr.Length);
                uint lastPileId = 0u;
                for (int i = 0; i < SitePiles.Length && restoredPiles < pilesArr.Length; i++)
                {
                    SiteMaterialPileRecord rec = SitePiles[i];
                    if (!rec.IsActive) continue;
                    if (rec.Id == 0u)
                    {
                        rec.Id = ++maxSeenId;
                    }
                    else if (rec.Id > maxSeenId)
                    {
                        maxSeenId = rec.Id;
                    }
                    int cap = rec.MaxCapacity > 0
                        ? rec.MaxCapacity
                        : SiteStationAndPileRegistry.GetDefaultPileCapacity(rec.Kind);
                    rec.MaxCapacity = cap;
                    rec.CurrentCount = Math.Clamp(rec.CurrentCount, 0, cap);
                    if (rec.MaterialId == 0)
                    {
                        rec.MaterialId = SitePileMeshBuilder.ResolveDefaultMaterialForPileKind(rec.Kind);
                    }
                    pilesArr[restoredPiles++] = rec;
                    lastPileId = rec.Id;
                }
                LiveRestoreAccess.SetActivePileCount?.Invoke(registry, restoredPiles);
                if (lastPileId != 0u)
                {
                    LiveRestoreAccess.SetLastModifiedPileId?.Invoke(registry, lastPileId);
                }
            }

            RestoreStationPotLifeEntries(registry, PotLifeEntries);
            LiveRestoreAccess.AdvanceRegistryNextId(registry, maxSeenId + 1u);
        }

        internal static void RestoreStationPotLifeEntries(
            SiteStationAndPileRegistry? registry,
            RevisionV4PotLifeEntry[]? entries)
        {
            if (registry == null || entries == null || entries.Length == 0) return;
            if (LiveRestoreAccess.RegistryStationsField?.GetValue(registry) is not ArchitecturalStationRecord[] stationsArr)
            {
                return;
            }

            for (int e = 0; e < entries.Length; e++)
            {
                ref readonly RevisionV4PotLifeEntry pe = ref entries[e];
                if (pe.IsStationTrough == 0 || pe.SlotOrStationId <= 0) continue;
                uint targetStationId = (uint)pe.SlotOrStationId;
                for (int s = 0; s < stationsArr.Length; s++)
                {
                    if (!stationsArr[s].IsActive || stationsArr[s].Id != targetStationId) continue;
                    stationsArr[s].ActiveConcreteMix = pe.PotLife.MixKind;
                    stationsArr[s].IsContinuousMixerRunning = pe.IsContinuousMixerPowered != 0;
                    stationsArr[s].IsSolidifiedExpiredBatch = pe.PotLife.IsExpiredSolidified != 0;
                    stationsArr[s].PotLifeTotalSec = pe.PotLife.TotalPotLifeSeconds;
                    stationsArr[s].PotLifeRemainingSec = pe.PotLife.RemainingSeconds;
                    break;
                }
            }
        }

        /// <summary>
        /// Faz R7.5 (BUG-5): Saf C# birim testleri ve headless yuklemeler icin hem <see cref="ViscousConcreteSlurrySystem"/>
        /// hem de <see cref="SiteStationAndPileRegistry"/> durumlarini tek adimda geri yukler ve [R7.5-SAVE-RESTORE] loglar.
        /// </summary>
        public readonly void RestoreLiveSystemsPure(
            ViscousConcreteSlurrySystem? slurry,
            SiteStationAndPileRegistry? registry,
            out int restoredPuddles,
            out int restoredPiles,
            out int restoredSheds,
            out int restoredBraziers,
            bool emitDiagnosticLog = true)
        {
            if (slurry != null && HasExplicitSlurryState && (SlurryPuddles == null || SlurryPuddles.Length == 0))
            {
                slurry.ClearAll();
                restoredPuddles = 0;
            }
            else
            {
                restoredPuddles = RestoreSlurryPuddles(slurry, SlurryPuddles);
            }
            RestoreSiteRegistryRecords(registry, out restoredPiles, out restoredSheds, out restoredBraziers);
            if (emitDiagnosticLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    SaveRestoreLogTag,
                    nameof(RestoreLiveSystemsPure),
                    $"puddles={restoredPuddles} piles={restoredPiles} sheds={restoredSheds} braziers={restoredBraziers} bom={HasActiveSiteBomPlan}");
            }
        }

        public readonly void WriteTo(BinaryWriter bw)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));

            bw.Write(Stage1RigidTimberBridge.RevisionV4TailMagic);
            byte flags = 0;
            if (NearSiteBrazierHint) flags |= 1;
            if (WeatherUnderRain) flags |= 2;
            if (HasActiveSiteBomPlan) flags |= 4;
            if (PieceSettlementFlags != null && PieceSettlementFlags.Length > 0) flags |= 8;
            if (HasExplicitSlurryState) flags |= 16;
            bw.Write(flags);
            bw.Write(float.IsFinite(WeatherAmbientTempC) ? WeatherAmbientTempC : 20.0f);
            bw.Write(SiteBomLowStockMask);

            if (HasActiveSiteBomPlan)
            {
                WriteBomCounts(bw, in SiteBomRequired);
                WriteBomCounts(bw, in SiteBomAvailable);
            }

            int puddleCount = SlurryPuddles != null
                ? Math.Min(SlurryPuddles.Length, ViscousConcreteSlurrySystem.MaxActivePuddles)
                : 0;
            bw.Write(puddleCount);
            for (int i = 0; i < puddleCount; i++)
            {
                ref readonly RevisionV4SlurryPuddleSnapshot ps = ref SlurryPuddles![i];
                ref readonly SlurryPuddleHeader h = ref ps.Header;
                bw.Write(h.PuddleIndex);
                bw.Write(h.IsActive);
                bw.Write(h.IsConfinedFormwork);
                bw.Write(h.IsFlowSettled);
                bw.Write(h.IsFullyCured);
                bw.Write((byte)h.DominantMixKind);
                bw.Write(h.WasBlownOut);
                bw.Write(h.IsSubmergedUnderwater);
                bw.Write(h.LoggedWashoutOrFrost);
                bw.Write(h.WetCellCount);
                bw.Write(h.ConfinedCellCount);
                bw.Write(h.OriginWorldX);
                bw.Write(h.OriginWorldZ);
                bw.Write(h.ReferenceWorldY);
                bw.Write(h.FormCenterX);
                bw.Write(h.FormCenterZ);
                bw.Write(h.FormHalfX);
                bw.Write(h.FormHalfZ);
                bw.Write(h.TotalVolumeLiters);
                bw.Write(h.MaxFluidDepthM);
                bw.Write(h.MinSurfaceElevationM);
                bw.Write(h.MaxSurfaceElevationM);
                bw.Write(h.AverageAirVoid01);
                bw.Write(h.AverageCure01);
                bw.Write(h.CompactionFluidizeTimerSec);
                bw.Write(h.CompactionYieldFactor);
                bw.Write(h.LastVisualCure01);
                bw.Write(h.LastTouchOrder);

                SlurryColumnCell[]? cells = ps.Cells;
                int cellCount = cells != null
                    ? Math.Min(cells.Length, ViscousConcreteSlurrySystem.CellsPerPuddle)
                    : 0;
                bw.Write(cellCount);
                for (int c = 0; c < cellCount; c++)
                {
                    ref readonly SlurryColumnCell cell = ref cells![c];
                    bw.Write(cell.BaseElevationM);
                    bw.Write(cell.FluidDepthM);
                    bw.Write(cell.AirVoid01);
                    bw.Write(cell.Cure01);
                    bw.Write((byte)cell.MixKind);
                    bw.Write(cell.IsConfined);
                    bw.Write(cell.IsSettled);
                    bw.Write(cell.HasFrostDamage);
                }
            }

            int potCount = PotLifeEntries != null
                ? Math.Min(PotLifeEntries.Length, Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                : 0;
            bw.Write(potCount);
            for (int i = 0; i < potCount; i++)
            {
                ref readonly RevisionV4PotLifeEntry pe = ref PotLifeEntries![i];
                bw.Write(pe.SlotOrStationId);
                bw.Write(pe.IsStationTrough);
                bw.Write(pe.IsContinuousMixerPowered);
                bw.Write((byte)pe.PotLife.MixKind);
                bw.Write(pe.PotLife.IsActive);
                bw.Write(pe.PotLife.IsExpiredSolidified);
                bw.Write(pe.PotLife.Reserved0);
                bw.Write(pe.PotLife.TotalPotLifeSeconds);
                bw.Write(pe.PotLife.RemainingSeconds);
            }

            int pileCount = SitePiles != null
                ? Math.Min(SitePiles.Length, Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                : 0;
            bw.Write(pileCount);
            for (int i = 0; i < pileCount; i++)
            {
                ref readonly SiteMaterialPileRecord pile = ref SitePiles![i];
                bw.Write(pile.Id);
                bw.Write((byte)pile.Kind);
                bw.Write(pile.MaterialId);
                bw.Write(pile.IsActive);
                bw.Write(pile.Position.X);
                bw.Write(pile.Position.Y);
                bw.Write(pile.Position.Z);
                bw.Write(pile.CurrentCount);
                bw.Write(pile.MaxCapacity);
            }

            int shedCount = TarpaulinSheds != null
                ? Math.Min(TarpaulinSheds.Length, Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                : 0;
            bw.Write(shedCount);
            for (int i = 0; i < shedCount; i++)
            {
                ref readonly SiteTarpaulinShedRecord shed = ref TarpaulinSheds![i];
                bw.Write(shed.Id);
                bw.Write(shed.IsActive);
                bw.Write(shed.Position.X);
                bw.Write(shed.Position.Y);
                bw.Write(shed.Position.Z);
                bw.Write(shed.YawDegrees);
                bw.Write(shed.ShelterRadiusM);
                bw.Write(shed.CanopyHeightM);
            }

            int brazierCount = SiteBraziers != null
                ? Math.Min(SiteBraziers.Length, Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                : 0;
            bw.Write(brazierCount);
            for (int i = 0; i < brazierCount; i++)
            {
                ref readonly SiteBrazierRecord bz = ref SiteBraziers![i];
                bw.Write(bz.Id);
                bw.Write(bz.IsActive);
                bw.Write(bz.IsLit);
                bw.Write(bz.FuelCount);
                bw.Write(bz.Position.X);
                bw.Write(bz.Position.Y);
                bw.Write(bz.Position.Z);
                bw.Write(bz.HeatRadiusM);
                bw.Write(bz.BurnRemainingSec);
            }

            int carrierCount = CargoCarriers != null
                ? Math.Min(CargoCarriers.Length, Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                : 0;
            bw.Write(carrierCount);
            for (int i = 0; i < carrierCount; i++)
            {
                ref readonly RevisionV4CargoCarrierSnapshot cc = ref CargoCarriers![i];
                bw.Write(cc.CarrierId);
                bw.Write((byte)cc.CarrierKind);
                bw.Write(cc.Position.X);
                bw.Write(cc.Position.Y);
                bw.Write(cc.Position.Z);
                bw.Write(cc.YawDegrees);
                bw.Write(cc.TareMassKg);
                bw.Write(cc.CargoMassKg);
                bw.Write(cc.PrimaryItemId);
                bw.Write(cc.PrimaryCount);
                bw.Write(cc.SecondaryItemId);
                bw.Write(cc.SecondaryCount);
            }

            if ((flags & 8) != 0 && PieceSettlementFlags != null)
            {
                int sfCount = Math.Min(PieceSettlementFlags.Length, Stage1RigidTimberBridge.MaxSerializedPiecesCap);
                bw.Write(sfCount);
                bw.Write(PieceSettlementFlags, 0, sfCount);
            }
        }

        public static bool TryReadFrom(
            BinaryReader? br,
            out RevisionV4SavePayload payload,
            out BinarySaveReadStatus status)
        {
            payload = CreateDefault();
            if (br == null)
            {
                status = BinarySaveReadStatus.NullReader;
                return false;
            }

            // Minimum empty v4 tail size: magic(4) + flags(1) + ambientTemp(4) + bomMask(4) + 6 counts(24) = 37 bytes
            if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 37L))
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                return false;
            }

            try
            {
                uint tailMagic = br.ReadUInt32();
                if (tailMagic != Stage1RigidTimberBridge.RevisionV4TailMagic)
                {
                    status = BinarySaveReadStatus.InvalidRevisionTailMagic;
                    payload = CreateDefault();
                    return false;
                }

                byte flags = br.ReadByte();
                payload.NearSiteBrazierHint = (flags & 1) != 0;
                payload.WeatherUnderRain = (flags & 2) != 0;
                payload.HasActiveSiteBomPlan = (flags & 4) != 0;
                bool hasSettlementFlags = (flags & 8) != 0;
                payload.HasExplicitSlurryState = (flags & 16) != 0;

                float rawTemp = br.ReadSingle();
                payload.WeatherAmbientTempC = float.IsFinite(rawTemp) ? rawTemp : 20.0f;
                payload.SiteBomLowStockMask = br.ReadUInt32();

                if (payload.HasActiveSiteBomPlan)
                {
                    if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 88L))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        payload = CreateDefault();
                        return false;
                    }
                    payload.SiteBomRequired = ReadBomCounts(br);
                    payload.SiteBomAvailable = ReadBomCounts(br);
                }

                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    payload = CreateDefault();
                    return false;
                }
                int puddleCount = br.ReadInt32();
                if (puddleCount < 0 || puddleCount > ViscousConcreteSlurrySystem.MaxActivePuddles)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    payload = CreateDefault();
                    return false;
                }
                if (puddleCount > 0)
                {
                    var puddles = new RevisionV4SlurryPuddleSnapshot[puddleCount];
                    for (int i = 0; i < puddleCount; i++)
                    {
                        if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 92L))
                        {
                            status = BinarySaveReadStatus.TruncatedPayload;
                            payload = CreateDefault();
                            return false;
                        }
                        var h = new SlurryPuddleHeader
                        {
                            PuddleIndex = br.ReadInt32(),
                            IsActive = br.ReadByte(),
                            IsConfinedFormwork = br.ReadByte(),
                            IsFlowSettled = br.ReadByte(),
                            IsFullyCured = br.ReadByte(),
                            DominantMixKind = SanitizeMixKind(br.ReadByte()),
                            WasBlownOut = br.ReadByte(),
                            IsSubmergedUnderwater = br.ReadByte(),
                            LoggedWashoutOrFrost = br.ReadByte(),
                            WetCellCount = br.ReadUInt16(),
                            ConfinedCellCount = br.ReadUInt16(),
                            OriginWorldX = br.ReadSingle(),
                            OriginWorldZ = br.ReadSingle(),
                            ReferenceWorldY = br.ReadSingle(),
                            FormCenterX = br.ReadSingle(),
                            FormCenterZ = br.ReadSingle(),
                            FormHalfX = br.ReadSingle(),
                            FormHalfZ = br.ReadSingle(),
                            TotalVolumeLiters = br.ReadSingle(),
                            MaxFluidDepthM = br.ReadSingle(),
                            MinSurfaceElevationM = br.ReadSingle(),
                            MaxSurfaceElevationM = br.ReadSingle(),
                            AverageAirVoid01 = br.ReadSingle(),
                            AverageCure01 = br.ReadSingle(),
                            CompactionFluidizeTimerSec = br.ReadSingle(),
                            CompactionYieldFactor = br.ReadSingle(),
                            LastVisualCure01 = br.ReadSingle(),
                            LastTouchOrder = br.ReadInt64()
                        };

                        int cellCount = br.ReadInt32();
                        if (cellCount < 0 || cellCount > ViscousConcreteSlurrySystem.CellsPerPuddle)
                        {
                            status = BinarySaveReadStatus.InvalidSectionCount;
                            payload = CreateDefault();
                            return false;
                        }
                        if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, (long)cellCount * 20L))
                        {
                            status = BinarySaveReadStatus.TruncatedPayload;
                            payload = CreateDefault();
                            return false;
                        }

                        SlurryColumnCell[]? cells = cellCount > 0 ? new SlurryColumnCell[cellCount] : null;
                        for (int c = 0; c < cellCount; c++)
                        {
                            cells![c] = new SlurryColumnCell
                            {
                                BaseElevationM = br.ReadSingle(),
                                FluidDepthM = MathF.Max(0f, br.ReadSingle()),
                                AirVoid01 = Math.Clamp(br.ReadSingle(), 0f, Stage1RigidTimberBridge.MaxSerializedAirVoid01),
                                Cure01 = Math.Clamp(br.ReadSingle(), 0f, 1f),
                                MixKind = SanitizeMixKind(br.ReadByte()),
                                IsConfined = br.ReadByte(),
                                IsSettled = br.ReadByte(),
                                HasFrostDamage = br.ReadByte()
                            };
                        }

                        puddles[i] = new RevisionV4SlurryPuddleSnapshot
                        {
                            Header = h,
                            Cells = cells
                        };
                    }
                    payload.SlurryPuddles = puddles;
                }

                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    payload = CreateDefault();
                    return false;
                }
                int potCount = br.ReadInt32();
                if (potCount < 0 || potCount > Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    payload = CreateDefault();
                    return false;
                }
                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, ((long)potCount * 18L) + 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    payload = CreateDefault();
                    return false;
                }
                if (potCount > 0)
                {
                    var pots = new RevisionV4PotLifeEntry[potCount];
                    for (int i = 0; i < potCount; i++)
                    {
                        pots[i] = new RevisionV4PotLifeEntry
                        {
                            SlotOrStationId = br.ReadInt32(),
                            IsStationTrough = br.ReadByte(),
                            IsContinuousMixerPowered = br.ReadByte(),
                            PotLife = new ConcretePotLifeState
                            {
                                MixKind = SanitizeMixKind(br.ReadByte()),
                                IsActive = br.ReadByte(),
                                IsExpiredSolidified = br.ReadByte(),
                                Reserved0 = br.ReadByte(),
                                TotalPotLifeSeconds = MathF.Max(0f, br.ReadSingle()),
                                RemainingSeconds = MathF.Max(0f, br.ReadSingle())
                            }
                        };
                    }
                    payload.PotLifeEntries = pots;
                }

                int pileCount = br.ReadInt32();
                if (pileCount < 0 || pileCount > Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    payload = CreateDefault();
                    return false;
                }
                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, ((long)pileCount * 27L) + 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    payload = CreateDefault();
                    return false;
                }
                if (pileCount > 0)
                {
                    var piles = new SiteMaterialPileRecord[pileCount];
                    for (int i = 0; i < pileCount; i++)
                    {
                        piles[i] = new SiteMaterialPileRecord
                        {
                            Id = br.ReadUInt32(),
                            Kind = (SiteMaterialPileKind)br.ReadByte(),
                            MaterialId = br.ReadByte(),
                            IsActive = br.ReadBoolean(),
                            Position = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            CurrentCount = Math.Max(0, br.ReadInt32()),
                            MaxCapacity = Math.Max(0, br.ReadInt32())
                        };
                    }
                    payload.SitePiles = piles;
                }

                int shedCount = br.ReadInt32();
                if (shedCount < 0 || shedCount > Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    payload = CreateDefault();
                    return false;
                }
                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, ((long)shedCount * 29L) + 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    payload = CreateDefault();
                    return false;
                }
                if (shedCount > 0)
                {
                    var sheds = new SiteTarpaulinShedRecord[shedCount];
                    for (int i = 0; i < shedCount; i++)
                    {
                        sheds[i] = new SiteTarpaulinShedRecord
                        {
                            Id = br.ReadUInt32(),
                            IsActive = br.ReadBoolean(),
                            Position = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            YawDegrees = br.ReadSingle(),
                            ShelterRadiusM = MathF.Max(0f, br.ReadSingle()),
                            CanopyHeightM = MathF.Max(0f, br.ReadSingle())
                        };
                    }
                    payload.TarpaulinSheds = sheds;
                }

                int brazierCount = br.ReadInt32();
                if (brazierCount < 0 || brazierCount > Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    payload = CreateDefault();
                    return false;
                }
                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, ((long)brazierCount * 27L) + 4L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    payload = CreateDefault();
                    return false;
                }
                if (brazierCount > 0)
                {
                    var braziers = new SiteBrazierRecord[brazierCount];
                    for (int i = 0; i < brazierCount; i++)
                    {
                        braziers[i] = new SiteBrazierRecord
                        {
                            Id = br.ReadUInt32(),
                            IsActive = br.ReadBoolean(),
                            IsLit = br.ReadBoolean(),
                            FuelCount = br.ReadByte(),
                            Position = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            HeatRadiusM = MathF.Max(0f, br.ReadSingle()),
                            BurnRemainingSec = MathF.Max(0f, br.ReadSingle())
                        };
                    }
                    payload.SiteBraziers = braziers;
                }

                int carrierCount = br.ReadInt32();
                if (carrierCount < 0 || carrierCount > Stage1RigidTimberBridge.MaxSerializedRevisionListCap)
                {
                    status = BinarySaveReadStatus.InvalidSectionCount;
                    payload = CreateDefault();
                    return false;
                }
                if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, (long)carrierCount * 45L))
                {
                    status = BinarySaveReadStatus.TruncatedPayload;
                    payload = CreateDefault();
                    return false;
                }
                if (carrierCount > 0)
                {
                    var carriers = new RevisionV4CargoCarrierSnapshot[carrierCount];
                    for (int i = 0; i < carrierCount; i++)
                    {
                        byte rawKind = br.ReadByte_AfterId(out uint cid, br);
                        carriers[i] = new RevisionV4CargoCarrierSnapshot
                        {
                            CarrierId = cid,
                            CarrierKind = rawKind <= (byte)RevisionV4CargoCarrierKind.ScaffoldMiniPallet
                                ? (RevisionV4CargoCarrierKind)rawKind
                                : RevisionV4CargoCarrierKind.Wheelbarrow,
                            Position = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                            YawDegrees = br.ReadSingle(),
                            TareMassKg = MathF.Max(0f, br.ReadSingle()),
                            CargoMassKg = MathF.Max(0f, br.ReadSingle()),
                            PrimaryItemId = br.ReadInt32(),
                            PrimaryCount = Math.Max(0, br.ReadInt32()),
                            SecondaryItemId = br.ReadInt32(),
                            SecondaryCount = Math.Max(0, br.ReadInt32())
                        };
                    }
                    payload.CargoCarriers = carriers;
                }

                if (hasSettlementFlags)
                {
                    if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, 4L))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        payload = CreateDefault();
                        return false;
                    }
                    int sfCount = br.ReadInt32();
                    if (sfCount < 0 || sfCount > Stage1RigidTimberBridge.MaxSerializedPiecesCap)
                    {
                        status = BinarySaveReadStatus.InvalidSectionCount;
                        payload = CreateDefault();
                        return false;
                    }
                    if (!Stage1RigidTimberBridge.HasRemainingStreamBytes(br, sfCount))
                    {
                        status = BinarySaveReadStatus.TruncatedPayload;
                        payload = CreateDefault();
                        return false;
                    }
                    payload.PieceSettlementFlags = sfCount > 0 ? br.ReadBytes(sfCount) : null;
                }

                status = BinarySaveReadStatus.Success;
                return true;
            }
            catch (EndOfStreamException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                payload = CreateDefault();
                return false;
            }
            catch (IOException)
            {
                status = BinarySaveReadStatus.TruncatedPayload;
                payload = CreateDefault();
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ConcreteMixKind SanitizeMixKind(byte raw) =>
            raw <= (byte)ConcreteMixKind.HydraulicResonanceC40 ? (ConcreteMixKind)raw : ConcreteMixKind.None;

        private static void WriteBomCounts(BinaryWriter bw, in SiteBomCounts c)
        {
            bw.Write(c.Bricks);
            bw.Write(c.Ashlar);
            bw.Write(c.Logs);
            bw.Write(c.Planks);
            bw.Write(c.MortarBuckets);
            bw.Write(c.ConcreteBuckets);
            bw.Write(c.CementBags);
            bw.Write(c.Formwork);
            bw.Write(c.Rebar);
            bw.Write(c.SteelHColumns);
            bw.Write(c.SteelXBraces);
        }

        private static SiteBomCounts ReadBomCounts(BinaryReader br) => new SiteBomCounts
        {
            Bricks = Math.Max(0, br.ReadInt32()),
            Ashlar = Math.Max(0, br.ReadInt32()),
            Logs = Math.Max(0, br.ReadInt32()),
            Planks = Math.Max(0, br.ReadInt32()),
            MortarBuckets = Math.Max(0, br.ReadInt32()),
            ConcreteBuckets = Math.Max(0, br.ReadInt32()),
            CementBags = Math.Max(0, br.ReadInt32()),
            Formwork = Math.Max(0, br.ReadInt32()),
            Rebar = Math.Max(0, br.ReadInt32()),
            SteelHColumns = Math.Max(0, br.ReadInt32()),
            SteelXBraces = Math.Max(0, br.ReadInt32())
        };
    }

    internal static class RevisionV4BinaryReaderExtensions
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte ReadByte_AfterId(this BinaryReader br, out uint id, BinaryReader _)
        {
            id = br.ReadUInt32();
            return br.ReadByte();
        }
    }
}

#if UNITY_5_3_OR_NEWER
namespace Stratocraft.Character
{
    /// <summary>
    /// KM-6.2: _worldChunks voksel haritasindan sifir PhysX bagimliligi ile zemin malzemesi ve yuzey yuksekligi okuyan ornekleyici.
    /// </summary>
    public sealed class WorldChunkVoxelSoilSampler : IVoxelSoilSampler
    {
        public Dictionary<(int cx, int cz), uint[]>? WorldChunks;

        public bool TrySampleSolidMaterialAt(float worldX, float worldY, float worldZ, out byte materialId)
        {
            materialId = MaterialIdCatalog.Air;
            if (WorldChunks == null) return false;

            int wx = Mathf.FloorToInt(worldX);
            int wy = Mathf.FloorToInt(worldY);
            int wz = Mathf.FloorToInt(worldZ);
            if (wy < 1 || wy >= 256) return false;

            int cx = wx >> 4;
            int cz = wz >> 4;
            if (!WorldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null) return false;

            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            int col = (lz << 4) | lx;
            byte mat = VoxelBitUtility.GetMaterialId(voxels[(wy << 8) | col]);
            if (mat == MaterialIdCatalog.Air || mat == MaterialIdCatalog.FiniteWaterSurface || mat == MaterialIdCatalog.FiniteLavaSurface)
            {
                return false;
            }

            // Surface Nets (IsoLevel=64, FullDensity=127) en ust kati vokselin yuzeyini wy + 0.50m'de cizer;
            // ustu bos olan yuzey vokselinin wy + 0.55m ustu gercekte acik havadir (duz zeminde sahte 0.5m gomulme olcmeyi onler).
            if (wy + 1 < (voxels.Length >> 8))
            {
                byte aboveMat = VoxelBitUtility.GetMaterialId(voxels[((wy + 1) << 8) | col]);
                if ((aboveMat == MaterialIdCatalog.Air || aboveMat == MaterialIdCatalog.FiniteWaterSurface || aboveMat == MaterialIdCatalog.FiniteLavaSurface) &&
                    (worldY - wy) > 0.55f)
                {
                    return false;
                }
            }

            materialId = mat;
            return true;
        }

        public bool TrySampleGroundSurfaceY(float worldX, float worldZ, float referenceY, out float groundSurfaceY, out byte topMaterialId)
        {
            groundSurfaceY = referenceY;
            topMaterialId = MaterialIdCatalog.Dirt;
            if (WorldChunks == null) return false;

            int wx = Mathf.FloorToInt(worldX);
            int wz = Mathf.FloorToInt(worldZ);
            int cx = wx >> 4;
            int cz = wz >> 4;
            if (!WorldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null) return false;

            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            int col = (lz << 4) | lx;
            int maxY = voxels.Length >> 8;
            int startY = Mathf.Clamp(Mathf.RoundToInt(referenceY) + 2, 2, maxY - 2);

            for (int y = startY; y >= 1; y--)
            {
                uint raw = voxels[(y << 8) | col];
                if (!Stage1PlayerMovementBridge.IsHardCollisionVoxelPure(raw)) continue;
                // Agac govdesi, dal veya cali ASLA zemin/cukur sayilmaz!
                if (Stage1LogArchCartController.IsTreeOrVerticalObstacleVoxel(raw)) continue;

                uint above = (y + 1 < maxY) ? voxels[((y + 1) << 8) | col] : 0u;
                groundSurfaceY = Stage1PlayerMovementBridge.GetVoxelWalkableTopYPure(raw, above, y);
                topMaterialId = VoxelBitUtility.GetMaterialId(raw);
                return true;
            }

            return false;
        }


        public float SampleSurfaceHeightY(float worldX, float worldZ, float fallbackY)
        {
            if (Stage1LogArchCartController.TryRaycastRenderedTerrainY(worldX, worldZ, fallbackY, out float meshY))
                return meshY;
            return TrySampleGroundSurfaceY(worldX, worldZ, fallbackY + 3.5f, out float gy, out _) ? gy : fallbackY;
        }
    }

    /// <summary>
    /// KM-6.2 / DOK4: Tek-Parca Rijit/Elastik Ahsap Yapi Koprusu (Gercek 3 Katli Ahsap Ev Pilotu).
    /// - Gercek agac govdesi kalinligi (0.50m-0.62m), dogru SharedVoxelMaterial LUT ahsap renkleri (0 yeni doku VRAM).
    /// - Katı oyuncu carpismasi + 1./2./3. kat yurunebilir ahsap dosemeler ve merdivenler.
    /// - Her sutun, duvar kutugu, kiris, doseme ve cati paneli bagimsiz tek-parca RigidStructurePiece olarak yasar.
    /// </summary>
    public sealed partial class Stage1RigidTimberBridge
    {
        private readonly WorldChunkVoxelSoilSampler _soilSampler = new();
        private readonly TimberStaticEquilibriumSolver _staticSolver = new();
        private readonly XpbdRigidTimberSolver _xpbdSolver = new();
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(512);
        private readonly List<FacetedVoxelTriangle> _joineryHardwareScratch = new(64);
        private readonly List<FacetedVoxelTriangle> _chunkBakeTriScratch = new(8192);
        private readonly List<FacetedVoxelTriangle> _chunkBakeColliderTriScratch = new(8192);
        private readonly List<FacetedVoxelTriangle> _pieceLocalTriScratch = new(512);

        private sealed class BakedTimberChunkVisual
        {
            public int Cx;
            public int Cz;
            public GameObject? ChunkGo;
            public MeshFilter? Filter;
            public MeshRenderer? Renderer;
            public MeshCollider? Collider;
            public Mesh? SharedMesh;
            public Mesh? ColliderMesh;
            public int BakedPieceCount;
            public bool BakedSettlementPinsIncluded;
            public bool HasSettlementPiecesWithPins;
        }

        private struct PieceFastenerPinRecord
        {
            public Vector3 LocalHeadPos;
            public Vector3 LocalNormal;
            public byte FastenerKindByte;
            public byte MaterialId;
            public byte SunkFlag;
        }

        private struct PieceFastenerPinSet
        {
            public byte Count;
            public PieceFastenerPinRecord P0, P1, P2, P3, P4, P5, P6, P7;

            public readonly PieceFastenerPinRecord Get(int idx) => idx switch
            {
                0 => P0,
                1 => P1,
                2 => P2,
                3 => P3,
                4 => P4,
                5 => P5,
                6 => P6,
                _ => P7
            };

            public void Set(int idx, in PieceFastenerPinRecord rec)
            {
                switch (idx)
                {
                    case 0: P0 = rec; break;
                    case 1: P1 = rec; break;
                    case 2: P2 = rec; break;
                    case 3: P3 = rec; break;
                    case 4: P4 = rec; break;
                    case 5: P5 = rec; break;
                    case 6: P6 = rec; break;
                    default: P7 = rec; break;
                }
            }

            public int Add(in PieceFastenerPinRecord rec)
            {
                if (Count >= 8) return -1;
                int idx = Count;
                Set(idx, in rec);
                Count = (byte)(idx + 1);
                return idx;
            }

            public void SetSunk(int idx, byte sunk)
            {
                if ((uint)idx >= Count) return;
                PieceFastenerPinRecord r = Get(idx);
                r.SunkFlag = sunk;
                Set(idx, in r);
            }

            public void Truncate(int newCount)
            {
                int clamped = System.Math.Clamp(newCount, 0, (int)Count);
                Count = (byte)clamped;
            }
        }

        private struct PieceRafterHardwareRecord
        {
            public byte HasHardware;
            public byte HasCollarPoint;
            public Vector3 EaveLocalPt;
            public Vector3 RidgeLocalPt;
            public Vector3 CollarLocalPt;
        }

        private struct SwingInVisualAnim
        {
            public bool Active;
            public int PieceIndex;
            public Vector3 StartPos;
            public Vector3 EndPos;
            public Quaternion StartRot;
            public Quaternion EndRot;
            public float Elapsed;
            public float Duration;
        }

        private RigidStructurePiece[] _pieces = new RigidStructurePiece[128];
        private SoilEmbedProfile[] _soilProfiles = new SoilEmbedProfile[128];
        private PieceCarpentryProfile[] _carpentryProfiles = new PieceCarpentryProfile[128];
        private CornerBond4Interface[] _bonds = new CornerBond4Interface[256];
        private GameObject?[] _pieceVisuals = new GameObject?[128];
        private FacetedVoxelTriangle[]?[] _pieceCustomLocalTris = new FacetedVoxelTriangle[]?[128];
        private byte[] _pieceGeometryShapeKind = new byte[128]; // 0=Cylinder, 1=Box, 2=CustomMesh
        private PieceFastenerPinSet[] _pieceFastenerPins = new PieceFastenerPinSet[128];
        private PieceRafterHardwareRecord[] _pieceRafterHardware = new PieceRafterHardwareRecord[128];
        private int[] _pieceBakedChunkCx = new int[128];
        private int[] _pieceBakedChunkCz = new int[128];
        private byte[] _pieceIsInBakedChunk = new byte[128];
        private float[] _pieceSettleAccumSec = new float[128];
        private float[] _pieceDynamicAgeSec = new float[128];
        private Vector3[] _pieceHalfExtents = new Vector3[128];
        private byte[] _pieceMaterialIds = new byte[128];
        private byte[] _pieceRole = new byte[128];              // StructuralElementRole (0..63)
        private byte[] _pieceMortarType = new byte[128];        // MortarType (0..6)
        private float[] _pieceCureRatio01 = CreateFilledFloatArray(128, 1f); // [0..1], default 1f (ahsap) veya 0f (harcli/beton)
        private float[] _pieceMaturityDegSec = new float[128];  // Nurse-Saul M(t)
        private byte[] _pieceTempFlags = new byte[128];         // TemporarySupportFlags
        private float[] _pieceFillRatio01 = CreateFilledFloatArray(128, 1f); // 0.25..1.0 sivi beton dolum orani
        private byte[] _pieceConcreteMixKind = new byte[128];                // ConcreteMixKind (0..4)
        private float[] _pieceAirVoid01 = new float[128];                    // [0..0.35] taze beton hava boslugu
        private int[] _pieceLinkedSlurryPuddleIdx = CreateFilledIntArray(128, -1); // ViscousConcreteSlurrySystem ada indeksi
        private byte[] _piecePaintColorId = new byte[128];                   // 0=Boyasiz, 1..8=8 renk paleti
        private byte[] _pieceEnvDamageFlags = new byte[128];                 // PieceEnvDamageFlags (5N1K Alan 1 & 3, DOKUNULMAZ)
        private byte[] _pieceStructuralMetaFlags = new byte[128];            // PieceStructuralMetaFlags (5N1K A.0a / B.0 ortak dizi)
        private float[] _pieceWarningCrackTimerSec = new float[128];         // Alan B (B.8): 1.50s diegetic catlak sayaci (diske KAYDEDILMEZ!)
        private byte[] _pieceWarningCrackExpired = new byte[128];            // Alan B (B.8): 1.50s doldu -> hala zorlaniyorsa aninda cokme!
        private byte[] _pieceWarningFlags = new byte[128];                   // Alan B (B.5b/B.6/B.7/B.8): cozucu uyari bayraklari (0 B GC)
        private bool _hasWarningCrackPieces;
        private float _maxIndexedPieceHalfExtXZ;
        private float _groundWind10mMps;
        private System.Numerics.Vector2 _groundWind10mDirXZ;
        public const float TunnelStepM = 0.40f;
        public const int TunnelConsecVoidSteps = 4;
        public const float TunnelVoidRatioLimit = 0.60f;
        public const float GroundLossTolM = 0.35f;
        public event Action<Vector3, byte>? OnStructuralDiegeticWarning;
        private float[] _piecePlacedAtGameSec = new float[128];              // Yerlestirildigi _bridgeElapsedTimeSec zamani
        private float[] _pieceMoisture01 = CreateFilledFloatArray(128, 0.25f);
        private float[] _pieceDecay01 = new float[128];
        private float[] _pieceRealWidthM = new float[128];
        private float[] _pieceRealThicknessM = new float[128];
        private float[] _pieceSawCutProgress01 = new float[128];
        private float[] _pieceSeamAirLeakPenalty = new float[128];
        public ViscousConcreteSlurrySystem? ConcreteSlurrySystemRef;
        public Func<float, float, float>? SlurryTerrainHeightSamplerRef;
        public bool NearSiteBrazierHint;
        public event Action<Vector3, ConcreteMixKind>? OnConcreteBlowoutOrSpill;
        public event Action<int, uint>? OnSupportPieceBrokenOrRemoved;
        public Func<PhysicalCarryState?>? CapturePlayerCarryStateCallback;
        public Action<PhysicalCarryState>? RestorePlayerCarryStateCallback;
        private RevisionV4SavePayload _revisionV4Payload = RevisionV4SavePayload.CreateDefault();
        private RevisionV5SavePayload _revisionV5Payload = RevisionV5SavePayload.CreateDefault();
        private RevisionV6SavePayload _revisionV6Payload = RevisionV6SavePayload.CreateDefault();
        private RevisionV7SavePayload _revisionV7Payload = RevisionV7SavePayload.CreateDefault();
        private int _watchdogSuspendedFramesAfterLoad;
        public BinarySaveReadStatus LastBinaryReadStatus { get; private set; } = BinarySaveReadStatus.Success;
        public int LastLoadedBinaryFormatVersion { get; private set; } = BinaryFormatVersion;
        public string LastBinaryReadWarningMessage { get; private set; } = string.Empty;
        public int WatchdogSuspendedFramesAfterLoad => _watchdogSuspendedFramesAfterLoad;
        public ref readonly RevisionV4SavePayload CurrentRevisionV4Payload => ref _revisionV4Payload;
        public ref readonly RevisionV5SavePayload CurrentRevisionV5Payload => ref _revisionV5Payload;
        public ref readonly RevisionV6SavePayload CurrentRevisionV6Payload => ref _revisionV6Payload;
        public ref readonly RevisionV7SavePayload CurrentRevisionV7Payload => ref _revisionV7Payload;
        public void SetPendingRevisionV4Payload(in RevisionV4SavePayload payload) => _revisionV4Payload = payload;
        public void SetPendingRevisionV5Payload(in RevisionV5SavePayload payload) => _revisionV5Payload = payload;
        public void SetPendingRevisionV7Payload(in RevisionV7SavePayload payload) => _revisionV7Payload = payload;
        public void SuspendWatchdogAfterLoad(int frames = DefaultPostLoadWatchdogSuspendFrames)
        {
            _watchdogSuspendedFramesAfterLoad = Math.Max(0, frames);
            _groundWatchdogTimer = 0f;
        }
        private float[] _prevVerticalVel = new float[128];
        private byte[] _pieceRemoved = new byte[128];
        private byte[] _pieceAnchoredNotified = new byte[128];
        private byte[] _gablePieceRole = new byte[128]; // 1=BevelLog, 2=BoardAndBatten, 3=WattleGable, 4=Bargeboard, 5=HipRoofTri
        private byte[] _gableWattleState = new byte[128]; // 0=Yok, 1=Ham Orgu, 2=Kil/Kirec Sivali
        private byte[] _wallPlasterStage = new byte[128]; // 0=Ciplak, 1=Yosun, 2=IslakSamanKil, 3=KurumusSiva, 4=KirecBadana
        private float[] _wallPlasterCure01 = new float[128];
        private byte[] _interiorRoleFlags = new byte[128]; // bit0=TavanYalitimi, bit1=KorkulukBolme, bit2=YagmurOlugu, bit3=MerdivenYarim
        private byte[] _plankStripCount = new byte[128];
        private byte[] _pieceSettlementFlags = new byte[128]; // bit0=SettlementGenerated, bit1=PlayerModified
        private int[] _activeDynamicSlotOfPiece = CreateFilledIntArray(128, -1);
        private readonly List<int> _activeDynamicPieceIndices = new(128);
        private readonly Stack<int> _freePieceSlots = new(MinFreePieceSlotsPoolCapacity);
        private readonly HashSet<uint> _unloadedPieceIdsScratch = new();
        private readonly HashSet<int> _unloadIslandIdsScratch = new();
        private readonly HashSet<int> _protectedIslandIdsScratch = new();
        private readonly List<(int cx, int cz)> _unloadAffectedChunksScratch = new(32);
        private readonly List<SettlementHorizonLodEntry> _horizonLodEntries = new(256);
        private Matrix4x4[] _hlodCachedMatrices = new Matrix4x4[1024];
        private int _hlodCachedCount;
        private Mesh? _hlodProxyMesh;
        private Material? _hlodProxyMaterial;
        private int _livePieceCount;
        private const int MaxActiveDynamicDebrisCap = 96;
        private const float BakedChunkActiveRenderRadiusM = 116.0f;
        public float LastConsumedPlankSpanLengthM { get; private set; }
        private readonly SwingInVisualAnim[] _swingInAnims = new SwingInVisualAnim[8];
        private struct PendingTimberColliderBake
        {
            public JobHandle Handle;
            public Mesh Mesh;
            public BakedTimberChunkVisual Bucket;
        }

        private readonly Dictionary<(int cx, int cz), BakedTimberChunkVisual> _bakedChunks = new();
        private readonly HashSet<(int cx, int cz)> _dirtyBakedChunks = new();
        private readonly Dictionary<(int cx, int cz), float> _dirtyBakedChunkStampSec = new();
        private readonly List<(int cx, int cz)> _dirtyBakedChunksScratch = new(64);
        private readonly Dictionary<(int cx, int cz), PendingTimberColliderBake> _pendingTimberColliderBakes = new();
        private readonly List<(int cx, int cz)> _completedTimberColliderBakeKeysScratch = new(16);
        private float _bridgeElapsedTimeSec;
        private const float DirtyBakedChunkDebounceSec = 0.20f;
        private int _lastTimberShadowCullCx = int.MinValue;
        private int _lastTimberShadowCullCz = int.MinValue;
        private readonly HashSet<int> _dirtyIslandIds = new();
        private readonly List<int> _dirtyIslandIdsScratch = new(32);
        private readonly HashSet<int> _clearedIslandsScratch = new();
        private readonly Dictionary<uint, int> _pieceIdToIdx = new(256);
        private byte[] _pieceHasLiveLoadSupportScratch = new byte[128];
        private Transform? _bakedTimberChunksRoot;
        private Material? _lastSharedVoxelMat;
        public TimberChunkSpatialIndex SpatialIndex { get; } = new();
        private int[] _spatialQueryIndicesScratch = new int[1024];
        private int[] _watchdogSpatialScratch = new int[1024];
        private int[] _bakeChunkSpatialScratch = new int[2048];
        private int[] _plankContactsSpatialScratch = new int[1024];
        private int[] _plankAuxSpatialScratch = new int[1024];
        private int[] _placementNearbySpatialScratch = new int[1024];
        private int[] _inclinedNearbySpatialScratch = new int[1024];
        private int[] _inclinedValidLowScratch = new int[256];
        private int[] _inclinedValidHighScratch = new int[256];
        private int[] _spatialVisitStampScratch = new int[1024];
        private int _spatialVisitStampCounter;
        private readonly int[] _windObbQueryScratch = new int[128];
        private float _lastWindObbTime = -10f;
        private Vector3 _lastWindObbPos;
        private Vector2 _lastWindObbWindDirXZ;
        private int _lastWindObbStructGen = -1;
        private float _lastWindObbProbeYOffset = -1f;
        private float _lastWindObbExposure01 = 1.0f;

        private int _pieceCount;
        private int _wetPlasterCount;
        private int _mortarCureScanCursor;
        public bool WeatherUnderRain { get; set; }
        public float WeatherAmbientTempC { get; set; } = 20.0f;
        public bool IsCreativeCuringMode { get; set; }
        private readonly uint[] _registeredBridgeArchLadderTokens = new uint[16];
        private readonly int[] _archLadderRailIndicesScratch = new int[32];
        private int _registeredBridgeArchLadderCount;
        public Stage1TimberSiteRigController? SiteRigControllerRef { get; set; }
        public ViscousConcreteSlurryVisualController? ConcreteSlurryVisualControllerRef { get; set; }
        public Stage1WheelbarrowController? WheelbarrowControllerRef { get; set; }
        public Stage1LogArchCartController? LogArchCartControllerRef { get; set; }
        public Action<List<RevisionV4PotLifeEntry>>? CaptureInventoryPotLifeCallback { get; set; }
        public Action<RevisionV4PotLifeEntry[]?>? RestoreInventoryPotLifeCallback { get; set; }
        private readonly RaycastHit[] _shelterRaycastScratch = new RaycastHit[4];
        private readonly List<RevisionV4CargoCarrierSnapshot> _cargoCarrierSaveScratch = new(16);
        private readonly List<RevisionV4PotLifeEntry> _potLifeSaveScratch = new(32);
        private int _bondCount;
        private uint _nextPieceId = 10000;
        private uint _nextBondId = 1;
        private int _nextIslandId = 1;
        private long _simTick;
        private bool _hasDynamicPieces;
        private bool _needsStaticReeval;
        private bool _reevalAllIslands;
        private float _revalCooldown;
        private float _groundWatchdogTimer;
        public ReadOnlySpan<byte> PieceStructuralMetaFlagsSpan => _pieceStructuralMetaFlags.AsSpan(0, _pieceCount);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public byte GetPieceStructuralMetaFlags(int pieceIdx) =>
            (uint)pieceIdx < (uint)_pieceCount && _pieceRemoved[pieceIdx] == 0 ? _pieceStructuralMetaFlags[pieceIdx] : (byte)0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetPieceStructuralMetaFlags(int pieceIdx, byte flags)
        {
            if ((uint)pieceIdx < (uint)_pieceCount) _pieceStructuralMetaFlags[pieceIdx] = flags;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OrPieceStructuralMetaFlags(int pieceIdx, PieceStructuralMetaFlags flag)
        {
            if ((uint)pieceIdx < (uint)_pieceCount) _pieceStructuralMetaFlags[pieceIdx] |= (byte)flag;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ClearPieceStructuralMetaFlags(int pieceIdx, PieceStructuralMetaFlags flag)
        {
            if ((uint)pieceIdx < (uint)_pieceCount) _pieceStructuralMetaFlags[pieceIdx] &= (byte)~flag;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool HasPieceStructuralMetaFlag(int pieceIdx, PieceStructuralMetaFlags flag) =>
            (uint)pieceIdx < (uint)_pieceCount && _pieceRemoved[pieceIdx] == 0 &&
            PieceStructuralMetaFlagsUtil.HasFlag(_pieceStructuralMetaFlags[pieceIdx], flag);

        public int ActivePieceCount => _pieceCount;
        public int LivePieceCount => _livePieceCount;
        public int ActiveDynamicPieceCount => _activeDynamicPieceIndices.Count;
        public int HorizonLodEntryCount => _horizonLodEntries.Count;
        public bool HasDynamicPieces => _hasDynamicPieces;
        public float LastSpawnedCabinGroundY { get; private set; }

        private static int[] CreateFilledIntArray(int length, int value)
        {
            int[] arr = new int[length];
            Array.Fill(arr, value);
            return arr;
        }

        private static float[] CreateFilledFloatArray(int length, float value)
        {
            float[] arr = new float[length];
            Array.Fill(arr, value);
            return arr;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ResetPieceStructuralMetadataSlot(int idx)
        {
            _pieceRole[idx] = 0;
            _pieceMortarType[idx] = 0;
            _pieceCureRatio01[idx] = 1f;
            _pieceMaturityDegSec[idx] = 0f;
            _pieceTempFlags[idx] = 0;
            _pieceFillRatio01[idx] = 1f;
            _pieceConcreteMixKind[idx] = 0;
            _pieceAirVoid01[idx] = 0f;
            _pieceLinkedSlurryPuddleIdx[idx] = -1;
            _piecePaintColorId[idx] = 0;
            _pieceEnvDamageFlags[idx] = 0;
            _pieceStructuralMetaFlags[idx] = 0;
            _pieceWarningCrackTimerSec[idx] = 0f;
            _pieceWarningCrackExpired[idx] = 0;
            _pieceWarningFlags[idx] = 0;
            _piecePlacedAtGameSec[idx] = _bridgeElapsedTimeSec;
            _pieceMoisture01[idx] = 0.25f;
            _pieceDecay01[idx] = 0f;
            _pieceRealWidthM[idx] = 0f;
            _pieceRealThicknessM[idx] = 0f;
            _pieceSawCutProgress01[idx] = 0f;
            _pieceSeamAirLeakPenalty[idx] = 0f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetPieceMoisture01(int pieceIdx) =>
            (uint)pieceIdx < (uint)_pieceCount && _pieceRemoved[pieceIdx] == 0 ? _pieceMoisture01[pieceIdx] : 0f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetPieceDecay01(int pieceIdx) =>
            (uint)pieceIdx < (uint)_pieceCount && _pieceRemoved[pieceIdx] == 0 ? _pieceDecay01[pieceIdx] : 0f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetPieceSeamAirLeakPenalty(int pieceIdx) =>
            (uint)pieceIdx < (uint)_pieceCount && _pieceRemoved[pieceIdx] == 0 ? _pieceSeamAirLeakPenalty[pieceIdx] : 0f;

        /// <summary>
        /// Faz U6/U7 kamu sorgusu: Bileşik kapı menteşe tork hesabı için taşıyıcı elemanın gerçek kesit/malzeme kapasitesini döner (0 B GC).
        /// </summary>
        public bool TryGetPieceSupportInfo(
            int pieceIdx,
            out TimberWoodSpecies species,
            out float widthM,
            out float depthM,
            out float moisture01,
            out float maxDoorTorqueNm,
            out bool isStaticAnchored)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                species = TimberWoodSpecies.Oak;
                widthM = 0f;
                depthM = 0f;
                moisture01 = 0f;
                maxDoorTorqueNm = 0f;
                isStaticAnchored = false;
                return false;
            }

            ref readonly RigidStructurePiece p = ref _pieces[pieceIdx];
            isStaticAnchored = p.State == RigidTimberState.StaticAnchored;
            species = p.Species;
            moisture01 = _pieceMoisture01[pieceIdx];
            widthM = _pieceRealWidthM[pieceIdx] > 0.01f ? _pieceRealWidthM[pieceIdx] : Mathf.Max(p.DiameterM, p.HalfExtents.X * 2f);
            depthM = _pieceRealThicknessM[pieceIdx] > 0.01f ? _pieceRealThicknessM[pieceIdx] : Mathf.Max(p.DiameterM, p.HalfExtents.Z * 2f);

            maxDoorTorqueNm = p.Kind switch
            {
                RigidTimberPieceKind.SteelHBeam => HingedCompositeDoorSystem.GetPresetSupportMaxTorqueNm(DoorSupportPresetKind.StructuralSteelHBeam),
                RigidTimberPieceKind.ConcreteElement => HingedCompositeDoorSystem.GetPresetSupportMaxTorqueNm(DoorSupportPresetKind.ReinforcedConcreteColumnC25),
                RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone =>
                    HingedCompositeDoorSystem.GetPresetSupportMaxTorqueNm(DoorSupportPresetKind.MasonryBrickOrAshlarJamb),
                _ => HingedCompositeDoorSystem.ComputeWoodSupportMaxTorqueNm(species, widthM, depthM, moisture01) *
                     WoodSpeciesPhysicsLut.EvaluateDecayStrengthMultiplier(_pieceDecay01[pieceIdx])
            };
            return true;
        }

        /// <summary>
        /// Faz U6 kamu sorgusu: Verilen menteşe noktasına en yakın geçerli taşıyıcı direği/söveyi ve güvenli tork limitini döner (0 B GC).
        /// </summary>
        public bool TryFindNearestDoorSupportPiece(
            Vector3 worldPos,
            float maxDistM,
            out int supportPieceIdx,
            out float supportMaxTorqueNm,
            out Vector3 anchorWorldPos)
        {
            supportPieceIdx = -1;
            supportMaxTorqueNm = HingedCompositeDoorSystem.GetPresetSupportMaxTorqueNm(DoorSupportPresetKind.PineStud10x10);
            anchorWorldPos = worldPos;

            float bestSq = maxDistM * maxDistM;
            int nearCount = QueryNearbyPiecesIntoScratch(worldPos.x, worldPos.z, maxDistM + 1.5f, _placementNearbySpatialScratch);
            for (int q = 0; q < nearCount; q++)
            {
                int i = _placementNearbySpatialScratch[q];
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored)
                    continue;
                RigidTimberPieceKind k = _pieces[i].Kind;
                if (k is not (RigidTimberPieceKind.Post or RigidTimberPieceKind.Log or RigidTimberPieceKind.Beam or RigidTimberPieceKind.Plank
                    or RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.ConcreteElement or RigidTimberPieceKind.SteelHBeam))
                    continue;

                Vector3 p = ToUnityVec3(_pieces[i].Position);
                float dx = p.x - worldPos.x;
                float dz = p.z - worldPos.z;
                float dy = (p.y - worldPos.y) * 0.35f;
                float dSq = dx * dx + dy * dy + dz * dz;
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    supportPieceIdx = i;
                    anchorWorldPos = new Vector3(p.x, worldPos.y, p.z);
                }
            }

            if (supportPieceIdx < 0)
                return false;

            TryGetPieceSupportInfo(supportPieceIdx, out _, out _, out _, out _, out supportMaxTorqueNm, out _);
            return true;
        }

        /// <summary>
        /// Faz U6 (U7-2): Menteşe torku taşıyıcı çıta/direk kapasitesini aştığında (tau > tauMax) taşıyıcı parçayı fiziksel olarak kırar,
        /// bağları koparır (BondBreak) ve bağlı bileşik kapının tek parça devrilmesini tetikler.
        /// </summary>
        public bool TryBreakSupportPieceFromDoorOverload(
            int supportPieceIdx,
            float appliedTorqueNm,
            out string feedback)
        {
            feedback = string.Empty;
            if ((uint)supportPieceIdx >= (uint)_pieceCount || _pieceRemoved[supportPieceIdx] != 0)
                return false;

            uint pid = _pieces[supportPieceIdx].PieceId;
            int islandId = _pieces[supportPieceIdx].IslandId;
            _pieces[supportPieceIdx].Damage01 = 1.0f;
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), pid);

            if (_pieces[supportPieceIdx].State == RigidTimberState.StaticAnchored)
            {
                _pieces[supportPieceIdx].State = RigidTimberState.DynamicActive;
                _pieces[supportPieceIdx].InvMass = 1f / MathF.Max(1f, _pieces[supportPieceIdx].MassKg);
                RegisterActiveDynamicPiece(supportPieceIdx);
                SyncPieceVisualLifecycle(supportPieceIdx, _lastSharedVoxelMat);
            }

            MarkIslandDirty(islandId);
            MarkIslandPlayerModified(islandId);
            MarkStructureDirty();
            OnSupportPieceBrokenOrRemoved?.Invoke(supportPieceIdx, pid);
            InteriorControllerRef?.NotifySupportPieceBroken(supportPieceIdx);

            feedback = $"💥 TAŞIYICI ÇITA KIRILDI! ({appliedTorqueNm:F0} N·m kapı torku taşıyıcıyı kırdı — kapı ekseninden kurtulup devrildi!)";
            return true;
        }

        /// <summary>
        /// Faz U1 / Dalga 3 (EN 350): Yağmur/nem ve zemin temasında maruz kalan tüm ahşap parçaların
        /// (RoofSheathing ve LadderRungFrame dahil) nem/çürüme değerlerini canlı sıcaklıkla ilerletir (0 B GC).
        /// </summary>
        public int StepWoodSpeciesDecay(float dtSeconds, bool isRaining)
        {
            if (dtSeconds <= 0f || _pieceCount == 0)
                return 0;

            float ambientTempC = WeatherAmbientTempC;
            int updated = 0;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                RigidTimberPieceKind k = _pieces[i].Kind;
                if (!WoodSpeciesPhysicsLut.IsDecayableWoodPieceKind(k))
                    continue;

                bool shelteredByPlaster = _wallPlasterStage[i] >= 3; // Sivali/badanali duvar yagmurdan korunur
                bool rainExposed = isRaining && !shelteredByPlaster;
                float prevMoist = _pieceMoisture01[i];
                float nextMoist = WoodSpeciesPhysicsLut.StepWoodMoisture01(prevMoist, rainExposed, dtSeconds);
                _pieceMoisture01[i] = nextMoist;

                if (shelteredByPlaster) continue;

                bool groundContact = _soilProfiles[i].EmbedDepthM > 0.05f || (_pieces[i].Flags & 2) != 0;
                float wetness01 = groundContact ? MathF.Max(nextMoist, 0.85f) : nextMoist;
                float prev = _pieceDecay01[i];
                float next = WoodSpeciesPhysicsLut.StepWoodDecay01(
                    _pieces[i].Species,
                    prev,
                    wetness01,
                    dtSeconds,
                    groundContact,
                    ambientTempC);
                if (next > prev + 1e-7f)
                {
                    _pieceDecay01[i] = next;
                    updated++;
                }
            }
            return updated;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetPieceConcreteChemistry(
            int pieceIdx,
            out ConcreteMixKind mixKind,
            out float airVoid01,
            out float cure01,
            out float strengthMultiplier)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                mixKind = ConcreteMixKind.None;
                airVoid01 = 0f;
                cure01 = 1f;
                strengthMultiplier = 1f;
                return false;
            }

            mixKind = _pieceConcreteMixKind[pieceIdx] != 0
                ? (ConcreteMixKind)_pieceConcreteMixKind[pieceIdx]
                : (_pieceMortarType[pieceIdx] == (byte)MortarType.PortlandConcrete
                    ? ConcreteMixKind.StructuralC25
                    : ConcreteMixKind.None);
            airVoid01 = _pieceAirVoid01[pieceIdx];
            cure01 = _pieceCureRatio01[pieceIdx];
            strengthMultiplier = mixKind != ConcreteMixKind.None
                ? ConcreteMixConstants.GetStrengthMultiplier(mixKind) *
                  ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(airVoid01)
                : 1f;
            return mixKind != ConcreteMixKind.None;
        }

        /// <summary>
        /// Faz 3.2+: Parca icin cok-ekollu yapisal rol, harc turu, baslangic kur orani ve gecici kalip/dikme bayraklarini 0-GC olarak atar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetPieceStructuralMetadata(int pieceIdx, byte role, byte mortarType, float initialCure01, byte tempFlags)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return;
            _pieceRole[pieceIdx] = role;
            _pieceMortarType[pieceIdx] = mortarType;
            float clampedCure = Mathf.Clamp01(initialCure01);
            _pieceCureRatio01[pieceIdx] = clampedCure;
            if (clampedCure <= 0f)
            {
                _pieceMaturityDegSec[pieceIdx] = 0f;
            }
            _pieceTempFlags[pieceIdx] = tempFlags;
        }

        /// <summary>
        /// Faz 3.2+: Parcanin cok-ekollu yapisal rol, harc, kur orani, Nurse-Saul olgunluk ve gecici destek bayraklarini 0-GC olarak okur.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetPieceStructuralMetadata(
            int pieceIdx,
            out byte role,
            out byte mortarType,
            out float cure01,
            out float maturityDegSec,
            out byte tempFlags)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                role = 0;
                mortarType = 0;
                cure01 = 1f;
                maturityDegSec = 0f;
                tempFlags = 0;
                return false;
            }

            role = _pieceRole[pieceIdx];
            mortarType = _pieceMortarType[pieceIdx];
            cure01 = _pieceCureRatio01[pieceIdx];
            maturityDegSec = _pieceMaturityDegSec[pieceIdx];
            tempFlags = _pieceTempFlags[pieceIdx];
            return true;
        }

        /// <summary>
        /// Sivi beton dolum oranini [0.20..1.0] ve mineral boya palet kimligini (0=Boyasiz, 1..8) 0-GC olarak atar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetPieceFillAndPaint(int pieceIdx, float fillRatio01, byte paintColorId)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return;
            _pieceFillRatio01[pieceIdx] = Mathf.Clamp(fillRatio01, 0.20f, 1.0f);
            _piecePaintColorId[pieceIdx] = paintColorId <= 8 ? paintColorId : (byte)0;
        }

        /// <summary>
        /// Parcanin sivi beton dolum oranini ve mineral boya palet kimligini (0..8) 0-GC olarak okur.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetPieceFillAndPaint(int pieceIdx, out float fillRatio01, out byte paintColorId)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                fillRatio01 = 1f;
                paintColorId = 0;
                return false;
            }
            fillRatio01 = _pieceFillRatio01[pieceIdx];
            paintColorId = _piecePaintColorId[pieceIdx];
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetPieceEnvDamageFlag(int pieceIdx, PieceEnvDamageFlags flag, bool value = true)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return;
            if (value) _pieceEnvDamageFlags[pieceIdx] |= (byte)flag;
            else _pieceEnvDamageFlags[pieceIdx] &= unchecked((byte)~(byte)flag);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public PieceEnvDamageFlags GetPieceEnvDamageFlags(int pieceIdx) =>
            (uint)pieceIdx < (uint)_pieceCount && _pieceRemoved[pieceIdx] == 0
                ? (PieceEnvDamageFlags)_pieceEnvDamageFlags[pieceIdx]
                : PieceEnvDamageFlags.None;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetPiecePlacedAtGameSec(int pieceIdx) =>
            (uint)pieceIdx < (uint)_pieceCount && _pieceRemoved[pieceIdx] == 0
                ? _piecePlacedAtGameSec[pieceIdx]
                : 0f;

        public float BridgeElapsedTimeSec => _bridgeElapsedTimeSec;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetPieceConcreteRevisionMetadata(
            int pieceIdx,
            ConcreteMixKind mixKind,
            float airVoid01,
            int linkedSlurryPuddleIdx = -1)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return;
            _pieceConcreteMixKind[pieceIdx] = (byte)mixKind <= (byte)ConcreteMixKind.HydraulicResonanceC40
                ? (byte)mixKind
                : (byte)ConcreteMixKind.None;
            _pieceAirVoid01[pieceIdx] = float.IsFinite(airVoid01)
                ? Mathf.Clamp(airVoid01, 0f, MaxSerializedAirVoid01)
                : 0f;
            _pieceLinkedSlurryPuddleIdx[pieceIdx] = (linkedSlurryPuddleIdx >= -1 && linkedSlurryPuddleIdx < ViscousConcreteSlurrySystem.MaxActivePuddles)
                ? linkedSlurryPuddleIdx
                : -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetPieceConcreteRevisionMetadata(
            int pieceIdx,
            out ConcreteMixKind mixKind,
            out float airVoid01,
            out int linkedSlurryPuddleIdx)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                mixKind = ConcreteMixKind.None;
                airVoid01 = 0f;
                linkedSlurryPuddleIdx = -1;
                return false;
            }
            mixKind = (ConcreteMixKind)_pieceConcreteMixKind[pieceIdx];
            airVoid01 = _pieceAirVoid01[pieceIdx];
            linkedSlurryPuddleIdx = _pieceLinkedSlurryPuddleIdx[pieceIdx];
            return true;
        }

        private void RegisterActiveDynamicPiece(int idx)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return;
            if (_activeDynamicSlotOfPiece[idx] >= 0) return;
            _activeDynamicSlotOfPiece[idx] = _activeDynamicPieceIndices.Count;
            _activeDynamicPieceIndices.Add(idx);
            _hasDynamicPieces = true;
        }

        private void UnregisterActiveDynamicPiece(int idx)
        {
            if ((uint)idx >= (uint)_activeDynamicSlotOfPiece.Length) return;
            int slot = _activeDynamicSlotOfPiece[idx];
            if (slot < 0) return;
            int lastSlot = _activeDynamicPieceIndices.Count - 1;
            if (slot != lastSlot)
            {
                int movedIdx = _activeDynamicPieceIndices[lastSlot];
                _activeDynamicPieceIndices[slot] = movedIdx;
                _activeDynamicSlotOfPiece[movedIdx] = slot;
            }
            _activeDynamicPieceIndices.RemoveAt(lastSlot);
            _activeDynamicSlotOfPiece[idx] = -1;
        }

        private void RebuildActiveDynamicPieceList()
        {
            _activeDynamicPieceIndices.Clear();
            int clearLen = Math.Min(_pieceCount, _activeDynamicSlotOfPiece.Length);
            if (clearLen > 0)
            {
                Array.Fill(_activeDynamicSlotOfPiece, -1, 0, clearLen);
            }
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] == 0 && _pieces[i].State == RigidTimberState.DynamicActive)
                {
                    _activeDynamicSlotOfPiece[i] = _activeDynamicPieceIndices.Count;
                    _activeDynamicPieceIndices.Add(i);
                }
            }
            _hasDynamicPieces = _activeDynamicPieceIndices.Count > 0;
        }

        private int AllocatePieceSlot()
        {
            while (_freePieceSlots.Count > 0)
            {
                int recycled = _freePieceSlots.Pop();
                if ((uint)recycled < (uint)_pieceCount && _pieceRemoved[recycled] != 0)
                {
                    ResetPieceStructuralMetadataSlot(recycled);
                    _livePieceCount++;
                    return recycled;
                }
            }
            EnsurePieceCapacity(_pieceCount + 1);
            int slot = _pieceCount++;
            ResetPieceStructuralMetadataSlot(slot);
            _livePieceCount++;
            return slot;
        }

        private void TrimTrailingRemovedPieces()
        {
            while (_pieceCount > 0 && _pieceRemoved[_pieceCount - 1] != 0)
            {
                _pieceCount--;
            }
            if (_pieceCount == 0)
            {
                _freePieceSlots.Clear();
                _livePieceCount = 0;
                _bondCount = 0;
            }
        }

        public int ActiveIndividualVisualCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] == 0 && _pieceVisuals[i] != null)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        public int ActiveBakedChunkMeshCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<(int cx, int cz), BakedTimberChunkVisual> kv in _bakedChunks)
                {
                    if (kv.Value.BakedPieceCount > 0 && kv.Value.ChunkGo != null)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        public void ClearAll() => DisposeAll();

        public void DisposeAll()
        {
            for (int i = 0; i < _pieceCount; i++)
            {
                DestroyPieceIndividualVisual(i);
                _pieceCustomLocalTris[i] = null;
                _pieceFastenerPins[i] = default;
                _pieceRafterHardware[i] = default;
                _pieceIsInBakedChunk[i] = 0;
                _pieceSettleAccumSec[i] = 0f;
            }
            for (int a = 0; a < _swingInAnims.Length; a++)
            {
                _swingInAnims[a] = default;
            }
            CompleteAllPendingTimberColliderBakes();
            foreach (KeyValuePair<(int cx, int cz), BakedTimberChunkVisual> kv in _bakedChunks)
            {
                BakedTimberChunkVisual b = kv.Value;
                if (b.Collider != null) b.Collider.sharedMesh = null;
                if (b.Filter != null) b.Filter.sharedMesh = null;
                if (b.ColliderMesh != null && b.ColliderMesh != b.SharedMesh)
                {
                    DestroyUnityObjectSafe(b.ColliderMesh);
                }
                DestroyUnityObjectSafe(b.SharedMesh);
                if (b.ChunkGo != null)
                {
                    b.ChunkGo.SetActive(false);
                    DestroyUnityObjectSafe(b.ChunkGo);
                }
            }
            _bakedChunks.Clear();
            _lastTimberShadowCullCx = int.MinValue;
            _lastTimberShadowCullCz = int.MinValue;
            _dirtyBakedChunks.Clear();
            _dirtyBakedChunkStampSec.Clear();
            _dirtyBakedChunksScratch.Clear();
            if (_bakedTimberChunksRoot != null)
            {
                _bakedTimberChunksRoot.gameObject.SetActive(false);
                DestroyUnityObjectSafe(_bakedTimberChunksRoot.gameObject);
                _bakedTimberChunksRoot = null;
            }
            else
            {
                GameObject? orphanRoot = GameObject.Find("09_BakedTimberChunksRoot");
                if (orphanRoot != null)
                {
                    orphanRoot.SetActive(false);
                    DestroyUnityObjectSafe(orphanRoot);
                }
            }
            _pieceCount = 0;
            _wetPlasterCount = 0;
            _livePieceCount = 0;
            ClearRegisteredBridgeArchLadders();
            _bondCount = 0;
            _hasDynamicPieces = false;
            _activeDynamicPieceIndices.Clear();
            Array.Fill(_activeDynamicSlotOfPiece, -1);
            Array.Clear(_pieceAnchoredNotified, 0, _pieceAnchoredNotified.Length);
            Array.Clear(_pieceRole, 0, _pieceRole.Length);
            Array.Clear(_pieceMortarType, 0, _pieceMortarType.Length);
            Array.Fill(_pieceCureRatio01, 1f);
            Array.Clear(_pieceMaturityDegSec, 0, _pieceMaturityDegSec.Length);
            Array.Clear(_pieceTempFlags, 0, _pieceTempFlags.Length);
            Array.Fill(_pieceFillRatio01, 1f);
            Array.Clear(_pieceConcreteMixKind, 0, _pieceConcreteMixKind.Length);
            Array.Clear(_pieceAirVoid01, 0, _pieceAirVoid01.Length);
            Array.Fill(_pieceLinkedSlurryPuddleIdx, -1);
            Array.Clear(_piecePaintColorId, 0, _piecePaintColorId.Length);
            Array.Clear(_pieceEnvDamageFlags, 0, _pieceEnvDamageFlags.Length);
            Array.Clear(_pieceStructuralMetaFlags, 0, _pieceStructuralMetaFlags.Length);
            Array.Clear(_pieceWarningCrackTimerSec, 0, _pieceWarningCrackTimerSec.Length);
            Array.Clear(_pieceWarningCrackExpired, 0, _pieceWarningCrackExpired.Length);
            Array.Clear(_pieceWarningFlags, 0, _pieceWarningFlags.Length);
            _hasWarningCrackPieces = false;
            _maxIndexedPieceHalfExtXZ = 0f;
            Array.Clear(_piecePlacedAtGameSec, 0, _piecePlacedAtGameSec.Length);
            _watchdogSuspendedFramesAfterLoad = 0;
            _groundWatchdogTimer = 0f;
            _freePieceSlots.Clear();
            _unloadedPieceIdsScratch.Clear();
            _unloadIslandIdsScratch.Clear();
            _protectedIslandIdsScratch.Clear();
            _unloadAffectedChunksScratch.Clear();
            _horizonLodEntries.Clear();
            _hlodCachedCount = 0;
            DestroyUnityObjectSafe(_hlodProxyMesh);
            _hlodProxyMesh = null;
            DestroyUnityObjectSafe(_hlodProxyMaterial);
            _hlodProxyMaterial = null;
            _needsStaticReeval = false;
            _reevalAllIslands = false;
            _dirtyIslandIds.Clear();
            _dirtyIslandIdsScratch.Clear();
            _clearedIslandsScratch.Clear();
            _pieceIdToIdx.Clear();
            SpatialIndex.Clear();
            _pendingFastening = default;
            _revisionV4Payload = RevisionV4SavePayload.CreateDefault();
            _revisionV5Payload = RevisionV5SavePayload.CreateDefault();
            _revisionV6Payload = RevisionV6SavePayload.CreateDefault();
            _revisionV7Payload = RevisionV7SavePayload.CreateDefault();
            MarkStructureDirty();
        }

        public int DetachBakedChunkObjectsToParentAndReset(Transform targetParent)
        {
            int moved = 0;
            foreach (KeyValuePair<(int cx, int cz), BakedTimberChunkVisual> kv in _bakedChunks)
            {
                BakedTimberChunkVisual b = kv.Value;
                if (b.ChunkGo != null && b.BakedPieceCount > 0)
                {
                    b.ChunkGo.transform.SetParent(targetParent, worldPositionStays: true);
                    b.ChunkGo = null;
                    b.SharedMesh = null;
                    b.ColliderMesh = null;
                    b.Filter = null;
                    b.Renderer = null;
                    b.Collider = null;
                    moved++;
                }
            }
            DisposeAll();
            return moved;
        }

        private void EnsurePieceCapacity(int required)
        {
            if (required <= _pieces.Length) return;
            int oldCap = _pieces.Length;
            int newCap = Math.Max(oldCap * 2, required);
            int scratchCap = Math.Max(1024, newCap);
            if (_spatialQueryIndicesScratch.Length < scratchCap)
            {
                Array.Resize(ref _spatialQueryIndicesScratch, scratchCap);
                Array.Resize(ref _watchdogSpatialScratch, scratchCap);
                Array.Resize(ref _bakeChunkSpatialScratch, scratchCap);
                Array.Resize(ref _plankContactsSpatialScratch, scratchCap);
                Array.Resize(ref _plankAuxSpatialScratch, scratchCap);
                Array.Resize(ref _placementNearbySpatialScratch, scratchCap);
                Array.Resize(ref _inclinedNearbySpatialScratch, scratchCap);
                Array.Resize(ref _spatialVisitStampScratch, scratchCap);
            }
            if (_inclinedValidLowScratch.Length < scratchCap)
            {
                Array.Resize(ref _inclinedValidLowScratch, scratchCap);
                Array.Resize(ref _inclinedValidHighScratch, scratchCap);
            }
            Array.Resize(ref _pieceHasLiveLoadSupportScratch, newCap);
            Array.Resize(ref _pieces, newCap);
            Array.Resize(ref _soilProfiles, newCap);
            Array.Resize(ref _carpentryProfiles, newCap);
            Array.Resize(ref _pieceVisuals, newCap);
            Array.Resize(ref _pieceCustomLocalTris, newCap);
            Array.Resize(ref _pieceGeometryShapeKind, newCap);
            Array.Resize(ref _pieceFastenerPins, newCap);
            Array.Resize(ref _pieceRafterHardware, newCap);
            Array.Resize(ref _pieceBakedChunkCx, newCap);
            Array.Resize(ref _pieceBakedChunkCz, newCap);
            Array.Resize(ref _pieceIsInBakedChunk, newCap);
            Array.Resize(ref _pieceSettleAccumSec, newCap);
            Array.Resize(ref _pieceDynamicAgeSec, newCap);
            Array.Resize(ref _pieceHalfExtents, newCap);
            Array.Resize(ref _pieceMaterialIds, newCap);
            Array.Resize(ref _pieceRole, newCap);
            Array.Resize(ref _pieceMortarType, newCap);
            Array.Resize(ref _pieceCureRatio01, newCap);
            Array.Fill(_pieceCureRatio01, 1f, oldCap, newCap - oldCap);
            Array.Resize(ref _pieceMaturityDegSec, newCap);
            Array.Resize(ref _pieceTempFlags, newCap);
            Array.Resize(ref _pieceFillRatio01, newCap);
            Array.Fill(_pieceFillRatio01, 1f, oldCap, newCap - oldCap);
            Array.Resize(ref _pieceConcreteMixKind, newCap);
            Array.Resize(ref _pieceAirVoid01, newCap);
            Array.Resize(ref _pieceLinkedSlurryPuddleIdx, newCap);
            Array.Fill(_pieceLinkedSlurryPuddleIdx, -1, oldCap, newCap - oldCap);
            Array.Resize(ref _piecePaintColorId, newCap);
            Array.Resize(ref _pieceEnvDamageFlags, newCap);
            Array.Resize(ref _pieceStructuralMetaFlags, newCap);
            Array.Resize(ref _pieceWarningCrackTimerSec, newCap);
            Array.Resize(ref _pieceWarningCrackExpired, newCap);
            Array.Resize(ref _pieceWarningFlags, newCap);
            Array.Resize(ref _piecePlacedAtGameSec, newCap);
            Array.Resize(ref _pieceMoisture01, newCap);
            Array.Fill(_pieceMoisture01, 0.25f, oldCap, newCap - oldCap);
            Array.Resize(ref _pieceDecay01, newCap);
            Array.Resize(ref _pieceRealWidthM, newCap);
            Array.Resize(ref _pieceRealThicknessM, newCap);
            Array.Resize(ref _pieceSawCutProgress01, newCap);
            Array.Resize(ref _pieceSeamAirLeakPenalty, newCap);
            Array.Resize(ref _prevVerticalVel, newCap);
            Array.Resize(ref _pieceRemoved, newCap);
            Array.Resize(ref _pieceAnchoredNotified, newCap);
            Array.Resize(ref _gablePieceRole, newCap);
            Array.Resize(ref _gableWattleState, newCap);
            Array.Resize(ref _wallPlasterStage, newCap);
            Array.Resize(ref _wallPlasterCure01, newCap);
            Array.Resize(ref _interiorRoleFlags, newCap);
            Array.Resize(ref _plankStripCount, newCap);
            Array.Resize(ref _pieceSettlementFlags, newCap);
            Array.Resize(ref _activeDynamicSlotOfPiece, newCap);
            Array.Fill(_activeDynamicSlotOfPiece, -1, oldCap, newCap - oldCap);
        }

        private void EnsureBondCapacity(int required)
        {
            if (required <= _bonds.Length) return;
            int newCap = Math.Max(_bonds.Length * 2, required);
            Array.Resize(ref _bonds, newCap);
        }

        private static bool TrySampleColumnTopSolidWy(
            Dictionary<(int cx, int cz), uint[]> worldChunks,
            int wx,
            int wz,
            int startWy,
            int stopWy,
            out int topSolidWy)
        {
            topSolidWy = stopWy;
            int cx = wx >> 4;
            int cz = wz >> 4;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return false;
            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            int col = (lz << 4) | lx;
            int maxCapY = (vox.Length >> 8) - 1;
            int hi = Mathf.Clamp(startWy, 1, maxCapY);
            int lo = Mathf.Clamp(stopWy, 1, hi);
            for (int wy = hi; wy >= lo; wy--)
            {
                uint raw = vox[(wy << 8) | col];
                byte m = VoxelBitUtility.GetMaterialId(raw);
                if (m == MaterialIdCatalog.Air || m == MaterialIdCatalog.FiniteWaterSurface || m == MaterialIdCatalog.FiniteLavaSurface)
                    continue;
                if (Stage1LogArchCartController.IsTreeOrVerticalObstacleVoxel(raw))
                    continue;
                topSolidWy = wy;
                return true;
            }
            return false;
        }


        private static bool TryFindVoxelPitFloorY(
            float targetX,
            float targetZ,
            float rimSurfaceY,
            float minAllowedPitY,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            bool lockExactXZ,
            out float bestX,
            out float bestZ,
            out float bestPitY)
        {
            bestX = targetX;
            bestZ = targetZ;
            bestPitY = rimSurfaceY;
            if (worldChunks == null) return false;

            int startWy = Mathf.Clamp(Mathf.FloorToInt(rimSurfaceY) + 1, 2, 250);
            int stopWy = Mathf.Max(1, Mathf.FloorToInt(minAllowedPitY) - 1);

            // Surface Nets 2x2 cukurunun merkezi (baseWx + 0.5, baseWz + 0.5) noktasidir;
            // hedef noktanin dokundugu 2x2 hucredeki en derin kazilmis tabani (wy + 0.50f) oku!
            int baseWx = Mathf.RoundToInt(targetX - 0.5f);
            int baseWz = Mathf.RoundToInt(targetZ - 0.5f);
            bool foundAny = false;
            int min2x2Wy = int.MaxValue;
            int max2x2Wy = int.MinValue;
            int count2x2 = 0;

            for (int ox = 0; ox <= 1; ox++)
            for (int oz = 0; oz <= 1; oz++)
            {
                if (TrySampleColumnTopSolidWy(worldChunks, baseWx + ox, baseWz + oz, startWy, stopWy, out int cWy))
                {
                    foundAny = true;
                    count2x2++;
                    if (cWy < min2x2Wy) min2x2Wy = cWy;
                    if (cWy > max2x2Wy) max2x2Wy = cWy;
                }
            }

            if (foundAny)
            {
                // 2x2 cukurun tamami kazilmissa (max2x2Wy == min2x2Wy) veya en az 1 kosesi kazilmissa en alt cukur tabanini al:
                bestPitY = min2x2Wy + 0.50f;
                if (!lockExactXZ && count2x2 == 4 && max2x2Wy == min2x2Wy && (rimSurfaceY - bestPitY) >= 0.45f)
                {
                    bestX = baseWx + 0.50f;
                    bestZ = baseWz + 0.50f;
                }
            }

            if (!lockExactXZ)
            {
                int centerIx = Mathf.RoundToInt(targetX);
                int centerIz = Mathf.RoundToInt(targetZ);
                for (int ox = -1; ox <= 1; ox++)
                for (int oz = -1; oz <= 1; oz++)
                {
                    int nx = centerIx + ox;
                    int nz = centerIz + oz;
                    if (Vector2.Distance(new Vector2(nx + 0.5f, nz + 0.5f), new Vector2(targetX, targetZ)) > 1.05f &&
                        Vector2.Distance(new Vector2(nx, nz), new Vector2(targetX, targetZ)) > 0.95f)
                    {
                        continue;
                    }
                    if (TrySampleColumnTopSolidWy(worldChunks, nx, nz, startWy, stopWy, out int cWy))
                    {
                        float candPitY = cWy + 0.50f;
                        if (candPitY < bestPitY - 0.20f)
                        {
                            bestPitY = candPitY;
                            bestX = nx + 0.50f;
                            bestZ = nz + 0.50f;
                            foundAny = true;
                        }
                    }
                }
            }

            return foundAny;
        }

        /// <summary>
        /// Asama 1.1 (Survival Tip-In): Kutuk El Arabasindaki veya eldeki gercek boy kutugu kazilmis cukurun dibine diker.
        /// - Cukur kazilmissa (&gt;= 0.55m): cukur duvarlari kutugu gecici dik tutar, [E] / Tas / Toprak dolgusuyla kilitlenir!
        /// - Duz zeminse: kutuk dik duramaz, hemen DynamicActive uyanip devrilir!
        /// </summary>
        public bool TryTipInLogIntoHole(
            Vector3 targetPos,
            float lengthM,
            float diameterM,
            TimberWoodSpecies species,
            Material? sharedVoxelMat,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback,
            bool lockExactXZ = false)
        {
            _soilSampler.WorldChunks = worldChunks;
            float minAllowedPitY = targetPos.y - 3.20f;
            float rimSurfaceY = SampleSurroundingRimSurfaceY(targetPos.x, targetPos.z, targetPos.y + 1.8f);

            // 2. Kat / Ust Yapi Destegi Kontrolu: Oyuncu zemin yerine mevcut direk tepesine, kat kirisine veya dosemeye dikme koyuyorsa oraya zivana ile kilitle!
            float realDiam = Mathf.Clamp(diameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
            float realLen = Mathf.Clamp(lengthM, 1.0f, 22.0f);
            if (targetPos.y >= rimSurfaceY + 1.10f)
            {
                int supIdx = -1;
                float supTopY = targetPos.y;
                float bestSupDist = 0.95f;
                Vector2 t2 = new Vector2(targetPos.x, targetPos.z);
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                    Vector3 cp = ToUnityVec3(_pieces[i].Position);
                    if (_pieces[i].Kind == RigidTimberPieceKind.Post)
                    {
                        float d2 = Vector2.Distance(new Vector2(cp.x, cp.z), t2);
                        float pTop = cp.y + _pieces[i].LengthM * 0.5f;
                        if (d2 <= 0.75f && Mathf.Abs(targetPos.y - pTop) <= 0.75f && d2 < bestSupDist)
                        {
                            bestSupDist = d2;
                            supIdx = i;
                            supTopY = pTop;
                        }
                    }
                    else if (_pieces[i].Kind is RigidTimberPieceKind.Beam or RigidTimberPieceKind.Plank)
                    {
                        Vector3 loc = Quaternion.Inverse(ToUnityQuat(_pieces[i].Rotation)) * (targetPos - cp);
                        Vector3 he = _pieceHalfExtents[i];
                        if (Mathf.Abs(loc.x) <= he.x + 0.35f && Mathf.Abs(loc.z) <= he.z + 0.35f)
                        {
                            float sTop = cp.y + (_pieces[i].Kind == RigidTimberPieceKind.Beam ? _pieces[i].DiameterM * 0.5f : he.y);
                            if (Mathf.Abs(targetPos.y - sTop) <= 0.75f)
                            {
                                float d2 = Vector2.Distance(new Vector2(cp.x, cp.z), t2) * 0.05f;
                                if (d2 < bestSupDist)
                                {
                                    bestSupDist = d2;
                                    supIdx = i;
                                    supTopY = sTop;
                                }
                            }
                        }
                    }
                }

                if (supIdx >= 0)
                {
                    Vector3 footXZ = _pieces[supIdx].Kind == RigidTimberPieceKind.Post
                        ? ToUnityVec3(_pieces[supIdx].Position)
                        : targetPos;
                    Vector3 footPt = new Vector3(footXZ.x, supTopY, footXZ.z);
                    int supIsland = _pieces[supIdx].IslandId > 0 ? _pieces[supIdx].IslandId : _nextIslandId++;
                    int upperIdx = AddCylinderPieceInternal(
                        RigidTimberPieceKind.Post,
                        species,
                        realLen,
                        realDiam,
                        ToSysVec3(footPt + Vector3.up * (realLen * 0.5f)),
                        SysQuat.Identity,
                        supIsland,
                        WoodSpeciesPhysicsLut.ToMaterialId(species),
                        sharedVoxelMat);
                    AddBondInternal(supIdx, upperIdx, TimberJoineryKind.Pegged, realDiam, ToSysVec3(footPt));
                    MarkIslandDirty(_pieces[upperIdx].IslandId);
                    ReevaluateStaticEquilibrium(worldChunks);
                    feedback = $"🪵 Üst Kat Direği ({realLen:F1}m) alt direğe/döşemeye zıvanalı kilitlendi!";
                    return true;
                }
            }

            TryFindVoxelPitFloorY(
                targetPos.x,
                targetPos.z,
                rimSurfaceY,
                minAllowedPitY,
                worldChunks,
                lockExactXZ,
                out float bestX,
                out float bestZ,
                out float bestPitY);
            rimSurfaceY = Mathf.Max(rimSurfaceY, SampleSurroundingRimSurfaceY(bestX, bestZ, targetPos.y + 1.8f));

            float realHoleDepthM = Mathf.Max(0f, rimSurfaceY - bestPitY);
            TipInEvaluation eval = new TipInEvaluation
            {
                PitBottomY = bestPitY,
                SurroundingGroundY = rimSurfaceY,
                HoleDepthMeters = realHoleDepthM,
                Result = realHoleDepthM < TimberTipInAndJoineryLogic.MinTipInHoleDepthM
                    ? TipInPlacementResult.NoHoleFlatGroundTipsOver
                    : TipInPlacementResult.TemporaryHoleHeldNeedsBackfill
            };

            float pitBottomY = Mathf.Clamp(bestPitY, minAllowedPitY, rimSurfaceY);
            float centerY = pitBottomY + realLen * 0.5f;

            int islandId = _nextIslandId++;
            int idx = AddCylinderPieceInternal(
                RigidTimberPieceKind.Post,
                species,
                realLen,
                realDiam,
                new SysVec3(bestX, centerY, bestZ),
                SysQuat.Identity,
                islandId,
                WoodSpeciesPhysicsLut.ToMaterialId(species),
                sharedVoxelMat);
            _pieceRealWidthM[idx] = realDiam;
            _pieceRealThicknessM[idx] = realDiam;

            if (eval.Result == TipInPlacementResult.NoHoleFlatGroundTipsOver)
            {
                _soilProfiles[idx] = SoilEmbedmentEvaluator.SampleAndBuildProfile(in _pieces[idx], _soilSampler, compactionFactor: 0.35f, hasStoneCollar: false);
                _pieces[idx].State = RigidTimberState.DynamicActive;
                _pieces[idx].AngularVelocity = new SysVec3(0.55f, 0f, 0.30f);
                RegisterActiveDynamicPiece(idx);
                SyncPieceVisualLifecycle(idx, sharedVoxelMat);
                feedback = $"⚠️ Çukur kazmadan {realLen:F1}m kütük dik duramaz (çukur derinliği: {eval.HoleDepthMeters:F2}m)! Önce [1] Kürekle 2 kez çukur kazın — düşen kütüğü Arabayla [E] geri alabilirsiniz!";
                return true;
            }

            // GERCEK GEOTEKNIK FIZIK (YAPAY 85k SISIRME YOK!):
            // Acik (henuz doldurulmamis) cukur yalnizca bos diregi gecici dik tutacak simetrik duvar yaslanmasi saglar;
            // uzerine ev insa etmeden once [E] veya Tas/Toprak ile gomulup sikistirilmalidir!
            _pieces[idx].Flags |= 2;
            ApplyTemporaryOpenHoleProfile(idx, eval.HoleDepthMeters);
            SyncPieceAnchoredNotification(idx);

            float actualHoleD = _soilProfiles[idx].EmbedDepthM;
            float tempRimResistNm = _soilProfiles[idx].LastEffectiveResistMomentNm;
            string depthNote = actualHoleD >= 1.50f
                ? "Derin 2m çukur (2-3 kat için hazır!)"
                : "Sığ çukur (1 kat için uygun; 2-3 kat için kürekle 1 kez daha kaz!)";
            feedback = $"🪵 {realLen:F1}m direk {actualHoleD:F2}m çukurun dibine oturtuldu ({depthNote})! Şimdi direğe bakıp [E] (veya [4] Taş / [5] Toprak Sol Tık) ile GÖM & SIKIŞTIR!";
            return true;
        }

        private void ApplyTemporaryOpenHoleProfile(int idx, float holeDepthMeters)
        {
            float actualHoleD = Mathf.Clamp(holeDepthMeters, 0.55f, 2.60f);
            float tempRimResistNm = Mathf.Clamp(actualHoleD * actualHoleD * 1400f, 550f, 5500f);
            float b = Mathf.Max(0.14f, _pieces[idx].DiameterM);
            _soilProfiles[idx] = new SoilEmbedProfile
            {
                PieceId = _pieces[idx].PieceId,
                EmbedDepthM = actualHoleD,
                PivotDepthZr = 0.70f * actualHoleD,
                CompactionFactor = 0.35f,
                HasStoneCollar = 0,
                DirDepthPosX = actualHoleD,
                DirDepthNegX = actualHoleD,
                DirDepthPosZ = actualHoleD,
                DirDepthNegZ = actualHoleD,
                ResistMomentPosX = tempRimResistNm,
                ResistMomentNegX = tempRimResistNm,
                ResistMomentPosZ = tempRimResistNm,
                ResistMomentNegZ = tempRimResistNm,
                RotStiffnessPosX = 14000f,
                RotStiffnessNegX = 14000f,
                RotStiffnessPosZ = 14000f,
                RotStiffnessNegZ = 14000f,
                AsymmetricPushX = 0f,
                AsymmetricPushZ = 0f,
                LastEffectiveResistMomentNm = tempRimResistNm,
                LastWoodYieldMomentNm = WoodSpeciesPhysicsLut.ComputeYieldMomentNm(_pieces[idx].Species, b),
                LastDecision = SoilEmbedDecision.ElasticBalanced
            };
        }

        private void UpdateOpenHolePostSupport(
            int idx,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out bool stateChangedForSolver)
        {
            stateChangedForSolver = false;
            if (worldChunks == null) return;

            // 1) Eger oyuncu diregin 4 tarafinin TAMAMINI gercek toprak/cakil vokselleriyle doldurduysa kalici gomulu moda yukselt!
            // (DIKKAT: Tek veya 2-3 duvarin dar cukur kenarina degmesi ASLA "dolduruldu" sayilmaz -> 0.25s Watchdog devrilme hatasini %100 onler!)
            SoilEmbedProfile fresh = SoilEmbedmentEvaluator.SampleAndBuildProfile(
                in _pieces[idx], _soilSampler, compactionFactor: 0.88f, hasStoneCollar: false);
            float minSideDepth = Mathf.Min(
                Mathf.Min(fresh.DirDepthPosX, fresh.DirDepthNegX),
                Mathf.Min(fresh.DirDepthPosZ, fresh.DirDepthNegZ));
            float minSideResist = Mathf.Min(
                Mathf.Min(fresh.ResistMomentPosX, fresh.ResistMomentNegX),
                Mathf.Min(fresh.ResistMomentPosZ, fresh.ResistMomentNegZ));

            if (minSideDepth >= 0.65f && minSideResist >= 2500f)
            {
                _pieces[idx].Flags &= unchecked((byte)~2);
                fresh.LastEffectiveResistMomentNm = minSideResist;
                _soilProfiles[idx] = fresh;
                stateChangedForSolver = true;
                return;
            }

            // 2) Hala acik cukurda: diregin tam altindaki tabani ve 2.6m cevre dudagini kontrol et
            float px = _pieces[idx].Position.X;
            float pz = _pieces[idx].Position.Z;
            float halfL = _pieces[idx].LengthM * 0.5f;
            float footY = _pieces[idx].Position.Y - halfL;
            float rimY = SampleSurroundingRimSurfaceY(px, pz, footY + 3.5f);

            if (TryFindVoxelPitFloorY(px, pz, rimY, footY - 3.0f, worldChunks, lockExactXZ: true, out _, out _, out float curPitFloorY))
            {
                // Oyuncu cukurun dibini kurekle/kazmayla daha derine kazdiysa direk havada asili kalmaz -> yeni tabana iner!
                if (curPitFloorY < footY - 0.12f && (rimY - curPitFloorY) >= TimberTipInAndJoineryLogic.MinTipInHoleDepthM)
                {
                    _pieces[idx].Position = new SysVec3(px, curPitFloorY + halfL, pz);
                    if (_pieceVisuals[idx] != null)
                    {
                        _pieceVisuals[idx]!.transform.position = ToUnityVec3(_pieces[idx].Position);
                    }
                    else
                    {
                        MarkBakedPieceMutatedInPlace(idx);
                    }
                    footY = curPitFloorY;
                }
            }

            float curHoleDepth = rimY - footY;
            if (curHoleDepth < TimberTipInAndJoineryLogic.MinTipInHoleDepthM)
            {
                // Cevredeki tum cukur duvarlari yok edildi (duz zeminde kaldi) -> artik dik duramaz, gercek fizikle devrilir!
                _pieces[idx].Flags &= unchecked((byte)~2);
                _soilProfiles[idx] = fresh;
                stateChangedForSolver = true;
                return;
            }

            // Cukur tabani ve cevre dudagi korundugu surece simetrik gecici cukur destegini guncel tut:
            ApplyTemporaryOpenHoleProfile(idx, curHoleDepth);
        }

        public bool HasUnwedgedHolePostNear(Vector3 playerPos, float maxRadius = 3.5f)
        {
            float maxSq = maxRadius * maxRadius;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].Kind != RigidTimberPieceKind.Post || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if ((_pieces[i].Flags & 2) == 0 && _soilProfiles[i].EmbedDepthM >= 1.35f) continue;
                float dx = _pieces[i].Position.X - playerPos.x;
                float dz = _pieces[i].Position.Z - playerPos.z;
                if (dx * dx + dz * dz <= maxSq) return true;
            }
            return false;
        }


        /// <summary>
        /// Kutuk El Arabasi ([E]) ile arabadan dusmus/devrilmis (veya henuz cukurda gecici duran) kutugu tekrar arabaya yukler!
        /// </summary>
        public bool TryRaycastUnwedgedHolePost(Vector3 rayOrigin, Vector3 rayDir, float maxDist, out int postIdx)
        {
            postIdx = -1;
            if (!TryRaycastAnyPiece(rayOrigin, rayDir, maxDist, out int idx, out _, out _, out _)) return false;
            if (_pieceRemoved[idx] != 0 || _pieces[idx].Kind != RigidTimberPieceKind.Post) return false;
            SysVec3 up = SysVec3.Transform(SysVec3.UnitY, _pieces[idx].Rotation);
            if (up.Y < 0.85f) return false;
            if ((_pieces[idx].Flags & 2) == 0 && _pieces[idx].State == RigidTimberState.StaticAnchored && _soilProfiles[idx].EmbedDepthM >= 1.35f)
            {
                return false;
            }
            postIdx = idx;
            return true;
        }

        /// <summary>
        /// Cukurdaki gecici sutunun (Flags &amp; 2) dibine Tas Kama (RoughStoneChunk) veya Toprak Topagi (LooseDirtClod) ile
        /// vuruldugunda/sikistirildiginda cukuru cevre zemin kotuna kadar gercek voksellerle doldurur ve kalici temel sutununa donusturur!
        /// </summary>
        public bool TryWedgeOrTampNearestHolePost(
            Vector3 playerPos,
            bool isStoneWedge,
            out string feedback,
            Dictionary<(int cx, int cz), uint[]>? worldChunks = null,
            HashSet<(int cx, int cz)>? dirtyChunks = null,
            int preferredPostIdx = -1)
        {
            feedback = string.Empty;
            int bestIdx = -1;
            if (preferredPostIdx >= 0 && preferredPostIdx < _pieceCount && _pieceRemoved[preferredPostIdx] == 0 &&
                _pieces[preferredPostIdx].Kind == RigidTimberPieceKind.Post)
            {
                float pdx = _pieces[preferredPostIdx].Position.X - playerPos.x;
                float pdz = _pieces[preferredPostIdx].Position.Z - playerPos.z;
                if (pdx * pdx + pdz * pdz <= 5.2f * 5.2f)
                {
                    bestIdx = preferredPostIdx;
                }
            }

            if (bestIdx < 0)
            {
                float bestDistSq = 4.2f * 4.2f;
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0 || _pieces[i].Kind != RigidTimberPieceKind.Post) continue;
                    SysVec3 up = SysVec3.Transform(SysVec3.UnitY, _pieces[i].Rotation);
                    if (up.Y < 0.85f) continue;
                    if ((_pieces[i].Flags & 2) == 0 && _pieces[i].State == RigidTimberState.StaticAnchored && _soilProfiles[i].EmbedDepthM >= 1.35f)
                        continue;

                    float dx = _pieces[i].Position.X - playerPos.x;
                    float dz = _pieces[i].Position.Z - playerPos.z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
            }
            if (bestIdx < 0) return false;

            // Dik duran diregi tam dikey eksene oturt ve StaticAnchored olarak sabitle
            _pieces[bestIdx].State = RigidTimberState.StaticAnchored;
            _pieces[bestIdx].LinearVelocity = SysVec3.Zero;
            _pieces[bestIdx].AngularVelocity = SysVec3.Zero;
            _pieces[bestIdx].Rotation = SysQuat.Identity;
            SyncPieceVisualLifecycle(bestIdx);
            MarkBakedPieceMutatedInPlace(bestIdx);

            // Gercek fiziksel voksel dolgusu: Cukurun icindeki bos vokselleri direk tabanindan cevre zemin kotuna (rimTopWy) kadar
            // gercek sikistirilmis cakil/toprak vokseliyle sifir cikintili doldur!
            if (worldChunks != null)
            {
                _soilSampler.WorldChunks = worldChunks;
                float px = _pieces[bestIdx].Position.X;
                float pz = _pieces[bestIdx].Position.Z;
                float footY = _pieces[bestIdx].Position.Y - _pieces[bestIdx].LengthM * 0.5f;
                float rimY = SampleSurroundingRimSurfaceY(px, pz, footY + 3.5f);

                // Cevredeki gercek kati zemin ust voksel indeksini (rimTopWy) bul (orn. padTopY=95 -> rimTopWy=95)
                int rimTopWy = Mathf.Clamp(Mathf.RoundToInt(rimY - 0.50f), 2, 250);
                int startScanWy = Mathf.Clamp(Mathf.FloorToInt(rimY) + 2, 2, 250);
                int stopScanWy = Mathf.Max(1, Mathf.FloorToInt(footY) - 1);
                int bestRimWy = -1;
                ReadOnlySpan<int> rimOffsets = stackalloc int[8] { -2, 0, 2, 0, 0, -2, 0, 2 };
                for (int r = 0; r < 4; r++)
                {
                    int rwx = Mathf.RoundToInt(px) + rimOffsets[r * 2];
                    int rwz = Mathf.RoundToInt(pz) + rimOffsets[r * 2 + 1];
                    if (TrySampleColumnTopSolidWy(worldChunks, rwx, rwz, startScanWy, stopScanWy, out int cWy) && cWy > bestRimWy)
                    {
                        bestRimWy = cWy;
                    }
                }
                if (bestRimWy >= 2) rimTopWy = bestRimWy;

                int minWy = Mathf.Max(2, Mathf.FloorToInt(footY - 0.45f));
                int maxWy = Mathf.Clamp(Mathf.Min(rimTopWy, Mathf.FloorToInt(footY + 2.60f)), minWy, 250);
                byte fillMat = isStoneWedge ? MaterialIdCatalog.Gravel : MaterialIdCatalog.Dirt;
                uint packedFill = CrystalTerrainFlattenUtility.PackCrystalImmuneBackfillSoilVoxel(fillMat);

                int baseWx = Mathf.RoundToInt(px - 0.5f);
                int baseWz = Mathf.RoundToInt(pz - 0.5f);
                for (int ox = -1; ox <= 2; ox++)
                {
                    for (int oz = -1; oz <= 2; oz++)
                    {
                        int wx = baseWx + ox;
                        int wz = baseWz + oz;
                        if (Mathf.Abs((wx + 0.5f) - px) > 1.55f || Mathf.Abs((wz + 0.5f) - pz) > 1.55f) continue;

                        int cx = wx >> 4;
                        int cz = wz >> 4;
                        if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;
                        int lx = wx - (cx << 4);
                        int lz = wz - (cz << 4);
                        bool touched = false;
                        for (int wy = minWy; wy <= maxWy; wy++)
                        {
                            int vIdx = (wy << 8) | (lz << 4) | lx;
                            byte ex = VoxelBitUtility.GetMaterialId(vox[vIdx]);
                            if (ex == MaterialIdCatalog.Air)
                            {
                                vox[vIdx] = packedFill;
                                touched = true;
                            }
                        }
                        if (touched && dirtyChunks != null)
                        {
                            dirtyChunks.Add((cx, cz));
                            if (lx <= 1) dirtyChunks.Add((cx - 1, cz));
                            if (lx >= 14) dirtyChunks.Add((cx + 1, cz));
                            if (lz <= 1) dirtyChunks.Add((cx, cz - 1));
                            if (lz >= 14) dirtyChunks.Add((cx, cz + 1));
                        }
                    }
                }
            }

            // GERCEK BROMS / WINKLER GEOTEKNIK HESABI (YAPAY 125k / 165k SISIRME YOK!):
            _pieces[bestIdx].Flags &= unchecked((byte)~2);
            float realCompaction = isStoneWedge ? 0.94f : 0.80f;
            SoilEmbedProfile locked = worldChunks != null
                ? SoilEmbedmentEvaluator.SampleAndBuildProfile(in _pieces[bestIdx], _soilSampler, compactionFactor: realCompaction, hasStoneCollar: isStoneWedge)
                : _soilProfiles[bestIdx];
            locked.HasStoneCollar = isStoneWedge ? (byte)1 : locked.HasStoneCollar;
            locked.CompactionFactor = realCompaction;
            float minDirResistNm = Mathf.Min(
                Mathf.Min(locked.ResistMomentPosX, locked.ResistMomentNegX),
                Mathf.Min(locked.ResistMomentPosZ, locked.ResistMomentNegZ));
            locked.LastEffectiveResistMomentNm = minDirResistNm;
            _soilProfiles[bestIdx] = locked;
            MarkIslandDirty(_pieces[bestIdx].IslandId);
            if (_pieceAnchoredNotified[bestIdx] == 0)
            {
                SyncPieceAnchoredNotification(bestIdx);
            }
            else
            {
                SysVec3 wedgedPos = _pieces[bestIdx].Position;
                RaiseWorldPieceAnchored(wedgedPos.X, wedgedPos.Y, wedgedPos.Z, _pieces[bestIdx].Kind);
            }

            string capacityGrade = minDirResistNm >= 25000f
                ? "✅ 2-3 Katlı Ağır Ev Taşır"
                : (minDirResistNm >= 4500f ? "🟡 1 Katlı Kulübe Taşır (2+ katta riskli!)" : "🔴 ÇOK SIĞ / ZAYIF ZEMİN (Ağır yükte devrilir!)");
            string wedgeName = isStoneWedge ? "Taş Kama (Çakıl)" : "Sıkıştırılmış Toprak";
            feedback = $"⛰️ {wedgeName} ile gömüldü & kilitlendi! Gerçek Gömülme: {locked.EmbedDepthM:F2}m | Gerçek Direnç: {minDirResistNm / 1000f:F1} kN·m — {capacityGrade}";
            return true;
        }

        public bool TryPeekFallenPieceForCart(
            Vector3 cartPos,
            float maxSearchRadius,
            out int foundIndex,
            out byte woodMat,
            out int segments,
            out float diameterM,
            out uint pieceId)
            => TryPeekFallenPieceForCartExact(cartPos, maxSearchRadius, out foundIndex, out woodMat, out segments, out _, out diameterM, out pieceId, out _);

        public bool TryPeekFallenPieceForCartExact(
            Vector3 cartPos,
            float maxSearchRadius,
            out int foundIndex,
            out byte woodMat,
            out int segments,
            out float exactLengthM,
            out float diameterM,
            out uint pieceId,
            Vector3? aimOrigin = null,
            Vector3? aimDir = null)
            => TryPeekFallenPieceForCartExact(
                cartPos,
                maxSearchRadius,
                out foundIndex,
                out woodMat,
                out segments,
                out exactLengthM,
                out diameterM,
                out pieceId,
                out _,
                aimOrigin,
                aimDir);

        public bool TryPeekFallenPieceForCartExact(
            Vector3 cartPos,
            float maxSearchRadius,
            out int foundIndex,
            out byte woodMat,
            out int segments,
            out float exactLengthM,
            out float diameterM,
            out uint pieceId,
            out RigidTimberPieceKind pieceKind,
            Vector3? aimOrigin = null,
            Vector3? aimDir = null)
        {
            foundIndex = -1;
            woodMat = MaterialIdCatalog.OakWood;
            segments = 0;
            exactLengthM = 0f;
            diameterM = 0.42f;
            pieceId = 0;
            pieceKind = RigidTimberPieceKind.Log;

            bool hasAim = aimOrigin.HasValue && aimDir.HasValue && aimDir.Value.sqrMagnitude > 1e-4f;
            Vector3 rayOrig = hasAim ? aimOrigin!.Value : Vector3.zero;
            Vector3 rayDirNorm = hasAim ? aimDir!.Value.normalized : Vector3.forward;

            int bestIdx = -1;
            float bestScore = float.MaxValue;
            float maxDistSq = maxSearchRadius * maxSearchRadius;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                bool canReload = _pieces[i].State != RigidTimberState.StaticAnchored;
                if (!canReload) continue;

                Vector3 p = ToUnityVec3(_pieces[i].Position);
                float dSqXZ = (p.x - cartPos.x) * (p.x - cartPos.x) + (p.z - cartPos.z) * (p.z - cartPos.z);
                if (dSqXZ > maxDistSq || Mathf.Abs(p.y - cartPos.y) > 6.5f) continue;

                float dist = Mathf.Sqrt(dSqXZ);
                if (hasAim)
                {
                    Vector3 half = _pieceHalfExtents[i];
                    Quaternion rot = ToUnityQuat(_pieces[i].Rotation);
                    Vector3 axisDir;
                    float halfLen;
                    if (_pieceGeometryShapeKind[i] == 0)
                    {
                        axisDir = (rot * Vector3.up).normalized;
                        halfLen = half.y;
                    }
                    else if (half.z >= half.x)
                    {
                        axisDir = (rot * Vector3.forward).normalized;
                        halfLen = half.z;
                    }
                    else
                    {
                        axisDir = (rot * Vector3.right).normalized;
                        halfLen = half.x;
                    }

                    Vector3 w0 = rayOrig - p;
                    float b = Vector3.Dot(rayDirNorm, axisDir);
                    float d = Vector3.Dot(rayDirNorm, w0);
                    float e = Vector3.Dot(axisDir, w0);
                    float denom = 1f - b * b;
                    float u = denom > 1e-5f ? (e - b * d) / denom : 0f;
                    u = Mathf.Clamp(u, -halfLen, halfLen);
                    Vector3 segPt = p + axisDir * u;
                    float proj = Vector3.Dot(segPt - rayOrig, rayDirNorm);
                    if (proj < 0.1f)
                    {
                        proj = 0.1f;
                        u = Mathf.Clamp(Vector3.Dot((rayOrig + rayDirNorm * proj) - p, axisDir), -halfLen, halfLen);
                        segPt = p + axisDir * u;
                    }

                    Vector3 toPiece = segPt - rayOrig;
                    float ptDist = toPiece.magnitude;
                    if (ptDist < 1e-4f || ptDist > 4.2f || proj > 4.2f) continue;
                    float dot = Vector3.Dot(toPiece / ptDist, rayDirNorm);
                    if (dot < 0.90f) continue;
                    Vector3 closestOnRay = rayOrig + rayDirNorm * proj;
                    float rayPerpDist = Vector3.Distance(closestOnRay, segPt);
                    if (rayPerpDist > 0.45f) continue;

                    float score = rayPerpDist * 3.0f + ptDist * 0.25f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestIdx = i;
                    }
                }
                else
                {
                    if (dist < bestScore)
                    {
                        bestScore = dist;
                        bestIdx = i;
                    }
                }
            }

            if (bestIdx < 0) return false;

            RigidStructurePiece chosen = _pieces[bestIdx];
            foundIndex = bestIdx;
            pieceKind = chosen.Kind;
            woodMat = _pieceMaterialIds[bestIdx] != 0 ? _pieceMaterialIds[bestIdx] : MaterialIdCatalog.OakWood;
            exactLengthM = Mathf.Clamp(chosen.LengthM, 1.0f, 18.0f);
            segments = Mathf.Clamp(Mathf.RoundToInt(exactLengthM), 1, 18);
            float minDiam = chosen.Kind == RigidTimberPieceKind.Plank
                ? TimberCrossSectionPlanner.MinBoardWidthM
                : WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM;
            diameterM = Mathf.Clamp(chosen.DiameterM, minDiam, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
            pieceId = chosen.PieceId;
            return true;
        }

        public void CommitDetachFallenPieceForCart(int index)
        {
            if ((uint)index >= (uint)_pieceCount) return;
            MarkPieceRemovedAndCleanupVisual(index);
            _pieces[index].State = RigidTimberState.StaticLooseEntity;
            MarkStructureDirty();
        }

        public bool TryDetachFallenPieceForCart(
            Vector3 cartPos,
            float maxSearchRadius,
            out byte woodMat,
            out int segments,
            out float diameterM,
            out uint pieceId)
        {
            if (!TryPeekFallenPieceForCart(cartPos, maxSearchRadius, out int idx, out woodMat, out segments, out diameterM, out pieceId))
                return false;
            CommitDetachFallenPieceForCart(idx);
            return true;
        }

        /// <summary>
        /// Bir parcanin uzerinde baski/yuk tasiyan veya ona bagli baska aktif yapi/mobilya olup olmadigini denetler.
        /// Tasiyici direk/kiris/duvar altindakiler sokulmeden [K] ile havada duran yapi birakacak sekilde geri alinamaz!
        /// </summary>
        public bool HasDependentLoadedPieces(
            int pieceIdx,
            out int dependentCount,
            out RigidTimberPieceKind sampleKind,
            Stage1TimberInteriorController? interiorCtrl = null)
        {
            dependentCount = 0;
            sampleKind = RigidTimberPieceKind.Log;
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return false;

            ref readonly RigidStructurePiece p = ref _pieces[pieceIdx];
            if (p.State != RigidTimberState.StaticAnchored) return false;

            uint pid = p.PieceId;
            for (int b = 0; b < _bondCount; b++)
            {
                if (_bonds[b].IsActive == 0) continue;
                uint otherPid = 0;
                if (_bonds[b].PieceA == pid) otherPid = _bonds[b].PieceB;
                else if (_bonds[b].PieceB == pid) otherPid = _bonds[b].PieceA;
                if (otherPid == 0) continue;

                int oIdx = FindPieceIndexById(otherPid);
                if (oIdx < 0 || _pieces[oIdx].State != RigidTimberState.StaticAnchored) continue;
                ref readonly RigidStructurePiece other = ref _pieces[oIdx];

                bool isDependent = false;
                if (p.Kind == RigidTimberPieceKind.Post)
                {
                    // Direge bagli her turlu kiris/duvar/cati/mertek tasiyicidir
                    isDependent = true;
                }
                else if (p.Kind == RigidTimberPieceKind.Beam || p.Kind == RigidTimberPieceKind.RidgeBeam)
                {
                    if (other.Kind == RigidTimberPieceKind.Plank ||
                        other.Kind == RigidTimberPieceKind.Rafter ||
                        other.Kind == RigidTimberPieceKind.RoofSheathing ||
                        other.Kind == RigidTimberPieceKind.TieBeam ||
                        other.Position.Y > p.Position.Y + 0.10f)
                    {
                        isDependent = true;
                    }
                }
                else if (p.Kind == RigidTimberPieceKind.Rafter)
                {
                    if (p.HalfExtents.X < 0.30f &&
                        ((other.Kind == RigidTimberPieceKind.Rafter && other.HalfExtents.X >= 0.45f) ||
                         other.Kind == RigidTimberPieceKind.RoofSheathing ||
                         other.Kind == RigidTimberPieceKind.TieBeam))
                    {
                        isDependent = true;
                    }
                }
                else if (p.Kind == RigidTimberPieceKind.Log)
                {
                    if (other.Position.Y > p.Position.Y + 0.14f)
                    {
                        isDependent = true;
                    }
                }
                else if (p.Kind == RigidTimberPieceKind.Plank)
                {
                    if (other.Position.Y > p.Position.Y + 0.08f)
                    {
                        isDependent = true;
                    }
                }
                else if (p.Kind == RigidTimberPieceKind.MasonryBlock ||
                         p.Kind == RigidTimberPieceKind.ArchVoussoir ||
                         p.Kind == RigidTimberPieceKind.ArchKeystone ||
                         p.Kind == RigidTimberPieceKind.ConcreteElement ||
                         p.Kind == RigidTimberPieceKind.SteelHBeam ||
                         p.Kind == RigidTimberPieceKind.SteelDeck)
                {
                    if ((_bonds[b].LoadRole == StructuralBondLoadRole.LoadBearingVerticalOrSeat && other.Position.Y >= p.Position.Y - 0.02f) ||
                        other.Position.Y > p.Position.Y + 0.05f)
                    {
                        isDependent = true;
                    }
                }

                if (isDependent)
                {
                    if (dependentCount == 0) sampleKind = other.Kind;
                    dependentCount++;
                }
            }

            // Bag olmasa bile kagir/kemer/beton/celik elemanlarin ustunde XZ ortusmesi >= 0.02m ve
            // -0.05m <= bottomB - topA <= 0.12m araliginda fiziksel oturan baska statik parca varsa kilitle!
            if (p.Kind == RigidTimberPieceKind.MasonryBlock ||
                p.Kind == RigidTimberPieceKind.ArchVoussoir ||
                p.Kind == RigidTimberPieceKind.ArchKeystone ||
                p.Kind == RigidTimberPieceKind.ConcreteElement ||
                p.Kind == RigidTimberPieceKind.SteelHBeam ||
                p.Kind == RigidTimberPieceKind.SteelDeck)
            {
                ComputeWorldAabbHalfExtents(ToUnityQuat(p.Rotation), _pieceHalfExtents[pieceIdx], out Vector3 aWorldHe);
                float topA = p.Position.Y + aWorldHe.y;
                float aMinX = p.Position.X - aWorldHe.x;
                float aMaxX = p.Position.X + aWorldHe.x;
                float aMinZ = p.Position.Z - aWorldHe.z;
                float aMaxZ = p.Position.Z + aWorldHe.z;

                for (int j = 0; j < _pieceCount; j++)
                {
                    if (j == pieceIdx || _pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored) continue;
                    ref readonly RigidStructurePiece other = ref _pieces[j];
                    if (other.Position.Y <= p.Position.Y) continue;
                    ComputeWorldAabbHalfExtents(ToUnityQuat(other.Rotation), _pieceHalfExtents[j], out Vector3 bWorldHe);
                    float bottomB = other.Position.Y - bWorldHe.y;
                    float vGap = bottomB - topA;
                    if (vGap < -0.05f || vGap > 0.12f) continue;

                    float overlapX = MathF.Min(aMaxX, other.Position.X + bWorldHe.x) - MathF.Max(aMinX, other.Position.X - bWorldHe.x);
                    float overlapZ = MathF.Min(aMaxZ, other.Position.Z + bWorldHe.z) - MathF.Max(aMinZ, other.Position.Z - bWorldHe.z);
                    if (overlapX >= 0.02f && overlapZ >= 0.02f)
                    {
                        if (dependentCount == 0) sampleKind = other.Kind;
                        dependentCount++;
                    }
                }
            }

            // Yigma duvar kutugu uzerinde bag olmasa bile ust sira kutugu varsa veya doseme ustunde mobilya/merdiven varsa kilitle!
            if (p.Kind == RigidTimberPieceKind.Log)
            {
                for (int j = 0; j < _pieceCount; j++)
                {
                    if (j == pieceIdx || _pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored) continue;
                    if (_pieces[j].Kind != RigidTimberPieceKind.Log && _pieces[j].Kind != RigidTimberPieceKind.Beam) continue;
                    float dy = _pieces[j].Position.Y - p.Position.Y;
                    if (dy <= 0.14f || dy >= 0.72f) continue;
                    float dx = _pieces[j].Position.X - p.Position.X;
                    float dz = _pieces[j].Position.Z - p.Position.Z;
                    if (dx * dx + dz * dz <= 0.45f * 0.45f)
                    {
                        if (dependentCount == 0) sampleKind = _pieces[j].Kind;
                        dependentCount++;
                    }
                }
            }
            else if ((p.Kind == RigidTimberPieceKind.Plank || p.Kind == RigidTimberPieceKind.RoofSheathing) &&
                     p.HalfExtents.X > 0.08f && p.HalfExtents.Z > 0.08f)
            {
                if (interiorCtrl != null &&
                    interiorCtrl.HasFixtureRestingOnBox(
                        ToUnityVec3(p.Position),
                        new Vector3(p.HalfExtents.X, p.HalfExtents.Y, p.HalfExtents.Z),
                        ToUnityQuat(p.Rotation)))
                {
                    if (dependentCount == 0) sampleKind = RigidTimberPieceKind.Plank;
                    dependentCount++;
                }
            }

            return dependentCount > 0;
        }

        /// <summary>
        /// [K] ile oyuncunun yanlis diktigi veya yerdeki herhangi bir kutuk/diregi GERCEK KUTUK olarak geri almasini saglar!
        /// Uzerine yapi/kiris/duvar baglanmis tasiyici parcalari guvenlik geregi geri aldirmaz (once usttekini sok veya [V] Kip 4 ile kes).
        /// </summary>
        /// <summary>Devir #127: [K] ile sokulen son parcanin gercek turu ve malzeme kimligi (tugla/tas/beton/celik/odun ayrimi!).</summary>
        public RigidTimberPieceKind LastRetrievedPieceKind { get; private set; }
        public byte LastRetrievedMaterialId { get; private set; }
        public TimberWoodSpecies LastRetrievedPieceSpecies { get; private set; }
        public bool LastRetrievedWasCreativePlaced { get; private set; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ComputeWorldAabbHalfExtents(Quaternion rot, Vector3 localHe, out Vector3 worldHe)
        {
            Vector3 ax = rot * Vector3.right;
            Vector3 ay = rot * Vector3.up;
            Vector3 az = rot * Vector3.forward;
            worldHe = new Vector3(
                Mathf.Abs(ax.x) * localHe.x + Mathf.Abs(ay.x) * localHe.y + Mathf.Abs(az.x) * localHe.z,
                Mathf.Abs(ax.y) * localHe.x + Mathf.Abs(ay.y) * localHe.y + Mathf.Abs(az.y) * localHe.z,
                Mathf.Abs(ax.z) * localHe.x + Mathf.Abs(ay.z) * localHe.y + Mathf.Abs(az.z) * localHe.z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsGroundSupportedStructuralKind(RigidTimberPieceKind kind) =>
            kind == RigidTimberPieceKind.Post ||
            kind == RigidTimberPieceKind.MasonryBlock ||
            kind == RigidTimberPieceKind.ConcreteElement ||
            kind == RigidTimberPieceKind.SteelHBeam ||
            kind == RigidTimberPieceKind.SteelDeck;

        /// <summary>
        /// Alan B (B.7): Dinamik ruzgar alanindan gercek 10m zemin ruzgar hizini ve yonunu gokdelen cozucusune besler.
        /// </summary>
        public void SetGroundWind10m(float speedMps, System.Numerics.Vector2 dirXZ)
        {
            _groundWind10mMps = Mathf.Max(0f, speedMps);
            _groundWind10mDirXZ = dirXZ.LengthSquared() > 1e-4f
                ? System.Numerics.Vector2.Normalize(dirXZ)
                : default;
        }

        private bool HasStaticAnchoredConcreteSlabUnder(float x, float y, float z, int excludeIdx)
        {
            for (int i = 0; i < _pieceCount; i++)
            {
                if (i == excludeIdx || _pieceRemoved[i] != 0) continue;
                ref readonly RigidStructurePiece sp = ref _pieces[i];
                if (sp.State != RigidTimberState.StaticAnchored || (sp.Flags & 2) == 0) continue;
                if (sp.Kind != RigidTimberPieceKind.ConcreteElement) continue;
                Vector3 she = _pieceHalfExtents[i];
                if (she.y > Mathf.Min(she.x, she.z) * 0.45f) continue;

                float topY = sp.Position.Y + she.y;
                float botY = sp.Position.Y - she.y;
                if (y < botY - 0.10f || y > topY + 0.42f) continue;

                Vector3 rel = new Vector3(x - sp.Position.X, 0f, z - sp.Position.Z);
                Vector3 local = Quaternion.Inverse(ToUnityQuat(sp.Rotation)) * rel;
                if (Mathf.Abs(local.x) <= she.x + 0.08f && Mathf.Abs(local.z) <= she.z + 0.08f)
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsStemWallOrCoreOrGroundedMasonry(int pieceIndex)
        {
            RigidTimberPieceKind k = _pieces[pieceIndex].Kind;
            if (k == RigidTimberPieceKind.MasonryBlock) return true;
            if (k == RigidTimberPieceKind.ConcreteElement)
            {
                Vector3 he = _pieceHalfExtents[pieceIndex];
                float maxHoriz = Mathf.Max(he.x, he.z);
                float minHoriz = Mathf.Min(he.x, he.z);
                return maxHoriz >= 0.80f && he.y > minHoriz * 0.45f;
            }
            return false;
        }

        /// <summary>
        /// Devir #138 + Alan B (B.1 Q-B2): Gomulu olmayan/Post-disi zemin destekli parca (betonarme kolon, radye plak,
        /// subasman perde, cekirdek perde, celik kolon, kagir duvar) icin 5 noktali zemin kontrolu +
        /// dondurulmus uzun eksen boyunca 0.40m adimli tunel taramasi (4 ardisik bos = 1.60m veya >= %60 bosluk)
        /// + alt betonarme radye temel plagi koruma kontrolu. 0 B GC.
        /// </summary>
        private bool IsGroundedNonPostPieceUndermined(int pieceIndex, bool checkDirectColumnFootVoid)
        {
            Quaternion rotU = ToUnityQuat(_pieces[pieceIndex].Rotation);
            Vector3 heLocal = _pieceHalfExtents[pieceIndex];
            ComputeWorldAabbHalfExtents(rotU, heLocal, out Vector3 worldHe);
            float px = _pieces[pieceIndex].Position.X;
            float py = _pieces[pieceIndex].Position.Y;
            float pz = _pieces[pieceIndex].Position.Z;
            float botY = py - worldHe.y;
            float refY = py + 0.5f;
            float offX = worldHe.x * 0.85f;
            float offZ = worldHe.z * 0.85f;

            int lostCount = 0;
            if (_soilSampler.SampleSurfaceHeightY(px, pz, refY) < botY - GroundLossTolM) lostCount++;
            if (_soilSampler.SampleSurfaceHeightY(px - offX, pz - offZ, refY) < botY - GroundLossTolM) lostCount++;
            if (_soilSampler.SampleSurfaceHeightY(px + offX, pz - offZ, refY) < botY - GroundLossTolM) lostCount++;
            if (_soilSampler.SampleSurfaceHeightY(px - offX, pz + offZ, refY) < botY - GroundLossTolM) lostCount++;
            if (_soilSampler.SampleSurfaceHeightY(px + offX, pz + offZ, refY) < botY - GroundLossTolM) lostCount++;
            if (lostCount >= 3) return true;

            if (checkDirectColumnFootVoid && _soilSampler.WorldChunks != null)
            {
                (int ccx, int ccz) = ComputeBakedChunkCoord(_pieces[pieceIndex].Position);
                if (_soilSampler.WorldChunks.ContainsKey((ccx, ccz)))
                {
                    if ((_pieces[pieceIndex].Kind == RigidTimberPieceKind.ConcreteElement ||
                         _pieces[pieceIndex].Kind == RigidTimberPieceKind.SteelHBeam) &&
                        worldHe.y >= MathF.Max(worldHe.x, worldHe.z) * 1.4f)
                    {
                        if (HasStaticAnchoredConcreteSlabUnder(px, botY, pz, pieceIndex)) return false;
                        bool solidBelowNear = _soilSampler.TrySampleSolidMaterialAt(px, botY - 0.15f, pz, out _);
                        bool solidBelowDeep = _soilSampler.TrySampleSolidMaterialAt(px, botY - 0.38f, pz, out _);
                        if (!solidBelowNear && !solidBelowDeep)
                        {
                            return true;
                        }
                    }
                    else if (IsStemWallOrCoreOrGroundedMasonry(pieceIndex))
                    {
                        Vector3 localLong = heLocal.x >= heLocal.z ? Vector3.right : Vector3.forward;
                        Vector3 axisW = rotU * localLong;
                        float longHalf = MathF.Max(heLocal.x, heLocal.z);
                        int consec = 0, maxConsec = 0, voidCount = 0, total = 0;
                        for (float t = -longHalf; t <= longHalf + 0.001f; t += TunnelStepM)
                        {
                            Vector3 sp = new Vector3(px, botY, pz) + axisW * t;
                            total++;
                            bool supported = _soilSampler.TrySampleSolidMaterialAt(sp.x, sp.y - 0.15f, sp.z, out _)
                                          || _soilSampler.TrySampleSolidMaterialAt(sp.x, sp.y - 0.38f, sp.z, out _)
                                          || HasStaticAnchoredConcreteSlabUnder(sp.x, sp.y, sp.z, pieceIndex);
                            if (!supported)
                            {
                                consec++;
                                voidCount++;
                                if (consec > maxConsec) maxConsec = consec;
                            }
                            else
                            {
                                consec = 0;
                            }
                        }
                        if (maxConsec >= TunnelConsecVoidSteps || (total > 0 && (float)voidCount / total >= TunnelVoidRatioLimit))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        public bool TryRetrieveAimedTimberPiece(
            Vector3 rayOrigin, Vector3 rayDir, float maxRange,
            out float retrievedLengthM, out float retrievedDiamM, out byte retrievedWoodMat, out string feedback,
            Stage1TimberInteriorController? interiorCtrl = null)
        {
            retrievedLengthM = 0f;
            retrievedDiamM = 0.42f;
            retrievedWoodMat = MaterialIdCatalog.OakWood;
            LastRetrievedPieceKind = default;
            LastRetrievedMaterialId = 0;
            LastRetrievedPieceSpecies = TimberWoodSpecies.Oak;
            LastRetrievedWasCreativePlaced = false;
            feedback = string.Empty;

            if (!TryRaycastAnyPiece(rayOrigin, rayDir, maxRange, out int bestIdx, out _, out _, out _))
                return false;

            ref RigidStructurePiece p = ref _pieces[bestIdx];
            if (HasDependentLoadedPieces(bestIdx, out int depCount, out RigidTimberPieceKind depKind, interiorCtrl))
            {
                feedback = $"🔒 Bu taşıyıcı ({p.Kind}) üzerinde {depCount} bağlı parça ({depKind}) varken [K] ile geri alınamaz! Önce üsttekileri sökün (yıkmak için [V] Balta Kip 4 ile kesin).";
                return false;
            }

            bool isMasonryKind =
                p.Kind == RigidTimberPieceKind.MasonryBlock ||
                p.Kind == RigidTimberPieceKind.ArchVoussoir ||
                p.Kind == RigidTimberPieceKind.ArchKeystone;
            bool isCreativePiece = (_pieceEnvDamageFlags[bestIdx] & (byte)PieceEnvDamageFlags.IsCreativePlaced) != 0;

            if (isMasonryKind)
            {
                if (_wallPlasterStage[bestIdx] >= 1)
                {
                    feedback = "🔒 Sıvalı kâgir blok [K] ile geri alınamaz! Önce sıvayı temizleyin veya keski/balyoz kullanın.";
                    return false;
                }
                if (_piecePaintColorId[bestIdx] > 0)
                {
                    feedback = "🔒 Boyalı kâgir blok [K] ile geri alınamaz! Önce boyayı temizleyin veya keski/balyoz kullanın.";
                    return false;
                }
                TryGetPieceStructuralMetadata(bestIdx, out _, out byte kMortarByte, out float kCure01, out _, out _);
                if (!isCreativePiece && kMortarByte != 0)
                {
                    float elapsedSec = Mathf.Max(0f, _bridgeElapsedTimeSec - _piecePlacedAtGameSec[bestIdx]);
                    float undoWindowSec = MortarConstants.GetFreshUndoWindowSeconds((MortarType)kMortarByte);
                    if (kCure01 >= MortarConstants.MasonryBareHandUndoMaxCure || elapsedSec > undoWindowSec)
                    {
                        feedback = "🔒 Harçla priz almış / geri alma penceresi dolmuş blok [K] ile alınamaz! Sökmek için keski/balyoz kullanın.";
                        return false;
                    }
                }
            }

            retrievedLengthM = p.LengthM;
            retrievedDiamM = p.DiameterM;
            LastRetrievedPieceKind = p.Kind;
            LastRetrievedMaterialId = _pieceMaterialIds[bestIdx];
            LastRetrievedPieceSpecies = p.Species;
            LastRetrievedWasCreativePlaced = isCreativePiece;
            retrievedWoodMat = _pieceMaterialIds[bestIdx] != 0 ? _pieceMaterialIds[bestIdx] : WoodSpeciesPhysicsLut.ToMaterialId(p.Species);

            uint pid = p.PieceId;
            RigidTimberPieceKind retrievedKind = p.Kind;
            int removedIsland = p.IslandId;
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), pid);
            MarkPieceRemovedAndCleanupVisual(bestIdx);
            _pieces[bestIdx].State = RigidTimberState.StaticLooseEntity;
            MarkIslandPlayerModified(removedIsland);
            MarkStructureDirty();
            MarkIslandDirty(removedIsland);
            int wokenCount = ReevaluateStaticEquilibrium(_soilSampler.WorldChunks);
            RevisionDiagnosticLogger.LogEvent(
                "[R4.5-COLLAPSE]",
                nameof(TryRetrieveAimedTimberPiece),
                $"Retrieved id={pid} kind={retrievedKind} mat={LastRetrievedMaterialId} woken={wokenCount}");
            feedback = retrievedKind switch
            {
                RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone
                    => "🧱 Tuğla / Taş blok söküldü!",
                RigidTimberPieceKind.ConcreteElement
                    => "🪨 Beton eleman kırılarak söküldü (moloz/agrega iadesi)!",
                RigidTimberPieceKind.SteelHBeam or RigidTimberPieceKind.SteelDeck
                    => "🏗️ Çelik yapı elemanı söküldü!",
                _ => $"🪵 {retrievedLengthM:F2}m ahşap parça söküldü!"
            };
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool HasAnyActiveBondForPiece(uint pid)
        {
            if (pid == 0) return false;
            for (int b = 0; b < _bondCount; b++)
            {
                if (_bonds[b].IsActive != 0 && (_bonds[b].PieceA == pid || _bonds[b].PieceB == pid))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Devir #127 / #129: Oyuncu baktigi yerdeki harcsiz/serbest duran veya henuz yas harcli (cure &lt; 0.15)
        /// tekil tugla, kerpic veya kesme tas parcayi [E] ile geri alir. Cok-tuglali duvar seritleri ve
        /// kurlesmis/bagli yapi bloklari [E] ile cekilemez; [K] veya keski ile sokulmelidir.
        /// </summary>
        public bool TryPickupLooseAimedMasonryPiece(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxRange,
            out byte materialId,
            out RigidTimberPieceKind pieceKind,
            out string feedback)
        {
            materialId = 0;
            pieceKind = default;
            LastRetrievedWasCreativePlaced = false;
            feedback = string.Empty;
            if (!TryRaycastAnyPiece(rayOrigin, rayDir, maxRange, out int bestIdx, out _, out _, out _))
                return false;

            ref RigidStructurePiece p = ref _pieces[bestIdx];
            if (p.Kind != RigidTimberPieceKind.MasonryBlock &&
                p.Kind != RigidTimberPieceKind.ArchVoussoir &&
                p.Kind != RigidTimberPieceKind.ArchKeystone)
                return false;

            float maxSpanM = Mathf.Max(p.HalfExtents.X, Mathf.Max(p.HalfExtents.Y, p.HalfExtents.Z)) * 2f;
            if (maxSpanM > 0.65f)
            {
                feedback = "🔒 Örülmüş duvar şeridi [E] ile tek parça çekilemez! Sökmek için [K] veya keski kullanın.";
                return false;
            }

            // Harcla guclu baglanmis/yuk tasiyan bloklar [E] ile degil [K] veya keski ile sokulur
            if (HasDependentLoadedPieces(bestIdx, out _, out _))
            {
                feedback = "🔒 Üzerinde yük taşıyan blok [E] ile çekilemez! Sökmek için [K] veya keski kullanın.";
                return false;
            }

            if (_wallPlasterStage[bestIdx] >= 1)
            {
                feedback = "🔒 Sıvalı blok [E] ile çekilemez! Önce sıvayı kazıyın veya keski/balyoz kullanın.";
                return false;
            }

            if (_piecePaintColorId[bestIdx] > 0)
            {
                feedback = "🔒 Boyalı blok [E] ile çekilemez! Önce boyayı temizleyin veya keski/balyoz kullanın.";
                return false;
            }

            TryGetPieceStructuralMetadata(bestIdx, out _, out byte mortarByte, out float cure01, out _, out _);
            uint pid = p.PieceId;
            bool isCreativePiece = (_pieceEnvDamageFlags[bestIdx] & (byte)PieceEnvDamageFlags.IsCreativePlaced) != 0;
            float elapsedSec = Mathf.Max(0f, _bridgeElapsedTimeSec - _piecePlacedAtGameSec[bestIdx]);
            float undoWindowSec = MortarConstants.GetFreshUndoWindowSeconds((MortarType)mortarByte);
            if (!isCreativePiece &&
                ((mortarByte != 0 && (cure01 >= MortarConstants.MasonryBareHandUndoMaxCure || elapsedSec > undoWindowSec)) ||
                 (cure01 >= MortarConstants.MasonryBareHandUndoMaxCure && HasAnyActiveBondForPiece(pid))))
            {
                feedback = "🔒 Harçla priz almış / geri alma penceresi dolmuş blok [E] ile elle çekilemez! Sökmek için keski/balyoz kullanın.";
                return false;
            }

            materialId = _pieceMaterialIds[bestIdx];
            pieceKind = p.Kind;
            LastRetrievedWasCreativePlaced = isCreativePiece;
            int removedIsland = p.IslandId;
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), pid);
            MarkPieceRemovedAndCleanupVisual(bestIdx);
            MarkIslandPlayerModified(removedIsland);
            MarkStructureDirty();
            MarkIslandDirty(removedIsland);
            ReevaluateStaticEquilibrium(_soilSampler.WorldChunks);
            feedback = materialId == MaterialIdCatalog.AdobeBrickBlock
                ? "🧱 Kerpiç tuğla [E] ile iki eline geri alındı!"
                : (materialId == MaterialIdCatalog.CutAshlarStone || materialId == MaterialIdCatalog.Stone
                    ? "🪨 Taş blok [E] ile iki eline geri alındı!"
                    : "🧱 Pişmiş tuğla [E] ile iki eline geri alındı!");
            return true;
        }

        public enum HorizontalSnapMode : byte
        {
            FreeGroundSill = 0,          // Mod A: Duz toprak veya [C] tas zemin ustune taban kutugu
            SaddleNotchCrossStack = 1,   // Mod A: Baltayla 3B Eyer Kertigi acilmis alt kutuk uclarina 90° capraz bindirme
            GroovedPostInfill = 2,       // Mod B: Oluklu iki dikey direk arasina Swing-In duvar dolgusu (0 clipping!)
            SideMortiseMainGirder = 3,   // Mod B: Iki dikey diregin yan zivana yuvalarina oturan Ana Kat Kirisi (0 clipping!)
            BlockedMissingGroove = 4,    // Iki direk arasinda oluk henuz baltayla acilmamis -> Kirmizi Engelli!
            BlockedTooShort = 5,         // Eldeki kutuk iki direk net acikligina kisa geliyor -> Kirmizi Engelli!
            BlockedMissingTenonEnds = 6, // Eldeki kutugun iki ucu baltayla zivana dili olarak yontulmamis -> Kirmizi Engelli!
            TopSaddleBeam = 7,           // Direk tepesi U-besigine (TopSaddle) zivanasiz oturan yatay kiris/mahya!
            InclinedRafter = 8,          // Alcak <-> Yuksek iki destek arasina acili oturan egimli mertek / payanda!
            BlockedUnsupportedAir = 9,   // Desteksiz bos hava -> Kirmizi Engelli!
            GableBevelLog = 10           // Cati ucgeni altina 30° acili kesilmis yatay kalkan kutugu (Yontem 1)
        }

        public struct GableTriangleFrame
        {
            public int CenterRidgePostIdx;
            public int FrontCornerPostIdx;
            public int BackCornerPostIdx;
            public int RidgeBeamIdx;
            public Vector3 BaseCenter;
            public Vector3 UDir;
            public Vector3 NormalDir;
            public float HalfSpanM;
            public float RidgeRiseM;
            public float WallThicknessM;
            public int IslandId;
        }

        public struct HorizontalPlacementEval
        {
            public HorizontalSnapMode Mode;
            public Vector3 CenterPos;
            public Vector3 EndPosA;
            public Vector3 EndPosB;
            public float YawDeg;
            public float PitchDeg;
            public float ClearBodyLengthM;
            public float RequiredTotalCutM;
            public float LeftoverLengthM;
            public float BevelBottomHalfWidthM;
            public float BevelTopHalfWidthM;
            public float BevelHeightM;
            public float BevelCenterShiftU;
            public int BevelSignSide;
            public int PostA;
            public int PostB;
            public int UnderCourseIdx;
            public int SaddleSupportA;
            public int SaddleSupportB;
            public int CourseNumber;
            public StackedLogSafetyState CourseSafetyState;
            public float CourseStressRatio;
            public float CourseSeamAirLeakPenalty;
            public bool HasNotchWeakeningWarning;
            public bool HasPostGrooveWeakeningWarning;
            public bool CanPlace =>
                Mode != HorizontalSnapMode.BlockedMissingGroove &&
                Mode != HorizontalSnapMode.BlockedTooShort &&
                Mode != HorizontalSnapMode.BlockedMissingTenonEnds &&
                Mode != HorizontalSnapMode.BlockedUnsupportedAir;
        }

        public byte GetPieceTenonEndMask(int index)
            => (uint)index < (uint)_pieceCount ? _carpentryProfiles[index].TenonEndMask : (byte)0;

        public static int WorldDirToLocalOctantSector(Quaternion pieceRot, Vector3 worldDirXZ)
        {
            Vector3 localDir = Quaternion.Inverse(pieceRot) * new Vector3(worldDirXZ.x, 0f, worldDirXZ.z);
            float ang = Mathf.Atan2(localDir.z, localDir.x);
            if (ang < 0f) ang += Mathf.PI * 2f;
            // Duz sekizgen yuzey merkezleri tam 0° (+X Dogu), 45° (KD), 90° (+Z Kuzey), 135° (KB), 180° (-X Bati), 225° (GB), 270° (-Z Guney), 315° (GD) hizasindadir!
            int sec = Mathf.RoundToInt((ang / (Mathf.PI * 2f)) * 8f) & 7;
            return sec;
        }

        public static Vector3 LocalOctantSectorToWorldDir(Quaternion pieceRot, int sector)
        {
            float aMid = ((sector & 7) / 8.0f) * Mathf.PI * 2f;
            Vector3 localOut = new Vector3(Mathf.Cos(aMid), 0f, Mathf.Sin(aMid));
            Vector3 w = pieceRot * localOut;
            w.y = 0f;
            return w.sqrMagnitude > 1e-6f ? w.normalized : Vector3.right;
        }

        public static bool HasGrooveFacingWorldDir(in PieceCarpentryProfile carp, Quaternion pieceRot, Vector2 targetDirXZ, float minDot = 0.50f)
        {
            if (carp.GrooveSectorMask == 0 || targetDirXZ.sqrMagnitude < 1e-6f) return false;
            Vector2 dirN = targetDirXZ.normalized;
            for (int s = 0; s < 8; s++)
            {
                if ((carp.GrooveSectorMask & (1 << s)) == 0) continue;
                Vector3 w = LocalOctantSectorToWorldDir(pieceRot, s);
                if (Vector2.Dot(new Vector2(w.x, w.z), dirN) >= minDot) return true;
            }
            return false;
        }


        public static bool TryFindMortiseFacingWorldDir(in PieceCarpentryProfile carp, Quaternion pieceRot, Vector2 targetDirXZ, float localY, float heightTol, out float snappedLocalY, float minDot = 0.50f)
        {
            snappedLocalY = localY;
            if (carp.SideMortiseCount == 0 || targetDirXZ.sqrMagnitude < 1e-6f) return false;
            Vector2 dirN = targetDirXZ.normalized;
            float bestDot = minDot;
            bool found = false;
            for (int i = 0; i < carp.SideMortiseCount; i++)
            {
                byte ms = carp.GetMortiseSector(i);
                float my = carp.GetMortiseLocalY(i);
                if (Mathf.Abs(my - localY) > heightTol) continue;
                Vector3 w = LocalOctantSectorToWorldDir(pieceRot, ms);
                float dot = Vector2.Dot(new Vector2(w.x, w.z), dirN);
                if (dot >= bestDot)
                {
                    bestDot = dot;
                    snappedLocalY = my;
                    found = true;
                }
            }
            return found;
        }

        public static string GetSectorCompassLabel(Vector3 worldDirXZ)
        {
            float a = Mathf.Atan2(worldDirXZ.x, worldDirXZ.z) * Mathf.Rad2Deg;
            if (a < 0f) a += 360f;
            int idx = Mathf.RoundToInt(a / 45f) & 7;
            return idx switch
            {
                0 => "Kuzey",
                1 => "Kuzeydoğu",
                2 => "Doğu",
                3 => "Güneydoğu",
                4 => "Güney",
                5 => "Güneybatı",
                6 => "Batı",
                _ => "Kuzeybatı"
            };
        }

        /// <summary>
        /// Faz M3 &amp; M4: Hem 1:1 onizleme hem de [Sol Tik] icin SIFIR IC ICE GECMELI yatay yerlestirme degerlendiricisi!
        /// </summary>
        public HorizontalPlacementEval EvaluateSmartHorizontalPlacement(
            Vector3 targetPos,
            float manualYawDeg,
            float heldLengthM,
            float diameterM,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            byte logTenonEndMask = 3)
        {
            _soilSampler.WorldChunks = worldChunks;
            float realHeldLen = Mathf.Clamp(heldLengthM, TimberLogHarvestCatalog.MinSplitSegmentLengthM, 22.0f);
            float realDiam = Mathf.Clamp(diameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);

            var eval = new HorizontalPlacementEval
            {
                Mode = HorizontalSnapMode.FreeGroundSill,
                PostA = -1,
                PostB = -1,
                UnderCourseIdx = -1,
                SaddleSupportA = -1,
                SaddleSupportB = -1,
                CourseNumber = 1
            };

            // 0) Yontem 1: Acik Cati Arasi Kalkan Ucgeni (Gable Triangle) icinde acili kesilmis yatay kutuk (Beveled Gable Log)!
            if (TryDetectOpenGableTriangleNear(targetPos, out GableTriangleFrame gableFrame, maxPlaneDist: 0.65f, allowClosedGable: false) &&
                targetPos.y >= gableFrame.BaseCenter.y - 0.18f &&
                targetPos.y <= gableFrame.BaseCenter.y + gableFrame.RidgeRiseM + 0.38f &&
                TryEvaluateNextBeveledGableLogSlot(in gableFrame, targetPos, realHeldLen, realDiam, out HorizontalPlacementEval gableEval))
            {
                return gableEval;
            }

            // 1) Yakindaki iki dikey ana direk (Post) cifitini bul (nisangah dogru parcasina <= 1.95m ise yakala!)
            int bestA = -1, bestB = -1;
            float bestPairScore = float.MaxValue;
            int nearCount = QueryNearbyPiecesIntoScratch(targetPos.x, targetPos.z, 8.5f, _placementNearbySpatialScratch);

            for (int qi = 0; qi < nearCount; qi++)
            {
                int i = _placementNearbySpatialScratch[qi];
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored || _pieces[i].Kind != RigidTimberPieceKind.Post) continue;
                Vector3 pA = ToUnityVec3(_pieces[i].Position);
                Vector2 a2 = new Vector2(pA.x, pA.z);
                if (Vector2.Distance(a2, new Vector2(targetPos.x, targetPos.z)) > 9.5f) continue;

                for (int qj = qi + 1; qj < nearCount; qj++)
                {
                    int j = _placementNearbySpatialScratch[qj];
                    if ((uint)j >= (uint)_pieceCount || _pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Post) continue;
                    Vector3 pB = ToUnityVec3(_pieces[j].Position);
                    Vector2 b2 = new Vector2(pB.x, pB.z);
                    float span = Vector2.Distance(a2, b2);
                    if (span < 1.15f || span > 14.5f) continue;

                    Vector2 ab = (b2 - a2) / span;
                    float proj = Vector2.Dot(new Vector2(targetPos.x, targetPos.z) - a2, ab);
                    if (proj < -0.45f || proj > span + 0.45f) continue;

                    // KRITIK KURAL: Iki direk (i, j) arasinda ayni dogru uzerinde baska bir dikili ara direk (k) varsa
                    // kutuk ASLA o ara diregin icinden gecip kapi/pencere boslugunu kapatamaz!
                    bool blockedByIntermediatePost = false;
                    for (int qk = 0; qk < nearCount; qk++)
                    {
                        int k = _placementNearbySpatialScratch[qk];
                        if (k == i || k == j || (uint)k >= (uint)_pieceCount || _pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored || _pieces[k].Kind != RigidTimberPieceKind.Post)
                            continue;
                        Vector3 pK = ToUnityVec3(_pieces[k].Position);
                        if (Mathf.Abs(targetPos.y - pK.y) > _pieces[k].LengthM * 0.5f - 0.05f) continue;
                        Vector2 k2 = new Vector2(pK.x, pK.z);
                        float projK = Vector2.Dot(k2 - a2, ab);
                        if (projK > 0.35f && projK < span - 0.35f)
                        {
                            float perpK = Vector2.Distance(a2 + ab * projK, k2);
                            if (perpK <= (_pieces[k].DiameterM * 0.5f + realDiam * 0.5f + 0.20f))
                            {
                                blockedByIntermediatePost = true;
                                break;
                            }
                        }
                    }
                    if (blockedByIntermediatePost) continue;

                    float clProj = Mathf.Clamp(proj, 0f, span);
                    float perp = Vector2.Distance(a2 + ab * clProj, new Vector2(targetPos.x, targetPos.z));
                    float pairScore = perp + span * 0.03f;
                    if (perp <= 1.95f && pairScore < bestPairScore)
                    {
                        bestPairScore = pairScore;
                        bestA = i;
                        bestB = j;
                    }
                }
            }

            if (bestA >= 0 && bestB >= 0)
            {
                Vector3 pA = ToUnityVec3(_pieces[bestA].Position);
                Vector3 pB = ToUnityVec3(_pieces[bestB].Position);
                Vector2 a2 = new Vector2(pA.x, pA.z);
                Vector2 b2 = new Vector2(pB.x, pB.z);
                float span = Vector2.Distance(a2, b2);
                Vector2 ab = (b2 - a2) / span;

                float rA = _pieces[bestA].DiameterM * 0.5f;
                float rB = _pieces[bestB].DiameterM * 0.5f;
                // SIFIR IC ICE GECME: Dolu govde yalnizca kabuktan kabuga (L_clear) uzanir; yalnizca uctaki zivana dili oluk icine girer!
                float clearLen = Mathf.Max(0.55f, span - (rA + rB));
                float requiredCut = clearLen + 0.14f;

                Vector2 startSurface = a2 + ab * rA;
                Vector2 endSurface = b2 - ab * rB;
                Vector2 midXZ = (startSurface + endSurface) * 0.5f;
                float alignYaw = Mathf.Atan2(ab.y, -ab.x) * Mathf.Rad2Deg;

                Quaternion rotA = ToUnityQuat(_pieces[bestA].Rotation);
                Quaternion rotB = ToUnityQuat(_pieces[bestB].Rotation);
                int secA = WorldDirToLocalOctantSector(rotA, new Vector3(ab.x, 0f, ab.y));
                int secB = WorldDirToLocalOctantSector(rotB, new Vector3(-ab.x, 0f, -ab.y));

                float groundY = SampleMaxSurfaceAlongSpan(startSurface, endSurface, targetPos.y + 0.75f);

                // A0) Direk Tepesi U-Besigi (TopSaddle): Iki diregin tepesine (topY - 0.58m ustu) nisan alindiysa ve en az birinde TopSaddle aciksa ZIVANASIZ oturt!
                float topA = pA.y + _pieces[bestA].LengthM * 0.5f;
                float topB = pB.y + _pieces[bestB].LengthM * 0.5f;
                float lowTop = Mathf.Min(topA, topB);
                if (targetPos.y >= lowTop - 0.58f)
                {
                    bool sadA = _carpentryProfiles[bestA].HasTopSaddleNearSector(secA);
                    bool sadB = _carpentryProfiles[bestB].HasTopSaddleNearSector(secB);
                    if ((sadA && sadB) || (sadA && _carpentryProfiles[bestB].TryFindMortiseNear(secB, topA - pB.y, 0.55f, out _)) || (sadB && _carpentryProfiles[bestA].TryFindMortiseNear(secA, topB - pA.y, 0.55f, out _)))
                    {
                        float saddleSeatA = topA - 0.14f + realDiam * 0.35f;
                        float saddleSeatB = topB - 0.14f + realDiam * 0.35f;
                        Vector3 endPtA = new Vector3(a2.x, saddleSeatA, a2.y);
                        Vector3 endPtB = new Vector3(b2.x, saddleSeatB, b2.y);
                        float dist3D = Vector3.Distance(endPtA, endPtB);
                        float crownSpan = dist3D + 0.36f;
                        Vector3 mid3D = (endPtA + endPtB) * 0.5f;
                        float riseY = Mathf.Abs(saddleSeatB - saddleSeatA);

                        bool saddleOccupied = false;
                        for (int qm = 0; qm < nearCount; qm++)
                        {
                            int m = _placementNearbySpatialScratch[qm];
                            if ((uint)m >= (uint)_pieceCount || _pieceRemoved[m] != 0 || _pieces[m].State != RigidTimberState.StaticAnchored) continue;
                            if (_pieces[m].Kind is not (RigidTimberPieceKind.Beam or RigidTimberPieceKind.Rafter or RigidTimberPieceKind.RidgeBeam)) continue;
                            if (Vector3.Distance(ToUnityVec3(_pieces[m].Position), mid3D) <= 0.45f)
                            {
                                saddleOccupied = true;
                                break;
                            }
                        }

                        if (!saddleOccupied)
                        {
                            eval.PostA = bestA;
                            eval.PostB = bestB;
                            eval.CenterPos = mid3D;
                            eval.EndPosA = endPtA;
                            eval.EndPosB = endPtB;
                            eval.YawDeg = alignYaw;
                            eval.PitchDeg = Mathf.Atan2(saddleSeatB - saddleSeatA, Mathf.Max(0.2f, span)) * Mathf.Rad2Deg;
                            eval.ClearBodyLengthM = crownSpan;
                            eval.RequiredTotalCutM = crownSpan;
                            eval.LeftoverLengthM = Mathf.Max(0f, realHeldLen - crownSpan);
                            eval.Mode = realHeldLen + 0.05f < crownSpan
                                ? HorizontalSnapMode.BlockedTooShort
                                : (riseY > 0.28f ? HorizontalSnapMode.InclinedRafter : HorizontalSnapMode.TopSaddleBeam);
                            return eval;
                        }
                    }
                }

                // A) Once bu yukseklikte iki direkte de YAN KIRIS ZIVANASI (SideMortise) acilmis ve oyuncu dogrudan o yuvaya (+-0.45m) nisan almis mi kontrol et!
                // DIKKAT: Eger bu zivana yuvasina daha once bir Ana Kat Kirisi (Beam) oturtulduysa ayni yuvaya ikinci kez ust uste kiris koyma!
                float localYA = targetPos.y - pA.y;
                float localYB = targetPos.y - pB.y;
                bool hasMortiseA = TryFindMortiseFacingWorldDir(in _carpentryProfiles[bestA], rotA, ab, localYA, 0.45f, out float snapLocYA) ||
                                   _carpentryProfiles[bestA].TryFindMortiseNear(secA, localYA, 0.45f, out snapLocYA);
                bool hasMortiseB = TryFindMortiseFacingWorldDir(in _carpentryProfiles[bestB], rotB, -ab, localYB, 0.45f, out float snapLocYB) ||
                                   _carpentryProfiles[bestB].TryFindMortiseNear(secB, localYB, 0.45f, out snapLocYB);
                if (hasMortiseA && hasMortiseB && Mathf.Abs((pA.y + snapLocYA) - (pB.y + snapLocYB)) <= 0.55f)
                {
                    float beamY = ((pA.y + snapLocYA) + (pB.y + snapLocYB)) * 0.5f;
                    bool mortiseAlreadyOccupied = false;
                    for (int qm = 0; qm < nearCount; qm++)
                    {
                        int m = _placementNearbySpatialScratch[qm];
                        if ((uint)m >= (uint)_pieceCount || _pieceRemoved[m] != 0 || _pieces[m].State != RigidTimberState.StaticAnchored || _pieces[m].Kind != RigidTimberPieceKind.Beam) continue;
                        Vector3 pm = ToUnityVec3(_pieces[m].Position);
                        if (Vector2.Distance(new Vector2(pm.x, pm.z), midXZ) <= 0.45f && Mathf.Abs(pm.y - beamY) <= 0.28f)
                        {
                            mortiseAlreadyOccupied = true;
                            break;
                        }
                    }

                    if (!mortiseAlreadyOccupied)
                    {
                        eval.PostA = bestA;
                        eval.PostB = bestB;
                        eval.CenterPos = new Vector3(midXZ.x, beamY, midXZ.y);
                        eval.YawDeg = alignYaw;
                        eval.ClearBodyLengthM = clearLen;
                        eval.RequiredTotalCutM = requiredCut;
                        eval.LeftoverLengthM = Mathf.Max(0f, realHeldLen - requiredCut);
                        eval.Mode = realHeldLen + 0.05f < requiredCut
                            ? HorizontalSnapMode.BlockedTooShort
                            : ((logTenonEndMask & 3) != 3
                                ? HorizontalSnapMode.BlockedMissingTenonEnds
                                : HorizontalSnapMode.SideMortiseMainGirder);
                        return eval;
                    }
                }

                // B) Ayni duvar acikliginda ve hedef kat kotunun altinda (pk.y <= targetPos.y + 0.85f) mevcut yatay sira var mi?
                float stackedY = groundY + realDiam * 0.48f;
                int underIdx = -1;
                int courseCount = 1;
                float highestY = float.MinValue;
                for (int qk = 0; qk < nearCount; qk++)
                {
                    int k = _placementNearbySpatialScratch[qk];
                    if ((uint)k >= (uint)_pieceCount || _pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored) continue;
                    if (_pieces[k].Kind == RigidTimberPieceKind.Post || _pieces[k].Kind == RigidTimberPieceKind.Plank || _pieces[k].Kind == RigidTimberPieceKind.Rafter) continue;
                    Vector3 pk = ToUnityVec3(_pieces[k].Position);
                    if (pk.y > targetPos.y + 0.85f) continue;
                    if (Vector2.Distance(new Vector2(pk.x, pk.z), midXZ) <= 0.75f && Mathf.Abs(_pieces[k].LengthM - clearLen) <= 0.85f)
                    {
                        courseCount++;
                        if (pk.y > highestY)
                        {
                            highestY = pk.y;
                            underIdx = k;
                        }
                    }
                }
                if (underIdx >= 0)
                {
                    float underDiam = Mathf.Clamp(
                        _pieces[underIdx].DiameterM,
                        WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM,
                        WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
                    // DOK1 §1.3 #5: Farkli caplarda tam teget oturma: Y_ust = Y_alt + 0.48 * (D_alt + D_ust)
                    float tangentY = WoodSpeciesPhysicsLut.ComputeStackedLogCenterY(highestY, underDiam, realDiam);
                    stackedY = Mathf.Max(stackedY, tangentY);

                    float postDiamMin = Mathf.Min(_pieces[bestA].DiameterM, _pieces[bestB].DiameterM);
                    float lowerOfUnderDiam = underDiam;
                    // Alttaki kütüğün (underIdx) üstüne yeni kütük binince ezilme / derz hava sızıntısı / oluk uyarısı değerlendir
                    float upperEstMassKg = WoodSpeciesPhysicsLut.ComputeCylinderMassKg(TimberWoodSpecies.Oak, clearLen, realDiam, 0.25f);
                    StackedLogCourseEvaluation courseEval = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                        middleSpecies: _pieces[underIdx].Species,
                        middleDiameterM: underDiam,
                        lowerDiameterM: lowerOfUnderDiam,
                        upperDiameterM: realDiam,
                        lowerCenterY: highestY,
                        wallOrSpanLengthM: clearLen,
                        overheadTotalLoadKg: upperEstMassKg,
                        isGroovedPostSupported: true,
                        isUnsupportedLintelSpan: false,
                        postDiameterM: postDiamMin,
                        moisture01: _pieceMoisture01[underIdx],
                        decay01: _pieceDecay01[underIdx],
                        hasExtraChinking: _carpentryProfiles[underIdx].ChinkedSeamMask != 0);
                    eval.CourseSafetyState = courseEval.SafetyState;
                    eval.CourseStressRatio = courseEval.StressRatio;
                    eval.CourseSeamAirLeakPenalty = courseEval.SeamAirLeakPenalty;
                    eval.HasNotchWeakeningWarning = courseEval.HasNotchWeakeningWarning;
                    eval.HasPostGrooveWeakeningWarning = courseEval.HasPostGrooveWeakeningWarning;
                }

                float finalY = targetPos.y > stackedY + 0.55f ? targetPos.y : stackedY;
                bool hasGrooveA = HasGrooveFacingWorldDir(in _carpentryProfiles[bestA], rotA, ab, 0.50f) ||
                                  _carpentryProfiles[bestA].HasGrooveNearSector(secA);
                bool hasGrooveB = HasGrooveFacingWorldDir(in _carpentryProfiles[bestB], rotB, -ab, 0.50f) ||
                                  _carpentryProfiles[bestB].HasGrooveNearSector(secB);

                eval.PostA = bestA;
                eval.PostB = bestB;
                eval.UnderCourseIdx = underIdx;
                eval.CourseNumber = courseCount;
                eval.CenterPos = new Vector3(midXZ.x, finalY, midXZ.y);
                eval.YawDeg = alignYaw;
                eval.ClearBodyLengthM = clearLen;
                eval.RequiredTotalCutM = requiredCut;
                eval.LeftoverLengthM = Mathf.Max(0f, realHeldLen - requiredCut);

                if (!hasGrooveA || !hasGrooveB)
                {
                    eval.Mode = HorizontalSnapMode.BlockedMissingGroove;
                }
                else if (realHeldLen + 0.05f < requiredCut)
                {
                    eval.Mode = HorizontalSnapMode.BlockedTooShort;
                }
                else if ((logTenonEndMask & 3) != 3)
                {
                    eval.Mode = HorizontalSnapMode.BlockedMissingTenonEnds;
                }
                else
                {
                    eval.Mode = HorizontalSnapMode.GroovedPostInfill;
                }
                return eval;
            }

            // 2) Mod A (Direksiz Yigma / Canti): Uclarinda 3B Eyer Kertigi (EndSaddleNotchMask) acilmis alt kutuk var mi?
            int bestNotchLogA = -1, bestNotchLogB = -1;
            Vector3 notchEndA = Vector3.zero, notchEndB = Vector3.zero;
            float bestNotchDist = 1.65f;

            for (int qi = 0; qi < nearCount; qi++)
            {
                int i = _placementNearbySpatialScratch[qi];
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored || _pieces[i].Kind != RigidTimberPieceKind.Log) continue;
                byte maskA = _carpentryProfiles[i].EndSaddleNotchMask;
                if (maskA == 0) continue;

                Vector3 cA = ToUnityVec3(_pieces[i].Position);
                Vector3 axisA = ToUnityQuat(_pieces[i].Rotation) * Vector3.up;
                float halfLA = _pieces[i].LengthM * 0.5f;

                for (int endBit = 0; endBit < 2; endBit++)
                {
                    if ((maskA & (1 << endBit)) == 0) continue;
                    Vector3 ePos = cA + axisA * ((endBit == 0 ? -1f : 1f) * Mathf.Max(0.15f, halfLA - 0.34f));
                    float d = Vector2.Distance(new Vector2(ePos.x, ePos.z), new Vector2(targetPos.x, targetPos.z));
                    if (d <= bestNotchDist)
                    {
                        bestNotchDist = d;
                        bestNotchLogA = i;
                        notchEndA = ePos;
                    }
                }
            }

            if (bestNotchLogA >= 0)
            {
                Vector3 axisA = ToUnityQuat(_pieces[bestNotchLogA].Rotation) * Vector3.up;
                Vector2 perpDir = new Vector2(-axisA.z, axisA.x).normalized;
                // Karsi paralel kertikli kutuk ucunu ara (yalnizca yerel mekansal sorgu!)
                int notchNearCount = QueryNearbyPiecesIntoScratch(notchEndA.x, notchEndA.z, realHeldLen + 1.0f, _inclinedNearbySpatialScratch);
                for (int qj = 0; qj < notchNearCount; qj++)
                {
                    int j = _inclinedNearbySpatialScratch[qj];
                    if (j == bestNotchLogA || (uint)j >= (uint)_pieceCount || _pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Log) continue;
                    byte maskB = _carpentryProfiles[j].EndSaddleNotchMask;
                    if (maskB == 0) continue;

                    Vector3 cB = ToUnityVec3(_pieces[j].Position);
                    Vector3 axisB = ToUnityQuat(_pieces[j].Rotation) * Vector3.up;
                    float halfLB = _pieces[j].LengthM * 0.5f;
                    for (int endBit = 0; endBit < 2; endBit++)
                    {
                        if ((maskB & (1 << endBit)) == 0) continue;
                        Vector3 candB = cB + axisB * ((endBit == 0 ? -1f : 1f) * Mathf.Max(0.15f, halfLB - 0.34f));
                        Vector2 diff = new Vector2(candB.x - notchEndA.x, candB.z - notchEndA.z);
                        float distAB = diff.magnitude;
                        if (distAB >= 1.5f && distAB <= realHeldLen + 0.2f && Mathf.Abs(Vector2.Dot(diff / distAB, perpDir)) >= 0.90f && Mathf.Abs(candB.y - notchEndA.y) <= 0.35f)
                        {
                            bestNotchLogB = j;
                            notchEndB = candB;
                            break;
                        }
                    }
                    if (bestNotchLogB >= 0) break;
                }

                float underR = _pieces[bestNotchLogA].DiameterM * 0.5f;
                float sitY = notchEndA.y + underR * 0.48f + realDiam * 0.42f;
                if (bestNotchLogB >= 0)
                {
                    Vector2 a2 = new Vector2(notchEndA.x, notchEndA.z);
                    Vector2 b2 = new Vector2(notchEndB.x, notchEndB.z);
                    float span = Vector2.Distance(a2, b2);
                    Vector2 ab = (b2 - a2) / span;
                    // Kose uclari 0.30m disari tasar (Log Crown!)
                    float crownLen = Mathf.Min(realHeldLen, span + 0.60f);
                    eval.Mode = HorizontalSnapMode.SaddleNotchCrossStack;
                    eval.SaddleSupportA = bestNotchLogA;
                    eval.SaddleSupportB = bestNotchLogB;
                    eval.CenterPos = new Vector3((a2.x + b2.x) * 0.5f, sitY, (a2.y + b2.y) * 0.5f);
                    eval.YawDeg = Mathf.Atan2(ab.y, -ab.x) * Mathf.Rad2Deg;
                    eval.ClearBodyLengthM = crownLen;
                    eval.RequiredTotalCutM = crownLen;
                    eval.LeftoverLengthM = Mathf.Max(0f, realHeldLen - crownLen);
                    return eval;
                }
                else
                {
                    // Tek kertikli koseye 90° dik oturtma
                    float crossYaw = Mathf.Atan2(perpDir.y, -perpDir.x) * Mathf.Rad2Deg;
                    float shift = realHeldLen * 0.5f - 0.32f;
                    Vector2 signDir = Vector2.Dot(new Vector2(targetPos.x - notchEndA.x, targetPos.z - notchEndA.z), perpDir) >= 0f ? perpDir : -perpDir;
                    Vector2 c2 = new Vector2(notchEndA.x, notchEndA.z) + signDir * shift;
                    eval.Mode = HorizontalSnapMode.SaddleNotchCrossStack;
                    eval.SaddleSupportA = bestNotchLogA;
                    eval.CenterPos = new Vector3(c2.x, sitY, c2.y);
                    eval.YawDeg = crossYaw;
                    eval.ClearBodyLengthM = realHeldLen;
                    eval.RequiredTotalCutM = realHeldLen;
                    eval.LeftoverLengthM = 0f;
                    return eval;
                }
            }

            // 2.5) Egimli Mertek / Capraz Payanda (Alcak destek <-> Yuksek destek arasi acili kutuk — zivana sart degil!)
            if (TryFindInclinedSupportPair(targetPos, realHeldLen, realDiam, out int incA, out int incB, out Vector3 incEndA, out Vector3 incEndB))
            {
                float dist3D = Vector3.Distance(incEndA, incEndB);
                float reqCut = dist3D + 0.24f;
                Vector2 diffXZ = new Vector2(incEndB.x - incEndA.x, incEndB.z - incEndA.z);
                float horizSpan = Mathf.Max(0.2f, diffXZ.magnitude);
                eval.SaddleSupportA = incA;
                eval.SaddleSupportB = incB;
                eval.EndPosA = incEndA;
                eval.EndPosB = incEndB;
                eval.CenterPos = (incEndA + incEndB) * 0.5f;
                eval.YawDeg = Mathf.Atan2(diffXZ.y, -diffXZ.x) * Mathf.Rad2Deg;
                eval.PitchDeg = Mathf.Atan2(incEndB.y - incEndA.y, horizSpan) * Mathf.Rad2Deg;
                eval.ClearBodyLengthM = reqCut;
                eval.RequiredTotalCutM = reqCut;
                eval.LeftoverLengthM = Mathf.Max(0f, realHeldLen - reqCut);
                eval.Mode = realHeldLen + 0.05f < reqCut ? HorizontalSnapMode.BlockedTooShort : HorizontalSnapMode.InclinedRafter;
                return eval;
            }

            // 3) Serbest Taban Kutugu (Sill Log — duz toprak, [C] tas temel veya ahsap kat dosemesi ustune!)
            if (!TryResolveSupportingSurfaceY(targetPos.x, targetPos.z, targetPos.y + 1.5f, out float freeSurfY) ||
                targetPos.y > freeSurfY + 1.25f)
            {
                eval.Mode = HorizontalSnapMode.BlockedUnsupportedAir;
                eval.CenterPos = targetPos;
                eval.YawDeg = manualYawDeg;
                eval.ClearBodyLengthM = realHeldLen;
                eval.RequiredTotalCutM = realHeldLen;
                return eval;
            }
            eval.Mode = HorizontalSnapMode.FreeGroundSill;
            eval.CenterPos = new Vector3(targetPos.x, freeSurfY + realDiam * 0.5f, targetPos.z);
            eval.YawDeg = manualYawDeg;
            eval.ClearBodyLengthM = realHeldLen;
            eval.RequiredTotalCutM = realHeldLen;
            eval.LeftoverLengthM = 0f;
            return eval;
        }

        private int QueryNearbyPiecesIntoScratch(float centerX, float centerZ, float radiusM, int[] dstScratch)
        {
            if (_pieceCount == 0) return 0;
            if (SpatialIndex.IndexedPieceCount > 0)
            {
                return SpatialIndex.QueryAabbXZ(
                    centerX - radiusM,
                    centerZ - radiusM,
                    centerX + radiusM,
                    centerZ + radiusM,
                    dstScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter);
            }

            float fallbackR = radiusM + 2.5f;
            float rSq = fallbackR * fallbackR;
            int outCount = 0;
            int maxOut = dstScratch.Length;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                float dx = _pieces[i].Position.X - centerX;
                float dz = _pieces[i].Position.Z - centerZ;
                if (dx * dx + dz * dz <= rSq)
                {
                    if (outCount < maxOut)
                    {
                        dstScratch[outCount++] = i;
                    }
                }
            }
            return outCount;
        }

        private bool TryFindInclinedSupportPair(
            Vector3 targetPos,
            float heldLenM,
            float diamM,
            out int supA,
            out int supB,
            out Vector3 endA,
            out Vector3 endB)
        {
            supA = -1;
            supB = -1;
            endA = Vector3.zero;
            endB = Vector3.zero;

            int nearCount = QueryNearbyPiecesIntoScratch(targetPos.x, targetPos.z, 9.5f, _inclinedNearbySpatialScratch);
            if (nearCount < 2) return false;

            // Tek O(M) on-eleme: once distSq <= 9.5^2 kontrol et, ardindan IsValidBeamOrTopWallLogSupport'u parca basina EN FAZLA 1 kez cagir!
            const float maxDistSq = 9.5f * 9.5f;
            int lowCount = 0;
            int highCount = 0;
            for (int q = 0; q < nearCount; q++)
            {
                int idx = _inclinedNearbySpatialScratch[q];
                if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0 || _pieces[idx].State != RigidTimberState.StaticAnchored)
                    continue;
                Vector3 pCand = ToUnityVec3(_pieces[idx].Position);
                if ((pCand - targetPos).sqrMagnitude > maxDistSq) continue;

                if (IsValidBeamOrTopWallLogSupport(idx, acceptRidgeBeam: false, _inclinedNearbySpatialScratch, nearCount))
                {
                    if (lowCount < _inclinedValidLowScratch.Length) _inclinedValidLowScratch[lowCount++] = idx;
                    if (highCount < _inclinedValidHighScratch.Length) _inclinedValidHighScratch[highCount++] = idx;
                }
                else if (_pieces[idx].Kind == RigidTimberPieceKind.RidgeBeam)
                {
                    if (highCount < _inclinedValidHighScratch.Length) _inclinedValidHighScratch[highCount++] = idx;
                }
            }

            if (lowCount == 0 || highCount == 0) return false;

            float bestScore = float.MaxValue;
            for (int li = 0; li < lowCount; li++)
            {
                int i = _inclinedValidLowScratch[li];
                Vector3 pLow = ToUnityVec3(_pieces[i].Position);
                Vector3 lowAxis = ToUnityQuat(_pieces[i].Rotation) * Vector3.up;
                lowAxis.y = 0f;
                if (lowAxis.sqrMagnitude < 1e-4f) continue;
                lowAxis.Normalize();

                for (int hj = 0; hj < highCount; hj++)
                {
                    int j = _inclinedValidHighScratch[hj];
                    if (i == j) continue;
                    Vector3 pHigh = ToUnityVec3(_pieces[j].Position);
                    float rise = pHigh.y - pLow.y;
                    if (rise < 0.35f || rise > 4.6f) continue;

                    Vector3 highAxis = ToUnityQuat(_pieces[j].Rotation) * Vector3.up;
                    highAxis.y = 0f;
                    if (highAxis.sqrMagnitude < 1e-4f) continue;
                    highAxis.Normalize();
                    if (Mathf.Abs(Vector3.Dot(lowAxis, highAxis)) < 0.88f) continue;

                    Vector3 pLowAligned = pLow + highAxis * Vector3.Dot(pHigh - pLow, highAxis);
                    float horizDist = Vector2.Distance(new Vector2(pLowAligned.x, pLowAligned.z), new Vector2(pHigh.x, pHigh.z));
                    if (horizDist < 0.9f || horizDist > 7.5f) continue;

                    float maxAlong = Mathf.Min(_pieces[i].LengthM, _pieces[j].LengthM) * 0.5f + 0.15f;
                    Vector3 mid = (pLowAligned + pHigh) * 0.5f;
                    float alongOffset = Mathf.Clamp(Vector3.Dot(targetPos - mid, highAxis), -maxAlong, maxAlong);
                    Vector3 seatLow = pLowAligned + highAxis * alongOffset + Vector3.up * (_pieces[i].DiameterM * 0.48f + diamM * 0.46f);
                    Vector3 seatHigh = pHigh + highAxis * alongOffset + Vector3.up * (_pieces[j].DiameterM * 0.48f + diamM * 0.46f);
                    float len3D = Vector3.Distance(seatLow, seatHigh);
                    if (len3D > heldLenM + 2.5f) continue;

                    Vector3 spanMid = (seatLow + seatHigh) * 0.5f;
                    float distToTarget = Vector3.Distance(spanMid, targetPos);
                    if (distToTarget > 2.65f) continue;

                    // Yakininda zaten ayni konumda mertek varsa ust uste bindirme (yalnizca yerel mekansal listede!)
                    bool dup = false;
                    for (int qk = 0; qk < nearCount; qk++)
                    {
                        int k = _inclinedNearbySpatialScratch[qk];
                        if ((uint)k >= (uint)_pieceCount || _pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored || _pieces[k].Kind != RigidTimberPieceKind.Rafter)
                            continue;
                        if (Vector3.Distance(ToUnityVec3(_pieces[k].Position), spanMid) <= 0.45f)
                        {
                            dup = true;
                            break;
                        }
                    }
                    if (dup) continue;

                    if (distToTarget < bestScore)
                    {
                        bestScore = distToTarget;
                        supA = i;
                        supB = j;
                        endA = seatLow;
                        endB = seatHigh;
                    }
                }
            }

            return supA >= 0 && supB >= 0;
        }

        public void ComputeSmartHorizontalLogPose(
            Vector3 targetPos,
            float manualYawDeg,
            float lengthM,
            float diameterM,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out Vector3 outCenterPos,
            out float outYawDeg,
            out int outSupportA,
            out int outSupportB,
            out int outUnderCourseIdx)
        {
            HorizontalPlacementEval ev = EvaluateSmartHorizontalPlacement(targetPos, manualYawDeg, lengthM, diameterM, worldChunks);
            outCenterPos = ev.CenterPos;
            outYawDeg = ev.YawDeg;
            outSupportA = ev.PostA;
            outSupportB = ev.PostB;
            outUnderCourseIdx = ev.UnderCourseIdx;
        }

        /// <summary>
        /// Faz M3 &amp; M4: Sifir ic ice gecmeli yatay yerlestirme + Swing-In takma animasyonu + artan kutuk boyunu dondurme!
        /// </summary>
        public bool TryPlaceSmartHorizontalTimber(
            Vector3 targetPos,
            float manualYawDeg,
            float heldLengthM,
            float diameterM,
            TimberWoodSpecies species,
            Material? sharedVoxelMat,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out float leftoverLengthM,
            out string feedback,
            byte logTenonEndMask = 3)
        {
            leftoverLengthM = 0f;
            HorizontalPlacementEval ev = EvaluateSmartHorizontalPlacement(targetPos, manualYawDeg, heldLengthM, diameterM, worldChunks, logTenonEndMask);

            if (ev.Mode == HorizontalSnapMode.BlockedMissingGroove)
            {
                feedback = "⚠️ Direklerin birbirine bakan iç yüzünde henüz OLUK YOK! Önce [2] Balta ([V] Kip 2/4) ile iki direğin iç yüzüne 2'şer kez vurup 3B Dikey Oluk açın (iç içe geçme yasak!).";
                return false;
            }
            if (ev.Mode == HorizontalSnapMode.BlockedTooShort)
            {
                feedback = $"⚠️ Elindeki kütük ({heldLengthM:F2}m) bu iki direk açıklığına ({ev.RequiredTotalCutM:F2}m) kısa geliyor! Daha uzun bir kütük getirin.";
                return false;
            }
            if (ev.Mode == HorizontalSnapMode.BlockedMissingTenonEnds)
            {
                int carvedCnt = (logTenonEndMask & 1) + ((logTenonEndMask >> 1) & 1);
                feedback = $"⛔ KÜTÜK UÇLARI YONTULMAMIŞ ({carvedCnt}/2)! İki ucu inceltilmeden oluğa sığmaz — önce yerdeki kütüğün iki ucuna [2] Balta ([V] Zıvana) ile vurup Zıvana Dili yont!";
                return false;
            }
            if (ev.Mode == HorizontalSnapMode.BlockedUnsupportedAir)
            {
                feedback = "❌ Kütük havada duramaz! Zemine veya iki direk/kiriş desteğine bakarak yerleştir.";
                return false;
            }

            float realDiam = Mathf.Clamp(diameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
            Quaternion qHoriz = ev.Mode == HorizontalSnapMode.InclinedRafter && (ev.EndPosB - ev.EndPosA).sqrMagnitude > 1e-4f
                ? Quaternion.FromToRotation(Vector3.up, (ev.EndPosB - ev.EndPosA).normalized)
                : Quaternion.Euler(0f, ev.YawDeg, 0f) * Quaternion.Euler(0f, 0f, 90f);

            int snapIsland = -1;
            if (ev.PostA >= 0) snapIsland = _pieces[ev.PostA].IslandId;
            else if (ev.UnderCourseIdx >= 0) snapIsland = _pieces[ev.UnderCourseIdx].IslandId;
            else if (ev.SaddleSupportA >= 0) snapIsland = _pieces[ev.SaddleSupportA].IslandId;
            int islandId = snapIsland > 0 ? snapIsland : _nextIslandId++;

            RigidTimberPieceKind pieceKind = ev.Mode switch
            {
                HorizontalSnapMode.SideMortiseMainGirder or HorizontalSnapMode.TopSaddleBeam => RigidTimberPieceKind.Beam,
                HorizontalSnapMode.InclinedRafter => RigidTimberPieceKind.Rafter,
                _ => RigidTimberPieceKind.Log
            };
            byte matId = WoodSpeciesPhysicsLut.ToMaterialId(species);

            int idx;
            if (ev.Mode == HorizontalSnapMode.GableBevelLog)
            {
                idx = AddBeveledGableLogPieceInternal(
                    species,
                    in ev,
                    realDiam,
                    islandId,
                    MaterialIdCatalog.ChinkedLogBlock,
                    sharedVoxelMat);
                if (ev.PostA >= 0) AddBondInternal(ev.PostA, idx, TimberJoineryKind.GroovedChannel, realDiam, ToSysVec3(ev.CenterPos));
                if (ev.PostB >= 0) AddBondInternal(ev.PostB, idx, TimberJoineryKind.GroovedChannel, realDiam, ToSysVec3(ev.CenterPos));
                if (ev.UnderCourseIdx >= 0) AddBondInternal(ev.UnderCourseIdx, idx, TimberJoineryKind.GroovedChannel, realDiam, ToSysVec3(ev.CenterPos));
                StartSwingInVisualAnimation(idx, ev.CenterPos, ToUnityQuat(_pieces[idx].Rotation));
            }
            else
            {
                idx = AddCylinderPieceInternal(
                    pieceKind,
                    species,
                    ev.ClearBodyLengthM,
                    realDiam,
                    ToSysVec3(ev.CenterPos),
                    ToSysQuat(qHoriz),
                    islandId,
                    matId,
                    sharedVoxelMat);
            }

            if (ev.Mode is HorizontalSnapMode.GroovedPostInfill or HorizontalSnapMode.SideMortiseMainGirder)
            {
                _carpentryProfiles[idx].TenonEndMask = 3; // Her iki ucta 3B zivana dili oluk/yuva icine girer!
                RebuildPieceMeshVisual(idx);

                TimberJoineryKind jKind = ev.Mode == HorizontalSnapMode.SideMortiseMainGirder
                    ? TimberJoineryKind.SideMortisePegged
                    : TimberJoineryKind.GroovedChannel;

                Vector3 pA = ToUnityVec3(_pieces[ev.PostA].Position);
                Vector3 pB = ToUnityVec3(_pieces[ev.PostB].Position);
                AddBondInternal(ev.PostA, idx, jKind, realDiam, ToSysVec3(new Vector3(pA.x, ev.CenterPos.y, pA.z)));
                AddBondInternal(ev.PostB, idx, jKind, realDiam, ToSysVec3(new Vector3(pB.x, ev.CenterPos.y, pB.z)));
                if (ev.UnderCourseIdx >= 0)
                {
                    AddBondInternal(ev.UnderCourseIdx, idx, TimberJoineryKind.GroovedChannel, realDiam, ToSysVec3(ev.CenterPos));
                }

                // 0.38 sn Derin-Sig Oluk (Swing-In) takma animasyonu: sol ucu derin oluga girip sag ucu cevirerek yerine oturur!
                StartSwingInVisualAnimation(idx, ev.CenterPos, qHoriz);
            }
            else if (ev.Mode == HorizontalSnapMode.TopSaddleBeam)
            {
                AddBondInternal(ev.PostA, idx, TimberJoineryKind.SaddleNotch, realDiam, ToSysVec3(ev.EndPosA));
                AddBondInternal(ev.PostB, idx, TimberJoineryKind.SaddleNotch, realDiam, ToSysVec3(ev.EndPosB));
                StartSwingInVisualAnimation(idx, ev.CenterPos, qHoriz);
            }
            else if (ev.Mode == HorizontalSnapMode.InclinedRafter)
            {
                int aIdx = ev.PostA >= 0 ? ev.PostA : ev.SaddleSupportA;
                int bIdx = ev.PostB >= 0 ? ev.PostB : ev.SaddleSupportB;
                if (aIdx >= 0) AddBondInternal(aIdx, idx, TimberJoineryKind.Pegged, realDiam, ToSysVec3(ev.EndPosA));
                if (bIdx >= 0) AddBondInternal(bIdx, idx, TimberJoineryKind.Pegged, realDiam, ToSysVec3(ev.EndPosB));
                AttachRafterJoineryHardwareVisual(idx, ev.EndPosA, ev.EndPosB, collarJointWorldPt: null, sharedVoxelMat);
                StartSwingInVisualAnimation(idx, ev.CenterPos, qHoriz);
            }
            else if (ev.Mode == HorizontalSnapMode.SaddleNotchCrossStack)
            {
                if (ev.SaddleSupportA >= 0)
                    AddBondInternal(ev.SaddleSupportA, idx, TimberJoineryKind.SaddleNotch, realDiam, ToSysVec3(ev.CenterPos));
                if (ev.SaddleSupportB >= 0)
                    AddBondInternal(ev.SaddleSupportB, idx, TimberJoineryKind.SaddleNotch, realDiam, ToSysVec3(ev.CenterPos));
                StartSwingInVisualAnimation(idx, ev.CenterPos, qHoriz);
            }
            else if (ev.Mode == HorizontalSnapMode.FreeGroundSill)
            {
                // Dogrudan saglam zemine oturan taban kutugu (altindaki toprak kazilirsa Ground Watchdog dusurur!)
                _pieces[idx].Flags |= 2;
            }

            _pieceSeamAirLeakPenalty[idx] = ev.CourseSeamAirLeakPenalty;
            _pieceRealWidthM[idx] = realDiam;
            _pieceRealThicknessM[idx] = realDiam;

            // Faz U1 (DOK1 U1-1): Kalin-ince-kalin istifte ince zayif kutuk (orn. Sogut) agir Mese yuku altinda gercekten ezilip kirilir!
            string stackedWarningNote = string.Empty;
            if (ev.UnderCourseIdx >= 0 && (uint)ev.UnderCourseIdx < (uint)_pieceCount && _pieceRemoved[ev.UnderCourseIdx] == 0)
            {
                float underDiamM = Mathf.Clamp(_pieces[ev.UnderCourseIdx].DiameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
                float placedLoadKg = _pieces[idx].MassKg * MathF.Max(1.0f, ev.CourseNumber * 0.65f);
                bool groovedSup = ev.Mode == HorizontalSnapMode.GroovedPostInfill;
                StackedLogCourseEvaluation liveCourseEval = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                    middleSpecies: _pieces[ev.UnderCourseIdx].Species,
                    middleDiameterM: underDiamM,
                    lowerDiameterM: underDiamM,
                    upperDiameterM: realDiam,
                    lowerCenterY: _pieces[ev.UnderCourseIdx].Position.Y,
                    wallOrSpanLengthM: ev.ClearBodyLengthM,
                    overheadTotalLoadKg: placedLoadKg,
                    isGroovedPostSupported: groovedSup,
                    isUnsupportedLintelSpan: ev.Mode == HorizontalSnapMode.SideMortiseMainGirder,
                    postDiameterM: ev.PostA >= 0 ? _pieces[ev.PostA].DiameterM : 0.36f,
                    moisture01: _pieceMoisture01[ev.UnderCourseIdx],
                    decay01: _pieceDecay01[ev.UnderCourseIdx],
                    hasExtraChinking: _carpentryProfiles[ev.UnderCourseIdx].ChinkedSeamMask != 0);

                _pieceSeamAirLeakPenalty[idx] = MathF.Max(_pieceSeamAirLeakPenalty[idx], liveCourseEval.SeamAirLeakPenalty);

                if (liveCourseEval.SafetyState == StackedLogSafetyState.CrushingOrBendingFailure)
                {
                    int crushedIdx = ev.UnderCourseIdx;
                    uint crushedPid = _pieces[crushedIdx].PieceId;
                    _pieces[crushedIdx].Damage01 = 1.0f;
                    TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), crushedPid);
                    _pieces[crushedIdx].State = RigidTimberState.DynamicActive;
                    _pieces[crushedIdx].InvMass = 1f / MathF.Max(1f, _pieces[crushedIdx].MassKg);
                    RegisterActiveDynamicPiece(crushedIdx);
                    SyncPieceVisualLifecycle(crushedIdx, sharedVoxelMat);
                    OnSupportPieceBrokenOrRemoved?.Invoke(crushedIdx, crushedPid);
                    InteriorControllerRef?.NotifySupportPieceBroken(crushedIdx);
                    stackedWarningNote = $" | 💥 İNCE ALTTAKİ {WoodSpeciesPhysicsLut.GetTurkishName(_pieces[crushedIdx].Species)} (Ø{underDiamM * 100f:0}cm) AĞIR YÜK ALTINDA EZİLİP KIRILDI (Gerilme %{liveCourseEval.StressRatio * 100f:0})!";
                }
                else if (liveCourseEval.SafetyState == StackedLogSafetyState.YellowWarning)
                {
                    stackedWarningNote = liveCourseEval.HasPostGrooveWeakeningWarning
                        ? $" | ⚠️ SARI UYARI: Kütük direk oluğunu zorluyor (Gerilme %{liveCourseEval.StressRatio * 100f:0})!"
                        : $" | ⚠️ SARI UYARI: Kalın–ince çap farkı dayanımı düşürüyor (Gerilme %{liveCourseEval.StressRatio * 100f:0})!";
                }
                if (_pieceSeamAirLeakPenalty[idx] > 0.01f)
                {
                    stackedWarningNote += " (|ΔD|>8cm: Ekstra kil/yosun derz dolgusu gerekir!)";
                }
            }

            MarkIslandDirty(_pieces[idx].IslandId);
            ReevaluateStaticEquilibrium(worldChunks);

            leftoverLengthM = ev.LeftoverLengthM;
            string leftoverNote = leftoverLengthM >= TimberLogHarvestCatalog.MinSplitSegmentLengthM
                ? $" | Artan {leftoverLengthM:F2}m sağlam kütük yanına yere bırakıldı!"
                : string.Empty;

            feedback = (ev.Mode switch
            {
                HorizontalSnapMode.GableBevelLog =>
                    $"🪵 Açılı Kalkan Kütüğü #{ev.CourseNumber} ({ev.ClearBodyLengthM:F2}m, 30° Çatı Eğimine Sıfır Kesim) kalkan üçgenine kilitlendi!{leftoverNote}",
                HorizontalSnapMode.TopSaddleBeam =>
                    $"🪵 Tepe Kirişi ({ev.ClearBodyLengthM:F2}m) direk tepesindeki U-Beşiğine zıvanasız kilitlendi!{leftoverNote}",
                HorizontalSnapMode.InclinedRafter =>
                    $"🪵 Eğimli Mertek ({ev.ClearBodyLengthM:F2}m, {Mathf.Abs(ev.PitchDeg):0}°) Kuşağzı Geçme + Ahşap Kavela Pimi & Bitki Lifi Halat Sargısıyla kirişe bağlandı!{leftoverNote}",
                HorizontalSnapMode.SideMortiseMainGirder =>
                    $"🏗️ Ana Kat Kirişi ({ev.ClearBodyLengthM:F2}m) yan zıvana yuvalarına SIFIR İÇ İÇE GEÇMEYLE oturdu!{leftoverNote}",
                HorizontalSnapMode.GroovedPostInfill =>
                    $"🪵 {ev.CourseNumber}. Sıra Duvar Kütüğü ({ev.ClearBodyLengthM:F2}m, Ø{realDiam * 100f:0}cm {WoodSpeciesPhysicsLut.GetTurkishName(species)}) oluklara Swing-In ile kilitlendi!{leftoverNote}",
                HorizontalSnapMode.SaddleNotchCrossStack =>
                    $"🪵 Çapraz Yığma Kütük ({ev.ClearBodyLengthM:F2}m, Ø{realDiam * 100f:0}cm) 3B Eyer Kertiklerine tam oturdu!{leftoverNote}",
                _ => $"🪵 Taban Kütüğü ({ev.ClearBodyLengthM:F2}m, Ø{realDiam * 100f:0}cm {WoodSpeciesPhysicsLut.GetTurkishName(species)}) yatırıldı!"
            }) + stackedWarningNote;
            return true;
        }

        public bool PlaceHorizontalLogOrBeam(
            Vector3 targetPos,
            float yawDeg,
            float lengthM,
            float diameterM,
            TimberWoodSpecies species,
            Material? sharedVoxelMat,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback)
        {
            if (TryPlaceSmartHorizontalTimber(targetPos, yawDeg, lengthM, diameterM, species, sharedVoxelMat, worldChunks, out _, out feedback))
                return true;

            // Rampa vb. otomatik teslimatta oluk henuz acilmamissa serbest yatay kiris olarak ust kata birakir
            float realLen = Mathf.Clamp(lengthM, 1.0f, 22.0f);
            float realDiam = Mathf.Clamp(diameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
            Quaternion qHoriz = Quaternion.Euler(0f, yawDeg, 0f) * Quaternion.Euler(0f, 0f, 90f);
            int fallbackIdx = AddCylinderPieceInternal(RigidTimberPieceKind.Log, species, realLen, realDiam, ToSysVec3(targetPos), ToSysQuat(qHoriz), _nextIslandId++, WoodSpeciesPhysicsLut.ToMaterialId(species), sharedVoxelMat);
            SyncPieceAnchoredNotification(fallbackIdx);
            feedback = $"🪵 Kütük ({realLen:F1}m) bırakıldı.";
            return true;
        }

        private void StartSwingInVisualAnimation(int pieceIdx, Vector3 finalPos, Quaternion finalRot)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return;
            Vector3 axis = finalRot * Vector3.up;
            Vector3 side = Vector3.Cross(Vector3.up, axis).normalized;
            Vector3 startPos = finalPos - axis * 0.10f + side * 0.28f + Vector3.up * 0.26f;
            Quaternion startRot = Quaternion.Euler(0f, 11f, 0f) * finalRot;

            for (int i = 0; i < _swingInAnims.Length; i++)
            {
                if (!_swingInAnims[i].Active || _swingInAnims[i].PieceIndex == pieceIdx)
                {
                    _swingInAnims[i] = new SwingInVisualAnim
                    {
                        Active = true,
                        PieceIndex = pieceIdx,
                        StartPos = startPos,
                        EndPos = finalPos,
                        StartRot = startRot,
                        EndRot = finalRot,
                        Elapsed = 0f,
                        Duration = 0.36f
                    };
                    SyncPieceVisualLifecycle(pieceIdx, _lastSharedVoxelMat);
                    if (_pieceVisuals[pieceIdx] != null)
                    {
                        _pieceVisuals[pieceIdx]!.transform.position = startPos;
                        _pieceVisuals[pieceIdx]!.transform.rotation = startRot;
                    }
                    return;
                }
            }
        }

        /// <summary>
        /// Kazilmis cukurun icine dikili direklerde cevre cimen dudagini (rim) bulur; cukur dibini baz alip yanlis yukseklik olcmeyi onler!
        /// </summary>
        public float SampleSurroundingRimSurfaceY(float wx, float wz, float refY)
        {
            float cY = ResolveSupportingSurfaceY(wx, wz, refY);
            float e1 = ResolveSupportingSurfaceY(wx + 1.65f, wz, refY);
            float w1 = ResolveSupportingSurfaceY(wx - 1.65f, wz, refY);
            float n1 = ResolveSupportingSurfaceY(wx, wz + 1.65f, refY);
            float s1 = ResolveSupportingSurfaceY(wx, wz - 1.65f, refY);
            float e2 = ResolveSupportingSurfaceY(wx + 2.55f, wz, refY);
            float w2 = ResolveSupportingSurfaceY(wx - 2.55f, wz, refY);
            float n2 = ResolveSupportingSurfaceY(wx, wz + 2.55f, refY);
            float s2 = ResolveSupportingSurfaceY(wx, wz - 2.55f, refY);
            float innerMax = Mathf.Max(Mathf.Max(e1, w1), Mathf.Max(n1, s1));
            float outerMax = Mathf.Max(Mathf.Max(e2, w2), Mathf.Max(n2, s2));
            return Mathf.Max(cY, Mathf.Max(innerMax, outerMax));
        }

        public float SampleMaxSurfaceAlongSpan(Vector2 startXZ, Vector2 endXZ, float refY)
        {
            // 5 nokta orneklemesi (0%, 25%, 50%, 75%, 100%): 23 raycast yerine 5 ornek!
            float maxY = float.MinValue;
            for (int s = 0; s < 5; s++)
            {
                float t = s * 0.25f;
                Vector2 pt = Vector2.Lerp(startXZ, endXZ, t);
                float h = ResolveSupportingSurfaceY(pt.x, pt.y, refY);
                if (h > maxY) maxY = h;
            }
            return maxY;
        }

        /// <summary>
        /// Faz M4 &amp; M5: Verilen (wx, wz) noktasinda hem voksel zemini hem de yurunebilir RigidTimber kat dosemelerini (Plank) ornekler!
        /// </summary>
        public float ResolveSupportingSurfaceY(float wx, float wz, float refY)
        {
            TryResolveSupportingSurfaceY(wx, wz, refY, out float bestY);
            return bestY;
        }

        public bool TryResolveSupportingSurfaceY(float wx, float wz, float refY, out float bestY)
        {
            bool found = false;
            bestY = float.MinValue;
            if (Stage1LogArchCartController.TryRaycastRenderedTerrainY(wx, wz, refY, out float meshY))
            {
                bestY = meshY;
                found = true;
            }
            else if (_soilSampler.TrySampleGroundSurfaceY(wx, wz, refY + 3.5f, out float gy, out _))
            {
                bestY = gy;
                found = true;
            }
            if (TrySampleSupportingFloorTopY(wx, wz, refY + 1.2f, out float plankTopY) && (!found || plankTopY > bestY))
            {
                bestY = plankTopY;
                found = true;
            }
            if (!found) bestY = refY;
            return found;
        }

        public bool TrySampleSupportingFloorTopY(float wx, float wz, float maxAllowedY, out float topY)
            => TrySampleSupportingFloorTopYCore(wx, wz, 0f, maxAllowedY, filterByPlayerFoot: false, includeWalkableLogs: false, out topY);

        public bool TrySampleSupportingFloorTopY(
            float wx,
            float wz,
            float playerFootY,
            float maxAllowedY,
            out float topY,
            bool includeWalkableLogs = true)
            => TrySampleSupportingFloorTopYCore(wx, wz, playerFootY, maxAllowedY, filterByPlayerFoot: true, includeWalkableLogs: includeWalkableLogs, out topY);

        private bool TrySampleSupportingFloorTopYCore(
            float wx,
            float wz,
            float playerFootY,
            float maxAllowedY,
            bool filterByPlayerFoot,
            bool includeWalkableLogs,
            out float topY)
        {
            topY = float.MinValue;
            bool found = false;
            if (_pieceCount == 0) return false;

            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            int candCount = useSpatial
                ? SpatialIndex.QueryAabbXZ(
                    wx - 0.55f,
                    wz - 0.55f,
                    wx + 0.55f,
                    wz + 0.55f,
                    _spatialQueryIndicesScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter)
                : _pieceCount;

            float effectiveMaxY = filterByPlayerFoot ? Mathf.Min(maxAllowedY, playerFootY + 0.52f) : maxAllowedY;
            float effectiveMinY = filterByPlayerFoot ? (playerFootY - 0.65f) : float.NegativeInfinity;

            for (int q = 0; q < candCount; q++)
            {
                int i = useSpatial ? _spatialQueryIndicesScratch[q] : q;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;

                RigidTimberState pState = _pieces[i].State;
                if (includeWalkableLogs)
                {
                    if (pState == RigidTimberState.DynamicActive || pState == RigidTimberState.PendingFastening) continue;
                }
                else
                {
                    if (pState != RigidTimberState.StaticAnchored) continue;
                }

                RigidTimberPieceKind kind = _pieces[i].Kind;
                Vector3 c = ToUnityVec3(_pieces[i].Position);
                Quaternion rot = ToUnityQuat(_pieces[i].Rotation);
                Vector3 half = _pieceHalfExtents[i];
                Vector3 worldUp = rot * Vector3.up;

                if (kind == RigidTimberPieceKind.Plank ||
                    ((kind == RigidTimberPieceKind.ConcreteElement || kind == RigidTimberPieceKind.SteelDeck) && half.y <= 0.45f))
                {
                    if (pState != RigidTimberState.StaticAnchored) continue;
                    if (Mathf.Abs(worldUp.y) < 0.72f) continue;

                    float upSign = worldUp.y >= 0f ? 1f : -1f;
                    Vector3 topNormal = worldUp * upSign;
                    Vector3 topCenter = c + topNormal * half.y;
                    float candidateTop = topCenter.y - (topNormal.x * (wx - topCenter.x) + topNormal.z * (wz - topCenter.z)) / topNormal.y;
                    if (candidateTop > effectiveMaxY || candidateTop < effectiveMinY) continue;

                    Quaternion inv = Quaternion.Inverse(rot);
                    Vector3 loc = inv * new Vector3(wx - c.x, candidateTop - c.y, wz - c.z);
                    if (Mathf.Abs(loc.x) <= half.x + 0.08f && Mathf.Abs(loc.z) <= half.z + 0.08f)
                    {
                        if (candidateTop > topY)
                        {
                            topY = candidateTop;
                            found = true;
                        }
                    }
                }
                else if (kind == RigidTimberPieceKind.RoofSheathing)
                {
                    if (!filterByPlayerFoot || pState != RigidTimberState.StaticAnchored) continue;
                    if (playerFootY < c.y - 0.20f || Mathf.Abs(worldUp.y) < 0.35f) continue;

                    float upSign = worldUp.y >= 0f ? 1f : -1f;
                    Vector3 topNormal = worldUp * upSign;
                    Vector3 topCenter = c + topNormal * half.y;
                    float candidateTop = topCenter.y - (topNormal.x * (wx - topCenter.x) + topNormal.z * (wz - topCenter.z)) / topNormal.y;
                    if (candidateTop > effectiveMaxY || candidateTop < effectiveMinY) continue;

                    Quaternion inv = Quaternion.Inverse(rot);
                    Vector3 loc = inv * new Vector3(wx - c.x, candidateTop - c.y, wz - c.z);
                    if (Mathf.Abs(loc.x) <= half.x + 0.08f && Mathf.Abs(loc.z) <= half.z + 0.08f)
                    {
                        if (candidateTop > topY)
                        {
                            topY = candidateTop;
                            found = true;
                        }
                    }
                }
                else if (includeWalkableLogs && (kind == RigidTimberPieceKind.Log || kind == RigidTimberPieceKind.Beam))
                {
                    if (_pieceGeometryShapeKind[i] == 0)
                    {
                        if (Mathf.Abs(worldUp.y) >= 0.35f) continue;
                        Vector3 axis = worldUp.sqrMagnitude > 1e-6f ? worldUp.normalized : Vector3.forward;
                        Vector3 p0 = c - axis * half.y;
                        Vector3 p1 = c + axis * half.y;
                        float segDx = p1.x - p0.x;
                        float segDz = p1.z - p0.z;
                        float segLenSq = segDx * segDx + segDz * segDz;
                        float t = segLenSq > 1e-6f
                            ? Mathf.Clamp01(((wx - p0.x) * segDx + (wz - p0.z) * segDz) / segLenSq)
                            : 0.5f;
                        Vector3 closest = Vector3.Lerp(p0, p1, t);
                        float dxzSq = (wx - closest.x) * (wx - closest.x) + (wz - closest.z) * (wz - closest.z);
                        float walkRadius = half.x + 0.14f;
                        if (dxzSq <= walkRadius * walkRadius)
                        {
                            float candidateTop = closest.y + half.x;
                            if (candidateTop <= effectiveMaxY && candidateTop >= effectiveMinY && candidateTop > topY)
                            {
                                topY = candidateTop;
                                found = true;
                            }
                        }
                    }
                    else if (kind == RigidTimberPieceKind.Beam && (_interiorRoleFlags[i] & 8) == 0 && Mathf.Abs(worldUp.y) >= 0.72f)
                    {
                        float upSign = worldUp.y >= 0f ? 1f : -1f;
                        Vector3 topNormal = worldUp * upSign;
                        Vector3 topCenter = c + topNormal * half.y;
                        float candidateTop = topCenter.y - (topNormal.x * (wx - topCenter.x) + topNormal.z * (wz - topCenter.z)) / topNormal.y;
                        if (candidateTop > effectiveMaxY || candidateTop < effectiveMinY) continue;

                        Quaternion inv = Quaternion.Inverse(rot);
                        Vector3 loc = inv * new Vector3(wx - c.x, candidateTop - c.y, wz - c.z);
                        if (Mathf.Abs(loc.x) <= half.x + 0.08f && Mathf.Abs(loc.z) <= half.z + 0.08f && candidateTop > topY)
                        {
                            topY = candidateTop;
                            found = true;
                        }
                    }
                }
            }
            return found;
        }

        /// <summary>
        /// Faz M4: Elde TimberPlank (Kalas) varken iki kiris arasina Kat Dosemesi (mode=0), Kat Merdiveni (mode=1) veya Cati Mertegi+Kaplamasi (mode=2) kurar!
        /// </summary>
        /// <summary>
        /// Kat doseme ve egimli cati panellerinin hem gercek Ana Kirislere (Beam/TieBeam/RidgeBeam) hem de
        /// normal olukla duvarin EN UST SIRASINA oturtulmus tepe asik kutuklerine kilitlenmesini saglar.
        /// </summary>
        private bool IsValidBeamOrTopWallLogSupport(
            int idx,
            bool acceptRidgeBeam,
            int[]? localCandidates = null,
            int localCandidateCount = 0)
        {
            if (idx < 0 || idx >= _pieceCount || _pieceRemoved[idx] != 0 || _pieces[idx].State != RigidTimberState.StaticAnchored)
                return false;

            RigidTimberPieceKind kind = _pieces[idx].Kind;
            if (kind == RigidTimberPieceKind.Beam || kind == RigidTimberPieceKind.TieBeam) return true;
            if (acceptRidgeBeam && kind == RigidTimberPieceKind.RidgeBeam) return true;
            if (kind == RigidTimberPieceKind.Rafter && _pieceHalfExtents[idx].x <= 0.35f) return true; // Egimli mertek kutugu (box cati paneli degil!)
            if (kind != RigidTimberPieceKind.Log) return false;

            // Dikey post degil, yatay duvar/tepe kutugu olmali
            Vector3 axis = ToUnityQuat(_pieces[idx].Rotation) * Vector3.up;
            if (Mathf.Abs(axis.y) >= 0.35f) return false;
            Vector3 pos = ToUnityVec3(_pieces[idx].Position);

            int[] candArr;
            int candCount;
            if (localCandidates != null)
            {
                candArr = localCandidates;
                candCount = localCandidateCount;
            }
            else
            {
                float qRadius = Mathf.Max(4.0f, _pieces[idx].LengthM * 0.5f + 1.0f);
                candCount = QueryNearbyPiecesIntoScratch(pos.x, pos.z, qRadius, _plankAuxSpatialScratch);
                candArr = _plankAuxSpatialScratch;
            }

            // Ayni duvar duzleminde uzerinde daha yuksek baska bir yatay kutuk/kiris varsa EN UST sira degildir;
            // ayni tek yerel geciste destekleyici yakindaki Post/alt kutuk zemin kotunu PhysX raycast'siz topla!
            float postReach = _pieces[idx].LengthM * 0.5f + 0.95f;
            float postReachSq = postReach * postReach;
            float lowestSupportGroundY = float.MaxValue;
            bool foundSupport = false;

            for (int q = 0; q < candCount; q++)
            {
                int k = candArr[q];
                if (k == idx || (uint)k >= (uint)_pieceCount || _pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored) continue;
                RigidTimberPieceKind kKind = _pieces[k].Kind;
                Vector3 pk = ToUnityVec3(_pieces[k].Position);
                float dx = pk.x - pos.x;
                float dz = pk.z - pos.z;
                float distSqXZ = dx * dx + dz * dz;

                if (kKind is RigidTimberPieceKind.Log or RigidTimberPieceKind.Beam or RigidTimberPieceKind.TieBeam)
                {
                    if (distSqXZ <= 0.55f * 0.55f)
                    {
                        if (pk.y > pos.y + 0.18f)
                            return false;
                        if (pk.y < pos.y - 0.15f)
                        {
                            float underBotY = pk.y - _pieces[k].DiameterM * 0.5f;
                            if (underBotY < lowestSupportGroundY)
                            {
                                lowestSupportGroundY = underBotY;
                                foundSupport = true;
                            }
                        }
                    }
                }
                else if (kKind == RigidTimberPieceKind.Post && distSqXZ <= postReachSq)
                {
                    float embed = _soilProfiles[k].EmbedDepthM > 0.05f ? Mathf.Clamp(_soilProfiles[k].EmbedDepthM, 0.05f, 1.35f) : 0.65f;
                    float postGroundY = pk.y - _pieces[k].LengthM * 0.5f + embed;
                    if (postGroundY < lowestSupportGroundY)
                    {
                        lowestSupportGroundY = postGroundY;
                        foundSupport = true;
                    }
                }
            }

            // 0 PhysX raycast, 0 GC: voksel sutun/doseme ve yakindaki destek direklerinden yukseklik dogrulamasi
            float supportGroundY = foundSupport ? lowestSupportGroundY : float.MinValue;
            if (_soilSampler.TrySampleGroundSurfaceY(pos.x, pos.z, pos.y + 1.5f, out float voxelGroundY, out _))
            {
                supportGroundY = foundSupport ? Mathf.Min(supportGroundY, voxelGroundY) : voxelGroundY;
            }
            if (TrySampleSupportingFloorTopY(pos.x, pos.z, pos.y - 0.05f, out float plankTopY) && plankTopY > supportGroundY)
            {
                supportGroundY = plankTopY;
            }
            if (supportGroundY <= float.MinValue * 0.5f)
            {
                return pos.y >= 1.65f;
            }

            float minElevationM = foundSupport ? 0.85f : 1.65f;
            return (pos.y - supportGroundY) >= minElevationM;
        }

        public bool HasHalfStairStringerNear(Vector3 targetPos, float maxDist = 2.4f)
        {
            float maxSq = maxDist * maxDist;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored || (_interiorRoleFlags[i] & 8) == 0) continue;
                if ((ToUnityVec3(_pieces[i].Position) - targetPos).sqrMagnitude <= maxSq) return true;
            }
            return false;
        }


        public bool TryEvaluateAndPlacePlankCarpentry(
            int mode, // 0=Yuzeye & Kenara Hizala, 1=StairFlight, 2=Yuzeyde 90° Cevir, 3=Serbest Aci / Rampa
            Vector3 targetPos,
            float manualYawDeg,
            bool executePlace,
            Material? sharedVoxelMat,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out Vector3 previewPos,
            out Quaternion previewRot,
            out Vector3 previewSize,
            out string statusHint,
            bool isThatchRoof = false,
            float manualTiltDeg = 0f,
            float availablePlankLengthM = CanonicalCarpentrySpec.CanonicalPlankLengthM,
            Vector3 rayOrigin = default,
            Vector3 rayDir = default,
            int directHitPieceIdx = -1,
            bool ctrlSnapHeld = false,
            bool unfastenedOnly = true,
            FastenerAvailabilityFlags availFasteners = FastenerAvailabilityFlags.All,
            HandToolAvailabilityFlags availTools = HandToolAvailabilityFlags.Hammer | HandToolAvailabilityFlags.Trowel | HandToolAvailabilityFlags.Axe | HandToolAvailabilityFlags.Chisel,
            bool isCreativeMode = false,
            bool freezePhysics = false,
            FastenerKind preferredFastener = FastenerKind.None,
            float axialOffsetFraction = 0f,
            float lateralOffsetFraction = 0f,
            SupportContactPoint[]? manualPins = null,
            int manualPinCount = 0)
        {
            _soilSampler.WorldChunks = worldChunks;
            LastConsumedPlankSpanLengthM = 0f;

            if (mode != 1)
            {
                return EvaluateAndExecuteUniversalPlankCarpentry(
                    mode,
                    targetPos,
                    manualYawDeg,
                    executePlace,
                    sharedVoxelMat,
                    worldChunks,
                    out previewPos,
                    out previewRot,
                    out previewSize,
                    out statusHint,
                    isThatchRoof,
                    manualTiltDeg,
                    availablePlankLengthM,
                    rayOrigin,
                    rayDir,
                    directHitPieceIdx,
                    ctrlSnapHeld,
                    unfastenedOnly,
                    availFasteners,
                    availTools,
                    isCreativeMode,
                    freezePhysics,
                    preferredFastener,
                    axialOffsetFraction,
                    lateralOffsetFraction,
                    manualPins,
                    manualPinCount);
            }

            float boardWidth = isThatchRoof ? 0.65f : CanonicalCarpentrySpec.PlankWidthM;
            float boardThick = isThatchRoof ? 0.09f : CanonicalCarpentrySpec.PlankThicknessM;
            float boardLen = isThatchRoof
                ? 1.75f
                : Mathf.Clamp(availablePlankLengthM > 0.10f ? availablePlankLengthM : CanonicalCarpentrySpec.CanonicalPlankLengthM, 0.90f, 3.60f);

            previewPos = targetPos;
            previewRot = Quaternion.Euler(0f, manualYawDeg, 0f);
            previewSize = new Vector3(boardWidth, boardThick, boardLen);
            statusHint = string.Empty;

            if (mode == 1)
            {
                // 0) YARIM MERDIVEN BASAMAK TAMAMLAMA (Asamali Insa — 2. Asama: yan kirisler uzerine basamaklari cak!)
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored || (_interiorRoleFlags[i] & 8) == 0) continue;
                    Vector3 sp = ToUnityVec3(_pieces[i].Position);
                    if (Vector3.Distance(sp, targetPos) <= 2.4f)
                    {
                        previewPos = sp;
                        previewRot = ToUnityQuat(_pieces[i].Rotation);
                        previewSize = _pieceHalfExtents[i] * 2f;
                        statusHint = "🪜 YARIM MERDİVEN KİRİŞLERİ — Basamakları çakıp merdiveni tamamla | [Sol Tık] Tamamla";
                        if (executePlace)
                        {
                            _interiorRoleFlags[i] &= unchecked((byte)~8);
                            int isl = _pieces[i].IslandId;
                            Quaternion flatRot = Quaternion.Euler(0f, previewRot.eulerAngles.y, 0f);
                            float halfStoryRise = 3.0f;
                            const int halfSteps = 13;
                            const float halfStepRunZ = 0.29f;
                            float halfTotalRun = (halfSteps - 1) * halfStepRunZ;
                            Vector3 halfBaseStart = sp - (previewRot * Vector3.forward) * (halfTotalRun * 0.5f) - Vector3.up * (halfStoryRise * 0.5f);
                            float halfRiser = halfStoryRise / halfSteps;
                            int prevStepIdx = -1;
                            for (int s = 0; s < halfSteps; s++)
                            {
                                float topStepY = halfBaseStart.y + (s + 1) * halfRiser;
                                Vector3 stP = new Vector3(halfBaseStart.x, topStepY - 0.09f, halfBaseStart.z) + (flatRot * new Vector3(0f, 0f, s * halfStepRunZ));
                                int stIdx = AddBoxPieceInternal(RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, new Vector3(1.50f, 0.18f, 0.36f), ToSysVec3(stP), ToSysQuat(flatRot), isl, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                                if (s == 0) _pieces[stIdx].Flags |= 2;
                                AddBondInternal(i, stIdx, TimberJoineryKind.Pegged, 0.24f, ToSysVec3(stP));
                                if (prevStepIdx >= 0) AddBondInternal(prevStepIdx, stIdx, TimberJoineryKind.Pegged, 0.24f, ToSysVec3(stP));
                                prevStepIdx = stIdx;
                            }
                            MarkIslandDirty(isl);
                            ReevaluateStaticEquilibrium(worldChunks);
                            statusHint = "🪜 Merdiven basamakları tamamlandı! Artık üst kata yürüyebilirsiniz.";
                        }
                        return true;
                    }
                }

                // Kat Merdiveni (13 basamakli, <= 0.24m alcak rihtli puruzsuz yurunebilir merdiven — kiris olmadan da zemine basarak ayakta kalir!)
                float baseY = ResolveSupportingSurfaceY(targetPos.x, targetPos.z, targetPos.y + 0.5f);
                float storyRise = 2.72f;
                int nearBeam = -1;
                float bestBDist = 5.2f;
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                    if (_pieces[i].Kind is not (RigidTimberPieceKind.Beam or RigidTimberPieceKind.Plank)) continue;
                    Vector3 bp = ToUnityVec3(_pieces[i].Position);
                    float rise = bp.y - baseY;
                    if (rise >= 1.8f && rise <= 4.4f)
                    {
                        float d = Vector2.Distance(new Vector2(bp.x, bp.z), new Vector2(targetPos.x, targetPos.z));
                        if (d < bestBDist)
                        {
                            bestBDist = d;
                            nearBeam = i;
                            storyRise = rise + 0.14f;
                        }
                    }
                }

                const int steps = 13;
                const float stepRunZ = 0.29f;
                float totalRun = (steps - 1) * stepRunZ;
                Vector3 fwd = previewRot * Vector3.forward;
                previewPos = new Vector3(targetPos.x, baseY + storyRise * 0.5f, targetPos.z) + fwd * (totalRun * 0.5f);
                previewSize = new Vector3(1.50f, 0.20f, totalRun + 0.36f);
                previewRot = previewRot * Quaternion.Euler(-Mathf.Atan2(storyRise, totalRun) * Mathf.Rad2Deg, 0f, 0f);
                statusHint = $"🪜 Çıkılabilir Ahşap Kat Merdiveni (Yükseklik: {storyRise:F2}m, {steps} Basamak) | [R] Yön Döndür | [V Basılı Tut] Çark | [Sol Tık] Kur";

                if (executePlace)
                {
                    int isl = nearBeam >= 0 && _pieces[nearBeam].IslandId > 0 ? _pieces[nearBeam].IslandId : _nextIslandId++;
                    if (availablePlankLengthM >= 5.5f)
                    {
                        // Yaratici mod veya hazir uzun kiris kiti: 13 basamak tam merdiven
                        Quaternion flatRot = Quaternion.Euler(0f, manualYawDeg, 0f);
                        float riser = storyRise / steps;
                        int prevStepIdx = -1;
                        for (int s = 0; s < steps; s++)
                        {
                            float topStepY = baseY + (s + 1) * riser;
                            float sy = topStepY - 0.09f;
                            float sz = s * stepRunZ;
                            Vector3 sp = new Vector3(targetPos.x, sy, targetPos.z) + (flatRot * new Vector3(0f, 0f, sz));
                            int stepIdx = AddBoxPieceInternal(RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, new Vector3(1.50f, 0.18f, 0.36f), ToSysVec3(sp), ToSysQuat(flatRot), isl, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                            if (s == 0) _pieces[stepIdx].Flags |= 2;
                            if (prevStepIdx >= 0) AddBondInternal(prevStepIdx, stepIdx, TimberJoineryKind.Pegged, 0.24f, ToSysVec3(sp));
                            if (nearBeam >= 0 && (s == steps - 1 || s == 0)) AddBondInternal(nearBeam, stepIdx, TimberJoineryKind.Pegged, 0.24f, ToSysVec3(sp));
                            prevStepIdx = stepIdx;
                        }
                        MarkIslandDirty(isl);
                        ReevaluateStaticEquilibrium(worldChunks);
                        statusHint = $"🪜 {steps} basamaklı Çıkılabilir Kat Merdiveni kuruldu! Zıplamadan üst kata yürüyebilirsiniz.";
                    }
                    else
                    {
                        // Survival 2 asamali insa: Asama 1/2 -> Egik Yan Tasiyici Kirisler (Stringers) konur; ustune tiklayinca basamaklar cakilir!
                        float slopeLenM = Mathf.Sqrt(storyRise * storyRise + totalRun * totalRun);
                        int strIdx = AddBoxPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, new Vector3(1.48f, 0.22f, slopeLenM), ToSysVec3(previewPos), ToSysQuat(previewRot), isl, MaterialIdCatalog.OakWood, sharedVoxelMat);
                        _pieces[strIdx].Flags |= 2;
                        _interiorRoleFlags[strIdx] |= 8; // bit3: yarim merdiven
                        if (nearBeam >= 0) AddBondInternal(nearBeam, strIdx, TimberJoineryKind.Pegged, 0.24f, ToSysVec3(previewPos));
                        MarkIslandDirty(isl);
                        ReevaluateStaticEquilibrium(worldChunks);
                        statusHint = "🪜 [Aşama 1/2] Merdiven Yan Kirişleri (Stringers) kuruldu! Üzerine tekrar [Sol Tık] ile basamakları çak.";
                    }
                }
                return true;
            }

            return false;
        }

        private bool TrySnapOntoDirectPlank(
            int hitIdx,
            Vector3 rayOrigin,
            Vector3 rayDir,
            Vector3 fallbackTargetPos,
            Vector3 boardSize,
            int mode,
            float manualYawDeg,
            bool isThatchRoof,
            out Vector3 outPos,
            out Quaternion outRot,
            out RigidTimberPieceKind outKind,
            out string outHint)
        {
            Vector3 hPos = ToUnityVec3(_pieces[hitIdx].Position);
            Quaternion hRot = ToUnityQuat(_pieces[hitIdx].Rotation);
            Vector3 hHE = _pieceHalfExtents[hitIdx];
            Vector3 hRight = hRot * Vector3.right;
            Vector3 hUp = hRot * Vector3.up;
            Vector3 hFwd = hRot * Vector3.forward;

            outKind = _pieces[hitIdx].Kind == RigidTimberPieceKind.RoofSheathing
                ? RigidTimberPieceKind.RoofSheathing
                : RigidTimberPieceKind.Plank;

            Vector3 topPlanePt = hPos + hUp * hHE.y;
            Vector3 planeHit = fallbackTargetPos;
            float denom = Vector3.Dot(rayDir, hUp);
            if (Mathf.Abs(denom) > 0.06f)
            {
                float t = Vector3.Dot(topPlanePt - rayOrigin, hUp) / denom;
                if (t > 0.20f && t <= 9.0f)
                {
                    planeHit = rayOrigin + rayDir * t;
                }
            }

            Vector3 loc = Quaternion.Inverse(hRot) * (planeHit - hPos);
            int rotQuarter = (mode == 2 ? 1 : 0) + Mathf.RoundToInt(manualYawDeg / 90f);
            bool crossDir = (rotQuarter & 1) != 0;

            if (crossDir)
            {
                outRot = Quaternion.LookRotation(hRight, hUp);
                float snU = Mathf.Round(loc.x / (boardSize.z + 0.002f)) * (boardSize.z + 0.002f);
                float snV = Mathf.Round(loc.z / (boardSize.x + 0.002f)) * (boardSize.x + 0.002f);
                outPos = hPos + hRight * snU + hFwd * snV + hUp * (hHE.y + boardSize.y * 0.5f + 0.002f);
                outHint = isThatchRoof
                    ? "🌿 Üst Katman Çapraz Saz Demeti | [R] Yön | [Sol Tık] Ört"
                    : "🪵 Üst Katman Çapraz Kalas (90°) | [R] Yön | [Sol Tık] Çak";
                return true;
            }

            outRot = hRot;
            float alignTopYOffset = hHE.y - boardSize.y * 0.5f;
            Vector3 alignedCenter = hPos + hUp * alignTopYOffset;
            bool sideDominant = (Mathf.Abs(loc.x) / Mathf.Max(0.06f, hHE.x)) >= (Mathf.Abs(loc.z) / Mathf.Max(0.15f, hHE.z));

            if (sideDominant)
            {
                float sideSign = loc.x >= 0f ? 1f : -1f;
                Vector3 cand = alignedCenter + hRight * (sideSign * (hHE.x + boardSize.x * 0.5f + 0.002f));
                if (!HasSinglePlankOverlapNear(cand, outRot, boardSize, outKind))
                {
                    outPos = cand;
                    outHint = outKind == RigidTimberPieceKind.RoofSheathing
                        ? (isThatchRoof ? "🌿 Yan Saz Sırasına Kilitle | [R] 90° | [Sol Tık] Ört" : "🪵 Yan Çatı Kalasına Kilitle | [R] 90° | [Sol Tık] Çak")
                        : (isThatchRoof ? "🌿 Yan Saza Kenar-Kenara Kilitle | [Sol Tık] Koy" : "🪵 Yan Kalasa Kenar-Kenara Kilitle | [R] 90° | [Sol Tık] Çak");
                    return true;
                }
                Vector3 opp = alignedCenter - hRight * (sideSign * (hHE.x + boardSize.x * 0.5f + 0.002f));
                if (!HasSinglePlankOverlapNear(opp, outRot, boardSize, outKind))
                {
                    outPos = opp;
                    outHint = "🪵 Komşu Kalas Boşluğuna Kilitle | [Sol Tık] Çak";
                    return true;
                }
            }

            float endSign = loc.z >= 0f ? 1f : -1f;
            Vector3 endCand = alignedCenter + hFwd * (endSign * (hHE.z + boardSize.z * 0.5f + 0.002f));
            if (!HasSinglePlankOverlapNear(endCand, outRot, boardSize, outKind))
            {
                outPos = endCand;
                outHint = "🪵 Kalas Ucuna Uzat (Uç-Uca) | [R] 90° | [Sol Tık] Çak";
                return true;
            }

            outPos = hPos + hUp * (hHE.y + boardSize.y * 0.5f + 0.002f);
            if (!HasSinglePlankOverlapNear(outPos, outRot, boardSize, outKind))
            {
                outHint = isThatchRoof
                    ? "🌿 Üst Bindirme Saz Demeti | [Sol Tık] Ört"
                    : "🪵 Üst Bindirme Kalas | [Sol Tık] Çak";
                return true;
            }

            outHint = "⚠️ Bu kalasın çevresi dolu! Yanındaki boş mertek/zemin alanına bak.";
            return false;
        }

        private bool TrySnapOntoInclinedRafterRoofPlane(
            Vector3 rayOrigin,
            Vector3 rayDir,
            Vector3 boardSize,
            int mode,
            float manualYawDeg,
            bool isThatchRoof,
            out int outRafterIdx,
            out Vector3 outPos,
            out Quaternion outRot,
            out string outHint)
        {
            outRafterIdx = -1;
            outPos = Vector3.zero;
            outRot = Quaternion.identity;
            outHint = string.Empty;

            float bestScore = float.MaxValue;
            Vector3 bestAxis = Vector3.forward;
            Vector3 bestRidgeAxis = Vector3.right;
            Vector3 bestNormal = Vector3.up;
            Vector3 bestPlaneOrigin = Vector3.zero;
            Vector3 bestHitPt = Vector3.zero;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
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
                float rRad = Mathf.Max(0.08f, _pieces[i].DiameterM * 0.5f);
                Vector3 planeOrigin = rCenter + roofNormal * (rRad + boardSize.y * 0.5f + 0.002f);

                float tHit = Vector3.Dot(planeOrigin - rayOrigin, roofNormal) / denom;
                if (tHit < 0.25f || tHit > 8.5f) continue;

                Vector3 hitPt = rayOrigin + rayDir * tHit;
                float slopeOff = Vector3.Dot(hitPt - rCenter, rAxis);
                if (Mathf.Abs(slopeOff) > _pieces[i].LengthM * 0.5f + 0.65f) continue;

                float latOff = Mathf.Abs(Vector3.Dot(hitPt - rCenter, ridgeAxis));
                if (latOff > boardSize.z * 0.5f + 0.65f) continue;

                float score = tHit + latOff * 0.20f;
                if (score < bestScore)
                {
                    bestScore = score;
                    outRafterIdx = i;
                    bestAxis = rAxis;
                    bestRidgeAxis = ridgeAxis;
                    bestNormal = roofNormal;
                    bestPlaneOrigin = planeOrigin;
                    bestHitPt = hitPt;
                }
            }

            if (outRafterIdx < 0) return false;

            int rotQuarter = (mode == 2 ? 1 : 0) + Mathf.RoundToInt(manualYawDeg / 90f);
            bool alongSlope = (rotQuarter & 1) != 0;
            Vector3 candFwd = alongSlope ? bestAxis : bestRidgeAxis;
            outRot = Quaternion.LookRotation(candFwd, bestNormal);

            // Mevcut ayni duzlemdeki cati kalasi izgara hizasini yakala
            int seedIdx = -1;
            float bestSeedDist = 3.2f;
            for (int m = 0; m < _pieceCount; m++)
            {
                if (_pieceRemoved[m] != 0 || _pieces[m].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[m].Kind != RigidTimberPieceKind.RoofSheathing) continue;
                Quaternion mRot = ToUnityQuat(_pieces[m].Rotation);
                if (Quaternion.Angle(mRot, outRot) > 5.0f) continue;
                Vector3 mPos = ToUnityVec3(_pieces[m].Position);
                if (Mathf.Abs(Vector3.Dot(mPos - bestPlaneOrigin, bestNormal)) > 0.16f) continue;
                float d = Vector3.Distance(mPos, bestHitPt);
                if (d < bestSeedDist)
                {
                    bestSeedDist = d;
                    seedIdx = m;
                }
            }

            if (seedIdx >= 0)
            {
                Vector3 seedPos = ToUnityVec3(_pieces[seedIdx].Position);
                Quaternion seedRot = ToUnityQuat(_pieces[seedIdx].Rotation);
                Vector3 sRight = seedRot * Vector3.right;
                Vector3 sFwd = seedRot * Vector3.forward;
                float stepU = boardSize.x + 0.002f;
                float stepV = boardSize.z + 0.002f;
                float u = Mathf.Round(Vector3.Dot(bestHitPt - seedPos, sRight) / stepU) * stepU;
                float v = Mathf.Round(Vector3.Dot(bestHitPt - seedPos, sFwd) / stepV) * stepV;
                outPos = seedPos + sRight * u + sFwd * v;
                outRot = seedRot;
            }
            else
            {
                float stepSlope = (alongSlope ? boardSize.z : boardSize.x) + 0.002f;
                float stepLat = (alongSlope ? boardSize.x : boardSize.z) + 0.002f;
                float sOff = Mathf.Round(Vector3.Dot(bestHitPt - bestPlaneOrigin, bestAxis) / stepSlope) * stepSlope;
                float lOff = Mathf.Round(Vector3.Dot(bestHitPt - bestPlaneOrigin, bestRidgeAxis) / 0.25f) * 0.25f;
                if (Mathf.Abs(lOff) < 0.20f) lOff = 0f;
                outPos = bestPlaneOrigin + bestAxis * sOff + bestRidgeAxis * (alongSlope ? Mathf.Round(lOff / stepLat) * stepLat : lOff);
            }

            if (CountSupportingRaftersUnderPlank(outPos, outRot, boardSize) <= 0)
            {
                return false;
            }

            float pitchDeg = Mathf.Asin(Mathf.Clamp(bestAxis.y, 0f, 1f)) * Mathf.Rad2Deg;
            outHint = isThatchRoof
                ? $"🌿 Eğimli Çatı Saz Demeti ({pitchDeg:0}° eğime düz | [R] 90° | [Sol Tık] Ört)"
                : $"🪵 Tekil Çatı Kalası ({pitchDeg:0}° merteklere düz | {boardSize.z:F2}m | [R] 90° | [Sol Tık] Çak)";
            return true;
        }

        private int CountSupportingRaftersUnderPlank(Vector3 plankPos, Quaternion plankRot, Vector3 boardSize)
        {
            int count = 0;
            Quaternion invRot = Quaternion.Inverse(plankRot);
            float halfW = boardSize.x * 0.5f + 0.14f;
            float halfL = boardSize.z * 0.5f + 0.14f;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[i].Kind != RigidTimberPieceKind.Rafter || _pieceHalfExtents[i].x > 0.35f) continue;

                Vector3 rCenter = ToUnityVec3(_pieces[i].Position);
                Vector3 rAxis = (ToUnityQuat(_pieces[i].Rotation) * Vector3.up).normalized;
                float halfSpan = _pieces[i].LengthM * 0.5f + 0.20f;
                Vector3 closest = rCenter + rAxis * Mathf.Clamp(Vector3.Dot(plankPos - rCenter, rAxis), -halfSpan, halfSpan);
                Vector3 loc = invRot * (closest - plankPos);
                if (Mathf.Abs(loc.x) <= halfW && Mathf.Abs(loc.y) <= 0.36f && Mathf.Abs(loc.z) <= halfL)
                {
                    count++;
                }
            }
            return count;
        }

        private bool TrySnapOntoHorizontalBeamDeck(
            Vector3 rayOrigin,
            Vector3 rayDir,
            Vector3 targetPos,
            Vector3 boardSize,
            int mode,
            float manualYawDeg,
            bool isThatchRoof,
            out int outBeamIdx,
            out Vector3 outPos,
            out Quaternion outRot,
            out string outHint)
        {
            outBeamIdx = -1;
            outPos = Vector3.zero;
            outRot = Quaternion.identity;
            outHint = string.Empty;

            if (Mathf.Abs(rayDir.y) < 0.06f) return false;

            float bestScore = float.MaxValue;
            Vector3 bestAxis = Vector3.right;
            float bestPlaneY = 0f;
            Vector3 bestHitPt = targetPos;

            int beamNearCount = QueryNearbyPiecesIntoScratch(rayOrigin.x, rayOrigin.z, 10.5f, _inclinedNearbySpatialScratch);
            for (int qi = 0; qi < beamNearCount; qi++)
            {
                int i = _inclinedNearbySpatialScratch[qi];
                if (!IsValidBeamOrTopWallLogSupport(i, acceptRidgeBeam: false, _inclinedNearbySpatialScratch, beamNearCount)) continue;
                Vector3 bAxis = (ToUnityQuat(_pieces[i].Rotation) * Vector3.up).normalized;
                if (Mathf.Abs(bAxis.y) >= 0.25f) continue;
                bAxis.y = 0f;
                if (bAxis.sqrMagnitude < 1e-4f) bAxis = Vector3.right;
                bAxis.Normalize();

                Vector3 bCenter = ToUnityVec3(_pieces[i].Position);
                float topY = bCenter.y + _pieces[i].DiameterM * 0.5f + boardSize.y * 0.5f + 0.002f;
                float tHit = (topY - rayOrigin.y) / rayDir.y;
                if (tHit < 0.25f || tHit > 8.5f) continue;

                Vector3 hitPt = rayOrigin + rayDir * tHit;
                float along = Vector3.Dot(hitPt - bCenter, bAxis);
                if (Mathf.Abs(along) > _pieces[i].LengthM * 0.5f + 0.55f) continue;

                Vector3 bPerp = new Vector3(-bAxis.z, 0f, bAxis.x);
                float perpDist = Mathf.Abs(Vector3.Dot(hitPt - bCenter, bPerp));
                if (perpDist > boardSize.z * 0.5f + 0.45f) continue;

                float score = tHit + perpDist * 0.25f;
                if (score < bestScore)
                {
                    bestScore = score;
                    outBeamIdx = i;
                    bestAxis = bAxis;
                    bestPlaneY = topY;
                    bestHitPt = hitPt;
                }
            }

            if (outBeamIdx < 0) return false;

            int rotQuarter = (mode == 2 ? 1 : 0) + Mathf.RoundToInt(manualYawDeg / 90f);
            bool alongBeam = (rotQuarter & 1) != 0;
            Vector3 acrossDir = new Vector3(-bestAxis.z, 0f, bestAxis.x);
            Vector3 candFwd = alongBeam ? bestAxis : acrossDir;
            outRot = Quaternion.LookRotation(candFwd, Vector3.up);

            int seedIdx = -1;
            float bestSeedDist = 3.2f;
            for (int qm = 0; qm < beamNearCount; qm++)
            {
                int m = _inclinedNearbySpatialScratch[qm];
                if ((uint)m >= (uint)_pieceCount || _pieceRemoved[m] != 0 || _pieces[m].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[m].Kind != RigidTimberPieceKind.Plank) continue;
                Quaternion mRot = ToUnityQuat(_pieces[m].Rotation);
                if (Quaternion.Angle(mRot, outRot) > 5.0f) continue;
                Vector3 mPos = ToUnityVec3(_pieces[m].Position);
                if (Mathf.Abs(mPos.y - bestPlaneY) > 0.14f) continue;
                float d = Vector3.Distance(mPos, bestHitPt);
                if (d < bestSeedDist)
                {
                    bestSeedDist = d;
                    seedIdx = m;
                }
            }

            if (seedIdx >= 0)
            {
                Vector3 seedPos = ToUnityVec3(_pieces[seedIdx].Position);
                Quaternion seedRot = ToUnityQuat(_pieces[seedIdx].Rotation);
                Vector3 sRight = seedRot * Vector3.right;
                Vector3 sFwd = seedRot * Vector3.forward;
                float stepU = boardSize.x + 0.002f;
                float stepV = boardSize.z + 0.002f;
                float u = Mathf.Round(Vector3.Dot(bestHitPt - seedPos, sRight) / stepU) * stepU;
                float v = Mathf.Round(Vector3.Dot(bestHitPt - seedPos, sFwd) / stepV) * stepV;
                outPos = seedPos + sRight * u + sFwd * v;
                outRot = seedRot;
            }
            else
            {
                Vector3 beamPos = ToUnityVec3(_pieces[outBeamIdx].Position);
                float uStep = boardSize.x + 0.002f;
                Vector3 bRight = outRot * Vector3.right;
                float u = Mathf.Round(Vector3.Dot(bestHitPt - beamPos, bRight) / uStep) * uStep;
                float v = Mathf.Round(Vector3.Dot(bestHitPt - beamPos, candFwd) / 0.25f) * 0.25f;
                outPos = new Vector3(beamPos.x, bestPlaneY, beamPos.z) + bRight * u + candFwd * v;
            }

            outHint = isThatchRoof
                ? "🌿 Tekil Saz Demeti (Kiriş Üstü | [R] 90° | [Sol Tık] Ört)"
                : $"🪵 Tekil Döşeme Kalası ({boardSize.x * 100f:0}cm × {boardSize.z:F2}m | [R] 90° | [Sol Tık] Çak)";
            return true;
        }

        private bool TrySnapOntoWallFace(
            int hitIdx,
            Vector3 rayOrigin,
            Vector3 targetPos,
            Vector3 boardSize,
            int mode,
            float manualYawDeg,
            bool isThatchRoof,
            out Vector3 outPos,
            out Quaternion outRot,
            out string outHint)
        {
            Vector3 cPos = ToUnityVec3(_pieces[hitIdx].Position);
            Vector3 axis = (ToUnityQuat(_pieces[hitIdx].Rotation) * Vector3.up).normalized;
            float halfLen = _pieces[hitIdx].LengthM * 0.5f;
            Vector3 closest = cPos + axis * Mathf.Clamp(Vector3.Dot(targetPos - cPos, axis), -halfLen, halfLen);

            Vector3 horizToCam = new Vector3(rayOrigin.x - closest.x, 0f, rayOrigin.z - closest.z);
            Vector3 wallNormal = horizToCam.sqrMagnitude > 1e-4f ? horizToCam.normalized : Vector3.forward;
            Vector3 horizAlongWall = Vector3.Cross(Vector3.up, wallNormal).normalized;

            float radius = Mathf.Max(0.10f, _pieces[hitIdx].DiameterM * 0.5f);
            float snapY = Mathf.Round(targetPos.y / (boardSize.x + 0.002f)) * (boardSize.x + 0.002f);
            outPos = new Vector3(closest.x, snapY, closest.z) + wallNormal * (radius + boardSize.y * 0.5f + 0.002f);

            int rotQuarter = (mode == 2 ? 1 : 0) + Mathf.RoundToInt(manualYawDeg / 90f);
            bool verticalPlank = (rotQuarter & 1) != 0;
            outRot = verticalPlank
                ? Quaternion.LookRotation(Vector3.up, wallNormal)
                : Quaternion.LookRotation(horizAlongWall, wallNormal);

            outHint = isThatchRoof
                ? "🌿 Duvara Yaslı Saz Demeti | [R] Dik/Yatay | [Sol Tık] Koy"
                : (verticalPlank
                    ? "🪵 Dikey Duvar Tahtası | [R] Yatay/Dikey | [Sol Tık] Çak"
                    : "🪵 Yatay Duvar Kaplama Kalası | [R] Yatay/Dikey | [Sol Tık] Çak");
            return true;
        }

        private bool TrySolveFreeOrGroundSinglePlank(
            Vector3 targetPos,
            Vector3 boardSize,
            int mode,
            float manualYawDeg,
            float manualTiltDeg,
            bool isThatchRoof,
            out int outTouchPieceIdx,
            out bool outOnGround,
            out Vector3 outPos,
            out Quaternion outRot,
            out RigidTimberPieceKind outKind,
            out string outHint)
        {
            outTouchPieceIdx = -1;
            outOnGround = false;

            float extraYaw = mode == 2 ? 90f : 0f;
            outRot = Quaternion.Euler(manualTiltDeg, manualYawDeg + extraYaw, 0f);
            outKind = Mathf.Abs(manualTiltDeg) >= 12f ? RigidTimberPieceKind.Rafter : RigidTimberPieceKind.Plank;

            Vector3 r = outRot * Vector3.right;
            Vector3 u = outRot * Vector3.up;
            Vector3 f = outRot * Vector3.forward;
            float halfExtentWorldY =
                Mathf.Abs(r.y) * (boardSize.x * 0.5f) +
                Mathf.Abs(u.y) * (boardSize.y * 0.5f) +
                Mathf.Abs(f.y) * (boardSize.z * 0.5f);

            bool hasGround = TryResolveSupportingSurfaceY(targetPos.x, targetPos.z, targetPos.y + 0.85f, out float groundSurfY) &&
                             Mathf.Abs(targetPos.y - groundSurfY) <= 0.55f;

            float bestTouchDist = 0.50f;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                Vector3 cp = ToUnityVec3(_pieces[i].Position);
                Vector3 he = _pieceHalfExtents[i];
                float maxSpan = Mathf.Max(_pieces[i].LengthM * 0.5f, he.magnitude) + 0.55f;
                if (Vector3.Distance(cp, targetPos) > maxSpan) continue;

                Vector3 loc = Quaternion.Inverse(ToUnityQuat(_pieces[i].Rotation)) * (targetPos - cp);
                Vector3 clamped = new Vector3(Mathf.Clamp(loc.x, -he.x, he.x), Mathf.Clamp(loc.y, -he.y, he.y), Mathf.Clamp(loc.z, -he.z, he.z));
                float surfDist = Vector3.Distance(loc, clamped);
                if (surfDist < bestTouchDist)
                {
                    bestTouchDist = surfDist;
                    outTouchPieceIdx = i;
                }
            }

            if (!hasGround && outTouchPieceIdx < 0)
            {
                outPos = targetPos + Vector3.up * halfExtentWorldY;
                outHint = "❌ Havada duramaz! Merteğe, kirişe, başka bir tahtaya veya zemine yasla ([Shift+R] Eğim).";
                return false;
            }

            if (hasGround)
            {
                outOnGround = true;
                outPos = new Vector3(targetPos.x, groundSurfY + halfExtentWorldY + 0.005f, targetPos.z);

                // Duz zemindeki komsu tekil kalaslarla hafif kenar hizalamasi
                if (Mathf.Abs(manualTiltDeg) < 5f)
                {
                    int nearGroundPlank = -1;
                    float bestGD = 0.42f;
                    for (int g = 0; g < _pieceCount; g++)
                    {
                        if (_pieceRemoved[g] != 0 || _pieces[g].State != RigidTimberState.StaticAnchored) continue;
                        if (_pieces[g].Kind != RigidTimberPieceKind.Plank || _pieceHalfExtents[g].x > 0.40f) continue;
                        Vector3 gp = ToUnityVec3(_pieces[g].Position);
                        if (Mathf.Abs(gp.y - outPos.y) > 0.14f) continue;
                        Quaternion gRot = ToUnityQuat(_pieces[g].Rotation);
                        if (Quaternion.Angle(gRot, outRot) > 8f) continue;
                        Vector3 gRight = gRot * Vector3.right;
                        float sideGap = Mathf.Abs(Vector3.Dot(outPos - gp, gRight)) - (_pieceHalfExtents[g].x + boardSize.x * 0.5f);
                        float fwdOff = Mathf.Abs(Vector3.Dot(outPos - gp, gRot * Vector3.forward));
                        if (Mathf.Abs(sideGap) < bestGD && fwdOff < boardSize.z * 0.65f)
                        {
                            bestGD = Mathf.Abs(sideGap);
                            nearGroundPlank = g;
                        }
                    }
                    if (nearGroundPlank >= 0)
                    {
                        Vector3 gp = ToUnityVec3(_pieces[nearGroundPlank].Position);
                        Quaternion gRot = ToUnityQuat(_pieces[nearGroundPlank].Rotation);
                        Vector3 gRight = gRot * Vector3.right;
                        float sign = Vector3.Dot(outPos - gp, gRight) >= 0f ? 1f : -1f;
                        outRot = gRot;
                        outPos = gp + gRight * (sign * (_pieceHalfExtents[nearGroundPlank].x + boardSize.x * 0.5f + 0.002f));
                        outTouchPieceIdx = nearGroundPlank;
                    }
                }
            }
            else
            {
                outPos = targetPos + Vector3.up * halfExtentWorldY;
            }

            outHint = isThatchRoof
                ? $"🌿 Tekil Saz Demeti ({boardSize.x:F2}×{boardSize.z:F2}m | Eğim:{manualTiltDeg:0}°) | [R] Çevir | [Sol Tık] Koy"
                : $"🪵 Tekil Kalas ({boardSize.x * 100f:0}×{boardSize.y * 100f:0}cm, Boy:{boardSize.z:F2}m | Eğim:{manualTiltDeg:0}°) | [R] Çevir | [Shift+R] Eğim | [Sol Tık] Çak";
            return true;
        }

        private bool HasSinglePlankOverlapNear(Vector3 pos, Quaternion rot, Vector3 boardSize, RigidTimberPieceKind kind)
        {
            Quaternion invRot = Quaternion.Inverse(rot);
            float halfX = boardSize.x * 0.5f;
            float halfY = boardSize.y * 0.5f;
            float halfZ = boardSize.z * 0.5f;

            for (int m = 0; m < _pieceCount; m++)
            {
                if (_pieceRemoved[m] != 0 || _pieces[m].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[m].Kind != kind && _pieces[m].Kind != RigidTimberPieceKind.Plank && _pieces[m].Kind != RigidTimberPieceKind.RoofSheathing) continue;
                if (Quaternion.Angle(ToUnityQuat(_pieces[m].Rotation), rot) > 18f) continue;

                Vector3 loc = invRot * (ToUnityVec3(_pieces[m].Position) - pos);
                Vector3 he = _pieceHalfExtents[m];
                if (Mathf.Abs(loc.x) < (he.x + halfX - 0.045f) &&
                    Mathf.Abs(loc.y) < (he.y + halfY - 0.015f) &&
                    Mathf.Abs(loc.z) < (he.z + halfZ - 0.045f))
                {
                    return true;
                }
            }
            return false;
        }

        private int BondSinglePlankToNearbySupports(int newIdx, Vector3 pos, Quaternion rot, Vector3 boardSize, int primarySupportIdx)
        {
            int bonds = 0;
            Quaternion invRot = Quaternion.Inverse(rot);
            float halfX = boardSize.x * 0.5f + 0.16f;
            float halfY = boardSize.y * 0.5f + 0.24f;
            float halfZ = boardSize.z * 0.5f + 0.16f;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (i == newIdx || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                RigidTimberPieceKind k = _pieces[i].Kind;
                if (k is not (RigidTimberPieceKind.Rafter or RigidTimberPieceKind.Beam or RigidTimberPieceKind.RidgeBeam
                    or RigidTimberPieceKind.TieBeam or RigidTimberPieceKind.Post or RigidTimberPieceKind.Log
                    or RigidTimberPieceKind.Plank or RigidTimberPieceKind.RoofSheathing))
                {
                    continue;
                }

                Vector3 p = ToUnityVec3(_pieces[i].Position);
                Vector3 closest = p;
                if (k is RigidTimberPieceKind.Rafter or RigidTimberPieceKind.Beam or RigidTimberPieceKind.RidgeBeam
                    or RigidTimberPieceKind.TieBeam or RigidTimberPieceKind.Post or RigidTimberPieceKind.Log)
                {
                    Vector3 axis = (ToUnityQuat(_pieces[i].Rotation) * Vector3.up).normalized;
                    float halfL = _pieces[i].LengthM * 0.5f + 0.15f;
                    closest = p + axis * Mathf.Clamp(Vector3.Dot(pos - p, axis), -halfL, halfL);
                }

                Vector3 loc = invRot * (closest - pos);
                float extra = _pieces[i].DiameterM > 0.05f ? _pieces[i].DiameterM * 0.5f : _pieceHalfExtents[i].magnitude * 0.35f;
                if (Mathf.Abs(loc.x) <= halfX + extra &&
                    Mathf.Abs(loc.y) <= halfY + extra &&
                    Mathf.Abs(loc.z) <= halfZ + extra)
                {
                    AddBondInternal(i, newIdx, TimberJoineryKind.Pegged, 0.20f, ToSysVec3(closest));
                    bonds++;
                    if (bonds >= 4) break;
                }
            }

            if (bonds == 0 && primarySupportIdx >= 0 && primarySupportIdx != newIdx && _pieceRemoved[primarySupportIdx] == 0)
            {
                AddBondInternal(primarySupportIdx, newIdx, TimberJoineryKind.Pegged, 0.20f, ToSysVec3(pos));
                bonds = 1;
            }
            return bonds;
        }

        private bool FindBestStandingPostPairNearPoint(
            Vector3 targetPos,
            float halfBodyRadius,
            float maxBaySpanM,
            float maxPerpM,
            out int postA,
            out int postB)
        {
            postA = -1;
            postB = -1;
            float bestScore = float.MaxValue;
            Vector2 t2 = new Vector2(targetPos.x, targetPos.z);

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored || _pieces[i].Kind != RigidTimberPieceKind.Post) continue;
                Vector3 pA = ToUnityVec3(_pieces[i].Position);
                Vector2 a2 = new Vector2(pA.x, pA.z);
                if (Vector2.Distance(a2, t2) > 9.5f) continue;

                for (int j = i + 1; j < _pieceCount; j++)
                {
                    if (_pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Post) continue;
                    Vector3 pB = ToUnityVec3(_pieces[j].Position);
                    Vector2 b2 = new Vector2(pB.x, pB.z);
                    float span = Vector2.Distance(a2, b2);
                    if (span < 1.15f || span > maxBaySpanM) continue;

                    Vector2 ab = (b2 - a2) / span;
                    float proj = Vector2.Dot(t2 - a2, ab);
                    if (proj < -0.45f || proj > span + 0.45f) continue;

                    bool blocked = false;
                    for (int k = 0; k < _pieceCount; k++)
                    {
                        if (k == i || k == j || _pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored || _pieces[k].Kind != RigidTimberPieceKind.Post)
                            continue;
                        Vector3 pK = ToUnityVec3(_pieces[k].Position);
                        if (Mathf.Abs(targetPos.y - pK.y) > _pieces[k].LengthM * 0.5f - 0.05f) continue;
                        Vector2 k2 = new Vector2(pK.x, pK.z);
                        float projK = Vector2.Dot(k2 - a2, ab);
                        if (projK > 0.35f && projK < span - 0.35f)
                        {
                            float perpK = Vector2.Distance(a2 + ab * projK, k2);
                            if (perpK <= (_pieces[k].DiameterM * 0.5f + halfBodyRadius + 0.20f))
                            {
                                blocked = true;
                                break;
                            }
                        }
                    }
                    if (blocked) continue;

                    float clProj = Mathf.Clamp(proj, 0f, span);
                    float perp = Vector2.Distance(a2 + ab * clProj, t2);
                    float score = perp + span * 0.03f;
                    if (perp <= maxPerpM && score < bestScore)
                    {
                        bestScore = score;
                        postA = i;
                        postB = j;
                    }
                }
            }
            return postA >= 0 && postB >= 0;
        }

        /// <summary>
        /// Oluk & Zivana GEREKTIRMEYEN Ilkel Dal Orgu Duvar (Wattle Wall Panel):
        /// Yeni baslayan oyuncunun tas kurek + dal/lifteden urettigi panelleri oluksuz iki direk arasina yerlestirir.
        /// Kapi/pencere plan acikliklarini otomatik korur.
        /// </summary>
        public bool TryPlacePrimitiveWattleWall(
            Vector3 targetPos,
            bool executePlace,
            Material? sharedVoxelMat,
            Stage1TimberBlueprintPlannerController? blueprintPlanner,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out Vector3 previewPos,
            out Quaternion previewRot,
            out Vector3 previewSize,
            out string statusHint)
        {
            _soilSampler.WorldChunks = worldChunks;
            previewPos = targetPos;
            previewRot = Quaternion.identity;
            previewSize = new Vector3(0.12f, 0.55f, 2.0f);

            // Yontem 3: Acik kalkan ucgeni hedefteyse ucgen Dal Orgu + sonradan [E] ile Kil Siva paneli kur!
            if (TryDetectOpenGableTriangleNear(targetPos, out GableTriangleFrame watGable, maxPlaneDist: 0.65f, allowClosedGable: false) &&
                targetPos.y >= watGable.BaseCenter.y - 0.22f &&
                targetPos.y <= watGable.BaseCenter.y + watGable.RidgeRiseM + 0.30f &&
                !HasAnyBeveledOrPanelGableNear(in watGable))
            {
                float effRise = watGable.RidgeRiseM + 0.24f;
                previewPos = watGable.BaseCenter + Vector3.up * (effRise * 0.48f);
                previewRot = Quaternion.LookRotation(watGable.UDir, Vector3.up);
                previewSize = new Vector3(0.14f, effRise, watGable.HalfSpanM * 2f);
                statusHint = "🌿 ÜÇGEN DAL ÖRGÜ KALKAN (2× Örgü Paneli) — Yerleştirip [E] ile Kil Sıva/Kireç Badana vur! | [Sol Tık] Ör";

                if (executePlace)
                {
                    int gIdx = AddWattleGablePanelInternal(in watGable, sharedVoxelMat);
                    MarkIslandDirty(_pieces[gIdx].IslandId);
                    ReevaluateStaticEquilibrium(worldChunks);
                    statusHint = "🌿 Üçgen Dal Örgü Kalkan örüldü! Hava sızdırmazlık için çantadaki Kil Topağıyla [E] Sıva vur!";
                }
                return true;
            }

            if (!FindBestStandingPostPairNearPoint(targetPos, 0.14f, 6.8f, 1.95f, out int pAIdx, out int pBIdx))
            {
                statusHint = "🌿 Çit / Dal Örgü Duvar için iki dikili ahşap direğin arasına nişan alın! (Oluk gerektirmez)";
                return false;
            }

            Vector3 pA = ToUnityVec3(_pieces[pAIdx].Position);
            Vector3 pB = ToUnityVec3(_pieces[pBIdx].Position);
            Vector2 a2 = new Vector2(pA.x, pA.z);
            Vector2 b2 = new Vector2(pB.x, pB.z);
            float span = Vector2.Distance(a2, b2);
            Vector2 ab = (b2 - a2) / span;
            float rA = _pieces[pAIdx].DiameterM * 0.5f;
            float rB = _pieces[pBIdx].DiameterM * 0.5f;
            float clearLen = Mathf.Max(0.55f, span - (rA + rB));
            Vector2 startSurface = a2 + ab * rA;
            Vector2 endSurface = b2 - ab * rB;
            Vector2 midXZ = (startSurface + endSurface) * 0.5f;
            float groundY = SampleMaxSurfaceAlongSpan(startSurface, endSurface, targetPos.y + 0.75f);

            const float panelHeight = 0.55f;
            const float panelThick = 0.12f;
            float placeY = groundY + panelHeight * 0.5f;
            float highestExistingTop = groundY;
            for (int k = 0; k < _pieceCount; k++)
            {
                if (_pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[k].Kind is RigidTimberPieceKind.Post or RigidTimberPieceKind.Plank or RigidTimberPieceKind.Rafter) continue;
                Vector3 pk = ToUnityVec3(_pieces[k].Position);
                if (Vector2.Distance(new Vector2(pk.x, pk.z), midXZ) <= 0.75f && Mathf.Abs(_pieces[k].LengthM - clearLen) <= 0.90f)
                {
                    float topK = pk.y + (_pieces[k].HalfExtents.Y > 0.05f
                        ? _pieces[k].HalfExtents.Y
                        : _pieces[k].DiameterM * 0.5f);
                    if (topK > highestExistingTop) highestExistingTop = topK;
                }
            }
            if (highestExistingTop > groundY + 0.05f)
            {
                placeY = highestExistingTop + panelHeight * 0.5f;
            }

            if (blueprintPlanner != null &&
                blueprintPlanner.TryFindOpeningCoveringBay(new Vector3(midXZ.x, placeY, midXZ.y), 1.35f, out bool isWin, out _, out float clrMinY, out float clrMaxY, out _, out _) &&
                placeY >= clrMinY - 0.10f && placeY <= clrMaxY)
            {
                placeY = clrMaxY + panelHeight * 0.5f;
                _ = isWin;
            }

            float maxPostTop = Mathf.Min(pA.y + _pieces[pAIdx].LengthM * 0.5f, pB.y + _pieces[pBIdx].LengthM * 0.5f);
            if (placeY + panelHeight * 0.4f > maxPostTop + 0.25f)
            {
                statusHint = "🌿 Bu duvar aralığı direklerin tepesine kadar örüldü!";
                return false;
            }

            previewPos = new Vector3(midXZ.x, placeY, midXZ.y);
            previewRot = Quaternion.LookRotation(new Vector3(ab.x, 0f, ab.y), Vector3.up);
            previewSize = new Vector3(panelThick, panelHeight, clearLen);
            statusHint = $"🌿 İLKEL ÖRGÜ DUVAR ({clearLen:F2}m, Oluksuz Hafif Panel) | [Sol Tık] Direklere Bağla";

            if (executePlace)
            {
                int isl = _pieces[pAIdx].IslandId > 0 ? _pieces[pAIdx].IslandId : (_pieces[pBIdx].IslandId > 0 ? _pieces[pBIdx].IslandId : _nextIslandId++);
                int wIdx = AddBoxPieceInternal(RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, previewSize, ToSysVec3(previewPos), ToSysQuat(previewRot), isl, MaterialIdCatalog.WattleDaubPanelBlock, sharedVoxelMat);
                _pieces[wIdx].MassKg = 35f;
                _pieces[wIdx].InvMass = 1f / 35f;
                AddBondInternal(pAIdx, wIdx, TimberJoineryKind.Pegged, 0.24f, ToSysVec3(new Vector3(startSurface.x, placeY, startSurface.y)));
                AddBondInternal(pBIdx, wIdx, TimberJoineryKind.Pegged, 0.24f, ToSysVec3(new Vector3(endSurface.x, placeY, endSurface.y)));
                MarkIslandDirty(_pieces[wIdx].IslandId);
                ReevaluateStaticEquilibrium(worldChunks);
                statusHint = $"🌿 Dal Örgü Duvar ({clearLen:F2}m) bağlandı! (Sonra kil/toprakla sıvanabilir)";
            }
            return true;
        }

        /// <summary>
        /// Paket 2 — Olcu Cubugu (Story Pole [M] / Orta Tik): Iki direk arasindaki net acikligi ve gereken tam kutuk kesim boyunu olcer!
        /// </summary>
        public bool TryMeasureAimedPostSpanForCut(
            Vector3 targetPos,
            out float requiredCutLenM,
            out float clearSpanM,
            out bool hasGrooves,
            out Vector3 midPoint,
            out string feedback)
        {
            requiredCutLenM = 0f;
            clearSpanM = 0f;
            hasGrooves = false;
            midPoint = targetPos;

            if (!FindBestStandingPostPairNearPoint(targetPos, 0.22f, 14.5f, 2.25f, out int pAIdx, out int pBIdx))
            {
                feedback = "📏 Ölçüm için iki dikili direğin arasına bakıp [M] veya Orta Tık yapın!";
                return false;
            }

            Vector3 pA = ToUnityVec3(_pieces[pAIdx].Position);
            Vector3 pB = ToUnityVec3(_pieces[pBIdx].Position);
            Vector2 a2 = new Vector2(pA.x, pA.z);
            Vector2 b2 = new Vector2(pB.x, pB.z);
            float span = Vector2.Distance(a2, b2);
            Vector2 ab = (b2 - a2) / span;
            float rA = _pieces[pAIdx].DiameterM * 0.5f;
            float rB = _pieces[pBIdx].DiameterM * 0.5f;
            clearSpanM = Mathf.Max(0.55f, span - (rA + rB));

            Quaternion rotA = ToUnityQuat(_pieces[pAIdx].Rotation);
            Quaternion rotB = ToUnityQuat(_pieces[pBIdx].Rotation);
            int secA = WorldDirToLocalOctantSector(rotA, new Vector3(ab.x, 0f, ab.y));
            int secB = WorldDirToLocalOctantSector(rotB, new Vector3(-ab.x, 0f, -ab.y));
            bool gA = HasGrooveFacingWorldDir(in _carpentryProfiles[pAIdx], rotA, ab, 0.50f) || _carpentryProfiles[pAIdx].HasGrooveNearSector(secA);
            bool gB = HasGrooveFacingWorldDir(in _carpentryProfiles[pBIdx], rotB, -ab, 0.50f) || _carpentryProfiles[pBIdx].HasGrooveNearSector(secB);
            hasGrooves = gA && gB;

            requiredCutLenM = clearSpanM + (hasGrooves ? 0.14f : 0.0f);
            Vector2 midXZ = (a2 + ab * rA + (b2 - ab * rB)) * 0.5f;
            midPoint = new Vector3(midXZ.x, Mathf.Min(pA.y, pB.y), midXZ.y);
            feedback = hasGrooves
                ? $"📏 ÖLÇÜ KAYDEDİLDİ: {requiredCutLenM:F2} m (Net {clearSpanM:F2}m + 0.14m Zıvana Payı) — Kütüğe [2] Balta Kip 1/4 ile vurup sıfır atıkla kes!"
                : $"📏 ÖLÇÜ KAYDEDİLDİ: {requiredCutLenM:F2} m (Net açıklık {clearSpanM:F2}m) — Kütüğe [2] Balta Kip 1/4 ile vurup kes! ([Shift+M] Sil)";
            return true;
        }

        /// <summary>
        /// Faz M5: Kapi kurulurken iki dikey kapi diregi arasindaki net ic yuzey acikligini ve ust lento altina kadar net kapi boyunu olcer.
        /// Arasi kutuk duvarla kapali olan direk ciftlerini reddeder!
        /// </summary>
        public bool TryMeasureDoorwayClearSpan(Vector3 worldPos, out float clearSpanM, out Vector3 hingeWorldPos, out float alignedYawDeg)
            => TryMeasureDoorwayClearSpanAndHeight(worldPos, out clearSpanM, out _, out hingeWorldPos, out alignedYawDeg);

        public bool TryMeasureDoorwayClearSpanAndHeight(Vector3 worldPos, out float clearSpanM, out float clearHeightM, out Vector3 hingeWorldPos, out float alignedYawDeg)
        {
            clearSpanM = 1.90f;
            clearHeightM = 2.20f;
            hingeWorldPos = worldPos;
            alignedYawDeg = 0f;

            int bestA = -1, bestB = -1;
            float bestScore = 3.2f;
            float bestLintelBottomY = float.MaxValue;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored || _pieces[i].Kind != RigidTimberPieceKind.Post) continue;
                Vector3 pA = ToUnityVec3(_pieces[i].Position);
                for (int j = i + 1; j < _pieceCount; j++)
                {
                    if (_pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Post) continue;
                    Vector3 pB = ToUnityVec3(_pieces[j].Position);
                    float centerSpan = Vector2.Distance(new Vector2(pA.x, pA.z), new Vector2(pB.x, pB.z));
                    float netClear = centerSpan - (_pieces[i].DiameterM + _pieces[j].DiameterM) * 0.5f;
                    if (netClear < 1.05f || netClear > 2.85f) continue;

                    Vector2 mid = new Vector2((pA.x + pB.x) * 0.5f, (pA.z + pB.z) * 0.5f);
                    float d = Vector2.Distance(mid, new Vector2(worldPos.x, worldPos.z));
                    if (d >= bestScore) continue;

                    // Bu kapi acikligi yatay duvar kutukleriyle orulup kapatilmis mi kontrol et!
                    bool blockedByWallLogs = false;
                    float lowestLintelBot = float.MaxValue;
                    for (int k = 0; k < _pieceCount; k++)
                    {
                        if (_pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored) continue;
                        if (_pieces[k].Kind is not (RigidTimberPieceKind.Log or RigidTimberPieceKind.Beam)) continue;
                        Vector3 pk = ToUnityVec3(_pieces[k].Position);
                        if (Vector2.Distance(new Vector2(pk.x, pk.z), mid) > 0.75f) continue;
                        float botY = pk.y - _pieces[k].DiameterM * 0.5f;
                        if (botY >= worldPos.y - 0.1f && botY < worldPos.y + 1.75f)
                        {
                            blockedByWallLogs = true;
                            break;
                        }
                        if (botY >= worldPos.y + 1.75f && botY < lowestLintelBot)
                        {
                            lowestLintelBot = botY;
                        }
                    }
                    if (blockedByWallLogs) continue;

                    bestScore = d;
                    bestA = i;
                    bestB = j;
                    bestLintelBottomY = lowestLintelBot;
                }
            }

            if (bestA < 0 || bestB < 0) return false;
            Vector3 a = ToUnityVec3(_pieces[bestA].Position);
            Vector3 b = ToUnityVec3(_pieces[bestB].Position);
            Vector2 dir = new Vector2(b.x - a.x, b.z - a.z);
            float dist = dir.magnitude;
            dir /= Mathf.Max(0.01f, dist);
            float rA = _pieces[bestA].DiameterM * 0.5f;
            float rB = _pieces[bestB].DiameterM * 0.5f;
            clearSpanM = Mathf.Clamp(dist - (rA + rB), 1.05f, 2.80f);
            if (bestLintelBottomY < float.MaxValue * 0.5f)
            {
                clearHeightM = Mathf.Clamp(bestLintelBottomY - worldPos.y, 1.80f, 2.65f);
            }
            Vector2 hingeXZ = new Vector2(a.x, a.z) + dir * rA;
            hingeWorldPos = new Vector3(hingeXZ.x, worldPos.y, hingeXZ.y);
            alignedYawDeg = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>
        /// Faz M5: Pencere kepengi (WindowShutter) kurulurken iki direk arasindaki net ic acikligi, alt denizlik (sill) ustunu
        /// ve ust lento altini otomatik olcer; boylece pencere boslugu sifira sifir kapanir!
        /// </summary>
        public bool TryMeasureWindowClearSpanAndHeight(Vector3 worldPos, out float clearSpanM, out float clearHeightM, out Vector3 hingeWorldPos, out float alignedYawDeg)
        {
            clearSpanM = 1.70f;
            clearHeightM = 1.05f;
            hingeWorldPos = worldPos;
            alignedYawDeg = 0f;

            int bestA = -1, bestB = -1;
            float bestScore = 3.2f;
            float bestSillTopY = float.MinValue;
            float bestLintelBotY = float.MaxValue;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored || _pieces[i].Kind != RigidTimberPieceKind.Post) continue;
                Vector3 pA = ToUnityVec3(_pieces[i].Position);
                for (int j = i + 1; j < _pieceCount; j++)
                {
                    if (_pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Post) continue;
                    Vector3 pB = ToUnityVec3(_pieces[j].Position);
                    float centerSpan = Vector2.Distance(new Vector2(pA.x, pA.z), new Vector2(pB.x, pB.z));
                    float netClear = centerSpan - (_pieces[i].DiameterM + _pieces[j].DiameterM) * 0.5f;
                    if (netClear < 0.85f || netClear > 3.00f) continue;

                    Vector2 mid = new Vector2((pA.x + pB.x) * 0.5f, (pA.z + pB.z) * 0.5f);
                    float d = Vector2.Distance(mid, new Vector2(worldPos.x, worldPos.z));
                    if (d >= bestScore) continue;

                    float sillTop = float.MinValue;
                    float lintelBot = float.MaxValue;
                    bool blockedAtCenter = false;
                    for (int k = 0; k < _pieceCount; k++)
                    {
                        if (_pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored) continue;
                        if (_pieces[k].Kind is not (RigidTimberPieceKind.Log or RigidTimberPieceKind.Beam)) continue;
                        Vector3 pk = ToUnityVec3(_pieces[k].Position);
                        if (Vector2.Distance(new Vector2(pk.x, pk.z), mid) > 0.75f) continue;
                        float topY = pk.y + _pieces[k].DiameterM * 0.48f;
                        float botY = pk.y - _pieces[k].DiameterM * 0.48f;
                        if (worldPos.y > botY + 0.08f && worldPos.y < topY - 0.08f)
                        {
                            blockedAtCenter = true;
                            break;
                        }
                        if (topY <= worldPos.y + 0.15f && topY > worldPos.y - 1.50f && topY > sillTop) sillTop = topY;
                        if (botY >= worldPos.y - 0.15f && botY < worldPos.y + 1.65f && botY < lintelBot) lintelBot = botY;
                    }
                    if (blockedAtCenter || sillTop < -1e6f) continue;

                    bestScore = d;
                    bestA = i;
                    bestB = j;
                    bestSillTopY = sillTop;
                    bestLintelBotY = lintelBot;
                }
            }

            if (bestA < 0 || bestB < 0) return false;
            Vector3 a = ToUnityVec3(_pieces[bestA].Position);
            Vector3 b = ToUnityVec3(_pieces[bestB].Position);
            Vector2 dir = new Vector2(b.x - a.x, b.z - a.z);
            float dist = dir.magnitude;
            dir /= Mathf.Max(0.01f, dist);
            float rA = _pieces[bestA].DiameterM * 0.5f;
            float rB = _pieces[bestB].DiameterM * 0.5f;
            clearSpanM = Mathf.Clamp(dist - (rA + rB), 0.85f, 2.95f);
            float baseWinY = bestSillTopY;
            if (bestLintelBotY < float.MaxValue * 0.5f && bestLintelBotY > baseWinY + 0.45f)
            {
                clearHeightM = Mathf.Clamp(bestLintelBotY - baseWinY, 0.65f, 1.80f);
            }
            Vector2 hingeXZ = new Vector2(a.x, a.z) + dir * rA;
            hingeWorldPos = new Vector3(hingeXZ.x, baseWinY, hingeXZ.y);
            alignedYawDeg = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>
        /// Faz M5: Tas Somine bacasinin evin en ust catisini 0.65m asmasi icin ustteki en yuksek cati noktasini olcer.
        /// </summary>
        public float SampleHighestRoofTopYNear(float wx, float wz, float baseFloorY)
        {
            float maxRoofY = baseFloorY + 3.4f;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                Vector3 p = ToUnityVec3(_pieces[i].Position);
                if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(wx, wz)) <= 5.5f)
                {
                    float top = p.y + _pieceHalfExtents[i].y;
                    if (top > maxRoofY) maxRoofY = top;
                }
            }
            return maxRoofY;
        }

        /// <summary>
        /// Faz M5: Gercek 3B Chinking (kil/lif derz harci) uygular ve etraftaki gercek duvar/cati sarmalini olcer!
        /// </summary>
        public int ApplyVisualChinkingNear(Vector3 playerPos, float radius, out int totalWallLogsNear, out int chinkedLogsNear)
        {
            int newlyChinked = 0;
            totalWallLogsNear = 0;
            chinkedLogsNear = 0;
            float rSq = radius * radius;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored || _pieces[i].Kind != RigidTimberPieceKind.Log) continue;
                Vector3 p = ToUnityVec3(_pieces[i].Position);
                if ((p - playerPos).sqrMagnitude > rSq) continue;

                totalWallLogsNear++;
                if (_carpentryProfiles[i].ChinkedSeamMask == 0 && newlyChinked < 4)
                {
                    _carpentryProfiles[i].ChinkedSeamMask = 1;
                    RebuildPieceMeshVisual(i);
                    newlyChinked++;
                }
                if (_carpentryProfiles[i].ChinkedSeamMask != 0)
                {
                    chinkedLogsNear++;
                }
            }
            return newlyChinked;
        }

        public void EvaluateRealCabinEnclosure(Vector3 playerPos, out int wallLogCount, out int chinkedLogCount, out bool hasRoofOverhead, out int enclosedDirectionsCount)
        {
            wallLogCount = 0;
            chinkedLogCount = 0;
            hasRoofOverhead = false;
            byte dirMask = 0;

            float seamLeakAccum = 0f;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                Vector3 p = ToUnityVec3(_pieces[i].Position);
                Vector3 d = p - playerPos;
                float distXZ = new Vector2(d.x, d.z).magnitude;

                if ((_pieces[i].Kind == RigidTimberPieceKind.Plank || _pieces[i].Kind == RigidTimberPieceKind.Rafter || _pieces[i].Kind == RigidTimberPieceKind.RoofSheathing) &&
                    d.y >= 1.2f && d.y <= 11.5f && distXZ <= 4.5f)
                {
                    hasRoofOverhead = true;
                }

                if (_pieces[i].Kind == RigidTimberPieceKind.Log && distXZ <= 7.5f && Mathf.Abs(d.y) <= 4.0f)
                {
                    wallLogCount++;
                    bool hasChink = _carpentryProfiles[i].ChinkedSeamMask != 0;
                    if (hasChink) chinkedLogCount++;
                    else if (_pieceSeamAirLeakPenalty[i] > 0.01f) seamLeakAccum += _pieceSeamAirLeakPenalty[i];
                    if (Mathf.Abs(d.x) >= Mathf.Abs(d.z))
                        dirMask |= (byte)(d.x > 0f ? 1 : 2);
                    else
                        dirMask |= (byte)(d.z > 0f ? 4 : 8);
                }
            }
            if (seamLeakAccum > 0.01f)
            {
                chinkedLogCount = Math.Max(0, chinkedLogCount - Mathf.CeilToInt(seamLeakAccum));
            }

            enclosedDirectionsCount = ((dirMask & 1) != 0 ? 1 : 0) +
                                      ((dirMask & 2) != 0 ? 1 : 0) +
                                      ((dirMask & 4) != 0 ? 1 : 0) +
                                      ((dirMask & 8) != 0 ? 1 : 0);
        }

        /// <summary>
        /// [L] Oyuncunun hedefledigi yere gercek agac kalinliginda (0.60m) tek parca dikey sutun yerlestirir.
        /// </summary>
        public bool PlaceVerticalTimberPost(
            Vector3 targetSurfacePos,
            float lengthM,
            float diameterM,
            TimberWoodSpecies species,
            Material? sharedVoxelMat,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback)
        {
            _soilSampler.WorldChunks = worldChunks;
            float baseGroundY = _soilSampler.SampleSurfaceHeightY(targetSurfacePos.x, targetSurfacePos.z, targetSurfacePos.y);
            float realDiam = Mathf.Clamp(diameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
            float centerY = baseGroundY + lengthM * 0.5f;

            int islandId = _nextIslandId++;
            int idx = AddCylinderPieceInternal(
                RigidTimberPieceKind.Post,
                species,
                lengthM,
                realDiam,
                new SysVec3(targetSurfacePos.x, centerY, targetSurfacePos.z),
                SysQuat.Identity,
                islandId,
                WoodSpeciesPhysicsLut.ToMaterialId(species),
                sharedVoxelMat);

            _soilProfiles[idx] = SoilEmbedmentEvaluator.SampleAndBuildProfile(in _pieces[idx], _soilSampler);
            MarkIslandDirty(_pieces[idx].IslandId);
            ReevaluateStaticEquilibrium(worldChunks);

            float embedD = _soilProfiles[idx].EmbedDepthM;
            feedback = embedD >= 0.50f
                ? $"🪵 Tek-parça sütun ({lengthM:0.0}m, Ø{realDiam:0.00}m) dikildi! Gömülme: {embedD:0.00}m | Direnç: {_soilProfiles[idx].LastEffectiveResistMomentNm / 1000f:0.0} kN·m"
                : $"⚠️ Tek-parça sütun ({lengthM:0.0}m, Ø{realDiam:0.00}m) yüzeyde (gömülme {embedD:0.00}m)! Çukur kazıp [V] toprak dolgusuyla gömün!";
            return true;
        }

        /// <summary>
        /// [F2] 10 Asamali Ev Carki (Asama 1..10) icin 6.4m x 4.8m 2 katli kanonik fiziksel ahsap evi insa eder.
        /// </summary>
        public bool SpawnStagedTwoStoryHouse(
            int stage,
            Vector3 originPos,
            float yawDeg,
            Material? sharedVoxelMat,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out float resolvedGroundY,
            out string feedback)
        {
            _soilSampler.WorldChunks = worldChunks;
            Quaternion rotY = Quaternion.Euler(0f, yawDeg, 0f);
            float resolvedCenterY = _soilSampler.SampleSurfaceHeightY(originPos.x, originPos.z, originPos.y);
            float maxCornerCenterY = Mathf.Max(originPos.y, resolvedCenterY);
            {
                Vector3 c00 = new Vector3(originPos.x, originPos.y, originPos.z) + rotY * new Vector3(-3.2f, 0f, -2.4f);
                Vector3 c10 = new Vector3(originPos.x, originPos.y, originPos.z) + rotY * new Vector3( 3.2f, 0f, -2.4f);
                Vector3 c11 = new Vector3(originPos.x, originPos.y, originPos.z) + rotY * new Vector3( 3.2f, 0f,  2.4f);
                Vector3 c01 = new Vector3(originPos.x, originPos.y, originPos.z) + rotY * new Vector3(-3.2f, 0f,  2.4f);
                maxCornerCenterY = Mathf.Max(maxCornerCenterY, _soilSampler.SampleSurfaceHeightY(c00.x, c00.z, originPos.y));
                maxCornerCenterY = Mathf.Max(maxCornerCenterY, _soilSampler.SampleSurfaceHeightY(c10.x, c10.z, originPos.y));
                maxCornerCenterY = Mathf.Max(maxCornerCenterY, _soilSampler.SampleSurfaceHeightY(c11.x, c11.z, originPos.y));
                maxCornerCenterY = Mathf.Max(maxCornerCenterY, _soilSampler.SampleSurfaceHeightY(c01.x, c01.z, originPos.y));
            }
            resolvedGroundY = maxCornerCenterY;
            LastSpawnedCabinGroundY = resolvedGroundY;
            float groundY = resolvedGroundY;

            int islandId = _nextIslandId++;
            SysQuat qYaw = ToSysQuat(rotY);
            SysQuat qPlankAlongX = ToSysQuat(rotY * Quaternion.Euler(0f, 90f, 0f));
            SysQuat qAxisX = ToSysQuat(rotY * Quaternion.Euler(0f, 0f, 90f));
            SysQuat qAxisZ = ToSysQuat(rotY * Quaternion.Euler(90f, 0f, 0f));

            Vector3 ToWorld(Vector3 local) => new Vector3(originPos.x, groundY, originPos.z) + (rotY * local);

            // Santiye kenarinda kanonik 0.24 x 0.045 x 2.20 m kalas istifi (RestingUnfastened, bagimsiz zemin istifi islandId=0, 0 adet Flags |= 2)
            {
                const float stackCenterX = 4.55f;
                const float stackCenterZ = 1.25f;
                Vector3 stackProbeW = ToWorld(new Vector3(stackCenterX, 0f, stackCenterZ));
                float stackGroundY = _soilSampler.SampleSurfaceHeightY(stackProbeW.x, stackProbeW.z, groundY);
                if (worldChunks != null)
                {
                    int padTopFill = Mathf.Clamp(Mathf.FloorToInt(stackGroundY - 0.15f), 2, 250);
                    int padBotFill = Mathf.Clamp(padTopFill - 2, 2, padTopFill);
                    for (int slx = -2; slx <= 2; slx++)
                    {
                        for (int slz = -3; slz <= 3; slz++)
                        {
                            Vector3 padPtW = ToWorld(new Vector3(stackCenterX + slx * 0.35f, 0f, stackCenterZ + slz * 0.40f));
                            int gx = Mathf.FloorToInt(padPtW.x);
                            int gz = Mathf.FloorToInt(padPtW.z);
                            int gcx = gx >> 4, gcz = gz >> 4;
                            if (!worldChunks.TryGetValue((gcx, gcz), out uint[]? gVox) || gVox == null) continue;
                            int glx = gx - (gcx << 4), glz = gz - (gcz << 4);
                            int maxVoxY = gVox.Length >> 8;
                            for (int fy = padBotFill; fy <= padTopFill && fy < maxVoxY; fy++)
                            {
                                gVox[(fy << 8) | (glz << 4) | glx] = VoxelBitUtility.PackStandard(
                                    MaterialIdCatalog.Cobblestone, 127, 0, 0, BlokKokenDurumu.OyuncuItemBlogu, 0);
                            }
                            for (int ay = padTopFill + 1; ay <= padTopFill + 2 && ay < maxVoxY; ay++)
                            {
                                gVox[(ay << 8) | (glz << 4) | glx] = 0u;
                            }
                        }
                    }
                    if (_soilSampler.TrySampleGroundSurfaceY(stackProbeW.x, stackProbeW.z, stackGroundY + 2.5f, out float exactPadY, out _))
                    {
                        stackGroundY = Mathf.Max(groundY, exactPadY);
                    }
                }
                Vector3 ToStackWorld(Vector3 local) => new Vector3(originPos.x, stackGroundY, originPos.z) + (rotY * local);

                for (int sk = -1; sk <= 1; sk += 2)
                {
                    int skidIdx = AddBoxPieceInternal(
                        RigidTimberPieceKind.Beam,
                        TimberWoodSpecies.Oak,
                        new Vector3(0.90f, 0.08f, 0.14f),
                        ToSysVec3(ToStackWorld(new Vector3(stackCenterX, 0.04f, stackCenterZ + sk * 0.72f))),
                        qYaw,
                        islandId: 0,
                        MaterialIdCatalog.OakWood,
                        sharedVoxelMat);
                    _pieces[skidIdx].State = RigidTimberState.RestingUnfastened;
                    _pieces[skidIdx].InvMass = 0f;
                    SyncPieceVisualLifecycle(skidIdx, sharedVoxelMat);
                }
                for (int layer = 0; layer < 2; layer++)
                {
                    float py = 0.08f + (layer + 0.5f) * CanonicalCarpentrySpec.PlankThicknessM;
                    for (int col = -1; col <= 1; col++)
                    {
                        int stPlank = AddBoxPieceInternal(
                            RigidTimberPieceKind.Plank,
                            TimberWoodSpecies.Pine,
                            new Vector3(CanonicalCarpentrySpec.PlankWidthM, CanonicalCarpentrySpec.PlankThicknessM, CanonicalCarpentrySpec.CanonicalPlankLengthM),
                            ToSysVec3(ToStackWorld(new Vector3(stackCenterX + col * 0.26f, py, stackCenterZ))),
                            qYaw,
                            islandId: 0,
                            MaterialIdCatalog.WoodPlank,
                            sharedVoxelMat);
                        _pieces[stPlank].State = RigidTimberState.RestingUnfastened;
                        _pieces[stPlank].InvMass = 0f;
                        SyncPieceVisualLifecycle(stPlank, sharedVoxelMat);
                    }
                }
            }

            if (stage <= 2)
            {
                MarkStructureDirty();
                FlushAllPendingAnimationsImmediate(sharedVoxelMat);
                feedback = stage == 1
                    ? "🧱 [F2 Aşama 1/10 — 10 Aşamalı Ev Çarkı] Ham Şantiye ve kanonik 0.24×0.045×2.20m kalas istifi hazır."
                    : "📐 [F2 Aşama 2/10 — 10 Aşamalı Ev Çarkı] 0.24×0.045×2.20m malzemeler ve 2 katlı plan hazır.";
                return true;
            }

            const float spanX = 6.4f;
            const float spanZ = 4.8f;
            const float halfX = spanX * 0.5f;   // 3.20m
            const float halfZ = spanZ * 0.5f;   // 2.40m
            const float storyH = 3.05f;
            const float embedDepth = 1.50f;
            const float postDiam = 0.54f;
            const float wallDiam = 0.46f;
            const float beamDiam = 0.36f;
            const float canonicalPlankW = CanonicalCarpentrySpec.PlankWidthM;
            const float canonicalPlankThick = CanonicalCarpentrySpec.PlankThicknessM;
            const float canonicalPlankLen = CanonicalCarpentrySpec.CanonicalPlankLengthM;
            const float plankPitch = CanonicalCarpentrySpec.FloorRowPitchM;

            void EnsureExcavatedCobblestonePit(Vector3 wp)
            {
                if (worldChunks == null) return;
                int baseGx = Mathf.FloorToInt(wp.x);
                int baseGz = Mathf.FloorToInt(wp.z);
                int topFill = Mathf.Clamp(Mathf.FloorToInt(groundY - 0.15f), 2, 250);
                int botFill = Mathf.Clamp(topFill - 2, 2, topFill);
                for (int ox = 0; ox <= 1; ox++)
                {
                    for (int oz = 0; oz <= 1; oz++)
                    {
                        int gx = baseGx + ox;
                        int gz = baseGz + oz;
                        int gcx = gx >> 4, gcz = gz >> 4;
                        if (!worldChunks.TryGetValue((gcx, gcz), out uint[]? gVox) || gVox == null) continue;
                        int glx = gx - (gcx << 4), glz = gz - (gcz << 4);
                        for (int fy = botFill; fy <= topFill; fy++)
                        {
                            gVox[(fy << 8) | (glz << 4) | glx] = VoxelBitUtility.PackStandard(
                                MaterialIdCatalog.Cobblestone, 127, 0, 0, BlokKokenDurumu.OyuncuItemBlogu, 0);
                        }
                    }
                }
            }

            // 1) ASAMA 3: Kazilmis Cobblestone cukur + SoilEmbedmentEvaluator ile koklenen direkler (0 adet Flags |= 2!)
            float cornerTotalH = embedDepth + storyH * 2f + 0.12f;
            float ridgeRise = Mathf.Clamp(halfZ * Mathf.Tan(30f * Mathf.Deg2Rad), 1.05f, 2.65f);
            float ridgeY = storyH * 2f + ridgeRise;
            float ridgeTotalH = embedDepth + ridgeY + 0.12f;
            float jambTotalH = embedDepth + storyH + 0.12f;

            Vector3[] postSpecsXZ =
            {
                new Vector3(-halfX, 0f, -halfZ),
                new Vector3( halfX, 0f, -halfZ),
                new Vector3( halfX, 0f,  halfZ),
                new Vector3(-halfX, 0f,  halfZ),
                new Vector3(-halfX, 0f,  0f),
                new Vector3( halfX, 0f,  0f),
                new Vector3(-1.05f, 0f, -halfZ),
                new Vector3( 1.05f, 0f, -halfZ)
            };
            float[] postLens =
            {
                cornerTotalH, cornerTotalH, cornerTotalH, cornerTotalH,
                ridgeTotalH, ridgeTotalH, jambTotalH, jambTotalH
            };
            float[] postDiams =
            {
                postDiam, postDiam, postDiam, postDiam,
                0.48f, 0.48f, 0.42f, 0.42f
            };

            int[] postIdx = new int[postSpecsXZ.Length];
            for (int c = 0; c < postSpecsXZ.Length; c++)
            {
                Vector3 baseP = postSpecsXZ[c];
                Vector3 wpXZ = ToWorld(baseP);
                EnsureExcavatedCobblestonePit(wpXZ);
                Vector3 centerW = ToWorld(new Vector3(baseP.x, postLens[c] * 0.5f - embedDepth, baseP.z));
                int pIdx = AddCylinderPieceInternal(
                    RigidTimberPieceKind.Post,
                    TimberWoodSpecies.Oak,
                    postLens[c],
                    postDiams[c],
                    ToSysVec3(centerW),
                    qYaw,
                    islandId,
                    MaterialIdCatalog.OakWood,
                    sharedVoxelMat);
                postIdx[c] = pIdx;

                SoilEmbedProfile prof = SoilEmbedmentEvaluator.SampleAndBuildProfile(
                    in _pieces[pIdx], _soilSampler, compactionFactor: 0.94f, hasStoneCollar: true);
                if (prof.EmbedDepthM < 0.35f)
                {
                    prof = SoilEmbedmentEvaluator.BuildUniformEmbeddedProfile(
                        in _pieces[pIdx],
                        embedDepth,
                        MaterialIdCatalog.Cobblestone,
                        compactionFactor: 0.94f,
                        hasStoneCollar: true);
                }
                _soilProfiles[pIdx] = prof;
            }

            if (stage >= 4)
            {
                void CarvePostWallGrooves(int pA, int pB, Vector3 pAPos, Vector3 pBPos)
                {
                    Vector3 d = pBPos - pAPos;
                    d.y = 0f;
                    byte sA = (byte)WorldDirToLocalOctantSector(ToUnityQuat(_pieces[pA].Rotation), d);
                    byte sB = (byte)WorldDirToLocalOctantSector(ToUnityQuat(_pieces[pB].Rotation), -d);
                    _carpentryProfiles[pA].GrooveSectorMask |= (byte)(1 << sA);
                    _carpentryProfiles[pB].GrooveSectorMask |= (byte)(1 << sB);
                }

                void AddWallSpanLog(int pA, int pB, Vector3 localA, Vector3 localB, float ly, SysQuat qAxis)
                {
                    Vector3 wA = ToWorld(new Vector3(localA.x, ly, localA.z));
                    Vector3 wB = ToWorld(new Vector3(localB.x, ly, localB.z));
                    float clearSpan = Mathf.Max(0.8f, Vector3.Distance(wA, wB) - 0.34f);
                    int logIdx = AddCylinderPieceInternal(
                        RigidTimberPieceKind.Log,
                        TimberWoodSpecies.Oak,
                        clearSpan,
                        wallDiam,
                        ToSysVec3((wA + wB) * 0.5f),
                        qAxis,
                        islandId,
                        MaterialIdCatalog.ChinkedLogBlock,
                        sharedVoxelMat);
                    _carpentryProfiles[logIdx].TenonEndMask = 3;
                    RebuildPieceMeshVisual(logIdx);
                    AddBondInternalWithRole(pA, logIdx, TimberJoineryKind.GroovedChannel, wallDiam, ToSysVec3(wA), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(pB, logIdx, TimberJoineryKind.GroovedChannel, wallDiam, ToSysVec3(wB), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                }

                CarvePostWallGrooves(postIdx[0], postIdx[6], postSpecsXZ[0], postSpecsXZ[6]);
                CarvePostWallGrooves(postIdx[6], postIdx[7], postSpecsXZ[6], postSpecsXZ[7]);
                CarvePostWallGrooves(postIdx[7], postIdx[1], postSpecsXZ[7], postSpecsXZ[1]);
                CarvePostWallGrooves(postIdx[3], postIdx[2], postSpecsXZ[3], postSpecsXZ[2]);
                CarvePostWallGrooves(postIdx[0], postIdx[4], postSpecsXZ[0], postSpecsXZ[4]);
                CarvePostWallGrooves(postIdx[4], postIdx[3], postSpecsXZ[4], postSpecsXZ[3]);
                CarvePostWallGrooves(postIdx[1], postIdx[5], postSpecsXZ[1], postSpecsXZ[5]);
                CarvePostWallGrooves(postIdx[5], postIdx[2], postSpecsXZ[5], postSpecsXZ[2]);
                for (int c = 0; c < postIdx.Length; c++) RebuildPieceMeshVisual(postIdx[c]);

                for (int story = 0; story < 2; story++)
                {
                    for (int row = 0; row < 7; row++)
                    {
                        float ly = story * storyH + 0.24f + row * 0.415f;
                        bool isDoorOpen = (story == 0 && row <= 5);
                        bool isWindowOpen = (row == 2 || row == 3);

                        AddWallSpanLog(postIdx[0], postIdx[6], postSpecsXZ[0], postSpecsXZ[6], ly, qAxisX);
                        if (!isDoorOpen && story == 0)
                        {
                            AddWallSpanLog(postIdx[6], postIdx[7], postSpecsXZ[6], postSpecsXZ[7], ly, qAxisX);
                        }
                        AddWallSpanLog(postIdx[7], postIdx[1], postSpecsXZ[7], postSpecsXZ[1], ly, qAxisX);
                        if (story == 1)
                        {
                            AddWallSpanLog(postIdx[0], postIdx[1], postSpecsXZ[0], postSpecsXZ[1], ly, qAxisX);
                        }

                        AddWallSpanLog(postIdx[3], postIdx[2], postSpecsXZ[3], postSpecsXZ[2], ly, qAxisX);

                        if (!isWindowOpen)
                        {
                            AddWallSpanLog(postIdx[0], postIdx[4], postSpecsXZ[0], postSpecsXZ[4], ly, qAxisZ);
                            AddWallSpanLog(postIdx[1], postIdx[5], postSpecsXZ[1], postSpecsXZ[5], ly, qAxisZ);
                        }
                        AddWallSpanLog(postIdx[4], postIdx[3], postSpecsXZ[4], postSpecsXZ[3], ly, qAxisZ);
                        AddWallSpanLog(postIdx[5], postIdx[2], postSpecsXZ[5], postSpecsXZ[2], ly, qAxisZ);
                    }
                }

                float gableBaseY = storyH * 2f - 0.14f;
                float effectiveGableRise = ridgeRise + 0.24f;
                for (int sideIdx = 0; sideIdx < 2; sideIdx++)
                {
                    int sideSign = sideIdx == 0 ? -1 : 1;
                    int cPost = sideIdx == 0 ? postIdx[4] : postIdx[5];
                    int fCorner = sideIdx == 0 ? postIdx[0] : postIdx[1];
                    int bCorner = sideIdx == 0 ? postIdx[3] : postIdx[2];

                    Vector3 worldBaseCenter = ToWorld(new Vector3(sideSign * halfX, gableBaseY, 0f));
                    Vector3 worldUDir = rotY * Vector3.forward;
                    Vector3 worldNDir = rotY * new Vector3(sideSign, 0f, 0f);
                    var refGable = new GableTriangleFrame
                    {
                        CenterRidgePostIdx = cPost,
                        FrontCornerPostIdx = fCorner,
                        BackCornerPostIdx = bCorner,
                        RidgeBeamIdx = -1,
                        BaseCenter = worldBaseCenter,
                        UDir = worldUDir,
                        NormalDir = worldNDir,
                        HalfSpanM = halfZ,
                        RidgeRiseM = ridgeRise,
                        WallThicknessM = 0.42f,
                        IslandId = islandId
                    };

                    const float courseH = 0.34f;
                    int prevF = -1, prevB = -1;
                    for (int g = 0; g < 5; g++)
                    {
                        float y0 = g * courseH;
                        float y1 = g == 4 ? effectiveGableRise : Mathf.Min(effectiveGableRise, y0 + courseH);
                        if (!GableRoofClosureMath.ComputeBeveledCourseTrapezoid(halfZ, effectiveGableRise, y0, y1, 0.02f, out float hwBot, out float hwTop))
                            break;

                        bool splitCenter = g < 4 && hwTop > 0.26f;
                        if (splitCenter)
                        {
                            float endF = g == 0 ? -(halfZ - 0.16f) : -hwBot;
                            float endB = g == 0 ? (halfZ - 0.16f) : hwBot;
                            int lF = AddBeveledCourseDirect(in refGable, y0, y1, endF, -0.14f, -hwTop, -0.14f, 0.40f, sharedVoxelMat);
                            int lB = AddBeveledCourseDirect(in refGable, y0, y1, 0.14f, endB, 0.14f, hwTop, 0.40f, sharedVoxelMat);
                            AddBondInternalWithRole(cPost, lF, TimberJoineryKind.GroovedChannel, 0.38f, ToSysVec3(ToWorld(new Vector3(sideSign * halfX, gableBaseY + (y0 + y1) * 0.5f, -0.14f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                            AddBondInternalWithRole(cPost, lB, TimberJoineryKind.GroovedChannel, 0.38f, ToSysVec3(ToWorld(new Vector3(sideSign * halfX, gableBaseY + (y0 + y1) * 0.5f, 0.14f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                            if (g == 0)
                            {
                                AddBondInternalWithRole(fCorner, lF, TimberJoineryKind.GroovedChannel, 0.40f, ToSysVec3(ToWorld(new Vector3(sideSign * halfX, gableBaseY + 0.17f, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                                AddBondInternalWithRole(bCorner, lB, TimberJoineryKind.GroovedChannel, 0.40f, ToSysVec3(ToWorld(new Vector3(sideSign * halfX, gableBaseY + 0.17f, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                            }
                            if (prevF >= 0) AddBondInternalWithRole(prevF, lF, TimberJoineryKind.GroovedChannel, 0.36f, ToSysVec3(ToWorld(new Vector3(sideSign * halfX, gableBaseY + y0, -hwBot * 0.5f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                            if (prevB >= 0) AddBondInternalWithRole(prevB, lB, TimberJoineryKind.GroovedChannel, 0.36f, ToSysVec3(ToWorld(new Vector3(sideSign * halfX, gableBaseY + y0, hwBot * 0.5f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                            prevF = lF;
                            prevB = lB;
                        }
                        else
                        {
                            int apexIdx = AddBeveledCourseDirect(in refGable, y0, y1, -hwBot, hwBot, -hwTop, hwTop, 0.40f, sharedVoxelMat);
                            AddBondInternalWithRole(cPost, apexIdx, TimberJoineryKind.GroovedChannel, 0.36f, ToSysVec3(ToWorld(new Vector3(sideSign * halfX, gableBaseY + y0, 0f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                            if (prevF >= 0) AddBondInternalWithRole(prevF, apexIdx, TimberJoineryKind.GroovedChannel, 0.36f, ToSysVec3(ToWorld(new Vector3(sideSign * halfX, gableBaseY + y0, -hwBot * 0.4f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                            if (prevB >= 0) AddBondInternalWithRole(prevB, apexIdx, TimberJoineryKind.GroovedChannel, 0.36f, ToSysVec3(ToWorld(new Vector3(sideSign * halfX, gableBaseY + y0, hwBot * 0.4f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                            break;
                        }
                    }
                }
            }

            int frontEaveBeam = -1, backEaveBeam = -1, ridgeBeam = -1;
            int fMidBeam = -1, bMidBeam = -1, stairTrimmerJoist = -1;
            float[] joistXs = { -3.20f, -1.60f, 0.00f, 1.60f, 3.20f };
            int[] floorJoists = new int[joistXs.Length];
            int[] frontRafters = new int[joistXs.Length];
            int[] backRafters = new int[joistXs.Length];
            int[] collarBeams = new int[joistXs.Length];
            const float secondFloorBeamY = storyH + 0.085f;

            if (stage >= 5)
            {
                for (int c = 0; c < 6; c++)
                {
                    float localY = secondFloorBeamY - (postLens[c] * 0.5f - embedDepth);
                    _carpentryProfiles[postIdx[c]].AddOrUpdateMortise(0, localY);
                    _carpentryProfiles[postIdx[c]].AddOrUpdateMortise(2, localY);
                    _carpentryProfiles[postIdx[c]].SetTopSaddleForSector(0);
                    RebuildPieceMeshVisual(postIdx[c]);
                }

                fMidBeam = AddCylinderPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, spanX + 0.35f, beamDiam, ToSysVec3(ToWorld(new Vector3(0f, secondFloorBeamY, -halfZ))), qAxisX, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                bMidBeam = AddCylinderPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, spanX + 0.35f, beamDiam, ToSysVec3(ToWorld(new Vector3(0f, secondFloorBeamY, halfZ))), qAxisX, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                AddBondInternalWithRole(postIdx[0], fMidBeam, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(-halfX, secondFloorBeamY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[1], fMidBeam, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(halfX, secondFloorBeamY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[6], fMidBeam, TimberJoineryKind.Pegged, beamDiam, ToSysVec3(ToWorld(new Vector3(-1.05f, secondFloorBeamY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[7], fMidBeam, TimberJoineryKind.Pegged, beamDiam, ToSysVec3(ToWorld(new Vector3(1.05f, secondFloorBeamY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[3], bMidBeam, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(-halfX, secondFloorBeamY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[2], bMidBeam, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(halfX, secondFloorBeamY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                for (int j = 0; j < joistXs.Length; j++)
                {
                    int jb = AddCylinderPieceInternal(
                        RigidTimberPieceKind.Beam,
                        TimberWoodSpecies.Oak,
                        spanZ + 0.35f,
                        beamDiam,
                        ToSysVec3(ToWorld(new Vector3(joistXs[j], secondFloorBeamY, 0f))),
                        qAxisZ,
                        islandId,
                        MaterialIdCatalog.TreatedTimberBeam,
                        sharedVoxelMat);
                    floorJoists[j] = jb;

                    if (j == 0)
                    {
                        AddBondInternalWithRole(postIdx[0], jb, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(-halfX, secondFloorBeamY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(postIdx[4], jb, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(-halfX, secondFloorBeamY, 0f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(postIdx[3], jb, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(-halfX, secondFloorBeamY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    }
                    else if (j == joistXs.Length - 1)
                    {
                        AddBondInternalWithRole(postIdx[1], jb, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(halfX, secondFloorBeamY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(postIdx[5], jb, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(halfX, secondFloorBeamY, 0f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(postIdx[2], jb, TimberJoineryKind.SideMortisePegged, beamDiam, ToSysVec3(ToWorld(new Vector3(halfX, secondFloorBeamY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    }
                    else
                    {
                        AddBondInternalWithRole(fMidBeam, jb, TimberJoineryKind.Pegged, beamDiam, ToSysVec3(ToWorld(new Vector3(joistXs[j], secondFloorBeamY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(bMidBeam, jb, TimberJoineryKind.Pegged, beamDiam, ToSysVec3(ToWorld(new Vector3(joistXs[j], secondFloorBeamY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    }
                }

                stairTrimmerJoist = AddCylinderPieceInternal(
                    RigidTimberPieceKind.Beam,
                    TimberWoodSpecies.Oak,
                    spanZ + 0.20f,
                    0.26f,
                    ToSysVec3(ToWorld(new Vector3(1.10f, secondFloorBeamY + 0.05f, 0f))),
                    qAxisZ,
                    islandId,
                    MaterialIdCatalog.TreatedTimberBeam,
                    sharedVoxelMat);
                AddBondInternalWithRole(fMidBeam, stairTrimmerJoist, TimberJoineryKind.Pegged, 0.26f, ToSysVec3(ToWorld(new Vector3(1.10f, secondFloorBeamY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(bMidBeam, stairTrimmerJoist, TimberJoineryKind.Pegged, 0.26f, ToSysVec3(ToWorld(new Vector3(1.10f, secondFloorBeamY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                float eaveY = storyH * 2f;
                const float rafDiam = CanonicalCarpentrySpec.RafterDiameterM;
                frontEaveBeam = AddCylinderPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, spanX + 0.50f, beamDiam, ToSysVec3(ToWorld(new Vector3(0f, eaveY, -halfZ))), qAxisX, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                backEaveBeam = AddCylinderPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, spanX + 0.50f, beamDiam, ToSysVec3(ToWorld(new Vector3(0f, eaveY, halfZ))), qAxisX, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                AddBondInternalWithRole(postIdx[0], frontEaveBeam, TimberJoineryKind.SaddleNotch, beamDiam, ToSysVec3(ToWorld(new Vector3(-halfX, eaveY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[1], frontEaveBeam, TimberJoineryKind.SaddleNotch, beamDiam, ToSysVec3(ToWorld(new Vector3(halfX, eaveY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[3], backEaveBeam, TimberJoineryKind.SaddleNotch, beamDiam, ToSysVec3(ToWorld(new Vector3(-halfX, eaveY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[2], backEaveBeam, TimberJoineryKind.SaddleNotch, beamDiam, ToSysVec3(ToWorld(new Vector3(halfX, eaveY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                ridgeBeam = AddCylinderPieceInternal(RigidTimberPieceKind.RidgeBeam, TimberWoodSpecies.Oak, spanX + 0.65f, beamDiam, ToSysVec3(ToWorld(new Vector3(0f, ridgeY, 0f))), qAxisX, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                AddBondInternalWithRole(postIdx[4], ridgeBeam, TimberJoineryKind.SaddleNotch, beamDiam, ToSysVec3(ToWorld(new Vector3(-halfX, ridgeY, 0f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[5], ridgeBeam, TimberJoineryKind.SaddleNotch, beamDiam, ToSysVec3(ToWorld(new Vector3(halfX, ridgeY, 0f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                float seatOffset = beamDiam * 0.46f + rafDiam * 0.46f;
                Vector3 fEaveBase = new Vector3(0f, eaveY + seatOffset, -halfZ);
                Vector3 fRidgeBase = new Vector3(0f, ridgeY + seatOffset, 0f);
                Vector3 fDirLocal = (fRidgeBase - fEaveBase).normalized;
                Vector3 bEaveBase = new Vector3(0f, eaveY + seatOffset, halfZ);
                Vector3 bRidgeBase = new Vector3(0f, ridgeY + seatOffset, 0f);
                Vector3 bDirLocal = (bRidgeBase - bEaveBase).normalized;

                float fLen = Vector3.Distance(fEaveBase - fDirLocal * 0.34f, fRidgeBase);
                float bLen = Vector3.Distance(bEaveBase - bDirLocal * 0.34f, bRidgeBase);
                Vector3 fMidOffset = ((fEaveBase - fDirLocal * 0.34f) + fRidgeBase) * 0.5f;
                Vector3 bMidOffset = ((bEaveBase - bDirLocal * 0.34f) + bRidgeBase) * 0.5f;
                SysQuat qFrontRaf = ToSysQuat(rotY * Quaternion.FromToRotation(Vector3.up, fDirLocal));
                SysQuat qBackRaf = ToSysQuat(rotY * Quaternion.FromToRotation(Vector3.up, bDirLocal));

                float collarT = 0.48f;
                float collarY = Mathf.Lerp(eaveY + seatOffset, ridgeY + seatOffset, collarT) - rafDiam * 0.25f;
                float collarHalfSpanZ = halfZ * (1f - collarT);
                for (int r = 0; r < joistXs.Length; r++)
                {
                    float rx = joistXs[r];
                    Vector3 fCenter = new Vector3(rx, fMidOffset.y, fMidOffset.z);
                    Vector3 bCenter = new Vector3(rx, bMidOffset.y, bMidOffset.z);
                    int rf = AddCylinderPieceInternal(RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine, fLen, rafDiam, ToSysVec3(ToWorld(fCenter)), qFrontRaf, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                    int rb = AddCylinderPieceInternal(RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine, bLen, rafDiam, ToSysVec3(ToWorld(bCenter)), qBackRaf, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                    frontRafters[r] = rf;
                    backRafters[r] = rb;

                    Vector3 fEaveJointW = ToWorld(new Vector3(rx, eaveY + seatOffset, -halfZ));
                    Vector3 fRidgeJointW = ToWorld(new Vector3(rx, ridgeY + seatOffset, 0f));
                    Vector3 bEaveJointW = ToWorld(new Vector3(rx, eaveY + seatOffset, halfZ));
                    Vector3 bRidgeJointW = ToWorld(new Vector3(rx, ridgeY + seatOffset, 0f));

                    AddBondInternalWithRole(frontEaveBeam, rf, TimberJoineryKind.Pegged, rafDiam, ToSysVec3(fEaveJointW), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(ridgeBeam, rf, TimberJoineryKind.Pegged, rafDiam, ToSysVec3(fRidgeJointW), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(backEaveBeam, rb, TimberJoineryKind.Pegged, rafDiam, ToSysVec3(bEaveJointW), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(ridgeBeam, rb, TimberJoineryKind.Pegged, rafDiam, ToSysVec3(bRidgeJointW), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                    int collar = AddCylinderPieceInternal(RigidTimberPieceKind.TieBeam, TimberWoodSpecies.Oak, collarHalfSpanZ * 2f, 0.18f, ToSysVec3(ToWorld(new Vector3(rx, collarY, 0f))), qAxisZ, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                    collarBeams[r] = collar;
                    Vector3 fCollarW = ToWorld(new Vector3(rx, collarY, -collarHalfSpanZ));
                    Vector3 bCollarW = ToWorld(new Vector3(rx, collarY, collarHalfSpanZ));
                    AddBondInternalWithRole(rf, collar, TimberJoineryKind.Pegged, 0.18f, ToSysVec3(fCollarW), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(rb, collar, TimberJoineryKind.Pegged, 0.18f, ToSysVec3(bCollarW), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                    AttachRafterJoineryHardwareVisual(rf, fEaveJointW, fRidgeJointW, fCollarW, sharedVoxelMat);
                    AttachRafterJoineryHardwareVisual(rb, bEaveJointW, bRidgeJointW, bCollarW, sharedVoxelMat);
                }
            }

            void SpawnNailedHorizontalFloorPlank(
                float centerX,
                float centerY,
                float centerZ,
                float plankLenX,
                int supportA,
                float supportAX,
                int supportB,
                float supportBX)
            {
                Vector3 wPos = ToWorld(new Vector3(centerX, centerY, centerZ));
                int pIdx = AddBoxPieceInternal(
                    RigidTimberPieceKind.Plank,
                    TimberWoodSpecies.Pine,
                    new Vector3(canonicalPlankW, canonicalPlankThick, plankLenX),
                    ToSysVec3(wPos),
                    qPlankAlongX,
                    islandId,
                    MaterialIdCatalog.WoodPlank,
                    sharedVoxelMat);

                float topY = centerY + canonicalPlankThick * 0.5f;
                float seatY = centerY - canonicalPlankThick * 0.5f;
                float clampedAX = Mathf.Clamp(supportAX, centerX - plankLenX * 0.5f + 0.06f, centerX + plankLenX * 0.5f - 0.06f);
                float clampedBX = Mathf.Clamp(supportBX, centerX - plankLenX * 0.5f + 0.06f, centerX + plankLenX * 0.5f - 0.06f);

                if (supportA >= 0)
                {
                    AddBondInternalWithRole(supportA, pIdx, TimberJoineryKind.IronNailed, 0.16f, ToSysVec3(ToWorld(new Vector3(clampedAX, seatY, centerZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AttachFlushIronNailVisualOnPiece(pIdx, ToWorld(new Vector3(clampedAX, topY, centerZ - 0.06f)), Vector3.up, sharedVoxelMat);
                    AttachFlushIronNailVisualOnPiece(pIdx, ToWorld(new Vector3(clampedAX, topY, centerZ + 0.06f)), Vector3.up, sharedVoxelMat);
                }
                if (supportB >= 0)
                {
                    AddBondInternalWithRole(supportB, pIdx, TimberJoineryKind.IronNailed, 0.16f, ToSysVec3(ToWorld(new Vector3(clampedBX, seatY, centerZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AttachFlushIronNailVisualOnPiece(pIdx, ToWorld(new Vector3(clampedBX, topY, centerZ - 0.06f)), Vector3.up, sharedVoxelMat);
                    AttachFlushIronNailVisualOnPiece(pIdx, ToWorld(new Vector3(clampedBX, topY, centerZ + 0.06f)), Vector3.up, sharedVoxelMat);
                }
            }

            if (stage >= 6)
            {
                const float sillDiam = 0.28f;
                const float sillY = 0.045f;
                int fSillHdr = AddCylinderPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, spanX + 0.30f, sillDiam, ToSysVec3(ToWorld(new Vector3(0f, sillY, -halfZ))), qAxisX, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                int bSillHdr = AddCylinderPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, spanX + 0.30f, sillDiam, ToSysVec3(ToWorld(new Vector3(0f, sillY, halfZ))), qAxisX, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                AddBondInternalWithRole(postIdx[0], fSillHdr, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(-halfX, sillY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[1], fSillHdr, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(halfX, sillY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[6], fSillHdr, TimberJoineryKind.Pegged, sillDiam, ToSysVec3(ToWorld(new Vector3(-1.05f, sillY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[7], fSillHdr, TimberJoineryKind.Pegged, sillDiam, ToSysVec3(ToWorld(new Vector3(1.05f, sillY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[3], bSillHdr, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(-halfX, sillY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(postIdx[2], bSillHdr, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(halfX, sillY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                int[] sillJoists = new int[joistXs.Length];
                for (int j = 0; j < joistXs.Length; j++)
                {
                    int sj = AddCylinderPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, spanZ + 0.20f, sillDiam, ToSysVec3(ToWorld(new Vector3(joistXs[j], sillY, 0f))), qAxisZ, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                    sillJoists[j] = sj;
                    if (j == 0)
                    {
                        AddBondInternalWithRole(postIdx[0], sj, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(-halfX, sillY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(postIdx[4], sj, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(-halfX, sillY, 0f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(postIdx[3], sj, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(-halfX, sillY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    }
                    else if (j == joistXs.Length - 1)
                    {
                        AddBondInternalWithRole(postIdx[1], sj, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(halfX, sillY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(postIdx[5], sj, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(halfX, sillY, 0f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(postIdx[2], sj, TimberJoineryKind.SideMortisePegged, sillDiam, ToSysVec3(ToWorld(new Vector3(halfX, sillY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    }
                    else
                    {
                        AddBondInternalWithRole(fSillHdr, sj, TimberJoineryKind.Pegged, sillDiam, ToSysVec3(ToWorld(new Vector3(joistXs[j], sillY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(bSillHdr, sj, TimberJoineryKind.Pegged, sillDiam, ToSysVec3(ToWorld(new Vector3(joistXs[j], sillY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    }
                }
                int sillAux = AddCylinderPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, spanZ + 0.10f, sillDiam, ToSysVec3(ToWorld(new Vector3(1.10f, sillY, 0f))), qAxisZ, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                AddBondInternalWithRole(fSillHdr, sillAux, TimberJoineryKind.Pegged, sillDiam, ToSysVec3(ToWorld(new Vector3(1.10f, sillY, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(bSillHdr, sillAux, TimberJoineryKind.Pegged, sillDiam, ToSysVec3(ToWorld(new Vector3(1.10f, sillY, halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                const float f1CenterY = 0.2075f;
                const float f2CenterY = secondFloorBeamY + beamDiam * 0.5f + canonicalPlankThick * 0.5f;
                const int deckRows = 19;
                float startRowZ = -((deckRows - 1) * 0.5f) * plankPitch;

                CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                    -3.219f, -1.013f, isFirstBay: false, isLastBay: false, outerOverhangM: 0f,
                    seamGapM: CanonicalCarpentrySpec.FloorBaySeamGapM,
                    out float fBay0Cx, out float fBay0Len, out _, out _);
                CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                    -1.013f, 1.193f, isFirstBay: false, isLastBay: false, outerOverhangM: 0f,
                    seamGapM: CanonicalCarpentrySpec.FloorBaySeamGapM,
                    out float fBay1Cx, out float fBay1Len, out _, out _);
                CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                    1.193f, 3.219f, isFirstBay: false, isLastBay: false, outerOverhangM: 0f,
                    seamGapM: CanonicalCarpentrySpec.FloorBaySeamGapM,
                    out float fBay2Cx, out float fBay2Len, out _, out _);

                for (int r = 0; r < deckRows; r++)
                {
                    float lz = startRowZ + r * plankPitch;

                    SpawnNailedHorizontalFloorPlank(fBay0Cx, f1CenterY, lz, fBay0Len, sillJoists[0], -3.14f, sillJoists[1], -1.60f);
                    SpawnNailedHorizontalFloorPlank(fBay1Cx, f1CenterY, lz, fBay1Len, sillJoists[2],  0.00f, sillAux,        1.10f);
                    SpawnNailedHorizontalFloorPlank(fBay2Cx, f1CenterY, lz, fBay2Len, sillJoists[3],  1.60f, sillJoists[4],  3.14f);

                    bool inChimneyZ = lz >= 0.99f && lz <= 1.98f;
                    if (!inChimneyZ)
                    {
                        SpawnNailedHorizontalFloorPlank(fBay0Cx, f2CenterY, lz, fBay0Len, floorJoists[0], -3.14f, floorJoists[1], -1.60f);
                    }

                    SpawnNailedHorizontalFloorPlank(fBay1Cx, f2CenterY, lz, fBay1Len, floorJoists[2], 0.00f, stairTrimmerJoist, 1.10f);

                    if (lz >= 1.38f)
                    {
                        SpawnNailedHorizontalFloorPlank(fBay2Cx, f2CenterY, lz, fBay2Len, floorJoists[3], 1.60f, floorJoists[4], 3.14f);
                    }
                }

                // Foto 5-6 fix: Ust basamak kotu 2. kat tahta ustuyle (f2CenterY) hizalanir; doseme kesiti lz >= 1.38f ile gomulme sifirlanir.
                const float stairTopY = f2CenterY;
                Vector3 stairBotLocal = new Vector3(2.16f, 0.23f, -1.85f);
                Vector3 stairTopLocal = new Vector3(2.16f, stairTopY,  1.28f);
                Vector3 stairVecLocal = stairTopLocal - stairBotLocal;
                float stringerLen = stairVecLocal.magnitude;
                Quaternion qStringer = rotY * Quaternion.LookRotation(stairVecLocal.normalized, Vector3.up);
                SysQuat sysQStringer = ToSysQuat(qStringer);
                const float strLeftX = 1.54f;
                const float strRightX = 2.78f;
                Vector3 strMidLocal = (stairBotLocal + stairTopLocal) * 0.5f;

                int leftStringer = AddBoxPieceInternal(
                    RigidTimberPieceKind.Beam,
                    TimberWoodSpecies.Oak,
                    new Vector3(0.10f, 0.22f, stringerLen),
                    ToSysVec3(ToWorld(new Vector3(strLeftX, strMidLocal.y - 0.06f, strMidLocal.z))),
                    sysQStringer,
                    islandId,
                    MaterialIdCatalog.OakWood,
                    sharedVoxelMat);
                int rightStringer = AddBoxPieceInternal(
                    RigidTimberPieceKind.Beam,
                    TimberWoodSpecies.Oak,
                    new Vector3(0.10f, 0.22f, stringerLen),
                    ToSysVec3(ToWorld(new Vector3(strRightX, strMidLocal.y - 0.06f, strMidLocal.z))),
                    sysQStringer,
                    islandId,
                    MaterialIdCatalog.OakWood,
                    sharedVoxelMat);

                AddBondInternalWithRole(sillJoists[3], leftStringer, TimberJoineryKind.Pegged, 0.20f, ToSysVec3(ToWorld(new Vector3(strLeftX, 0.20f, -1.85f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(floorJoists[3], leftStringer, TimberJoineryKind.Pegged, 0.20f, ToSysVec3(ToWorld(new Vector3(strLeftX, secondFloorBeamY, 1.28f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(sillJoists[4], rightStringer, TimberJoineryKind.Pegged, 0.20f, ToSysVec3(ToWorld(new Vector3(strRightX, 0.20f, -1.85f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(floorJoists[4], rightStringer, TimberJoineryKind.Pegged, 0.20f, ToSysVec3(ToWorld(new Vector3(strRightX, secondFloorBeamY, 1.28f))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                const int treadCount = 14;
                for (int s = 0; s < treadCount; s++)
                {
                    float t = (s + 0.8f) / treadCount;
                    float ty = Mathf.Lerp(0.25f, stairTopY, t);
                    float tz = Mathf.Lerp(-1.80f, 1.20f, t);
                    Vector3 wTread = ToWorld(new Vector3(2.16f, ty, tz));
                    int trIdx = AddBoxPieceInternal(
                        RigidTimberPieceKind.Plank,
                        TimberWoodSpecies.Oak,
                        new Vector3(1.36f, canonicalPlankThick, canonicalPlankW),
                        ToSysVec3(wTread),
                        qYaw,
                        islandId,
                        MaterialIdCatalog.WoodPlank,
                        sharedVoxelMat);

                    Vector3 lJoint = ToWorld(new Vector3(strLeftX, ty - 0.02f, tz));
                    Vector3 rJoint = ToWorld(new Vector3(strRightX, ty - 0.02f, tz));
                    AddBondInternalWithRole(leftStringer, trIdx, TimberJoineryKind.IronNailed, 0.14f, ToSysVec3(lJoint), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(rightStringer, trIdx, TimberJoineryKind.IronNailed, 0.14f, ToSysVec3(rJoint), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AttachFlushIronNailVisualOnPiece(trIdx, ToWorld(new Vector3(strLeftX, ty + canonicalPlankThick * 0.5f, tz)), Vector3.up, sharedVoxelMat);
                    AttachFlushIronNailVisualOnPiece(trIdx, ToWorld(new Vector3(strRightX, ty + canonicalPlankThick * 0.5f, tz)), Vector3.up, sharedVoxelMat);
                }
            }

            if (stage >= 7 && frontEaveBeam >= 0 && backEaveBeam >= 0 && ridgeBeam >= 0)
            {
                float eaveY = storyH * 2f;
                const float rafDiam = CanonicalCarpentrySpec.RafterDiameterM;
                float seatOffset = beamDiam * 0.46f + rafDiam * 0.46f;

                Vector3 fEaveBase = new Vector3(0f, eaveY + seatOffset, -halfZ);
                Vector3 fRidgeBase = new Vector3(0f, ridgeY + seatOffset, 0f);
                Vector3 fDirLocal = (fRidgeBase - fEaveBase).normalized;
                Vector3 fNormalLocal = Vector3.Cross(Vector3.right, fDirLocal).normalized;
                if (fNormalLocal.y < 0f) fNormalLocal = -fNormalLocal;

                Vector3 bEaveBase = new Vector3(0f, eaveY + seatOffset, halfZ);
                Vector3 bRidgeBase = new Vector3(0f, ridgeY + seatOffset, 0f);
                Vector3 bDirLocal = (bRidgeBase - bEaveBase).normalized;
                Vector3 bNormalLocal = Vector3.Cross(Vector3.right, bDirLocal).normalized;
                if (bNormalLocal.y < 0f) bNormalLocal = -bNormalLocal;

                Quaternion qRoofFront = rotY * Quaternion.LookRotation(Vector3.right, fNormalLocal);
                Quaternion qRoofBack = rotY * Quaternion.LookRotation(Vector3.right, bNormalLocal);
                SysQuat sysQRoofFront = ToSysQuat(qRoofFront);
                SysQuat sysQRoofBack = ToSysQuat(qRoofBack);
                SysVec3 sysFrontNormal = ToSysVec3(rotY * fNormalLocal);
                SysVec3 sysBackNormal = ToSysVec3(rotY * bNormalLocal);

                const float minSlopeRowGapM = CanonicalCarpentrySpec.RoofRowSeamGapM;
                const float slopeRowPitch = CanonicalCarpentrySpec.RoofRowPitchM;
                Vector3 fStartBase = fEaveBase - fDirLocal * 0.32f;
                Vector3 bStartBase = bEaveBase - bDirLocal * 0.32f;
                float slopeSpan = Vector3.Distance(fStartBase, fRidgeBase);
                int slopeRowCount = Mathf.Max(1, Mathf.CeilToInt(slopeSpan / slopeRowPitch));
                float maxSlopeRowDist = Mathf.Max(canonicalPlankW * 0.5f, slopeSpan - canonicalPlankW * 0.42f);
                float boardLift = rafDiam * 0.5f + canonicalPlankThick * 0.5f;

                // Ek yerleri daima gercek mertek eksenlerinin (-3.14, -1.60, 0.00, 1.60, 3.14) uzerinde birlesir -> 0 tek-destekli dusme!
                float[] bayStartXs = { -3.38f, -1.60f,  0.00f,  1.60f };
                float[] bayEndXs   = { -1.60f,  0.00f,  1.60f,  3.38f };
                const float chimMinX = -2.39f;
                const float chimMaxX = -1.51f;
                int f2RoofViolations = 0;
                int f2RoofRowsChecked = 0;
                float f2MinBayGapM = float.MaxValue;
                float f2MinSlopeRowGapM = float.MaxValue;

                void EmitSlopeSheathingRows(
                    string slopeTag,
                    Vector3 slopeStart,
                    Vector3 upSlopeDir,
                    Vector3 slopeNormalLocal,
                    Quaternion qBoardWorld,
                    SysQuat sysBoardRot,
                    SysVec3 sysNormalW,
                    int[] slopeRafters,
                    bool hasChimneyOnThisSlope)
                {
                    Vector3 worldNormal = (qBoardWorld * Vector3.up).normalized;
                    float slopeTopEdgeLimit = maxSlopeRowDist + canonicalPlankW * 0.5f;
                    float prevRowTopEdge = float.NegativeInfinity;

                    for (int sr = 0; sr < slopeRowCount; sr++)
                    {
                        float rawCenter = (sr + 0.5f) * slopeRowPitch;
                        float rowWidth = canonicalPlankW;
                        float distAlongSlope = rawCenter;

                        if (rawCenter > maxSlopeRowDist)
                        {
                            // Son sira (orn. sr=12) bir onceki sira ile es-duzlemli cakismamasi icin kalan egim genisligine kirpilir (>= 6mm derz)
                            float remainStart = sr > 0 ? (prevRowTopEdge + minSlopeRowGapM) : 0f;
                            float remainW = slopeTopEdgeLimit - remainStart;
                            if (remainW < 0.06f)
                            {
                                break;
                            }
                            rowWidth = Mathf.Min(canonicalPlankW, remainW);
                            distAlongSlope = remainStart + rowWidth * 0.5f;
                        }

                        float curRowBottomEdge = distAlongSlope - rowWidth * 0.5f;
                        if (sr > 0)
                        {
                            float rowGapM = curRowBottomEdge - prevRowTopEdge;
                            if (rowGapM < f2MinSlopeRowGapM) f2MinSlopeRowGapM = rowGapM;
                            if (rowGapM < 0.004f - 1e-4f)
                            {
                                float overlapM = prevRowTopEdge - curRowBottomEdge;
                                f2RoofViolations++;
                                Debug.LogWarning($"[ROOF-CONTRACT][FAIL] site=F2_{islandId} kind=RoofSlopeRow({slopeTag}) row={sr - 1}->{sr} bay=0->0 expectedGap>=0.004m actualOverlap={overlapM:F3}m");
                            }
                        }
                        prevRowTopEdge = distAlongSlope + rowWidth * 0.5f;
                        f2RoofRowsChecked++;

                        Vector3 rowSpineLocal = slopeStart + upSlopeDir * distAlongSlope + slopeNormalLocal * boardLift;
                        bool inChimneyRow = hasChimneyOnThisSlope && rowSpineLocal.z >= 0.96f && rowSpineLocal.z <= 2.00f;
                        bool hasPrevBaySeg = false;
                        int prevBayIdx = -1;
                        float prevSegMaxX = 0f;

                        void EmitSheathingSegment(int bayIndex, float x0, float x1)
                        {
                            float segLen = x1 - x0;
                            if (segLen < 0.14f) return;
                            CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                                x0,
                                x1,
                                isFirstBay: false,
                                isLastBay: false,
                                outerOverhangM: 0f,
                                seamGapM: CanonicalCarpentrySpec.RoofBaySeamGapM,
                                out float cx,
                                out float boardLen,
                                out float curSegMinX,
                                out float curSegMaxX);
                            if (hasPrevBaySeg)
                            {
                                float bayGapM = curSegMinX - prevSegMaxX;
                                if (bayGapM < f2MinBayGapM) f2MinBayGapM = bayGapM;
                                float overlapM = prevSegMaxX - curSegMinX;
                                if (overlapM > 0.002f)
                                {
                                    f2RoofViolations++;
                                    Debug.LogWarning($"[ROOF-CONTRACT][FAIL] site=F2_{islandId} kind=Roof({slopeTag}) row={sr} bay={prevBayIdx}->{bayIndex} expectedGap>=0.004m actualOverlap={overlapM:F3}m (plankLen={boardLen:F2}m baySpan={segLen:F2}m)");
                                }
                            }
                            hasPrevBaySeg = true;
                            prevBayIdx = bayIndex;
                            prevSegMaxX = curSegMaxX;

                            Vector3 boardCenterW = ToWorld(new Vector3(cx, rowSpineLocal.y, rowSpineLocal.z));
                            byte plankMatId = ((sr * 3 + bayIndex) & 3) == 0
                                ? MaterialIdCatalog.OakWood
                                : MaterialIdCatalog.WoodPlank;

                            int shIdx = AddBoxPieceInternal(
                                RigidTimberPieceKind.RoofSheathing,
                                TimberWoodSpecies.Pine,
                                new Vector3(rowWidth, canonicalPlankThick, boardLen),
                                ToSysVec3(boardCenterW),
                                sysBoardRot,
                                islandId,
                                plankMatId,
                                sharedVoxelMat);

                            int rafA = slopeRafters[bayIndex];
                            int rafB = slopeRafters[bayIndex + 1];
                            float rxA = Mathf.Clamp(joistXs[bayIndex], x0 + 0.06f, x1 - 0.06f);
                            float rxB = Mathf.Clamp(joistXs[bayIndex + 1], x0 + 0.06f, x1 - 0.06f);

                            Vector3 seatA = ToWorld(new Vector3(rxA, rowSpineLocal.y, rowSpineLocal.z)) - worldNormal * (canonicalPlankThick * 0.5f);
                            Vector3 seatB = ToWorld(new Vector3(rxB, rowSpineLocal.y, rowSpineLocal.z)) - worldNormal * (canonicalPlankThick * 0.5f);
                            AddBondInternalWithRole(rafA, shIdx, TimberJoineryKind.IronNailed, 0.16f, ToSysVec3(seatA), sysNormalW, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                            AddBondInternalWithRole(rafB, shIdx, TimberJoineryKind.IronNailed, 0.16f, ToSysVec3(seatB), sysNormalW, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                            Vector3 headA = seatA + worldNormal * (canonicalPlankThick + 0.002f);
                            Vector3 headB = seatB + worldNormal * (canonicalPlankThick + 0.002f);
                            AttachFlushIronNailVisualOnPiece(shIdx, headA, worldNormal, sharedVoxelMat);
                            AttachFlushIronNailVisualOnPiece(shIdx, headB, worldNormal, sharedVoxelMat);
                        }

                        for (int b = 0; b < 4; b++)
                        {
                            float x0 = bayStartXs[b];
                            float x1 = bayEndXs[b];
                            if (inChimneyRow && x1 > chimMinX && x0 < chimMaxX)
                            {
                                EmitSheathingSegment(b, x0, Mathf.Min(x1, chimMinX));
                                EmitSheathingSegment(b, Mathf.Max(x0, chimMaxX), x1);
                                continue;
                            }
                            EmitSheathingSegment(b, x0, x1);
                        }
                    }
                }

                EmitSlopeSheathingRows("Front", fStartBase, fDirLocal, fNormalLocal, qRoofFront, sysQRoofFront, sysFrontNormal, frontRafters, hasChimneyOnThisSlope: false);
                EmitSlopeSheathingRows("Back", bStartBase, bDirLocal, bNormalLocal, qRoofBack, sysQRoofBack, sysBackNormal, backRafters, hasChimneyOnThisSlope: true);

                // Mahya tepesini tek parca kapatan yatay RidgeCapBoard seridi (0 V-bosluk + gorunur demir civiler)
                SysQuat sysQRidgeCap = ToSysQuat(rotY * Quaternion.LookRotation(Vector3.right, Vector3.up));
                float ridgeCapThick = canonicalPlankThick * 1.25f;
                float ridgeCapY = ridgeY + seatOffset + rafDiam * 0.5f + canonicalPlankThick * 1.35f;
                for (int b = 0; b < 4; b++)
                {
                    float x0 = bayStartXs[b];
                    float x1 = bayEndXs[b];
                    CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                        x0,
                        x1,
                        isFirstBay: false,
                        isLastBay: false,
                        outerOverhangM: 0f,
                        seamGapM: CanonicalCarpentrySpec.RidgeCapSeamGapM,
                        out float capCx,
                        out float clampedCapLen,
                        out _,
                        out _);
                    Vector3 capCenterW = ToWorld(new Vector3(capCx, ridgeCapY, 0f));
                    int capIdx = AddBoxPieceInternal(
                        RigidTimberPieceKind.RoofSheathing,
                        TimberWoodSpecies.Pine,
                        new Vector3(CanonicalCarpentrySpec.RidgeCapWidthM, ridgeCapThick, clampedCapLen),
                        ToSysVec3(capCenterW),
                        sysQRidgeCap,
                        islandId,
                        MaterialIdCatalog.OakWood,
                        sharedVoxelMat);
                    float capNailAx = Mathf.Clamp(joistXs[b], x0 + 0.06f, x1 - 0.06f);
                    float capNailBx = Mathf.Clamp(joistXs[b + 1], x0 + 0.06f, x1 - 0.06f);
                    Vector3 seatA = ToWorld(new Vector3(capNailAx, ridgeCapY - ridgeCapThick * 0.5f, 0f));
                    Vector3 seatB = ToWorld(new Vector3(capNailBx, ridgeCapY - ridgeCapThick * 0.5f, 0f));
                    AddBondInternalWithRole(ridgeBeam, capIdx, TimberJoineryKind.IronNailed, 0.18f, ToSysVec3(seatA), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(ridgeBeam, capIdx, TimberJoineryKind.IronNailed, 0.18f, ToSysVec3(seatB), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                    Vector3 capHeadA = ToWorld(new Vector3(capNailAx, ridgeCapY + ridgeCapThick * 0.5f + 0.002f, 0f));
                    Vector3 capHeadB = ToWorld(new Vector3(capNailBx, ridgeCapY + ridgeCapThick * 0.5f + 0.002f, 0f));
                    AttachFlushIronNailVisualOnPiece(capIdx, capHeadA, Vector3.up, sharedVoxelMat);
                    AttachFlushIronNailVisualOnPiece(capIdx, capHeadB, Vector3.up, sharedVoxelMat);
                }

                if (f2RoofViolations == 0)
                {
                    float repBayGap = f2MinBayGapM == float.MaxValue ? 0f : f2MinBayGapM;
                    float repRowGap = f2MinSlopeRowGapM == float.MaxValue ? 0f : f2MinSlopeRowGapM;
                    Debug.Log($"[ROOF-CONTRACT][PASS] site=F2_{islandId} archetype=StagedTwoStoryHouse roofRows={f2RoofRowsChecked} minBayGap={repBayGap:F3}m minSlopeRowGap={repRowGap:F3}m ridgeCapNails=8");
                }

                for (int sideIdx = 0; sideIdx < 2; sideIdx++)
                {
                    int sideSign = sideIdx == 0 ? -1 : 1;
                    float bargeX = sideSign * (halfX + 0.36f);
                    int endRafF = sideIdx == 0 ? frontRafters[0] : frontRafters[4];
                    int endRafB = sideIdx == 0 ? backRafters[0] : backRafters[4];
                    Vector3 outFaceN = rotY * new Vector3(sideSign, 0f, 0f);
                    SysQuat qBargeF = ToSysQuat(rotY * Quaternion.LookRotation(fDirLocal, new Vector3(sideSign, 0f, 0f)));
                    SysQuat qBargeB = ToSysQuat(rotY * Quaternion.LookRotation(bDirLocal, new Vector3(sideSign, 0f, 0f)));

                    float halfSlopeSeg = Mathf.Min(canonicalPlankLen, slopeSpan * 0.50f);
                    for (int seg = 0; seg < 2; seg++)
                    {
                        float dMid = (seg + 0.5f) * halfSlopeSeg;
                        Vector3 fMidL = fStartBase + fDirLocal * dMid;
                        Vector3 bMidL = bStartBase + bDirLocal * dMid;
                        Vector3 fPosW = ToWorld(new Vector3(bargeX, fMidL.y, fMidL.z));
                        Vector3 bPosW = ToWorld(new Vector3(bargeX, bMidL.y, bMidL.z));

                        int bf = AddBoxPieceInternal(RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, new Vector3(canonicalPlankW, canonicalPlankThick, halfSlopeSeg), ToSysVec3(fPosW), qBargeF, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);
                        int bb = AddBoxPieceInternal(RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, new Vector3(canonicalPlankW, canonicalPlankThick, halfSlopeSeg), ToSysVec3(bPosW), qBargeB, islandId, MaterialIdCatalog.TreatedTimberBeam, sharedVoxelMat);

                        int lowSupF = seg == 0 ? frontEaveBeam : endRafF;
                        int hiSupF = seg == 0 ? endRafF : ridgeBeam;
                        int lowSupB = seg == 0 ? backEaveBeam : endRafB;
                        int hiSupB = seg == 0 ? endRafB : ridgeBeam;

                        Vector3 fEnd0 = ToWorld(new Vector3(sideSign * halfX, (fStartBase + fDirLocal * (dMid - halfSlopeSeg * 0.42f)).y, (fStartBase + fDirLocal * (dMid - halfSlopeSeg * 0.42f)).z));
                        Vector3 fEnd1 = ToWorld(new Vector3(sideSign * halfX, (fStartBase + fDirLocal * (dMid + halfSlopeSeg * 0.42f)).y, (fStartBase + fDirLocal * (dMid + halfSlopeSeg * 0.42f)).z));
                        Vector3 bEnd0 = ToWorld(new Vector3(sideSign * halfX, (bStartBase + bDirLocal * (dMid - halfSlopeSeg * 0.42f)).y, (bStartBase + bDirLocal * (dMid - halfSlopeSeg * 0.42f)).z));
                        Vector3 bEnd1 = ToWorld(new Vector3(sideSign * halfX, (bStartBase + bDirLocal * (dMid + halfSlopeSeg * 0.42f)).y, (bStartBase + bDirLocal * (dMid + halfSlopeSeg * 0.42f)).z));

                        AddBondInternalWithRole(lowSupF, bf, TimberJoineryKind.IronNailed, 0.16f, ToSysVec3(fEnd0), ToSysVec3(outFaceN), StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(hiSupF, bf, TimberJoineryKind.IronNailed, 0.16f, ToSysVec3(fEnd1), ToSysVec3(outFaceN), StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(lowSupB, bb, TimberJoineryKind.IronNailed, 0.16f, ToSysVec3(bEnd0), ToSysVec3(outFaceN), StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                        AddBondInternalWithRole(hiSupB, bb, TimberJoineryKind.IronNailed, 0.16f, ToSysVec3(bEnd1), ToSysVec3(outFaceN), StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                        AttachFlushIronNailVisualOnPiece(bf, fPosW + outFaceN * (canonicalPlankThick * 0.5f), outFaceN, sharedVoxelMat);
                        AttachFlushIronNailVisualOnPiece(bb, bPosW + outFaceN * (canonicalPlankThick * 0.5f), outFaceN, sharedVoxelMat);
                    }
                }
            }

            if (stage >= 9)
            {
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0 || _pieces[i].Kind != RigidTimberPieceKind.Log || _gablePieceRole[i] != 0) continue;
                    Vector3 axis = ToUnityQuat(_pieces[i].Rotation) * Vector3.up;
                    if (Mathf.Abs(axis.y) >= 0.35f) continue;
                    float logLocalY = _pieces[i].Position.Y - groundY;
                    _wallPlasterStage[i] = logLocalY >= storyH - 0.10f
                        ? (byte)WallPlasterStage.LimeWashedPlaster
                        : (byte)WallPlasterStage.ClayStrawPlasterCured;
                    _wallPlasterCure01[i] = 1f;
                    RebuildPieceMeshVisual(i);
                }

                const float partZ = 0.22f;
                const float f2CenterY = secondFloorBeamY + beamDiam * 0.5f + canonicalPlankThick * 0.5f;
                const float studBaseY = f2CenterY + canonicalPlankThick * 0.5f;
                const float studHeight = 2.50f;
                float[] studXs = { -2.82f, -1.77f, -0.72f };
                int[] partStuds = new int[studXs.Length];
                for (int st = 0; st < studXs.Length; st++)
                {
                    int studIdx = AddCylinderPieceInternal(
                        RigidTimberPieceKind.Post,
                        TimberWoodSpecies.Oak,
                        studHeight,
                        0.14f,
                        ToSysVec3(ToWorld(new Vector3(studXs[st], studBaseY + studHeight * 0.5f, partZ))),
                        qYaw,
                        islandId,
                        MaterialIdCatalog.OakWood,
                        sharedVoxelMat);
                    _interiorRoleFlags[studIdx] = 2;
                    partStuds[st] = studIdx;
                    int nearJoist = st == 0 ? floorJoists[0] : (st == 1 ? floorJoists[1] : floorJoists[2]);
                    AddBondInternalWithRole(nearJoist, studIdx, TimberJoineryKind.Pegged, 0.16f, ToSysVec3(ToWorld(new Vector3(studXs[st], studBaseY, partZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                }

                int partTopPlate = AddBoxPieceInternal(
                    RigidTimberPieceKind.Beam,
                    TimberWoodSpecies.Oak,
                    new Vector3(2.26f, 0.10f, 0.16f),
                    ToSysVec3(ToWorld(new Vector3(-1.77f, studBaseY + studHeight + 0.05f, partZ))),
                    qYaw,
                    islandId,
                    MaterialIdCatalog.OakWood,
                    sharedVoxelMat);
                _interiorRoleFlags[partTopPlate] = 2;
                AddBondInternalWithRole(partStuds[0], partTopPlate, TimberJoineryKind.Pegged, 0.14f, ToSysVec3(ToWorld(new Vector3(studXs[0], studBaseY + studHeight, partZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBondInternalWithRole(partStuds[2], partTopPlate, TimberJoineryKind.Pegged, 0.14f, ToSysVec3(ToWorld(new Vector3(studXs[2], studBaseY + studHeight, partZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                Quaternion qWallBoard = rotY * Quaternion.LookRotation(Vector3.right, Vector3.back);
                SysQuat sysQWallBoard = ToSysQuat(qWallBoard);
                Vector3 wallBoardNormalW = rotY * Vector3.back;
                SysVec3 sysWallBoardNormal = ToSysVec3(wallBoardNormalW);
                const float boardFaceZ = partZ - 0.095f;
                for (int row = 0; row < 9; row++)
                {
                    float by = studBaseY + 0.14f + row * CanonicalCarpentrySpec.FloorRowPitchM;
                    Vector3 bPosW = ToWorld(new Vector3(-1.77f, by, boardFaceZ));
                    int wb = AddBoxPieceInternal(
                        RigidTimberPieceKind.Plank,
                        TimberWoodSpecies.Pine,
                        new Vector3(canonicalPlankW, canonicalPlankThick, canonicalPlankLen),
                        ToSysVec3(bPosW),
                        sysQWallBoard,
                        islandId,
                        MaterialIdCatalog.LimeWashPlaster,
                        sharedVoxelMat);
                    _interiorRoleFlags[wb] = 2;

                    Vector3 jL = ToWorld(new Vector3(studXs[0], by, partZ - 0.07f));
                    Vector3 jR = ToWorld(new Vector3(studXs[2], by, partZ - 0.07f));
                    AddBondInternalWithRole(partStuds[0], wb, TimberJoineryKind.IronNailed, 0.14f, ToSysVec3(jL), sysWallBoardNormal, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(partStuds[2], wb, TimberJoineryKind.IronNailed, 0.14f, ToSysVec3(jR), sysWallBoardNormal, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AttachFlushIronNailVisualOnPiece(wb, ToWorld(new Vector3(studXs[0], by, boardFaceZ - canonicalPlankThick * 0.5f)), wallBoardNormalW, sharedVoxelMat);
                    AttachFlushIronNailVisualOnPiece(wb, ToWorld(new Vector3(studXs[2], by, boardFaceZ - canonicalPlankThick * 0.5f)), wallBoardNormalW, sharedVoxelMat);
                }

                float atticBundleY = storyH * 2f + ridgeRise * 0.48f + 0.16f;
                for (int r = 0; r < collarBeams.Length; r++)
                {
                    if (collarBeams[r] < 0) continue;
                    float cx = joistXs[r];
                    for (int sideZ = -1; sideZ <= 1; sideZ += 2)
                    {
                        float bz = sideZ * 0.50f;
                        if (r == 1 && bz > 0f) continue;

                        Vector3 bundleW = ToWorld(new Vector3(cx, atticBundleY, bz));
                        int tbIdx = AddBoxPieceInternal(
                            RigidTimberPieceKind.Plank,
                            TimberWoodSpecies.Pine,
                            new Vector3(0.55f, 0.18f, 0.85f),
                            ToSysVec3(bundleW),
                            qYaw,
                            islandId,
                            MaterialIdCatalog.StrawChinkingBundle,
                            sharedVoxelMat);
                        _interiorRoleFlags[tbIdx] = 1;
                        AddBondInternalWithRole(
                            collarBeams[r],
                            tbIdx,
                            TimberJoineryKind.RopeLashed,
                            0.20f,
                            ToSysVec3(ToWorld(new Vector3(cx, atticBundleY - 0.09f, bz))),
                            SysVec3.UnitY,
                            StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    }
                }
            }

            if (stage >= 10)
            {
                int gutter = AddBoxPieceInternal(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, new Vector3(spanX + 0.65f, 0.14f, 0.18f), ToSysVec3(ToWorld(new Vector3(0f, storyH * 2f + 0.06f, -halfZ - 0.56f))), qYaw, islandId, MaterialIdCatalog.OakWood, sharedVoxelMat);
                _interiorRoleFlags[gutter] = 4;
                if (frontEaveBeam >= 0)
                {
                    AddBondInternalWithRole(frontEaveBeam, gutter, TimberJoineryKind.Pegged, 0.18f, ToSysVec3(ToWorld(new Vector3(0f, storyH * 2f, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(postIdx[0], gutter, TimberJoineryKind.Pegged, 0.18f, ToSysVec3(ToWorld(new Vector3(-halfX, storyH * 2f, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                    AddBondInternalWithRole(postIdx[1], gutter, TimberJoineryKind.Pegged, 0.18f, ToSysVec3(ToWorld(new Vector3(halfX, storyH * 2f, -halfZ))), SysVec3.UnitY, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                }
            }

            MarkStructureDirty();
            MarkIslandDirty(islandId);
            ReevaluateStaticEquilibrium(worldChunks);
            FlushAllPendingAnimationsImmediate(sharedVoxelMat);
            feedback = $"🏠 [F2 Aşama {stage}/10 — 10 Aşamalı Ev Çarkı] Kurulum tamamlandı ({ActivePieceCount} yapı parçası)!";
            return true;
        }

        public void FlushAllPendingAnimationsImmediate(Material? sharedVoxelMat = null)
        {
            if (sharedVoxelMat != null)
            {
                _lastSharedVoxelMat = sharedVoxelMat;
            }
            for (int a = 0; a < _swingInAnims.Length; a++)
            {
                if (!_swingInAnims[a].Active) continue;
                int pIdx = _swingInAnims[a].PieceIndex;
                if ((uint)pIdx < (uint)_pieceCount && _pieceRemoved[pIdx] == 0 && _pieceVisuals[pIdx] != null)
                {
                    _pieceVisuals[pIdx]!.transform.position = _swingInAnims[a].EndPos;
                    _pieceVisuals[pIdx]!.transform.rotation = _swingInAnims[a].EndRot;
                }
                _swingInAnims[a].Active = false;
            }
            if (_pendingFastening.Active)
            {
                CompleteActivePendingFasteningImmediate(_soilSampler.WorldChunks);
            }
            SyncAllPieceVisualLifecycles(_lastSharedVoxelMat);
            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool ShouldPieceBlockPlayerHorizontally(int idx, float playerFootY)
        {
            RigidTimberState pState = _pieces[idx].State;
            if (pState == RigidTimberState.DynamicActive || pState == RigidTimberState.PendingFastening)
                return false;

            // Yarim merdiven rampa kirisi yatay engel degildir
            if ((_interiorRoleFlags[idx] & 8) != 0)
                return false;

            RigidTimberPieceKind kind = _pieces[idx].Kind;
            if (kind == RigidTimberPieceKind.RoofSheathing)
                return false;

            Vector3 half = _pieceHalfExtents[idx];
            if (kind == RigidTimberPieceKind.Plank)
            {
                // Yatay yurunebilir doseme / tavan / merdiven basamagi tahtalari yatay duvar degildir;
                // yalnizca dikey konmus tahta duvarlar (|worldUp.y| < 0.72f) yatay engel sayilir.
                SysVec3 upW = SysVec3.Transform(SysVec3.UnitY, _pieces[idx].Rotation);
                if (MathF.Abs(upW.Y) >= 0.72f)
                    return false;
                float topY = _pieces[idx].Position.Y + half.y;
                if ((topY - playerFootY) <= 0.68f && (topY - playerFootY) >= -0.15f)
                    return false;
            }
            else if (kind is RigidTimberPieceKind.Beam or RigidTimberPieceKind.ConcreteElement or RigidTimberPieceKind.SteelHBeam)
            {
                SysVec3 upW = SysVec3.Transform(SysVec3.UnitY, _pieces[idx].Rotation);
                // 1x1 Dik tirmanma merdiveni (VerticalLadderHatch) dikey yan citalari (Beam / ConcreteElement / SteelHBeam) yatay duvar engeli degildir
                if (_pieceRole[idx] != (byte)StructuralElementRole.RebarColumnCage &&
                    _pieceRole[idx] != (byte)StructuralElementRole.SteelXBrace &&
                    half.x <= 0.08f &&
                    half.z <= 0.08f &&
                    MathF.Abs(upW.Y) >= 0.72f)
                {
                    return false;
                }

                if (_pieceGeometryShapeKind[idx] == 1)
                {
                    // Yatay doseme/temel beton plakalari, merdiven basamaklari ve ince basamak Beam'leri yatay engel degildir
                    float maxHorizontalHalfY = kind == RigidTimberPieceKind.Beam ? 0.09f : 0.20f;
                    if (half.y <= maxHorizontalHalfY && MathF.Abs(upW.Y) >= 0.72f)
                        return false;

                    // Egik merdiven yan tasiyicilari (stringer: timber / betonarme / celik) yurumeyi engellemez
                    bool isInclinedStringer =
                        _pieceRole[idx] != (byte)StructuralElementRole.SteelXBrace &&
                        half.x <= 0.14f &&
                        half.z <= 0.14f &&
                        half.y >= 0.85f &&
                        MathF.Abs(upW.Y) > 0.25f &&
                        MathF.Abs(upW.Y) < 0.88f;
                    if (isInclinedStringer)
                        return false;

                    SysVec3 fwdW = SysVec3.Transform(SysVec3.UnitZ, _pieces[idx].Rotation);
                    if (kind == RigidTimberPieceKind.Beam && MathF.Abs(fwdW.Y) > 0.25f && half.x <= 0.08f && half.y <= 0.14f)
                        return false;
                }
            }

            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float ComputePlayerCollisionBodyMinOffset(float playerHeight)
        {
            if (playerHeight <= 0.85f) return 0.24f;
            if (playerHeight <= 1.35f) return 0.36f;
            return 0.52f;
        }

        /// <summary>
        /// 0-GC: Oyuncu kapsulunun ([playerFootPos.y + bodyMinOff .. playerFootPos.y + playerHeight - 0.10m])
        /// herhangi bir kati ahsap duvar kutugu, direk veya tasiyici kiris ile yatay olarak cakisip cakismadigini bildirir.
        /// Zemin dosemeleri, merdiven basamaklari, tek sira yer kutukleri (<= 0.52m) ve >= 2.25m kapi acikliklari serbest birakilirken
        /// 2. sira+ duvar kutuklerinde adimi durdurur.
        /// </summary>
        public bool IsHorizontalCapsuleBlockedByTimber(Vector3 playerFootPos, float radius, float playerHeight)
        {
            if (_pieceCount == 0) return false;
            float effR = Mathf.Clamp(radius, 0.20f, 0.45f);
            float bodyMinOff = ComputePlayerCollisionBodyMinOffset(playerHeight);
            float bodyMaxOff = Mathf.Max(bodyMinOff + 0.15f, playerHeight - 0.10f);

            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            float qPad = Mathf.Max(1.0f, effR + 0.55f);
            int candCount = useSpatial
                ? SpatialIndex.QueryAabbXZ(
                    playerFootPos.x - qPad,
                    playerFootPos.z - qPad,
                    playerFootPos.x + qPad,
                    playerFootPos.z + qPad,
                    _spatialQueryIndicesScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter)
                : _pieceCount;

            for (int q = 0; q < candCount; q++)
            {
                int i = useSpatial ? _spatialQueryIndicesScratch[q] : q;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;
                if (!ShouldPieceBlockPlayerHorizontally(i, playerFootPos.y)) continue;

                ref readonly RigidStructurePiece p = ref _pieces[i];
                Vector3 half = _pieceHalfExtents[i];
                float maxR = half.magnitude + effR + playerHeight;
                float dx = playerFootPos.x - p.Position.X;
                float dy = playerFootPos.y - p.Position.Y;
                float dz = playerFootPos.z - p.Position.Z;
                if (dx * dx + dy * dy + dz * dz > maxR * maxR) continue;

                if (TryComputeHorizontalWallObbPushOut(
                        p.Position,
                        p.Rotation,
                        new SysVec3(half.x, half.y, half.z),
                        playerFootPos.x,
                        playerFootPos.y,
                        playerFootPos.z,
                        effR,
                        bodyMinOff,
                        bodyMaxOff,
                        out _,
                        out _))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 0-GC: Oyuncu konumunu kati ahsap duvar/direklerin disina YALNIZCA yatay (XZ) eksende cikarir; Y'ye ASLA dokunmaz.
        /// </summary>
        public bool ResolveHorizontalWallDepenetration(
            ref float posX,
            float posY,
            ref float posZ,
            float radius,
            float playerHeight)
        {
            if (_pieceCount == 0) return false;
            float effR = Mathf.Clamp(radius, 0.20f, 0.45f);
            float bodyMinOff = ComputePlayerCollisionBodyMinOffset(playerHeight);
            float bodyMaxOff = Mathf.Max(bodyMinOff + 0.15f, playerHeight - 0.08f);

            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            int candCount = useSpatial
                ? SpatialIndex.QueryAabbXZ(
                    posX - 4.5f,
                    posZ - 4.5f,
                    posX + 4.5f,
                    posZ + 4.5f,
                    _spatialQueryIndicesScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter)
                : _pieceCount;

            bool movedAny = false;
            for (int iter = 0; iter < 3; iter++)
            {
                bool anyThisIter = false;
                for (int q = 0; q < candCount; q++)
                {
                    int i = useSpatial ? _spatialQueryIndicesScratch[q] : q;
                    if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;
                    if (!ShouldPieceBlockPlayerHorizontally(i, posY)) continue;

                    ref readonly RigidStructurePiece p = ref _pieces[i];
                    Vector3 half = _pieceHalfExtents[i];
                    float maxR = half.magnitude + effR + playerHeight;
                    float dx = posX - p.Position.X;
                    float dy = posY - p.Position.Y;
                    float dz = posZ - p.Position.Z;
                    if (dx * dx + dy * dy + dz * dz > maxR * maxR) continue;

                    if (TryComputeHorizontalWallObbPushOut(
                            p.Position,
                            p.Rotation,
                            new SysVec3(half.x, half.y, half.z),
                            posX,
                            posY,
                            posZ,
                            effR,
                            bodyMinOff,
                            bodyMaxOff,
                            out float pushX,
                            out float pushZ))
                    {
                        posX += pushX;
                        posZ += pushZ;
                        movedAny = true;
                        anyThisIter = true;
                    }
                }
                if (!anyThisIter) break;
            }

            return movedAny;
        }

        /// <summary>
        /// Oyuncu kapsulunu tum aktif tek-parca kutuk, duvar, doseme ve merdivenlerle carpisma/yurume icin cozer (0 B GC).
        /// - Duvar/sutunlarin icinden gecilmez (dunya-uzayi yatay OBB normali; dikey eksen ASLA secilmez!).
        /// - Dosemelerin ve merdiven basamaklarinin ustunde yurunur (otomatik basamak cikma dahil).
        /// </summary>
        public void ResolvePlayerCollision(
            Transform playerTransform,
            float playerRadius,
            float playerHeight,
            ref float verticalVelocity,
            ref byte isGroundedFlag)
        {
            if (_pieceCount == 0) return;

            Vector3 pPos = playerTransform.position;
            bool modified = false;
            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            int candCount = useSpatial
                ? SpatialIndex.QueryAabbXZ(
                    pPos.x - 4.5f,
                    pPos.z - 4.5f,
                    pPos.x + 4.5f,
                    pPos.z + 4.5f,
                    _spatialQueryIndicesScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter)
                : _pieceCount;

            float bodyMinOff = ComputePlayerCollisionBodyMinOffset(playerHeight);
            float bodyMaxOff = Mathf.Max(bodyMinOff + 0.15f, playerHeight - 0.08f);
            float startFootY = pPos.y;
            float totalLiftThisFrame = 0f;

            // 3 iterasyonlu siki OBB cozumu: oyuncu zorlasa bile duvar/sutun icinden gecemez!
            for (int iter = 0; iter < 3; iter++)
            {
                bool anyThisIter = false;
                for (int q = 0; q < candCount; q++)
                {
                    int i = useSpatial ? _spatialQueryIndicesScratch[q] : q;
                    if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;
                    RigidTimberState pState = _pieces[i].State;
                    if (pState == RigidTimberState.DynamicActive || pState == RigidTimberState.PendingFastening) continue;
                    RigidTimberPieceKind pKind = _pieces[i].Kind;
                    Vector3 center = ToUnityVec3(_pieces[i].Position);
                    Vector3 half = _pieceHalfExtents[i];

                    float maxR = half.magnitude + playerRadius + playerHeight;
                    Vector3 delta = pPos - center;
                    if (delta.sqrMagnitude > maxR * maxR) continue;

                    Quaternion rot = ToUnityQuat(_pieces[i].Rotation);
                    Quaternion invRot = Quaternion.Inverse(rot);

                    Vector3 feetLocal = invRot * (pPos - center);
                    Vector3 worldUp = rot * Vector3.up;

                    // 1) Yalnizca yurunebilir yuzeylerde basamak cikma (toplam frame yukselme <= 0.52m!)
                    bool isNarrowLadderRung = pKind == RigidTimberPieceKind.Plank &&
                                              Mathf.Min(half.x, half.z) <= 0.055f &&
                                              Mathf.Max(half.x, half.z) <= 0.35f;
                    if (!isNarrowLadderRung &&
                        (pKind == RigidTimberPieceKind.Plank ||
                        (pKind == RigidTimberPieceKind.RoofSheathing && pPos.y >= center.y - 0.20f) ||
                        (pKind == RigidTimberPieceKind.Beam && _pieceGeometryShapeKind[i] == 1 && (_interiorRoleFlags[i] & 8) == 0) ||
                        ((pKind == RigidTimberPieceKind.ConcreteElement || pKind == RigidTimberPieceKind.SteelHBeam) && _pieceGeometryShapeKind[i] == 1 && half.y <= 0.20f)))
                    {
                        float minUp = pKind == RigidTimberPieceKind.RoofSheathing ? 0.35f : 0.72f;
                        if (Mathf.Abs(worldUp.y) >= minUp)
                        {
                            bool insideXZ = Mathf.Abs(feetLocal.x) <= half.x + playerRadius * 0.35f &&
                                            Mathf.Abs(feetLocal.z) <= half.z + playerRadius * 0.35f;
                            if (insideXZ)
                            {
                                float upSign = worldUp.y >= 0f ? 1f : -1f;
                                float topYLocal = upSign * half.y;
                                float distFromTop = upSign * (feetLocal.y - topYLocal);
                                if (distFromTop >= -0.52f && distFromTop <= 0.16f && verticalVelocity <= 0.75f)
                                {
                                    Vector3 snappedLocal = new Vector3(feetLocal.x, topYLocal + upSign * 0.01f, feetLocal.z);
                                    Vector3 snappedWorld = center + (rot * snappedLocal);
                                    float stepLift = snappedWorld.y - pPos.y;
                                    if (snappedWorld.y >= pPos.y - 0.16f &&
                                        (snappedWorld.y - startFootY) <= 0.52f &&
                                        totalLiftThisFrame + Mathf.Max(0f, stepLift) <= 0.52f)
                                    {
                                        if (stepLift > 0f) totalLiftThisFrame += stepLift;
                                        pPos.y = snappedWorld.y;
                                        verticalVelocity = 0f;
                                        isGroundedFlag = 1;
                                        modified = true;
                                        anyThisIter = true;
                                        continue;
                                    }
                                }
                            }
                        }
                    }
                    else if ((pKind == RigidTimberPieceKind.Log || pKind == RigidTimberPieceKind.Beam) &&
                             _pieceGeometryShapeKind[i] == 0 &&
                             Mathf.Abs(worldUp.y) < 0.35f)
                    {
                        Vector3 axis = worldUp.sqrMagnitude > 1e-6f ? worldUp.normalized : Vector3.forward;
                        float proj = Mathf.Clamp(Vector3.Dot(pPos - center, axis), -half.y, half.y);
                        Vector3 closest = center + axis * proj;
                        float dx = pPos.x - closest.x;
                        float dz = pPos.z - closest.z;
                        float walkR = half.x + playerRadius * 0.45f;
                        if (dx * dx + dz * dz <= walkR * walkR)
                        {
                            float logTopY = closest.y + half.x + 0.01f;
                            float distFromTop = pPos.y - logTopY;
                            float stepLift = logTopY - pPos.y;
                            if (distFromTop >= -0.52f && distFromTop <= 0.16f && verticalVelocity <= 0.75f &&
                                logTopY >= pPos.y - 0.16f &&
                                (logTopY - startFootY) <= 0.52f &&
                                totalLiftThisFrame + Mathf.Max(0f, stepLift) <= 0.52f)
                            {
                                if (stepLift > 0f) totalLiftThisFrame += stepLift;
                                pPos.y = logTopY;
                                verticalVelocity = 0f;
                                isGroundedFlag = 1;
                                modified = true;
                                anyThisIter = true;
                                continue;
                            }
                        }
                    }

                    // 1.5) Tavan & Egimli Cati Alti Kafa Carpmasi (ziplayinca 2. kat tavanindan veya egimli catidan gecilmez;
                    //      tirmanma merdiveni basamak/yan citalari ile egik merdiven stringer'lari kafa engeli sayilmaz)
                    bool isVerticalLadderRail =
                        (pKind is RigidTimberPieceKind.Beam or RigidTimberPieceKind.ConcreteElement or RigidTimberPieceKind.SteelHBeam) &&
                        _pieceRole[i] != (byte)StructuralElementRole.RebarColumnCage &&
                        _pieceRole[i] != (byte)StructuralElementRole.SteelXBrace &&
                        half.x <= 0.08f &&
                        half.z <= 0.08f &&
                        Mathf.Abs(worldUp.y) >= 0.72f;
                    bool isInclinedStairStringer =
                        (pKind is RigidTimberPieceKind.Beam or RigidTimberPieceKind.ConcreteElement or RigidTimberPieceKind.SteelHBeam) &&
                        _pieceRole[i] != (byte)StructuralElementRole.SteelXBrace &&
                        half.x <= 0.14f &&
                        half.z <= 0.14f &&
                        half.y >= 0.85f &&
                        Mathf.Abs(worldUp.y) > 0.25f &&
                        Mathf.Abs(worldUp.y) < 0.88f;
                    if (!isNarrowLadderRung && !isVerticalLadderRail && !isInclinedStairStringer)
                    {
                        Vector3 headWorld = pPos + new Vector3(0f, playerHeight + 0.08f, 0f);
                        Vector3 headLocal = invRot * (headWorld - center);
                        bool headInsideXZ = Mathf.Abs(headLocal.x) <= half.x + playerRadius * 0.55f &&
                                            Mathf.Abs(headLocal.z) <= half.z + playerRadius * 0.55f;
                        if (headInsideXZ && feetLocal.y < -half.y + 0.28f && headLocal.y > -half.y && headLocal.y < half.y + 0.45f)
                        {
                            Vector3 slabUpWorld = worldUp;
                            if (slabUpWorld.y > 0.35f)
                            {
                                float penDownLocal = headLocal.y - (-half.y);
                                float dropWorldY = (penDownLocal + 0.02f) / Mathf.Max(0.45f, slabUpWorld.y);
                                float clampedY = pPos.y - dropWorldY;
                                if (isGroundedFlag != 0 && clampedY < startFootY)
                                {
                                    clampedY = startFootY;
                                }
                                if (clampedY < pPos.y)
                                {
                                    pPos.y = clampedY;
                                    if (verticalVelocity > 0f) verticalVelocity = 0f;
                                    modified = true;
                                    anyThisIter = true;
                                    continue;
                                }
                            }
                        }
                    }

                    // 2) Yan duvar / sutun / kiris kati carpismasi: dunya-uzayi dikey aralik [pPos.y+0.35 .. pPos.y+H-0.08]
                    //    ve YALNIZCA yatay OBB eksenlerinde garantili XZ itme (rotAlongX/rotAlongZ icinden gecme %100 imkansiz!)
                    if (!ShouldPieceBlockPlayerHorizontally(i, pPos.y)) continue;

                    if (TryComputeHorizontalWallObbPushOut(
                            _pieces[i].Position,
                            _pieces[i].Rotation,
                            new SysVec3(half.x, half.y, half.z),
                            pPos.x,
                            pPos.y,
                            pPos.z,
                            playerRadius,
                            bodyMinOff,
                            bodyMaxOff,
                            out float pushX,
                            out float pushZ))
                    {
                        pPos.x += pushX;
                        pPos.z += pushZ;
                        modified = true;
                        anyThisIter = true;
                    }
                }
                if (!anyThisIter) break;
            }

            if (modified)
            {
                playerTransform.position = pPos;
            }
        }

        /// <summary>
        /// [Alt+L] Oyuncunun baktigi tek-parca sutun/kiris/duvar kutugunu keser ve yapisal dengeyi yeniden cozer.
        /// </summary>
        public bool TryCutAimedPiece(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback)
        {
            feedback = string.Empty;
            if (_pieceCount == 0) return false;

            // DEC-01: Yalnizca merkezi '+' 3B OBB raycast + okluzyon (sifir kure/silindir tahmini!)
            int bestIdx = -1;
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDist);
            Vector3 dirNorm = rayDir.normalized;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                if (TryRaycastPieceObb(i, rayOrigin, dirNorm, bestDist, out float hitDist) && hitDist < bestDist)
                {
                    bestDist = hitDist;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                feedback = "🪓 Kesilecek tek-parça yapı elemanı nişangâhta değil (bir sütun veya kirişe bakıp [Alt+L] basın).";
                return false;
            }

            uint removedId = _pieces[bestIdx].PieceId;
            int removedIsland = _pieces[bestIdx].IslandId;
            RigidTimberPieceKind kind = _pieces[bestIdx].Kind;
            MarkPieceRemovedAndCleanupVisual(bestIdx);
            _pieces[bestIdx].State = RigidTimberState.StaticLooseEntity;
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), removedId);
            MarkIslandPlayerModified(removedIsland);
            MarkIslandDirty(removedIsland);
            int wokenCount = ReevaluateStaticEquilibrium(worldChunks);
            RevisionDiagnosticLogger.LogEvent(
                "[R4.5-COLLAPSE]",
                nameof(TryCutAimedPiece),
                $"pieceId={removedId} islandId={removedIsland} kind={kind} wokenCount={wokenCount}");

            feedback = $"🪓 Tek-parça {kind} (#{removedId}) kesildi! Kalan yapı gerçek zamanlı statik/XPBD analizinden geçirildi.";
            return true;
        }

        /// <summary>
        /// [E] Yerde yatan yikinti/enkaz parcasini (StaticLooseEntity) sokup odun/kalas olarak toplar.
        /// </summary>
        public bool TrySalvageAimedDebris(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            out byte salvagedMaterialId,
            out int salvagedCount,
            out string feedback)
        {
            salvagedMaterialId = MaterialIdCatalog.OakWood;
            salvagedCount = 0;
            feedback = string.Empty;
            if (_pieceCount == 0) return false;

            int bestIdx = -1;
            float bestDist = maxDist;
            Vector3 dirNorm = rayDir.normalized;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || (_pieces[i].State != RigidTimberState.StaticLooseEntity && _pieces[i].State != RigidTimberState.RestingUnfastened)) continue;
                if (TryRaycastPieceObb(i, rayOrigin, dirNorm, bestDist, out float hitDist))
                {
                    bestDist = hitDist;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0) return false;

            RigidStructurePiece piece = _pieces[bestIdx];
            // Gercekci agirlik/boyut kurali: Koca kutuk/sutun/doseme [E] ile cebe GIRMEZ!
            // Yalnizca kucuk/hafif parcalar (<= 2.2m ve <= 55 kg) elle toplanabilir; buyukler baltayla parcalanir veya arabayla tasinir!
            bool isTooBigForHand = piece.LengthM > 2.2f || piece.MassKg > 55f ||
                                   (_pieceHalfExtents[bestIdx].x * 2f > 2.2f) ||
                                   (_pieceHalfExtents[bestIdx].z * 2f > 2.2f);
            if (isTooBigForHand)
            {
                feedback = $"⚠️ Bu parça elle cebe sığmaz ({piece.LengthM:F1}m, {piece.MassKg:0} kg)! Baltayla/kazmayla vurup parçalayın veya Kütük Arabasıyla ([K]) taşıyın!";
                return true; // Etkilesim tuketildi ama esya verilmedi (salvagedCount = 0)
            }

            salvagedMaterialId = ResolveSalvageMaterialIdDec04(bestIdx, in piece, out string itemName);
            salvagedCount = 1;

            MarkPieceRemovedAndCleanupVisual(bestIdx);
            _pieces[bestIdx].State = RigidTimberState.StaticLooseEntity;
            MarkStructureDirty();

            feedback = $"Küçük parça elle toplandı (+1 {itemName}).";
            return true;
        }

        private byte ResolveSalvageMaterialIdDec04(int idx, in RigidStructurePiece piece, out string itemName)
        {
            byte mat = _pieceMaterialIds[idx];
            switch (piece.Kind)
            {
                case RigidTimberPieceKind.MasonryBlock:
                case RigidTimberPieceKind.ArchVoussoir:
                case RigidTimberPieceKind.ArchKeystone:
                {
                    byte m = mat != 0 ? mat : MaterialIdCatalog.Stone;
                    itemName = m == MaterialIdCatalog.AdobeBrickBlock ? "Kerpiç Tuğla"
                        : (m == MaterialIdCatalog.FiredClayBrick ? "Pişmiş Tuğla" : "Taş Blok");
                    return m;
                }
                case RigidTimberPieceKind.ConcreteElement:
                    itemName = "Beton Molozu";
                    return MaterialIdCatalog.LooseRubble;
                case RigidTimberPieceKind.SteelDeck:
                    itemName = "Çelik Trapez Sac";
                    return MaterialIdCatalog.CorrugatedSteelDeck;
                case RigidTimberPieceKind.SteelHBeam:
                    itemName = "Çelik H-Kiriş";
                    return MaterialIdCatalog.StructuralSteelHBeam;
                case RigidTimberPieceKind.Plank:
                case RigidTimberPieceKind.RoofSheathing:
                    itemName = "Ahşap Kalas";
                    return MaterialIdCatalog.WoodPlank;
                default:
                    itemName = "Odun";
                    return mat != 0 ? mat : WoodSpeciesPhysicsLut.ToMaterialId(piece.Species);
            }
        }

        /// <summary>
        /// Balta / Kazma ile Sol Tik vuruldugunda yerde yatan agir yikinti parcasini 2'ye boler (kuculunce toplanabilir olur).
        /// </summary>
        public bool TryChopAimedDebrisWithTool(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            out byte salvagedMaterialId,
            out int salvagedCount,
            out string feedback)
        {
            salvagedMaterialId = MaterialIdCatalog.OakWood;
            salvagedCount = 0;
            feedback = string.Empty;
            if (_pieceCount == 0) return false;

            int bestIdx = -1;
            float bestDist = maxDist;
            Vector3 dirNorm = rayDir.normalized;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State == RigidTimberState.StaticAnchored) continue;
                if (TryRaycastPieceObb(i, rayOrigin, dirNorm, bestDist, out float hitDist))
                {
                    bestDist = hitDist;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0) return false;

            // [E] / alet ile yerdeki dusmus/serbest parcayi DEC-04 gercek malzemesiyle geri al!
            RigidStructurePiece piece = _pieces[bestIdx];
            salvagedMaterialId = ResolveSalvageMaterialIdDec04(bestIdx, in piece, out string itemName);
            salvagedCount = piece.Kind is RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone
                ? 1
                : Mathf.Clamp(Mathf.RoundToInt(piece.LengthM), 1, 5);
            MarkPieceRemovedAndCleanupVisual(bestIdx);
            _pieces[bestIdx].State = RigidTimberState.StaticLooseEntity;
            MarkStructureDirty();
            feedback = $"Yerdeki parça ({piece.LengthM:F1}m) geri alındı (+{salvagedCount}x {itemName}).";
            return true;
        }

        /// <summary>
        /// Gercek 240 Hz fiziksel balta/kazma savurmasi sirasinda bicak ucunun (bladeMid..bladeTip)
        /// HEM yerdeki yikinti parcalarina HEM DE ayaktaki yapi elemanlarina (kertik acma veya 3 darbede kesme!) temasini cozer.
        /// </summary>
        public bool TryPhysicalBladeSwingHitDebris(
            Vector3 bladeMidWorld,
            Vector3 bladeTipWorld,
            float bladeHitRadius,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out byte salvagedMaterialId,
            out int salvagedCount,
            out string feedback)
        {
            salvagedMaterialId = MaterialIdCatalog.OakWood;
            salvagedCount = 0;
            feedback = string.Empty;
            if (_pieceCount == 0) return false;

            int bestIdx = -1;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                Vector3 center = ToUnityVec3(_pieces[i].Position);
                Quaternion invRot = Quaternion.Inverse(ToUnityQuat(_pieces[i].Rotation));
                Vector3 half = _pieceHalfExtents[i] + new Vector3(bladeHitRadius, bladeHitRadius, bladeHitRadius);

                Vector3 tipL = invRot * (bladeTipWorld - center);
                Vector3 midL = invRot * (bladeMidWorld - center);
                bool hitTip = Mathf.Abs(tipL.x) <= half.x && Mathf.Abs(tipL.y) <= half.y && Mathf.Abs(tipL.z) <= half.z;
                bool hitMid = Mathf.Abs(midL.x) <= half.x && Mathf.Abs(midL.y) <= half.y && Mathf.Abs(midL.z) <= half.z;
                if (hitTip || hitMid)
                {
                    float dSq = (bladeTipWorld - center).sqrMagnitude;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
            }

            if (bestIdx < 0) return false;

            // DIKKAT (KULLANICI GERI BILDIRIMI DUZELTMESI):
            // 240 Hz fiziksel balta bicagi savurmasi ASLA dikili ana direkleri, duvarlari veya catilari (StaticAnchored)
            // yanlislikla kesip ikiye bolmez! Ayaktaki yapi marangozlugu ve budamasi YALNIZCA secili Balta Kipi ([V]) uzerinden yapilir.
            if (_pieces[bestIdx].State == RigidTimberState.StaticAnchored)
            {
                return false;
            }

            // YERDE YATAN SERBEST / YIKINTI PARCASINA FIZIKSEL BALTA DARBESI!
            return TrySplitPieceAtWorldPoint(bestIdx, bladeTipWorld, worldChunks, out salvagedMaterialId, out salvagedCount, out feedback);
        }

        /// <summary>
        /// Kusatma / darbe noktasina temas eden aktif yapi parcasini (siki 0.15m marj) bulup ikiye boler.
        /// </summary>
        public bool TrySplitPieceAtWorldPoint(
            Vector3 worldPoint,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback)
        {
            feedback = string.Empty;
            int bestIdx = -1;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                Vector3 center = ToUnityVec3(_pieces[i].Position);
                Quaternion invRot = Quaternion.Inverse(ToUnityQuat(_pieces[i].Rotation));
                Vector3 half = _pieceHalfExtents[i] + new Vector3(0.15f, 0.15f, 0.15f);
                Vector3 local = invRot * (worldPoint - center);
                if (Mathf.Abs(local.x) > half.x || Mathf.Abs(local.y) > half.y || Mathf.Abs(local.z) > half.z) continue;
                float dSq = (worldPoint - center).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0) return false;
            return TrySplitPieceAtWorldPoint(bestIdx, worldPoint, worldChunks, out _, out _, out feedback);
        }

        public bool TrySplitPieceAtIndex(
            int pieceIdx,
            Vector3 hitWorldPos,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback)
        {
            return TrySplitPieceAtWorldPoint(pieceIdx, hitWorldPos, worldChunks, out _, out _, out feedback);
        }

        private bool TrySplitPieceAtWorldPoint(
            int idx,
            Vector3 hitWorldPos,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out byte salvagedMaterialId,
            out int salvagedCount,
            out string feedback)
        {
            salvagedMaterialId = MaterialIdCatalog.OakWood;
            salvagedCount = 0;
            feedback = string.Empty;
            if (idx < 0 || idx >= _pieceCount || _pieceRemoved[idx] != 0) return false;

            RigidStructurePiece orig = _pieces[idx];
            byte matId = _pieceMaterialIds[idx] != 0 ? _pieceMaterialIds[idx] : MaterialIdCatalog.OakWood;
            Vector3 halfExt = _pieceHalfExtents[idx];
            bool isBox = halfExt.x > orig.DiameterM * 0.65f || halfExt.z > orig.DiameterM * 0.65f;
            Quaternion uRot = ToUnityQuat(orig.Rotation);
            bool splitAlongX = isBox && halfExt.x >= halfExt.z;
            Vector3 splitAxis = isBox ? (uRot * (splitAlongX ? Vector3.right : Vector3.forward)) : (uRot * Vector3.up);
            float totalLen = isBox ? ((splitAlongX ? halfExt.x : halfExt.z) * 2f) : orig.LengthM;
            float halfL = totalLen * 0.5f;

            Vector3 origCenter = ToUnityVec3(orig.Position);
            float tAlong = Vector3.Dot(hitWorldPos - origCenter, splitAxis);
            tAlong = Mathf.Clamp(tAlong, -halfL + 0.15f, halfL - 0.15f);
            float lenA = halfL + tAlong;
            float lenB = halfL - tAlong;

            bool isBrittleOrPanelBreak =
                orig.Kind == RigidTimberPieceKind.MasonryBlock ||
                orig.Kind == RigidTimberPieceKind.ArchVoussoir ||
                orig.Kind == RigidTimberPieceKind.ArchKeystone ||
                orig.Kind == RigidTimberPieceKind.SteelDeck;

            if (_pieceCount >= MaxSplitSafeActivePieces - 64)
            {
                PruneOldestSleepingDebris(256);
            }

            if (isBrittleOrPanelBreak || totalLen <= 1.25f || lenA < 0.45f || lenB < 0.45f || _pieceCount >= MaxActivePiecesCap - ReserveHeadroomPieces)
            {
                salvagedMaterialId = orig.Kind switch
                {
                    RigidTimberPieceKind.Plank => MaterialIdCatalog.WoodPlank,
                    RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone => matId,
                    RigidTimberPieceKind.ConcreteElement or RigidTimberPieceKind.SteelHBeam or RigidTimberPieceKind.SteelDeck => matId,
                    _ => MaterialIdCatalog.OakWood
                };
                salvagedCount = Mathf.Clamp(Mathf.RoundToInt(totalLen * 1.5f), 1, 3);
                MarkPieceRemovedAndCleanupVisual(idx);
                TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), orig.PieceId);
                MarkIslandPlayerModified(orig.IslandId);
                MarkStructureDirty();
                MarkIslandDirty(orig.IslandId);
                int wokenShort = ReevaluateStaticEquilibrium(worldChunks);
                RevisionDiagnosticLogger.LogEvent(
                    "[R4.5-COLLAPSE]",
                    nameof(TrySplitPieceAtWorldPoint),
                    $"pieceId={orig.PieceId} islandId={orig.IslandId} kind={orig.Kind} wokenCount={wokenShort}");

                string itemName = orig.Kind switch
                {
                    RigidTimberPieceKind.Plank => "Ahşap Kalas",
                    RigidTimberPieceKind.MasonryBlock => matId == MaterialIdCatalog.FiredClayBrick ? "Tuğla" : "Kesme Taş",
                    RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone => "Kemer Taşı",
                    RigidTimberPieceKind.ConcreteElement => "Beton Eleman",
                    RigidTimberPieceKind.SteelHBeam => "Çelik Profil",
                    RigidTimberPieceKind.SteelDeck => "Çelik Döşeme",
                    _ => "Yarma Odun"
                };
                feedback = $"🪓 {itemName} ({totalLen:F1}m) kırıldı (+{salvagedCount}x {itemName}) — yapısal denge yeniden çözüldü!";
                return true;
            }

            MarkPieceRemovedAndCleanupVisual(idx);
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), orig.PieceId);
            MarkIslandPlayerModified(orig.IslandId);

            float kerfHalf = 0.05f;
            float spawnLenA = Mathf.Max(0.40f, lenA - kerfHalf);
            float spawnLenB = Mathf.Max(0.40f, lenB - kerfHalf);
            Vector3 posA = origCenter + splitAxis * (-halfL + spawnLenA * 0.5f);
            Vector3 posB = origCenter + splitAxis * (halfL - spawnLenB * 0.5f + 0.06f);

            int idxA, idxB;
            if (isBox)
            {
                Vector3 sizeA = splitAlongX ? new Vector3(spawnLenA, halfExt.y * 2f, halfExt.z * 2f) : new Vector3(halfExt.x * 2f, halfExt.y * 2f, spawnLenA);
                Vector3 sizeB = splitAlongX ? new Vector3(spawnLenB, halfExt.y * 2f, halfExt.z * 2f) : new Vector3(halfExt.x * 2f, halfExt.y * 2f, spawnLenB);
                idxA = AddBoxPieceInternal(orig.Kind, orig.Species, sizeA, ToSysVec3(posA), orig.Rotation, 0, matId, _lastSharedVoxelMat);
                idxB = AddBoxPieceInternal(orig.Kind, orig.Species, sizeB, ToSysVec3(posB), orig.Rotation, 0, matId, _lastSharedVoxelMat);
            }
            else
            {
                idxA = AddCylinderPieceInternal(orig.Kind, orig.Species, spawnLenA, orig.DiameterM, ToSysVec3(posA), orig.Rotation, 0, matId, _lastSharedVoxelMat);
                idxB = AddCylinderPieceInternal(orig.Kind, orig.Species, spawnLenB, orig.DiameterM, ToSysVec3(posB), orig.Rotation, 0, matId, _lastSharedVoxelMat);
            }

            _pieces[idxA].SplitParentId = orig.PieceId;
            _pieces[idxB].SplitParentId = orig.PieceId;
            _pieces[idxA].Flags |= RigidStructurePiece.FlagFracturedDebris;
            _pieces[idxB].Flags |= RigidStructurePiece.FlagFracturedDebris;

            if (worldChunks != null) _soilSampler.WorldChunks = worldChunks;
            _soilProfiles[idxA] = SoilEmbedmentEvaluator.SampleAndBuildProfile(in _pieces[idxA], _soilSampler);
            bool aEmbedded = orig.Kind == RigidTimberPieceKind.Post && _soilProfiles[idxA].EmbedDepthM >= 0.35f;
            if (!aEmbedded)
            {
                _pieces[idxA].State = RigidTimberState.DynamicActive;
                _pieces[idxA].InvMass = 1.0f / Mathf.Max(1.0f, _pieces[idxA].MassKg);
                _pieces[idxA].LinearVelocity = ToSysVec3(-splitAxis * 0.35f + Vector3.up * 0.15f);
                RegisterActiveDynamicPiece(idxA);
                SyncPieceVisualLifecycle(idxA, _lastSharedVoxelMat);
            }

            _pieces[idxB].State = RigidTimberState.DynamicActive;
            _pieces[idxB].InvMass = 1.0f / Mathf.Max(1.0f, _pieces[idxB].MassKg);
            _pieces[idxB].LinearVelocity = ToSysVec3(splitAxis * 0.45f + Vector3.right * 0.35f + Vector3.up * 0.25f);
            _pieces[idxB].AngularVelocity = new SysVec3(0.55f, 0.15f, -0.45f);
            RegisterActiveDynamicPiece(idxB);
            SyncPieceVisualLifecycle(idxB, _lastSharedVoxelMat);

            MarkStructureDirty();
            MarkIslandDirty(orig.IslandId);
            int wokenSplit = ReevaluateStaticEquilibrium(worldChunks);
            RevisionDiagnosticLogger.LogEvent(
                "[R4.5-COLLAPSE]",
                nameof(TrySplitPieceAtWorldPoint),
                $"pieceId={orig.PieceId} islandId={orig.IslandId} kind={orig.Kind} wokenCount={wokenSplit}");

            feedback = $"🪓 {orig.Kind} tam vurduğun yerden kırıldı ({lenA:F1}m + {lenB:F1}m)! Üst taşıyıcı denge yeniden çözüldü.";
            return true;
        }

        /// <summary>
        /// 5N1K Hata #7: Parca tavanina yaklasildiginda YALNIZCA kirilmis enkaz (FlagFracturedDebris)
        /// ve >=10s hareketsiz (RestingUnfastened) parcalari budar; ustundeki (+0.15m) uyuyan komsulari uyandirir.
        /// Asla saglam bina/temel/kalas silmez!
        /// </summary>
        public int PruneOldestSleepingDebris(int targetFreeSlots = 256)
        {
            int pruned = 0;
            float bestMinAge = 10.0f;
            while (pruned < targetFreeSlots)
            {
                int victim = -1;
                float oldestAge = bestMinAge;
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0) continue;
                    ref readonly RigidStructurePiece p = ref _pieces[i];
                    if ((p.Flags & RigidStructurePiece.FlagFracturedDebris) == 0) continue;
                    if (p.State != RigidTimberState.RestingUnfastened) continue;
                    if (p.SleepTimerSec >= oldestAge)
                    {
                        oldestAge = p.SleepTimerSec;
                        victim = i;
                    }
                }
                if (victim < 0) break;

                Vector3 vPos = ToUnityVec3(_pieces[victim].Position);
                Vector3 vHe = _pieceHalfExtents[victim];
                Vector3 minBox = vPos - vHe - new Vector3(0.05f, 0.05f, 0.05f);
                Vector3 maxBox = vPos + vHe + new Vector3(0.05f, 0.15f, 0.05f);
                MarkPieceRemovedAndCleanupVisual(victim);
                pruned++;

                // Silinen enkaz ustunde duran komsu uyuyan enkazlari uyandir (havada asili enkaz kalmaz!)
                for (int j = 0; j < _pieceCount; j++)
                {
                    if (_pieceRemoved[j] != 0 || j == victim) continue;
                    if (_pieces[j].State != RigidTimberState.RestingUnfastened) continue;
                    Vector3 jp = ToUnityVec3(_pieces[j].Position);
                    Vector3 jhe = _pieceHalfExtents[j];
                    if (jp.x + jhe.x >= minBox.x && jp.x - jhe.x <= maxBox.x &&
                        jp.y + jhe.y >= minBox.y && jp.y - jhe.y <= maxBox.y &&
                        jp.z + jhe.z >= minBox.z && jp.z - jhe.z <= maxBox.z)
                    {
                        _pieces[j].State = RigidTimberState.DynamicActive;
                        _pieces[j].SleepTimerSec = 0f;
                        RegisterActiveDynamicPiece(j);
                    }
                }
            }
            return pruned;
        }

        /// <summary>
        /// [Ctrl+Shift+L] Sahnedeki tum yikilmis/daginik enkaz parcalarini (StaticLooseEntity) temizler.
        /// </summary>
        public int ClearAllLooseDebris(out string feedback)
        {
            int cleared = 0;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                if (_pieces[i].State == RigidTimberState.StaticLooseEntity ||
                    _pieces[i].State == RigidTimberState.DynamicActive ||
                    (_pieces[i].State == RigidTimberState.RestingUnfastened && _pieces[i].SplitParentId != 0))
                {
                    MarkPieceRemovedAndCleanupVisual(i);
                    cleared++;
                }
            }
            _activeDynamicPieceIndices.Clear();
            if (_pieceCount > 0)
            {
                Array.Fill(_activeDynamicSlotOfPiece, -1, 0, Math.Min(_pieceCount, _activeDynamicSlotOfPiece.Length));
            }
            _hasDynamicPieces = false;
            TrimTrailingRemovedPieces();
            if (cleared > 0) MarkStructureDirty();
            feedback = cleared > 0
                ? $"🧹 {cleared} adet yıkıntı/enkaz parçası temizlendi!"
                : "🧹 Temizlenecek yıkıntı parçası yok.";
            return cleared;
        }

        public void ClearPiecesInRadius(Vector3 centerXZ, float radiusM)
        {
            float rSq = radiusM * radiusM;
            _clearedIslandsScratch.Clear();
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                float dx = _pieces[i].Position.X - centerXZ.x;
                float dz = _pieces[i].Position.Z - centerXZ.z;
                if (dx * dx + dz * dz <= rSq && _pieces[i].IslandId > 0)
                {
                    _clearedIslandsScratch.Add(_pieces[i].IslandId);
                }
            }

            bool anyRemoved = false;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                float dx = _pieces[i].Position.X - centerXZ.x;
                float dz = _pieces[i].Position.Z - centerXZ.z;
                int isl = _pieces[i].IslandId;
                bool inRadius = dx * dx + dz * dz <= rSq;
                bool inClearedIsland = isl > 0 && _clearedIslandsScratch.Contains(isl);
                if (!inRadius && !inClearedIsland) continue;

                MarkPieceRemovedAndCleanupVisual(i);
                anyRemoved = true;
            }

            if (anyRemoved)
            {
                for (int b = 0; b < _bondCount; b++)
                {
                    if (_bonds[b].IsActive == 0) continue;
                    if (FindPieceIndexById(_bonds[b].PieceA) < 0 || FindPieceIndexById(_bonds[b].PieceB) < 0)
                    {
                        _bonds[b].IsActive = 0;
                    }
                }
                _clearedIslandsScratch.Clear();
                MarkStructureDirty();
                FlushDirtyStaticTimberChunks(_lastSharedVoxelMat);
            }
        }

        private int FindPieceIndexById(uint pieceId)
        {
            if (pieceId == 0u) return -1;
            if (_pieceIdToIdx.TryGetValue(pieceId, out int cachedIdx))
            {
                if ((uint)cachedIdx < (uint)_pieceCount && _pieceRemoved[cachedIdx] == 0 && _pieces[cachedIdx].PieceId == pieceId)
                {
                    return cachedIdx;
                }
            }
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] == 0 && _pieces[i].PieceId == pieceId)
                {
                    _pieceIdToIdx[pieceId] = i;
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// Mobilya yerlestirilirken duvar kutukleri, direkler veya merdiven basamaklarinin icine girmemesini denetler (0 B GC).
        /// </summary>
        public bool DoesObbIntersectStructuralTimber(
            Vector3 worldCenter,
            Vector3 halfExtents,
            float yawDeg,
            bool ignoreFlatDecksAndRoof,
            out string hitPartName)
        {
            hitPartName = string.Empty;
            Quaternion objRot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 objRight = objRot * Vector3.right;
            Vector3 objFwd = objRot * Vector3.forward;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                ref readonly RigidStructurePiece p = ref _pieces[i];
                bool isFlatSlab = (p.Kind == RigidTimberPieceKind.Plank || p.Kind == RigidTimberPieceKind.Rafter || p.Kind == RigidTimberPieceKind.RoofSheathing) &&
                                  (p.HalfExtents.X > 0.30f || p.HalfExtents.Z > 0.30f) && p.HalfExtents.Y <= 0.25f;
                if (ignoreFlatDecksAndRoof && isFlatSlab) continue;

                // Y ekseni kontrolu
                Vector3 pPos = ToUnityVec3(p.Position);
                Quaternion pRot = ToUnityQuat(p.Rotation);
                bool isBox = p.HalfExtents.X > 0.01f && p.HalfExtents.Z > 0.01f;
                float pRadius = Mathf.Max(0.10f, p.DiameterM * 0.46f);
                Vector3 pExt = isBox
                    ? new Vector3(p.HalfExtents.X, p.HalfExtents.Y, p.HalfExtents.Z)
                    : new Vector3(pRadius, p.LengthM * 0.5f, pRadius);

                Vector3 pRight = pRot * Vector3.right;
                Vector3 pUp = pRot * Vector3.up;
                Vector3 pFwd = pRot * Vector3.forward;

                float pMaxY = Mathf.Abs(pRight.y) * pExt.x + Mathf.Abs(pUp.y) * pExt.y + Mathf.Abs(pFwd.y) * pExt.z;
                if (worldCenter.y + halfExtents.y - 0.04f < pPos.y - pMaxY ||
                    worldCenter.y - halfExtents.y + 0.04f > pPos.y + pMaxY)
                    continue;

                // XZ projeksiyon testi (karsilikli destek yaricaplari)
                Vector3 delta = worldCenter - pPos;
                float objRAlongPRight = Mathf.Abs(Vector3.Dot(objRight, pRight)) * halfExtents.x + Mathf.Abs(Vector3.Dot(objFwd, pRight)) * halfExtents.z;
                float objRAlongPUp = Mathf.Abs(Vector3.Dot(objRight, pUp)) * halfExtents.x + Mathf.Abs(Vector3.Dot(objFwd, pUp)) * halfExtents.z;
                float objRAlongPFwd = Mathf.Abs(Vector3.Dot(objRight, pFwd)) * halfExtents.x + Mathf.Abs(Vector3.Dot(objFwd, pFwd)) * halfExtents.z;

                float dRight = Mathf.Abs(Vector3.Dot(delta, pRight));
                float dUp = Mathf.Abs(Vector3.Dot(delta, pUp));
                float dFwd = Mathf.Abs(Vector3.Dot(delta, pFwd));

                if (dRight < pExt.x + objRAlongPRight - 0.04f &&
                    dUp < pExt.y + objRAlongPUp + halfExtents.y - 0.04f &&
                    dFwd < pExt.z + objRAlongPFwd - 0.04f)
                {
                    hitPartName = p.Kind.ToString();
                    return true;
                }
            }
            return false;
        }


        /// <summary>
        /// Somine hava girisi veya baca agzi cikisinin gercek ahsap/kalas parcalarla kapanip kapanmadigini olcer (0 B GC).
        /// </summary>
        public bool IsPointBlockedBySolidTimber(Vector3 worldPoint, float radiusM, float minPieceBottomY = -9999f)
        {
            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            int candCount = useSpatial
                ? SpatialIndex.QueryAabbXZ(
                    worldPoint.x - radiusM - 3.0f,
                    worldPoint.z - radiusM - 3.0f,
                    worldPoint.x + radiusM + 3.0f,
                    worldPoint.z + radiusM + 3.0f,
                    _spatialQueryIndicesScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter)
                : _pieceCount;

            for (int q = 0; q < candCount; q++)
            {
                int i = useSpatial ? _spatialQueryIndicesScratch[q] : q;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                ref readonly RigidStructurePiece p = ref _pieces[i];
                Vector3 pPos = ToUnityVec3(p.Position);
                Quaternion pRot = ToUnityQuat(p.Rotation);
                bool isBox = p.HalfExtents.X > 0.01f && p.HalfExtents.Z > 0.01f;
                float pRadius = Mathf.Max(0.10f, p.DiameterM * 0.5f);
                Vector3 pExt = isBox
                    ? new Vector3(p.HalfExtents.X, p.HalfExtents.Y, p.HalfExtents.Z)
                    : new Vector3(pRadius, p.LengthM * 0.5f, pRadius);

                float pMaxY = Mathf.Abs((pRot * Vector3.right).y) * pExt.x
                            + Mathf.Abs((pRot * Vector3.up).y) * pExt.y
                            + Mathf.Abs((pRot * Vector3.forward).y) * pExt.z;
                if (pPos.y - pMaxY < minPieceBottomY) continue;

                Vector3 localPt = Quaternion.Inverse(pRot) * (worldPoint - pPos);
                if (Mathf.Abs(localPt.x) <= pExt.x + radiusM &&
                    Mathf.Abs(localPt.y) <= pExt.y + radiusM &&
                    Mathf.Abs(localPt.z) <= pExt.z + radiusM)
                {
                    return true;
                }
            }
            return false;
        }


        public void OnTerrainVoxelChanged(int wx, int wy, int wz, Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            // 5N1K Alan 7: Load sonrasi ilk birkac karede chunk yukleme tamamlanmadan sahte temel cokusu tetiklenmez.
            if (_watchdogSuspendedFramesAfterLoad > 0) return;
            if (_pieceCount == 0) return;
            _soilSampler.WorldChunks = worldChunks;
            bool anyAffected = false;
            float cxWorld = wx + 0.5f;
            float czWorld = wz + 0.5f;

            // Alan B (B.1 Q-B1): Dinamik yaricap -> 6.40m kiris ve 7.20m radye uc kazisi kacirilmaz!
            float qRad = MathF.Max(3.5f, _maxIndexedPieceHalfExtXZ + 0.60f);
            int candCount = SpatialIndex.IndexedPieceCount > 0
                ? SpatialIndex.QueryAabbXZ(
                    cxWorld - qRad,
                    czWorld - qRad,
                    cxWorld + qRad,
                    czWorld + qRad,
                    _watchdogSpatialScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter)
                : -1;

            int iterLimit = candCount >= 0 ? candCount : _pieceCount;
            for (int q = 0; q < iterLimit; q++)
            {
                int i = candCount >= 0 ? _watchdogSpatialScratch[q] : q;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0 || !IsGroundSupportedStructuralKind(_pieces[i].Kind)) continue;

                // OBB XZ ayak izine mesafe <= 0.60m (sabit 3.5m cember yerine!)
                Vector3 relW = new Vector3(cxWorld - _pieces[i].Position.X, 0f, czWorld - _pieces[i].Position.Z);
                Vector3 localP = Quaternion.Inverse(ToUnityQuat(_pieces[i].Rotation)) * relW;
                Vector3 heP = _pieceHalfExtents[i];
                float dxObb = Mathf.Max(0f, Mathf.Abs(localP.x) - heP.x);
                float dzObb = Mathf.Max(0f, Mathf.Abs(localP.z) - heP.z);
                if (dxObb * dxObb + dzObb * dzObb <= 0.60f * 0.60f)
                {
                    // Q-B1: Dokunulmamis koy evinin altindaki toprak kazilirsa uyku modundan cikar!
                    if ((_pieceSettlementFlags[i] & 1) != 0 && (_pieceSettlementFlags[i] & 2) == 0)
                    {
                        MarkIslandPlayerModified(_pieces[i].IslandId);
                    }
                    if (_pieces[i].Kind != RigidTimberPieceKind.Post)
                    {
                        if ((_pieces[i].Flags & 2) != 0)
                        {
                            if (IsGroundedNonPostPieceUndermined(i, checkDirectColumnFootVoid: true))
                            {
                                _pieces[i].Flags &= unchecked((byte)~2);
                                anyAffected = true;
                                MarkIslandDirty(_pieces[i].IslandId);
                            }
                        }
                    }
                    else if ((_pieces[i].Flags & 2) != 0)
                    {
                        UpdateOpenHolePostSupport(i, worldChunks, out bool changed);
                        if (changed)
                        {
                            anyAffected = true;
                            MarkIslandDirty(_pieces[i].IslandId);
                        }
                    }
                    else
                    {
                        bool hadCollar = _soilProfiles[i].HasStoneCollar != 0;
                        float prevComp = _soilProfiles[i].CompactionFactor > 0.1f ? _soilProfiles[i].CompactionFactor : 0.85f;
                        _soilProfiles[i] = SoilEmbedmentEvaluator.SampleAndBuildProfile(in _pieces[i], _soilSampler, prevComp, hadCollar);
                        anyAffected = true;
                        MarkIslandDirty(_pieces[i].IslandId);
                    }
                }
            }

            if (anyAffected)
            {
                ReevaluateStaticEquilibrium(worldChunks);
            }
        }

        public void Tick(float dt, Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _bridgeElapsedTimeSec += Mathf.Clamp(dt, 0f, 0.10f);
            bool watchdogSuspendedThisTick = ShouldSuspendWatchdogForLoad(ref _watchdogSuspendedFramesAfterLoad);
            if (watchdogSuspendedThisTick)
            {
                _groundWatchdogTimer = 0f;
            }
            PollPendingTimberColliderBakes();

            if (_horizonLodEntries.Count > 0 && PlayerTransformRef != null)
            {
                RenderHorizonLodProxies(PlayerTransformRef.position, _lastSharedVoxelMat);
            }

            if (_pieceCount == 0)
            {
                if (_dirtyBakedChunks.Count > 0) FlushDirtyStaticTimberChunks(maxChunksBudget: 2);
                return;
            }
            _simTick++;

            if (dt > 0f)
            {
                StepStructuralMortarAndConcreteCuring(dt, WeatherUnderRain, WeatherAmbientTempC, IsCreativeCuringMode);
            }

            if (_bakedChunks.Count > 0 && PlayerTransformRef != null)
            {
                Vector3 pPosSh = PlayerTransformRef.position;
                int shCx = Mathf.FloorToInt(pPosSh.x / 16f);
                int shCz = Mathf.FloorToInt(pPosSh.z / 16f);
                if (shCx != _lastTimberShadowCullCx || shCz != _lastTimberShadowCullCz)
                {
                    _lastTimberShadowCullCx = shCx;
                    _lastTimberShadowCullCz = shCz;
                    float activeRenderRadiusSq = BakedChunkActiveRenderRadiusM * BakedChunkActiveRenderRadiusM;
                    foreach (var kv in _bakedChunks)
                    {
                        BakedTimberChunkVisual b = kv.Value;
                        int cheb = Mathf.Max(Mathf.Abs(kv.Key.cx - shCx), Mathf.Abs(kv.Key.cz - shCz));
                        float cCenterX = (kv.Key.cx + 0.5f) * 16f;
                        float cCenterZ = (kv.Key.cz + 0.5f) * 16f;
                        float dx = cCenterX - pPosSh.x;
                        float dz = cCenterZ - pPosSh.z;
                        bool withinRenderRange = (dx * dx + dz * dz) <= activeRenderRadiusSq;

                        var r = b.Renderer;
                        if (r != null)
                        {
                            if (r.enabled != withinRenderRange) r.enabled = withinRenderRange;
                            if (withinRenderRange)
                            {
                                var mode = cheb <= 2
                                    ? UnityEngine.Rendering.ShadowCastingMode.On
                                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                                if (r.shadowCastingMode != mode) r.shadowCastingMode = mode;
                            }
                        }

                        var c = b.Collider;
                        if (c != null)
                        {
                            bool nearCollider = cheb <= 1 && withinRenderRange;
                            if (nearCollider)
                            {
                                Mesh? targetColMesh = b.ColliderMesh != null ? b.ColliderMesh : b.SharedMesh;
                                if (c.sharedMesh == null && targetColMesh != null)
                                {
                                    ScheduleAsyncTimberColliderBake(kv.Key.cx, kv.Key.cz, b, targetColMesh);
                                }
                                else if (c.sharedMesh != null && !c.enabled)
                                {
                                    c.enabled = true;
                                }
                            }
                            else if (c.enabled)
                            {
                                c.enabled = false;
                            }
                        }

                        // Yerlesim civi baslarini oyuncuya yakin (<= 2 chunk / <= 32m) chunk'larda ac;
                        // sinir titresimini onlemek icin yalnizca >= 4 chunk uzaklasinca kapat (histerezis).
                        if (b.HasSettlementPiecesWithPins)
                        {
                            bool wantSettlementPins = cheb <= 2;
                            if (wantSettlementPins != b.BakedSettlementPinsIncluded && (wantSettlementPins || cheb >= 4))
                            {
                                MarkBakedChunkDirty(kv.Key.cx, kv.Key.cz);
                            }
                        }
                    }
                }
            }

            if (_pendingFastening.Active)
            {
                StepPendingFastening(dt, worldChunks);
            }

            // 0.36 sn Derin-Sig Oluk (Swing-In) gorsel yerlesim animasyonu (0 B GC)
            for (int a = 0; a < _swingInAnims.Length; a++)
            {
                if (!_swingInAnims[a].Active) continue;
                ref SwingInVisualAnim anim = ref _swingInAnims[a];
                int pIdx = anim.PieceIndex;
                if ((uint)pIdx >= (uint)_pieceCount || _pieceRemoved[pIdx] != 0 || _pieces[pIdx].State != RigidTimberState.StaticAnchored)
                {
                    anim.Active = false;
                    if ((uint)pIdx < (uint)_pieceCount && _pieceRemoved[pIdx] == 0)
                    {
                        SyncPieceVisualLifecycle(pIdx);
                    }
                    continue;
                }
                if (_pieceVisuals[pIdx] == null)
                {
                    SyncPieceVisualLifecycle(pIdx);
                }
                if (_pieceVisuals[pIdx] == null)
                {
                    anim.Active = false;
                    continue;
                }
                anim.Elapsed += dt;
                float u = Mathf.Clamp01(anim.Elapsed / Mathf.Max(0.05f, anim.Duration));
                float smooth = 1f - (1f - u) * (1f - u);
                Transform vTr = _pieceVisuals[pIdx]!.transform;
                vTr.position = Vector3.Lerp(anim.StartPos, anim.EndPos, smooth);
                vTr.rotation = Quaternion.Slerp(anim.StartRot, anim.EndRot, smooth);
                if (u >= 1.0f)
                {
                    vTr.position = anim.EndPos;
                    vTr.rotation = anim.EndRot;
                    anim.Active = false;
                    SyncPieceVisualLifecycle(pIdx);
                }
            }

            if (_needsStaticReeval)
            {
                _revalCooldown -= dt;
                if (_revalCooldown <= 0f)
                {
                    ReevaluateStaticEquilibrium(worldChunks);
                    _revalCooldown = 0.08f;
                }
            }

            // 4 Hz Hafif Zemin Bekcisi (Ground Watchdog): Domino cokusu, patlama veya baska bir sistem
            // bir sutunun altindaki topragi yok ettiginde en gec 0.25 sn icinde algilayip evi yikar (ASLA havada kalmaz!)
            if (!watchdogSuspendedThisTick)
            {
                _groundWatchdogTimer += dt;
            }
            if (!watchdogSuspendedThisTick && _groundWatchdogTimer >= 0.25f && worldChunks != null && worldChunks.Count > 0)
            {
                _groundWatchdogTimer = 0f;
                _soilSampler.WorldChunks = worldChunks;
                bool anyPostLostSoil = false;

                int wdCandCount = -1;
                if (SpatialIndex.IndexedPieceCount > 0)
                {
                    float qMinX, qMinZ, qMaxX, qMaxZ;
                    if (PlayerTransformRef != null)
                    {
                        Vector3 pPos = PlayerTransformRef.position;
                        const float watchdogRadiusM = 32.0f;
                        qMinX = pPos.x - watchdogRadiusM;
                        qMinZ = pPos.z - watchdogRadiusM;
                        qMaxX = pPos.x + watchdogRadiusM;
                        qMaxZ = pPos.z + watchdogRadiusM;
                    }
                    else
                    {
                        int minCx = int.MaxValue, maxCx = int.MinValue;
                        int minCz = int.MaxValue, maxCz = int.MinValue;
                        foreach (KeyValuePair<(int cx, int cz), uint[]> kv in worldChunks)
                        {
                            if (kv.Key.cx < minCx) minCx = kv.Key.cx;
                            if (kv.Key.cx > maxCx) maxCx = kv.Key.cx;
                            if (kv.Key.cz < minCz) minCz = kv.Key.cz;
                            if (kv.Key.cz > maxCz) maxCz = kv.Key.cz;
                        }
                        qMinX = minCx * 16.0f;
                        qMinZ = minCz * 16.0f;
                        qMaxX = (maxCx + 1) * 16.0f;
                        qMaxZ = (maxCz + 1) * 16.0f;
                    }

                    wdCandCount = SpatialIndex.QueryAabbXZ(
                        qMinX,
                        qMinZ,
                        qMaxX,
                        qMaxZ,
                        _watchdogSpatialScratch,
                        _spatialVisitStampScratch,
                        ref _spatialVisitStampCounter);
                }

                int wdLimit = wdCandCount >= 0 ? wdCandCount : _pieceCount;
                for (int q = 0; q < wdLimit; q++)
                {
                    int i = wdCandCount >= 0 ? _watchdogSpatialScratch[q] : q;
                    if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                    // Faz M2: Dokunulmamis prosedurel yerlesim binalari ucus/streaming sirasinda yanlis zemin cokusu tetiklemez
                    if ((_pieceSettlementFlags[i] & 1) != 0 && (_pieceSettlementFlags[i] & 2) == 0) continue;
                    (int pcx, int pcz) = ComputeBakedChunkCoord(_pieces[i].Position);
                    if (!worldChunks.ContainsKey((pcx, pcz))) continue;
                    if (_pieces[i].Kind != RigidTimberPieceKind.Post)
                    {
                        if ((_pieces[i].Flags & 2) != 0)
                        {
                            if (IsGroundedNonPostPieceUndermined(i, checkDirectColumnFootVoid: true))
                            {
                                _pieces[i].Flags &= unchecked((byte)~2);
                                anyPostLostSoil = true;
                                MarkIslandDirty(_pieces[i].IslandId);
                            }
                        }
                        continue;
                    }
                    if ((_pieces[i].Flags & 2) != 0)
                    {
                        UpdateOpenHolePostSupport(i, worldChunks, out bool changedOpenHole);
                        if (changedOpenHole)
                        {
                            anyPostLostSoil = true;
                            MarkIslandDirty(_pieces[i].IslandId);
                        }
                        continue;
                    }
                    float prevD = _soilProfiles[i].EmbedDepthM;
                    bool hadCollar = _soilProfiles[i].HasStoneCollar != 0;
                    float prevComp = _soilProfiles[i].CompactionFactor > 0.1f ? _soilProfiles[i].CompactionFactor : 0.88f;
                    SoilEmbedProfile fresh = SoilEmbedmentEvaluator.SampleAndBuildProfile(in _pieces[i], _soilSampler, compactionFactor: prevComp, hasStoneCollar: hadCollar);
                    if (MathF.Abs(fresh.EmbedDepthM - prevD) >= 0.20f)
                    {
                        _soilProfiles[i] = fresh;
                        anyPostLostSoil = true;
                        MarkIslandDirty(_pieces[i].IslandId);
                    }
                }
                if (anyPostLostSoil)
                {
                    ReevaluateStaticEquilibrium(worldChunks);
                }
            }

            // Alan B (B.8 Q-B10): Uyuyan yapilardaki 1.50s diegetic catlak geri sayimi
            // 'if (!_hasDynamicPieces) return;' ONCESINE tasindi! (Hic catlak parca yoksa 0.00 ms uyku korunur.)
            if (_hasWarningCrackPieces)
            {
                bool anyLeft = false;
                bool anyExpired = false;
                float stepDt = Mathf.Clamp(dt, 0f, 0.10f);
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0 || _pieceWarningCrackTimerSec[i] <= 0f) continue;
                    _pieceWarningCrackTimerSec[i] -= stepDt;
                    if (_pieceWarningCrackTimerSec[i] <= 0f)
                    {
                        _pieceWarningCrackTimerSec[i] = 0f;
                        _pieceWarningCrackExpired[i] = 1;
                        MarkIslandDirty(_pieces[i].IslandId);
                        anyExpired = true;
                    }
                    else
                    {
                        anyLeft = true;
                    }
                }
                _hasWarningCrackPieces = anyLeft;
                if (anyExpired)
                {
                    ReevaluateStaticEquilibrium(worldChunks);
                }
            }

            if (!_hasDynamicPieces)
            {
                FlushDirtyStaticTimberChunks(maxChunksBudget: 2);
                return; // 0.00 ms uyku durumu!
            }

            if (_activeDynamicPieceIndices.Count == 0)
            {
                RebuildActiveDynamicPieceList();
                if (_activeDynamicPieceIndices.Count == 0)
                {
                    FlushDirtyStaticTimberChunks(maxChunksBudget: 2);
                    return;
                }
            }

            // Faz M5: Teardown-tipi enkaz budama — aktif dinamik parca sayisi <= 96 tavaninda tutulur
            bool anyDemotedToBaked = false;
            if (_activeDynamicPieceIndices.Count > MaxActiveDynamicDebrisCap)
            {
                if (PruneExcessActiveDynamicDebris(MaxActiveDynamicDebrisCap) > 0)
                {
                    anyDemotedToBaked = true;
                }
            }

            _soilSampler.WorldChunks = worldChunks;
            bool needPrevVelScan = false;
            int activeCount = _activeDynamicPieceIndices.Count;
            for (int a = 0; a < activeCount; a++)
            {
                int i = _activeDynamicPieceIndices[a];
                if ((uint)i < (uint)_pieceCount && _pieceRemoved[i] == 0 && _pieces[i].State == RigidTimberState.DynamicActive)
                {
                    _prevVerticalVel[i] = _pieces[i].LinearVelocity.Y;
                    if (_pieces[i].LinearVelocity.LengthSquared() > 9.0f) needPrevVelScan = true;
                }
            }

            float clampedDt = Mathf.Clamp(dt, 0.001f, 0.033f);
            _xpbdSolver.StepActiveDynamics(
                _pieces.AsSpan(0, _pieceCount),
                _bonds.AsSpan(0, _bondCount),
                _soilSampler,
                clampedDt,
                _simTick,
                RigidTimberPhysicsTraceRecorder.Shared,
                SpatialIndex,
                _activeDynamicPieceIndices);

            // Yukaridan dusen parcalarin kinetik carpma hasari + alttaki parcalara zincirleme enerji aktarimi + 2'ye kirilma!
            // Donma korumasi: kare basina maks 4 bolunme ve toplam aktif dinamik enkaz tavani (MaxActiveDynamicDebrisCap)
            Span<int> fracturedScratch = stackalloc int[8];
            int countBeforeSplit = _pieceCount;
            int activeBeforeSplit = _activeDynamicPieceIndices.Count;
            int splitsThisFrame = 0;
            if (needPrevVelScan)
            {
                for (int a = 0; a < activeBeforeSplit && splitsThisFrame < 4; a++)
                {
                    if (a >= _activeDynamicPieceIndices.Count) break;
                    int i = _activeDynamicPieceIndices[a];
                    if ((uint)i >= (uint)countBeforeSplit || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.DynamicActive) continue;
                    float prevVy = _prevVerticalVel[i];
                    float curVy = _pieces[i].LinearVelocity.Y;
                    float impactDecel = MathF.Max(0f, (-prevVy) - MathF.Max(0f, -curVy));
                    if (impactDecel >= TimberImpactFractureSystem.MinDamagingImpactSpeedMps)
                    {
                        int fracCount = TimberImpactFractureSystem.EvaluateImpactAndCascadeEnergy(
                            i, impactDecel, _pieces.AsSpan(0, countBeforeSplit), fracturedScratch);
                        for (int f = 0; f < fracCount && splitsThisFrame < 4; f++)
                        {
                            if (TrySplitFracturedPieceInHalf(fracturedScratch[f]))
                            {
                                splitsThisFrame++;
                            }
                        }
                    }
                }
            }

            // Faz M5: O(ActiveDyn) geriye dogru dongu — yalnizca aktif dinamik parcalari isle (50.000 statik parcayi tarama!)
            for (int a = _activeDynamicPieceIndices.Count - 1; a >= 0; a--)
            {
                int i = _activeDynamicPieceIndices[a];
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0)
                {
                    UnregisterActiveDynamicPiece(i);
                    continue;
                }

                RigidTimberState st = _pieces[i].State;
                if (st == RigidTimberState.DynamicActive)
                {
                    _pieceDynamicAgeSec[i] += clampedDt;
                    bool microJitterSettled =
                        (_pieces[i].LinearVelocity.LengthSquared() < 0.0025f && _pieces[i].AngularVelocity.LengthSquared() < 0.0025f) ||
                        (_pieceDynamicAgeSec[i] >= 5.0f && _pieces[i].LinearVelocity.LengthSquared() < 0.12f);
                    if (microJitterSettled)
                    {
                        _pieceSettleAccumSec[i] += clampedDt;
                        if (_pieceSettleAccumSec[i] >= 0.45f || _pieceDynamicAgeSec[i] >= 5.0f)
                        {
                            _pieces[i].State = RigidTimberState.RestingUnfastened;
                            _pieces[i].InvMass = 0f;
                            _pieces[i].LinearVelocity = SysVec3.Zero;
                            _pieces[i].AngularVelocity = SysVec3.Zero;
                            _pieces[i].IslandId = 0;
                            _pieceSettleAccumSec[i] = 0f;
                            _pieceDynamicAgeSec[i] = 0f;
                            UnregisterActiveDynamicPiece(i);
                            SyncPieceVisualLifecycle(i);
                            anyDemotedToBaked = true;
                            continue;
                        }
                    }
                    else
                    {
                        _pieceSettleAccumSec[i] = 0f;
                    }

                    SyncPieceVisualLifecycle(i);
                    UpsertPieceInSpatialIndex(i);
                    if (_pieceVisuals[i] != null)
                    {
                        Transform tr = _pieceVisuals[i]!.transform;
                        tr.position = ToUnityVec3(_pieces[i].Position);
                        tr.rotation = ToUnityQuat(_pieces[i].Rotation);
                    }
                }
                else if (st == RigidTimberState.StaticLooseEntity)
                {
                    _pieces[i].State = RigidTimberState.RestingUnfastened;
                    _pieces[i].InvMass = 0f;
                    _pieces[i].LinearVelocity = SysVec3.Zero;
                    _pieces[i].AngularVelocity = SysVec3.Zero;
                    _pieces[i].IslandId = 0;
                    _pieceSettleAccumSec[i] = 0f;
                    _pieceDynamicAgeSec[i] = 0f;
                    UnregisterActiveDynamicPiece(i);
                    SyncPieceVisualLifecycle(i);
                    anyDemotedToBaked = true;
                }
                else
                {
                    _pieceSettleAccumSec[i] = 0f;
                    _pieceDynamicAgeSec[i] = 0f;
                    UnregisterActiveDynamicPiece(i);
                    if (_pieceVisuals[i] != null && !ShouldPieceUseIndividualDynamicVisual(i))
                    {
                        SyncPieceVisualLifecycle(i);
                        anyDemotedToBaked = true;
                    }
                }
            }

            if (_activeDynamicPieceIndices.Count > MaxActiveDynamicDebrisCap)
            {
                if (PruneExcessActiveDynamicDebris(MaxActiveDynamicDebrisCap) > 0)
                {
                    anyDemotedToBaked = true;
                }
            }

            if (anyDemotedToBaked)
            {
                MarkStructureDirty();
            }

            if (_activeDynamicPieceIndices.Count == 0)
            {
                _hasDynamicPieces = false;
                RigidTimberPhysicsTraceRecorder.Shared.FlushToJsonl(System.IO.Path.Combine(Application.dataPath, "..", "Logs"));
            }

            FlushDirtyStaticTimberChunks(maxChunksBudget: 2);
        }

        private void MarkIslandPlayerModified(int islandId)
        {
            if (islandId <= 0) return;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].IslandId != islandId) continue;
                if ((_pieceSettlementFlags[i] & 1) != 0)
                {
                    _pieceSettlementFlags[i] |= 2;
                }
            }
        }

        private int ReevaluateStaticEquilibrium(Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _needsStaticReeval = false;
            if (_pieceCount == 0)
            {
                _dirtyIslandIds.Clear();
                _reevalAllIslands = false;
                return 0;
            }

            bool evalAll = _reevalAllIslands || _dirtyIslandIds.Count == 0;
            _dirtyIslandIdsScratch.Clear();
            if (!evalAll)
            {
                foreach (int islId in _dirtyIslandIds)
                {
                    if (islId > 0) _dirtyIslandIdsScratch.Add(islId);
                }
            }

            _soilSampler.WorldChunks = worldChunks;
            int totalWoken = 0;
            if (evalAll)
            {
                // Faz M2: Yalnizca oyuncu-insa veya degistirilmis adalari degerlendir;
                // dokunulmamis prosedurel yerlesim adalarini ucus/streaming sirasinda yikma!
                _clearedIslandsScratch.Clear();
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0) continue;
                    int isl = _pieces[i].IslandId;
                    if (isl <= 0) continue;
                    if ((_pieceSettlementFlags[i] & 1) == 0 || (_pieceSettlementFlags[i] & 2) != 0)
                    {
                        _clearedIslandsScratch.Add(isl);
                    }
                }
                foreach (int isl in _clearedIslandsScratch)
                {
                    totalWoken += _staticSolver.EvaluateDirtyIslandWithSnow(
                        isl,
                        _pieces.AsSpan(0, _pieceCount),
                        _soilProfiles.AsSpan(0, _pieceCount),
                        _bonds.AsSpan(0, _bondCount),
                        SysVec3.Zero,
                        _simTick,
                        roofSnowLoadKgPerSqM: 0f,
                        _pieceMaterialIds.AsSpan(0, _pieceCount),
                        _pieceRole.AsSpan(0, _pieceCount),
                        _pieceMortarType.AsSpan(0, _pieceCount),
                        _pieceCureRatio01.AsSpan(0, _pieceCount),
                        _pieceTempFlags.AsSpan(0, _pieceCount),
                        _pieceConcreteMixKind.AsSpan(0, _pieceCount),
                        _pieceStructuralMetaFlags.AsSpan(0, _pieceCount),
                        _pieceWarningFlags.AsSpan(0, _pieceCount),
                        _groundWind10mMps,
                        _groundWind10mDirXZ,
                        plannedOutriggerCount: 0,
                        intactOutriggerCount: 0,
                        RigidTimberPhysicsTraceRecorder.Shared);
                }
            }
            else
            {
                for (int d = 0; d < _dirtyIslandIdsScratch.Count; d++)
                {
                    totalWoken += _staticSolver.EvaluateDirtyIslandWithSnow(
                        _dirtyIslandIdsScratch[d],
                        _pieces.AsSpan(0, _pieceCount),
                        _soilProfiles.AsSpan(0, _pieceCount),
                        _bonds.AsSpan(0, _bondCount),
                        SysVec3.Zero,
                        _simTick,
                        roofSnowLoadKgPerSqM: 0f,
                        _pieceMaterialIds.AsSpan(0, _pieceCount),
                        _pieceRole.AsSpan(0, _pieceCount),
                        _pieceMortarType.AsSpan(0, _pieceCount),
                        _pieceCureRatio01.AsSpan(0, _pieceCount),
                        _pieceTempFlags.AsSpan(0, _pieceCount),
                        _pieceConcreteMixKind.AsSpan(0, _pieceCount),
                        _pieceStructuralMetaFlags.AsSpan(0, _pieceCount),
                        _pieceWarningFlags.AsSpan(0, _pieceCount),
                        _groundWind10mMps,
                        _groundWind10mDirXZ,
                        plannedOutriggerCount: 0,
                        intactOutriggerCount: 0,
                        RigidTimberPhysicsTraceRecorder.Shared);
                }
            }

            // Alan B (B.5b/B.8): Diegetic catlak bayragindan 1.50s zamanlayici + sure dolumunda gercek cokme (HUD/ekran yazisi YOK!)
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                byte wf = _pieceWarningFlags[i];
                bool wantsStrainTimer = _pieces[i].State == RigidTimberState.StaticAnchored &&
                                        (wf & TimberStaticEquilibriumSolver.WarningFlagStrainCrack) != 0 &&
                                        (wf & TimberStaticEquilibriumSolver.WarningFlagImmediateCollapse) == 0;
                if (wantsStrainTimer)
                {
                    if (_pieceWarningCrackExpired[i] != 0)
                    {
                        // 1.50s doldu ve oyuncu hala destek eklemedi -> sonsuz dongu YOK, gercek cokme!
                        _pieceWarningCrackExpired[i] = 0;
                        _pieceWarningCrackTimerSec[i] = 0f;
                        TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), _pieces[i].PieceId);
                        _pieces[i].State = RigidTimberState.DynamicActive;
                        _pieces[i].InvMass = 1.0f / Mathf.Max(1.0f, _pieces[i].MassKg);
                        _pieces[i].Damage01 = 1.0f;
                        _pieces[i].SleepTimerSec = 0f;
                        RegisterActiveDynamicPiece(i);
                        SyncPieceVisualLifecycle(i, _lastSharedVoxelMat);
                        totalWoken++;
                    }
                    else if (_pieceWarningCrackTimerSec[i] <= 0f)
                    {
                        _pieceWarningCrackTimerSec[i] = TimberStaticEquilibriumSolver.WarningCrackStrainDurationSec;
                        _hasWarningCrackPieces = true;
                        OnStructuralDiegeticWarning?.Invoke(ToUnityVec3(_pieces[i].Position), wf);
                    }
                }
                else if (_pieceWarningCrackTimerSec[i] > 0f || _pieceWarningCrackExpired[i] != 0)
                {
                    // Oyuncu destek ekledi veya parca zaten coktu -> catlak durduruldu
                    _pieceWarningCrackTimerSec[i] = 0f;
                    _pieceWarningCrackExpired[i] = 0;
                }
            }

            totalWoken += WakeUnsupportedRestingPieces(worldChunks);

            // Step 3.5: O(B + P) tek geciste canli LoadBearingVerticalOrSeat destegi kontrolu (5.000+ parcada 0 takilma!)
            Array.Clear(_pieceHasLiveLoadSupportScratch, 0, _pieceCount);
            for (int b = 0; b < _bondCount; b++)
            {
                ref readonly CornerBond4Interface bond = ref _bonds[b];
                if (bond.IsActive == 0 || bond.IntactCornerCount() == 0) continue;
                if (bond.LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;

                int idxA = FindPieceIndexById(bond.PieceA);
                int idxB = FindPieceIndexById(bond.PieceB);
                if (idxA < 0 || idxB < 0) continue;

                if (_pieces[idxB].State == RigidTimberState.StaticAnchored)
                {
                    _pieceHasLiveLoadSupportScratch[idxA] = 1;
                }
                if (_pieces[idxA].State == RigidTimberState.StaticAnchored)
                {
                    _pieceHasLiveLoadSupportScratch[idxB] = 1;
                }
            }

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if ((_pieceSettlementFlags[i] & 1) != 0 && (_pieceSettlementFlags[i] & 2) == 0) continue;
                if (!evalAll && !_dirtyIslandIds.Contains(_pieces[i].IslandId)) continue;
                RigidTimberPieceKind k = _pieces[i].Kind;
                bool requiresLiveLoadSupport =
                    k == RigidTimberPieceKind.Plank ||
                    k == RigidTimberPieceKind.RoofSheathing ||
                    k == RigidTimberPieceKind.SteelDeck ||
                    ((k == RigidTimberPieceKind.ConcreteElement ||
                      k == RigidTimberPieceKind.MasonryBlock ||
                      k == RigidTimberPieceKind.SteelHBeam) && (_pieces[i].Flags & 2) == 0);
                if (!requiresLiveLoadSupport) continue;

                if (_pieceHasLiveLoadSupportScratch[i] == 0)
                {
                    TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), _pieces[i].PieceId);
                    _pieces[i].State = RigidTimberState.DynamicActive;
                    _pieces[i].InvMass = 1.0f / Mathf.Max(1.0f, _pieces[i].MassKg);
                    _pieces[i].SleepTimerSec = 0f;
                    totalWoken++;
                }
            }

            _dirtyIslandIds.Clear();
            _reevalAllIslands = false;

            if (totalWoken > 0)
            {
                RebuildActiveDynamicPieceList();
                for (int a = 0; a < _activeDynamicPieceIndices.Count; a++)
                {
                    SyncPieceVisualLifecycle(_activeDynamicPieceIndices[a], _lastSharedVoxelMat);
                }
                MarkStructureDirty();
                RigidTimberPhysicsTraceRecorder.Shared.FlushToJsonl(System.IO.Path.Combine(Application.dataPath, "..", "Logs"));
            }

            SyncAllPieceAnchoredNotifications();
            return totalWoken;
        }

        private int AddCylinderPieceInternal(
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            float lengthM,
            float diameterM,
            SysVec3 pos,
            SysQuat rot,
            int islandId,
            byte materialId,
            Material? sharedVoxelMat)
        {
            int idx = AllocatePieceSlot();
            uint id = _nextPieceId++;

            RigidStructurePiece piece = RigidStructurePiece.Create(id, kind, species, lengthM, diameterM, pos, rot);
            piece.IslandId = islandId;
            _pieces[idx] = piece;
            _pieceIdToIdx[id] = idx;
            _soilProfiles[idx] = default;
            _carpentryProfiles[idx] = default;
            _pieceVisuals[idx] = null;
            _pieceCustomLocalTris[idx] = null;
            _pieceGeometryShapeKind[idx] = 0;
            _pieceFastenerPins[idx] = default;
            _pieceRafterHardware[idx] = default;
            _pieceIsInBakedChunk[idx] = 0;
            _pieceSettleAccumSec[idx] = 0f;
            _pieceDynamicAgeSec[idx] = 0f;
            _pieceRemoved[idx] = 0;
            _pieceAnchoredNotified[idx] = 0;
            _pieceSettlementFlags[idx] = 0;
            _activeDynamicSlotOfPiece[idx] = -1;
            _gablePieceRole[idx] = 0;
            _gableWattleState[idx] = 0;
            _wallPlasterStage[idx] = 0;
            _wallPlasterCure01[idx] = 0f;
            _interiorRoleFlags[idx] = 0;
            _plankStripCount[idx] = 1;
            _pieceMaterialIds[idx] = materialId;
            ResetPieceStructuralMetadataSlot(idx);
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            float r = diameterM * 0.5f;
            _pieceHalfExtents[idx] = new Vector3(r, lengthM * 0.5f, r);
            if (islandId > 0) _dirtyIslandIds.Add(islandId);
            SyncPieceVisualLifecycle(idx, sharedVoxelMat);
            MarkStructureDirty();
            return idx;
        }

        /// <summary>
        /// [F2] Genel Test Menusu (U1): Kalin-Ince-Kalin (Mese O50 -> Sogut O18 -> Mese O50) 3 sirali kutuk duvar ornegi kurar.
        /// </summary>
        public int SpawnThickThinThickTestWall(Vector3 baseCenterPos, float yawDeg, Material? sharedVoxelMat)
        {
            int islandId = _nextIslandId++;
            Quaternion qHoriz = Quaternion.Euler(0f, yawDeg, 0f) * Quaternion.Euler(0f, 0f, 90f);
            SysQuat sRot = new SysQuat(qHoriz.x, qHoriz.y, qHoriz.z, qHoriz.w);

            float[] diams = { 0.50f, 0.18f, 0.50f };
            TimberWoodSpecies[] species = { TimberWoodSpecies.Oak, TimberWoodSpecies.Willow, TimberWoodSpecies.Oak };
            byte[] mats = { MaterialIdCatalog.OakWood, MaterialIdCatalog.SpiritWood, MaterialIdCatalog.OakWood };

            float curY = baseCenterPos.y;
            for (int i = 0; i < 3; i++)
            {
                float d = diams[i];
                float centerY = curY + d * 0.5f;
                int idx = AddCylinderPieceInternal(
                    RigidTimberPieceKind.Log,
                    species[i],
                    3.20f,
                    d,
                    new SysVec3(baseCenterPos.x, centerY, baseCenterPos.z),
                    sRot,
                    islandId,
                    mats[i],
                    sharedVoxelMat);
                _pieces[idx].State = RigidTimberState.StaticAnchored;
                _pieces[idx].InvMass = 0f;
                curY += d;
            }
            return 3;
        }

        private int AddBoxPieceInternal(
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            Vector3 fullSize,
            SysVec3 pos,
            SysQuat rot,
            int islandId,
            byte materialId,
            Material? sharedVoxelMat)
        {
            int idx = AllocatePieceSlot();
            uint id = _nextPieceId++;

            float eqLen = Mathf.Max(fullSize.x, fullSize.z);
            float eqDiam = Mathf.Max(0.20f, fullSize.y);
            RigidStructurePiece piece = RigidStructurePiece.Create(id, kind, species, eqLen, eqDiam, pos, rot);
            piece.IslandId = islandId;
            piece.HalfExtents = new SysVec3(fullSize.x * 0.5f, fullSize.y * 0.5f, fullSize.z * 0.5f);
            _pieces[idx] = piece;
            _pieceIdToIdx[id] = idx;
            _soilProfiles[idx] = default;
            _carpentryProfiles[idx] = default;
            _pieceVisuals[idx] = null;
            _pieceCustomLocalTris[idx] = null;
            _pieceGeometryShapeKind[idx] = 1;
            _pieceFastenerPins[idx] = default;
            _pieceRafterHardware[idx] = default;
            _pieceIsInBakedChunk[idx] = 0;
            _pieceSettleAccumSec[idx] = 0f;
            _pieceDynamicAgeSec[idx] = 0f;
            _pieceRemoved[idx] = 0;
            _pieceAnchoredNotified[idx] = 0;
            _pieceSettlementFlags[idx] = 0;
            _activeDynamicSlotOfPiece[idx] = -1;
            _gablePieceRole[idx] = 0;
            _gableWattleState[idx] = 0;
            _wallPlasterStage[idx] = 0;
            _wallPlasterCure01[idx] = 0f;
            _interiorRoleFlags[idx] = 0;
            _plankStripCount[idx] = 1;
            _pieceMaterialIds[idx] = materialId;
            ResetPieceStructuralMetadataSlot(idx);
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            _pieceHalfExtents[idx] = fullSize * 0.5f;
            if (islandId > 0) _dirtyIslandIds.Add(islandId);
            SyncPieceVisualLifecycle(idx, sharedVoxelMat);
            MarkStructureDirty();
            return idx;
        }

        private bool TrySplitFracturedPieceInHalf(int idx)
        {
            if (idx < 0 || idx >= _pieceCount || _pieceRemoved[idx] != 0) return false;
            if (_pieceCount >= MaxActivePiecesCap - ReserveHeadroomPieces) return false;
            RigidStructurePiece orig = _pieces[idx];
            if (orig.SplitParentId != 0 || orig.LengthM < 1.8f) return false; // En fazla 1 kez bolunur -> asla ustel patlama olmaz!

            byte matId = _pieceMaterialIds[idx] != 0 ? _pieceMaterialIds[idx] : MaterialIdCatalog.OakWood;
            Vector3 halfExt = _pieceHalfExtents[idx];
            bool isBox = halfExt.x > orig.DiameterM * 0.65f || halfExt.z > orig.DiameterM * 0.65f;

            // Orijinal parcayi kaldir ve yerine 2 yari parca olustur (birbirinden ayrilarak duserler)
            MarkPieceRemovedAndCleanupVisual(idx);
            for (int b = 0; b < _bondCount; b++)
            {
                if (_bonds[b].PieceA == orig.PieceId || _bonds[b].PieceB == orig.PieceId)
                {
                    _bonds[b].IsActive = 0;
                }
            }

            Quaternion uRot = ToUnityQuat(orig.Rotation);
            Vector3 splitAxis = isBox ? (uRot * Vector3.right) : (uRot * Vector3.up);
            float offset = isBox ? (halfExt.x * 0.52f) : (orig.LengthM * 0.26f);

            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 childPos = ToUnityVec3(orig.Position) + splitAxis * (s * offset);
                int cIdx;
                if (isBox)
                {
                    Vector3 childSize = new Vector3(halfExt.x * 0.96f, halfExt.y * 2f, halfExt.z * 2f);
                    cIdx = AddBoxPieceInternal(orig.Kind, orig.Species, childSize, ToSysVec3(childPos), orig.Rotation, orig.IslandId, matId, _lastSharedVoxelMat);
                }
                else
                {
                    cIdx = AddCylinderPieceInternal(orig.Kind, orig.Species, orig.LengthM * 0.48f, orig.DiameterM, ToSysVec3(childPos), orig.Rotation, orig.IslandId, matId, _lastSharedVoxelMat);
                }
                _pieces[cIdx].SplitParentId = orig.PieceId;
                _pieces[cIdx].State = RigidTimberState.DynamicActive;
                _pieces[cIdx].InvMass = 1.0f / Mathf.Max(1.0f, _pieces[cIdx].MassKg);
                _pieces[cIdx].LinearVelocity = orig.LinearVelocity + ToSysVec3(splitAxis * (s * 0.85f));
                _pieces[cIdx].AngularVelocity = orig.AngularVelocity;
                RegisterActiveDynamicPiece(cIdx);
                SyncPieceVisualLifecycle(cIdx, _lastSharedVoxelMat);
            }
            MarkStructureDirty();
            return true;
        }

        private void AddBondInternal(int idxA, int idxB, TimberJoineryKind joinery, float diam, SysVec3 worldPos)
        {
            StructuralBondLoadRole role = ClassifyStructuralBondLoadRole(idxA, idxB, worldPos, SysVec3.UnitY);
            AddBondInternalWithRole(idxA, idxB, joinery, diam, worldPos, SysVec3.UnitY, role);
        }

        private int AddBondInternalWithRole(
            int idxA,
            int idxB,
            TimberJoineryKind joinery,
            float diam,
            SysVec3 worldPos,
            SysVec3 contactNormalWorld,
            StructuralBondLoadRole loadRole)
        {
            int islA = _pieces[idxA].IslandId;
            int islB = _pieces[idxB].IslandId;
            if (islA != islB && islA > 0 && islB > 0)
            {
                int targetIsl = Math.Min(islA, islB);
                int oldIsl = Math.Max(islA, islB);
                if (_dirtyIslandIds.Remove(oldIsl))
                {
                    _dirtyIslandIds.Add(targetIsl);
                }
                for (int k = 0; k < _pieceCount; k++)
                {
                    if (_pieces[k].IslandId == oldIsl)
                    {
                        _pieces[k].IslandId = targetIsl;
                    }
                }
            }

            EnsureBondCapacity(_bondCount + 1);
            float half = diam * 0.5f;
            SysVec3 nrm = contactNormalWorld.LengthSquared() > 1e-6f ? SysVec3.Normalize(contactNormalWorld) : SysVec3.UnitY;
            int bondIdx = _bondCount++;
            CornerBond4Interface created = ReducedAemBondEvaluator.CreateInterface(
                _nextBondId++,
                in _pieces[idxA],
                in _pieces[idxB],
                worldPos,
                nrm,
                half,
                half,
                joinery);
            created.LoadRole = loadRole;
            _bonds[bondIdx] = created;
            MarkStructureDirty();
            return bondIdx;
        }

        public bool TryApplyAtticStrawOrEaveGutterAimed(
            Vector3 playerPos,
            Vector3 aimOrigin,
            Vector3 aimForward,
            bool isGutter,
            out string feedback)
        {
            feedback = string.Empty;
            Vector3 fwd = aimForward.sqrMagnitude > 0.001f ? aimForward.normalized : Vector3.forward;
            int bestIdx = -1;
            float bestDist = 5.5f;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                Vector3 p = ToUnityVec3(_pieces[i].Position);
                if ((p - playerPos).sqrMagnitude > 6.2f * 6.2f) continue;

                if (isGutter)
                {
                    if (_pieces[i].Kind != RigidTimberPieceKind.RoofSheathing && _pieces[i].Kind != RigidTimberPieceKind.Rafter && _pieces[i].Kind != RigidTimberPieceKind.Beam) continue;
                    if ((_interiorRoleFlags[i] & 4) != 0) continue;
                }
                else
                {
                    if (_pieces[i].Kind != RigidTimberPieceKind.Plank || p.y < playerPos.y + 1.15f) continue;
                    if ((_interiorRoleFlags[i] & 1) != 0) continue;
                }

                if (TryRaycastPieceObb(i, aimOrigin, fwd, bestDist, out float hitDist))
                {
                    bestDist = hitDist;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0) return false;
            if (isGutter)
            {
                _interiorRoleFlags[bestIdx] |= 4;
                if (_pieceGeometryShapeKind[bestIdx] == 1)
                {
                    RebuildBoxStripVisual(bestIdx);
                }
                else
                {
                    RebuildPieceMeshVisual(bestIdx);
                }
                feedback = "🌧️ Çatı saçağına OYMA AHŞAP YAĞMUR OLUĞU takıldı! Altındaki Yağmur Fıçısı yağmurda 3× hızlı dolar.";
            }
            else
            {
                _interiorRoleFlags[bestIdx] |= 1;
                RebuildBoxStripVisual(bestIdx);
                feedback = "🌾 Tavan döşemesine ÇATI ARASI SAMAN YALITIMI serildi! Oda ısı kaybı azaldı.";
            }
            return true;
        }

        public void RebuildPieceMeshVisual(int idx)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return;
            if (_pieceVisuals[idx] == null)
            {
                MarkBakedPieceMutatedInPlace(idx);
                return;
            }
            var mf = _pieceVisuals[idx]!.GetComponent<MeshFilter>();
            if (mf == null) return;

            _meshScratch.Clear();
            EmitPieceCompleteLocalTriangles(idx, _meshScratch, includeHardwareAndPins: false);
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"TimberMesh_{_pieces[idx].PieceId}_Carved");

            ref readonly RigidStructurePiece piece = ref _pieces[idx];
            float r = piece.DiameterM * 0.5f;
            Transform tr = _pieceVisuals[idx]!.transform;
            tr.position = ToUnityVec3(piece.Position);
            tr.rotation = ToUnityQuat(piece.Rotation);
            CapsuleCollider? cc = _pieceVisuals[idx]!.GetComponent<CapsuleCollider>();
            if (cc != null)
            {
                cc.radius = Mathf.Max(0.02f, r);
                cc.height = Mathf.Max(piece.DiameterM, piece.LengthM);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte ResolvePlasterCoatMaterialId(WallPlasterStage stage, byte paintColorId)
        {
            if (paintColorId >= 1 && paintColorId <= 8)
            {
                return (byte)(MaterialIdCatalog.PlasterPaintWhite + (paintColorId - 1));
            }
            return stage switch
            {
                WallPlasterStage.ClayStrawPlasterWet => MaterialIdCatalog.Clay,
                WallPlasterStage.ClayStrawPlasterCured => MaterialIdCatalog.AdobeBrickBlock,
                WallPlasterStage.LimeWashedPlaster => MaterialIdCatalog.LimeWashPlaster,
                _ => MaterialIdCatalog.AdobeBrickBlock
            };
        }

        private static void EmitWallPlasterCoat(
            List<FacetedVoxelTriangle> dst,
            float radius,
            float yMin,
            float yMax,
            WallPlasterStage stage,
            byte paintColorId = 0)
        {
            byte plasterMat = ResolvePlasterCoatMaterialId(stage, paintColorId);
            float coatR = radius + 0.016f;
            float pMin = yMin + 0.05f;
            float pMax = yMax - 0.05f;
            if (pMax <= pMin + 0.10f) return;

            const int sides = 8;
            const float halfStep = Mathf.PI / sides;
            for (int i = 0; i < sides; i++)
            {
                float aMid = (i / (float)sides) * Mathf.PI * 2f;
                float a0 = aMid - halfStep;
                float a1 = aMid + halfStep;
                Vector3 nOut = new Vector3(Mathf.Cos(aMid), 0f, Mathf.Sin(aMid));
                Vector2 dir0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * coatR;
                Vector2 dir1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * coatR;
                EmitQuad(
                    dst,
                    new Vector3(dir0.x, pMin, dir0.y),
                    new Vector3(dir0.x, pMax, dir0.y),
                    new Vector3(dir1.x, pMax, dir1.y),
                    new Vector3(dir1.x, pMin, dir1.y),
                    nOut,
                    plasterMat);
            }
        }

        private static void EmitWallPlasterCoatBox(
            List<FacetedVoxelTriangle> dst,
            Vector3 he,
            float yCenterOffset,
            WallPlasterStage stage,
            byte paintColorId)
        {
            byte plasterMat = ResolvePlasterCoatMaterialId(stage, paintColorId);
            const float coatOffsetM = 0.010f;
            float yMin = yCenterOffset - he.y;
            float yMax = yCenterOffset + he.y;
            float xOff = he.x + coatOffsetM;
            float zOff = he.z + coatOffsetM;

            // Z-fighting olmadan yan duvarlarla tam birlesen 4 dikey siva/boya kabugu (+Z, -Z, +X, -X)
            EmitQuad(dst,
                new Vector3(-he.x, yMin, -zOff),
                new Vector3(-he.x, yMax, -zOff),
                new Vector3(he.x, yMax, -zOff),
                new Vector3(he.x, yMin, -zOff),
                Vector3.back, plasterMat);
            EmitQuad(dst,
                new Vector3(he.x, yMin, zOff),
                new Vector3(he.x, yMax, zOff),
                new Vector3(-he.x, yMax, zOff),
                new Vector3(-he.x, yMin, zOff),
                Vector3.forward, plasterMat);
            EmitQuad(dst,
                new Vector3(-xOff, yMin, he.z),
                new Vector3(-xOff, yMax, he.z),
                new Vector3(-xOff, yMax, -he.z),
                new Vector3(-xOff, yMin, -he.z),
                Vector3.left, plasterMat);
            EmitQuad(dst,
                new Vector3(xOff, yMin, -he.z),
                new Vector3(xOff, yMax, -he.z),
                new Vector3(xOff, yMax, he.z),
                new Vector3(xOff, yMin, he.z),
                Vector3.right, plasterMat);
        }

        public void ClassifyRainBarrelRoofContext(
            Vector3 barrelPos,
            out bool hasGutter,
            out bool underEaveDrip,
            out bool blockedUnderRoof)
        {
            hasGutter = false;
            underEaveDrip = false;
            blockedUnderRoof = false;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                Vector3 p = ToUnityVec3(_pieces[i].Position);
                if ((_interiorRoleFlags[i] & 4) != 0)
                {
                    float dx = p.x - barrelPos.x;
                    float dz = p.z - barrelPos.z;
                    if (dx * dx + dz * dz <= 2.2f * 2.2f && p.y >= barrelPos.y + 0.5f)
                    {
                        hasGutter = true;
                        return;
                    }
                }
            }

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[i].Kind != RigidTimberPieceKind.Rafter && _pieces[i].Kind != RigidTimberPieceKind.RoofSheathing && _pieces[i].Kind != RigidTimberPieceKind.Plank) continue;
                Vector3 p = ToUnityVec3(_pieces[i].Position);
                if (p.y <= barrelPos.y + 0.5f) continue;

                Quaternion invR = Quaternion.Inverse(ToUnityQuat(_pieces[i].Rotation));
                Vector3 local = invR * (barrelPos - p);
                Vector3 he = _pieceHalfExtents[i];
                if (Mathf.Abs(local.x) <= he.x + 0.25f && Mathf.Abs(local.z) <= he.z + 0.25f)
                {
                    bool nearEdge = Mathf.Abs(local.x) >= he.x - 0.55f || Mathf.Abs(local.z) >= he.z - 0.55f;
                    if (nearEdge)
                        underEaveDrip = true;
                    else
                        blockedUnderRoof = true;
                }
            }
            if (underEaveDrip) blockedUnderRoof = false;
        }

        public bool TryApplyInteriorWallPlasterAimed(
            Vector3 playerPos,
            Vector3 aimOrigin,
            Vector3 aimForward,
            float maxDist,
            bool hasTrowel,
            byte targetStage,
            out int affectedCount,
            out string feedback)
        {
            affectedCount = 0;
            feedback = string.Empty;
            float maxDistSq = maxDist * maxDist;
            Vector3 fwd = aimForward.sqrMagnitude > 0.001f ? aimForward.normalized : Vector3.forward;

            // 1) Kameranin baktigi duvar kutugunu sec (arkadaki veya yan duvara asla sicramasin)
            int anchorIdx = -1;
            float bestRayDist = 6.0f;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[i].Kind != RigidTimberPieceKind.Log || _gablePieceRole[i] != 0) continue;
                if (_pieces[i].LengthM < 0.70f) continue;
                Vector3 axis = ToUnityQuat(_pieces[i].Rotation) * Vector3.up;
                if (Mathf.Abs(axis.y) >= 0.35f) continue;

                Vector3 p = ToUnityVec3(_pieces[i].Position);
                if ((p - playerPos).sqrMagnitude > maxDistSq) continue;

                if (TryRaycastPieceObb(i, aimOrigin, fwd, bestRayDist, out float hitDist) &&
                    hitDist <= 5.5f && hitDist < bestRayDist)
                {
                    bestRayDist = hitDist;
                    anchorIdx = i;
                }
            }

            if (anchorIdx < 0)
            {
                // Yakin baktigi yonde ray denk gelmediyse bakis konisi icindeki en yakin duvar kutugu
                float bestDotScore = float.MaxValue;
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                    if (_pieces[i].Kind != RigidTimberPieceKind.Log || _gablePieceRole[i] != 0) continue;
                    if (_pieces[i].LengthM < 0.70f) continue;
                    Vector3 axis = ToUnityQuat(_pieces[i].Rotation) * Vector3.up;
                    if (Mathf.Abs(axis.y) >= 0.35f) continue;

                    Vector3 toPiece = ToUnityVec3(_pieces[i].Position) - aimOrigin;
                    float dist = toPiece.magnitude;
                    if (dist > 5.0f || dist < 0.1f) continue;
                    float dot = Vector3.Dot(toPiece / dist, fwd);
                    if (dot >= 0.55f)
                    {
                        float score = dist * (1.35f - dot);
                        if (score < bestDotScore)
                        {
                            bestDotScore = score;
                            anchorIdx = i;
                        }
                    }
                }
            }

            if (anchorIdx < 0) return false;

            Vector3 anchorPos = ToUnityVec3(_pieces[anchorIdx].Position);
            Vector3 anchorAxis = (ToUnityQuat(_pieces[anchorIdx].Rotation) * Vector3.up);
            anchorAxis.y = 0f;
            if (anchorAxis.sqrMagnitude < 1e-4f) anchorAxis = Vector3.right;
            anchorAxis.Normalize();
            Vector3 anchorWallNormal = new Vector3(-anchorAxis.z, 0f, anchorAxis.x);

            int maxBatch = hasTrowel ? 6 : 2;
            bool sawWetBlockingLime = false;

            for (int pass = 0; pass < 2 && affectedCount < maxBatch; pass++)
            {
                for (int i = 0; i < _pieceCount && affectedCount < maxBatch; i++)
                {
                    int idx = (pass == 0) ? anchorIdx : i;
                    if (pass == 1 && idx == anchorIdx) continue;
                    if (_pieceRemoved[idx] != 0 || _pieces[idx].State != RigidTimberState.StaticAnchored) continue;
                    if (_pieces[idx].Kind != RigidTimberPieceKind.Log || _gablePieceRole[idx] != 0) continue;
                    if (_pieces[idx].LengthM < 0.70f) continue;

                    Vector3 axis = ToUnityQuat(_pieces[idx].Rotation) * Vector3.up;
                    if (Mathf.Abs(axis.y) >= 0.35f) continue;
                    axis.y = 0f;
                    if (axis.sqrMagnitude < 1e-4f) continue;
                    axis.Normalize();

                    if (Mathf.Abs(Vector3.Dot(axis, anchorAxis)) < 0.90f) continue;
                    Vector3 p = ToUnityVec3(_pieces[idx].Position);
                    Vector3 delta = p - anchorPos;
                    if (Mathf.Abs(Vector3.Dot(delta, anchorWallNormal)) > 0.55f) continue;
                    if (Mathf.Abs(Vector3.Dot(delta, anchorAxis)) > 2.20f) continue;
                    if (Mathf.Abs(delta.y) > 2.20f) continue;

                    byte cur = _wallPlasterStage[idx];
                    if (targetStage == (byte)WallPlasterStage.ClayStrawPlasterWet)
                    {
                        if (cur >= (byte)WallPlasterStage.ClayStrawPlasterWet) continue;
                        _wallPlasterStage[idx] = (byte)WallPlasterStage.ClayStrawPlasterWet;
                        _wallPlasterCure01[idx] = 0f;
                        _wetPlasterCount++;
                        RebuildPieceMeshVisual(idx);
                        affectedCount++;
                    }
                    else if (targetStage == (byte)WallPlasterStage.LimeWashedPlaster)
                    {
                        if (cur == (byte)WallPlasterStage.ClayStrawPlasterWet)
                        {
                            sawWetBlockingLime = true;
                            continue;
                        }
                        if (cur != (byte)WallPlasterStage.ClayStrawPlasterCured) continue;
                        _wallPlasterStage[idx] = (byte)WallPlasterStage.LimeWashedPlaster;
                        _wallPlasterCure01[idx] = 1f;
                        RebuildPieceMeshVisual(idx);
                        affectedCount++;
                    }
                    if (pass == 0) break;
                }
            }

            if (affectedCount == 0)
            {
                if (sawWetBlockingLime)
                {
                    feedback = "🧱 Bu duvardaki kil sıva henüz YAŞ! Badana vurmak için kurumasını bekle (Şömine yanıyorsa 3× hızlı kurur).";
                    return true;
                }
                return false;
            }
            feedback = targetStage == (byte)WallPlasterStage.LimeWashedPlaster
                ? $"🪣 Baktığın duvardaki {affectedCount} kütüğe KİREÇ BADANA vuruldu! Oda ışığı yansıtır ve nem geçirmez."
                : $"🧱 Baktığın duvardaki {affectedCount} kütüğe{(hasTrowel ? " (Mala ile)" : "")} ISLAK SAMANLI KİL SIVA sürüldü! Şömine yanarsa 3× hızlı kurur.";
            return true;
        }

        public bool TryApplyInteriorWallPlasterNear(
            Vector3 playerPos,
            float maxDist,
            byte targetStage,
            out int affectedCount,
            out string feedback)
        {
            affectedCount = 0;
            feedback = string.Empty;
            float maxDistSq = maxDist * maxDist;

            for (int i = 0; i < _pieceCount && affectedCount < 6; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[i].Kind != RigidTimberPieceKind.Log || _gablePieceRole[i] != 0) continue;
                if (_pieces[i].LengthM < 0.70f) continue;
                Vector3 axis = ToUnityQuat(_pieces[i].Rotation) * Vector3.up;
                if (Mathf.Abs(axis.y) >= 0.35f) continue;

                Vector3 p = ToUnityVec3(_pieces[i].Position);
                if ((p - playerPos).sqrMagnitude > maxDistSq) continue;

                byte cur = _wallPlasterStage[i];
                if (targetStage == (byte)WallPlasterStage.ClayStrawPlasterWet)
                {
                    if (cur >= (byte)WallPlasterStage.ClayStrawPlasterWet) continue;
                    _wallPlasterStage[i] = (byte)WallPlasterStage.ClayStrawPlasterWet;
                    _wallPlasterCure01[i] = 0f;
                    _wetPlasterCount++;
                    RebuildPieceMeshVisual(i);
                    affectedCount++;
                }
                else if (targetStage == (byte)WallPlasterStage.LimeWashedPlaster)
                {
                    if (cur != (byte)WallPlasterStage.ClayStrawPlasterCured) continue;
                    _wallPlasterStage[i] = (byte)WallPlasterStage.LimeWashedPlaster;
                    _wallPlasterCure01[i] = 1f;
                    RebuildPieceMeshVisual(i);
                    affectedCount++;
                }
            }

            if (affectedCount == 0) return false;
            feedback = targetStage == (byte)WallPlasterStage.LimeWashedPlaster
                ? $"🪣 {affectedCount} kütük duvara KİREÇ BADANA vuruldu! Oda artık ışığı yansıtır ve nem geçirmez."
                : $"🧱 {affectedCount} kütük duvara ISLAK SAMANLI KİL SIVA (Lath & Cob) sürüldü! Şömine ateşiyle hızla kurur.";
            return true;
        }

        public int StepWallPlasterCuring(float dt, bool hasLitFireplace)
        {
            if (_wetPlasterCount <= 0) return 0;
            int curedCount = 0;
            int remainingWet = 0;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _wallPlasterStage[i] != (byte)WallPlasterStage.ClayStrawPlasterWet) continue;
                TimberPlankAndCabinSystems.StepPlasterCuring(
                    _wallPlasterCure01[i], hasLitFireplace, dt, out float nextCure, out bool justCured);
                _wallPlasterCure01[i] = nextCure;
                if (justCured)
                {
                    _wallPlasterStage[i] = (byte)WallPlasterStage.ClayStrawPlasterCured;
                    RebuildPieceMeshVisual(i);
                    curedCount++;
                }
                else
                {
                    remainingWet++;
                }
            }
            _wetPlasterCount = remainingWet;
            return curedCount;
        }

        private bool IsPieceShelteredFromRainNonAlloc(int pieceIdx)
        {
            Vector3 worldPos = ToUnityVec3(_pieces[pieceIdx].Position);
            if (SiteRigControllerRef != null && SiteRigControllerRef.IsPointProtectedBySiteTarpaulinShed(worldPos))
            {
                return true;
            }
            float startY = worldPos.y + MathF.Max(0.18f, _pieceHalfExtents[pieceIdx].y + 0.08f);
            Vector3 rayOrigin = new Vector3(worldPos.x, startY, worldPos.z);
            int hits = UnityEngine.Physics.RaycastNonAlloc(rayOrigin, Vector3.up, _shelterRaycastScratch, 18.0f);
            return hits > 0;
        }

        /// <summary>
        /// Faz 3.3+ & Dalga Q3.1 (QA-AK-14): 0-GC butceli halka taramasiyla harc/beton/toprak parcalarinin canli kurlenmesini ilerletir.
        /// Her parca icin branda sundurma / ust cati korumasi ayri hesaplanir; acik yagmurda Kil/Kirec harci yikanir (Horasan bagisiktir).
        /// </summary>
        public void StepStructuralMortarAndConcreteCuring(float dtGameSec, bool underRain, float ambientTempC, bool isCreative)
        {
            int total = _pieceCount;
            if (total <= 0) return;
            if (!isCreative && dtGameSec <= 0f) return;

            const int BudgetPerCall = 128;
            int scanCount = Math.Min(total, BudgetPerCall);
            float scaledDt = total <= BudgetPerCall ? dtGameSec : dtGameSec * ((float)total / BudgetPerCall);

            if ((uint)_mortarCureScanCursor >= (uint)total)
            {
                _mortarCureScanCursor = 0;
            }

            float rainIntensity = underRain ? 0.85f : 0f;
            bool anyIslandNeedsReeval = false;

            for (int s = 0; s < scanCount; s++)
            {
                int idx = _mortarCureScanCursor++;
                if (_mortarCureScanCursor >= total) _mortarCureScanCursor = 0;

                if (_pieceRemoved[idx] != 0) continue;
                byte mortarRaw = _pieceMortarType[idx];
                if (mortarRaw == 0) continue;

                float cur = _pieceCureRatio01[idx];
                if (cur >= 1.0f) continue;

                if (isCreative && (_pieceEnvDamageFlags[idx] & (byte)PieceEnvDamageFlags.IsCreativePlaced) != 0)
                {
                    _pieceCureRatio01[idx] = 1.0f;
                    _pieceTempFlags[idx] |= (byte)TemporarySupportFlags.IsCompactedOrCured;
                    continue;
                }

                MortarType mortar = (MortarType)mortarRaw;
                if (mortar == MortarType.PortlandConcrete)
                {
                    ConcreteMixKind mixKind = _pieceConcreteMixKind[idx] != 0
                        ? (ConcreteMixKind)_pieceConcreteMixKind[idx]
                        : ConcreteMixKind.StructuralC25;
                    bool nearBrazier = NearSiteBrazierHint ||
                        (SiteRigControllerRef != null && SiteRigControllerRef.IsPointWarmedBySiteBrazier(ToUnityVec3(_pieces[idx].Position)));
                    ConcreteCureEvaluationResult cureRes = ConcreteMixChemistryEvaluator.StepConcreteCuring(
                        mixKind,
                        _pieceCureRatio01[idx],
                        _pieceAirVoid01[idx],
                        scaledDt,
                        ambientTempC,
                        nearBrazier,
                        isUnderwater: false,
                        isContainedInFormwork: true,
                        hadPriorFrostDamage: false,
                        isCreativeMode: false,
                        emitTransitionLogs: true);
                    _pieceCureRatio01[idx] = cureRes.NextCure01;
                    // Alan 3 (COMPLETE_SPEC #2): Tek kaynakli Nurse-Saul maturite (Normal T0=0°C, C40 T0=-10°C, SiteBrazier max(ambient,+15°C) * 1.15x).
                    ConcreteMixChemistryEvaluator.EvaluateNurseSaulEffectiveTempAndRate(
                        mixKind,
                        ambientTempC,
                        nearBrazier,
                        out _,
                        out _,
                        out float degSecPerSec,
                        out _,
                        out _);
                    _pieceMaturityDegSec[idx] += degSecPerSec * scaledDt;
                    if (_pieceCureRatio01[idx] >= 0.85f && _pieceMaterialIds[idx] == MaterialIdCatalog.WetPortlandConcrete)
                    {
                        _pieceMaterialIds[idx] = MaterialIdCatalog.CuredReinforcedConcrete;
                        RebuildPieceMeshVisual(idx);
                    }
                    if (_pieceCureRatio01[idx] >= 1.0f)
                    {
                        _pieceTempFlags[idx] |= (byte)TemporarySupportFlags.IsCompactedOrCured;
                    }
                    continue;
                }

                bool isSheltered = EvaluatePieceRainShelterPure(
                    underRain,
                    insideTarpaulinShed: false,
                    hasOverheadRoofPiece: underRain && IsPieceShelteredFromRainNonAlloc(idx));

                float next = TimberStaticEquilibriumSolver.StepMortarCuringDetailed(
                    mortar,
                    cur,
                    scaledDt,
                    rainIntensity,
                    isSheltered,
                    ambientTempC,
                    isCreativeMode: false,
                    out bool rainWashed,
                    out bool frostCracked);

                _pieceCureRatio01[idx] = next;
                if (next >= 1.0f)
                {
                    _pieceTempFlags[idx] |= (byte)TemporarySupportFlags.IsCompactedOrCured;
                }

                if ((rainWashed || frostCracked) &&
                    next < MortarConstants.WetCureThreshold &&
                    _pieces[idx].State == RigidTimberState.StaticAnchored &&
                    _pieces[idx].IslandId > 0)
                {
                    MarkIslandDirty(_pieces[idx].IslandId);
                    anyIslandNeedsReeval = true;
                }
            }

            if (anyIslandNeedsReeval)
            {
                _needsStaticReeval = true;
            }
        }

        /// <summary>
        /// Faz 3.4: Taze dokulmus PortlandConcrete parcasina beton vibrasyonu uygular (IsVibratedConcrete).
        /// Vibrasyon uygulanmamis beton Nurse-Saul olgunlugunda %55 tavaninda kalir; uygulandiginda %100'e ulasir.
        /// </summary>
        public bool TryApplyConcreteVibratorToPiece(int pieceIdx)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                return false;
            }
            if (_pieceMortarType[pieceIdx] != (byte)MortarType.PortlandConcrete)
            {
                return false;
            }

            _pieceTempFlags[pieceIdx] |= (byte)TemporarySupportFlags.IsVibratedConcrete;
            if (_pieceMaturityDegSec[pieceIdx] > 0f)
            {
                float unlockedCure = System.Math.Clamp(_pieceMaturityDegSec[pieceIdx] / 8000.0f, 0f, 1.0f);
                if (unlockedCure > _pieceCureRatio01[pieceIdx])
                {
                    _pieceCureRatio01[pieceIdx] = unlockedCure;
                }
                if (_pieceCureRatio01[pieceIdx] >= 1.0f)
                {
                    _pieceTempFlags[pieceIdx] |= (byte)TemporarySupportFlags.IsCompactedOrCured;
                }
            }

            if (_pieces[pieceIdx].State == RigidTimberState.StaticAnchored && _pieces[pieceIdx].IslandId > 0)
            {
                MarkIslandDirty(_pieces[pieceIdx].IslandId);
                _needsStaticReeval = true;
            }
            return true;
        }

        // ---------- Wave 1B: Cift Hatli Insaat, Beton Dokumu, Siva, Boya ve Sokum Genel API (0 B GC) ----------

        public bool TryRaycastAimedPiece(Ray ray, float maxDist, out int pieceIdx, out Vector3 hitPoint)
        {
            return TryRaycastAnyPiece(ray.origin, ray.direction, maxDist, out pieceIdx, out hitPoint, out _, out _);
        }

        private int FindNearbyConcretePieceForSupport(int supportIdx, float maxDistM)
        {
            if ((uint)supportIdx >= (uint)_pieceCount || _pieceRemoved[supportIdx] != 0) return -1;
            Vector3 srcPos = ToUnityVec3(_pieces[supportIdx].Position);
            float maxSq = maxDistM * maxDistM;
            int bestIdx = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (i == supportIdx || _pieceRemoved[i] != 0) continue;
                if (_pieces[i].Kind != RigidTimberPieceKind.ConcreteElement &&
                    _pieceMortarType[i] != (byte)MortarType.PortlandConcrete)
                {
                    continue;
                }
                if (_pieceFillRatio01[i] >= 0.999f && _pieceCureRatio01[i] >= 0.999f) continue;
                float dSq = (ToUnityVec3(_pieces[i].Position) - srcPos).sqrMagnitude;
                if (dSq <= maxSq && dSq < bestScore)
                {
                    bestScore = dSq;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private bool HasShoringOrBracingNearPiece(int targetIdx, float searchRadiusM = 2.45f)
        {
            if ((uint)targetIdx >= (uint)_pieceCount || _pieceRemoved[targetIdx] != 0) return false;
            Vector3 targetPos = ToUnityVec3(_pieces[targetIdx].Position);
            float maxSq = searchRadiusM * searchRadiusM;
            int braceCount = 0;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (i == targetIdx || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                RigidTimberPieceKind kind = _pieces[i].Kind;
                StructuralElementRole role = (StructuralElementRole)_pieceRole[i];
                bool isBrace = kind == RigidTimberPieceKind.ShoringProp ||
                               role == StructuralElementRole.TelescopicShoringProp ||
                               role == StructuralElementRole.DiagonalWindBrace ||
                               role == StructuralElementRole.SteelGuyWireBrace ||
                               role == StructuralElementRole.SteelXBrace ||
                               (_pieceTempFlags[i] & (byte)TemporarySupportFlags.ArchCentering) != 0;
                if (!isBrace) continue;

                float dSq = (ToUnityVec3(_pieces[i].Position) - targetPos).sqrMagnitude;
                if (dSq <= maxSq)
                {
                    braceCount++;
                    if (braceCount >= 1) return true;
                }
            }
            return false;
        }

        private void WakeAdjacentUnbracedFormworkForBlowout(Vector3 blowoutPos, float radiusM = 1.65f)
        {
            float maxSq = radiusM * radiusM;
            int woken = 0;
            for (int i = 0; i < _pieceCount && woken < 2; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_pieces[i].Kind != RigidTimberPieceKind.FormworkPanel &&
                    (StructuralElementRole)_pieceRole[i] != StructuralElementRole.ConcreteColumnFormwork)
                {
                    continue;
                }

                Vector3 p = ToUnityVec3(_pieces[i].Position);
                if ((p - blowoutPos).sqrMagnitude > maxSq) continue;

                TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), _pieces[i].PieceId);
                _pieces[i].Flags = unchecked((byte)(_pieces[i].Flags & ~2));
                _pieces[i].State = RigidTimberState.DynamicActive;
                _pieces[i].InvMass = 1.0f / Mathf.Max(1.0f, _pieces[i].MassKg);
                Vector3 pushDir = p - blowoutPos;
                pushDir.y = 0f;
                if (pushDir.sqrMagnitude < 1e-4f) pushDir = Vector3.right;
                pushDir.Normalize();
                _pieces[i].LinearVelocity = new SysVec3(pushDir.x * 1.45f, 0.35f, pushDir.z * 1.45f);
                _pieces[i].AngularVelocity = new SysVec3(0.4f, 0.2f, -0.6f);
                RegisterActiveDynamicPiece(i);
                SyncPieceVisualLifecycle(i, _lastSharedVoxelMat);
                woken++;
            }
        }

        private void SpillConcretePieceIntoSlurrySystem(
            int concreteIdx,
            ConcreteMixKind mixKind,
            float volumeLiters,
            bool isBlowout)
        {
            if (ConcreteSlurrySystemRef == null || (uint)concreteIdx >= (uint)_pieceCount) return;

            int linkedPuddle = _pieceLinkedSlurryPuddleIdx[concreteIdx];
            bool releasedExisting = false;
            if (linkedPuddle >= 0)
            {
                releasedExisting = ConcreteSlurrySystemRef.TriggerFormworkReleaseOrBlowout(linkedPuddle, isBlowout);
                _pieceLinkedSlurryPuddleIdx[concreteIdx] = -1;
            }

            Vector3 piecePos = ToUnityVec3(_pieces[concreteIdx].Position);
            float baseY = piecePos.y - Mathf.Max(0.05f, _pieces[concreteIdx].HalfExtents.Y);
            Vector3 spillWorld = new Vector3(piecePos.x, baseY, piecePos.z);

            if (!releasedExisting)
            {
                ConcreteSlurrySystemRef.InjectPour(
                    new SysVec3(spillWorld.x, spillWorld.y, spillWorld.z),
                    mixKind != ConcreteMixKind.None ? mixKind : ConcreteMixKind.StructuralC25,
                    Mathf.Clamp(volumeLiters, 16.0f, 96.0f),
                    isConfinedInFormwork: false,
                    formHalfX: 0f,
                    formHalfZ: 0f,
                    terrainHeightSampler: SlurryTerrainHeightSamplerRef);
            }

            OnConcreteBlowoutOrSpill?.Invoke(spillWorld, mixKind != ConcreteMixKind.None ? mixKind : ConcreteMixKind.StructuralC25);
        }

        public bool TryPourConcreteOnPiece(
            int pieceIdx,
            float pourStep01,
            bool isCreative,
            out float newFillRatio01,
            out bool isFullPour,
            out string feedback)
        {
            return TryPourConcreteOnPiece(
                pieceIdx,
                pourStep01,
                ConcreteMixKind.StructuralC25,
                isCreative,
                out newFillRatio01,
                out isFullPour,
                out _,
                out _,
                out feedback);
        }

        public bool TryPourConcreteOnPiece(
            int pieceIdx,
            float pourStep01,
            ConcreteMixKind mixKind,
            bool isCreative,
            out float newFillRatio01,
            out bool isFullPour,
            out bool triggeredBlowout,
            out Vector3 blowoutWorldPos,
            out string feedback)
        {
            newFillRatio01 = 1f;
            isFullPour = false;
            triggeredBlowout = false;
            blowoutWorldPos = Vector3.zero;
            feedback = string.Empty;

            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                feedback = "Hedef yapı parçası geçersiz.";
                return false;
            }

            ConcreteMixKind effectiveMix = mixKind != ConcreteMixKind.None ? mixKind : ConcreteMixKind.StructuralC25;
            int targetIdx = pieceIdx;
            if (_pieces[targetIdx].Kind != RigidTimberPieceKind.ConcreteElement &&
                _pieceMortarType[targetIdx] != (byte)MortarType.PortlandConcrete)
            {
                if (_pieces[targetIdx].Kind is RigidTimberPieceKind.FormworkPanel or RigidTimberPieceKind.RebarCage ||
                    _pieceMaterialIds[targetIdx] == MaterialIdCatalog.SteelRebarMesh)
                {
                    int nearConcrete = FindNearbyConcretePieceForSupport(targetIdx, 1.15f);
                    if (nearConcrete >= 0)
                    {
                        targetIdx = nearConcrete;
                    }
                    else if (ConcreteSlurrySystemRef != null)
                    {
                        // Serbest dikilmis kalip/donati icine dogrudan kalip-ici viskoz beton dokumu!
                        Vector3 formPos = ToUnityVec3(_pieces[targetIdx].Position);
                        float formHeightM = Mathf.Max(0.40f, _pieces[targetIdx].HalfExtents.Y * 2.0f);
                        float formBaseY = formPos.y - (_pieces[targetIdx].HalfExtents.Y);
                        float fHalfX = Mathf.Clamp(Mathf.Max(_pieces[targetIdx].HalfExtents.X, 0.42f), 0.30f, 1.10f);
                        float fHalfZ = Mathf.Clamp(Mathf.Max(_pieces[targetIdx].HalfExtents.Z, 0.42f), 0.30f, 1.10f);
                        int pIdx = ConcreteSlurrySystemRef.InjectPour(
                            new SysVec3(formPos.x, formBaseY, formPos.z),
                            effectiveMix,
                            ConcreteMixConstants.StandardBucketPourLiters,
                            isConfinedInFormwork: true,
                            formHalfX: fHalfX,
                            formHalfZ: fHalfZ,
                            terrainHeightSampler: SlurryTerrainHeightSamplerRef);

                        if (pIdx >= 0)
                        {
                            ref readonly SlurryPuddleHeader hdr = ref ConcreteSlurrySystemRef.GetPuddleHeader(pIdx);
                            float wetLiftM = hdr.MaxFluidDepthM;
                            bool hasBracing = isCreative || HasShoringOrBracingNearPiece(targetIdx);
                            if (ConcreteMixChemistryEvaluator.EvaluateHydrostaticBlowout(wetLiftM, hasBracing, isCreative, emitLog: true))
                            {
                                triggeredBlowout = true;
                                blowoutWorldPos = new Vector3(formPos.x, formBaseY, formPos.z);
                                ConcreteSlurrySystemRef.TriggerFormworkReleaseOrBlowout(pIdx, isBlowout: true);
                                WakeAdjacentUnbracedFormworkForBlowout(formPos);
                                OnConcreteBlowoutOrSpill?.Invoke(blowoutWorldPos, effectiveMix);
                                RevisionDiagnosticLogger.LogEvent(
                                    ConcreteMixChemistryEvaluator.LogTagBlowout,
                                    nameof(TryPourConcreteOnPiece),
                                    $"piece={targetIdx} mix={effectiveMix} wetLiftM={wetLiftM:F2} braced=false puddle={pIdx} outcome=FormworkBlowoutToSlurry");
                                feedback = $"💥 HİDROSTATİK KALIP PATLAMASI ({wetLiftM:F2}m > 1.20m payandasız)! Islak {ConcreteMixConstants.GetDisplayName(effectiveMix)} zemine taştı!";
                                return true;
                            }

                            newFillRatio01 = Mathf.Clamp01(hdr.MaxFluidDepthM / Mathf.Max(0.40f, formHeightM));
                            isFullPour = newFillRatio01 >= 0.98f;
                            feedback = $"🪣 Kalıp içi sıvı beton döküldü ({ConcreteMixConstants.GetDisplayName(effectiveMix)} | Seviye: {hdr.MaxFluidDepthM:F2}m, Hava Boşluğu: %{(int)(hdr.AverageAirVoid01 * 100f)}).";
                            return true;
                        }
                        feedback = "Kalıp/donatı içinde döküme hazır beton hacmi bulunamadı.";
                        return false;
                    }
                    else
                    {
                        feedback = "Kalıp/donatı içinde döküme hazır beton hacmi bulunamadı.";
                        return false;
                    }
                }
                else
                {
                    feedback = "Sıvı beton yalnızca beton kalıbı veya beton elemanı üzerine dökülür.";
                    return false;
                }
            }

            float curFill = Mathf.Clamp(_pieceFillRatio01[targetIdx], 0.0f, 1.0f);
            if (curFill >= 0.999f)
            {
                newFillRatio01 = 1.0f;
                isFullPour = true;
                feedback = "Bu beton elemanı zaten %100 dolu.";
                return false;
            }

            float step = isCreative ? 1.0f : Mathf.Max(0.05f, pourStep01);
            float nextFill = isCreative ? 1.0f : Mathf.Clamp(curFill + step, 0.0f, 1.0f);
            if (nextFill >= 0.999f)
            {
                nextFill = 1.0f;
                isFullPour = true;
            }

            // R3.2: Hidrostatik kalip basinci patlama kontrolu (!hasShoringOrBracing && wetLiftHeightM > 1.20m)
            float pieceFullHeightM = Mathf.Max(0.20f, _pieces[targetIdx].HalfExtents.Y * 2.0f);
            float wetLiftHeightM = pieceFullHeightM * nextFill;
            bool hasShoringOrBracing = isCreative || HasShoringOrBracingNearPiece(targetIdx);
            if (ConcreteMixChemistryEvaluator.EvaluateHydrostaticBlowout(wetLiftHeightM, hasShoringOrBracing, isCreative, emitLog: true))
            {
                triggeredBlowout = true;
                Vector3 pcPos = ToUnityVec3(_pieces[targetIdx].Position);
                blowoutWorldPos = new Vector3(pcPos.x, pcPos.y - _pieces[targetIdx].HalfExtents.Y, pcPos.z);

                _pieceFillRatio01[targetIdx] = 0.0f;
                _pieceConcreteMixKind[targetIdx] = (byte)effectiveMix;
                _pieceCureRatio01[targetIdx] = 0.02f;
                _pieceAirVoid01[targetIdx] = ConcreteMixConstants.DefaultInitialAirVoid01;

                float spilledLiters = Mathf.Clamp(wetLiftHeightM * 42.0f, 24.0f, 96.0f);
                SpillConcretePieceIntoSlurrySystem(targetIdx, effectiveMix, spilledLiters, isBlowout: true);
                WakeAdjacentUnbracedFormworkForBlowout(pcPos);

                RebuildPieceMeshVisual(targetIdx);
                FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 4);

                RevisionDiagnosticLogger.LogEvent(
                    ConcreteMixChemistryEvaluator.LogTagBlowout,
                    nameof(TryPourConcreteOnPiece),
                    $"piece={targetIdx} mix={effectiveMix} wetLiftM={wetLiftHeightM:F2} braced=false spilledL={spilledLiters:F1} outcome=BlowoutSpilledToSlurry");

                newFillRatio01 = 0.0f;
                isFullPour = false;
                feedback = $"💥 HİDROSTATİK KALIP PATLAMASI ({wetLiftHeightM:F2}m > 1.20m payandasız döküm)! Islak beton zemine taştı — dikme/payanda kurun!";
                return true;
            }

            _pieceFillRatio01[targetIdx] = nextFill;
            _pieceMortarType[targetIdx] = (byte)MortarType.PortlandConcrete;
            _pieceConcreteMixKind[targetIdx] = (byte)effectiveMix;

            if (isCreative)
            {
                _pieceMaterialIds[targetIdx] = MaterialIdCatalog.CuredReinforcedConcrete;
                _pieceCureRatio01[targetIdx] = 1.0f;
                _pieceAirVoid01[targetIdx] = 0.0f;
                _pieceTempFlags[targetIdx] |= (byte)(TemporarySupportFlags.IsVibratedConcrete | TemporarySupportFlags.IsCompactedOrCured);
            }
            else
            {
                _pieceMaterialIds[targetIdx] = MaterialIdCatalog.WetPortlandConcrete;
                float prevVol = Mathf.Max(0f, curFill);
                float pourVol = Mathf.Max(0.01f, nextFill - curFill);
                float totalVol = prevVol + pourVol;
                float prevVoid = prevVol > 0.001f ? _pieceAirVoid01[targetIdx] : ConcreteMixConstants.DefaultInitialAirVoid01;
                _pieceAirVoid01[targetIdx] = (prevVol * prevVoid + pourVol * ConcreteMixConstants.DefaultInitialAirVoid01) / totalVol;
                float prevCure = prevVol > 0.001f ? _pieceCureRatio01[targetIdx] : MortarConstants.MasonryInitialPlacementCureSurvival;
                _pieceCureRatio01[targetIdx] = (prevVol * prevCure + pourVol * MortarConstants.MasonryInitialPlacementCureSurvival) / totalVol;
                _pieceMaturityDegSec[targetIdx] *= prevVol / totalVol;
                _pieceTempFlags[targetIdx] = unchecked((byte)(_pieceTempFlags[targetIdx] & ~(byte)TemporarySupportFlags.IsVibratedConcrete));

                // Kalip ici yukselen islak bulamaci ViscousConcreteSlurrySystem ile senkronla (erken sokum/patlama icin)
                if (ConcreteSlurrySystemRef != null)
                {
                    Vector3 pcPos = ToUnityVec3(_pieces[targetIdx].Position);
                    float baseY = pcPos.y - _pieces[targetIdx].HalfExtents.Y;
                    float formHx = Mathf.Clamp(_pieces[targetIdx].HalfExtents.X, 0.20f, 1.30f);
                    float formHz = Mathf.Clamp(_pieces[targetIdx].HalfExtents.Z, 0.20f, 1.30f);
                    int puddleIdx = ConcreteSlurrySystemRef.InjectPour(
                        new SysVec3(pcPos.x, baseY, pcPos.z),
                        effectiveMix,
                        ConcreteMixConstants.StandardBucketPourLiters,
                        isConfinedInFormwork: true,
                        formHalfX: formHx,
                        formHalfZ: formHz,
                        terrainHeightSampler: SlurryTerrainHeightSamplerRef);
                    if (puddleIdx >= 0)
                    {
                        _pieceLinkedSlurryPuddleIdx[targetIdx] = puddleIdx;
                    }
                }
            }

            newFillRatio01 = nextFill;
            RebuildPieceMeshVisual(targetIdx);
            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 4);

            string mixLabel = ConcreteMixConstants.GetDisplayName(effectiveMix);
            feedback = isFullPour
                ? $"🪣 {mixLabel} dökümü %100 tamamlandı! Demir Şiş / Kalıp Tokmağı / Rezonans Asası ile sıkıştırıp priz almasını bekleyin."
                : $"🪣 {mixLabel} kalıp içine döküldü: %{(int)Mathf.Round(nextFill * 100f)} doldu (Hava Boşluğu: %{(int)Mathf.Round(_pieceAirVoid01[targetIdx] * 100f)}).";
            return true;
        }

        public bool TryApplyConcreteVibratorWithFeedback(int pieceIdx, out string feedback)
        {
            return TryApplyCompactionToolWithFeedback(
                pieceIdx,
                CompactionToolKind.IronTampingRod,
                out _,
                out _,
                out feedback);
        }

        /// <summary>
        /// Faz R3.2: Demir Beton Sisi (IronTampingRod), Ahsap Kalip Tokmagi (WoodenFormworkMallet) veya
        /// Rezonans Sikistirma Asasi (ResonanceCompactionStaff) ile taze betondaki hava boslugunu (AirVoid01) azaltir.
        /// [R3-COMPACT] logunu uretir ve dayanimi arttirir.
        /// </summary>
        public bool TryApplyCompactionToolWithFeedback(
            int pieceIdx,
            CompactionToolKind tool,
            out float newAirVoid01,
            out float strengthMultiplier,
            out string feedback)
        {
            newAirVoid01 = 0f;
            strengthMultiplier = 1f;
            feedback = string.Empty;

            if (tool == CompactionToolKind.None)
            {
                feedback = "Geçersiz beton sıkıştırma aleti.";
                return false;
            }

            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                feedback = "Hedef parça geçersiz.";
                return false;
            }

            int targetIdx = pieceIdx;
            if (_pieceMortarType[targetIdx] != (byte)MortarType.PortlandConcrete)
            {
                if (_pieces[targetIdx].Kind is RigidTimberPieceKind.FormworkPanel or RigidTimberPieceKind.RebarCage ||
                    _pieceMaterialIds[targetIdx] == MaterialIdCatalog.SteelRebarMesh)
                {
                    int nearConcrete = FindNearbyConcretePieceForSupport(targetIdx, 1.25f);
                    if (nearConcrete >= 0) targetIdx = nearConcrete;
                }
            }

            if (_pieceMortarType[targetIdx] != (byte)MortarType.PortlandConcrete)
            {
                feedback = "Beton sıkıştırma aletleri yalnızca taze dökülmüş beton elemanı veya kalıbı üzerinde çalışır.";
                return false;
            }

            if (_pieceCureRatio01[targetIdx] >= 0.99f &&
                (_pieceTempFlags[targetIdx] & (byte)TemporarySupportFlags.IsVibratedConcrete) != 0 &&
                _pieceAirVoid01[targetIdx] <= 0.005f)
            {
                newAirVoid01 = _pieceAirVoid01[targetIdx];
                strengthMultiplier = ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(newAirVoid01);
                feedback = "Bu beton zaten tamamen sıkıştırılmış ve kürlenmiş (%100 dayanım).";
                return false;
            }

            float prevVoid = _pieceAirVoid01[targetIdx];
            if (prevVoid <= 0.001f && (_pieceTempFlags[targetIdx] & (byte)TemporarySupportFlags.IsVibratedConcrete) == 0)
            {
                prevVoid = ConcreteMixConstants.DefaultInitialAirVoid01;
            }

            newAirVoid01 = ConcreteMixChemistryEvaluator.ApplyCompactionStep(prevVoid, tool);
            _pieceAirVoid01[targetIdx] = newAirVoid01;
            strengthMultiplier = ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(newAirVoid01);

            if (newAirVoid01 <= 0.035f)
            {
                TryApplyConcreteVibratorToPiece(targetIdx);
            }
            else if (_pieces[targetIdx].State == RigidTimberState.StaticAnchored && _pieces[targetIdx].IslandId > 0)
            {
                MarkIslandDirty(_pieces[targetIdx].IslandId);
                _needsStaticReeval = true;
            }

            if (ConcreteSlurrySystemRef != null)
            {
                Vector3 pcPos = ToUnityVec3(_pieces[targetIdx].Position);
                ConcreteSlurrySystemRef.ApplyCompactionImpulse(
                    new SysVec3(pcPos.x, pcPos.y, pcPos.z),
                    tool,
                    out _);
            }

            RebuildPieceMeshVisual(targetIdx);
            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 4);

            RevisionDiagnosticLogger.LogEvent(
                "[R3-COMPACT]",
                nameof(TryApplyCompactionToolWithFeedback),
                $"piece={targetIdx} tool={tool} airVoid={prevVoid:F3}->{newAirVoid01:F3} strengthMult={strengthMultiplier:F3}");

            string toolLabel = tool switch
            {
                CompactionToolKind.IronTampingRod => "Demir Beton Şişi",
                CompactionToolKind.WoodenFormworkMallet => "Ahşap Kalıp Tokmağı",
                CompactionToolKind.ResonanceCompactionStaff => "Rezonans Sıkıştırma Asası",
                _ => "Sıkıştırma Aleti"
            };
            feedback = $"🔨 {toolLabel} uygulandı! Hava Boşluğu: %{prevVoid * 100f:0.0} → %{newAirVoid01 * 100f:0.0} | Dayanım Çarpanı: %{strengthMultiplier * 100f:0}";
            return true;
        }

        private bool IsTemporarySupportPiece(int idx, out bool isArchCentering, out bool isSlabShoringProp, out bool isSteelGuyWire)
        {
            isArchCentering = false;
            isSlabShoringProp = false;
            isSteelGuyWire = false;
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return false;

            RigidTimberPieceKind kind = _pieces[idx].Kind;
            StructuralElementRole role = (StructuralElementRole)_pieceRole[idx];
            byte tFlags = _pieceTempFlags[idx];

            isSteelGuyWire = role == StructuralElementRole.SteelGuyWireBrace;
            isArchCentering = role == StructuralElementRole.WoodenArchCentering ||
                              (tFlags & (byte)TemporarySupportFlags.ArchCentering) != 0;
            isSlabShoringProp = kind == RigidTimberPieceKind.ShoringProp ||
                                role == StructuralElementRole.TelescopicShoringProp;

            if (isSteelGuyWire || isArchCentering || isSlabShoringProp)
            {
                return true;
            }

            return kind == RigidTimberPieceKind.FormworkPanel ||
                   role == StructuralElementRole.ConcreteColumnFormwork ||
                   role == StructuralElementRole.SlabDeckFormwork ||
                   role == StructuralElementRole.TemporaryCenteringScaffold ||
                   role == StructuralElementRole.SlidingEarthFormwork ||
                   (tFlags & (byte)(TemporarySupportFlags.TemporarySupport | TemporarySupportFlags.SlidingFormwork)) != 0;
        }

        public bool TryStripTemporarySupportPiece(
            int pieceIdx,
            bool isCreative,
            bool forceEarlyStrip,
            out byte refundedMaterialId,
            out int refundCount,
            out bool triggeredEarlyCollapse,
            out string feedback)
        {
            refundedMaterialId = 0;
            refundCount = 0;
            triggeredEarlyCollapse = false;
            feedback = string.Empty;

            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                feedback = "Sökülecek geçici destek parçası bulunamadı.";
                return false;
            }

            if (!IsTemporarySupportPiece(pieceIdx, out bool isArchCentering, out bool isSlabShoringProp, out bool isSteelGuyWire))
            {
                feedback = "Bu parça geçici kalıp, teleskopik dikme, kemer iskelesi veya gergi değil.";
                return false;
            }

            uint supportPid = _pieces[pieceIdx].PieceId;
            int islandId = _pieces[pieceIdx].IslandId;
            Vector3 supportPos = ToUnityVec3(_pieces[pieceIdx].Position);

            bool safe = true;
            string unsafeReason = string.Empty;

            if (!isCreative)
            {
                if (isSteelGuyWire)
                {
                    bool hasPermanentXBrace = false;
                    for (int i = 0; i < _pieceCount; i++)
                    {
                        if (i == pieceIdx || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                        if (_pieces[i].IslandId != islandId && (ToUnityVec3(_pieces[i].Position) - supportPos).sqrMagnitude > 64f) continue;
                        if ((StructuralElementRole)_pieceRole[i] == StructuralElementRole.SteelXBrace)
                        {
                            hasPermanentXBrace = true;
                            break;
                        }
                    }
                    if (!hasPermanentXBrace)
                    {
                        safe = false;
                        unsafeReason = "Kalıcı Çelik X-Çapraz takılmadan rüzgâr gergisi sökülemez! Zorla sökmek için tekrar [K] bas.";
                    }
                }
                else if (isArchCentering)
                {
                    bool hasKeystonePiece = false;
                    int springingCount = 0;
                    Vector3 spring0 = Vector3.zero;
                    bool hasOppositeSpringings = false;
                    float minArchCure = 1.0f;
                    MortarType archMortar = MortarType.Lime;
                    bool foundArch = false;

                    for (int i = 0; i < _pieceCount; i++)
                    {
                        if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                        RigidTimberPieceKind k = _pieces[i].Kind;
                        StructuralElementRole r = (StructuralElementRole)_pieceRole[i];
                        Vector3 posI = ToUnityVec3(_pieces[i].Position);
                        if ((posI - supportPos).sqrMagnitude > 16.0f) continue;

                        if (r == StructuralElementRole.ArchSpringing)
                        {
                            if (springingCount == 0) { spring0 = posI; springingCount = 1; }
                            else if ((new Vector2(posI.x - spring0.x, posI.z - spring0.z)).sqrMagnitude >= 0.25f * 0.25f)
                            {
                                hasOppositeSpringings = true;
                                springingCount = 2;
                            }
                            continue;
                        }

                        bool isArchPiece = k == RigidTimberPieceKind.ArchVoussoir ||
                                           k == RigidTimberPieceKind.ArchKeystone ||
                                           r == StructuralElementRole.ArchVoussoir ||
                                           r == StructuralElementRole.ArchKeystone;
                        if (!isArchPiece) continue;
                        if ((posI - supportPos).sqrMagnitude > 9.0f) continue;

                        foundArch = true;
                        if (k == RigidTimberPieceKind.ArchKeystone || r == StructuralElementRole.ArchKeystone)
                        {
                            hasKeystonePiece = true;
                        }
                        if (_pieceMortarType[i] != 0)
                        {
                            archMortar = (MortarType)_pieceMortarType[i];
                            if (_pieceCureRatio01[i] < minArchCure) minArchCure = _pieceCureRatio01[i];
                        }
                    }

                    bool hasKeystoneLocked = hasKeystonePiece && hasOppositeSpringings;
                    if (foundArch && !TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                            archMortar, minArchCure, isArchCentering: true, hasKeystoneLocked, isSideFormworkOnly: false))
                    {
                        safe = false;
                        unsafeReason = !hasOppositeSpringings
                            ? "DİKKAT: Kemerin iki karşıt ayağı (ArchSpringing) tamamlanmadan kalıp sökülürse kemer çöker! Zorlamak için tekrar [K] bas."
                            : !hasKeystonePiece
                                ? "DİKKAT: Kemer kilit taşı (ArchKeystone) oturmadan kalıp sökülürse kemer çöker! Zorlamak için tekrar [K] bas."
                                : $"DİKKAT: Kemer harcı henüz yeterince kürlenmedi (%{(int)(minArchCure * 100f)}). Zorla sökmek için tekrar [K] bas.";
                    }
                }
                else
                {
                    bool isSideFormwork = !isSlabShoringProp;
                    float minConcreteCure = 1.0f;
                    bool foundUncuredConcrete = false;
                    bool foundIncompletePour = false;

                    for (int b = 0; b < _bondCount; b++)
                    {
                        ref readonly CornerBond4Interface bond = ref _bonds[b];
                        if (bond.IsActive == 0) continue;
                        int otherIdx = -1;
                        if (bond.PieceA == supportPid) otherIdx = FindPieceIndexById(bond.PieceB);
                        else if (bond.PieceB == supportPid) otherIdx = FindPieceIndexById(bond.PieceA);
                        if (otherIdx < 0 || _pieceRemoved[otherIdx] != 0) continue;
                        if (_pieceMortarType[otherIdx] != (byte)MortarType.PortlandConcrete) continue;

                        foundUncuredConcrete = true;
                        if (_pieceFillRatio01[otherIdx] < 0.999f) foundIncompletePour = true;
                        if (_pieceCureRatio01[otherIdx] < minConcreteCure) minConcreteCure = _pieceCureRatio01[otherIdx];
                    }

                    if (!foundUncuredConcrete)
                    {
                        for (int i = 0; i < _pieceCount; i++)
                        {
                            if (i == pieceIdx || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                            if (_pieceMortarType[i] != (byte)MortarType.PortlandConcrete) continue;
                            float reach = isSlabShoringProp ? 2.10f : 1.15f;
                            if ((ToUnityVec3(_pieces[i].Position) - supportPos).sqrMagnitude > reach * reach) continue;
                            foundUncuredConcrete = true;
                            if (_pieceFillRatio01[i] < 0.999f) foundIncompletePour = true;
                            if (_pieceCureRatio01[i] < minConcreteCure) minConcreteCure = _pieceCureRatio01[i];
                        }
                    }

                    if (foundUncuredConcrete && (foundIncompletePour ||
                        !TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                            MortarType.PortlandConcrete, minConcreteCure, isArchCentering: false, hasKeystoneLocked: false, isSideFormworkOnly: isSideFormwork)))
                    {
                        safe = false;
                        int reqPct = isSideFormwork ? 22 : 75;
                        unsafeReason = foundIncompletePour
                            ? "DİKKAT: Kalıp içindeki beton dökümü henüz tamamlanmadı! Zorlamak için tekrar [K] bas."
                            : $"DİKKAT: Beton priz oranı %{(int)(minConcreteCure * 100f)} (gerekli >= %{reqPct})! Erken söküm ÇÖKME yaratır. Zorlamak için tekrar [K] bas.";
                    }
                }
            }

            if (!safe && !forceEarlyStrip)
            {
                feedback = unsafeReason;
                return false;
            }

            byte expectedRefundMat = isSlabShoringProp || isSteelGuyWire
                ? (_pieceMaterialIds[pieceIdx] != 0 ? _pieceMaterialIds[pieceIdx] : MaterialIdCatalog.Steel)
                : MaterialIdCatalog.FormworkTimberBoard;

            RigidTimberPieceKind supportKind = _pieces[pieceIdx].Kind;
            // Söküm: geçici desteği ve bağlarını kaldır
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), supportPid);
            MarkPieceRemovedAndCleanupVisual(pieceIdx);
            MarkIslandPlayerModified(islandId);

            // Erken sökümde desteklenen henüz kürlenmemiş elemanları takip et (özellikle yer ankrajlı kolon kalıbında erken slump çöküşü + bulamaç dökülmesi)
            bool spilledUncuredConcreteToSlurry = false;
            if (!safe && forceEarlyStrip)
            {
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                    if (_pieces[i].IslandId != islandId && (ToUnityVec3(_pieces[i].Position) - supportPos).sqrMagnitude > 6.25f) continue;

                    bool isUncuredConcrete = _pieceMortarType[i] == (byte)MortarType.PortlandConcrete &&
                                             (_pieceCureRatio01[i] < MortarConstants.ConcreteSideFormStripCureThreshold ||
                                              !TimberStaticEquilibriumSolver.CanStripConcreteFormworkOrShoring(isSlabShoringProp, _pieceCureRatio01[i]));
                    bool isUnsupportedArch = isArchCentering &&
                                             (_pieces[i].Kind is RigidTimberPieceKind.ArchVoussoir);
                    if ((isUncuredConcrete || isUnsupportedArch) &&
                        (ToUnityVec3(_pieces[i].Position) - supportPos).sqrMagnitude <= 4.84f)
                    {
                        _pieces[i].Flags = unchecked((byte)(_pieces[i].Flags & ~2));
                        if (isUncuredConcrete && _pieceCureRatio01[i] < MortarConstants.ConcreteSideFormStripCureThreshold)
                        {
                            ConcreteMixKind spillMix = _pieceConcreteMixKind[i] != 0
                                ? (ConcreteMixKind)_pieceConcreteMixKind[i]
                                : ConcreteMixKind.StructuralC25;
                            float spillLiters = Mathf.Clamp(_pieceFillRatio01[i] * 48.0f, 18.0f, 72.0f);
                            SpillConcretePieceIntoSlurrySystem(i, spillMix, spillLiters, isBlowout: false);
                            _pieceFillRatio01[i] = 0.20f;
                            RebuildPieceMeshVisual(i);
                            spilledUncuredConcreteToSlurry = true;
                            RevisionDiagnosticLogger.LogEvent(
                                ConcreteMixChemistryEvaluator.LogTagBlowout,
                                nameof(TryStripTemporarySupportPiece),
                                $"supportPiece={pieceIdx} concretePiece={i} cure01={_pieceCureRatio01[i]:F2} mix={spillMix} spilledL={spillLiters:F1} outcome=EarlyStripSpilledToSlurry");
                        }
                    }
                }
            }

            if (spilledUncuredConcreteToSlurry)
            {
                triggeredEarlyCollapse = true;
            }

            if (islandId > 0) MarkIslandDirty(islandId);
            MarkStructureDirty();
            int wokenOnStrip = ReevaluateStaticEquilibrium(_soilSampler.WorldChunks);
            if (wokenOnStrip > 0 || triggeredEarlyCollapse)
            {
                RevisionDiagnosticLogger.LogEvent(
                    "[R4.5-COLLAPSE]",
                    nameof(TryStripTemporarySupportPiece),
                    $"pieceId={supportPid} islandId={islandId} kind={supportKind} wokenCount={wokenOnStrip}");
            }

            if (!safe && forceEarlyStrip)
            {
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0) continue;
                    if (_pieces[i].State == RigidTimberState.DynamicActive &&
                        (_pieces[i].IslandId == islandId || (ToUnityVec3(_pieces[i].Position) - supportPos).sqrMagnitude <= 16f))
                    {
                        triggeredEarlyCollapse = true;
                        break;
                    }
                }
                if (!triggeredEarlyCollapse)
                {
                    // Güvenlik ağı: erken söküm zorlandıysa en yakın ham beton/kemer parçasını XPBD çöküşüne uyandır
                    for (int i = 0; i < _pieceCount; i++)
                    {
                        if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                        if ((ToUnityVec3(_pieces[i].Position) - supportPos).sqrMagnitude > 6.25f) continue;
                        if (_pieceMortarType[i] == (byte)MortarType.PortlandConcrete ||
                            _pieces[i].Kind is RigidTimberPieceKind.ArchVoussoir)
                        {
                            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), _pieces[i].PieceId);
                            _pieces[i].Flags = unchecked((byte)(_pieces[i].Flags & ~2));
                            _pieces[i].State = RigidTimberState.DynamicActive;
                            _pieces[i].InvMass = 1.0f / Mathf.Max(1.0f, _pieces[i].MassKg);
                            _pieces[i].Damage01 = 1.0f;
                            RegisterActiveDynamicPiece(i);
                            SyncPieceVisualLifecycle(i, _lastSharedVoxelMat);
                            triggeredEarlyCollapse = true;
                        }
                    }
                }
            }

            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat);

            if (triggeredEarlyCollapse)
            {
                refundedMaterialId = 0;
                refundCount = 0;
                feedback = "ERKEN KALIP SÖKÜMÜ! Kürlenmemiş yapı elemanı XPBD fiziğiyle çöktü!";
            }
            else
            {
                refundedMaterialId = expectedRefundMat;
                refundCount = isCreative ? 0 : 1;
                feedback = isCreative
                    ? "Geçici kalıp/dikme söküldü."
                    : $"Geçici destek güvenle söküldü (%100 iade: {MaterialIdCatalog.GetDisplayName(expectedRefundMat)}).";
            }
            return true;
        }

        public bool TryApplyMasonChiselTrim(int pieceIdx, out string feedback)
        {
            feedback = string.Empty;
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                feedback = "Hedef parça geçersiz.";
                return false;
            }

            RigidTimberPieceKind kind = _pieces[pieceIdx].Kind;
            byte mat = _pieceMaterialIds[pieceIdx];
            if (mat == MaterialIdCatalog.FiredClayBrick)
            {
                feedback = "Pişmiş tuğla keskiyle yontulmaz; yalnızca taş veya kemer blokları yontulur (sökmek için Sol Tık).";
                return false;
            }

            bool isStoneOrArch = kind is RigidTimberPieceKind.MasonryBlock
                                     or RigidTimberPieceKind.ArchVoussoir
                                     or RigidTimberPieceKind.ArchKeystone
                                 || mat is MaterialIdCatalog.Stone
                                     or MaterialIdCatalog.Cobblestone
                                     or MaterialIdCatalog.CutAshlarStone
                                     or MaterialIdCatalog.DressedMarbleBlock;
            if (!isStoneOrArch)
            {
                feedback = "Taşçı keskisi yalnızca taş veya kemer blokları üzerinde yontma yapar.";
                return false;
            }

            if (_wallPlasterStage[pieceIdx] > 0 || _piecePaintColorId[pieceIdx] > 0)
            {
                feedback = "Yontmadan önce sıvayı/boyayı Sol Tık (keski) ile kazıyın!";
                return false;
            }

            TryGetPieceStructuralMetadata(pieceIdx, out _, out byte mortarByte, out float cure01, out _, out _);
            if (mortarByte != 0 && cure01 >= 0.45f)
            {
                feedback = $"Harç priz almış ({cure01 * 100f:0}%) — artık gönyelenemez! Sökmek için Sol Tık (keski, %75 sağlam) kullanın.";
                return false;
            }

            string archWarnSuffix = string.Empty;
            if (kind == RigidTimberPieceKind.ArchKeystone)
            {
                int neighborVoussoirs = 0;
                int leftAbutmentIsland = _pieces[pieceIdx].IslandId;
                int rightAbutmentIsland = _pieces[pieceIdx].IslandId;
                float minX = _pieces[pieceIdx].Position.X;
                float maxX = minX;
                float minY = _pieces[pieceIdx].Position.Y;
                float maxY = minY;
                Vector3 kp = ToUnityVec3(_pieces[pieceIdx].Position);
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (i == pieceIdx || _pieceRemoved[i] != 0) continue;
                    if (_pieces[i].Kind != RigidTimberPieceKind.ArchVoussoir) continue;
                    if ((ToUnityVec3(_pieces[i].Position) - kp).sqrMagnitude <= 1.85f * 1.85f)
                    {
                        neighborVoussoirs++;
                        if (neighborVoussoirs == 1) leftAbutmentIsland = _pieces[i].IslandId;
                        else if (rightAbutmentIsland == _pieces[pieceIdx].IslandId && _pieces[i].IslandId != leftAbutmentIsland)
                            rightAbutmentIsland = _pieces[i].IslandId;

                        float vx = _pieces[i].Position.X;
                        float vy = _pieces[i].Position.Y;
                        if (vx < minX) minX = vx;
                        if (vx > maxX) maxX = vx;
                        if (vy < minY) minY = vy;
                        if (vy > maxY) maxY = vy;
                    }
                }
                if (neighborVoussoirs < 2)
                {
                    feedback = "Kilit taşı (ArchKeystone) gönyelenip kilitlenmek için en az 2 komşu kemer taşına (ArchVoussoir) ihtiyaç duyar!";
                    return false;
                }
                _pieces[pieceIdx].NotchFlags = TimberJoineryKind.KeystoneLock;

                float spanM = MathF.Max(1.0f, maxX - minX);
                float riseM = MathF.Max(0.35f, maxY - minY);
                float abutmentCapN = 25000.0f;
                ArchStabilityReport report = TimberStaticEquilibriumSolver.EvaluateArchKeystoneMergeAndHeyman(
                    _pieces.AsSpan(0, _pieceCount),
                    _pieceMortarType.AsSpan(0, _pieceCount),
                    _pieceCureRatio01.AsSpan(0, _pieceCount),
                    pieceIdx,
                    leftAbutmentIsland,
                    rightAbutmentIsland,
                    spanM,
                    riseM,
                    abutmentCapN,
                    hasKeystoneLocked: true);
                if (report.HasUncuredMortarStone)
                {
                    archWarnSuffix += " [UYARI: Kemerde harç kürü <45% taş var!]";
                    Debug.LogWarning($"[Stratocraft] ArchKeystone #{_pieces[pieceIdx].PieceId}: karma harc kürü < 0.45f taş bulundu.");
                }
                if (!report.IsSelfSupporting)
                {
                    archWarnSuffix += $" [UYARI: Heyman itkisi yüksek ({report.ComputedThrustN:0}N > {report.AvailableCapacityN:0}N)!]";
                    Debug.LogWarning($"[Stratocraft] ArchKeystone #{_pieces[pieceIdx].PieceId}: Heyman H={report.ComputedThrustN:0}N > cap={report.AvailableCapacityN:0}N (stones={report.ArchStoneCount}).");
                }
            }

            if (mat is MaterialIdCatalog.Stone or MaterialIdCatalog.Cobblestone || mat == 0)
            {
                _pieceMaterialIds[pieceIdx] = MaterialIdCatalog.CutAshlarStone;
            }

            _pieceSettlementFlags[pieceIdx] |= 2;
            BakeCustomArchOrAshlarMesh(pieceIdx);
            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 4);

            feedback = (kind is RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone
                ? "Kemer taşı keskiyle gönyelendi ve yuvaya oturtuldu!"
                : "Taş blok keskiyle düzeltildi (Kesme Taş pahı işlendi).") + archWarnSuffix;
            return true;
        }

        /// <summary>
        /// Alan 1 v3 + Alan 4: ToolMasonChisel LMB — Sivali/boyali blokta en ust katmani soyar.
        /// </summary>
        public bool TryStripPlasterOrPaintWithChisel(int pieceIdx, out string feedback)
        {
            feedback = string.Empty;
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                return false;
            }

            if (_piecePaintColorId[pieceIdx] > 0)
            {
                _piecePaintColorId[pieceIdx] = 0;
                RebuildPieceMeshVisual(pieceIdx);
                FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 4);
                feedback = "Boya katmanı keskiyle kazındı.";
                return true;
            }

            byte stage = _wallPlasterStage[pieceIdx];
            if (stage == 0) return false;

            if (stage >= (byte)WallPlasterStage.LimeWashedPlaster)
            {
                _wallPlasterStage[pieceIdx] = (byte)WallPlasterStage.ClayStrawPlasterCured;
                _wallPlasterCure01[pieceIdx] = 1f;
                feedback = "Kireç badana katmanı keskiyle kazındı (altta kurumuş sıva kaldı).";
            }
            else
            {
                if (stage == (byte)WallPlasterStage.ClayStrawPlasterWet && _wetPlasterCount > 0)
                {
                    _wetPlasterCount--;
                }
                _wallPlasterStage[pieceIdx] = 0;
                _wallPlasterCure01[pieceIdx] = 0f;
                feedback = "Sıva katmanı keskiyle tamamen kazındı (blok yüzeyi açığa çıktı).";
            }

            RebuildPieceMeshVisual(pieceIdx);
            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 4);
            return true;
        }

        public byte GetPieceMaterialId(int pieceIdx) =>
            (uint)pieceIdx < (uint)_pieceCount ? _pieceMaterialIds[pieceIdx] : (byte)0;

        /// <summary>
        /// Alan 1 v3 + Alan 4: ToolMasonChisel LMB — Katmansiz priz almis tas/tugla blogu keskiyle soker (%75 saglam, %25 moloz).
        /// </summary>
        public bool TryDismantleCuredBlockWithChisel(
            int pieceIdx,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Stage1TimberInteriorController? interiorCtrl,
            out byte salvagedMaterialId,
            out int salvagedCount,
            out bool intactReturned,
            out string feedback)
        {
            salvagedMaterialId = 0;
            salvagedCount = 0;
            intactReturned = false;
            feedback = string.Empty;

            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                feedback = "Hedef parça geçersiz.";
                return false;
            }

            RigidStructurePiece p = _pieces[pieceIdx];
            bool isMasonry = p.Kind is RigidTimberPieceKind.MasonryBlock
                                 or RigidTimberPieceKind.ArchVoussoir
                                 or RigidTimberPieceKind.ArchKeystone;
            if (!isMasonry)
            {
                feedback = "Taşçı keskisiyle söküm yalnızca tuğla, kesme taş veya kemer blokları içindir.";
                return false;
            }

            if (_wallPlasterStage[pieceIdx] > 0 || _piecePaintColorId[pieceIdx] > 0)
            {
                return TryStripPlasterOrPaintWithChisel(pieceIdx, out feedback);
            }

            if (HasDependentLoadedPieces(pieceIdx, out int depCount, out RigidTimberPieceKind depKind, interiorCtrl))
            {
                feedback = $"Bu blok {depCount} adet üst yük ({depKind}) taşıyor! Önce üsttekileri sökün.";
                return true;
            }

            uint pid = p.PieceId;
            int islandId = p.IslandId;
            byte rawMat = ResolveSalvageMaterialIdDec04(pieceIdx, in p, out string intactLabel);
            bool isCreative = (_pieceEnvDamageFlags[pieceIdx] & (byte)PieceEnvDamageFlags.IsCreativePlaced) != 0;

            MarkPieceRemovedAndCleanupVisual(pieceIdx);
            _pieces[pieceIdx].State = RigidTimberState.StaticLooseEntity;
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), pid);
            MarkIslandPlayerModified(islandId);
            MarkIslandDirty(islandId);
            ReevaluateStaticEquilibrium(worldChunks);

            if (isCreative)
            {
                feedback = $"[F4] {intactLabel} keskiyle temizce söküldü (Creative malzeme iadesi yok).";
                return true;
            }

            uint roll = MortarConstants.SplitMix32(pid ^ 0x51A7C31Fu) % 100u;
            intactReturned = roll < 75u;
            salvagedMaterialId = intactReturned ? rawMat : MaterialIdCatalog.LooseRubble;
            salvagedCount = 1;
            feedback = intactReturned
                ? $"⛏️ Keskiyle priz almış {intactLabel} sağlam söküldü! (+1 {intactLabel}, %75 sağlam)"
                : $"⛏️ {intactLabel} keskiyle sökülürken çatladı! (+1 Moloz, %25 fire)";
            return true;
        }

        /// <summary>
        /// Dalga 3: Balyoz (ToolSledgehammer) darbesiyle tasiyici dahil herhangi bir yapi parcasini zorla kirar,
        /// baglari koparip yapisal dengeyi/cokmeyi yeniden hesaplar (DEC-04 gercek materialId; Creative -> 0).
        /// </summary>
        public bool TryForceSmashPieceWithSledgehammer(
            int pieceIdx,
            out byte materialId,
            Dictionary<(int cx, int cz), uint[]>? worldChunks = null)
        {
            return TryForceRemovePieceInternal(pieceIdx, out materialId, worldChunks);
        }

        /// <summary>
        /// Dalga 3: TNT patlamasi (DemolitionChargeTNT) ile tasiyici dahil herhangi bir yapi parcasini zorla yikar,
        /// baglari koparip yapisal dengeyi/cokmeyi yeniden hesaplar (DEC-04 gercek materialId; Creative -> 0).
        /// </summary>
        public bool TryForceDemolishPieceForBlast(
            int pieceIdx,
            out byte materialId,
            Dictionary<(int cx, int cz), uint[]>? worldChunks = null)
        {
            return TryForceRemovePieceInternal(pieceIdx, out materialId, worldChunks);
        }

        private bool TryForceRemovePieceInternal(
            int pieceIdx,
            out byte materialId,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            materialId = 0;
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                return false;
            }

            RigidStructurePiece p = _pieces[pieceIdx];
            uint pid = p.PieceId;
            int islandId = p.IslandId;
            byte rawMat = ResolveSalvageMaterialIdDec04(pieceIdx, in p, out _);
            bool isCreative = (_pieceEnvDamageFlags[pieceIdx] & (byte)PieceEnvDamageFlags.IsCreativePlaced) != 0;

            MarkPieceRemovedAndCleanupVisual(pieceIdx);
            _pieces[pieceIdx].State = RigidTimberState.StaticLooseEntity;
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(_bonds.AsSpan(0, _bondCount), pid);
            MarkIslandPlayerModified(islandId);
            MarkIslandDirty(islandId);
            ReevaluateStaticEquilibrium(worldChunks);

            materialId = isCreative ? (byte)0 : rawMat;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsUniversalPlasterWallPiece(int idx, bool allowHorizontalConcreteSlab)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return false;
            if (_pieces[idx].State != RigidTimberState.StaticAnchored) return false;

            RigidTimberPieceKind kind = _pieces[idx].Kind;
            if (kind == RigidTimberPieceKind.Log)
            {
                if (_gablePieceRole[idx] != 0 || _pieces[idx].LengthM < 0.70f) return false;
                Vector3 axis = ToUnityQuat(_pieces[idx].Rotation) * Vector3.up;
                return Mathf.Abs(axis.y) < 0.35f;
            }
            if (kind == RigidTimberPieceKind.MasonryBlock)
            {
                return true;
            }
            if (kind == RigidTimberPieceKind.ConcreteElement)
            {
                if (_pieceMaterialIds[idx] == MaterialIdCatalog.SteelRebarMesh) return false;
                if (!allowHorizontalConcreteSlab)
                {
                    Vector3 he = _pieceHalfExtents[idx];
                    Vector3 up = ToUnityQuat(_pieces[idx].Rotation) * Vector3.up;
                    bool isFlatHorizontalSlab = Mathf.Abs(up.y) > 0.85f &&
                                                he.y <= 0.24f &&
                                                Mathf.Min(he.x, he.z) >= 0.65f;
                    if (isFlatHorizontalSlab) return false;
                }
                return true;
            }
            return false;
        }

        private void ComputeWallPlaneAxes(int idx, out Vector3 wallNormal, out Vector3 wallTangent)
        {
            Quaternion rot = ToUnityQuat(_pieces[idx].Rotation);
            if (_pieces[idx].Kind == RigidTimberPieceKind.Log)
            {
                wallTangent = rot * Vector3.up;
                wallTangent.y = 0f;
                wallTangent = wallTangent.sqrMagnitude > 1e-4f ? wallTangent.normalized : Vector3.right;
                wallNormal = new Vector3(-wallTangent.z, 0f, wallTangent.x);
                return;
            }

            Vector3 he = _pieceHalfExtents[idx];
            Vector3 localNormal = he.x <= he.z ? Vector3.right : Vector3.forward;
            wallNormal = rot * localNormal;
            wallNormal.y = 0f;
            wallNormal = wallNormal.sqrMagnitude > 1e-4f ? wallNormal.normalized : Vector3.forward;
            wallTangent = new Vector3(-wallNormal.z, 0f, wallNormal.x);
        }

        public bool TryApplyUniversalWallPlaster(
            int anchorIdx,
            byte targetStage,
            bool batchWallFace,
            bool hasTrowel,
            int maxMaterialBudget,
            out int consumedMaterialCount,
            out int affectedCount,
            out string feedback)
        {
            consumedMaterialCount = 0;
            affectedCount = 0;
            feedback = string.Empty;

            if (maxMaterialBudget <= 0)
            {
                feedback = "Sıva malzemesi kalmadı.";
                return false;
            }
            if (!IsUniversalPlasterWallPiece(anchorIdx, allowHorizontalConcreteSlab: !batchWallFace))
            {
                feedback = "Hedef parça sıvanabilir duvar (kütük, tuğla/taş veya betonarme) değil.";
                return false;
            }

            Vector3 anchorPos = ToUnityVec3(_pieces[anchorIdx].Position);
            ComputeWallPlaneAxes(anchorIdx, out Vector3 anchorNormal, out Vector3 anchorTangent);

            int maxBatch = batchWallFace ? Math.Min(maxMaterialBudget, hasTrowel ? 64 : 24) : 1;
            bool sawWetBlockingLime = false;

            for (int pass = 0; pass < 2 && affectedCount < maxBatch; pass++)
            {
                for (int i = 0; i < _pieceCount && affectedCount < maxBatch; i++)
                {
                    int idx = pass == 0 ? anchorIdx : i;
                    if (pass == 1 && idx == anchorIdx) continue;

                    if (pass == 1)
                    {
                        if (!IsUniversalPlasterWallPiece(idx, allowHorizontalConcreteSlab: false)) continue;
                        Vector3 p = ToUnityVec3(_pieces[idx].Position);
                        Vector3 delta = p - anchorPos;
                        if (Mathf.Abs(Vector3.Dot(delta, anchorNormal)) > 0.48f) continue;
                        if (Mathf.Abs(Vector3.Dot(delta, anchorTangent)) > 6.50f) continue;
                        if (Mathf.Abs(delta.y) > 3.60f) continue;

                        ComputeWallPlaneAxes(idx, out Vector3 candNormal, out _);
                        Vector3 he = _pieceHalfExtents[idx];
                        bool isSquareColumn = _pieces[idx].Kind == RigidTimberPieceKind.ConcreteElement &&
                                              Mathf.Abs(he.x - he.z) <= 0.12f;
                        if (!isSquareColumn && Mathf.Abs(Vector3.Dot(candNormal, anchorNormal)) < 0.85f) continue;
                    }

                    byte cur = _wallPlasterStage[idx];
                    if (targetStage == (byte)WallPlasterStage.ClayStrawPlasterWet)
                    {
                        if (cur >= (byte)WallPlasterStage.ClayStrawPlasterWet) continue;
                        _wallPlasterStage[idx] = (byte)WallPlasterStage.ClayStrawPlasterWet;
                        _wallPlasterCure01[idx] = 0f;
                        _wetPlasterCount++;
                        RebuildPieceMeshVisual(idx);
                        affectedCount++;
                        consumedMaterialCount++;
                    }
                    else if (targetStage == (byte)WallPlasterStage.ClayStrawPlasterCured)
                    {
                        if (cur >= (byte)WallPlasterStage.ClayStrawPlasterCured) continue;
                        if (cur == (byte)WallPlasterStage.ClayStrawPlasterWet && _wetPlasterCount > 0) _wetPlasterCount--;
                        _wallPlasterStage[idx] = (byte)WallPlasterStage.ClayStrawPlasterCured;
                        _wallPlasterCure01[idx] = 1f;
                        RebuildPieceMeshVisual(idx);
                        affectedCount++;
                        consumedMaterialCount++;
                    }
                    else if (targetStage == (byte)WallPlasterStage.LimeWashedPlaster)
                    {
                        if (cur == (byte)WallPlasterStage.ClayStrawPlasterWet)
                        {
                            sawWetBlockingLime = true;
                            continue;
                        }
                        bool canLimewash = cur == (byte)WallPlasterStage.ClayStrawPlasterCured ||
                                           (cur == 0 && _pieces[idx].Kind is RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.ConcreteElement);
                        if (!canLimewash || cur >= (byte)WallPlasterStage.LimeWashedPlaster) continue;

                        _wallPlasterStage[idx] = (byte)WallPlasterStage.LimeWashedPlaster;
                        _wallPlasterCure01[idx] = 1f;
                        RebuildPieceMeshVisual(idx);
                        affectedCount++;
                        consumedMaterialCount++;
                    }

                    if (pass == 0) break;
                }
            }

            if (affectedCount == 0)
            {
                if (sawWetBlockingLime)
                {
                    feedback = "Kaba sıva henüz YAŞ! İnce kireç badana vurmak için kurumasını bekle.";
                    return false;
                }
                feedback = "Sıvanabilecek uygun duvar yüzeyi bulunamadı.";
                return false;
            }

            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 8);
            feedback = targetStage == (byte)WallPlasterStage.LimeWashedPlaster
                ? $"{affectedCount} duvar parçasına İNCE KİREÇ BADANA vuruldu!"
                : $"{affectedCount} duvar parçasına{(hasTrowel ? " (Mala ile)" : "")} KABA SIVA sürüldü!";
            return true;
        }

        public bool TryPaintWallSurface(
            int anchorIdx,
            byte paintColorId1To8,
            bool batchWallFace,
            int availablePaintCharges,
            out int consumedCharges,
            out int affectedCount,
            out string feedback)
        {
            consumedCharges = 0;
            affectedCount = 0;
            feedback = string.Empty;

            if (paintColorId1To8 < 1 || paintColorId1To8 > 8)
            {
                feedback = "Geçersiz boya rengi (1..8).";
                return false;
            }
            if (availablePaintCharges <= 0)
            {
                feedback = "Boya kovasında boya kalmadı.";
                return false;
            }
            if (!IsUniversalPlasterWallPiece(anchorIdx, allowHorizontalConcreteSlab: !batchWallFace))
            {
                feedback = "Boyanacak geçerli bir duvar parçasına nişan al.";
                return false;
            }

            Vector3 anchorPos = ToUnityVec3(_pieces[anchorIdx].Position);
            ComputeWallPlaneAxes(anchorIdx, out Vector3 anchorNormal, out Vector3 anchorTangent);

            int maxBatch = batchWallFace ? Math.Min(availablePaintCharges, 64) : 1;
            bool blockedByWetOrBare = false;
            byte curAnchorStage = _wallPlasterStage[anchorIdx];
            if (curAnchorStage < (byte)WallPlasterStage.ClayStrawPlasterCured)
            {
                feedback = curAnchorStage == (byte)WallPlasterStage.ClayStrawPlasterWet
                    ? "Islak sıva kurumadan boya vurulamaz!"
                    : "Duvarı boyamadan önce en azından kaba/ince sıva uygula!";
                return false;
            }

            for (int pass = 0; pass < 2 && affectedCount < maxBatch; pass++)
            {
                for (int i = 0; i < _pieceCount && affectedCount < maxBatch; i++)
                {
                    int idx = pass == 0 ? anchorIdx : i;
                    if (pass == 1 && idx == anchorIdx) continue;

                    if (pass == 1)
                    {
                        if (!IsUniversalPlasterWallPiece(idx, allowHorizontalConcreteSlab: false)) continue;
                        Vector3 p = ToUnityVec3(_pieces[idx].Position);
                        Vector3 delta = p - anchorPos;
                        if (Mathf.Abs(Vector3.Dot(delta, anchorNormal)) > 0.48f) continue;
                        if (Mathf.Abs(Vector3.Dot(delta, anchorTangent)) > 6.50f) continue;
                        if (Mathf.Abs(delta.y) > 3.60f) continue;

                        ComputeWallPlaneAxes(idx, out Vector3 candNormal, out _);
                        Vector3 he = _pieceHalfExtents[idx];
                        bool isSquareColumn = _pieces[idx].Kind == RigidTimberPieceKind.ConcreteElement &&
                                              Mathf.Abs(he.x - he.z) <= 0.12f;
                        if (!isSquareColumn && Mathf.Abs(Vector3.Dot(candNormal, anchorNormal)) < 0.85f) continue;
                    }

                    if (_wallPlasterStage[idx] < (byte)WallPlasterStage.ClayStrawPlasterCured)
                    {
                        blockedByWetOrBare = true;
                        continue;
                    }
                    if (_piecePaintColorId[idx] == paintColorId1To8) continue;

                    _piecePaintColorId[idx] = paintColorId1To8;
                    RebuildPieceMeshVisual(idx);
                    affectedCount++;
                    consumedCharges++;

                    if (pass == 0) break;
                }
            }

            if (affectedCount == 0)
            {
                feedback = blockedByWetOrBare
                    ? "Duvar yüzeyi sıvanıp kurumadan boyanamaz."
                    : "Seçili duvar zaten bu renge boyalı.";
                return false;
            }

            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 8);
            string colorName = MaterialIdCatalog.GetDisplayName((byte)(MaterialIdCatalog.PlasterPaintWhite + (paintColorId1To8 - 1)));
            feedback = $"{affectedCount} duvar parçası '{colorName}' rengine boyandı!";
            return true;
        }

        public bool TryApplyChinkingOrSteelFastener(
            int pieceIdx,
            bool isChinking,
            bool isTorqueWrench,
            out string feedback)
        {
            feedback = string.Empty;
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0)
            {
                feedback = "Hedef yapı parçası geçersiz.";
                return false;
            }

            if (isChinking)
            {
                if (_pieces[pieceIdx].Kind != RigidTimberPieceKind.Log)
                {
                    feedback = "Yosun/kil derz dolgusu yalnızca kütük duvarlarda uygulanır.";
                    return false;
                }
                if (_carpentryProfiles[pieceIdx].ChinkedSeamMask != 0)
                {
                    feedback = "Bu kütüğün derzi zaten yosun/kil ile yalıtılmış.";
                    return false;
                }
                _carpentryProfiles[pieceIdx].ChinkedSeamMask = 1;
                RebuildPieceMeshVisual(pieceIdx);
                FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 4);
                feedback = "Kütük derzi YOSUN & KİL (Chinking) ile kapatıldı! Termal sızdırmazlık arttı.";
                return true;
            }

            if (isTorqueWrench)
            {
                bool isSteel = _pieces[pieceIdx].Kind is RigidTimberPieceKind.SteelHBeam or RigidTimberPieceKind.SteelDeck ||
                               _pieceMaterialIds[pieceIdx] is MaterialIdCatalog.Steel or MaterialIdCatalog.StructuralSteelHBeam or MaterialIdCatalog.CorrugatedSteelDeck;
                if (!isSteel)
                {
                    feedback = "Tork anahtarı yalnızca çelik H-kolon, kiriş veya trapez sac bulonlarında kullanılır.";
                    return false;
                }

                uint pid = _pieces[pieceIdx].PieceId;
                bool alreadyTorqued = (_pieceTempFlags[pieceIdx] & (byte)TemporarySupportFlags.IsCompactedOrCured) != 0 &&
                                      _pieces[pieceIdx].NotchFlags == TimberJoineryKind.SteelTorqueBolt;
                int upgradedBonds = 0;
                float boltCompliance = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.SteelTorqueBolt).ComplianceMPerN;
                for (int b = 0; b < _bondCount; b++)
                {
                    if (_bonds[b].IsActive == 0) continue;
                    if (_bonds[b].PieceA != pid && _bonds[b].PieceB != pid) continue;
                    if (_bonds[b].Joinery != TimberJoineryKind.SteelTorqueBolt)
                    {
                        _bonds[b].Joinery = TimberJoineryKind.SteelTorqueBolt;
                        _bonds[b].ComplianceMPerN = boltCompliance;
                        upgradedBonds++;
                    }
                }

                if (alreadyTorqued && upgradedBonds == 0)
                {
                    feedback = "Bu çelik elemanın bulonları zaten Tam Tork ile kilitli.";
                    return false;
                }

                _pieceTempFlags[pieceIdx] |= (byte)TemporarySupportFlags.IsCompactedOrCured;
                _pieces[pieceIdx].NotchFlags = TimberJoineryKind.SteelTorqueBolt;
                if (_pieces[pieceIdx].IslandId > 0) MarkIslandDirty(_pieces[pieceIdx].IslandId);
                MarkStructureDirty();
                ReevaluateStaticEquilibrium(_soilSampler.WorldChunks);
                feedback = "Çelik bulonlar TAM TORK (SteelTorqueBolt) ile sıkıldı! Tam rijit kilitleme aktif.";
                return true;
            }

            // SteelGuyWireBrace: dikili SteelHColumn uzerine gecici ruzgar gergisi kur
            bool isSteelColumn = _pieces[pieceIdx].Kind == RigidTimberPieceKind.SteelHBeam ||
                                 (StructuralElementRole)_pieceRole[pieceIdx] == StructuralElementRole.SteelHBeamColumn;
            if (!isSteelColumn)
            {
                feedback = "Geçici çelik rüzgâr gergisi yalnızca dikili Çelik H-Kolon üzerine bağlanır.";
                return false;
            }

            Vector3 colPos = ToUnityVec3(_pieces[pieceIdx].Position);
            float colHalfH = Mathf.Max(0.8f, _pieceHalfExtents[pieceIdx].y);
            Vector3 topAnchor = colPos + Vector3.up * (colHalfH * 0.72f);
            Vector3 groundAnchor = colPos + new Vector3(1.15f, -colHalfH, 0f);
            Vector3 wireMid = (topAnchor + groundAnchor) * 0.5f;
            Vector3 wireDir = (topAnchor - groundAnchor).normalized;
            float wireLen = Vector3.Distance(topAnchor, groundAnchor);
            Quaternion wireRot = Quaternion.FromToRotation(Vector3.up, wireDir);

            int wireIdx = AddCylinderPieceInternal(
                RigidTimberPieceKind.Brace,
                TimberWoodSpecies.Ironwood,
                wireLen,
                0.07f,
                ToSysVec3(wireMid),
                ToSysQuat(wireRot),
                _pieces[pieceIdx].IslandId > 0 ? _pieces[pieceIdx].IslandId : _nextIslandId++,
                MaterialIdCatalog.Steel,
                _lastSharedVoxelMat);
            _pieces[wireIdx].Flags |= 2;
            SetPieceStructuralMetadata(
                wireIdx,
                (byte)StructuralElementRole.SteelGuyWireBrace,
                (byte)MortarType.None,
                1.0f,
                (byte)TemporarySupportFlags.TemporarySupport);
            AddBondInternalWithRole(
                pieceIdx,
                wireIdx,
                TimberJoineryKind.SteelTorqueBolt,
                0.12f,
                ToSysVec3(topAnchor),
                SysVec3.UnitY,
                StructuralBondLoadRole.LoadBearingVerticalOrSeat);
            FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 4);
            feedback = "Çelik H-Kolona geçici rüzgâr gergisi (SteelGuyWireBrace) bağlandı! Kalıcı X-Çapraz sonrası [K] ile %100 iade alınır.";
            return true;
        }

        public void ApplyStagedPlasterAndPaintFinish(
            Vector3 center,
            float radiusM,
            byte targetPlasterStage,
            byte paintColorId1To8)
        {
            float rSq = radiusM * radiusM;
            float maxDy = Mathf.Max(14.0f, radiusM);
            bool anyUpdated = false;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (!IsUniversalPlasterWallPiece(i, allowHorizontalConcreteSlab: false)) continue;
                Vector3 p = ToUnityVec3(_pieces[i].Position);
                float dx = p.x - center.x;
                float dz = p.z - center.z;
                if (dx * dx + dz * dz > rSq || Mathf.Abs(p.y - center.y) > maxDy) continue;

                bool changed = false;
                if (targetPlasterStage >= (byte)WallPlasterStage.ClayStrawPlasterWet)
                {
                    if (_wallPlasterStage[i] == (byte)WallPlasterStage.ClayStrawPlasterWet &&
                        targetPlasterStage > (byte)WallPlasterStage.ClayStrawPlasterWet &&
                        _wetPlasterCount > 0)
                    {
                        _wetPlasterCount--;
                    }
                    else if (_wallPlasterStage[i] != (byte)WallPlasterStage.ClayStrawPlasterWet &&
                             targetPlasterStage == (byte)WallPlasterStage.ClayStrawPlasterWet)
                    {
                        _wetPlasterCount++;
                    }
                    _wallPlasterStage[i] = targetPlasterStage;
                    _wallPlasterCure01[i] = targetPlasterStage >= (byte)WallPlasterStage.ClayStrawPlasterCured ? 1f : 0f;
                    changed = true;
                }

                if (paintColorId1To8 >= 1 && paintColorId1To8 <= 8)
                {
                    _piecePaintColorId[i] = paintColorId1To8;
                    changed = true;
                }

                if (changed)
                {
                    RebuildPieceMeshVisual(i);
                    anyUpdated = true;
                }
            }

            if (anyUpdated)
            {
                FlushDirtyStaticTimberChunks(_lastSharedVoxelMat, maxChunksBudget: 64);
            }
        }

        public void GetInteriorPlasterCoverageNear(
            Vector3 pos,
            float radius,
            out int totalWallLogs,
            out int plasteredCount,
            out int limewashedCount,
            out float atticInsulation01)
        {
            totalWallLogs = 0;
            plasteredCount = 0;
            limewashedCount = 0;
            atticInsulation01 = 0f;
            float rSq = radius * radius;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if ((ToUnityVec3(_pieces[i].Position) - pos).sqrMagnitude > rSq) continue;
                if ((_interiorRoleFlags[i] & 1) != 0)
                {
                    atticInsulation01 = 1f;
                }
                if (_pieces[i].Kind == RigidTimberPieceKind.Log && _gablePieceRole[i] == 0)
                {
                    Vector3 axis = ToUnityQuat(_pieces[i].Rotation) * Vector3.up;
                    if (Mathf.Abs(axis.y) < 0.35f)
                    {
                        totalWallLogs++;
                        if (_wallPlasterStage[i] >= (byte)WallPlasterStage.ClayStrawPlasterWet) plasteredCount++;
                        if (_wallPlasterStage[i] >= (byte)WallPlasterStage.LimeWashedPlaster) limewashedCount++;
                    }
                }
            }
        }

        private void RebuildBoxStripVisual(int idx)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return;
            if (_pieceVisuals[idx] == null)
            {
                MarkBakedPieceMutatedInPlace(idx);
                return;
            }
            var mf = _pieceVisuals[idx]!.GetComponent<MeshFilter>();
            if (mf == null) return;
            _pieceVisuals[idx]!.transform.position = ToUnityVec3(_pieces[idx].Position);
            _pieceVisuals[idx]!.transform.rotation = ToUnityQuat(_pieces[idx].Rotation);
            _meshScratch.Clear();
            EmitPieceCompleteLocalTriangles(idx, _meshScratch, includeHardwareAndPins: false);
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"TimberBox_{_pieces[idx].PieceId}");
        }

        private static void EmitTriOutward(
            List<FacetedVoxelTriangle> dst,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 desiredOutwardNormal,
            byte matId)
        {
            Vector3 n = desiredOutwardNormal.sqrMagnitude > 1e-6f ? desiredOutwardNormal.normalized : Vector3.up;
            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (cross.sqrMagnitude <= 1e-10f) return;
            if (Vector3.Dot(cross, n) < 0f)
                EmitTri(dst, a, c, b, n, matId);
            else
                EmitTri(dst, a, b, c, n, matId);
        }

        private static void EmitQuadOutward(
            List<FacetedVoxelTriangle> dst,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d,
            Vector3 desiredOutwardNormal,
            byte matId)
        {
            EmitTriOutward(dst, a, b, c, desiredOutwardNormal, matId);
            EmitTriOutward(dst, a, c, d, desiredOutwardNormal, matId);
        }

        private static void EmitBeveledTrapezoidPrism(
            List<FacetedVoxelTriangle> dst,
            float xHalf,
            float yHalf,
            float zBot0,
            float zBot1,
            float zTop0,
            float zTop1,
            byte mainMat,
            byte chinkMat = 0,
            float yOffset = 0f)
        {
            if (zBot1 < zBot0) (zBot0, zBot1) = (zBot1, zBot0);
            if (zTop1 < zTop0) (zTop0, zTop1) = (zTop1, zTop0);

            float y0 = yOffset - yHalf;
            float y1 = yOffset + yHalf;

            Vector3 b0 = new Vector3(-xHalf, y0, zBot0);
            Vector3 b1 = new Vector3( xHalf, y0, zBot0);
            Vector3 b2 = new Vector3( xHalf, y0, zBot1);
            Vector3 b3 = new Vector3(-xHalf, y0, zBot1);

            Vector3 t0 = new Vector3(-xHalf, y1, zTop0);
            Vector3 t1 = new Vector3( xHalf, y1, zTop0);
            Vector3 t2 = new Vector3( xHalf, y1, zTop1);
            Vector3 t3 = new Vector3(-xHalf, y1, zTop1);

            bool flatTop = Mathf.Abs(zTop1 - zTop0) > 0.01f;

            // Alt ve Ust kapak
            EmitQuadOutward(dst, b0, b1, b2, b3, Vector3.down, mainMat);
            if (flatTop)
            {
                EmitQuadOutward(dst, t0, t3, t2, t1, Vector3.up, mainMat);
            }

            // -X ve +X yan yuzeyler (trapez veya tepe takozu ucgeni)
            if (flatTop)
            {
                EmitQuadOutward(dst, b0, b3, t3, t0, Vector3.left, mainMat);
                EmitQuadOutward(dst, b2, b1, t1, t2, Vector3.right, mainMat);
            }
            else
            {
                Vector3 tMidL = new Vector3(-xHalf, y1, (zTop0 + zTop1) * 0.5f);
                Vector3 tMidR = new Vector3( xHalf, y1, (zTop0 + zTop1) * 0.5f);
                EmitTriOutward(dst, b0, b3, tMidL, Vector3.left, mainMat);
                EmitTriOutward(dst, b2, b1, tMidR, Vector3.right, mainMat);
            }

            // Egimli dis uclar (30° cati egimine paralel kesilmis alin yuzeyleri)
            float h = Mathf.Max(0.01f, y1 - y0);
            Vector3 nLeft = new Vector3(0f, zTop0 - zBot0, -h).normalized;
            Vector3 nRight = new Vector3(0f, zBot1 - zTop1, h).normalized;
            EmitQuadOutward(dst, b0, t0, t1, b1, nLeft, mainMat);
            EmitQuadOutward(dst, b2, t2, t3, b3, nRight, mainMat);

            // Kutuk alt derzi icin ince acik kil/yosun seridi (chinking)
            if (chinkMat != 0 && (zBot1 - zBot0) > 0.10f)
            {
                float chY1 = y0 + Mathf.Min(0.032f, h * 0.16f);
                float cxH = xHalf + 0.004f;
                Vector3 c0 = new Vector3(-cxH, y0, zBot0 + 0.01f);
                Vector3 c1 = new Vector3(-cxH, chY1, zBot0 + 0.01f);
                Vector3 c2 = new Vector3(-cxH, chY1, zBot1 - 0.01f);
                Vector3 c3 = new Vector3(-cxH, y0, zBot1 - 0.01f);
                EmitQuadOutward(dst, c0, c3, c2, c1, Vector3.left, chinkMat);

                Vector3 d0 = new Vector3(cxH, y0, zBot0 + 0.01f);
                Vector3 d1 = new Vector3(cxH, chY1, zBot0 + 0.01f);
                Vector3 d2 = new Vector3(cxH, chY1, zBot1 - 0.01f);
                Vector3 d3 = new Vector3(cxH, y0, zBot1 - 0.01f);
                EmitQuadOutward(dst, d3, d0, d1, d2, Vector3.right, chinkMat);
            }
        }

        private int AddCustomMeshPieceInternal(
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            Vector3 worldPos,
            Quaternion rot,
            Vector3 halfExtents,
            int islandId,
            byte matId,
            byte gableRole,
            byte wattleState,
            Material? sharedVoxelMat,
            List<FacetedVoxelTriangle> builtTris)
        {
            int idx = AllocatePieceSlot();
            uint id = _nextPieceId++;

            float eqLen = Mathf.Max(halfExtents.z * 2f, halfExtents.x * 2f);
            float eqDiam = Mathf.Max(0.20f, halfExtents.y * 2f);
            RigidStructurePiece piece = RigidStructurePiece.Create(id, kind, species, eqLen, eqDiam, ToSysVec3(worldPos), ToSysQuat(rot));
            piece.IslandId = islandId;
            piece.HalfExtents = ToSysVec3(halfExtents);
            _pieces[idx] = piece;
            _pieceIdToIdx[id] = idx;
            _soilProfiles[idx] = default;
            _carpentryProfiles[idx] = default;
            _pieceVisuals[idx] = null;
            _pieceCustomLocalTris[idx] = CopyTrianglesToArray(builtTris);
            _pieceGeometryShapeKind[idx] = 2;
            _pieceFastenerPins[idx] = default;
            _pieceRafterHardware[idx] = default;
            _pieceIsInBakedChunk[idx] = 0;
            _pieceSettleAccumSec[idx] = 0f;
            _pieceDynamicAgeSec[idx] = 0f;
            _pieceRemoved[idx] = 0;
            _pieceAnchoredNotified[idx] = 0;
            _pieceSettlementFlags[idx] = 0;
            _activeDynamicSlotOfPiece[idx] = -1;
            _gablePieceRole[idx] = gableRole;
            _gableWattleState[idx] = wattleState;
            _wallPlasterStage[idx] = 0;
            _wallPlasterCure01[idx] = 0f;
            _interiorRoleFlags[idx] = 0;
            _plankStripCount[idx] = 1;
            _pieceMaterialIds[idx] = matId;
            ResetPieceStructuralMetadataSlot(idx);
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            _pieceHalfExtents[idx] = halfExtents;
            if (islandId > 0) _dirtyIslandIds.Add(islandId);
            SyncPieceVisualLifecycle(idx, sharedVoxelMat);
            MarkStructureDirty();
            return idx;
        }

        private bool HasGablePieceRoleNear(
            in GableTriangleFrame gable,
            byte role,
            int[]? localCandidates = null,
            int localCandidateCount = 0)
        {
            Vector3 checkPt = gable.BaseCenter + Vector3.up * (gable.RidgeRiseM * 0.48f);
            int[] candArr;
            int candCount;
            if (localCandidates != null)
            {
                candArr = localCandidates;
                candCount = localCandidateCount;
            }
            else
            {
                candCount = QueryNearbyPiecesIntoScratch(gable.BaseCenter.x, gable.BaseCenter.z, gable.HalfSpanM + 1.5f, _plankAuxSpatialScratch);
                candArr = _plankAuxSpatialScratch;
            }

            for (int q = 0; q < candCount; q++)
            {
                int i = candArr[q];
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_gablePieceRole[i] != role) continue;
                Vector3 pi = ToUnityVec3(_pieces[i].Position);
                Vector3 d = pi - checkPt;
                if (Mathf.Abs(Vector3.Dot(d, gable.NormalDir)) <= 0.85f &&
                    Mathf.Abs(Vector3.Dot(d, gable.UDir)) <= gable.HalfSpanM + 0.45f &&
                    Mathf.Abs(d.y) <= gable.RidgeRiseM + 0.65f)
                {
                    return true;
                }
            }
            return false;
        }


        private bool HasAnyBeveledOrPanelGableNear(in GableTriangleFrame gable)
        {
            int nearCount = QueryNearbyPiecesIntoScratch(gable.BaseCenter.x, gable.BaseCenter.z, gable.HalfSpanM + 1.5f, _plankAuxSpatialScratch);
            return HasGablePieceRoleNear(in gable, role: 1, _plankAuxSpatialScratch, nearCount) ||
                   HasGablePieceRoleNear(in gable, role: 2, _plankAuxSpatialScratch, nearCount) ||
                   HasGablePieceRoleNear(in gable, role: 3, _plankAuxSpatialScratch, nearCount);
        }

        public bool TryDetectOpenGableTriangleNear(
            Vector3 targetPos,
            out GableTriangleFrame frame,
            float maxPlaneDist = 0.65f,
            bool allowClosedGable = false)
        {
            frame = default;

            // Yalnizca targetPos +-9.5m icindeki parcalari SpatialIndex ile cek (asla tum dunyayi 0.._pieceCount tarama!)
            float queryRadius = Mathf.Max(9.5f, 9.5f + Mathf.Max(0f, maxPlaneDist - 0.65f));
            int nearCount = QueryNearbyPiecesIntoScratch(targetPos.x, targetPos.z, queryRadius, _placementNearbySpatialScratch);
            if (nearCount < 3) return false;

            // Yapinin genel XZ merkezini yerel ev direklerinden hesapla (NormalDir daima dis cepheye baksin!)
            Vector2 houseCentroidXZ = Vector2.zero;
            int postCount = 0;
            for (int qp = 0; qp < nearCount; qp++)
            {
                int p = _placementNearbySpatialScratch[qp];
                if ((uint)p >= (uint)_pieceCount || _pieceRemoved[p] != 0 || _pieces[p].State != RigidTimberState.StaticAnchored || _pieces[p].Kind != RigidTimberPieceKind.Post) continue;
                Vector3 pp = ToUnityVec3(_pieces[p].Position);
                houseCentroidXZ += new Vector2(pp.x, pp.z);
                postCount++;
            }
            if (postCount < 2) return false;
            houseCentroidXZ /= postCount;

            float bestScore = float.MaxValue;
            bool found = false;
            float maxPostDistSq = (queryRadius + 1.0f) * (queryRadius + 1.0f);

            for (int qf = 0; qf < nearCount; qf++)
            {
                int f = _placementNearbySpatialScratch[qf];
                if ((uint)f >= (uint)_pieceCount || _pieceRemoved[f] != 0 || _pieces[f].State != RigidTimberState.StaticAnchored || _pieces[f].Kind != RigidTimberPieceKind.Post) continue;
                Vector3 pf = ToUnityVec3(_pieces[f].Position);
                if ((pf - targetPos).sqrMagnitude > maxPostDistSq) continue;
                float topF = pf.y + _pieces[f].LengthM * 0.5f;

                for (int qb = qf + 1; qb < nearCount; qb++)
                {
                    int b = _placementNearbySpatialScratch[qb];
                    if ((uint)b >= (uint)_pieceCount || _pieceRemoved[b] != 0 || _pieces[b].State != RigidTimberState.StaticAnchored || _pieces[b].Kind != RigidTimberPieceKind.Post) continue;
                    Vector3 pb = ToUnityVec3(_pieces[b].Position);
                    if ((pb - targetPos).sqrMagnitude > maxPostDistSq) continue;
                    float topB = pb.y + _pieces[b].LengthM * 0.5f;
                    if (Mathf.Abs(topF - topB) > 0.45f) continue;

                    Vector2 f2 = new Vector2(pf.x, pf.z);
                    Vector2 b2 = new Vector2(pb.x, pb.z);
                    float span = Vector2.Distance(f2, b2);
                    if (span < 1.80f || span > 8.50f) continue;

                    Vector2 u2 = (b2 - f2) / span;
                    Vector2 mid2 = (f2 + b2) * 0.5f;
                    float eaveBaseY = Mathf.Min(topF, topB) - 0.12f;

                    // 1) Ayni eksen ortasinda daha yuksek mahya diregi var mi? (yalnizca yerel listede!)
                    int centerPost = -1;
                    int ridgeBeam = -1;
                    float apexY = 0f;

                    for (int qc = 0; qc < nearCount; qc++)
                    {
                        int c = _placementNearbySpatialScratch[qc];
                        if (c == f || c == b || (uint)c >= (uint)_pieceCount || _pieceRemoved[c] != 0 || _pieces[c].State != RigidTimberState.StaticAnchored) continue;
                        if (_pieces[c].Kind == RigidTimberPieceKind.Post)
                        {
                            Vector3 pc = ToUnityVec3(_pieces[c].Position);
                            float topC = pc.y + _pieces[c].LengthM * 0.5f;
                            if (topC - eaveBaseY < 0.55f || topC - eaveBaseY > 3.60f) continue;
                            if (Vector2.Distance(new Vector2(pc.x, pc.z), mid2) <= 0.65f)
                            {
                                centerPost = c;
                                apexY = topC - 0.12f;
                                break;
                            }
                        }
                    }

                    // 2) Orta direk yoksa bu acikligin uzerinden gecen yuksek Mahya Kirisi var mi? (yalnizca yerel listede!)
                    for (int qr = 0; qr < nearCount; qr++)
                    {
                        int r = _placementNearbySpatialScratch[qr];
                        if ((uint)r >= (uint)_pieceCount || _pieceRemoved[r] != 0 || _pieces[r].State != RigidTimberState.StaticAnchored) continue;
                        if (_pieces[r].Kind is not (RigidTimberPieceKind.RidgeBeam or RigidTimberPieceKind.Beam)) continue;
                        Vector3 pr = ToUnityVec3(_pieces[r].Position);
                        if (pr.y - eaveBaseY < 0.55f || pr.y - eaveBaseY > 3.60f) continue;

                        Vector3 rAxis = ToUnityQuat(_pieces[r].Rotation) * Vector3.up;
                        rAxis.y = 0f;
                        if (rAxis.sqrMagnitude < 1e-4f) continue;
                        rAxis.Normalize();

                        Vector3 toMid = new Vector3(mid2.x - pr.x, 0f, mid2.y - pr.z);
                        float alongR = Vector3.Dot(toMid, rAxis);
                        float perpR = Vector3.Cross(toMid, rAxis).magnitude;
                        if (Mathf.Abs(alongR) <= _pieces[r].LengthM * 0.5f + 0.55f && perpR <= 0.65f)
                        {
                            ridgeBeam = r;
                            if (centerPost < 0) apexY = pr.y;
                            break;
                        }
                    }

                    if (centerPost < 0 && ridgeBeam < 0) continue;

                    float rise = apexY - eaveBaseY;
                    if (rise < 0.55f || rise > 3.60f) continue;

                    Vector3 uDir = new Vector3(u2.x, 0f, u2.y);
                    Vector3 nDir = new Vector3(-u2.y, 0f, u2.x);
                    if (postCount > 2)
                    {
                        Vector2 fromHouse = mid2 - houseCentroidXZ;
                        if (Vector2.Dot(fromHouse, new Vector2(nDir.x, nDir.z)) < 0f) nDir = -nDir;
                    }

                    Vector3 baseCenter = new Vector3(mid2.x, eaveBaseY - 0.14f, mid2.y);
                    Vector3 rel = targetPos - baseCenter;
                    float distPlane = Mathf.Abs(Vector3.Dot(rel, nDir));
                    float uCoord = Vector3.Dot(rel, uDir);
                    if (distPlane > maxPlaneDist || Mathf.Abs(uCoord) > span * 0.5f + 0.45f) continue;
                    if (rel.y < -0.35f || rel.y > rise + 0.48f) continue;

                    var cand = new GableTriangleFrame
                    {
                        CenterRidgePostIdx = centerPost,
                        FrontCornerPostIdx = f,
                        BackCornerPostIdx = b,
                        RidgeBeamIdx = ridgeBeam,
                        BaseCenter = baseCenter,
                        UDir = uDir,
                        NormalDir = nDir,
                        HalfSpanM = span * 0.5f,
                        RidgeRiseM = rise,
                        WallThicknessM = 0.42f,
                        IslandId = _pieces[f].IslandId > 0 ? _pieces[f].IslandId : _pieces[b].IslandId
                    };

                    if (!allowClosedGable &&
                        (HasGablePieceRoleNear(in cand, role: 2, _placementNearbySpatialScratch, nearCount) ||
                         HasGablePieceRoleNear(in cand, role: 3, _placementNearbySpatialScratch, nearCount)))
                    {
                        continue;
                    }

                    float score = distPlane + Mathf.Abs(uCoord) * 0.08f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        frame = cand;
                        found = true;
                    }
                }
            }

            return found;
        }

        private bool TryEvaluateNextBeveledGableLogSlot(
            in GableTriangleFrame gable,
            Vector3 targetPos,
            float heldLenM,
            float diamM,
            out HorizontalPlacementEval eval)
        {
            eval = default;
            eval.PostA = -1;
            eval.PostB = -1;
            eval.UnderCourseIdx = -1;
            eval.SaddleSupportA = -1;
            eval.SaddleSupportB = -1;

            float effRise = gable.RidgeRiseM + 0.24f;
            const float courseH = 0.34f;
            float bestDist = float.MaxValue;
            bool found = false;
            int gableNearCount = QueryNearbyPiecesIntoScratch(gable.BaseCenter.x, gable.BaseCenter.z, gable.HalfSpanM + 1.5f, _plankAuxSpatialScratch);

            float yaw = Mathf.Atan2(gable.UDir.z, -gable.UDir.x) * Mathf.Rad2Deg;

            for (int g = 0; g < 5; g++)
            {
                float y0 = g * courseH;
                float y1 = g == 4 ? effRise : Mathf.Min(effRise, y0 + courseH);
                if (!GableRoofClosureMath.ComputeBeveledCourseTrapezoid(gable.HalfSpanM, effRise, y0, y1, 0.02f, out float hwBot, out float hwTop))
                    break;

                bool splitCenter = gable.CenterRidgePostIdx >= 0 && g < 4 && hwTop > 0.26f;
                int subCount = splitCenter ? 2 : 1;
                for (int s = 0; s < subCount; s++)
                {
                    int signSide = splitCenter ? (s == 0 ? -1 : 1) : 0;
                    float zBot0, zBot1, zTop0, zTop1;
                    if (signSide < 0)
                    {
                        float outerB = g == 0 ? -(gable.HalfSpanM - 0.16f) : -hwBot;
                        zBot0 = outerB; zBot1 = -0.14f;
                        zTop0 = -hwTop; zTop1 = -0.14f;
                    }
                    else if (signSide > 0)
                    {
                        float outerB = g == 0 ? (gable.HalfSpanM - 0.16f) : hwBot;
                        zBot0 = 0.14f; zBot1 = outerB;
                        zTop0 = 0.14f; zTop1 = hwTop;
                    }
                    else
                    {
                        zBot0 = -hwBot; zBot1 = hwBot;
                        zTop0 = -hwTop; zTop1 = hwTop;
                    }

                    float reqLen = Mathf.Max(0.45f, Mathf.Abs(zBot1 - zBot0));
                    float midU = (zBot0 + zBot1) * 0.5f;
                    float midY = (y0 + y1) * 0.5f;
                    Vector3 worldCenter = gable.BaseCenter + Vector3.up * midY + gable.UDir * midU;

                    bool occupied = false;
                    for (int qk = 0; qk < gableNearCount; qk++)
                    {
                        int k = _plankAuxSpatialScratch[qk];
                        if ((uint)k >= (uint)_pieceCount || _pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored) continue;
                        if (_gablePieceRole[k] != 1 && _pieces[k].Kind != RigidTimberPieceKind.Log) continue;
                        if (Vector3.Distance(ToUnityVec3(_pieces[k].Position), worldCenter) <= 0.26f)
                        {
                            occupied = true;
                            break;
                        }
                    }
                    if (occupied) continue;

                    float d = Vector3.Distance(worldCenter, targetPos) + g * 0.18f;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        found = true;
                        eval.Mode = heldLenM + 0.05f < reqLen
                            ? HorizontalSnapMode.BlockedTooShort
                            : HorizontalSnapMode.GableBevelLog;
                        eval.CenterPos = worldCenter;
                        eval.EndPosA = gable.BaseCenter;
                        eval.EndPosB = gable.UDir;
                        eval.YawDeg = yaw;
                        eval.ClearBodyLengthM = reqLen;
                        eval.RequiredTotalCutM = reqLen;
                        eval.LeftoverLengthM = Mathf.Max(0f, heldLenM - reqLen);
                        eval.BevelBottomHalfWidthM = zBot1 - zBot0;
                        eval.BevelTopHalfWidthM = zTop1 - zTop0;
                        eval.BevelHeightM = y1 - y0;
                        eval.BevelCenterShiftU = ((zBot0 + zBot1) * 0.5f) - ((zTop0 + zTop1) * 0.5f);
                        eval.BevelSignSide = signSide;
                        eval.CourseNumber = g + 1;
                        eval.PostA = gable.CenterRidgePostIdx;
                        eval.PostB = signSide < 0 ? gable.FrontCornerPostIdx : gable.BackCornerPostIdx;
                    }
                }
            }

            return found;
        }

        private int AddBeveledGableLogPieceInternal(
            TimberWoodSpecies species,
            in HorizontalPlacementEval ev,
            float realDiam,
            int islandId,
            byte matId,
            Material? sharedVoxelMat)
        {
            Vector3 uDir = ev.EndPosB.sqrMagnitude > 1e-4f ? ev.EndPosB.normalized : Vector3.forward;
            Quaternion qGable = Quaternion.LookRotation(uDir, Vector3.up);
            float h = Mathf.Max(0.18f, ev.BevelHeightM);
            float xHalf = Mathf.Clamp(realDiam * 0.45f, 0.16f, 0.24f);
            float yHalf = h * 0.5f;
            float botW = Mathf.Max(0.20f, ev.BevelBottomHalfWidthM);
            float topW = Mathf.Max(0f, ev.BevelTopHalfWidthM);

            float zBot0 = -botW * 0.5f;
            float zBot1 =  botW * 0.5f;
            float topShift = -ev.BevelCenterShiftU;
            float zTop0 = topShift - topW * 0.5f;
            float zTop1 = topShift + topW * 0.5f;

            _meshScratch.Clear();
            EmitBeveledTrapezoidPrism(
                _meshScratch,
                xHalf,
                yHalf,
                zBot0,
                zBot1,
                zTop0,
                zTop1,
                matId,
                MaterialIdCatalog.StrawChinkingBundle);

            return AddCustomMeshPieceInternal(
                RigidTimberPieceKind.Log,
                species,
                ev.CenterPos,
                qGable,
                new Vector3(xHalf, yHalf, botW * 0.5f),
                islandId,
                matId,
                gableRole: 1,
                wattleState: 0,
                sharedVoxelMat,
                _meshScratch);
        }

        private int AddBeveledCourseDirect(
            in GableTriangleFrame gable,
            float y0,
            float y1,
            float zBot0,
            float zBot1,
            float zTop0,
            float zTop1,
            float wallThick,
            Material? sharedVoxelMat)
        {
            float botMid = (zBot0 + zBot1) * 0.5f;
            float yMid = (y0 + y1) * 0.5f;
            Vector3 worldCenter = gable.BaseCenter + Vector3.up * yMid + gable.UDir * botMid;
            Quaternion qGable = Quaternion.LookRotation(gable.UDir, Vector3.up);
            float xHalf = wallThick * 0.5f;
            float yHalf = Mathf.Max(0.10f, (y1 - y0) * 0.5f);

            _meshScratch.Clear();
            EmitBeveledTrapezoidPrism(
                _meshScratch,
                xHalf,
                yHalf,
                zBot0 - botMid,
                zBot1 - botMid,
                zTop0 - botMid,
                zTop1 - botMid,
                MaterialIdCatalog.ChinkedLogBlock,
                MaterialIdCatalog.StrawChinkingBundle);

            return AddCustomMeshPieceInternal(
                RigidTimberPieceKind.Log,
                TimberWoodSpecies.Oak,
                worldCenter,
                qGable,
                new Vector3(xHalf, yHalf, Mathf.Max(0.15f, (zBot1 - zBot0) * 0.5f)),
                gable.IslandId > 0 ? gable.IslandId : _nextIslandId++,
                MaterialIdCatalog.ChinkedLogBlock,
                gableRole: 1,
                wattleState: 0,
                sharedVoxelMat,
                _meshScratch);
        }

        private int AddBoardAndBattenGablePanelInternal(in GableTriangleFrame gable, Material? sharedVoxelMat, int buildStripsLimit = 10)
        {
            float effRise = gable.RidgeRiseM + 0.24f;
            Vector3 centerPos = gable.BaseCenter + Vector3.up * (effRise * 0.45f);
            Quaternion qGable = Quaternion.LookRotation(gable.UDir, Vector3.up);
            BuildBoardAndBattenGableMeshTris(in gable, buildStripsLimit, _meshScratch);

            int idx = AddCustomMeshPieceInternal(
                RigidTimberPieceKind.Plank,
                TimberWoodSpecies.Pine,
                centerPos,
                qGable,
                new Vector3(0.09f, effRise * 0.5f, gable.HalfSpanM),
                gable.IslandId > 0 ? gable.IslandId : _nextIslandId++,
                MaterialIdCatalog.WoodPlank,
                gableRole: 2,
                wattleState: 0,
                sharedVoxelMat,
                _meshScratch);

            if (gable.FrontCornerPostIdx >= 0) AddBondInternal(gable.FrontCornerPostIdx, idx, TimberJoineryKind.Pegged, 0.22f, ToSysVec3(gable.BaseCenter));
            if (gable.BackCornerPostIdx >= 0) AddBondInternal(gable.BackCornerPostIdx, idx, TimberJoineryKind.Pegged, 0.22f, ToSysVec3(gable.BaseCenter));
            if (gable.RidgeBeamIdx >= 0) AddBondInternal(gable.RidgeBeamIdx, idx, TimberJoineryKind.Pegged, 0.22f, ToSysVec3(centerPos));
            return idx;
        }

        private void RebuildBoardAndBattenGablePanelMesh(int idx, in GableTriangleFrame gable, int buildStripsLimit)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return;
            BuildBoardAndBattenGableMeshTris(in gable, buildStripsLimit, _meshScratch);
            _pieceCustomLocalTris[idx] = CopyTrianglesToArray(_meshScratch);
            _pieceGeometryShapeKind[idx] = 2;
            if (_pieceVisuals[idx] == null)
            {
                MarkBakedPieceMutatedInPlace(idx);
                return;
            }
            var mf = _pieceVisuals[idx]!.GetComponent<MeshFilter>();
            if (mf == null) return;
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"GableBB_{_pieces[idx].PieceId}");
        }

        private static void BuildBoardAndBattenGableMeshTris(in GableTriangleFrame gable, int buildStripsLimit, List<FacetedVoxelTriangle> dst)
        {
            float effRise = gable.RidgeRiseM + 0.24f;
            float yOff = -(effRise * 0.45f);
            dst.Clear();
            const int totalStrips = 10;
            int limit = Mathf.Clamp(buildStripsLimit, 1, totalStrips);
            for (int s = 0; s < limit; s++)
            {
                if (!GableRoofClosureMath.ComputeVerticalBoardStripBounds(gable.HalfSpanM, effRise, s, totalStrips, out float cU, out float w, out _))
                    continue;
                float u0 = cU - w * 0.5f + 0.004f;
                float u1 = cU + w * 0.5f - 0.004f;
                float h0 = effRise * Mathf.Max(0f, 1f - Mathf.Abs(u0) / Mathf.Max(0.25f, gable.HalfSpanM));
                float h1 = effRise * Mathf.Max(0f, 1f - Mathf.Abs(u1) / Mathf.Max(0.25f, gable.HalfSpanM));
                EmitVerticalSlantedStripPrism(dst, 0.055f, yOff, h0, h1, u0, u1, MaterialIdCatalog.WoodPlank);
            }

            float stepW = (2f * gable.HalfSpanM) / totalStrips;
            for (int k = 1; k < limit; k++)
            {
                float seamU = -gable.HalfSpanM + k * stepW;
                float u0 = seamU - 0.030f;
                float u1 = seamU + 0.030f;
                float h0 = effRise * Mathf.Max(0f, 1f - Mathf.Abs(u0) / Mathf.Max(0.25f, gable.HalfSpanM));
                float h1 = effRise * Mathf.Max(0f, 1f - Mathf.Abs(u1) / Mathf.Max(0.25f, gable.HalfSpanM));
                EmitVerticalSlantedStripPrism(dst, 0.082f, yOff, h0, h1, u0, u1, MaterialIdCatalog.OakWood);
            }

            EmitBeveledTrapezoidPrism(dst, 0.092f, 0.06f, -gable.HalfSpanM, gable.HalfSpanM, -gable.HalfSpanM + 0.05f, gable.HalfSpanM - 0.05f, MaterialIdCatalog.OakWood, 0, yOffset: yOff + 0.06f);
        }

        private static void EmitVerticalSlantedStripPrism(
            List<FacetedVoxelTriangle> dst,
            float xHalf,
            float yBase,
            float hAtU0,
            float hAtU1,
            float u0,
            float u1,
            byte matId)
        {
            float yTop0 = yBase + Mathf.Max(0.02f, hAtU0);
            float yTop1 = yBase + Mathf.Max(0.02f, hAtU1);

            Vector3 b0 = new Vector3(-xHalf, yBase, u0);
            Vector3 b1 = new Vector3( xHalf, yBase, u0);
            Vector3 b2 = new Vector3( xHalf, yBase, u1);
            Vector3 b3 = new Vector3(-xHalf, yBase, u1);

            Vector3 t0 = new Vector3(-xHalf, yTop0, u0);
            Vector3 t1 = new Vector3( xHalf, yTop0, u0);
            Vector3 t2 = new Vector3( xHalf, yTop1, u1);
            Vector3 t3 = new Vector3(-xHalf, yTop1, u1);

            Vector3 topN = Vector3.Cross(t3 - t0, t1 - t0);
            if (topN.y < 0f) topN = -topN;
            if (topN.sqrMagnitude < 1e-6f) topN = Vector3.up;

            EmitQuadOutward(dst, b0, b1, b2, b3, Vector3.down, matId);
            EmitQuadOutward(dst, t0, t3, t2, t1, topN.normalized, matId);
            EmitQuadOutward(dst, b0, b3, t3, t0, Vector3.left, matId);
            EmitQuadOutward(dst, b2, b1, t1, t2, Vector3.right, matId);
            EmitQuadOutward(dst, b0, t0, t1, b1, Vector3.back, matId);
            EmitQuadOutward(dst, b2, t2, t3, b3, Vector3.forward, matId);
        }

        private void BuildWattleGableTriangles(float halfSpanM, float effRise, float yOff, bool daubed, List<FacetedVoxelTriangle> dst)
        {
            dst.Clear();
            byte coreMat = daubed ? MaterialIdCatalog.LimeWashPlaster : MaterialIdCatalog.WattleDaubPanelBlock;
            float coreThick = daubed ? 0.088f : 0.052f;

            EmitBeveledTrapezoidPrism(dst, coreThick, effRise * 0.5f, -halfSpanM, halfSpanM, 0f, 0f, coreMat, 0, yOffset: yOff + effRise * 0.5f);

            if (!daubed)
            {
                // Ham dal orgu yatay hasir seritleri
                for (int r = 0; r < 5; r++)
                {
                    float y0 = r * (effRise / 5.2f) + 0.05f;
                    float y1 = Mathf.Min(effRise - 0.08f, y0 + 0.08f);
                    if (!GableRoofClosureMath.ComputeBeveledCourseTrapezoid(halfSpanM, effRise, y0, y1, 0.03f, out float hw0, out float hw1))
                        continue;
                    EmitBeveledTrapezoidPrism(dst, 0.068f, (y1 - y0) * 0.5f, -hw0, hw0, -hw1, hw1, MaterialIdCatalog.OakWood, 0, yOffset: yOff + (y0 + y1) * 0.5f);
                }
            }
            else
            {
                // Kil/Kirec siva etrafinda ahsap pervaz cercevesi
                EmitBeveledTrapezoidPrism(dst, 0.098f, 0.05f, -halfSpanM, halfSpanM, -halfSpanM + 0.05f, halfSpanM - 0.05f, MaterialIdCatalog.OakWood, 0, yOffset: yOff + 0.05f);
            }
        }

        private int AddWattleGablePanelInternal(in GableTriangleFrame gable, Material? sharedVoxelMat)
        {
            float effRise = gable.RidgeRiseM + 0.24f;
            Vector3 centerPos = gable.BaseCenter + Vector3.up * (effRise * 0.45f);
            Quaternion qGable = Quaternion.LookRotation(gable.UDir, Vector3.up);
            float yOff = -(effRise * 0.45f);

            BuildWattleGableTriangles(gable.HalfSpanM, effRise, yOff, daubed: false, _meshScratch);
            int idx = AddCustomMeshPieceInternal(
                RigidTimberPieceKind.Log,
                TimberWoodSpecies.Pine,
                centerPos,
                qGable,
                new Vector3(0.08f, effRise * 0.5f, gable.HalfSpanM),
                gable.IslandId > 0 ? gable.IslandId : _nextIslandId++,
                MaterialIdCatalog.WattleDaubPanelBlock,
                gableRole: 3,
                wattleState: 1,
                sharedVoxelMat,
                _meshScratch);
            _pieces[idx].MassKg = 32f;
            _pieces[idx].InvMass = 1f / 32f;

            if (gable.FrontCornerPostIdx >= 0) AddBondInternal(gable.FrontCornerPostIdx, idx, TimberJoineryKind.Pegged, 0.20f, ToSysVec3(gable.BaseCenter));
            if (gable.BackCornerPostIdx >= 0) AddBondInternal(gable.BackCornerPostIdx, idx, TimberJoineryKind.Pegged, 0.20f, ToSysVec3(gable.BaseCenter));
            return idx;
        }

        public bool HasWattleGablePendingDaubNear(Vector3 pos, float maxDist)
        {
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_gablePieceRole[i] != 3 || _gableWattleState[i] != 1) continue;
                if (Vector3.Distance(ToUnityVec3(_pieces[i].Position), pos) <= maxDist)
                    return true;
            }
            return false;
        }


        public bool TryApplyClayDaubToGableNear(
            Vector3 playerPos,
            float maxDist,
            Material? sharedVoxelMat,
            out string feedback)
        {
            feedback = string.Empty;
            int bestIdx = -1;
            float bestD = maxDist;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_gablePieceRole[i] != 3 || _gableWattleState[i] != 1) continue;
                float d = Vector3.Distance(ToUnityVec3(_pieces[i].Position), playerPos);
                if (d <= bestD)
                {
                    bestD = d;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0) return false;

            float halfSpan = Mathf.Max(0.8f, _pieceHalfExtents[bestIdx].z);
            float effRise = Mathf.Max(0.8f, _pieceHalfExtents[bestIdx].y * 2f);
            float yOff = -(effRise * 0.45f);
            BuildWattleGableTriangles(halfSpan, effRise, yOff, daubed: true, _meshScratch);

            _pieceCustomLocalTris[bestIdx] = CopyTrianglesToArray(_meshScratch);
            _pieceGeometryShapeKind[bestIdx] = 2;
            _gableWattleState[bestIdx] = 2;
            _pieceMaterialIds[bestIdx] = MaterialIdCatalog.LimeWashPlaster;
            _pieceHalfExtents[bestIdx].x = 0.095f;
            _pieces[bestIdx].HalfExtents = ToSysVec3(_pieceHalfExtents[bestIdx]);
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;

            if (_pieceVisuals[bestIdx] != null)
            {
                var mf = _pieceVisuals[bestIdx]!.GetComponent<MeshFilter>();
                if (mf != null)
                {
                    mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"TimberWattleDaubed_{_pieces[bestIdx].PieceId}");
                }
                if (sharedVoxelMat != null)
                {
                    var mr = _pieceVisuals[bestIdx]!.GetComponent<MeshRenderer>();
                    if (mr != null) mr.sharedMaterial = sharedVoxelMat;
                }
            }
            else
            {
                MarkBakedPieceMutatedInPlace(bestIdx);
            }

            feedback = "🧱 Üçgen Dal Örgü Kalkan KİL & KİREÇ HARCI ile sıvandı! Rüzgar ve yağmur sızdırmazlığı %100.";
            return true;
        }

        /// <summary>
        /// Faz M2: Gercek 3B Oyuklu Kutuk/Direk Geometrisi (0 yeni doku VRAM, 0 B GC):
        /// - GrooveSectorMask: Oyulmus sekizgen yuzeyde 10cm derin U-kanal (ic yanaklar ve taban WoodPlank yontulmus odun rengi!),
        /// - SideMortise: Kesintisiz ana direkte kat kirisi yan omuz/zivana cepleri,
        /// - EndSaddleNotchMask: Yatay kutuk uclarinda 3B yarim ay Eyer Kertigi oyuklari,
        /// - TenonEndMask: Iki ucta oluk icine giren inceltilmis zivana dilleri,
        /// - ChinkedSeamMask: Ust/alt derz boyunca acik kil/kirec harc seridi.
        /// </summary>
        private static void EmitCarvedLogPrism(
            List<FacetedVoxelTriangle> dst,
            float radius,
            float yMin,
            float yMax,
            byte matId,
            in PieceCarpentryProfile carp)
        {
            const int sides = 8;
            byte heartwoodMat = MaterialIdCatalog.WoodPlank;
            float grooveDepth = Mathf.Min(0.11f, radius * 0.42f);
            float innerR = Mathf.Max(0.06f, radius - grooveDepth);

            const float halfStep = Mathf.PI / sides;
            for (int i = 0; i < sides; i++)
            {
                // Duz yuzey merkezleri tam 0° (+X), 45°, 90° (+Z), 135°, 180° (-X), 225°, 270° (-Z), 315° hizasina oturur!
                float aMid = (i / (float)sides) * Mathf.PI * 2f;
                float a0 = aMid - halfStep;
                float a1 = aMid + halfStep;
                Vector3 nOut = new Vector3(Mathf.Cos(aMid), 0f, Mathf.Sin(aMid));
                Vector2 dir0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                Vector2 dir1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));

                Vector3 b0 = new Vector3(dir0.x * radius, yMin, dir0.y * radius);
                Vector3 b1 = new Vector3(dir1.x * radius, yMin, dir1.y * radius);
                Vector3 t0 = new Vector3(dir0.x * radius, yMax, dir0.y * radius);
                Vector3 t1 = new Vector3(dir1.x * radius, yMax, dir1.y * radius);

                bool hasGroove = (carp.GrooveSectorMask & (1 << i)) != 0;
                if (hasGroove)
                {
                    // Yuzeyi Sol Dudak (0..0.22) + 3B Girintili U-Oluk (0.22..0.78) + Sag Dudak (0.78..1.0) olarak bol!
                    Vector2 pL = Vector2.Lerp(dir0, dir1, 0.22f) * radius;
                    Vector2 pR = Vector2.Lerp(dir0, dir1, 0.78f) * radius;
                    Vector2 iL = Vector2.Lerp(dir0, dir1, 0.25f) * innerR;
                    Vector2 iR = Vector2.Lerp(dir0, dir1, 0.75f) * innerR;
                    Vector3 nSide = new Vector3(-(dir1.y - dir0.y), 0f, dir1.x - dir0.x).normalized;

                    // Sol ve sag kabuk dudaklari
                    EmitQuad(dst, b0, t0, new Vector3(pL.x, yMax, pL.y), new Vector3(pL.x, yMin, pL.y), nOut, matId);
                    EmitQuad(dst, new Vector3(pR.x, yMin, pR.y), new Vector3(pR.x, yMax, pR.y), t1, b1, nOut, matId);

                    // Oluk ic sol yanak, ic taban ve ic sag yanak (acik sari yontulmus ic odun rengi!)
                    EmitQuad(dst, new Vector3(pL.x, yMin, pL.y), new Vector3(pL.x, yMax, pL.y), new Vector3(iL.x, yMax, iL.y), new Vector3(iL.x, yMin, iL.y), nSide, heartwoodMat);
                    EmitQuad(dst, new Vector3(iL.x, yMin, iL.y), new Vector3(iL.x, yMax, iL.y), new Vector3(iR.x, yMax, iR.y), new Vector3(iR.x, yMin, iR.y), nOut, heartwoodMat);
                    EmitQuad(dst, new Vector3(iR.x, yMin, iR.y), new Vector3(iR.x, yMax, iR.y), new Vector3(pR.x, yMax, pR.y), new Vector3(pR.x, yMin, pR.y), -nSide, heartwoodMat);

                    // Ayni yuzde ek olarak Yan Kiris Zivanasi (SideMortise) da acildiysa tasiyici omuz rafini goster!
                    for (int m = 0; m < carp.SideMortiseCount; m++)
                    {
                        if (carp.GetMortiseSector(m) != i) continue;
                        float my = Mathf.Clamp(carp.GetMortiseLocalY(m), yMin + 0.30f, yMax - 0.30f);
                        Vector2 sh0 = dir0 * (radius + 0.045f), sh1 = dir1 * (radius + 0.045f);
                        EmitQuad(dst, new Vector3(iL.x, my - 0.22f, iL.y), new Vector3(sh0.x, my - 0.22f, sh0.y), new Vector3(sh1.x, my - 0.22f, sh1.y), new Vector3(iR.x, my - 0.22f, iR.y), Vector3.up, MaterialIdCatalog.TreatedTimberBeam);
                        EmitQuad(dst, new Vector3(sh0.x, my - 0.30f, sh0.y), new Vector3(sh0.x, my - 0.22f, sh0.y), new Vector3(sh1.x, my - 0.22f, sh1.y), new Vector3(sh1.x, my - 0.30f, sh1.y), nOut, MaterialIdCatalog.TreatedTimberBeam);
                    }

                    // Kapaklar
                    EmitTri(dst, new Vector3(0f, yMax, 0f), new Vector3(pL.x, yMax, pL.y), t0, Vector3.up, heartwoodMat);
                    EmitTri(dst, new Vector3(0f, yMax, 0f), new Vector3(iR.x, yMax, iR.y), new Vector3(iL.x, yMax, iL.y), Vector3.up, heartwoodMat);
                    EmitTri(dst, new Vector3(0f, yMax, 0f), t1, new Vector3(pR.x, yMax, pR.y), Vector3.up, heartwoodMat);
                    EmitTri(dst, new Vector3(0f, yMin, 0f), b0, new Vector3(pL.x, yMin, pL.y), Vector3.down, heartwoodMat);
                    EmitTri(dst, new Vector3(0f, yMin, 0f), new Vector3(iL.x, yMin, iL.y), new Vector3(iR.x, yMin, iR.y), Vector3.down, heartwoodMat);
                    EmitTri(dst, new Vector3(0f, yMin, 0f), new Vector3(pR.x, yMin, pR.y), b1, Vector3.down, heartwoodMat);
                }
                else
                {
                    // Bu dilimde Yan Kiris Zivanasi (SideMortise) veya Uctaki Eyer Kertigi (EndSaddleNotch) var mi?
                    bool emittedMortise = false;
                    for (int m = 0; m < carp.SideMortiseCount; m++)
                    {
                        if (carp.GetMortiseSector(m) != i) continue;
                        float my = Mathf.Clamp(carp.GetMortiseLocalY(m), yMin + 0.30f, yMax - 0.30f);
                        float mBot = my - 0.20f;
                        float mTop = my + 0.20f;

                        // Alt kabuk + ust kabuk + ortada 3B oyulmus zivana cebi + tasiyici omuz cikintisi!
                        EmitQuad(dst, b0, new Vector3(b0.x, mBot, b0.z), new Vector3(b1.x, mBot, b1.z), b1, nOut, matId);
                        EmitQuad(dst, new Vector3(b0.x, mTop, b0.z), t0, t1, new Vector3(b1.x, mTop, b1.z), nOut, matId);

                        Vector2 mi0 = dir0 * innerR;
                        Vector2 mi1 = dir1 * innerR;
                        EmitQuad(dst, new Vector3(mi0.x, mBot, mi0.y), new Vector3(mi0.x, mTop, mi0.y), new Vector3(mi1.x, mTop, mi1.y), new Vector3(mi1.x, mBot, mi1.y), nOut, heartwoodMat);
                        EmitQuad(dst, new Vector3(b0.x, mBot, b0.z), new Vector3(mi0.x, mBot, mi0.y), new Vector3(mi1.x, mBot, mi1.y), new Vector3(b1.x, mBot, b1.z), Vector3.up, heartwoodMat);
                        EmitQuad(dst, new Vector3(mi0.x, mTop, mi0.y), new Vector3(b0.x, mTop, b0.z), new Vector3(b1.x, mTop, b1.z), new Vector3(mi1.x, mTop, mi1.y), Vector3.down, heartwoodMat);
                        emittedMortise = true;
                        break;
                    }

                    if (!emittedMortise)
                    {
                        // Mod A Eyer Kertigi (Saddle Notch): Yatay kutukte ust yuzeye denk gelen dilimlerde (-X / +X yonu) uc oyugu
                        bool isUpperSaddleFace = (carp.EndSaddleNotchMask != 0) && (i == 3 || i == 4 || i == 0 || i == 7);
                        if (isUpperSaddleFace && (yMax - yMin) >= 1.6f)
                        {
                            float curY0 = yMin;
                            if ((carp.EndSaddleNotchMask & 1) != 0)
                            {
                                float n0 = yMin + 0.14f, n1 = yMin + 0.54f;
                                EmitQuad(dst, new Vector3(b0.x, curY0, b0.z), new Vector3(b0.x, n0, b0.z), new Vector3(b1.x, n0, b1.z), new Vector3(b1.x, curY0, b1.z), nOut, matId);
                                Vector2 si0 = dir0 * (radius * 0.55f), si1 = dir1 * (radius * 0.55f);
                                EmitQuad(dst, new Vector3(si0.x, n0, si0.y), new Vector3(si0.x, n1, si0.y), new Vector3(si1.x, n1, si1.y), new Vector3(si1.x, n0, si1.y), nOut, heartwoodMat);
                                EmitQuad(dst, new Vector3(b0.x, n0, b0.z), new Vector3(si0.x, n0, si0.y), new Vector3(si1.x, n0, si1.y), new Vector3(b1.x, n0, b1.z), Vector3.up, heartwoodMat);
                                EmitQuad(dst, new Vector3(si0.x, n1, si0.y), new Vector3(b0.x, n1, b0.z), new Vector3(b1.x, n1, b1.z), new Vector3(si1.x, n1, si1.y), Vector3.down, heartwoodMat);
                                curY0 = n1;
                            }
                            float endY = ((carp.EndSaddleNotchMask & 2) != 0) ? (yMax - 0.54f) : yMax;
                            EmitQuad(dst, new Vector3(b0.x, curY0, b0.z), new Vector3(b0.x, endY, b0.z), new Vector3(b1.x, endY, b1.z), new Vector3(b1.x, curY0, b1.z), nOut, matId);
                            if ((carp.EndSaddleNotchMask & 2) != 0)
                            {
                                float n0 = yMax - 0.54f, n1 = yMax - 0.14f;
                                Vector2 si0 = dir0 * (radius * 0.55f), si1 = dir1 * (radius * 0.55f);
                                EmitQuad(dst, new Vector3(si0.x, n0, si0.y), new Vector3(si0.x, n1, si0.y), new Vector3(si1.x, n1, si1.y), new Vector3(si1.x, n0, si1.y), nOut, heartwoodMat);
                                EmitQuad(dst, new Vector3(b0.x, n0, b0.z), new Vector3(si0.x, n0, si0.y), new Vector3(si1.x, n0, si1.y), new Vector3(b1.x, n0, b1.z), Vector3.up, heartwoodMat);
                                EmitQuad(dst, new Vector3(si0.x, n1, si0.y), new Vector3(b0.x, n1, b0.z), new Vector3(b1.x, n1, b1.z), new Vector3(si1.x, n1, si1.y), Vector3.down, heartwoodMat);
                                EmitQuad(dst, new Vector3(b0.x, n1, b0.z), t0, t1, new Vector3(b1.x, n1, b1.z), nOut, matId);
                            }
                        }
                        else
                        {
                            EmitQuad(dst, b0, t0, t1, b1, nOut, matId);
                        }
                    }

                    EmitTri(dst, new Vector3(0f, yMax, 0f), t1, t0, Vector3.up, heartwoodMat);
                    EmitTri(dst, new Vector3(0f, yMin, 0f), b0, b1, Vector3.down, heartwoodMat);
                }
            }

            // Direk Tepesi 3B Kiriş Beşiği Kulakçıkları (TopSaddle — 0 yeni doku VRAM!)
            if (carp.TopSaddleAxisMask != 0 && (yMax - yMin) >= 1.2f)
            {
                for (int ax = 0; ax < 4; ax++)
                {
                    if ((carp.TopSaddleAxisMask & (1 << ax)) == 0) continue;
                    float axisAngle = (ax / 8f) * Mathf.PI * 2f;
                    float perpAngle = axisAngle + Mathf.PI * 0.5f;
                    Vector3 perp = new Vector3(Mathf.Cos(perpAngle), 0f, Mathf.Sin(perpAngle));
                    Vector3 along = new Vector3(Mathf.Cos(axisAngle), 0f, Mathf.Sin(axisAngle));
                    float earOffset = radius * 0.72f;
                    float earHalfW = radius * 0.24f;
                    float earHalfL = radius * 0.72f;
                    float earBot = yMax - 0.04f;
                    float earTop = yMax + 0.14f;
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        Vector3 ec = perp * (sgn * earOffset);
                        EmitBox(dst,
                            new Vector3(ec.x - Mathf.Max(Mathf.Abs(along.x * earHalfL), Mathf.Abs(perp.x * earHalfW)), earBot, ec.z - Mathf.Max(Mathf.Abs(along.z * earHalfL), Mathf.Abs(perp.z * earHalfW))),
                            new Vector3(ec.x + Mathf.Max(Mathf.Abs(along.x * earHalfL), Mathf.Abs(perp.x * earHalfW)), earTop, ec.z + Mathf.Max(Mathf.Abs(along.z * earHalfL), Mathf.Abs(perp.z * earHalfW))),
                            heartwoodMat);
                    }
                    break;
                }
            }

            // Sifir ic ice gecmeli uctaki inceltilmis Zivana Dilleri (Tenon — yalnizca bu dil oluk icine girer!)
            if ((carp.TenonEndMask & 1) != 0)
            {
                EmitBox(dst, new Vector3(-0.07f, yMin - 0.085f, -0.07f), new Vector3(0.07f, yMin, 0.07f), heartwoodMat);
            }
            if ((carp.TenonEndMask & 2) != 0)
            {
                EmitBox(dst, new Vector3(-0.07f, yMax, -0.07f), new Vector3(0.07f, yMax + 0.085f, 0.07f), heartwoodMat);
            }

            // Gercek 3B Chinking (Kil/Kirec Derz Yalitimi Seridi)
            if (carp.ChinkedSeamMask != 0)
            {
                float seamOff = radius * 0.86f;
                EmitBox(dst, new Vector3(-seamOff - 0.04f, yMin + 0.02f, -0.09f), new Vector3(-seamOff + 0.04f, yMax - 0.02f, 0.09f), MaterialIdCatalog.Clay);
                EmitBox(dst, new Vector3(seamOff - 0.04f, yMin + 0.02f, -0.09f), new Vector3(seamOff + 0.04f, yMax - 0.02f, 0.09f), MaterialIdCatalog.Clay);
            }
        }

        /// <summary>
        /// Faz M1: Voksel raycast'inin goremedigi tum RigidTimber parcalarini (Post, Log, Beam, Plank, Rafter) OBB uzerinden milimetrik yakalar!
        /// </summary>
        public bool TryRaycastAnyPiece(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            out int pieceIdx,
            out Vector3 hitWorldPoint,
            out Vector3 hitWorldNormal,
            out float hitDist)
        {
            pieceIdx = -1;
            hitWorldPoint = Vector3.zero;
            hitWorldNormal = Vector3.up;
            hitDist = maxDist;
            if (_pieceCount == 0 || rayDir.sqrMagnitude < 1e-6f) return false;

            Vector3 dirNorm = rayDir.normalized;
            if (SpatialIndex.IndexedPieceCount > 0)
            {
                int candCount = SpatialIndex.QueryRayXZ(
                    ToSysVec3(rayOrigin),
                    ToSysVec3(dirNorm),
                    maxDist,
                    padM: 0.25f,
                    _spatialQueryIndicesScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter);

                for (int q = 0; q < candCount; q++)
                {
                    int i = _spatialQueryIndicesScratch[q];
                    if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;
                    if (TryRaycastPieceObbDetailed(i, rayOrigin, dirNorm, hitDist, out float d, out Vector3 wPt, out Vector3 wNorm))
                    {
                        hitDist = d;
                        pieceIdx = i;
                        hitWorldPoint = wPt;
                        hitWorldNormal = wNorm;
                    }
                }
                return pieceIdx >= 0;
            }

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                if (TryRaycastPieceObbDetailed(i, rayOrigin, dirNorm, hitDist, out float d, out Vector3 wPt, out Vector3 wNorm))
                {
                    hitDist = d;
                    pieceIdx = i;
                    hitWorldPoint = wPt;
                    hitWorldNormal = wNorm;
                }
            }
            return pieceIdx >= 0;
        }

        /// <summary>
        /// Alan D (D.2 Q2/Q3/Q4): Ince 0.24m catı parapetleri dahil StaticAnchored yapi parcalarina karsi
        /// SpatialIndex.QueryRayXZ + surekli 3B OBB isin kesisimi ile 0 B GC siper acikligi (0.06..1.00) hesaplar.
        /// Sonuc 0.15s, 0.25m yer degisimi, 10 deg yon degisimi, durus degisimi ve StructureDirtyGeneration cache'lidir.
        /// </summary>
        public float EvaluateUpwindParapetExposure5Ray(
            Vector3 playerFootPos,
            float probeYOffsetM,
            System.Numerics.Vector2 windDirNormalizedXZ,
            float nowTimeSeconds)
        {
            if (SpatialIndex.IndexedPieceCount <= 0 || windDirNormalizedXZ.LengthSquared() < 1e-4f)
            {
                return 1.0f;
            }

            System.Numerics.Vector2 wDirN = System.Numerics.Vector2.Normalize(windDirNormalizedXZ);
            Vector2 uWindDir = new Vector2(wDirN.X, wDirN.Y);
            float cosDelta = (_lastWindObbWindDirXZ.x * uWindDir.x) + (_lastWindObbWindDirXZ.y * uWindDir.y);
            int curGen = StructureDirtyGeneration;
            if (nowTimeSeconds - _lastWindObbTime < DynamicWindFieldSystem.WindParapetCacheDurationSec &&
                (playerFootPos - _lastWindObbPos).sqrMagnitude < DynamicWindFieldSystem.WindParapetCacheMoveSqM &&
                curGen == _lastWindObbStructGen &&
                Mathf.Abs(probeYOffsetM - _lastWindObbProbeYOffset) < 0.02f &&
                cosDelta >= DynamicWindFieldSystem.WindParapetCacheMinCosAngle)
            {
                return _lastWindObbExposure01;
            }

            Vector3 rayOrigin = new Vector3(playerFootPos.x, playerFootPos.y + probeYOffsetM, playerFootPos.z);
            SysVec3 sOrigin = new SysVec3(rayOrigin.x, rayOrigin.y, rayOrigin.z);
            SysVec3 sUpwind = new SysVec3(-wDirN.X, 0f, -wDirN.Y);
            // 16m * sin(18 deg) = 4.94m -> 5.5m pad tek QueryRayXZ cagrisinda tum 5-isin yelpazesini kapsar (128 tavan, 0 B GC)
            int candCount = SpatialIndex.QueryRayXZ(
                sOrigin,
                sUpwind,
                DynamicWindFieldSystem.WindRayMaxDistanceM,
                padM: 5.5f,
                _windObbQueryScratch,
                _spatialVisitStampScratch,
                ref _spatialVisitStampCounter);

            float exposure = 1.0f;
            if (candCount > 0)
            {
                Span<SysVec3> rayDirs = stackalloc SysVec3[5];
                DynamicWindFieldSystem.BuildUpwind5RayDirections(wDirN, rayDirs);
                Span<bool> rayBlocked = stackalloc bool[5];
                for (int r = 0; r < 5; r++)
                {
                    Vector3 uDir = new Vector3(rayDirs[r].X, rayDirs[r].Y, rayDirs[r].Z);
                    bool hit = false;
                    for (int q = 0; q < candCount; q++)
                    {
                        int pIdx = _windObbQueryScratch[q];
                        if ((uint)pIdx >= (uint)_pieceCount || _pieceRemoved[pIdx] != 0) continue;
                        if (_pieces[pIdx].State != RigidTimberState.StaticAnchored) continue;
                        if (TryRaycastPieceObbDetailed(
                                pIdx,
                                rayOrigin,
                                uDir,
                                DynamicWindFieldSystem.WindRayMaxDistanceM,
                                out _,
                                out _,
                                out _,
                                inflatePadding: 0.0f))
                        {
                            hit = true;
                            break;
                        }
                    }
                    rayBlocked[r] = hit;
                }
                exposure = DynamicWindFieldSystem.ComputeUpwind5RayExposureFromRayHits(rayBlocked);
            }

            _lastWindObbTime = nowTimeSeconds;
            _lastWindObbPos = playerFootPos;
            _lastWindObbWindDirXZ = uWindDir;
            _lastWindObbStructGen = curGen;
            _lastWindObbProbeYOffset = probeYOffsetM;
            _lastWindObbExposure01 = exposure;
            return exposure;
        }

        /// <summary>
        /// [F2:606] Ruzgar testi parkuru: 0.90m alcak parapet (0.24m kalin), 1.20m tam parapet,
        /// kapali kabin ve yuksek 13 m/s sakin gokdelen platformu olusturur (StaticAnchored + SpatialIndex).
        /// </summary>
        public int SpawnWindParapetTestParkour(Vector3 origin, Vector3 fwd, Vector3 right, Material? sharedVoxelMat)
        {
            int islandId = _nextIslandId++;
            Vector3 fXZ = new Vector3(fwd.x, 0f, fwd.z);
            if (fXZ.sqrMagnitude < 1e-4f) fXZ = Vector3.forward;
            fXZ.Normalize();
            Vector3 rXZ = new Vector3(right.x, 0f, right.z);
            if (rXZ.sqrMagnitude < 1e-4f) rXZ = Vector3.right;
            rXZ.Normalize();
            Quaternion qBasis = Quaternion.LookRotation(fXZ, Vector3.up);
            SysQuat sRot = new SysQuat(qBasis.x, qBasis.y, qBasis.z, qBasis.w);
            int spawned = 0;

            int AddAnchoredBox(Vector3 fullSize, Vector3 center, RigidTimberPieceKind kind, byte matId)
            {
                int idx = AddBoxPieceInternal(
                    kind, TimberWoodSpecies.Oak, fullSize, ToSysVec3(center), sRot, islandId, matId, sharedVoxelMat);
                _pieces[idx].State = RigidTimberState.StaticAnchored;
                _pieces[idx].InvMass = 0f;
                UpsertPieceInSpatialIndex(idx);
                spawned++;
                return idx;
            }

            // 1) 0.90m alcak parapet (0.24m kalin, 3.6m genis) — sol (-3.2m)
            Vector3 lowCenter = origin - rXZ * 3.2f + Vector3.up * 0.45f;
            AddAnchoredBox(new Vector3(3.6f, 0.90f, 0.24f), lowCenter, RigidTimberPieceKind.Log, MaterialIdCatalog.Stone);

            // 2) 1.20m tam parapet (0.24m kalin, 3.6m genis) — sag (+1.2m)
            Vector3 fullCenter = origin + rXZ * 1.2f + Vector3.up * 0.60f;
            AddAnchoredBox(new Vector3(3.6f, 1.20f, 0.24f), fullCenter, RigidTimberPieceKind.Log, MaterialIdCatalog.Stone);

            // 3) Kapali kabin (4 duvarli + yalitimli chink + 1.0x2.04m yuruyus kapisi + cati) — arka-sag (+6.0m)
            // EvaluateRealCabinEnclosure: enclosedDirs == 4, realRoof == true ve chinkRatio >= 0.75 -> LastThermalBlocksWind == true!
            Vector3 cabBase = origin + rXZ * 6.0f + fXZ * 1.5f;
            int AddCabinLog(Vector3 fullSize, Vector3 center)
            {
                int idx = AddAnchoredBox(fullSize, center, RigidTimberPieceKind.Log, MaterialIdCatalog.OakWood);
                _carpentryProfiles[idx].ChinkedSeamMask = 0xFF;
                return idx;
            }
            for (int course = 0; course < 4; course++)
            {
                float cy = 0.325f + course * 0.65f;
                AddCabinLog(new Vector3(3.0f, 0.65f, 0.24f), cabBase + fXZ * 1.38f + Vector3.up * cy);  // +fXZ tam duvar (ruzgar karsi)
                AddCabinLog(new Vector3(0.24f, 0.65f, 2.6f), cabBase - rXZ * 1.38f + Vector3.up * cy);  // -rXZ tam duvar
                AddCabinLog(new Vector3(0.24f, 0.65f, 2.6f), cabBase + rXZ * 1.38f + Vector3.up * cy);  // +rXZ tam duvar
            }
            // -fXZ kapi cephesi: 2 yan sove + ust lento (ortada 1.0m x 2.04m yuruyerek giris acikligi!)
            AddCabinLog(new Vector3(1.0f, 2.04f, 0.24f), cabBase - fXZ * 1.38f - rXZ * 1.0f + Vector3.up * 1.02f);
            AddCabinLog(new Vector3(1.0f, 2.04f, 0.24f), cabBase - fXZ * 1.38f + rXZ * 1.0f + Vector3.up * 1.02f);
            AddCabinLog(new Vector3(3.0f, 0.56f, 0.24f), cabBase - fXZ * 1.38f + Vector3.up * 2.32f);
            AddAnchoredBox(new Vector3(3.2f, 0.24f, 3.2f), cabBase + Vector3.up * 2.62f, RigidTimberPieceKind.Plank, MaterialIdCatalog.OakWood);

            // 4) Yuksek 13 m/s sakin gokdelen platformu (4x4m, +12m yuksek) — arka-sol (-3.2m, +6.0m)
            Vector3 towerBase = origin - rXZ * 3.2f + fXZ * 6.0f;
            AddAnchoredBox(new Vector3(4.0f, 0.28f, 4.0f), towerBase + Vector3.up * 12.0f, RigidTimberPieceKind.Plank, MaterialIdCatalog.Stone);
            MarkStructureDirty();
            return spawned;
        }

        /// <summary>
        /// [F2:605] Alan B (B.8): Tugla duvari, cift-ayakli kemer (ArchSpringing=64) ve betonarme konsol/kiris test laboratuvari.
        /// </summary>
        public int SpawnCollapseMasonryAndConcreteLab(Vector3 origin, Vector3 fwd, Vector3 right, Material? sharedVoxelMat)
        {
            Vector3 fXZ = new Vector3(fwd.x, 0f, fwd.z);
            if (fXZ.sqrMagnitude < 1e-4f) fXZ = Vector3.forward;
            fXZ.Normalize();
            Vector3 rXZ = new Vector3(right.x, 0f, right.z);
            if (rXZ.sqrMagnitude < 1e-4f) rXZ = Vector3.right;
            rXZ.Normalize();
            Quaternion qBasis = Quaternion.LookRotation(fXZ, Vector3.up);
            SysQuat sRot = new SysQuat(qBasis.x, qBasis.y, qBasis.z, qBasis.w);
            int spawned = 0;

            int AddLabPiece(int isl, Vector3 size, Vector3 center, RigidTimberPieceKind kind, byte matId, StructuralElementRole role, bool grounded, MortarType mortar, float cure01, ConcreteMixKind mix = ConcreteMixKind.None, byte metaFlags = 0)
            {
                int idx = AddBoxPieceInternal(kind, TimberWoodSpecies.Oak, size, ToSysVec3(center), sRot, isl, matId, sharedVoxelMat);
                _pieces[idx].State = RigidTimberState.StaticAnchored;
                _pieces[idx].InvMass = 0f;
                if (grounded) _pieces[idx].Flags |= 2;
                else _pieces[idx].Flags &= unchecked((byte)~2);
                _pieceRole[idx] = (byte)role;
                _pieceMortarType[idx] = (byte)mortar;
                _pieceCureRatio01[idx] = cure01;
                _pieceConcreteMixKind[idx] = (byte)mix;
                _pieceStructuralMetaFlags[idx] = metaFlags;
                UpsertPieceInSpatialIndex(idx);
                spawned++;
                return idx;
            }

            void BondPair(int a, int b, TimberJoineryKind joinery)
            {
                Vector3 pa = ToUnityVec3(_pieces[a].Position);
                Vector3 pb = ToUnityVec3(_pieces[b].Position);
                Vector3 mid = joinery == TimberJoineryKind.ConcreteMonolithicPour
                    ? new Vector3(pa.x, (pa.y + pb.y) * 0.5f, pa.z)
                    : (pa + pb) * 0.5f;
                EnsureBondCapacity(_bondCount + 1);
                int bi = _bondCount++;
                _bonds[bi] = new CornerBond4Interface
                {
                    BondId = (uint)_bondCount,
                    PieceA = _pieces[a].PieceId,
                    PieceB = _pieces[b].PieceId,
                    Joinery = joinery,
                    LoadRole = StructuralBondLoadRole.LoadBearingVerticalOrSeat,
                    IsActive = 1,
                    CornerBrokenMask = 0,
                    LocalA0 = ToSysVec3(Quaternion.Inverse(qBasis) * (mid - pa)),
                    LocalA1 = ToSysVec3(Quaternion.Inverse(qBasis) * (mid - pa)),
                    LocalA2 = ToSysVec3(Quaternion.Inverse(qBasis) * (mid - pa)),
                    LocalA3 = ToSysVec3(Quaternion.Inverse(qBasis) * (mid - pa)),
                    LocalB0 = ToSysVec3(Quaternion.Inverse(qBasis) * (mid - pb)),
                    LocalB1 = ToSysVec3(Quaternion.Inverse(qBasis) * (mid - pb)),
                    LocalB2 = ToSysVec3(Quaternion.Inverse(qBasis) * (mid - pb)),
                    LocalB3 = ToSysVec3(Quaternion.Inverse(qBasis) * (mid - pb))
                };
            }

            // 1) Sol (-4.2m): Sasirtmali (running-bond) tugla duvar (0.45 x 0.225 x 0.22m)
            int wallIsl = _nextIslandId++;
            Vector3 wallBase = origin - rXZ * 4.2f;
            int[,] bricks = new int[4, 4];
            for (int row = 0; row < 4; row++)
            {
                float xOffRow = (row & 1) == 1 ? 0.225f : 0f;
                for (int col = 0; col < 4; col++)
                {
                    Vector3 bp = wallBase + rXZ * ((col - 1.5f) * 0.45f + xOffRow) + Vector3.up * (0.1125f + row * 0.225f);
                    bricks[row, col] = AddLabPiece(wallIsl, new Vector3(0.45f, 0.225f, 0.22f), bp, RigidTimberPieceKind.MasonryBlock, MaterialIdCatalog.FiredClayBrick, StructuralElementRole.EnglishBondBrickWall, grounded: row == 0, MortarType.Lime, 1.0f);
                    if (row > 0)
                    {
                        BondPair(bricks[row - 1, col], bricks[row, col], TimberJoineryKind.MortarBonded);
                        if ((row & 1) == 1 && col + 1 < 4) BondPair(bricks[row - 1, col + 1], bricks[row, col], TimberJoineryKind.MortarBonded);
                        if ((row & 1) == 0 && col > 0) BondPair(bricks[row - 1, col - 1], bricks[row, col], TimberJoineryKind.MortarBonded);
                    }
                }
            }

            // 2) Orta (0.0m): Cift-ayakli tas kemer (ArchSpringing = 64!)
            int archIsl = _nextIslandId++;
            int spL = AddLabPiece(archIsl, new Vector3(0.50f, 1.60f, 0.50f), origin - rXZ * 1.15f + Vector3.up * 0.80f, RigidTimberPieceKind.MasonryBlock, MaterialIdCatalog.CutAshlarStone, StructuralElementRole.ArchSpringing, grounded: true, MortarType.Lime, 1.0f);
            int spR = AddLabPiece(archIsl, new Vector3(0.50f, 1.60f, 0.50f), origin + rXZ * 1.15f + Vector3.up * 0.80f, RigidTimberPieceKind.MasonryBlock, MaterialIdCatalog.CutAshlarStone, StructuralElementRole.ArchSpringing, grounded: true, MortarType.Lime, 1.0f);
            int vL = AddLabPiece(archIsl, new Vector3(0.55f, 0.40f, 0.45f), origin - rXZ * 0.65f + Vector3.up * 1.85f, RigidTimberPieceKind.ArchVoussoir, MaterialIdCatalog.CutAshlarStone, StructuralElementRole.ArchVoussoir, grounded: false, MortarType.Lime, 1.0f);
            int key = AddLabPiece(archIsl, new Vector3(0.45f, 0.45f, 0.45f), origin + Vector3.up * 2.05f, RigidTimberPieceKind.ArchKeystone, MaterialIdCatalog.CutAshlarStone, StructuralElementRole.ArchKeystone, grounded: false, MortarType.Lime, 1.0f);
            int vR = AddLabPiece(archIsl, new Vector3(0.55f, 0.40f, 0.45f), origin + rXZ * 0.65f + Vector3.up * 1.85f, RigidTimberPieceKind.ArchVoussoir, MaterialIdCatalog.CutAshlarStone, StructuralElementRole.ArchVoussoir, grounded: false, MortarType.Lime, 1.0f);
            BondPair(spL, vL, TimberJoineryKind.MortarBonded);
            BondPair(vL, key, TimberJoineryKind.MortarBonded);
            BondPair(key, vR, TimberJoineryKind.MortarBonded);
            BondPair(vR, spR, TimberJoineryKind.MortarBonded);

            // 3) Sag (+4.6m): Betonarme kolonlar + C25 tasarimsal konsol kiris (1.80m limit)
            int rcIsl = _nextIslandId++;
            Vector3 rcBase = origin + rXZ * 4.6f;
            int colL = AddLabPiece(rcIsl, new Vector3(0.35f, 2.40f, 0.35f), rcBase - rXZ * 1.40f + Vector3.up * 1.20f, RigidTimberPieceKind.ConcreteElement, MaterialIdCatalog.CuredReinforcedConcrete, StructuralElementRole.TimberRingBeam, grounded: true, MortarType.PortlandConcrete, 1.0f, ConcreteMixKind.StructuralC25);
            int colR = AddLabPiece(rcIsl, new Vector3(0.35f, 2.40f, 0.35f), rcBase + rXZ * 0.80f + Vector3.up * 1.20f, RigidTimberPieceKind.ConcreteElement, MaterialIdCatalog.CuredReinforcedConcrete, StructuralElementRole.TimberRingBeam, grounded: true, MortarType.PortlandConcrete, 1.0f, ConcreteMixKind.StructuralC25);
            int beam = AddLabPiece(rcIsl, new Vector3(4.00f, 0.42f, 0.35f), rcBase + rXZ * 0.40f + Vector3.up * 2.61f, RigidTimberPieceKind.ConcreteElement, MaterialIdCatalog.CuredReinforcedConcrete, StructuralElementRole.TimberRingBeam, grounded: false, MortarType.PortlandConcrete, 1.0f, ConcreteMixKind.StructuralC25, (byte)PieceStructuralMetaFlags.IsDesignedCantilever);
            BondPair(colL, beam, TimberJoineryKind.ConcreteMonolithicPour);
            BondPair(colR, beam, TimberJoineryKind.ConcreteMonolithicPour);

            MarkStructureDirty();
            return spawned;
        }

        internal bool TryRaycastPieceObbDetailed(
            int idx,
            Vector3 rayOrigin,
            Vector3 rayDirNorm,
            float maxDist,
            out float hitDist,
            out Vector3 hitWorldPoint,
            out Vector3 hitWorldNormal,
            float inflatePadding = 0.06f)
        {
            hitDist = maxDist;
            hitWorldPoint = Vector3.zero;
            hitWorldNormal = Vector3.up;

            Vector3 center = ToUnityVec3(_pieces[idx].Position);
            Quaternion rot = ToUnityQuat(_pieces[idx].Rotation);
            Quaternion invRot = Quaternion.Inverse(rot);
            Vector3 origL = invRot * (rayOrigin - center);
            Vector3 dirL = invRot * rayDirNorm;
            Vector3 half = _pieceHalfExtents[idx] + new Vector3(inflatePadding, inflatePadding, inflatePadding);

            float tMin = 0.04f;
            float tMax = maxDist;
            int hitAxis = 1;
            float hitSign = 1f;

            for (int axis = 0; axis < 3; axis++)
            {
                float o = origL[axis];
                float d = dirL[axis];
                float h = half[axis];
                if (Mathf.Abs(d) < 1e-6f)
                {
                    if (o < -h || o > h) return false;
                }
                else
                {
                    float invD = 1.0f / d;
                    float t1 = (-h - o) * invD;
                    float t2 = (h - o) * invD;
                    float s1 = -1f;
                    if (t1 > t2) { (t1, t2) = (t2, t1); s1 = 1f; }
                    if (t1 > tMin) { tMin = t1; hitAxis = axis; hitSign = s1; }
                    if (t2 < tMax) tMax = t2;
                    if (tMin > tMax) return false;
                }
            }

            hitDist = tMin;
            hitWorldPoint = rayOrigin + rayDirNorm * tMin;
            Vector3 localNormal = Vector3.zero;
            localNormal[hitAxis] = hitSign;
            hitWorldNormal = rot * localNormal;
            return true;
        }

        public enum AxeCarpentryToolMode : byte
        {
            TreeAndLooseChop = 0,     // Varsayilan: Yalnizca agac ve yerdeki serbest kutugu keser (ayaktaki yapi %100 korumali!)
            VerticalWallGroove = 1,   // Yalnizca dikey duvar olugu acar ([R] 45° yon cevirir, karsi direkle otomatik hizalar!)
            SideMortiseAndNotch = 2,  // Yalnizca yan kiris zivanasi (Post) veya eyer kertigi (Log) acar!
            StructuralTrimAndCut = 3, // Yalnizca yapi kesimi & cati ustu fazla direk ucu sifira sifir budama!
            TopBeamSaddle = 4         // Sutun tepesine kiriş / mahya oturan U-Besik oyugu (zivanasiz oturus!)
        }

        public struct AxeCarpentryPreviewState
        {
            public bool HasTarget;
            public int PieceIdx;
            public RigidTimberPieceKind PieceKind;
            public AxeCarpentryToolMode Mode;
            public byte Sector;
            public bool AlreadyCarved;
            public bool IsSafePostTopTrim;
            public Vector3 PieceCenter;
            public Quaternion PieceRot;
            public float PieceLengthM;
            public float PieceRadiusM;
            public Vector3 HitWorldPt;
            public Vector3 FaceDirWorld; // Secili oluk/zivana dis yonu (XZ birim vektoru)
            public int PairedPostIdx;    // Hizadaki karsi direk (-1 ise yok)
            public Vector3 PairedPostFacePt;
            public float PairedSpanM;
            public string HudText;
        }

        public int FindAlignedOppositePost(int postIdx, Vector3 postCenter, Vector3 dirWorldXZ, out float spanM)
        {
            spanM = 0f;
            Vector2 dir2 = new Vector2(dirWorldXZ.x, dirWorldXZ.z);
            if (dir2.sqrMagnitude < 1e-5f) return -1;
            dir2.Normalize();

            int bestJ = -1;
            float bestScore = -1f;
            for (int j = 0; j < _pieceCount; j++)
            {
                if (j == postIdx || _pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Post)
                    continue;
                Vector2 diff = new Vector2(_pieces[j].Position.X - postCenter.x, _pieces[j].Position.Z - postCenter.z);
                float dist = diff.magnitude;
                if (dist < 1.05f || dist > 14.5f) continue;
                Vector2 toJ = diff / dist;
                float dot = Vector2.Dot(dir2, toJ);
                if (dot < 0.85f) continue; // +-31 derece koni icindeki karsi direk

                // Arada baska bir dikili direk varsa atla
                bool blocked = false;
                for (int k = 0; k < _pieceCount; k++)
                {
                    if (k == postIdx || k == j || _pieceRemoved[k] != 0 || _pieces[k].State != RigidTimberState.StaticAnchored || _pieces[k].Kind != RigidTimberPieceKind.Post)
                        continue;
                    Vector2 kDiff = new Vector2(_pieces[k].Position.X - postCenter.x, _pieces[k].Position.Z - postCenter.z);
                    float projK = Vector2.Dot(kDiff, toJ);
                    if (projK > 0.35f && projK < dist - 0.35f)
                    {
                        float perpK = Vector2.Distance(toJ * projK, kDiff);
                        if (perpK <= 0.65f) { blocked = true; break; }
                    }
                }
                if (blocked) continue;

                float score = dot - dist * 0.015f;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestJ = j;
                    spanM = dist;
                }
            }
            return bestJ;
        }

        public bool TryEvaluateAxeCarpentryPreview(
            AxeCarpentryToolMode mode,
            int manualSectorOffset,
            bool pairBothPosts,
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out AxeCarpentryPreviewState state)
        {
            state = default;
            state.PairedPostIdx = -1;
            state.Mode = mode;

            if (!TryRaycastAnyPiece(rayOrigin, rayDir, maxDist, out int idx, out Vector3 hitPt, out _, out _))
                return false;

            _soilSampler.WorldChunks = worldChunks;
            ref readonly RigidStructurePiece p = ref _pieces[idx];
            ref readonly PieceCarpentryProfile carp = ref _carpentryProfiles[idx];
            Quaternion rot = ToUnityQuat(p.Rotation);
            Vector3 center = ToUnityVec3(p.Position);

            state.HasTarget = true;
            state.PieceIdx = idx;
            state.PieceKind = p.Kind;
            state.PieceCenter = center;
            state.PieceRot = rot;
            state.PieceLengthM = p.LengthM;
            state.PieceRadiusM = p.DiameterM * 0.5f;
            state.HitWorldPt = hitPt;

            // Kip 0: Agac, Serbest Kutuk & Yapisal Kiris/Direk Kesimi (tasiyici kesilince ust doseme/cati gercekten coker!)
            if (mode == AxeCarpentryToolMode.TreeAndLooseChop)
            {
                bool isBoxP = UniversalCollisionAndSupportSolver.IsBoxShape(in p);
                Vector3 splitAxis = isBoxP
                    ? (rot * (_pieceHalfExtents[idx].x >= _pieceHalfExtents[idx].z ? Vector3.right : Vector3.forward))
                    : (rot * Vector3.up);
                float fullLen = isBoxP ? (Mathf.Max(_pieceHalfExtents[idx].x, _pieceHalfExtents[idx].z) * 2f) : p.LengthM;
                float halfL = fullLen * 0.5f;
                float tAlong = Mathf.Clamp(Vector3.Dot(hitPt - center, splitAxis), -halfL, halfL);
                float leftM = halfL + tAlong;
                float rightM = fullLen - leftM;
                state.FaceDirWorld = splitAxis;
                if (p.State == RigidTimberState.StaticAnchored)
                {
                    int pct = Mathf.Clamp(Mathf.RoundToInt(p.Damage01 * 100f), 0, 99);
                    state.HudText = $"🪓 YAPISAL KESİM ({p.Kind} %{pct}): {leftM:F2}m | {rightM:F2}m — [Sol Tık] Kes (Taşıyıcı kırılırsa üst kat çöker!) | [V] Marangoz Kipi | [K] Sök";
                    return true;
                }
                state.HudText = $"📏 SERBEST KÜTÜK KESİMİ: {leftM:F2}m | {rightM:F2}m (Toplam {fullLen:F2}m) — [Sol Tık] Kes | [V] Oluk Kipi";
                return true;
            }

            // Kip 1: Dikey Duvar Olugu Acma (Yalnizca dikili Post uzerinde!)
            if (mode == AxeCarpentryToolMode.VerticalWallGroove)
            {
                if (p.Kind != RigidTimberPieceKind.Post || p.State != RigidTimberState.StaticAnchored)
                {
                    state.HudText = "🪵 [Kip 2/4: DİKEY OLUK] Dikili bir Ana Direğe (Post) bakın! | [V] Sonraki Kip";
                    return true;
                }

                Vector3 aimRadial = new Vector3(hitPt.x - center.x, 0f, hitPt.z - center.z);
                if (aimRadial.sqrMagnitude < 1e-4f) aimRadial = new Vector3(-rayDir.x, 0f, -rayDir.z);

                // Deterministik baslangic yonu: varsa karsi direk yonu, yoksa bakis yonu.
                // [R] manualSectorOffset=0..7 artirildiginda AYNI taban uzerinden doner -> HICBIR YON ATLANMAZ!
                Vector2 aim2 = new Vector2(aimRadial.x, aimRadial.z).normalized;
                Vector2 camFwd2 = new Vector2(rayDir.x, rayDir.z).normalized;
                int bestAutoPost = -1;
                float bestAutoScore = -1f;
                for (int j = 0; j < _pieceCount; j++)
                {
                    if (j == idx || _pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Post)
                        continue;
                    Vector2 diff = new Vector2(_pieces[j].Position.X - center.x, _pieces[j].Position.Z - center.z);
                    float dist = diff.magnitude;
                    if (dist < 1.05f || dist > 14.5f) continue;
                    Vector2 toJ = diff / dist;
                    float dot = Mathf.Max(Vector2.Dot(aim2, toJ), Vector2.Dot(camFwd2, toJ));
                    if (dot < 0.42f) continue;
                    bool thisAlreadyFacesJ = HasGrooveFacingWorldDir(in carp, rot, toJ, 0.75f);
                    Quaternion rotJ = ToUnityQuat(_pieces[j].Rotation);
                    bool jFacesBack = HasGrooveFacingWorldDir(in _carpentryProfiles[j], rotJ, -toJ, 0.50f);
                    float sc = dot + (!thisAlreadyFacesJ ? 0.35f : 0f) + (jFacesBack ? 0.35f : 0.10f) - dist * 0.015f;
                    if (sc > bestAutoScore)
                    {
                        bestAutoScore = sc;
                        bestAutoPost = j;
                    }
                }
                if (bestAutoPost >= 0)
                {
                    aimRadial = new Vector3(_pieces[bestAutoPost].Position.X - center.x, 0f, _pieces[bestAutoPost].Position.Z - center.z).normalized;
                }

                int baseSec = WorldDirToLocalOctantSector(rot, aimRadial);
                byte finalSec = (byte)((baseSec + (manualSectorOffset & 7)) & 7);
                Vector3 faceDir = LocalOctantSectorToWorldDir(rot, finalSec);
                string dirLbl = GetSectorCompassLabel(faceDir);
                bool hasGroove = (carp.GrooveSectorMask & (1 << finalSec)) != 0;

                state.Sector = finalSec;
                state.FaceDirWorld = faceDir;
                state.AlreadyCarved = hasGroove;

                float oppSpan = 0f;
                int oppIdx = -1;
                if (pairBothPosts)
                {
                    oppIdx = FindAlignedOppositePost(idx, center, faceDir, out oppSpan);
                }
                float actualOppSpan = oppIdx >= 0 ? Vector2.Distance(new Vector2(center.x, center.z), new Vector2(_pieces[oppIdx].Position.X, _pieces[oppIdx].Position.Z)) : 0f;
                if (oppIdx >= 0)
                {
                    Vector3 oppC = ToUnityVec3(_pieces[oppIdx].Position);
                    Vector3 toOpp = new Vector3(oppC.x - center.x, 0f, oppC.z - center.z);
                    if (toOpp.sqrMagnitude > 1e-4f) state.FaceDirWorld = toOpp.normalized;
                    state.PairedPostIdx = oppIdx;
                    state.PairedSpanM = actualOppSpan;
                    state.PairedPostFacePt = new Vector3(oppC.x, Mathf.Clamp(hitPt.y, oppC.y - _pieces[oppIdx].LengthM * 0.45f, oppC.y + _pieces[oppIdx].LengthM * 0.45f), oppC.z)
                                             - state.FaceDirWorld * (_pieces[oppIdx].DiameterM * 0.5f);
                }

                if (oppIdx >= 0)
                {
                    state.HudText = $"🪵 [DİKEY OLUK — {dirLbl}] ↔ Karşı Direkle Birlikte ({actualOppSpan:F2}m) | [Sol Tık] Aç | [R] 45° Yön | [J] Tek/Çift | [K] Kapat";
                }
                else
                {
                    string modeLbl = pairBothPosts ? "[J] Tek Direk Modu" : "Tek Direk Modu ([J] Çift)";
                    state.HudText = hasGroove
                        ? $"✅ [DİKEY OLUK — {dirLbl}] Bu yüz oluklu! | [R] 45° Başka Yön | [K] Bu Oluğu Kapat | [V] Sonraki Kip"
                        : $"🪵 [DİKEY OLUK — {dirLbl}] [Sol Tık] Oy | [R] 45° Yön Çevir | {modeLbl} | [V] Kip";
                }
                return true;
            }

            // Kip 2: Yan Kiris Zivanasi (Post) & Eyer Kertigi (Log)
            if (mode == AxeCarpentryToolMode.SideMortiseAndNotch)
            {
                if (p.Kind == RigidTimberPieceKind.Post && p.State == RigidTimberState.StaticAnchored)
                {
                    Vector3 aimRadial = new Vector3(hitPt.x - center.x, 0f, hitPt.z - center.z);
                    if (aimRadial.sqrMagnitude < 1e-4f) aimRadial = new Vector3(-rayDir.x, 0f, -rayDir.z);
                    Vector2 aim2 = new Vector2(aimRadial.x, aimRadial.z).normalized;
                    Vector2 camFwd2 = new Vector2(rayDir.x, rayDir.z).normalized;
                    int bestMPost = -1;
                    float bestMSc = -1f;
                    for (int j = 0; j < _pieceCount; j++)
                    {
                        if (j == idx || _pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Post)
                            continue;
                        Vector2 diff = new Vector2(_pieces[j].Position.X - center.x, _pieces[j].Position.Z - center.z);
                        float dist = diff.magnitude;
                        if (dist < 1.05f || dist > 14.5f) continue;
                        Vector2 toJ = diff / dist;
                        float dot = Mathf.Max(Vector2.Dot(aim2, toJ), Vector2.Dot(camFwd2, toJ));
                        if (dot >= 0.42f && dot - dist * 0.015f > bestMSc)
                        {
                            bestMSc = dot - dist * 0.015f;
                            bestMPost = j;
                        }
                    }
                    if (bestMPost >= 0)
                    {
                        aimRadial = new Vector3(_pieces[bestMPost].Position.X - center.x, 0f, _pieces[bestMPost].Position.Z - center.z).normalized;
                    }
                    int baseSec = WorldDirToLocalOctantSector(rot, aimRadial);
                    byte finalSec = (byte)((baseSec + (manualSectorOffset & 7)) & 7);
                    Vector3 faceDir = LocalOctantSectorToWorldDir(rot, finalSec);
                    string dirLbl = GetSectorCompassLabel(faceDir);
                    float surfY = SampleSurroundingRimSurfaceY(center.x, center.z, hitPt.y + 1.5f);
                    float hAbove = hitPt.y - surfY;
                    Vector3 localHit = Quaternion.Inverse(rot) * (hitPt - center);
                    bool hasMort = carp.TryFindMortiseNear(finalSec, localHit.y, 0.35f, out _);

                    state.Sector = finalSec;
                    state.FaceDirWorld = faceDir;
                    state.AlreadyCarved = hasMort;

                    float oppSpan = 0f;
                    int oppIdx = pairBothPosts ? FindAlignedOppositePost(idx, center, faceDir, out oppSpan) : -1;
                    if (oppIdx >= 0)
                    {
                        Vector3 oppC = ToUnityVec3(_pieces[oppIdx].Position);
                        Vector3 toOpp = new Vector3(oppC.x - center.x, 0f, oppC.z - center.z);
                        if (toOpp.sqrMagnitude > 1e-4f) state.FaceDirWorld = toOpp.normalized;
                        state.PairedPostIdx = oppIdx;
                        state.PairedSpanM = oppSpan;
                        state.PairedPostFacePt = new Vector3(oppC.x, hitPt.y, oppC.z) - state.FaceDirWorld * (_pieces[oppIdx].DiameterM * 0.5f);
                    }

                    string pairNote = oppIdx >= 0 ? $" ↔ Karşı Direkle +{hAbove:F2}m" : " (Tek Direk)";
                    state.HudText = $"🏗️ [YAN ZIVANA — {dirLbl}, +{hAbove:F2}m]{pairNote} | [Sol Tık] Oy | [R] 45° Yön | [J] Tek/Çift | [V] Kip";
                    return true;
                }

                if (p.Kind == RigidTimberPieceKind.Log && p.State == RigidTimberState.StaticAnchored && p.LengthM >= 1.6f)
                {
                    Vector3 localHit = Quaternion.Inverse(rot) * (hitPt - center);
                    bool isNegEnd = localHit.y < 0f;
                    byte bit = isNegEnd ? (byte)1 : (byte)2;
                    state.Sector = bit;
                    state.FaceDirWorld = rot * (isNegEnd ? Vector3.down : Vector3.up);
                    state.AlreadyCarved = (carp.EndSaddleNotchMask & bit) != 0;
                    state.HudText = state.AlreadyCarved
                        ? "✅ [EYER KERTİĞİ] Bu uç oyulmuş! | Kapatmak için [K] | [V] Kip Değiştir"
                        : "🪵 [EYER KERTİĞİ — SADDLE NOTCH] Kütük ucuna 90° oyuk aç — [Sol Tık] Oy | [V] Kip";
                    return true;
                }

                state.HudText = "🏗️ [Kip 3: ZIVANA & KERTİK] Dikili direğe (Yan Kiriş Yuvası) veya yatay kütük ucuna (Eyer Kertiği) bakın! | [V Basılı Tut] Çark";
                return true;
            }

            // Kip 4: Sutun Tepesi U-Kiris Besigi (TopBeamSaddle)
            if (mode == AxeCarpentryToolMode.TopBeamSaddle)
            {
                if (p.Kind != RigidTimberPieceKind.Post || p.State != RigidTimberState.StaticAnchored)
                {
                    state.HudText = "🪓 [TEPE KİRİŞ BEŞİĞİ] Dikili bir Ana Direğin tepesine bakın! | [V Basılı Tut] Çark";
                    return true;
                }

                Vector3 aimRadial = new Vector3(hitPt.x - center.x, 0f, hitPt.z - center.z);
                if (aimRadial.sqrMagnitude < 1e-4f) aimRadial = new Vector3(rayDir.x, 0f, rayDir.z);
                Vector2 aim2 = new Vector2(aimRadial.x, aimRadial.z).normalized;
                Vector2 camFwd2 = new Vector2(rayDir.x, rayDir.z).normalized;
                int bestPost = -1;
                float bestScore = -1f;
                for (int j = 0; j < _pieceCount; j++)
                {
                    if (j == idx || _pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Post)
                        continue;
                    Vector2 diff = new Vector2(_pieces[j].Position.X - center.x, _pieces[j].Position.Z - center.z);
                    float dist = diff.magnitude;
                    if (dist < 1.05f || dist > 14.5f) continue;
                    Vector2 toJ = diff / dist;
                    float dot = Mathf.Max(Mathf.Abs(Vector2.Dot(aim2, toJ)), Vector2.Dot(camFwd2, toJ));
                    if (dot >= 0.45f && dot - dist * 0.015f > bestScore)
                    {
                        bestScore = dot - dist * 0.015f;
                        bestPost = j;
                    }
                }
                if (bestPost >= 0)
                {
                    aimRadial = new Vector3(_pieces[bestPost].Position.X - center.x, 0f, _pieces[bestPost].Position.Z - center.z).normalized;
                }

                int baseSec = WorldDirToLocalOctantSector(rot, aimRadial);
                byte finalSec = (byte)((baseSec + (manualSectorOffset & 7)) & 7);
                Vector3 faceDir = LocalOctantSectorToWorldDir(rot, finalSec);
                string dirLbl = GetSectorCompassLabel(faceDir);
                bool hasSaddle = carp.HasTopSaddleNearSector(finalSec);

                state.Sector = finalSec;
                state.FaceDirWorld = faceDir;
                state.AlreadyCarved = hasSaddle;
                state.HitWorldPt = new Vector3(center.x, center.y + p.LengthM * 0.5f - 0.12f, center.z);

                float oppSpan = 0f;
                int oppIdx = -1;
                if (pairBothPosts)
                {
                    oppIdx = FindAlignedOppositePost(idx, center, faceDir, out oppSpan);
                }
                if (oppIdx >= 0)
                {
                    Vector3 oppC = ToUnityVec3(_pieces[oppIdx].Position);
                    state.PairedPostIdx = oppIdx;
                    state.PairedSpanM = oppSpan;
                    state.PairedPostFacePt = new Vector3(oppC.x, oppC.y + _pieces[oppIdx].LengthM * 0.5f - 0.12f, oppC.z);
                    state.HudText = $"🪓 [TEPE KİRİŞ BEŞİĞİ — {dirLbl}] ↔ Karşı Direk Tepesiyle Birlikte ({oppSpan:F2}m) | [Sol Tık] Oy | [R] 45° | [V Basılı Tut] Çark";
                }
                else
                {
                    state.HudText = hasSaddle
                        ? $"✅ [TEPE KİRİŞ BEŞİĞİ — {dirLbl}] Üst beşik hazır (kütüğü zıvanasız koyabilirsin!) | [K] Kapat | [R] 45° | [V Basılı Tut] Çark"
                        : $"🪓 [TEPE KİRİŞ BEŞİĞİ — {dirLbl}] Üst kiriş/mahya yatağı aç | [Sol Tık] Oy | [R] 45° Yön | [V Basılı Tut] Çark";
                }
                return true;
            }

            // Kip 3: Yapi Kesim & Cati Ustu Fazla Direk Ucu Budama!
            if (p.Kind == RigidTimberPieceKind.Post && p.State == RigidTimberState.StaticAnchored)
            {
                float footY = center.y - p.LengthM * 0.5f;
                float topY = center.y + p.LengthM * 0.5f;
                uint pid = p.PieceId;
                float highestBondY = footY + 1.5f;
                for (int b = 0; b < _bondCount; b++)
                {
                    if (_bonds[b].IsActive == 0) continue;
                    if (_bonds[b].PieceA == pid)
                    {
                        float by = center.y + (_bonds[b].LocalA0.Y + _bonds[b].LocalA2.Y) * 0.5f;
                        if (by > highestBondY) highestBondY = by;
                    }
                    else if (_bonds[b].PieceB == pid)
                    {
                        float by = center.y + (_bonds[b].LocalB0.Y + _bonds[b].LocalB2.Y) * 0.5f;
                        if (by > highestBondY) highestBondY = by;
                    }
                }
                bool isSafeTrim = hitPt.y >= highestBondY + 0.10f && hitPt.y > footY + 1.8f && hitPt.y < topY - 0.12f;
                state.IsSafePostTopTrim = isSafeTrim;
                float keepLen = Mathf.Max(0f, hitPt.y - footY);
                float trimLen = Mathf.Max(0f, topY - hitPt.y);
                state.HudText = isSafeTrim
                    ? $"🪚 [ÇATI ÜSTÜ FAZLA UÇ BUDAMA] Altta Kalan: {keepLen:F2}m | Kesilecek Üst: {trimLen:F2}m (Alt bağlar kopmaz!) — [Sol Tık] Kes"
                    : $"⚠️ [ANA DİREK YIKIM KESİMİ] Dikkat: Bağlantı altından ({keepLen:F2}m) kesmek direği devirir! — [Sol Tık x3] Kes | [V] Korumalı Kip";
                return true;
            }

            state.HudText = $"⚠️ [YAPI ELEMANI KESİMİ — {p.Kind}] Tam mavi/kırmızı halkadan kesmek için [Sol Tık x2] | [V] Korumalı Kip";
            return true;
        }

        /// <summary>
        /// Oyuncunun etrafinda kurdugu dikili ana direklerin (Post) kapladigi dis dikdortgeni ve tepe yuksekligini hesaplar.
        /// Otomatik Cati Planlayicisi tarafindan tek tikla mevcut direklere tam oturan cati iskeleti cikarmak icin kullanilir.
        /// </summary>
        public bool TryGetStandingPostsFootprintNear(
            Vector3 refPos,
            float radius,
            out Vector3 minCorner,
            out Vector3 maxCorner,
            out float baseGroundY,
            out float avgTopY,
            out int postCount)
        {
            minCorner = refPos;
            maxCorner = refPos;
            baseGroundY = refPos.y;
            avgTopY = refPos.y + 3.0f;
            postCount = 0;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            float sumFootY = 0f, sumTopY = 0f;
            float radSq = radius * radius;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].State != RigidTimberState.StaticAnchored || _pieces[i].Kind != RigidTimberPieceKind.Post)
                    continue;
                Vector3 c = ToUnityVec3(_pieces[i].Position);
                if (new Vector2(c.x - refPos.x, c.z - refPos.z).sqrMagnitude > radSq) continue;

                float foot = c.y - _pieces[i].LengthM * 0.5f;
                float top = c.y + _pieces[i].LengthM * 0.5f;
                if (c.x < minX) minX = c.x;
                if (c.x > maxX) maxX = c.x;
                if (c.z < minZ) minZ = c.z;
                if (c.z > maxZ) maxZ = c.z;
                sumFootY += foot;
                sumTopY += top;
                postCount++;
            }

            if (postCount < 4) return false;
            float spanX = maxX - minX;
            float spanZ = maxZ - minZ;
            if (spanX < 1.6f || spanZ < 1.6f) return false;

            float meanFoot = sumFootY / postCount;
            float rimY = SampleSurroundingRimSurfaceY((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f, meanFoot + 2.5f);
            baseGroundY = Mathf.Max(rimY, meanFoot + 0.5f);
            avgTopY = sumTopY / postCount;
            minCorner = new Vector3(minX, baseGroundY, minZ);
            maxCorner = new Vector3(maxX, baseGroundY, maxZ);
            return true;
        }

        /// <summary>
        /// Akilli Otomatik Balta Kipi Asistani (DOK4 Faz R2):
        /// - Diregin en tepesine (+-0.42m) bakilirsa ONCE Tepe Kiris Besigi (TopBeamSaddle) onerir,
        /// - Kiriş/çatı bağının bariz üstündeki artığa bakılıyorsa Budama (Kip 3),
        /// - Planlı kiriş kotunda veya oluklu direğin üst yan yüzünde Yan Kiriş Yuvası (Kip 2),
        /// - Orta gövdede Dikey Duvar Oluğu (Kip 1) seçer.
        /// </summary>
        public bool TryInspectPostForAutoAxeMode(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            Vector3? plannedBeamPos,
            out bool shouldUseMortise,
            out bool shouldUseSafeTrim,
            out bool shouldUseTopSaddle)
        {
            shouldUseMortise = false;
            shouldUseSafeTrim = false;
            shouldUseTopSaddle = false;

            if (!TryRaycastAnyPiece(rayOrigin, rayDir, maxDist, out int idx, out Vector3 hitPt, out _, out _))
                return false;
            if (_pieces[idx].Kind != RigidTimberPieceKind.Post || _pieces[idx].State != RigidTimberState.StaticAnchored)
                return false;

            Vector3 center = ToUnityVec3(_pieces[idx].Position);
            float footY = center.y - _pieces[idx].LengthM * 0.5f;
            float topY = center.y + _pieces[idx].LengthM * 0.5f;
            uint pid = _pieces[idx].PieceId;

            float highestBondY = footY + 1.5f;
            int bondCount = 0;
            bool hasTopRoofOrBeamBond = false;
            for (int b = 0; b < _bondCount; b++)
            {
                if (_bonds[b].IsActive == 0) continue;
                bool isA = _bonds[b].PieceA == pid;
                bool isB = _bonds[b].PieceB == pid;
                if (!isA && !isB) continue;
                bondCount++;
                float by = isA
                    ? center.y + (_bonds[b].LocalA0.Y + _bonds[b].LocalA2.Y) * 0.5f
                    : center.y + (_bonds[b].LocalB0.Y + _bonds[b].LocalB2.Y) * 0.5f;
                if (by > highestBondY) highestBondY = by;
                if (_bonds[b].Joinery is TimberJoineryKind.SaddleNotch or TimberJoineryKind.SideMortisePegged or TimberJoineryKind.Pegged)
                    hasTopRoofOrBeamBond = true;
            }

            // 1) Tepe ucu bolgesi (+-0.42m): Ilk secenek her zaman Tepe Kiris Besigi (TopBeamSaddle)!
            // Yalnizca zaten ustte kiris/cati bagi varsa VE direk tepesi o bagdan belirgin yuksekse budama oner.
            if (hitPt.y >= topY - 0.42f && hitPt.y > footY + 1.4f)
            {
                if (hasTopRoofOrBeamBond && bondCount >= 2 && hitPt.y >= highestBondY + 0.55f && _carpentryProfiles[idx].TopSaddleAxisMask != 0)
                {
                    shouldUseSafeTrim = true;
                    return true;
                }
                shouldUseTopSaddle = true;
                return true;
            }

            // 2) Ustteki kiris/cati baginin ustunde kalan ara artik bolgesi -> Budama Kipi
            if (hasTopRoofOrBeamBond && bondCount >= 2 && hitPt.y >= highestBondY + 0.35f && hitPt.y > footY + 2.2f && hitPt.y < topY - 0.12f)
            {
                shouldUseSafeTrim = true;
                return true;
            }

            // 3) Planli kiris kotuna yakinsa veya oluklu diregin yuksek yan yuzune bakiliyorsa Yan Kiris Yuvasi
            if (plannedBeamPos.HasValue && Mathf.Abs(hitPt.y - plannedBeamPos.Value.y) <= 0.65f &&
                Vector2.Distance(new Vector2(hitPt.x, hitPt.z), new Vector2(plannedBeamPos.Value.x, plannedBeamPos.Value.z)) <= 4.5f)
            {
                shouldUseMortise = true;
                return true;
            }

            float surfY = SampleSurroundingRimSurfaceY(center.x, center.z, hitPt.y + 1.5f);
            if (_carpentryProfiles[idx].GrooveSectorMask != 0 && (hitPt.y - surfY) >= 2.15f && hitPt.y < topY - 0.45f)
            {
                shouldUseMortise = true;
                return true;
            }
            return true;
        }

        public bool TryInspectPostForAutoAxeMode(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            Vector3? plannedBeamPos,
            out bool shouldUseMortise,
            out bool shouldUseSafeTrim)
            => TryInspectPostForAutoAxeMode(rayOrigin, rayDir, maxDist, plannedBeamPos, out shouldUseMortise, out shouldUseSafeTrim, out _);

        public bool TryUndoAxeCarpentryKeyK(
            AxeCarpentryToolMode mode,
            int manualSectorOffset,
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback)
        {
            feedback = string.Empty;
            if (!TryEvaluateAxeCarpentryPreview(mode, manualSectorOffset, pairBothPosts: false, rayOrigin, rayDir, maxDist, worldChunks, out AxeCarpentryPreviewState st) || !st.HasTarget)
                return false;

            int idx = st.PieceIdx;
            ref RigidStructurePiece p = ref _pieces[idx];
            ref PieceCarpentryProfile carp = ref _carpentryProfiles[idx];

            if (mode == AxeCarpentryToolMode.VerticalWallGroove && p.Kind == RigidTimberPieceKind.Post)
            {
                if ((carp.GrooveSectorMask & (1 << st.Sector)) == 0)
                {
                    return false; // Acik oluk yoksa [K] tusunu yutma — oyuncu [K] ile diregi sokup geri alabilsin!
                }
                carp.GrooveSectorMask &= unchecked((byte)~(1 << st.Sector));
                RebuildPieceMeshVisual(idx);
                feedback = $"♻️ Ana Direğin {GetSectorCompassLabel(st.FaceDirWorld)} yüzündeki oluk [K] ile kapatıldı!";
                return true;
            }

            if (mode == AxeCarpentryToolMode.TopBeamSaddle && p.Kind == RigidTimberPieceKind.Post)
            {
                if (!carp.HasTopSaddleNearSector(st.Sector))
                {
                    return false;
                }
                carp.ClearTopSaddleForSector(st.Sector);
                RebuildPieceMeshVisual(idx);
                feedback = $"♻️ Ana Direğin tepesindeki {GetSectorCompassLabel(st.FaceDirWorld)} Kiriş Beşiği [K] ile kapatıldı!";
                return true;
            }

            if (mode == AxeCarpentryToolMode.SideMortiseAndNotch && p.Kind == RigidTimberPieceKind.Log)
            {
                if ((carp.EndSaddleNotchMask & st.Sector) == 0)
                {
                    return false;
                }
                carp.EndSaddleNotchMask &= unchecked((byte)~st.Sector);
                RebuildPieceMeshVisual(idx);
                feedback = "♻️ Kütük ucundaki Eyer Kertiği [K] ile kapatıldı!";
                return true;
            }

            return false;
        }


        public bool TryExecuteAxeCarpentryAction(
            AxeCarpentryToolMode mode,
            int manualSectorOffset,
            bool pairBothPosts,
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out byte salvagedMaterialId,
            out int salvagedCount,
            out string feedback)
        {
            salvagedMaterialId = MaterialIdCatalog.OakWood;
            salvagedCount = 0;
            feedback = string.Empty;

            if (!TryEvaluateAxeCarpentryPreview(mode, manualSectorOffset, pairBothPosts, rayOrigin, rayDir, maxDist, worldChunks, out AxeCarpentryPreviewState st) || !st.HasTarget)
                return false;

            int idx = st.PieceIdx;
            ref RigidStructurePiece p = ref _pieces[idx];
            ref PieceCarpentryProfile carp = ref _carpentryProfiles[idx];

            // Kip 0: Agac, Serbest Kutuk & Yapisal Kiris/Direk Kesimi (Kip 3 ile tutarli ilerlemeli hasar + aninda ReevaluateStaticEquilibrium!)
            if (mode == AxeCarpentryToolMode.TreeAndLooseChop)
            {
                if (p.State == RigidTimberState.StaticAnchored)
                {
                    float dmgStep = IsCreativeCuringMode
                        ? 1.0f
                        : (p.Kind == RigidTimberPieceKind.Post ||
                           p.Kind == RigidTimberPieceKind.ConcreteElement ||
                           p.Kind == RigidTimberPieceKind.SteelHBeam
                            ? 0.36f
                            : 0.52f);
                    p.Damage01 += dmgStep;
                    if (p.Damage01 < 1.0f)
                    {
                        int pct = Mathf.Clamp(Mathf.RoundToInt(p.Damage01 * 100f), 1, 99);
                        feedback = $"🪓 {p.Kind} kırılıyor (%{pct}) — tekrar vurunca kırılır ve üstündeki döşeme çöker!";
                        return true;
                    }

                    if (p.Kind == RigidTimberPieceKind.Post &&
                        TryTrimStandingPostExcessTop(idx, st.HitWorldPt.y, out salvagedMaterialId, out salvagedCount, out feedback))
                    {
                        return true;
                    }

                    return TrySplitPieceAtWorldPoint(idx, st.HitWorldPt, worldChunks, out salvagedMaterialId, out salvagedCount, out feedback);
                }
                return TrySplitPieceAtWorldPoint(idx, st.HitWorldPt, worldChunks, out salvagedMaterialId, out salvagedCount, out feedback);
            }

            // Kip 1: Dikey Duvar Olugu Acma (Tek tikta net oyma + karsi direk eslestirme!)
            if (mode == AxeCarpentryToolMode.VerticalWallGroove)
            {
                if (p.Kind != RigidTimberPieceKind.Post || p.State != RigidTimberState.StaticAnchored)
                {
                    feedback = "🪵 Dikey oluk yalnızca dikili Ana Direklere (Post) açılır! Direğe bakıp [Sol Tık] yapın.";
                    return true;
                }

                byte sec = st.Sector;
                string dirLbl = GetSectorCompassLabel(st.FaceDirWorld);
                carp.GrooveSectorMask |= (byte)(1 << sec);
                carp.PendingHits = 0;
                carp.PendingActionKind = 0;
                RebuildPieceMeshVisual(idx);

                if (pairBothPosts && st.PairedPostIdx >= 0)
                {
                    int opp = st.PairedPostIdx;
                    Quaternion oppRot = ToUnityQuat(_pieces[opp].Rotation);
                    Vector3 toFirst = (st.PieceCenter - ToUnityVec3(_pieces[opp].Position));
                    toFirst.y = 0f;
                    byte oppSec = (byte)WorldDirToLocalOctantSector(oppRot, toFirst);
                    _carpentryProfiles[opp].GrooveSectorMask |= (byte)(1 << oppSec);
                    RebuildPieceMeshVisual(opp);
                    feedback = $"✅ {dirLbl} yüzü ve karşı direğin bakan iç yüzünde ({st.PairedSpanM:F2}m) karşılıklı 3B DİKEY OLUKLAR açıldı! Artık araya doğrudan duvar kütüğü sürebilirsiniz!";
                    return true;
                }

                feedback = $"🪵 Ana Direğin {dirLbl} yüzünde 3B DİKEY OLUK açıldı! ([R] 45° Yön | [J] Tek/Çift Direk | [K] Oluğu Kapat)";
                return true;
            }

            // Kip 2: Yan Kiris Zivanasi & Eyer Kertigi
            if (mode == AxeCarpentryToolMode.SideMortiseAndNotch)
            {
                if (p.Kind == RigidTimberPieceKind.Post && p.State == RigidTimberState.StaticAnchored)
                {
                    Vector3 localHit = Quaternion.Inverse(st.PieceRot) * (st.HitWorldPt - st.PieceCenter);
                    carp.AddOrUpdateMortise(st.Sector, localHit.y);
                    RebuildPieceMeshVisual(idx);
                    float surfY = SampleSurroundingRimSurfaceY(st.PieceCenter.x, st.PieceCenter.z, st.HitWorldPt.y + 1.5f);
                    float hAbove = st.HitWorldPt.y - surfY;
                    string dirLbl = GetSectorCompassLabel(st.FaceDirWorld);

                    if (pairBothPosts && st.PairedPostIdx >= 0)
                    {
                        int opp = st.PairedPostIdx;
                        Quaternion oppRot = ToUnityQuat(_pieces[opp].Rotation);
                        Vector3 oppCenter = ToUnityVec3(_pieces[opp].Position);
                        byte oppSec = (byte)WorldDirToLocalOctantSector(oppRot, st.PieceCenter - oppCenter);
                        float oppLocalY = st.HitWorldPt.y - oppCenter.y;
                        _carpentryProfiles[opp].AddOrUpdateMortise(oppSec, oppLocalY);
                        RebuildPieceMeshVisual(opp);
                        feedback = $"🏗️ İki direk arasında (+{hAbove:F2}m terazi kotunda) karşılıklı 3B YAN KİRİŞ ZIVANALARI açıldı! Ana kirişi oturtabilirsiniz.";
                        return true;
                    }

                    feedback = $"🏗️ Ana Direğin {dirLbl} yüzünde (+{hAbove:F2}m) 3B YAN KİRİŞ ZIVANASI açıldı! ([J] Tek/Çift Direk)";
                    return true;
                }

                if (p.Kind == RigidTimberPieceKind.Log && p.State == RigidTimberState.StaticAnchored && p.LengthM >= 1.6f)
                {
                    carp.EndSaddleNotchMask |= st.Sector;
                    RebuildPieceMeshVisual(idx);
                    feedback = "🪵 Yatay kütük ucunda 3B EYER KERTİĞİ (Saddle Notch) açıldı! 90° çapraz kütük bindirebilirsiniz.";
                    return true;
                }

                feedback = "🏗️ Yan Kiriş Yuvası için dikili direğe, Eyer Kertiği için yatay kütük ucuna bakın!";
                return true;
            }

            // Kip 4: Sutun Tepesi 3B Kiris Besigi (TopBeamSaddle)
            if (mode == AxeCarpentryToolMode.TopBeamSaddle)
            {
                if (p.Kind != RigidTimberPieceKind.Post || p.State != RigidTimberState.StaticAnchored)
                {
                    feedback = "🪓 Tepe Kiriş Beşiği yalnızca dikili Ana Direklerin tepesine açılır!";
                    return true;
                }

                byte sec = st.Sector;
                string dirLbl = GetSectorCompassLabel(st.FaceDirWorld);
                carp.SetTopSaddleForSector(sec);
                RebuildPieceMeshVisual(idx);

                if (pairBothPosts && st.PairedPostIdx >= 0)
                {
                    int opp = st.PairedPostIdx;
                    Quaternion oppRot = ToUnityQuat(_pieces[opp].Rotation);
                    Vector3 toFirst = st.PieceCenter - ToUnityVec3(_pieces[opp].Position);
                    toFirst.y = 0f;
                    byte oppSec = (byte)WorldDirToLocalOctantSector(oppRot, toFirst);
                    _carpentryProfiles[opp].SetTopSaddleForSector(oppSec);
                    RebuildPieceMeshVisual(opp);
                    feedback = $"✅ {dirLbl} yönünde iki direğin tepesine 3B KİRİŞ BEŞİĞİ (U-Oluk) açıldı! Üstüne zıvana açmadan doğrudan kiriş veya mertek koyabilirsin.";
                    return true;
                }

                feedback = $"🪓 Direğin tepesine ({dirLbl}) 3B KİRİŞ BEŞİĞİ açıldı! Karşı direğe de açıp kütüğü zıvanasız oturtabilirsin.";
                return true;
            }

            // Kip 3: Yapi Kesim & Cati Ustu Fazla Direk Ucu Budama
            if (st.IsSafePostTopTrim && TryTrimStandingPostExcessTop(idx, st.HitWorldPt.y, out salvagedMaterialId, out salvagedCount, out feedback))
            {
                return true;
            }

            if (p.State == RigidTimberState.StaticAnchored)
            {
                float dmgStep = IsCreativeCuringMode
                    ? 1.0f
                    : (p.Kind == RigidTimberPieceKind.Post ||
                       p.Kind == RigidTimberPieceKind.ConcreteElement ||
                       p.Kind == RigidTimberPieceKind.SteelHBeam
                        ? 0.36f
                        : 0.52f);
                p.Damage01 += dmgStep;
                if (p.Damage01 < 1.0f)
                {
                    int pct = Mathf.Clamp(Mathf.RoundToInt(p.Damage01 * 100f), 1, 99);
                    feedback = $"🪚 {p.Kind} kırılıyor (%{pct}) — devam etmek için aynı noktaya tekrar vurun!";
                    return true;
                }

                return TrySplitPieceAtWorldPoint(idx, st.HitWorldPt, worldChunks, out salvagedMaterialId, out salvagedCount, out feedback);
            }

            return TrySplitPieceAtWorldPoint(idx, st.HitWorldPt, worldChunks, out salvagedMaterialId, out salvagedCount, out feedback);
        }

        private byte ResolvePostSectorSmart(int postIdx, Vector3 postCenter, Quaternion postRot, ref Vector3 radialWorld, bool preferUngrooved, byte grooveMask)
        {
            Vector2 aimDir2 = new Vector2(radialWorld.x, radialWorld.z);
            if (aimDir2.sqrMagnitude < 1e-5f) aimDir2 = Vector2.up;
            aimDir2.Normalize();

            int bestNeighbor = -1;
            float bestScore = -1f;
            for (int j = 0; j < _pieceCount; j++)
            {
                if (j == postIdx || _pieceRemoved[j] != 0 || _pieces[j].State != RigidTimberState.StaticAnchored || _pieces[j].Kind != RigidTimberPieceKind.Post)
                    continue;
                Vector2 diff = new Vector2(_pieces[j].Position.X - postCenter.x, _pieces[j].Position.Z - postCenter.z);
                float dist = diff.magnitude;
                if (dist < 1.05f || dist > 14.5f) continue;
                Vector2 dirToN = diff / dist;
                float dot = Vector2.Dot(aimDir2, dirToN);
                if (dot < 0.45f) continue; // ~63 derece komsu direk yakalama konisi

                byte candSec = (byte)WorldDirToLocalOctantSector(postRot, new Vector3(dirToN.x, 0f, dirToN.y));
                bool isUngrooved = (grooveMask & (1 << candSec)) == 0;
                float score = dot + (preferUngrooved && isUngrooved ? 0.30f : 0f) - dist * 0.01f;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestNeighbor = j;
                }
            }

            if (bestNeighbor >= 0)
            {
                radialWorld = new Vector3(_pieces[bestNeighbor].Position.X - postCenter.x, 0f, _pieces[bestNeighbor].Position.Z - postCenter.z).normalized;
            }
            return (byte)WorldDirToLocalOctantSector(postRot, radialWorld);
        }

        /// <summary>
        /// Faz M1 &amp; M2: Oyuncu elinde Balta varken bir direge/kutuge baktiginda (daha vurmadan!) tam ne olacagini HUD'da gosterir!
        /// </summary>
        public bool TryInspectAxeCarpentryTarget(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            bool shiftHeld,
            bool altHeld,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string hudHint)
        {
            hudHint = string.Empty;
            if (!TryRaycastAnyPiece(rayOrigin, rayDir, maxDist, out int idx, out Vector3 hitPt, out _, out _))
                return false;

            _soilSampler.WorldChunks = worldChunks;
            ref readonly RigidStructurePiece p = ref _pieces[idx];
            ref readonly PieceCarpentryProfile carp = ref _carpentryProfiles[idx];
            Quaternion rot = ToUnityQuat(p.Rotation);
            Vector3 center = ToUnityVec3(p.Position);
            Vector3 localHit = Quaternion.Inverse(rot) * (hitPt - center);

            if (p.Kind == RigidTimberPieceKind.Post && p.State == RigidTimberState.StaticAnchored && !altHeld)
            {
                Vector3 radialWorld = new Vector3(hitPt.x - center.x, 0f, hitPt.z - center.z);
                if (radialWorld.sqrMagnitude < 1e-4f) radialWorld = -rayDir;
                float surfY = SampleSurroundingRimSurfaceY(center.x, center.z, hitPt.y + 1.5f);
                float hAbove = hitPt.y - surfY;
                bool wantMortiseHint = shiftHeld || hAbove >= 2.45f;
                int sector = ResolvePostSectorSmart(idx, center, rot, ref radialWorld, preferUngrooved: !wantMortiseHint, carp.GrooveSectorMask);
                string dirLbl = GetSectorCompassLabel(radialWorld);

                bool alreadyGrooved = (carp.GrooveSectorMask & (1 << sector)) != 0;
                bool wantMortise = shiftHeld || (alreadyGrooved && hAbove >= 2.15f) || hAbove >= 2.45f;

                if (!wantMortise && !alreadyGrooved)
                {
                    int prog = (carp.PendingActionKind == 1 && carp.PendingSector == sector) ? carp.PendingHits : 0;
                    hudHint = $"🪓 ANA DİREK ({dirLbl} Yüzü): 3B Dikey Oluk Aç [{prog}/2] — [Sol Tık] Baltayla Oy | [Shift+Sol Tık] Yan Kiriş Yuvası";
                    return true;
                }
                if (wantMortise && !carp.TryFindMortiseNear(sector, localHit.y, 0.35f, out _))
                {
                    int prog = (carp.PendingActionKind == 2 && carp.PendingSector == sector) ? carp.PendingHits : 0;
                    hudHint = $"🪓 KİRİŞ HİZASI ({dirLbl} Yüzü, Yükseklik +{hAbove:F2}m): 3B Yan Kiriş Zıvanası Aç [{prog}/2] — [Sol Tık] Baltayla Oy";
                    return true;
                }

                float cutLow = (p.LengthM * 0.5f) + localHit.y;
                float cutHigh = (p.LengthM * 0.5f) - localHit.y;
                hudHint = $"✅ ANA DİREK ({dirLbl} Yüzü): Oluk/Zıvana Hazır! | Fazla üst ucu ({cutHigh:F2}m) kesmek için [Alt + Sol Tık x3]";
                return true;
            }

            if (p.Kind == RigidTimberPieceKind.Log)
            {
                float halfL = p.LengthM * 0.5f;
                if (!altHeld && p.State == RigidTimberState.StaticAnchored && Mathf.Abs(localHit.y) >= halfL - 0.60f && p.LengthM >= 1.8f)
                {
                    bool isNegEnd = localHit.y < 0f;
                    byte bit = isNegEnd ? (byte)1 : (byte)2;
                    if ((carp.EndSaddleNotchMask & bit) == 0)
                    {
                        byte actKind = isNegEnd ? (byte)3 : (byte)4;
                        int prog = carp.PendingActionKind == actKind ? carp.PendingHits : 0;
                        hudHint = $"🪓 YIĞMA KÜTÜK UCU: 3B Eyer Kertiği (Saddle Notch) Oy [{prog}/2] — [Sol Tık] Baltayla Oy | [V] Kip Değiştir";
                        return true;
                    }
                }
                float leftM = Mathf.Clamp(halfL + localHit.y, 0f, p.LengthM);
                float rightM = Mathf.Max(0f, p.LengthM - leftM);
                hudHint = $"📏 KÜTÜK KESİM CETVELİ: {leftM:F2}m | {rightM:F2}m (Toplam {p.LengthM:F2}m) — [Sol Tık x3] Tam Buradan Kes";
                return true;
            }

            return false;
        }


        /// <summary>
        /// Faz M2: Kamera nisangahi (<= 3.15m) uzerinden dikili direge 3B Dikey Oluk, Yan Kiris Zivanasi,
        /// yatan kutuge 3B Eyer Kertigi oyar veya 3 darbede tam bakilan metreden keser!
        /// </summary>
        public bool TryStrikeCarpentryWithAimedAxe(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            bool shiftHeld,
            bool altHeld,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out byte salvagedMaterialId,
            out int salvagedCount,
            out string feedback)
        {
            salvagedMaterialId = MaterialIdCatalog.OakWood;
            salvagedCount = 0;
            feedback = string.Empty;

            if (!TryRaycastAnyPiece(rayOrigin, rayDir, maxDist, out int idx, out Vector3 hitPt, out _, out _))
                return false;

            _soilSampler.WorldChunks = worldChunks;
            ref RigidStructurePiece p = ref _pieces[idx];
            ref PieceCarpentryProfile carp = ref _carpentryProfiles[idx];
            Quaternion rot = ToUnityQuat(p.Rotation);
            Vector3 center = ToUnityVec3(p.Position);
            Vector3 localHit = Quaternion.Inverse(rot) * (hitPt - center);

            // 1) Dikili Ana Direk (Post): 3B Dikey Oluk (Groove) veya Yan Kiris Zivanasi (Side Mortise)!
            // DIKKAT: Normal [Sol Tik] (!altHeld) ASLA dikili ana tasiyici kolonu yanlislikla ikiye kesip binayi yikmaz!
            if (p.Kind == RigidTimberPieceKind.Post && p.State == RigidTimberState.StaticAnchored && !altHeld)
            {
                Vector3 radialWorld = new Vector3(hitPt.x - center.x, 0f, hitPt.z - center.z);
                if (radialWorld.sqrMagnitude < 1e-4f) radialWorld = -rayDir;
                float surfY = SampleSurroundingRimSurfaceY(center.x, center.z, hitPt.y + 1.5f);
                float hAbove = hitPt.y - surfY;
                bool wantMortiseCheck = shiftHeld || hAbove >= 2.45f;
                byte sector = ResolvePostSectorSmart(idx, center, rot, ref radialWorld, preferUngrooved: !wantMortiseCheck, carp.GrooveSectorMask);
                string dirLbl = GetSectorCompassLabel(radialWorld);

                bool alreadyGrooved = (carp.GrooveSectorMask & (1 << sector)) != 0;
                bool wantMortise = shiftHeld || (alreadyGrooved && hAbove >= 2.15f) || hAbove >= 2.45f;

                if (!wantMortise && !alreadyGrooved)
                {
                    if (carp.PendingActionKind != 1 || carp.PendingSector != sector)
                    {
                        carp.PendingActionKind = 1;
                        carp.PendingSector = sector;
                        carp.PendingHits = 1;
                        feedback = $"🪓 {dirLbl} yüzüne dikey oluk çizildi [1/2]! Aynı yüze 1 kez daha vurup oluğu açın.";
                        return true;
                    }
                    carp.GrooveSectorMask |= (byte)(1 << sector);
                    carp.PendingHits = 0;
                    carp.PendingActionKind = 0;
                    RebuildPieceMeshVisual(idx);
                    feedback = $"🪵 Ana Direğin {dirLbl} yüzünde GERÇEK 3B DİKEY OLUK (Groove) oyuldu! Karşı direğin bakan yüzüne de oluk açıp kütük sürebilirsiniz.";
                    return true;
                }

                if (wantMortise && !carp.TryFindMortiseNear(sector, localHit.y, 0.35f, out _))
                {
                    if (carp.PendingActionKind != 2 || carp.PendingSector != sector)
                    {
                        carp.PendingActionKind = 2;
                        carp.PendingSector = sector;
                        carp.PendingHits = 1;
                        feedback = $"🪓 {dirLbl} yüzünde (+{hAbove:F2}m) Yan Kiriş Yuvası işaretlendi [1/2]! 1 vuruş daha yapın.";
                        return true;
                    }
                    carp.AddOrUpdateMortise(sector, localHit.y);
                    carp.PendingHits = 0;
                    carp.PendingActionKind = 0;
                    RebuildPieceMeshVisual(idx);
                    feedback = $"🏗️ Ana Direğin {dirLbl} yüzünde (+{hAbove:F2}m) 3B YAN KİRİŞ ZIVANASI açıldı! Karşı direğe de aynı hizada açıp Ana Kiriş oturtabilirsiniz.";
                    return true;
                }

                feedback = $"✅ Ana Direğin {dirLbl} yüzünde 3B Oluk/Zıvana zaten hazır! (Direği kesmek veya kısaltmak isterseniz [Alt + Sol Tık] kullanın)";
                return true;
            }

            // 2) Yatay Kutuk (Log): Mod A Canti icin ucta 3B Eyer Kertigi (Saddle Notch)!
            if (p.Kind == RigidTimberPieceKind.Log && p.State == RigidTimberState.StaticAnchored && !altHeld && p.LengthM >= 1.8f)
            {
                float halfL = p.LengthM * 0.5f;
                if (Mathf.Abs(localHit.y) >= halfL - 0.60f)
                {
                    bool isNegEnd = localHit.y < 0f;
                    byte bit = isNegEnd ? (byte)1 : (byte)2;
                    if ((carp.EndSaddleNotchMask & bit) == 0)
                    {
                        byte actKind = isNegEnd ? (byte)3 : (byte)4;
                        if (carp.PendingActionKind != actKind)
                        {
                            carp.PendingActionKind = actKind;
                            carp.PendingHits = 1;
                            feedback = "🪓 Kütük ucuna Eyer Kertiği işaretlendi [1/2]! 1 kez daha vurup 3B yarım ay oyuğu açın.";
                            return true;
                        }
                        carp.EndSaddleNotchMask |= bit;
                        carp.PendingHits = 0;
                        carp.PendingActionKind = 0;
                        RebuildPieceMeshVisual(idx);
                        feedback = "🪵 Kütük ucunda GERÇEK 3B EYER KERTİĞİ (Saddle Notch) açıldı! Üst sırayı 90° çapraz olarak bu oyuğa oturtabilirsiniz.";
                        return true;
                    }
                }
            }

            // 3) Kalan durumlarda ([Alt] basiliyken fazla direk ucu kesme veya kolon/duvar kesme): 3 darbede tam bakilan noktadan kes!
            if (p.State == RigidTimberState.StaticAnchored)
            {
                float dmgStep = IsCreativeCuringMode ? 1.0f : 0.36f;
                p.Damage01 += dmgStep;
                if (p.Damage01 < 1.0f)
                {
                    int pct = Mathf.Clamp(Mathf.RoundToInt(p.Damage01 * 100f), 1, 99);
                    feedback = $"🪓 {p.Kind} kırılıyor (%{pct}) — 3. darbede tam baktığın metreden ayrılır!";
                    return true;
                }

                // Eger dikili bir Ana Diregin (Post) EN UST baglantisinin uzerindeki fazla cati ustu ucu kesiliyorsa,
                // alt katlarin oluk/zivana baglarini KOPARMADAN yalnizca ust fazlaligi kesip dusur!
                if (p.Kind == RigidTimberPieceKind.Post && TryTrimStandingPostExcessTop(idx, hitPt.y, out salvagedMaterialId, out salvagedCount, out feedback))
                {
                    return true;
                }

                return TrySplitPieceAtWorldPoint(idx, hitPt, worldChunks, out salvagedMaterialId, out salvagedCount, out feedback);
            }

            return TrySplitPieceAtWorldPoint(idx, hitPt, worldChunks, out salvagedMaterialId, out salvagedCount, out feedback);
        }

        public bool TryTrimStandingPostExcessTop(
            int postIdx,
            float cutWorldY,
            out byte salvagedMaterialId,
            out int salvagedCount,
            out string feedback)
        {
            salvagedMaterialId = MaterialIdCatalog.OakWood;
            salvagedCount = 0;
            feedback = string.Empty;
            if ((uint)postIdx >= (uint)_pieceCount || _pieceRemoved[postIdx] != 0) return false;
            ref RigidStructurePiece p = ref _pieces[postIdx];
            if (p.Kind != RigidTimberPieceKind.Post || p.State != RigidTimberState.StaticAnchored) return false;

            float oldCenterY = p.Position.Y;
            float oldHalfL = p.LengthM * 0.5f;
            float footY = oldCenterY - oldHalfL;
            float topY = oldCenterY + oldHalfL;
            if (cutWorldY <= footY + 1.8f || cutWorldY >= topY - 0.15f) return false;

            // En yuksek aktif baglanti noktasini bul: eger kesim noktasi bir kiris/duvar baglantisinin ALTINDAYSA bu ust budama degil, kolon yikimidir!
            uint pid = p.PieceId;
            float highestBondWorldY = footY + 1.5f;
            for (int b = 0; b < _bondCount; b++)
            {
                if (_bonds[b].IsActive == 0) continue;
                if (_bonds[b].PieceA == pid)
                {
                    float by = oldCenterY + (_bonds[b].LocalA0.Y + _bonds[b].LocalA2.Y) * 0.5f;
                    if (by > highestBondWorldY) highestBondWorldY = by;
                }
                else if (_bonds[b].PieceB == pid)
                {
                    float by = oldCenterY + (_bonds[b].LocalB0.Y + _bonds[b].LocalB2.Y) * 0.5f;
                    if (by > highestBondWorldY) highestBondWorldY = by;
                }
            }
            if (cutWorldY < highestBondWorldY + 0.10f) return false;

            float newLen = cutWorldY - footY;
            float excessLen = topY - cutWorldY;
            float newCenterY = footY + newLen * 0.5f;
            float deltaCenterY = newCenterY - oldCenterY; // negatif kayma

            // Mevcut tum baglarin bu direk uzerindeki yerel Y koordinatlarini yeni merkeze gore kaydir (0 bag kopmasi!)
            SysVec3 shift = new SysVec3(0f, -deltaCenterY, 0f);
            for (int b = 0; b < _bondCount; b++)
            {
                if (_bonds[b].IsActive == 0) continue;
                if (_bonds[b].PieceA == pid)
                {
                    _bonds[b].LocalA0 += shift;
                    _bonds[b].LocalA1 += shift;
                    _bonds[b].LocalA2 += shift;
                    _bonds[b].LocalA3 += shift;
                }
                else if (_bonds[b].PieceB == pid)
                {
                    _bonds[b].LocalB0 += shift;
                    _bonds[b].LocalB1 += shift;
                    _bonds[b].LocalB2 += shift;
                    _bonds[b].LocalB3 += shift;
                }
            }

            ref PieceCarpentryProfile carp = ref _carpentryProfiles[postIdx];
            carp.ShiftAllMortisesLocalY(-deltaCenterY);

            p.LengthM = newLen;
            p.MassKg = p.MassKg * (newLen / Mathf.Max(0.5f, newLen + excessLen));
            p.Position = new SysVec3(p.Position.X, newCenterY, p.Position.Z);
            p.Damage01 = 0f;
            _pieceHalfExtents[postIdx] = new Vector3(p.DiameterM * 0.5f, newLen * 0.5f, p.DiameterM * 0.5f);
            UpsertPieceInSpatialIndex(postIdx);
            if (_pieceVisuals[postIdx] != null)
            {
                _pieceVisuals[postIdx]!.transform.position = ToUnityVec3(p.Position);
            }
            RebuildPieceMeshVisual(postIdx);

            salvagedCount = Mathf.Clamp(Mathf.RoundToInt(excessLen), 1, 4);
            feedback = $"🪚 Ana direğin çatı üstü fazlalığı ({excessLen:F2}m) çatı hizasından sıfıra sıfır kesildi (+{salvagedCount}x Odun)! Alt taşıyıcı bağlar %100 korundu.";
            return true;
        }

        private static void EmitBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max, byte matId)
        {
            EmitQuad(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right, matId);
            EmitQuad(dst, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), Vector3.down, matId);
        }

        private static void EmitQuad(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, byte matId)
        {
            EmitTri(dst, a, b, c, n, matId);
            EmitTri(dst, a, c, d, n, matId);
        }

        private static void EmitTri(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 n, byte matId)
        {
            dst.Add(new FacetedVoxelTriangle
            {
                V0 = new SysVec3(a.x, a.y, a.z),
                V1 = new SysVec3(b.x, b.y, b.z),
                V2 = new SysVec3(c.x, c.y, c.z),
                Normal = new SysVec3(n.x, n.y, n.z),
                MaterialId = matId,
                Temperature = 0,
                FacetShade = 215,
                AmbientOcclusion = 255
            });
        }

        private bool TryRaycastPieceObb(int idx, Vector3 rayOrigin, Vector3 rayDirNorm, float maxDist, out float hitDist)
        {
            hitDist = maxDist;
            Vector3 center = ToUnityVec3(_pieces[idx].Position);
            Quaternion invRot = Quaternion.Inverse(ToUnityQuat(_pieces[idx].Rotation));
            Vector3 origL = invRot * (rayOrigin - center);
            Vector3 dirL = invRot * rayDirNorm;
            Vector3 half = _pieceHalfExtents[idx] + new Vector3(0.14f, 0.14f, 0.14f);

            float tMin = 0.05f;
            float tMax = maxDist;

            for (int axis = 0; axis < 3; axis++)
            {
                float o = origL[axis];
                float d = dirL[axis];
                float h = half[axis];
                if (Mathf.Abs(d) < 1e-6f)
                {
                    if (o < -h || o > h) return false;
                }
                else
                {
                    float invD = 1.0f / d;
                    float t1 = (-h - o) * invD;
                    float t2 = (h - o) * invD;
                    if (t1 > t2) (t1, t2) = (t2, t1);
                    if (t1 > tMin) tMin = t1;
                    if (t2 < tMax) tMax = t2;
                    if (tMin > tMax) return false;
                }
            }

            hitDist = tMin;
            return true;
        }

        public bool TryInspectAimedPostGeotechHud(Vector3 rayOrigin, Vector3 rayDir, float maxDist, out string hudText)
        {
            hudText = string.Empty;
            if (!TryRaycastAnyPiece(rayOrigin, rayDir, maxDist, out int idx, out _, out _, out _)) return false;
            ref readonly RigidStructurePiece p = ref _pieces[idx];
            if (p.Kind != RigidTimberPieceKind.Post) return false;
            ref readonly SoilEmbedProfile prof = ref _soilProfiles[idx];

            float minResKn = Mathf.Min(
                Mathf.Min(prof.ResistMomentPosX, prof.ResistMomentNegX),
                Mathf.Min(prof.ResistMomentPosZ, prof.ResistMomentNegZ)) / 1000f;
            bool unpacked = (p.Flags & 2) != 0;
            if (unpacked)
            {
                hudText = $"⛰️ DİREK TEMELİ (⚠️ AÇIK ÇUKUR: {prof.EmbedDepthM:F2}m) | [E] tuşu veya [4] Taş / [5] Toprak ile GÖM & KİLİTLE!";
                return true;
            }
            string soilTag = prof.HasStoneCollar != 0 ? "Taş Kama" : "Sıkıştırılmış Toprak";
            string statusTag = prof.LastDecision switch
            {
                SoilEmbedDecision.PlasticTilting => "🟡 EĞİLİYOR!",
                SoilEmbedDecision.GeotechnicalOverturn => "🔴 DEVRİLİR!",
                SoilEmbedDecision.WoodShaftFracture => "🔴 GÖVDE KIRILIR!",
                _ => (minResKn >= 25f ? "🟢 2-3 Kat Taşır" : (minResKn >= 4.5f ? "🟡 1 Kat Taşır" : "🔴 Çok Sığ!"))
            };
            hudText = $"⛰️ DİREK TEMELİ ({soilTag}) | Gömülme: {prof.EmbedDepthM:F2}m | Kapasite: {minResKn:F1} kN·m | {statusTag}";
            return true;
        }

        private void AttachRafterJoineryHardwareVisual(
            int pieceIdx,
            Vector3 eaveJointWorldPt,
            Vector3 ridgeJointWorldPt,
            Vector3? collarJointWorldPt,
            Material? sharedVoxelMat)
        {
            if ((uint)pieceIdx >= (uint)_pieceCount || _pieceRemoved[pieceIdx] != 0) return;
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;

            Vector3 pPos = ToUnityVec3(_pieces[pieceIdx].Position);
            Quaternion invRot = Quaternion.Inverse(ToUnityQuat(_pieces[pieceIdx].Rotation));
            _pieceRafterHardware[pieceIdx] = new PieceRafterHardwareRecord
            {
                HasHardware = 1,
                HasCollarPoint = (byte)(collarJointWorldPt.HasValue ? 1 : 0),
                EaveLocalPt = invRot * (eaveJointWorldPt - pPos),
                RidgeLocalPt = invRot * (ridgeJointWorldPt - pPos),
                CollarLocalPt = collarJointWorldPt.HasValue ? (invRot * (collarJointWorldPt.Value - pPos)) : Vector3.zero
            };

            if (_pieceVisuals[pieceIdx] == null)
            {
                MarkBakedPieceMutatedInPlace(pieceIdx);
                return;
            }

            SpawnOrRefreshRafterHardwareChildVisual(pieceIdx, _pieceVisuals[pieceIdx]!, sharedVoxelMat != null ? sharedVoxelMat : _lastSharedVoxelMat);
        }

        private void SpawnOrRefreshRafterHardwareChildVisual(int pieceIdx, GameObject parentGo, Material? sharedVoxelMat)
        {
            if (_pieceRafterHardware[pieceIdx].HasHardware == 0) return;
            Transform? existing = parentGo.transform.Find("RafterJoineryPins");
            if (existing != null)
            {
                existing.gameObject.SetActive(false);
                DestroyUnityObjectSafe(existing.gameObject);
            }

            _joineryHardwareScratch.Clear();
            EmitPieceRafterHardwareLocalTriangles(pieceIdx, _joineryHardwareScratch);
            if (_joineryHardwareScratch.Count == 0) return;

            GameObject hwGo = new GameObject("RafterJoineryPins");
            hwGo.transform.SetParent(parentGo.transform, false);
            Mesh hwMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_joineryHardwareScratch, $"Mesh_RafterHardware_{_pieces[pieceIdx].PieceId}");
            hwGo.AddComponent<MeshFilter>().sharedMesh = hwMesh;
            MeshRenderer mr = hwGo.AddComponent<MeshRenderer>();
            if (sharedVoxelMat != null) mr.sharedMaterial = sharedVoxelMat;
        }

        private void EmitPieceRafterHardwareLocalTriangles(int pieceIdx, List<FacetedVoxelTriangle> dst)
        {
            ref readonly PieceRafterHardwareRecord hw = ref _pieceRafterHardware[pieceIdx];
            if (hw.HasHardware == 0) return;

            static void EmitStrapAndPegLocal(List<FacetedVoxelTriangle> outTris, Vector3 lp, bool includeFiberLashing)
            {
                if (includeFiberLashing)
                {
                    EmitBox(outTris,
                        lp - new Vector3(0.155f, 0.055f, 0.135f),
                        lp + new Vector3(0.155f, 0.055f, 0.135f),
                        MaterialIdCatalog.ThatchTile);
                    EmitBox(outTris,
                        lp - new Vector3(0.125f, 0.085f, 0.155f),
                        lp + new Vector3(0.125f, 0.085f, 0.155f),
                        MaterialIdCatalog.StrawChinkingBundle);
                }
                EmitBox(outTris,
                    lp - new Vector3(0.04f, 0.18f, 0.04f),
                    lp + new Vector3(0.04f, 0.18f, 0.04f),
                    MaterialIdCatalog.OakWood);
            }

            EmitStrapAndPegLocal(dst, hw.EaveLocalPt, includeFiberLashing: true);
            EmitStrapAndPegLocal(dst, hw.RidgeLocalPt, includeFiberLashing: true);
            if (hw.HasCollarPoint != 0)
            {
                EmitStrapAndPegLocal(dst, hw.CollarLocalPt, includeFiberLashing: false);
            }
        }

        private static void EmitFastenerPinPinLocalTriangles(
            FastenerKind fastener,
            byte primaryMatId,
            List<FacetedVoxelTriangle> dst,
            bool isSunk = false)
        {
            byte mat = primaryMatId != 0 ? primaryMatId : fastener switch
            {
                FastenerKind.WroughtIronNail => MaterialIdCatalog.Steel,
                FastenerKind.PlantFiberLashing => MaterialIdCatalog.StrawChinkingBundle,
                FastenerKind.WetMortar => MaterialIdCatalog.LimeWashPlaster,
                _ => MaterialIdCatalog.OakWood
            };

            if (fastener == FastenerKind.WetMortar)
            {
                EmitBox(dst, new Vector3(-0.045f, -0.012f, -0.045f), new Vector3(0.045f, 0.010f, 0.045f), mat);
            }
            else if (fastener == FastenerKind.PlantFiberLashing)
            {
                EmitBox(dst, new Vector3(-0.055f, -0.014f, -0.018f), new Vector3(0.055f, 0.014f, 0.018f), mat);
                EmitBox(dst, new Vector3(-0.018f, -0.014f, -0.055f), new Vector3(0.018f, 0.014f, 0.055f), mat);
            }
            else if (fastener == FastenerKind.WroughtIronNail)
            {
                // Optimizasyon C: Ahsap icine gomulmus (SunkFlag != 0) civilerde gorunmeyen sap kutusunu atla,
                // yalnizca yuzey ustundeki +6..13mm gorunur demir civi basini uret (%50 ucgen tasarrufu).
                if (!isSunk)
                {
                    EmitBox(dst, new Vector3(-0.005f, -0.040f, -0.005f), new Vector3(0.005f, 0.004f, 0.005f), mat);
                }
                EmitBox(dst, new Vector3(-0.014f, 0.004f, -0.014f), new Vector3(0.014f, 0.011f, 0.014f), MaterialIdCatalog.IronOre);
            }
            else
            {
                if (!isSunk)
                {
                    EmitBox(dst, new Vector3(-0.009f, -0.040f, -0.009f), new Vector3(0.009f, 0.012f, 0.009f), mat);
                }
                else
                {
                    EmitBox(dst, new Vector3(-0.010f, 0.000f, -0.010f), new Vector3(0.010f, 0.012f, 0.010f), mat);
                }
            }
        }

        private void EmitPieceFastenerPinsLocalTriangles(int pieceIdx, List<FacetedVoxelTriangle> dst)
        {
            ref readonly PieceFastenerPinSet pinSet = ref _pieceFastenerPins[pieceIdx];
            int count = pinSet.Count;
            if (count <= 0) return;

            for (int p = 0; p < count; p++)
            {
                PieceFastenerPinRecord pin = pinSet.Get(p);
                Vector3 locNrm = pin.LocalNormal.sqrMagnitude > 1e-6f ? pin.LocalNormal.normalized : Vector3.up;
                bool isSunk = pin.SunkFlag != 0;
                float protrusion = isSunk ? 0f : WorldTargetDualHandIkSequencer.DefaultInitialProtrusionMeters;
                Vector3 pinOriginLocal = pin.LocalHeadPos + locNrm * protrusion;
                Quaternion pinRotLocal = Quaternion.FromToRotation(Vector3.up, locNrm);

                _joineryHardwareScratch.Clear();
                EmitFastenerPinPinLocalTriangles((FastenerKind)pin.FastenerKindByte, pin.MaterialId, _joineryHardwareScratch, isSunk: isSunk);
                AppendTransformedTriangles(_joineryHardwareScratch, pinOriginLocal, pinRotLocal, dst);
            }
        }

        private static void AppendTransformedTriangles(
            List<FacetedVoxelTriangle> src,
            Vector3 posOffset,
            Quaternion rot,
            List<FacetedVoxelTriangle> dst)
        {
            int count = src.Count;
            if (count == 0) return;
            Vector3 rx = rot * Vector3.right;
            Vector3 ry = rot * Vector3.up;
            Vector3 rz = rot * Vector3.forward;

            for (int i = 0; i < count; i++)
            {
                FacetedVoxelTriangle t = src[i];
                Vector3 v0 = posOffset + rx * t.V0.X + ry * t.V0.Y + rz * t.V0.Z;
                Vector3 v1 = posOffset + rx * t.V1.X + ry * t.V1.Y + rz * t.V1.Z;
                Vector3 v2 = posOffset + rx * t.V2.X + ry * t.V2.Y + rz * t.V2.Z;
                Vector3 n = rx * t.Normal.X + ry * t.Normal.Y + rz * t.Normal.Z;
                t.V0 = new SysVec3(v0.x, v0.y, v0.z);
                t.V1 = new SysVec3(v1.x, v1.y, v1.z);
                t.V2 = new SysVec3(v2.x, v2.y, v2.z);
                t.Normal = new SysVec3(n.x, n.y, n.z);
                dst.Add(t);
            }
        }

        private static FacetedVoxelTriangle[]? CopyTrianglesToArray(List<FacetedVoxelTriangle> tris)
        {
            if (tris == null || tris.Count == 0) return null;
            var arr = new FacetedVoxelTriangle[tris.Count];
            for (int i = 0; i < arr.Length; i++)
            {
                arr[i] = tris[i];
            }
            return arr;
        }

        private static void DestroyUnityObjectSafe(UnityEngine.Object? obj)
        {
            if (obj == null) return;
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(obj);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }

        private void DestroyPieceIndividualVisual(int idx)
        {
            if ((uint)idx >= (uint)_pieceVisuals.Length) return;
            GameObject? go = _pieceVisuals[idx];
            if (go == null) return;
            _pieceVisuals[idx] = null;
            go.SetActive(false);
            DestroyUnityObjectSafe(go);
        }

        private void MarkIslandDirty(int islandId)
        {
            _needsStaticReeval = true;
            if (islandId > 0)
            {
                _dirtyIslandIds.Add(islandId);
            }
            else
            {
                _reevalAllIslands = true;
            }
        }

        private static (int cx, int cz) ComputeBakedChunkCoord(SysVec3 pos)
        {
            return (Mathf.FloorToInt(pos.X / 16f), Mathf.FloorToInt(pos.Z / 16f));
        }

        private void UpsertPieceInSpatialIndex(int idx)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return;
            ref readonly RigidStructurePiece p = ref _pieces[idx];
            Vector3 he = _pieceHalfExtents[idx];
            Quaternion rot = ToUnityQuat(p.Rotation);
            Vector3 ax = rot * Vector3.right;
            Vector3 ay = rot * Vector3.up;
            Vector3 az = rot * Vector3.forward;
            float ex = Mathf.Abs(ax.x) * he.x + Mathf.Abs(ay.x) * he.y + Mathf.Abs(az.x) * he.z;
            float ey = Mathf.Abs(ax.y) * he.x + Mathf.Abs(ay.y) * he.y + Mathf.Abs(az.y) * he.z;
            float ez = Mathf.Abs(ax.z) * he.x + Mathf.Abs(ay.z) * he.y + Mathf.Abs(az.z) * he.z;
            SysVec3 ext = new SysVec3(ex, ey, ez);
            float halfHoriz = MathF.Max(ex, ez);
            if (halfHoriz > _maxIndexedPieceHalfExtXZ) _maxIndexedPieceHalfExtXZ = halfHoriz;
            SpatialIndex.UpsertPiece(idx, p.Position - ext, p.Position + ext);
        }

        private void MarkBakedChunkDirty(int cx, int cz)
        {
            (int cx, int cz) key = (cx, cz);
            _dirtyBakedChunks.Add(key);
            if (!_dirtyBakedChunkStampSec.ContainsKey(key))
            {
                _dirtyBakedChunkStampSec[key] = _bridgeElapsedTimeSec;
            }
        }

        private void ScheduleAsyncTimberColliderBake(int cx, int cz, BakedTimberChunkVisual bucket, Mesh mesh)
        {
            if (mesh == null || mesh.vertexCount < 3 || bucket.Collider == null) return;
            (int cx, int cz) key = (cx, cz);
            if (_pendingTimberColliderBakes.TryGetValue(key, out PendingTimberColliderBake prev))
            {
                if (prev.Mesh == mesh) return;
                prev.Handle.Complete();
                _pendingTimberColliderBakes.Remove(key);
            }
            JobHandle handle = HybridSurfaceNetsAndShapeMesher.ScheduleAsyncColliderBake(mesh);
            _pendingTimberColliderBakes[key] = new PendingTimberColliderBake
            {
                Handle = handle,
                Mesh = mesh,
                Bucket = bucket
            };
        }

        private void CompletePendingTimberColliderBakeForChunk(int cx, int cz)
        {
            (int cx, int cz) key = (cx, cz);
            if (_pendingTimberColliderBakes.TryGetValue(key, out PendingTimberColliderBake pending))
            {
                pending.Handle.Complete();
                _pendingTimberColliderBakes.Remove(key);
            }
        }

        private void CompleteAllPendingTimberColliderBakes()
        {
            if (_pendingTimberColliderBakes.Count == 0) return;
            foreach (KeyValuePair<(int cx, int cz), PendingTimberColliderBake> kv in _pendingTimberColliderBakes)
            {
                kv.Value.Handle.Complete();
            }
            _pendingTimberColliderBakes.Clear();
            _completedTimberColliderBakeKeysScratch.Clear();
        }

        private void PollPendingTimberColliderBakes()
        {
            if (_pendingTimberColliderBakes.Count == 0) return;
            _completedTimberColliderBakeKeysScratch.Clear();
            foreach (KeyValuePair<(int cx, int cz), PendingTimberColliderBake> kv in _pendingTimberColliderBakes)
            {
                if (kv.Value.Handle.IsCompleted)
                {
                    _completedTimberColliderBakeKeysScratch.Add(kv.Key);
                }
            }
            if (_completedTimberColliderBakeKeysScratch.Count == 0) return;

            bool hasPlayer = PlayerTransformRef != null;
            int pCx = 0, pCz = 0;
            if (hasPlayer)
            {
                Vector3 pPos = PlayerTransformRef!.position;
                pCx = Mathf.FloorToInt(pPos.x / 16f);
                pCz = Mathf.FloorToInt(pPos.z / 16f);
            }

            for (int k = 0; k < _completedTimberColliderBakeKeysScratch.Count; k++)
            {
                (int cx, int cz) key = _completedTimberColliderBakeKeysScratch[k];
                if (!_pendingTimberColliderBakes.TryGetValue(key, out PendingTimberColliderBake pending)) continue;
                _pendingTimberColliderBakes.Remove(key);
                pending.Handle.Complete();

                Mesh? expectedColMesh = pending.Bucket.ColliderMesh != null ? pending.Bucket.ColliderMesh : pending.Bucket.SharedMesh;
                if (pending.Bucket.Collider != null &&
                    pending.Bucket.ChunkGo != null &&
                    expectedColMesh == pending.Mesh &&
                    pending.Mesh != null)
                {
                    bool nearPlayer = !hasPlayer || (Mathf.Abs(key.cx - pCx) <= 1 && Mathf.Abs(key.cz - pCz) <= 1);
                    if (nearPlayer)
                    {
                        pending.Bucket.Collider.sharedMesh = null;
                        pending.Bucket.Collider.sharedMesh = pending.Mesh;
                        pending.Bucket.Collider.enabled = true;
                    }
                    else
                    {
                        pending.Bucket.Collider.enabled = false;
                    }
                }
            }
        }

        private void MarkBakedPieceMutatedInPlace(int idx)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return;
            UpsertPieceInSpatialIndex(idx);
            if (_pieceIsInBakedChunk[idx] != 0)
            {
                MarkBakedChunkDirty(_pieceBakedChunkCx[idx], _pieceBakedChunkCz[idx]);
            }
            (int cx, int cz) = ComputeBakedChunkCoord(_pieces[idx].Position);
            _pieceBakedChunkCx[idx] = cx;
            _pieceBakedChunkCz[idx] = cz;
            if (!ShouldPieceUseIndividualDynamicVisual(idx))
            {
                _pieceIsInBakedChunk[idx] = 1;
                MarkBakedChunkDirty(cx, cz);
            }
        }

        private void MarkPieceRemovedAndCleanupVisual(int idx)
        {
            if ((uint)idx >= (uint)_pieceCount) return;
            bool wasLive = _pieceRemoved[idx] == 0;
            bool wasNotifiedAnchored = _pieceAnchoredNotified[idx] != 0;
            bool wasPlayerModifiedSettlementAnchored = (_pieceSettlementFlags[idx] & 2) != 0 && _pieces[idx].State == RigidTimberState.StaticAnchored;
            SysVec3 prevPos = _pieces[idx].Position;
            RigidTimberPieceKind prevKind = _pieces[idx].Kind;
            _pieceAnchoredNotified[idx] = 0;
            SpatialIndex.RemovePiece(idx);
            UnregisterActiveDynamicPiece(idx);
            _pieceIdToIdx.Remove(_pieces[idx].PieceId);
            for (int a = 0; a < _swingInAnims.Length; a++)
            {
                if (_swingInAnims[a].Active && _swingInAnims[a].PieceIndex == idx)
                {
                    _swingInAnims[a].Active = false;
                }
            }
            if (_pieceIsInBakedChunk[idx] != 0)
            {
                _dirtyBakedChunks.Add((_pieceBakedChunkCx[idx], _pieceBakedChunkCz[idx]));
                _pieceIsInBakedChunk[idx] = 0;
            }
            else if (wasLive)
            {
                (int cx, int cz) = ComputeBakedChunkCoord(_pieces[idx].Position);
                _dirtyBakedChunks.Add((cx, cz));
            }
            _pieces[idx].Position = new SysVec3(_pieces[idx].Position.X, -10000f, _pieces[idx].Position.Z);
            _pieces[idx].InvMass = 0f;
            _pieceRemoved[idx] = 1;
            _pieceSettlementFlags[idx] = 0;
            _pieceSettleAccumSec[idx] = 0f;
            _pieceDynamicAgeSec[idx] = 0f;
            _pieceCustomLocalTris[idx] = null;
            _pieceFastenerPins[idx] = default;
            _pieceRafterHardware[idx] = default;
            ResetPieceStructuralMetadataSlot(idx);
            DestroyPieceIndividualVisual(idx);
            if (wasLive)
            {
                if (_livePieceCount > 0) _livePieceCount--;
                _freePieceSlots.Push(idx);
                OnSupportPieceBrokenOrRemoved?.Invoke(idx, _pieces[idx].PieceId);
                InteriorControllerRef?.NotifySupportPieceBroken(idx);
                if (wasNotifiedAnchored || wasPlayerModifiedSettlementAnchored)
                {
                    RaiseWorldPieceDemolished(prevPos.X, prevPos.Y, prevPos.Z, prevKind);
                }
            }
        }

        private void SyncPieceAnchoredNotification(int idx)
        {
            if ((uint)idx >= (uint)_pieceCount) return;
            if (_pieceRemoved[idx] != 0)
            {
                if (_pieceAnchoredNotified[idx] != 0)
                {
                    _pieceAnchoredNotified[idx] = 0;
                    SysVec3 p = _pieces[idx].Position;
                    RaiseWorldPieceDemolished(p.X, p.Y, p.Z, _pieces[idx].Kind);
                }
                return;
            }

            bool isUntouchedSettlement = (_pieceSettlementFlags[idx] & 1) != 0 && (_pieceSettlementFlags[idx] & 2) == 0;
            bool isAnchored = _pieces[idx].State == RigidTimberState.StaticAnchored;
            if (isAnchored && _pieceAnchoredNotified[idx] == 0)
            {
                if (!isUntouchedSettlement)
                {
                    _pieceAnchoredNotified[idx] = 1;
                    SysVec3 p = _pieces[idx].Position;
                    RaiseWorldPieceAnchored(p.X, p.Y, p.Z, _pieces[idx].Kind);
                }
            }
            else if (!isAnchored && _pieceAnchoredNotified[idx] != 0)
            {
                _pieceAnchoredNotified[idx] = 0;
                SysVec3 p = _pieces[idx].Position;
                OnSupportPieceBrokenOrRemoved?.Invoke(idx, _pieces[idx].PieceId);
                InteriorControllerRef?.NotifySupportPieceBroken(idx);
                RaiseWorldPieceDemolished(p.X, p.Y, p.Z, _pieces[idx].Kind);
            }
        }

        private void SyncAllPieceAnchoredNotifications()
        {
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                bool isUntouchedSettlement = (_pieceSettlementFlags[i] & 1) != 0 && (_pieceSettlementFlags[i] & 2) == 0;
                if (isUntouchedSettlement && _pieceAnchoredNotified[i] == 0) continue;
                SyncPieceAnchoredNotification(i);
            }
        }

        private bool HasActiveSwingInAnim(int pieceIdx)
        {
            for (int a = 0; a < _swingInAnims.Length; a++)
            {
                if (_swingInAnims[a].Active && _swingInAnims[a].PieceIndex == pieceIdx)
                {
                    return true;
                }
            }
            return false;
        }

        public bool ShouldPieceUseIndividualDynamicVisual(int idx)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0)
                return false;
            RigidTimberState st = _pieces[idx].State;
            if (st == RigidTimberState.DynamicActive || st == RigidTimberState.PendingFastening)
                return true;
            if (HasActiveSwingInAnim(idx))
                return true;
            return false;
        }

        /// <summary>
        /// Kemer tasi (ArchVoussoir / ArchKeystone) veya yontma tas (Ashlar) parcasi icin 0-VRAM Color32 yamuk/pahli prizmayi
        /// _pieceCustomLocalTris[idx] uzerine piser ve ShapeKind = 2 olarak isaretler.
        /// </summary>
        public void BakeCustomArchOrAshlarMesh(int idx)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return;
            RigidTimberPieceKind kind = _pieces[idx].Kind;
            byte matId = _pieceMaterialIds[idx] != 0 ? _pieceMaterialIds[idx] : MaterialIdCatalog.CutAshlarStone;
            _meshScratch.Clear();
            EmitArchWedgeOrAshlarCustomTris(kind, _pieceHalfExtents[idx], matId, _pieceMortarType[idx], _meshScratch);
            _pieceCustomLocalTris[idx] = CopyTrianglesToArray(_meshScratch);
            _pieceGeometryShapeKind[idx] = 2;
            if (_pieceVisuals[idx] != null)
            {
                var mf = _pieceVisuals[idx]!.GetComponent<MeshFilter>();
                if (mf != null)
                {
                    mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"MasonryCustom_{_pieces[idx].PieceId}");
                }
            }
            else
            {
                MarkBakedPieceMutatedInPlace(idx);
            }
        }

        private static void EmitArchWedgeOrAshlarCustomTris(
            RigidTimberPieceKind kind,
            Vector3 he,
            byte matId,
            byte mortarType,
            List<FacetedVoxelTriangle> dst)
        {
            float xH = Mathf.Max(0.04f, he.x);
            float yH = Mathf.Max(0.04f, he.y);
            float zH = Mathf.Max(0.04f, he.z);

            if (kind is RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone)
            {
                float yBot = Mathf.Max(0.04f, yH * (kind == RigidTimberPieceKind.ArchKeystone ? 0.78f : 0.84f));
                float yTop = Mathf.Max(yBot + 0.01f, yH * (kind == RigidTimberPieceKind.ArchKeystone ? 1.16f : 1.04f));

                Vector3 b0 = new Vector3(-xH, -yBot, -zH);
                Vector3 b1 = new Vector3( xH, -yBot, -zH);
                Vector3 b2 = new Vector3( xH,  yBot, -zH);
                Vector3 b3 = new Vector3(-xH,  yBot, -zH);

                Vector3 t0 = new Vector3(-xH, -yTop,  zH);
                Vector3 t1 = new Vector3( xH, -yTop,  zH);
                Vector3 t2 = new Vector3( xH,  yTop,  zH);
                Vector3 t3 = new Vector3(-xH,  yTop,  zH);

                EmitQuadOutward(dst, b0, b1, b2, b3, Vector3.back, matId);
                EmitQuadOutward(dst, t0, t3, t2, t1, Vector3.forward, matId);
                EmitQuadOutward(dst, b0, b3, t3, t0, Vector3.left, matId);
                EmitQuadOutward(dst, b2, b1, t1, t2, Vector3.right, matId);

                Vector3 nNegY = Vector3.Cross(t0 - b0, b1 - b0);
                if (nNegY.y > 0f) nNegY = -nNegY;
                EmitQuadOutward(dst, b0, t0, t1, b1, nNegY.sqrMagnitude > 1e-6f ? nNegY.normalized : Vector3.down, matId);

                Vector3 nPosY = Vector3.Cross(t3 - b3, b2 - b3);
                if (nPosY.y < 0f) nPosY = -nPosY;
                EmitQuadOutward(dst, b2, t2, t3, b3, nPosY.sqrMagnitude > 1e-6f ? nPosY.normalized : Vector3.up, matId);

                if (mortarType != 0)
                {
                    byte mortarMat = MaterialIdCatalog.LimeWashPlaster;
                    float mxH = xH + 0.003f;
                    EmitQuadOutward(dst,
                        new Vector3(-mxH, -yBot - 0.012f, -zH * 0.92f),
                        new Vector3(-mxH, -yTop - 0.012f,  zH * 0.92f),
                        new Vector3(-mxH, -yTop + 0.008f,  zH * 0.92f),
                        new Vector3(-mxH, -yBot + 0.008f, -zH * 0.92f),
                        Vector3.left, mortarMat);
                    EmitQuadOutward(dst,
                        new Vector3(mxH, -yBot + 0.008f, -zH * 0.92f),
                        new Vector3(mxH, -yTop + 0.008f,  zH * 0.92f),
                        new Vector3(mxH, -yTop - 0.012f,  zH * 0.92f),
                        new Vector3(mxH, -yBot - 0.012f, -zH * 0.92f),
                        Vector3.right, mortarMat);
                }
                return;
            }

            // Ashlar / MasonryBlock pahli kesme tas prizma + harc derzi seridi
            float bevel = Mathf.Min(0.014f, Mathf.Min(xH, Mathf.Min(yH, zH)) * 0.15f);
            Vector3 coreHe = new Vector3(xH - bevel * 0.35f, yH - bevel * 0.35f, zH - bevel * 0.35f);
            EmitBox(dst, -coreHe, coreHe, matId);
            if (mortarType != 0)
            {
                EmitBox(
                    dst,
                    new Vector3(-xH * 0.96f, -yH, -zH),
                    new Vector3(xH * 0.96f, yH, -zH + Mathf.Min(0.025f, zH * 0.20f)),
                    MaterialIdCatalog.LimeWashPlaster);
            }
        }

        private void EmitPieceCompleteLocalTriangles(int idx, List<FacetedVoxelTriangle> dst, bool includeHardwareAndPins)
        {
            bool isPlasterOrPaintedWall =
                (_pieces[idx].Kind == RigidTimberPieceKind.MasonryBlock || _pieces[idx].Kind == RigidTimberPieceKind.ConcreteElement) &&
                (_wallPlasterStage[idx] >= (byte)WallPlasterStage.ClayStrawPlasterWet || _piecePaintColorId[idx] > 0);

            FacetedVoxelTriangle[]? customTris = _pieceCustomLocalTris[idx];
            if (_pieceGeometryShapeKind[idx] == 2)
            {
                if (customTris != null && customTris.Length > 0)
                {
                    for (int t = 0; t < customTris.Length; t++)
                    {
                        dst.Add(customTris[t]);
                    }
                }
                else if (_pieces[idx].Kind is RigidTimberPieceKind.ArchVoussoir
                    or RigidTimberPieceKind.ArchKeystone
                    or RigidTimberPieceKind.MasonryBlock)
                {
                    byte matId = _pieceMaterialIds[idx] != 0 ? _pieceMaterialIds[idx] : MaterialIdCatalog.CutAshlarStone;
                    EmitArchWedgeOrAshlarCustomTris(_pieces[idx].Kind, _pieceHalfExtents[idx], matId, _pieceMortarType[idx], dst);
                }

                if (isPlasterOrPaintedWall)
                {
                    EmitWallPlasterCoatBox(dst, _pieceHalfExtents[idx], 0f, (WallPlasterStage)_wallPlasterStage[idx], _piecePaintColorId[idx]);
                }
            }
            else if (_pieceGeometryShapeKind[idx] == 1)
            {
                Vector3 he = _pieceHalfExtents[idx];
                byte matId = _pieceMaterialIds[idx] != 0 ? _pieceMaterialIds[idx] : MaterialIdCatalog.WoodPlank;
                float fillRatio = (_pieces[idx].Kind == RigidTimberPieceKind.ConcreteElement || _pieceMortarType[idx] == (byte)MortarType.PortlandConcrete)
                    ? Mathf.Clamp(_pieceFillRatio01[idx], 0.20f, 1.0f)
                    : 1.0f;
                float yMin = -he.y;
                float yMax = fillRatio < 0.999f ? (-he.y + (he.y * 2f) * fillRatio) : he.y;

                int strips = Math.Clamp((int)_plankStripCount[idx], 1, 8);
                if (strips <= 1)
                {
                    EmitBox(dst, new Vector3(-he.x, yMin, -he.z), new Vector3(he.x, yMax, he.z), matId);
                }
                else
                {
                    float fullW = he.x * 2f;
                    float singleW = fullW / strips;
                    for (int s = 0; s < strips; s++)
                    {
                        float x0 = -he.x + s * singleW + 0.004f;
                        float x1 = -he.x + (s + 1) * singleW - 0.004f;
                        EmitBox(dst, new Vector3(x0, yMin, -he.z), new Vector3(x1, yMax, he.z), matId);
                    }
                }
                if (isPlasterOrPaintedWall)
                {
                    Vector3 coatHe = new Vector3(he.x, Mathf.Max(0.02f, (yMax - yMin) * 0.5f), he.z);
                    EmitWallPlasterCoatBox(dst, coatHe, (yMin + yMax) * 0.5f, (WallPlasterStage)_wallPlasterStage[idx], _piecePaintColorId[idx]);
                }
                if ((_interiorRoleFlags[idx] & 1) != 0)
                {
                    EmitBox(dst, new Vector3(-he.x + 0.04f, he.y, -he.z + 0.04f), new Vector3(he.x - 0.04f, he.y + 0.14f, he.z - 0.04f), MaterialIdCatalog.ThatchTile);
                }
                if ((_interiorRoleFlags[idx] & 4) != 0)
                {
                    EmitBox(dst, new Vector3(-he.x, -he.y - 0.14f, -he.z - 0.10f), new Vector3(he.x, -he.y - 0.02f, -he.z + 0.10f), MaterialIdCatalog.WoodPlank);
                }
            }
            else
            {
                ref readonly RigidStructurePiece piece = ref _pieces[idx];
                float r = piece.DiameterM * 0.5f;
                float halfL = piece.LengthM * 0.5f;
                byte matId = _pieceMaterialIds[idx] != 0 ? _pieceMaterialIds[idx] : MaterialIdCatalog.OakWood;
                EmitCarvedLogPrism(dst, r, -halfL, halfL, matId, in _carpentryProfiles[idx]);
                if (_wallPlasterStage[idx] >= (byte)WallPlasterStage.ClayStrawPlasterWet || _piecePaintColorId[idx] > 0)
                {
                    EmitWallPlasterCoat(dst, r, -halfL, halfL, (WallPlasterStage)_wallPlasterStage[idx], _piecePaintColorId[idx]);
                }
            }

            if (includeHardwareAndPins)
            {
                if (_pieceRafterHardware[idx].HasHardware != 0)
                {
                    EmitPieceRafterHardwareLocalTriangles(idx, dst);
                }
                if (_pieceFastenerPins[idx].Count > 0)
                {
                    EmitPieceFastenerPinsLocalTriangles(idx, dst);
                }
            }
        }

        private GameObject InstantiateIndividualPieceVisual(int idx, Material? sharedVoxelMat)
        {
            ref readonly RigidStructurePiece p = ref _pieces[idx];
            Material? useMat = sharedVoxelMat != null ? sharedVoxelMat : _lastSharedVoxelMat;
            Vector3 worldPos = ToUnityVec3(p.Position);
            Quaternion worldRot = ToUnityQuat(p.Rotation);

            GameObject go = new GameObject($"RigidTimber_{p.Kind}_{p.PieceId}");
            go.transform.position = worldPos;
            go.transform.rotation = worldRot;

            _meshScratch.Clear();
            EmitPieceCompleteLocalTriangles(idx, _meshScratch, includeHardwareAndPins: false);
            Mesh mesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"TimberDyn_{p.PieceId}");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (useMat != null) mr.sharedMaterial = useMat;

            if (_pieceGeometryShapeKind[idx] == 0)
            {
                CapsuleCollider cc = go.AddComponent<CapsuleCollider>();
                cc.direction = 1;
                cc.center = Vector3.zero;
                cc.radius = Mathf.Max(0.02f, p.DiameterM * 0.5f);
                cc.height = Mathf.Max(p.DiameterM, p.LengthM);
            }
            else
            {
                Vector3 half = _pieceHalfExtents[idx];
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.center = Vector3.zero;
                bc.size = new Vector3(
                    Mathf.Max(0.02f, half.x * 2f),
                    Mathf.Max(0.02f, half.y * 2f),
                    Mathf.Max(0.02f, half.z * 2f));
            }

            if (_pieceRafterHardware[idx].HasHardware != 0)
            {
                SpawnOrRefreshRafterHardwareChildVisual(idx, go, useMat);
            }

            int pinCount = _pieceFastenerPins[idx].Count;
            for (int c = 0; c < pinCount; c++)
            {
                PieceFastenerPinRecord pin = _pieceFastenerPins[idx].Get(c);
                Vector3 wHead = worldPos + (worldRot * pin.LocalHeadPos);
                Vector3 wNrm = worldRot * (pin.LocalNormal.sqrMagnitude > 1e-6f ? pin.LocalNormal.normalized : Vector3.up);
                GameObject pinGo = SpawnSingleFastenerPinVisual(go, wHead, wNrm, (FastenerKind)pin.FastenerKindByte, useMat);
                if (pin.SunkFlag != 0)
                {
                    pinGo.transform.position = wHead;
                }
            }

            return go;
        }

        private void SyncPieceVisualLifecycle(int idx, Material? sharedVoxelMat = null)
        {
            if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) return;
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            UpsertPieceInSpatialIndex(idx);

            if (ShouldPieceUseIndividualDynamicVisual(idx))
            {
                if (_pieceIsInBakedChunk[idx] != 0)
                {
                    MarkBakedChunkDirty(_pieceBakedChunkCx[idx], _pieceBakedChunkCz[idx]);
                    _pieceIsInBakedChunk[idx] = 0;
                }
                if (_pieceVisuals[idx] == null)
                {
                    _pieceSettleAccumSec[idx] = 0f;
                    _pieceVisuals[idx] = InstantiateIndividualPieceVisual(idx, sharedVoxelMat != null ? sharedVoxelMat : _lastSharedVoxelMat);
                }
            }
            else
            {
                if (_pieceVisuals[idx] != null)
                {
                    DestroyPieceIndividualVisual(idx);
                }
                (int cx, int cz) = ComputeBakedChunkCoord(_pieces[idx].Position);
                if (_pieceIsInBakedChunk[idx] == 0)
                {
                    _pieceBakedChunkCx[idx] = cx;
                    _pieceBakedChunkCz[idx] = cz;
                    _pieceIsInBakedChunk[idx] = 1;
                    MarkBakedChunkDirty(cx, cz);
                }
                else if (_pieceBakedChunkCx[idx] != cx || _pieceBakedChunkCz[idx] != cz)
                {
                    MarkBakedChunkDirty(_pieceBakedChunkCx[idx], _pieceBakedChunkCz[idx]);
                    _pieceBakedChunkCx[idx] = cx;
                    _pieceBakedChunkCz[idx] = cz;
                    MarkBakedChunkDirty(cx, cz);
                }
            }
        }

        private void SyncAllPieceVisualLifecycles(Material? sharedVoxelMat = null)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                SyncPieceVisualLifecycle(i, _lastSharedVoxelMat);
            }
        }

        public void FlushDirtyStaticTimberChunks(Material? sharedVoxelMat = null, int maxChunksBudget = int.MaxValue)
        {
            if (sharedVoxelMat != null)
            {
                _lastSharedVoxelMat = sharedVoxelMat;
            }
            if (_dirtyBakedChunks.Count == 0 || maxChunksBudget <= 0) return;

            Material? useMat = sharedVoxelMat != null ? sharedVoxelMat : _lastSharedVoxelMat;
            _dirtyBakedChunksScratch.Clear();
            foreach ((int cx, int cz) key in _dirtyBakedChunks)
            {
                _dirtyBakedChunksScratch.Add(key);
            }
            _dirtyBakedChunks.Clear();

            bool useDebounce = maxChunksBudget < int.MaxValue;
            int processed = 0;
            for (int k = 0; k < _dirtyBakedChunksScratch.Count; k++)
            {
                (int cx, int cz) key = _dirtyBakedChunksScratch[k];
                if (processed >= maxChunksBudget)
                {
                    _dirtyBakedChunks.Add(key);
                    continue;
                }
                if (useDebounce &&
                    _dirtyBakedChunkStampSec.TryGetValue(key, out float stampSec) &&
                    (_bridgeElapsedTimeSec - stampSec) < DirtyBakedChunkDebounceSec)
                {
                    _dirtyBakedChunks.Add(key);
                    continue;
                }
                _dirtyBakedChunkStampSec.Remove(key);
                RebuildSingleBakedTimberChunk(key.cx, key.cz, useMat);
                processed++;
            }
        }

        private void RebuildSingleBakedTimberChunk(int cx, int cz, Material? useMat)
        {
            _chunkBakeTriScratch.Clear();
            _chunkBakeColliderTriScratch.Clear();
            int bakedPiecesInChunk = 0;
            Vector3 chunkOrigin = new Vector3(cx * 16f, 0f, cz * 16f);

            // Hata A duzeltmesi: 3x3=9 chunk tarayan +-0.5f QueryAabbXZ yerine YALNIZCA hedef (cx, cz) kovasini cek
            int singleChunkCand = -1;
            bool useSpatial = false;
            if (SpatialIndex.IndexedPieceCount > 0)
            {
                int bucketCount = SpatialIndex.GetSingleChunkBucketCount(cx, cz);
                if (bucketCount > _bakeChunkSpatialScratch.Length)
                {
                    int newCap = _bakeChunkSpatialScratch.Length;
                    while (newCap < bucketCount) newCap *= 2;
                    Array.Resize(ref _bakeChunkSpatialScratch, newCap);
                }
                singleChunkCand = SpatialIndex.QuerySingleChunk(cx, cz, _bakeChunkSpatialScratch);
                useSpatial = true;
            }
            int bakeLoopLimit = useSpatial ? singleChunkCand : _pieceCount;

            Transform? viewRef = PlayerTransformRef != null
                ? PlayerTransformRef
                : (UnityEngine.Camera.main != null ? UnityEngine.Camera.main.transform : null);
            bool hasPlayer = viewRef != null;
            int pCx = 0, pCz = 0;
            if (hasPlayer)
            {
                Vector3 pPos = viewRef!.position;
                pCx = Mathf.FloorToInt(pPos.x / 16f);
                pCz = Mathf.FloorToInt(pPos.z / 16f);
            }
            // Hata B duzeltmesi: Global <= 600 esigi kaldirildi.
            // Oyuncu/santiye parcalari HER ZAMAN civi & donanim uretir; yerlesim parcalari <= 2 chunk (<= 32m) icinde uretir.
            bool isNearPlayerForSettlementPins = !hasPlayer || (Mathf.Abs(cx - pCx) <= 2 && Mathf.Abs(cz - pCz) <= 2);

            float chunkMinX = cx * 16f;
            float chunkMaxX = (cx + 1) * 16f;
            float chunkMinZ = cz * 16f;
            float chunkMaxZ = (cz + 1) * 16f;

            int outOfChunkSpatialIndices = 0;
            int playerPieces = 0;
            int expectedPlayerPins = 0;
            int emittedPlayerPins = 0;
            int expectedTotalPins = 0;
            int emittedTotalPins = 0;
            int emittedRafterHwPieces = 0;
            bool hasSettlementPiecesWithPins = false;

            for (int k = 0; k < bakeLoopLimit; k++)
            {
                int i = useSpatial ? _bakeChunkSpatialScratch[k] : k;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;

                if (useSpatial)
                {
                    // Mekansal kova tutarlilik kontrolu: donen her parca AABB'si gercekten bu (cx, cz) chunk'ina temas etmeli
                    ref readonly RigidStructurePiece sp = ref _pieces[i];
                    Vector3 he = _pieceHalfExtents[i];
                    float maxExt = Mathf.Max(he.x, Mathf.Max(he.y, he.z)) * 1.75f + 0.05f;
                    if ((sp.Position.X + maxExt) < chunkMinX || (sp.Position.X - maxExt) > chunkMaxX ||
                        (sp.Position.Z + maxExt) < chunkMinZ || (sp.Position.Z - maxExt) > chunkMaxZ)
                    {
                        outOfChunkSpatialIndices++;
                    }
                }

                if (ShouldPieceUseIndividualDynamicVisual(i)) continue;
                (int pcx, int pcz) = ComputeBakedChunkCoord(_pieces[i].Position);
                if (pcx != cx || pcz != cz) continue;

                _pieceBakedChunkCx[i] = cx;
                _pieceBakedChunkCz[i] = cz;
                _pieceIsInBakedChunk[i] = 1;

                bool isSettlementPiece = (_pieceSettlementFlags[i] & 1) != 0;
                bool pieceIncludePins = !isSettlementPiece || isNearPlayerForSettlementPins;
                int piecePinCount = _pieceFastenerPins[i].Count;
                bool pieceHasRafterHw = _pieceRafterHardware[i].HasHardware != 0;

                if (!isSettlementPiece)
                {
                    playerPieces++;
                    expectedPlayerPins += piecePinCount;
                }
                else if (piecePinCount > 0 || pieceHasRafterHw)
                {
                    hasSettlementPiecesWithPins = true;
                }
                expectedTotalPins += piecePinCount;

                // Govde ucgenlerini hem gorsel mesh'e hem de temiz/hafif collider mesh'e ekle
                _pieceLocalTriScratch.Clear();
                EmitPieceCompleteLocalTriangles(i, _pieceLocalTriScratch, includeHardwareAndPins: false);
                Vector3 localOffset = ToUnityVec3(_pieces[i].Position) - chunkOrigin;
                Quaternion pieceRot = ToUnityQuat(_pieces[i].Rotation);
                AppendTransformedTriangles(_pieceLocalTriScratch, localOffset, pieceRot, _chunkBakeTriScratch);
                AppendTransformedTriangles(_pieceLocalTriScratch, localOffset, pieceRot, _chunkBakeColliderTriScratch);

                // Demir civi baslari ve mertek donanimini yalnizca gorsel mesh'e ekle (collider temiz kalir!)
                if (pieceIncludePins && (pieceHasRafterHw || piecePinCount > 0))
                {
                    _pieceLocalTriScratch.Clear();
                    if (pieceHasRafterHw)
                    {
                        EmitPieceRafterHardwareLocalTriangles(i, _pieceLocalTriScratch);
                        emittedRafterHwPieces++;
                    }
                    if (piecePinCount > 0)
                    {
                        EmitPieceFastenerPinsLocalTriangles(i, _pieceLocalTriScratch);
                        emittedTotalPins += piecePinCount;
                        if (!isSettlementPiece)
                        {
                            emittedPlayerPins += piecePinCount;
                        }
                    }
                    AppendTransformedTriangles(_pieceLocalTriScratch, localOffset, pieceRot, _chunkBakeTriScratch);
                }

                bakedPiecesInChunk++;
            }

            bool nailContractFailed =
                (playerPieces > 0 && emittedPlayerPins < expectedPlayerPins) ||
                (isNearPlayerForSettlementPins && emittedTotalPins < expectedTotalPins) ||
                outOfChunkSpatialIndices > 0;
            if (nailContractFailed)
            {
                Debug.LogWarning(
                    $"[NAIL-CONTRACT][FAIL] chunk=({cx},{cz}) piecesInChunk={bakedPiecesInChunk} singleChunkCand={(useSpatial ? singleChunkCand : bakedPiecesInChunk)} " +
                    $"outOfChunkSpatial={outOfChunkSpatialIndices} playerPieces={playerPieces} nearPlayer={isNearPlayerForSettlementPins} " +
                    $"expectedPlayerPins={expectedPlayerPins} emittedPlayerPins={emittedPlayerPins} " +
                    $"expectedTotalPins={expectedTotalPins} emittedTotalPins={emittedTotalPins}");
            }
            else if (bakedPiecesInChunk > 0 && (playerPieces > 0 || (isNearPlayerForSettlementPins && expectedTotalPins > 0)))
            {
                Debug.Log(
                    $"[NAIL-CONTRACT][PASS] chunk=({cx},{cz}) piecesInChunk={bakedPiecesInChunk} singleChunkCand={(useSpatial ? singleChunkCand : bakedPiecesInChunk)} " +
                    $"playerPieces={playerPieces} nearPlayer={isNearPlayerForSettlementPins} " +
                    $"expectedPlayerPins={expectedPlayerPins} emittedPlayerPins={emittedPlayerPins} " +
                    $"expectedTotalPins={expectedTotalPins} emittedTotalPins={emittedTotalPins}");
            }

            if (bakedPiecesInChunk == 0 || _chunkBakeTriScratch.Count == 0)
            {
                DestroyBakedChunkBucket(cx, cz);
                return;
            }

            if (_bakedTimberChunksRoot == null)
            {
                GameObject? existingRoot = GameObject.Find("09_BakedTimberChunksRoot");
                if (existingRoot == null)
                {
                    existingRoot = new GameObject("09_BakedTimberChunksRoot");
                }
                _bakedTimberChunksRoot = existingRoot.transform;
            }

            if (!_bakedChunks.TryGetValue((cx, cz), out BakedTimberChunkVisual? bucket) || bucket.ChunkGo == null)
            {
                GameObject chunkGo = new GameObject($"ChunkStaticTimber_{cx}_{cz}");
                chunkGo.transform.SetParent(_bakedTimberChunksRoot, false);
                chunkGo.transform.position = chunkOrigin;
                chunkGo.transform.rotation = Quaternion.identity;

                MeshFilter mf = chunkGo.AddComponent<MeshFilter>();
                MeshRenderer mr = chunkGo.AddComponent<MeshRenderer>();
                if (useMat != null) mr.sharedMaterial = useMat;
                MeshCollider mc = chunkGo.AddComponent<MeshCollider>();
                mc.cookingOptions |= MeshColliderCookingOptions.UseFastMidphase;

                bucket = new BakedTimberChunkVisual
                {
                    Cx = cx,
                    Cz = cz,
                    ChunkGo = chunkGo,
                    Filter = mf,
                    Renderer = mr,
                    Collider = mc,
                    SharedMesh = null,
                    ColliderMesh = null,
                    BakedPieceCount = 0,
                    BakedSettlementPinsIncluded = false,
                    HasSettlementPiecesWithPins = false
                };
                _bakedChunks[(cx, cz)] = bucket;
            }

            CompletePendingTimberColliderBakeForChunk(cx, cz);
            string meshName = bucket.SharedMesh != null ? bucket.SharedMesh.name : $"BakedTimberChunk_{cx}_{cz}";
            Mesh sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_chunkBakeTriScratch, meshName, bucket.SharedMesh);
            bucket.SharedMesh = sharedMesh;
            bucket.BakedPieceCount = bakedPiecesInChunk;
            bucket.BakedSettlementPinsIncluded = isNearPlayerForSettlementPins;
            bucket.HasSettlementPiecesWithPins = hasSettlementPiecesWithPins;

            Mesh colliderTargetMesh = sharedMesh;
            bool hasSeparatePinsOrHw = (emittedTotalPins > 0 || emittedRafterHwPieces > 0) && _chunkBakeColliderTriScratch.Count > 0;
            if (hasSeparatePinsOrHw)
            {
                string colMeshName = bucket.ColliderMesh != null ? bucket.ColliderMesh.name : $"BakedTimberChunkCol_{cx}_{cz}";
                Mesh colMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_chunkBakeColliderTriScratch, colMeshName, bucket.ColliderMesh);
                bucket.ColliderMesh = colMesh;
                colliderTargetMesh = colMesh;
            }
            else if (bucket.ColliderMesh != null)
            {
                if (bucket.ColliderMesh != bucket.SharedMesh)
                {
                    if (bucket.Collider != null && bucket.Collider.sharedMesh == bucket.ColliderMesh)
                    {
                        bucket.Collider.sharedMesh = null;
                    }
                    DestroyUnityObjectSafe(bucket.ColliderMesh);
                }
                bucket.ColliderMesh = null;
            }

            if (bucket.Filter != null)
            {
                bucket.Filter.sharedMesh = sharedMesh;
            }
            if (bucket.Renderer != null)
            {
                if (useMat != null && bucket.Renderer.sharedMaterial != useMat)
                {
                    bucket.Renderer.sharedMaterial = useMat;
                }
                bool withinRenderRange = true;
                if (hasPlayer)
                {
                    Vector3 pPosR = viewRef!.position;
                    float rdx = (cx + 0.5f) * 16f - pPosR.x;
                    float rdz = (cz + 0.5f) * 16f - pPosR.z;
                    withinRenderRange = (rdx * rdx + rdz * rdz) <= (BakedChunkActiveRenderRadiusM * BakedChunkActiveRenderRadiusM);
                }
                if (bucket.Renderer.enabled != withinRenderRange)
                {
                    bucket.Renderer.enabled = withinRenderRange;
                }
                var targetShadow = (!hasPlayer || (Mathf.Abs(cx - pCx) <= 2 && Mathf.Abs(cz - pCz) <= 2))
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                if (bucket.Renderer.shadowCastingMode != targetShadow)
                {
                    bucket.Renderer.shadowCastingMode = targetShadow;
                }
            }
            if (bucket.Collider != null)
            {
                bool nearPlayer = !hasPlayer || (Mathf.Abs(cx - pCx) <= 1 && Mathf.Abs(cz - pCz) <= 1);
                if (nearPlayer)
                {
                    // Faz M2: Ana thread senkron PhysX BVH pisirmesini kaldir — arka plan Burst BakeMesh job'a ver (pinsiz temiz collider mesh)!
                    ScheduleAsyncTimberColliderBake(cx, cz, bucket, colliderTargetMesh);
                }
                else
                {
                    bucket.Collider.enabled = false;
                }
            }
        }

        // === FAZ M2: SETTLEMENT UNLOAD / DESPAWN & 3-KATMANLI TIER-2 HLOD + FAZ M5 ENKAZ BUDAMA ===

        public void MarkPiecePlayerModified(int idx)
        {
            if ((uint)idx < (uint)_pieceCount && _pieceRemoved[idx] == 0)
            {
                _pieceSettlementFlags[idx] |= 2;
            }
        }

        /// <summary>
        /// Faz M2: Verilen settlement ada ID'sine ait degistirilmemis statik parcalari, baglari ve bosalan
        /// _bakedChunks mesh/collider'larini kaldirir. Oyuncu degisikligi tespit edilirse -1 doner (bina korunur).
        /// </summary>
        public int UnloadSettlementIsland(int islandId)
        {
            if (islandId <= 0 || _pieceCount == 0) return 0;

            bool anyMatch = false;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].IslandId != islandId) continue;
                anyMatch = true;
                if ((_pieceSettlementFlags[i] & 1) == 0 ||
                    (_pieceSettlementFlags[i] & 2) != 0 ||
                    _pieces[i].State != RigidTimberState.StaticAnchored ||
                    (_pendingFastening.Active && _pendingFastening.PieceIdx == i))
                {
                    return -1;
                }
            }

            if (!anyMatch) return 0;

            _unloadedPieceIdsScratch.Clear();
            _unloadAffectedChunksScratch.Clear();
            int removed = 0;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0 || _pieces[i].IslandId != islandId) continue;
                if (_pieceIsInBakedChunk[i] != 0)
                {
                    (int bcx, int bcz) ck = (_pieceBakedChunkCx[i], _pieceBakedChunkCz[i]);
                    if (!_unloadAffectedChunksScratch.Contains(ck))
                    {
                        _unloadAffectedChunksScratch.Add(ck);
                    }
                }
                _unloadedPieceIdsScratch.Add(_pieces[i].PieceId);
                MarkPieceRemovedAndCleanupVisual(i);
                removed++;
            }

            if (removed > 0)
            {
                CompactRemovedBonds(_unloadedPieceIdsScratch);
                _dirtyIslandIds.Remove(islandId);
                CleanupEmptyBakedChunks(_unloadAffectedChunksScratch);
                TrimTrailingRemovedPieces();
                MarkStructureDirty();
            }
            return removed;
        }

        /// <summary>
        /// Faz M2: Belirli bir chunk (cx, cz) icindeki degistirilmemis statik yerlesim parcalarini, baglarini ve
        /// bosalan _bakedChunks[(cx, cz)] mesh/collider'ini bellekten temizler.
        /// </summary>
        public int UnloadSettlementChunk(int cx, int cz)
        {
            if (_pieceCount == 0)
            {
                DestroyBakedChunkBucket(cx, cz);
                return 0;
            }

            _unloadedPieceIdsScratch.Clear();
            int removed = 0;

            int candCount = -1;
            bool useSpatial = false;
            if (SpatialIndex.IndexedPieceCount > 0)
            {
                int bucketCount = SpatialIndex.GetSingleChunkBucketCount(cx, cz);
                if (bucketCount > _bakeChunkSpatialScratch.Length)
                {
                    int newCap = _bakeChunkSpatialScratch.Length;
                    while (newCap < bucketCount) newCap *= 2;
                    Array.Resize(ref _bakeChunkSpatialScratch, newCap);
                }
                candCount = SpatialIndex.QuerySingleChunk(cx, cz, _bakeChunkSpatialScratch);
                useSpatial = true;
            }

            int loopLimit = useSpatial ? candCount : _pieceCount;
            for (int k = 0; k < loopLimit; k++)
            {
                int i = useSpatial ? _bakeChunkSpatialScratch[k] : k;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;
                if ((_pieceSettlementFlags[i] & 1) == 0 || (_pieceSettlementFlags[i] & 2) != 0) continue;
                if (_pieces[i].State != RigidTimberState.StaticAnchored) continue;
                if (_pendingFastening.Active && _pendingFastening.PieceIdx == i) continue;

                (int pcx, int pcz) = ComputeBakedChunkCoord(_pieces[i].Position);
                if (pcx != cx || pcz != cz) continue;

                _unloadedPieceIdsScratch.Add(_pieces[i].PieceId);
                MarkPieceRemovedAndCleanupVisual(i);
                removed++;
            }

            if (removed > 0)
            {
                CompactRemovedBonds(_unloadedPieceIdsScratch);
                _unloadAffectedChunksScratch.Clear();
                _unloadAffectedChunksScratch.Add((cx, cz));
                CleanupEmptyBakedChunks(_unloadAffectedChunksScratch);
                TrimTrailingRemovedPieces();
                MarkStructureDirty();
            }
            return removed;
        }

        /// <summary>
        /// Faz M2: Odak noktasindan unloadRadius (varsayilan 112m) otedeki degistirilmemis tum yerlesim adalarini
        /// ve uzaktaki dokunulmamis enkaz/dinamik parcalari bosaltir (boylece _pieceCount kuyrugu temizce sifirlanir).
        /// </summary>
        public int UnloadSettlementsBeyondRadius(Vector3 focusWorldPos, float unloadRadius = 112.0f)
        {
            if (_pieceCount == 0) return 0;
            float radiusSq = Mathf.Max(16f, unloadRadius);
            radiusSq *= radiusSq;

            _unloadIslandIdsScratch.Clear();
            _protectedIslandIdsScratch.Clear();
            _unloadedPieceIdsScratch.Clear();
            _unloadAffectedChunksScratch.Clear();
            int removed = 0;

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                if (_pendingFastening.Active && _pendingFastening.PieceIdx == i)
                {
                    if (_pieces[i].IslandId > 0) _protectedIslandIdsScratch.Add(_pieces[i].IslandId);
                    continue;
                }

                float dx = _pieces[i].Position.X - focusWorldPos.x;
                float dz = _pieces[i].Position.Z - focusWorldPos.z;
                bool beyondRadius = (dx * dx + dz * dz) > radiusSq;
                bool isSettlement = (_pieceSettlementFlags[i] & 1) != 0;
                bool isPlayerModified = (_pieceSettlementFlags[i] & 2) != 0;
                int isl = _pieces[i].IslandId;

                // Uzaktaki dokunulmamis yerlesim enkazlari veya ada-disi kirintilari dogrudan buda
                if (beyondRadius && !isPlayerModified &&
                    ((isSettlement && _pieces[i].State != RigidTimberState.StaticAnchored) ||
                     (isl <= 0 && _pieces[i].State != RigidTimberState.StaticAnchored)))
                {
                    if (_pieceIsInBakedChunk[i] != 0)
                    {
                        (int bcx, int bcz) ck = (_pieceBakedChunkCx[i], _pieceBakedChunkCz[i]);
                        if (!_unloadAffectedChunksScratch.Contains(ck)) _unloadAffectedChunksScratch.Add(ck);
                    }
                    _unloadedPieceIdsScratch.Add(_pieces[i].PieceId);
                    MarkPieceRemovedAndCleanupVisual(i);
                    removed++;
                    continue;
                }

                if (isl <= 0) continue;
                if (!isSettlement || isPlayerModified || _pieces[i].State != RigidTimberState.StaticAnchored)
                {
                    _protectedIslandIdsScratch.Add(isl);
                    continue;
                }

                if (!beyondRadius)
                {
                    _protectedIslandIdsScratch.Add(isl);
                }
                else
                {
                    _unloadIslandIdsScratch.Add(isl);
                }
            }

            if (_unloadIslandIdsScratch.Count > 0)
            {
                for (int i = 0; i < _pieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0) continue;
                    int isl = _pieces[i].IslandId;
                    if (isl <= 0 || !_unloadIslandIdsScratch.Contains(isl) || _protectedIslandIdsScratch.Contains(isl))
                    {
                        continue;
                    }
                    if (_pieceIsInBakedChunk[i] != 0)
                    {
                        (int bcx, int bcz) ck = (_pieceBakedChunkCx[i], _pieceBakedChunkCz[i]);
                        if (!_unloadAffectedChunksScratch.Contains(ck))
                        {
                            _unloadAffectedChunksScratch.Add(ck);
                        }
                    }
                    _unloadedPieceIdsScratch.Add(_pieces[i].PieceId);
                    MarkPieceRemovedAndCleanupVisual(i);
                    removed++;
                }

                foreach (int isl in _unloadIslandIdsScratch)
                {
                    if (!_protectedIslandIdsScratch.Contains(isl))
                    {
                        _dirtyIslandIds.Remove(isl);
                    }
                }
            }

            if (removed > 0)
            {
                CompactRemovedBonds(_unloadedPieceIdsScratch);
                CleanupEmptyBakedChunks(_unloadAffectedChunksScratch);
                TrimTrailingRemovedPieces();
                if (_activeDynamicPieceIndices.Count == 0)
                {
                    _hasDynamicPieces = false;
                }
                MarkStructureDirty();
            }
            return removed;
        }

        private void CompactRemovedBonds(HashSet<uint> removedPieceIds)
        {
            if (_bondCount == 0) return;
            int write = 0;
            bool hasPending = _pendingFastening.Active;
            for (int read = 0; read < _bondCount; read++)
            {
                ref readonly CornerBond4Interface b = ref _bonds[read];
                bool referencedByPending = false;
                if (hasPending)
                {
                    for (int c = 0; c < _pendingFastening.PinCount; c++)
                    {
                        if (_pendingFastening.GetBondIdx(c) == read)
                        {
                            referencedByPending = true;
                            break;
                        }
                    }
                }

                bool drop = !referencedByPending &&
                            (b.IsActive == 0 || removedPieceIds.Contains(b.PieceA) || removedPieceIds.Contains(b.PieceB));
                if (drop)
                {
                    continue;
                }

                if (write != read)
                {
                    _bonds[write] = b;
                    if (referencedByPending)
                    {
                        for (int c = 0; c < _pendingFastening.PinCount; c++)
                        {
                            if (_pendingFastening.GetBondIdx(c) == read)
                            {
                                _pendingFastening.SetBondIdx(c, write);
                            }
                        }
                    }
                }
                write++;
            }
            _bondCount = write;
        }

        private void CleanupEmptyBakedChunks(List<(int cx, int cz)> affectedChunks)
        {
            for (int c = 0; c < affectedChunks.Count; c++)
            {
                (int cx, int cz) key = affectedChunks[c];
                bool hasAnyRemaining = false;
                if (SpatialIndex.IndexedPieceCount > 0)
                {
                    int cnt = SpatialIndex.QueryAabbXZ(
                        key.cx * 16f - 0.5f,
                        key.cz * 16f - 0.5f,
                        (key.cx + 1) * 16f + 0.5f,
                        (key.cz + 1) * 16f + 0.5f,
                        _bakeChunkSpatialScratch,
                        _spatialVisitStampScratch,
                        ref _spatialVisitStampCounter);
                    for (int k = 0; k < cnt; k++)
                    {
                        int idx = _bakeChunkSpatialScratch[k];
                        if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0) continue;
                        if (ShouldPieceUseIndividualDynamicVisual(idx)) continue;
                        (int pcx, int pcz) = ComputeBakedChunkCoord(_pieces[idx].Position);
                        if (pcx == key.cx && pcz == key.cz)
                        {
                            hasAnyRemaining = true;
                            break;
                        }
                    }
                }
                if (!hasAnyRemaining)
                {
                    _dirtyBakedChunks.Remove(key);
                    DestroyBakedChunkBucket(key.cx, key.cz);
                }
            }
        }

        private void DestroyBakedChunkBucket(int cx, int cz)
        {
            CompletePendingTimberColliderBakeForChunk(cx, cz);
            _dirtyBakedChunkStampSec.Remove((cx, cz));
            if (_bakedChunks.TryGetValue((cx, cz), out BakedTimberChunkVisual? oldBucket))
            {
                _bakedChunks.Remove((cx, cz));
                if (oldBucket.Collider != null) oldBucket.Collider.sharedMesh = null;
                if (oldBucket.Filter != null) oldBucket.Filter.sharedMesh = null;
                if (oldBucket.ColliderMesh != null && oldBucket.ColliderMesh != oldBucket.SharedMesh)
                {
                    DestroyUnityObjectSafe(oldBucket.ColliderMesh);
                }
                DestroyUnityObjectSafe(oldBucket.SharedMesh);
                if (oldBucket.ChunkGo != null)
                {
                    oldBucket.ChunkGo.SetActive(false);
                    DestroyUnityObjectSafe(oldBucket.ChunkGo);
                }
            }
        }

        /// <summary>
        /// Faz M2: Tier 2 (56m - 280m) uzak binalar icin SettlementHorizonLodEntry listesini gunceller ve
        /// Matrix4x4 TRS dizisini YALNIZCA degisim aninda on-pisirir (kare basina 0 TRS hesabi, 0 B GC).
        /// </summary>
        public void SetHorizonLodEntries(IReadOnlyList<SettlementHorizonLodEntry>? entries)
        {
            _horizonLodEntries.Clear();
            _hlodCachedCount = 0;
            if (entries == null) return;
            int count = entries.Count;
            if (count == 0) return;

            if (_hlodCachedMatrices.Length < count)
            {
                int newCap = _hlodCachedMatrices.Length;
                while (newCap < count) newCap <<= 1;
                _hlodCachedMatrices = new Matrix4x4[newCap];
            }

            for (int i = 0; i < count; i++)
            {
                SettlementHorizonLodEntry entry = entries[i];
                _horizonLodEntries.Add(entry);
                Vector3 pos = new Vector3(entry.WorldCenter.X, entry.WorldCenter.Y, entry.WorldCenter.Z);
                Quaternion rot = Quaternion.Euler(0f, entry.YawDegrees, 0f);
                Vector3 scale = new Vector3(
                    Mathf.Max(2.0f, entry.HalfExtents.X * 2.0f),
                    Mathf.Max(2.5f, entry.HalfExtents.Y * 2.0f),
                    Mathf.Max(2.0f, entry.HalfExtents.Z * 2.0f));
                _hlodCachedMatrices[_hlodCachedCount++] = Matrix4x4.TRS(pos, rot, scale);
            }
        }

        /// <summary>
        /// Faz M2: On-pisirilmis Tier 2 uzak bina siluet matrislerini (1023'lu dilimler halinde)
        /// sifir dongu/TRS maliyeti ve 0 B GC ile Graphics.RenderMeshInstanced uzerinden cizer.
        /// </summary>
        public void RenderHorizonLodProxies(Vector3 focusWorldPos, Material? sharedVoxelMat = null)
        {
            if (_hlodCachedCount <= 0) return;

            Material? baseMat = sharedVoxelMat != null ? sharedVoxelMat : _lastSharedVoxelMat;
            EnsureHlodProxyMeshAndMaterial(baseMat);
            if (_hlodProxyMesh == null || _hlodProxyMaterial == null) return;

            var rp = new RenderParams(_hlodProxyMaterial)
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = false
            };

            const int maxBatch = 1023;
            int offset = 0;
            while (offset < _hlodCachedCount)
            {
                int slice = Math.Min(maxBatch, _hlodCachedCount - offset);
                Graphics.RenderMeshInstanced(rp, _hlodProxyMesh, 0, _hlodCachedMatrices, slice, offset);
                offset += slice;
            }
        }

        private void EnsureHlodProxyMeshAndMaterial(Material? baseMat)
        {
            if (_hlodProxyMesh == null)
            {
                _meshScratch.Clear();
                // Birim (1x1x1) ev silueti: alt temel etegi (-0.95..-0.50, egimli yamac & -0.22m DistantHorizon ustunde asla havada kalmaz)
                // + kütük duvar kutusu (-0.50..+0.18) + üst %32 beşik çatı prizması
                EmitBox(_meshScratch, new Vector3(-0.5f, -0.95f, -0.5f), new Vector3(0.5f, -0.5f, 0.5f), MaterialIdCatalog.Cobblestone);
                EmitBox(_meshScratch, new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.18f, 0.5f), MaterialIdCatalog.ChinkedLogBlock);

                Vector3 fl = new Vector3(-0.54f, 0.18f, -0.54f);
                Vector3 fr = new Vector3(0.54f, 0.18f, -0.54f);
                Vector3 bl = new Vector3(-0.54f, 0.18f, 0.54f);
                Vector3 br = new Vector3(0.54f, 0.18f, 0.54f);
                Vector3 rl = new Vector3(-0.54f, 0.50f, 0f);
                Vector3 rr = new Vector3(0.54f, 0.50f, 0f);

                // On egim (-Z)
                EmitHlodTri(_meshScratch, fl, fr, rr, MaterialIdCatalog.RoofClayTile);
                EmitHlodTri(_meshScratch, fl, rr, rl, MaterialIdCatalog.RoofClayTile);
                // Arka egim (+Z)
                EmitHlodTri(_meshScratch, br, bl, rl, MaterialIdCatalog.RoofClayTile);
                EmitHlodTri(_meshScratch, br, rl, rr, MaterialIdCatalog.RoofClayTile);
                // Sol & sag kalkan ucgenleri
                EmitHlodTri(_meshScratch, bl, fl, rl, MaterialIdCatalog.OakWood);
                EmitHlodTri(_meshScratch, fr, br, rr, MaterialIdCatalog.OakWood);

                _hlodProxyMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "SettlementHlodProxyMesh");
            }

            if (_hlodProxyMaterial == null)
            {
                if (baseMat != null)
                {
                    _hlodProxyMaterial = new Material(baseMat)
                    {
                        name = "SettlementHlodInstancedMat",
                        enableInstancing = true
                    };
                }
                else
                {
                    Shader? sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    if (sh != null)
                    {
                        _hlodProxyMaterial = new Material(sh)
                        {
                            name = "SettlementHlodInstancedMat",
                            enableInstancing = true
                        };
                    }
                }
            }
        }

        private static void EmitHlodTri(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, byte matId)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude > 1e-8f) n.Normalize();
            else n = Vector3.up;
            EmitTri(dst, a, b, c, n, matId);
        }

        /// <summary>
        /// Faz M5: Teardown-tipi enkaz budama — aktif dinamik parca sayisi maxCap (96) uzerine cikarsa
        /// en eski kucuk kirintilari uyutup statiklestirir veya siler.
        /// </summary>
        private int PruneExcessActiveDynamicDebris(int maxCap)
        {
            int pruned = 0;
            while (_activeDynamicPieceIndices.Count > maxCap)
            {
                int victimIdx = -1;
                float worstScore = float.NegativeInfinity;
                for (int a = 0; a < _activeDynamicPieceIndices.Count; a++)
                {
                    int idx = _activeDynamicPieceIndices[a];
                    if ((uint)idx >= (uint)_pieceCount || _pieceRemoved[idx] != 0)
                    {
                        victimIdx = idx;
                        break;
                    }
                    ref readonly RigidStructurePiece p = ref _pieces[idx];
                    float sizePenalty = p.LengthM * Mathf.Max(0.1f, p.DiameterM) * 10.0f;
                    float splitBonus = p.SplitParentId != 0 ? 100.0f : 0.0f;
                    float score = splitBonus + _pieceDynamicAgeSec[idx] * 4.0f - sizePenalty;
                    if (score > worstScore)
                    {
                        worstScore = score;
                        victimIdx = idx;
                    }
                }

                if (victimIdx < 0) break;

                if ((uint)victimIdx >= (uint)_pieceCount || _pieceRemoved[victimIdx] != 0)
                {
                    UnregisterActiveDynamicPiece(victimIdx);
                    continue;
                }

                bool isTinyFragment = _pieces[victimIdx].SplitParentId != 0 ||
                                      (_pieces[victimIdx].LengthM < 0.85f && _pieces[victimIdx].DiameterM < 0.22f);
                if (isTinyFragment)
                {
                    MarkPieceRemovedAndCleanupVisual(victimIdx);
                }
                else
                {
                    _pieces[victimIdx].State = RigidTimberState.RestingUnfastened;
                    _pieces[victimIdx].InvMass = 0f;
                    _pieces[victimIdx].LinearVelocity = SysVec3.Zero;
                    _pieces[victimIdx].AngularVelocity = SysVec3.Zero;
                    _pieces[victimIdx].IslandId = 0;
                    _pieceSettleAccumSec[victimIdx] = 0f;
                    _pieceDynamicAgeSec[victimIdx] = 0f;
                    UnregisterActiveDynamicPiece(victimIdx);
                    SyncPieceVisualLifecycle(victimIdx);
                }
                pruned++;
            }
            return pruned;
        }

        public const float PlankBlueprintSlotPosToleranceM = 0.18f;
        public const float PlankBlueprintSlotAngleToleranceDeg = 15.0f;

        public bool HasStaticPieceMatchingBlueprint(Vector3 blueprintCenter, bool expectPost, float toleranceM = 0.65f)
        {
            return HasStaticPieceMatchingBlueprint(
                blueprintCenter,
                expectPost ? BlueprintPieceKind.Post : BlueprintPieceKind.WallLog,
                toleranceM,
                expectedRotation: null);
        }

        public bool HasStaticPieceMatchingBlueprint(Vector3 blueprintCenter, BlueprintPieceKind bpKind, float toleranceM = 0.72f)
        {
            return HasStaticPieceMatchingBlueprint(blueprintCenter, bpKind, toleranceM, expectedRotation: null);
        }

        public bool HasStaticPieceMatchingBlueprint(
            Vector3 blueprintCenter,
            BlueprintPieceKind bpKind,
            float toleranceM,
            Quaternion? expectedRotation,
            float maxAngleTolDeg = PlankBlueprintSlotAngleToleranceDeg)
        {
            bool useSpatial = SpatialIndex.IndexedPieceCount > 0;
            int loopCount = _pieceCount;
            if (useSpatial)
            {
                float qR = Mathf.Max(toleranceM + 3.5f, 4.5f);
                loopCount = SpatialIndex.QueryAabbXZ(
                    blueprintCenter.x - qR,
                    blueprintCenter.z - qR,
                    blueprintCenter.x + qR,
                    blueprintCenter.z + qR,
                    _spatialQueryIndicesScratch,
                    _spatialVisitStampScratch,
                    ref _spatialVisitStampCounter);
            }

            for (int q = 0; q < loopCount; q++)
            {
                int i = useSpatial ? _spatialQueryIndicesScratch[q] : q;
                if ((uint)i >= (uint)_pieceCount || _pieceRemoved[i] != 0) continue;
                ref readonly RigidStructurePiece p = ref _pieces[i];
                if (p.State != RigidTimberState.StaticAnchored) continue;
                // Dalga Q2.3 (QA-AK-18): %25 dolulukta beton eleman DAG dugumunu erken %100 tamamlamis sayilmaz!
                if (p.Kind == RigidTimberPieceKind.ConcreteElement && _pieceFillRatio01[i] < 0.99f) continue;

                if (bpKind == BlueprintPieceKind.Post)
                {
                    bool postMatch = p.Kind == RigidTimberPieceKind.Post ||
                        p.Kind == RigidTimberPieceKind.ConcreteElement ||
                        p.Kind == RigidTimberPieceKind.SteelHBeam ||
                        p.Kind == RigidTimberPieceKind.MasonryBlock ||
                        p.Kind == RigidTimberPieceKind.FormworkPanel ||
                        p.Kind == RigidTimberPieceKind.ShoringProp;
                    if (!postMatch) continue;
                    if (p.Kind != RigidTimberPieceKind.Post && Mathf.Abs(p.Position.Y - blueprintCenter.y) > 1.85f) continue;
                    float dx = p.Position.X - blueprintCenter.x;
                    float dz = p.Position.Z - blueprintCenter.z;
                    if (dx * dx + dz * dz <= toleranceM * toleranceM) return true;
                    continue;
                }

                if (bpKind == BlueprintPieceKind.WallLog &&
                    p.Kind != RigidTimberPieceKind.Log &&
                    p.Kind != RigidTimberPieceKind.MasonryBlock &&
                    p.Kind != RigidTimberPieceKind.ArchVoussoir &&
                    p.Kind != RigidTimberPieceKind.ArchKeystone &&
                    p.Kind != RigidTimberPieceKind.FormworkPanel &&
                    p.Kind != RigidTimberPieceKind.SteelHBeam &&
                    p.Kind != RigidTimberPieceKind.ConcreteElement) continue;
                if (bpKind == BlueprintPieceKind.FloorBeam &&
                    p.Kind != RigidTimberPieceKind.Beam &&
                    p.Kind != RigidTimberPieceKind.ConcreteElement &&
                    p.Kind != RigidTimberPieceKind.SteelHBeam &&
                    p.Kind != RigidTimberPieceKind.ShoringProp) continue;
                if (bpKind == BlueprintPieceKind.RidgeOrTieBeam &&
                    p.Kind != RigidTimberPieceKind.RidgeBeam && p.Kind != RigidTimberPieceKind.TieBeam && p.Kind != RigidTimberPieceKind.Beam &&
                    p.Kind != RigidTimberPieceKind.ConcreteElement && p.Kind != RigidTimberPieceKind.SteelHBeam) continue;
                if (bpKind == BlueprintPieceKind.FloorDeck &&
                    p.Kind != RigidTimberPieceKind.Plank &&
                    p.Kind != RigidTimberPieceKind.ConcreteElement &&
                    p.Kind != RigidTimberPieceKind.SteelDeck) continue;
                if (bpKind == BlueprintPieceKind.RoofSlope &&
                    p.Kind != RigidTimberPieceKind.Rafter &&
                    p.Kind != RigidTimberPieceKind.RoofSheathing &&
                    p.Kind != RigidTimberPieceKind.ConcreteElement &&
                    p.Kind != RigidTimberPieceKind.SteelDeck) continue;

                Vector3 pos = ToUnityVec3(p.Position);
                Quaternion rot = ToUnityQuat(p.Rotation);

                // Faz P1: Milimetrik 0.18m merkez dayatmasi yerine gercek fiziksel kalas/kaplama OBB alan ortusmesi kontrolu!
                bool isIndividualPlankSlot = bpKind == BlueprintPieceKind.FloorDeck ||
                    (bpKind == BlueprintPieceKind.RoofSlope &&
                     (p.Kind == RigidTimberPieceKind.RoofSheathing || p.Kind == RigidTimberPieceKind.ConcreteElement || p.Kind == RigidTimberPieceKind.SteelDeck));
                if (isIndividualPlankSlot)
                {
                    Vector3 plankUp = rot * Vector3.up;
                    if (expectedRotation.HasValue)
                    {
                        Quaternion expRot = expectedRotation.Value;
                        Vector3 expUp = expRot * Vector3.up;
                        float upAng = Mathf.Min(Vector3.Angle(plankUp, expUp), Vector3.Angle(-plankUp, expUp));
                        if (upAng > Mathf.Max(maxAngleTolDeg, 22f)) continue;
                    }
                    else if (bpKind == BlueprintPieceKind.FloorDeck)
                    {
                        float upTilt = Mathf.Min(Vector3.Angle(plankUp, Vector3.up), Vector3.Angle(-plankUp, Vector3.up));
                        if (upTilt > Mathf.Max(maxAngleTolDeg, 20f)) continue;
                    }
                    else if (p.Kind != RigidTimberPieceKind.ConcreteElement && p.Kind != RigidTimberPieceKind.SteelDeck)
                    {
                        float roofTilt = Mathf.Min(Vector3.Angle(plankUp, Vector3.up), Vector3.Angle(-plankUp, Vector3.up));
                        if (roofTilt < 8f || roofTilt > 75f) continue;
                    }

                    Vector3 localDelta = Quaternion.Inverse(rot) * (blueprintCenter - pos);
                    Vector3 ext = _pieceHalfExtents[i];
                    float padXZ = 0.24f;
                    float padY = 0.28f;
                    if (Mathf.Abs(localDelta.x) <= ext.x + padXZ &&
                        Mathf.Abs(localDelta.y) <= ext.y + padY &&
                        Mathf.Abs(localDelta.z) <= ext.z + padXZ)
                    {
                        return true;
                    }
                    continue;
                }

                Vector3 local = Quaternion.Inverse(rot) * (blueprintCenter - pos);
                if (p.Kind == RigidTimberPieceKind.MasonryBlock ||
                    p.Kind == RigidTimberPieceKind.ConcreteElement ||
                    p.Kind == RigidTimberPieceKind.SteelHBeam ||
                    p.Kind == RigidTimberPieceKind.ArchVoussoir ||
                    p.Kind == RigidTimberPieceKind.ArchKeystone ||
                    p.Kind == RigidTimberPieceKind.FormworkPanel)
                {
                    Vector3 boxExt = _pieceHalfExtents[i];
                    float bdx = Mathf.Max(0f, Mathf.Abs(local.x) - boxExt.x);
                    float bdy = Mathf.Max(0f, Mathf.Abs(local.y) - boxExt.y);
                    float bdz = Mathf.Max(0f, Mathf.Abs(local.z) - boxExt.z);
                    if (bdx * bdx + bdy * bdy + bdz * bdz <= toleranceM * toleranceM) return true;
                    continue;
                }

                float halfL = p.LengthM * 0.5f;
                float r = p.DiameterM * 0.5f;
                float cdx = Mathf.Max(0f, Mathf.Abs(local.x) - r);
                float cdy = Mathf.Max(0f, Mathf.Abs(local.y) - halfL);
                float cdz = Mathf.Max(0f, Mathf.Abs(local.z) - r);
                if (cdx * cdx + cdy * cdy + cdz * cdz <= toleranceM * toleranceM) return true;
            }
            return false;
        }

        private void ClearRegisteredBridgeArchLadders()
        {
            if (SiteRigControllerRef != null)
            {
                for (int i = 0; i < _registeredBridgeArchLadderCount; i++)
                {
                    SiteRigControllerRef.UnregisterArchitectLadderVolume(_registeredBridgeArchLadderTokens[i]);
                }
            }
            Array.Clear(_registeredBridgeArchLadderTokens, 0, _registeredBridgeArchLadderTokens.Length);
            _registeredBridgeArchLadderCount = 0;
        }

        /// <summary>
        /// Dunyadaki gercek insa edilmis 1x1 Dik Tirmanma Merdiveni (VerticalLadderHatch) dikey yan citalarini
        /// 0-GC ile eslestirip Stage1TimberSiteRigController tirmanma hacimlerine senkronlar.
        /// </summary>
        public void SyncBuiltArchitectLaddersToSiteRigCtrl(Stage1TimberSiteRigController? rigCtrl = null)
        {
            Stage1TimberSiteRigController? target = rigCtrl ?? SiteRigControllerRef;
            if (target == null) return;

            for (int i = 0; i < _registeredBridgeArchLadderCount; i++)
            {
                target.UnregisterArchitectLadderVolume(_registeredBridgeArchLadderTokens[i]);
            }
            _registeredBridgeArchLadderCount = 0;

            int railCount = 0;
            for (int i = 0; i < _pieceCount && railCount < _archLadderRailIndicesScratch.Length; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                ref readonly RigidStructurePiece p = ref _pieces[i];
                if (p.State != RigidTimberState.StaticAnchored ||
                    !(p.Kind is RigidTimberPieceKind.Beam or RigidTimberPieceKind.ConcreteElement or RigidTimberPieceKind.SteelHBeam) ||
                    _pieceRole[i] == (byte)StructuralElementRole.RebarColumnCage ||
                    _pieceRole[i] == (byte)StructuralElementRole.SteelXBrace)
                    continue;
                Vector3 half = _pieceHalfExtents[i];
                if (half.x > 0.08f || half.z > 0.08f || half.y < 1.20f) continue;
                SysVec3 upW = SysVec3.Transform(SysVec3.UnitY, p.Rotation);
                if (MathF.Abs(upW.Y) < 0.72f) continue;
                _archLadderRailIndicesScratch[railCount++] = i;
            }

            if (railCount < 2) return;

            uint pairedMask = 0u;
            for (int a = 0; a < railCount && _registeredBridgeArchLadderCount < 16; a++)
            {
                if ((pairedMask & (1u << a)) != 0u) continue;
                int ia = _archLadderRailIndicesScratch[a];
                Vector3 pa = ToUnityVec3(_pieces[ia].Position);
                float baseYa = pa.y - _pieceHalfExtents[ia].y;

                int bestB = -1;
                float bestDistSq = 0.78f * 0.78f;
                for (int b = a + 1; b < railCount; b++)
                {
                    if ((pairedMask & (1u << b)) != 0u) continue;
                    int ib = _archLadderRailIndicesScratch[b];
                    Vector3 pb = ToUnityVec3(_pieces[ib].Position);
                    float baseYb = pb.y - _pieceHalfExtents[ib].y;
                    if (Mathf.Abs(baseYa - baseYb) > 0.35f) continue;
                    float dx = pb.x - pa.x;
                    float dz = pb.z - pa.z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq >= 0.40f * 0.40f && dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestB = b;
                    }
                }

                if (bestB < 0) continue;
                pairedMask |= (1u << a) | (1u << bestB);
                int ibMatch = _archLadderRailIndicesScratch[bestB];
                Vector3 pbMatch = ToUnityVec3(_pieces[ibMatch].Position);
                Vector3 mid = (pa + pbMatch) * 0.5f;
                float baseY = Mathf.Min(baseYa, pbMatch.y - _pieceHalfExtents[ibMatch].y);
                float railFullLen = _pieceHalfExtents[ia].y * 2f;
                float heightM = Mathf.Max(2.60f, railFullLen - 0.15f);

                Vector3 span = pbMatch - pa;
                span.y = 0f;
                Vector3 candFwd = span.sqrMagnitude > 1e-4f
                    ? Vector3.Normalize(new Vector3(-span.z, 0f, span.x))
                    : Vector3.forward;

                // Basamak varsa basamagin eksen yonunu aday olarak kullan
                for (int r = 0; r < _pieceCount; r++)
                {
                    if (_pieceRemoved[r] != 0) continue;
                    ref readonly RigidStructurePiece rp = ref _pieces[r];
                    if (rp.State != RigidTimberState.StaticAnchored || rp.Kind != RigidTimberPieceKind.Plank) continue;
                    Vector3 rHalf = _pieceHalfExtents[r];
                    if (Mathf.Min(rHalf.x, rHalf.z) > 0.055f || Mathf.Max(rHalf.x, rHalf.z) > 0.35f) continue;
                    float rdx = rp.Position.X - mid.x;
                    float rdz = rp.Position.Z - mid.z;
                    if (rdx * rdx + rdz * rdz <= 0.35f * 0.35f &&
                        rp.Position.Y >= baseY &&
                        rp.Position.Y <= baseY + railFullLen + 0.45f)
                    {
                        Vector3 rungFwd = ToUnityQuat(rp.Rotation) * Vector3.forward;
                        rungFwd.y = 0f;
                        if (rungFwd.sqrMagnitude > 1e-4f)
                        {
                            candFwd = rungFwd.normalized;
                        }
                        break;
                    }
                }

                // +candFwd ve -candFwd arasindan dis duvara degil, ust kat/teras dosemesine acilan ic yonu sec ve ust doseme kotunu bul
                float bestDirScore = float.MinValue;
                Vector3 bestFwd = candFwd;
                float bestLandingSlabTopY = baseY + railFullLen - 0.15f;
                for (int s = 0; s < 2; s++)
                {
                    Vector3 dir = s == 0 ? candFwd : -candFwd;
                    float score = 0f;
                    float localSlabTopY = float.MinValue;
                    Vector3 probeNear = new Vector3(mid.x + dir.x * 0.70f, baseY + railFullLen - 0.35f, mid.z + dir.z * 0.70f);
                    Vector3 probeDeck = new Vector3(mid.x + dir.x * 1.45f, baseY + railFullLen - 0.35f, mid.z + dir.z * 1.45f);

                    for (int k = 0; k < _pieceCount; k++)
                    {
                        if (_pieceRemoved[k] != 0) continue;
                        ref readonly RigidStructurePiece kp = ref _pieces[k];
                        if (kp.State != RigidTimberState.StaticAnchored) continue;

                        Vector3 kPos = ToUnityVec3(kp.Position);
                        float dxL = kPos.x - mid.x;
                        float dzL = kPos.z - mid.z;
                        if (dxL * dxL + dzL * dzL > 3.6f * 3.6f) continue;

                        Vector3 kHalf = _pieceHalfExtents[k];
                        Quaternion kRot = ToUnityQuat(kp.Rotation);
                        Vector3 kUp = kRot * Vector3.up;

                        bool isWalkableTop =
                            (kp.Kind is RigidTimberPieceKind.Plank or RigidTimberPieceKind.RoofSheathing or RigidTimberPieceKind.SteelDeck
                                || ((kp.Kind is RigidTimberPieceKind.ConcreteElement or RigidTimberPieceKind.SteelHBeam) && kHalf.y <= 0.25f)) &&
                            Mathf.Abs(kUp.y) >= 0.72f;

                        if (isWalkableTop)
                        {
                            float topY = kPos.y + Mathf.Abs(kUp.y) * kHalf.y;
                            if (topY >= baseY + 2.0f && topY <= baseY + railFullLen + 0.65f)
                            {
                                float dotForward = dxL * dir.x + dzL * dir.z;
                                if (dotForward > 0.25f)
                                {
                                    float distDeckSq = (kPos.x - probeDeck.x) * (kPos.x - probeDeck.x) +
                                                       (kPos.z - probeDeck.z) * (kPos.z - probeDeck.z);
                                    float distNearSq = (kPos.x - probeNear.x) * (kPos.x - probeNear.x) +
                                                       (kPos.z - probeNear.z) * (kPos.z - probeNear.z);
                                    float dSq = Mathf.Min(distDeckSq, distNearSq);
                                    if (dSq <= 2.25f)
                                    {
                                        score += 10f - dSq * 2.5f;
                                        if (topY > localSlabTopY) localSlabTopY = topY;
                                    }
                                }
                            }
                        }
                        else if (kp.Kind is RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.Log or RigidTimberPieceKind.ConcreteElement or RigidTimberPieceKind.SteelHBeam)
                        {
                            // Cikis onunde hemen duvar/sutun varsa o yonu cezalandir
                            if (kPos.y + kHalf.y >= baseY + 1.5f && kPos.y - kHalf.y <= baseY + railFullLen + 0.2f)
                            {
                                Vector3 wLoc = Quaternion.Inverse(kRot) * (probeNear - kPos);
                                if (Mathf.Abs(wLoc.x) <= kHalf.x + 0.30f &&
                                    Mathf.Abs(wLoc.z) <= kHalf.z + 0.30f &&
                                    (kHalf.y >= 0.14f || kp.Kind == RigidTimberPieceKind.MasonryBlock))
                                {
                                    score -= 25f;
                                }
                            }
                        }
                    }

                    if (score > bestDirScore)
                    {
                        bestDirScore = score;
                        bestFwd = dir;
                        if (localSlabTopY > baseY + 2.0f)
                        {
                            bestLandingSlabTopY = localSlabTopY;
                        }
                    }
                }

                float yawDeg = Mathf.Atan2(bestFwd.x, bestFwd.z) * Mathf.Rad2Deg;
                heightM = Mathf.Clamp(Mathf.Max(heightM, (bestLandingSlabTopY + 0.04f) - baseY), 2.60f, railFullLen + 0.35f);

                uint token = 0x42520000u | (_pieces[ia].PieceId & 0xFFFFu);
                if (token == 0u) token = 0x42520001u;
                Vector3 baseWorld = new Vector3(mid.x, baseY, mid.z);
                if (target.RegisterOrUpdateArchitectLadderVolume(token, baseWorld, yawDeg, heightM))
                {
                    _registeredBridgeArchLadderTokens[_registeredBridgeArchLadderCount++] = token;
                }
            }
        }

        public float ComputePlanZoneCoverageRatio(
            Vector3 zoneCenter,
            Quaternion zoneRot,
            Vector3 zoneHalfExtents,
            BlueprintPieceKind bpKind)
        {
            const int sampleCols = 3;
            const int sampleRows = 3;
            int total = sampleCols * sampleRows;
            int hit = 0;
            for (int ix = 0; ix < sampleCols; ix++)
            {
                float fx = (ix - 1) * 0.65f * zoneHalfExtents.x;
                for (int iz = 0; iz < sampleRows; iz++)
                {
                    float fz = (iz - 1) * 0.65f * zoneHalfExtents.z;
                    Vector3 sampleW = zoneCenter + zoneRot * new Vector3(fx, 0f, fz);
                    if (HasStaticPieceMatchingBlueprint(sampleW, bpKind, 0.72f, zoneRot, 24f))
                        hit++;
                }
            }
            return (float)hit / total;
        }

        public int CollectBuiltWallSegmentsNear(
            Vector3 focusWorldPos,
            float radiusM,
            List<(Vector3 a, Vector3 b, float baseY, float topY)> dst)
        {
            if (dst == null) return 0;
            dst.Clear();
            float rSq = radiusM * radiusM;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                ref readonly RigidStructurePiece p = ref _pieces[i];
                if (p.State != RigidTimberState.StaticAnchored || p.Kind != RigidTimberPieceKind.Log) continue;
                Vector3 pos = ToUnityVec3(p.Position);
                float dx = pos.x - focusWorldPos.x;
                float dz = pos.z - focusWorldPos.z;
                if (dx * dx + dz * dz > rSq) continue;

                Quaternion rot = ToUnityQuat(p.Rotation);
                Vector3 axis = rot * Vector3.up;
                if (Mathf.Abs(axis.y) > 0.35f) continue;

                Vector3 halfVec = axis * (p.LengthM * 0.5f);
                Vector3 pA = new Vector3(pos.x - halfVec.x, pos.y, pos.z - halfVec.z);
                Vector3 pB = new Vector3(pos.x + halfVec.x, pos.y, pos.z + halfVec.z);

                bool merged = false;
                for (int j = 0; j < dst.Count; j++)
                {
                    var seg = dst[j];
                    Vector2 dSeg = new Vector2(seg.b.x - seg.a.x, seg.b.z - seg.a.z);
                    float dLen = dSeg.magnitude;
                    if (dLen < 0.25f) continue;
                    Vector2 dir = dSeg / dLen;
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    Vector2 midDelta = new Vector2(pos.x - seg.a.x, pos.z - seg.a.z);
                    if (Mathf.Abs(Vector2.Dot(midDelta, perp)) <= 0.38f &&
                        Mathf.Abs(Vector2.Dot(new Vector2(axis.x, axis.z), dir)) >= 0.90f)
                    {
                        float minP = Mathf.Min(0f, Mathf.Min(Vector2.Dot(new Vector2(pA.x - seg.a.x, pA.z - seg.a.z), dir), Vector2.Dot(new Vector2(pB.x - seg.a.x, pB.z - seg.a.z), dir)));
                        float maxP = Mathf.Max(dLen, Mathf.Max(Vector2.Dot(new Vector2(pA.x - seg.a.x, pA.z - seg.a.z), dir), Vector2.Dot(new Vector2(pB.x - seg.a.x, pB.z - seg.a.z), dir)));
                        Vector2 newA = new Vector2(seg.a.x, seg.a.z) + dir * minP;
                        Vector2 newB = new Vector2(seg.a.x, seg.a.z) + dir * maxP;
                        dst[j] = (
                            new Vector3(newA.x, Mathf.Min(seg.baseY, pos.y), newA.y),
                            new Vector3(newB.x, Mathf.Min(seg.baseY, pos.y), newB.y),
                            Mathf.Min(seg.baseY, pos.y),
                            Mathf.Max(seg.topY, pos.y + p.DiameterM * 0.5f));
                        merged = true;
                        break;
                    }
                }
                if (!merged)
                {
                    dst.Add((pA, pB, pos.y - p.DiameterM * 0.5f, pos.y + p.DiameterM * 0.5f));
                }
            }
            return dst.Count;
        }


        private RevisionV4SavePayload CaptureLiveRevisionV4Payload()
        {
            RevisionV4SavePayload payload = _revisionV4Payload;
            payload.NearSiteBrazierHint = NearSiteBrazierHint;
            payload.WeatherAmbientTempC = WeatherAmbientTempC;
            payload.WeatherUnderRain = WeatherUnderRain;
            payload.HasExplicitSlurryState = true;

            if (ConcreteSlurrySystemRef != null && ConcreteSlurrySystemRef.ActivePuddleCount > 0)
            {
                payload.SlurryPuddles = RevisionV4SavePayload.CaptureSlurryPuddles(ConcreteSlurrySystemRef);
            }
            else
            {
                payload.SlurryPuddles = null;
            }

            // Dalga Q1.4 (QA-AK-20): _pieceSettlementFlags (koy dokunulmazligi) eksiksiz serilestirilir
            int activePieceCount = 0;
            bool anySettlementFlag = false;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                activePieceCount++;
                if (_pieceSettlementFlags[i] != 0) anySettlementFlag = true;
            }
            if (anySettlementFlag && activePieceCount > 0)
            {
                var sfArr = new byte[activePieceCount];
                int dstSf = 0;
                for (int i = 0; i < _pieceCount && dstSf < activePieceCount; i++)
                {
                    if (_pieceRemoved[i] != 0) continue;
                    sfArr[dstSf++] = _pieceSettlementFlags[i];
                }
                payload.PieceSettlementFlags = sfArr;
            }
            else
            {
                payload.PieceSettlementFlags = null;
            }

            // Dalga Q2.4 (QA-AK-20): CargoCarriers (Wheelbarrow + LogAndSteelCart)
            _cargoCarrierSaveScratch.Clear();
            WheelbarrowControllerRef?.CaptureCargoSnapshots(_cargoCarrierSaveScratch);
            LogArchCartControllerRef?.CaptureCargoSnapshots(_cargoCarrierSaveScratch);
            payload.CargoCarriers = _cargoCarrierSaveScratch.Count > 0 ? _cargoCarrierSaveScratch.ToArray() : null;

            _potLifeSaveScratch.Clear();
            CaptureInventoryPotLifeCallback?.Invoke(_potLifeSaveScratch);

            if (SiteRigControllerRef != null)
            {
                SiteStationAndPileRegistry reg = SiteRigControllerRef.StationsAndPiles;
                SiteBomTrackerBuffer bom = reg.SiteBomTracker;
                if (bom.HasActivePlan)
                {
                    payload.HasActiveSiteBomPlan = true;
                    payload.SiteBomLowStockMask = bom.LowStockMask;
                    var req = default(SiteBomCounts);
                    var avail = default(SiteBomCounts);
                    for (int c = 0; c < SiteBomTrackerBuffer.CategoryCount; c++)
                    {
                        var cat = (SiteBomCategory)c;
                        req.Set(cat, bom.GetRequired(cat));
                        avail.Set(cat, bom.GetAvailable(cat));
                    }
                    payload.SiteBomRequired = req;
                    payload.SiteBomAvailable = avail;
                }

                if (reg.ActiveSitePileCount > 0)
                {
                    ReadOnlySpan<SiteMaterialPileRecord> span = reg.SitePilesSpan;
                    int cnt = 0;
                    for (int i = 0; i < span.Length; i++) if (span[i].IsActive) cnt++;
                    if (cnt > 0)
                    {
                        var arr = new SiteMaterialPileRecord[cnt];
                        int dst = 0;
                        for (int i = 0; i < span.Length && dst < cnt; i++)
                        {
                            if (span[i].IsActive) arr[dst++] = span[i];
                        }
                        payload.SitePiles = arr;
                    }
                }

                if (reg.ActiveTarpaulinShedCount > 0)
                {
                    ReadOnlySpan<SiteTarpaulinShedRecord> span = reg.TarpaulinShedsSpan;
                    int cnt = 0;
                    for (int i = 0; i < span.Length; i++) if (span[i].IsActive) cnt++;
                    if (cnt > 0)
                    {
                        var arr = new SiteTarpaulinShedRecord[cnt];
                        int dst = 0;
                        for (int i = 0; i < span.Length && dst < cnt; i++)
                        {
                            if (span[i].IsActive) arr[dst++] = span[i];
                        }
                        payload.TarpaulinSheds = arr;
                    }
                }

                if (reg.ActiveSiteBrazierCount > 0)
                {
                    ReadOnlySpan<SiteBrazierRecord> span = reg.SiteBraziersSpan;
                    int cnt = 0;
                    for (int i = 0; i < span.Length; i++) if (span[i].IsActive) cnt++;
                    if (cnt > 0)
                    {
                        var arr = new SiteBrazierRecord[cnt];
                        int dst = 0;
                        for (int i = 0; i < span.Length && dst < cnt; i++)
                        {
                            if (span[i].IsActive) arr[dst++] = span[i];
                        }
                        payload.SiteBraziers = arr;
                    }
                }

                if (reg.ActiveArchitecturalStationCount > 0)
                {
                    ReadOnlySpan<ArchitecturalStationRecord> span = reg.StationsSpan;
                    int cnt = 0;
                    for (int i = 0; i < span.Length; i++)
                    {
                        if (span[i].IsActive &&
                            (span[i].ActiveConcreteMix != ConcreteMixKind.None || span[i].IsSolidifiedExpiredBatch))
                        {
                            cnt++;
                        }
                    }
                    if (cnt > 0)
                    {
                        for (int i = 0; i < span.Length; i++)
                        {
                            ref readonly ArchitecturalStationRecord st = ref span[i];
                            if (!st.IsActive || (st.ActiveConcreteMix == ConcreteMixKind.None && !st.IsSolidifiedExpiredBatch))
                            {
                                continue;
                            }
                            _potLifeSaveScratch.Add(new RevisionV4PotLifeEntry
                            {
                                SlotOrStationId = (int)st.Id,
                                IsStationTrough = 1,
                                IsContinuousMixerPowered = st.IsContinuousMixerRunning ? (byte)1 : (byte)0,
                                PotLife = new ConcretePotLifeState
                                {
                                    MixKind = st.ActiveConcreteMix,
                                    IsActive = st.ActiveConcreteMix != ConcreteMixKind.None ? (byte)1 : (byte)0,
                                    IsExpiredSolidified = st.IsSolidifiedExpiredBatch ? (byte)1 : (byte)0,
                                    TotalPotLifeSeconds = st.PotLifeTotalSec,
                                    RemainingSeconds = st.PotLifeRemainingSec
                                }
                            });
                        }
                    }
                }
            }

            payload.PotLifeEntries = _potLifeSaveScratch.Count > 0 ? _potLifeSaveScratch.ToArray() : null;

            return payload;
        }

        public void WriteBinaryState(System.IO.BinaryWriter bw)
        {
            if (bw == null) return;

            int activePieces = 0;
            for (int i = 0; i < _pieceCount; i++)
                if (_pieceRemoved[i] == 0) activePieces++;

            WriteStreamHeader(bw, BinaryFormatVersion, _nextPieceId, _nextBondId, _nextIslandId, activePieces);

            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                FacetedVoxelTriangle[]? customTris = (_gablePieceRole[i] != 0 || _pieceGeometryShapeKind[i] == 2)
                    ? _pieceCustomLocalTris[i]
                    : null;

                var rec = new BridgePieceBinaryRecord
                {
                    Piece = _pieces[i],
                    Soil = _soilProfiles[i],
                    Carpentry = _carpentryProfiles[i],
                    MaterialId = _pieceMaterialIds[i],
                    GablePieceRole = _gablePieceRole[i],
                    GableWattleState = _gableWattleState[i],
                    WallPlasterStage = _wallPlasterStage[i],
                    WallPlasterCure01 = _wallPlasterCure01[i],
                    InteriorRoleFlags = _interiorRoleFlags[i],
                    PlankStripCount = _plankStripCount[i],
                    StructuralRole = _pieceRole[i],
                    MortarType = _pieceMortarType[i],
                    CureRatio01 = _pieceCureRatio01[i],
                    MaturityDegSec = _pieceMaturityDegSec[i],
                    TempFlags = _pieceTempFlags[i],
                    FillRatio01 = _pieceFillRatio01[i],
                    PaintColorId = _piecePaintColorId[i],
                    ConcreteMix = (ConcreteMixKind)_pieceConcreteMixKind[i],
                    AirVoid01 = _pieceAirVoid01[i],
                    LinkedSlurryPuddleIdx = (short)Math.Clamp(_pieceLinkedSlurryPuddleIdx[i], -1, ViscousConcreteSlurrySystem.MaxActivePuddles - 1),
                    WoodSpeciesId = (byte)_pieces[i].Species,
                    RealWidthM = _pieceRealWidthM[i] > 0.005f ? _pieceRealWidthM[i] : _pieces[i].HalfExtents.X * 2f,
                    RealThicknessM = _pieceRealThicknessM[i] > 0.005f ? _pieceRealThicknessM[i] : _pieces[i].HalfExtents.Z * 2f,
                    Moisture01 = _pieceMoisture01[i],
                    Decay01 = _pieceDecay01[i],
                    SawCutProgress01 = _pieceSawCutProgress01[i],
                    EnvDamageFlags = _pieceEnvDamageFlags[i],
                    PlacedAtGameSec = _piecePlacedAtGameSec[i],
                    StructuralMetaFlags = _pieceStructuralMetaFlags[i],
                    CustomLocalTris = customTris
                };
                WritePieceBinaryRecord(bw, in rec, BinaryFormatVersion);
            }

            int activeBonds = 0;
            for (int b = 0; b < _bondCount; b++)
                if (_bonds[b].IsActive != 0) activeBonds++;
            bw.Write(activeBonds);

            for (int b = 0; b < _bondCount; b++)
            {
                if (_bonds[b].IsActive == 0) continue;
                WriteBondBinaryRecord(bw, in _bonds[b], BinaryFormatVersion);
            }

            RevisionV4SavePayload payloadToWrite = CaptureLiveRevisionV4Payload();
            payloadToWrite.WriteTo(bw);

            RevisionV5SavePayload v5ToWrite = CaptureLiveRevisionV5Payload();
            v5ToWrite.WriteTo(bw);

            RevisionV6SavePayload v6ToWrite = new RevisionV6SavePayload
            {
                BridgeElapsedTimeSec = _bridgeElapsedTimeSec,
                Flags = _revisionV6Payload.Flags
            };
            _revisionV6Payload = v6ToWrite;
            v6ToWrite.WriteTo(bw);

            var activeMetaFlags = new byte[activePieces];
            int metaWriteIdx = 0;
            for (int i = 0; i < _pieceCount; i++)
            {
                if (_pieceRemoved[i] != 0) continue;
                activeMetaFlags[metaWriteIdx++] = _pieceStructuralMetaFlags[i];
            }
            RevisionV7SavePayload v7ToWrite = new RevisionV7SavePayload
            {
                StructuralMetaFlags = activeMetaFlags,
                Plans = _revisionV7Payload.Plans,
                HighRiseStations = _revisionV7Payload.HighRiseStations
            };
            _revisionV7Payload = v7ToWrite;
            v7ToWrite.WriteTo(bw);
        }

        private RevisionV5SavePayload CaptureLiveRevisionV5Payload()
        {
            RevisionV5SavePayload payload = _revisionV5Payload;
            if (InteriorControllerRef != null)
            {
                payload.AssemblyBenches = InteriorControllerRef.CaptureAssemblyBenchesForSaveV5();
                payload.CompositeDoors = InteriorControllerRef.CaptureCompositeDoorsForSaveV5();
            }
            if (CapturePlayerCarryStateCallback != null)
            {
                PhysicalCarryState? liveCarry = CapturePlayerCarryStateCallback();
                if (liveCarry.HasValue)
                {
                    payload.HasPlayerCarryState = true;
                    payload.PlayerCarryState = liveCarry.Value;
                }
            }
            return payload;
        }

        public void ReadBinaryState(
            System.IO.BinaryReader br,
            Material? sharedVoxelMat,
            bool skipInteriorV5Restore = false)
        {
            TryReadBinaryState(br, sharedVoxelMat, out _, skipInteriorV5Restore);
        }

        public bool TryReadBinaryState(
            System.IO.BinaryReader? br,
            Material? sharedVoxelMat,
            out BinarySaveReadStatus status,
            bool skipInteriorV5Restore = false)
        {
            if (!TryReadAndValidateStreamHeader(
                    br,
                    out int formatVersion,
                    out uint nextPieceId,
                    out uint nextBondId,
                    out int nextIslandId,
                    out int count,
                    out status))
            {
                if (status == BinarySaveReadStatus.LegacyVersionResetRequired)
                {
                    DisposeAll();
                    LastLoadedBinaryFormatVersion = BinaryFormatVersion;
                    LastBinaryReadWarningMessage = FormatLegacyVersionWarning(formatVersion);
#if UNITY_5_3_OR_NEWER
                    Debug.LogWarning(LastBinaryReadWarningMessage);
#endif
                }
                else
                {
                    LastBinaryReadWarningMessage = CorruptV7SaveWarningMessage;
                }
                LastBinaryReadStatus = status;
                return false;
            }
            LastBinaryReadWarningMessage = string.Empty;

            System.IO.BinaryReader reader = br!;
            DisposeAll();
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            Material? useMat = sharedVoxelMat != null ? sharedVoxelMat : _lastSharedVoxelMat;

            LastLoadedBinaryFormatVersion = formatVersion;
            _nextPieceId = nextPieceId;
            _nextBondId = nextBondId;
            _nextIslandId = nextIslandId;

            EnsurePieceCapacity(count);
            _pieceCount = count;

            for (int i = 0; i < count; i++)
            {
                if (!TryReadPieceBinaryRecord(reader, formatVersion, _meshScratch, out BridgePieceBinaryRecord rec, out status))
                {
                    DisposeAll();
                    LastBinaryReadStatus = status;
                    return false;
                }

                RigidStructurePiece p = rec.Piece;
                _pieces[i] = p;
                _soilProfiles[i] = rec.Soil;
                _carpentryProfiles[i] = rec.Carpentry;
                _pieceMaterialIds[i] = rec.MaterialId;
                _gablePieceRole[i] = rec.GablePieceRole;
                _gableWattleState[i] = rec.GableWattleState;
                _wallPlasterStage[i] = rec.WallPlasterStage;
                _wallPlasterCure01[i] = rec.WallPlasterCure01;
                _interiorRoleFlags[i] = rec.InteriorRoleFlags;
                _plankStripCount[i] = rec.PlankStripCount;
                _pieceRemoved[i] = 0;
                _pieceIdToIdx[p.PieceId] = i;
                _pieceVisuals[i] = null;
                _pieceFastenerPins[i] = default;
                _pieceRafterHardware[i] = default;
                _pieceIsInBakedChunk[i] = 0;
                _pieceSettleAccumSec[i] = 0f;
                _pieceDynamicAgeSec[i] = 0f;
                _pieceSettlementFlags[i] = 0;
                _activeDynamicSlotOfPiece[i] = -1;
                _pieceHalfExtents[i] = ToUnityVec3(p.HalfExtents);
                ResetPieceStructuralMetadataSlot(i);
                if (formatVersion >= 3)
                {
                    _pieceRole[i] = rec.StructuralRole;
                    _pieceMortarType[i] = rec.MortarType;
                    _pieceCureRatio01[i] = rec.CureRatio01;
                    _pieceMaturityDegSec[i] = rec.MaturityDegSec;
                    _pieceTempFlags[i] = rec.TempFlags;
                    _pieceFillRatio01[i] = rec.FillRatio01;
                    _piecePaintColorId[i] = rec.PaintColorId;
                }
                if (formatVersion >= 4)
                {
                    _pieceConcreteMixKind[i] = (byte)rec.ConcreteMix;
                    _pieceAirVoid01[i] = rec.AirVoid01;
                    _pieceLinkedSlurryPuddleIdx[i] = rec.LinkedSlurryPuddleIdx;
                }
                else if (_pieceMortarType[i] == (byte)MortarType.PortlandConcrete)
                {
                    _pieceConcreteMixKind[i] = (byte)rec.ConcreteMix;
                    _pieceAirVoid01[i] = rec.AirVoid01;
                    _pieceLinkedSlurryPuddleIdx[i] = -1;
                }

                // v5 (ve v1..v4 geriye uyumlu varsayilanlar)
                _pieceRealWidthM[i] = rec.RealWidthM;
                _pieceRealThicknessM[i] = rec.RealThicknessM;
                _pieceMoisture01[i] = rec.Moisture01;
                _pieceDecay01[i] = rec.Decay01;
                _pieceSawCutProgress01[i] = rec.SawCutProgress01;
                // v7 temiz kayit (EnvDamageFlags, PlacedAtGameSec, StructuralMetaFlags)
                _pieceEnvDamageFlags[i] = rec.EnvDamageFlags;
                _piecePlacedAtGameSec[i] = rec.PlacedAtGameSec;
                _pieceStructuralMetaFlags[i] = rec.StructuralMetaFlags;
                if (_pieceRemoved[i] == 0) _livePieceCount++;

                if (p.State == RigidTimberState.StaticLooseEntity)
                {
                    p.State = RigidTimberState.RestingUnfastened;
                    p.InvMass = 0f;
                    _pieces[i] = p;
                }
                else if (p.State == RigidTimberState.DynamicActive)
                {
                    RegisterActiveDynamicPiece(i);
                }
                _pieceAnchoredNotified[i] = (byte)(p.State == RigidTimberState.StaticAnchored ? 1 : 0);

                if (rec.CustomLocalTris != null && rec.CustomLocalTris.Length > 0)
                {
                    _pieceCustomLocalTris[i] = rec.CustomLocalTris;
                    _pieceGeometryShapeKind[i] = 2;
                }
                else
                {
                    _pieceCustomLocalTris[i] = null;
                    byte matId = rec.MaterialId;
                    bool isRebarCyl = p.Kind == RigidTimberPieceKind.ConcreteElement && matId == MaterialIdCatalog.SteelRebarMesh;
                    bool isSteelBraceCyl = p.Kind == RigidTimberPieceKind.SteelHBeam && _pieceRole[i] == (byte)StructuralElementRole.SteelXBrace;
                    bool isBoxPiece = !isRebarCyl && !isSteelBraceCyl && (
                        p.Kind == RigidTimberPieceKind.Plank
                        || p.Kind == RigidTimberPieceKind.RoofSheathing
                        || p.Kind == RigidTimberPieceKind.MasonryBlock
                        || p.Kind == RigidTimberPieceKind.ConcreteElement
                        || p.Kind == RigidTimberPieceKind.FormworkPanel
                        || p.Kind == RigidTimberPieceKind.SteelDeck
                        || p.Kind == RigidTimberPieceKind.SteelHBeam
                        || MathF.Abs(p.HalfExtents.X - p.HalfExtents.Z) > 0.025f);
                    _pieceGeometryShapeKind[i] = isBoxPiece ? (byte)1 : (byte)0;
                }

                SyncPieceVisualLifecycle(i, useMat);
            }

            if (!HasRemainingStreamBytes(reader, 4L))
            {
                DisposeAll();
                status = BinarySaveReadStatus.TruncatedPayload;
                LastBinaryReadStatus = status;
                return false;
            }

            int rawBCount;
            try
            {
                rawBCount = reader.ReadInt32();
            }
            catch (Exception)
            {
                DisposeAll();
                status = BinarySaveReadStatus.TruncatedPayload;
                LastBinaryReadStatus = status;
                return false;
            }

            if (rawBCount < 0 || rawBCount > MaxSerializedBondsCap)
            {
                DisposeAll();
                status = BinarySaveReadStatus.InvalidSectionCount;
                LastBinaryReadStatus = status;
                return false;
            }

            EnsureBondCapacity(rawBCount);
            _bondCount = rawBCount;
            for (int b = 0; b < rawBCount; b++)
            {
                if (!TryReadBondBinaryRecord(reader, formatVersion, out _bonds[b], out status))
                {
                    DisposeAll();
                    LastBinaryReadStatus = status;
                    return false;
                }
            }

            if (formatVersion >= 4)
            {
                if (!RevisionV4SavePayload.TryReadFrom(reader, out _revisionV4Payload, out status))
                {
                    DisposeAll();
                    LastBinaryReadStatus = status;
                    return false;
                }
                NearSiteBrazierHint = _revisionV4Payload.NearSiteBrazierHint;
                WeatherAmbientTempC = _revisionV4Payload.WeatherAmbientTempC;
                WeatherUnderRain = _revisionV4Payload.WeatherUnderRain;

                // Dalga Q1.4 (QA-AK-20): Kayitli _pieceSettlementFlags (koy dokunulmazligi) geri yukle!
                if (_revisionV4Payload.PieceSettlementFlags != null)
                {
                    int sfRestoreCount = Math.Min(_pieceCount, _revisionV4Payload.PieceSettlementFlags.Length);
                    for (int i = 0; i < sfRestoreCount; i++)
                    {
                        _pieceSettlementFlags[i] = _revisionV4Payload.PieceSettlementFlags[i];
                    }
                }

                int restoredPuddles = 0;
                int restoredPiles = 0;
                int restoredSheds = 0;
                int restoredBraziers = 0;

                if (ConcreteSlurrySystemRef != null)
                {
                    if (_revisionV4Payload.SlurryPuddles != null &&
                        _revisionV4Payload.SlurryPuddles.Length > 0)
                    {
                        restoredPuddles = RevisionV4SavePayload.RestoreSlurryPuddles(
                            ConcreteSlurrySystemRef,
                            _revisionV4Payload.SlurryPuddles);
                    }
                    else
                    {
                        // 0 birikinti kaydedildiyse onceki sahneden kalan bayat beton birikintilerini temizle!
                        ConcreteSlurrySystemRef.ClearAll();
                    }
                    ConcreteSlurryVisualControllerRef?.SyncFromSystem(ConcreteSlurrySystemRef, 0xFFFF, useMat);
                }

                if (SiteRigControllerRef != null)
                {
                    RestoreLiveSiteRigFromRevisionV4(
                        SiteRigControllerRef,
                        in _revisionV4Payload,
                        useMat,
                        out restoredPiles,
                        out restoredSheds,
                        out restoredBraziers);
                }

                RestoreInventoryPotLifeCallback?.Invoke(_revisionV4Payload.PotLifeEntries);

                if (RevisionDiagnosticLogger.Enabled)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        RevisionV4SavePayload.SaveRestoreLogTag,
                        nameof(TryReadBinaryState),
                        $"formatVer={formatVersion} pieces={_pieceCount} bonds={_bondCount} puddles={restoredPuddles} piles={restoredPiles} sheds={restoredSheds} braziers={restoredBraziers} bom={_revisionV4Payload.HasActiveSiteBomPlan}");
                }
            }
            else
            {
                _revisionV4Payload = RevisionV4SavePayload.CreateDefault();
            }

            if (formatVersion >= 5)
            {
                if (!RevisionV5SavePayload.TryReadFrom(reader, out _revisionV5Payload, out status))
                {
                    DisposeAll();
                    LastBinaryReadStatus = status;
                    return false;
                }
                if (!skipInteriorV5Restore)
                {
                    InteriorControllerRef?.RestoreFromSaveV5(in _revisionV5Payload, useMat);
                }
                if (_revisionV5Payload.HasPlayerCarryState)
                {
                    RestorePlayerCarryStateCallback?.Invoke(_revisionV5Payload.PlayerCarryState);
                }
            }
            else
            {
                _revisionV5Payload = RevisionV5SavePayload.CreateDefault();
            }

            if (formatVersion >= 6)
            {
                if (!RevisionV6SavePayload.TryReadFrom(reader, out _revisionV6Payload, out status))
                {
                    DisposeAll();
                    LastBinaryReadStatus = status;
                    LastBinaryReadWarningMessage = CorruptV7SaveWarningMessage;
                    return false;
                }
                _bridgeElapsedTimeSec = MathF.Max(0f, _revisionV6Payload.BridgeElapsedTimeSec);
            }
            else
            {
                _revisionV6Payload = RevisionV6SavePayload.CreateDefault();
                _bridgeElapsedTimeSec = 0f;
            }

            if (!RevisionV7SavePayload.TryReadFrom(reader, out _revisionV7Payload, out status))
            {
                DisposeAll();
                LastBinaryReadStatus = status;
                LastBinaryReadWarningMessage = CorruptV7SaveWarningMessage;
                return false;
            }
            if (_revisionV7Payload.StructuralMetaFlags != null)
            {
                int mfCount = Math.Min(_pieceCount, _revisionV7Payload.StructuralMetaFlags.Length);
                for (int i = 0; i < mfCount; i++)
                {
                    _pieceStructuralMetaFlags[i] = _revisionV7Payload.StructuralMetaFlags[i];
                }
            }

            MarkStructureDirty();
            _needsStaticReeval = false;
            _dirtyIslandIds.Clear();
            _reevalAllIslands = false;
            FlushDirtyStaticTimberChunks(useMat);
            // 5N1K Alan 7: Frame 0 sahte cokme kaskadini onle (3 kare Watchdog/OnTerrainVoxelChanged kilidi).
            SuspendWatchdogAfterLoad(DefaultPostLoadWatchdogSuspendFrames);
            status = BinarySaveReadStatus.Success;
            LastBinaryReadStatus = BinarySaveReadStatus.Success;
            return true;
        }

        private static readonly FieldInfo? s_SiteRigPileVisualsField =
            typeof(Stage1TimberSiteRigController).GetField("_pileVisuals", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo? s_SiteRigPileFillVisualsField =
            typeof(Stage1TimberSiteRigController).GetField("_pileFillVisuals", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo? s_SiteRigPileRenderedCountsField =
            typeof(Stage1TimberSiteRigController).GetField("_pileVisualRenderedCounts", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo? s_SiteRigShedVisualsField =
            typeof(Stage1TimberSiteRigController).GetField("_tarpaulinShedVisuals", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo? s_SiteRigBrazierVisualsField =
            typeof(Stage1TimberSiteRigController).GetField("_siteBrazierVisuals", BindingFlags.Instance | BindingFlags.NonPublic);

        private static void RestoreLiveSiteRigFromRevisionV4(
            Stage1TimberSiteRigController rigCtrl,
            in RevisionV4SavePayload payload,
            Material? sharedVoxelMat,
            out int restoredPiles,
            out int restoredSheds,
            out int restoredBraziers)
        {
            restoredPiles = 0;
            restoredSheds = 0;
            restoredBraziers = 0;

            SiteStationAndPileRegistry reg = rigCtrl.StationsAndPiles;
            if (payload.HasActiveSiteBomPlan)
            {
                rigCtrl.SiteBomTracker.RecomputeBom(in payload.SiteBomRequired, in payload.SiteBomAvailable);
            }

            uint maxSeenId = RevisionV4SavePayload.LiveRestoreAccess.ReadRegistryNextId(reg);
            if (maxSeenId > 0u) maxSeenId--;

            // 1) SiteTarpaulinShed (3B sahne nesnesi + tam kayit alanlari)
            if (payload.TarpaulinSheds != null && payload.TarpaulinSheds.Length > 0)
            {
                GameObject?[]? shedVisuals = s_SiteRigShedVisualsField?.GetValue(rigCtrl) as GameObject?[];
                if (shedVisuals != null)
                {
                    for (int i = 0; i < shedVisuals.Length; i++)
                    {
                        if (shedVisuals[i] != null)
                        {
                            DestroyUnityObjectSafe(shedVisuals[i]);
                            shedVisuals[i] = null;
                        }
                    }
                }

                Span<uint> oldShedIds = stackalloc uint[SiteStationAndPileRegistry.MaxTarpaulinSheds];
                int oldShedCount = 0;
                ReadOnlySpan<SiteTarpaulinShedRecord> curSheds = reg.TarpaulinShedsSpan;
                for (int i = 0; i < curSheds.Length && oldShedCount < oldShedIds.Length; i++)
                {
                    if (curSheds[i].IsActive && curSheds[i].Id != 0u)
                    {
                        oldShedIds[oldShedCount++] = curSheds[i].Id;
                    }
                }
                for (int i = 0; i < oldShedCount; i++)
                {
                    rigCtrl.TryRemoveSiteTarpaulinShed(oldShedIds[i]);
                }

                SiteTarpaulinShedRecord[]? shedsArr =
                    RevisionV4SavePayload.LiveRestoreAccess.RegistryShedsField?.GetValue(reg) as SiteTarpaulinShedRecord[];
                for (int i = 0; i < payload.TarpaulinSheds.Length && restoredSheds < SiteStationAndPileRegistry.MaxTarpaulinSheds; i++)
                {
                    SiteTarpaulinShedRecord savedShed = payload.TarpaulinSheds[i];
                    if (!savedShed.IsActive) continue;
                    float radius = savedShed.ShelterRadiusM > 0f
                        ? Mathf.Clamp(savedShed.ShelterRadiusM, 1.0f, 6.0f)
                        : SiteStationAndPileRegistry.DefaultTarpaulinShedShelterRadiusM;
                    float canopyH = savedShed.CanopyHeightM > 0f
                        ? Mathf.Clamp(savedShed.CanopyHeightM, 1.4f, 4.5f)
                        : SiteStationAndPileRegistry.DefaultTarpaulinShedCanopyHeightM;

                    if (!rigCtrl.TryPlaceSiteTarpaulinShed(
                            ToUnityVec3(savedShed.Position),
                            savedShed.YawDegrees,
                            sharedVoxelMat,
                            out uint placedShedId,
                            out _,
                            radius))
                    {
                        break;
                    }

                    uint finalId = savedShed.Id != 0u ? savedShed.Id : placedShedId;
                    if (finalId > maxSeenId) maxSeenId = finalId;
                    if (shedsArr != null)
                    {
                        for (int s = 0; s < shedsArr.Length; s++)
                        {
                            if (shedsArr[s].IsActive && shedsArr[s].Id == placedShedId)
                            {
                                shedsArr[s].Id = finalId;
                                shedsArr[s].ShelterRadiusM = radius;
                                shedsArr[s].CanopyHeightM = canopyH;
                                break;
                            }
                        }
                    }
                    restoredSheds++;
                }
            }

            // 2) SiteBrazier (3B sahne nesnesi + tam FuelCount / BurnRemainingSec / IsLit alanlari)
            if (payload.SiteBraziers != null && payload.SiteBraziers.Length > 0)
            {
                GameObject?[]? brazierVisuals = s_SiteRigBrazierVisualsField?.GetValue(rigCtrl) as GameObject?[];
                if (brazierVisuals != null)
                {
                    for (int i = 0; i < brazierVisuals.Length; i++)
                    {
                        if (brazierVisuals[i] != null)
                        {
                            DestroyUnityObjectSafe(brazierVisuals[i]);
                            brazierVisuals[i] = null;
                        }
                    }
                }

                Span<uint> oldBrazierIds = stackalloc uint[SiteStationAndPileRegistry.MaxSiteBraziers];
                int oldBrazierCount = 0;
                ReadOnlySpan<SiteBrazierRecord> curBraziers = reg.SiteBraziersSpan;
                for (int i = 0; i < curBraziers.Length && oldBrazierCount < oldBrazierIds.Length; i++)
                {
                    if (curBraziers[i].IsActive && curBraziers[i].Id != 0u)
                    {
                        oldBrazierIds[oldBrazierCount++] = curBraziers[i].Id;
                    }
                }
                for (int i = 0; i < oldBrazierCount; i++)
                {
                    rigCtrl.TryRemoveSiteBrazier(oldBrazierIds[i]);
                }

                SiteBrazierRecord[]? braziersArr =
                    RevisionV4SavePayload.LiveRestoreAccess.RegistryBraziersField?.GetValue(reg) as SiteBrazierRecord[];
                for (int i = 0; i < payload.SiteBraziers.Length && restoredBraziers < SiteStationAndPileRegistry.MaxSiteBraziers; i++)
                {
                    SiteBrazierRecord savedBz = payload.SiteBraziers[i];
                    if (!savedBz.IsActive) continue;
                    int seedFuel = Math.Max((int)savedBz.FuelCount, savedBz.IsLit ? 1 : 0);
                    if (!rigCtrl.TryPlaceSiteBrazier(
                            ToUnityVec3(savedBz.Position),
                            seedFuel,
                            savedBz.IsLit,
                            sharedVoxelMat,
                            out uint placedBrazierId,
                            out _))
                    {
                        break;
                    }

                    uint finalId = savedBz.Id != 0u ? savedBz.Id : placedBrazierId;
                    if (finalId > maxSeenId) maxSeenId = finalId;
                    if (braziersArr != null)
                    {
                        for (int b = 0; b < braziersArr.Length; b++)
                        {
                            if (braziersArr[b].IsActive && braziersArr[b].Id == placedBrazierId)
                            {
                                braziersArr[b].Id = finalId;
                                braziersArr[b].HeatRadiusM = savedBz.HeatRadiusM > 0f
                                    ? Mathf.Clamp(savedBz.HeatRadiusM, 1.5f, 8.0f)
                                    : SiteStationAndPileRegistry.DefaultSiteBrazierHeatRadiusM;
                                braziersArr[b].FuelCount = savedBz.FuelCount;
                                braziersArr[b].BurnRemainingSec = float.IsFinite(savedBz.BurnRemainingSec)
                                    ? Mathf.Max(0f, savedBz.BurnRemainingSec)
                                    : 0f;
                                braziersArr[b].IsLit = savedBz.IsLit;
                                break;
                            }
                        }
                    }
                    restoredBraziers++;
                }
            }

            // 3) SiteMaterialPile (3B palet/tekne tabani + ayrik 3B tugla/kalas/harc FillMesh + CurrentCount)
            if (payload.SitePiles != null && payload.SitePiles.Length > 0)
            {
                GameObject?[]? pileVisuals = s_SiteRigPileVisualsField?.GetValue(rigCtrl) as GameObject?[];
                GameObject?[]? pileFillVisuals = s_SiteRigPileFillVisualsField?.GetValue(rigCtrl) as GameObject?[];
                int[]? renderedCounts = s_SiteRigPileRenderedCountsField?.GetValue(rigCtrl) as int[];
                if (pileVisuals != null)
                {
                    for (int i = 0; i < pileVisuals.Length; i++)
                    {
                        if (pileVisuals[i] != null)
                        {
                            DestroyUnityObjectSafe(pileVisuals[i]);
                            pileVisuals[i] = null;
                        }
                        if (pileFillVisuals != null && i < pileFillVisuals.Length)
                        {
                            pileFillVisuals[i] = null;
                        }
                        if (renderedCounts != null && i < renderedCounts.Length)
                        {
                            renderedCounts[i] = -1;
                        }
                    }
                }

                SiteMaterialPileRecord[]? pilesArr =
                    RevisionV4SavePayload.LiveRestoreAccess.RegistryPilesField?.GetValue(reg) as SiteMaterialPileRecord[];
                if (pilesArr != null)
                {
                    Array.Clear(pilesArr, 0, pilesArr.Length);
                    RevisionV4SavePayload.LiveRestoreAccess.SetActivePileCount?.Invoke(reg, 0);
                }

                uint lastPileId = 0u;
                for (int i = 0; i < payload.SitePiles.Length && restoredPiles < SiteStationAndPileRegistry.MaxSitePiles; i++)
                {
                    SiteMaterialPileRecord savedPile = payload.SitePiles[i];
                    if (!savedPile.IsActive) continue;
                    byte effMat = savedPile.MaterialId != 0
                        ? savedPile.MaterialId
                        : SitePileMeshBuilder.ResolveDefaultMaterialForPileKind(savedPile.Kind);

                    if (!rigCtrl.TryPlaceSiteMaterialPile(
                            savedPile.Kind,
                            effMat,
                            ToUnityVec3(savedPile.Position),
                            sharedVoxelMat,
                            out uint placedPileId,
                            out _))
                    {
                        break;
                    }

                    uint finalId = savedPile.Id != 0u ? savedPile.Id : placedPileId;
                    if (finalId > maxSeenId) maxSeenId = finalId;
                    int cap = savedPile.MaxCapacity > 0
                        ? savedPile.MaxCapacity
                        : SiteStationAndPileRegistry.GetDefaultPileCapacity(savedPile.Kind);
                    int clampedCount = Math.Clamp(savedPile.CurrentCount, 0, cap);

                    if (pilesArr != null)
                    {
                        for (int p = 0; p < pilesArr.Length; p++)
                        {
                            if (pilesArr[p].IsActive && pilesArr[p].Id == placedPileId)
                            {
                                pilesArr[p].Id = finalId;
                                pilesArr[p].MaterialId = effMat;
                                pilesArr[p].MaxCapacity = cap;
                                pilesArr[p].CurrentCount = clampedCount;
                                break;
                            }
                        }
                    }

                    rigCtrl.RefreshSitePileVisual(finalId, sharedVoxelMat);
                    lastPileId = finalId;
                    restoredPiles++;
                }

                if (lastPileId != 0u)
                {
                    RevisionV4SavePayload.LiveRestoreAccess.SetLastModifiedPileId?.Invoke(reg, lastPileId);
                }
            }

            RevisionV4SavePayload.RestoreStationPotLifeEntries(reg, payload.PotLifeEntries);
            RevisionV4SavePayload.LiveRestoreAccess.AdvanceRegistryNextId(reg, maxSeenId + 1u);
        }

        private static SysVec3 ToSysVec3(Vector3 v) => new SysVec3(v.x, v.y, v.z);
        private static Vector3 ToUnityVec3(SysVec3 v) => new Vector3(v.X, v.Y, v.Z);
        private static SysQuat ToSysQuat(Quaternion q) => new SysQuat(q.x, q.y, q.z, q.w);
        private static Quaternion ToUnityQuat(SysQuat q) => new Quaternion(q.X, q.Y, q.Z, q.W);
    }
}
#endif
