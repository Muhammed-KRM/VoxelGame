#nullable enable
using System;
using Stratocraft.Core.Logging;

namespace Stratocraft.Core.Construction
{
    using Math = System.Math;

    /// <summary>
    /// R5.1 Mekanik Tork Agi: Yel degirmeni (LocalWindSpeedMps) ve Su carki (WaterwheelAssembly, salt-okunur nehir
    /// akis ornegi - donmus akiskan dosyalarina SIFIR bagimlilik) torkunu fiziksel mil baglantilari
    /// (MaxShaftLengthM = 8.0 m, MaxNodes = 32) uzerinden 3 santiye istasyonuna dagitir:
    /// (a) MechanicalAutoBellows -> MasonryKiln'i 1450 C'de tutar,
    /// (b) Mekanik Klinker/Tas Kirici (CementClinkerNodule -> PortlandCementBag, LimestoneChunk -> CrushedGravelAggregate),
    /// (c) ContinuousPaddleMixer -> ConcreteMixingTrough Pot-Life sayaci tork &gt; esik iken durur.
    /// Tamami sabit dizilerle calisir (kararli durumda 0 B GC). [R5-TORQUE] logu YALNIZCA baglanti/baglanti-kesme
    /// veya istasyon baslama/duraklama durum degisiminde yazilir.
    /// </summary>
    public sealed class MechanicalTorqueNetworkSystem
    {
        public const string LogTag = "[R5-TORQUE]";

        public const float MaxShaftLengthM = 8.0f;
        public const int MaxNodes = 32;
        public const int MaxLinks = 64;

        // Envanter kimlikleri (CanonicalInventoryItemIds ile birebir; Core upstream referans almaz).
        public const int ItemIdRoughStoneChunk = 9;
        public const int ItemIdLimestoneChunk = 69;
        public const int ItemIdPortlandCementBag = 106;
        public const int ItemIdCrushedGravelAggregate = 125;
        public const int ItemIdCementClinkerNodule = 126;
        public const int ItemIdBrickRubble = 145;

        /// <summary>Alan 3 (COMPLETE_SPEC #5): StoneCrusher moloz geri donusum orani: 4 Moloz -&gt; 3 Kaba Agrega (%75).</summary>
        public const int CrusherRubbleBatchInputCount = 4;
        public const int CrusherAggregateBatchOutputCount = 3;

        // Kaynak modeli.
        public const float WindCutInMps = 2.0f;
        public const float WindRatedMps = 10.0f;
        public const float WindCutOutMps = 28.0f;
        public const float WindmillRatedTorqueNm = 140.0f;
        public const float WaterRatedFlowMps = 2.0f;
        public const float WaterRatedDepthM = 0.5f;
        public const float WaterwheelRatedTorqueNm = 110.0f;
        public const float SteamEngineRatedTorqueNm = 320.0f;
        public const float SteamEngineHighTorqueGearMul = 1.45f;
        public const float SteamEngineHighSpeedGearMul = 0.72f;
        public const float SteamEngineMaxPressureMul = 1.15f;
        public const float SteamEnginePeakTorqueNm = SteamEngineRatedTorqueNm * SteamEngineMaxPressureMul * SteamEngineHighTorqueGearMul; // 533.6 Nm
        public const float SteamEngineHighTorqueFuelWaterMul = 1.35f;

        // Tuketici modeli.
        public const float BellowsDemandNm = 30.0f;
        public const float BellowsMinOperatingNm = 12.0f;
        public const float CrusherDemandNm = 90.0f;
        public const float CrusherMinOperatingNm = 40.0f;
        public const float MixerDemandNm = 45.0f;
        public const float MinMixerTorqueNm = 20.0f;
        public const float LatheDemandNm = 40.0f;
        public const float LatheMinOperatingNm = 25.0f;

        public const float KilnMaintainedTempCelsius = 1450.0f;
        public const float BellowsHeatRateCelsiusPerSec = 45.0f;
        public const float CrusherSecondsPerItemAtFullTorque = 3.0f;
        public const float MixerPowerRadiusM = 2.5f;

        public enum NodeKind : byte
        {
            None = 0,
            Windmill = 1,
            Waterwheel = 2,
            AutoBellows = 3,
            StoneCrusher = 4,
            PaddleMixer = 5,
            LatheBench = 6,
            SteamEngine = 7
        }

