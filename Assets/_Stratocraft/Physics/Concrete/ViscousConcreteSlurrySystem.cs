#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Physics.Concrete
{
    /// <summary>
    /// Faz R3 (DOK3 §3.3 &amp; DOK4 §4): 0.20 m x 0.20 m alt-voksel Bingham bulamac sutunu (20 byte, 0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct SlurryColumnCell
    {
        public float BaseElevationM;
        public float FluidDepthM;
        public float AirVoid01;
        public float Cure01;
        public ConcreteMixKind MixKind;
        public byte IsConfined;
        public byte IsSettled;
        public byte HasFrostDamage;

        public readonly bool HasFluid => FluidDepthM > 1e-5f && MixKind != ConcreteMixKind.None;

        public readonly float SurfaceElevationM => BaseElevationM + FluidDepthM;

        /// <summary>
        /// StratocraftUberShader.hlsl TEXCOORD6.x (mortarWetness01) kanali icin [0..1] islaklik degeri (+0.0 MB doku).
        /// </summary>
        public readonly float MortarWetness01 => HasFluid ? Math.Clamp(1.0f - Cure01, 0f, 1f) : 0f;
    }

    /// <summary>
    /// Faz R3: Sabit havuzdaki (0..15) aktif veya yerlesmis bir beton bulamac adasinin (16x16 = 3.20 m x 3.20 m) ust verisi.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct SlurryPuddleHeader
    {
        public int PuddleIndex;
        public byte IsActive;
        public byte IsConfinedFormwork;
        public byte IsFlowSettled;
        public byte IsFullyCured;
        public ConcreteMixKind DominantMixKind;
        public byte WasBlownOut;
        public byte IsSubmergedUnderwater;
        public byte LoggedWashoutOrFrost;
        public ushort WetCellCount;
        public ushort ConfinedCellCount;
        public float OriginWorldX;
        public float OriginWorldZ;
        public float ReferenceWorldY;
        public float FormCenterX;
        public float FormCenterZ;
        public float FormHalfX;
        public float FormHalfZ;
        public float TotalVolumeLiters;
        public float MaxFluidDepthM;
        public float MinSurfaceElevationM;
        public float MaxSurfaceElevationM;
        public float AverageAirVoid01;
        public float AverageCure01;
        public float CompactionFluidizeTimerSec;
        public float CompactionYieldFactor;
        public float LastVisualCure01;
        public long LastTouchOrder;

        public readonly SysVec3 GridCenterWorld => new SysVec3(
            OriginWorldX + (ViscousConcreteSlurrySystem.PuddleSpanM * 0.5f),
            ReferenceWorldY,
            OriginWorldZ + (ViscousConcreteSlurrySystem.PuddleSpanM * 0.5f));
    }

    /// <summary>
    /// Faz R3 (DOK1 §3.3, DOK3 §3.3, AK-15..AK-18): Su ve Lav cozucusunden %100 izole (0 diff),
    /// sabit on-ayrilmis seyrek havuzlu (16 ada x 16x16 = 4096 sutun, 0.20 m cozunurluk, 0 B/kare steady-state GC)
    /// Bingham-Plastik Yukseklik Alani Beton Bulamaci (Slump Puddle &amp; Kalip Ici Yukselme) cozucusu.
    /// </summary>
    public sealed class ViscousConcreteSlurrySystem
    {
        public const string LogTagSlurry = "[R3-SLURRY]";

        public const int MaxActivePuddles = 16;
        public const int GridDim = 16;
        public const int CellsPerPuddle = GridDim * GridDim; // 256
        public const int TotalPooledCells = MaxActivePuddles * CellsPerPuddle; // 4096

        public const float CellSizeM = ConcreteMixConstants.SlurryCellSizeM; // 0.20 m
        public const float CellAreaM2 = CellSizeM * CellSizeM; // 0.04 m^2
        public const float PuddleSpanM = GridDim * CellSizeM; // 3.20 m
        public const float DiagonalCellDistanceM = CellSizeM * 1.41421356f;

        private const float MinActiveDepthM = 1e-5f;
        private const float SettleDeltaDepthEpsilonM = 8e-5f;
        private const float ConfinedInternalLevelingSlope = 0.0015f;
        private const float MaxInternalSubStepDt = 0.02f;
        private const int MaxSubStepsPerTick = 24;
        private const float BinghamMobilityScale = 165.0f;
        private const float CompactionSearchRadiusM = 1.35f;
        private const float CompactionBrushRadiusM = 0.85f;

        // 8 komsu ofsetleri (4 eksenel + 4 kosegen -> izotropik yuvarlak Slump Puddle!)
        private static readonly int[] NeighborDx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] NeighborDz = { 0, 0, 1, -1, 1, -1, 1, -1 };
        private static readonly float[] NeighborDistM =
        {
            CellSizeM, CellSizeM, CellSizeM, CellSizeM,
            DiagonalCellDistanceM, DiagonalCellDistanceM, DiagonalCellDistanceM, DiagonalCellDistanceM
        };
        private static readonly float[] NeighborConductanceWeight =
        {
            1.0f, 1.0f, 1.0f, 1.0f,
            0.70710678f, 0.70710678f, 0.70710678f, 0.70710678f
        };

        private readonly SlurryPuddleHeader[] _puddles = new SlurryPuddleHeader[MaxActivePuddles];
        private readonly SlurryColumnCell[] _cells = new SlurryColumnCell[TotalPooledCells];
        private readonly float[] _deltaDepthScratch = new float[CellsPerPuddle];
        private readonly float[] _outFluxScratch = new float[8];
        private readonly int[] _confinedIndicesScratch = new int[CellsPerPuddle];

        private long _touchSequence;
        private int _activePuddleCount;
        private int _pendingDirtyMask;

        /// <summary>Simulasyon gecis loglarini (SettleComplete vb.) kontrol eder; normalde aciktir.</summary>
        public bool EmitTransitionLogs = true;

        public ViscousConcreteSlurrySystem()
        {
            for (int p = 0; p < MaxActivePuddles; p++)
            {
                _puddles[p].PuddleIndex = p;
            }
        }

        public int ActivePuddleCount => _activePuddleCount;

        public int PendingDirtyMask => _pendingDirtyMask;

        public ReadOnlySpan<SlurryPuddleHeader> PuddleHeadersSpan => _puddles;

        public ReadOnlySpan<SlurryColumnCell> AllCellsSpan => _cells;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ReadOnlySpan<SlurryColumnCell> GetPuddleCellsSpan(int puddleIdx)
        {
            if ((uint)puddleIdx >= MaxActivePuddles)
            {
                return ReadOnlySpan<SlurryColumnCell>.Empty;
            }
            return new ReadOnlySpan<SlurryColumnCell>(_cells, puddleIdx * CellsPerPuddle, CellsPerPuddle);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref readonly SlurryPuddleHeader GetPuddleHeader(int puddleIdx)
        {
            if ((uint)puddleIdx >= MaxActivePuddles)
            {
                throw new ArgumentOutOfRangeException(nameof(puddleIdx));
            }
            return ref _puddles[puddleIdx];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref readonly SlurryColumnCell GetCell(int puddleIdx, int gx, int gz)
        {
            if ((uint)puddleIdx >= MaxActivePuddles || (uint)gx >= GridDim || (uint)gz >= GridDim)
            {
                throw new ArgumentOutOfRangeException();
            }
            return ref _cells[(puddleIdx * CellsPerPuddle) + (gz * GridDim) + gx];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static SysVec3 GetCellWorldCenter(in SlurryPuddleHeader header, int gx, int gz, in SlurryColumnCell cell)
        {
            return new SysVec3(
                header.OriginWorldX + ((gx + 0.5f) * CellSizeM),
                cell.BaseElevationM + (cell.FluidDepthM * 0.5f),
                header.OriginWorldZ + ((gz + 0.5f) * CellSizeM));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void GetCellWorldXZ(in SlurryPuddleHeader header, int gx, int gz, out float worldX, out float worldZ)
        {
            worldX = header.OriginWorldX + ((gx + 0.5f) * CellSizeM);
            worldZ = header.OriginWorldZ + ((gz + 0.5f) * CellSizeM);
        }

        public void ClearAll()
        {
            Array.Clear(_cells, 0, _cells.Length);
            Array.Clear(_puddles, 0, _puddles.Length);
            for (int p = 0; p < MaxActivePuddles; p++)
            {
                _puddles[p].PuddleIndex = p;
            }
            _activePuddleCount = 0;
            _pendingDirtyMask = 0;
            _touchSequence = 0;
        }

        /// <summary>
        /// Bir bulamac adasinin su altinda olup olmadigini isaretler (RomanPozzolana %100 priz alir, acik normal beton yikanir).
        /// </summary>
        public void SetPuddleSubmergedState(int puddleIdx, bool isUnderwater)
        {
            if ((uint)puddleIdx >= MaxActivePuddles || _puddles[puddleIdx].IsActive == 0)
            {
                return;
            }
            byte flag = isUnderwater ? (byte)1 : (byte)0;
            if (_puddles[puddleIdx].IsSubmergedUnderwater != flag)
            {
                _puddles[puddleIdx].IsSubmergedUnderwater = flag;
                _puddles[puddleIdx].LoggedWashoutOrFrost = 0;
                _pendingDirtyMask |= (1 << puddleIdx);
            }
        }

        /// <summary>
        /// Kalip icine (isConfinedInFormwork = true, k_form = 0) veya ciplak zemine (isConfinedInFormwork = false, Slump Puddle)
        /// belirli litre hacminde taze viskoz beton enjekte eder. Tahsis edilen / birlestirilen puddleIdx (0..15) doner.
        /// </summary>
        public int InjectPour(
            SysVec3 worldPos,
            ConcreteMixKind mixKind,
            float volumeLiters,
            bool isConfinedInFormwork,
            float formHalfX,
            float formHalfZ,
            Func<float, float, float>? terrainHeightSampler)
        {
            if (mixKind == ConcreteMixKind.None || volumeLiters <= 1e-4f)
            {
                return -1;
            }

            int puddleIdx = FindOrAllocatePuddleSlot(worldPos, isConfinedInFormwork, formHalfX, formHalfZ, terrainHeightSampler);
            ref SlurryPuddleHeader header = ref _puddles[puddleIdx];
            int baseOffset = puddleIdx * CellsPerPuddle;

            header.DominantMixKind = mixKind;
            header.IsFullyCured = 0;
            header.LastTouchOrder = ++_touchSequence;

            float volumeM3 = volumeLiters * 0.001f;

            if (isConfinedInFormwork)
            {
                header.IsConfinedFormwork = 1;
                header.FormCenterX = worldPos.X;
                header.FormCenterZ = worldPos.Z;
                float effHalfX = MathF.Max(CellSizeM * 0.51f, MathF.Abs(formHalfX));
                float effHalfZ = MathF.Max(CellSizeM * 0.51f, MathF.Abs(formHalfZ));
                header.FormHalfX = effHalfX;
                header.FormHalfZ = effHalfZ;

                int confinedCount = MarkAndCollectConfinedCells(in header, baseOffset, worldPos.X, worldPos.Z, effHalfX, effHalfZ);
                header.ConfinedCellCount = (ushort)confinedCount;

                DistributeConfinedPour(baseOffset, confinedCount, mixKind, volumeM3);
                // Kalip ici dokum yatay esit yukselme ile baslar; StepSimulation bir dogrulama adimi kosturup settle eder.
                header.IsFlowSettled = 0;
            }
            else
            {
                InjectUnconfinedSpoutSplash(in header, baseOffset, worldPos.X, worldPos.Z, mixKind, volumeM3);
                header.IsFlowSettled = 0;
            }

            RefreshPuddleSummaryStats(ref header, baseOffset);
            _pendingDirtyMask |= (1 << puddleIdx);

            if (EmitTransitionLogs && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTagSlurry,
                    nameof(InjectPour),
                    $"event=InjectPour puddle={puddleIdx} mix={mixKind} liters={volumeLiters:F1} confined={isConfinedInFormwork} maxDepthM={header.MaxFluidDepthM:F3} wetCells={header.WetCellCount}");
            }

            return puddleIdx;
        }

        /// <summary>
        /// Aktif bulamac adalarinda izotropik 8-komsu Bingham akma esigi (DeltaH &gt; DeltaH_yield) akisini ve
        /// sicaklik/SiteBrazier duyarli kur ilerlemesini yurutur (Steady-state 0 B GC Alloc; yerlesen ada 0 CPU tuketir).
        /// </summary>
        public void StepSimulation(float dt, float ambientTempC, bool nearBrazier, out int anyDirtyMask)
        {
            StepSimulation(dt, ambientTempC, nearBrazier, isCreativeMode: false, out anyDirtyMask);
        }

        /// <summary>
        /// [F4] Creative mod destekli simulasyon adimi.
        /// </summary>
        public void StepSimulation(
            float dt,
            float ambientTempC,
            bool nearBrazier,
            bool isCreativeMode,
            out int anyDirtyMask)
        {
            int dirty = _pendingDirtyMask;
            _pendingDirtyMask = 0;

            if (dt <= 0f || _activePuddleCount <= 0)
            {
                anyDirtyMask = dirty;
                return;
            }

            int subSteps = 1;
            if (dt > MaxInternalSubStepDt)
            {
                subSteps = (int)MathF.Ceiling(dt / MaxInternalSubStepDt);
                if (subSteps > MaxSubStepsPerTick)
                {
                    subSteps = MaxSubStepsPerTick;
                }
            }
            float subDt = dt / subSteps;

            for (int p = 0; p < MaxActivePuddles; p++)
            {
                ref SlurryPuddleHeader header = ref _puddles[p];
                if (header.IsActive == 0)
                {
                    continue;
                }

                // Hem akisi durmus hem de %100 kurlenmis ada 0 CPU tuketir!
                if (header.IsFlowSettled != 0 && header.IsFullyCured != 0 && header.IsSubmergedUnderwater == 0)
                {
                    continue;
                }

                int baseOffset = p * CellsPerPuddle;
                bool puddleChangedVisuals = false;

                if (header.CompactionFluidizeTimerSec > 0f)
                {
                    header.CompactionFluidizeTimerSec = MathF.Max(0f, header.CompactionFluidizeTimerSec - dt);
                    if (header.CompactionFluidizeTimerSec <= 0f)
                    {
                        header.CompactionYieldFactor = 1.0f;
                    }
                }

                // 1) Bingham Yukseklik Alani Akis Cozucusu (Yalnizca IsFlowSettled == 0 iken kosar)
                if (header.IsFlowSettled == 0)
                {
                    bool settledNow = false;
                    for (int s = 0; s < subSteps; s++)
                    {
                        float maxDelta = StepPuddleBinghamFlowSubStep(in header, baseOffset, subDt);
                        if (maxDelta > 1e-6f)
                        {
                            puddleChangedVisuals = true;
                        }
                        if (maxDelta <= SettleDeltaDepthEpsilonM)
                        {
                            settledNow = true;
                            break;
                        }
                    }

                    if (settledNow)
                    {
                        MarkAllWetCellsSettled(baseOffset);
                        header.IsFlowSettled = 1;
                        puddleChangedVisuals = true;
                        RefreshPuddleSummaryStats(ref header, baseOffset);

                        if (EmitTransitionLogs && RevisionDiagnosticLogger.Enabled)
                        {
                            RevisionDiagnosticLogger.LogEvent(
                                LogTagSlurry,
                                nameof(StepSimulation),
                                $"event=SettleComplete puddle={p} mix={header.DominantMixKind} confined={header.IsConfinedFormwork != 0} wetCells={header.WetCellCount} maxDepthM={header.MaxFluidDepthM:F3}");
                        }
                    }
                }

                // 2) Kimyasal Priz, Su-Alti Yikanma ve <= -10 °C Don / SiteBrazier Ilerletimi
                if (header.IsFullyCured == 0 || header.IsSubmergedUnderwater != 0)
                {
                    bool anyWashedOut = false;
                    bool firstFrostTriggered = false;
                    bool allWetCured = true;
                    int wetRemaining = 0;
                    float sumCure = 0f;

                    bool puddleUnderwater = header.IsSubmergedUnderwater != 0;

                    for (int i = 0; i < CellsPerPuddle; i++)
                    {
                        ref SlurryColumnCell cell = ref _cells[baseOffset + i];
                        if (!cell.HasFluid)
                        {
                            continue;
                        }

                        ConcreteCureEvaluationResult chem = ConcreteMixChemistryEvaluator.StepConcreteCuring(
                            cell.MixKind,
                            cell.Cure01,
                            cell.AirVoid01,
                            dt,
                            ambientTempC,
                            nearBrazier,
                            isUnderwater: puddleUnderwater,
                            isContainedInFormwork: cell.IsConfined != 0,
                            hadPriorFrostDamage: cell.HasFrostDamage != 0,
                            isCreativeMode: isCreativeMode,
                            emitTransitionLogs: false);

                        if (chem.WashedOutUnderwater)
                        {
                            cell.FluidDepthM = 0f;
                            cell.Cure01 = 0f;
                            cell.MixKind = ConcreteMixKind.None;
                            cell.IsSettled = 1;
                            anyWashedOut = true;
                            puddleChangedVisuals = true;
                            continue;
                        }

                        if (chem.HasFrostDamage && cell.HasFrostDamage == 0)
                        {
                            cell.HasFrostDamage = 1;
                            firstFrostTriggered = true;
                        }

                        cell.Cure01 = chem.NextCure01;
                        if (cell.Cure01 >= ConcreteMixConstants.EarlyLoadCreepCureThreshold && cell.IsSettled == 0)
                        {
                            cell.IsSettled = 1;
                        }

                        wetRemaining++;
                        sumCure += cell.Cure01;
                        if (cell.Cure01 < 0.9999f)
                        {
                            allWetCured = false;
                        }
                    }

                    if (anyWashedOut)
                    {
                        RefreshPuddleSummaryStats(ref header, baseOffset);
                        if (header.LoggedWashoutOrFrost == 0 && EmitTransitionLogs && RevisionDiagnosticLogger.Enabled)
                        {
                            header.LoggedWashoutOrFrost = 1;
                            RevisionDiagnosticLogger.LogEvent(
                                ConcreteMixChemistryEvaluator.LogTagChem,
                                nameof(StepSimulation),
                                $"event=SlurryUnderwaterWashout puddle={p} mix={header.DominantMixKind}");
                        }

                        if (header.WetCellCount == 0)
                        {
                            header.IsFlowSettled = 1;
                            header.IsFullyCured = 1;
                        }
                    }
                    else
                    {
                        if (firstFrostTriggered && header.LoggedWashoutOrFrost == 0 && EmitTransitionLogs && RevisionDiagnosticLogger.Enabled)
                        {
                            header.LoggedWashoutOrFrost = 1;
                            RevisionDiagnosticLogger.LogEvent(
                                ConcreteMixChemistryEvaluator.LogTagChem,
                                nameof(StepSimulation),
                                $"event=SlurryFrostPenalty puddle={p} mix={header.DominantMixKind} tempC={ambientTempC:F1}");
                        }

                        if (wetRemaining > 0)
                        {
                            float avgCure = sumCure / wetRemaining;
                            header.AverageCure01 = avgCure;
                            if (MathF.Abs(avgCure - header.LastVisualCure01) >= 0.025f || (allWetCured && header.IsFullyCured == 0))
                            {
                                header.LastVisualCure01 = avgCure;
                                puddleChangedVisuals = true;
                            }

                            if (allWetCured)
                            {
                                header.AverageCure01 = 1.0f;
                                header.LastVisualCure01 = 1.0f;
                                header.IsFullyCured = 1;
                                header.IsFlowSettled = 1;
                                MarkAllWetCellsSettled(baseOffset);
                            }
                        }
                        else
                        {
                            header.IsFullyCured = 1;
                            header.IsFlowSettled = 1;
                        }
                    }
                }

                if (header.IsFlowSettled == 0)
                {
                    RefreshPuddleSummaryStats(ref header, baseOffset);
                }

                if (puddleChangedVisuals)
                {
                    dirty |= (1 << p);
                }
            }

            anyDirtyMask = dirty;
        }

        /// <summary>
        /// IronTampingRod, WoodenFormworkMallet veya ResonanceCompactionStaff darbesiyle hedef bulamactaki
        /// hapsolmus hava boslugunu (AirVoid01) dusurur ve tiksotropik akiskanlasma uygular.
        /// </summary>
        public bool ApplyCompactionImpulse(SysVec3 worldPos, CompactionToolKind tool, out float newAvgAirVoid01)
        {
            newAvgAirVoid01 = 0f;
            if (tool == CompactionToolKind.None || _activePuddleCount <= 0)
            {
                return false;
            }

            int puddleIdx = FindNearestActivePuddle(worldPos, CompactionSearchRadiusM);
            if (puddleIdx < 0)
            {
                return false;
            }

            ref SlurryPuddleHeader header = ref _puddles[puddleIdx];
            int baseOffset = puddleIdx * CellsPerPuddle;
            float brushR2 = CompactionBrushRadiusM * CompactionBrushRadiusM;
            bool compactAllConfined = header.IsConfinedFormwork != 0;

            int affectedCells = 0;
            for (int gz = 0; gz < GridDim; gz++)
            {
                float cz = header.OriginWorldZ + ((gz + 0.5f) * CellSizeM);
                float dz = cz - worldPos.Z;
                for (int gx = 0; gx < GridDim; gx++)
                {
                    ref SlurryColumnCell cell = ref _cells[baseOffset + (gz * GridDim) + gx];
                    if (!cell.HasFluid || cell.Cure01 >= ConcreteMixConstants.EarlyLoadCreepCureThreshold)
                    {
                        continue;
                    }

                    bool inScope;
                    if (compactAllConfined && cell.IsConfined != 0)
                    {
                        inScope = true;
                    }
                    else
                    {
                        float cx = header.OriginWorldX + ((gx + 0.5f) * CellSizeM);
                        float dx = cx - worldPos.X;
                        inScope = ((dx * dx) + (dz * dz)) <= brushR2;
                    }

                    if (!inScope)
                    {
                        continue;
                    }

                    cell.AirVoid01 = ConcreteMixChemistryEvaluator.ApplyCompactionStep(cell.AirVoid01, tool);
                    cell.IsSettled = 0;
                    affectedCells++;
                }
            }

            if (affectedCells == 0)
            {
                return false;
            }

            header.CompactionFluidizeTimerSec = 0.35f;
            header.CompactionYieldFactor = ConcreteMixChemistryEvaluator.GetCompactionThixotropicYieldFactor(tool);
            header.IsFlowSettled = 0;
            RefreshPuddleSummaryStats(ref header, baseOffset);
            newAvgAirVoid01 = header.AverageAirVoid01;
            _pendingDirtyMask |= (1 << puddleIdx);

            if (EmitTransitionLogs && RevisionDiagnosticLogger.Enabled)
            {
                float strengthMult = ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(newAvgAirVoid01);
                RevisionDiagnosticLogger.LogEvent(
                    LogTagSlurry,
                    nameof(ApplyCompactionImpulse),
                    $"event=Compaction puddle={puddleIdx} tool={tool} affectedCells={affectedCells} avgAirVoid01={newAvgAirVoid01:F3} strengthMult={strengthMult:F2}");
            }

            return true;
        }

        /// <summary>
        /// Kalip sokumu veya hidrostatik kalip patlamasi (Blowout) durumunda kalip sinirlarini (k_form = 0 -&gt; serbest) kaldirir;
        /// sertlesmemis taze beton Bingham egimine gore etrafa yayilarak yuvarlak Slump Puddle olusturur.
        /// </summary>
        public bool TriggerFormworkReleaseOrBlowout(int puddleIdx, bool isBlowout)
        {
            if ((uint)puddleIdx >= MaxActivePuddles)
            {
                return false;
            }

            ref SlurryPuddleHeader header = ref _puddles[puddleIdx];
            if (header.IsActive == 0)
            {
                return false;
            }

            int baseOffset = puddleIdx * CellsPerPuddle;
            int wokenWetCells = 0;
            float maxWetDepth = 0f;

            for (int i = 0; i < CellsPerPuddle; i++)
            {
                ref SlurryColumnCell cell = ref _cells[baseOffset + i];
                cell.IsConfined = 0;
                if (cell.HasFluid && cell.Cure01 < ConcreteMixConstants.EarlyLoadCreepCureThreshold)
                {
                    cell.IsSettled = 0;
                    wokenWetCells++;
                    if (cell.FluidDepthM > maxWetDepth)
                    {
                        maxWetDepth = cell.FluidDepthM;
                    }
                }
            }

            header.IsConfinedFormwork = 0;
            header.ConfinedCellCount = 0;
            if (isBlowout)
            {
                header.WasBlownOut = 1;
            }

            if (wokenWetCells > 0)
            {
                header.IsFlowSettled = 0;
            }

            RefreshPuddleSummaryStats(ref header, baseOffset);
            _pendingDirtyMask |= (1 << puddleIdx);

            if (EmitTransitionLogs && RevisionDiagnosticLogger.Enabled)
            {
                if (isBlowout)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        ConcreteMixChemistryEvaluator.LogTagBlowout,
                        nameof(TriggerFormworkReleaseOrBlowout),
                        $"event=FormworkBlowout puddle={puddleIdx} mix={header.DominantMixKind} maxDepthM={maxWetDepth:F3} wokenCells={wokenWetCells}");
                }

                string evtName = isBlowout ? "Blowout" : "FormworkRelease";
                RevisionDiagnosticLogger.LogEvent(
                    LogTagSlurry,
                    nameof(TriggerFormworkReleaseOrBlowout),
                    $"event={evtName} puddle={puddleIdx} mix={header.DominantMixKind} wokenCells={wokenWetCells} maxDepthM={maxWetDepth:F3}");
            }

            return true;
        }

        /// <summary>
        /// Dunya (X, Z) koordinatindaki en derin islak/kurlenmis beton sutununu 0-GC olarak ornekler.
        /// </summary>
        public bool TrySampleFluidAtWorldXZ(
            float worldX,
            float worldZ,
            out int puddleIdx,
            out int gx,
            out int gz,
            out SlurryColumnCell cell)
        {
            puddleIdx = -1;
            gx = -1;
            gz = -1;
            cell = default;

            if (_activePuddleCount <= 0)
            {
                return false;
            }

            float bestDepth = 0f;
            for (int p = 0; p < MaxActivePuddles; p++)
            {
                ref readonly SlurryPuddleHeader h = ref _puddles[p];
                if (h.IsActive == 0)
                {
                    continue;
                }

                int lx = (int)MathF.Floor((worldX - h.OriginWorldX) / CellSizeM);
                int lz = (int)MathF.Floor((worldZ - h.OriginWorldZ) / CellSizeM);
                if ((uint)lx >= GridDim || (uint)lz >= GridDim)
                {
                    continue;
                }

                ref readonly SlurryColumnCell candidate = ref _cells[(p * CellsPerPuddle) + (lz * GridDim) + lx];
                if (candidate.HasFluid && candidate.FluidDepthM > bestDepth)
                {
                    bestDepth = candidate.FluidDepthM;
                    puddleIdx = p;
                    gx = lx;
                    gz = lz;
                    cell = candidate;
                }
            }

            return puddleIdx >= 0;
        }

        public int FindNearestActivePuddle(SysVec3 worldPos, float maxRadiusM = 2.0f)
        {
            if (_activePuddleCount <= 0)
            {
                return -1;
            }

            float bestDistSq = maxRadiusM * maxRadiusM;
            int bestIdx = -1;

            for (int p = 0; p < MaxActivePuddles; p++)
            {
                ref readonly SlurryPuddleHeader h = ref _puddles[p];
                if (h.IsActive == 0 || h.WetCellCount == 0)
                {
                    continue;
                }

                // Once worldPos dogrudan islak veya kalipli bir hucrenin icinde mi kontrol et
                int lx = (int)MathF.Floor((worldPos.X - h.OriginWorldX) / CellSizeM);
                int lz = (int)MathF.Floor((worldPos.Z - h.OriginWorldZ) / CellSizeM);
                if ((uint)lx < GridDim && (uint)lz < GridDim)
                {
                    ref readonly SlurryColumnCell c = ref _cells[(p * CellsPerPuddle) + (lz * GridDim) + lx];
                    if (c.HasFluid || c.IsConfined != 0)
                    {
                        return p;
                    }
                }

                float centerX = h.IsConfinedFormwork != 0 ? h.FormCenterX : (h.OriginWorldX + (PuddleSpanM * 0.5f));
                float centerZ = h.IsConfinedFormwork != 0 ? h.FormCenterZ : (h.OriginWorldZ + (PuddleSpanM * 0.5f));
                float dx = worldPos.X - centerX;
                float dz = worldPos.Z - centerZ;
                float distSq = (dx * dx) + (dz * dz);
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    bestIdx = p;
                }
            }

            return bestIdx;
        }

        private int FindOrAllocatePuddleSlot(
            SysVec3 worldPos,
            bool isConfinedInFormwork,
            float formHalfX,
            float formHalfZ,
            Func<float, float, float>? terrainHeightSampler)
        {
            // 1) Ayni kalip veya ayni nokta uzerine ust uste dokulen kovalari mevcut adada birlestir
            for (int p = 0; p < MaxActivePuddles; p++)
            {
                ref SlurryPuddleHeader h = ref _puddles[p];
                if (h.IsActive == 0)
                {
                    continue;
                }

                if (isConfinedInFormwork && h.IsConfinedFormwork != 0)
                {
                    float dx = MathF.Abs(worldPos.X - h.FormCenterX);
                    float dz = MathF.Abs(worldPos.Z - h.FormCenterZ);
                    float tolX = MathF.Max(0.45f, MathF.Max(h.FormHalfX, MathF.Abs(formHalfX)) + CellSizeM);
                    float tolZ = MathF.Max(0.45f, MathF.Max(h.FormHalfZ, MathF.Abs(formHalfZ)) + CellSizeM);
                    if (dx <= tolX && dz <= tolZ)
                    {
                        return p;
                    }
                }
                else if (!isConfinedInFormwork && h.IsConfinedFormwork == 0)
                {
                    float centerX = h.OriginWorldX + (PuddleSpanM * 0.5f);
                    float centerZ = h.OriginWorldZ + (PuddleSpanM * 0.5f);
                    float dx = worldPos.X - centerX;
                    float dz = worldPos.Z - centerZ;
                    if (((dx * dx) + (dz * dz)) <= (0.80f * 0.80f))
                    {
                        return p;
                    }
                }
            }

            // 2) Bos bir ada yuvasi ara; hepsi doluysa en eski yerlesmis adayi geri donustur
            int chosenSlot = -1;
            long oldestOrder = long.MaxValue;
            int oldestSettledSlot = -1;
            long oldestAnyOrder = long.MaxValue;
            int oldestAnySlot = 0;

            for (int p = 0; p < MaxActivePuddles; p++)
            {
                ref readonly SlurryPuddleHeader h = ref _puddles[p];
                if (h.IsActive == 0)
                {
                    chosenSlot = p;
                    break;
                }

                if (h.LastTouchOrder < oldestAnyOrder)
                {
                    oldestAnyOrder = h.LastTouchOrder;
                    oldestAnySlot = p;
                }

                if (h.IsFlowSettled != 0 && h.LastTouchOrder < oldestOrder)
                {
                    oldestOrder = h.LastTouchOrder;
                    oldestSettledSlot = p;
                }
            }

            if (chosenSlot < 0)
            {
                chosenSlot = oldestSettledSlot >= 0 ? oldestSettledSlot : oldestAnySlot;
            }
            else
            {
                _activePuddleCount++;
            }

            InitializeFreshPuddleGrid(chosenSlot, worldPos, terrainHeightSampler);
            return chosenSlot;
        }

        private void InitializeFreshPuddleGrid(
            int puddleIdx,
            SysVec3 worldPos,
            Func<float, float, float>? terrainHeightSampler)
        {
            float snappedCellX = MathF.Floor(worldPos.X / CellSizeM) * CellSizeM;
            float snappedCellZ = MathF.Floor(worldPos.Z / CellSizeM) * CellSizeM;
            float originX = snappedCellX - ((GridDim / 2) * CellSizeM);
            float originZ = snappedCellZ - ((GridDim / 2) * CellSizeM);

            ref SlurryPuddleHeader h = ref _puddles[puddleIdx];
            h = default;
            h.PuddleIndex = puddleIdx;
            h.IsActive = 1;
            h.OriginWorldX = originX;
            h.OriginWorldZ = originZ;
            h.ReferenceWorldY = worldPos.Y;
            h.CompactionYieldFactor = 1.0f;
            h.LastTouchOrder = ++_touchSequence;

            int baseOffset = puddleIdx * CellsPerPuddle;
            for (int gz = 0; gz < GridDim; gz++)
            {
                float cz = originZ + ((gz + 0.5f) * CellSizeM);
                for (int gx = 0; gx < GridDim; gx++)
                {
                    float cx = originX + ((gx + 0.5f) * CellSizeM);
                    float groundY = terrainHeightSampler != null ? terrainHeightSampler(cx, cz) : worldPos.Y;
                    _cells[baseOffset + (gz * GridDim) + gx] = new SlurryColumnCell
                    {
                        BaseElevationM = groundY,
                        FluidDepthM = 0f,
                        AirVoid01 = 0f,
                        Cure01 = 0f,
                        MixKind = ConcreteMixKind.None,
                        IsConfined = 0,
                        IsSettled = 1,
                        HasFrostDamage = 0
                    };
                }
            }
        }

        private int MarkAndCollectConfinedCells(
            in SlurryPuddleHeader header,
            int baseOffset,
            float formCenterX,
            float formCenterZ,
            float effHalfX,
            float effHalfZ)
        {
            int count = 0;
            for (int gz = 0; gz < GridDim; gz++)
            {
                float cz = header.OriginWorldZ + ((gz + 0.5f) * CellSizeM);
                bool inZ = MathF.Abs(cz - formCenterZ) <= effHalfX_OrZ(effHalfZ);
                for (int gx = 0; gx < GridDim; gx++)
                {
                    int localIdx = (gz * GridDim) + gx;
                    float cx = header.OriginWorldX + ((gx + 0.5f) * CellSizeM);
                    bool inside = inZ && (MathF.Abs(cx - formCenterX) <= effHalfX_OrZ(effHalfX));
                    if (inside)
                    {
                        _cells[baseOffset + localIdx].IsConfined = 1;
                        _confinedIndicesScratch[count++] = localIdx;
                    }
                    else if (_cells[baseOffset + localIdx].IsConfined != 0)
                    {
                        _confinedIndicesScratch[count++] = localIdx;
                    }
                }
            }

            if (count == 0)
            {
                int fallbackGx = Math.Clamp((int)MathF.Floor((formCenterX - header.OriginWorldX) / CellSizeM), 0, GridDim - 1);
                int fallbackGz = Math.Clamp((int)MathF.Floor((formCenterZ - header.OriginWorldZ) / CellSizeM), 0, GridDim - 1);
                int localIdx = (fallbackGz * GridDim) + fallbackGx;
                _cells[baseOffset + localIdx].IsConfined = 1;
                _confinedIndicesScratch[count++] = localIdx;
            }

            return count;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static float effHalfX_OrZ(float v) => MathF.Max(CellSizeM * 0.51f, v);
        }

        private void DistributeConfinedPour(
            int baseOffset,
            int confinedCount,
            ConcreteMixKind mixKind,
            float addedVolumeM3)
        {
            if (confinedCount <= 0 || addedVolumeM3 <= 0f)
            {
                return;
            }

            // Kalip icindeki en dusuk hucrelerden yukari dogru esit hidrostatik su-seviyesi doldurma (k_form = 0, duz yukselen yuzey)
            float totalExistingVolM3 = 0f;
            float minBase = float.MaxValue;
            float maxSurf = float.MinValue;

            for (int i = 0; i < confinedCount; i++)
            {
                ref SlurryColumnCell c = ref _cells[baseOffset + _confinedIndicesScratch[i]];
                totalExistingVolM3 += c.FluidDepthM * CellAreaM2;
                if (c.BaseElevationM < minBase) minBase = c.BaseElevationM;
                float s = c.BaseElevationM + c.FluidDepthM;
                if (s > maxSurf) maxSurf = s;
            }

            float targetTotalVolM3 = totalExistingVolM3 + addedVolumeM3;
            float lo = minBase;
            float hi = MathF.Max(maxSurf, minBase) + (targetTotalVolM3 / (confinedCount * CellAreaM2)) + 1.0f;

            for (int iter = 0; iter < 24; iter++)
            {
                float mid = 0.5f * (lo + hi);
                float vol = 0f;
                for (int i = 0; i < confinedCount; i++)
                {
                    float b = _cells[baseOffset + _confinedIndicesScratch[i]].BaseElevationM;
                    if (mid > b)
                    {
                        vol += (mid - b) * CellAreaM2;
                    }
                }

                if (vol < targetTotalVolM3)
                    lo = mid;
                else
                    hi = mid;
            }

            float solvedLevel = 0.5f * (lo + hi);
            for (int i = 0; i < confinedCount; i++)
            {
                ref SlurryColumnCell c = ref _cells[baseOffset + _confinedIndicesScratch[i]];
                float oldDepth = c.FluidDepthM;
                float newDepth = MathF.Max(oldDepth, solvedLevel - c.BaseElevationM);
                float deltaDepth = newDepth - oldDepth;
                if (deltaDepth > 1e-6f)
                {
                    MergeAddedFluidIntoCell(ref c, mixKind, deltaDepth);
                }
            }
        }

        private void InjectUnconfinedSpoutSplash(
            in SlurryPuddleHeader header,
            int baseOffset,
            float worldX,
            float worldZ,
            ConcreteMixKind mixKind,
            float addedVolumeM3)
        {
            int cx = Math.Clamp((int)MathF.Floor((worldX - header.OriginWorldX) / CellSizeM), 1, GridDim - 2);
            int cz = Math.Clamp((int)MathF.Floor((worldZ - header.OriginWorldZ) / CellSizeM), 1, GridDim - 2);

            float totalDepthEquiv = addedVolumeM3 / CellAreaM2;
            // Kova agzindan dokulen dar viskoz merkez sutun (%60 merkez + 4x%10 eksenel komsu); devaminda Bingham egimiyle yayilir.
            MergeAddedFluidIntoCell(ref _cells[baseOffset + (cz * GridDim) + cx], mixKind, totalDepthEquiv * 0.60f);
            MergeAddedFluidIntoCell(ref _cells[baseOffset + (cz * GridDim) + (cx + 1)], mixKind, totalDepthEquiv * 0.10f);
            MergeAddedFluidIntoCell(ref _cells[baseOffset + (cz * GridDim) + (cx - 1)], mixKind, totalDepthEquiv * 0.10f);
            MergeAddedFluidIntoCell(ref _cells[baseOffset + ((cz + 1) * GridDim) + cx], mixKind, totalDepthEquiv * 0.10f);
            MergeAddedFluidIntoCell(ref _cells[baseOffset + ((cz - 1) * GridDim) + cx], mixKind, totalDepthEquiv * 0.10f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void MergeAddedFluidIntoCell(
            ref SlurryColumnCell cell,
            ConcreteMixKind mixKind,
            float addedDepthM)
        {
            if (addedDepthM <= 0f)
            {
                return;
            }

            float oldDepth = cell.HasFluid ? cell.FluidDepthM : 0f;
            float newDepth = oldDepth + addedDepthM;
            float wOld = oldDepth / newDepth;
            float wNew = addedDepthM / newDepth;

            cell.FluidDepthM = newDepth;
            cell.MixKind = mixKind;
            cell.AirVoid01 = (oldDepth > 1e-5f)
                ? ((cell.AirVoid01 * wOld) + (ConcreteMixConstants.DefaultInitialAirVoid01 * wNew))
                : ConcreteMixConstants.DefaultInitialAirVoid01;
            cell.Cure01 = (oldDepth > 1e-5f) ? (cell.Cure01 * wOld) : 0f;
            cell.IsSettled = 0;
        }

        private float StepPuddleBinghamFlowSubStep(in SlurryPuddleHeader header, int baseOffset, float subDt)
        {
            Array.Clear(_deltaDepthScratch, 0, CellsPerPuddle);
            float thixotropicMult = header.CompactionFluidizeTimerSec > 0f
                ? Math.Clamp(header.CompactionYieldFactor, 0.15f, 1.0f)
                : 1.0f;

            for (int gz = 0; gz < GridDim; gz++)
            {
                int rowOffset = gz * GridDim;
                for (int gx = 0; gx < GridDim; gx++)
                {
                    int localA = rowOffset + gx;
                    ref readonly SlurryColumnCell cellA = ref _cells[baseOffset + localA];
                    if (cellA.FluidDepthM <= MinActiveDepthM ||
                        cellA.MixKind == ConcreteMixKind.None ||
                        cellA.Cure01 >= ConcreteMixConstants.EarlyLoadCreepCureThreshold)
                    {
                        continue;
                    }

                    float surfaceA = cellA.BaseElevationM + cellA.FluidDepthM;
                    float baseSlope = ConcreteMixConstants.GetYieldSlopeMPerM(cellA.MixKind);
                    float viscosity = MathF.Max(5.0f, ConcreteMixConstants.GetPlasticViscosityPaSec(cellA.MixKind));
                    float cureStiffening = 1.0f + (4.0f * cellA.Cure01 * cellA.Cure01);

                    float sumOut = 0f;
                    float maxExcess = 0f;

                    for (int dir = 0; dir < 8; dir++)
                    {
                        _outFluxScratch[dir] = 0f;
                        int nx = gx + NeighborDx[dir];
                        int nz = gz + NeighborDz[dir];
                        if ((uint)nx >= GridDim || (uint)nz >= GridDim)
                        {
                            continue;
                        }

                        int localB = (nz * GridDim) + nx;
                        ref readonly SlurryColumnCell cellB = ref _cells[baseOffset + localB];

                        // Kalip duvarlari (k_form = 0): kalip icinden disina veya disindan icine sizinti KESINLIKLE YOK!
                        if (cellA.IsConfined != cellB.IsConfined)
                        {
                            continue;
                        }

                        float effSlope = (cellA.IsConfined != 0)
                            ? ConfinedInternalLevelingSlope
                            : (baseSlope * cureStiffening * thixotropicMult);

                        float yieldHeadM = effSlope * NeighborDistM[dir];
                        float surfaceB = cellB.BaseElevationM + cellB.FluidDepthM;
                        float excessHead = (surfaceA - surfaceB) - yieldHeadM;
                        if (excessHead <= 1e-4f)
                        {
                            continue;
                        }

                        if (excessHead > maxExcess)
                        {
                            maxExcess = excessHead;
                        }

                        float mobility = NeighborConductanceWeight[dir] * (BinghamMobilityScale / viscosity) * subDt;
                        if (cellA.IsConfined != 0)
                        {
                            mobility *= 2.5f;
                        }
                        float clampedMobility = MathF.Min(0.12f, mobility);
                        float flux = excessHead * clampedMobility;
                        _outFluxScratch[dir] = flux;
                        sumOut += flux;
                    }

                    if (sumOut <= 1e-7f)
                    {
                        continue;
                    }

                    // Kutle koruyucu CFL ust siniri: asla mevcut derinligi asmaz ve salinim (overshoot) yapmaz
                    float maxAllowedOut = MathF.Min(cellA.FluidDepthM, 0.45f * maxExcess);
                    float scale = sumOut > maxAllowedOut ? (maxAllowedOut / sumOut) : 1.0f;
                    if (scale <= 0f)
                    {
                        continue;
                    }

                    for (int dir = 0; dir < 8; dir++)
                    {
                        float q = _outFluxScratch[dir] * scale;
                        if (q <= 1e-7f)
                        {
                            continue;
                        }

                        int nx = gx + NeighborDx[dir];
                        int nz = gz + NeighborDz[dir];
                        int localB = (nz * GridDim) + nx;

                        _deltaDepthScratch[localA] -= q;
                        _deltaDepthScratch[localB] += q;

                        ref SlurryColumnCell dst = ref _cells[baseOffset + localB];
                        if (!dst.HasFluid)
                        {
                            dst.MixKind = cellA.MixKind;
                            dst.AirVoid01 = cellA.AirVoid01;
                            dst.Cure01 = cellA.Cure01;
                            dst.HasFrostDamage = cellA.HasFrostDamage;
                        }
                        dst.IsSettled = 0;
                    }
                }
            }

            float maxAbsDelta = 0f;
            for (int i = 0; i < CellsPerPuddle; i++)
            {
                float d = _deltaDepthScratch[i];
                if (d == 0f)
                {
                    continue;
                }

                float absD = MathF.Abs(d);
                if (absD > maxAbsDelta)
                {
                    maxAbsDelta = absD;
                }

                ref SlurryColumnCell c = ref _cells[baseOffset + i];
                float nextDepth = c.FluidDepthM + d;
                if (nextDepth <= MinActiveDepthM)
                {
                    c.FluidDepthM = 0f;
                    c.MixKind = ConcreteMixKind.None;
                    c.IsSettled = 1;
                }
                else
                {
                    c.FluidDepthM = nextDepth;
                    c.IsSettled = 0;
                }
            }

            return maxAbsDelta;
        }

        private void MarkAllWetCellsSettled(int baseOffset)
        {
            for (int i = 0; i < CellsPerPuddle; i++)
            {
                _cells[baseOffset + i].IsSettled = 1;
            }
        }

        private void RefreshPuddleSummaryStats(ref SlurryPuddleHeader header, int baseOffset)
        {
            int wetCount = 0;
            float sumDepth = 0f;
            float maxDepth = 0f;
            float minSurf = float.MaxValue;
            float maxSurf = float.MinValue;
            float weightedVoid = 0f;
            float weightedCure = 0f;
            bool allCured = true;

            for (int i = 0; i < CellsPerPuddle; i++)
            {
                ref readonly SlurryColumnCell c = ref _cells[baseOffset + i];
                if (!c.HasFluid)
                {
                    continue;
                }

                wetCount++;
                sumDepth += c.FluidDepthM;
                if (c.FluidDepthM > maxDepth)
                {
                    maxDepth = c.FluidDepthM;
                }

                float surf = c.BaseElevationM + c.FluidDepthM;
                if (surf < minSurf) minSurf = surf;
                if (surf > maxSurf) maxSurf = surf;

                weightedVoid += c.AirVoid01 * c.FluidDepthM;
                weightedCure += c.Cure01 * c.FluidDepthM;
                if (c.Cure01 < 0.9999f)
                {
                    allCured = false;
                }
            }

            header.WetCellCount = (ushort)wetCount;
            header.TotalVolumeLiters = (sumDepth * CellAreaM2) * 1000.0f;
            header.MaxFluidDepthM = maxDepth;
            if (wetCount > 0 && sumDepth > 1e-6f)
            {
                header.MinSurfaceElevationM = minSurf;
                header.MaxSurfaceElevationM = maxSurf;
                header.AverageAirVoid01 = weightedVoid / sumDepth;
                header.AverageCure01 = weightedCure / sumDepth;
                header.IsFullyCured = allCured ? (byte)1 : (byte)0;
            }
            else
            {
                header.MinSurfaceElevationM = header.ReferenceWorldY;
                header.MaxSurfaceElevationM = header.ReferenceWorldY;
                header.AverageAirVoid01 = 0f;
                header.AverageCure01 = 0f;
            }
        }
    }
}
