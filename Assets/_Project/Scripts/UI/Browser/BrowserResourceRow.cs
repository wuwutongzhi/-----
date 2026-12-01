using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class BrowserResourceRow : MonoBehaviour
    {
        [SerializeField] private Image _cover;
        [SerializeField] private AspectRatioFitter _coverAspect;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _thumbnailText;
        [SerializeField] private Button _open;

        public void Bind(string title, Sprite cover, string thumbnailText, bool fillThumbnail, Action open)
        {
            _title.text = title;
            _cover.sprite = cover;
            _cover.gameObject.SetActive(cover != null);
            if (cover != null && fillThumbnail)
            {
                _cover.preserveAspect = false;
                _coverAspect.aspectRatio = cover.rect.width / cover.rect.height;
                _coverAspect.enabled = true;
            }
            _thumbnailText.text = thumbnailText;
            _thumbnailText.gameObject.SetActive(cover == null);
            _open.onClick.AddListener(() => open());
        }
    }
}
