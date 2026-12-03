using System;
using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.BridgeTraffic
{
    public sealed class BridgeTrafficGame : MonoBehaviour
    {
        private const int BoardSide = 6;
        private const int CellCount = BoardSide * BoardSide;
        private const int VehicleCount = 8;
        private const int GoalExitX = BoardSide - 2;
        private const float VehiclePadding = 8f;

        private struct Vehicle
        {
            public int X;
            public int Y;
            public readonly int Length;
            public readonly bool Horizontal;

            public Vehicle(int x, int y, int length, bool horizontal)
            {
                X = x;
                Y = y;
                Length = length;
                Horizontal = horizontal;
            }
        }

        private static readonly Vehicle[][] Levels =
        {
            new Vehicle[]
            {
                new(0, 2, 2, true), new(2, 3, 2, false), new(0, 3, 2, true), new(5, 1, 2, false),
                new(0, 0, 3, true), new(3, 1, 2, false), new(0, 5, 2, true), new(4, 1, 3, false)
            },
            new Vehicle[]
            {
                new(0, 2, 2, true), new(2, 4, 2, true), new(3, 1, 3, true), new(5, 2, 3, false),
                new(2, 2, 2, false), new(4, 5, 2, true), new(3, 2, 2, false), new(4, 2, 3, false)
            },
            new Vehicle[]
            {
                new(0, 2, 2, true), new(1, 4, 2, false), new(2, 0, 3, false), new(3, 2, 2, false),
                new(5, 0, 3, false), new(4, 4, 2, true), new(4, 1, 2, false), new(0, 3, 3, true)
            }
        };

        private static readonly Color[] VehicleTints =
        {
            Color.white,
            new(0.77f, 0.88f, 1f),
            new(0.79f, 1f, 0.86f),
            new(1f, 0.74f, 0.81f),
            new(0.76f, 0.94f, 1f),
            new(0.85f, 0.80f, 1f),
            new(0.80f, 1f, 0.91f),
            new(1f, 0.86f, 0.76f)
        };

        [SerializeField, Min(1f)] private float _cellSize = 56f;
        [SerializeField] private Button[] _cells;
        [SerializeField] private Button[] _vehicleButtons;
        [SerializeField] private Image[] _vehicleHighlights;
        [SerializeField] private Sprite _goalSprite;
        [SerializeField] private Sprite _horizontalSprite;
        [SerializeField] private Sprite _verticalSprite;
        [SerializeField] private TMP_Text _moveText;
        [SerializeField] private TMP_Text _levelText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _resetButton;
        [SerializeField] private Button _nextButton;

        private readonly Vehicle[] _vehicles = new Vehicle[VehicleCount];
        private readonly bool[] _occupied = new bool[CellCount];
        private readonly int[] _cellTravel = new int[CellCount];
        private MiniGameWindow _window;
        private TMP_Text _nextLabel;
        private int _levelIndex;
        private int _moves;
        private int _selectedVehicle = -1;
        private bool _levelComplete;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _nextLabel = _nextButton.GetComponentInChildren<TMP_Text>(true);
            for (int index = 0; index < CellCount; index++)
            {
                int cell = index;
                _cells[cell].onClick.AddListener(() => MoveSelectedVehicle(cell));
            }

            for (int index = 0; index < VehicleCount; index++)
            {
                int vehicle = index;
                _vehicleButtons[vehicle].onClick.AddListener(() => SelectVehicle(vehicle));
                if (GetHighlight(vehicle) is { } highlight)
                    highlight.raycastTarget = false;
            }

            _resetButton.onClick.AddListener(ResetLevel);
            _nextButton.onClick.AddListener(NextLevel);
            LoadLevel(0);
        }

        private void LoadLevel(int index)
        {
            Array.Copy(Levels[index], _vehicles, VehicleCount);
            _levelIndex = index;
            _moves = 0;
            _selectedVehicle = -1;
            _levelComplete = false;
            _nextButton.gameObject.SetActive(false);
            _levelText.SetText("第 {0} / {1} 关", index + 1, Levels.Length);
            _moveText.SetText("步数 {0}", _moves);
            RefreshBoard();
        }

        private void SelectVehicle(int index)
        {
            if (_levelComplete || !_window.IsFrontmost)
                return;

            _selectedVehicle = index;
            RenderSelection();
            RenderCandidates();
        }

        private void MoveSelectedVehicle(int cell)
        {
            int travel = _cellTravel[cell];
            if (_levelComplete || !_window.IsFrontmost || travel == 0)
                return;

            ref Vehicle vehicle = ref _vehicles[_selectedVehicle];
            if (vehicle.Horizontal)
                vehicle.X += travel;
            else
                vehicle.Y += travel;

            _moveText.SetText("步数 {0}", ++_moves);
            if (_vehicles[0].X == GoalExitX)
            {
                _levelComplete = true;
                _selectedVehicle = -1;
                bool lastLevel = _levelIndex == Levels.Length - 1;
                _statusText.SetText(lastLevel ? "三座桥都畅通了！" : "货车通过了！");
                _nextLabel.SetText(lastLevel ? "回到首关" : "下一关");
                _nextButton.gameObject.SetActive(true);
            }

            RefreshBoard();
        }

        private void RefreshBoard()
        {
            Array.Clear(_occupied, 0, CellCount);
            for (int index = 0; index < VehicleCount; index++)
            {
                Vehicle vehicle = _vehicles[index];
                int dx = vehicle.Horizontal ? 1 : 0;
                int dy = vehicle.Horizontal ? 0 : 1;
                for (int offset = 0; offset < vehicle.Length; offset++)
                    _occupied[(vehicle.Y + dy * offset) * BoardSide + vehicle.X + dx * offset] = true;

                const float center = (BoardSide - 1) * 0.5f;
                float halfLength = (vehicle.Length - 1) * 0.5f;
                var button = _vehicleButtons[index];
                var rect = (RectTransform)button.transform;
                rect.anchoredPosition = new Vector2((vehicle.X + dx * halfLength - center) * _cellSize,
                    (center - vehicle.Y - dy * halfLength) * _cellSize);
                rect.sizeDelta = new Vector2((vehicle.Horizontal ? vehicle.Length : 1) * _cellSize - VehiclePadding,
                    (vehicle.Horizontal ? 1 : vehicle.Length) * _cellSize - VehiclePadding);
                var artwork = (Image)button.targetGraphic;
                artwork.sprite = index == 0 ? _goalSprite : vehicle.Horizontal ? _horizontalSprite : _verticalSprite;
                artwork.preserveAspect = false;
                artwork.color = VehicleTints[index];
                button.interactable = !_levelComplete;
            }

            RenderSelection();
            RenderCandidates();
        }

        private void RenderSelection()
        {
            for (int index = 0; index < VehicleCount; index++)
            {
                if (GetHighlight(index) is { } highlight)
                    highlight.enabled = index == _selectedVehicle;
            }
        }

        private Image GetHighlight(int index) =>
            _vehicleHighlights != null && index < _vehicleHighlights.Length ? _vehicleHighlights[index] : null;

        private void RenderCandidates()
        {
            Array.Clear(_cellTravel, 0, CellCount);
            if (_selectedVehicle >= 0)
            {
                Vehicle vehicle = _vehicles[_selectedVehicle];
                MarkTravel(vehicle, -1);
                MarkTravel(vehicle, 1);
            }

            bool canMove = false;
            for (int index = 0; index < CellCount; index++)
            {
                bool legal = _cellTravel[index] != 0;
                canMove |= legal;
                var cell = _cells[index];
                cell.interactable = legal;
                var marker = cell.targetGraphic;
                if (legal)
                {
                    Color color = marker.color;
                    color.a = 1f;
                    marker.color = color;
                }
                marker.enabled = legal;
                marker.raycastTarget = legal;
            }

            if (!_levelComplete)
                _statusText.SetText(_selectedVehicle < 0 ? "先选车，再点亮起的空格。" :
                    canMove ? "点击亮起的空格移动车辆。" : "这辆车暂时挪不动。");
        }

        private void MarkTravel(Vehicle vehicle, int direction)
        {
            int dx = vehicle.Horizontal ? direction : 0;
            int dy = vehicle.Horizontal ? 0 : direction;
            int leadingOffset = direction > 0 ? vehicle.Length - 1 : 0;
            int x = vehicle.X + dx * leadingOffset;
            int y = vehicle.Y + dy * leadingOffset;
            for (int travel = direction; ; travel += direction)
            {
                x += dx;
                y += dy;
                if (x < 0 || x >= BoardSide || y < 0 || y >= BoardSide || _occupied[y * BoardSide + x])
                    return;

                _cellTravel[y * BoardSide + x] = travel;
            }
        }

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
