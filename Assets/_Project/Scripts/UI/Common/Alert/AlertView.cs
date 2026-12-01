using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public sealed class AlertView : UIView
    {
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _message;
        [SerializeField] private Button _cancel;
        [SerializeField] private Button _confirm;
        private string _defaultCancel;
        private string _defaultConfirm;

        public Button Cancel => _cancel;
        public Button Confirm => _confirm;

        public void SetMessage(string title, string message)
        {
            _title.text = title;
            _message.text = message;
        }

        public void SetButtonLabels(string cancel, string confirm)
        {
            var cancelText = _cancel.GetComponentInChildren<TMP_Text>(true);
            var confirmText = _confirm.GetComponentInChildren<TMP_Text>(true);
            if (cancelText != null)
            {
                _defaultCancel ??= cancelText.text;
                cancelText.text = cancel ?? _defaultCancel;
            }
            if (confirmText != null)
            {
                _defaultConfirm ??= confirmText.text;
                confirmText.text = confirm ?? _defaultConfirm;
            }
        }
    }
}
