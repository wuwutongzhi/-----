using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine.UIElements;
using WWWeb;

namespace DesktopGame.Editor
{
    internal sealed class XSiteEditor : SiteContentEditor
    {
        private static readonly string[] SectionNames = { "账号", "动态" };
        private static readonly Regex HandlePattern = new(@"^[A-Za-z0-9_]+$");

        protected override string AssetPath => "Assets/_Project/Config/XSiteCatalog.asset";
        protected override string SiteAddress => XSitePage.HomeAddress;
        protected override string[] Sections => SectionNames;
        protected override SerializedProperty Records => Data.FindProperty(Tab == 0 ? "_profiles" : "_posts");
        protected override string NewKeyLabel => Tab == 0 ? "账号 ID" : null;

        private XSiteCatalog Content => (XSiteCatalog)Data.targetObject;
        private static WebSiteCatalog LoadCatalog() => AssetDatabase.LoadAssetAtPath<WebSiteCatalog>(SitePageEditor.CatalogPath);
        private static string AddressOf(string id) => XSitePage.ProfilePath + (id ?? string.Empty).ToLowerInvariant();

        [MenuItem("DesktopGame/网页内容/X", false, 100)]
        private static void Open() => OpenWindow<XSiteEditor>("X 内容编辑器");

        protected override void DrawSummary(VisualElement container)
        {
            if (Tab != 0)
                return;

            PickAccount(container, "玩家账号", Data.FindProperty("_localProfileId"));
        }

        protected override (string Title, string Secondary) Describe(SerializedProperty row)
        {
            if (Tab == 0)
                return (TitleOr(Text(row, "Name"), "未命名账号"), "@" + Text(row, "Id"));

            return (TitleOr(Snippet(Text(row, "Text")), "未填写动态"),
                $"@{Text(row, "AuthorId")}   {Text(row, "TimeLabel")}   {Text(row, "Id")}");
        }

        protected override void DrawRecord(VisualElement container, SerializedProperty row)
        {
            string id = Text(row, "Id");
            ReadOnly(container, Tab == 0 ? "账号 ID" : "动态 ID", id);
            if (Tab == 0)
            {
                ReadOnly(container, "个人页地址", AddressOf(id));
                Fields(container, row, ("Name", "显示名"), ("Avatar", "头像"), ("Cover", "封面"));
                LongText(container, At(row, "Bio"), "简介", 96);
                return;
            }

            PickAccount(container, "作者", At(row, "AuthorId"));
            Fields(container, row, ("TimeLabel", "时间显示"), ("Photo", "配图"), ("Likes", "初始点赞数"));
            LongText(container, At(row, "Text"), "正文");
        }

        private void PickAccount(VisualElement container, string label, SerializedProperty id)
        {
            string path = id.propertyPath;
            Pick(container, label, Content.Profiles.Select(account => account.Id).ToList(), id.stringValue,
                next => ApplyChoice(path, prop => prop.stringValue = next),
                handle => string.IsNullOrEmpty(handle) ? "请选择账号" : "@" + handle);
        }

        protected override string CheckNewKey(string key)
        {
            if (Tab != 0)
                return null;
            if (!HandlePattern.IsMatch(key))
                return "账号 ID 只使用字母、数字和下划线。";
            var web = LoadCatalog();
            if (web == null || web.Resolve(XSitePage.HomeAddress).Page?.PagePrefab == null)
                return "找不到 X 站点页面模板。";
            if (Content.FindProfile(key) != null || !web.ResolveAddressInput(AddressOf(key)).IsError)
                return "这个账号 ID 或个人页地址已存在。";
            return null;
        }

