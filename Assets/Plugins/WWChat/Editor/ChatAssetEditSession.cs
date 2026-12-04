using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using static WWChat.Editor.ChatEditorUiHelpers;

namespace WWChat.Editor
{
    internal sealed class ChatAssetEditSession
    {
        private readonly IChatEditorSelection _selection;
        private readonly VisualElement _root;
        private readonly Action _refreshWorkspace;
        private readonly Action<ChatValidationIssue> _locateIssue;
        private readonly HashSet<Object> _dirtyAssets = new();

        private IVisualElementScheduledItem _scheduledSave;
        private VisualElement _validationBanner;

        internal ChatAssetEditSession(
            IChatEditorSelection selection,
            VisualElement root,
            Action refreshWorkspace,
            Action<ChatValidationIssue> locateIssue)
        {
            _selection = selection;
            _root = root;
            _refreshWorkspace = refreshWorkspace;
            _locateIssue = locateIssue;
        }

        internal void Connect()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        internal void Disconnect()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            FlushPendingSave();
        }

        internal void Edit(Object target, string path, Action<SerializedProperty> change)
        {
            if (!target) return;
            using var so = new SerializedObject(target);
            var prop = so.FindProperty(path);
            if (prop == null) return;
            change(prop);
            if (!so.ApplyModifiedProperties()) return;
            QueueSave(target);
        }

        internal void QueueSave(params Object[] assets)
        {
            foreach (var a in assets)
                if (a && EditorUtility.IsDirty(a))
                    _dirtyAssets.Add(a);
            if (_dirtyAssets.Count == 0) return;

            _scheduledSave?.Pause();
            _scheduledSave = _root.schedule.Execute(FlushPendingSave).StartingIn(400);
        }

        internal void FlushPendingSave()
        {
            _scheduledSave?.Pause();
            _scheduledSave = null;
            foreach (var a in _dirtyAssets)
                if (a && AssetDatabase.Contains(a))
                    AssetDatabase.SaveAssetIfDirty(a);
            _dirtyAssets.Clear();
        }

        private void OnUndoRedo()
        {
            QueueSave(_selection.Database, _selection.Channel, _selection.Contact, _selection.Stamp, _selection.Thread, _selection.Reaction);
            _refreshWorkspace();
        }

        internal VisualElement BuildValidationBanner()
        {
            _validationBanner = new VisualElement();
            _validationBanner.AddToClassList("chat-validation-drawer");
            _validationBanner.style.display = DisplayStyle.None;
            return _validationBanner;
        }

        internal void RunValidation()
        {
            _validationBanner.Clear();
            if (!_selection.Database) return;

            var issues = ChatDatabaseValidator.Validate(_selection.Database);
            _validationBanner.style.display = DisplayStyle.Flex;

            var header = new VisualElement();
            header.AddToClassList("chat-horizontal");
            var lbl = new Label(issues.Count == 0 ? "✅ 校验通过，未发现问题。" : $"⚠ 发现 {issues.Count} 项待检查内容：");
            lbl.AddToClassList("chat-grow");
            header.Add(lbl);
            header.Add(SmallButton("收起", () => _validationBanner.style.display = DisplayStyle.None));
            _validationBanner.Add(header);

            foreach (var issue in issues)
            {
                var row = new VisualElement();
                row.AddToClassList("chat-horizontal");
                row.style.marginTop = 2;
                var box = new HelpBox(issue.Message, issue.Severity == MessageType.Error ? HelpBoxMessageType.Error : HelpBoxMessageType.Warning);
                box.AddToClassList("chat-grow");
                row.Add(box);
                if (issue.Channel || issue.Thread || issue.Reaction)
                {
                    row.Add(SmallButton("定位", () => _locateIssue(issue)));
                }
                _validationBanner.Add(row);
            }
        }
    }
}
