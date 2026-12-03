using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.UIElements;
using WWWeb;

namespace DesktopGame.Editor
{
    internal sealed class NewsSiteEditor : SitePageEditor
    {
        private const string NewsHome = "desk.local/news/home";
        private static readonly string[] SectionNames = { "报道", "首页推荐" };

        protected override string SiteAddress => NewsHome;
        protected override string[] Sections => SectionNames;
        protected override string RoutePrefix => "desk.local/news/";
        protected override WebPageView ArticlePrefab => Catalog.Resolve(NewsHome).Page?.PagePrefab;
        protected override SerializedProperty Records => Tab == 0 ? base.Records : Data.FindProperty("_news");
        protected override string NewKeyLabel => Tab == 0 ? base.NewKeyLabel : null;
        protected override bool CanReorder => Tab == 1;

        [MenuItem("DesktopGame/网页内容/新闻", false, 103)]
        private static void Open() => OpenWindow<NewsSiteEditor>("今日新闻编辑器");

        protected override bool Includes(SerializedProperty row) => Tab == 1 || IsArticle(row);

        private static bool IsArticle(SerializedProperty row) =>
            At(row, "_pagePrefab").objectReferenceValue is NewsSitePage &&
            !string.Equals(Text(row, "_url"), NewsHome, StringComparison.OrdinalIgnoreCase);

        protected override (string Title, string Secondary) Describe(SerializedProperty row) =>
            Tab == 0 ? base.Describe(row) : (TitleOr(Text(row, "_title"), "未命名推荐"), Text(row, "_target"));

        protected override void DrawRecord(VisualElement container, SerializedProperty row)
        {
            if (Tab == 0)
            {
                base.DrawRecord(container, row);
                return;
            }

            Field(container, At(row, "_title"), "推荐标题");
            string path = At(row, "_target").propertyPath;
            var addresses = Catalog.Pages.Where(page => !page.AddressInputOnly && page.PagePrefab is NewsSitePage && page.Url != NewsHome)
                .Select(page => page.Url).ToList();
            Pick(container, "目标报道", addresses, Text(row, "_target"),
                next => ApplyChoice(path, prop => prop.stringValue = next),
                address => string.IsNullOrEmpty(address) ? "请选择报道" : address);
            SpriteField(container, At(row, "_image"), "推荐配图");
            LongText(container, At(row, "_summary"), "摘要", 130);
            Field(container, At(row, "_requiredConditionKey"), "显示条件 Key (如 story.day)");
            Field(container, At(row, "_requiredConditionValue"), "显示条件期望值 (留空表示非空/为真)");
        }

        protected override string CheckNewKey(string key) => Tab == 0 ? base.CheckNewKey(key) : null;

        protected override void Initialize(SerializedProperty row, string key)
        {
            if (Tab == 0)
            {
                base.Initialize(row, key);
                return;
            }

            Set(row, "_title", string.Empty);
            Set(row, "_summary", string.Empty);
            Set(row, "_target", string.Empty);
            Set(row, "_image", (UnityEngine.Object)null);
            Set(row, "_requiredConditionKey", string.Empty);
            Set(row, "_requiredConditionValue", string.Empty);
        }

        protected override string CannotDelete(SerializedProperty row) =>
            Tab == 0 ? FindReference(Catalog, Text(row, "_url")) : null;

        protected override IEnumerable<string> ValidateContent()
        {
            foreach (string issue in ValidatePages(IsArticle))
                yield return issue;

            foreach (var entry in Catalog.News)
            {
                string title = TitleOr(entry.Title, "未命名推荐");
                if (string.IsNullOrWhiteSpace(entry.Title) || string.IsNullOrWhiteSpace(entry.Summary))
                    yield return $"「{title}」缺少推荐标题或摘要。";
                if (Catalog.Resolve(entry.Target).IsError)
                    yield return $"「{title}」的目标网址无法访问。";
            }
        }
    }
}
