using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWChat;
using static DesktopGame.QQChatUiFactory;

namespace DesktopGame
{
    internal sealed class QQConversationListView
    {
        private enum LeftMode { Chats, Search }

        private readonly QQChatUiFactory _ui;
        private readonly Action _prepareChannelSelection;
        private readonly Sprite _badgeCircleSprite;
        private readonly Button _navChatsButton;
        private readonly Image _navChatsIcon;
        private readonly Button _navSearchButton;
        private readonly Image _navSearchIcon;
        private readonly RectTransform _navIndicator;
        private readonly GameObject _chatsPanelRoot;
        private readonly RectTransform _channelListContent;
        private readonly GameObject _searchPanelRoot;
        private readonly TMP_InputField _searchInputField;
        private readonly RectTransform _searchResultsContent;
        private readonly List<GameObject> _spawnedChannels = new();
        private readonly List<GameObject> _spawnedSearchItems = new();

        private LeftMode _leftMode = LeftMode.Chats;
        private ChatService _service;
        private Action<ChatChannel> _addFriendHandler;

        internal QQConversationListView(QQChatUiFactory ui, Action prepareChannelSelection, Sprite badgeCircleSprite,
            Button navChatsButton, Image navChatsIcon, Button navSearchButton, Image navSearchIcon, RectTransform navIndicator,
            GameObject chatsPanelRoot, RectTransform channelListContent, GameObject searchPanelRoot,
            TMP_InputField searchInputField, RectTransform searchResultsContent)
        {
            _ui = ui;
            _prepareChannelSelection = prepareChannelSelection;
            _badgeCircleSprite = badgeCircleSprite;
            _navChatsButton = navChatsButton;
            _navChatsIcon = navChatsIcon;
            _navSearchButton = navSearchButton;
            _navSearchIcon = navSearchIcon;
            _navIndicator = navIndicator;
            _chatsPanelRoot = chatsPanelRoot;
            _channelListContent = channelListContent;
            _searchPanelRoot = searchPanelRoot;
            _searchInputField = searchInputField;
            _searchResultsContent = searchResultsContent;
        }

        internal void SetAddFriendHandler(Action<ChatChannel> handler) => _addFriendHandler = handler;

        internal void Bind(ChatService service)
        {
            _service = service;
            if (_navChatsButton != null)
                _navChatsButton.onClick.AddListener(ShowChatsTab);
            if (_navSearchButton != null)
                _navSearchButton.onClick.AddListener(ShowSearchTab);
            if (_searchInputField != null)
                _searchInputField.onValueChanged.AddListener(OnSearchQueryChanged);
            ApplyLeftMode(LeftMode.Chats);
        }

        internal void Unbind()
        {
            if (_navChatsButton != null)
                _navChatsButton.onClick.RemoveListener(ShowChatsTab);
            if (_navSearchButton != null)
                _navSearchButton.onClick.RemoveListener(ShowSearchTab);
            if (_searchInputField != null)
                _searchInputField.onValueChanged.RemoveListener(OnSearchQueryChanged);
            _ui.ClearList(_spawnedChannels);
            _ui.ClearList(_spawnedSearchItems);
            _service = null;
        }

        internal void Refresh()
        {
            if (_leftMode == LeftMode.Chats)
                RefreshChannelList();
            else
                RefreshSearchList();
        }

        private void ShowChatsTab()
        {
            ApplyLeftMode(LeftMode.Chats);
            RefreshChannelList();
        }

        private void ShowSearchTab()
        {
            if (_leftMode != LeftMode.Search && _searchInputField != null)
                _searchInputField.SetTextWithoutNotify(string.Empty);
            ApplyLeftMode(LeftMode.Search);
            RefreshSearchList();
            if (_searchInputField != null)
                _searchInputField.ActivateInputField();
        }

        private void ApplyLeftMode(LeftMode mode)
        {
            _leftMode = mode;
            if (_chatsPanelRoot != null) _chatsPanelRoot.SetActive(mode == LeftMode.Chats);
            if (_searchPanelRoot != null) _searchPanelRoot.SetActive(mode == LeftMode.Search);

            if (_navChatsIcon != null)
                _navChatsIcon.color = mode == LeftMode.Chats ? ChatAccent : SecondaryText;
            if (_navSearchIcon != null)
                _navSearchIcon.color = mode == LeftMode.Search ? ChatAccent : SecondaryText;

            if (_navIndicator != null)
            {
                var targetBtn = mode == LeftMode.Chats ? _navChatsButton : _navSearchButton;
                if (targetBtn != null)
                {
                    var btnRt = targetBtn.GetComponent<RectTransform>();
                    _navIndicator.anchoredPosition = new Vector2(_navIndicator.anchoredPosition.x, btnRt.anchoredPosition.y);
                }
            }
        }

        private void OnSearchQueryChanged(string _) => RefreshSearchList();

