using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using static WWChat.Editor.ChatEditorUiHelpers;
using DetailTarget = WWChat.Editor.ChatEditorWindow.DetailTarget;
using LeftTab = WWChat.Editor.ChatEditorWindow.LeftTab;

namespace WWChat.Editor
{
    internal sealed class ChatDirectoryPanel
    {
        private readonly IChatEditorSelection _selection;
        private readonly Action _refreshWorkspace;
        private readonly Action _refreshInspector;
        private readonly Action _resetComposerSender;
        private readonly HashSet<string> _collapsedChannelIds = new();

        private VisualElement _leftTabBar;
        private ScrollView _leftList;
        private string _searchQuery = string.Empty;

        internal ChatDirectoryPanel(
            IChatEditorSelection selection,
            Action refreshWorkspace,
            Action refreshInspector,
            Action resetComposerSender)
        {
            _selection = selection;
            _refreshWorkspace = refreshWorkspace;
            _refreshInspector = refreshInspector;
            _resetComposerSender = resetComposerSender;
        }

        internal VisualElement Build()
        {
            var pane = Panel(220);
            _leftTabBar = new VisualElement();
            _leftTabBar.AddToClassList("chat-tab-bar");
            pane.Add(_leftTabBar);

            var search = new ToolbarSearchField { tooltip = "搜索频道、剧情、表情反应或聊天气泡文字" };
            search.style.width = StyleKeyword.Auto;
            search.style.marginBottom = 4;
            search.SetValueWithoutNotify(_searchQuery);
            search.RegisterValueChangedCallback(evt =>
            {
                _searchQuery = evt.newValue.Trim();
                Draw();
            });
            pane.Add(search);

            _leftList = new ScrollView();
            _leftList.AddToClassList("chat-grow");
            pane.Add(_leftList);
            return pane;
        }

        internal void Draw()
        {
            _leftTabBar.Clear();
            _leftList.Clear();

            AddLeftTabButton("对话目录", LeftTab.Directory);
            AddLeftTabButton("联系人", LeftTab.Contacts);
            AddLeftTabButton("表情库", LeftTab.Stamps);

            if (!_selection.Database)
            {
                _leftList.Add(Hint("选择或新建一个聊天库，也可以通过菜单「Tools → WWChat → 创建示例聊天库」一键体验。"));
                return;
            }

            switch (_selection.LeftTab)
            {
                case LeftTab.Directory:
                    DrawDirectoryTreeLeft();
                    break;
                case LeftTab.Contacts:
                    DrawContactListLeft();
                    break;
                case LeftTab.Stamps:
                    DrawStampGridLeft();
                    break;
            }
        }

        private void AddLeftTabButton(string text, LeftTab tab)
        {
            var btn = new Button(() =>
            {
                _selection.LeftTab = tab;
                Draw();
            }) { text = text };
            btn.AddToClassList("chat-tab-btn");
            btn.EnableInClassList("chat-tab-active", _selection.LeftTab == tab);
            _leftTabBar.Add(btn);
        }

