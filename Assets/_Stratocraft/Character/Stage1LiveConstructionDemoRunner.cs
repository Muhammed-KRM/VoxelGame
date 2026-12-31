#nullable enable
#if UNITY_5_3_OR_NEWER
using System;
using UnityEngine;

namespace Stratocraft.Character
{
    /// <summary>
    /// [F2] Gercek Parca Parca Canli Insa Oynatici (0->10):
    /// Santiye ve 3B plani SADECE 1 KEZ kurar, ASLA evi silip bastan yaratmaz!
    /// Asama 3..10 boyunca yapi elemanlarini tek tek (1-3 parca/tik) sirali olarak insa eder,
    /// ilgili aleti kusandirir, yiginlardan malzeme duser ve parlayan insa imlecini tasir.
    /// </summary>
    public sealed class Stage1LiveConstructionDemoRunner
    {
        private static readonly string[] s_SchoolNames =
        {
            "Sütunlu Kütük",
            "Yığma Çantı",
            "Taş / Tuğla",
            "Betonarme",
            "Çelik İskelet"
        };

        private static readonly string[] s_StageLabels =
        {
            "1: Şantiye Düzleme, Temel Kazısı & Malzemeler",
            "2: 3B Plan & Bağımlılık Grafı (DAG)",
            "3: Temel & Ana Taşıyıcı Direk/Kolon",
            "4: Oluk / Kalıp / Çapraz / Duvar",
            "5: Kat Kirişi / Tabliye / Çatı İskeleti",
            "6: Döşeme / Merdiven / Kalıp Sökümü",
            "7: Çatı Kaplama, Kapı & Pencere",
            "8: İç Mobilya, Şömine & Aydınlatma",
            "9: Sıva, Badana & Şantiye Teknesi",
            "10: Tam Yaşayan Ev & Tüm İstasyonlar"
        };

        private const int ReinforcedConcreteSchoolIndex = 3;
        private const float ConcreteCureBaseDurationSec = 2.2f;

        public bool IsRunning { get; private set; }
        public bool IsPaused { get; private set; }
        public int ActiveSchoolIndex { get; private set; }
        public int CurrentStage { get; private set; }
        public float SpeedMultiplier { get; private set; } = 3.0f;
        public int TotalPiecesPlaced { get; private set; }
        public int TotalPiecesPlanned { get; private set; }
        public int CurrentStagePiecesPlaced { get; private set; }
        public float ConcreteCureProgress01 { get; private set; }
        public bool IsCuringConcretePhase { get; private set; }
        public int LastExcavatedVoxelCount { get; private set; }

        /// <summary>(schoolIdx) -> (plannedTotalPieceCount) — santiye + malzemeler + plan SADECE 1 kez kurulur!</summary>
        public Func<int, int>? OnPrepareSiteAndBlueprint;
        /// <summary>(schoolIdx) -> carvedVoxelCount — Asama 0/1 gorunur -1.60m temel cukuru kazisi (HouseConstructionPipeline).</summary>
        public Func<int, int>? OnExcavateFoundationPit;
        /// <summary>(schoolIdx, stage3To10, batchSize, out hasMoreInStage) -> spawnedNow</summary>
        public delegate int SpawnPieceBatchDelegate(int schoolIdx, int stage, int batchSize, out bool hasMoreInStage);
        public SpawnPieceBatchDelegate? OnSpawnPieceBatch;
        /// <summary>(schoolIdx, stage) -> kapı/mobilya/siva/final bitis</summary>
        public Action<int, int>? OnFinalizeStage;
        /// <summary>(schoolIdx, stage) -> aleti kusandir</summary>
        public Action<int, int>? OnPrepareToolForStage;
        /// <summary>(schoolIdx, stage, cureProgress01) -> true once concrete curing reaches 100%; updates live bar readout and slurry/cure visuals.</summary>
        public Func<int, int, float, bool>? OnStepConcreteCurePhase;
        /// <summary>(schoolIdx, stage) -> called after cure hits 100% to strip temporary FormworkPanels revealing cured solid RC columns/beams/slabs.</summary>
        public Action<int, int>? OnStripFormworkForStage;
        public Action<string>? OnStatusMessage;

