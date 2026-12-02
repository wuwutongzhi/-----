using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWWeb
{
    public sealed class WebBrowserSession
    {
        private readonly WebSiteCatalog _catalog;
        private readonly IWebExternalContext _externalContext;
        private readonly List<WebNavigationEntry> _entries = new();
        private int _index = -1;

        public WebNavigationEntry Current => _index >= 0 ? _entries[_index] : null;
        public bool CanGoBack => _index > 0;
        public bool CanGoForward => _index >= 0 && _index + 1 < _entries.Count;

        public event Action<WebNavigationEntry> Navigated;
        public event Action<string, string, WebNavigationEntry> SignalEmitted;

        public WebBrowserSession(WebSiteCatalog catalog, IWebExternalContext externalContext = null)
        {
            _catalog = catalog != null ? catalog : throw new ArgumentNullException(nameof(catalog));
            _externalContext = externalContext;
        }

        public List<WebNewsEntry> GetVisibleNews() => _catalog.GetVisibleNews(_externalContext);

        public WebNavigationEntry OpenHome() => Push(_catalog.OpenHome(), emitVisitSignal: true);

        public WebNavigationEntry Navigate(string input) => Push(_catalog.Resolve(input, _externalContext), emitVisitSignal: true);

        public WebNavigationEntry NavigateAddressInput(string input) => Push(_catalog.ResolveAddressInput(input, _externalContext), emitVisitSignal: true);

        public WebNavigationEntry GoBack()
        {
            if (CanGoBack)
            {
                _index--;
                NotifyNavigation(Current, emitVisitSignal: false);
            }
            return Current;
        }

        public WebNavigationEntry GoForward()
        {
            if (CanGoForward)
            {
                _index++;
                NotifyNavigation(Current, emitVisitSignal: false);
            }
            return Current;
        }

        public void SaveScrollPosition(float position)
        {
            if (Current != null)
                Current.ScrollPosition = Mathf.Clamp01(position);
        }

        private WebNavigationEntry Push(WebNavigationEntry entry, bool emitVisitSignal)
        {
            if (CanGoForward)
                _entries.RemoveRange(_index + 1, _entries.Count - _index - 1);

            _entries.Add(entry);
            _index++;
            NotifyNavigation(entry, emitVisitSignal);
            return entry;
        }

        private void NotifyNavigation(WebNavigationEntry entry, bool emitVisitSignal)
        {
            if (entry == null)
                return;

            Navigated?.Invoke(entry);

            if (emitVisitSignal && entry.Page != null && !string.IsNullOrWhiteSpace(entry.Page.OnVisitSignalKey))
            {
                string key = entry.Page.OnVisitSignalKey.Trim();
                string payload = entry.Page.OnVisitSignalPayload ?? string.Empty;
                _externalContext?.OnSignal(key, payload, entry);
                SignalEmitted?.Invoke(key, payload, entry);
            }
        }
    }

    public sealed class WebNavigationEntry
    {
        public WebPageDefinition Page { get; }
        public string RawInput { get; }
        public bool IsHome { get; }
        public bool IsError => Page == null;
        public string Address => IsError ? RawInput : Page.Url;
        public string Title => IsError ? "找不到页面" : Page.Title;
        public float ScrollPosition { get; internal set; } = 1f;

        internal WebNavigationEntry(string input, WebPageDefinition page, bool isHome)
        {
            RawInput = input ?? string.Empty;
            Page = page;
            IsHome = isHome;
        }
    }
}
