using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VContainer;
using WWAudio;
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
        [Inject] private PetWorldStage _petStage;
        [Inject] private IObjectResolver _resolver;

        private IAudioService _audio;
        private DesktopThemeConfig _theme;
        private int _lastChatUnreadCount;

        private ComputerPresenter _computer;
        private BrowserPresenter _browser;
        private StagePresenter _stage;
        private ChatWindowPresenter _chat;
        private DesktopPetPresenter _pet;
        private TextEditorPresenter _textEditor;
        private ImageViewerPresenter _imageViewer;
        private VideoViewerPresenter _videoViewer;

        protected override void OnBeforeShow()
        {
            if (_resolver != null)
            {
                if (_audio == null && _resolver.TryResolve(typeof(IAudioService), out var audioObj))
                    _audio = audioObj as IAudioService;
                if (_theme == null && _resolver.TryResolve(typeof(DesktopThemeConfig), out var themeObj))
                    _theme = themeObj as DesktopThemeConfig;
            }

            View.SetTheme(_theme);
            View.ResetDesktop();
            View.EnsureDesktopFolderUi();

            if (_osOverlay != null)
            {
                _osOverlay.SetVisualDefaults(View.PrimaryFont, View.FolderIconSprite, View.transform, View.FileIconSprite);
                _osOverlay.RegisterDesktopGridMapper(View.ScreenPointToDesktopGridCell);
                _osOverlay.RegisterToastNotifier(msg => View?.ShowToast(msg));
                _osOverlay.RegisterFileWindowOpeners(OpenTextEditor, OpenImageViewer, OpenVideoViewer);
                _osOverlay.RegisterFolderOpener(OpenComputerAtFolder);
                _osOverlay.AddImageResolver(ResolveChatImageSprite);
                _osOverlay.RegisterPetFeedHandlers(
                    isPetSummonedProvider: () => _petStage != null && _petStage.IsSummoned,
                    petHitTester: screenPos => _petStage != null && _petStage.HitTestScreenPoint(screenPos),
                    onArchiveFedToPet: OnArchiveFedToPet,
                    onNonArchiveRejectedByPet: OnNonArchiveRejectedByPet);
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
            if (View.Gallery != null)
                View.Gallery.onClick.AddListener(OpenGalleryLibrary);
            if (View.Video != null)
                View.Video.onClick.AddListener(OpenVideoLibrary);
            View.Start.onClick.AddListener(OnStartButtonClicked);
            if (View.Save != null)
                View.Save.onClick.AddListener(OpenSaveSlotPicker);
            if (View.SaveSlotClose != null)
                View.SaveSlotClose.onClick.AddListener(OnSaveSlotPanelClosed);
            if (View.SaveSlotBackdrop != null)
                View.SaveSlotBackdrop.onClick.AddListener(OnSaveSlotPanelClosed);
            View.Shutdown.onClick.AddListener(Shutdown);
            View.ComputerTask.onClick.AddListener(OpenComputer);
            View.BrowserTask.onClick.AddListener(OpenBrowser);
            if (View.StageTask != null)
                View.StageTask.onClick.AddListener(OpenStage);
            if (View.ChatTask != null)
                View.ChatTask.onClick.AddListener(OpenChat);
            if (View.GalleryTask != null)
                View.GalleryTask.onClick.AddListener(OpenGalleryLibrary);
            if (View.VideoTask != null)
                View.VideoTask.onClick.AddListener(OpenVideoLibrary);

            if (_chatService != null)
            {
                _lastChatUnreadCount = _chatService.TotalUnreadCount;
                _chatService.ChannelsChanged += OnChatChannelsChanged;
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
                _chatService.ChannelsChanged -= OnChatChannelsChanged;

            if (_osOverlay != null)
            {
                _osOverlay.HideContextMenu();
                _osOverlay.HideRenameDialog();
                _osOverlay.HideFolderPicker();
                _osOverlay.RegisterDesktopGridMapper(null);
                _osOverlay.RegisterToastNotifier(null);
                _osOverlay.RegisterFileWindowOpeners(null, null, null);
                _osOverlay.RegisterFolderOpener(null);
                _osOverlay.RemoveImageResolver(ResolveChatImageSprite);
                _osOverlay.RegisterPetFeedHandlers(null, null, null, null);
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
            if (View.Gallery != null)
                View.Gallery.onClick.RemoveListener(OpenGalleryLibrary);
            if (View.Video != null)
                View.Video.onClick.RemoveListener(OpenVideoLibrary);
            View.Start.onClick.RemoveListener(OnStartButtonClicked);
            if (View.Save != null)
                View.Save.onClick.RemoveListener(OpenSaveSlotPicker);
            if (View.SaveSlotClose != null)
                View.SaveSlotClose.onClick.RemoveListener(OnSaveSlotPanelClosed);
            if (View.SaveSlotBackdrop != null)
                View.SaveSlotBackdrop.onClick.RemoveListener(OnSaveSlotPanelClosed);
            View.Shutdown.onClick.RemoveListener(Shutdown);
            View.ComputerTask.onClick.RemoveListener(OpenComputer);
            View.BrowserTask.onClick.RemoveListener(OpenBrowser);
            if (View.StageTask != null)
                View.StageTask.onClick.RemoveListener(OpenStage);
            if (View.ChatTask != null)
                View.ChatTask.onClick.RemoveListener(OpenChat);
            if (View.GalleryTask != null)
                View.GalleryTask.onClick.RemoveListener(OpenGalleryLibrary);
            if (View.VideoTask != null)
                View.VideoTask.onClick.RemoveListener(OpenVideoLibrary);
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
            else if (builtInButton == View.Gallery) openAction = OpenGalleryLibrary;
            else if (builtInButton == View.Video) openAction = OpenVideoLibrary;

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
                onItemDragEnd: OnDesktopItemDragEnd,
                resolveFileVisualStyle: file => _osOverlay != null ? _osOverlay.ResolveFileVisualStyle(file) : default);
        }

        private void OnDesktopFolderRightClicked(ComputerFolderEntry folder, Vector2 screenPos)
        {
            View.CloseMenu();
            if (_osOverlay == null || _fileSystem == null)
                return;

            var capturedFolder = folder;
            string folderId = folder.Id;
            string folderName = folder.Name;
            _osOverlay.ShowContextMenu(
                screenPos,
                new OsContextMenuOption("打开", () => OpenComputerAtFolder(folderId)),
                new OsContextMenuOption("打包为压缩包 (.zip)", () => _osOverlay.PackFolder(capturedFolder, screenPos)),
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
            var options = new System.Collections.Generic.List<OsContextMenuOption>
            {
                new("打开", () => OpenComputerAtFile(captured.Id))
            };

            if (captured.Kind == ComputerFileKind.Archive && _osOverlay.IsPetSummoned)
                options.Add(new OsContextMenuOption("喂给桌宠", () => _osOverlay.FeedArchiveById(captured.Id)));

            options.Add(new OsContextMenuOption("重命名 / 改后缀", () => RequestRenameDesktopFile(captured)));
            if (!captured.IsBuiltIn)
                options.Add(new OsContextMenuOption("删除", () => _fileSystem.DeleteFileAsync(captured.Id).Forget(), isDanger: true));

            _osOverlay.ShowContextMenu(screenPos, options.ToArray());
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
            _osOverlay?.BeginFileDrag(file.Id, file.Name, iconSprite, eventData, file.Kind);
        }

        private void OnArchiveFedToPet(string fileId)
        {
            if (_fileSystem == null || !_fileSystem.TryGetFile(fileId, out var file))
                return;
            if (file.Kind != ComputerFileKind.Archive)
            {
                OnNonArchiveRejectedByPet(fileId, DraggedItemKind.File);
                return;
            }

            var craftDb = _osOverlay?.CraftDatabase;
            var craftRecipe = craftDb != null ? craftDb.GetRecipeById(file.PackRecipeId) : null;
            var craftPayload = craftRecipe != null ? craftRecipe.GetPayload<DesktopPackRecipePayload>() : null;

            bool consume = craftPayload == null || craftPayload.ConsumeArchiveOnFeed;
            string speech = craftPayload != null && !string.IsNullOrWhiteSpace(craftPayload.PetSpeechLine)
                ? craftPayload.PetSpeechLine
                : "收到你打包好的压缩包啦，谢谢你！";
            string bodyClip = craftPayload != null
                ? craftPayload.PetBodyClipId
                : VivianCharacterController.BodyHappyId;
            string facialClip = craftPayload != null
                ? craftPayload.PetFacialClipId
                : VivianCharacterController.FacialHappyId;

            if (consume)
                _fileSystem.DeleteFileAsync(file.Id).Forget();

            _pet?.ReceiveArchiveGift(speech, bodyClip, facialClip);
            if (_osOverlay != null)
                _osOverlay.Notify("投喂成功", $"已将「{file.Name}」喂给桌宠薇薇安 ✓", DesktopNotificationKind.Success);
            else
                View?.ShowToast($"已将「{file.Name}」喂给桌宠薇薇安 ✓");
        }

        private void OnNonArchiveRejectedByPet(string _, DraggedItemKind __)
        {
            const string speech = "唔…我只能接收打包好的压缩包 (.zip) 哦，先把符合条件的素材放进文件夹打包吧~";

            _pet?.ReactToRejectedFile(speech);
            if (_osOverlay != null)
                _osOverlay.Notify("无法投喂", "只有打包后的压缩包 (.zip) 才能喂给桌宠！", DesktopNotificationKind.Error);
            else
                View?.ShowToast("只有打包后的压缩包 (.zip) 才能喂给桌宠！");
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
                if (_osOverlay != null)
                    _osOverlay.Notify("存档完成", $"已保存至 {GameSaveManager.GetManualSlotTitle(slotIndex)} ✓", DesktopNotificationKind.Success);
                else
                    View.ShowToast($"已保存至 {GameSaveManager.GetManualSlotTitle(slotIndex)} ✓");
            }
            else
            {
                if (_osOverlay != null)
                    _osOverlay.Notify("存档失败", result.Message, DesktopNotificationKind.Error);
                else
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

        private void OpenTextEditor(string fileId)
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();

            if (_textEditor != null)
            {
                _textEditor.Restore();
                _textEditor.OpenFile(fileId);
                return;
            }

            _textEditor = _ui.Overlay<TextEditorPresenter>()
                .OnAfterShow(presenter => presenter.OpenFile(fileId))
                .OnAfterHide(_ => _textEditor = null)
                .OnShowFailed(_ => _textEditor = null);
        }

        private void OpenGalleryLibrary()
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();

            if (_imageViewer != null)
            {
                _imageViewer.Restore();
                _imageViewer.OpenLibrary();
                return;
            }

            _imageViewer = _ui.Overlay<ImageViewerPresenter>()
                .OnAfterShow(presenter =>
                {
                    View.SetGalleryOpen(true);
                    presenter.OpenLibrary();
                })
                .OnAfterHide(_ => GalleryClosed())
                .OnShowFailed(_ => GalleryClosed());
        }

        private void OpenImageViewer(string fileId)
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();

            if (_imageViewer != null)
            {
                _imageViewer.Restore();
                _imageViewer.OpenFile(fileId);
                return;
            }

            _imageViewer = _ui.Overlay<ImageViewerPresenter>()
                .OnAfterShow(presenter =>
                {
                    View.SetGalleryOpen(true);
                    presenter.OpenFile(fileId);
                })
                .OnAfterHide(_ => GalleryClosed())
                .OnShowFailed(_ => GalleryClosed());
        }

        private void GalleryClosed()
        {
            _imageViewer = null;
            View?.SetGalleryOpen(false);
        }

        private void OpenVideoLibrary()
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();

            if (_videoViewer != null)
            {
                _videoViewer.Restore();
                _videoViewer.OpenLibrary();
                return;
            }

            _videoViewer = _ui.Overlay<VideoViewerPresenter>()
                .OnAfterShow(presenter =>
                {
                    View.SetVideoOpen(true);
                    presenter.OpenLibrary();
                })
                .OnAfterHide(_ => VideoClosed())
                .OnShowFailed(_ => VideoClosed());
        }

        private void OpenVideoViewer(string fileId)
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();

            if (_videoViewer != null)
            {
                _videoViewer.Restore();
                _videoViewer.OpenFile(fileId);
                return;
            }

            _videoViewer = _ui.Overlay<VideoViewerPresenter>()
                .OnAfterShow(presenter =>
                {
                    View.SetVideoOpen(true);
                    presenter.OpenFile(fileId);
                })
                .OnAfterHide(_ => VideoClosed())
                .OnShowFailed(_ => VideoClosed());
        }

        private void VideoClosed()
        {
            _videoViewer = null;
            View?.SetVideoOpen(false);
        }

        private void OpenComputerAtFile(string fileId)
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();

            if (_fileSystem != null && _fileSystem.TryGetFile(fileId, out var file) &&
                _osOverlay != null && _osOverlay.TryOpenMinimalFile(file))
            {
                return;
            }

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

        private void OnStartButtonClicked()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            View?.ToggleMenu();
        }

        private void OnSaveSlotPanelClosed()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            View?.HideSaveSlotPanel();
        }

        private void OnChatChannelsChanged()
        {
            if (_chatService == null)
                return;

            int unread = _chatService.TotalUnreadCount;
            RefreshChatUnread();

            if (unread > _lastChatUnreadCount && _chat == null && _osOverlay != null)
            {
                _osOverlay.Notify(
                    "新聊天消息",
                    $"你有 {unread} 条未读消息",
                    DesktopNotificationKind.Chat,
                    onClicked: OpenChat,
                    actionHint: "点击查看",
                    duration: 4.5f);
            }

            _lastChatUnreadCount = unread;
        }

        private void RefreshChatUnread()
        {
            if (View != null && _chatService != null)
                View.SetChatUnreadCount(_chatService.TotalUnreadCount);
        }

        private Sprite ResolveChatImageSprite(string imageKey)
        {
            if (string.IsNullOrEmpty(imageKey) || _chatService?.Database == null)
                return null;

            const string prefix = "chat_img:";
            if (!imageKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return null;

            string spriteName = imageKey.Substring(prefix.Length);
            if (string.IsNullOrEmpty(spriteName))
                return null;

            var db = _chatService.Database;
            if (db.Threads != null)
            {
                for (int t = 0; t < db.Threads.Count; t++)
                {
                    var thread = db.Threads[t];
                    if (thread?.Blocks == null) continue;
                    for (int b = 0; b < thread.Blocks.Count; b++)
                    {
                        var block = thread.Blocks[b];
                        if (block?.Messages == null) continue;
                        for (int m = 0; m < block.Messages.Count; m++)
                        {
                            var img = block.Messages[m]?.Image;
                            if (img != null && string.Equals(img.name, spriteName, StringComparison.OrdinalIgnoreCase))
                                return img;
                        }
                    }
                }
            }

            if (db.Reactions != null)
            {
                for (int r = 0; r < db.Reactions.Count; r++)
                {
                    var react = db.Reactions[r];
                    if (react?.Replies == null) continue;
                    for (int m = 0; m < react.Replies.Count; m++)
                    {
                        var img = react.Replies[m]?.Image;
                        if (img != null && string.Equals(img.name, spriteName, StringComparison.OrdinalIgnoreCase))
                            return img;
                    }
                }
            }

            if (db.Stamps != null)
            {
                for (int s = 0; s < db.Stamps.Count; s++)
                {
                    var sp = db.Stamps[s]?.Sprite;
                    if (sp != null && string.Equals(sp.name, spriteName, StringComparison.OrdinalIgnoreCase))
                        return sp;
                }
            }

            if (db.Contacts != null)
            {
                for (int c = 0; c < db.Contacts.Count; c++)
                {
                    var contact = db.Contacts[c];
                    if (contact == null) continue;
                    if (contact.DefaultAvatar != null && string.Equals(contact.DefaultAvatar.name, spriteName, StringComparison.OrdinalIgnoreCase))
                        return contact.DefaultAvatar;
                }
            }

            return null;
        }

        private void OpenPet()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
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
            _textEditor?.Hide();
            _imageViewer?.Hide();
            _videoViewer?.Hide();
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
            _textEditor?.Hide();
            _imageViewer?.Hide();
            _videoViewer?.Hide();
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
