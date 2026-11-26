using System;
using System.Collections.Generic;
using UnityEngine;

namespace DesktopGame
{
    [Serializable]
    public sealed class VivianClipEntry
    {
        public string Id;
        public string DisplayName;
        public AnimationClip Clip;
        [Tooltip("Extra Y-axis yaw offset (degrees) so ZZZ UI clips authored at angled cameras face straight forward.")]
        public float FacingYawOffset;
    }

    /// <summary>
    /// Data-driven Animancer clip library for Vivian.
    /// Add new ZZZ body or facial AnimationClips directly in the Inspector without touching any AnimatorController.
    /// </summary>
    [CreateAssetMenu(fileName = "VivianAnimationLibrary", menuName = "DesktopGame/Vivian Animation Library")]
    public sealed class VivianAnimationLibrary : ScriptableObject
    {
        [Header("Defaults")]
        public string DefaultBodyId = "pose_happy";
        public string DefaultFacialId = "expr_idle";

        [Header("Body Layer Clips (Layer 0)")]
        public List<VivianClipEntry> BodyClips = new();

        [Header("Facial Layer Clips (Layer 1)")]
        public List<VivianClipEntry> FacialClips = new();

        private Dictionary<string, VivianClipEntry> _bodyLookup;
        private Dictionary<string, VivianClipEntry> _facialLookup;

        public void RebuildLookups()
        {
            _bodyLookup = new Dictionary<string, VivianClipEntry>(StringComparer.OrdinalIgnoreCase);
            if (BodyClips != null)
            {
                for (int i = 0; i < BodyClips.Count; i++)
                {
                    var e = BodyClips[i];
                    if (e != null && !string.IsNullOrEmpty(e.Id))
                        _bodyLookup[e.Id] = e;
                }
            }

            _facialLookup = new Dictionary<string, VivianClipEntry>(StringComparer.OrdinalIgnoreCase);
            if (FacialClips != null)
            {
                for (int i = 0; i < FacialClips.Count; i++)
                {
                    var e = FacialClips[i];
                    if (e != null && !string.IsNullOrEmpty(e.Id))
                        _facialLookup[e.Id] = e;
                }
            }
        }

        public VivianClipEntry GetBody(string id)
        {
            if (_bodyLookup == null) RebuildLookups();
            if (!string.IsNullOrEmpty(id) && _bodyLookup.TryGetValue(id, out var entry))
                return entry;
            return null;
        }

        public VivianClipEntry GetFacial(string id)
        {
            if (_facialLookup == null) RebuildLookups();
            if (!string.IsNullOrEmpty(id) && _facialLookup.TryGetValue(id, out var entry))
                return entry;
            return null;
        }
    }
}
