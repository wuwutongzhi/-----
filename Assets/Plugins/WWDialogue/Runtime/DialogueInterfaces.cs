using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWDialogue
{
    /// <summary>
    /// Decoupled performer interface implemented by any character controller (Animator, Animancer, Live2D, Spine, etc.).
    /// </summary>
    public interface IDialogueActor
    {
        DialogueCharacter Character { get; }
        Transform ActorTransform { get; }
        Transform SpeechAnchor { get; }
        bool IsAvailable { get; }
        void PresentLine(DialogueLine line, IDialogueActor facingTarget);
        void StopPresentation();
    }

    /// <summary>
    /// Implemented by each dialogue UI presentation (DialogueBox, SpeechBubble, BarkSubtitle, WorldSpaceText, Thought, Custom).
    /// </summary>
    public interface IDialoguePresentationView
    {
        bool Supports(DialoguePresentationStyle style, string customStyleKey);
        void ShowLine(DialogueLineContext context);
        void Hide();
        bool TryContinue();
    }

    /// <summary>
    /// Optional pluggable audio player so hosts can route dialogue voice/SFX cues or clips into a unified audio system (e.g. WWAudio).
    /// </summary>
    public interface IDialogueAudioPlayer
    {
        void PlayVoice(string cueId, AudioClip fallbackClip);
        void StopVoice();
        void PlaySfx(string cueId, AudioClip fallbackClip);
    }

    /// <summary>
    /// Optional pluggable text localizer for WWDialogue. When omitted, authored text is returned directly.
    /// </summary>
    public interface IDialogueTextLocalizer
    {
        string Resolve(string key, string fallbackText);
    }

    /// <summary>
    /// Deterministic localization key builder based on WWDialogue's stable GUIDs.
    /// </summary>
    public static class DialogueLocalizationKeys
    {
        public static string CharacterName(DialogueCharacter character) =>
            character != null && !string.IsNullOrEmpty(character.Id) ? $"dlg.char.{character.Id}.name" : string.Empty;

        public static string LineText(DialogueConversation conversation, DialogueLine line, int lineIndex)
        {
            if (conversation == null || line == null || string.IsNullOrEmpty(conversation.Id))
                return string.Empty;
            string lineKey = !string.IsNullOrEmpty(line.Id) ? line.Id : lineIndex.ToString();
            return $"dlg.line.{conversation.Id}.{lineKey}";
        }
    }

    /// <summary>
    /// Automatic scene-wide registry so dynamic, swapped, or cross-scene actors and world anchors never need manual array wiring.
    /// </summary>
    public static class DialogueActorRegistry
    {
        private static readonly List<IDialogueActor> Actors = new List<IDialogueActor>();
        private static readonly Dictionary<string, Transform> WorldAnchors = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);

        public static IDialogueActor PlayerActor { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Actors.Clear();
            WorldAnchors.Clear();
            PlayerActor = null;
        }

        public static void RegisterActor(IDialogueActor actor, bool isPlayer = false)
        {
            if (actor == null)
                return;

            if (!Actors.Contains(actor))
                Actors.Add(actor);

            if (isPlayer)
                PlayerActor = actor;
        }

        public static void UnregisterActor(IDialogueActor actor)
        {
            if (actor == null)
                return;

            Actors.Remove(actor);
            if (ReferenceEquals(PlayerActor, actor))
                PlayerActor = null;
        }

        public static IDialogueActor FindActor(DialogueCharacter character, IDialogueActor preferred = null)
        {
            if (!character)
                return null;

            if (preferred != null && preferred.IsAvailable && preferred.Character == character)
                return preferred;

            if (PlayerActor != null && PlayerActor.IsAvailable && PlayerActor.Character == character)
                return PlayerActor;

            for (int i = Actors.Count - 1; i >= 0; i--)
            {
                var actor = Actors[i];
                if (actor != null && actor.IsAvailable && actor.Character == character)
                    return actor;
            }

            return null;
        }

        public static void RegisterAnchor(string key, Transform anchor)
        {
            if (string.IsNullOrWhiteSpace(key) || anchor == null)
                return;
            WorldAnchors[key.Trim()] = anchor;
        }

        public static void UnregisterAnchor(string key, Transform anchor)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;
            string trimmed = key.Trim();
            if (WorldAnchors.TryGetValue(trimmed, out var current) && current == anchor)
                WorldAnchors.Remove(trimmed);
        }

        public static Transform FindAnchor(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return null;
            return WorldAnchors.TryGetValue(key.Trim(), out var anchor) && anchor != null ? anchor : null;
        }
    }
}
