using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.FireflyLights
{
    public sealed class FireflyLightsGame : MonoBehaviour
    {
        private const int BoardSide = 5;
        private const float CellSize = 80f;

        [SerializeField] private RectTransform _board;
        [SerializeField] private Button _cellPrefab;
        [SerializeField] private Button _resetButton;
        [SerializeField] private Button _nextButton;
        [SerializeField] private TMP_Text _levelText;
        [SerializeField] private TMP_Text _movesText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Sprite _litSprite;
        [SerializeField] private Sprite _unlitSprite;
        [SerializeField, TextArea(5, 7)] private string[] _levels;

        private readonly Button[] _cells = new Button[BoardSide * BoardSide];
        // Row-major order, starting at the top-left cell.
        private readonly bool[] _lit = new bool[BoardSide * BoardSide];
        private int _levelIndex;
        private int _moves;
        private bool _levelLoaded;
        private bool _solved;

        private void Awake()
        {
            BuildCells();
            _resetButton.onClick.AddListener(ResetLevel);
            _nextButton.onClick.AddListener(NextLevel);
            LoadLevel(0);
        }

        private void BuildCells()
        {
            const float center = (BoardSide - 1) * 0.5f;
            for (int row = 0; row < BoardSide; row++)
            {
                for (int column = 0; column < BoardSide; column++)
                {
                    int index = row * BoardSide + column;
                    var cell = Instantiate(_cellPrefab, _board, false);
                    var rect = (RectTransform)cell.transform;
                    rect.anchoredPosition = new Vector2((column - center) * CellSize, (center - row) * CellSize);
                    cell.onClick.AddListener(() => PressCell(index));
                    _cells[index] = cell;
                }
            }
        }

        private void LoadLevel(int index)
        {
            _levelIndex = index;
            _moves = 0;
            _solved = false;
            _nextButton.gameObject.SetActive(false);
            _movesText.SetText("步数 {0}", _moves);

            bool hasLevels = _levels != null && _levels.Length != 0;
            _levelLoaded = hasLevels && ReadPattern(_levels[index]);
            if (!_levelLoaded)
                Array.Clear(_lit, 0, _lit.Length);

            for (int cell = 0; cell < _cells.Length; cell++)
            {
                _cells[cell].interactable = _levelLoaded;
                RenderCell(cell);
            }

            _resetButton.interactable = hasLevels;
            if (!hasLevels)
            {
                _levelText.SetText("关卡");
                _statusText.SetText("尚未配置灯阵");
                return;
            }

            _levelText.SetText("第 {0} / {1} 盘", _levelIndex + 1, _levels.Length);
            _statusText.SetText(_levelLoaded ? "点击翻转它和上下左右的灯，熄灭整盘" : "灯阵图案有误");
            if (_levelLoaded)
                CheckSolved();
        }

        private bool ReadPattern(string pattern)
        {
            string[] rows = pattern?.Replace("\r", string.Empty).TrimEnd('\n').Split('\n') ?? Array.Empty<string>();
            if (rows.Length != BoardSide)
                return false;

            for (int row = 0; row < BoardSide; row++)
            {
                if (rows[row].Length != BoardSide)
                    return false;

                for (int column = 0; column < BoardSide; column++)
                {
                    char value = rows[row][column];
                    if (value is not ('0' or '1'))
                        return false;

                    _lit[row * BoardSide + column] = value == '1';
                }
            }

            return true;
        }

        private void PressCell(int index)
        {
            if (!_levelLoaded || _solved)
                return;

            int row = index / BoardSide;
            int column = index % BoardSide;
            ToggleCell(row, column);
            ToggleCell(row - 1, column);
            ToggleCell(row + 1, column);
            ToggleCell(row, column - 1);
            ToggleCell(row, column + 1);
            _movesText.SetText("步数 {0}", ++_moves);
            CheckSolved();
        }

        private void ToggleCell(int row, int column)
        {
            if (row < 0 || row >= BoardSide || column < 0 || column >= BoardSide)
                return;

            int index = row * BoardSide + column;
            _lit[index] = !_lit[index];
            RenderCell(index);
        }

        private void RenderCell(int index)
        {
            var image = (Image)_cells[index].targetGraphic;
            image.sprite = _lit[index] ? _litSprite : _unlitSprite;
        }

        private void CheckSolved()
        {
            if (Array.Exists(_lit, lit => lit))
                return;

            _solved = true;
            foreach (var cell in _cells)
                cell.interactable = false;

            bool lastLevel = _levelIndex + 1 == _levels.Length;
            _statusText.SetText(lastLevel ? "全部灯阵完成！" : "全部熄灭！");
            _nextButton.GetComponentInChildren<TMP_Text>(true).SetText(lastLevel ? "回到首盘" : "下一盘");
            _nextButton.gameObject.SetActive(true);
        }

        private void ResetLevel() => LoadLevel(_levelIndex);

        private void NextLevel()
        {
            if (_solved)
                LoadLevel((_levelIndex + 1) % _levels.Length);
        }
    }
}
