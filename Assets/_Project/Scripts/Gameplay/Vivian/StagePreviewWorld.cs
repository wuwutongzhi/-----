using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace DesktopGame
{
    /// <summary>
    /// Isolated 3D Stage preview booth on the StagePreview layer for the windowed Stage app.
    /// Supports orbit (LMB), zoom (scroll), pan (Shift+LMB), and directional light rotation (RMB).
    /// </summary>
    public sealed class StagePreviewWorld : MonoBehaviour
    {
        [SerializeField] private Camera _stageCamera;
        [SerializeField] private Light _stageKeyLight;
        [SerializeField] private VivianCharacterController _character;
        [SerializeField] private VivianCharacterController _swimsuitPrefab;

        [Header("Default Camera Framing")]
        [SerializeField] private Vector3 _defaultTargetLocal = new Vector3(0f, 0.78f, 0f);
        [SerializeField] private float _defaultYaw = 0f;
        [SerializeField] private float _defaultPitch = 5f;
        [SerializeField] private float _defaultDistance = 3.60f;

        [Header("Default Light Angles")]
        [SerializeField] private float _defaultLightYaw = 152f;
        [SerializeField] private float _defaultLightPitch = 28f;

        [Header("Anti-Aliasing")]
        [SerializeField, Range(1f, 2f)] private float _supersampleScale = 2.0f;
        [SerializeField] private int _msaaSamples = 4;
        [SerializeField] private int _maxRenderDimension = 3840;

        private VivianCharacterController _defaultCharacter;
        private VivianCharacterController _swimsuitCharacter;
        private string _activeOutfitId = VivianOutfitIds.Default;
        private RenderTexture _renderTexture;
        private int _texWidth;
        private int _texHeight;
        private bool _active;

        private Vector3 _targetLocal;
        private float _yaw;
        private float _pitch;
        private float _distance;
        private float _lightYaw;
        private float _lightPitch;

        public RenderTexture OutputTexture => _renderTexture;
        public VivianCharacterController Character => _character;
        public string ActiveOutfitId => _activeOutfitId;
        public float LightYaw => _lightYaw;
        public float LightPitch => _lightPitch;
        public float Distance => _distance;

        private void Awake()
        {
            _defaultCharacter = _character;
            if (_character != null)
                _character.InitializeRig();

            ResetViewAndLight();
            EnsureRenderTexture(1024, 640);
            SetActive(false);
        }

        public void SetOutfit(string outfitId)
        {
            string normalized = VivianOutfitIds.Normalize(outfitId);
            if (_activeOutfitId == normalized && _character != null)
                return;

            VivianCharacterController target = _defaultCharacter;
            if (normalized == VivianOutfitIds.Swimsuit && _swimsuitPrefab != null)
            {
                if (_swimsuitCharacter == null)
                {
                    Transform parent = _defaultCharacter != null ? _defaultCharacter.transform.parent : transform;
                    _swimsuitCharacter = Instantiate(_swimsuitPrefab, parent);
                    _swimsuitCharacter.name = "Vivian_Stage_Swimsuit";
                    if (_defaultCharacter != null)
                    {
                        _swimsuitCharacter.gameObject.layer = _defaultCharacter.gameObject.layer;
                        _swimsuitCharacter.transform.localPosition = _defaultCharacter.transform.localPosition;
                        _swimsuitCharacter.transform.localScale = _defaultCharacter.transform.localScale;
                    }
                    _swimsuitCharacter.InitializeRig();
                    _swimsuitCharacter.SyncLayerFromRoot();
                    _swimsuitCharacter.gameObject.SetActive(false);
                }
                target = _swimsuitCharacter;
            }
            else
            {
                normalized = VivianOutfitIds.Default;
            }

            _activeOutfitId = normalized;
            if (target == null || target == _character)
                return;

            var prev = _character;
            _character = target;
            if (prev != null)
            {
                _character.CopyStateFrom(prev);
                prev.gameObject.SetActive(false);
            }
            _character.gameObject.SetActive(_active);
            if (_active && prev != null)
                _character.CopyStateFrom(prev);
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        }

        private void OnDestroy()
        {
            if (_stageCamera != null)
                _stageCamera.targetTexture = null;

            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }
        }

        public void SetActive(bool active)
        {
            _active = active;
            if (_character != null)
                _character.gameObject.SetActive(active);
            if (_stageCamera != null)
                _stageCamera.enabled = active;
            if (_stageKeyLight != null && !active)
                _stageKeyLight.enabled = false;
        }

        public void EnsureRenderTexture(int viewportPixelWidth, int viewportPixelHeight)
        {
            float safeW = Mathf.Max(viewportPixelWidth, 64);
            float safeH = Mathf.Max(viewportPixelHeight, 64);
            float rawW = safeW * _supersampleScale;
            float rawH = safeH * _supersampleScale;

            float maxDim = Mathf.Clamp(_maxRenderDimension, 1024, 4096);
            float maxAxis = Mathf.Max(rawW, rawH);
            if (maxAxis > maxDim)
            {
                float shrink = maxDim / maxAxis;
                rawW *= shrink;
                rawH *= shrink;
            }

            int width = Mathf.Max(64, Mathf.RoundToInt(rawW));
            int height = Mathf.Max(64, Mathf.RoundToInt(rawH));
            if (_renderTexture != null && _texWidth == width && _texHeight == height)
                return;

            _texWidth = width;
            _texHeight = height;

            if (_stageCamera != null)
                _stageCamera.targetTexture = null;

            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
            }

            int msaa = _msaaSamples >= 8 ? 8 : (_msaaSamples >= 4 ? 4 : (_msaaSamples >= 2 ? 2 : 1));
            var desc = new RenderTextureDescriptor(width, height)
            {
                graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat,
                depthBufferBits = 24,
                msaaSamples = msaa,
                useMipMap = false,
                autoGenerateMips = false
            };

            _renderTexture = new RenderTexture(desc)
            {
                name = "StagePreview_RT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 4
            };
            _renderTexture.Create();

            if (_stageCamera != null)
            {
                _stageCamera.allowMSAA = msaa > 1;
                _stageCamera.targetTexture = _renderTexture;
                _stageCamera.ResetAspect();
            }
        }

        public void OrbitCamera(Vector2 deltaPixels)
        {
            _yaw = Mathf.Repeat(_yaw + deltaPixels.x * 0.35f, 360f);
            _pitch = Mathf.Clamp(_pitch - deltaPixels.y * 0.28f, -35f, 65f);
            ApplyCameraTransform();
        }

        public void ZoomCamera(float scrollDeltaY)
        {
            _distance = Mathf.Clamp(_distance - scrollDeltaY * 0.22f, 0.7f, 4.8f);
            ApplyCameraTransform();
        }

        public void PanCamera(Vector2 deltaPixels)
        {
            if (_stageCamera == null)
                return;

            float factor = _distance * 0.0014f;
            Vector3 right = transform.InverseTransformDirection(_stageCamera.transform.right);
            Vector3 up = transform.InverseTransformDirection(_stageCamera.transform.up);
            _targetLocal -= right * (deltaPixels.x * factor);
            _targetLocal -= up * (deltaPixels.y * factor);

            _targetLocal.x = Mathf.Clamp(_targetLocal.x, -1.2f, 1.2f);
            _targetLocal.y = Mathf.Clamp(_targetLocal.y, 0.15f, 1.85f);
            _targetLocal.z = Mathf.Clamp(_targetLocal.z, -1.2f, 1.2f);
            ApplyCameraTransform();
        }

        public void RotateLight(Vector2 deltaPixels)
        {
            _lightYaw = Mathf.Repeat(_lightYaw + deltaPixels.x * 0.45f, 360f);
            _lightPitch = Mathf.Clamp(_lightPitch - deltaPixels.y * 0.35f, -20f, 80f);
            ApplyLightTransform();
        }

        public void ResetViewAndLight()
        {
            _targetLocal = _defaultTargetLocal;
            _yaw = _defaultYaw;
            _pitch = _defaultPitch;
            _distance = _defaultDistance;
            _lightYaw = _defaultLightYaw;
            _lightPitch = _defaultLightPitch;
            ApplyCameraTransform();
            ApplyLightTransform();
        }

        private void ApplyCameraTransform()
        {
            if (_stageCamera == null)
                return;

            Quaternion orbitRot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 offset = orbitRot * new Vector3(0f, 0f, _distance);
            _stageCamera.transform.localPosition = _targetLocal + offset;
            _stageCamera.transform.LookAt(transform.TransformPoint(_targetLocal), Vector3.up);
        }

        private void ApplyLightTransform()
        {
            if (_stageKeyLight == null)
                return;

            _stageKeyLight.transform.rotation = Quaternion.Euler(_lightPitch, _lightYaw, 0f);
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (_stageKeyLight == null)
                return;

            if (_active && cam == _stageCamera)
                _stageKeyLight.enabled = true;
            else if (cam != null && cam.cameraType == CameraType.Game)
                _stageKeyLight.enabled = false;
        }
    }
}