        private void DrawDirectoryTreeLeft()
        {
            var actions = new VisualElement();
            actions.AddToClassList("chat-horizontal");
            actions.style.marginBottom = 5;
            actions.Add(SmallButton("+ 私聊", () =>
            {
                var other = _selection.Database.Contacts.FirstOrDefault(c => c && !c.IsPlayer);
                var ch = ChatAssetActions.CreateChannel(_selection.Database, ChatChannelKind.Direct, other ? other.DisplayName : "新私聊", other);
                SelectChannel(ch);
            }));
            actions.Add(SmallButton("+ 群聊", () =>
            {
                var ch = ChatAssetActions.CreateChannel(_selection.Database, ChatChannelKind.Group, "新群聊", null);
                SelectChannel(ch);
            }));
            _leftList.Add(actions);

            if (_selection.Database.Channels.Count == 0)
            {
                _leftList.Add(Hint("暂无频道，点上方「+ 私聊」或「+ 群聊」创建。"));
                return;
            }

            foreach (var ch in _selection.Database.Channels)
            {
                if (!ch) continue;
                var capturedCh = ch;
                bool collapsed = _collapsedChannelIds.Contains(capturedCh.Id) && string.IsNullOrEmpty(_searchQuery);

                var threads = _selection.Database.Threads
                    .Where(t => t && t.Channel == capturedCh && MatchesThreadSearch(t))
                    .OrderByDescending(t => t.Priority)
                    .ToList();

                var reactions = _selection.Database.Reactions
                    .Where(r => r && r.Channel == capturedCh && MatchesReactionSearch(r))
                    .OrderByDescending(r => r.Priority)
                    .ToList();

                if (!string.IsNullOrEmpty(_searchQuery) &&
                    capturedCh.DisplayTitle.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) < 0 &&
                    threads.Count == 0 && reactions.Count == 0)
                    continue;

                var group = new VisualElement();
                group.AddToClassList("chat-channel-group");

                var hdr = new VisualElement();
                hdr.AddToClassList("chat-channel-group-header");

                var foldBtn = new Button(() =>
                {
                    if (_collapsedChannelIds.Contains(capturedCh.Id))
                        _collapsedChannelIds.Remove(capturedCh.Id);
                    else
                        _collapsedChannelIds.Add(capturedCh.Id);
                    Draw();
                }) { text = collapsed ? "▸" : "▾" };
                foldBtn.AddToClassList("chat-channel-fold-btn");
                hdr.Add(foldBtn);

                var chBtn = new Button(() => SelectChannel(capturedCh));
                chBtn.AddToClassList("chat-channel-title-btn");
                chBtn.EnableInClassList("chat-selected", _selection.Target == DetailTarget.Channel && _selection.Channel == capturedCh);

                var dot = new VisualElement();
                dot.AddToClassList("chat-dot");
                dot.style.backgroundColor = capturedCh.Kind == ChatChannelKind.Group
                    ? new Color(0.45f, 0.72f, 0.96f)
                    : (capturedCh.PrimaryContact ? capturedCh.PrimaryContact.AccentColor : Color.gray);
                chBtn.Add(dot);

                string prefix = capturedCh.Kind == ChatChannelKind.Group ? "[群] " : string.Empty;
                var chLbl = new Label(prefix + capturedCh.DisplayTitle);
                chLbl.AddToClassList("chat-grow");
                chLbl.style.overflow = Overflow.Hidden;
                chLbl.style.textOverflow = TextOverflow.Ellipsis;
                chBtn.Add(chLbl);
                hdr.Add(chBtn);

                hdr.Add(MiniIconBtn("+剧", "在此频道新建剧情", () =>
                {
                    _collapsedChannelIds.Remove(capturedCh.Id);
                    _selection.Channel = capturedCh;
                    var t = ChatAssetActions.CreateThread(_selection.Database, capturedCh, "新聊天剧情", autoDeliver: false);
                    SelectThread(t);
                }));
                hdr.Add(MiniIconBtn("+表", "在此频道新建表情反应", () =>
                {
                    _collapsedChannelIds.Remove(capturedCh.Id);
                    _selection.Channel = capturedCh;
                    var r = ChatAssetActions.CreateReaction(_selection.Database, capturedCh, "新表情反应");
                    SelectReaction(r);
                }));
                group.Add(hdr);

                if (!collapsed)
                {
                    var children = new VisualElement();
                    children.AddToClassList("chat-channel-children");

                    if (threads.Count > 0)
                    {
                        var tSub = new Label("主动剧情");
                        tSub.AddToClassList("chat-section-sub");
                        children.Add(tSub);
                        foreach (var t in threads)
                        {
                            var capturedT = t;
                            var row = new VisualElement();
                            row.AddToClassList("chat-horizontal");
                            row.style.marginBottom = 2;

                            var btn = new Button(() =>
                            {
                                _selection.Channel = capturedCh;
                                SelectThread(capturedT);
                            });
                            btn.AddToClassList("chat-list-row");
                            btn.AddToClassList("chat-grow");
                            btn.EnableInClassList("chat-selected", _selection.Thread == capturedT && _selection.Reaction == null);

                            var lbl = new Label("💬 " + capturedT.Title);
                            lbl.AddToClassList("chat-grow");
                            lbl.style.overflow = Overflow.Hidden;
                            lbl.style.textOverflow = TextOverflow.Ellipsis;
                            btn.Add(lbl);

                            if (capturedT.AutoDeliverWhenEligible)
                                btn.Add(MiniPill("推送", "chat-pill-auto"));
                            if (capturedT.Blocks.Count > 1)
                                btn.Add(MiniPill($"{capturedT.Blocks.Count}块", "chat-pill-branch"));
                            row.Add(btn);

                            row.Add(MiniIconBtn("复", "复制剧情", () =>
                            {
                                _selection.Channel = capturedCh;
                                var copy = ChatAssetActions.DuplicateThread(_selection.Database, capturedT);
                                if (copy) SelectThread(copy);
                            }));
                            var delBtn = MiniIconBtn("删", "删除剧情", () =>
                            {
                                if (_selection.Thread == capturedT) _selection.Thread = null;
                                ChatAssetActions.RemoveThread(_selection.Database, capturedT);
                                _refreshWorkspace();
                            });
                            delBtn.AddToClassList("chat-danger-btn");
                            row.Add(delBtn);
                            children.Add(row);
                        }
                    }

                    if (reactions.Count > 0)
                    {
                        var rSub = new Label("表情回复");
                        rSub.AddToClassList("chat-section-sub");
                        children.Add(rSub);
                        foreach (var r in reactions)
                        {
                            var capturedR = r;
                            var row = new VisualElement();
                            row.AddToClassList("chat-horizontal");
                            row.style.marginBottom = 2;

                            var btn = new Button(() =>
                            {
                                _selection.Channel = capturedCh;
                                SelectReaction(capturedR);
                            });
                            btn.AddToClassList("chat-list-row");
                            btn.AddToClassList("chat-grow");
                            btn.EnableInClassList("chat-selected", _selection.Reaction == capturedR);

                            if (capturedR.MatchMode == ChatStampMatchMode.SpecificStamp && capturedR.Stamp && capturedR.Stamp.Sprite)
                            {
                                var thumb = new Image { sprite = capturedR.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                                thumb.style.width = 16;
                                thumb.style.height = 16;
                                thumb.style.marginRight = 4;
                                thumb.style.flexShrink = 0;
                                btn.Add(thumb);
                            }

                            var lbl = new Label(capturedR.Title);
                            lbl.AddToClassList("chat-grow");
                            lbl.style.overflow = Overflow.Hidden;
                            lbl.style.textOverflow = TextOverflow.Ellipsis;
                            btn.Add(lbl);

                            string badge = capturedR.MatchMode switch
                            {
                                ChatStampMatchMode.SpecificStamp => capturedR.Stamp ? capturedR.Stamp.Label : "未选",
                                ChatStampMatchMode.CategoryTag => $"旧类:{capturedR.CategoryTag}",
                                _ => "兜底"
                            };
                            btn.Add(MiniPill(badge, "chat-pill-tag"));
                            row.Add(btn);

                            var delBtn = MiniIconBtn("删", "删除表情反应", () =>
                            {
                                if (_selection.Reaction == capturedR) _selection.Reaction = null;
                                ChatAssetActions.RemoveReaction(_selection.Database, capturedR);
                                _refreshWorkspace();
                            });
                            delBtn.AddToClassList("chat-danger-btn");
                            row.Add(delBtn);
                            children.Add(row);
                        }
                    }

                    if (threads.Count == 0 && reactions.Count == 0)
                        children.Add(Hint("点右上「+剧」或「+表」添加内容"));

                    group.Add(children);
                }

                _leftList.Add(group);
            }
        }

