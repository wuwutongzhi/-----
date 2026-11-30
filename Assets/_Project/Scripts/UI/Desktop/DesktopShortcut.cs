using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class DesktopShortcut : Button
    {
        [SerializeField, Tooltip("剧情解锁和存档使用的唯一应用 ID。")]
        private string _appId;
        [SerializeField, Tooltip("关闭后，该图标会在游戏内解锁时出现。")]
        private bool _availableFromStart = true;

        public string AppId => _appId;
        public bool AvailableFromStart => _availableFromStart;

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.clickCount == 2)
                base.OnPointerClick(eventData);
        }
    }
}
