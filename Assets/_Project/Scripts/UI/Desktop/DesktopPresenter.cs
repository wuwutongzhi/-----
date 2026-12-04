using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Desktop")]
    public sealed class DesktopPresenter : UIPagePresenter<DesktopView>
    {
        [Inject] private DesktopThemeConfig _theme;
        [Inject] private PetStateStore _petState;
        [Inject] private DesktopPetGrowth _petGrowth;
        [Inject] private DesktopSession _session;
        [Inject] private DesktopAppStore _apps;
        [Inject] private DesktopOsOverlayHost _osOverlay;
        [Inject] private DesktopAppLauncher _launcher;
        [Inject] private DesktopSaveMenuController _saveMenu;
        [Inject] private DesktopInteractionController _interactions;
        [Inject] private DesktopPetAndChatCoordinator _petAndChat;

        protected override void OnBeforeShow()
        {
            View.SetTheme(_theme);
            if (_petState != null)
                _petState.PetGrowthChanged += RefreshPetWallpaper;
            RefreshPetWallpaper();
            _session.Taskbar = View.Taskbar;
            View.ResetDesktop();
            View.EnsureDesktopFolderUi();
            _apps.Changed += RefreshAppVisibility;
            RefreshAppVisibility();

            BindOsOverlay();
            BindViewEvents();
            _launcher.Attach(View);
            _petAndChat.Attach(View);
            _saveMenu.Attach(View);
            _interactions.Attach(View);
        }

        protected override void OnBeforeHide()
        {
            _apps.Changed -= RefreshAppVisibility;
            if (_petState != null)
                _petState.PetGrowthChanged -= RefreshPetWallpaper;

            UnbindViewEvents();
            _interactions.Detach();
            _launcher.Detach();
            _petAndChat.Detach();
            _saveMenu.Detach();
            UnbindOsOverlay();
        }

        protected override void OnAfterHide()
        {
            if (View == null)
                return;

            if (_session.Taskbar == View.Taskbar)
                _session.Taskbar = null;
            View.InputEnabled = true;
            View.ClearWindowTasks();
        }

        private void BindOsOverlay()
        {
            if (_osOverlay == null)
                return;

            _osOverlay.SetVisualDefaults(View.PrimaryFont, View.FolderIconSprite, View.transform, View.FileIconSprite);
            _osOverlay.RegisterDesktopGridMapper(View.ScreenPointToDesktopGridCell);
            _osOverlay.RegisterToastNotifier(View.ShowToast);
            _osOverlay.RegisterFileWindowOpeners(_launcher.OpenTextEditor, _launcher.OpenImageViewer, _launcher.OpenVideoViewer);
            _osOverlay.RegisterFolderOpener(_launcher.OpenComputerAtFolder);
            _osOverlay.AddImageResolver(_petAndChat.ResolveChatImageSprite);
            _osOverlay.RegisterPetFeedHandlers(_petAndChat.IsPetSummoned, _petAndChat.HitTestPet,
                _petAndChat.OnArchiveFedToPet, _petAndChat.OnNonArchiveRejectedByPet);
        }

        private void UnbindOsOverlay()
        {
            if (_osOverlay == null)
                return;

            _osOverlay.HideContextMenu();
            _osOverlay.HideRenameDialog();
            _osOverlay.HideFolderPicker();
            _osOverlay.RegisterDesktopGridMapper(null);
            _osOverlay.RegisterToastNotifier(null);
            _osOverlay.RegisterFileWindowOpeners(null, null, null);
            _osOverlay.RegisterFolderOpener(null);
            _osOverlay.RemoveImageResolver(_petAndChat.ResolveChatImageSprite);
            _osOverlay.RegisterPetFeedHandlers(null, null, null, null);
            _osOverlay.DetachDesktopView(View);
        }

        private void BindViewEvents()
        {
            View.Background.onClick.AddListener(_interactions.OnDesktopBackgroundLeftClicked);
            View.DesktopBackgroundLeftClicked += _interactions.OnDesktopBackgroundLeftClicked;
            View.DesktopBackgroundRightClicked += _interactions.OnDesktopBackgroundRightClicked;
            View.BuiltInIconRightClicked += _interactions.OnBuiltInIconRightClicked;

            View.Computer.onClick.AddListener(_launcher.OpenComputer);
            View.Browser.onClick.AddListener(_launcher.OpenBrowser);
            View.Pet.onClick.AddListener(_launcher.OpenPet);
            if (View.Stage != null)
                View.Stage.onClick.AddListener(_launcher.OpenStage);
            if (View.Game != null)
                View.Game.onClick.AddListener(_launcher.OpenCombatGame);
            if (View.Chat != null)
                View.Chat.onClick.AddListener(_launcher.OpenChat);
            if (View.Gallery != null)
                View.Gallery.onClick.AddListener(_launcher.OpenGalleryLibrary);
            if (View.Video != null)
                View.Video.onClick.AddListener(_launcher.OpenVideoLibrary);
            View.Start.onClick.AddListener(_interactions.OnStartButtonClicked);
            if (View.Save != null)
                View.Save.onClick.AddListener(_saveMenu.OpenSaveSlotPicker);
            View.Load.onClick.AddListener(_saveMenu.OpenLoadSlotPicker);
            View.Broadband.onClick.AddListener(_launcher.OpenBroadband);
            View.Shutdown.onClick.AddListener(_launcher.Shutdown);
            View.ComputerTask.onClick.AddListener(_launcher.OpenComputer);
            View.WindowTaskClicked += _launcher.OnWindowTaskClicked;
            if (View.StageTask != null)
                View.StageTask.onClick.AddListener(_launcher.OpenStage);
            if (View.ChatTask != null)
                View.ChatTask.onClick.AddListener(_launcher.OpenChat);
        }

        private void UnbindViewEvents()
        {
            if (View == null)
                return;

            View.Background.onClick.RemoveListener(_interactions.OnDesktopBackgroundLeftClicked);
            View.DesktopBackgroundLeftClicked -= _interactions.OnDesktopBackgroundLeftClicked;
            View.DesktopBackgroundRightClicked -= _interactions.OnDesktopBackgroundRightClicked;
            View.BuiltInIconRightClicked -= _interactions.OnBuiltInIconRightClicked;

            View.Computer.onClick.RemoveListener(_launcher.OpenComputer);
            View.Browser.onClick.RemoveListener(_launcher.OpenBrowser);
            View.Pet.onClick.RemoveListener(_launcher.OpenPet);
            if (View.Stage != null)
                View.Stage.onClick.RemoveListener(_launcher.OpenStage);
            if (View.Game != null)
                View.Game.onClick.RemoveListener(_launcher.OpenCombatGame);
            if (View.Chat != null)
                View.Chat.onClick.RemoveListener(_launcher.OpenChat);
            if (View.Gallery != null)
                View.Gallery.onClick.RemoveListener(_launcher.OpenGalleryLibrary);
            if (View.Video != null)
                View.Video.onClick.RemoveListener(_launcher.OpenVideoLibrary);
            View.Start.onClick.RemoveListener(_interactions.OnStartButtonClicked);
            if (View.Save != null)
                View.Save.onClick.RemoveListener(_saveMenu.OpenSaveSlotPicker);
            View.Load.onClick.RemoveListener(_saveMenu.OpenLoadSlotPicker);
            View.Broadband.onClick.RemoveListener(_launcher.OpenBroadband);
            View.Shutdown.onClick.RemoveListener(_launcher.Shutdown);
            View.ComputerTask.onClick.RemoveListener(_launcher.OpenComputer);
            View.WindowTaskClicked -= _launcher.OnWindowTaskClicked;
            if (View.StageTask != null)
                View.StageTask.onClick.RemoveListener(_launcher.OpenStage);
            if (View.ChatTask != null)
                View.ChatTask.onClick.RemoveListener(_launcher.OpenChat);
        }

        private void RefreshAppVisibility() => View.UpdateAppVisibility(_apps);

        private void RefreshPetWallpaper() =>
            View?.SetPetWallpaper(_petGrowth.Catalog.FindSkill(_petGrowth.State.WallpaperSkillId));
    }
}
