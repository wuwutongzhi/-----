using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace DesktopGame
{
    /// <summary>
    /// Hosts the 3D Desktop Pet Vivian in World Space on the DesktopPet layer,
    /// rendering her via a dedicated camera to a transparent HDR+Alpha RenderTexture
    /// displayed inside UIManager's [DesktopPet] layer.
    /// </summary>
    public sealed class PetWorldStage : MonoBehaviour
    {
        public const string PetLayerName = "DesktopPet";

        [SerializeField] private Camera _petCamera;
        [SerializeField] private Light _petKeyLight;
        [SerializeField] private VivianCharacterController _character;
        [SerializeField] private VivianCharacterController _swimsuitPrefab;
        [SerializeField] private float _petPlaneZ = 0f;
        [SerializeField] private float _petScale = 1.0f;
        [Header("Anti-Aliasing")]
        [SerializeField, Range(1f, 2f)] private float _supersampleScale = 2.0f;
        [SerializeField] private int _msaaSamples = 4;

        private VivianCharacterController _defaultCharacter;
        private VivianCharacterController _swimsuitCharacter;
        private string _activeOutfitId = VivianOutfitIds.Default;
        private RenderTexture _renderTexture;
        private int _petLayerMask;
        private int _lastWidth;
        private int _lastHeight;
        private bool _isSummoned;

        public RenderTexture OutputTexture => _renderTexture;
        public VivianCharacterController Character => _character;
        public string ActiveOutfitId => _activeOutfitId;
        public bool HasSwimsuitOutfit => _swimsuitPrefab != null;
        public Camera PetCamera => _petCamera;
        public Light KeyLight => _petKeyLight;
        public bool IsSummoned => _isSummoned;

        private void Awake()
        {
            int layer = LayerMask.NameToLayer(PetLayerName);
            _petLayerMask = layer >= 0 ? (1 << layer) : ~0;
            _defaultCharacter = _character;

            if (_character != null)
            {
                _character.transform.localScale = Vector3.one * _petScale;
                _character.InitializeRig();
            }

            EnsureRenderTexture(Mathf.Max(Screen.width, 1280), Mathf.Max(Screen.height, 720));
            SetSummonedInternal(false);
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
                    _swimsuitCharacter.name = "Vivian_Pet_Swimsuit";
                    int layer = LayerMask.NameToLayer(PetLayerName);
                    if (layer >= 0) _swimsuitCharacter.gameObject.layer = layer;
                    _swimsuitCharacter.transform.localScale = Vector3.one * _petScale;
                    if (_defaultCharacter != null)
                        _swimsuitCharacter.transform.localPosition = _defaultCharacter.transform.localPosition;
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
            _character.gameObject.SetActive(_isSummoned);
            if (_isSummoned && prev != null)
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
            if (_petCamera != null)
                _petCamera.targetTexture = null;

            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }
        }

        private void Update()
        {
            if (!_isSummoned)
                return;

            int w = Mathf.Max(Screen.width, 64);
            int h = Mathf.Max(Screen.height, 64);
            CalculateTargetResolution(w, h, out int targetW, out int targetH);
            if (targetW != _lastWidth || targetH != _lastHeight)
                EnsureRenderTexture(w, h);
        }

        public void Summon()
        {
            EnsureRenderTexture(Mathf.Max(Screen.width, 1280), Mathf.Max(Screen.height, 720));
            SetSummonedInternal(true);
            if (_character != null)
            {
                _character.FaceFront();
                _character.ResetToDefaultPose();
            }
        }

        public void Dismiss()
        {
            SetSummonedInternal(false);
        }

        public bool HitTestScreenPoint(Vector2 screenPoint)
        {
            if (!_isSummoned || _petCamera == null)
                return false;

            Ray ray = ScreenPointToPetRay(screenPoint);
            return Physics.Raycast(ray, 50f, _petLayerMask);
        }

        public Vector2 GetPetScreenAnchor()
        {
            if (_petCamera == null || _character == null)
                return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

            return WorldToScreenPoint(_character.transform.position);
        }

        public Vector2 GetSpeechAnchorScreenPoint()
        {
            if (_petCamera == null || _character == null)
                return new Vector2(Screen.width * 0.5f, Screen.height * 0.6f);

            return WorldToScreenPoint(_character.GetSpeechAnchorWorldPosition());
        }

        private Ray ScreenPointToPetRay(Vector2 screenPoint)
        {
            float w = Mathf.Max(Screen.width, 1);
            float h = Mathf.Max(Screen.height, 1);
            return _petCamera.ViewportPointToRay(new Vector3(screenPoint.x / w, screenPoint.y / h, 0f));
        }

        private Vector2 WorldToScreenPoint(Vector3 worldPosition)
        {
            Vector3 vp = _petCamera.WorldToViewportPoint(worldPosition);
            return new Vector2(vp.x * Screen.width, vp.y * Screen.height);
        }

        public void MoveToScreenPoint(Vector2 targetScreenPoint, float bottomTaskbarPixels = 64f)
        {
            if (_petCamera == null || _character == null)
                return;

            float padX = Mathf.Max(Screen.width * 0.06f, 60f);
            float minY = bottomTaskbarPixels + 10f;
            float maxY = Mathf.Max(minY + 40f, Screen.height * 0.72f);

            Vector2 clamped = new Vector2(
                Mathf.Clamp(targetScreenPoint.x, padX, Screen.width - padX),
                Mathf.Clamp(targetScreenPoint.y, minY, maxY));

            if (TryScreenPointToPetPlane(clamped, out Vector3 worldPos))
            {
                Vector3 localPos = transform.InverseTransformPoint(worldPos);
                localPos.z = _petPlaneZ;
                _character.SetBasePosition(localPos);
            }
        }

        private bool TryScreenPointToPetPlane(Vector2 screenPoint, out Vector3 worldPos)
        {
            worldPos = Vector3.zero;
            if (_petCamera == null)
                return false;

            Vector3 planePoint = transform.TransformPoint(new Vector3(0f, 0f, _petPlaneZ));
            Plane plane = new Plane(transform.forward, planePoint);
            Ray ray = ScreenPointToPetRay(screenPoint);
            if (plane.Raycast(ray, out float enter))
            {
                worldPos = ray.GetPoint(enter);
                return true;
            }

            return false;
        }

        private void CalculateTargetResolution(int screenWidth, int screenHeight, out int width, out int height)
        {
            float rawW = Mathf.Max(screenWidth, 64) * _supersampleScale;
            float rawH = Mathf.Max(screenHeight, 64) * _supersampleScale;
            const float maxDim = 3840f;
            float maxAxis = Mathf.Max(rawW, rawH);
            if (maxAxis > maxDim)
            {
                float shrink = maxDim / maxAxis;
                rawW *= shrink;
                rawH *= shrink;
            }
            width = Mathf.Max(64, Mathf.RoundToInt(rawW));
            height = Mathf.Max(64, Mathf.RoundToInt(rawH));
        }

        private void EnsureRenderTexture(int screenWidth, int screenHeight)
        {
            CalculateTargetResolution(screenWidth, screenHeight, out int width, out int height);
            if (_renderTexture != null && _lastWidth == width && _lastHeight == height)
                return;

            _lastWidth = width;
            _lastHeight = height;

            if (_petCamera != null)
                _petCamera.targetTexture = null;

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
                name = "DesktopPet_RT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 4
            };
            _renderTexture.Create();

            if (_petCamera != null)
            {
                _petCamera.allowMSAA = msaa > 1;
                _petCamera.targetTexture = _renderTexture;
                _petCamera.ResetAspect();
            }
        }

        private void SetSummonedInternal(bool summoned)
        {
            _isSummoned = summoned;
            if (_character != null)
                _character.gameObject.SetActive(summoned);
            if (_petCamera != null)
                _petCamera.enabled = summoned;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (_petKeyLight == null)
                return;

            // Enable PetKeyLight exclusively while PetCamera is rendering so URP GetMainLight()
            // stays completely isolated from StagePreviewWorld's rotatable light.
            if (cam == _petCamera)
                _petKeyLight.enabled = true;
            else if (cam != null && cam.cameraType == CameraType.Game)
                _petKeyLight.enabled = false;
        }
    }
}
