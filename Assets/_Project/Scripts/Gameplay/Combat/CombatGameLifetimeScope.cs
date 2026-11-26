using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using VContainer;
using VContainer.Unity;

namespace DesktopGame
{
    public sealed class CombatGameLifetimeScope : LifetimeScope
    {
        [SerializeField] private VivianCombatController _player;
        [SerializeField] private CombatCameraRig _cameraRig;
        [SerializeField] private CombatHudView _hud;

        protected override void Configure(IContainerBuilder builder)
        {
            if (_player != null) builder.RegisterComponent(_player);
            if (_cameraRig != null) builder.RegisterComponent(_cameraRig);
            if (_hud != null) builder.RegisterComponent(_hud);

            builder.RegisterEntryPoint<CombatGameFlowController>();
        }
    }

    public sealed class CombatGameFlowController : IStartable, ITickable, IDisposable
    {
        private readonly ISceneNavigator _scenes;
        private readonly VivianCombatController _player;
        private readonly CombatCameraRig _cameraRig;
        private readonly CombatHudView _hud;

        private bool _paused;
        private bool _exiting;

        public CombatGameFlowController(
            ISceneNavigator scenes,
            VivianCombatController player,
            CombatCameraRig cameraRig,
            CombatHudView hud)
        {
            _scenes = scenes;
            _player = player;
            _cameraRig = cameraRig;
            _hud = hud;
        }

        public void Start()
        {
            if (_player != null)
            {
                _player.StatusChanged += OnPlayerStatusChanged;
                _player.CutsceneChanged += OnCutsceneChanged;
            }

            if (_hud != null)
            {
                _hud.SetPauseVisible(false);
                _hud.SetCutsceneActive(false, null);
                if (_hud.ResumeButton != null) _hud.ResumeButton.onClick.AddListener(ResumeGame);
                if (_hud.PauseCloseButton != null) _hud.PauseCloseButton.onClick.AddListener(ResumeGame);
                if (_hud.ResetPosButton != null) _hud.ResetPosButton.onClick.AddListener(ResetPosition);
                if (_hud.ReturnDesktopButton != null) _hud.ReturnDesktopButton.onClick.AddListener(ReturnToDesktop);
            }

            SetCursorLocked(true);
            _cameraRig?.ResetOrbitBehindTarget();
        }

        public void Dispose()
        {
            if (_player != null)
            {
                _player.StatusChanged -= OnPlayerStatusChanged;
                _player.CutsceneChanged -= OnCutsceneChanged;
            }

            if (_hud != null)
            {
                if (_hud.ResumeButton != null) _hud.ResumeButton.onClick.RemoveListener(ResumeGame);
                if (_hud.PauseCloseButton != null) _hud.PauseCloseButton.onClick.RemoveListener(ResumeGame);
                if (_hud.ResetPosButton != null) _hud.ResetPosButton.onClick.RemoveListener(ResetPosition);
                if (_hud.ReturnDesktopButton != null) _hud.ReturnDesktopButton.onClick.RemoveListener(ReturnToDesktop);
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void Tick()
        {
            if (_exiting)
                return;

            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (_paused) ResumeGame();
                else PauseGame();
                return;
            }

            // Re-lock cursor on left click inside game viewport when not paused
            if (!_paused && Cursor.lockState != CursorLockMode.Locked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                SetCursorLocked(true);
        }

        private void PauseGame()
        {
            _paused = true;
            _player?.SetPaused(true);
            _cameraRig?.SetInputLocked(true);
            _hud?.SetPauseVisible(true);
            SetCursorLocked(false);
        }

        private void ResumeGame()
        {
            _paused = false;
            _player?.SetPaused(false);
            _cameraRig?.SetInputLocked(false);
            _hud?.SetPauseVisible(false);
            SetCursorLocked(true);
        }

        private void ResetPosition()
        {
            _player?.ResetToArenaCenter();
            ResumeGame();
        }

        private void ReturnToDesktop() => ReturnToDesktopAsync().Forget();

        private async UniTaskVoid ReturnToDesktopAsync()
        {
            if (_exiting || _scenes.IsLoading)
                return;

            _exiting = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            try
            {
                await _scenes.LoadDesktopAsync();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                _exiting = false;
            }
        }

        private void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
            _hud?.SetCursorLockedHint(locked);
        }

        private void OnPlayerStatusChanged(string stateTitle, int comboStep, string clipLabel)
            => _hud?.UpdateStatus(stateTitle, comboStep, clipLabel);

        private void OnCutsceneChanged(bool active, string title)
            => _hud?.SetCutsceneActive(active, title);
    }
}
