using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using WWWeb;

namespace DesktopGame
{
    public sealed class NewsSitePage : WebPageView
    {
        private const string IndexAddress = "desk.local/news/home";
        private const int MinGutter = 28;
        private const int MaxReadingWidth = 820;

        [SerializeField] private CanvasGroup _input;
        [SerializeField] private VerticalLayoutGroup _layout;
        [SerializeField] private Button _homeButton;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private Image _cover;
        [SerializeField] private TMP_Text _body;
        [SerializeField] private RectTransform _items;
        [SerializeField] private NewsSiteRow _rowTemplate;

        [Inject] private WebSiteCatalog _catalog;
        [Inject] private IWebExternalContext _webContext;

        public override void OnPageEnter(WebPageContext context)
        {
            _input.interactable = false;
            var page = context.Entry.Page;
            bool isIndex = string.Equals(context.Entry.Address, IndexAddress, StringComparison.OrdinalIgnoreCase);
            _title.text = isIndex ? "最新报道" : page.Title;
            _homeButton.gameObject.SetActive(!isIndex);
            _homeButton.onClick.AddListener(() => Open(context, IndexAddress));
            _body.gameObject.SetActive(!isIndex && !string.IsNullOrWhiteSpace(page.Body));
            _body.text = page.Body;

            Sprite cover = null;
            if (isIndex)
            {
                var visibleNews = _catalog.GetVisibleNews(_webContext);
                foreach (var news in visibleNews)
                {
                    if (news != null && !string.IsNullOrWhiteSpace(news.Target))
                        AddRow(context, news.Title, news.Target, news.Summary, news.Image);
                }
            }
            else
            {
                foreach (var news in _catalog.News)
                {
                    if (news?.Image != null && ReferenceEquals(_catalog.Resolve(news.Target).Page, page))
                    {
                        cover = news.Image;
                        break;
                    }
                }

                foreach (var link in page.Links)
                {
                    if (link != null && !string.IsNullOrWhiteSpace(link.Target))
                        AddRow(context, link.Label, link.Target);
                }
            }

            _cover.sprite = cover;
            _cover.gameObject.SetActive(cover != null);
            UpdateGutter();
        }

        public override void OnPageActiveChanged(bool active) => _input.interactable = active;

        private void AddRow(WebPageContext context, string title, string target, string summary = null, Sprite image = null)
        {
            var row = Instantiate(_rowTemplate, _items);
            row.Bind(title, summary, image, () => Open(context, target));
            row.gameObject.SetActive(true);
        }

        private static void Open(WebPageContext context, string target)
        {
            if (context.IsActive)
                context.Navigate(target);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_layout != null)
                UpdateGutter();
        }

        private void UpdateGutter()
        {
            float width = ((RectTransform)transform).rect.width;
            int gutter = Mathf.Max(MinGutter, Mathf.RoundToInt((width - MaxReadingWidth) * .5f));
            if (_layout.padding.left != gutter || _layout.padding.right != gutter)
                _layout.padding = new RectOffset(gutter, gutter, _layout.padding.top, _layout.padding.bottom);
        }
    }
}
