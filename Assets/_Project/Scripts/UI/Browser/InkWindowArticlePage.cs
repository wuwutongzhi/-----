using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWWeb;

namespace DesktopGame
{
    public sealed class InkWindowArticlePage : WebPageView
    {
        private const string BlogAddress = "www.inkwindow.com/blog";

        [SerializeField] private CanvasGroup _input;
        [SerializeField] private Button _returnToIndex;
        [SerializeField] private TMP_Text _section;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _body;
        [SerializeField] private GameObject _articleImage;

        public override bool FillViewport => true;
        public override bool AllowOuterScroll => false;

        public override void OnPageEnter(WebPageContext context)
        {
            _input.interactable = false;
            var entry = context.Entry;
            _returnToIndex.onClick.AddListener(() => context.Navigate(BlogAddress));
            _title.text = entry.Title;
            _body.text = entry.Page.Body;
            _section.text = entry.Address switch
            {
                "www.inkwindow.com/essay/last-train" => "随笔",
                "www.inkwindow.com/making/night-light" => "制作札记",
                _ => "图像笔记"
            };
            _articleImage.SetActive(string.Equals(entry.Address, "www.inkwindow.com/image/window-light", StringComparison.Ordinal));
        }

        public override void OnPageActiveChanged(bool active) => _input.interactable = active;
    }
}
