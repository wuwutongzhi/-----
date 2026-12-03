using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiniGames.DeskCurling
{
    public sealed class DeskCurlingGame : MonoBehaviour, IInitializePotentialDragHandler, IPointerDownHandler,
        IDragHandler, IPointerUpHandler
    {
        private const int ShotCount = 3;
        private const float MinimumPull = 8f;
        private const float MaximumPull = 96f;
        private const float SpeedPerPull = 6.8f;
        private const float Deceleration = 340f;
        private const float EdgeRestitution = 0.5f;
        private const float MaxStep = 1f / 120f;

        private static readonly Vector2 LaunchPosition = new(0f, -106f);

        private enum CurlingState
        {
            Ready,
            Dragging,
            Sliding,
            BetweenShots,
            Finished
        }

        [SerializeField] private RectTransform _rink;
        [SerializeField] private RectTransform _stone;
        [SerializeField] private RectTransform _aimLine;
        [SerializeField] private RectTransform _target;
        [SerializeField] private TMP_Text _roundText;
        [SerializeField] private TMP_Text _scoreText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _nextButton;

        private MiniGameWindow _window;
        private TMP_Text _nextLabel;
        private CurlingState _state;
        private int _shotIndex;
        private int _totalScore;
        private int _lastShotScore;
        private int _pointerId;
        private Camera _pressCamera;
        private Vector2 _dragOrigin;
        private Vector2 _pull;
        private Vector2 _stonePosition;
        private Vector2 _velocity;

        private float StoneRadius => _stone.rect.width * 0.5f;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _nextLabel = _nextButton.GetComponentInChildren<TMP_Text>(true);
            _nextButton.onClick.AddListener(NextShot);
            PrepareShot();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || _state != CurlingState.Ready || !_window.IsFrontmost)
                return;

            Camera eventCamera = eventData.pressEventCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rink, eventData.position, eventCamera, out var local) ||
                (local - _stonePosition).sqrMagnitude > StoneRadius * StoneRadius)
                return;

            _pointerId = eventData.pointerId;
            _pressCamera = eventCamera;
            _dragOrigin = local;
            _pull = Vector2.zero;
            _state = CurlingState.Dragging;
            _statusText.SetText("向后拉，松手投壶。");
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsActiveDrag(eventData) || !_window.IsFrontmost)
                return;

            ReadPull(eventData.position);
            RenderAim();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!IsActiveDrag(eventData))
                return;

            if (!_window.IsFrontmost)
            {
                CancelDrag();
                return;
            }

            ReadPull(eventData.position);
            if (_pull.sqrMagnitude < MinimumPull * MinimumPull)
            {
                CancelDrag();
                return;
            }

            _aimLine.gameObject.SetActive(false);
            _velocity = _pull * SpeedPerPull;
            _state = CurlingState.Sliding;
            _statusText.SetText("等待冰壶停稳。");
        }

        private bool IsActiveDrag(PointerEventData eventData) => _state == CurlingState.Dragging &&
            eventData.pointerId == _pointerId && eventData.button == PointerEventData.InputButton.Left;

        private void ReadPull(Vector2 screenPoint)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_rink, screenPoint, _pressCamera, out var local))
                _pull = Vector2.ClampMagnitude(_dragOrigin - local, MaximumPull);
        }

        private void RenderAim()
        {
            float pullDistance = _pull.magnitude;
            _aimLine.gameObject.SetActive(pullDistance >= MinimumPull);
            if (pullDistance < MinimumPull)
                return;

            Vector2 direction = _pull / pullDistance;
            float speed = pullDistance * SpeedPerPull;
            float distance = speed * speed / (2f * Deceleration);
            float radius = StoneRadius;
            Rect bounds = _rink.rect;
            float wallX = direction.x > 0f ? bounds.xMax - radius : bounds.xMin + radius;
            float wallY = direction.y > 0f ? bounds.yMax - radius : bounds.yMin + radius;
            float distanceX = Mathf.Abs(direction.x) < 0.0001f ? float.PositiveInfinity : (wallX - _stonePosition.x) / direction.x;
            float distanceY = Mathf.Abs(direction.y) < 0.0001f ? float.PositiveInfinity : (wallY - _stonePosition.y) / direction.y;

            _aimLine.anchoredPosition = _stonePosition;
            _aimLine.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            _aimLine.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Min(distance, Mathf.Min(distanceX, distanceY)));
        }

        private void Update()
        {
            if (!_window.IsFrontmost)
            {
                if (_state == CurlingState.Dragging)
                    CancelDrag();
                return;
            }

            if (_state != CurlingState.Sliding)
                return;

            float remainingTime = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            while (remainingTime > 0f && _state == CurlingState.Sliding)
            {
                float step = Mathf.Min(remainingTime, MaxStep);
                AdvanceStone(step);
                remainingTime -= step;
            }

            _stone.anchoredPosition = _stonePosition;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && _state == CurlingState.Dragging)
                CancelDrag();
        }

        private void AdvanceStone(float deltaTime)
        {
            float speed = _velocity.magnitude;
            if (speed < 0.01f)
            {
                SettleShot();
                return;
            }

            float travelTime = Mathf.Min(deltaTime, speed / Deceleration);
            float nextSpeed = Mathf.Max(0f, speed - Deceleration * travelTime);
            Vector2 direction = _velocity / speed;
            _stonePosition += direction * ((speed + nextSpeed) * 0.5f * travelTime);
            _velocity = direction * nextSpeed;

            float radius = StoneRadius;
            Rect bounds = _rink.rect;
            float x = Mathf.Clamp(_stonePosition.x, bounds.xMin + radius, bounds.xMax - radius);
            float y = Mathf.Clamp(_stonePosition.y, bounds.yMin + radius, bounds.yMax - radius);
            if (x != _stonePosition.x)
                _velocity.x *= -EdgeRestitution;
            if (y != _stonePosition.y)
                _velocity.y *= -EdgeRestitution;
            _stonePosition = new Vector2(x, y);

            if (_velocity.sqrMagnitude < 0.0001f)
                SettleShot();
        }

        private void SettleShot()
        {
            _velocity = Vector2.zero;
            float distance = Vector2.Distance(_stonePosition, _target.anchoredPosition);
            _lastShotScore = distance <= 19f ? 3 : distance <= 43f ? 2 : distance <= 66f ? 1 : 0;
            _totalScore += _lastShotScore;
            UpdateCounters();

            bool finalShot = _shotIndex == ShotCount - 1;
            _state = finalShot ? CurlingState.Finished : CurlingState.BetweenShots;
            if (finalShot)
                _statusText.SetText("本投 {0} 分。最终得分 {1} / 9。", _lastShotScore, _totalScore);
            else
                _statusText.SetText("本投 {0} 分。", _lastShotScore);

            _nextLabel.SetText(finalShot ? "再来一局" : "下一投");
            _nextButton.gameObject.SetActive(true);
        }

        private void NextShot()
        {
            if (!_window.IsFrontmost)
                return;

            if (_state == CurlingState.BetweenShots)
                _shotIndex++;
            else if (_state == CurlingState.Finished)
            {
                _shotIndex = 0;
                _totalScore = 0;
            }
            else
                return;

            PrepareShot();
        }

        private void PrepareShot()
        {
            _stonePosition = LaunchPosition;
            _stone.anchoredPosition = _stonePosition;
            _velocity = Vector2.zero;
            _lastShotScore = 0;
            _nextButton.gameObject.SetActive(false);
            CancelDrag();
            UpdateCounters();
        }

        private void CancelDrag()
        {
            _pull = Vector2.zero;
            _state = CurlingState.Ready;
            _aimLine.gameObject.SetActive(false);
            _statusText.SetText("按住冰壶，向后拉再松手。");
        }

        private void UpdateCounters()
        {
            _roundText.SetText("第 {0} / {1} 投", _shotIndex + 1, ShotCount);
            _scoreText.SetText("总分 {0} / {1}", _totalScore, ShotCount * 3);
        }
    }
}
