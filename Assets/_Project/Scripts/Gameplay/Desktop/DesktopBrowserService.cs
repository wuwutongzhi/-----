using System;
using System.Collections.Generic;
using UnityEngine;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public sealed class DesktopBrowserService : IDisposable
    {
        public sealed class Window
        {
            internal Window(int id, BrowserPresenter presenter)
            {
                Id = id;
                Presenter = presenter;
            }

            public int Id { get; }
            public string Title => Presenter.CurrentTitle;
            public bool IsOpen { get; internal set; }

            internal BrowserPresenter Presenter { get; }
            internal Action<string> TitleChanged { get; set; }
        }

        private readonly IUIManager _ui;
        private readonly DesktopNetworkService _network;
        private readonly Dictionary<int, Window> _windows = new();
        private int _nextWindowId;
        private bool _disposed;

        public DesktopBrowserService(IUIManager ui, DesktopNetworkService network)
        {
            _ui = ui;
            _network = network;
        }

        public IReadOnlyCollection<Window> Windows => _windows.Values;
        public event Action<Window> WindowChanged;

        public BrowserPresenter OpenInNewWindow(string target = null)
        {
            if (_disposed)
                return null;

            if (!_network.IsConnected)
            {
                AlertPresenter.Show(_ui, "浏览器离线", DesktopNetworkService.OfflineMessage);
                return null;
            }

            var presenter = _ui.Overlay<BrowserPresenter>();
            if (presenter == null)
                return null;

            int id = ++_nextWindowId;
            var window = new Window(id, presenter);
            _windows.Add(id, window);

            float offset = ((id - 1) % 6) * 28f;
            presenter.SetInitialWindowOffset(new Vector2(offset, -offset));
            presenter.With(target)
                .OnAfterShow(_ => OnWindowOpened(window))
                .OnAfterHide(_ => OnWindowClosed(window))
                .OnShowFailed(_ => OnWindowClosed(window));
            return presenter;
        }

        public void OpenFromDesktop() => OpenInNewWindow();

        public void Restore(int windowId)
        {
            if (_windows.TryGetValue(windowId, out var window) && window.IsOpen)
                window.Presenter.Restore();
        }

        public void CloseAll()
        {
            var openWindows = new List<Window>(_windows.Values);
            foreach (var window in openWindows)
                window.Presenter.Hide();
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (var window in _windows.Values)
                UnsubscribeTitle(window);
            _windows.Clear();
            WindowChanged = null;
        }

        private void OnWindowOpened(Window window)
        {
            if (_disposed)
                return;

            window.IsOpen = true;
            window.TitleChanged = _ => WindowChanged?.Invoke(window);
            window.Presenter.TitleChanged += window.TitleChanged;
            WindowChanged?.Invoke(window);
        }

        private void OnWindowClosed(Window window)
        {
            if (!_windows.Remove(window.Id))
                return;

            UnsubscribeTitle(window);
            window.IsOpen = false;
            WindowChanged?.Invoke(window);
        }

        private static void UnsubscribeTitle(Window window)
        {
            window.Presenter.TitleChanged -= window.TitleChanged;
            window.TitleChanged = null;
        }
    }
}
