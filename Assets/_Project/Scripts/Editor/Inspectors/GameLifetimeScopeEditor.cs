using System;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using WWDialogue;
using WWSave;
using WWSave.Editor;

namespace DesktopGame.Editor
{
    [CustomEditor(typeof(GameLifetimeScope))]
    public sealed class GameLifetimeScopeEditor : UnityEditor.Editor
    {
        private GameSaveManager _saveManager;
        private PetStateStore _petState;
        private DesktopPetGrowth _petGrowth;
        private StoryProgressService _storyProgress;
        private BrowserHistoryStore _browserHistory;
        private ComputerFileSystemStore _computerFs;
        private SaveSystem _liveSystem;
        private VisualElement _panelBody;
        private bool _refreshQueued;

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            var section = new VisualElement();
            section.style.marginTop = 12;
            section.style.paddingTop = 8;
            section.style.paddingBottom = 8;
            section.style.paddingLeft = 8;
            section.style.paddingRight = 8;
            section.style.borderTopWidth = 1;
            section.style.borderBottomWidth = 1;
            section.style.borderLeftWidth = 1;
            section.style.borderRightWidth = 1;
            var border = new Color(0.32f, 0.32f, 0.32f, 0.65f);
            section.style.borderTopColor = border;
            section.style.borderBottomColor = border;
            section.style.borderLeftColor = border;
            section.style.borderRightColor = border;
            section.style.borderTopLeftRadius = 4;
            section.style.borderTopRightRadius = 4;
            section.style.borderBottomLeftRadius = 4;
            section.style.borderBottomRightRadius = 4;
            section.style.backgroundColor = new Color(0.18f, 0.18f, 0.18f, 0.28f);

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 6;

            var title = new Label("存档系统面板 (GameSaveManager)");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.flexGrow = 1;
            header.Add(title);

            var openWorkbench = new Button(() =>
            {
                if (EditorApplication.isPlaying)
                    SaveWorkbench.OpenLive();
                else
                    SaveWorkbench.OpenDisk();
            })
            { text = "打开存档工作台" };
            openWorkbench.style.height = 20;
            header.Add(openWorkbench);

            section.Add(header);

            _panelBody = new VisualElement();
            section.Add(_panelBody);
            root.Add(section);

            root.RegisterCallback<AttachToPanelEvent>(_ => BindLiveEvents());
            root.RegisterCallback<DetachFromPanelEvent>(_ => UnbindLiveEvents());

            BindLiveEvents();
            RebuildPanel();
            return root;
        }

        private void BindLiveEvents()
        {
            UnbindLiveEvents();
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            if (!EditorApplication.isPlaying)
                return;

            _saveManager = TryResolve<GameSaveManager>();
            _petState = TryResolve<PetStateStore>();
            _petGrowth = TryResolve<DesktopPetGrowth>();
            _storyProgress = TryResolve<StoryProgressService>();
            _browserHistory = TryResolve<BrowserHistoryStore>();
            _computerFs = TryResolve<ComputerFileSystemStore>();
            if (_storyProgress != null)
                _storyProgress.Changed += OnSaveDataChanged;
            if (_browserHistory != null)
                _browserHistory.Changed += OnSaveDataChanged;
            if (_computerFs != null)
                _computerFs.Changed += OnSaveDataChanged;
            if (_petState != null)
            {
                _petState.RadialSlotsChanged += OnSaveDataChanged;
                _petState.PetGrowthChanged += OnSaveDataChanged;
                _petState.OutfitChanged += OnOutfitChanged;
                _petState.DialogueProgressRestored += OnDialogueProgressRestored;
            }

            if (_saveManager != null)
            {
                _saveManager.SaveModeChanged += OnBoolStateChanged;
                _saveManager.DirtyStateChanged += OnBoolStateChanged;

                var systems = SaveSystem.GetLiveSystems();
                for (int i = 0; i < systems.Count; i++)
                {
                    if (string.Equals(systems[i].DirectoryPath, _saveManager.SaveDirectory, StringComparison.OrdinalIgnoreCase))
                    {
                        _liveSystem = systems[i];
                        _liveSystem.OperationCompleted += OnOperationCompleted;
                        break;
                    }
                }
            }
        }

        private void UnbindLiveEvents()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;

            if (_saveManager != null)
            {
                _saveManager.SaveModeChanged -= OnBoolStateChanged;
                _saveManager.DirtyStateChanged -= OnBoolStateChanged;
                _saveManager = null;
            }

