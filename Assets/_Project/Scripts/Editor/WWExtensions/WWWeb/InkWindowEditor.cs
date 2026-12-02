using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using WWWeb;

namespace DesktopGame.Editor
{
    internal sealed class InkWindowEditor : SitePageEditor
    {
        private const string IndexAddress = "www.inkwindow.com/blog";
        private static readonly string[] SectionNames = { "文章" };

        protected override string SiteAddress => IndexAddress;
        protected override string[] Sections => SectionNames;
        protected override string RoutePrefix => "www.inkwindow.com/";
        protected override WebPageView ArticlePrefab => AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_Project/Prefabs/UI/DesktopScene/Browser/InkWindowArticlePage.prefab")?.GetComponent<InkWindowArticlePage>();
        protected override bool ShowBodyLinks => false;
        protected override bool CanReorder => false;

        [MenuItem("DesktopGame/网页内容/随笔", false, 102)]
        private static void Open() => OpenWindow<InkWindowEditor>("窗边手记编辑器");

        protected override bool Includes(SerializedProperty row) => At(row, "_pagePrefab").objectReferenceValue is InkWindowArticlePage;

        protected override string CheckNewKey(string key) =>
            FindPage(Records, IndexAddress) < 0 ? "找不到博客索引。" : base.CheckNewKey(key);

        protected override void DrawArticleDetails(VisualElement container, SerializedProperty row)
        {
            Field(container, At(row, "_section"), "分类");
            SpriteField(container, At(row, "_image"), "文章配图");
        }

        protected override void Initialize(SerializedProperty row, string key)
        {
            base.Initialize(row, key);
            Set(row, "_section", "随笔");
        }

        protected override void OnAdded(SerializedProperty row)
        {
            var links = IndexLinks();
            int index = links.arraySize;
            if (index > 0 && Text(links.GetArrayElementAtIndex(index - 1), "_target") == "www.inkwindow.com")
                index--;
            links.InsertArrayElementAtIndex(index);
            var link = links.GetArrayElementAtIndex(index);
            Set(link, "_target", Text(row, "_url"));
            Set(link, "_label", Text(row, "_title"));
        }

        protected override string CannotDelete(SerializedProperty row) =>
            FindReference(Catalog, Text(row, "_url"), IndexAddress);

        protected override void BeforeDelete(SerializedProperty row)
        {
            var article = Catalog.Resolve(Text(row, "_url")).Page;
            var links = IndexLinks();
            if (links == null)
                return;
            for (int i = links.arraySize - 1; i >= 0; i--)
            {
                var link = links.GetArrayElementAtIndex(i);
                if (article != null && ReferenceEquals(Catalog.Resolve(Text(link, "_target")).Page, article))
                    links.DeleteArrayElementAtIndex(i);
            }
        }

        protected override void SaveAssets()
        {
            var links = IndexLinks();
            if (links != null)
                foreach (var link in Items(links))
                {
                    var page = Catalog.Resolve(Text(link, "_target")).Page;
                    if (page?.PagePrefab is InkWindowArticlePage && !string.IsNullOrWhiteSpace(page.Title))
                        Set(link, "_label", page.Title);
                }

            Data.ApplyModifiedProperties();
            base.SaveAssets();
        }

        protected override IEnumerable<string> ValidateContent() => ValidatePages(Includes);

        private SerializedProperty IndexLinks()
        {
            var pages = Records;
            int index = FindPage(pages, IndexAddress);
            return index < 0 ? null : At(pages.GetArrayElementAtIndex(index), "_links");
        }
    }
}