        private float _stepTimerSec;
        private int _gapStageCount;
        private int _cachedCureBannerPct = -1;
        private string _cachedCureBannerText = "⏳ BETON DÖKÜLDÜ — Zaman Hızlandırılıyor: Kürlenme %0 / %100...";

        private Texture2D? _barTex;
        private Texture2D? _btnTex;
        private Texture2D? _fillTex;
        private Texture2D? _cureFillTex;
        private GUIStyle? _titleStyle;
        private GUIStyle? _cureTitleStyle;
        private GUIStyle? _btnStyle;

        public void StartDemo(int schoolIndex)
        {
            ActiveSchoolIndex = Mathf.Clamp(schoolIndex, 0, 4);
            CurrentStage = 1;
            IsRunning = true;
            IsPaused = false;
            TotalPiecesPlaced = 0;
            TotalPiecesPlanned = 0;
            CurrentStagePiecesPlaced = 0;
            ConcreteCureProgress01 = 0f;
            IsCuringConcretePhase = false;
            _cachedCureBannerPct = -1;
            _gapStageCount = 0;
            _stepTimerSec = 0.35f;

            OnPrepareToolForStage?.Invoke(ActiveSchoolIndex, 1);
            int planned = OnPrepareSiteAndBlueprint != null ? OnPrepareSiteAndBlueprint(ActiveSchoolIndex) : 0;
            TotalPiecesPlanned = Mathf.Max(0, planned);
            LastExcavatedVoxelCount = OnExcavateFoundationPit != null ? Mathf.Max(0, OnExcavateFoundationPit(ActiveSchoolIndex)) : 0;
            Debug.Log($"[F2-LIVE-BUILD][INIT] school={s_SchoolNames[ActiveSchoolIndex]} plannedPieces={TotalPiecesPlanned} excavatedVoxels={LastExcavatedVoxelCount}");
            string pitSuffix = LastExcavatedVoxelCount > 0 ? $" · ⛏️ Temel çukuru kazıldı ({LastExcavatedVoxelCount} voksel)" : string.Empty;
            OnStatusMessage?.Invoke($"🤖 Canlı İnşa başladı [{s_SchoolNames[ActiveSchoolIndex]}] — {TotalPiecesPlanned} parça tek tek inşa edilecek{pitSuffix}!");
        }

        public void Cancel()
        {
            if (!IsRunning) return;
            IsRunning = false;
            IsPaused = false;
            IsCuringConcretePhase = false;
            ConcreteCureProgress01 = 0f;
            _cachedCureBannerPct = -1;
            OnStatusMessage?.Invoke("✕ Canlı inşa testi durduruldu.");
        }

        public void Step(float unscaledDt)
        {
            if (!IsRunning || IsPaused || unscaledDt <= 0f) return;

            if (IsCuringConcretePhase)
            {
                float effectiveSpeed = Mathf.Max(0.1f, SpeedMultiplier);
                ConcreteCureProgress01 = Mathf.Clamp01(ConcreteCureProgress01 + (unscaledDt * effectiveSpeed) / ConcreteCureBaseDurationSec);
                bool hookDone = OnStepConcreteCurePhase != null
                    && OnStepConcreteCurePhase(ActiveSchoolIndex, CurrentStage, ConcreteCureProgress01);
                if (hookDone && ConcreteCureProgress01 < 1.0f)
                {
                    ConcreteCureProgress01 = 1.0f;
                }

                if (ConcreteCureProgress01 >= 1.0f)
                {
                    FinishConcreteCureAndStripFormwork();
                    FinalizeCurrentStageAndAdvance(preserveStripStatusMessage: true);
                }
                return;
            }

            _stepTimerSec -= unscaledDt * SpeedMultiplier;
            if (_stepTimerSec > 0f) return;

            if (CurrentStage < 3)
            {
                CurrentStage++;
                OnPrepareToolForStage?.Invoke(ActiveSchoolIndex, CurrentStage);
                if (CurrentStage == 2)
                {
                    _stepTimerSec = 0.9f;
                    OnStatusMessage?.Invoke($"🤖 Canlı İnşa [{s_SchoolNames[ActiveSchoolIndex]}] — Aşama {s_StageLabels[1]}");
                    return;
                }
                CurrentStagePiecesPlaced = 0;
                _stepTimerSec = 0.12f;
                OnStatusMessage?.Invoke($"🤖 Canlı İnşa [{s_SchoolNames[ActiveSchoolIndex]}] — Aşama {s_StageLabels[2]}");
                return;
            }

            if (CurrentStage <= 10)
            {
                int batchSize = SpeedMultiplier >= 9f ? 5 : (SpeedMultiplier >= 2.5f ? 2 : 1);
                bool hasMore = false;
                int spawned = OnSpawnPieceBatch != null
                    ? OnSpawnPieceBatch(ActiveSchoolIndex, CurrentStage, batchSize, out hasMore)
                    : 0;
                TotalPiecesPlaced += spawned;
                CurrentStagePiecesPlaced += spawned;

                if (hasMore)
                {
                    _stepTimerSec = 0.14f;
                    return;
                }

                // Betonarme (schoolIndex=3) Asama 3/4/5: Kalip + Donati + Beton dokumu bitti ->
                // Zaman hizlandirilmis kurlenme (0 -> 100%) ve kalip sokumu asamasina gec!
                if (ShouldRunConcreteCureAfterStage(ActiveSchoolIndex, CurrentStage))
                {
                    BeginConcreteCurePhase();
                    return;
                }

                // Bu asamanin tum yapi parcalari bitti -> mobilya/kapi/siva ekle ve sonraki asamaya gec
                FinalizeCurrentStageAndAdvance(preserveStripStatusMessage: false);
            }
        }

