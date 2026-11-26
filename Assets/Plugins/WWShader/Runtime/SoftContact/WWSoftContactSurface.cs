using UnityEngine;

namespace WWShader.SoftContact
{
    /// <summary>Drives one soft contact deformation on a material slot of a mesh or skinned mesh renderer.</summary>
    [DisallowMultipleComponent]
    public sealed class WWSoftContactSurface : MonoBehaviour
    {
        private static readonly int CenterId = Shader.PropertyToID("_SoftContactCenter");
        private static readonly int NormalId = Shader.PropertyToID("_SoftContactNormal");
        private static readonly int AxisId = Shader.PropertyToID("_SoftContactAxis");
        private static readonly int PullId = Shader.PropertyToID("_SoftContactPull");

        [SerializeField] private Renderer skin;
        [SerializeField, Min(0)] private int materialSlot;
        [SerializeField, Min(0.005f)] private float radius = 0.053f;
        [SerializeField, Min(0f)] private float depth = 0.012f;
        [SerializeField, Min(0.01f)] private float pressTime = 0.09f;
        [SerializeField, Min(0.01f)] private float releaseTime = 0.19f;
        [SerializeField, Min(0.01f)] private float followTime = 0.045f;
        [SerializeField, Range(0f, 1f)] private float dragAmount = 0.65f;

        private MaterialPropertyBlock _properties;
        private Vector3 _targetPoint, _targetNormal, _targetAxis;
        private Vector3 _point, _normal, _axis, _pull, _pointVelocity, _pullVelocity;
        private float _targetPressure, _pressure, _pressureVelocity, _pinch, _pinchVelocity;
        private bool _hasContact, _pinching, _painted;

        public float Pressure => _pressure;
        public float Radius
        {
            get => radius;
            set => radius = Mathf.Max(0.005f, value);
        }
        public float Depth
        {
            get => depth;
            set => depth = Mathf.Max(0f, value);
        }

        private void Reset() => skin = GetComponent<Renderer>();

        /// <summary>The point, outward normal and pinch axis are specified in world space.</summary>
        public void SetContact(Vector3 point, Vector3 normal, Vector3 axis, float pressure = 1f, bool pinch = false)
        {
            _targetPoint = point;
            _targetNormal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
            _targetAxis = Vector3.ProjectOnPlane(axis, _targetNormal).normalized;
            if (_targetAxis.sqrMagnitude < 0.01f)
            {
                Vector3 reference = Mathf.Abs(_targetNormal.y) < 0.9f ? Vector3.up : Vector3.right;
                _targetAxis = Vector3.Cross(_targetNormal, reference).normalized;
            }

            if (!_hasContact || (_targetPoint - _point).sqrMagnitude > 4f * radius * radius)
            {
                _point = _targetPoint;
                _normal = _targetNormal;
                _axis = _targetAxis;
                _pull = _pointVelocity = _pullVelocity = Vector3.zero;
                _pressure = _pressureVelocity = 0f;
                _pinch = pinch ? 1f : 0f;
                _pinchVelocity = 0f;
            }

            _hasContact = true;
            _targetPressure = Mathf.Clamp01(pressure);
            _pinching = pinch;
        }

        public void Release() => _targetPressure = 0f;

        private void LateUpdate()
        {
            if (!_hasContact || !skin)
                return;

            float dt = Time.deltaTime;
            bool holding = _targetPressure > 0f;
            float response = holding ? pressTime : releaseTime;
            _pressure = Mathf.SmoothDamp(_pressure, _targetPressure, ref _pressureVelocity,
                response, Mathf.Infinity, dt);
            if (holding)
            {
                _point = Vector3.SmoothDamp(_point, _targetPoint, ref _pointVelocity,
                    followTime, Mathf.Infinity, dt);
                float blend = 1f - Mathf.Exp(-dt / followTime);
                _normal = Vector3.Slerp(_normal, _targetNormal, blend).normalized;
                _axis = Vector3.ProjectOnPlane(Vector3.Slerp(_axis, _targetAxis, blend), _normal).normalized;
            }

            Vector3 pull = holding
                ? Vector3.ClampMagnitude(Vector3.ProjectOnPlane(_targetPoint - _point, _normal), radius * 0.4f) * dragAmount
                : Vector3.zero;
            _pull = Vector3.SmoothDamp(_pull, pull, ref _pullVelocity, holding ? pressTime : releaseTime,
                Mathf.Infinity, dt);
            _pinch = Mathf.SmoothDamp(_pinch, _pinching ? 1f : 0f, ref _pinchVelocity,
                pressTime, Mathf.Infinity, dt);

            if (!holding && _pressure < 0.001f)
            {
                ClearContact();
                return;
            }

            _properties ??= new MaterialPropertyBlock();
            skin.GetPropertyBlock(_properties, materialSlot);
            _properties.SetVector(CenterId, new Vector4(_point.x, _point.y, _point.z, radius));
            _properties.SetVector(NormalId, new Vector4(_normal.x, _normal.y, _normal.z, _pressure));
            _properties.SetVector(AxisId, new Vector4(_axis.x, _axis.y, _axis.z, _pinch));
            _properties.SetVector(PullId, new Vector4(_pull.x, _pull.y, _pull.z, Mathf.Min(depth, radius * 0.32f)));
            skin.SetPropertyBlock(_properties, materialSlot);
            _painted = true;
        }

        public void ClearContact()
        {
            _hasContact = false;
            _pressure = _targetPressure = 0f;
            if (!_painted || !skin)
                return;

            skin.GetPropertyBlock(_properties, materialSlot);
            _properties.SetVector(NormalId, Vector4.zero);
            skin.SetPropertyBlock(_properties, materialSlot);
            _painted = false;
        }

        private void OnDisable() => ClearContact();
    }
}
