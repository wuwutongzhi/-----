using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class BrowserView : DesktopWindowView
    {
        [SerializeField] private Button _switchPage;
        [SerializeField] private TMP_Text _switchLabel;
        [SerializeField] private GameObject _searchPage;
        [SerializeField] private GameObject _historyPage;
        [SerializeField] private TMP_InputField _input;
        [SerializeField] private Button _search;
        [SerializeField] private GameObject _result;
        [SerializeField] private TMP_Text _resultTitle;
        [SerializeField] private TMP_Text _resultText;
        [SerializeField] private TMP_Text _emptyHistory;
        [SerializeField] private Button[] _historyButtons;
        [SerializeField] private TMP_Text[] _historyLabels;

        public Button SwitchPage => _switchPage;
        public TMP_InputField Input => _input;
        public Button Search => _search;
        public IReadOnlyList<Button> HistoryButtons => _historyButtons;
        public bool ShowingHistory => _historyPage.activeSelf;

        public void ResetBrowser()
        {
            _input.SetTextWithoutNotify(string.Empty);
            _result.SetActive(false);
            ShowSearch();
        }

        public void ShowSearch()
        {
            _switchLabel.text = "搜索历史";
            _historyPage.SetActive(false);
            _searchPage.SetActive(true);
        }

        public void ShowHistory(IReadOnlyList<string> history)
        {
            _switchLabel.text = "Google";
            _searchPage.SetActive(false);
            _historyPage.SetActive(true);
            _emptyHistory.gameObject.SetActive(history.Count == 0);
            for (int i = 0; i < _historyButtons.Length; i++)
            {
                bool present = i < history.Count;
                _historyButtons[i].gameObject.SetActive(present);
                if (present)
                    _historyLabels[i].text = history[i];
            }
        }

        public void ShowResult(string title, string description)
        {
            _resultTitle.text = title;
            _resultText.text = description;
            _result.SetActive(true);
        }
    }
}
