using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWWeb
{
    [CreateAssetMenu(fileName = "WebSiteCatalog", menuName = "WWWeb/Site Catalog")]
    public sealed class WebSiteCatalog : ScriptableObject
    {
        [SerializeField] private WebPageDefinition _home = new("home.local", "主页");
        [SerializeField] private WebPageDefinition[] _pages = Array.Empty<WebPageDefinition>();
        [SerializeField] private WebNewsEntry[] _news = Array.Empty<WebNewsEntry>();

        public WebPageDefinition Home => _home;
        public IReadOnlyList<WebPageDefinition> Pages => _pages;
        public IReadOnlyList<WebNewsEntry> News => _news;

        public WebNavigationEntry Resolve(string input, IWebExternalContext context = null) => Resolve(input, false, context);

        public WebNavigationEntry ResolveAddressInput(string input, IWebExternalContext context = null) => Resolve(input, true, context);

        public List<WebNewsEntry> GetVisibleNews(IWebExternalContext context = null)
        {
            var result = new List<WebNewsEntry>();
            if (_news == null)
                return result;

            for (int i = 0; i < _news.Length; i++)
            {
                var entry = _news[i];
                if (entry == null)
                    continue;
                if (IsConditionSatisfied(entry.RequiredConditionKey, entry.RequiredConditionValue, context))
                    result.Add(entry);
            }
            return result;
        }

        private WebNavigationEntry Resolve(string input, bool fromAddressInput, IWebExternalContext context)
        {
            string address = input?.Trim();
            if (string.IsNullOrEmpty(address))
                return new WebNavigationEntry(input, null, false);

            if (IsAddress(_home, address, fromAddressInput) && IsPageAccessible(_home, context))
                return OpenHome(input);

            foreach (var page in _pages)
            {
                if (IsAddress(page, address, fromAddressInput) && IsPageAccessible(page, context))
                    return new WebNavigationEntry(input, page, false);
            }

            if (IsAlias(_home, address) && IsPageAccessible(_home, context))
                return OpenHome(input);

            foreach (var page in _pages)
            {
                if (IsAlias(page, address) && IsPageAccessible(page, context))
                    return new WebNavigationEntry(input, page, false);
            }

            return new WebNavigationEntry(input, null, false);
        }

        private static bool IsPageAccessible(WebPageDefinition page, IWebExternalContext context) =>
            page != null && IsConditionSatisfied(page.RequiredConditionKey, page.RequiredConditionValue, context);

        private static bool IsConditionSatisfied(string key, string expectedValue, IWebExternalContext context)
        {
            if (string.IsNullOrWhiteSpace(key))
                return true;
            return context != null && context.IsConditionMet(key.Trim(), expectedValue?.Trim() ?? string.Empty);
        }

        public WebNavigationEntry OpenHome() => OpenHome(_home?.Url);

        private WebNavigationEntry OpenHome(string input) => new(input, _home, true);

        private static bool IsAddress(WebPageDefinition page, string address, bool fromAddressInput)
        {
            if (page?.AddressInputOnly == true)
                return fromAddressInput && string.Equals(page.Url?.Trim(), address, StringComparison.Ordinal);

            return string.Equals(page?.Url?.Trim(), address, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAlias(WebPageDefinition page, string address)
        {
            if (string.IsNullOrWhiteSpace(page?.Url) || page.AddressInputOnly)
                return false;

            foreach (var alias in page.Aliases)
            {
                if (string.Equals(alias?.Trim(), address, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }

    [Serializable]
    public sealed class WebPageDefinition
    {
        [SerializeField] private string _url;
        [SerializeField] private string _title;
        [SerializeField] private bool _addressInputOnly;
        [SerializeField] private string[] _aliases = Array.Empty<string>();
        [SerializeField, TextArea(3, 12)] private string _body;
        [SerializeField] private string _section;
        [SerializeField] private Sprite _image;
        [SerializeField] private WebPageLink[] _links = Array.Empty<WebPageLink>();
        [SerializeField] private WebPageView _pagePrefab;
        [SerializeField] private string _requiredConditionKey = string.Empty;
        [SerializeField] private string _requiredConditionValue = string.Empty;
        [SerializeField] private string _onVisitSignalKey = string.Empty;
        [SerializeField] private string _onVisitSignalPayload = string.Empty;

        public string Url => _url;
        public string Title => _title;
        public bool AddressInputOnly => _addressInputOnly;
        public IReadOnlyList<string> Aliases => _aliases;
        public string Body => _body;
        public string Section => _section;
        public Sprite Image => _image;
        public IReadOnlyList<WebPageLink> Links => _links;
        public WebPageView PagePrefab => _pagePrefab;
        public string RequiredConditionKey => _requiredConditionKey;
        public string RequiredConditionValue => _requiredConditionValue;
        public string OnVisitSignalKey => _onVisitSignalKey;
        public string OnVisitSignalPayload => _onVisitSignalPayload;

        public WebPageDefinition(string url, string title)
        {
            _url = url;
            _title = title;
        }
    }

    [Serializable]
    public sealed class WebPageLink
    {
        [SerializeField] private string _label;
        [SerializeField] private string _target;

        public string Label => _label;
        public string Target => _target;
    }

    [Serializable]
    public sealed class WebNewsEntry
    {
        [SerializeField] private string _title;
        [SerializeField, TextArea(2, 5)] private string _summary;
        [SerializeField] private string _target;
        [SerializeField] private Sprite _image;
        [SerializeField] private string _requiredConditionKey = string.Empty;
        [SerializeField] private string _requiredConditionValue = string.Empty;

        public string Title => _title;
        public string Summary => _summary;
        public string Target => _target;
        public Sprite Image => _image;
        public string RequiredConditionKey => _requiredConditionKey;
        public string RequiredConditionValue => _requiredConditionValue;
    }
}
