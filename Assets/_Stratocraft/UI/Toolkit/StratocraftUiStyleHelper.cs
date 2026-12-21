#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stratocraft.UI.Toolkit
{
    /// <summary>
    /// Programatik UI Toolkit bilesen fabrikasi.
    /// Inspector'a bagli USS asseti olmasa dahi tutarli koyu-slate / kehribar / zumrut estetik ve
    /// +0.0 MB ekstra Texture2D VRAM ile 1280x720..4K/21:9 duyarli yerlesim saglar.
    /// </summary>
    public static class StratocraftUiStyleHelper
    {
        public static readonly Color BgGlass = new Color(0.051f, 0.075f, 0.102f, 0.84f);
        public static readonly Color BgPanel = new Color(0.071f, 0.102f, 0.137f, 0.92f);
        public static readonly Color BgCard = new Color(0.098f, 0.141f, 0.188f, 0.90f);
        public static readonly Color BgInput = new Color(0.039f, 0.059f, 0.082f, 0.94f);
        public static readonly Color BorderSubtle = new Color(0.58f, 0.69f, 0.79f, 0.24f);
        public static readonly Color AccentAmber = new Color(0.878f, 0.624f, 0.243f, 1.0f);
        public static readonly Color AccentEmerald = new Color(0.180f, 0.722f, 0.447f, 1.0f);
        public static readonly Color AccentCrimson = new Color(0.878f, 0.322f, 0.322f, 1.0f);
        public static readonly Color TextPrimary = new Color(0.941f, 0.957f, 0.973f, 1.0f);
        public static readonly Color TextSecondary = new Color(0.663f, 0.729f, 0.796f, 1.0f);

        public static VisualElement CreateScreenContainer(bool dimmedBackdrop)
        {
            var el = new VisualElement();
            el.AddToClassList("sc-screen");
            el.style.position = Position.Absolute;
            el.style.left = 0;
            el.style.top = 0;
            el.style.right = 0;
            el.style.bottom = 0;
            el.style.paddingLeft = 28;
            el.style.paddingRight = 28;
            el.style.paddingTop = 22;
            el.style.paddingBottom = 22;
            el.style.flexDirection = FlexDirection.Column;
            el.style.justifyContent = Justify.SpaceBetween;
            if (dimmedBackdrop)
            {
                el.AddToClassList("sc-screen-dimmed");
                el.style.backgroundColor = new Color(0.031f, 0.047f, 0.071f, 0.64f);
            }

            return el;
        }

        public static VisualElement CreatePanel(float padding = 16f)
        {
            var panel = new VisualElement();
            panel.AddToClassList("sc-panel");
            panel.style.backgroundColor = BgPanel;
            panel.style.borderTopWidth = 1;
            panel.style.borderBottomWidth = 1;
            panel.style.borderLeftWidth = 1;
            panel.style.borderRightWidth = 1;
            panel.style.borderTopColor = BorderSubtle;
            panel.style.borderBottomColor = BorderSubtle;
            panel.style.borderLeftColor = BorderSubtle;
            panel.style.borderRightColor = BorderSubtle;
            panel.style.borderTopLeftRadius = 10;
            panel.style.borderTopRightRadius = 10;
            panel.style.borderBottomLeftRadius = 10;
            panel.style.borderBottomRightRadius = 10;
            panel.style.paddingLeft = padding;
            panel.style.paddingRight = padding;
            panel.style.paddingTop = padding;
            panel.style.paddingBottom = padding;
            return panel;
        }

        public static VisualElement CreateHeaderBar(string title, string subtitle, Action onBackClicked, string backLabel = "← Geri")
        {
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.justifyContent = Justify.SpaceBetween;
            bar.style.marginBottom = 14;

            var left = new VisualElement();
            var lblTitle = new Label(title);
            lblTitle.AddToClassList("sc-section-title");
            lblTitle.style.fontSize = 22;
            lblTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            lblTitle.style.color = TextPrimary;

            var lblSub = new Label(subtitle);
            lblSub.style.fontSize = 12;
            lblSub.style.color = AccentAmber;

            left.Add(lblTitle);
            if (!string.IsNullOrEmpty(subtitle))
            {
                left.Add(lblSub);
            }

            Button btnBack = CreateButton(backLabel, onBackClicked, styleVariant: "default", centered: true);
            btnBack.style.minWidth = 110;
            btnBack.style.marginBottom = 0;

            bar.Add(left);
            bar.Add(btnBack);
            return bar;
        }

        public static Button CreateButton(string text, Action onClick, string styleVariant = "default", bool centered = false)
        {
            var btn = new Button(onClick) { text = text, focusable = true };
            btn.AddToClassList("sc-btn");
            btn.style.height = 38;
            btn.style.paddingLeft = 14;
            btn.style.paddingRight = 14;
            btn.style.marginBottom = 8;
            btn.style.borderTopWidth = 1;
            btn.style.borderBottomWidth = 1;
            btn.style.borderLeftWidth = 1;
            btn.style.borderRightWidth = 1;
            btn.style.borderTopLeftRadius = 7;
            btn.style.borderTopRightRadius = 7;
            btn.style.borderBottomLeftRadius = 7;
            btn.style.borderBottomRightRadius = 7;
            btn.style.fontSize = 14;
            btn.style.unityFontStyleAndWeight = FontStyle.Bold;
            btn.style.unityTextAlign = centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;

            ApplyButtonVariant(btn, styleVariant);
            return btn;
        }

        public static void ApplyButtonVariant(Button btn, string variant)
        {
            switch (variant)
            {
                case "primary":
                    btn.AddToClassList("sc-btn-primary");
                    btn.style.backgroundColor = new Color(0.180f, 0.722f, 0.447f, 0.26f);
                    btn.style.borderTopColor = AccentEmerald;
                    btn.style.borderBottomColor = AccentEmerald;
                    btn.style.borderLeftColor = AccentEmerald;
                    btn.style.borderRightColor = AccentEmerald;
                    btn.style.color = new Color(0.91f, 1f, 0.95f, 1f);
                    break;
                case "amber":
                    btn.AddToClassList("sc-btn-amber");
                    btn.style.backgroundColor = new Color(0.878f, 0.624f, 0.243f, 0.24f);
                    btn.style.borderTopColor = AccentAmber;
                    btn.style.borderBottomColor = AccentAmber;
                    btn.style.borderLeftColor = AccentAmber;
                    btn.style.borderRightColor = AccentAmber;
                    btn.style.color = new Color(1f, 0.96f, 0.89f, 1f);
                    break;
                case "danger":
                    btn.AddToClassList("sc-btn-danger");
                    btn.style.backgroundColor = new Color(0.878f, 0.322f, 0.322f, 0.22f);
                    btn.style.borderTopColor = AccentCrimson;
                    btn.style.borderBottomColor = AccentCrimson;
                    btn.style.borderLeftColor = AccentCrimson;
                    btn.style.borderRightColor = AccentCrimson;
                    btn.style.color = new Color(1f, 0.92f, 0.92f, 1f);
                    break;
                default:
                    btn.style.backgroundColor = BgCard;
                    btn.style.borderTopColor = BorderSubtle;
                    btn.style.borderBottomColor = BorderSubtle;
                    btn.style.borderLeftColor = BorderSubtle;
                    btn.style.borderRightColor = BorderSubtle;
                    btn.style.color = TextPrimary;
                    break;
            }
        }

        public static Button CreateTabButton(string text, bool active, Action onClick)
        {
            var btn = new Button(onClick) { text = text, focusable = true };
            btn.AddToClassList("sc-tab-btn");
            if (active)
            {
                btn.AddToClassList("sc-tab-btn-active");
            }

            btn.style.height = 34;
            btn.style.paddingLeft = 12;
            btn.style.paddingRight = 12;
            btn.style.marginRight = 6;
            btn.style.marginBottom = 6;
            btn.style.borderTopWidth = 1;
            btn.style.borderBottomWidth = 1;
            btn.style.borderLeftWidth = 1;
            btn.style.borderRightWidth = 1;
            btn.style.borderTopLeftRadius = 6;
            btn.style.borderTopRightRadius = 6;
            btn.style.borderBottomLeftRadius = 6;
            btn.style.borderBottomRightRadius = 6;
            btn.style.fontSize = 13;
            btn.style.unityTextAlign = TextAnchor.MiddleCenter;
            btn.style.backgroundColor = active ? new Color(0.878f, 0.624f, 0.243f, 0.30f) : new Color(0.063f, 0.094f, 0.129f, 0.88f);
            Color border = active ? AccentAmber : BorderSubtle;
            btn.style.borderTopColor = border;
            btn.style.borderBottomColor = border;
            btn.style.borderLeftColor = border;
            btn.style.borderRightColor = border;
            btn.style.color = active ? Color.white : TextSecondary;
            btn.style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
            return btn;
        }

        public static Label CreateBadge(string text, Color borderColor)
        {
            var badge = new Label(text);
            badge.AddToClassList("sc-badge");
            badge.style.paddingLeft = 8;
            badge.style.paddingRight = 8;
            badge.style.paddingTop = 2;
            badge.style.paddingBottom = 2;
            badge.style.borderTopWidth = 1;
            badge.style.borderBottomWidth = 1;
            badge.style.borderLeftWidth = 1;
            badge.style.borderRightWidth = 1;
            badge.style.borderTopColor = borderColor;
            badge.style.borderBottomColor = borderColor;
            badge.style.borderLeftColor = borderColor;
            badge.style.borderRightColor = borderColor;
            badge.style.borderTopLeftRadius = 5;
            badge.style.borderTopRightRadius = 5;
            badge.style.borderBottomLeftRadius = 5;
            badge.style.borderBottomRightRadius = 5;
            badge.style.backgroundColor = new Color(borderColor.r, borderColor.g, borderColor.b, 0.20f);
            badge.style.color = TextPrimary;
            badge.style.fontSize = 11;
            badge.style.unityFontStyleAndWeight = FontStyle.Bold;
            return badge;
        }

        public static VisualElement CreateArkFloatSliderRow(
            string label,
            string tooltip,
            float value,
            float min,
            float max,
            string unitSuffix,
            Action<float> onValueChanged,
            bool isLocked = false)
        {
            var row = new VisualElement { tooltip = tooltip };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.marginBottom = 8;
            row.style.paddingTop = 4;
            row.style.paddingBottom = 4;

            var lbl = new Label(isLocked ? "🔒 " + label : label);
            lbl.style.width = Length.Percent(38);
            lbl.style.color = isLocked ? TextSecondary : TextPrimary;
            lbl.style.fontSize = 13;

            var slider = new Slider(min, max) { value = Mathf.Clamp(value, min, max), focusable = !isLocked };
            slider.style.flexGrow = 1;
            slider.style.marginLeft = 8;
            slider.style.marginRight = 10;
            slider.SetEnabled(!isLocked);

            var numField = new FloatField { value = value, focusable = !isLocked };
            numField.style.width = 74;
            numField.SetEnabled(!isLocked);

            var valueBadge = new Label(FormatValue(value, unitSuffix));
            valueBadge.style.width = 68;
            valueBadge.style.unityTextAlign = TextAnchor.MiddleRight;
            valueBadge.style.color = AccentAmber;
            valueBadge.style.fontSize = 12;

            bool syncing = false;
            slider.RegisterValueChangedCallback(evt =>
            {
                if (syncing) return;
                syncing = true;
                float rounded = Mathf.Round(evt.newValue * 100f) / 100f;
                numField.SetValueWithoutNotify(rounded);
                valueBadge.text = FormatValue(rounded, unitSuffix);
                onValueChanged(rounded);
                syncing = false;
            });

            numField.RegisterValueChangedCallback(evt =>
            {
                if (syncing) return;
                syncing = true;
                float clamped = Mathf.Clamp(evt.newValue, min, max);
                slider.SetValueWithoutNotify(clamped);
                numField.SetValueWithoutNotify(clamped);
                valueBadge.text = FormatValue(clamped, unitSuffix);
                onValueChanged(clamped);
                syncing = false;
            });

            row.Add(lbl);
            row.Add(slider);
            row.Add(numField);
            row.Add(valueBadge);
            return row;
        }

        public static VisualElement CreateArkIntSliderRow(
            string label,
            string tooltip,
            int value,
            int min,
            int max,
            string unitSuffix,
            Action<int> onValueChanged,
            bool isLocked = false)
        {
            var row = new VisualElement { tooltip = tooltip };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.marginBottom = 8;
            row.style.paddingTop = 4;
            row.style.paddingBottom = 4;

            var lbl = new Label(isLocked ? "🔒 " + label : label);
            lbl.style.width = Length.Percent(38);
            lbl.style.color = isLocked ? TextSecondary : TextPrimary;
            lbl.style.fontSize = 13;

            var slider = new SliderInt(min, max) { value = Mathf.Clamp(value, min, max), focusable = !isLocked };
            slider.style.flexGrow = 1;
            slider.style.marginLeft = 8;
            slider.style.marginRight = 10;
            slider.SetEnabled(!isLocked);

            var numField = new IntegerField { value = value, focusable = !isLocked };
            numField.style.width = 74;
            numField.SetEnabled(!isLocked);

            var valueBadge = new Label(value.ToString(CultureInfo.InvariantCulture) + unitSuffix);
            valueBadge.style.width = 68;
            valueBadge.style.unityTextAlign = TextAnchor.MiddleRight;
            valueBadge.style.color = AccentAmber;
            valueBadge.style.fontSize = 12;

            bool syncing = false;
            slider.RegisterValueChangedCallback(evt =>
            {
                if (syncing) return;
                syncing = true;
                numField.SetValueWithoutNotify(evt.newValue);
                valueBadge.text = evt.newValue.ToString(CultureInfo.InvariantCulture) + unitSuffix;
                onValueChanged(evt.newValue);
                syncing = false;
            });

            numField.RegisterValueChangedCallback(evt =>
            {
                if (syncing) return;
                syncing = true;
                int clamped = Mathf.Clamp(evt.newValue, min, max);
                slider.SetValueWithoutNotify(clamped);
                numField.SetValueWithoutNotify(clamped);
                valueBadge.text = clamped.ToString(CultureInfo.InvariantCulture) + unitSuffix;
                onValueChanged(clamped);
                syncing = false;
            });

            row.Add(lbl);
            row.Add(slider);
            row.Add(numField);
            row.Add(valueBadge);
            return row;
        }

        public static VisualElement CreateToggleRow(string label, string tooltip, bool value, Action<bool> onChanged, bool isLocked = false)
        {
            var row = new VisualElement { tooltip = tooltip };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.marginBottom = 8;

            var lbl = new Label(isLocked ? "🔒 " + label : label);
            lbl.style.color = isLocked ? TextSecondary : TextPrimary;
            lbl.style.fontSize = 13;

            var toggle = new Toggle { value = value, focusable = !isLocked };
            toggle.SetEnabled(!isLocked);
            toggle.RegisterValueChangedCallback(evt => onChanged(evt.newValue));

            row.Add(lbl);
            row.Add(toggle);
            return row;
        }

        public static VisualElement CreateChoiceRow(string label, string tooltip, List<string> choices, int selectedIndex, Action<int> onIndexChanged, bool isLocked = false)
        {
            var row = new VisualElement { tooltip = tooltip };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.marginBottom = 8;

            var lbl = new Label(isLocked ? "🔒 " + label : label);
            lbl.style.width = Length.Percent(42);
            lbl.style.color = isLocked ? TextSecondary : TextPrimary;
            lbl.style.fontSize = 13;

            int safeIdx = Mathf.Clamp(selectedIndex, 0, Math.Max(0, choices.Count - 1));
            var dd = new DropdownField(choices, safeIdx) { focusable = !isLocked };
            dd.style.flexGrow = 1;
            dd.SetEnabled(!isLocked);
            dd.RegisterValueChangedCallback(_ => onIndexChanged(dd.index));

            row.Add(lbl);
            row.Add(dd);
            return row;
        }

        private static string FormatValue(float v, string unitSuffix)
        {
            return v.ToString("0.00", CultureInfo.InvariantCulture) + unitSuffix;
        }
    }
}
#endif
