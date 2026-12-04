using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWChat;
using static DesktopGame.QQChatUiFactory;

namespace DesktopGame
{
    internal sealed class QQMessageComposer
    {
        private readonly QQChatUiFactory _ui;
        private readonly QQMessageListView _messages;
        private readonly Action<string> _showToast;
        private readonly GameObject _replyPopupRoot;
        private readonly RectTransform _choicesContainer;
        private readonly Button _replyPopupCloseButton;
        private readonly Button _emojiToggleButton;
        private readonly GameObject _stampTrayRoot;
        private readonly RectTransform _stampTrayContent;
        private readonly TMP_InputField _messageInputField;
        private readonly TMP_Text _inputPlaceholderText;
        private readonly List<GameObject> _spawnedChoices = new();
        private readonly List<GameObject> _spawnedStamps = new();

        private ChatService _service;
        private bool _stampTrayOpen;
        private bool _replyPopupOpen;
        private bool _lastFooterShowTray;
        private bool _lastFooterShowReply;
        private object _lastChoiceSignature;

        internal QQMessageComposer(QQChatUiFactory ui, QQMessageListView messages, Action<string> showToast,
            GameObject replyPopupRoot, RectTransform choicesContainer, Button replyPopupCloseButton, Button emojiToggleButton,
            GameObject stampTrayRoot, RectTransform stampTrayContent, TMP_InputField messageInputField, TMP_Text inputPlaceholderText)
        {
            _ui = ui;
            _messages = messages;
            _showToast = showToast;
            _replyPopupRoot = replyPopupRoot;
            _choicesContainer = choicesContainer;
            _replyPopupCloseButton = replyPopupCloseButton;
            _emojiToggleButton = emojiToggleButton;
            _stampTrayRoot = stampTrayRoot;
            _stampTrayContent = stampTrayContent;
            _messageInputField = messageInputField;
            _inputPlaceholderText = inputPlaceholderText;
        }

        internal void Bind(ChatService service)
        {
            _service = service;
            if (_replyPopupRoot != null) _replyPopupRoot.SetActive(false);
            if (_stampTrayRoot != null) _stampTrayRoot.SetActive(false);
            if (_emojiToggleButton != null)
                _emojiToggleButton.onClick.AddListener(ToggleStampTray);
            if (_replyPopupCloseButton != null)
                _replyPopupCloseButton.onClick.AddListener(CloseReplyPopup);
            if (_messageInputField != null)
            {
                _messageInputField.onValueChanged.AddListener(OnInputValueChanged);
                _messageInputField.onSubmit.AddListener(OnInputSubmit);
                _messageInputField.onSelect.AddListener(OnInputSelected);
            }
        }

        internal void Unbind()
        {
            if (_emojiToggleButton != null)
                _emojiToggleButton.onClick.RemoveListener(ToggleStampTray);
            if (_replyPopupCloseButton != null)
                _replyPopupCloseButton.onClick.RemoveListener(CloseReplyPopup);
            if (_messageInputField != null)
            {
                _messageInputField.onValueChanged.RemoveListener(OnInputValueChanged);
                _messageInputField.onSubmit.RemoveListener(OnInputSubmit);
                _messageInputField.onSelect.RemoveListener(OnInputSelected);
            }
            _service = null;
            _replyPopupOpen = false;
            _stampTrayOpen = false;
            _lastChoiceSignature = null;
            RefreshFooter(null);
        }

        internal void PrepareChannelSelection()
        {
            _replyPopupOpen = false;
            _stampTrayOpen = false;
            if (_messageInputField != null)
                _messageInputField.SetTextWithoutNotify(string.Empty);
        }

        internal bool RefreshForChannel(ChatChannelState state, bool switched)
        {
            if (switched)
                _lastChoiceSignature = null;
            if (state.WaitMode != ChatWaitMode.WaitingForChoice)
                _replyPopupOpen = false;
            return RefreshFooter(state);
        }

        private void OnInputSelected(string _)
        {
            var service = _service;
            var open = service?.OpenChannelState;
            if (open == null || !service.IsChannelAvailable(open.Channel) || _replyPopupOpen) return;
            if (open.WaitMode == ChatWaitMode.WaitingForChoice && open.ActiveChoices.Count > 0)
            {
                _stampTrayOpen = false;
                _replyPopupOpen = true;
                bool wasNearBottom = _messages.IsNearBottom();
                if (RefreshFooter(open) && wasNearBottom)
                    _messages.RequestScrollToBottom();
            }
        }

