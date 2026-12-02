using System.Collections.Generic;
using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MiniGames.OrchardSnake
{
    public sealed class OrchardSnakeGame : MonoBehaviour
    {
        private const int Columns = 20;
        private const int Rows = 14;
        private const float CellSize = 28f;
        private const float InitialStepInterval = 0.18f;
        private const float MinimumStepInterval = 0.085f;

        private enum RoundState
        {
            Ready,
            Running,
            GameOver
        }

        [SerializeField] private RectTransform _board;
        [SerializeField] private RectTransform _headPrefab;
        [SerializeField] private RectTransform _bodyPrefab;
        [SerializeField] private RectTransform _foodPrefab;
        [SerializeField] private TMP_Text _scoreText;
        [SerializeField] private TMP_Text _messageText;
        [SerializeField] private GameObject _messagePanel;

        private readonly List<Vector2Int> _snakeCells = new();
        private readonly List<RectTransform> _bodyPieces = new();
        private MiniGameWindow _window;
        private RectTransform _head;
        private RectTransform _food;
        private RoundState _state;
        private Vector2Int _direction;
        private Vector2Int _pendingDirection;
        private Vector2Int _foodCell;
        private float _stepTimer;
        private int _score;

        private float StepInterval => Mathf.Max(MinimumStepInterval, InitialStepInterval - 0.006f * _score);

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _head = Instantiate(_headPrefab, _board, false);
            _food = Instantiate(_foodPrefab, _board, false);
            ResetRound();
            ShowMessage("方向键、WASD 或空格开始");
        }

        private void Update()
        {
            if (!_window.IsFrontmost)
                return;

            var keyboard = Keyboard.current;
            if (keyboard != null)
                HandleInput(keyboard);

            if (_state != RoundState.Running)
                return;

            _stepTimer -= Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            while (_stepTimer <= 0f && _state == RoundState.Running)
            {
                Step();
                _stepTimer += StepInterval;
            }
        }

        private void HandleInput(Keyboard keyboard)
        {
            bool spacePressed = keyboard.spaceKey.wasPressedThisFrame;
            if (_state == RoundState.GameOver)
            {
                if (spacePressed)
                {
                    ResetRound();
                    BeginRound(Vector2Int.zero);
                }
                return;
            }

            Vector2Int requestedDirection = ReadDirection(keyboard, out bool directionPressed);
            if (_state == RoundState.Ready)
            {
                if (spacePressed || directionPressed)
                    BeginRound(requestedDirection);
                return;
            }

            QueueTurn(requestedDirection);
        }

        private Vector2Int ReadDirection(Keyboard keyboard, out bool directionPressed)
        {
            bool up = keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame;
            bool down = keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame;
            bool left = keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame;
            bool right = keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame;
            directionPressed = up || down || left || right;

            if (_direction.x != 0)
            {
                if (up)
                    return Vector2Int.up;
                if (down)
                    return Vector2Int.down;
            }
            else
            {
                if (left)
                    return Vector2Int.left;
                if (right)
                    return Vector2Int.right;
            }

            return Vector2Int.zero;
        }

        private void QueueTurn(Vector2Int requestedDirection)
        {
            if (_pendingDirection == Vector2Int.zero && requestedDirection != Vector2Int.zero &&
                requestedDirection != _direction && requestedDirection != -_direction)
                _pendingDirection = requestedDirection;
        }

        private void BeginRound(Vector2Int requestedDirection)
        {
            QueueTurn(requestedDirection);
            _state = RoundState.Running;
            _messagePanel.SetActive(false);
        }

        private void ResetRound()
        {
            _state = RoundState.Ready;
            _snakeCells.Clear();
            _snakeCells.Add(new Vector2Int(7, 7));
            _snakeCells.Add(new Vector2Int(6, 7));
            _snakeCells.Add(new Vector2Int(5, 7));
            _direction = Vector2Int.right;
            _pendingDirection = Vector2Int.zero;
            _score = 0;
            _stepTimer = StepInterval;
            _scoreText.SetText("得分 {0}", _score);
            DrawSnake();
            SpawnFood();
        }

        private void Step()
        {
            if (_pendingDirection != Vector2Int.zero)
            {
                _direction = _pendingDirection;
                _pendingDirection = Vector2Int.zero;
            }

            Vector2Int next = _snakeCells[0] + _direction;
            bool grows = next == _foodCell;
            if (next.x < 0 || next.x >= Columns || next.y < 0 || next.y >= Rows || HitsBody(next, grows))
            {
                EndRound("撞到了！\n按空格重开");
                return;
            }

            if (!grows)
                _snakeCells.RemoveAt(_snakeCells.Count - 1);
            _snakeCells.Insert(0, next);
            DrawSnake();

            if (grows)
            {
                _scoreText.SetText("得分 {0}", ++_score);
                if (!SpawnFood())
                    EndRound("果园已装满！\n按空格重开");
            }
        }

        private bool HitsBody(Vector2Int next, bool grows)
        {
            // The last segment vacates its cell on a step without food.
            int occupiedLength = _snakeCells.Count - (grows ? 0 : 1);
            for (int index = 0; index < occupiedLength; index++)
            {
                if (_snakeCells[index] == next)
                    return true;
            }
            return false;
        }

        private bool SpawnFood()
        {
            int freeCells = Columns * Rows - _snakeCells.Count;
            _food.gameObject.SetActive(freeCells > 0);
            if (freeCells == 0)
                return false;

            int selected = Random.Range(0, freeCells);
            for (int index = 0; index < Columns * Rows; index++)
            {
                var cell = new Vector2Int(index % Columns, index / Columns);
                if (_snakeCells.Contains(cell))
                    continue;

                if (selected == 0)
                {
                    _foodCell = cell;
                    _food.anchoredPosition = CellPosition(cell);
                    return true;
                }

                selected--;
            }
            return false;
        }

        private void DrawSnake()
        {
            int bodyLength = _snakeCells.Count - 1;
            while (_bodyPieces.Count < bodyLength)
                _bodyPieces.Add(Instantiate(_bodyPrefab, _board, false));

            for (int index = 0; index < _bodyPieces.Count; index++)
            {
                var piece = _bodyPieces[index];
                bool visible = index < bodyLength;
                piece.gameObject.SetActive(visible);
                if (visible)
                    piece.anchoredPosition = CellPosition(_snakeCells[index + 1]);
            }

            _head.anchoredPosition = CellPosition(_snakeCells[0]);
            float angle = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
            _head.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        private static Vector2 CellPosition(Vector2Int cell) => new(
            (cell.x + 0.5f - Columns * 0.5f) * CellSize,
            (cell.y + 0.5f - Rows * 0.5f) * CellSize);

        private void EndRound(string message)
        {
            _state = RoundState.GameOver;
            ShowMessage(message);
        }

        private void ShowMessage(string message)
        {
            _messageText.text = message;
            _messagePanel.SetActive(true);
        }
    }
}
