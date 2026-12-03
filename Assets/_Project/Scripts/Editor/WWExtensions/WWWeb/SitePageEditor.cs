using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine.UIElements;
using WWWeb;

namespace DesktopGame.Editor
{
    internal abstract class SitePageEditor : SiteContentEditor
    {
        internal const string CatalogPath = "Assets/_Project/Config/WebSiteCatalog.asset";
        private static readonly Regex SlugPattern = new(@"^[a-z0-9][a-z0-9_-]*(/[a-z0-9][a-z0-9_-]*)*$");

        protected override string AssetPath => CatalogPath;
        protected override SerializedProperty Records => Data.FindProperty("_pages");
        protected override string NewKeyLabel => "地址末尾";
        protected WebSiteCatalog Catalog => (WebSiteCatalog)Data.targetObject;
        protected abstract string RoutePrefix { get; }
        protected abstract WebPageView ArticlePrefab { get; }
        protected virtual bool ShowBodyLinks => true;

        protected override string CheckNewKey(string key)
        {
            if (!SlugPattern.IsMatch(key))
                return "请输入小写字母、数字、连字符或下划线组成的地址。可以用 / 分隔栏目。";
            if (ArticlePrefab == null)
                return "找不到现有页面模板。";

            var address = RoutePrefix + key;
            return Catalog.ResolveAddressInput(address).IsError ? null : $"地址已存在：{address}";
        }

        protected override (string Title, string Secondary) Describe(SerializedProperty row) =>
            (TitleOr(Text(row, "_title"), "未命名"), Text(row, "_url"));

        protected override void Initialize(SerializedProperty row, string key)
        {
            InitializePage(row, RoutePrefix + key, key, ArticlePrefab);
        }

        protected override void DrawRecord(VisualElement container, SerializedProperty row)
        {
            ReadOnly(container, "地址", Text(row, "_url"));
            Field(container, At(row, "_title"), "标题");
            DrawArticleDetails(container, row);
            LongText(container, At(row, "_body"), "正文");
            Field(container, At(row, "_aliases"), "搜索别名");
            if (ShowBodyLinks)
                Field(container, At(row, "_links"), "正文链接");
            Field(container, At(row, "_requiredConditionKey"), "访问条件 Key (可选)");
            Field(container, At(row, "_requiredConditionValue"), "访问条件期望值");
            Field(container, At(row, "_onVisitSignalKey"), "访问时发出 Signal (可选)");
            Field(container, At(row, "_onVisitSignalPayload"), "Signal Payload");
        }

        protected virtual void DrawArticleDetails(VisualElement container, SerializedProperty row) { }

        internal static string FindReference(WebSiteCatalog catalog, string address, string managedSource = null)
        {
            var page = catalog.ResolveAddressInput(address).Page;
            if (page == null)
                return null;

            foreach (var source in catalog.Pages)
            {
                if (ReferenceEquals(source, page) || string.Equals(source.Url, managedSource, StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (var link in source.Links)
                    if (ReferenceEquals(catalog.Resolve(link.Target).Page, page))
                        return $"「{source.Title}」仍链接到这个地址。";
            }

            foreach (var link in catalog.Home.Links)
                if (ReferenceEquals(catalog.Resolve(link.Target).Page, page))
                    return "浏览器主页仍链接到这个地址。";

            foreach (var news in catalog.News)
                if (ReferenceEquals(catalog.Resolve(news.Target).Page, page))
                    return "首页推荐仍引用这篇内容，请先调整推荐。";

            return null;
        }

        protected IEnumerable<string> ValidatePages(Func<SerializedProperty, bool> include)
        {
            foreach (var row in Items(Data.FindProperty("_pages")))
            {
                if (!include(row))
                    continue;
                string address = Text(row, "_url");
                if (string.IsNullOrWhiteSpace(Text(row, "_title")))
                    yield return $"「{address}」缺少标题。";
                if (string.IsNullOrWhiteSpace(Text(row, "_body")))
                    yield return $"「{address}」缺少正文。";
                foreach (var link in Items(At(row, "_links")))
                    if (Catalog.Resolve(Text(link, "_target")).IsError)
                        yield return $"「{address}」的正文链接无法访问：{Text(link, "_target")}";
            }
        }

        internal static void InitializePage(SerializedProperty row, string url, string title, WebPageView prefab)
        {
            Set(row, "_url", url);
            Set(row, "_title", title);
            At(row, "_addressInputOnly").boolValue = false;
            At(row, "_aliases").ClearArray();
            Set(row, "_body", string.Empty);
            Set(row, "_section", string.Empty);
            Set(row, "_image", (UnityEngine.Object)null);
            At(row, "_links").ClearArray();
            Set(row, "_pagePrefab", prefab);
            Set(row, "_requiredConditionKey", string.Empty);
            Set(row, "_requiredConditionValue", string.Empty);
            Set(row, "_onVisitSignalKey", string.Empty);
            Set(row, "_onVisitSignalPayload", string.Empty);
        }

        internal static int FindPage(SerializedProperty pages, string address)
        {
            for (int i = 0; i < pages.arraySize; i++)
                if (string.Equals(Text(pages.GetArrayElementAtIndex(i), "_url"), address, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }
    }
}
