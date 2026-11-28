using System.Collections.Generic;
using Animancer;
using UnityEngine;
using WWShader.ZZZ;

namespace DesktopGame
{
    /// <summary>
    /// Pure Animancer 8 dual-layer character controller for Vivian.
    /// Layer 0 (Body) plays Vivian's UI / Gacha / Galgame / MainCity clips (which already include baked hair flutter & blinking).
    /// Layer 1 (Facial) optionally overrides facial/blink BlendShapes independently; set to "none" to let Layer 0's baked face play untouched.
    /// </summary>
    public sealed class VivianCharacterController : MonoBehaviour
    {
        public const int BodyLayerIndex = 0;
        public const int FacialLayerIndex = 1;

        public const string UiMainPageId = "ui_mainpage";
        public const string UiSelectStartId = "ui_select_start";
        public const string UiSelectLoopId = "ui_select_loop";
        public const string UiSelectLoop2Id = "ui_select_loop2";
        public const string UiDetailId = "ui_detail";
        public const string UiEquipmentId = "ui_equipment";
        public const string UiSkillId = "ui_skill";
        public const string UiGachaStartId = "ui_gacha_start";
        public const string UiGachaLoopId = "ui_gacha_loop";
        public const string UiGachaLoop2Id = "ui_gacha_loop2";
        public const string MainCityIdleId = "maincity_idle";

        public const string BodyHappyId = "pose_happy";
        public const string BodyThinkId = "pose_think";
        public const string BodyExcitedAId = "pose_excited_a";
        public const string BodyExcitedBId = "pose_excited_b";

        public const string FacialNoneId = "none";
        public const string FacialIdleId = "expr_idle";
        public const string FacialHappyId = "expr_happy";
        public const string FacialShyId = "expr_shy";
        public const string FacialSurpriseId = "expr_surprise";
        public const string FacialThinkId = "expr_think";
        public const string FacialSpecialId = "expr_special";
        public const string FacialSadId = "expr_sad";
        public const string FacialAngryId = "expr_angry";

        [Header("Animancer")]
        [SerializeField] private AnimancerComponent _animancer;
        [SerializeField] private VivianAnimationLibrary _library;

        [Header("Orientation")]
        [SerializeField] private float _defaultFacingYaw = 0f;
        [SerializeField] private float _autoSpinSpeed = 38f;

        private Transform _head;
        private readonly List<GameObject> _umbrellaObjects = new();
        private WWZZZCharacterRig _zzzRig;
        private bool _initialized;

        private float _yaw;
        private float _targetYaw;
        private float _clipYawOffset;
        private float _targetClipYawOffset;
        private bool _autoSpin;
        private bool _umbrellaVisible = true;

        private string _activeBodyId = UiMainPageId;
        private string _activeBodyDisplay = "UI · 主页待机";
        private string _activeFacialId = FacialNoneId;
        private string _activeFacialDisplay = "跟随动作原版";

        public bool AutoSpin => _autoSpin;
        public bool IsUmbrellaVisible => _umbrellaVisible;
        public float CurrentYaw => _yaw;
        public AnimancerComponent Animancer => _animancer;
        public VivianAnimationLibrary Library => _library;
        public string ActiveBodyId => _activeBodyId;
        public string ActiveBodyDisplay => _activeBodyDisplay;
        public string ActiveFacialId => _activeFacialId;
        public string ActiveFacialDisplay => _activeFacialDisplay;

        private void Awake()
        {
            InitializeRig();
        }

        private void OnEnable()
        {
            if (!_initialized)
                InitializeRig();

            ApplyCurrentClips(0f);
        }

        public void InitializeRig()
        {
            if (_initialized)
                return;

            _initialized = true;
            _yaw = _defaultFacingYaw;
            _targetYaw = _defaultFacingYaw;
            transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);

            _zzzRig = GetComponent<WWZZZCharacterRig>();
            if (_animancer == null)
                _animancer = GetComponent<AnimancerComponent>();

            if (_animancer != null)
            {
                if (_animancer.Animator == null)
                    _animancer.Animator = GetComponent<Animator>();

                if (_animancer.Animator != null && _animancer.Animator.runtimeAnimatorController != null)
                    _animancer.Animator.runtimeAnimatorController = null;

                var bodyLayer = _animancer.Layers[BodyLayerIndex];
                bodyLayer.Weight = 1f;
                bodyLayer.SetDebugName("Body");

                var facialLayer = _animancer.Layers[FacialLayerIndex];
                facialLayer.Weight = 0f;
                facialLayer.IsAdditive = false;
                facialLayer.SetDebugName("Facial");
            }

            if (_library != null)
            {
                _library.RebuildLookups();
                if (!string.IsNullOrEmpty(_library.DefaultBodyId))
                    _activeBodyId = _library.DefaultBodyId;
                if (!string.IsNullOrEmpty(_library.DefaultFacialId))
                    _activeFacialId = _library.DefaultFacialId;
            }

