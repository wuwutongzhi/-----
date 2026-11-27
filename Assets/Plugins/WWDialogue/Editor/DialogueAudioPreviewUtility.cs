using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace WWDialogue.Editor
{
    internal static class DialogueAudioPreviewUtility
    {
        private static readonly Type AudioUtilType = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
        private static readonly MethodInfo PlayPreviewClipMethod = AudioUtilType?.GetMethod(
            "PlayPreviewClip",
            BindingFlags.Static | BindingFlags.Public,
            null,
            new[] { typeof(AudioClip), typeof(int), typeof(bool) },
            null);
        private static readonly MethodInfo StopAllPreviewClipsMethod = AudioUtilType?.GetMethod(
            "StopAllPreviewClips",
            BindingFlags.Static | BindingFlags.Public,
            null,
            Type.EmptyTypes,
            null);

        public static void Play(AudioClip clip)
        {
            if (!clip || PlayPreviewClipMethod == null)
                return;

            StopAll();
            try
            {
                PlayPreviewClipMethod.Invoke(null, new object[] { clip, 0, false });
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WWDialogue] 试听音频失败: {ex.Message}");
            }
        }

        public static void StopAll()
        {
            if (StopAllPreviewClipsMethod == null)
                return;

            try
            {
                StopAllPreviewClipsMethod.Invoke(null, null);
            }
            catch
            {
                // Ignore version-specific AudioUtil failures.
            }
        }
    }
}
