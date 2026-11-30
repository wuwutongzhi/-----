using System;
using System.Collections.Generic;
using UnityEngine;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public readonly struct MediaWindowRequest
    {
        public readonly string FileId;
        public readonly string FolderId;

        public MediaWindowRequest(string fileId, string folderId)
        {
            FileId = fileId;
            FolderId = folderId;
        }
    }

    public interface IMediaWindowPresenter
    {
        string CurrentTitle { get; }
        event Action<string> TitleChanged;
        void Restore();
        void SetInitialWindowOffset(Vector2 offset);
    }

    public sealed class DesktopMediaWindowService : IDisposable
    {
        public sealed class Window
        {
            internal Window(int id, DesktopTaskKind kind, bool library, UIPresenter presenter, IMediaWindowPresenter media)
            {
                Id = id;
                Kind = kind;
                IsLibrary = library;
                Presenter = presenter;
                Media = media;
            }

            public int Id { get; }
            public DesktopTaskKind Kind { get; }
            public bool IsLibrary { get; }
            public string Title => Media.CurrentTitle;
            public bool IsOpen { get; internal set; }

            internal UIPresenter Presenter { get; }
            internal IMediaWindowPresenter Media { get; }
            internal Action<string> TitleListener { get; set; }
        }

        private readonly IUIManager _ui;
        private readonly Dictionary<int, Window> _windows = new();
        private int _nextId;
        private bool _disposed;

        public DesktopMediaWindowService(IUIManager ui) => _ui = ui;

        public IReadOnlyCollection<Window> Windows => _windows.Values;
        public event Action<Window> WindowChanged;

        public void OpenImageLibrary() => OpenLibrary<ImageViewerPresenter>(DesktopTaskKind.Gallery);
        public void OpenVideoLibrary() => OpenLibrary<VideoViewerPresenter>(DesktopTaskKind.Video);

        public ImageViewerPresenter OpenImage(string fileId, string folderId = null) =>
            Open<ImageViewerPresenter>(DesktopTaskKind.Gallery, new MediaWindowRequest(fileId, folderId));

        public VideoViewerPresenter OpenVideo(string fileId, string folderId = null) =>
            Open<VideoViewerPresenter>(DesktopTaskKind.Video, new MediaWindowRequest(fileId, folderId));

        public void Restore(int windowId)
        {
            if (_windows.TryGetValue(windowId, out var window) && window.IsOpen)
                window.Media.Restore();
        }

        public void CloseAll()
        {
            var windows = new List<Window>(_windows.Values);
            foreach (var window in windows)
                window.Presenter.Hide();
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (var window in _windows.Values)
                Unsubscribe(window);
            _windows.Clear();
            WindowChanged = null;
        }

        private void OpenLibrary<T>(DesktopTaskKind kind) where T : UIPresenter, IMediaWindowPresenter, IConfigurable<MediaWindowRequest>
        {
            foreach (var window in _windows.Values)
            {
                if (window.Kind != kind || !window.IsLibrary)
                    continue;

                Restore(window.Id);
                return;
            }

            Open<T>(kind, default);
        }

        private T Open<T>(DesktopTaskKind kind, MediaWindowRequest request)
            where T : UIPresenter, IMediaWindowPresenter, IConfigurable<MediaWindowRequest>
        {
            if (_disposed)
                return null;

            var presenter = _ui.Overlay<T>();
            if (presenter == null)
                return null;

            int id = ++_nextId;
            bool library = string.IsNullOrEmpty(request.FileId);
            var window = new Window(id, kind, library, presenter, presenter);
            _windows.Add(id, window);

            if (!library)
            {
                float offset = 24f * ((id - 1) % 5 + 1);
                presenter.SetInitialWindowOffset(new Vector2(offset, -offset));
            }

            presenter.With(request)
                .OnAfterShow(_ => Opened(window))
                .OnAfterHide(_ => Closed(window))
                .OnShowFailed(_ => Closed(window));
            return presenter;
        }

        private void Opened(Window window)
        {
            if (_disposed)
                return;

            window.IsOpen = true;
            window.TitleListener = _ => WindowChanged?.Invoke(window);
            window.Media.TitleChanged += window.TitleListener;
            WindowChanged?.Invoke(window);
        }

        private void Closed(Window window)
        {
            if (!_windows.Remove(window.Id))
                return;

            Unsubscribe(window);
            window.IsOpen = false;
            WindowChanged?.Invoke(window);
        }

        private static void Unsubscribe(Window window)
        {
            window.Media.TitleChanged -= window.TitleListener;
            window.TitleListener = null;
        }
    }
}