        public enum LinkResult : byte
        {
            Linked = 0,
            InvalidNode = 1,
            SameNode = 2,
            TooFar = 3,
            Duplicate = 4,
            LinkTableFull = 5
        }

        private readonly NodeKind[] _kind = new NodeKind[MaxNodes];
        private readonly float[] _posX = new float[MaxNodes];
        private readonly float[] _posY = new float[MaxNodes];
        private readonly float[] _posZ = new float[MaxNodes];
        private readonly float[] _inputA = new float[MaxNodes]; // ruzgar hizi veya nehir akis hizi
        private readonly float[] _inputB = new float[MaxNodes]; // nehir su derinligi
        private readonly float[] _supplyNm = new float[MaxNodes];
        private readonly float[] _deliveredNm = new float[MaxNodes];
        private readonly float[] _ratio01 = new float[MaxNodes];
        private readonly bool[] _running = new bool[MaxNodes];
        private readonly float[] _crushProgressSec = new float[MaxNodes];
        private readonly int[] _crusherRubbleResidue = new int[MaxNodes];
        private readonly int[] _component = new int[MaxNodes];
        private readonly int[] _queue = new int[MaxNodes];
        private readonly float[] _compSupply = new float[MaxNodes];
        private readonly float[] _compDemand = new float[MaxNodes];

        private readonly int[] _linkA = new int[MaxLinks];
        private readonly int[] _linkB = new int[MaxLinks];
        private int _linkCount;
        private int _activeNodeCount;

        public int ActiveNodeCount => _activeNodeCount;
        public int LinkCount => _linkCount;

        public static bool IsConsumerKind(NodeKind kind) =>
            kind == NodeKind.AutoBellows ||
            kind == NodeKind.StoneCrusher ||
            kind == NodeKind.PaddleMixer ||
            kind == NodeKind.LatheBench;

        public static bool IsSourceKind(NodeKind kind) =>
            kind == NodeKind.Windmill ||
            kind == NodeKind.Waterwheel ||
            kind == NodeKind.SteamEngine;

        public static float GetDemandNm(NodeKind kind) => kind switch
        {
            NodeKind.AutoBellows => BellowsDemandNm,
            NodeKind.StoneCrusher => CrusherDemandNm,
            NodeKind.PaddleMixer => MixerDemandNm,
            NodeKind.LatheBench => LatheDemandNm,
            _ => 0.0f
        };

        public static float GetMinOperatingNm(NodeKind kind) => kind switch
        {
            NodeKind.AutoBellows => BellowsMinOperatingNm,
            NodeKind.StoneCrusher => CrusherMinOperatingNm,
            NodeKind.PaddleMixer => MinMixerTorqueNm,
            NodeKind.LatheBench => LatheMinOperatingNm,
            _ => 0.0f
        };

        /// <summary>
        /// BOLUM E.5: SteamEngine dugumunun anlik urettigi torku (0..533.6 Nm) gunceller.
        /// </summary>
        public void SetSteamEngineTorqueNm(int nodeId, float torqueNm)
        {
            if ((uint)nodeId >= MaxNodes || _kind[nodeId] != NodeKind.SteamEngine) return;
            _inputA[nodeId] = float.IsFinite(torqueNm)
                ? Math.Clamp(torqueNm, 0.0f, SteamEnginePeakTorqueNm)
                : 0.0f;
        }

        public static float ComputeSteamEngineTorqueNm(float pressureBar, bool highTorqueGear, byte qualityPct = 100)
        {
            if (!float.IsFinite(pressureBar) || pressureBar < 2.0f) return 0.0f;
            float q = Math.Clamp(qualityPct / 100.0f, 0.50f, 1.00f);
            float qualityMul = 0.75f + 0.25f * q;
            float pressureFactor = Math.Clamp(pressureBar / 7.0f, 0.0f, SteamEngineMaxPressureMul);
            float gearMul = highTorqueGear ? SteamEngineHighTorqueGearMul : SteamEngineHighSpeedGearMul;
            return Math.Clamp(SteamEngineRatedTorqueNm * pressureFactor * gearMul * qualityMul, 0.0f, SteamEnginePeakTorqueNm);
        }

