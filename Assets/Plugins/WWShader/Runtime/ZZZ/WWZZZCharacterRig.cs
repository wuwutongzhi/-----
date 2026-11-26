using System.Collections.Generic;
using UnityEngine;

namespace WWShader.ZZZ
{
    /// <summary>
    /// Synchronizes head basis (Forward/Up/Right) and head-sphere highlight center to all
    /// WWShader/Character_zzz renderers under this character without mutating shared material assets.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class WWZZZCharacterRig : MonoBehaviour
    {
        private static readonly int FaceForwardId = Shader.PropertyToID("_FaceForwardWS");
        private static readonly int FaceUpId = Shader.PropertyToID("_FaceUpWS");
        private static readonly int FaceRightId = Shader.PropertyToID("_FaceRightWS");
        private static readonly int HeadSphereCenterId = Shader.PropertyToID("_HeadSphereCenterWS");
        private static readonly int HeadSphereRadiusId = Shader.PropertyToID("_HeadSphereRadius");

        [Header("Head Bone Binding")]
        [SerializeField] private Transform _headBone;
        [SerializeField] private Vector3 _headLocalForward = Vector3.forward;
        [SerializeField] private Vector3 _headLocalUp = Vector3.up;

        [Header("Hair Head-Sphere Highlight (native_head_sphere.py)")]
        [SerializeField] private Vector3 _headSphereLocalOffset = new Vector3(0f, 0.08f, 0.0f);
        [SerializeField, Min(0f)] private float _headSphereRadius = 0.24f;

        [Header("Debug")]
        [SerializeField] private bool _drawGizmos = true;

        private readonly List<Renderer> _renderers = new List<Renderer>();
        private MaterialPropertyBlock _mpb;

        public Transform HeadBone
        {
            get => _headBone;
            set => _headBone = value;
        }

        private void Reset()
        {
            AutoFindHeadBone();
        }

        private void OnEnable()
        {
            if (_headBone == null)
                AutoFindHeadBone();
            RefreshRenderers();
            PushProperties();
        }

        private void LateUpdate()
        {
            PushProperties();
        }

        public void AutoFindHeadBone()
        {
            var animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                Transform bone = animator.GetBoneTransform(HumanBodyBones.Head);
                if (bone != null)
                {
                    _headBone = bone;
                    AutoCalibrateHeadAxes();
                    return;
                }
            }

            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n == "head" || n.EndsWith("_head") || n.EndsWith(" head") || n.Contains("bip001 head") || n.Contains("j_bip_c_head"))
                {
                    _headBone = t;
                    AutoCalibrateHeadAxes();
                    return;
                }
            }
        }

        /// <summary>
        /// Derives head bone local forward/up axes from the character root rest orientation,
        /// ensuring FBX/VRM/ZZZ rigs with arbitrary bone roll/axes align accurately.
        /// </summary>
        public void AutoCalibrateHeadAxes()
        {
            if (_headBone == null)
                return;

            Vector3 worldFwd = transform.forward;
            Vector3 worldUp = transform.up;
            _headLocalForward = _headBone.InverseTransformDirection(worldFwd).normalized;
            _headLocalUp = _headBone.InverseTransformDirection(worldUp).normalized;
            // Offset sphere slightly up along character world up in head-local space
            _headSphereLocalOffset = _headBone.InverseTransformVector(worldUp * 0.08f);
        }

        public void RefreshRenderers()
        {
            _renderers.Clear();
            GetComponentsInChildren(true, _renderers);
        }

        public void PushProperties()
        {
            if (_renderers.Count == 0)
                RefreshRenderers();

            Transform basis = _headBone != null ? _headBone : transform;
            Vector3 fwd = basis.TransformDirection(_headLocalForward).normalized;
            Vector3 up = basis.TransformDirection(_headLocalUp).normalized;
            Vector3 right = Vector3.Cross(up, fwd).normalized;
            fwd = Vector3.Cross(right, up).normalized;
            Vector3 sphereCenter = basis.TransformPoint(_headSphereLocalOffset);

            _mpb ??= new MaterialPropertyBlock();

            for (int i = 0; i < _renderers.Count; i++)
            {
                Renderer r = _renderers[i];
                if (r == null)
                    continue;

                var mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null || mat.shader == null)
                        continue;

                    if (!mat.shader.name.StartsWith("WWShader/Character_zzz/"))
                        continue;

                    r.GetPropertyBlock(_mpb, m);
                    _mpb.SetVector(FaceForwardId, new Vector4(fwd.x, fwd.y, fwd.z, 0f));
                    _mpb.SetVector(FaceUpId, new Vector4(up.x, up.y, up.z, 0f));
                    _mpb.SetVector(FaceRightId, new Vector4(right.x, right.y, right.z, 0f));
                    _mpb.SetVector(HeadSphereCenterId, new Vector4(sphereCenter.x, sphereCenter.y, sphereCenter.z, 1f));
                    _mpb.SetFloat(HeadSphereRadiusId, _headSphereRadius);
                    r.SetPropertyBlock(_mpb, m);
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (!_drawGizmos)
                return;

            Transform basis = _headBone != null ? _headBone : transform;
            Vector3 center = basis.TransformPoint(_headSphereLocalOffset);
            Vector3 fwd = basis.TransformDirection(_headLocalForward).normalized;
            Vector3 up = basis.TransformDirection(_headLocalUp).normalized;

            Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.35f);
            Gizmos.DrawWireSphere(center, _headSphereRadius);
            Gizmos.color = Color.blue;
            Gizmos.DrawRay(center, fwd * 0.25f);
            Gizmos.color = Color.green;
            Gizmos.DrawRay(center, up * 0.25f);
        }
    }
}
