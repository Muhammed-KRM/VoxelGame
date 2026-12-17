using System;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
using Input = Stratocraft.Character.StratocraftDualInput;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// Evrensel ARK tarzi radyal cark icin saf (0-GC) aci &amp; dilim cozucu.
    /// GUI koordinatlarinda (Y asagi) Saat 12 (-90 deg) Dilim 0'dir ve saat yonunde ilerler.
    /// </summary>
    public static class RadialWheelMath
    {
        public static int ResolveSliceIndex(float dx, float dy, int sliceCount, float deadzonePx = 36f)
        {
            if (sliceCount <= 0) return -1;
            float distSq = dx * dx + dy * dy;
            if (distSq < deadzonePx * deadzonePx) return -1;

            float twoPi = MathF.PI * 2f;
            float angle = MathF.Atan2(dy, dx) + MathF.PI * 0.5f;
            if (angle < 0f) angle += twoPi;
            float sector = twoPi / sliceCount;
            float shifted = (angle + sector * 0.5f) % twoPi;
            int idx = (int)MathF.Floor(shifted / sector);
            if (idx < 0) idx = 0;
            if (idx >= sliceCount) idx %= sliceCount;
            return idx;
        }
    }
}

#if UNITY_5_3_OR_NEWER

namespace Stratocraft.Character
{
    public enum RadialWheelContextId : byte
    {
        None = 0,
        AxeCarpentry = 1,
        PlankOrThatchSurface = 2,
        RealLogPlacement = 3,
        BlueprintPlanner = 4,
        SawhorseRecipes = 5,
        ArchitecturalStationRecipes = 6,
        MindBuild9Ekol = 7,
        MatterCrystal = 8,
        SoilPlacement = 9,
        SwordStances = 10,
        StoneKnapping = 11,
        CreativeDebug = 12,
        HouseStagingF2 = 13
    }

    public struct RadialSliceSpec
    {
        public int ActionId;
        public string Label;
        public string SubLabel;
        public Color AccentColor;
        public bool IsActiveCurrent;
        public bool IsLocked;
        public bool OpensSubWheel;
    }

    /// <summary>
    /// Tum "tikla-tikla gec" sistemlerini tek cati altinda toplayan, 0 MB VRAM ve 0 B/kare GC'li
    /// ARK/Rust tarzi dairesel pasta-dilimli radyal cark denetleyicisi (DOK4 Faz R1).
    /// </summary>
    public sealed class UnifiedRadialWheelController
    {
        public const int MaxSlicesPerRing = 12;

        private readonly RadialSliceSpec[] _mainSlices = new RadialSliceSpec[MaxSlicesPerRing];
        private readonly RadialSliceSpec[] _subSlices = new RadialSliceSpec[MaxSlicesPerRing];
        private int _mainCount;
        private int _subCount;

        private bool _isOpen;
        private bool _isInSubWheel;
        private bool _trackingHoldKey;
        private bool _openedAsTapToggle;
        private bool _holdOnlyCancelInCenter;
        private KeyCode _activeHoldKey = KeyCode.None;
        private float _pressStartTime;
        private int _hoveredIndex = -1;
        private int _lastOpenedSubActionId = -1;
        private string _centerTitle = "SEÇİM ÇARKI";
        private string _subTitle = string.Empty;

        private Material? _glMat;
        private GUIStyle? _titleStyle;
        private GUIStyle? _subDescStyle;
        private GUIStyle? _sliceLabelStyle;
        private GUIStyle? _sliceLabelActiveStyle;
        private GUIStyle? _sliceLabelLockedStyle;

        public RadialWheelContextId ActiveContext { get; private set; }
        public bool IsOpen => _isOpen;
        public bool IsInSubWheel => _isOpen && _isInSubWheel;
        public int SuppressMouseActionUntilFrame { get; private set; } = -1;
        public int LastClosedFrame { get; private set; } = -1;
        public bool IsBlockingWorldInput => _isOpen || Time.frameCount <= SuppressMouseActionUntilFrame;