        /// <summary>Ruzgar hizindan (m/s) tork: cut-in 2 m/s, kuadratik artis, 10 m/s nominal, 28 m/s'te kanat feather (0).</summary>
        public static float ComputeWindmillTorqueNm(float localWindSpeedMps)
        {
            if (!float.IsFinite(localWindSpeedMps) || localWindSpeedMps < WindCutInMps || localWindSpeedMps >= WindCutOutMps)
                return 0.0f;
            float t = Math.Clamp((localWindSpeedMps - WindCutInMps) / (WindRatedMps - WindCutInMps), 0.0f, 1.0f);
            return WindmillRatedTorqueNm * t * t;
        }

        /// <summary>Salt-okunur nehir akis ornegi (akis hizi m/s, su derinligi m) -> su carki torku.</summary>
        public static float ComputeWaterwheelTorqueNm(float riverFlowSpeedMps, float waterDepthM)
        {
            if (!float.IsFinite(riverFlowSpeedMps) || !float.IsFinite(waterDepthM) || riverFlowSpeedMps <= 0.05f || waterDepthM <= 0.05f)
                return 0.0f;
            float flow = Math.Clamp(riverFlowSpeedMps / WaterRatedFlowMps, 0.0f, 1.0f);
            float depth = Math.Clamp(waterDepthM / WaterRatedDepthM, 0.0f, 1.0f);
            return WaterwheelRatedTorqueNm * flow * depth;
        }

        public static bool TryGetCrusherRecipe(int inputItemKindId, out int outputItemKindId)
        {
            if (inputItemKindId == ItemIdCementClinkerNodule)
            {
                outputItemKindId = ItemIdPortlandCementBag;
                return true;
            }

            if (inputItemKindId == ItemIdLimestoneChunk)
            {
                outputItemKindId = ItemIdCrushedGravelAggregate;
                return true;
            }

            outputItemKindId = 0;
            return false;
        }

        /// <summary>
        /// Alan 3 (COMPLETE_SPEC #5): Kirici batch tarifi (4 Rubble/Moloz -&gt; 3 CrushedGravelAggregate, %75).
        /// </summary>
        public static bool TryGetCrusherBatchRecipe(
            int inputItemKindId,
            out int inputPerBatch,
            out int outputItemKindId,
            out int outputPerBatch)
        {
            if (inputItemKindId == ItemIdBrickRubble || inputItemKindId == ItemIdRoughStoneChunk)
            {
                inputPerBatch = CrusherRubbleBatchInputCount;
                outputItemKindId = ItemIdCrushedGravelAggregate;
                outputPerBatch = CrusherAggregateBatchOutputCount;
                return true;
            }

            if (TryGetCrusherRecipe(inputItemKindId, out outputItemKindId))
            {
                inputPerBatch = 1;
                outputPerBatch = 1;
                return true;
            }

            inputPerBatch = 0;
            outputPerBatch = 0;
            outputItemKindId = 0;
            return false;
        }

        /// <summary>Alan 3: Bir dugumdeki birikmis moloz kirintisi (0..3) miktarini doner.</summary>
        public int GetCrusherRubbleResidue(int crusherNodeId) =>
            (uint)crusherNodeId < MaxNodes ? _crusherRubbleResidue[crusherNodeId] : 0;

        /// <summary>
        /// Alan 3 (COMPLETE_SPEC #5): 4 ConcreteRubble/BrickRubble -&gt; 3 CrushedGravelAggregate (%75) deterministik
        /// artik akümülatorlu kirici adimi (0 B GC).
        /// </summary>
        public bool StepRubbleCrusherBatch(
            int crusherNodeId,
            float deltaSeconds,
            int inputItemKindId,
            int inputAvailableCount,
            out int consumedInputCount,
            out int outputItemKindId,
            out int producedOutputCount)
        {
            consumedInputCount = 0;
            producedOutputCount = 0;
            outputItemKindId = 0;
            if ((uint)crusherNodeId >= MaxNodes || _kind[crusherNodeId] != NodeKind.StoneCrusher)
                return false;
            if (inputItemKindId != ItemIdBrickRubble && inputItemKindId != ItemIdRoughStoneChunk)
                return false;
            if (!_running[crusherNodeId] || !float.IsFinite(deltaSeconds) || deltaSeconds <= 0.0f)
                return false;

            outputItemKindId = ItemIdCrushedGravelAggregate;
            int totalBuffered = _crusherRubbleResidue[crusherNodeId] + Math.Max(0, inputAvailableCount);
            if (totalBuffered <= 0)
            {
                _crushProgressSec[crusherNodeId] = 0.0f;
                return false;
            }

            _crushProgressSec[crusherNodeId] += deltaSeconds * _ratio01[crusherNodeId];
            int readyItems = (int)(_crushProgressSec[crusherNodeId] / CrusherSecondsPerItemAtFullTorque);
            if (readyItems <= 0)
                return false;

            int consumeFromNew = Math.Min(readyItems, Math.Max(0, inputAvailableCount));
            if (consumeFromNew <= 0)
                return false;

            _crushProgressSec[crusherNodeId] -= consumeFromNew * CrusherSecondsPerItemAtFullTorque;
            if (consumeFromNew >= inputAvailableCount)
                _crushProgressSec[crusherNodeId] = 0.0f;

            consumedInputCount = consumeFromNew;
            int newResidue = _crusherRubbleResidue[crusherNodeId] + consumeFromNew;
            int batches = newResidue / CrusherRubbleBatchInputCount;
            _crusherRubbleResidue[crusherNodeId] = newResidue % CrusherRubbleBatchInputCount;
            producedOutputCount = batches * CrusherAggregateBatchOutputCount;
            return true;
        }