        public void SkipCurrentStage()
        {
            if (!IsRunning) return;
            if (IsCuringConcretePhase)
            {
                ConcreteCureProgress01 = 1.0f;
                OnStepConcreteCurePhase?.Invoke(ActiveSchoolIndex, CurrentStage, 1.0f);
                FinishConcreteCureAndStripFormwork();
                FinalizeCurrentStageAndAdvance(preserveStripStatusMessage: true, isSkip: true);
                return;
            }
            if (CurrentStage < 3)
            {
                CurrentStage = 3;
                CurrentStagePiecesPlaced = 0;
                OnPrepareToolForStage?.Invoke(ActiveSchoolIndex, 3);
                _stepTimerSec = 0.05f;
                return;
            }
            if (OnSpawnPieceBatch != null)
            {
                int guard = 0;
                bool hasMore = true;
                while (hasMore && guard++ < 512)
                {
                    int n = OnSpawnPieceBatch(ActiveSchoolIndex, CurrentStage, 8, out hasMore);
                    TotalPiecesPlaced += n;
                    CurrentStagePiecesPlaced += n;
                }
            }

            bool strippedFormwork = false;
            if (ShouldRunConcreteCureAfterStage(ActiveSchoolIndex, CurrentStage))
            {
                IsCuringConcretePhase = true;
                ConcreteCureProgress01 = 1.0f;
                OnStepConcreteCurePhase?.Invoke(ActiveSchoolIndex, CurrentStage, 1.0f);
                FinishConcreteCureAndStripFormwork();
                strippedFormwork = true;
            }

            FinalizeCurrentStageAndAdvance(preserveStripStatusMessage: strippedFormwork, isSkip: true);
        }

        private static bool ShouldRunConcreteCureAfterStage(int schoolIndex, int stage)
            => schoolIndex == ReinforcedConcreteSchoolIndex && (stage == 3 || stage == 4 || stage == 5);

        private void BeginConcreteCurePhase()
        {
            IsCuringConcretePhase = true;
            ConcreteCureProgress01 = 0f;
            _cachedCureBannerPct = -1;
            string cureMsg = GetCureBannerText(0);
            Debug.Log($"[F2-LIVE-BUILD][CURE-START] school={s_SchoolNames[ActiveSchoolIndex]} stage={CurrentStage}");
            OnStatusMessage?.Invoke(cureMsg);

            bool instantDone = OnStepConcreteCurePhase != null
                && OnStepConcreteCurePhase(ActiveSchoolIndex, CurrentStage, 0f);
            if (instantDone)
            {
                ConcreteCureProgress01 = 1.0f;
                FinishConcreteCureAndStripFormwork();
                FinalizeCurrentStageAndAdvance(preserveStripStatusMessage: true);
            }
        }

