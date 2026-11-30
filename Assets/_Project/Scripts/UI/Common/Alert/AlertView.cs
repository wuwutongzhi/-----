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

        public Button Cancel => _cancel;
        public Button Confirm => _confirm;

        public void SetMessage(string title, string message)
        {
            _title.text = title;
            _message.text = message;
        }
    }
}
