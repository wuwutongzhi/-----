using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class NewsSiteRow : MonoBehaviour
    {
        [SerializeField] private Button _open;
        [SerializeField] private Image _image;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _summary;

        public void Bind(string title, string summary, Sprite image, UnityAction open)
        {
            _title.text = title;
            _summary.text = summary;
            _summary.gameObject.SetActive(!string.IsNullOrWhiteSpace(summary));
            _image.sprite = image;
            _image.gameObject.SetActive(image != null);
            _open.onClick.AddListener(open);
        }
    }
}