        private void FinishConcreteCureAndStripFormwork()
        {
            int stage = CurrentStage;
            ConcreteCureProgress01 = 1.0f;
            OnStripFormworkForStage?.Invoke(ActiveSchoolIndex, stage);
            IsCuringConcretePhase = false;
            ConcreteCureProgress01 = 0f;
            _cachedCureBannerPct = -1;
            Debug.Log($"[F2-LIVE-BUILD][CURE-STRIP] school={s_SchoolNames[ActiveSchoolIndex]} stage={stage}");
            OnStatusMessage?.Invoke("🔨 Kalıplar söküldü — kürlenmiş betonarme kolon & kirişler hazır!");
        }

        private void FinalizeCurrentStageAndAdvance(bool preserveStripStatusMessage, bool isSkip = false)
        {
            OnFinalizeStage?.Invoke(ActiveSchoolIndex, CurrentStage);
            if (!isSkip)
            {
                if (CurrentStage <= 6 && CurrentStagePiecesPlaced == 0)
                {
                    _gapStageCount++;
                    Debug.LogWarning($"[F2-LIVE-BUILD][GAP] school={s_SchoolNames[ActiveSchoolIndex]} stage={CurrentStage} stagePieces=0");
                }
                else
                {
                    Debug.Log($"[F2-LIVE-BUILD][STAGE-DONE] school={s_SchoolNames[ActiveSchoolIndex]} stage={CurrentStage} stagePieces={CurrentStagePiecesPlaced} total={TotalPiecesPlaced}/{TotalPiecesPlanned}");
                }
            }

            if (CurrentStage >= 10)
            {
                IsRunning = false;
                IsCuringConcretePhase = false;
                ConcreteCureProgress01 = 0f;
                _cachedCureBannerPct = -1;
                string summary = isSkip
                    ? $"✅ [F2-CANLI-İNŞA] {s_SchoolNames[ActiveSchoolIndex]} tamamlandı ({TotalPiecesPlaced} parça)!"
                    : (_gapStageCount > 0
                        ? $"⚠️ [F2-CANLI-İNŞA] {s_SchoolNames[ActiveSchoolIndex]} tamamlandı ({TotalPiecesPlaced} parça, {_gapStageCount} boş aşama)!"
                        : $"✅ [F2-CANLI-İNŞA] {s_SchoolNames[ActiveSchoolIndex]} parça parça tamamlandı ({TotalPiecesPlaced} parça, 0→10)!");
                if (!isSkip)
                {
                    Debug.Log(summary);
                }
                OnStatusMessage?.Invoke(summary);
                return;
            }

            CurrentStage++;
            CurrentStagePiecesPlaced = 0;
            OnPrepareToolForStage?.Invoke(ActiveSchoolIndex, CurrentStage);
            _stepTimerSec = isSkip ? 0.1f : (preserveStripStatusMessage ? 0.55f : 0.35f);
            if (!isSkip && !preserveStripStatusMessage)
            {
                OnStatusMessage?.Invoke($"🤖 Canlı İnşa [{s_SchoolNames[ActiveSchoolIndex]}] — Aşama {s_StageLabels[CurrentStage - 1]}");
            }
        }

        private string GetCureBannerText(int curePct)
        {
            int clamped = Mathf.Clamp(curePct, 0, 100);
            if (clamped != _cachedCureBannerPct)
            {
                _cachedCureBannerPct = clamped;
                _cachedCureBannerText = $"⏳ BETON DÖKÜLDÜ — Zaman Hızlandırılıyor: Kürlenme %{clamped} / %100...";
            }
            return _cachedCureBannerText;
        }

