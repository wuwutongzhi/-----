using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class AnonymousThreadPostView : MonoBehaviour
    {
        [SerializeField] private Image _outline;
        [SerializeField] private TMP_Text _author;
        [SerializeField] private Image _badge;
        [SerializeField] private TMP_Text _badgeLabel;
        [SerializeField] private TMP_Text _metadata;
        [SerializeField] private Button _quote;
        [SerializeField] private TMP_Text _quoteLabel;
        [SerializeField] private Button _attachment;
        [SerializeField] private Image _thumbnail;
        [SerializeField] private TMP_Text _body;

        private static readonly Color QuoteHighlight = new Color32(27, 151, 150, 255);
        private Color _restOutline;
        private float _highlightUntil;

        internal void Bind(AnonymousThreadPost post, bool originalPoster, bool mine,
            Action<int> followQuote, Action<Sprite, string> openAttachment)
        {
            name = $"Post{post.Number}";
            _restOutline = _outline.color;
            _author.text = post.Author;
            _badge.gameObject.SetActive(originalPoster || mine);
            _badge.color = mine ? new Color32(57, 73, 88, 255) : new Color32(20, 115, 119, 255);
            _badgeLabel.text = mine ? "我" : "Po";
            _metadata.text = $"{post.Timestamp}   No.{post.Number}";
            _body.text = post.Body;
            _quote.gameObject.SetActive(post.Quote > 0);
            if (post.Quote > 0)
            {
                _quoteLabel.text = $">>No.{post.Quote}";
                _quote.onClick.AddListener(() => followQuote(post.Quote));
            }

            _attachment.gameObject.SetActive(post.Attachment != null);
            if (post.Attachment != null)
            {
                _thumbnail.sprite = post.Attachment;
                _attachment.onClick.AddListener(() => openAttachment(post.Attachment, post.AttachmentName));
            }
            enabled = false;
        }

        internal void Highlight()
        {
            _highlightUntil = Time.unscaledTime + 1.6f;
            _outline.color = QuoteHighlight;
            enabled = true;
        }

        private void Update()
        {
            if (Time.unscaledTime < _highlightUntil)
                return;

            _outline.color = _restOutline;
            enabled = false;
        }
    }
}
