#nullable enable
#if UNITY_5_3_OR_NEWER
using UnityEngine;
using Input = Stratocraft.Character.StratocraftDualInput;

namespace Stratocraft.Character
{
    /// <summary>
    /// K-1: [N] Planlama Modu acildiginda karakterden yukari-capraz kusbakisi / izometrik
    /// Santiye Mimar Kamerasina yumusak gecis yapan denetleyici (Survival 30m yaricap korumali, 0 B GC).
    /// </summary>
    public sealed class ArchitectSiteCameraController
    {
        public const float DefaultSiteRadiusLimitM = 30f;
        public const float RightMouseOrbitDragThresholdPx = 6.0f;
        public const float ShortRightClickMaxDurationSec = 0.20f;
        public const float MinZoomDistanceM = 6.0f;
        public const float MaxZoomDistanceM = 48.0f;

        private const float RightMouseOrbitDragThresholdSqrPx =
            RightMouseOrbitDragThresholdPx * RightMouseOrbitDragThresholdPx;

        public bool IsActive { get; private set; }
        public bool IsFpsPreviewMode { get; private set; }
        public bool IsOverheadActive => IsActive && !IsFpsPreviewMode;

        public Vector3 FocusWorldPos { get; set; }
        public float YawDeg { get; private set; }
        public float PitchDeg { get; private set; } = 56f;
        public float DistanceM { get; private set; } = 15f;

        private Vector3 _smoothedCamPos;
        private Quaternion _smoothedCamRot = Quaternion.identity;
        private bool _hasSmoothedPose;
        private Vector3 _rmbDownMousePos;
        private float _rmbDownTime;
        private float _rmbMaxMoveSqrPx;
        private bool _rmbPressed;
        private bool _rmbDraggingOrbit;

        public bool IsRightMouseOrbitDragging => _rmbDraggingOrbit;
        public bool LastRightMouseUpWasOrbitDrag { get; private set; }
        public bool WasShortRightClickThisFrame { get; private set; }

        public void Enter(Vector3 playerWorldPos, float playerYawDeg)
        {
            IsActive = true;
            IsFpsPreviewMode = false;
            float rad = playerYawDeg * Mathf.Deg2Rad;
            Vector3 ahead = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * 5.5f;
            FocusWorldPos = playerWorldPos + ahead;
            YawDeg = playerYawDeg;
            PitchDeg = 54f;
            DistanceM = Mathf.Clamp(15f, MinZoomDistanceM, MaxZoomDistanceM);
            _hasSmoothedPose = false;
            _rmbPressed = false;
            _rmbMaxMoveSqrPx = 0f;
            _rmbDraggingOrbit = false;
            LastRightMouseUpWasOrbitDrag = false;
            WasShortRightClickThisFrame = false;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Debug.Log($"[PLANNER-CONTRACT][CAM] Enter expected=(Active=True,Overhead=True,Cursor=None) actual=(Active={IsActive},Overhead={IsOverheadActive},Cursor={Cursor.lockState})");
        }

        public void Exit()
        {
            IsActive = false;
            IsFpsPreviewMode = false;
            _hasSmoothedPose = false;
            _rmbPressed = false;
            _rmbMaxMoveSqrPx = 0f;
            _rmbDraggingOrbit = false;
            LastRightMouseUpWasOrbitDrag = false;
            WasShortRightClickThisFrame = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            Debug.Log($"[PLANNER-CONTRACT][CAM] Exit expected=(Active=False,Overhead=False,Cursor=Locked) actual=(Active={IsActive},Overhead={IsOverheadActive},Cursor={Cursor.lockState})");
        }

        public void ToggleFpsPreview()
        {
            if (!IsActive) return;
            IsFpsPreviewMode = !IsFpsPreviewMode;
            _hasSmoothedPose = false;
            _rmbPressed = false;
            _rmbMaxMoveSqrPx = 0f;
            _rmbDraggingOrbit = false;
            LastRightMouseUpWasOrbitDrag = false;
            WasShortRightClickThisFrame = false;
            if (IsFpsPreviewMode)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            string expCursor = IsFpsPreviewMode ? "Locked" : "None";
            Debug.Log($"[PLANNER-CONTRACT][CAM] ToggleFpsPreview expected=(Fps={IsFpsPreviewMode},Overhead={!IsFpsPreviewMode},Cursor={expCursor}) actual=(Fps={IsFpsPreviewMode},Overhead={IsOverheadActive},Cursor={Cursor.lockState})");
        }

        public void FocusOnWorldPoint(Vector3 worldPos)
        {
            FocusWorldPos = worldPos;
        }