        public Action<RadialWheelContextId, int, int>? OnSubWheelRequested;
        public Action<RadialWheelContextId, int, bool>? OnSliceSelected;

        public int MainSliceCount => _mainCount;
        public int SubSliceCount => _subCount;

        public void BeginMainWheel(RadialWheelContextId ctx, string centerTitle)
        {
            ActiveContext = ctx;
            _centerTitle = centerTitle ?? "SEÇİM ÇARKI";
            _mainCount = 0;
            _subCount = 0;
            _isInSubWheel = false;
            _hoveredIndex = -1;
            _lastOpenedSubActionId = -1;
        }

        public void AddMainSlice(
            int actionId,
            string label,
            string subLabel,
            Color accentColor,
            bool isActiveCurrent = false,
            bool isLocked = false,
            bool opensSubWheel = false)
        {
            if (_mainCount >= MaxSlicesPerRing) return;
            _mainSlices[_mainCount++] = new RadialSliceSpec
            {
                ActionId = actionId,
                Label = label,
                SubLabel = subLabel,
                AccentColor = accentColor,
                IsActiveCurrent = isActiveCurrent,
                IsLocked = isLocked,
                OpensSubWheel = opensSubWheel
            };
        }

        public void BeginSubWheel(string subTitle)
        {
            _subTitle = subTitle ?? "ALT SEÇİM";
            _subCount = 0;
            _isInSubWheel = true;
            _hoveredIndex = -1;
        }

        public void AddSubSlice(
            int actionId,
            string label,
            string subLabel,
            Color accentColor,
            bool isActiveCurrent = false,
            bool isLocked = false)
        {
            if (_subCount >= MaxSlicesPerRing) return;
            _subSlices[_subCount++] = new RadialSliceSpec
            {
                ActionId = actionId,
                Label = label,
                SubLabel = subLabel,
                AccentColor = accentColor,
                IsActiveCurrent = isActiveCurrent,
                IsLocked = isLocked,
                OpensSubWheel = false
            };
        }