        public void Clear()
        {
            Array.Clear(_kind, 0, MaxNodes);
            Array.Clear(_inputA, 0, MaxNodes);
            Array.Clear(_inputB, 0, MaxNodes);
            Array.Clear(_supplyNm, 0, MaxNodes);
            Array.Clear(_deliveredNm, 0, MaxNodes);
            Array.Clear(_ratio01, 0, MaxNodes);
            Array.Clear(_running, 0, MaxNodes);
            Array.Clear(_crushProgressSec, 0, MaxNodes);
            Array.Clear(_crusherRubbleResidue, 0, MaxNodes);
            _linkCount = 0;
            _activeNodeCount = 0;
        }

        public bool IsValidNode(int nodeId) => (uint)nodeId < MaxNodes && _kind[nodeId] != NodeKind.None;

        public NodeKind GetNodeKind(int nodeId) => (uint)nodeId < MaxNodes ? _kind[nodeId] : NodeKind.None;

        /// <summary>Yeni dugum ekler; doluysa -1 doner.</summary>
        public int AddNode(NodeKind kind, float x, float y, float z)
        {
            if (kind == NodeKind.None) return -1;
            for (int i = 0; i < MaxNodes; i++)
            {
                if (_kind[i] != NodeKind.None) continue;
                _kind[i] = kind;
                _posX[i] = x;
                _posY[i] = y;
                _posZ[i] = z;
                _inputA[i] = 0.0f;
                _inputB[i] = 0.0f;
                _supplyNm[i] = 0.0f;
                _deliveredNm[i] = 0.0f;
                _ratio01[i] = 0.0f;
                _running[i] = false;
                _crushProgressSec[i] = 0.0f;
                _activeNodeCount++;
                return i;
            }

            return -1;
        }

        /// <summary>Dugumu ve tum mil baglantilarini kaldirir (kaldirilan baglanti varsa tek [R5-TORQUE] logu).</summary>
        public bool RemoveNode(int nodeId)
        {
            if (!IsValidNode(nodeId)) return false;

            int removedLinks = 0;
            for (int i = _linkCount - 1; i >= 0; i--)
            {
                if (_linkA[i] != nodeId && _linkB[i] != nodeId) continue;
                RemoveLinkAt(i);
                removedLinks++;
            }

            NodeKind oldKind = _kind[nodeId];
            bool wasRunning = _running[nodeId];
            _kind[nodeId] = NodeKind.None;
            _running[nodeId] = false;
            _supplyNm[nodeId] = 0.0f;
            _deliveredNm[nodeId] = 0.0f;
            _ratio01[nodeId] = 0.0f;
            _crushProgressSec[nodeId] = 0.0f;
            _activeNodeCount--;

            RevisionDiagnosticLogger.LogEvent(
                LogTag,
                nameof(RemoveNode),
                $"Remove node={nodeId} kind={oldKind} removedLinks={removedLinks} wasRunning={wasRunning}");
            return true;
        }

        public void SetNodePosition(int nodeId, float x, float y, float z)
        {
            if (!IsValidNode(nodeId)) return;
            _posX[nodeId] = x;
            _posY[nodeId] = y;
            _posZ[nodeId] = z;
        }

