#nullable enable
using System;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Stratocraft.UI.Search
{
    /// <summary>
    /// [B] Tarif Kitabi ve [Tab] Yaratici Katalog tarafindan paylasilan 0-GC IMGUI arama cubugu.
    /// Sonuc sayaci dizgisi yalnizca matchedCount veya totalCount degistiginde guncellenir (idle 0 B/kare).
    /// </summary>
    public sealed class CatalogSearchBarDrawer
    {
        private int _cachedMatchedCount = -1;
        private int _cachedTotalCount = -1;
        private string _cachedCountText = "0/0";

        public string GetOrFormatCountText(int matchedCount, int totalCount)
        {
            int safeMatched = matchedCount < 0 ? 0 : matchedCount;
            int safeTotal = totalCount < 0 ? 0 : totalCount;
            if (_cachedMatchedCount != safeMatched || _cachedTotalCount != safeTotal)
            {
                _cachedMatchedCount = safeMatched;
                _cachedTotalCount = safeTotal;
                _cachedCountText = string.Concat(safeMatched.ToString(), "/", safeTotal.ToString());
            }
            return _cachedCountText;
        }

#if UNITY_5_3_OR_NEWER
        private static readonly GUIContent s_LabelContent = new("Ara:");
        private static readonly GUIContent s_ClearContent = new("[X]");
        private static readonly GUIContent s_PlaceholderContent = new("Esya veya tarif ara (TR/EN)...");

        private readonly GUIContent _countGuiContent = new("0/0");
        private GUIStyle? _labelStyle;
        private GUIStyle? _fieldStyle;
        private GUIStyle? _placeholderStyle;
        private GUIStyle? _clearButtonStyle;
        private GUIStyle? _countStyle;

        public readonly struct ThemeColors
        {
            public readonly Color FrameFill;
            public readonly Color FrameBorder;
            public readonly Color TextColor;
            public readonly Color PlaceholderColor;
            public readonly Color ButtonFill;
            public readonly Color ButtonBorder;
            public readonly Color CountTextColor;

            public ThemeColors(
                Color frameFill,
                Color frameBorder,
                Color textColor,
                Color placeholderColor,
                Color buttonFill,
                Color buttonBorder,
                Color countTextColor)
            {
                FrameFill = frameFill;
                FrameBorder = frameBorder;
                TextColor = textColor;
                PlaceholderColor = placeholderColor;
                ButtonFill = buttonFill;
                ButtonBorder = buttonBorder;
                CountTextColor = countTextColor;
            }

            public static readonly ThemeColors Parchment = new(
                frameFill: new Color(0xFA / 255f, 0xF2 / 255f, 0xDF / 255f, 1f),
                frameBorder: new Color(0xC9 / 255f, 0xB5 / 255f, 0x90 / 255f, 1f),
                textColor: new Color(0x18 / 255f, 0x10 / 255f, 0x09 / 255f, 1f),
                placeholderColor: new Color(0x6E / 255f, 0x55 / 255f, 0x36 / 255f, 0.85f),
                buttonFill: new Color(0xE6 / 255f, 0xD4 / 255f, 0xB3 / 255f, 1f),
                buttonBorder: new Color(0x7D / 255f, 0x5E / 255f, 0x3B / 255f, 1f),
                countTextColor: new Color(0x3B / 255f, 0x28 / 255f, 0x18 / 255f, 1f));

            public static readonly ThemeColors DarkCatalog = new(
                frameFill: new Color(0.11f, 0.14f, 0.19f, 0.96f),
                frameBorder: new Color(0.32f, 0.42f, 0.56f, 0.95f),
                textColor: new Color(0.95f, 0.97f, 1.0f, 1f),
                placeholderColor: new Color(0.62f, 0.70f, 0.82f, 0.80f),
                buttonFill: new Color(0.24f, 0.29f, 0.38f, 1f),
                buttonBorder: new Color(0.45f, 0.56f, 0.72f, 1f),
                countTextColor: new Color(0.95f, 0.85f, 0.45f, 1f));
        }

        private Color _appliedTextColor = Color.clear;
        private Color _appliedPlaceholderColor = Color.clear;
        private Color _appliedCountColor = Color.clear;

        public bool Draw(
            Rect rowRect,
            string controlName,
            ref string query,
            int matchedCount,
            int totalCount,
            in ThemeColors theme,
            out bool isFocused,
            Func<Rect, GUIContent, GUIStyle, bool>? customButtonDrawer = null)
        {
            EnsureStyles(in theme);

            DrawFramedRect(rowRect, theme.FrameFill, theme.FrameBorder, 1f);

            float labelW = 36f;
            float clearW = 30f;
            float countW = 58f;
            float pad = 4f;

            Rect labelRect = new Rect(rowRect.x + 6f, rowRect.y + 2f, labelW, rowRect.height - 4f);
            GUI.Label(labelRect, s_LabelContent, _labelStyle!);

            float inputX = labelRect.xMax + 2f;
            float rightAreaW = clearW + countW + pad * 3f;
            float inputW = Mathf.Max(60f, rowRect.width - (inputX - rowRect.x) - rightAreaW);
            Rect inputRect = new Rect(inputX, rowRect.y + 2f, inputW, rowRect.height - 4f);

            GUI.SetNextControlName(controlName);
            string current = query ?? string.Empty;
            string nextQuery = GUI.TextField(inputRect, current, CatalogSearchFilter.MaxQueryChars, _fieldStyle!);
            bool changed = !string.Equals(nextQuery, current, StringComparison.Ordinal);
            if (changed)
            {
                query = nextQuery;
            }

            isFocused = string.Equals(GUI.GetNameOfFocusedControl(), controlName, StringComparison.Ordinal);
            if (string.IsNullOrEmpty(query) && !isFocused)
            {
                GUI.Label(new Rect(inputRect.x + 4f, inputRect.y, inputRect.width - 6f, inputRect.height),
                    s_PlaceholderContent, _placeholderStyle!);
            }

            string countStr = GetOrFormatCountText(matchedCount, totalCount);
            if (!string.Equals(_countGuiContent.text, countStr, StringComparison.Ordinal))
            {
                _countGuiContent.text = countStr;
            }
            Rect countRect = new Rect(inputRect.xMax + pad, rowRect.y + 2f, countW, rowRect.height - 4f);
            GUI.Label(countRect, _countGuiContent, _countStyle!);

            Rect clearRect = new Rect(rowRect.xMax - clearW - 3f, rowRect.y + 2f, clearW, rowRect.height - 4f);
            DrawFramedRect(clearRect, theme.ButtonFill, theme.ButtonBorder, 1f);
            GUI.Label(clearRect, s_ClearContent, _clearButtonStyle!);

            bool clearClicked = customButtonDrawer != null
                ? customButtonDrawer(clearRect, GUIContent.none, GUIStyle.none)
                : GUI.Button(clearRect, GUIContent.none, GUIStyle.none);

            if (clearClicked && !string.IsNullOrEmpty(query))
            {
                query = string.Empty;
                changed = true;
            }

            return changed;
        }

        private void EnsureStyles(in ThemeColors theme)
        {
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                    wordWrap = false
                };
            }

            if (_fieldStyle == null)
            {
                _fieldStyle = new GUIStyle(GUI.skin.textField)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Normal,
                    alignment = TextAnchor.MiddleLeft
                };
            }

            if (_placeholderStyle == null)
            {
                _placeholderStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Italic,
                    alignment = TextAnchor.MiddleLeft,
                    clipping = TextClipping.Clip
                };
            }

            if (_clearButtonStyle == null)
            {
                _clearButtonStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false
                };
            }

            if (_countStyle == null)
            {
                _countStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleRight,
                    wordWrap = false
                };
            }

            if (_appliedTextColor != theme.TextColor)
            {
                _appliedTextColor = theme.TextColor;
                _labelStyle.normal.textColor = theme.TextColor;
                _fieldStyle.normal.textColor = theme.TextColor;
                _fieldStyle.focused.textColor = theme.TextColor;
                _clearButtonStyle.normal.textColor = theme.TextColor;
            }

            if (_appliedPlaceholderColor != theme.PlaceholderColor)
            {
                _appliedPlaceholderColor = theme.PlaceholderColor;
                _placeholderStyle.normal.textColor = theme.PlaceholderColor;
            }

            if (_appliedCountColor != theme.CountTextColor)
            {
                _appliedCountColor = theme.CountTextColor;
                _countStyle.normal.textColor = theme.CountTextColor;
            }
        }

        private static void DrawFramedRect(Rect r, Color fillCol, Color borderCol, float borderPx)
        {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, borderCol, 0f, 0f);
            GUI.DrawTexture(
                new Rect(
                    r.x + borderPx,
                    r.y + borderPx,
                    Mathf.Max(0f, r.width - borderPx * 2f),
                    Mathf.Max(0f, r.height - borderPx * 2f)),
                Texture2D.whiteTexture,
                ScaleMode.StretchToFill,
                true,
                0f,
                fillCol,
                0f,
                0f);
        }
#endif
    }
}