            _umbrellaObjects.Clear();
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Bip001 Head")
                    _head = t;
                else if (t.name.EndsWith("_Weapon_01", System.StringComparison.OrdinalIgnoreCase) ||
                         t.name.EndsWith("_Weapon_02", System.StringComparison.OrdinalIgnoreCase))
                    _umbrellaObjects.Add(t.gameObject);
            }

            // Ensure newly enabled sub-meshes (umbrella canopy _Weapon_01 and ribs/shaft _Weapon_02) share the root camera culling layer.
            SetLayerRecursively(transform, gameObject.layer);

            if (_umbrellaObjects.Count > 0)
            {
                _umbrellaVisible = true;
                for (int i = 0; i < _umbrellaObjects.Count; i++)
                {
                    if (_umbrellaObjects[i] != null)
                        _umbrellaObjects[i].SetActive(true);
                }
            }
        }

        public void SyncLayerFromRoot()
        {
            SetLayerRecursively(transform, gameObject.layer);
        }

        public void CopyStateFrom(VivianCharacterController other)
        {
            if (other == null) return;
            if (!_initialized) InitializeRig();

            transform.localPosition = other.transform.localPosition;
            transform.localScale = other.transform.localScale;
            _yaw = other._yaw;
            _targetYaw = other._targetYaw;
            _autoSpin = other._autoSpin;
            _activeBodyId = other._activeBodyId;
            _activeFacialId = other._activeFacialId;
            SetUmbrellaVisible(other._umbrellaVisible);

            if (gameObject.activeInHierarchy)
                ApplyCurrentClips(0f);
        }

        private static void SetLayerRecursively(Transform root, int layer)
        {
            if (root == null) return;
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
                SetLayerRecursively(root.GetChild(i), layer);
        }

        public void SetUmbrellaVisible(bool visible)
        {
            if (!_initialized) InitializeRig();
            _umbrellaVisible = visible;
            for (int i = 0; i < _umbrellaObjects.Count; i++)
            {
                if (_umbrellaObjects[i] != null)
                    _umbrellaObjects[i].SetActive(visible);
            }
        }

        public bool ToggleUmbrella()
        {
            SetUmbrellaVisible(!_umbrellaVisible);
            return _umbrellaVisible;
        }

        /// <summary>Plays a body/UI clip on Layer 0 ONLY — leaves Facial Layer 1 untouched.</summary>
        public void PlayBodyById(string bodyId, float fadeSeconds = 0.22f)
        {
            if (!_initialized) InitializeRig();
            if (_library == null) return;

            var entry = _library.GetBody(bodyId);
            if (entry == null || entry.Clip == null)
                return;

            _activeBodyId = entry.Id;
            _activeBodyDisplay = string.IsNullOrEmpty(entry.DisplayName) ? entry.Id : entry.DisplayName;
            _targetClipYawOffset = entry.FacingYawOffset;
            if (fadeSeconds <= 0.001f)
            {
                _clipYawOffset = _targetClipYawOffset;
                transform.localRotation = Quaternion.Euler(0f, _yaw + _clipYawOffset, 0f);
            }
            PlayOnLayer(BodyLayerIndex, entry.Clip, fadeSeconds);
        }

        /// <summary>
        /// Plays a facial/blink override clip on Layer 1 ONLY — leaves Body Layer 0 untouched.
        /// Pass FacialNoneId ("none") to mute Layer 1 so Layer 0's native baked blinking & expressions show cleanly.
        /// </summary>
        public void PlayFacialById(string facialId, float fadeSeconds = 0.14f)
        {
            if (!_initialized) InitializeRig();

            if (string.IsNullOrEmpty(facialId) || facialId.Equals(FacialNoneId, System.StringComparison.OrdinalIgnoreCase))
            {
                _activeFacialId = FacialNoneId;
                _activeFacialDisplay = "跟随动作原版";
                if (_animancer != null && _animancer.isActiveAndEnabled)
                {
                    var layer = _animancer.Layers[FacialLayerIndex];
                    layer.Stop();
                    layer.Weight = 0f;
                }
                return;
            }

            if (_library == null) return;
            var entry = _library.GetFacial(facialId);
            if (entry == null || entry.Clip == null)
                return;

            _activeFacialId = entry.Id;
            _activeFacialDisplay = string.IsNullOrEmpty(entry.DisplayName) ? entry.Id : entry.DisplayName;
            if (_animancer != null && _animancer.isActiveAndEnabled)
                _animancer.Layers[FacialLayerIndex].Weight = 1f;
            PlayOnLayer(FacialLayerIndex, entry.Clip, fadeSeconds);
        }

        public void SetExpressionByKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                PlayFacialById(FacialHappyId);
                return;
            }

            string trimmed = key.Trim();
            if (trimmed.Equals(FacialNoneId, System.StringComparison.OrdinalIgnoreCase))
            {
                PlayFacialById(FacialNoneId);
                return;
            }

            if (_library != null && _library.GetFacial(trimmed) != null)
            {
                PlayFacialById(trimmed);
                return;
            }

            switch (trimmed.ToLowerInvariant())
            {
                case "happy": PlayFacialById(FacialHappyId); break;
                case "shy": PlayFacialById(FacialShyId); break;
                case "surprise": PlayFacialById(FacialSurpriseId); break;
                case "think": PlayFacialById(FacialThinkId); break;
                case "special": PlayFacialById(FacialSpecialId); break;
                case "sad": PlayFacialById(FacialSadId); break;
                case "angry": PlayFacialById(FacialAngryId); break;
                case "none":
                    PlayFacialById(FacialNoneId);
                    break;
                case "neutral":
                case "idle":
                    PlayFacialById(FacialIdleId);
                    break;
                default:
                    PlayFacialById(FacialHappyId);
                    break;
            }
        }

        public void ResetToDefaultPose()
        {
            string bodyId = _library != null && !string.IsNullOrEmpty(_library.DefaultBodyId)
                ? _library.DefaultBodyId
                : UiMainPageId;
            string facialId = _library != null && !string.IsNullOrEmpty(_library.DefaultFacialId)
                ? _library.DefaultFacialId
                : FacialNoneId;

            PlayBodyById(bodyId, 0.22f);
            PlayFacialById(facialId, 0.14f);
        }

        public void SetBasePosition(Vector3 localPos) => transform.localPosition = localPos;

        public void AddYaw(float deltaDegrees)
        {
            _autoSpin = false;
            _targetYaw += deltaDegrees;
            _yaw = _targetYaw;
            transform.localRotation = Quaternion.Euler(0f, _yaw + _clipYawOffset, 0f);
        }

        public void RotateStep(float deltaDegrees)
        {
            _autoSpin = false;
            _targetYaw += deltaDegrees;
        }

        public void FaceFront()
        {
            _autoSpin = false;
            _targetYaw = _defaultFacingYaw;
        }

        public void SetAutoSpin(bool enabled)
        {
            _autoSpin = enabled;
            if (!enabled)
                _targetYaw = _yaw;
        }

        public Vector3 GetSpeechAnchorWorldPosition()
        {
            if (_head != null)
                return _head.position + Vector3.up * 0.28f;
            return transform.position + Vector3.up * 1.62f;
        }

        private void ApplyCurrentClips(float fadeSeconds)
        {
            if (_animancer == null || !_animancer.isActiveAndEnabled || _library == null)
                return;

            var bodyEntry = _library.GetBody(_activeBodyId);
            if (bodyEntry != null && bodyEntry.Clip != null)
            {
                _activeBodyDisplay = string.IsNullOrEmpty(bodyEntry.DisplayName) ? bodyEntry.Id : bodyEntry.DisplayName;
                _targetClipYawOffset = bodyEntry.FacingYawOffset;
                if (fadeSeconds <= 0.001f)
                {
                    _clipYawOffset = _targetClipYawOffset;
                    transform.localRotation = Quaternion.Euler(0f, _yaw + _clipYawOffset, 0f);
                }
                PlayOnLayer(BodyLayerIndex, bodyEntry.Clip, fadeSeconds);
            }

            if (string.IsNullOrEmpty(_activeFacialId) || _activeFacialId.Equals(FacialNoneId, System.StringComparison.OrdinalIgnoreCase))
            {
                _activeFacialId = FacialNoneId;
                _activeFacialDisplay = "跟随动作原版";
                var fLayer = _animancer.Layers[FacialLayerIndex];
                fLayer.Stop();
                fLayer.Weight = 0f;
            }
            else
            {
                var facialEntry = _library.GetFacial(_activeFacialId);
                if (facialEntry != null && facialEntry.Clip != null)
                {
                    _activeFacialDisplay = string.IsNullOrEmpty(facialEntry.DisplayName) ? facialEntry.Id : facialEntry.DisplayName;
                    _animancer.Layers[FacialLayerIndex].Weight = 1f;
                    PlayOnLayer(FacialLayerIndex, facialEntry.Clip, fadeSeconds);
                }
            }
        }

        private void PlayOnLayer(int layerIndex, AnimationClip clip, float fadeSeconds)
        {
            if (_animancer == null || !_animancer.isActiveAndEnabled || clip == null)
                return;

            var layer = _animancer.Layers[layerIndex];
            if (fadeSeconds <= 0.001f)
                layer.Play(clip);
            else
                layer.Play(clip, fadeSeconds, FadeMode.FromStart);
        }

        private void Update()
        {
            if (!_initialized)
                InitializeRig();

            float dt = Time.unscaledDeltaTime;
            if (_autoSpin)
            {
                _yaw = Mathf.Repeat(_yaw + _autoSpinSpeed * dt, 360f);
                _targetYaw = _yaw;
            }
            else
            {
                _yaw = Mathf.LerpAngle(_yaw, _targetYaw, 1f - Mathf.Exp(-10f * dt));
            }

            _clipYawOffset = Mathf.LerpAngle(_clipYawOffset, _targetClipYawOffset, 1f - Mathf.Exp(-12f * dt));
            transform.localRotation = Quaternion.Euler(0f, _yaw + _clipYawOffset, 0f);
        }

        private void LateUpdate()
        {
            if (_zzzRig != null)
                _zzzRig.PushProperties();
        }
    }
}