        /// <summary>Windmill dugumu icin LocalWindSpeedMps ornegi.</summary>
        public void SetWindSample(int nodeId, float localWindSpeedMps)
        {
            if (!IsValidNode(nodeId) || _kind[nodeId] != NodeKind.Windmill) return;
            _inputA[nodeId] = float.IsFinite(localWindSpeedMps) ? Math.Max(0.0f, localWindSpeedMps) : 0.0f;
        }

        /// <summary>Waterwheel dugumu icin salt-okunur nehir akis ornegi (hiz m/s, derinlik m).</summary>
        public void SetRiverFlowSample(int nodeId, float flowSpeedMps, float waterDepthM)
        {
            if (!IsValidNode(nodeId) || _kind[nodeId] != NodeKind.Waterwheel) return;
            _inputA[nodeId] = float.IsFinite(flowSpeedMps) ? Math.Max(0.0f, flowSpeedMps) : 0.0f;
            _inputB[nodeId] = float.IsFinite(waterDepthM) ? Math.Max(0.0f, waterDepthM) : 0.0f;
        }

        public float DistanceBetweenNodesM(int a, int b)
        {
            if (!IsValidNode(a) || !IsValidNode(b)) return float.PositiveInfinity;
            float dx = _posX[a] - _posX[b];
            float dy = _posY[a] - _posY[b];
            float dz = _posZ[a] - _posZ[b];
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        public bool AreLinked(int a, int b)
        {
            for (int i = 0; i < _linkCount; i++)
            {
                if ((_linkA[i] == a && _linkB[i] == b) || (_linkA[i] == b && _linkB[i] == a)) return true;
            }

            return false;
        }

        public LinkResult TryLink(int a, int b)
        {
            if (!IsValidNode(a) || !IsValidNode(b)) return LinkResult.InvalidNode;
            if (a == b) return LinkResult.SameNode;
            if (AreLinked(a, b)) return LinkResult.Duplicate;
            float dist = DistanceBetweenNodesM(a, b);
            if (dist > MaxShaftLengthM) return LinkResult.TooFar;
            if (_linkCount >= MaxLinks) return LinkResult.LinkTableFull;

            _linkA[_linkCount] = a;
            _linkB[_linkCount] = b;
            _linkCount++;

            RevisionDiagnosticLogger.LogEvent(
                LogTag,
                nameof(TryLink),
                $"Link a={a}({_kind[a]}) b={b}({_kind[b]}) distM={dist:F2} maxM={MaxShaftLengthM:F1} links={_linkCount}");
            return LinkResult.Linked;
        }

        /// <summary>Verilen dugumu menzil icindeki (&lt;= 8 m) tum dugumlere baglar; yeni baglanti sayisini doner.</summary>
        public int AutoLinkWithinRange(int nodeId)
        {
            if (!IsValidNode(nodeId)) return 0;
            int added = 0;
            for (int i = 0; i < MaxNodes; i++)
            {
                if (i == nodeId || _kind[i] == NodeKind.None) continue;
                if (TryLink(nodeId, i) == LinkResult.Linked) added++;
            }

            return added;
        }

        public bool Unlink(int a, int b)
        {
            for (int i = 0; i < _linkCount; i++)
            {
                if (!((_linkA[i] == a && _linkB[i] == b) || (_linkA[i] == b && _linkB[i] == a))) continue;
                RemoveLinkAt(i);
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(Unlink),
                    $"Unlink a={a} b={b} links={_linkCount}");
                return true;
            }

            return false;
        }

        private void RemoveLinkAt(int index)
        {
            _linkCount--;
            _linkA[index] = _linkA[_linkCount];
            _linkB[index] = _linkB[_linkCount];
        }

