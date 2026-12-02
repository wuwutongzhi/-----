using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace WWWeb.Editor
{
    public sealed class WebSiteEditorWindow : EditorWindow
    {
        private const int HomeIndex = -1;
        private const int NewsIndex = -2;

        [SerializeField] private WebSiteCatalog _catalog;
        [SerializeField] private int _selectedIndex = HomeIndex;

        private SerializedObject _serialized;
        private ObjectField _catalogField;
        private ToolbarSearchField _search;
        private Button _save;
        private Button _validate;
        private HelpBox _chooseCatalog;
        private VisualElement _workspace;
        private ScrollView _pages;
        private ScrollView _details;
        private ScrollView _diagnostics;
        private Button _openPrefab;
        private int _pageCount;
        private bool _showDiagnostics;

        [MenuItem("WW/Web/站点编辑器", false, 30)]
        public static void Open() => Open(Selection.activeObject as WebSiteCatalog);

        private static void Open(WebSiteCatalog catalog)
        {
            var window = GetWindow<WebSiteEditorWindow>();
            window.titleContent = new GUIContent("WWWeb 站点编辑器");
            window.minSize = new Vector2(720, 430);
            if (catalog && window._catalog != catalog)
                window.SetCatalog(catalog);
            window.Show();
            window.Focus();
        }

        [OnOpenAsset(1)]
        private static bool OnOpenAsset(int instanceId, int line)
        {
#if UNITY_6000_3_OR_NEWER
            var asset = EditorUtility.EntityIdToObject(instanceId);
#else
            var asset = EditorUtility.InstanceIDToObject(instanceId);
#endif
            if (asset is not WebSiteCatalog catalog)
                return false;

            Open(catalog);
            return true;
        }

        private void OnEnable() => Undo.undoRedoPerformed += OnUndoRedo;

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            ReleaseBinding();
        }

        public void CreateGUI()
        {
            ReleaseBinding();
            var root = rootVisualElement;
            root.Clear();
            var scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            var stylesheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(Path.ChangeExtension(scriptPath, ".uss"));
            if (stylesheet && !root.styleSheets.Contains(stylesheet))
                root.styleSheets.Add(stylesheet);

            var toolbar = new Toolbar();
            _catalogField = new ObjectField("站点目录")
            {
                objectType = typeof(WebSiteCatalog),
                allowSceneObjects = false
            };
            _catalogField.AddToClassList("wwweb-catalog");
            _catalogField.RegisterValueChangedCallback(evt => SetCatalog(evt.newValue as WebSiteCatalog));
            toolbar.Add(_catalogField);
            _save = new ToolbarButton(SaveCatalog) { text = "保存" };
            _validate = new ToolbarButton(ToggleDiagnostics) { text = "检查链接" };
            toolbar.Add(_save);
            toolbar.Add(_validate);
            root.Add(toolbar);

            _chooseCatalog = new HelpBox("请选择一个站点目录资产。", HelpBoxMessageType.Info);
            root.Add(_chooseCatalog);
            _workspace = new TwoPaneSplitView(0, 250, TwoPaneSplitViewOrientation.Horizontal);
            _workspace.AddToClassList("wwweb-workspace");
            root.Add(_workspace);

            var sidebar = new VisualElement();
            sidebar.AddToClassList("wwweb-sidebar");
            _workspace.Add(sidebar);
            _search = new ToolbarSearchField { tooltip = "搜索标题、地址或别名" };
            _search.RegisterValueChangedCallback(_ => RebuildPageList());
            var sidebarToolbar = new Toolbar();
            sidebarToolbar.Add(_search);
            sidebarToolbar.Add(new ToolbarButton(AddPage) { text = "新建网页" });
            sidebar.Add(sidebarToolbar);
            _pages = new ScrollView();
            _pages.AddToClassList("wwweb-pages");
            _pages.contentContainer.AddToClassList("wwweb-pane-content");
            sidebar.Add(_pages);

            var editor = new VisualElement();
            editor.AddToClassList("wwweb-editor");
            _workspace.Add(editor);
            _diagnostics = new ScrollView();
            _diagnostics.AddToClassList("wwweb-diagnostics");
            _diagnostics.contentContainer.AddToClassList("wwweb-pane-content");
            editor.Add(_diagnostics);
            _details = new ScrollView();
            _details.AddToClassList("wwweb-details");
            _details.contentContainer.AddToClassList("wwweb-pane-content");
            editor.Add(_details);

            if (!_catalog && Selection.activeObject is WebSiteCatalog selected)
                _catalog = selected;
            if (!_catalog)
            {
                var catalogs = AssetDatabase.FindAssets("t:WebSiteCatalog");
                if (catalogs.Length == 1)
                    _catalog = AssetDatabase.LoadAssetAtPath<WebSiteCatalog>(AssetDatabase.GUIDToAssetPath(catalogs[0]));
            }

            BindCatalog();
        }

        private void SetCatalog(WebSiteCatalog catalog)
        {
            _catalog = catalog;
            _selectedIndex = HomeIndex;
            _showDiagnostics = false;
            if (_catalogField != null)
                BindCatalog();
        }

        private void BindCatalog()
        {
            ReleaseBinding();
            _catalogField.SetValueWithoutNotify(_catalog);
            bool hasCatalog = _catalog;
            _chooseCatalog.style.display = hasCatalog ? DisplayStyle.None : DisplayStyle.Flex;
            _workspace.style.display = hasCatalog ? DisplayStyle.Flex : DisplayStyle.None;
            _save.SetEnabled(hasCatalog);
            _validate.SetEnabled(hasCatalog);
            if (!hasCatalog)
                return;

            _serialized = new SerializedObject(_catalog);
            _pageCount = _catalog.Pages.Count;
            _workspace.TrackSerializedObjectValue(_serialized, OnCatalogChanged);
            RebuildSelection();
            RebuildDiagnostics();
        }

        private void ReleaseBinding()
        {
            _workspace?.Unbind();
            _serialized?.Dispose();
            _serialized = null;
        }

        private void OnCatalogChanged(SerializedObject serialized)
        {
            if (_pageCount != _catalog.Pages.Count)
            {
                _pageCount = _catalog.Pages.Count;
                RebuildSelection();
            }
            else
            {
                RebuildPageList();
                RefreshPrefabAction();
            }

            RebuildDiagnostics();
        }

        private void OnUndoRedo()
        {
            if (_serialized == null)
                return;

            _serialized.UpdateIfRequiredOrScript();
            _pageCount = _catalog.Pages.Count;
            RebuildSelection();
            RebuildDiagnostics();
        }

        private void RebuildSelection()
        {
            if (_selectedIndex >= _catalog.Pages.Count)
                _selectedIndex = HomeIndex;

            RebuildPageList();
            RebuildDetails();
        }

        private void RebuildPageList()
        {
            _pages.Clear();
            if (!_catalog)
                return;

            AddPageButton(HomeIndex, "浏览器主页", _catalog.Home?.Url);
            AddPageButton(NewsIndex, "首页新闻推荐", null);

            string search = _search.value?.Trim() ?? string.Empty;
            var pages = _catalog.Pages.Select((page, index) => (Page: page, Index: index))
                .Where(item => Matches(item.Page, search))
                .GroupBy(item => HostOf(item.Page?.Url), StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);

            bool hasResults = false;
            foreach (var group in pages)
            {
                hasResults = true;
                var label = new Label(group.Key);
                label.AddToClassList("wwweb-domain");
                _pages.Add(label);
                foreach (var item in group)
                    AddPageButton(item.Index, DisplayTitle(item.Page), item.Page?.Url);
            }

            if (!hasResults)
                _pages.Add(new HelpBox(search.Length == 0 ? "还没有站点页面。" : "没有匹配的站点页面。", HelpBoxMessageType.Info));
        }

        private void AddPageButton(int index, string title, string url)
        {
            var button = new Button(() =>
            {
                if (_selectedIndex == index)
                    return;

                _selectedIndex = index;
                RebuildSelection();
                _details.scrollOffset = Vector2.zero;
            });
            button.tooltip = url;
            button.AddToClassList("wwweb-page");
            button.EnableInClassList("wwweb-page--selected", _selectedIndex == index);

            var label = new Label(title);
            label.AddToClassList("wwweb-page-title");
            button.Add(label);
            if (!string.IsNullOrWhiteSpace(url))
            {
                var address = new Label(url);
                address.AddToClassList("wwweb-page-address");
                button.Add(address);
            }
            _pages.Add(button);
        }

        private void RebuildDetails()
        {
            _details.Unbind();
            _details.Clear();
            _openPrefab = null;
            if (_selectedIndex == NewsIndex)
            {
                _details.Add(new PropertyField(_serialized.FindProperty("_news"), "首页新闻推荐"));
            }
            else
            {
                var page = SelectedPageProperty();
                var heading = new Toolbar();
                heading.Add(new Label(_selectedIndex == HomeIndex ? "浏览器主页" : "网页设置"));
                heading.Add(new ToolbarSpacer { flex = true });
                _openPrefab = new ToolbarButton(OpenPrefab) { text = "打开 Prefab" };
                heading.Add(_openPrefab);
                if (_selectedIndex >= 0)
                    heading.Add(new ToolbarButton(RemovePage) { text = "删除网页" });
                _details.Add(heading);
                _details.Add(new PropertyField(page.FindPropertyRelative("_url"), "地址"));
                _details.Add(new PropertyField(page.FindPropertyRelative("_title"), "标题"));
                if (_selectedIndex != HomeIndex)
                    _details.Add(new PropertyField(page.FindPropertyRelative("_addressInputOnly"), "仅限输入完整地址"));
                _details.Add(new PropertyField(page.FindPropertyRelative("_aliases"), "搜索别名"));
                _details.Add(new PropertyField(page.FindPropertyRelative("_pagePrefab"), "页面 Prefab"));
                _details.Add(new PropertyField(page.FindPropertyRelative("_body"), "正文"));
                _details.Add(new PropertyField(page.FindPropertyRelative("_links"), "页面链接"));
                if (_selectedIndex != HomeIndex)
                {
                    _details.Add(new PropertyField(page.FindPropertyRelative("_requiredConditionKey"), "访问条件键 (可选)"));
                    _details.Add(new PropertyField(page.FindPropertyRelative("_requiredConditionValue"), "访问条件期望值"));
                }
                _details.Add(new PropertyField(page.FindPropertyRelative("_onVisitSignalKey"), "访问触发信号键 (可选)"));
                _details.Add(new PropertyField(page.FindPropertyRelative("_onVisitSignalPayload"), "访问信号参数"));
            }

            _details.Bind(_serialized);
            RefreshPrefabAction();
        }

        private SerializedProperty SelectedPageProperty() => _selectedIndex == HomeIndex
            ? _serialized.FindProperty("_home")
            : _serialized.FindProperty("_pages").GetArrayElementAtIndex(_selectedIndex);

        private void AddPage()
        {
            _serialized.Update();
            var pages = _serialized.FindProperty("_pages");
            int index = pages.arraySize;
            pages.arraySize = index + 1;
            var page = pages.GetArrayElementAtIndex(index);
            page.FindPropertyRelative("_url").stringValue = string.Empty;
            page.FindPropertyRelative("_title").stringValue = "新网页";
            page.FindPropertyRelative("_addressInputOnly").boolValue = false;
            page.FindPropertyRelative("_aliases").ClearArray();
            page.FindPropertyRelative("_body").stringValue = string.Empty;
            page.FindPropertyRelative("_section").stringValue = string.Empty;
            page.FindPropertyRelative("_image").objectReferenceValue = null;
            page.FindPropertyRelative("_links").ClearArray();
            page.FindPropertyRelative("_pagePrefab").objectReferenceValue = null;
            page.FindPropertyRelative("_requiredConditionKey").stringValue = string.Empty;
            page.FindPropertyRelative("_requiredConditionValue").stringValue = string.Empty;
            page.FindPropertyRelative("_onVisitSignalKey").stringValue = string.Empty;
            page.FindPropertyRelative("_onVisitSignalPayload").stringValue = string.Empty;
            Undo.SetCurrentGroupName("新建 WWWeb 网页");
            _serialized.ApplyModifiedProperties();

            _selectedIndex = index;
            _pageCount = pages.arraySize;
            _search.SetValueWithoutNotify(string.Empty);
            RebuildSelection();
            RebuildDiagnostics();
            _details.scrollOffset = Vector2.zero;
        }

        private void RemovePage()
        {
            string title = DisplayTitle(_catalog.Pages[_selectedIndex]);
            if (!EditorUtility.DisplayDialog("删除网页", $"删除「{title}」？可以通过撤销恢复。", "删除", "取消"))
                return;

            _serialized.Update();
            var pages = _serialized.FindProperty("_pages");
            pages.DeleteArrayElementAtIndex(_selectedIndex);
            Undo.SetCurrentGroupName("删除 WWWeb 网页");
            _serialized.ApplyModifiedProperties();

            _pageCount = pages.arraySize;
            _selectedIndex = Mathf.Min(_selectedIndex, _pageCount - 1);
            RebuildSelection();
            RebuildDiagnostics();
        }

        private void SaveCatalog()
        {
            _serialized.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(_catalog);
        }

        private void RefreshPrefabAction()
        {
            if (_openPrefab != null)
                _openPrefab.SetEnabled(GetPagePrefab());
        }

        private GameObject GetPagePrefab()
        {
            var view = SelectedPageProperty().FindPropertyRelative("_pagePrefab").objectReferenceValue as WebPageView;
            return view ? view.gameObject : null;
        }

        private void OpenPrefab()
        {
            var prefab = GetPagePrefab();
            if (prefab)
                AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GetAssetPath(prefab)));
        }

        private void ToggleDiagnostics()
        {
            _showDiagnostics = !_showDiagnostics;
            RebuildDiagnostics();
        }

        private void RebuildDiagnostics()
        {
            _diagnostics.Clear();
            _diagnostics.style.display = _showDiagnostics ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_showDiagnostics)
                return;

            var issues = WebSiteCatalogValidator.Validate(_catalog);
            if (issues.Count == 0)
                _diagnostics.Add(new HelpBox("未发现路由或链接问题。", HelpBoxMessageType.Info));
            foreach (string issue in issues)
                _diagnostics.Add(new HelpBox(issue, HelpBoxMessageType.Warning));
        }

        private static string DisplayTitle(WebPageDefinition page) =>
            string.IsNullOrWhiteSpace(page?.Title) ? "未命名网页" : page.Title;

        private static bool Matches(WebPageDefinition page, string query) =>
            query.Length == 0 || Contains(page?.Title, query) || Contains(page?.Url, query) ||
            (page?.Aliases?.Any(alias => Contains(alias, query)) ?? false);

        private static bool Contains(string value, string query) =>
            value?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private static string HostOf(string address)
        {
            string value = address?.Trim();
            if (string.IsNullOrEmpty(value))
                return "未设置域名";

            if (!value.Contains("://"))
                value = "https://" + value;
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length > 0
                ? uri.Host
                : "未设置域名";
        }
    }
}