        public void OpenImmediateAsToggle(KeyCode toggleKey = KeyCode.None)
        {
            if (_mainCount <= 0) return;
            _isOpen = true;
            _isInSubWheel = false;
            _trackingHoldKey = false;
            _openedAsTapToggle = true;
            _activeHoldKey = toggleKey;
            _hoveredIndex = -1;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void StartKeyHoldOrToggle(
            KeyCode key,
            RadialWheelContextId ctx,
            string centerTitle,
            Action<UnifiedRadialWheelController> populateMain,
            bool holdOnlyImmediate = false)
        {
            BeginMainWheel(ctx, centerTitle);
            populateMain(this);
            if (_mainCount <= 0)
            {
                ActiveContext = RadialWheelContextId.None;
                return;
            }

            _activeHoldKey = key;
            _trackingHoldKey = true;
            _openedAsTapToggle = false;
            _holdOnlyCancelInCenter = holdOnlyImmediate;
            _pressStartTime = Time.unscaledTime;
            _hoveredIndex = -1;
            if (holdOnlyImmediate)
            {
                _isOpen = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        /// <summary>Her karede cark acilma/secim/kapatma girdisini yonetir; cark aciksa true doner.</summary>
        public bool StepInput(bool suppressCameraReturn = true)
        {
            if (_isOpen)
            {
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;

                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    Close(restoreCursorLock: true);
                    return true;
                }

                if (Input.GetMouseButtonDown(1))
                {
                    if (_isInSubWheel)
                    {
                        _isInSubWheel = false;
                        _hoveredIndex = -1;
                        return true;
                    }
                    Close(restoreCursorLock: true);
                    return true;
                }

                UpdateHoverIndex();

                if (Input.GetMouseButtonDown(0))
                {
                    TryCommitHoveredSlice(fromMouseClick: true);
                    return true;
                }

                if (_openedAsTapToggle && _activeHoldKey != KeyCode.None && Input.GetKeyDown(_activeHoldKey))
                {
                    Close(restoreCursorLock: true);
                    return true;
                }

                if (_trackingHoldKey && _activeHoldKey != KeyCode.None && (Input.GetKeyUp(_activeHoldKey) || !Input.GetKey(_activeHoldKey)))
                {
                    _trackingHoldKey = false;
                    if (_holdOnlyCancelInCenter)
                    {
                        if (_hoveredIndex < 0)
                        {
                            Close(restoreCursorLock: true);
                        }
                        else
                        {
                            TryCommitHoveredSlice(fromMouseClick: false);
                        }
                        return true;
                    }
                    if (Time.unscaledTime - _pressStartTime < 0.14f)
                    {
                        // Kisa tiklama: tikla-gec spam YAPMA; carki acik tut ki oyuncu fareyle tiklayip secsin!
                        _openedAsTapToggle = true;
                        return true;
                    }

                    // Basili tut -> birak secimi!
                    TryCommitHoveredSlice(fromMouseClick: false);
                    return true;
                }

                return suppressCameraReturn;
            }

            if (_trackingHoldKey && _activeHoldKey != KeyCode.None)
            {
                if (Input.GetKey(_activeHoldKey))
                {
                    if (Time.unscaledTime - _pressStartTime >= 0.12f)
                    {
                        _isOpen = true;
                        _openedAsTapToggle = false;
                        _hoveredIndex = -1;
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                        return true;
                    }
                    return false;
                }

                // < 0.12s kisa bas-cek -> tikla-tikla gec yerine carki acik tut!
                _trackingHoldKey = false;
                _isOpen = true;
                _openedAsTapToggle = true;
                _hoveredIndex = -1;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return true;
            }

            return false;
        }

        private void TryCommitHoveredSlice(bool fromMouseClick)
        {
            RadialSliceSpec[] arr = _isInSubWheel ? _subSlices : _mainSlices;
            int cnt = _isInSubWheel ? _subCount : _mainCount;
            if (_hoveredIndex < 0 || _hoveredIndex >= cnt)
            {
                if (!fromMouseClick || !_isInSubWheel)
                {
                    Close(restoreCursorLock: true);
                }
                return;
            }

            RadialSliceSpec chosen = arr[_hoveredIndex];
            if (chosen.IsLocked)
            {
                Close(restoreCursorLock: true);
                return;
            }

            if (!_isInSubWheel && chosen.OpensSubWheel)
            {
                _lastOpenedSubActionId = chosen.ActionId;
                BeginSubWheel(chosen.Label);
                OnSubWheelRequested?.Invoke(ActiveContext, chosen.ActionId, 0);
                if (_subCount > 0)
                {
                    _openedAsTapToggle = true;
                    _trackingHoldKey = false;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    SuppressMouseActionUntilFrame = Time.frameCount + 2;
                    return;
                }
                _isInSubWheel = false;
            }

            OnSliceSelected?.Invoke(ActiveContext, chosen.ActionId, _isInSubWheel);
            Close(restoreCursorLock: true);
        }

        public void Close(bool restoreCursorLock)
        {
            _isOpen = false;
            _isInSubWheel = false;
            _trackingHoldKey = false;
            _openedAsTapToggle = false;
            _holdOnlyCancelInCenter = false;
            _activeHoldKey = KeyCode.None;
            _hoveredIndex = -1;
            _lastOpenedSubActionId = -1;
            ActiveContext = RadialWheelContextId.None;
            LastClosedFrame = Time.frameCount;
            SuppressMouseActionUntilFrame = Time.frameCount + 4;
            if (restoreCursorLock)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        public void ForceSuppressMouseFrames(int frames = 3)
        {
            if (Time.frameCount + frames > SuppressMouseActionUntilFrame)
                SuppressMouseActionUntilFrame = Time.frameCount + frames;
        }

        private void UpdateHoverIndex()
        {
            int cnt = _isInSubWheel ? _subCount : _mainCount;
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            float dx = Input.mousePosition.x - cx;
            float dy = (Screen.height - Input.mousePosition.y) - cy;
            _hoveredIndex = RadialWheelMath.ResolveSliceIndex(dx, dy, cnt, 36f);
        }

        public void DrawOnGui(float screenW, float screenH)
        {
            if (!_isOpen) return;
            RadialSliceSpec[] arr = _isInSubWheel ? _subSlices : _mainSlices;
            int n = _isInSubWheel ? _subCount : _mainCount;
            if (n <= 0) return;

            EnsureStylesAndMaterial();
            float cx = screenW * 0.5f;
            float cy = screenH * 0.5f;
            const float innerR = 52f;
            float outerBase = n >= 7 ? 196f : 178f;

            if (Event.current.type == EventType.Repaint && _glMat != null)
            {
                _glMat.SetPass(0);
                GL.PushMatrix();
                GL.LoadPixelMatrix(0f, screenW, screenH, 0f);

                // Hafif arka plan karartma halkasi
                DrawAnnulusSector(cx, cy, 44f, outerBase + 16f, 0f, Mathf.PI * 2f, 40, new Color(0.03f, 0.04f, 0.06f, 0.45f));

                float sectorSpan = (Mathf.PI * 2f) / n;
                float gap = n > 1 ? 0.022f : 0f;

                for (int i = 0; i < n; i++)
                {
                    float aMid = -Mathf.PI * 0.5f + i * sectorSpan;
                    float a0 = aMid - sectorSpan * 0.5f + gap;
                    float a1 = aMid + sectorSpan * 0.5f - gap;
                    bool isHover = i == _hoveredIndex;
                    bool isCur = arr[i].IsActiveCurrent;
                    bool isLocked = arr[i].IsLocked;

                    float rOut = isHover ? outerBase + 14f : (isCur ? outerBase + 5f : outerBase);
                    Color baseCol = arr[i].AccentColor;
                    if (isLocked) baseCol = new Color(0.24f, 0.24f, 0.26f, 0.72f);
                    else if (isHover) baseCol = Color.Lerp(baseCol, new Color(0.25f, 0.92f, 0.52f, 0.92f), 0.55f);
                    else if (isCur) baseCol = Color.Lerp(baseCol, new Color(0.95f, 0.78f, 0.25f, 0.88f), 0.35f);
                    else baseCol.a = 0.78f;

                    DrawAnnulusSector(cx, cy, innerR, rOut, a0, a1, 10, baseCol);

                    if (isHover || isCur)
                    {
                        Color rimCol = isHover
                            ? new Color(0.45f, 1.0f, 0.65f, 0.98f)
                            : new Color(1.0f, 0.82f, 0.28f, 0.92f);
                        DrawAnnulusSector(cx, cy, rOut - 4.5f, rOut + 1.5f, a0, a1, 10, rimCol);
                    }
                }

                // Merkez bilgi cemberi
                DrawAnnulusSector(cx, cy, 0f, innerR - 4f, 0f, Mathf.PI * 2f, 32, new Color(0.06f, 0.07f, 0.10f, 0.92f));
                DrawAnnulusSector(cx, cy, innerR - 6f, innerR - 3.5f, 0f, Mathf.PI * 2f, 32, new Color(0.88f, 0.72f, 0.36f, 0.85f));
                GL.PopMatrix();
            }

            // Dilim metinleri
            float labelR = (innerR + outerBase) * 0.52f;
            float labelW = n >= 7 ? 104f : 126f;
            const float labelH = 44f;
            float step = (Mathf.PI * 2f) / n;

            for (int i = 0; i < n; i++)
            {
                float aMid = -Mathf.PI * 0.5f + i * step;
                bool isHover = i == _hoveredIndex;
                float rText = isHover ? labelR + 8f : labelR;
                float tx = cx + Mathf.Cos(aMid) * rText - labelW * 0.5f;
                float ty = cy + Mathf.Sin(aMid) * rText - labelH * 0.5f;
                GUIStyle st = arr[i].IsLocked
                    ? _sliceLabelLockedStyle!
                    : (isHover ? _sliceLabelActiveStyle! : _sliceLabelStyle!);
                GUI.Label(new Rect(tx, ty, labelW, labelH), arr[i].Label, st);
            }

            // Merkez metni + alt bilgi bandi
            string topTitle = _isInSubWheel ? _subTitle : _centerTitle;
            GUI.Label(new Rect(cx - 46f, cy - 28f, 92f, 56f), topTitle, _titleStyle!);

            string footerMsg = _hoveredIndex >= 0 && _hoveredIndex < n
                ? arr[_hoveredIndex].SubLabel
                : (_holdOnlyCancelInCenter
                    ? "Merkezde bırakırsan hiçbir şey olmaz | Aşamaya kaydırıp [F2]'yi bırak (Sağ Tık/Esc: İptal)"
                    : (_isInSubWheel ? "Dilim Seç / Tıkla  |  Sağ Tık: Geri" : "Fareyi Dilime Kaydır  |  Bırak veya Tıkla  |  Sağ Tık: Kapat"));
            Rect footerRect = new Rect(cx - 260f, cy + outerBase + 22f, 520f, 32f);
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.05f, 0.06f, 0.09f, 0.88f);
            GUI.Box(footerRect, footerMsg, _subDescStyle!);
            GUI.backgroundColor = prevBg;
        }

        private static void DrawAnnulusSector(float cx, float cy, float r0, float r1, float a0, float a1, int segs, Color col)
        {
            GL.Begin(GL.TRIANGLES);
            GL.Color(col);
            float da = (a1 - a0) / segs;
            for (int s = 0; s < segs; s++)
            {
                float t0 = a0 + s * da;
                float t1 = t0 + da;
                float c0 = Mathf.Cos(t0), s0 = Mathf.Sin(t0);
                float c1 = Mathf.Cos(t1), s1 = Mathf.Sin(t1);

                Vector3 p00 = new Vector3(cx + c0 * r0, cy + s0 * r0, 0f);
                Vector3 p01 = new Vector3(cx + c0 * r1, cy + s0 * r1, 0f);
                Vector3 p10 = new Vector3(cx + c1 * r0, cy + s1 * r0, 0f);
                Vector3 p11 = new Vector3(cx + c1 * r1, cy + s1 * r1, 0f);

                if (r0 > 0.5f)
                {
                    GL.Vertex(p00); GL.Vertex(p01); GL.Vertex(p11);
                    GL.Vertex(p00); GL.Vertex(p11); GL.Vertex(p10);
                }
                else
                {
                    Vector3 center = new Vector3(cx, cy, 0f);
                    GL.Vertex(center); GL.Vertex(p01); GL.Vertex(p11);
                }
            }
            GL.End();
        }

        private void EnsureStylesAndMaterial()
        {
            if (_glMat == null)
            {
                Shader sh = Shader.Find("Hidden/Internal-Colored");
                if (sh != null)
                {
                    _glMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                    _glMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    _glMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    _glMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    _glMat.SetInt("_ZWrite", 0);
                }
            }

            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    normal = { textColor = new Color(0.98f, 0.88f, 0.58f, 1f) }
                };
                _subDescStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    normal = { textColor = new Color(0.94f, 0.97f, 1f, 1f) }
                };
                _sliceLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    normal = { textColor = Color.white }
                };
                _sliceLabelActiveStyle = new GUIStyle(_sliceLabelStyle)
                {
                    fontSize = 12,
                    normal = { textColor = new Color(0.88f, 1.0f, 0.90f, 1f) }
                };
                _sliceLabelLockedStyle = new GUIStyle(_sliceLabelStyle)
                {
                    normal = { textColor = new Color(0.65f, 0.65f, 0.68f, 0.90f) }
                };
            }
        }
    }
}
#endif
