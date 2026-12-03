using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.DockStack
{
    public sealed class DockStackGame : MonoBehaviour
    {
        private const float SlideSpeed = 185f;
        private const float LayerRise = 28f;
        private const float MinimumOverlap = 12f;

        private enum RoundState
        {
            Stacking,
            Won,
            Lost
        }

        [SerializeField] private RectTransform _yard;
        [SerializeField] private RectTransform _baseCrate;
        [SerializeField] private RectTransform _movingCrate;
        [SerializeField] private RectTransform[] _stackedCrates;
        [SerializeField] private Button _dropButton;
        [SerializeField] private Button _restartButton;
        [SerializeField] private TMP_Text _countLabel;
        [SerializeField] private TMP_Text _statusLabel;

        private MiniGameWindow _window;
        private RoundState _state;
        private int _stackedCount;
        private int _direction;
        private float _topX;
        private float _topWidth;

        private float TravelLimit => (_yard.rect.width - _topWidth) * 0.5f;

        private void Awake() => _window = GetComponentInParent<MiniGameWindow>();

        private void OnEnable()
        {
            _dropButton.onClick.AddListener(DropCrate);
            _restartButton.onClick.AddListener(StartRound);
            StartRound();
        }

        private void OnDisable()
        {
            _dropButton.onClick.RemoveListener(DropCrate);
            _restartButton.onClick.RemoveListener(StartRound);
        }

        private void Update()
        {
            if (_window.IsFrontmost && _state == RoundState.Stacking)
                AdvanceMovingCrate(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
        }

        private void StartRound()
        {
            _state = RoundState.Stacking;
            _stackedCount = 0;
            _topX = _baseCrate.anchoredPosition.x;
            _topWidth = _baseCrate.rect.width;
            foreach (RectTransform crate in _stackedCrates)
                crate.gameObject.SetActive(false);

            _dropButton.interactable = true;
            _statusLabel.text = "对准下方木箱，点放下";
            ShowCount();
            PrepareNextCrate();
        }

        private void AdvanceMovingCrate(float deltaTime)
        {
            Vector2 position = _movingCrate.anchoredPosition;
            position.x += _direction * SlideSpeed * deltaTime;
            float limit = TravelLimit;
            if (Mathf.Abs(position.x) > limit)
            {
                float edge = _direction * limit;
                position.x = edge + (edge - position.x);
                _direction = -_direction;
            }

            _movingCrate.anchoredPosition = position;
        }

        private void DropCrate()
        {
            if (_state != RoundState.Stacking || !_window.IsFrontmost)
                return;

            Vector2 position = _movingCrate.anchoredPosition;
            float halfWidth = _topWidth * 0.5f;
            float overlapLeft = Mathf.Max(_topX - halfWidth, position.x - halfWidth);
            float overlapRight = Mathf.Min(_topX + halfWidth, position.x + halfWidth);
            float overlap = overlapRight - overlapLeft;
            if (overlap < MinimumOverlap)
            {
                FinishRound(RoundState.Lost, "箱子掉下去了");
                return;
            }

            _topX = (overlapLeft + overlapRight) * 0.5f;
            _topWidth = overlap;
            RectTransform landed = _stackedCrates[_stackedCount];
            SizeCrate(landed, new Vector2(_topX, position.y));
            landed.gameObject.SetActive(true);

            _stackedCount++;
            ShowCount();
            if (_stackedCount == _stackedCrates.Length)
            {
                FinishRound(RoundState.Won, "七层木箱叠好了！");
                return;
            }

            _statusLabel.text = "叠上了！";
            PrepareNextCrate();
        }

        private void PrepareNextCrate()
        {
            _direction = _stackedCount % 2 == 0 ? 1 : -1;
            float y = _baseCrate.anchoredPosition.y + LayerRise * (_stackedCount + 1);
            SizeCrate(_movingCrate, new Vector2(-_direction * TravelLimit, y));
            _movingCrate.gameObject.SetActive(true);
        }

        private void SizeCrate(RectTransform crate, Vector2 position)
        {
            crate.anchoredPosition = position;
            crate.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, _topWidth);
        }

        private void ShowCount() => _countLabel.SetText("已叠 {0} / {1}", _stackedCount, _stackedCrates.Length);

        private void FinishRound(RoundState state, string message)
        {
            _state = state;
            _movingCrate.gameObject.SetActive(false);
            _dropButton.interactable = false;
            _statusLabel.text = message;
        }
    }
}
