#if UNITY_5_3_OR_NEWER
#nullable enable
using UnityEngine;
using Stratocraft.UI.ViewModels;

namespace Stratocraft.UI.Toolkit
{
    /// <summary>
    /// Canli 3B yuzen ada arka plani icin sinematik yorunge/paralaks kamerasi ve menu FPS sinirlayicisi (DOK1 Bolum 2.1).
    /// </summary>
    public sealed class MainMenuDioramaCameraRig : MonoBehaviour
    {
        public Vector3 OrbitPivot = new Vector3(0f, 36f, 0f);
        public float OrbitRadius = 42f;
        public float OrbitHeight = 16f;
        public float OrbitAngularSpeedDeg = 2.4f;
        public float ParallaxLerpDurationSec = 0.35f;

        private Camera? _camera;
        private float _orbitAngleDeg;
        private Vector3 _targetParallaxOffset;
        private Vector3 _currentParallaxOffset;
        private bool _isActive = true;
        private bool _staticBackdrop;
        private int _menuFpsCap = 60;

        public void Configure(Camera? targetCamera, bool staticBackdrop, int menuFpsCap)
        {
            _camera = targetCamera != null ? targetCamera : Camera.main;
            _staticBackdrop = staticBackdrop;
            _menuFpsCap = Mathf.Clamp(menuFpsCap, 30, 120);
            ApplyFpsCapIfMenuActive();
        }

        public void SetMenuActive(bool active)
        {
            _isActive = active;
            ApplyFpsCapIfMenuActive();
        }

        public void SetParallaxForScreen(MenuScreenState screen)
        {
            _targetParallaxOffset = screen switch
            {
                MenuScreenState.Singleplayer => new Vector3(4.5f, 1.2f, -2.0f),
                MenuScreenState.CreateWorld => new Vector3(7.0f, 2.5f, -3.5f),
                MenuScreenState.PlayWithFriends => new Vector3(-4.0f, 1.5f, -1.5f),
                MenuScreenState.ServerBrowser => new Vector3(-6.0f, 3.0f, -4.0f),
                MenuScreenState.Settings => new Vector3(0.0f, 4.0f, -2.5f),
                MenuScreenState.Profile => new Vector3(3.0f, -1.5f, -5.0f),
                _ => Vector3.zero
            };
        }

        private void ApplyFpsCapIfMenuActive()
        {
            if (_isActive && !Application.isBatchMode)
            {
                Application.targetFrameRate = _menuFpsCap;
            }
        }

        private void LateUpdate()
        {
            if (!_isActive)
            {
                return;
            }

            if (_camera == null)
            {
                _camera = Camera.main;
                if (_camera == null)
                {
                    return;
                }
            }

            float dt = Time.unscaledDeltaTime;
            if (!_staticBackdrop)
            {
                _orbitAngleDeg = (_orbitAngleDeg + OrbitAngularSpeedDeg * dt) % 360f;
            }

            float t = ParallaxLerpDurationSec > 0.001f ? Mathf.Clamp01(dt / ParallaxLerpDurationSec * 4.0f) : 1f;
            _currentParallaxOffset = Vector3.Lerp(_currentParallaxOffset, _targetParallaxOffset, t);

            float rad = _orbitAngleDeg * Mathf.Deg2Rad;
            Vector3 basePos = OrbitPivot + new Vector3(
                Mathf.Cos(rad) * OrbitRadius,
                OrbitHeight + (_staticBackdrop ? 0f : Mathf.Sin(rad * 2f) * 1.4f),
                Mathf.Sin(rad) * OrbitRadius);

            _camera.transform.position = basePos + _currentParallaxOffset;
            _camera.transform.LookAt(OrbitPivot + new Vector3(0f, 2f, 0f));
        }
    }
}
#endif
