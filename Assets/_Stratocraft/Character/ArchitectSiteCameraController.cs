#nullable enable
#if UNITY_5_3_OR_NEWER
using UnityEngine;

namespace Stratocraft.Character
{
    /// <summary>
    /// K-1: [N] Planlama Modu acildiginda karakterden yukari-capraz kusbakisi / izometrik
    /// Santiye Mimar Kamerasina yumusak gecis yapan denetleyici (Survival 30m yaricap korumali, 0 B GC).
    /// </summary>
    public sealed class ArchitectSiteCameraController
    {
        public const float DefaultSiteRadiusLimitM = 30f;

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

        public void Enter(Vector3 playerWorldPos, float playerYawDeg)
        {
            IsActive = true;
            IsFpsPreviewMode = false;
            float rad = playerYawDeg * Mathf.Deg2Rad;
            Vector3 ahead = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * 5.5f;
            FocusWorldPos = playerWorldPos + ahead;
            YawDeg = playerYawDeg;
            PitchDeg = 54f;
            DistanceM = 15f;
            _hasSmoothedPose = false;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void Exit()
        {
            IsActive = false;
            IsFpsPreviewMode = false;
            _hasSmoothedPose = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void ToggleFpsPreview()
        {
            if (!IsActive) return;
            IsFpsPreviewMode = !IsFpsPreviewMode;
            _hasSmoothedPose = false;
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
        }

        public void FocusOnWorldPoint(Vector3 worldPos)
        {
            FocusWorldPos = worldPos;
        }

        public void StepInput(Vector3 playerWorldPos, bool isCreativeMode, float dt, bool pointerOverUi)
        {
            if (!IsActive) return;

            if (Input.GetKeyDown(KeyCode.F5))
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

            // Sağ tık basılı sürükleme: yörünge kamera döndürme
            if (Input.GetMouseButton(1))
            {
                YawDeg = (YawDeg + Input.GetAxis("Mouse X") * 3.6f) % 360f;
                PitchDeg = Mathf.Clamp(PitchDeg - Input.GetAxis("Mouse Y") * 3.0f, 32f, 84f);
            }

            // Tekerlek: yakınlaştırma / uzaklaştırma
            if (!pointerOverUi)
            {
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(scroll) > 0.001f)
                {
                    DistanceM = Mathf.Clamp(DistanceM - scroll * 9.5f, 6.0f, 30.0f);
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
                float panSpeed = Mathf.Lerp(8f, 20f, (DistanceM - 6f) / 24f);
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
