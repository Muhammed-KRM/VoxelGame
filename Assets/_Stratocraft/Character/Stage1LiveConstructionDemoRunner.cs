#nullable enable
#if UNITY_5_3_OR_NEWER
using System;
using UnityEngine;

namespace Stratocraft.Character
{
    /// <summary>
    /// [F2] Canli Adim Adim Insa Modu (0->10):
    /// Tum 5 yapi ekolu icin gercek santiye duzleme + etrafa malzeme dizme + asama asama insa oynatici.
    /// Kapaliyken 0 B/kare tahsisat; calisirken canli kontrol cubugu ve her asamada aktif alet/log uretir.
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
            "1: Şantiye Düzleme & Malzemeler",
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

        public bool IsRunning { get; private set; }
        public bool IsPaused { get; private set; }
        public int ActiveSchoolIndex { get; private set; }
        public int CurrentStage { get; private set; }
        public float SpeedMultiplier { get; private set; } = 1.0f;

        /// <summary>(schoolIdx, stage1To10) -> (success, spawnedOrInfo)</summary>
        public Func<int, int, int>? OnExecuteStageStep;
        /// <summary>(stage1To10) -> equip matching tool message</summary>
        public Action<int, int>? OnPrepareToolForStage;
        public Action<string>? OnStatusMessage;

        private float _stageTimerSec;
        private int _lastStageDeltaCount;
        private int _totalStagesBuilt;
        private int _gapStageCount;

        private Texture2D? _barTex;
        private Texture2D? _btnTex;
        private Texture2D? _fillTex;
        private GUIStyle? _titleStyle;
        private GUIStyle? _btnStyle;

        public void StartDemo(int schoolIndex)
        {
            ActiveSchoolIndex = Mathf.Clamp(schoolIndex, 0, 4);
            CurrentStage = 0;
            IsRunning = true;
            IsPaused = false;
            _stageTimerSec = 0.25f;
            _lastStageDeltaCount = 0;
            _totalStagesBuilt = 0;
            _gapStageCount = 0;
            AdvanceToNextStage();
        }

        public void Cancel()
        {
            if (!IsRunning) return;
            IsRunning = false;
            IsPaused = false;
            OnStatusMessage?.Invoke("✕ Canlı inşa testi iptal edildi.");
        }

        public void Step(float unscaledDt)
        {
            if (!IsRunning || IsPaused) return;
            if (unscaledDt <= 0f) return;

            _stageTimerSec -= unscaledDt * SpeedMultiplier;
            if (_stageTimerSec <= 0f)
            {
                if (CurrentStage >= 10)
                {
                    IsRunning = false;
                    string summary = _gapStageCount > 0
                        ? $"⚠️ [F2-CANLI-İNŞA] {s_SchoolNames[ActiveSchoolIndex]} tamamlandı (10/10) — {_gapStageCount} aşamada boş/sıfır parça tespit edildi!"
                        : $"✅ [F2-CANLI-İNŞA] {s_SchoolNames[ActiveSchoolIndex]} 1→10 tüm aşamalarla canlı inşa edildi!";
                    Debug.Log(summary);
                    OnStatusMessage?.Invoke(summary);
                    return;
                }
                AdvanceToNextStage();
            }
        }

        public void AdvanceToNextStage()
        {
            if (!IsRunning || CurrentStage >= 10) return;
            CurrentStage++;
            _stageTimerSec = CurrentStage <= 2 ? 1.8f : 2.3f;

            OnPrepareToolForStage?.Invoke(ActiveSchoolIndex, CurrentStage);
            int delta = OnExecuteStageStep != null ? OnExecuteStageStep(ActiveSchoolIndex, CurrentStage) : 0;
            _lastStageDeltaCount = delta;
            _totalStagesBuilt++;

            if (CurrentStage >= 3 && delta <= 0)
            {
                _gapStageCount++;
                Debug.LogWarning($"[F2-LIVE-BUILD][GAP] school={s_SchoolNames[ActiveSchoolIndex]} stage={CurrentStage} result={delta}");
            }
            else
            {
                Debug.Log($"[F2-LIVE-BUILD][STAGE] school={s_SchoolNames[ActiveSchoolIndex]} stage={CurrentStage} info={delta}");
            }

            OnStatusMessage?.Invoke($"🤖 Canlı İnşa [{s_SchoolNames[ActiveSchoolIndex]}] — Aşama {s_StageLabels[CurrentStage - 1]}");
        }

        public void DrawOverlayOnGui(int screenW)
        {
            if (!IsRunning) return;
            EnsureStyles();

            float w = Mathf.Min(780f, screenW - 36f);
            float h = 68f;
            float x = Mathf.Round((screenW - w) * 0.5f);
            float y = 12f;

            Color prev = GUI.color;
            GUI.DrawTexture(new Rect(x, y, w, h), _barTex!);
            GUI.color = new Color(0.28f, 0.72f, 0.90f, 0.90f);
            GUI.DrawTexture(new Rect(x, y + h - 2f, w, 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            string lbl = $"🤖 CANLI İNŞA: {s_SchoolNames[ActiveSchoolIndex]} · Aşama {CurrentStage}/10 — {s_StageLabels[Mathf.Clamp(CurrentStage - 1, 0, 9)]}";
            if (_gapStageCount > 0) lbl += $"  [⚠️ {_gapStageCount} Boş]";
            GUI.Label(new Rect(x + 12f, y + 6f, w - 24f, 22f), lbl, _titleStyle!);

            // Progress bar
            float pct = Mathf.Clamp01(CurrentStage / 10f);
            GUI.color = new Color(0.16f, 0.22f, 0.28f, 0.95f);
            GUI.DrawTexture(new Rect(x + 12f, y + 34f, w - 344f, 18f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(x + 12f, y + 34f, (w - 344f) * pct, 18f), _fillTex!);

            float bx = x + w - 322f;
            if (GUI.Button(new Rect(bx, y + 30f, 76f, 26f), IsPaused ? "▶ Devam" : "⏸ Dur", _btnStyle!))
            {
                IsPaused = !IsPaused;
            }
            string spdLbl = SpeedMultiplier >= 9f ? "⚡ 10×" : (SpeedMultiplier >= 2.5f ? "⚡ 3×" : "⚡ 1×");
            if (GUI.Button(new Rect(bx + 80f, y + 30f, 64f, 26f), spdLbl, _btnStyle!))
            {
                SpeedMultiplier = SpeedMultiplier < 2f ? 3f : (SpeedMultiplier < 8f ? 10f : 1f);
            }
            if (GUI.Button(new Rect(bx + 148f, y + 30f, 88f, 26f), "⏭ İlerle", _btnStyle!))
            {
                AdvanceToNextStage();
            }
            if (GUI.Button(new Rect(bx + 240f, y + 30f, 72f, 26f), "✕ Kapat", _btnStyle!))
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
            if (_barTex != null && _titleStyle != null && _btnStyle != null) return;
            _barTex = MakeTex(new Color(0.06f, 0.10f, 0.15f, 0.94f));
            _btnTex = MakeTex(new Color(0.18f, 0.28f, 0.38f, 0.96f));
            _fillTex = MakeTex(new Color(0.22f, 0.74f, 0.50f, 0.98f));
            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.95f, 0.97f, 1f, 1f) }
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
