using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MiniGames.AuroraBounce
{
    public sealed class AuroraBounceGame : MonoBehaviour, IPointerClickHandler
    {
        private const int StartingLives = 3;
        private const float BallSpeed = 305f;
        private const float MaxStep = 1f / 240f;

        private enum RoundState
        {
            Ready,
            Playing,
            Won,
            Lost
        }

        [SerializeField] private RectTransform _board;
        [SerializeField] private RectTransform _paddle;
        [SerializeField] private RectTransform _ball;
        [SerializeField] private RectTransform[] _bricks;
        [SerializeField] private Button _restartButton;
        [SerializeField] private TMP_Text _crystalsText;
        [SerializeField] private TMP_Text _livesText;
        [SerializeField] private TMP_Text _statusText;

        private MiniGameWindow _window;
        private Camera _boardCamera;
        private Vector2 _paddleStart;
        private Vector2 _ballPosition;
        private Vector2 _ballVelocity;
        private RoundState _state;
        private int _lives;
        private int _remainingCrystals;

        private float BallRadius => _ball.rect.width * 0.5f;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            var canvas = GetComponentInParent<Canvas>();
            _boardCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            _paddleStart = _paddle.anchoredPosition;
            _restartButton.onClick.AddListener(RestartRound);
            RestartRound();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || _state != RoundState.Ready || !_window.IsFrontmost)
                return;

            MovePaddle(eventData.position, eventData.pressEventCamera);
            DockBall();
            _ballVelocity = new Vector2(0.37f, 0.93f).normalized * BallSpeed;
            _state = RoundState.Playing;
            _statusText.SetText("移动鼠标，用挡板接球。");
        }

        private void Update()
        {
            if (!_window.IsFrontmost || _state is RoundState.Won or RoundState.Lost)
                return;

            var mouse = Mouse.current;
            if (mouse != null)
                MovePaddle(mouse.position.ReadValue(), _boardCamera);

            if (_state == RoundState.Ready)
            {
                DockBall();
                return;
            }

            float remainingTime = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            while (remainingTime > 0f && _state == RoundState.Playing)
            {
                float step = Mathf.Min(remainingTime, MaxStep);
                AdvanceBall(step);
                remainingTime -= step;
            }

            _ball.anchoredPosition = _ballPosition;
        }

        private void RestartRound()
        {
            foreach (var brick in _bricks)
                brick.gameObject.SetActive(true);

            _remainingCrystals = _bricks.Length;
            _lives = StartingLives;
            _paddle.anchoredPosition = _paddleStart;
            _ball.gameObject.SetActive(true);
            _ballVelocity = Vector2.zero;
            _state = RoundState.Ready;
            DockBall();
            UpdateCounters();
            _statusText.SetText("移动鼠标控板，点击球场发球");
        }

        private void MovePaddle(Vector2 screenPoint, Camera eventCamera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, screenPoint, eventCamera, out var localPoint))
                return;

            Rect field = _board.rect;
            float halfWidth = _paddle.rect.width * 0.5f;
            float x = Mathf.Clamp(localPoint.x, field.xMin + halfWidth, field.xMax - halfWidth);
            _paddle.anchoredPosition = new Vector2(x, _paddleStart.y);
        }

        private void DockBall()
        {
            Vector2 paddlePosition = _paddle.anchoredPosition;
            _ballPosition = new Vector2(paddlePosition.x, paddlePosition.y + _paddle.rect.yMax + BallRadius + 2f);
            _ball.anchoredPosition = _ballPosition;
        }

        private void AdvanceBall(float deltaTime)
        {
            Vector2 previous = _ballPosition;
            _ballPosition += _ballVelocity * deltaTime;

            Rect board = _board.rect;
            float radius = BallRadius;
            float left = board.xMin + radius;
            float right = board.xMax - radius;
            float top = board.yMax - radius;
            if (_ballPosition.x < left)
            {
                _ballPosition.x = left;
                _ballVelocity.x = Mathf.Abs(_ballVelocity.x);
            }
            else if (_ballPosition.x > right)
            {
                _ballPosition.x = right;
                _ballVelocity.x = -Mathf.Abs(_ballVelocity.x);
            }

            if (_ballPosition.y > top)
            {
                _ballPosition.y = top;
                _ballVelocity.y = -Mathf.Abs(_ballVelocity.y);
            }

            BounceOffPaddle(previous, radius);
            if (_ballPosition.y + radius < board.yMin)
                DropBall();
            else
                BounceOffCrystal(previous, radius);
        }

        private void BounceOffPaddle(Vector2 previous, float radius)
        {
            Vector2 paddle = _paddle.anchoredPosition;
            float top = paddle.y + _paddle.rect.yMax + radius;
            if (_ballVelocity.y >= 0f || previous.y < top || _ballPosition.y > top)
                return;

            float contactTime = Mathf.InverseLerp(previous.y, _ballPosition.y, top);
            float contactX = Mathf.Lerp(previous.x, _ballPosition.x, contactTime);
            float offset = contactX - paddle.x;
            float halfWidth = _paddle.rect.width * 0.5f;
            if (Mathf.Abs(offset) > halfWidth + radius)
                return;

            float angle = Mathf.Clamp(offset / halfWidth, -1f, 1f) * 58f * Mathf.Deg2Rad;
            float horizontal = Mathf.Sin(angle);
            if (Mathf.Abs(horizontal) < 0.20f)
                horizontal = Mathf.Sign(horizontal == 0f ? _ballVelocity.x : horizontal) * 0.20f;

            _ballPosition = new Vector2(contactX, top);
            _ballVelocity = new Vector2(horizontal, Mathf.Cos(angle)).normalized * BallSpeed;
        }

        private void BounceOffCrystal(Vector2 previous, float radius)
        {
            Vector2 travel = _ballPosition - previous;
            RectTransform hitBrick = null;
            float firstEntry = float.PositiveInfinity;
            bool hitSide = false;
            foreach (var brick in _bricks)
            {
                if (!brick.gameObject.activeSelf)
                    continue;

                Vector2 center = brick.anchoredPosition;
                Rect rect = brick.rect;
                Rect hit = Rect.MinMaxRect(center.x + rect.xMin - radius, center.y + rect.yMin - radius,
                    center.x + rect.xMax + radius, center.y + rect.yMax + radius);
                if (!hit.Contains(_ballPosition))
                    continue;

                float edgeX = travel.x > 0f ? hit.xMin : hit.xMax;
                float edgeY = travel.y > 0f ? hit.yMin : hit.yMax;
                float entryX = Mathf.Approximately(travel.x, 0f) ? float.NegativeInfinity : (edgeX - previous.x) / travel.x;
                float entryY = Mathf.Approximately(travel.y, 0f) ? float.NegativeInfinity : (edgeY - previous.y) / travel.y;
                float entry = Mathf.Max(entryX, entryY);
                // Expanded edges overlap at narrow gaps. Use the first new contact this step.
                if (entry < 0f || entry >= firstEntry)
                    continue;

                hitBrick = brick;
                firstEntry = entry;
                hitSide = entryX > entryY;
            }

            if (hitBrick == null)
                return;

            _ballPosition = Vector2.Lerp(previous, _ballPosition, firstEntry);
            if (hitSide)
                _ballVelocity.x = -_ballVelocity.x;
            else
                _ballVelocity.y = -_ballVelocity.y;

            hitBrick.gameObject.SetActive(false);
            _remainingCrystals--;
            UpdateCounters();
            if (_remainingCrystals != 0)
                return;

            _ballVelocity = Vector2.zero;
            _state = RoundState.Won;
            _statusText.SetText("晶片全部击碎！");
        }

        private void DropBall()
        {
            _lives--;
            _ballVelocity = Vector2.zero;
            UpdateCounters();
            if (_lives == 0)
            {
                _state = RoundState.Lost;
                _ball.gameObject.SetActive(false);
                _statusText.SetText("球用完了。点击重新开始。");
                return;
            }

            _state = RoundState.Ready;
            DockBall();
            _statusText.SetText("球掉落了。点击球场再次发球。");
        }

        private void UpdateCounters()
        {
            _crystalsText.SetText("剩余晶片 {0} / {1}", _remainingCrystals, _bricks.Length);
            _livesText.SetText("机会 {0} / {1}", _lives, StartingLives);
        }
    }
}
