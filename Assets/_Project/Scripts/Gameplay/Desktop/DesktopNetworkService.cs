using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace DesktopGame
{
    public sealed class DesktopNetworkService
    {
        public const string InitialPassword = "1998";
        public const string OfflineMessage = "当前没有网络连接。请点击任务栏右下角的「宽带」进行连接。";

        public enum ConnectResult { Connected, WrongPassword, LineUnavailable, SaveFailed }

        private sealed class ConnectionState
        {
            public bool Authorized;
            public bool Connected;
            public bool LineAvailable = true;
        }

        private readonly GameSaveManager _saveManager;
        private readonly string _settingsKey;
        private readonly AsyncLazy _initialization;
        private readonly SemaphoreSlim _changes = new(1, 1);
        private ConnectionState _state = new();

        public DesktopNetworkService(GameSaveManager saveManager)
        {
            _saveManager = saveManager;
            _settingsKey = $"desktop_network_{saveManager.CampaignId}";
            _initialization = UniTask.Lazy(RestoreAsync);
        }

        public bool IsReady { get; private set; }
        public bool IsConnected => _state.Connected && _state.LineAvailable;
        public bool NeedsPassword => !_state.Authorized;
        public bool IsLineAvailable => _state.LineAvailable;
        public event Action Changed;

        public UniTask InitializeAsync() => _initialization.Task;

        private async UniTask RestoreAsync()
        {
            var defaultConnection = new ConnectionState { Authorized = true, Connected = true };
            try
            {
                _state = await _saveManager.GetSettingAsync(_settingsKey, defaultConnection) ?? defaultConnection;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            IsReady = true;
            Changed?.Invoke();
        }

        public async UniTask<ConnectResult> ConnectAsync(string password)
        {
            await InitializeAsync();
            await _changes.WaitAsync().AsUniTask();
            try
            {
                if (!IsLineAvailable)
                    return ConnectResult.LineUnavailable;
                if (NeedsPassword && !string.Equals(password, InitialPassword, StringComparison.Ordinal))
                    return ConnectResult.WrongPassword;
                if (!IsConnected && !await SaveStateAsync(new ConnectionState { Authorized = true, Connected = true }))
                    return ConnectResult.SaveFailed;

                await _saveManager.EnsureSettingsLoadedAsync();
                if (_saveManager.IsAutoSave && string.IsNullOrEmpty(_saveManager.ActiveSlotId))
                    await _saveManager.CommitChangeAsync("broadband connection");

                return ConnectResult.Connected;
            }
            finally
            {
                _changes.Release();
            }
        }

        public async UniTask<bool> DisconnectAsync()
        {
            await InitializeAsync();
            await _changes.WaitAsync().AsUniTask();
            try
            {
                return !_state.Connected || await SaveStateAsync(new ConnectionState
                {
                    Authorized = _state.Authorized,
                    LineAvailable = _state.LineAvailable
                });
            }
            finally
            {
                _changes.Release();
            }
        }

        public async UniTask<bool> SetLineAvailableAsync(bool available)
        {
            await InitializeAsync();
            await _changes.WaitAsync().AsUniTask();
            try
            {
                return _state.LineAvailable == available || await SaveStateAsync(new ConnectionState
                {
                    Authorized = _state.Authorized,
                    Connected = _state.Connected,
                    LineAvailable = available
                });
            }
            finally
            {
                _changes.Release();
            }
        }

        private async UniTask<bool> SaveStateAsync(ConnectionState state)
        {
            try
            {
                await _saveManager.SetSettingAsync(_settingsKey, state);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return false;
            }

            _state = state;
            Changed?.Invoke();
            return true;
        }
    }
}
