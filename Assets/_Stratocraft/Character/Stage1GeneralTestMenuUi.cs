#nullable enable
#if UNITY_5_3_OR_NEWER
using System;
using UnityEngine;

namespace Stratocraft.Character
{
    /// <summary>
    /// [F2] Genisletilebilir Genel Test Menusu IMGUI Penceresi.
    /// Kapaliyken 0 B/kare tahsisat; acikken 6 kategori, arama, 5x10 bina ekolu ve tek-tik test parkurlari sunar.
    /// </summary>
    public sealed class Stage1GeneralTestMenuUi
    {
        private static readonly string[] s_BuildingSchoolNames =
        {
            "🪵 Sütunlu Kütük",
            "🪓 Yığma Çantı",
            "🧱 Taş / Tuğla",
            "🏢 Betonarme",
            "🔩 Çelik İskelet"
        };

        private static readonly string[] s_BuildingSchoolDescs =
        {
            "Gömme dikme direk + kütük duvar + beşik çatı (10 aşama)",
            "Direksiz kertikli kütük yığma ekolü (10 aşama)",
            "0.40 m şaşırtmalı kâgir + kemer + beşik çatı (10 aşama)",
            "Radye + kolon + tabliye + en son tuğla dolgu (10 aşama)",
            "H-kolon + X-çapraz + trapez teras/beşik çatı (10 aşama)"
        };

        public bool IsOpen { get; private set; }
        public F2TestCategoryId SelectedCategory { get; private set; } = F2TestCategoryId.BuildingSchools;
        public int SelectedBuildingSchoolIndex { get; private set; }

        /// <summary>(schoolIdx 0..4, stage 1..10, immediateNoPreview)</summary>
        public Action<int, int, bool>? OnRunBuildingStageAction;
        public Action<int>? OnStartLiveBuildDemoAction;
        public Action<F2TestScenarioId>? OnRunTestScenarioAction;
        /// <summary>(schoolIdx 0..4, stage 1..10) -> ozet metin</summary>
        public Func<int, int, string>? GetBuildingStageSummaryFunc;

        private readonly F2TestScenarioEntry[] _resultScratch = new F2TestScenarioEntry[F2GeneralTestMenuCatalog.MaxSearchResults];
        private string _searchQuery = string.Empty;
        private Vector2 _rightScroll;

        private Texture2D? _bgTex;
        private Texture2D? _cardTex;
        private Texture2D? _cardActiveTex;
        private Texture2D? _btnTex;
        private Texture2D? _btnPrimaryTex;
        private Texture2D? _badgeTex;

        private GUIStyle? _titleStyle;
        private GUIStyle? _subStyle;
        private GUIStyle? _catBtnStyle;
        private GUIStyle? _catActiveBtnStyle;
        private GUIStyle? _cardTitleStyle;
        private GUIStyle? _cardBodyStyle;
        private GUIStyle? _hintStyle;
        private GUIStyle? _badgeStyle;
        private GUIStyle? _btnStyle;
        private GUIStyle? _btnPrimaryStyle;
        private GUIStyle? _pillStyle;
        private GUIStyle? _searchFieldStyle;
        private GUIStyle? _footerStyle;

