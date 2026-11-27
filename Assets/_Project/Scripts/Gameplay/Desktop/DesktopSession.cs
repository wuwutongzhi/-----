using System;

namespace DesktopGame
{
    public sealed class DesktopSession
    {
        public bool IsStageFullscreen { get; private set; }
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
