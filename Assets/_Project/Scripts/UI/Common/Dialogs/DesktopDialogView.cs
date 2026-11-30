using System;
using UnityEngine;
using UnityEngine.InputSystem;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public class DesktopDialogView : UIView
    {
        [SerializeField] private RectTransform _content;

        public RectTransform Content => _content;
        public event Action CancelRequested;

        protected void Update()
        {
            if (InputEnabled && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                CancelRequested?.Invoke();
        }

        public void ClearContent()
        {
            foreach (Transform child in Content)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }
    }
}