        /// <summary>
        /// Agi cozer: bagli bilesenler icin toplam tork arzi / talebi, her tuketiciye oransal tork dagitimi.
        /// Kararli durumda 0 B GC; yalnizca istasyon start/stall gecisinde [R5-TORQUE] logu yazar.
        /// </summary>
        public void Step()
        {
            for (int i = 0; i < MaxNodes; i++)
            {
                _component[i] = -1;
                _supplyNm[i] = 0.0f;
                _deliveredNm[i] = 0.0f;
                _ratio01[i] = 0.0f;
                _compSupply[i] = 0.0f;
                _compDemand[i] = 0.0f;
            }

            int compCount = 0;
            for (int seed = 0; seed < MaxNodes; seed++)
            {
                if (_kind[seed] == NodeKind.None || _component[seed] >= 0) continue;

                int head = 0;
                int tail = 0;
                _queue[tail++] = seed;
                _component[seed] = compCount;
                while (head < tail)
                {
                    int n = _queue[head++];
                    NodeKind k = _kind[n];
                    if (k == NodeKind.Windmill)
                    {
                        _supplyNm[n] = ComputeWindmillTorqueNm(_inputA[n]);
                        _compSupply[compCount] += _supplyNm[n];
                    }
                    else if (k == NodeKind.Waterwheel)
                    {
                        _supplyNm[n] = ComputeWaterwheelTorqueNm(_inputA[n], _inputB[n]);
                        _compSupply[compCount] += _supplyNm[n];
                    }
                    else if (k == NodeKind.SteamEngine)
                    {
                        _supplyNm[n] = Math.Clamp(_inputA[n], 0.0f, SteamEnginePeakTorqueNm);
                        _compSupply[compCount] += _supplyNm[n];
                    }
                    else
                    {
                        _compDemand[compCount] += GetDemandNm(k);
                    }

                    for (int l = 0; l < _linkCount; l++)
                    {
                        int other = _linkA[l] == n ? _linkB[l] : (_linkB[l] == n ? _linkA[l] : -1);
                        if (other < 0 || _component[other] >= 0 || _kind[other] == NodeKind.None) continue;
                        _component[other] = compCount;
                        _queue[tail++] = other;
                    }
                }

                compCount++;
            }

            for (int i = 0; i < MaxNodes; i++)
            {
                NodeKind k = _kind[i];
                bool nowRunning = false;
                if (IsConsumerKind(k))
                {
                    int c = _component[i];
                    float demandTotal = _compDemand[c];
                    float ratio = demandTotal > 0.0001f ? Math.Clamp(_compSupply[c] / demandTotal, 0.0f, 1.0f) : 0.0f;
                    float demand = GetDemandNm(k);
                    _ratio01[i] = ratio;
                    _deliveredNm[i] = demand * ratio;
                    nowRunning = _deliveredNm[i] >= GetMinOperatingNm(k) && _deliveredNm[i] > 0.0f;
                }

                if (nowRunning != _running[i])
                {
                    _running[i] = nowRunning;
                    RevisionDiagnosticLogger.LogEvent(
                        LogTag,
                        nameof(Step),
                        nowRunning
                            ? $"Start node={i} station={k} deliveredNm={_deliveredNm[i]:F1} minNm={GetMinOperatingNm(k):F1} ratio={_ratio01[i]:F2}"
                            : $"Stall node={i} station={k} deliveredNm={_deliveredNm[i]:F1} minNm={GetMinOperatingNm(k):F1} ratio={_ratio01[i]:F2}");
                }
            }
        }

        public bool IsNodeRunning(int nodeId) => (uint)nodeId < MaxNodes && _running[nodeId];

        public float GetDeliveredTorqueNm(int nodeId) => (uint)nodeId < MaxNodes ? _deliveredNm[nodeId] : 0.0f;

        public float GetSourceTorqueNm(int nodeId) => (uint)nodeId < MaxNodes ? _supplyNm[nodeId] : 0.0f;

        public float GetDeliveryRatio01(int nodeId) => (uint)nodeId < MaxNodes ? _ratio01[nodeId] : 0.0f;

        // ---------------------------------------------------------------- (a) MechanicalAutoBellows

        public float GetBellowsAirflow01(int bellowsNodeId)
        {
            if (!IsNodeRunning(bellowsNodeId) || _kind[bellowsNodeId] != NodeKind.AutoBellows) return 0.0f;
            return _ratio01[bellowsNodeId];
        }

