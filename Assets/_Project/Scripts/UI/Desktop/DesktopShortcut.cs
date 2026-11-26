using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class DesktopShortcut : Button
    {
        public override void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.clickCount == 2)
                base.OnPointerClick(eventData);
        }
    }
}
