using System.Collections.Generic;
using UnityEngine;

namespace WWDialogue
{
    public sealed class DialogueConversation : ScriptableObject
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _title = string.Empty;
        [SerializeField] private DialoguePresentationStyle _defaultStyle = DialoguePresentationStyle.DialogueBox;
        [SerializeField] private string _customStyleKey = string.Empty;
        [SerializeField] private bool _isBlocking = true;
        [SerializeField] private bool _autoAdvance;
        [SerializeField, Min(0f), Tooltip("0 = estimate automatically from text length.")]
        private float _defaultAutoDuration;
        [SerializeField] private List<DialogueLine> _lines = new List<DialogueLine>();

        public string Id => _id;
        public string Title => _title;
        public DialoguePresentationStyle DefaultStyle =>
            _defaultStyle == DialoguePresentationStyle.Inherit ? DialoguePresentationStyle.DialogueBox : _defaultStyle;
        public string CustomStyleKey => _customStyleKey;
        public bool IsBlocking => _isBlocking;
        public bool AutoAdvance => _autoAdvance;
        public float DefaultAutoDuration => _defaultAutoDuration;
        public IReadOnlyList<DialogueLine> Lines => _lines;

        public DialoguePresentationStyle ResolveStyle(DialogueLine line, out string customKey)
        {
            if (line != null && line.PresentationOverride != DialoguePresentationStyle.Inherit)
            {
                customKey = line.PresentationOverride == DialoguePresentationStyle.Custom
                    ? line.CustomStyleKey
                    : string.Empty;
                return line.PresentationOverride;
            }

            var style = DefaultStyle;
            customKey = style == DialoguePresentationStyle.Custom ? _customStyleKey : string.Empty;
            return style;
        }

        public bool ResolveAutoAdvance(DialogueLine line, out float duration)
        {
            if (line != null)
            {
                if (line.AutoAdvanceDelay < 0f)
                {
                    duration = 0f;
                    return false;
                }

                if (line.AutoAdvanceDelay > 0f)
                {
                    duration = line.AutoAdvanceDelay;
                    return true;
                }
            }

            if (!_autoAdvance)
            {
                duration = 0f;
                return false;
            }

            if (_defaultAutoDuration > 0f)
            {
                duration = _defaultAutoDuration;
                return true;
            }

            int length = line?.Text?.Length ?? 0;
            duration = Mathf.Clamp(1.6f + length * 0.09f, 2.0f, 8.5f);
            return true;
        }

        /// <summary>
        /// Creates a transient runtime conversation (used by inline triggers without creating .asset files).
        /// </summary>
        public static DialogueConversation CreateRuntime(
            string id,
            string title,
            IEnumerable<DialogueLine> lines,
            DialoguePresentationStyle defaultStyle = DialoguePresentationStyle.DialogueBox,
            string customStyleKey = null,
            bool isBlocking = true,
            bool autoAdvance = false,
            float defaultAutoDuration = 0f)
        {
            var conv = CreateInstance<DialogueConversation>();
            conv.hideFlags = HideFlags.DontSave;
            conv.name = string.IsNullOrWhiteSpace(title) ? "InlineConversation" : title;
            conv._id = string.IsNullOrWhiteSpace(id) ? System.Guid.NewGuid().ToString("N") : id;
            conv._title = title ?? string.Empty;
            conv._defaultStyle = defaultStyle == DialoguePresentationStyle.Inherit
                ? DialoguePresentationStyle.DialogueBox
                : defaultStyle;
            conv._customStyleKey = customStyleKey ?? string.Empty;
            conv._isBlocking = isBlocking;
            conv._autoAdvance = autoAdvance;
            conv._defaultAutoDuration = Mathf.Max(0f, defaultAutoDuration);
            conv._lines = lines != null ? new List<DialogueLine>(lines) : new List<DialogueLine>();
            return conv;
        }
    }
}
