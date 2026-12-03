using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiniGames.DeepSeaSonar
{
    public sealed class DeepSeaSonarGame : MonoBehaviour
    {
        private const int BoardSide = 7;
        private const int CellCount = BoardSide * BoardSide;
        private const int ReefCount = 7;
        private const int SafeCellCount = CellCount - ReefCount;
        private const float CellSize = 64f;

        private enum SurveyState
        {
            Ready,
            Surveying,
            Won,
            Lost
        }

        [SerializeField] private RectTransform _board;
        [SerializeField] private SonarCellView _cellPrefab;
        [SerializeField] private Sprite _coveredSprite;
        [SerializeField] private Sprite _openSprite;
        [SerializeField] private Sprite _reefSprite;
        [SerializeField] private Sprite _buoySprite;
        [SerializeField] private Button _restartButton;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private TMP_Text _surveyText;
        [SerializeField] private TMP_Text _buoysText;

        private readonly SonarCellView[] _cells = new SonarCellView[CellCount];
        private readonly bool[] _reefs = new bool[CellCount];
        private readonly bool[] _revealed = new bool[CellCount];
        private readonly bool[] _buoys = new bool[CellCount];
        private readonly int[] _nearbyReefs = new int[CellCount];
        private SurveyState _state;
        private int _revealedCount;
        private int _buoyCount;

        private void Awake()
        {
            BuildCells();
            _restartButton.onClick.AddListener(RestartSurvey);
            RestartSurvey();
        }

        private void BuildCells()
        {
            const float center = (BoardSide - 1) * 0.5f;
            for (int index = 0; index < CellCount; index++)
            {
                var cell = Instantiate(_cellPrefab, _board, false);
                var rect = (RectTransform)cell.transform;
                rect.anchoredPosition = new Vector2(
                    (index % BoardSide - center) * CellSize,
                    (center - index / BoardSide) * CellSize);
                cell.Bind(this, index);
                _cells[index] = cell;
            }
        }

        private void RestartSurvey()
        {
            Array.Clear(_reefs, 0, CellCount);
            Array.Clear(_revealed, 0, CellCount);
            Array.Clear(_buoys, 0, CellCount);
            Array.Clear(_nearbyReefs, 0, CellCount);
            _state = SurveyState.Ready;
            _revealedCount = 0;
            _buoyCount = 0;
            for (int index = 0; index < CellCount; index++)
                RenderCell(index);

            _statusText.SetText("左键扫描安全水域，右键标记暗礁");
            UpdateCounters();
        }

        internal void OnCellClick(int index, PointerEventData.InputButton button)
        {
            if (_state is SurveyState.Won or SurveyState.Lost || _revealed[index])
                return;

            if (button == PointerEventData.InputButton.Right)
            {
                ToggleBuoy(index);
                return;
            }

            if (button != PointerEventData.InputButton.Left || _buoys[index])
                return;

            if (_state == SurveyState.Ready)
            {
                PlaceReefs(index);
                _state = SurveyState.Surveying;
                _statusText.SetText("数字是周围暗礁数，找出全部安全水域");
            }

            if (_reefs[index])
            {
                _state = SurveyState.Lost;
                _statusText.SetText("触礁了！点击「重新测绘」再来");
                for (int cell = 0; cell < CellCount; cell++)
                {
                    if (_reefs[cell])
                        RenderCell(cell);
                }
                return;
            }

            RevealArea(index);
            UpdateCounters();
            if (_revealedCount == SafeCellCount)
            {
                _state = SurveyState.Won;
                _statusText.SetText("测绘完成！全部安全水域已找到");
            }
        }

        private void ToggleBuoy(int index)
        {
            bool placeBuoy = !_buoys[index];
            if (placeBuoy && _buoyCount == ReefCount)
                return;

            _buoys[index] = placeBuoy;
            _buoyCount += placeBuoy ? 1 : -1;
            RenderCell(index);
            UpdateCounters();
        }

        private void PlaceReefs(int firstIndex)
        {
            var protectedCells = new HashSet<int>(Neighbors(firstIndex)) { firstIndex };
            var candidates = new List<int>(CellCount - protectedCells.Count);
            for (int index = 0; index < CellCount; index++)
            {
                if (!protectedCells.Contains(index))
                    candidates.Add(index);
            }

            for (int count = 0; count < ReefCount; count++)
            {
                int selection = UnityEngine.Random.Range(0, candidates.Count);
                _reefs[candidates[selection]] = true;
                candidates.RemoveAt(selection);
            }

            for (int index = 0; index < CellCount; index++)
            {
                foreach (int neighbor in Neighbors(index))
                {
                    if (_reefs[neighbor])
                        _nearbyReefs[index]++;
                }
            }
        }

        private void RevealArea(int index)
        {
            RevealCell(index);
            if (_nearbyReefs[index] != 0)
                return;

            var frontier = new Queue<int>();
            frontier.Enqueue(index);
            while (frontier.Count > 0)
            {
                foreach (int neighbor in Neighbors(frontier.Dequeue()))
                {
                    if (_revealed[neighbor] || _buoys[neighbor] || _reefs[neighbor])
                        continue;

                    RevealCell(neighbor);
                    if (_nearbyReefs[neighbor] == 0)
                        frontier.Enqueue(neighbor);
                }
            }
        }

        private void RevealCell(int index)
        {
            _revealed[index] = true;
            _revealedCount++;
            RenderCell(index);
        }

        private static IEnumerable<int> Neighbors(int index)
        {
            int row = index / BoardSide;
            int column = index % BoardSide;
            for (int y = Mathf.Max(0, row - 1); y <= Mathf.Min(BoardSide - 1, row + 1); y++)
            {
                for (int x = Mathf.Max(0, column - 1); x <= Mathf.Min(BoardSide - 1, column + 1); x++)
                {
                    if (x != column || y != row)
                        yield return y * BoardSide + x;
                }
            }
        }

        private void RenderCell(int index)
        {
            if (_state == SurveyState.Lost && _reefs[index])
                _cells[index].Render(_reefSprite);
            else if (_revealed[index])
                _cells[index].Render(_openSprite, _nearbyReefs[index]);
            else
                _cells[index].Render(_buoys[index] ? _buoySprite : _coveredSprite);
        }

        private void UpdateCounters()
        {
            _surveyText.SetText("已扫描 {0} / {1}", _revealedCount, SafeCellCount);
            _buoysText.SetText("浮标 {0} / {1}", _buoyCount, ReefCount);
        }
    }
}