        public void DrawOverlayOnGui(int screenW)
        {
            if (!IsRunning) return;
            EnsureStyles();

            float w = Mathf.Min(820f, screenW - 36f);
            float h = 70f;
            float x = Mathf.Round((screenW - w) * 0.5f);
            float y = 12f;

            Color prev = GUI.color;
            GUI.DrawTexture(new Rect(x, y, w, h), _barTex!);
            GUI.color = IsCuringConcretePhase
                ? new Color(0.96f, 0.72f, 0.16f, 0.96f)
                : new Color(0.28f, 0.72f, 0.90f, 0.90f);
            GUI.DrawTexture(new Rect(x, y + h - 2f, w, 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (IsCuringConcretePhase)
            {
                int curePct = Mathf.Clamp(Mathf.RoundToInt(ConcreteCureProgress01 * 100f), 0, 100);
                string cureLbl = GetCureBannerText(curePct);
                GUI.Label(new Rect(x + 12f, y + 6f, w - 24f, 22f), cureLbl, _cureTitleStyle!);

                float cureRatio = Mathf.Clamp01(ConcreteCureProgress01);
                GUI.color = new Color(0.22f, 0.17f, 0.10f, 0.96f);
                GUI.DrawTexture(new Rect(x + 12f, y + 36f, w - 344f, 18f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(x + 12f, y + 36f, (w - 344f) * cureRatio, 18f), _cureFillTex!);
            }
            else
            {
                string pieceInfo = TotalPiecesPlanned > 0 ? $" · Parça {TotalPiecesPlaced}/{TotalPiecesPlanned}" : $" · Parça {TotalPiecesPlaced}";
                string lbl = $"🤖 CANLI İNŞA: {s_SchoolNames[ActiveSchoolIndex]} · Aşama {CurrentStage}/10{pieceInfo} — {s_StageLabels[Mathf.Clamp(CurrentStage - 1, 0, 9)]}";
                if (_gapStageCount > 0) lbl += $"  [⚠️ {_gapStageCount} Boş]";
                GUI.Label(new Rect(x + 12f, y + 6f, w - 24f, 22f), lbl, _titleStyle!);

                float pct = TotalPiecesPlanned > 0
                    ? Mathf.Clamp01((float)TotalPiecesPlaced / TotalPiecesPlanned)
                    : Mathf.Clamp01(CurrentStage / 10f);
                GUI.color = new Color(0.16f, 0.22f, 0.28f, 0.95f);
                GUI.DrawTexture(new Rect(x + 12f, y + 36f, w - 344f, 18f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(x + 12f, y + 36f, (w - 344f) * pct, 18f), _fillTex!);
            }

            float bx = x + w - 322f;
            if (GUI.Button(new Rect(bx, y + 31f, 76f, 26f), IsPaused ? "▶ Devam" : "⏸ Dur", _btnStyle!))
            {
                IsPaused = !IsPaused;
            }
            string spdLbl = SpeedMultiplier >= 9f ? "⚡ 10×" : (SpeedMultiplier >= 2.5f ? "⚡ 3×" : "⚡ 1×");
            if (GUI.Button(new Rect(bx + 80f, y + 31f, 64f, 26f), spdLbl, _btnStyle!))
            {
                SpeedMultiplier = SpeedMultiplier < 2f ? 3f : (SpeedMultiplier < 8f ? 10f : 1f);
            }
            if (GUI.Button(new Rect(bx + 148f, y + 31f, 88f, 26f), "⏭ Aşama", _btnStyle!))
            {
                SkipCurrentStage();
            }
            if (GUI.Button(new Rect(bx + 240f, y + 31f, 72f, 26f), "✕ Kapat", _btnStyle!))
            {
                Cancel();
            }

            GUI.color = prev;
        }

        private static Texture2D MakeTex(Color c)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false) { hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels(new[] { c, c, c, c });
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private void EnsureStyles()
        {
            if (_barTex != null && _fillTex != null && _cureFillTex != null && _titleStyle != null && _cureTitleStyle != null && _btnStyle != null) return;
            _barTex = MakeTex(new Color(0.06f, 0.10f, 0.15f, 0.94f));
            _btnTex = MakeTex(new Color(0.18f, 0.28f, 0.38f, 0.96f));
            _fillTex = MakeTex(new Color(0.22f, 0.74f, 0.50f, 0.98f));
            _cureFillTex = MakeTex(new Color(0.95f, 0.68f, 0.12f, 0.98f));
            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.95f, 0.97f, 1f, 1f) }
            };
            _cureTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(1.0f, 0.88f, 0.42f, 1f) }
            };
            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                normal = { background = _btnTex, textColor = Color.white },
                hover = { background = _fillTex, textColor = Color.white }
            };
        }
    }
}
#endif
