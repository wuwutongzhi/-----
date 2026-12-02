using System;
using UnityEngine;

namespace DesktopGame
{
    public sealed class DesktopSession
    {
        public bool IsStageFullscreen { get; private set; }
        public bool IsRestoringSave { get; internal set; }
        internal bool IsCraftItemPetTest { get; set; }
        internal RectTransform Taskbar { get; set; }
        public event Action<bool> StageFullscreenChanged;

        public void SetStageFullscreen(bool fullscreen)
        {
            if (IsStageFullscreen == fullscreen)
                return;

            IsStageFullscreen = fullscreen;
            StageFullscreenChanged?.Invoke(fullscreen);
        }
    }
}
