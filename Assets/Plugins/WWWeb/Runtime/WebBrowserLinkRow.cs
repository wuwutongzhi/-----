using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace WWWeb
{
    public sealed class WebBrowserLinkRow : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _status;
        [SerializeField] private Button _delete;

        public string Target { get; private set; }

        public void Bind(string title, string target, Color color, UnityAction onClick,
            bool invalid = false, UnityAction onDelete = null)
        {
            Target = target;
            _title.text = title;
            SetLinkColor(color);
            bool canDelete = onDelete != null;
            _title.rectTransform.offsetMax = new Vector2(invalid ? -144f : canDelete ? -64f : -12f, 0f);
            _status.gameObject.SetActive(invalid);
            _delete.gameObject.SetActive(canDelete);
            if (canDelete)
                _delete.onClick.AddListener(onDelete);

            _button.onClick.AddListener(onClick);
        }

        public void SetLinkColor(Color color) => _title.color = color;
    }
}