        private void ToggleStampTray()
        {
            bool wasNearBottom = _messages.IsNearBottom();
            _stampTrayOpen = !_stampTrayOpen;
            var openState = _service?.OpenChannelState;
            if (_stampTrayOpen)
                _replyPopupOpen = false;
            else if (openState != null && openState.WaitMode == ChatWaitMode.WaitingForChoice && openState.ActiveChoices.Count > 0)
                _replyPopupOpen = true; // closing the tray brings the pending choices back
            bool footerChanged = RefreshFooter(openState);
            if (wasNearBottom && footerChanged)
                _messages.RequestScrollToBottom();
        }

        private void CloseReplyPopup()
        {
            _replyPopupOpen = false;
            RefreshFooter(_service?.OpenChannelState);
        }

        private static bool IsReplySlashCommand(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            return string.Equals(s, "/reply", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(s, "/replay", StringComparison.OrdinalIgnoreCase);
        }

        private void OnInputValueChanged(string value)
        {
            var service = _service;
            var open = service?.OpenChannelState;
            if (open == null || !service.IsChannelAvailable(open.Channel)) return;

            if (IsReplySlashCommand(value))
            {
                if (open.WaitMode == ChatWaitMode.WaitingForChoice && open.ActiveChoices.Count > 0)
                {
                    _stampTrayOpen = false;
                    _replyPopupOpen = true;
                    bool wasNearBottom = _messages.IsNearBottom();
                    if (RefreshFooter(open) && wasNearBottom)
                        _messages.RequestScrollToBottom();
                }
            }
        }

        private void OnInputSubmit(string _)
        {
            var service = _service;
            var open = service?.OpenChannelState;
            if (open == null || !service.IsChannelAvailable(open.Channel)) return;

            string text = _messageInputField != null ? _messageInputField.text.Trim() : string.Empty;

            if (IsReplySlashCommand(text))
            {
                if (_messageInputField != null)
                    _messageInputField.SetTextWithoutNotify(string.Empty);

                if (open.WaitMode == ChatWaitMode.WaitingForChoice && open.ActiveChoices.Count > 0)
                {
                    _stampTrayOpen = false;
                    _replyPopupOpen = true;
                    bool wasNearBottom = _messages.IsNearBottom();
                    if (RefreshFooter(open) && wasNearBottom)
                        _messages.RequestScrollToBottom();
                }
                else
                {
                    _replyPopupOpen = false;
                    RefreshFooter(open);
                    _showToast("当前没有可选回复");
                }
                return;
            }

            if (string.IsNullOrEmpty(text)) return;

            if (open.WaitMode == ChatWaitMode.WaitingForChoice)
            {
                for (int i = 0; i < open.ActiveChoices.Count; i++)
                {
                    var opt = open.ActiveChoices[i];
                    string label = service.ResolveChoiceLabel(open, opt);
                    if (string.Equals(text, label, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_messageInputField != null) _messageInputField.SetTextWithoutNotify(string.Empty);
                        _replyPopupOpen = false;
                        _messages.FollowOnNextRefresh();
                        service.SubmitChoice(open.Channel.Id, opt.Id);
                        return;
                    }
                }
                _replyPopupOpen = true;
                RefreshFooter(open);
                _showToast("请从弹出的回复中选择一条");
            }
            else
            {
                _showToast("点击输入框左侧的表情按钮发送表情");
            }
        }

        private bool RefreshFooter(ChatChannelState state)
        {
            _ui.ClearList(_spawnedChoices);
            _ui.ClearList(_spawnedStamps);

            var service = _service;
            if (service == null || state == null)
            {
                if (_replyPopupRoot != null) _replyPopupRoot.SetActive(false);
                if (_stampTrayRoot != null) _stampTrayRoot.SetActive(false);
                bool changed = _lastFooterShowReply || _lastFooterShowTray;
                _lastFooterShowReply = false;
                _lastFooterShowTray = false;
                return changed;
            }

            bool available = service.IsChannelAvailable(state.Channel);
            if (_messageInputField != null)
                _messageInputField.interactable = available;
            if (!available)
            {
                _replyPopupOpen = false;
                _stampTrayOpen = false;
            }

            bool hasChoices = available && state.WaitMode == ChatWaitMode.WaitingForChoice && state.ActiveChoices.Count > 0;

            // No more "/reply" gate: when a new set of choices arrives, pop them up automatically.
            object choiceSignature = hasChoices ? state.ActiveChoices[0] : null;
            if (!ReferenceEquals(choiceSignature, _lastChoiceSignature))
            {
                _lastChoiceSignature = choiceSignature;
                if (hasChoices && !_stampTrayOpen)
                    _replyPopupOpen = true;
            }

            bool showReplyPopup = hasChoices && _replyPopupOpen;
            if (_replyPopupRoot != null) _replyPopupRoot.SetActive(showReplyPopup);

            if (showReplyPopup && _choicesContainer != null)
            {
                for (int i = 0; i < state.ActiveChoices.Count; i++)
                {
                    var opt = state.ActiveChoices[i];
                    string optId = opt.Id;

                    var btnGo = new GameObject($"StoryTellerChoice_{i}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                    btnGo.transform.SetParent(_choicesContainer, false);
                    var le = btnGo.GetComponent<LayoutElement>();
                    le.preferredHeight = 36f;
                    le.minHeight = 36f;

                    ApplySliced(btnGo.GetComponent<Image>(), _ui.RoundedSprite, ControlBackground, 10f);
                    var btn = btnGo.GetComponent<Button>();
                    ConfigureHoverTint(btn);
                    btn.onClick.AddListener(() =>
                    {
                        _replyPopupOpen = false;
                        if (_messageInputField != null) _messageInputField.SetTextWithoutNotify(string.Empty);
                        _messages.FollowOnNextRefresh();
                        service.SubmitChoice(state.Channel.Id, optId);
                    });

                    var lbl = _ui.CreateTmp("Text", btnGo.transform, service.ResolveChoiceLabel(state, opt), 14f, MainText, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                    Stretch(lbl.rectTransform, 14f, 4f);
                    _spawnedChoices.Add(btnGo);
                }
            }

            bool waitingStamp = state.WaitMode == ChatWaitMode.WaitingForStamp;
            bool allowStamp = service.CanSubmitStamp(state);
            bool showTray = allowStamp && (waitingStamp || _stampTrayOpen);

            if (_stampTrayRoot != null) _stampTrayRoot.SetActive(showTray);
            if (_emojiToggleButton != null) _emojiToggleButton.interactable = allowStamp;

            if (_inputPlaceholderText != null)
            {
                _inputPlaceholderText.text = !available ? "对方暂时离线" : hasChoices
                    ? (showReplyPopup ? "从上方选择一个回复，或点击表情发送…" : "点击这里选择回复…")
                    : waitingStamp ? "对方在等你回个表情…" : "发个表情吧…";
            }

            if (showTray && _stampTrayContent != null)
            {
                var stamps = state.RestrictsReplyStamps ? state.AllowedStamps : service.GetUnlockedStamps();
                for (int i = 0; i < stamps.Count; i++)
                {
                    var stamp = stamps[i];
                    var sGo = new GameObject($"Stamp_{stamp.Label}", typeof(RectTransform), typeof(Image), typeof(Button));
                    sGo.transform.SetParent(_stampTrayContent, false);
                    ApplySliced(sGo.GetComponent<Image>(), _ui.RoundedSprite, RowBackground, 6f);
                    var btn = sGo.GetComponent<Button>();
                    ConfigureHoverTint(btn);

                    var captured = stamp;
                    btn.onClick.AddListener(() =>
                    {
                        _stampTrayOpen = false;
                        _messages.FollowOnNextRefresh();
                        if (!service.SubmitStamp(state.Channel.Id, captured))
                        {
                            _showToast("现在还不能发送这个表情");
                            RefreshFooter(state);
                        }
                    });

                    var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                    iconGo.transform.SetParent(sGo.transform, false);
                    SetAnchors(iconGo.GetComponent<RectTransform>(), new Vector2(0.12f, 0.28f), new Vector2(0.88f, 0.94f), Vector2.zero, Vector2.zero);
                    var iImg = iconGo.GetComponent<Image>();
                    iImg.sprite = stamp.Sprite;
                    iImg.preserveAspect = true;

                    var sLbl = _ui.CreateTmp("Label", sGo.transform, service.ResolveStampLabel(stamp), 12f, MainText, FontStyles.Normal, TextAlignmentOptions.Center);
                    SetAnchors(sLbl.rectTransform, Vector2.zero, new Vector2(1f, 0.28f), Vector2.zero, Vector2.zero);
                    _spawnedStamps.Add(sGo);
                }
            }

            bool layoutChanged = showReplyPopup != _lastFooterShowReply || showTray != _lastFooterShowTray;
            _lastFooterShowReply = showReplyPopup;
            _lastFooterShowTray = showTray;
            return layoutChanged;
        }
    }
}