            if (_petState != null)
            {
                _petState.RadialSlotsChanged -= OnSaveDataChanged;
                _petState.PetGrowthChanged -= OnSaveDataChanged;
                _petState.OutfitChanged -= OnOutfitChanged;
                _petState.DialogueProgressRestored -= OnDialogueProgressRestored;
                _petState = null;
            }

            _petGrowth = null;

            if (_storyProgress != null)
            {
                _storyProgress.Changed -= OnSaveDataChanged;
                _storyProgress = null;
            }

            if (_browserHistory != null)
            {
                _browserHistory.Changed -= OnSaveDataChanged;
                _browserHistory = null;
            }

            if (_computerFs != null)
            {
                _computerFs.Changed -= OnSaveDataChanged;
                _computerFs = null;
            }

            if (_liveSystem != null)
            {
                _liveSystem.OperationCompleted -= OnOperationCompleted;
                _liveSystem = null;
            }
        }

        private void OnPlayModeStateChanged(PlayModeStateChange _)
        {
            QueueRebuild(rebind: true);
        }

        private void OnSaveDataChanged() => QueueRebuild();
        private void OnOutfitChanged(string _) => QueueRebuild();
        private void OnDialogueProgressRestored(System.Collections.Generic.IReadOnlyList<DialogueProgressRecord> _) => QueueRebuild();
        private void OnBoolStateChanged(bool _) => QueueRebuild();
        private void OnOperationCompleted(SaveOperationRecord _) => QueueRebuild();

        private void QueueRebuild(bool rebind = false)
        {
            if (_refreshQueued)
                return;

            _refreshQueued = true;
            EditorApplication.delayCall += () =>
            {
                _refreshQueued = false;
                if (!this || _panelBody == null)
                    return;
                if (rebind)
                    BindLiveEvents();
                RebuildPanel();
            };
        }

        private T TryResolve<T>() where T : class
        {
            var scope = target as GameLifetimeScope;
            if (scope == null || scope.Container == null)
                return null;

            return scope.Container.TryResolve(typeof(T), out var resolved)
                ? resolved as T
                : null;
        }

        private void RebuildPanel()
        {
            if (_panelBody == null)
                return;

            _panelBody.Clear();

            if (!EditorApplication.isPlaying)
            {
                AddKeyValue(_panelBody, "手动槽位上限", $"{GameSaveManager.ManualSlotCount} 个 (manual-slot-1 ~ {GameSaveManager.ManualSlotCount})");
                AddKeyValue(_panelBody, "已注册全局块", "pet_radial_wheel, story_progress, computer_fs, desktop_apps, chat_save, browser_*, xsite_*");
                AddKeyValue(_panelBody, "默认存档目录", SavePaths.DefaultDirectory);

                var row = MakeRow();
                var revealBtn = new Button(() =>
                {
                    if (Directory.Exists(SavePaths.DefaultDirectory))
                        EditorUtility.RevealInFinder(SavePaths.DefaultDirectory);
                    else
                        EditorUtility.DisplayDialog("存档目录不存在", $"尚未生成存档目录：\n{SavePaths.DefaultDirectory}", "确定");
                })
                { text = "打开存档文件夹" };
                row.Add(revealBtn);
                _panelBody.Add(row);

                _panelBody.Add(new HelpBox("进入 Play Mode 并选中场景中的 GameLifetimeScope 后，可实时查看/调试存档状态、服装、轮盘动作和对话进度。", HelpBoxMessageType.Info));
                return;
            }

            if (_saveManager == null)
            {
                _saveManager = TryResolve<GameSaveManager>();
                _petState = TryResolve<PetStateStore>();
                _petGrowth = TryResolve<DesktopPetGrowth>();
                _storyProgress = TryResolve<StoryProgressService>();
                _browserHistory = TryResolve<BrowserHistoryStore>();
                _computerFs = TryResolve<ComputerFileSystemStore>();
                if (_saveManager != null)
                    BindLiveEvents();
            }

            if (_saveManager == null)
            {
                _panelBody.Add(new HelpBox("当前选中的是 Prefab 资产或容器尚未构建。请在 Hierarchy（DontDestroyOnLoad）中选中运行时的 GameLifetimeScope。", HelpBoxMessageType.Info));
                return;
            }

            // 1. Status badges
            var badgeRow = MakeRow();
            badgeRow.style.marginBottom = 6;
            badgeRow.Add(MakeBadge(
                _saveManager.IsAutoSave ? "自动存档模式" : "手动存档模式",
                _saveManager.IsAutoSave ? new Color(0.18f, 0.48f, 0.72f, 0.9f) : new Color(0.45f, 0.36f, 0.72f, 0.9f)));
            badgeRow.Add(MakeBadge(
                _saveManager.HasUnsavedChanges ? "有未保存改动 *" : "状态已同步",
                _saveManager.HasUnsavedChanges ? new Color(0.80f, 0.42f, 0.14f, 0.92f) : new Color(0.24f, 0.58f, 0.36f, 0.9f)));
            if (_saveManager.LastError != SaveError.None)
                badgeRow.Add(MakeBadge($"异常: {_saveManager.LastError}", new Color(0.75f, 0.22f, 0.22f, 0.92f)));
            _panelBody.Add(badgeRow);

            // 2. Session metadata
            string campaignShort = string.IsNullOrEmpty(_saveManager.CampaignId)
                ? "—"
                : (_saveManager.CampaignId.Length > 10 ? _saveManager.CampaignId.Substring(0, 10) + "…" : _saveManager.CampaignId);
            AddKeyValue(_panelBody, "活跃槽位", _saveManager.ActiveSlotId ?? "— (未关联槽位)");
            AddKeyValue(_panelBody, "Campaign", campaignShort, _saveManager.CampaignId);
            AddKeyValue(_panelBody, "最近操作",
                string.IsNullOrEmpty(_saveManager.LastOperation)
                    ? "—"
                    : $"{_saveManager.LastOperation} ({(_saveManager.LastError == SaveError.None ? "成功" : _saveManager.LastError.ToString())}) · 排队 {_saveManager.PendingOperations}");
            AddKeyValue(_panelBody, "存档目录", _saveManager.SaveDirectory, _saveManager.SaveDirectory);

            // Quick controls
            var ctrlRow = MakeRow();
            ctrlRow.style.marginTop = 4;
            ctrlRow.style.marginBottom = 8;
            ctrlRow.Add(new Button(() => _saveManager.SetAutoSaveAsync(!_saveManager.IsAutoSave).Forget())
            { text = _saveManager.IsAutoSave ? "切到手动存档" : "切到自动存档" });
            ctrlRow.Add(new Button(() => _saveManager.SaveToManualSlotAsync(0).Forget())
            { text = "存至槽 1" });
            ctrlRow.Add(new Button(() => SaveWorkbench.OpenHistory())
            { text = "操作流水" });
            ctrlRow.Add(new Button(() =>
            {
                if (Directory.Exists(_saveManager.SaveDirectory))
                    EditorUtility.RevealInFinder(_saveManager.SaveDirectory);
            })
            { text = "打开目录" });
            _panelBody.Add(ctrlRow);

            if (_storyProgress != null)
            {
                var storyState = _storyProgress.CaptureState();
                var storyFoldout = new Foldout { text = $"剧情进度：第 {storyState.CurrentDay} 天 ({storyState.CompletedMilestoneIds.Count} 里程碑)", value = true };
                if (storyState.CompletedMilestoneIds.Count > 0)
                    AddKeyValue(storyFoldout, "已完成", string.Join(", ", storyState.CompletedMilestoneIds));
                var storyRow = MakeRow();
                storyRow.Add(new Button(() => _storyProgress.AdvanceDayAsync(_storyProgress.CurrentDay).Forget()) { text = "推进 +1 天" });
                storyRow.Add(new Button(StoryProgressWindow.Open) { text = "打开天数与黑板调试" });
                storyFoldout.Add(storyRow);
                _panelBody.Add(storyFoldout);
            }

            if (_petGrowth != null)
            {
                var g = _petGrowth.State;
                var growthFoldout = new Foldout { text = $"桌宠成长：{_petGrowth.ActiveForm?.Label ?? g.FormId} ({g.FormId})", value = true };
                AddKeyValue(growthFoldout, "已解锁形态", g.UnlockedForms.Count == 0 ? "—" : string.Join(", ", g.UnlockedForms));
                AddKeyValue(growthFoldout, "已学会技能", g.LearnedSkills.Count == 0 ? "—" : string.Join(", ", g.LearnedSkills));
                AddKeyValue(growthFoldout, "说话风格", string.IsNullOrWhiteSpace(g.SpeechStyleId) ? "silent" : g.SpeechStyleId);
                _panelBody.Add(growthFoldout);
            }

            if (_petState != null)
            {
                // 3. Outfit
                var outfitFoldout = new Foldout { text = $"当前服装：{FormatOutfitName(_petState.ActiveOutfitId)}", value = true };
                var outfitRow = MakeRow();
                var defaultBtn = new Button(() => _petState.SetOutfitAsync(VivianOutfitIds.Default).Forget()) { text = "切换默认服装" };
                var swimsuitBtn = new Button(() => _petState.SetOutfitAsync(VivianOutfitIds.Swimsuit).Forget()) { text = "切换泳装" };
                defaultBtn.SetEnabled(_petState.ActiveOutfitId != VivianOutfitIds.Default);
                swimsuitBtn.SetEnabled(_petState.ActiveOutfitId != VivianOutfitIds.Swimsuit);
                outfitRow.Add(defaultBtn);
                outfitRow.Add(swimsuitBtn);
                outfitFoldout.Add(outfitRow);
                _panelBody.Add(outfitFoldout);

                // 4. Radial Slots
                var slots = _petState.RadialSlotIds;
                var radialFoldout = new Foldout { text = $"桌宠轮盘动作 ({slots.Count} 槽)", value = true };
                for (int i = 0; i < slots.Count; i++)
                {
                    string posName = i < PetActionCatalog.SlotPositionNames.Length
                        ? PetActionCatalog.SlotPositionNames[i]
                        : $"槽 {i + 1}";
                    var def = PetActionCatalog.GetOrDefault(slots[i]);
                    AddKeyValue(radialFoldout, posName, $"{def.PickerLabel}  ({slots[i]})");
                }
                var resetRadialBtn = new Button(() => _petState.SetRadialSlotsAsync(null).Forget())
                { text = "重置为默认轮盘动作" };
                resetRadialBtn.style.marginTop = 4;
                radialFoldout.Add(resetRadialBtn);
                _panelBody.Add(radialFoldout);

                // 5. Dialogue Progress
                var progress = _petState.DialogueProgress;
                var dialogueFoldout = new Foldout { text = $"对话进度记录 ({progress.Count} 条)", value = true };
                if (progress.Count == 0)
                {
                    var empty = new Label("暂无已完成的对话记录。");
                    empty.style.opacity = 0.7f;
                    empty.style.marginLeft = 4;
                    dialogueFoldout.Add(empty);
                }
                else
                {
                    for (int i = 0; i < progress.Count; i++)
                    {
                        var rec = progress[i];
                        if (rec == null) continue;
                        AddKeyValue(dialogueFoldout, rec.Id, $"完成 {rec.Count} 次");
                    }

                    var clearDialogueBtn = new Button(() =>
                    {
                        if (EditorUtility.DisplayDialog("清空对话进度",
                            "确定清空当前存档中的全部对话完成记录吗？（用于重新测试首次触发台词）", "清空", "取消"))
                        {
                            _petState.ResetDialogueProgressAsync().Forget();
                            QueueRebuild();
                        }
                    })
                    { text = "清空对话进度" };
                    clearDialogueBtn.style.marginTop = 4;
                    dialogueFoldout.Add(clearDialogueBtn);
                }
                _panelBody.Add(dialogueFoldout);
            }

            // 6. Browser Search History
            if (_browserHistory != null)
            {
                var entries = _browserHistory.Entries;
                var browserFoldout = new Foldout { text = $"浏览器搜索记录 ({entries.Count} 条)", value = true };
                if (entries.Count == 0)
                {
                    var empty = new Label("暂无浏览器搜索记录。");
                    empty.style.opacity = 0.7f;
                    empty.style.marginLeft = 4;
                    browserFoldout.Add(empty);
                }
                else
                {
                    for (int i = 0; i < entries.Count; i++)
                        AddKeyValue(browserFoldout, $"#{i + 1}", entries[i]);

                    var clearHistoryBtn = new Button(() =>
                    {
                        if (EditorUtility.DisplayDialog("清空浏览记录",
                            "确定清空当前存档中的全部浏览器搜索记录吗？", "清空", "取消"))
                        {
                            _browserHistory.ClearAsync().Forget();
                        }
                    })
                    { text = "清空浏览记录" };
                    clearHistoryBtn.style.marginTop = 4;
                    browserFoldout.Add(clearHistoryBtn);
                }
                _panelBody.Add(browserFoldout);
            }

            // 7. My Computer Folders & Files
            if (_computerFs != null)
            {
                var folders = _computerFs.UserFolders;
                var files = _computerFs.AllFiles;
                var fsFoldout = new Foldout { text = $"我的电脑 ({folders.Count} 用户文件夹 · {files.Count} 文件)", value = true };
                if (folders.Count == 0)
                {
                    var empty = new Label("暂无用户创建的文件夹。");
                    empty.style.opacity = 0.7f;
                    empty.style.marginLeft = 4;
                    fsFoldout.Add(empty);
                }
                else
                {
                    for (int i = 0; i < folders.Count; i++)
                    {
                        var folder = folders[i];
                        string pathText = _computerFs.GetDisplayPath(folder.Id);
                        if (folder.ParentId == ComputerFileSystemStore.DesktopId && folder.DesktopColumn >= 0 && folder.DesktopRow >= 0)
                            pathText += $"  [桌面 {folder.DesktopColumn},{folder.DesktopRow}]";
                        AddKeyValue(fsFoldout, folder.Name, pathText, $"Id: {folder.Id}");
                    }
                }

                for (int i = 0; i < files.Count; i++)
                {
                    var file = files[i];
                    var kind = file.IsCorrupted ? ComputerFileKind.Corrupted : ComputerFileExtensions.ResolveKind(file.Extension);
                    string loc = _computerFs.GetDisplayPath(file.ParentId);
                    if (file.ParentId == ComputerFileSystemStore.DesktopId && file.DesktopColumn >= 0 && file.DesktopRow >= 0)
                        loc += $"  [桌面 {file.DesktopColumn},{file.DesktopRow}]";
                    AddKeyValue(fsFoldout, file.FullName, $"[{ComputerFileExtensions.GetKindDisplayName(kind)}]  {loc}", $"Id: {file.Id}");
                }

                if (folders.Count > 0 || files.Count > 0)
                {
                    var clearFoldersBtn = new Button(() =>
                    {
                        if (EditorUtility.DisplayDialog("清空用户文件夹与文件",
                            "确定删除「我的电脑」中全部用户新建的文件夹与文件吗？（内置目录与内置文件不受影响）", "清空", "取消"))
                        {
                            _computerFs.ClearUserFoldersAsync().Forget();
                        }
                    })
                    { text = "清空用户文件夹与文件" };
                    clearFoldersBtn.style.marginTop = 4;
                    fsFoldout.Add(clearFoldersBtn);
                }
                _panelBody.Add(fsFoldout);
            }
        }

        private static string FormatOutfitName(string outfitId)
        {
            return VivianOutfitIds.Normalize(outfitId) == VivianOutfitIds.Swimsuit
                ? "泳装 (swimsuit)"
                : "默认服装 (default)";
        }

        private static VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.Center;
            return row;
        }

        private static Label MakeBadge(string text, Color bg)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.fontSize = 11;
            label.style.color = Color.white;
            label.style.backgroundColor = bg;
            label.style.paddingLeft = 6;
            label.style.paddingRight = 6;
            label.style.paddingTop = 2;
            label.style.paddingBottom = 2;
            label.style.marginRight = 6;
            label.style.marginBottom = 2;
            label.style.borderTopLeftRadius = 3;
            label.style.borderTopRightRadius = 3;
            label.style.borderBottomLeftRadius = 3;
            label.style.borderBottomRightRadius = 3;
            return label;
        }

        private static void AddKeyValue(VisualElement parent, string key, string value, string tooltip = null)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginBottom = 2;

            var k = new Label(key);
            k.style.width = 110;
            k.style.minWidth = 110;
            k.style.opacity = 0.78f;
            k.style.overflow = Overflow.Hidden;
            k.style.textOverflow = TextOverflow.Ellipsis;
            k.style.whiteSpace = WhiteSpace.NoWrap;

            var v = new Label(value ?? "—");
            v.style.flexGrow = 1;
            v.style.overflow = Overflow.Hidden;
            v.style.textOverflow = TextOverflow.Ellipsis;
            v.style.whiteSpace = WhiteSpace.NoWrap;
            if (!string.IsNullOrEmpty(tooltip))
                v.tooltip = tooltip;

            row.Add(k);
            row.Add(v);
            parent.Add(row);
        }
    }
}
