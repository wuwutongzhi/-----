using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using WWAudio;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    internal sealed class DesktopAppLauncher
    {
        private readonly IUIManager _ui;
        private readonly ISceneNavigator _scenes;
        private readonly DesktopNetworkService _network;
        private readonly ComputerFileSystemStore _fileSystem;
        private readonly DesktopBrowserService _browserWindows;
        private readonly DesktopMediaWindowService _mediaWindows;
        private readonly DesktopOsOverlayHost _osOverlay;
        private readonly DesktopSaveMenuController _saveMenu;
        private readonly IAudioService _audio;

        private DesktopView _view;
        private int _viewVersion;
        private ComputerPresenter _computer;
        private StagePresenter _stage;
        private ChatWindowPresenter _chat;
        private DesktopPetPresenter _pet;
        private TextEditorPresenter _textEditor;
        private bool _computerShown;
        private bool _stageShown;
        private bool _chatShown;
        private bool _textEditorShown;

        public DesktopAppLauncher(IUIManager ui, ISceneNavigator scenes, DesktopNetworkService network,
            ComputerFileSystemStore fileSystem, DesktopBrowserService browserWindows,
            DesktopMediaWindowService mediaWindows, DesktopOsOverlayHost osOverlay,
            DesktopSaveMenuController saveMenu, IAudioService audio)
        {
            _ui = ui;
            _scenes = scenes;
            _network = network;
            _fileSystem = fileSystem;
            _browserWindows = browserWindows;
            _mediaWindows = mediaWindows;
            _osOverlay = osOverlay;
            _saveMenu = saveMenu;
            _audio = audio;
        }

        public event Action ChatClosed;

        public DesktopPetPresenter Pet => _pet;
        public bool IsChatOpen => _chat != null;

        public void Attach(DesktopView view)
        {
            _view = view;
            _network.Changed += RefreshNetworkStatus;
            RefreshNetworkStatus();
            _network.InitializeAsync().Forget();

            _browserWindows.WindowChanged += OnBrowserWindowChanged;
            foreach (var window in _browserWindows.Windows)
                OnBrowserWindowChanged(window);
            _mediaWindows.WindowChanged += OnMediaWindowChanged;
            foreach (var window in _mediaWindows.Windows)
                OnMediaWindowChanged(window);

            // 窗口保留在场景作用域中，桌面重开时重建任务栏显示。
            view.SetComputerOpen(_computerShown);
            view.SetStageOpen(_stageShown);
            view.SetChatOpen(_chatShown);
            if (_textEditorShown)
                BindTextEditorTask(_textEditor);
        }

        public void Detach()
        {
            _network.Changed -= RefreshNetworkStatus;
            _browserWindows.WindowChanged -= OnBrowserWindowChanged;
            _mediaWindows.WindowChanged -= OnMediaWindowChanged;
            if (_textEditor != null)
                _textEditor.TitleChanged -= OnTextWindowTitleChanged;
            _view = null;
            _viewVersion++;
        }

        public void OpenComputer()
        {
            _view.CloseMenu();
            if (_computer != null)
            {
                _computer.Restore();
                return;
            }

            _computer = _ui.Overlay<ComputerPresenter>()
                .OnAfterShow(_ => ComputerShown())
                .OnAfterHide(_ => ComputerClosed())
                .OnShowFailed(_ => ComputerClosed());
        }

        public void OpenComputerAtFolder(string folderId)
        {
            _view.CloseMenu();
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
                    ComputerShown();
                    presenter.OpenFolder(folderId);
                })
                .OnAfterHide(_ => ComputerClosed())
                .OnShowFailed(_ => ComputerClosed());
        }

        public void OpenTextEditor(string fileId)
        {
            _view.CloseMenu();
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
                    _textEditorShown = true;
                    if (_view != null)
                        BindTextEditorTask(presenter);
                })
                .OnAfterHide(OnTextEditorClosed)
                .OnShowFailed(OnTextEditorClosed);
        }

        public void OpenGalleryLibrary()
        {
            _view.CloseMenu();
            _osOverlay?.HideContextMenu();
            _mediaWindows.OpenImageLibrary();
        }

        public void OpenImageViewer(string fileId)
        {
            _view.CloseMenu();
            _osOverlay?.HideContextMenu();
            if (_fileSystem.TryGetFile(fileId, out var file))
                _mediaWindows.OpenImage(fileId, file.ParentId);
        }

        public void OpenVideoLibrary()
        {
            _view.CloseMenu();
            _osOverlay?.HideContextMenu();
            _mediaWindows.OpenVideoLibrary();
        }

        public void OpenVideoViewer(string fileId)
        {
            _view.CloseMenu();
            _osOverlay?.HideContextMenu();
            if (_fileSystem.TryGetFile(fileId, out var file))
                _mediaWindows.OpenVideo(fileId, file.ParentId);
        }

        public void OpenComputerAtFile(string fileId)
        {
            _view.CloseMenu();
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
                    ComputerShown();
                    presenter.OpenFileById(fileId);
                })
                .OnAfterHide(_ => ComputerClosed())
                .OnShowFailed(_ => ComputerClosed());
        }

        public void OpenBrowser()
        {
            _view.CloseMenu();
            _browserWindows.OpenFromDesktop();
        }

        public void OnWindowTaskClicked(DesktopTaskKind kind, int windowId)
        {
            _view.CloseMenu();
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
                _view?.SetWindowTask(DesktopTaskKind.Browser, window.Id, window.Title);
            else
                _view?.RemoveWindowTask(DesktopTaskKind.Browser, window.Id);
        }

        private void OnMediaWindowChanged(DesktopMediaWindowService.Window window)
        {
            if (window.IsOpen)
                _view?.SetWindowTask(window.Kind, window.Id, window.Title);
            else
                _view?.RemoveWindowTask(window.Kind, window.Id);
        }

        private void BindTextEditorTask(TextEditorPresenter editor)
        {
            editor.TitleChanged += OnTextWindowTitleChanged;
            OnTextWindowTitleChanged(editor.CurrentTitle);
        }

        private void OnTextWindowTitleChanged(string title) => _view?.SetWindowTask(DesktopTaskKind.Text, 0, title);

        private void OnTextEditorClosed(TextEditorPresenter editor)
        {
            editor.TitleChanged -= OnTextWindowTitleChanged;
            if (_textEditor != editor)
                return;

            _textEditor = null;
            _textEditorShown = false;
            _view?.RemoveWindowTask(DesktopTaskKind.Text, 0);
        }

        public void OpenStage()
        {
            _view.CloseMenu();
            if (_stage != null)
            {
                _stage.Restore();
                return;
            }

            _stage = _ui.Overlay<StagePresenter>()
                .OnAfterShow(_ =>
                {
                    _stageShown = true;
                    _view?.SetStageOpen(true);
                })
                .OnAfterHide(_ => StageClosed())
                .OnShowFailed(_ => StageClosed());
        }

        public void OpenChat()
        {
            if (_view == null)
                return;

            _view.CloseMenu();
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
                .OnAfterShow(_ =>
                {
                    _chatShown = true;
                    _view?.SetChatOpen(true);
                })
                .OnAfterHide(_ => OnChatClosed())
                .OnShowFailed(_ => OnChatClosed());
        }

        private void OnChatClosed()
        {
            _chat = null;
            _chatShown = false;
            _view?.SetChatOpen(false);
            ChatClosed?.Invoke();
        }

        public void OpenBroadband()
        {
            _view.CloseMenu();
            _ui.Modal<BroadbandPresenter>();
        }

        private void RefreshNetworkStatus() => _view?.SetNetworkStatus(_network.IsReady, _network.IsConnected);

        public void OpenPet()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            _view.CloseMenu();
            if (_pet != null)
            {
                _pet.Greet();
                return;
            }

            _pet = _ui.Overlay<DesktopPetPresenter>()
                .OnAfterHide(_ => _pet = null)
                .OnShowFailed(_ => _pet = null);
        }

        private void ComputerShown()
        {
            _computerShown = true;
            _view?.SetComputerOpen(true);
        }

        private void ComputerClosed()
        {
            _computer = null;
            _computerShown = false;
            _view?.SetComputerOpen(false);
        }

        private void StageClosed()
        {
            _stage = null;
            _stageShown = false;
            _view?.SetStageOpen(false);
        }

        public void OpenCombatGame() => LeaveDesktopAsync(shutdown: false).Forget();

        public void Shutdown()
        {
            if (_scenes.IsLoading || _saveMenu.IsSlotActionInProgress)
                return;

            _view.CloseMenu();
            string message = _saveMenu.HasUnsavedChanges
                ? "当前进度有未保存的改动。确定关机？"
                : "确定关机并返回主菜单？";
            int viewVersion = _viewVersion;
            AlertPresenter.Show(_ui, "关机", message, () =>
            {
                if (viewVersion == _viewVersion)
                    LeaveDesktopAsync(shutdown: true).Forget();
            });
        }

        private async UniTaskVoid LeaveDesktopAsync(bool shutdown)
        {
            if (_view == null || _scenes.IsLoading || (shutdown && _saveMenu.IsSlotActionInProgress))
                return;

            int viewVersion = _viewVersion;
            _view.CloseMenu();
            _saveMenu.CloseSlotPicker();
            _view.InputEnabled = false;
            _browserWindows.CloseAll();
            _pet?.Hide();
            _stage?.Hide();
            _chat?.Hide();
            _textEditor?.Hide();
            _mediaWindows.CloseAll();
            try
            {
                if (shutdown)
                    await _scenes.LoadMainMenuAsync();
                else
                    await _scenes.LoadCombatGameAsync();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (_view != null && viewVersion == _viewVersion)
                    _view.InputEnabled = true;
            }
        }
    }
}