        private void RefreshSearchList()
        {
            _ui.ClearList(_spawnedSearchItems);
            var service = _service;
            if (service == null || _searchResultsContent == null) return;

            string query = _searchInputField != null ? _searchInputField.text : string.Empty;
            var channel = service.FindDirectChannelByAccountNumber(query);
            if (channel == null) return;

            bool added = service.IsChannelUnlocked(channel);
            var rowGo = new GameObject($"SearchItem_{channel.DisplayTitle}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rowGo.transform.SetParent(_searchResultsContent, false);
            var le = rowGo.GetComponent<LayoutElement>();
            le.preferredHeight = 72f;
            le.minHeight = 72f;
            ApplySliced(rowGo.GetComponent<Image>(), _ui.RoundedSprite, RowBackground, 5f);

            _ui.CreateAvatarWidget(rowGo.transform, channel, 46f, new Vector2(14f, 0f));

            var nameTmp = _ui.CreateTmp("Name", rowGo.transform, service.ResolveChannelTitle(channel), 15f, MainText, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            SetAnchors(nameTmp.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(72f, 0f), new Vector2(-86f, -8f));
            nameTmp.overflowMode = TextOverflowModes.Ellipsis;
            nameTmp.textWrappingMode = TextWrappingModes.NoWrap;

            var numberTmp = _ui.CreateTmp("Sub", rowGo.transform, channel.PrimaryContact.AccountNumber, 12.5f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            SetAnchors(numberTmp.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(72f, 8f), new Vector2(-86f, 0f));
            numberTmp.overflowMode = TextOverflowModes.Ellipsis;
            numberTmp.textWrappingMode = TextWrappingModes.NoWrap;

            var actionGo = new GameObject("ActionBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            actionGo.transform.SetParent(rowGo.transform, false);
            var aRt = actionGo.GetComponent<RectTransform>();
            aRt.anchorMin = new Vector2(1f, 0.5f);
            aRt.anchorMax = new Vector2(1f, 0.5f);
            aRt.pivot = new Vector2(1f, 0.5f);
            aRt.anchoredPosition = new Vector2(-12f, 0f);
            aRt.sizeDelta = new Vector2(68f, 30f);
            ApplySliced(actionGo.GetComponent<Image>(), _ui.RoundedSprite, added ? ControlBackground : ChatAccent, 10f);
            var btn = actionGo.GetComponent<Button>();
            ConfigureHoverTint(btn);
            btn.interactable = !added && _addFriendHandler != null;
            if (!added)
                btn.onClick.AddListener(() => _addFriendHandler?.Invoke(channel));

            var actionLabel = _ui.CreateTmp("Label", actionGo.transform, added ? "已添加" : "添加", 12.5f, added ? MainText : AeroTheme.TextOnAccent, FontStyles.Bold, TextAlignmentOptions.Center);
            Stretch(actionLabel.rectTransform, 4f, 2f);

            _spawnedSearchItems.Add(rowGo);
        }

        private void RefreshChannelList()
        {
            _ui.ClearList(_spawnedChannels);
            var service = _service;
            if (service == null || _channelListContent == null) return;

            var ordered = service.GetOrderedChannels();
            for (int i = 0; i < ordered.Count; i++)
            {
                var state = ordered[i];
                var ch = state.Channel;
                bool selected = service.OpenChannelId == ch.Id;

                var rowGo = new GameObject($"ChatItem_{ch.DisplayTitle}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                rowGo.transform.SetParent(_channelListContent, false);
                var le = rowGo.GetComponent<LayoutElement>();
                le.preferredHeight = 78f;
                le.minHeight = 78f;

                var bg = rowGo.GetComponent<Image>();
                ApplySliced(bg, _ui.RoundedSprite, selected ? SelectedRow : RowBackground, 5f);

                var btn = rowGo.GetComponent<Button>();
                ConfigureHoverTint(btn);

                string channelId = ch.Id;
                btn.onClick.AddListener(() =>
                {
                    _prepareChannelSelection();
                    service.OpenChannel(channelId);
                });

                var avContainer = _ui.CreateAvatarWidget(rowGo.transform, ch, 52f, new Vector2(15f, 0f));
                if (ch.Kind == ChatChannelKind.Direct && ch.PrimaryContact != null)
                    _ui.CreatePresenceDot(avContainer).color = service.IsChannelAvailable(ch) ? OnlineColor : OfflineColor;

                if (state.UnreadCount > 0 && !selected)
                    CreateUnreadBadge(rowGo.transform, state.UnreadCount);

                var nameTmp = _ui.CreateTmp("From", rowGo.transform, service.ResolveChannelTitle(ch), 15.5f, MainText, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
                SetAnchors(nameTmp.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(82f, 0f), new Vector2(-68f, -10f));
                nameTmp.overflowMode = TextOverflowModes.Ellipsis;
                nameTmp.textWrappingMode = TextWrappingModes.NoWrap;

                string timeText = !string.IsNullOrEmpty(state.LastTimestampText) ? state.LastTimestampText : string.Empty;
                var timeTmp = _ui.CreateTmp("Time", rowGo.transform, timeText, 13f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
                SetAnchors(timeTmp.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-66f, 0f), new Vector2(-14f, 0f));

                string preview = state.LastMessage != null ? state.LastMessage.PreviewSummary : "暂无消息";
                var prevTmp = _ui.CreateTmp("Message", rowGo.transform, preview, 13.5f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                SetAnchors(prevTmp.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(82f, 10f), new Vector2(-66f, 0f));
                prevTmp.overflowMode = TextOverflowModes.Ellipsis;
                prevTmp.textWrappingMode = TextWrappingModes.NoWrap;

                _spawnedChannels.Add(rowGo);
            }
        }

        private void CreateUnreadBadge(Transform row, int count)
        {
            var badge = new GameObject("UnreadBadge", typeof(RectTransform), typeof(Image));
            badge.transform.SetParent(row, false);
            var rect = badge.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-14f, -20f);
            rect.sizeDelta = new Vector2(count > 99 ? 30f : count > 9 ? 24f : 18f, 18f);
            var background = badge.GetComponent<Image>();
            ApplySliced(background, count > 9 ? _ui.RoundedSprite : _badgeCircleSprite, UnreadColor, 10f);
            background.raycastTarget = false;

            string text = count > 99 ? "99+" : count.ToString();
            var label = _ui.CreateTmp("Count", badge.transform, text, 11f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
        }
    }
}
