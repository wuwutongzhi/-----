using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VContainer;
using WWAudio;
using WWChat;
using WWFrame.Managers.UIManager;
using WWSave;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Desktop")]
    public sealed class DesktopPresenter : UIPagePresenter<DesktopView>
    {
        private const string FileRenameHint = "提示：修改后缀名（如 .txt / .story / .img）会改变文件的打开与呈现方式；改回原后缀可无损恢复。";

        [Inject] private IUIManager _ui;
        [Inject] private ISceneNavigator _scenes;
        [Inject] private DesktopSession _session;
        [Inject] private DesktopAppStore _apps;
        [Inject] private DesktopNetworkService _network;
        [Inject] private GameSaveManager _saveManager;
        [Inject] private PetStateStore _petState;
        [Inject] private ComputerFileSystemStore _fileSystem;
        [Inject] private DesktopBrowserService _browserWindows;
        [Inject] private DesktopMediaWindowService _mediaWindows;
        [Inject] private DesktopOsOverlayHost _osOverlay;
        [Inject] private ChatService _chatService;
        [Inject] private PetWorldStage _petStage;
        [Inject] private DesktopPetGrowth _petGrowth;
        [Inject] private IObjectResolver _resolver;

        private IAudioService _audio;
        private DesktopThemeConfig _theme;
        private int _lastChatUnreadCount;
        private SaveSlotPresenter _slotPicker;
        private int _slotListRequest;
        private bool _slotActionInProgress;

        private ComputerPresenter _computer;
        private StagePresenter _stage;
        private ChatWindowPresenter _chat;
        private DesktopPetPresenter _pet;
        private TextEditorPresenter _textEditor;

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
            if (_petState != null)
                _petState.PetGrowthChanged += RefreshPetWallpaper;
            RefreshPetWallpaper();
            _session.Taskbar = View.Taskbar;
            View.ResetDesktop();
            View.EnsureDesktopFolderUi();
            _apps.Changed += RefreshAppVisibility;
            RefreshAppVisibility();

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
            View.Load.onClick.AddListener(OpenLoadSlotPicker);
            View.Broadband.onClick.AddListener(OpenBroadband);
            _network.Changed += RefreshNetworkStatus;
            RefreshNetworkStatus();
            _network.InitializeAsync().Forget();
            View.Shutdown.onClick.AddListener(Shutdown);
            View.ComputerTask.onClick.AddListener(OpenComputer);
            View.WindowTaskClicked += OnWindowTaskClicked;
            if (View.StageTask != null)
                View.StageTask.onClick.AddListener(OpenStage);
            if (View.ChatTask != null)
                View.ChatTask.onClick.AddListener(OpenChat);
            _browserWindows.WindowChanged += OnBrowserWindowChanged;
            foreach (var window in _browserWindows.Windows)
                OnBrowserWindowChanged(window);
            _mediaWindows.WindowChanged += OnMediaWindowChanged;
            foreach (var window in _mediaWindows.Windows)
                OnMediaWindowChanged(window);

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
                _saveManager.PreloadSlotList();
            }

            if (_fileSystem != null)
            {
                _fileSystem.Changed += RefreshDesktopItems;
                RefreshDesktopItems();
            }
        }

        protected override void OnAfterShow()
        {
            if (_session.IsCraftItemPetTest)
                OpenPet();
        }

        protected override void OnAfterHide()
        {
            if (View != null && _session.Taskbar == View.Taskbar)
                _session.Taskbar = null;
            _apps.Changed -= RefreshAppVisibility;
            if (_petState != null)
                _petState.PetGrowthChanged -= RefreshPetWallpaper;
            _slotListRequest++;
            _network.Changed -= RefreshNetworkStatus;
            if (_saveManager != null)
            {
                _saveManager.SaveModeChanged -= OnSaveStateChanged;
                _saveManager.DirtyStateChanged -= OnSaveStateChanged;
            }

            if (_fileSystem != null)
                _fileSystem.Changed -= RefreshDesktopItems;
            if (_chatService != null)
                _chatService.ChannelsChanged -= OnChatChannelsChanged;
            _browserWindows.WindowChanged -= OnBrowserWindowChanged;
            _mediaWindows.WindowChanged -= OnMediaWindowChanged;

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
            CloseSlotPicker();
            View.ClearDesktopItems();
            View.ClearWindowTasks();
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
            View.Load.onClick.RemoveListener(OpenLoadSlotPicker);
            View.Broadband.onClick.RemoveListener(OpenBroadband);
            View.Shutdown.onClick.RemoveListener(Shutdown);
            View.ComputerTask.onClick.RemoveListener(OpenComputer);
            View.WindowTaskClicked -= OnWindowTaskClicked;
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
            if (_osOverlay == null || builtInButton == null || !builtInButton.IsInteractable())
                return;

            var open = new OsContextMenuOption("打开", builtInButton.onClick.Invoke);
            if (builtInButton == View.Pet &&
                _fileSystem.TryGetFile(ComputerFileSystemStore.PetGuideFileId, out var guide) &&
                guide.Kind == ComputerFileKind.Text)
            {
                _osOverlay.ShowContextMenu(screenPos, open,
                    new OsContextMenuOption("投喂与配方", () => OpenTextEditor(guide.Id)));
                return;
            }

            _osOverlay.ShowContextMenu(screenPos, open);
        }

        private void RefreshAppVisibility() => View.UpdateAppVisibility(_apps);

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
                new OsContextMenuOption("重命名", () => _osOverlay.RequestFolderRename(folderId, folderName)),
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

        private void RequestRenameDesktopFile(ComputerFileEntry file) =>
            _osOverlay?.RequestFileRename(file, FileRenameHint);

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

        private void RefreshPetWallpaper() =>
            View?.SetPetWallpaper(_petGrowth.Catalog.FindSkill(_petGrowth.State.WallpaperSkillId));

        private void OnArchiveFedToPet(string fileId) => FeedPetAsync(fileId).Forget();

        private async UniTask FeedPetAsync(string fileId)
        {
            if (_pet == null || !_petStage.IsSummoned || !_fileSystem.TryGetFile(fileId, out var file))
                return;
            if (file.Kind != ComputerFileKind.Archive)
            {
                OnNonArchiveRejectedByPet(fileId, DraggedItemKind.File);
                return;
            }

            var result = await _petGrowth.FeedAsync(file);
            if (result.Accepted)
                _pet?.ReceiveArchiveGift(result);
            if (_osOverlay != null)
                _osOverlay.Notify(result.Accepted ? "投喂成功" : "投喂提示", result.Message,
                    result.Accepted ? DesktopNotificationKind.Success : DesktopNotificationKind.Info);
            else
                View?.ShowToast(result.Message);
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

        private void OpenSaveSlotPicker() => OpenSlotPicker(false);
        private void OpenLoadSlotPicker() => OpenSlotPicker(true);

        private void OpenSlotPicker(bool loadMode)
        {
            if (_saveManager == null || View == null || _slotPicker != null)
                return;

            View.CloseMenu();
            _slotPicker = _ui.Modal<SaveSlotPresenter>()
                .With(new SaveSlotPresenter.Options(loadMode, _theme))
                .OnAfterShow(picker => RefreshSlotsAsync(picker, loadMode).Forget())
                .OnAfterHide(OnSlotPickerClosed)
                .OnShowFailed(OnSlotPickerClosed);
        }

        private async UniTask RefreshSlotsAsync(SaveSlotPresenter picker, bool loadMode)
        {
            int request = ++_slotListRequest;
            var (autoSlot, slots) = await _saveManager.GetSlotOverviewAsync();
            if (_slotPicker != picker || request != _slotListRequest)
                return;

            if (loadMode)
                picker.PopulateLoadSlots(autoSlot, slots, OnLoadSlotSelected, OnDeleteSlotSelected);
            else
                picker.PopulateSaveSlots(slots, _saveManager.IsAutoSave, OnManualSlotSelected);
        }

        private void OnSlotPickerClosed(SaveSlotPresenter picker)
        {
            if (_slotPicker == picker)
                _slotPicker = null;
        }

        private void CloseSlotPicker()
        {
            var picker = _slotPicker;
            _slotPicker = null;
            picker?.Hide();
        }

        private void OnLoadSlotSelected(string slotId)
        {
            if (_slotActionInProgress || _scenes.IsLoading)
                return;

            if (_saveManager.HasUnsavedChanges)
            {
                AlertPresenter.ShowPopup(_ui, "读取存档", "当前进度有未保存的改动。确定读取该存档？",
                    () => LoadSlotAsync(slotId).Forget());
                return;
            }

            LoadSlotAsync(slotId).Forget();
        }

        private async UniTaskVoid LoadSlotAsync(string slotId)
        {
            if (_slotActionInProgress || _scenes.IsLoading || View == null)
                return;

            _slotActionInProgress = true;
            _session.IsRestoringSave = true;
            try
            {
                if (await _saveManager.LoadSlotAsync(slotId))
                {
                    CloseSlotPicker();
                    await _scenes.LoadDesktopAsync();
                }
                else
                    AlertPresenter.ShowPopup(_ui, "读档失败", "无法读取该存档。");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (View != null)
                    AlertPresenter.ShowPopup(_ui, "读档失败", "无法进入所选存档。");
            }
            finally
            {
                _session.IsRestoringSave = false;
                _slotActionInProgress = false;
            }
        }

        private void OnDeleteSlotSelected(string slotId)
        {
            if (!_slotActionInProgress)
                AlertPresenter.ShowPopup(_ui, "删除存档", "确定删除该存档？删除后无法恢复。",
                    () => DeleteSlotAsync(slotId).Forget());
        }

        private async UniTaskVoid DeleteSlotAsync(string slotId)
        {
            var picker = _slotPicker;
            if (_slotActionInProgress || picker == null)
                return;

            _slotActionInProgress = true;
            try
            {
                if (!await _saveManager.DeleteSlotAsync(slotId))
                    AlertPresenter.ShowPopup(_ui, "删除失败", "无法删除该存档，请重试。");
                if (_slotPicker == picker)
                    await RefreshSlotsAsync(picker, true);
            }
            finally
            {
                _slotActionInProgress = false;
            }
        }

        private void OnManualSlotSelected(int slotIndex) => SaveToSlotAsync(slotIndex).Forget();

        private async UniTaskVoid SaveToSlotAsync(int slotIndex)
        {
            if (_saveManager == null || _slotActionInProgress)
                return;

            var picker = _slotPicker;
            _slotActionInProgress = true;
            SaveResult<SaveSlot> result;
            try
            {
                result = await _saveManager.SaveToManualSlotAsync(slotIndex);
            }
            finally
            {
                _slotActionInProgress = false;
            }
            if (View == null)
                return;

            RefreshSaveButton();
            if (result.Success)
            {
                if (_slotPicker == picker)
                    CloseSlotPicker();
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

            var editor = _ui.Overlay<TextEditorPresenter>();
            if (editor == null)
                return;

            _textEditor = editor;
            editor.OnAfterShow(presenter =>
                {
                    presenter.OpenFile(fileId);
                    presenter.TitleChanged += OnTextWindowTitleChanged;
                    OnTextWindowTitleChanged(presenter.CurrentTitle);
                })
                .OnAfterHide(OnTextEditorClosed)
                .OnShowFailed(OnTextEditorClosed);
        }

        private void OpenGalleryLibrary()
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();
            _mediaWindows.OpenImageLibrary();
        }

        private void OpenImageViewer(string fileId)
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();
            if (_fileSystem.TryGetFile(fileId, out var file))
                _mediaWindows.OpenImage(fileId, file.ParentId);
        }

        private void OpenVideoLibrary()
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();
            _mediaWindows.OpenVideoLibrary();
        }

        private void OpenVideoViewer(string fileId)
        {
            View.CloseMenu();
            _osOverlay?.HideContextMenu();
            if (_fileSystem.TryGetFile(fileId, out var file))
                _mediaWindows.OpenVideo(fileId, file.ParentId);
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
            _browserWindows.OpenFromDesktop();
        }

        private void OnWindowTaskClicked(DesktopTaskKind kind, int windowId)
        {
            View.CloseMenu();
            switch (kind)
            {
                case DesktopTaskKind.Browser:
                    _browserWindows.Restore(windowId);
                    break;
                case DesktopTaskKind.Gallery:
                case DesktopTaskKind.Video:
                    _mediaWindows.Restore(windowId);
                    break;
                case DesktopTaskKind.Text:
                    _textEditor?.Restore();
                    break;
            }
        }

        private void OnBrowserWindowChanged(DesktopBrowserService.Window window)
        {
            if (window.IsOpen)
                View.SetWindowTask(DesktopTaskKind.Browser, window.Id, window.Title);
            else
                View.RemoveWindowTask(DesktopTaskKind.Browser, window.Id);
        }

        private void OnMediaWindowChanged(DesktopMediaWindowService.Window window)
        {
            if (window.IsOpen)
                View.SetWindowTask(window.Kind, window.Id, window.Title);
            else
                View.RemoveWindowTask(window.Kind, window.Id);
        }

        private void OnTextWindowTitleChanged(string title) => View?.SetWindowTask(DesktopTaskKind.Text, 0, title);

        private void OnTextEditorClosed(TextEditorPresenter editor)
        {
            editor.TitleChanged -= OnTextWindowTitleChanged;
            if (_textEditor != editor)
                return;

            _textEditor = null;
            View?.RemoveWindowTask(DesktopTaskKind.Text, 0);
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

            if (!_network.IsConnected)
            {
                AlertPresenter.Show(_ui, "聊天离线", DesktopNetworkService.OfflineMessage);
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

        private void OpenBroadband()
        {
            View.CloseMenu();
            _ui.Modal<BroadbandPresenter>();
        }

        private void RefreshNetworkStatus() => View?.SetNetworkStatus(_network.IsReady, _network.IsConnected);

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
            CloseSlotPicker();
            View.InputEnabled = false;
            _browserWindows.CloseAll();
            _pet?.Hide();
            _stage?.Hide();
            _chat?.Hide();
            _textEditor?.Hide();
            _mediaWindows.CloseAll();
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

        private void Shutdown()
        {
            if (_scenes.IsLoading || _slotActionInProgress)
                return;

            View.CloseMenu();
            string message = _saveManager.HasUnsavedChanges
                ? "当前进度有未保存的改动。确定关机？"
                : "确定关机并返回主菜单？";
            AlertPresenter.Show(_ui, "关机", message, () => ShutdownAsync().Forget());
        }

        private async UniTaskVoid ShutdownAsync()
        {
            if (_scenes.IsLoading || _slotActionInProgress || View == null)
                return;

            View.CloseMenu();
            CloseSlotPicker();
            View.InputEnabled = false;
            _browserWindows.CloseAll();
            _pet?.Hide();
            _stage?.Hide();
            _chat?.Hide();
            _textEditor?.Hide();
            _mediaWindows.CloseAll();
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
