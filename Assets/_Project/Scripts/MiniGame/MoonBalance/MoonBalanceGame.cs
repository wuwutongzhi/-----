using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MiniGames.MoonBalance
{
    public sealed class MoonBalanceGame : MonoBehaviour
    {
        private const float RoundSeconds = 12f;
        private const float MaxAngle = 12f;
        private const float TiltSpeed = 100f;
        private const float RollGravity = 550f;
        private const float RollDrag = 0.5f;

        private enum RoundState
        {
            Ready,
            Balancing,
            Won,
            Lost
        }

        [SerializeField] private RectTransform _beam;
        [SerializeField] private RectTransform _moon;
        [SerializeField] private TMP_Text _timeLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private TMP_Text _restartLabel;
        [SerializeField] private Button _restartButton;

        private MiniGameWindow _window;
        private Vector2 _moonStart;
        private RoundState _state;
        private float _angle;
        private float _position;
        private float _velocity;
        private float _remainingSeconds;
        private int _secondsShown = -1;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _moonStart = _moon.anchoredPosition;
        }

        private void OnEnable()
        {
            _restartButton.onClick.AddListener(StartRound);
            ResetBoard();
            _state = RoundState.Ready;
            _statusLabel.text = "按住左键向左倾，松开向右倾";
            _restartLabel.text = "开始";
        }

        private void OnDisable() => _restartButton.onClick.RemoveListener(StartRound);

        private void Update()
        {
            if (!_window.IsFrontmost)
                return;

            float deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (_state == RoundState.Balancing)
                AdvanceRound(deltaTime, Mouse.current?.leftButton.isPressed == true);
            else if (_state == RoundState.Lost && _moon.anchoredPosition.y > -150f)
                _moon.anchoredPosition += Vector2.down * (320f * deltaTime);
        }

        private void StartRound()
        {
            ResetBoard();
            _state = RoundState.Balancing;
            _statusLabel.text = "别让月亮滚下去";
            _restartLabel.text = "重开";
        }

        private void ResetBoard()
        {
            _angle = 0f;
            _position = _moonStart.x;
            _velocity = 0f;
            _remainingSeconds = RoundSeconds;
            DrawBoard();
            ShowTime();
        }

        private void AdvanceRound(float deltaTime, bool mouseHeld)
        {
            if (_state != RoundState.Balancing)
                return;

            deltaTime = Mathf.Min(deltaTime, _remainingSeconds);
            _angle = Mathf.MoveTowards(_angle, mouseHeld ? MaxAngle : -MaxAngle, TiltSpeed * deltaTime);
            float acceleration = -Mathf.Sin(_angle * Mathf.Deg2Rad) * RollGravity;
            _velocity = _velocity * Mathf.Exp(-RollDrag * deltaTime) + acceleration * deltaTime;
            _position += _velocity * deltaTime;
            _remainingSeconds -= deltaTime;
            DrawBoard();
            ShowTime();

            if (Mathf.Abs(_position) > _beam.rect.width * 0.5f)
                FinishRound(RoundState.Lost, "月亮滚下去了");
            else if (_remainingSeconds <= 0f)
                FinishRound(RoundState.Won, "稳住了！");
        }

        private void DrawBoard()
        {
            _beam.localRotation = Quaternion.Euler(0f, 0f, _angle);
            _moon.anchoredPosition = new Vector2(_position, _moonStart.y);
            float radius = _moon.rect.width * 0.5f;
            float roll = -(_position - _moonStart.x) / radius * Mathf.Rad2Deg;
            _moon.localRotation = Quaternion.Euler(0f, 0f, roll);
        }

        private void ShowTime()
        {
            int seconds = Mathf.CeilToInt(_remainingSeconds);
            if (_secondsShown == seconds)
                return;

            _secondsShown = seconds;
            _timeLabel.SetText("剩余 {0} 秒", seconds);
        }

        private void FinishRound(RoundState state, string message)
        {
            _state = state;
            _statusLabel.text = message;
            _restartLabel.text = "再玩一次";
        }
    }
}
