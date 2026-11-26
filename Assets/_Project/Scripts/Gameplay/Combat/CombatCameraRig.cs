using UnityEngine;
using UnityEngine.InputSystem;

namespace DesktopGame
{
    /// <summary>
    /// Third-person orbit camera with scroll zoom, trauma shake, and a ZZZ-style
    /// R-key Ultimate cutscene director (close-up orbit intro -> dynamic wide impact).
    /// </summary>
    public sealed class CombatCameraRig : MonoBehaviour
    {
        private enum CutscenePhase
        {
            None,
            IntroCloseUp,
            ActionWide
        }

        [SerializeField] private Camera _camera;
        [SerializeField] private Transform _target;

        [Header("Third-Person Framing")]
        [SerializeField] private float _targetHeight = 1.18f;
        [SerializeField] private float _defaultDistance = 3.65f;
        [SerializeField] private float _minDistance = 2.0f;
        [SerializeField] private float _maxDistance = 6.2f;
        [SerializeField] private float _minPitch = -18f;
        [SerializeField] private float _maxPitch = 58f;
        [SerializeField] private float _mouseSensitivity = 0.18f;
        [SerializeField] private float _gameplayFov = 46f;

        private float _yaw;
        private float _pitch = 12f;
        private float _distance;
        private float _trauma;
        private bool _inputLocked;

        private CutscenePhase _cutscenePhase = CutscenePhase.None;
        private float _cutsceneTimer;
        private float _cutsceneDuration;
        private Vector3 _cutsceneBaseForward;

        public Camera Camera => _camera;
        public bool IsInCutscene => _cutscenePhase != CutscenePhase.None;
        public float Yaw => _yaw;

        private void Awake()
        {
            if (_camera == null)
                _camera = GetComponentInChildren<Camera>();
            _distance = _defaultDistance;
            if (_camera != null)
                _camera.fieldOfView = _gameplayFov;
        }

        public void SetTarget(Transform target) => _target = target;
        public void SetInputLocked(bool locked) => _inputLocked = locked;

        public void ResetOrbitBehindTarget()
        {
            if (_target != null)
                _yaw = _target.eulerAngles.y;
            _pitch = 12f;
            _distance = _defaultDistance;
        }

        public void AddShake(float amount)
        {
            _trauma = Mathf.Clamp01(_trauma + amount);
        }

        public void BeginUltimateIntro(float duration)
        {
            _cutscenePhase = CutscenePhase.IntroCloseUp;
            _cutsceneTimer = 0f;
            _cutsceneDuration = Mathf.Max(duration, 0.5f);
            _cutsceneBaseForward = _target != null ? _target.forward : Vector3.forward;
            _cutsceneBaseForward.y = 0f;
            if (_cutsceneBaseForward.sqrMagnitude < 0.001f)
                _cutsceneBaseForward = Vector3.forward;
            _cutsceneBaseForward.Normalize();
        }

        public void TransitionUltimateToAction(float duration)
        {
            _cutscenePhase = CutscenePhase.ActionWide;
            _cutsceneTimer = 0f;
            _cutsceneDuration = Mathf.Max(duration, 0.5f);
            AddShake(0.45f);
        }

        public void EndUltimateCutscene()
        {
            _cutscenePhase = CutscenePhase.None;
            if (_target != null)
                _yaw = _target.eulerAngles.y;
        }

