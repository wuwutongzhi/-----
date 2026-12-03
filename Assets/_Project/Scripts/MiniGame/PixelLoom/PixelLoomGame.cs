using System.Collections.Generic;
using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.PixelLoom
{
    public sealed class PixelLoomGame : MonoBehaviour
    {
        private const int BoardSide = 5;
        private const int CellCount = BoardSide * BoardSide;

        private enum Tool
        {
            Fill,
            Mark
        }

        private enum CellState
        {
            Blank,
            Woven,
            Marked
        }

        private static readonly string[] Levels =
        {
            "00100" + "00100" + "11111" + "00100" + "00100",
            "00100" + "01100" + "01010" + "11111" + "01110",
            "01110" + "01101" + "00110" + "10010" + "01100"
        };

        [SerializeField] private Button[] _cells;
        [SerializeField] private Image[] _wovenTiles;
        [SerializeField] private TMP_Text[] _crossMarks;
        [SerializeField] private TMP_Text[] _rowClues;
        [SerializeField] private TMP_Text[] _columnClues;
        [SerializeField] private Button _fillButton;
        [SerializeField] private Button _markButton;
        [SerializeField] private Button _resetButton;
        [SerializeField] private Button _nextButton;
        [SerializeField] private TMP_Text _levelText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Image _fillSelection;
        [SerializeField] private Image _markSelection;

        private readonly CellState[] _states = new CellState[CellCount];
        private readonly bool[] _target = new bool[CellCount];
        private MiniGameWindow _window;
        private TMP_Text _nextLabel;
        private Tool _tool;
        private bool _levelComplete;
        private int _levelIndex;
        private int _wovenCount;
        private int _targetWovenCount;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _nextLabel = _nextButton.GetComponentInChildren<TMP_Text>(true);
            for (int index = 0; index < CellCount; index++)
            {
                int cell = index;
                _cells[cell].onClick.AddListener(() => PressCell(cell));
            }

            _fillButton.onClick.AddListener(() => SelectTool(Tool.Fill));
            _markButton.onClick.AddListener(() => SelectTool(Tool.Mark));
            _resetButton.onClick.AddListener(ResetLevel);
            _nextButton.onClick.AddListener(NextLevel);
            LoadLevel(0);
        }

        private void LoadLevel(int level)
        {
            _levelIndex = level;
            _levelComplete = false;
            _tool = Tool.Fill;
            _wovenCount = 0;
            _targetWovenCount = 0;

            string pattern = Levels[_levelIndex];
            for (int index = 0; index < CellCount; index++)
            {
                _states[index] = CellState.Blank;
                _target[index] = pattern[index] == '1';
                if (_target[index])
                    _targetWovenCount++;
                _cells[index].interactable = true;
                RenderCell(index);
            }

            for (int index = 0; index < BoardSide; index++)
            {
                _rowClues[index].SetText(BuildClue(index, false));
                _columnClues[index].SetText(BuildClue(index, true));
            }

            _levelText.SetText("第 {0} / {1} 关", _levelIndex + 1, Levels.Length);
            _nextButton.gameObject.SetActive(false);
            RenderTools();
            ShowProgress();
        }

        private string BuildClue(int line, bool column)
        {
            var runs = new List<int>();
            int length = 0;
            for (int offset = 0; offset < BoardSide; offset++)
            {
                int cell = column ? offset * BoardSide + line : line * BoardSide + offset;
                if (_target[cell])
                    length++;
                else if (length > 0)
                {
                    runs.Add(length);
                    length = 0;
                }
            }

            if (length > 0)
                runs.Add(length);
            return runs.Count == 0 ? "0" : string.Join(column ? "\n" : " ", runs);
        }

        private void SelectTool(Tool tool)
        {
            if (_levelComplete || !_window.IsFrontmost)
                return;

            _tool = tool;
            RenderTools();
        }

        private void PressCell(int cell)
        {
            if (_levelComplete || !_window.IsFrontmost)
                return;

            CellState paint = _tool == Tool.Fill ? CellState.Woven : CellState.Marked;
            _states[cell] = _states[cell] == paint ? CellState.Blank : paint;
            RenderCell(cell);
            CheckPattern();
        }

        private void RenderCell(int cell)
        {
            _wovenTiles[cell].enabled = _states[cell] == CellState.Woven;
            _crossMarks[cell].enabled = _states[cell] == CellState.Marked;
        }

        private void RenderTools()
        {
            _fillButton.interactable = !_levelComplete;
            _markButton.interactable = !_levelComplete;
            if (_fillSelection != null)
                _fillSelection.enabled = !_levelComplete && _tool == Tool.Fill;
            if (_markSelection != null)
                _markSelection.enabled = !_levelComplete && _tool == Tool.Mark;
        }

        private void CheckPattern()
        {
            _wovenCount = 0;
            bool matches = true;
            for (int index = 0; index < CellCount; index++)
            {
                bool woven = _states[index] == CellState.Woven;
                if (woven)
                    _wovenCount++;
                if (woven != _target[index])
                    matches = false;
            }

            if (!matches)
            {
                ShowProgress();
                return;
            }

            _levelComplete = true;
            foreach (var button in _cells)
                button.interactable = false;
            RenderTools();

            bool lastLevel = _levelIndex == Levels.Length - 1;
            _statusText.SetText(lastLevel ? "三张图案都织好了！" : "图案织好了！");
            _nextLabel.SetText(lastLevel ? "再来一局" : "下一关");
            _nextButton.gameObject.SetActive(true);
        }

        private void ShowProgress() => _statusText.SetText("已织 {0} / {1} 格", _wovenCount, _targetWovenCount);

        private void ResetLevel()
        {
            if (_window.IsFrontmost)
                LoadLevel(_levelIndex);
        }

        private void NextLevel()
        {
            if (_levelComplete && _window.IsFrontmost)
                LoadLevel((_levelIndex + 1) % Levels.Length);
        }
    }
}