        protected override void Initialize(SerializedProperty row, string key)
        {
            if (Tab == 0)
            {
                Set(row, "Id", key);
                Set(row, "Name", key);
                Set(row, "Bio", string.Empty);
                Set(row, "Avatar", (UnityEngine.Object)null);
                Set(row, "Cover", (UnityEngine.Object)null);
                return;
            }

            Set(row, "Id", Guid.NewGuid().ToString("N"));
            Set(row, "AuthorId", Content.LocalProfile?.Id ?? Content.Profiles.FirstOrDefault()?.Id ?? string.Empty);
            Set(row, "TimeLabel", string.Empty);
            Set(row, "Text", string.Empty);
            Set(row, "Photo", (UnityEngine.Object)null);
            Set(row, "Likes", 0);
        }

        protected override void OnAdded(SerializedProperty row)
        {
            if (Tab != 0)
                return;
            var web = LoadCatalog();
            using var catalog = new SerializedObject(web);
            var page = Append(catalog.FindProperty("_pages"));
            var prefab = web.Resolve(XSitePage.HomeAddress).Page.PagePrefab;
            SitePageEditor.InitializePage(page, AddressOf(Text(row, "Id")), $"{Text(row, "Name")} · X", prefab);
            catalog.ApplyModifiedProperties();
        }

        protected override string CannotDelete(SerializedProperty row)
        {
            if (Tab != 0)
                return null;

            string id = Text(row, "Id");
            if (string.Equals(id, Content.LocalProfile?.Id, StringComparison.OrdinalIgnoreCase))
                return "请先将玩家账号切换到其他账号。";
            if (Content.Posts.Any(post => string.Equals(post.AuthorId, id, StringComparison.OrdinalIgnoreCase)))
                return "请先改派或删除这个账号的动态。";
            var catalog = LoadCatalog();
            return catalog == null ? null : SitePageEditor.FindReference(catalog, AddressOf(id));
        }

        protected override void BeforeDelete(SerializedProperty row)
        {
            if (Tab != 0)
                return;
            var web = LoadCatalog();
            if (web == null)
                return;
            using var catalog = new SerializedObject(web);
            var pages = catalog.FindProperty("_pages");
            int index = SitePageEditor.FindPage(pages, AddressOf(Text(row, "Id")));
            if (index >= 0)
            {
                pages.DeleteArrayElementAtIndex(index);
                catalog.ApplyModifiedProperties();
            }
        }

        protected override void SaveAssets()
        {
            base.SaveAssets();
            var web = LoadCatalog();
            if (web == null)
                return;

            using var catalog = new SerializedObject(web);
            var pages = catalog.FindProperty("_pages");
            foreach (var account in Content.Profiles)
            {
                int index = SitePageEditor.FindPage(pages, AddressOf(account.Id));
                if (index >= 0)
                    Set(pages.GetArrayElementAtIndex(index), "_title", $"{TitleOr(account.Name, account.Id)} · X");
            }
            catalog.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(web);
        }

        protected override IEnumerable<string> ValidateContent()
        {
            var web = LoadCatalog();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Content.LocalProfile == null)
                yield return "玩家账号未指定或已不存在。";
            foreach (var profile in Content.Profiles)
            {
                if (!HandlePattern.IsMatch(profile.Id ?? string.Empty) || !ids.Add(profile.Id))
                    yield return $"重复或无效的账号 ID：{profile.Id}";
                if (web == null || web.Resolve(AddressOf(profile.Id)).Page?.PagePrefab is not XSitePage)
                    yield return $"找不到 @{profile.Id} 的个人页。";
            }
            ids.Clear();
            foreach (var post in Content.Posts)
            {
                if (string.IsNullOrWhiteSpace(post.Id) || !ids.Add(post.Id))
                    yield return $"重复或空白的动态 ID：{post.Id}";
                if (Content.FindProfile(post.AuthorId) == null)
                    yield return $"动态「{post.Id}」的作者不存在。";
                if (string.IsNullOrWhiteSpace(post.Text) && post.Photo == null)
                    yield return $"动态「{post.Id}」缺少正文或配图。";
            }
        }
    }
}
