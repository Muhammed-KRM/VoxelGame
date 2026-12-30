#nullable enable
using System;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// 5N1K Evrensel Sembol Etkilesim Dili kategorileri (bit0..bit5 -> UserSettingsConfig).
    /// </summary>
    public enum InteractionPromptCategory : byte
    {
        GroundItem = 0,     // 1. Yerdeki Esyalar & Malzemeler
        Station = 1,        // 2. Istasyonlar (Firin, Kalip, Raf, Tezgah)
        Structure = 2,      // 3. Yapilar, Bloklar & Kapilar
        Terrain = 3,        // 4. Arazi, Agac & Maden
        VehicleMachine = 4, // 5. Araclar & Makineler (El Arabasi, Vinc, Ekskavator)
        BlockedReason = 5   // 6. Kilit / Hata Nedenleri (Dur/Engel)
    }

    /// <summary>
    /// Prosedurel 256x16 RGBA32 piksel ikon atlasindaki 16 slot (0 tofu garantili, color emoji YOK).
    /// </summary>
    public enum InteractionActionGlyph : byte
    {
        PickupHand = 0,
        PickupBag = 1,
        PlaceDown = 2,
        IgniteFire = 3,
        MoldBrick = 4,
        DismantleRecycle = 5,
        CycleMode = 6,
        DoorOpen = 7,
        DriveWheel = 8,
        BreakHammer = 9,
        BlockedStop = 10,
        HoldClock = 11,
        WaterDrop = 12,
        KeyCap = 13
    }

    public readonly struct InteractionPromptBadge
    {
        public readonly InteractionPromptCategory Category;
        public readonly InteractionActionGlyph Glyph;
        public readonly string KeyBadge;      // "[E]", "[Shift+E]", "[E 2.5s]", "[K]", "[R]", "[Q]", "[X]", "[G]", "[LMB]", "[RMB]"
        public readonly string ShortLabel;    // Kisa etiket (color emoji YOK, max ~18 karakter)
        public readonly byte PriorityRank;    // 1=Kilit/Hata, 2=Birincil, 3=Ikincil, 4=Sok/Birak
        public readonly bool IsBlocked;
        public readonly bool IsHoldAction;

        public InteractionPromptBadge(
            InteractionPromptCategory category,
            InteractionActionGlyph glyph,
            string keyBadge,
            string shortLabel,
            byte priorityRank,
            bool isBlocked = false,
            bool isHoldAction = false)
        {
            Category = category;
            Glyph = glyph;
            KeyBadge = keyBadge ?? string.Empty;
            ShortLabel = shortLabel ?? string.Empty;
            PriorityRank = priorityRank == 0 ? (byte)2 : priorityRank;
            IsBlocked = isBlocked;
            IsHoldAction = isHoldAction;
        }
    }

    /// <summary>
    /// 0-GC Evrensel Sembol Tabanli Etkilesim Rozeti Tamponu &amp; 256x16 Piksel Ikon Atlasi Cizicisi.
    /// - 1280x720 guvenli yerlesim: maxRowWidth = 560 px, satir basina max 4 rozet, max 2 satir (8 rozet).
    /// - Aktif Hold cubugu (HoldProgress01 > 0.01f) varken tum rozetler gizlenir, yalnizca dolum cubugu cizilir.
    /// - Saf C# filtre/oncelik mantigi (.NET 10 testleri icin Unity bagimsiz).
    /// </summary>
    public sealed class WorldInteractionPromptBuilder
    {
        public const int MaxBadges = 8;
        public const int MaxBadgesPerRow = 4;
        public const float MaxRowWidthPx = 560f;
        public const float BadgeHeightPx = 24f;
        public const float BadgeGapPx = 6f;
        public const int AtlasSlots = 16;
        public const int AtlasIconSize = 16;

        private readonly InteractionPromptBadge[] _badges = new InteractionPromptBadge[MaxBadges];
        private readonly InteractionPromptBadge[] _visibleScratch = new InteractionPromptBadge[MaxBadges];
        private int _count;
        private int _visibleCount;
        private string _headerTitle = string.Empty;
        private float _activeHoldProgress01 = -1f;
        private string _activeHoldLabel = string.Empty;
        private InteractionActionGlyph _activeHoldGlyph = InteractionActionGlyph.HoldClock;

        public int TotalSubmittedCount => _count;
        public int VisibleCount => _visibleCount;
        public string HeaderTitle => _headerTitle;
        public float ActiveHoldProgress01 => _activeHoldProgress01;
        public string ActiveHoldLabel => _activeHoldLabel;

        public InteractionPromptBadge GetVisibleBadge(int index) => _visibleScratch[index];

        public void BeginFrame()
        {
            _count = 0;
            _visibleCount = 0;
            _headerTitle = string.Empty;
            _activeHoldProgress01 = -1f;
            _activeHoldLabel = string.Empty;
            _activeHoldGlyph = InteractionActionGlyph.HoldClock;
        }

        public void SetHeaderTitle(string title)
        {
            _headerTitle = title ?? string.Empty;
        }

        public void SetActiveHold(float progress01, string label, InteractionActionGlyph glyph = InteractionActionGlyph.MoldBrick)
        {
            if (progress01 > 0.01f)
            {
                _activeHoldProgress01 = progress01 > 1f ? 1f : progress01;
                _activeHoldLabel = label ?? string.Empty;
                _activeHoldGlyph = glyph;
            }
        }

        public bool Submit(in InteractionPromptBadge badge)
        {
            if (_count >= MaxBadges) return false;
            _badges[_count++] = badge;
            return true;
        }

        public void SubmitSimple(
            InteractionPromptCategory category,
            InteractionActionGlyph glyph,
            string keyBadge,
            string shortLabel,
            byte priorityRank = 2,
            bool isBlocked = false,
            bool isHoldAction = false)
        {
            if (_count >= MaxBadges) return;
            _badges[_count++] = new InteractionPromptBadge(category, glyph, keyBadge, shortLabel, priorityRank, isBlocked, isHoldAction);
        }

        /// <summary>
        /// Mod + 6 kategori bitmaskesi + oncelik sirasi (1:Kilit -> 2:Birincil -> 3:Ikincil -> 4:Sok/Birak)
        /// ile 0-GC filtreleme ve siralama yapar.
        /// </summary>
        public int ResolveVisibleBadges(byte promptMode, byte categoryMask, bool isF3Open)
        {
            _visibleCount = 0;

            // Mode 2 = Off -> rozet yok (sadece aktif hold cubugu cizilebilir)
            if (promptMode == 2) return 0;
            // Mode 1 = OnlyWhenF3Open
            if (promptMode == 1 && !isF3Open) return 0;
            // Aktif basili tutma cubugu varken rozetleri gizle
            if (_activeHoldProgress01 > 0.01f) return 0;

            bool allowBlocked = (categoryMask & (1 << (int)InteractionPromptCategory.BlockedReason)) != 0;
            for (int i = 0; i < _count; i++)
            {
                ref readonly InteractionPromptBadge b = ref _badges[i];
                bool catEnabled = (categoryMask & (1 << (int)b.Category)) != 0;
                if (!catEnabled) continue;
                if (b.IsBlocked && !allowBlocked) continue;
                _visibleScratch[_visibleCount++] = b;
            }

            // 0-GC insertion sort (max 8 eleman) -> PriorityRank artan
            for (int i = 1; i < _visibleCount; i++)
            {
                InteractionPromptBadge key = _visibleScratch[i];
                int j = i - 1;
                while (j >= 0 && _visibleScratch[j].PriorityRank > key.PriorityRank)
                {
                    _visibleScratch[j + 1] = _visibleScratch[j];
                    j--;
                }
                _visibleScratch[j + 1] = key;
            }

            return _visibleCount;
        }

        /// <summary>
        /// Mevcut eski duz metin prompt'larini kademeli gecis sirasinda otomatik rozetlere cevirir (color emoji olmadan).
        /// </summary>
        public static InteractionPromptCategory GuessCategoryFromText(string text)
        {
            if (string.IsNullOrEmpty(text)) return InteractionPromptCategory.Structure;
            if (text.IndexOf("Al:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Yerdeki", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Tuğla (", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Tugla (", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Kil", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("Kalıp", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("Ocak", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return InteractionPromptCategory.GroundItem;
            }
            if (text.IndexOf("El Arabas", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Vinç", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Ekskavat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Araba", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Makine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Pompa", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return InteractionPromptCategory.VehicleMachine;
            }
            if (text.IndexOf("Kalıp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Ocak", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("ClampKiln", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Fırın", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Raf", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Tezg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Örs", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Kamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Çukur", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Kazan", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return InteractionPromptCategory.Station;
            }
            if (text.IndexOf("Ağaç", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Maden", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Toprak", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Kaya", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return InteractionPromptCategory.Terrain;
            }
            return InteractionPromptCategory.Structure;
        }

        public static string StripEmojiAndTrim(string raw, int maxLen)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            Span<char> buf = stackalloc char[Math.Min(raw.Length, 96)];
            int outLen = 0;
            bool lastWasSpace = true;
            for (int i = 0; i < raw.Length && outLen < buf.Length; i++)
            {
                char ch = raw[i];
                if (char.IsSurrogate(ch))
                {
                    if (char.IsHighSurrogate(ch) && i + 1 < raw.Length && char.IsLowSurrogate(raw[i + 1])) i++;
                    continue;
                }
                // BMP dingbat/emoji araliklari -> LegacyRuntime.ttf tofu verir
                if (ch == '\uFE0F' || ch == '\u200D' ||
                    (ch >= '\u2600' && ch <= '\u27BF') ||
                    (ch >= '\u2300' && ch <= '\u23FF') ||
                    (ch >= '\u2B00' && ch <= '\u2BFF'))
                {
                    continue;
                }
                if (char.IsWhiteSpace(ch))
                {
                    if (lastWasSpace) continue;
                    buf[outLen++] = ' ';
                    lastWasSpace = true;
                }
                else
                {
                    buf[outLen++] = ch;
                    lastWasSpace = false;
                }
            }
            while (outLen > 0 && buf[outLen - 1] == ' ') outLen--;
            if (outLen <= 0) return string.Empty;
            if (outLen > maxLen && maxLen > 3)
            {
                outLen = maxLen;
            }
            return new string(buf.Slice(0, outLen));
        }

        public static void ComputeRowLayout(int badgeCount, out int row0Count, out int row1Count)
        {
            int clamped = Math.Clamp(badgeCount, 0, MaxBadges);
            row0Count = Math.Min(clamped, MaxBadgesPerRow);
            row1Count = Math.Max(0, clamped - row0Count);
        }

#if UNITY_5_3_OR_NEWER
        private static Texture2D? _iconAtlasTex;
        private static GUIStyle? _headerStyle;
        private static GUIStyle? _keyStyle;
        private static GUIStyle? _labelStyle;
        private static readonly GUIContent _measureContent = new GUIContent();
        private static readonly float[] _rowWidthScratch = new float[MaxBadges];

        public static Texture2D GetOrCreateIconAtlasTexture()
        {
            if (_iconAtlasTex != null) return _iconAtlasTex;

            const int w = AtlasSlots * AtlasIconSize; // 256
            const int h = AtlasIconSize;              // 16
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false)
            {
                name = "Stratocraft_PromptIconAtlas_256x16",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color32 clear = new Color32(0, 0, 0, 0);
            var pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

            Color32 outline = new Color32(14, 19, 26, 255);
            Color32 white = new Color32(242, 245, 250, 255);
            Color32 gold = new Color32(245, 198, 72, 255);
            Color32 orange = new Color32(236, 128, 38, 255);
            Color32 brick = new Color32(204, 108, 70, 255);
            Color32 green = new Color32(104, 214, 126, 255);
            Color32 cyan = new Color32(96, 198, 244, 255);
            Color32 red = new Color32(232, 78, 78, 255);
            Color32 steel = new Color32(190, 200, 214, 255);

            void Put(int slot, int x, int y, Color32 c)
            {
                if (x < 0 || x >= 16 || y < 0 || y >= 16) return;
                // Unity Texture2D y=0 altta
                int py = 15 - y;
                pixels[py * w + slot * 16 + x] = c;
            }
            void RectFill(int slot, int x0, int y0, int x1, int y1, Color32 c)
            {
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        Put(slot, x, y, c);
            }

            // 0: PickupHand (avuc + 4 parmak)
            RectFill(0, 4, 7, 11, 13, gold);
            RectFill(0, 4, 3, 5, 7, gold);
            RectFill(0, 6, 2, 7, 7, gold);
            RectFill(0, 8, 2, 9, 7, gold);
            RectFill(0, 10, 3, 11, 7, gold);
            RectFill(0, 2, 7, 3, 11, gold);

            // 1: PickupBag (canta)
            RectFill(1, 3, 5, 12, 13, gold);
            RectFill(1, 5, 2, 10, 4, outline);
            RectFill(1, 6, 3, 9, 4, white);
            RectFill(1, 3, 8, 12, 8, outline);
            RectFill(1, 7, 7, 8, 9, white);

            // 2: PlaceDown (asagi ok + taban)
            RectFill(2, 6, 2, 9, 8, green);
            RectFill(2, 4, 7, 11, 8, green);
            RectFill(2, 5, 9, 10, 9, green);
            RectFill(2, 6, 10, 9, 10, green);
            RectFill(2, 7, 11, 8, 11, green);
            RectFill(2, 2, 12, 13, 14, white);

            // 3: IgniteFire (alev)
            RectFill(3, 4, 8, 11, 13, orange);
            RectFill(3, 5, 5, 10, 11, orange);
            RectFill(3, 7, 2, 8, 6, orange);
            RectFill(3, 6, 8, 9, 13, gold);
            RectFill(3, 7, 6, 8, 10, gold);

            // 4: MoldBrick (tugla + harc cizgisi)
            RectFill(4, 2, 4, 13, 12, brick);
            RectFill(4, 2, 8, 13, 8, white);
            RectFill(4, 7, 4, 7, 8, white);
            RectFill(4, 4, 8, 4, 12, white);
            RectFill(4, 10, 8, 10, 12, white);

            // 5: DismantleRecycle (iki ok cemberi)
            RectFill(5, 4, 3, 11, 4, green);
            RectFill(5, 10, 2, 12, 5, green);
            RectFill(5, 11, 5, 12, 11, green);
            RectFill(5, 4, 11, 11, 12, green);
            RectFill(5, 3, 10, 5, 13, green);
            RectFill(5, 3, 4, 4, 10, green);

            // 6: CycleMode (donus oku)
            RectFill(6, 4, 3, 11, 4, cyan);
            RectFill(6, 11, 4, 12, 11, cyan);
            RectFill(6, 4, 11, 10, 12, cyan);
            RectFill(6, 3, 5, 4, 11, cyan);
            RectFill(6, 9, 1, 12, 4, cyan);
            RectFill(6, 10, 5, 13, 5, cyan);

            // 7: DoorOpen (kapi cercevesi + kol)
            RectFill(7, 3, 1, 12, 14, gold);
            RectFill(7, 5, 3, 10, 14, outline);
            RectFill(7, 5, 3, 9, 14, brick);
            RectFill(7, 8, 8, 9, 9, white);

            // 8: DriveWheel (tekerlek)
            RectFill(8, 4, 2, 11, 13, steel);
            RectFill(8, 2, 4, 13, 11, steel);
            RectFill(8, 5, 5, 10, 10, outline);
            RectFill(8, 7, 7, 8, 8, gold);
            RectFill(8, 7, 2, 8, 13, steel);
            RectFill(8, 2, 7, 13, 8, steel);

            // 9: BreakHammer (balyoz)
            RectFill(9, 3, 2, 12, 6, steel);
            RectFill(9, 4, 3, 11, 5, white);
            RectFill(9, 7, 6, 8, 14, gold);

            // 10: BlockedStop (sekizgen dur + X)
            RectFill(10, 4, 2, 11, 13, red);
            RectFill(10, 2, 4, 13, 11, red);
            for (int d = 5; d <= 10; d++)
            {
                Put(10, d, d, white);
                Put(10, 15 - d, d, white);
                Put(10, d, d - 1, white);
                Put(10, 15 - d, d - 1, white);
            }

            // 11: HoldClock (zaman saati)
            RectFill(11, 4, 2, 11, 13, gold);
            RectFill(11, 2, 4, 13, 11, gold);
            RectFill(11, 4, 4, 11, 11, outline);
            RectFill(11, 7, 4, 8, 8, white);
            RectFill(11, 7, 7, 11, 8, white);

            // 12: WaterDrop (su damlasi)
            RectFill(12, 7, 2, 8, 4, cyan);
            RectFill(12, 6, 4, 9, 6, cyan);
            RectFill(12, 4, 6, 11, 11, cyan);
            RectFill(12, 5, 11, 10, 13, cyan);
            Put(12, 6, 7, white);
            Put(12, 6, 8, white);

            // 13: KeyCap (klavye tusu)
            RectFill(13, 2, 3, 13, 12, gold);
            RectFill(13, 4, 5, 11, 10, outline);
            RectFill(13, 6, 6, 9, 9, white);

            // 1px koyu kontur gecisi (okunabilirlik)
            var outPixels = (Color32[])pixels.Clone();
            for (int s = 0; s < AtlasSlots; s++)
            {
                for (int y = 0; y < 16; y++)
                {
                    for (int x = 0; x < 16; x++)
                    {
                        int idx = (15 - y) * w + s * 16 + x;
                        if (pixels[idx].a > 0) continue;
                        bool touch = false;
                        for (int dy = -1; dy <= 1 && !touch; dy++)
                        {
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = x + dx, ny = y + dy;
                                if (nx < 0 || nx >= 16 || ny < 0 || ny >= 16) continue;
                                if (pixels[(15 - ny) * w + s * 16 + nx].a > 0) { touch = true; break; }
                            }
                        }
                        if (touch) outPixels[idx] = outline;
                    }
                }
            }

            tex.SetPixels32(outPixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _iconAtlasTex = tex;
            return tex;
        }

        public static void DrawGlyph(Rect rect, InteractionActionGlyph glyph, Color tint)
        {
            Texture2D atlas = GetOrCreateIconAtlasTexture();
            int slot = Math.Clamp((int)glyph, 0, AtlasSlots - 1);
            float u0 = slot / (float)AtlasSlots;
            float uW = 1f / AtlasSlots;
            Color prev = GUI.color;
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(rect, atlas, new Rect(u0, 0f, uW, 1f), alphaBlend: true);
            GUI.color = prev;
        }

        public void DrawOnGui(float cx, float cy, byte promptMode, byte categoryMask, bool isF3Open, bool colorblindActive)
        {
            // Aktif basili tutma cubugu -> tum modlarda rozetleri gizle ve yalnizca dolum cubugunu goster
            if (_activeHoldProgress01 > 0.01f)
            {
                EnsureStyles();
                const float barW = 210f;
                const float barH = 12f;
                float barX = cx - barW * 0.5f;
                float barY = cy + 28f;
                Color prev = GUI.color;
                if (!string.IsNullOrEmpty(_activeHoldLabel))
                {
                    GUI.color = new Color(0.06f, 0.08f, 0.11f, 0.88f);
                    GUI.DrawTexture(new Rect(barX - 18f, barY - 22f, barW + 36f, 20f), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    DrawGlyph(new Rect(barX - 14f, barY - 20f, 16f, 16f), _activeHoldGlyph, Color.white);
                    GUI.Label(new Rect(barX + 6f, barY - 22f, barW + 8f, 20f), _activeHoldLabel, _headerStyle!);
                }
                GUI.color = new Color(0.06f, 0.08f, 0.11f, 0.90f);
                GUI.DrawTexture(new Rect(barX - 2f, barY - 2f, barW + 4f, barH + 4f), Texture2D.whiteTexture);
                GUI.color = new Color(0.95f, 0.74f, 0.20f, 0.98f);
                GUI.DrawTexture(new Rect(barX, barY, barW * Mathf.Clamp01(_activeHoldProgress01), barH), Texture2D.whiteTexture);
                GUI.color = prev;
                return;
            }

            int count = ResolveVisibleBadges(promptMode, categoryMask, isF3Open);
            if (count == 0) return;

            EnsureStyles();
            Color blockedAccent = colorblindActive
                ? new Color(0.902f, 0.624f, 0.0f, 1f)  // #E69F00
                : new Color(0.88f, 0.29f, 0.29f, 1f);
            Color normalAccent = new Color(0.95f, 0.76f, 0.26f, 1f);
            Color holdAccent = new Color(0.38f, 0.78f, 0.96f, 1f);

            float yCursor = cy + 26f;
            if (!string.IsNullOrEmpty(_headerTitle))
            {
                _measureContent.text = _headerTitle;
                float hw = Mathf.Clamp(_headerStyle!.CalcSize(_measureContent).x + 20f, 120f, MaxRowWidthPx);
                Color prevH = GUI.color;
                GUI.color = new Color(0.055f, 0.075f, 0.105f, 0.84f);
                GUI.DrawTexture(new Rect(cx - hw * 0.5f, yCursor, hw, 20f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(cx - hw * 0.5f + 6f, yCursor, hw - 12f, 20f), _headerTitle, _headerStyle);
                GUI.color = prevH;
                yCursor += 23f;
            }

            ComputeRowLayout(count, out int row0Count, out int row1Count);
            DrawRow(cx, yCursor, 0, row0Count, blockedAccent, normalAccent, holdAccent);
            if (row1Count > 0)
            {
                DrawRow(cx, yCursor + BadgeHeightPx + BadgeGapPx, row0Count, row1Count, blockedAccent, normalAccent, holdAccent);
            }
        }

        private void DrawRow(
            float cx,
            float y,
            int startIdx,
            int rowCount,
            Color blockedAccent,
            Color normalAccent,
            Color holdAccent)
        {
            float totalW = 0f;
            for (int i = 0; i < rowCount; i++)
            {
                ref readonly InteractionPromptBadge b = ref _visibleScratch[startIdx + i];
                _measureContent.text = b.KeyBadge;
                float keyW = Mathf.Max(26f, _keyStyle!.CalcSize(_measureContent).x + 10f);
                _measureContent.text = b.ShortLabel;
                float lblW = string.IsNullOrEmpty(b.ShortLabel) ? 0f : Mathf.Min(92f, _labelStyle!.CalcSize(_measureContent).x + 6f);
                float bw = Mathf.Clamp(4f + keyW + 20f + lblW + 6f, 68f, 152f);
                _rowWidthScratch[i] = bw;
                totalW += bw + (i > 0 ? BadgeGapPx : 0f);
            }

            if (totalW > MaxRowWidthPx && rowCount > 0)
            {
                float scale = (MaxRowWidthPx - BadgeGapPx * (rowCount - 1)) / MathF.Max(1f, totalW - BadgeGapPx * (rowCount - 1));
                totalW = MaxRowWidthPx;
                for (int i = 0; i < rowCount; i++) _rowWidthScratch[i] *= scale;
            }

            float x = cx - totalW * 0.5f;
            Color prev = GUI.color;
            for (int i = 0; i < rowCount; i++)
            {
                ref readonly InteractionPromptBadge b = ref _visibleScratch[startIdx + i];
                float bw = _rowWidthScratch[i];
                Color accent = b.IsBlocked ? blockedAccent : (b.IsHoldAction ? holdAccent : normalAccent);

                // Koyu yari-saydam kapsul
                GUI.color = new Color(0.055f, 0.075f, 0.105f, 0.88f);
                GUI.DrawTexture(new Rect(x, y, bw, BadgeHeightPx), Texture2D.whiteTexture);
                // Sol durum seridi (3 px)
                GUI.color = accent;
                GUI.DrawTexture(new Rect(x, y, 3f, BadgeHeightPx), Texture2D.whiteTexture);

                // Tus kutusu
                _measureContent.text = b.KeyBadge;
                float keyW = Mathf.Clamp(_keyStyle!.CalcSize(_measureContent).x + 8f, 24f, bw * 0.48f);
                GUI.color = new Color(0.14f, 0.18f, 0.24f, 0.96f);
                GUI.DrawTexture(new Rect(x + 5f, y + 3f, keyW, BadgeHeightPx - 6f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(x + 5f, y + 2f, keyW, BadgeHeightPx - 4f), b.KeyBadge, _keyStyle);

                // 16x16 0-Tofu ikon
                float iconX = x + 5f + keyW + 3f;
                DrawGlyph(new Rect(iconX, y + 4f, 16f, 16f), b.Glyph, b.IsBlocked ? blockedAccent : Color.white);

                // Kisa etiket
                float textX = iconX + 19f;
                float textW = MathF.Max(0f, x + bw - textX - 4f);
                if (textW > 8f && !string.IsNullOrEmpty(b.ShortLabel))
                {
                    GUI.color = b.IsBlocked ? new Color(1.0f, 0.82f, 0.78f, 1f) : new Color(0.95f, 0.95f, 0.90f, 1f);
                    GUI.Label(new Rect(textX, y + 1f, textW, BadgeHeightPx - 2f), b.ShortLabel, _labelStyle!);
                }

                x += bw + BadgeGapPx;
            }
            GUI.color = prev;
        }

        private static void EnsureStyles()
        {
            if (_headerStyle == null || _headerStyle.fontSize != 12)
            {
                _headerStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.96f, 0.88f, 0.56f, 0.98f) }
                };
            }
            if (_keyStyle == null || _keyStyle.fontSize != 11)
            {
                _keyStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(1.0f, 0.92f, 0.58f, 1f) }
                };
            }
            if (_labelStyle == null || _labelStyle.fontSize != 11)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    clipping = TextClipping.Clip,
                    normal = { textColor = Color.white }
                };
            }
        }
#endif
    }
}
