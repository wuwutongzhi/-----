using System;
using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MiniGames.ShopDifferences
{
    public sealed class ShopDifferencesGame : MonoBehaviour
    {
        private const int CellCount = 12;

        private static readonly int[] Differences = { 1, 3, 4, 7, 10 };

        [SerializeField] private Button[] _choices;
        [SerializeField] private GameObject[] _leftMarks;
        [SerializeField] private GameObject[] _rightMarks;
        [SerializeField] private TMP_Text _countLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private Button _restartButton;

        private readonly bool[] _found = new bool[CellCount];
        private readonly UnityAction[] _chooseActions = new UnityAction[CellCount];
        private MiniGameWindow _window;
        private int _foundCount;
        private bool _won;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            for (int index = 0; index < CellCount; index++)
            {
                int cellIndex = index;
                _chooseActions[index] = () => ChooseCell(cellIndex);
            }
        }

        private void OnEnable()
        {
            for (int index = 0; index < CellCount; index++)
                _choices[index].onClick.AddListener(_chooseActions[index]);

            _restartButton.onClick.AddListener(StartRound);
            StartRound();
        }

        private void OnDisable()
        {
            for (int index = 0; index < CellCount; index++)
                _choices[index].onClick.RemoveListener(_chooseActions[index]);

            _restartButton.onClick.RemoveListener(StartRound);
        }

        private void StartRound()
        {
            _foundCount = 0;
            _won = false;
            Array.Clear(_found, 0, _found.Length);
            for (int index = 0; index < CellCount; index++)
                SetMarks(index, false);

            SetChoiceInput(true);
            ShowCount();
            _statusLabel.text = "点右边橱窗里不同的地方";
        }

        private void ChooseCell(int index)
        {
            if (_won || !_window.IsFrontmost)
                return;

            if (_found[index])
            {
                _statusLabel.text = "这处已经找过了";
                return;
            }

            if (Array.IndexOf(Differences, index) < 0)
            {
                _statusLabel.text = "这里一样，再看看";
                return;
            }

            _found[index] = true;
            _foundCount++;
            SetMarks(index, true);
            ShowCount();
            if (_foundCount == Differences.Length)
            {
                _won = true;
                SetChoiceInput(false);
                _statusLabel.text = "五处不同都找到了！";
            }
            else
            {
                _statusLabel.text = "找到一处不同！";
            }
        }

        private void SetMarks(int index, bool visible)
        {
            if (_leftMarks[index] != null)
                _leftMarks[index].SetActive(visible);
            if (_rightMarks[index] != null)
                _rightMarks[index].SetActive(visible);
        }

        private void SetChoiceInput(bool enabled)
        {
            foreach (Button choice in _choices)
                choice.interactable = enabled;
        }

        private void ShowCount() => _countLabel.SetText("已找到 {0} / {1}", _foundCount, Differences.Length);
    }
}
