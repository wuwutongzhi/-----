using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VContainer;
using WWChat;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Desktop")]
    public sealed class DesktopPresenter : UIPagePresenter<DesktopView>
    {
        private const string FileRenameHint = "提示：修改后缀名（如 .txt / .story / .img）会改变文件的打开与呈现方式；改回原后缀可无损恢复。";

        [Inject] private IUIManager _ui;
        [Inject] private ISceneNavigator _scenes;
        [Inject] private DesktopSession _session;
        [Inject] private GameSaveManager _saveManager;
        [Inject] private ComputerFileSystemStore _fileSystem;
        [Inject] private DesktopOsOverlayHost _osOverlay;
        [Inject] private ChatService _chatService;

        private ComputerPresenter _computer;
        private BrowserPresenter _browser;
        private StagePresenter _stage;
        private ChatWindowPresenter _chat;
        private DesktopPetPresenter _pet;

        protected override void OnBeforeShow()
        {
            View.ResetDesktop();
            View.EnsureDesktopFolderUi();

            if (_osOverlay != null)
            {
                _osOverlay.SetVisualDefaults(View.PrimaryFont, View.FolderIconSprite, View.transform, View.FileIconSprite);
                _osOverlay.RegisterDesktopGridMapper(View.ScreenPointToDesktopGridCell);
            }

            View.Background.onClick.AddListener(OnDesktopBackgroundLeftClicked);
            View.DesktopBackgroundLeftClicked += OnDesktopBackgroundLeftClicked;
            View.DesktopBackgroundRightClicked += OnDesktopBackgroundRightClicked;
            View.BuiltInIconRightClicked += OnBuiltInIconRightClicked;

            View.Computer.onClick.AddListener(OpenComputer);
            View.Browser.onClick.AddListener(OpenBrowser);
            View.Pet.onClick.AddListener(OpenPet);
            if (View.Stage != null)
                View.Stage.onClick.AddListener(OpenStage);
            if (View.Game != null)
                View.Game.onClick.AddListener(OpenCombatGame);
            if (View.Chat != null)
                View.Chat.onClick.AddListener(OpenChat);
            View.Start.onClick.AddListener(View.ToggleMenu);
            if (View.Save != null)
                View.Save.onClick.AddListener(OpenSaveSlotPicker);
            if (View.SaveSlotClose != null)
                View.SaveSlotClose.onClick.AddListener(View.HideSaveSlotPanel);
            if (View.SaveSlotBackdrop != null)
                View.SaveSlotBackdrop.onClick.AddListener(View.HideSaveSlotPanel);
            View.Shutdown.onClick.AddListener(Shutdown);
            View.ComputerTask.onClick.AddListener(OpenComputer);
            View.BrowserTask.onClick.AddListener(OpenBrowser);
            if (View.StageTask != null)
                View.StageTask.onClick.AddListener(OpenStage);
            if (View.ChatTask != null)
                View.ChatTask.onClick.AddListener(OpenChat);

            if (_chatService != null)
            {
                _chatService.ChannelsChanged += RefreshChatUnread;
                RefreshChatUnread();
            }

            if (_saveManager != null)
            {
                _saveManager.SaveModeChanged += OnSaveStateChanged;
                _saveManager.DirtyStateChanged += OnSaveStateChanged;
                EnsureSaveSettingsAsync().Forget();
            }

            if (_fileSystem != null)
            {
                _fileSystem.Changed += RefreshDesktopItems;
                RefreshDesktopItems();
            }
        }

        protected override void OnAfterHide()
        {
            if (_saveManager != null)
            {
                _saveManager.SaveModeChanged -= OnSaveStateChanged;
                _saveManager.DirtyStateChanged -= OnSaveStateChanged;
            }

            if (_fileSystem != null)
                _fileSystem.Changed -= RefreshDesktopItems;
            if (_chatService != null)
                _chatService.ChannelsChanged -= RefreshChatUnread;

            if (_osOverlay != null)
            {
                _osOverlay.HideContextMenu();
                _osOverlay.HideRenameDialog();
                _osOverlay.RegisterDesktopGridMapper(null);
            }

            if (View == null)
                return;

            View.InputEnabled = true;
            View.ClearSaveSlotRows();
            View.ClearDesktopItems();
            View.Background.onClick.RemoveListener(OnDesktopBackgroundLeftClicked);
            View.DesktopBackgroundLeftClicked -= OnDesktopBackgroundLeftClicked;
            View.DesktopBackgroundRightClicked -= OnDesktopBackgroundRightClicked;
            View.BuiltInIconRightClicked -= OnBuiltInIconRightClicked;

            View.Computer.onClick.RemoveListener(OpenComputer);
            View.Browser.onClick.RemoveListener(OpenBrowser);
            View.Pet.onClick.RemoveListener(OpenPet);
            if (View.Stage != null)
                View.Stage.onClick.RemoveListener(OpenStage);
            if (View.Game != null)
                View.Game.onClick.RemoveListener(OpenCombatGame);
            if (View.Chat != null)
                View.Chat.onClick.RemoveListener(OpenChat);
            View.Start.onClick.RemoveListener(View.ToggleMenu);
            if (View.Save != null)
                View.Save.onClick.RemoveListener(OpenSaveSlotPicker);
            if (View.SaveSlotClose != null)
                View.SaveSlotClose.onClick.RemoveListener(View.HideSaveSlotPanel);
            if (View.SaveSlotBackdrop != null)
                View.SaveSlotBackdrop.onClick.RemoveListener(View.HideSaveSlotPanel);
            View.Shutdown.onClick.RemoveListener(Shutdown);
            View.ComputerTask.onClick.RemoveListener(OpenComputer);
            View.BrowserTask.onClick.RemoveListener(OpenBrowser);
            if (View.StageTask != null)
                View.StageTask.onClick.RemoveListener(OpenStage);
            if (View.ChatTask != null)
                View.ChatTask.onClick.RemoveListener(OpenChat);
        }

        private void OnDesktopBackgroundLeftClicked()
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();
        }

        private void OnDesktopBackgroundRightClicked(Vector2 screenPos)
        {
            View.CloseMenu();
            if (_osOverlay == null || _fileSystem == null)
                return;

            var (col, row, maxCols, maxRows) = View.ScreenPointToDesktopGridCell(screenPos);
            _osOverlay.ShowContextMenu(
                screenPos,
                new OsContextMenuOption("新建文件夹", () =>
                    _fileSystem.CreateFolderOnDesktopAsync(col, row, maxCols, maxRows).Forget()),
                new OsContextMenuOption("新建文本文档 (.txt)", () =>
                    _fileSystem.CreateTextFileOnDesktopAsync(col, row, maxCols, maxRows).Forget()));
        }

        private void OnBuiltInIconRightClicked(Button builtInButton, Vector2 screenPos)
        {
            View.CloseMenu();
            if (_osOverlay == null || builtInButton == null)
                return;

            Action openAction = null;
            if (builtInButton == View.Computer) openAction = OpenComputer;
            else if (builtInButton == View.Pet) openAction = OpenPet;
            else if (builtInButton == View.Browser) openAction = OpenBrowser;
            else if (builtInButton == View.Stage) openAction = OpenStage;
            else if (builtInButton == View.Game) openAction = OpenCombatGame;
            else if (builtInButton == View.Chat) openAction = OpenChat;

            if (openAction != null)
            {
                _osOverlay.ShowContextMenu(
                    screenPos,
                    new OsContextMenuOption("打开", openAction));
            }
        }

        private void RefreshDesktopItems()
        {
            if (View == null || _fileSystem == null)
                return;

            var desktopFolders = _fileSystem.GetDesktopFolders();
            var desktopFiles = _fileSystem.GetDesktopFiles();
            View.PopulateDesktopItems(
                desktopFolders,
                desktopFiles,
                _osOverlay != null ? _osOverlay.FolderSprite : null,
                _osOverlay != null ? _osOverlay.FileSprite : null,
                onFolderDoubleClicked: OpenComputerAtFolder,
                onFolderRightClicked: OnDesktopFolderRightClicked,
                onFolderDragBegin: OnDesktopFolderDragBegin,
                onFileDoubleClicked: OpenComputerAtFile,
                onFileRightClicked: OnDesktopFileRightClicked,
                onFileDragBegin: OnDesktopFileDragBegin,
                onItemDrag: OnDesktopItemDrag,
                onItemDragEnd: OnDesktopItemDragEnd);
        }

        private void OnDesktopFolderRightClicked(ComputerFolderEntry folder, Vector2 screenPos)
        {
            View.CloseMenu();
            if (_osOverlay == null || _fileSystem == null)
                return;

            string folderId = folder.Id;
            string folderName = folder.Name;
            _osOverlay.ShowContextMenu(
                screenPos,
                new OsContextMenuOption("打开", () => OpenComputerAtFolder(folderId)),
                new OsContextMenuOption("重命名", () =>
                    _osOverlay.ShowRenameDialog("重命名文件夹", folderName, newName =>
                    {
                        if (!string.IsNullOrWhiteSpace(newName))
                            _fileSystem.RenameFolderAsync(folderId, newName).Forget();
                    })),
                new OsContextMenuOption("删除", () => _fileSystem.DeleteFolderAsync(folderId).Forget(), isDanger: true));
        }

        private void OnDesktopFileRightClicked(ComputerFileEntry file, Vector2 screenPos)
        {
            View.CloseMenu();
            if (_osOverlay == null || _fileSystem == null)
                return;

            var captured = file;
            if (captured.IsBuiltIn)
            {
                _osOverlay.ShowContextMenu(
                    screenPos,
                    new OsContextMenuOption("打开", () => OpenComputerAtFile(captured.Id)),
                    new OsContextMenuOption("重命名 / 改后缀", () => RequestRenameDesktopFile(captured)));
                return;
            }

            _osOverlay.ShowContextMenu(
                screenPos,
                new OsContextMenuOption("打开", () => OpenComputerAtFile(captured.Id)),
                new OsContextMenuOption("重命名 / 改后缀", () => RequestRenameDesktopFile(captured)),
                new OsContextMenuOption("删除", () => _fileSystem.DeleteFileAsync(captured.Id).Forget(), isDanger: true));
        }

        private void RequestRenameDesktopFile(ComputerFileEntry file)
        {
            string fileId = file.Id;
            _osOverlay?.ShowRenameDialog(
                "重命名文件（可修改后缀）",
                file.Name,
                newFullName =>
                {
                    if (!string.IsNullOrWhiteSpace(newFullName))
                        _fileSystem.RenameFileAsync(fileId, newFullName).Forget();
                },
                selectBeforeExtension: true,
                hintText: FileRenameHint);
        }

        private void OnDesktopFolderDragBegin(ComputerFolderEntry folder, Sprite iconSprite, PointerEventData eventData)
        {
            View.CloseMenu();
            _osOverlay?.BeginFolderDrag(folder.Id, folder.Name, iconSprite, eventData);
        }

        private void OnDesktopFileDragBegin(ComputerFileEntry file, Sprite iconSprite, PointerEventData eventData)
        {
            View.CloseMenu();
            _osOverlay?.BeginFileDrag(file.Id, file.Name, iconSprite, eventData);
        }

        private void OnDesktopItemDrag(PointerEventData eventData) => _osOverlay?.UpdateFolderDrag(eventData);
        private void OnDesktopItemDragEnd(PointerEventData eventData) => _osOverlay?.EndFolderDrag(eventData);

        private async UniTaskVoid EnsureSaveSettingsAsync()
        {
            await _saveManager.EnsureSettingsLoadedAsync();
            RefreshSaveButton();
        }

        private void OnSaveStateChanged(bool _) => RefreshSaveButton();

        private void RefreshSaveButton()
        {
            if (View != null && _saveManager != null)
                View.UpdateSaveButtonState(_saveManager.IsAutoSave, _saveManager.HasUnsavedChanges);
        }

        private void OpenSaveSlotPicker() => OpenSaveSlotPickerAsync().Forget();

        private async UniTaskVoid OpenSaveSlotPickerAsync()
        {
            if (_saveManager == null)
                return;

            await _saveManager.EnsureSettingsLoadedAsync();
            if (View == null)
                return;

            View.ShowSaveSlotPanel(_saveManager.IsAutoSave);
            var slots = await _saveManager.GetManualSlotsStatusAsync();
            if (View != null)
                View.PopulateManualSaveSlots(slots, OnManualSlotSelected);
        }

        private void OnManualSlotSelected(int slotIndex) => SaveToSlotAsync(slotIndex).Forget();

        private async UniTaskVoid SaveToSlotAsync(int slotIndex)
        {
            if (_saveManager == null)
                return;

            var result = await _saveManager.SaveToManualSlotAsync(slotIndex);
            if (View == null)
                return;

            RefreshSaveButton();
            if (result.Success)
            {
                View.HideSaveSlotPanel();
                View.ShowToast($"已保存至 {GameSaveManager.GetManualSlotTitle(slotIndex)} ✓");
            }
            else
            {
                View.ShowToast($"存档失败：{result.Message}");
            }
        }

        private void OpenComputer()
        {
            View.CloseMenu();
            if (_computer != null)
            {
                _computer.Restore();
                return;
            }

            _computer = _ui.Overlay<ComputerPresenter>()
                .OnAfterShow(_ => View.SetComputerOpen(true))
                .OnAfterHide(_ => ComputerClosed())
                .OnShowFailed(_ => ComputerClosed());
        }

        private void OpenComputerAtFolder(string folderId)
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();

            if (_computer != null)
            {
                _computer.Restore();
                _computer.OpenFolder(folderId);
                return;
            }

            _computer = _ui.Overlay<ComputerPresenter>()
                .OnAfterShow(presenter =>
                {
                    View.SetComputerOpen(true);
                    presenter.OpenFolder(folderId);
                })
                .OnAfterHide(_ => ComputerClosed())
                .OnShowFailed(_ => ComputerClosed());
        }

        private void OpenComputerAtFile(string fileId)
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();

            if (_computer != null)
            {
                _computer.Restore();
                _computer.OpenFileById(fileId);
                return;
            }

            _computer = _ui.Overlay<ComputerPresenter>()
                .OnAfterShow(presenter =>
                {
                    View.SetComputerOpen(true);
                    presenter.OpenFileById(fileId);
                })
                .OnAfterHide(_ => ComputerClosed())
                .OnShowFailed(_ => ComputerClosed());
        }

        private void OpenBrowser()
        {
            View.CloseMenu();
            if (_browser != null)
            {
                _browser.Restore();
                return;
            }

            _browser = _ui.Overlay<BrowserPresenter>()
                .OnAfterShow(_ => View.SetBrowserOpen(true))
                .OnAfterHide(_ => BrowserClosed())
                .OnShowFailed(_ => BrowserClosed());
        }

        private void OpenStage()
        {
            View.CloseMenu();
            if (_stage != null)
            {
                _stage.Restore();
                return;
            }

            _stage = _ui.Overlay<StagePresenter>()
                .OnAfterShow(_ => View.SetStageOpen(true))
                .OnAfterHide(_ => StageClosed())
                .OnShowFailed(_ => StageClosed());
        }

        private void OpenChat()
        {
            View.CloseMenu();
            if (_chat != null)
            {
                _chat.Restore();
                return;
            }

            _chat = _ui.Overlay<ChatWindowPresenter>()
                .OnAfterShow(_ => View.SetChatOpen(true))
                .OnAfterHide(_ => ChatClosed())
                .OnShowFailed(_ => ChatClosed());
        }

        private void ChatClosed()
        {
            _chat = null;
            View.SetChatOpen(false);
            RefreshChatUnread();
        }

        private void RefreshChatUnread()
        {
            if (View != null && _chatService != null)
                View.SetChatUnreadCount(_chatService.TotalUnreadCount);
        }

        private void OpenPet()
        {
            View.CloseMenu();
            if (_pet != null)
            {
                _pet.Greet();
                return;
            }

            _pet = _ui.Overlay<DesktopPetPresenter>()
                .OnAfterHide(_ => _pet = null)
                .OnShowFailed(_ => _pet = null);
        }

        private void ComputerClosed()
        {
            _computer = null;
            View.SetComputerOpen(false);
        }

        private void BrowserClosed()
        {
            _browser = null;
            View.SetBrowserOpen(false);
        }

        private void StageClosed()
        {
            _stage = null;
            View.SetStageOpen(false);
        }

        private void OpenCombatGame() => OpenCombatGameAsync().Forget();

        private async UniTaskVoid OpenCombatGameAsync()
        {
            if (_scenes.IsLoading)
                return;

            View.CloseMenu();
            View.HideSaveSlotPanel();
            View.InputEnabled = false;
            _pet?.Hide();
            _stage?.Hide();
            _chat?.Hide();
            try
            {
                await _scenes.LoadCombatGameAsync();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (View != null)
                    View.InputEnabled = true;
            }
        }

        private void Shutdown() => ShutdownAsync().Forget();

        private async UniTaskVoid ShutdownAsync()
        {
            if (_scenes.IsLoading)
                return;

            View.CloseMenu();
            View.HideSaveSlotPanel();
            View.InputEnabled = false;
            _pet?.Hide();
            _stage?.Hide();
            _chat?.Hide();
            try
            {
                await _scenes.LoadMainMenuAsync();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (View != null)
                    View.InputEnabled = true;
            }
        }
    }
}
