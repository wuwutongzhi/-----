using UnityEngine;

namespace WWDialogue
{
    /// <summary>
    /// Marks a 3D world-space anchor (e.g. for MiSide-style floating world text near a prop, mirror, or doorway).
    /// </summary>
    [AddComponentMenu("WWDialogue/Dialogue World Anchor")]
    public sealed class DialogueWorldAnchor : MonoBehaviour
    {
        [SerializeField] private string _anchorKey = string.Empty;

        public string AnchorKey => _anchorKey;

        private void OnEnable()
        {
            DialogueActorRegistry.RegisterAnchor(_anchorKey, transform);
        }

        private void OnDisable()
        {
            DialogueActorRegistry.UnregisterAnchor(_anchorKey, transform);
        }
    }
}