        private void LateUpdate()
        {
            if (_target == null || _camera == null)
                return;

            float dt = Time.unscaledDeltaTime;
            _trauma = Mathf.Max(0f, _trauma - dt * 1.85f);

            if (_cutscenePhase != CutscenePhase.None)
            {
                UpdateCutsceneCamera(dt);
                return;
            }

            if (!_inputLocked && Mouse.current != null)
            {
                bool canLook = Cursor.lockState == CursorLockMode.Locked || Mouse.current.rightButton.isPressed;
                if (canLook)
                {
                    Vector2 delta = Mouse.current.delta.ReadValue();
                    _yaw = Mathf.Repeat(_yaw + delta.x * _mouseSensitivity, 360f);
                    _pitch = Mathf.Clamp(_pitch - delta.y * _mouseSensitivity, _minPitch, _maxPitch);
                }

                float scrollY = Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                    _distance = Mathf.Clamp(_distance - Mathf.Sign(scrollY) * 0.25f, _minDistance, _maxDistance);
            }

            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = _target.position + Vector3.up * _targetHeight;
            Vector3 desiredPos = pivot - rot * Vector3.forward * _distance;
            desiredPos.y = Mathf.Max(desiredPos.y, 0.28f);

            Vector3 shakeOffset = ComputeShakeOffset();
            _camera.transform.position = Vector3.Lerp(_camera.transform.position, desiredPos, 1f - Mathf.Exp(-18f * dt)) + shakeOffset;
            _camera.transform.LookAt(pivot + shakeOffset * 0.35f, Vector3.up);
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, _gameplayFov, 1f - Mathf.Exp(-8f * dt));
        }

        private void UpdateCutsceneCamera(float dt)
        {
            _cutsceneTimer += dt;
            float t = Mathf.Clamp01(_cutsceneTimer / _cutsceneDuration);
            float ease = t * t * (3f - 2f * t);

            Vector3 shakeOffset = ComputeShakeOffset();

            if (_cutscenePhase == CutscenePhase.IntroCloseUp)
            {
                // Dramatic ZZZ low-angle hero close-up sweeping across Vivian's face & upper silhouette
                float sweepAngle = Mathf.Lerp(-26f, 22f, ease);
                Vector3 dir = Quaternion.Euler(0f, sweepAngle, 0f) * _cutsceneBaseForward;
                float dist = Mathf.Lerp(1.75f, 1.28f, ease);
                float camY = Mathf.Lerp(1.12f, 1.38f, ease);
                Vector3 lookTarget = _target.position + Vector3.up * 1.30f;
                Vector3 desiredPos = _target.position + dir * dist + Vector3.up * camY;

                _camera.transform.position = Vector3.Lerp(_camera.transform.position, desiredPos, 1f - Mathf.Exp(-14f * dt)) + shakeOffset;
                _camera.transform.LookAt(lookTarget, Vector3.up);
                _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, Mathf.Lerp(38f, 32f, ease), 1f - Mathf.Exp(-10f * dt));
            }
            else
            {
                // Dramatic dynamic wide shot pulling back for the airborne / umbrella ultimate strike
                float sweepAngle = Mathf.Lerp(38f, -18f, ease);
                Vector3 dir = Quaternion.Euler(0f, sweepAngle, 0f) * (-_cutsceneBaseForward);
                float dist = Mathf.Lerp(3.3f, 4.7f, ease);
                float camY = Mathf.Lerp(1.05f, 1.75f, ease);
                Vector3 lookTarget = _target.position + Vector3.up * 1.25f;
                Vector3 desiredPos = _target.position + dir * dist + Vector3.up * camY;
                desiredPos.y = Mathf.Max(desiredPos.y, 0.35f);

                _camera.transform.position = Vector3.Lerp(_camera.transform.position, desiredPos, 1f - Mathf.Exp(-10f * dt)) + shakeOffset;
                _camera.transform.LookAt(lookTarget, Vector3.up);
                _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, 54f, 1f - Mathf.Exp(-8f * dt));
            }
        }

        private Vector3 ComputeShakeOffset()
        {
            if (_trauma <= 0.001f)
                return Vector3.zero;
            float mag = _trauma * _trauma * 0.14f;
            float time = Time.unscaledTime * 38f;
            return new Vector3(
                (Mathf.PerlinNoise(time, 0f) - 0.5f) * 2f * mag,
                (Mathf.PerlinNoise(0f, time) - 0.5f) * 2f * mag,
                0f);
        }
    }
}
