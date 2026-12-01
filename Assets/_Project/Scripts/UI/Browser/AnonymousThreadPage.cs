using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using VContainer;
using WWWeb;

namespace DesktopGame
{
    public sealed class AnonymousThreadPage : WebPageView
    {
        [SerializeField] private AnonymousThreadContent _content;
        [SerializeField] private TMP_Text _heading;
        [SerializeField] private ScrollRect _scroll;
        [SerializeField] private RectTransform _column;
        [SerializeField] private RectTransform _composer;
        [SerializeField] private RectTransform _posts;
        [SerializeField] private CanvasGroup _pageInput;
        [SerializeField] private AnonymousThreadPostView _postTemplate;
        [SerializeField] private TMP_InputField _reply;
        [SerializeField] private Button _send;
        [SerializeField] private CanvasGroup _preview;
        [SerializeField] private Image _previewImage;
        [SerializeField] private TMP_Text _previewName;
        [SerializeField] private Button _previewClose;
        [SerializeField] private Button _previewBackdrop;

        [Inject] private AnonymousThreadSession _session;

        private const float ColumnWidth = 602f;
        private readonly Dictionary<int, AnonymousThreadPostView> _cards = new();
        private int _shownReplies;
        private int _lastOriginalNumber;
        private GameObject _selectionBeforePreview;
        private bool _active;

        public override bool AllowOuterScroll => false;
        public override bool FillViewport => true;

        public override void OnPageEnter(WebPageContext context)
        {
            var original = _content.Posts[0];
            _heading.text = $"{_content.Board} / No.{original.Number}";
            foreach (var post in _content.Posts)
            {
                AddCard(post, string.Equals(post.Author, original.Author, StringComparison.Ordinal), false);
                _lastOriginalNumber = Mathf.Max(_lastOriginalNumber, post.Number);
            }

            _reply.characterLimit = AnonymousThreadSession.ReplyLimit;
            _send.onClick.AddListener(SendReply);
            _reply.onSubmit.AddListener(SubmitReply);
            _reply.onValueChanged.AddListener(RefreshSend);
            _previewClose.onClick.AddListener(ClosePreview);
            _previewBackdrop.onClick.AddListener(ClosePreview);
            _session.ReplyAdded += ShowReplies;
            ShowReplies();
            ResizeColumn();
            RefreshSend(_reply.text);
        }

        public override void OnPageActiveChanged(bool active)
        {
            _active = active;
            if (!active)
                ClosePreview();
            RefreshInput();
        }

        public override void OnPageExit()
        {
            _session.ReplyAdded -= ShowReplies;
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_column != null && _composer != null)
                ResizeColumn();
        }

        private void ResizeColumn()
        {
            float width = Mathf.Clamp(((RectTransform)transform).rect.width - 32f, 0f, ColumnWidth);
            _column.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            _composer.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        private void AddCard(AnonymousThreadPost post, bool originalPoster, bool mine)
        {
            var card = Instantiate(_postTemplate, _posts);
            card.Bind(post, originalPoster, mine, JumpToPost, ShowPreview);
            card.gameObject.SetActive(true);
            _cards.Add(post.Number, card);
        }

        private void ShowReplies()
        {
            var replies = _session.Replies;
            while (_shownReplies < replies.Count)
                AddCard(replies[_shownReplies++], false, true);
        }

        private void RefreshSend(string text) => _send.interactable = !string.IsNullOrWhiteSpace(text);
        private void SubmitReply(string text) => SendReply();

        private void SendReply()
        {
            string text = _reply.text.Trim();
            if (!_active || _preview.gameObject.activeSelf || text.Length == 0)
                return;

            _session.AddReply(_lastOriginalNumber, text);
            _reply.text = string.Empty;
            Canvas.ForceUpdateCanvases();
            _scroll.StopMovement();
            _scroll.verticalNormalizedPosition = 0f;
        }

        private void JumpToPost(int number)
        {
            if (!_cards.TryGetValue(number, out var card))
                return;

            Canvas.ForceUpdateCanvases();
            float travel = _scroll.content.rect.height - _scroll.viewport.rect.height;
            if (travel > 0f)
            {
                var cardBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(_scroll.content, card.transform);
                float top = _scroll.content.rect.yMax - cardBounds.max.y - 12f;
                _scroll.StopMovement();
                _scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(top / travel);
            }
            card.Highlight();
        }

        private void ShowPreview(Sprite sprite, string filename)
        {
            _selectionBeforePreview = EventSystem.current?.currentSelectedGameObject;
            _previewImage.sprite = sprite;
            _previewName.text = filename;
            _preview.gameObject.SetActive(true);
            RefreshInput();
            _previewClose.Select();
        }

        private void ClosePreview()
        {
            if (!_preview.gameObject.activeSelf)
                return;

            var events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject != null &&
                events.currentSelectedGameObject.transform.IsChildOf(_preview.transform))
            {
                events.SetSelectedGameObject(_active ? _selectionBeforePreview : null);
            }

            _preview.gameObject.SetActive(false);
            _selectionBeforePreview = null;
            RefreshInput();
        }

        private void RefreshInput()
        {
            bool previewOpen = _preview.gameObject.activeSelf;
            _pageInput.interactable = _active && !previewOpen;
            _pageInput.blocksRaycasts = !previewOpen;
        }

        private void Update()
        {
            if (_active && _preview.gameObject.activeSelf && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                ClosePreview();
        }
    }
}