        /// <summary>
        /// Calisan otomatik korukle MasonryKiln sicakligini 1450 C hedefine tasir ve orada tutar (asimi yok).
        /// Guc yoksa sicakliga dokunmaz (sogumayi cagiran sistem uygular). true = hedefte / korukle tutuluyor.
        /// </summary>
        public bool StepKilnTemperature(int bellowsNodeId, ref float kilnTempCelsius, float deltaSeconds)
        {
            if (!float.IsFinite(kilnTempCelsius)) kilnTempCelsius = 0.0f;
            if (!IsNodeRunning(bellowsNodeId) || _kind[bellowsNodeId] != NodeKind.AutoBellows) return false;
            if (!float.IsFinite(deltaSeconds) || deltaSeconds <= 0.0f) return kilnTempCelsius >= KilnMaintainedTempCelsius - 5.0f;

            if (kilnTempCelsius < KilnMaintainedTempCelsius)
            {
                float rate = BellowsHeatRateCelsiusPerSec * _ratio01[bellowsNodeId];
                kilnTempCelsius = Math.Min(KilnMaintainedTempCelsius, kilnTempCelsius + rate * deltaSeconds);
            }

            return kilnTempCelsius >= KilnMaintainedTempCelsius - 5.0f;
        }

        // ---------------------------------------------------------------- (b) Stone / Clinker Crusher

        public float GetCrusherProgress01(int crusherNodeId)
        {
            if ((uint)crusherNodeId >= MaxNodes || _kind[crusherNodeId] != NodeKind.StoneCrusher) return 0.0f;
            return Math.Clamp(_crushProgressSec[crusherNodeId] / CrusherSecondsPerItemAtFullTorque, 0.0f, 1.0f);
        }

        /// <summary>
        /// Kirici ilerletir: tork oraninda ilerler, her 3 sn (tam tork) 1 girdi -> 1 cikti.
        /// Gecersiz girdi / stok yok / guc yok ise cikti 0 doner.
        /// </summary>
        public bool StepCrusher(
            int crusherNodeId,
            float deltaSeconds,
            int inputItemKindId,
            int inputAvailableCount,
            out int consumedInputCount,
            out int outputItemKindId,
            out int producedOutputCount)
        {
            consumedInputCount = 0;
            producedOutputCount = 0;
            outputItemKindId = 0;
            if ((uint)crusherNodeId >= MaxNodes || _kind[crusherNodeId] != NodeKind.StoneCrusher) return false;
            if (!TryGetCrusherRecipe(inputItemKindId, out outputItemKindId) || inputAvailableCount <= 0)
            {
                _crushProgressSec[crusherNodeId] = 0.0f;
                return false;
            }

            if (!_running[crusherNodeId] || !float.IsFinite(deltaSeconds) || deltaSeconds <= 0.0f) return false;

            _crushProgressSec[crusherNodeId] += deltaSeconds * _ratio01[crusherNodeId];
            int ready = (int)(_crushProgressSec[crusherNodeId] / CrusherSecondsPerItemAtFullTorque);
            if (ready <= 0) return false;

            int n = Math.Min(ready, inputAvailableCount);
            _crushProgressSec[crusherNodeId] -= n * CrusherSecondsPerItemAtFullTorque;
            if (n >= inputAvailableCount) _crushProgressSec[crusherNodeId] = 0.0f;
            consumedInputCount = n;
            producedOutputCount = n;
            return true;
        }

        // ---------------------------------------------------------------- (c) ContinuousPaddleMixer

        /// <summary>Verilen dunya konumunda (ConcreteMixingTrough) calisan, torku esigin ustunde bir ContinuousPaddleMixer var mi?</summary>
        public bool IsMixerPoweredAtPos(float x, float y, float z, float radiusM = MixerPowerRadiusM)
        {
            float r2 = radiusM * radiusM;
            for (int i = 0; i < MaxNodes; i++)
            {
                if (_kind[i] != NodeKind.PaddleMixer || !_running[i]) continue;
                if (_deliveredNm[i] <= MinMixerTorqueNm - 0.0001f) continue;
                float dx = _posX[i] - x;
                float dy = _posY[i] - y;
                float dz = _posZ[i] - z;
                if (dx * dx + dy * dy + dz * dz <= r2) return true;
            }

            return false;
        }

        /// <summary>Pot-Life geri sayimi: mikser calisirken durur (ayni deger doner), aksi halde dt kadar azalir.</summary>
        public static float AdvanceConcretePotLifeSeconds(float potLifeRemainingSeconds, float deltaSeconds, bool isMixerPowered)
        {
            if (!float.IsFinite(potLifeRemainingSeconds)) return 0.0f;
            if (isMixerPowered || !float.IsFinite(deltaSeconds) || deltaSeconds <= 0.0f) return potLifeRemainingSeconds;
            return Math.Max(0.0f, potLifeRemainingSeconds - deltaSeconds);
        }
    }
}