        public void Open()
        {
            IsOpen = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void Close(bool restoreCursorLock = true)
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (restoreCursorLock)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        public void Toggle()
        {
            if (IsOpen) Close(restoreCursorLock: true);
            else Open();
        }

        public void SelectCategory(F2TestCategoryId category)
        {
            SelectedCategory = category;
            _rightScroll = Vector2.zero;
        }

        public void DrawOnGui(
            int screenW,
            int screenH,
            bool isCreativeMode,
            bool isPhysicsFrozen,
            float timeScaleMultiplier,
            string lastFeedbackText)
        {
            if (!IsOpen) return;
            EnsureStyles();

            Color prevColor = GUI.color;
            Color prevBg = GUI.backgroundColor;
            Color prevContent = GUI.contentColor;

            GUI.color = new Color(0.02f, 0.03f, 0.05f, 0.62f);
            GUI.DrawTexture(new Rect(0f, 0f, screenW, screenH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float winW = Mathf.Clamp(screenW * 0.80f, 760f, 1140f);
            float winH = Mathf.Clamp(screenH * 0.82f, 520f, 740f);
            float winX = Mathf.Round((screenW - winW) * 0.5f);
            float winY = Mathf.Round((screenH - winH) * 0.5f);
            Rect winRect = new Rect(winX, winY, winW, winH);

            DrawSolidBorder(winRect, new Color(0.28f, 0.62f, 0.84f, 0.88f), 2f);
            GUI.DrawTexture(winRect, _bgTex!);

            // Header
            const float headerH = 60f;
            GUI.color = new Color(0.08f, 0.11f, 0.16f, 0.98f);
            GUI.DrawTexture(new Rect(winX, winY, winW, headerH), Texture2D.whiteTexture);
            GUI.color = new Color(0.25f, 0.55f, 0.78f, 0.45f);
            GUI.DrawTexture(new Rect(winX, winY + headerH - 1f, winW, 1f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(winX + 18f, winY + 8f, 470f, 26f), "🧪 [F2] STRATOCRAFT GENEL TEST MENÜSÜ", _titleStyle!);
            GUI.Label(new Rect(winX + 18f, winY + 34f, 420f, 18f), "Tüm mekanik, istasyon ve yapı ekolleri için tek merkezli test paneli", _subStyle!);

            // Status pills
            float pillRight = winX + winW - 118f;
            string timeLbl = $"⏱ {timeScaleMultiplier:0.#}×";
            DrawPill(new Rect(pillRight - 72f, winY + 10f, 68f, 20f), timeLbl, new Color(0.20f, 0.34f, 0.50f, 0.92f));
            DrawPill(
                new Rect(pillRight - 178f, winY + 10f, 100f, 20f),
                isPhysicsFrozen ? "❄ FİZİK DONUK" : "🌍 FİZİK AKTİF",
                isPhysicsFrozen ? new Color(0.20f, 0.44f, 0.68f, 0.92f) : new Color(0.18f, 0.42f, 0.28f, 0.92f));
            DrawPill(
                new Rect(pillRight - 294f, winY + 10f, 110f, 20f),
                isCreativeMode ? "★ [F4] YARATICI" : "⚔ SURVIVAL",
                isCreativeMode ? new Color(0.62f, 0.46f, 0.14f, 0.94f) : new Color(0.32f, 0.26f, 0.22f, 0.92f));

            // Search box
            GUI.Label(new Rect(winX + 432f, winY + 34f, 48f, 19f), "🔍 Ara:", _subStyle!);
            _searchQuery = GUI.TextField(new Rect(winX + 478f, winY + 33f, Mathf.Max(140f, winW - 604f), 21f), _searchQuery, 48, _searchFieldStyle!);
            if (!string.IsNullOrEmpty(_searchQuery) && GUI.Button(new Rect(winX + winW - 122f, winY + 33f, 24f, 21f), "×", _btnStyle!))
            {
                _searchQuery = string.Empty;
                _rightScroll = Vector2.zero;
            }

            // Close button
            if (GUI.Button(new Rect(winX + winW - 104f, winY + 12f, 90f, 34f), "✕ [F2/ESC]", _btnStyle!))
            {
                Close(restoreCursorLock: true);
                GUI.color = prevColor;
                GUI.backgroundColor = prevBg;
                GUI.contentColor = prevContent;
                return;
            }

            // Body dimensions
            const float footerH = 38f;
            const float sidebarW = 266f;
            float bodyY = winY + headerH + 8f;
            float bodyH = winH - headerH - footerH - 16f;

            // Left sidebar: Categories
            ReadOnlySpan<F2TestCategoryInfo> cats = F2GeneralTestMenuCatalog.Categories;
            float catY = bodyY + 4f;
            const float catH = 64f;
            const float catGap = 6f;
            for (int i = 0; i < cats.Length; i++)
            {
                ref readonly F2TestCategoryInfo c = ref cats[i];
                bool isSel = string.IsNullOrWhiteSpace(_searchQuery) && SelectedCategory == c.Id;
                Rect r = new Rect(winX + 12f, catY + i * (catH + catGap), sidebarW - 16f, catH);
                int count = F2GeneralTestMenuCatalog.CountScenariosInCategory(c.Id);
                string btnText = $"{c.Label}  ({count})\n<size=10><color=#A9BDD0>{c.Subtitle}</color></size>";
                if (GUI.Button(r, btnText, isSel ? _catActiveBtnStyle! : _catBtnStyle!))
                {
                    _searchQuery = string.Empty;
                    SelectCategory(c.Id);
                }
            }

            // Vertical divider
            GUI.color = new Color(0.28f, 0.44f, 0.58f, 0.45f);
            GUI.DrawTexture(new Rect(winX + sidebarW + 4f, bodyY, 1f, bodyH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Right content pane
            Rect paneRect = new Rect(winX + sidebarW + 14f, bodyY, winW - sidebarW - 26f, bodyH);
            bool hasSearch = !string.IsNullOrWhiteSpace(_searchQuery);
            if (!hasSearch && SelectedCategory == F2TestCategoryId.BuildingSchools)
            {
                DrawBuildingSchoolsPane(paneRect);
            }
            else
            {
                int matchCount = hasSearch
                    ? F2GeneralTestMenuCatalog.CopySearchMatches(_searchQuery, _resultScratch)
                    : F2GeneralTestMenuCatalog.CopyScenariosForCategory(SelectedCategory, _resultScratch);
                DrawScenarioListPane(paneRect, hasSearch, matchCount);
            }

            // Footer live feedback bar
            Rect footerRect = new Rect(winX, winY + winH - footerH, winW, footerH);
            GUI.color = new Color(0.06f, 0.08f, 0.12f, 0.98f);
            GUI.DrawTexture(footerRect, Texture2D.whiteTexture);
            GUI.color = new Color(0.25f, 0.55f, 0.78f, 0.35f);
            GUI.DrawTexture(new Rect(winX, footerRect.y, winW, 1f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            string footMsg = string.IsNullOrWhiteSpace(lastFeedbackText)
                ? "İpucu: Yeni bir özellik eklendiğinde Kural 7 gereği otomatik olarak bu menüde ilgili kategoriye eklenir."
                : lastFeedbackText;
            GUI.Label(new Rect(footerRect.x + 14f, footerRect.y + 6f, footerRect.width - 28f, footerRect.height - 10f), footMsg, _footerStyle!);

            GUI.color = prevColor;
            GUI.backgroundColor = prevBg;
            GUI.contentColor = prevContent;
        }

        private void DrawBuildingSchoolsPane(Rect pane)
        {
            const float tabH = 38f;
            const float gap = 6f;
            float tabW = (pane.width - gap * (s_BuildingSchoolNames.Length - 1)) / s_BuildingSchoolNames.Length;
            for (int i = 0; i < s_BuildingSchoolNames.Length; i++)
            {
                Rect tr = new Rect(pane.x + i * (tabW + gap), pane.y + 2f, tabW, tabH);
                bool active = SelectedBuildingSchoolIndex == i;
                if (GUI.Button(tr, s_BuildingSchoolNames[i], active ? _catActiveBtnStyle! : _btnStyle!))
                {
                    SelectedBuildingSchoolIndex = i;
                    _rightScroll = Vector2.zero;
                }
            }

            string selSchoolName = s_BuildingSchoolNames[Mathf.Clamp(SelectedBuildingSchoolIndex, 0, s_BuildingSchoolNames.Length - 1)];
            string selSchoolDesc = s_BuildingSchoolDescs[Mathf.Clamp(SelectedBuildingSchoolIndex, 0, s_BuildingSchoolDescs.Length - 1)];
            GUI.Label(
                new Rect(pane.x + 4f, pane.y + tabH + 6f, pane.width - 8f, 18f),
                $"{selSchoolName} — {selSchoolDesc}",
                _subStyle!);

            float bannerY = pane.y + tabH + 26f;
            float bannerH = 38f;
            Rect bannerRect = new Rect(pane.x + 2f, bannerY, pane.width - 4f, bannerH);
            if (GUI.Button(bannerRect, $"🤖 CANLI İNŞA ET (0→10 Parça Parça) — {selSchoolName}", _btnPrimaryStyle!))
            {
                int school = SelectedBuildingSchoolIndex;
                Close(restoreCursorLock: true);
                OnStartLiveBuildDemoAction?.Invoke(school);
                return;
            }

            float listY = bannerY + bannerH + 10f;
            Rect viewOuter = new Rect(pane.x, listY, pane.width, Mathf.Max(100f, pane.height - (listY - pane.y)));
            const float rowH = 54f;
            const float rowGap = 6f;
            Rect viewInner = new Rect(0f, 0f, Mathf.Max(200f, viewOuter.width - 18f), 10 * (rowH + rowGap) + 4f);

            _rightScroll = GUI.BeginScrollView(viewOuter, _rightScroll, viewInner);
            for (int stage = 1; stage <= 10; stage++)
            {
                Rect row = new Rect(0f, (stage - 1) * (rowH + rowGap), viewInner.width, rowH);
                GUI.DrawTexture(row, _cardTex!);
                DrawSolidBorder(row, new Color(0.28f, 0.42f, 0.56f, 0.50f), 1f);

                DrawPill(new Rect(row.x + 8f, row.y + 14f, 64f, 24f), $"Aşama {stage}", new Color(0.22f, 0.38f, 0.56f, 0.94f));

                string summary = GetBuildingStageSummaryFunc != null
                    ? GetBuildingStageSummaryFunc(SelectedBuildingSchoolIndex, stage)
                    : $"Yapı aşaması {stage}/10";
                int nl = summary.IndexOf('\n');
                string title = nl >= 0 ? summary.Substring(0, nl) : summary;
                string sub = nl >= 0 ? summary.Substring(nl + 1) : "Hayalet önizleme veya doğrudan kurulum";

                float textX = row.x + 82f;
                float btnAreaW = stage == 10 ? 316f : 218f;
                float textW = Mathf.Max(100f, row.width - 90f - btnAreaW);
                GUI.Label(new Rect(textX, row.y + 6f, textW, 20f), title, _cardTitleStyle!);
                GUI.Label(new Rect(textX, row.y + 27f, textW, 22f), sub, _cardBodyStyle!);

                float btnX = row.x + row.width - btnAreaW;
                if (stage == 10)
                {
                    if (GUI.Button(new Rect(btnX, row.y + 11f, 96f, 32f), "🤖 Canlı 0→10", _btnPrimaryStyle!))
                    {
                        int school = SelectedBuildingSchoolIndex;
                        Close(restoreCursorLock: true);
                        OnStartLiveBuildDemoAction?.Invoke(school);
                        GUI.EndScrollView();
                        return;
                    }
                    btnX += 102f;
                }
                if (GUI.Button(new Rect(btnX, row.y + 11f, 96f, 32f), "👁️ Önizle", _btnStyle!))
                {
                    int school = SelectedBuildingSchoolIndex;
                    int st = stage;
                    Close(restoreCursorLock: true);
                    OnRunBuildingStageAction?.Invoke(school, st, false);
                    GUI.EndScrollView();
                    return;
                }
                if (GUI.Button(new Rect(btnX + 102f, row.y + 11f, 104f, 32f), "⚡ Direkt Kur", _btnPrimaryStyle!))
                {
                    int school = SelectedBuildingSchoolIndex;
                    int st = stage;
                    Close(restoreCursorLock: true);
                    OnRunBuildingStageAction?.Invoke(school, st, true);
                    GUI.EndScrollView();
                    return;
                }
            }
            GUI.EndScrollView();
        }

        private void DrawScenarioListPane(Rect pane, bool hasSearch, int count)
        {
            string headerText = hasSearch
                ? $"🔍 Arama Sonuçları: \"{ _searchQuery }\" ({count} senaryo)"
                : $"{F2GeneralTestMenuCatalog.Categories[(int)SelectedCategory].Label} — {count} hızlı test";
            GUI.Label(new Rect(pane.x + 4f, pane.y + 4f, pane.width - 8f, 22f), headerText, _cardTitleStyle!);

            Rect viewOuter = new Rect(pane.x, pane.y + 30f, pane.width, Mathf.Max(100f, pane.height - 32f));
            if (count == 0)
            {
                GUI.Label(new Rect(pane.x + 12f, pane.y + 48f, pane.width - 24f, 32f), "Eşleşen test senaryosu bulunamadı.", _cardBodyStyle!);
                return;
            }

            const float cardH = 82f;
            const float gap = 8f;
            Rect viewInner = new Rect(0f, 0f, Mathf.Max(200f, viewOuter.width - 18f), count * (cardH + gap) + 4f);
            _rightScroll = GUI.BeginScrollView(viewOuter, _rightScroll, viewInner);
            for (int i = 0; i < count; i++)
            {
                F2TestScenarioEntry entry = _resultScratch[i];
                Rect card = new Rect(0f, i * (cardH + gap), viewInner.width, cardH);
                GUI.DrawTexture(card, _cardTex!);
                DrawSolidBorder(card, new Color(0.28f, 0.44f, 0.58f, 0.52f), 1f);

                Rect badgeRect = new Rect(card.x + 10f, card.y + 10f, 54f, 22f);
                GUI.DrawTexture(badgeRect, _badgeTex!);
                GUI.Label(badgeRect, entry.Badge, _badgeStyle!);

                float runBtnW = 132f;
                float textX = card.x + 72f;
                float textW = Mathf.Max(140f, card.width - 82f - runBtnW - 14f);
                GUI.Label(new Rect(textX, card.y + 8f, textW, 22f), entry.Title, _cardTitleStyle!);
                GUI.Label(new Rect(textX, card.y + 30f, textW, 20f), entry.Subtitle, _cardBodyStyle!);
                GUI.Label(new Rect(card.x + 10f, card.y + 52f, card.width - runBtnW - 30f, 26f), $"💡 {entry.HowToTestHint}", _hintStyle!);

                Rect runRect = new Rect(card.x + card.width - runBtnW - 10f, card.y + 22f, runBtnW, 38f);
                string btnLbl = entry.ClosesMenuOnRun ? "▶ Kur / Test Et" : "⚡ Uygula";
                if (GUI.Button(runRect, btnLbl, _btnPrimaryStyle!))
                {
                    if (entry.ClosesMenuOnRun)
                    {
                        Close(restoreCursorLock: true);
                    }
                    OnRunTestScenarioAction?.Invoke(entry.Id);
                    GUI.EndScrollView();
                    return;
                }
            }
            GUI.EndScrollView();
        }

        private void DrawPill(Rect rect, string text, Color fill)
        {
            Color prev = GUI.color;
            GUI.color = fill;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(rect, text, _pillStyle!);
            GUI.color = prev;
        }

        private static void DrawSolidBorder(Rect rect, Color col, float t)
        {
            Color prev = GUI.color;
            GUI.color = col;
            GUI.DrawTexture(new Rect(rect.x - t, rect.y - t, rect.width + t * 2f, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x - t, rect.y + rect.height, rect.width + t * 2f, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x - t, rect.y, t, rect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x + rect.width, rect.y, t, rect.height), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        private static Texture2D MakeTex(Color c)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            Color[] pixels = { c, c, c, c };
            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private void EnsureStyles()
        {
            if (_bgTex != null && _titleStyle != null && _catActiveBtnStyle != null && _btnPrimaryStyle != null && _cardTex != null)
            {
                return;
            }
            _bgTex = MakeTex(new Color(0.06f, 0.09f, 0.13f, 0.96f));
            _cardTex = MakeTex(new Color(0.10f, 0.14f, 0.20f, 0.95f));
            _cardActiveTex = MakeTex(new Color(0.14f, 0.28f, 0.42f, 0.98f));
            _btnTex = MakeTex(new Color(0.15f, 0.22f, 0.30f, 0.96f));
            _btnPrimaryTex = MakeTex(new Color(0.14f, 0.46f, 0.36f, 0.98f));
            _badgeTex = MakeTex(new Color(0.24f, 0.42f, 0.62f, 0.96f));

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 17,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.95f, 0.97f, 1.0f, 1f) }
            };
            _subStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                normal = { textColor = new Color(0.70f, 0.80f, 0.90f, 1f) }
            };
            _catBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                richText = true,
                wordWrap = true,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 8, 6, 6),
                normal = { background = _cardTex, textColor = new Color(0.86f, 0.91f, 0.96f, 1f) },
                hover = { background = _btnTex, textColor = Color.white },
                active = { background = _cardActiveTex, textColor = Color.white }
            };
            _catActiveBtnStyle = new GUIStyle(_catBtnStyle)
            {
                normal = { background = _cardActiveTex, textColor = new Color(1.0f, 0.92f, 0.62f, 1f) },
                hover = { background = _cardActiveTex, textColor = Color.white }
            };
            _cardTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.96f, 0.98f, 1.0f, 1f) }
            };
            _cardBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true,
                normal = { textColor = new Color(0.78f, 0.86f, 0.93f, 1f) }
            };
            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                wordWrap = true,
                normal = { textColor = new Color(0.94f, 0.85f, 0.56f, 1f) }
            };
            _badgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = _btnTex, textColor = new Color(0.92f, 0.96f, 1.0f, 1f) },
                hover = { background = _cardActiveTex, textColor = Color.white },
                active = { background = _cardActiveTex, textColor = Color.white }
            };
            _btnPrimaryStyle = new GUIStyle(_btnStyle)
            {
                normal = { background = _btnPrimaryTex, textColor = Color.white },
                hover = { background = MakeTex(new Color(0.18f, 0.58f, 0.44f, 1f)), textColor = Color.white }
            };
            _pillStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            _searchFieldStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                normal = { background = _cardTex, textColor = Color.white },
                focused = { background = _cardActiveTex, textColor = Color.white }
            };
            _footerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.84f, 0.92f, 0.98f, 1f) }
            };
        }
    }
}
#endif
