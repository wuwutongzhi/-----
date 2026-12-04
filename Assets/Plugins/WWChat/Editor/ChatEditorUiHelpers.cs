using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace WWChat.Editor
{
    internal static class ChatEditorUiHelpers
    {
        internal static readonly List<ChatStampMatchMode> SimpleStampModes = new()
        {
            ChatStampMatchMode.SpecificStamp,
            ChatStampMatchMode.AnyFallback
        };

        internal static int FindBlockIndex(ChatThread t, string blockId)
        {
            if (!t) return -1;
            for (int i = 0; i < t.Blocks.Count; i++)
                if (t.Blocks[i] != null && t.Blocks[i].Id == blockId)
                    return i;
            return -1;
        }

        internal static VisualElement Panel(float minWidth)
        {
            var v = new VisualElement();
            v.AddToClassList("chat-panel");
            v.style.minWidth = minWidth;
            return v;
        }

        internal static VisualElement Header(Label lbl)
        {
            var h = new VisualElement();
            h.AddToClassList("chat-header");
            lbl.AddToClassList("chat-header-title");
            h.Add(lbl);
            return h;
        }

        internal static Label Hint(string text)
        {
            var l = new Label(text);
            l.AddToClassList("chat-hint");
            return l;
        }

        internal static Button SmallButton(string text, Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.AddToClassList("chat-small-btn");
            return b;
        }

        internal static Button MiniIconBtn(string text, string tooltip, Action onClick)
        {
            var b = new Button(onClick) { text = text, tooltip = tooltip };
            b.AddToClassList("chat-mini-btn");
            return b;
        }

        internal static Label MiniPill(string text, string cls)
        {
            var l = new Label(text);
            l.AddToClassList("chat-pill");
            l.AddToClassList(cls);
            return l;
        }

        internal static string SimpleStampModeLabel(ChatStampMatchMode m) => m switch
        {
            ChatStampMatchMode.SpecificStamp => "指定表情",
            _ => "任意表情兜底"
        };

        internal static PopupField<ChatContact> ContactPicker(ChatDatabase database, string label, string empty, ChatContact current, Action<ChatContact> changed,
            bool includePlayer = true)
        {
            var list = new List<ChatContact> { null };
            list.AddRange(database.Contacts.Where(c => c && (includePlayer || !c.IsPlayer)).Distinct());
            int idx = current ? Mathf.Max(0, list.IndexOf(current)) : 0;
            string Fmt(ChatContact c) => c ? (c.DisplayName + (c.IsPlayer ? " (我)" : "")) : empty;
            var picker = new PopupField<ChatContact>(label, list, idx, Fmt, Fmt);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        internal static PopupField<ChatStamp> StampPicker(ChatDatabase database, string label, ChatStamp current, Action<ChatStamp> changed)
        {
            var list = new List<ChatStamp> { null };
            list.AddRange(database.Stamps.Where(s => s).Distinct());
            int idx = current ? Mathf.Max(0, list.IndexOf(current)) : 0;
            string Fmt(ChatStamp s) => s ? s.Label : "未选择";
            var picker = new PopupField<ChatStamp>(label, list, idx, Fmt, Fmt);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        internal static PopupField<string> BlockTargetPicker(ChatThread thread, string label, string currentId, Action<string> changed)
        {
            var ids = new List<string> { string.Empty };
            ids.AddRange(thread.Blocks.Where(b => b != null).Select(b => b.Id));
            string sel = currentId ?? string.Empty;
            if (!ids.Contains(sel)) ids.Add(sel);
            string Fmt(string id)
            {
                if (string.IsNullOrEmpty(id)) return "结束剧情";
                var b = thread.FindBlock(id);
                return b != null ? $"{b.Title} ({b.Id})" : "无效 · " + id;
            }
            var picker = new PopupField<string>(label, ids, sel, Fmt, Fmt);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        internal static PopupField<string> ThreadTargetPicker(ChatDatabase database, string label, string currentId, Action<string> changed)
        {
            var ids = new List<string> { string.Empty };
            ids.AddRange(database.Threads.Where(t => t != null).Select(t => t.Id));
            string sel = currentId ?? string.Empty;
            if (!ids.Contains(sel)) ids.Add(sel);
            string Fmt(string id)
            {
                if (string.IsNullOrEmpty(id)) return "无";
                var t = database.FindThreadById(id);
                return t != null ? $"{t.Channel?.DisplayTitle} / {t.Title}" : "无效 · " + id;
            }
            var picker = new PopupField<string>(label, ids, sel, Fmt, Fmt);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }
    }
}
