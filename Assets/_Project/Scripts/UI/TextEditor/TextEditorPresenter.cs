using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/TextEditor")]
    public sealed class TextEditorPresenter : DesktopWindowPresenter<TextEditorView>
    {
        [Inject] private ComputerFileSystemStore _fileSystem;
        [Inject] private DesktopOsOverlayHost _osOverlay;
        [Inject] private DesktopBrowserService _browser;

        private string _activeFileId;
        private string _pendingSwitchFileId;

        public string CurrentTitle { get; private set; } = "文本编辑器";
        public event Action<string> TitleChanged;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.EnsureInputConfigured();
            View.HideSaveConfirmDialog();

            View.SaveShortcutPressed += OnSaveShortcutPressed;
            View.TextAreaRightClicked += OnTextAreaRightClicked;
            View.LinkClicked += OpenLink;
            View.CharacterTyped += OnCharacterTyped;
            if (View.SaveConfirmSaveButton != null)
                View.SaveConfirmSaveButton.onClick.AddListener(OnConfirmSaveAndContinue);
            if (View.SaveConfirmDiscardButton != null)
                View.SaveConfirmDiscardButton.onClick.AddListener(OnConfirmDiscardAndContinue);
            if (View.SaveConfirmCancelButton != null)
                View.SaveConfirmCancelButton.onClick.AddListener(OnConfirmCancel);

            if (_fileSystem != null)
                _fileSystem.Changed += OnFileSystemChanged;
        }

        protected override void OnAfterHide()
        {
            if (_fileSystem != null)
                _fileSystem.Changed -= OnFileSystemChanged;

            _osOverlay?.HideContextMenu();

            if (View != null)
            {
                View.HideSaveConfirmDialog();
                View.SaveShortcutPressed -= OnSaveShortcutPressed;
                View.TextAreaRightClicked -= OnTextAreaRightClicked;
                View.LinkClicked -= OpenLink;
                View.CharacterTyped -= OnCharacterTyped;
                if (View.SaveConfirmSaveButton != null)
                    View.SaveConfirmSaveButton.onClick.RemoveListener(OnConfirmSaveAndContinue);
                if (View.SaveConfirmDiscardButton != null)
                    View.SaveConfirmDiscardButton.onClick.RemoveListener(OnConfirmDiscardAndContinue);
                if (View.SaveConfirmCancelButton != null)
                    View.SaveConfirmCancelButton.onClick.RemoveListener(OnConfirmCancel);
            }

            _activeFileId = null;
            _pendingSwitchFileId = null;
            base.OnAfterHide();
        }

        public void OpenFile(string fileId)
        {
            if (View == null || _fileSystem == null || !_fileSystem.TryGetFile(fileId, out var file))
                return;
            if (file.Kind != ComputerFileKind.Text)
                return;

            if (_activeFileId == fileId)
            {
                Focus();
                return;
            }

            // If switching to another file while current file has unsaved edits, ask to save first
            if (!string.IsNullOrEmpty(_activeFileId) &&
                _activeFileId != fileId &&
                View.IsDirty)
            {
                _pendingSwitchFileId = fileId;
                View.ShowSaveConfirmDialog();
                Focus();
                return;
            }

            _pendingSwitchFileId = null;
            _activeFileId = file.Id;
            View.BindFile(file.Name, file.Content);
            SetWindowTitle(file.Name);
            Focus();
        }

        protected override void OnCloseButtonClicked()
        {
            if (View != null && View.IsDirty)
            {
                _pendingSwitchFileId = null;
                View.ShowSaveConfirmDialog();
                return;
            }

            Hide();
        }

        private void OnCharacterTyped()
        {
            WindowAudio?.Play(DesktopAudioKeys.UiKeystroke);
        }

        private void OnSaveShortcutPressed()
        {
            WindowAudio?.Play(DesktopAudioKeys.UiClick);
            SaveCurrentAsync(closeOrSwitchAfter: false).Forget();
        }

        private void OnConfirmSaveAndContinue()
        {
            SaveCurrentAsync(closeOrSwitchAfter: true).Forget();
        }

        private void OnConfirmDiscardAndContinue()
        {
            if (View != null)
                View.HideSaveConfirmDialog();

            if (!string.IsNullOrEmpty(_pendingSwitchFileId))
            {
                string nextId = _pendingSwitchFileId;
                _pendingSwitchFileId = null;
                _activeFileId = null;
                OpenFile(nextId);
            }
            else
            {
                Hide();
            }
        }

        private void OnConfirmCancel()
        {
            _pendingSwitchFileId = null;
            View?.HideSaveConfirmDialog();
        }

        private async UniTaskVoid SaveCurrentAsync(bool closeOrSwitchAfter)
        {
            if (View == null || _fileSystem == null || string.IsNullOrEmpty(_activeFileId))
                return;

            string textToSave = View.CurrentText;
            View.HideSaveConfirmDialog();
            if (_osOverlay != null)
                await _osOverlay.SaveAndCompileTextFileAsync(_activeFileId, textToSave);
            else
                await _fileSystem.UpdateFileTextAsync(_activeFileId, textToSave);

            if (View != null)
                View.MarkSaved(textToSave);

            if (!closeOrSwitchAfter)
                return;

            if (!string.IsNullOrEmpty(_pendingSwitchFileId))
            {
                string nextId = _pendingSwitchFileId;
                _pendingSwitchFileId = null;
                _activeFileId = null;
                OpenFile(nextId);
            }
            else
            {
                Hide();
            }
        }

        private void OnTextAreaRightClicked(Vector2 screenPos, string linkTarget)
        {
            if (_osOverlay == null || View == null)
                return;

            var options = new List<OsContextMenuOption>();
            if (!string.IsNullOrEmpty(linkTarget))
                options.Add(new OsContextMenuOption("打开链接", () => OpenLink(linkTarget)));
            if (View.HasSelection())
            {
                options.Add(new OsContextMenuOption("复制 (Ctrl+C)", View.CopySelection));
                options.Add(new OsContextMenuOption("剪切 (Ctrl+X)", View.CutSelection));
                options.Add(new OsContextMenuOption("删除", View.DeleteSelection, isDanger: true));
            }
            options.Add(new OsContextMenuOption("粘贴 (Ctrl+V)", View.PasteClipboard));
            options.Add(new OsContextMenuOption("全选 (Ctrl+A)", View.SelectAllText));
            options.Add(new OsContextMenuOption("保存 (Ctrl+S)", () => SaveCurrentAsync(closeOrSwitchAfter: false).Forget()));

            _osOverlay.ShowContextMenu(screenPos, options.ToArray());
        }

        private void OpenLink(string target)
        {
            _browser?.OpenInNewWindow(target);
        }

        private void OnFileSystemChanged()
        {
            if (View == null || _fileSystem == null || string.IsNullOrEmpty(_activeFileId))
                return;

            if (!_fileSystem.TryGetFile(_activeFileId, out var latest) || latest.Kind != ComputerFileKind.Text)
            {
                Hide();
                return;
            }

            View.UpdateFileName(latest.Name);
            SetWindowTitle(latest.Name);
        }

        private void SetWindowTitle(string title)
        {
            if (CurrentTitle == title)
                return;

            CurrentTitle = title;
            TitleChanged?.Invoke(title);
        }
    }
}