        private void DrawContactListLeft()
        {
            var addBtn = SmallButton("+ 新建联系人", () =>
            {
                var c = ChatAssetActions.CreateContact(_selection.Database, "新角色", isPlayer: false, autoCreateDirectChannel: true);
                _selection.Contact = c;
                _selection.Target = DetailTarget.Contact;
                _refreshWorkspace();
            });
            addBtn.style.marginBottom = 4;
            _leftList.Add(addBtn);

            foreach (var c in _selection.Database.Contacts)
            {
                if (!c) continue;
                if (!string.IsNullOrEmpty(_searchQuery) &&
                    c.DisplayName.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var captured = c;
                var row = new Button(() =>
                {
                    _selection.Contact = captured;
                    _selection.Target = DetailTarget.Contact;
                    Draw();
                    _refreshInspector();
                });
                row.AddToClassList("chat-list-row");
                row.EnableInClassList("chat-selected", _selection.Target == DetailTarget.Contact && _selection.Contact == captured);

                if (captured.DefaultAvatar)
                {
                    var av = new VisualElement();
                    av.AddToClassList("chat-mini-avatar");
                    av.Add(new Image { sprite = captured.DefaultAvatar, scaleMode = ScaleMode.ScaleAndCrop, style = { width = Length.Percent(100), height = Length.Percent(100) } });
                    row.Add(av);
                }
                else
                {
                    var dot = new VisualElement();
                    dot.AddToClassList("chat-dot");
                    dot.style.backgroundColor = captured.AccentColor;
                    row.Add(dot);
                }

                var lbl = new Label(captured.DisplayName + (captured.IsPlayer ? " (我)" : ""));
                lbl.AddToClassList("chat-grow");
                row.Add(lbl);
                _leftList.Add(row);
            }
        }

        private void DrawStampGridLeft()
        {
            var addBtn = SmallButton("+ 新建表情", () =>
            {
                var s = ChatAssetActions.CreateStamp(_selection.Database, "新表情", "");
                _selection.Stamp = s;
                _selection.Target = DetailTarget.Stamp;
                _refreshWorkspace();
            });
            addBtn.style.marginBottom = 4;
            _leftList.Add(addBtn);

            var grid = new VisualElement();
            grid.AddToClassList("chat-stamp-grid");
            foreach (var s in _selection.Database.Stamps)
            {
                if (!s) continue;
                if (!string.IsNullOrEmpty(_searchQuery) &&
                    s.Label.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var captured = s;
                var card = new Button(() =>
                {
                    _selection.Stamp = captured;
                    _selection.Target = DetailTarget.Stamp;
                    Draw();
                    _refreshInspector();
                });
                card.AddToClassList("chat-stamp-card");
                card.EnableInClassList("chat-selected", _selection.Target == DetailTarget.Stamp && _selection.Stamp == captured);

                if (captured.Sprite)
                {
                    var img = new Image { sprite = captured.Sprite, scaleMode = ScaleMode.ScaleToFit };
                    img.AddToClassList("chat-stamp-thumb");
                    card.Add(img);
                }

                var nameLbl = new Label(captured.Label);
                nameLbl.AddToClassList("chat-stamp-card-name");
                card.Add(nameLbl);

                card.Add(MiniPill(captured.UnlockedByDefault ? "初始拥有" : "右键收藏",
                    captured.UnlockedByDefault ? "chat-pill-auto" : "chat-pill-warn"));
                grid.Add(card);
            }
            _leftList.Add(grid);
        }

        private void SelectChannel(ChatChannel ch)
        {
            _selection.Channel = ch;
            _resetComposerSender();
            _selection.Thread = _selection.Database.Threads.FirstOrDefault(t => t && t.Channel == ch);
            _selection.Reaction = null;
            _selection.BlockId = _selection.Thread && _selection.Thread.Blocks.Count > 0 ? _selection.Thread.Blocks[0].Id : "root";
            _selection.MessageId = null;
            _selection.Target = DetailTarget.Channel;
            _refreshWorkspace();
        }

        private void SelectThread(ChatThread t)
        {
            _selection.Thread = t;
            _selection.Reaction = null;
            if (t && t.Channel) _selection.Channel = t.Channel;
            _resetComposerSender();
            _selection.BlockId = t && t.Blocks.Count > 0 ? t.Blocks[0].Id : "root";
            _selection.MessageId = null;
            _selection.Target = DetailTarget.Thread;
            _refreshWorkspace();
        }

        private void SelectReaction(ChatReaction r)
        {
            _selection.Reaction = r;
            _selection.Thread = null;
            if (r && r.Channel) _selection.Channel = r.Channel;
            _resetComposerSender();
            _selection.MessageId = null;
            _selection.Target = DetailTarget.Reaction;
            _refreshWorkspace();
        }

        private bool MatchesThreadSearch(ChatThread t)
        {
            if (string.IsNullOrEmpty(_searchQuery)) return true;
            if (t.Title.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.GroupTag.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            foreach (var b in t.Blocks)
                if (b != null && b.Messages.Any(m => m != null && !string.IsNullOrEmpty(m.Text) && m.Text.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0))
                    return true;
            return false;
        }

        private bool MatchesReactionSearch(ChatReaction r)
        {
            if (string.IsNullOrEmpty(_searchQuery)) return true;
            if (r.Title.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (r.Stamp && r.Stamp.Label.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return r.Replies.Any(m => m != null && !string.IsNullOrEmpty(m.Text) && m.Text.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