        public void StepInput(Vector3 playerWorldPos, bool isCreativeMode, float dt, bool pointerOverUi)
        {
            LastRightMouseUpWasOrbitDrag = false;
            WasShortRightClickThisFrame = false;
            if (!IsActive) return;

            if (Input.ConsumeKeyDown(KeyCode.F5))
            {
                ToggleFpsPreview();
                return;
            }

            if (!IsOverheadActive) return;

            if (Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            // Sag tik basili surukleme (>= 6 px): yorunge kamera dondurme;
            // < 6 px hareket ve < 0.20 s kisa tik ise iptal/silme icin WasShortRightClickThisFrame = true verir.
            if (Input.GetMouseButtonDown(1))
            {
                _rmbPressed = true;
                _rmbDownMousePos = Input.mousePosition;
                _rmbDownTime = Time.unscaledTime;
                _rmbMaxMoveSqrPx = 0f;
                _rmbDraggingOrbit = false;
            }
            if (Input.GetMouseButton(1))
            {
                if (!_rmbPressed)
                {
                    _rmbPressed = true;
                    _rmbDownMousePos = Input.mousePosition;
                    _rmbDownTime = Time.unscaledTime;
                    _rmbMaxMoveSqrPx = 0f;
                }

                float moveSqr = (Input.mousePosition - _rmbDownMousePos).sqrMagnitude;
                if (moveSqr > _rmbMaxMoveSqrPx)
                {
                    _rmbMaxMoveSqrPx = moveSqr;
                }

                if (!pointerOverUi || _rmbDraggingOrbit)
                {
                    if (!_rmbDraggingOrbit && _rmbMaxMoveSqrPx >= RightMouseOrbitDragThresholdSqrPx)
                    {
                        _rmbDraggingOrbit = true;
                    }
                    if (_rmbDraggingOrbit)
                    {
                        YawDeg = (YawDeg + Input.GetAxis("Mouse X") * 3.6f) % 360f;
                        PitchDeg = Mathf.Clamp(PitchDeg - Input.GetAxis("Mouse Y") * 3.0f, 32f, 84f);
                    }
                }
            }
            if (Input.GetMouseButtonUp(1))
            {
                float releaseMoveSqr = (Input.mousePosition - _rmbDownMousePos).sqrMagnitude;
                if (releaseMoveSqr > _rmbMaxMoveSqrPx)
                {
                    _rmbMaxMoveSqrPx = releaseMoveSqr;
                }

                float holdSec = Time.unscaledTime - _rmbDownTime;
                LastRightMouseUpWasOrbitDrag = _rmbDraggingOrbit;
                WasShortRightClickThisFrame =
                    _rmbPressed &&
                    !_rmbDraggingOrbit &&
                    _rmbMaxMoveSqrPx < RightMouseOrbitDragThresholdSqrPx &&
                    holdSec < ShortRightClickMaxDurationSec;
                _rmbDraggingOrbit = false;
                _rmbPressed = false;
                _rmbMaxMoveSqrPx = 0f;
            }

            // Tekerlek: yakınlaştırma / uzaklaştırma (6.0m .. 48.0m)
            if (!pointerOverUi)
            {
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(scroll) > 0.001f)
                {
                    DistanceM = Mathf.Clamp(DistanceM - scroll * 9.5f, MinZoomDistanceM, MaxZoomDistanceM);
                }
            }

            // WASD: şantiye kamerasını yatay kaydırma
            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            if (Mathf.Abs(h) > 0.01f || Mathf.Abs(v) > 0.01f)
            {
                float yawRad = YawDeg * Mathf.Deg2Rad;
                Vector3 fwdFlat = new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));
                Vector3 rightFlat = new Vector3(fwdFlat.z, 0f, -fwdFlat.x);
                float panSpeed = Mathf.Lerp(8f, 26f, Mathf.InverseLerp(MinZoomDistanceM, MaxZoomDistanceM, DistanceM));
                Vector3 nextFocus = FocusWorldPos + (fwdFlat * v + rightFlat * h).normalized * (panSpeed * dt);

                if (!isCreativeMode)
                {
                    Vector2 dXZ = new Vector2(nextFocus.x - playerWorldPos.x, nextFocus.z - playerWorldPos.z);
                    if (dXZ.magnitude > DefaultSiteRadiusLimitM)
                    {
                        dXZ = dXZ.normalized * DefaultSiteRadiusLimitM;
                        nextFocus.x = playerWorldPos.x + dXZ.x;
                        nextFocus.z = playerWorldPos.z + dXZ.y;
                    }
                }
                nextFocus.y = playerWorldPos.y + 1.2f;
                FocusWorldPos = nextFocus;
            }
        }

        public void ApplyToCamera(UnityEngine.Camera? cam, float dt)
        {
            if (cam == null || !IsOverheadActive) return;

            Quaternion targetRot = Quaternion.Euler(PitchDeg, YawDeg, 0f);
            Vector3 backDir = targetRot * Vector3.back;
            Vector3 targetPos = FocusWorldPos + backDir * DistanceM;

            if (!_hasSmoothedPose)
            {
                _smoothedCamPos = targetPos;
                _smoothedCamRot = targetRot;
                _hasSmoothedPose = true;
            }
            else
            {
                float lerpT = Mathf.Clamp01(dt * 14f);
                _smoothedCamPos = Vector3.Lerp(_smoothedCamPos, targetPos, lerpT);
                _smoothedCamRot = Quaternion.Slerp(_smoothedCamRot, targetRot, lerpT);
            }

            cam.transform.SetPositionAndRotation(_smoothedCamPos, _smoothedCamRot);
        }
    }
}
#endif
