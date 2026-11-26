using System.Collections.Generic;
using UnityEngine;

namespace WWShader
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class WWFaceOrientation : MonoBehaviour
    {
        private static readonly int FaceForwardId = Shader.PropertyToID("_FaceForwardWS");
        private static readonly int FaceUpId = Shader.PropertyToID("_FaceUpWS");

        [SerializeField] private Transform head;
        [SerializeField, Min(0)] private int materialIndex;
        [SerializeField] private Vector3 localForward = Vector3.forward;
        [SerializeField] private Vector3 localUp = Vector3.up;

        private readonly List<Material> _sharedMaterials = new List<Material>();
        private Renderer _renderer;
        private MaterialPropertyBlock _properties;
        private int _writtenIndex = -1;

        private void OnEnable()
        {
            _renderer = GetComponent<Renderer>();
            UpdateOrientation();
        }

        private void LateUpdate() => UpdateOrientation();

        private void OnDisable()
        {
            if (!_renderer || _writtenIndex < 0)
                return;

            _renderer.GetSharedMaterials(_sharedMaterials);
            ClearOrientation();
        }

        private void UpdateOrientation()
        {
            if (!_renderer)
                return;

            _renderer.GetSharedMaterials(_sharedMaterials);
            if (!head || materialIndex < 0 || materialIndex >= _sharedMaterials.Count)
            {
                ClearOrientation();
                return;
            }

            if (_writtenIndex != materialIndex)
                ClearOrientation();

            Vector3 forward = head.TransformDirection(localForward).normalized;
            Vector3 up = head.TransformDirection(localUp).normalized;
            WriteOrientation(materialIndex, forward, up);
            _writtenIndex = materialIndex;
        }

        private void ClearOrientation()
        {
            if (_writtenIndex >= 0 && _writtenIndex < _sharedMaterials.Count)
                WriteOrientation(_writtenIndex, Vector3.zero, Vector3.zero);

            _writtenIndex = -1;
        }

        private void WriteOrientation(int index, Vector3 forward, Vector3 up)
        {
            _properties ??= new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(_properties, index);
            _properties.SetVector(FaceForwardId, new Vector4(forward.x, forward.y, forward.z, 0f));
            _properties.SetVector(FaceUpId, new Vector4(up.x, up.y, up.z, 0f));
            _renderer.SetPropertyBlock(_properties, index);
        }
    }
}
