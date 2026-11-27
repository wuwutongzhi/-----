using System;
using Cysharp.Threading.Tasks;
using UnityEngine.Events;
using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Browser")]
    public sealed class BrowserPresenter : DesktopWindowPresenter<BrowserView>
    {
        [Inject] private BrowserHistoryStore _historyStore;
        private UnityAction[] _historyActions;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.ResetBrowser();
            View.SwitchPage.onClick.AddListener(TogglePage);
            View.Search.onClick.AddListener(Search);
            View.Input.onSubmit.AddListener(Submit);
            _historyActions = new UnityAction[View.HistoryButtons.Count];
            for (int i = 0; i < _historyActions.Length; i++)
            {
                int index = i;
                _historyActions[i] = () => Replay(index);
                View.HistoryButtons[i].onClick.AddListener(_historyActions[i]);
            }

            if (_historyStore != null)
                _historyStore.Changed += OnHistoryChanged;
        }

        protected override void OnAfterHide()
        {
            if (_historyStore != null)
                _historyStore.Changed -= OnHistoryChanged;

            base.OnAfterHide();
            if (View == null)
                return;

            View.SwitchPage.onClick.RemoveListener(TogglePage);
            View.Search.onClick.RemoveListener(Search);
            View.Input.onSubmit.RemoveListener(Submit);
            if (_historyActions != null)
            {
                for (int i = 0; i < _historyActions.Length; i++)
                    View.HistoryButtons[i].onClick.RemoveListener(_historyActions[i]);
            }
        }

        private void OnHistoryChanged()
        {
            if (View != null && View.ShowingHistory && _historyStore != null)
                View.ShowHistory(_historyStore.Entries);
        }

        private void TogglePage()
        {
            if (View.ShowingHistory)
                View.ShowSearch();
            else
                View.ShowHistory(_historyStore != null ? _historyStore.Entries : Array.Empty<string>());
        }

        private void Replay(int index)
        {
            if (_historyStore == null || index < 0 || index >= _historyStore.Entries.Count)
                return;

            View.Input.SetTextWithoutNotify(_historyStore.Entries[index]);
            View.ShowSearch();
            Search();
        }

        private void Submit(string _) => Search();

        private void Search()
        {
            string query = View.Input.text.Trim();
            if (query.Length == 0)
                return;

            if (_historyStore != null)
                _historyStore.RecordQueryAsync(query, View.HistoryButtons.Count).Forget();

            if (query.Contains("桌宠", StringComparison.OrdinalIgnoreCase))
                View.ShowResult("桌宠", "桌宠尚未开放。");
            else
                View.ShowResult("没有找到结果", "游戏内没有与该关键词匹配的页面。");
        }
    }
}

