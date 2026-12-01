using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class XPostCard : MonoBehaviour
    {
        private static readonly Color Ink = new Color32(87, 98, 101, 255);
        private static readonly Color Red = new Color32(174, 53, 73, 255);
        private const float MaxPhotoHeight = 360f;

        [SerializeField] private VerticalLayoutGroup _layout;
        [SerializeField] private Image _avatar;
        [SerializeField] private Button _avatarButton;
        [SerializeField] private Button _authorButton;
        [SerializeField] private TMP_Text _author;
        [SerializeField] private TMP_Text _body;
        [SerializeField] private Image _photo;
        [SerializeField] private LayoutElement _photoFrame;
        [SerializeField] private AspectRatioFitter _photoAspect;
        [SerializeField] private Button _likeButton;
        [SerializeField] private Image _heart;
        [SerializeField] private TMP_Text _likeCount;
        [SerializeField] private Sprite _heartOutline;
        [SerializeField] private Sprite _heartFilled;

        private XSitePost _post;
        private float _pulseTime;

        public string PostId => _post.Id;

        public void Bind(XSitePost post, XSiteProfile author, Action openProfile, Action toggleLike)
        {
            _post = post;
            _avatar.sprite = author.Avatar;
            _author.richText = true;
            _author.text = $"<b>{author.Name}</b>  <color=#647074>{author.Handle} · {post.TimeLabel}</color>";
            _body.text = post.Text;
            _photoFrame.gameObject.SetActive(post.Photo != null);
            if (post.Photo != null)
            {
                _photo.sprite = post.Photo;
                _photoAspect.aspectRatio = post.Photo.rect.width / post.Photo.rect.height;
                UpdatePhotoHeight();
            }

            _avatarButton.onClick.AddListener(() => openProfile());
            _authorButton.onClick.AddListener(() => openProfile());
            _likeButton.onClick.AddListener(() =>
            {
                _pulseTime = .24f;
                toggleLike();
            });
        }

        public void ShowLike(bool liked)
        {
            _heart.sprite = liked ? _heartFilled : _heartOutline;
            _likeCount.text = (_post.Likes + (liked ? 1 : 0)).ToString("N0", CultureInfo.InvariantCulture);
            _heart.color = _likeCount.color = liked ? Red : Ink;
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_post?.Photo != null)
                UpdatePhotoHeight();
        }

        private void UpdatePhotoHeight()
        {
            float width = ((RectTransform)transform).rect.width - _layout.padding.horizontal;
            if (width > 0f)
                _photoFrame.preferredHeight = Mathf.Min(width / _photoAspect.aspectRatio, MaxPhotoHeight);
        }

        private void Update()
        {
            if (_pulseTime <= 0f)
                return;

            _pulseTime = Mathf.Max(0f, _pulseTime - Time.unscaledDeltaTime);
            _heart.rectTransform.localScale = Vector3.one * (1f + .28f * Mathf.Sin(Mathf.PI * _pulseTime / .24f));
        }
    }
}
